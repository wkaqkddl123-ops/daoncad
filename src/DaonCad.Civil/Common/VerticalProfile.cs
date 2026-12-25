using System;
using System.Collections.Generic;
using System.Linq;

namespace DaonCad.Civil
{
    /// <summary>종단 IP(VIP) 하나. L1은 VIP 앞쪽, L2는 뒤쪽 종곡선 길이 (대칭이면 L/2씩).</summary>
    public sealed class Vip
    {
        public double Sta;
        public double El;
        public double L1;
        public double L2;
        public double Length => L1 + L2;

        public Vip(double sta, double el, double l1 = 0, double l2 = 0)
        {
            Sta = sta; El = el; L1 = l1; L2 = l2;
        }
    }

    /// <summary>
    /// VIP 목록으로 만든 종단 선형. 종곡선은 2차 포물선이며 비대칭(L1≠L2)도 계산한다.
    ///   e = L1·L2·(g2−g1) / (2(L1+L2))  : VIP에서 곡선까지 수직 거리
    ///   앞쪽 : y = y_BVC + g1·x + e·(x/L1)²   (x = BVC부터 거리)
    ///   뒤쪽 : y = y_EVC − g2·x' + e·(x'/L2)²  (x' = EVC부터 거꾸로 거리)
    /// </summary>
    public sealed class VerticalProfile
    {
        public IReadOnlyList<Vip> Vips { get; }

        public VerticalProfile(IEnumerable<Vip> vips)
        {
            Vips = vips.OrderBy(v => v.Sta).ToList();
            if (Vips.Count < 2) throw new ArgumentException("VIP가 2개 이상 필요합니다.");
            Vips[0].L1 = Vips[0].L2 = 0;
            Vips[Vips.Count - 1].L1 = Vips[Vips.Count - 1].L2 = 0;
        }

        public double StartSta => Vips[0].Sta;
        public double EndSta => Vips[Vips.Count - 1].Sta;

        /// <summary>i번째 VIP와 i+1번째 VIP 사이 경사 (소수, 0.02 = 2%)</summary>
        public double Grade(int i) => (Vips[i + 1].El - Vips[i].El) / (Vips[i + 1].Sta - Vips[i].Sta);

        public double Bvc(int k) => Vips[k].Sta - Vips[k].L1;
        public double Evc(int k) => Vips[k].Sta + Vips[k].L2;

        /// <summary>종곡선 변화 비율 K = L / |Δg(%)|</summary>
        public double K(int k)
        {
            if (k <= 0 || k >= Vips.Count - 1) return 0;
            var dg = Math.Abs(Grade(k) - Grade(k - 1)) * 100;
            return dg < 1e-12 ? double.PositiveInfinity : Vips[k].Length / dg;
        }

        /// <summary>VIP에서 곡선까지 수직 거리 (e)</summary>
        public double MiddleOrdinate(int k)
        {
            var v = Vips[k];
            if (v.L1 <= 0 || v.L2 <= 0) return 0;
            return v.L1 * v.L2 * (Grade(k) - Grade(k - 1)) / (2 * (v.L1 + v.L2));
        }

        public double Elevation(double sta)
        {
            for (int k = 1; k < Vips.Count - 1; k++)
            {
                var v = Vips[k];
                if (v.Length <= 0) continue;
                double bvc = Bvc(k), evc = Evc(k);
                if (sta < bvc || sta > evc) continue;

                double g1 = Grade(k - 1), g2 = Grade(k), e = MiddleOrdinate(k);
                if (sta <= v.Sta)
                {
                    double x = sta - bvc;
                    return v.El - g1 * v.L1 + g1 * x + e * (x / v.L1) * (x / v.L1);
                }
                else
                {
                    double x = evc - sta;
                    return v.El + g2 * v.L2 - g2 * x + e * (x / v.L2) * (x / v.L2);
                }
            }

            int i = 0;
            while (i < Vips.Count - 2 && sta > Vips[i + 1].Sta) i++;
            return Vips[i].El + Grade(i) * (sta - Vips[i].Sta);
        }

        /// <summary>
        /// 계획선을 그릴 점 목록: 직선 구간은 양 끝만, 종곡선은 step 간격(간격의 배수 위치)과 BVC/EVC.
        /// </summary>
        public List<(double sta, double el)> Sample(double step)
        {
            var stations = new SortedSet<double> { StartSta, EndSta };
            for (int k = 1; k < Vips.Count - 1; k++)
            {
                if (Vips[k].Length <= 0) { stations.Add(Vips[k].Sta); continue; }
                double bvc = Bvc(k), evc = Evc(k);
                stations.Add(bvc);
                stations.Add(evc);
                for (double s = Math.Ceiling(bvc / step) * step; s < evc; s += step)
                    stations.Add(Math.Round(s, 6));
            }
            return stations.Where(s => s >= StartSta - 1e-9 && s <= EndSta + 1e-9)
                .Select(s => (s, Elevation(s))).ToList();
        }

        /// <summary>곡선 길이 입력값 "80" 또는 비대칭 "40,60" → (L1, L2)</summary>
        public static bool TryParseLength(string text, bool asymmetric, out double l1, out double l2)
        {
            l1 = l2 = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var parts = text.Split(new[] { ',', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            if (parts.Length >= 2 && asymmetric)
                return double.TryParse(parts[0], System.Globalization.NumberStyles.Float, ci, out l1)
                    && double.TryParse(parts[1], System.Globalization.NumberStyles.Float, ci, out l2);
            if (!double.TryParse(parts[0], System.Globalization.NumberStyles.Float, ci, out var l)) return false;
            l1 = l2 = l / 2;
            return true;
        }
    }
}

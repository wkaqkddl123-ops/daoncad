using System;
using System.Collections.Generic;
using System.Linq;

namespace DaonCad.Civil.Section
{
    /// <summary>측점별 토공량 (토적곡선 한 점)</summary>
    public sealed class MassStationData
    {
        public string StationName { get; set; } = "NO.0";
        public double Distance { get; set; }        // 누가거리 (m)
        public double CutVolume { get; set; }       // 절토량 (㎥, 앞 측점~이 측점 구간)
        public double FillVolume { get; set; }      // 성토량 (㎥)
        public double NetVolume { get; set; }       // 순토량 = 절토 − 성토 / C
        public double CumVolume { get; set; }       // 누가 토량 (㎥)
    }

    /// <summary>토적곡선 순수 계산 (AutoCAD 의존 없음 → 단위테스트)</summary>
    public static class MassMath
    {
        /// <summary>
        /// 측점 입력 → 토적곡선 점. 누가거리 순으로 정렬한다.
        /// areas=true 면 cut/fill 을 단면적(㎡)으로 보고 평균단면법((앞+뒤)/2 × 구간거리)으로 구간 토량을 낸다 (첫 측점 = 0).
        /// areas=false 면 cut/fill 이 이미 그 측점까지 구간 토량(㎥).
        /// </summary>
        public static List<MassStationData> Build(IList<(string sta, double dist, double cut, double fill)> rows, double c, bool areas)
        {
            if (!(c > 0)) c = 1;
            var src = rows.OrderBy(r => r.dist).ToList();
            var list = new List<MassStationData>();
            double cum = 0;
            for (int i = 0; i < src.Count; i++)
            {
                double cut = src[i].cut, fill = src[i].fill;
                if (areas)
                {
                    if (i == 0) { cut = 0; fill = 0; }
                    else
                    {
                        double l = src[i].dist - src[i - 1].dist;
                        cut = (src[i - 1].cut + src[i].cut) / 2 * l;
                        fill = (src[i - 1].fill + src[i].fill) / 2 * l;
                    }
                }
                double net = cut - fill / c;
                cum += net;
                list.Add(new MassStationData { StationName = src[i].sta, Distance = src[i].dist, CutVolume = cut, FillVolume = fill, NetVolume = net, CumVolume = cum });
            }
            return list;
        }

        /// <summary>누가 토량이 0 을 지나는 거리 (평형점, 선형 보간). 시작점의 0 은 빼고, 0 에 닿기만 하는 점은 한 번.</summary>
        public static List<double> BalancePoints(IList<MassStationData> list)
        {
            var r = new List<double>();
            for (int i = 1; i < list.Count; i++)
            {
                double a = list[i - 1].CumVolume, b = list[i].CumVolume;
                double da = list[i - 1].Distance, db = list[i].Distance;
                if (b == 0 && a != 0) { r.Add(db); continue; }
                if (a == 0 || b == 0) continue;
                if ((a < 0) != (b < 0)) r.Add(da + (db - da) * a / (a - b));
            }
            return r;
        }

        /// <summary>최대·최소 누가 토량과 그 거리</summary>
        public static (double max, double maxAt, double min, double minAt) Extremes(IList<MassStationData> list)
        {
            if (list.Count == 0) return (0, 0, 0, 0);
            var mx = list.OrderByDescending(x => x.CumVolume).First();
            var mn = list.OrderBy(x => x.CumVolume).First();
            return (mx.CumVolume, mx.Distance, mn.CumVolume, mn.Distance);
        }

        /// <summary>
        /// 평형점 사이 구간별 운반: 구간 안 최대 |누가 토량| = 운반 토량, 도저 거리 이하 구간은 도저, 넘으면 덤프.
        /// 반환: (시작, 끝, 운반 토량, 구간 길이, 장비)
        /// </summary>
        public static List<(double from, double to, double volume, double length, string equip)> Hauls(IList<MassStationData> list, double dozer)
        {
            var res = new List<(double, double, double, double, string)>();
            if (list.Count < 2) return res;
            var cuts = new List<double> { list[0].Distance };
            cuts.AddRange(BalancePoints(list));
            if (cuts[cuts.Count - 1] < list[list.Count - 1].Distance - 1e-9) cuts.Add(list[list.Count - 1].Distance);
            for (int k = 1; k < cuts.Count; k++)
            {
                double f = cuts[k - 1], t = cuts[k];
                var inside = list.Where(x => x.Distance >= f - 1e-9 && x.Distance <= t + 1e-9).Select(x => Math.Abs(x.CumVolume)).ToList();
                double v = inside.Count == 0 ? 0 : inside.Max();
                if (v < 1e-9) continue;
                double len = t - f;
                res.Add((f, t, v, len, len <= dozer ? "도저" : "덤프트럭"));
            }
            return res;
        }
    }
}

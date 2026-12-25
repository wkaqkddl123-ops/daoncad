using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DaonCad.Civil.Section;
using DaonCad.Core;

namespace DaonCad.Civil.Alignment
{
    /// <summary>평면 선형 정점 (bulge = 다음 정점까지 호의 볼록 정도, 0이면 직선)</summary>
    public struct AVertex
    {
        public double X, Y, Bulge;
        public AVertex(double x, double y, double bulge = 0) { X = x; Y = y; Bulge = bulge; }
        public override string ToString() => $"({X:0.###},{Y:0.###},{Bulge:0.####})";
    }

    /// <summary>IP 하나의 곡선 제원. R = 0이면 꺾인 점(곡선 없음), A1·A2 = 0이면 원곡선.</summary>
    public sealed class IpSpec
    {
        public string Name;
        public double X, Y, R, A1, A2;
        public IpSpec(double x, double y, double r = 0, double a1 = 0, double a2 = 0, string name = null)
        {
            X = x; Y = y; R = r; A1 = a1; A2 = a2; Name = name;
        }
    }

    /// <summary>IP 곡선 계산 결과 (TS=BC, SC, CS, ST=EC). 클로소이드가 없으면 TS=SC, CS=ST.</summary>
    public sealed class IpCurve
    {
        public IpSpec Ip;
        public double I;           // 교각 (라디안, 0 ~ π)
        public int Side;           // +1 좌회전, −1 우회전
        public double T1, T2;      // 접선 길이 (IP → TS, IP → ST)
        public double L1, Lc, L2;  // 클로소이드1·원곡선·클로소이드2 길이
        public (double x, double y) Ts, Sc, Cs, St, Center;
        public double Length => L1 + Lc + L2;
        /// <summary>TS부터 ST까지 그릴 정점 (마지막 정점 ST의 bulge는 0)</summary>
        public List<AVertex> Points = new List<AVertex>();
        /// <summary>시점부터 TS까지 누가거리 (Build가 채움)</summary>
        public double StaTs;
        public double StaSc => StaTs + L1;
        public double StaCs => StaTs + L1 + Lc;
        public double StaSt => StaTs + Length;
        /// <summary>외선 길이 E (IP → 곡선 가운데)</summary>
        public double External;
    }

    /// <summary>평면 선형 결과</summary>
    public sealed class HzAlignment
    {
        public List<AVertex> Vertices = new List<AVertex>();
        public List<IpCurve> Curves = new List<IpCurve>();
        public double Length;
        public List<string> Warnings = new List<string>();
    }

    /// <summary>선형 계산 (클로소이드·원곡선·IP·반지름·측점 문자) — AutoCAD 없이 검사할 수 있다</summary>
    public enum DmsStyle
    {
        [Label("도-분-초 (-)")] Dash,
        [Label("도°분'초\"")] Symbol,
    }

    public static class AlignMath
    {
        /// <summary>두 원 사이 클로소이드: 0 난형, 1 S형, 2 이중 난형(같은 방향). 원1 → 원2 순서 정점과 두 원 중심 (국부 좌표)</summary>
        public sealed class TwoCircleClothoid
        {
            public List<(double x, double y)> Points = new List<(double x, double y)>();
            public (double x, double y) C1, C2, Ip1, Ip2;
            public double A1, A2, L1, L2, Gap;
            public double CenterDistance => Math.Sqrt(Math.Pow(C2.x - C1.x, 2) + Math.Pow(C2.y - C1.y, 2));
        }

        public static TwoCircleClothoid TwoCircle(int kind, double r1, double r2, double a1, double a2, double gap = 0, double step = 1)
        {
            var res = new TwoCircleClothoid { A1 = a1, A2 = a2, Gap = gap };
            step = Math.Max(0.01, step);
            if (kind == 0)
            {
                // 난형: 한 클로소이드에서 곡률 1/큰R ~ 1/작은R 구간
                double rb = Math.Max(r1, r2), rs = Math.Min(r1, r2);
                double l0 = a1 * a1 / rb, l1 = a1 * a1 / rs;
                int n = Math.Max(2, (int)Math.Ceiling((l1 - l0) / step));
                for (int k = 0; k <= n; k++) res.Points.Add(Clothoid(a1, l0 + (l1 - l0) * k / n));
                (double x, double y) Cen(double l, double r) { var p = Clothoid(a1, l); double t = l * l / (2 * a1 * a1); return (p.x - r * Math.Sin(t), p.y + r * Math.Cos(t)); }
                var cb = Cen(l0, rb); var cs = Cen(l1, rs);
                res.L1 = l1 - l0;
                if (r1 >= r2) { res.C1 = cb; res.C2 = cs; } else { res.C1 = cs; res.C2 = cb; res.Points.Reverse(); }
                res.Ip1 = res.Points[0]; res.Ip2 = res.Points[res.Points.Count - 1];
                return res;
            }
            int sb = kind == 1 ? -1 : 1;
            double La = a1 * a1 / r1, Lb = a2 * a2 / r2, h = gap / 2;
            res.L1 = La; res.L2 = Lb;
            int na = Math.Max(2, (int)Math.Ceiling(La / step)), nb = Math.Max(2, (int)Math.Ceiling(Lb / step));
            for (int k = na; k >= 0; k--) { var p = Clothoid(a1, La * k / na); res.Points.Add((-p.x - h, sb * p.y)); }
            for (int k = 0; k <= nb; k++) { var p = Clothoid(a2, Lb * k / nb); res.Points.Add((p.x + h, p.y)); }
            var e1 = Clothoid(a1, La); double t1 = La * La / (2 * a1 * a1);
            var e2 = Clothoid(a2, Lb); double t2 = Lb * Lb / (2 * a2 * a2);
            res.C1 = (-e1.x - h + r1 * Math.Sin(t1), sb * (e1.y + r1 * Math.Cos(t1)));
            res.C2 = (e2.x + h - r2 * Math.Sin(t2), e2.y + r2 * Math.Cos(t2));
            // IP: 원 쪽 끝 접선과 원점 접선(x축)의 교점
            res.Ip1 = (-e1.x - h + e1.y / Math.Tan(Math.Max(1e-9, t1)), 0);
            res.Ip2 = (e2.x + h - e2.y / Math.Tan(Math.Max(1e-9, t2)), 0);
            return res;
        }

        /// <summary>중심 거리 d가 되는 A1 찾기 (sameA: A2=A1, 아니면 L 같음 A2=A1·√(R2/R1))</summary>
        public static double? SolveTwoCircleA(int kind, double r1, double r2, double d, bool sameA)
        {
            double A2(double a) => kind == 0 || sameA ? a : a * Math.Sqrt(r2 / r1);
            double F(double a) => TwoCircle(kind, r1, r2, a, A2(a), 0, Math.Max(0.5, a / 50)).CenterDistance - d;
            // 난형은 작은 원 쪽 접선각 ≤ π 범위 (A ≤ Rs·√(2π)), 그 밖은 나선이라 제외. 구간을 훑어 첫 부호 변화에서 이분법
            double lo = 1e-3 * Math.Min(r1, r2), top = kind == 0 ? Math.Min(r1, r2) * Math.Sqrt(2 * Math.PI) : 3 * Math.Max(r1, r2);
            double flo = F(lo), hi = double.NaN;
            for (int k = 1; k <= 200; k++)
            {
                double a = lo + (top - lo) * k / 200, fa = F(a);
                if (double.IsNaN(fa)) continue;
                if (fa * flo <= 0) { hi = a; lo = lo + (top - lo) * (k - 1) / 200; flo = F(lo); break; }
            }
            if (double.IsNaN(hi)) return null;
            for (int it = 0; it < 80; it++)
            {
                double mid = (lo + hi) / 2, fm = F(mid);
                if (fm * flo <= 0) { hi = mid; } else { lo = mid; flo = fm; }
            }
            return (lo + hi) / 2;
        }

        /// <summary>S형 두 원 위치 고정: A1·A2 그대로 두고 사이 짧은 직선 길이</summary>
        public static double? SolveGap(int kind, double r1, double r2, double a1, double a2, double d)
        {
            double F(double g) => TwoCircle(kind, r1, r2, a1, a2, g, Math.Max(0.5, a1 / 50)).CenterDistance - d;
            double lo = 0, hi = 10 * Math.Max(r1, r2) + d;
            if (F(lo) > 0 || F(hi) < 0) return null;
            for (int it = 0; it < 80; it++) { double mid = (lo + hi) / 2; if (F(mid) > 0) hi = mid; else lo = mid; }
            return (lo + hi) / 2;
        }
        /// <summary>도분초 형식: Dash = 32-15-07.5, Symbol = 32°15'07.5"</summary>
        public static string Dms(double rad, DmsStyle style)
        {
            double deg = Math.Abs(rad) * 180 / Math.PI;
            long tenths = (long)Math.Round(deg * 36000, MidpointRounding.AwayFromZero);
            long d = tenths / 36000, mm = tenths % 36000 / 600; double ss = tenths % 600 / 10.0;
            string sec = ss.ToString("00.0", System.Globalization.CultureInfo.InvariantCulture);
            return style == DmsStyle.Dash ? $"{d}-{mm:00}-{sec}" : $"{d}°{mm:00}'{sec}\"";
        }
        /// <summary>실시 설계 정체인 자동 삽입: 목록 최소~최대 사이 간격 배수를 더해 정렬</summary>
        public static List<double> WithFullChains(IEnumerable<double> list, double interval)
        {
            var l = list.ToList();
            if (l.Count == 0 || interval <= 0) return l.OrderBy(v => v).ToList();
            l.AddRange(AlignmentData.Regular(l.Min(), l.Max(), interval));
            return l.Distinct().OrderBy(v => v).ToList();
        }

        public static double MapChainage(double station, double from, double to, double length, bool reverse)
        {
            double offset = station - from;
            return to + (reverse ? length - offset : offset);
        }

        /// <summary>도면 지정: 시점에서 along 떨어진 점의 측점이 known이면 시작 거리</summary>
        public static double StartFromKnown(double known, double along) => known - along;

        /// <summary>부호: 선형 왼쪽(dot&gt;0)은 −, 오른쪽은 +</summary>
        public static int OffsetSign(double dotLeft) => dotLeft > 0 ? -1 : 1;

        /// <summary>선 순서: 평균 이격이 음수(좌측)인 선들 먼저(멀리 → 가까이), 다음 우측 선들(가까이 → 멀리)</summary>
        public static List<int> OrderLeftFirst(IList<List<double>> offsPerLine) =>
            Enumerable.Range(0, offsPerLine.Count)
                .OrderBy(j => offsPerLine[j].Count == 0 ? double.MaxValue : offsPerLine[j].Average()).ToList();

        /// <summary>수평 선 정점: 중심 0과 이격 거리들, 작은 값부터</summary>
        public static List<double> HorizontalVertices(IEnumerable<double> offs) =>
            offs.Append(0).Distinct().OrderBy(x => x).ToList();

        private const double Eps = 1e-9;

        // ── 클로소이드 ───────────────────────────────────────

        /// <summary>
        /// 클로소이드 국부 좌표 (시점 원점, x = 접선 방향, y = 곡선 안쪽). A² = R·L, 접선각 τ = l²/(2A²).
        /// 급수 x = l − l⁵/(40A⁴) + l⁹/(3456A⁸) − …, y = l³/(6A²) − l⁷/(336A⁶) + l¹¹/(42240A¹⁰) − …
        /// </summary>
        public static (double x, double y) Clothoid(double a, double l)
        {
            if (a <= 0 || l <= 0) return (Math.Max(0, l), 0);
            // τ가 크면 급수가 늦게 모이므로 항을 넉넉히: x = Σ (−1)^n l^(4n+1) / ((4n+1)(2n)! (2A²)^(2n)), y = Σ (−1)^n l^(4n+3) / ((4n+3)(2n+1)! (2A²)^(2n+1))
            double t = l * l / (2 * a * a);
            double x = 0, y = 0, term = 1; // term = t^k / k!
            for (int k = 0; k < 40; k++)
            {
                if (k > 0) term *= t / k;
                double sign = (k / 2) % 2 == 0 ? 1 : -1;
                double v = sign * term / (2 * k + 1);
                if (k % 2 == 0) x += v; else y += v;
                if (Math.Abs(term) < 1e-17) break;
            }
            return (l * x, l * y);
        }

        /// <summary>클로소이드 끝에서 원의 이정량 ΔR(p)과 원 중심 접선 방향 거리 xm (TS부터)</summary>
        public static (double dR, double xm) Shift(double a, double r)
        {
            if (a <= 0 || r <= 0) return (0, 0);
            double l = a * a / r, tau = l / (2 * r);
            var (x, y) = Clothoid(a, l);
            return (y - r * (1 - Math.Cos(tau)), x - r * Math.Sin(tau));
        }

        /// <summary>직선과 원 사이 기본형 클로소이드: 원 중심이 직선에서 dist만큼 떨어져 있을 때 A (못 찾으면 null)</summary>
        public static double? FindA(double r, double dist)
        {
            double p = dist - r;
            if (r <= 0 || p <= 1e-9) return null;
            // ΔR(L)은 L에 대해 늘어나므로 이분법 (L ≤ πR: τ ≤ 90°)
            double lo = 1e-6, hi = Math.PI * r;
            if (Shift(Math.Sqrt(r * hi), r).dR < p) return null;
            for (int i = 0; i < 200; i++)
            {
                double mid = (lo + hi) / 2;
                if (Shift(Math.Sqrt(r * mid), r).dR < p) lo = mid; else hi = mid;
            }
            return Math.Sqrt(r * (lo + hi) / 2);
        }

        /// <summary>1:N:1 기본형: 교각 I, 반지름 R, 원곡선 비율 N → A (L = I·R / (1+N))</summary>
        public static double AForRatio(double i, double r, double n) => Math.Sqrt(r * i * r / (1 + Math.Max(0, n)));

        /// <summary>정수 맞춤: step 단위 가장 가까운 값 (step ≤ 0이면 그대로)</summary>
        public static double RoundTo(double v, double step) => step > 0 ? Math.Round(v / step, MidpointRounding.AwayFromZero) * step : v;

        // ── IP 곡선 ─────────────────────────────────────────

        private static (double x, double y) Unit(double dx, double dy)
        {
            double l = Math.Sqrt(dx * dx + dy * dy);
            return l < 1e-15 ? (1, 0) : (dx / l, dy / l);
        }

        /// <summary>
        /// 앞 점(prev) → IP → 뒤 점(next) 방향으로 IP 곡선을 계산한다. step = 클로소이드 계산 간격.
        /// 비대칭 접선 길이: T1 = xm1 + (R+ΔR2)/sin I − (R+ΔR1)/tan I, T2 = xm2 + (R+ΔR1)/sin I − (R+ΔR2)/tan I
        /// </summary>
        public static IpCurve Curve((double x, double y) prev, IpSpec ip, (double x, double y) next, double step = 1)
        {
            var u1 = Unit(ip.X - prev.x, ip.Y - prev.y);
            var u2 = Unit(next.x - ip.X, next.y - ip.Y);
            double cross = u1.x * u2.y - u1.y * u2.x, dot = u1.x * u2.x + u1.y * u2.y;
            var c = new IpCurve { Ip = ip, I = Math.Atan2(Math.Abs(cross), dot), Side = cross >= 0 ? 1 : -1 };
            var pIp = (ip.X, ip.Y);
            if (ip.R <= 0 || c.I < 1e-9)
            {
                c.Ts = c.Sc = c.Cs = c.St = pIp;
                c.Points.Add(new AVertex(ip.X, ip.Y));
                return c;
            }
            double r = ip.R, i = c.I;
            if (Math.PI - i < 1e-9) throw new ArgumentException("진행 방향이 반전되는 IP에는 곡선을 넣을 수 없습니다.");
            var s1 = Shift(ip.A1, r);
            var s2 = Shift(ip.A2, r);
            c.L1 = ip.A1 > 0 ? ip.A1 * ip.A1 / r : 0;
            c.L2 = ip.A2 > 0 ? ip.A2 * ip.A2 / r : 0;
            double tau1 = c.L1 / (2 * r), tau2 = c.L2 / (2 * r);
            double circAng = i - tau1 - tau2;
            if (circAng < -1e-9) throw new ArgumentException($"IP {ip.Name}: 교각이 작아 클로소이드를 넣을 수 없습니다 (τ1+τ2 > I).");
            circAng = Math.Max(0, circAng);
            c.Lc = r * circAng;
            c.T1 = s1.xm + (r + s2.dR) / Math.Sin(i) - (r + s1.dR) / Math.Tan(i);
            c.T2 = s2.xm + (r + s1.dR) / Math.Sin(i) - (r + s2.dR) / Math.Tan(i);
            int side = c.Side;
            var n1 = (-u1.y * side, u1.x * side); // 곡선 안쪽 법선
            var n2 = (-u2.y * side, u2.x * side);
            c.Ts = (ip.X - u1.x * c.T1, ip.Y - u1.y * c.T1);
            c.St = (ip.X + u2.x * c.T2, ip.Y + u2.y * c.T2);
            // 원 중심: TS에서 접선으로 xm1, 안쪽으로 R+ΔR1
            c.Center = (c.Ts.x + u1.x * s1.xm + n1.Item1 * (r + s1.dR), c.Ts.y + u1.y * s1.xm + n1.Item2 * (r + s1.dR));
            if (ip.A1 <= 0) c.Center = (c.Ts.x + n1.Item1 * r, c.Ts.y + n1.Item2 * r);

            (double x, double y) Local((double x, double y) o, (double x, double y) u, (double, double) n, (double x, double y) q) =>
                (o.x + u.x * q.x + n.Item1 * q.y, o.y + u.y * q.x + n.Item2 * q.y);

            // 클로소이드 1 (TS → SC)
            if (c.L1 > 0)
            {
                int k = Math.Max(2, (int)Math.Ceiling(c.L1 / Math.Max(0.01, step)));
                for (int j = 0; j < k; j++)
                {
                    var q = Local(c.Ts, u1, n1, Clothoid(ip.A1, c.L1 * j / k));
                    c.Points.Add(new AVertex(q.x, q.y));
                }
                c.Sc = Local(c.Ts, u1, n1, Clothoid(ip.A1, c.L1));
            }
            else c.Sc = c.Ts;
            // 클로소이드 2는 ST에서 거꾸로
            var m2 = (-u2.x, -u2.y);
            if (c.L2 > 0) c.Cs = Local(c.St, m2, (n2.Item1, n2.Item2), Clothoid(ip.A2, c.L2));
            else c.Cs = c.St;
            // 원곡선 (SC → CS): bulge = tan(θ/4), 좌회전이면 +
            c.Points.Add(new AVertex(c.Sc.x, c.Sc.y, circAng > 1e-12 ? side * Math.Tan(circAng / 4) : 0));
            if (c.L2 > 0)
            {
                c.Points.Add(new AVertex(c.Cs.x, c.Cs.y));
                int k = Math.Max(2, (int)Math.Ceiling(c.L2 / Math.Max(0.01, step)));
                for (int j = k - 1; j > 0; j--)
                {
                    var q = Local(c.St, m2, (n2.Item1, n2.Item2), Clothoid(ip.A2, c.L2 * j / k));
                    c.Points.Add(new AVertex(q.x, q.y));
                }
            }
            c.Points.Add(new AVertex(c.St.x, c.St.y));
            // 같은 점 겹침 정리 (원곡선 길이 0 등)
            for (int j = c.Points.Count - 1; j > 0; j--)
                if (Math.Abs(c.Points[j].X - c.Points[j - 1].X) + Math.Abs(c.Points[j].Y - c.Points[j - 1].Y) < 1e-9)
                {
                    var keep = c.Points[j - 1];
                    keep.Bulge = c.Points[j].Bulge;
                    c.Points[j - 1] = keep;
                    c.Points.RemoveAt(j);
                }
            double dc = Math.Sqrt(Math.Pow(ip.X - c.Center.x, 2) + Math.Pow(ip.Y - c.Center.y, 2));
            c.External = dc - r;
            return c;
        }

        /// <summary>BP, IP…, EP 목록으로 선형 정점을 만든다 (첫·끝 R은 무시). 접선이 겹치면 경고를 넣는다.</summary>
        public static HzAlignment Build(IList<IpSpec> ips, double step = 1)
        {
            var a = new HzAlignment();
            if (ips.Count < 2) throw new ArgumentException("BP, EP 두 점 이상이 필요합니다.");
            for (int i = 0; i < ips.Count; i++)
            {
                var ip = ips[i];
                if (!AlignmentData.Finite(ip.X) || !AlignmentData.Finite(ip.Y) || !AlignmentData.Finite(ip.R)
                    || !AlignmentData.Finite(ip.A1) || !AlignmentData.Finite(ip.A2) || ip.R < 0 || ip.A1 < 0 || ip.A2 < 0)
                    throw new ArgumentException($"{i + 1}번째 IP의 좌표와 곡선 제원을 확인하세요.");
                if (i > 0 && Math.Abs(ip.X - ips[i - 1].X) + Math.Abs(ip.Y - ips[i - 1].Y) < 1e-9)
                    throw new ArgumentException($"{i}번째와 {i + 1}번째 점의 좌표가 같습니다.");
            }
            a.Vertices.Add(new AVertex(ips[0].X, ips[0].Y));
            for (int k = 1; k + 1 < ips.Count; k++)
            {
                var c = Curve((ips[k - 1].X, ips[k - 1].Y), ips[k], (ips[k + 1].X, ips[k + 1].Y), step);
                a.Curves.Add(c);
                a.Vertices.AddRange(c.Points);
            }
            var last = ips[ips.Count - 1];
            a.Vertices.Add(new AVertex(last.X, last.Y));
            for (int j = a.Vertices.Count - 1; j > 0; j--)
                if (Math.Abs(a.Vertices[j].X - a.Vertices[j - 1].X) + Math.Abs(a.Vertices[j].Y - a.Vertices[j - 1].Y) < 1e-9)
                {
                    // 길이 0 구간: 뒤 정점의 bulge(다음 구간)를 앞 정점이 이어받는다
                    var keep = a.Vertices[j - 1];
                    keep.Bulge = a.Vertices[j].Bulge;
                    a.Vertices[j - 1] = keep;
                    a.Vertices.RemoveAt(j);
                }

            // 접선 겹침 검사 + 누가거리
            for (int k = 0; k < a.Curves.Count; k++)
            {
                var ip0 = ips[k];
                var c = a.Curves[k];
                double seg = Math.Sqrt(Math.Pow(c.Ip.X - ip0.X, 2) + Math.Pow(c.Ip.Y - ip0.Y, 2));
                double need = c.T1 + (k > 0 ? a.Curves[k - 1].T2 : 0);
                if (need > seg + 1e-6) a.Warnings.Add($"{c.Ip.Name ?? "IP" + (k + 1)}: 접선 길이 합 {need:0.000}m가 IP 간격 {seg:0.000}m보다 깁니다.");
            }
            var beforeEnd = ips[ips.Count - 2];
            double tail = Math.Sqrt(Math.Pow(last.X - beforeEnd.X, 2) + Math.Pow(last.Y - beforeEnd.Y, 2));
            if (a.Curves.Count > 0 && a.Curves.Last().T2 > tail + 1e-6)
                a.Warnings.Add($"EP: 마지막 접선 길이가 종점까지 거리 {tail:0.000}m보다 깁니다.");
            double acc = 0;
            var prev = (ips[0].X, ips[0].Y);
            foreach (var c in a.Curves)
            {
                acc += Math.Sqrt(Math.Pow(c.Ts.x - prev.Item1, 2) + Math.Pow(c.Ts.y - prev.Item2, 2));
                c.StaTs = acc;
                acc += c.Length;
                prev = c.St;
            }
            // 곡선 근사 폴리선의 현 길이 대신 완화곡선 이론장을 누적한다.
            a.Length = acc + Math.Sqrt(Math.Pow(last.X - prev.Item1, 2) + Math.Pow(last.Y - prev.Item2, 2));
            return a;
        }

        /// <summary>정점 목록 길이 (호 포함)</summary>
        public static double Length(IList<AVertex> v)
        {
            double sum = 0;
            for (int i = 0; i + 1 < v.Count; i++)
            {
                double ch = Math.Sqrt(Math.Pow(v[i + 1].X - v[i].X, 2) + Math.Pow(v[i + 1].Y - v[i].Y, 2));
                double b = v[i].Bulge;
                if (Math.Abs(b) < 1e-12) { sum += ch; continue; }
                double th = 4 * Math.Atan(Math.Abs(b));
                sum += ch / (2 * Math.Sin(th / 2)) * th;
            }
            return sum;
        }

        // ── 원곡선 선형에서 IP 찾기 ─────────────────────

        /// <summary>
        /// 직선+원곡선 폴리선 정점 → BP, IP(R)…, EP. 호마다 IP 하나(호 양 끝 접선의 교점), 호 없이 꺾인 점은 R = 0 IP.
        /// splitDeg 이상 중심각의 호는 둘로 나눠 IP 두 개. minGap 미만의 짧은 직선 꺾임은 건너뛴다.
        /// </summary>
        public static List<IpSpec> FindIps(IList<AVertex> v, double splitDeg = 160, double minGap = 2)
        {
            var list = new List<IpSpec>();
            if (v.Count < 2) return list;
            list.Add(new IpSpec(v[0].X, v[0].Y, 0, 0, 0, "BP"));
            (double x, double y)? lastDir = null;
            for (int i = 0; i + 1 < v.Count; i++)
            {
                double x0 = v[i].X, y0 = v[i].Y, x1 = v[i + 1].X, y1 = v[i + 1].Y;
                double ch = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
                if (ch < 1e-9) continue;
                double b = v[i].Bulge;
                if (Math.Abs(b) < 1e-9)
                {
                    var d = Unit(x1 - x0, y1 - y0);
                    if (lastDir.HasValue && i > 0 && Math.Abs(v[i - 1].Bulge) < 1e-9)
                    {
                        double cr = lastDir.Value.x * d.y - lastDir.Value.y * d.x;
                        double prevLen = Math.Sqrt(Math.Pow(x0 - v[i - 1].X, 2) + Math.Pow(y0 - v[i - 1].Y, 2));
                        if (Math.Abs(cr) > 1e-7 && (minGap <= 0 || (prevLen >= minGap && ch >= minGap)))
                            list.Add(new IpSpec(x0, y0));
                    }
                    lastDir = d;
                    continue;
                }
                double th = 4 * Math.Atan(b); // 부호 있음 (+ 좌회전)
                double r = ch / (2 * Math.Sin(Math.Abs(th) / 2));
                var chordDir = Unit(x1 - x0, y1 - y0);
                // 시작 접선 = 현 방향을 −θ/2 회전
                double a0 = Math.Atan2(chordDir.y, chordDir.x) - th / 2;
                int parts = Math.Abs(th) * 180 / Math.PI >= splitDeg ? 2 : 1;
                double sub = th / parts, ang = a0;
                double px = x0, py = y0;
                for (int k = 0; k < parts; k++)
                {
                    double t = r * Math.Tan(Math.Abs(sub) / 2);
                    list.Add(new IpSpec(px + Math.Cos(ang) * t, py + Math.Sin(ang) * t, r));
                    // 다음 부분 시작점: 현 길이 2R sin(sub/2), 방향 ang + sub/2
                    double c2 = 2 * r * Math.Sin(Math.Abs(sub) / 2);
                    px += Math.Cos(ang + sub / 2) * c2;
                    py += Math.Sin(ang + sub / 2) * c2;
                    ang += sub;
                }
                lastDir = (Math.Cos(ang), Math.Sin(ang));
            }
            var e = v[v.Count - 1];
            list.Add(new IpSpec(e.X, e.Y, 0, 0, 0, "EP"));
            for (int k = 1; k + 1 < list.Count; k++) list[k].Name = "IP" + k;
            return list;
        }

        // ── 원곡선 반지름 찾기 ──────────────────────────

        /// <summary>
        /// 시점 쪽 접선 위 점 s, IP, 종점 쪽 접선 위 점 e, 곡선이 지나갈 점 p → (R, 곡선 길이). 못 찾으면 null.
        /// 중심은 IP 내각의 이등분선 위: |p − (IP + d·b)| = d·sin(φ/2) 를 d에 대해 푼다.
        /// </summary>
        public static (double r, double cl)? RadiusThrough((double x, double y) s, (double x, double y) ip, (double x, double y) e, (double x, double y) p)
        {
            var ua = Unit(s.x - ip.x, s.y - ip.y);
            var ub = Unit(e.x - ip.x, e.y - ip.y);
            double phi = Math.Acos(Math.Max(-1, Math.Min(1, ua.x * ub.x + ua.y * ub.y)));
            if (phi < 1e-6 || Math.PI - phi < 1e-6) return null;
            var b = Unit(ua.x + ub.x, ua.y + ub.y);
            double sh = Math.Sin(phi / 2), co = Math.Cos(phi / 2);
            double wx = p.x - ip.x, wy = p.y - ip.y, wb = wx * b.x + wy * b.y, ww = wx * wx + wy * wy;
            // d²cos²(φ/2) − 2d(w·b) + |w|² = 0
            double qa = co * co, qb = -2 * wb, disc = qb * qb - 4 * qa * ww;
            if (disc < 0) return null;
            double i = Math.PI - phi;
            double? best = null;
            foreach (var d in new[] { (-qb - Math.Sqrt(disc)) / (2 * qa), (-qb + Math.Sqrt(disc)) / (2 * qa) })
            {
                if (d <= 0) continue;
                double r = d * sh, cx = ip.x + b.x * d, cy = ip.y + b.y * d;
                // p가 두 접점 사이 호(IP 쪽) 위인지: 중심에서 IP 방향과의 각이 I/2 이하
                double vx = (p.x - cx) / r, vy = (p.y - cy) / r;
                double cosAng = vx * -b.x + vy * -b.y;
                if (cosAng >= Math.Cos(i / 2) - 1e-9) { best = r; break; }
            }
            if (best == null) return null;
            return (best.Value, best.Value * i);
        }

        // ── 측점 문자 ───────────────────────────────────────

        /// <summary>
        /// 측점 문자. keepZeros: 0+020 (해제 0+20), kmOnly: 1km 단위가 아니면 m 부분만 ("200"), dropPlusZero: NO 0+0 → NO 0.
        /// prefix는 그대로 앞에 붙인다 (kmOnly면 km 단위에만).
        /// </summary>
        public static string StaText(double dist, StationKind kind, double noInterval, int decimals, string prefix = "",
            bool keepZeros = true, bool kmOnly = false, bool dropPlusZero = false)
        {
            var ci = CultureInfo.InvariantCulture;
            prefix = prefix ?? "";
            decimals = Math.Min(12, Math.Max(0, decimals));
            double scale = Math.Pow(10, decimals);
            dist = Math.Round(dist * scale, MidpointRounding.AwayFromZero) / scale;
            string sign = dist < -1e-9 ? "-" : "";
            dist = Math.Abs(dist);
            string dec = decimals > 0 ? "." + new string('0', decimals) : "";
            if (kind == StationKind.Sta)
            {
                double km = Math.Floor(dist / 1000 + 1e-9);
                double m = Math.Max(0, dist - km * 1000);
                string ms = m.ToString((keepZeros ? "000" : "0") + dec, ci);
                bool isKm = m < 0.5 / scale;
                if (kmOnly && !isKm) return sign + ms;
                return prefix + sign + km.ToString("0", ci) + "+" + ms;
            }
            double iv = noInterval > 0 ? noInterval : 20;
            double n = Math.Floor(dist / iv + 1e-9);
            double rem = Math.Max(0, dist - n * iv);
            string head = prefix + sign + n.ToString("0", ci);
            if (rem < 0.5 / scale && dropPlusZero) return head;
            return head + "+" + rem.ToString("0" + dec, ci);
        }

        /// <summary>문자 속 측점 ("STA.1+234.5", "NO.3+10", "1234.5") → 누가거리</summary>
        public static double? ParseStaText(string text, StationKind kind, double noInterval)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var m = System.Text.RegularExpressions.Regex.Match(text.ToUpperInvariant(), @"(STA|NO)?\s*\.?\s*(-?\d+(?:\.\d+)?)\s*\+\s*(\d+(?:\.\d+)?)");
            if (m.Success)
            {
                var k = m.Groups[1].Value == "NO" ? StationKind.No : m.Groups[1].Value == "STA" ? StationKind.Sta : kind;
                return Station.Parse(m.Groups[2].Value + "+" + m.Groups[3].Value, k, noInterval);
            }
            if (text.Contains("+")) return null;
            var no = System.Text.RegularExpressions.Regex.Match(text.ToUpperInvariant(), @"NO\s*\.?\s*(-?\d+(?:\.\d+)?)");
            if (no.Success) return double.Parse(no.Groups[1].Value, CultureInfo.InvariantCulture) * (noInterval > 0 ? noInterval : 20);
            return SectionMath.LastNumber(text.Replace(",", ""));
        }

        /// <summary>거리 문자 → 측점 문자 (toStation) 또는 측점 문자 → 거리 문자. 숫자를 못 읽으면 null.</summary>
        public static string NumSta(string src, bool toStation, StationKind kind, double noInterval, int decimals, string prefix, string suffix)
        {
            if (string.IsNullOrWhiteSpace(src)) return null;
            if (toStation)
            {
                var v = SectionMath.LastNumber(src.Replace(",", ""));
                return v.HasValue ? StaText(v.Value, kind, noInterval, decimals, prefix, true, false, true) + suffix : null;
            }
            var d = ParseStaText(src, kind, noInterval);
            return d.HasValue ? prefix + d.Value.ToString("F" + Math.Max(0, decimals), CultureInfo.InvariantCulture) + suffix : null;
        }

        /// <summary>측점별 값 표에서 sta 위치 값을 선형 보간 (범위 밖은 끝 값). 빈 값은 양옆 값이 있을 때만.</summary>
        public static double?[] InterpolateRow(IList<(double sta, double?[] vals)> rows, double sta)
        {
            var sorted = rows.OrderBy(r => r.sta).ToList();
            int n = sorted.Count == 0 ? 0 : sorted.Max(r => r.vals.Length);
            var res = new double?[n];
            for (int j = 0; j < n; j++)
            {
                var col = sorted.Where(r => j < r.vals.Length && r.vals[j].HasValue).Select(r => (r.sta, v: r.vals[j].Value)).ToList();
                if (col.Count == 0) continue;
                if (sta <= col[0].sta) { res[j] = col[0].v; continue; }
                if (sta >= col[col.Count - 1].sta) { res[j] = col[col.Count - 1].v; continue; }
                for (int i = 0; i + 1 < col.Count; i++)
                    if (sta <= col[i + 1].sta)
                    {
                        double span = col[i + 1].sta - col[i].sta;
                        res[j] = span < 1e-12 ? col[i].v : col[i].v + (col[i + 1].v - col[i].v) * (sta - col[i].sta) / span;
                        break;
                    }
            }
            return res;
        }

        /// <summary>간격의 배수인가 (간격 ≤ 0이면 false)</summary>
        public static bool IsMultiple(double v, double step) =>
            step > 0 && Math.Abs(v / step - Math.Round(v / step)) * step < 1e-6;

        /// <summary>천 단위 쉼표</summary>
        public static string Thousands(double v, int decimals, bool comma) =>
            v.ToString((comma ? "#,##0" : "0") + (decimals > 0 ? "." + new string('0', decimals) : ""), CultureInfo.InvariantCulture);
    }

    /// <summary>EL 계산 (상대 EL·경사·평면 경사·보간·EL 문자 증감)</summary>
    public static class ElMath
    {
        /// <summary>도면 Y 차이 → 실제 높이 차 (축척 1000 = 도면 1이 1m)</summary>
        public static double Rel(double baseEl, double baseY, double y, double scale) => baseEl + (y - baseY) * scale / 1000.0;

        /// <summary>찾는 EL의 도면 Y</summary>
        public static double YOf(double baseEl, double baseY, double el, double scale) => baseY + (el - baseEl) * 1000.0 / scale;

        /// <summary>
        /// 경사 입력: "100" = 1:100 (0.01), "2*" = 2% (0.02), "-100" 하향. percentMode면 숫자만으로 % 입력.
        /// 0이나 잘못된 값이면 null.
        /// </summary>
        public static double? ParseSlope(string s, bool percentMode = false)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = s.Trim().Replace("%", "*");
            bool pct = s.EndsWith("*") || percentMode;
            s = s.TrimEnd('*').Trim();
            if (s.StartsWith("1:") || s.StartsWith("1/")) s = s.Substring(2);
            else if (s.StartsWith("-1:") || s.StartsWith("-1/")) s = "-" + s.Substring(3);
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || Math.Abs(v) < 1e-12) return null;
            return pct ? v / 100.0 : 1.0 / v;
        }

        /// <summary>평면 경사: 기준점 b에서 횡 방향 단위벡터 u(gx 경사), 종 방향 = u를 왼쪽으로 90° 돌린 방향(gy 경사)</summary>
        public static double Plane(double baseEl, (double x, double y) b, (double x, double y) u, double gx, double gy, (double x, double y) p, double scale = 1000)
        {
            double dx = (p.x - b.x) * scale / 1000.0, dy = (p.y - b.y) * scale / 1000.0;
            double across = dx * u.x + dy * u.y, along = -dx * u.y + dy * u.x;
            return baseEl + across * gx + along * gy;
        }

        /// <summary>두 점(Z) 사이 직선 위로 투영한 t (0~1 밖도 가능)</summary>
        public static double T((double x, double y) a, (double x, double y) b, (double x, double y) p)
        {
            double dx = b.x - a.x, dy = b.y - a.y, l2 = dx * dx + dy * dy;
            return l2 < 1e-18 ? 0 : ((p.x - a.x) * dx + (p.y - a.y) * dy) / l2;
        }

        /// <summary>z1~z2 사이 정수 EL (끝 제외)과 그 위치 t</summary>
        public static List<(double el, double t)> IntegerEls(double z1, double z2, double step = 1)
        {
            var r = new List<(double, double)>();
            if (Math.Abs(z2 - z1) < 1e-12 || step <= 0) return r;
            double lo = Math.Min(z1, z2), hi = Math.Max(z1, z2);
            for (double e = Math.Floor(lo / step + 1) * step; e < hi - 1e-9; e += step)
                if (e > lo + 1e-9) r.Add((Math.Round(e, 9), (e - z1) / (z2 - z1)));
            return r;
        }

        /// <summary>거리 비례 Z 보간: ds = 각 정점 누가거리, 처음·끝 Z로 가운데를 채운다</summary>
        public static double[] Interpolate(IList<double> ds, double z0, double z1)
        {
            var r = new double[ds.Count];
            double total = ds[ds.Count - 1] - ds[0];
            for (int i = 0; i < ds.Count; i++) r[i] = total < 1e-12 ? z0 : z0 + (z1 - z0) * (ds[i] - ds[0]) / total;
            return r;
        }

        private static readonly System.Text.RegularExpressions.Regex NumRx =
            new System.Text.RegularExpressions.Regex(@"(\(\s*[+\-±]\s*\)|[+\-±])?\s*(\d+(?:\.\d+)?)(?!.*\d)", System.Text.RegularExpressions.RegexOptions.Singleline);

        /// <summary>
        /// 문자 속 마지막 숫자에 delta를 더해 바꾼다. 부호 모양("(+)", "+", "±")과 소수 자리(자동이면 원래 자리)를 유지한다.
        /// zeroPm: 결과가 0이면 ±. 숫자가 없으면 null.
        /// </summary>
        public static string ShiftText(string text, double delta, int? fixedDecimals = null, bool zeroPm = false)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var m = NumRx.Match(text);
            if (!m.Success) return null;
            string sign = m.Groups[1].Value.Replace(" ", "");
            string num = m.Groups[2].Value;
            int dec = num.Contains(".") ? num.Length - num.IndexOf('.') - 1 : 0;
            if (fixedDecimals.HasValue) dec = fixedDecimals.Value;
            double v = double.Parse(num, CultureInfo.InvariantCulture);
            if (sign.Contains("-")) v = -v;
            double nv = Math.Round(v + delta, dec);
            bool paren = sign.StartsWith("(");
            bool explicitPlus = sign.Contains("+") || sign.Contains("±");
            string body = Math.Abs(nv).ToString("0" + (dec > 0 ? "." + new string('0', dec) : ""), CultureInfo.InvariantCulture);
            string ns;
            if (Math.Abs(nv) < 0.5 * Math.Pow(10, -dec))
                ns = zeroPm ? (paren ? "(±)" : "±") : paren ? "(+)" : explicitPlus ? "+" : "";
            else if (nv < 0) ns = paren ? "(-)" : "-";
            else ns = paren ? "(+)" : explicitPlus ? "+" : "";
            return text.Substring(0, m.Index) + ns + body + text.Substring(m.Index + m.Length);
        }
    }

    /// <summary>사면 표시 (계획 사면·앞성토·자연 사면) 위치 계산</summary>
    public static class SlopeMath
    {
        /// <summary>
        /// 길이 len 구간에 주 표시 간격 main, 사이 보조 개수 sub → (거리, 주 표시인가). 끝 점은 forceEnd면 넣는다.
        /// </summary>
        public static List<(double d, bool main)> Marks(double len, double main, int sub, bool forceEnd)
        {
            var r = new List<(double, bool)>();
            if (len <= 0 || main <= 0) return r;
            double step = main / (Math.Max(0, sub) + 1);
            int n = (int)Math.Floor(len / step + 1e-9);
            for (int i = 0; i <= n; i++) r.Add((i * step, i % (sub + 1) == 0));
            if (forceEnd && len - n * step > step * 0.05) r.Add((len, true));
            return r;
        }

        /// <summary>등분: 주 표시 mainCount개(양 끝 제외), 그 사이 보조 sub개. ends면 양 끝도 주 표시.</summary>
        public static List<(double t, bool main)> Divide(int mainCount, int sub, bool ends)
        {
            var r = new List<(double, bool)>();
            int seg = Math.Max(0, mainCount) + 1, per = Math.Max(0, sub) + 1, total = seg * per;
            for (int i = 0; i <= total; i++)
            {
                if (!ends && (i == 0 || i == total)) continue;
                r.Add(((double)i / total, i % per == 0));
            }
            return r;
        }
    }
}

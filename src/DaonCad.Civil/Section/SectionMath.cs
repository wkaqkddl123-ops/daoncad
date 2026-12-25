using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace DaonCad.Civil.Section
{
    /// <summary>지형 선분 (Z 값이 있는 선·폴리선·3D폴리선·3D면 모서리 한 토막)</summary>
    public struct Seg3
    {
        public double X1, Y1, Z1, X2, Y2, Z2;
        public Seg3(double x1, double y1, double z1, double x2, double y2, double z2)
        { X1 = x1; Y1 = y1; Z1 = z1; X2 = x2; Y2 = y2; Z2 = z2; }
    }

    /// <summary>선형·횡단선 시·종점이 지형과 만나지 않을 때</summary>
    public enum EndMode
    {
        [Core.Label("전, 후 점을 연장해 높이 계산")] Extend,
        [Core.Label("전, 후 점과 같은 높이")] Flat,
        [Core.Label("교차점까지만")] None,
    }

    /// <summary>
    /// 종·횡단 추출 계산 (AutoCAD 형식 없음 — 단위 검사 가능).
    /// 경로(평면 폴리선)와 지형 선분이 만나는 점의 (경로 거리, Z)를 모아 지반선을 만든다.
    /// </summary>
    public static class SectionMath
    {
        private const double Eps = 1e-9;

        /// <summary>경로 꼭짓점 사이 누가 거리</summary>
        public static double[] Chainage(IList<(double x, double y)> path)
        {
            var d = new double[path.Count];
            for (int i = 1; i < path.Count; i++)
                d[i] = d[i - 1] + Math.Sqrt(Sq(path[i].x - path[i - 1].x) + Sq(path[i].y - path[i - 1].y));
            return d;
        }

        /// <summary>경로와 지형 선분의 교차점 (거리 순, 같은 자리 교차는 평균 Z 하나로)</summary>
        public static List<(double d, double z)> Cut(IList<(double x, double y)> path, IEnumerable<Seg3> segs,
            bool excludeZero = true, bool excludeNegative = true)
        {
            var hits = new List<(double d, double z)>();
            if (path.Count < 2) return hits;
            var ch = Chainage(path);
            double minX = path.Min(p => p.x), maxX = path.Max(p => p.x), minY = path.Min(p => p.y), maxY = path.Max(p => p.y);
            foreach (var s in segs)
            {
                if (excludeZero && (Math.Abs(s.Z1) < Eps || Math.Abs(s.Z2) < Eps)) continue;
                if (excludeNegative && (s.Z1 < 0 || s.Z2 < 0)) continue;
                if (Math.Max(s.X1, s.X2) < minX - Eps || Math.Min(s.X1, s.X2) > maxX + Eps ||
                    Math.Max(s.Y1, s.Y2) < minY - Eps || Math.Min(s.Y1, s.Y2) > maxY + Eps) continue;
                for (int i = 0; i + 1 < path.Count; i++)
                {
                    var (ax, ay) = path[i];
                    var (bx, by) = path[i + 1];
                    if (!Intersect(ax, ay, bx, by, s.X1, s.Y1, s.X2, s.Y2, out var t, out var u)) continue;
                    hits.Add((ch[i] + t * (ch[i + 1] - ch[i]), s.Z1 + u * (s.Z2 - s.Z1)));
                }
            }
            return Merge(hits, 1e-6);
        }

        /// <summary>두 선분 교차 (평행·겹침은 제외). t는 첫 선분, u는 둘째 선분 비율.</summary>
        public static bool Intersect(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy, out double t, out double u)
        {
            double rx = bx - ax, ry = by - ay, sx = dx - cx, sy = dy - cy;
            double den = rx * sy - ry * sx;
            t = u = 0;
            double scale = Math.Sqrt((rx * rx + ry * ry) * (sx * sx + sy * sy));
            if (scale < Eps || Math.Abs(den) < 1e-12 * scale) return false;
            double qx = cx - ax, qy = cy - ay;
            t = (qx * sy - qy * sx) / den;
            u = (qx * ry - qy * rx) / den;
            const double tol = 1e-9;
            return t >= -tol && t <= 1 + tol && u >= -tol && u <= 1 + tol;
        }

        /// <summary>거리 순으로 정렬하고 tol 안의 점은 하나로 (Z 평균)</summary>
        public static List<(double d, double z)> Merge(List<(double d, double z)> pts, double tol)
        {
            var sorted = pts.OrderBy(p => p.d).ToList();
            var r = new List<(double d, double z)>();
            int i = 0;
            while (i < sorted.Count)
            {
                int j = i;
                double sz = 0;
                while (j < sorted.Count && sorted[j].d - sorted[i].d <= tol) { sz += sorted[j].z; j++; }
                r.Add((sorted[i].d, sz / (j - i)));
                i = j;
            }
            return r;
        }

        /// <summary>
        /// 정점 정리: 이전에 남긴 점과 거리·높이 차이가 모두 지정 값 이하이면 지우고, 같은 높이가 이어지면 가운데 점을 지운다.
        /// 처음·끝 점은 남긴다.
        /// </summary>
        public static List<(double d, double z)> Thin(IList<(double d, double z)> pts, double minDist, double minDz, bool dropSameZ)
        {
            var r = new List<(double d, double z)>();
            for (int i = 0; i < pts.Count; i++)
            {
                bool last = i == pts.Count - 1;
                if (r.Count > 0 && !last)
                {
                    var p = r[r.Count - 1];
                    if ((minDist > 0 || minDz > 0) && pts[i].d - p.d <= minDist && Math.Abs(pts[i].z - p.z) <= minDz) continue;
                    if (dropSameZ && Math.Abs(pts[i].z - p.z) < 1e-9 && Math.Abs(pts[i + 1].z - pts[i].z) < 1e-9) continue;
                }
                if (last && r.Count > 1 && minDist > 0 && pts[i].d - r[r.Count - 1].d <= minDist && Math.Abs(pts[i].z - r[r.Count - 1].z) <= minDz)
                    r.RemoveAt(r.Count - 1);
                r.Add(pts[i]);
            }
            return r;
        }

        /// <summary>평면 점 (x, y)를 품은 삼각형(3D면)의 보간 높이. 어느 삼각형에도 없으면 null.</summary>
        public static double? TriZ(IEnumerable<(double x1, double y1, double z1, double x2, double y2, double z2, double x3, double y3, double z3)> tris,
            double x, double y, bool excludeZero = true, bool excludeNegative = true)
        {
            foreach (var t in tris)
            {
                if (excludeZero && (Math.Abs(t.z1) < Eps || Math.Abs(t.z2) < Eps || Math.Abs(t.z3) < Eps)) continue;
                if (excludeNegative && (t.z1 < 0 || t.z2 < 0 || t.z3 < 0)) continue;
                double den = (t.y2 - t.y3) * (t.x1 - t.x3) + (t.x3 - t.x2) * (t.y1 - t.y3);
                if (Math.Abs(den) < 1e-12) continue;
                double l1 = ((t.y2 - t.y3) * (x - t.x3) + (t.x3 - t.x2) * (y - t.y3)) / den;
                double l2 = ((t.y3 - t.y1) * (x - t.x3) + (t.x1 - t.x3) * (y - t.y3)) / den;
                double l3 = 1 - l1 - l2;
                const double tol = -1e-9;
                if (l1 >= tol && l2 >= tol && l3 >= tol) return l1 * t.z1 + l2 * t.z2 + l3 * t.z3;
            }
            return null;
        }

        /// <summary>
        /// 시·종점이 삼각망(3D면) 안이면 그 면의 정확한 높이를 시·종점(거리 start, end)에 넣는다.
        /// (끝점이 삼각형 안에 있을 때 마지막 교차점을 연장한 근사값 대신 실제 지형 높이를 쓰기 위함)
        /// </summary>
        public static List<(double d, double z)> PinEnds(List<(double d, double z)> pts, double start, double end, double? zStart, double? zEnd)
        {
            var r = new List<(double d, double z)>(pts);
            if (zStart.HasValue && (r.Count == 0 || r[0].d > start + 1e-6)) r.Insert(0, (start, zStart.Value));
            if (zEnd.HasValue && (r.Count == 0 || r[r.Count - 1].d < end - 1e-6)) r.Add((end, zEnd.Value));
            return r;
        }

        /// <summary>시·종점(start, end 거리)이 교차점 밖이면 설정대로 채운다</summary>
        public static List<(double d, double z)> FillEnds(List<(double d, double z)> pts, double start, double end, EndMode mode)
        {
            if (pts.Count == 0 || mode == EndMode.None) return pts;
            var r = new List<(double d, double z)>(pts);
            if (r[0].d > start + 1e-6)
            {
                double z = r[0].z;
                if (mode == EndMode.Extend && r.Count > 1 && r[1].d - r[0].d > 1e-9)
                    z = r[0].z + (r[0].z - r[1].z) * (r[0].d - start) / (r[1].d - r[0].d);
                r.Insert(0, (start, z));
            }
            int n = r.Count;
            if (r[n - 1].d < end - 1e-6)
            {
                double z = r[n - 1].z;
                if (mode == EndMode.Extend && n > 1 && r[n - 1].d - r[n - 2].d > 1e-9)
                    z = r[n - 1].z + (r[n - 1].z - r[n - 2].z) * (end - r[n - 1].d) / (r[n - 1].d - r[n - 2].d);
                r.Add((end, z));
            }
            return r;
        }

        /// <summary>지반선 위 거리 d의 높이 (선형 보간, 범위 밖은 null)</summary>
        public static double? ZAt(IList<(double d, double z)> pts, double d)
        {
            if (pts.Count == 0 || d < pts[0].d - 1e-6 || d > pts[pts.Count - 1].d + 1e-6) return null;
            for (int i = 0; i + 1 < pts.Count; i++)
                if (d <= pts[i + 1].d + 1e-9)
                {
                    double span = pts[i + 1].d - pts[i].d;
                    return span < 1e-12 ? pts[i].z : pts[i].z + (pts[i + 1].z - pts[i].z) * (d - pts[i].d) / span;
                }
            return pts[pts.Count - 1].z;
        }

        /// <summary>소수 자리 반올림 (거리·높이 따로)</summary>
        public static List<(double d, double z)> Round(IEnumerable<(double d, double z)> pts, int dDec, int zDec) =>
            pts.Select(p => (Math.Round(p.d, Math.Max(0, dDec)), Math.Round(p.z, Math.Max(0, zDec)))).ToList();

        /// <summary>
        /// 평면 폴리선 오프셋 (꼭짓점 수 유지, 꼭짓점마다 꺾임 방향으로 이동). dist &gt; 0 = 진행 방향 왼쪽.
        /// 아주 뾰족한 꺾임은 4배까지만 늘린다.
        /// </summary>
        public static List<(double x, double y)> OffsetMiter(IList<(double x, double y)> pts, double dist, bool closed = false)
        {
            int n = pts.Count;
            var r = new List<(double x, double y)>(n);
            (double x, double y) Normal(int a, int b)
            {
                double dx = pts[b].x - pts[a].x, dy = pts[b].y - pts[a].y, l = Math.Sqrt(dx * dx + dy * dy);
                return l < Eps ? (0, 0) : (-dy / l, dx / l);
            }
            for (int i = 0; i < n; i++)
            {
                bool hasPrev = i > 0 || closed, hasNext = i < n - 1 || closed;
                var n1 = hasPrev ? Normal((i - 1 + n) % n, i) : (0.0, 0.0);
                var n2 = hasNext ? Normal(i, (i + 1) % n) : (0.0, 0.0);
                if (!hasPrev) n1 = n2;
                if (!hasNext) n2 = n1;
                double mx = n1.Item1 + n2.Item1, my = n1.Item2 + n2.Item2, ml = Math.Sqrt(mx * mx + my * my);
                if (ml < Eps) { r.Add((pts[i].x + n1.Item1 * dist, pts[i].y + n1.Item2 * dist)); continue; }
                mx /= ml; my /= ml;
                double cos = mx * n1.Item1 + my * n1.Item2;
                double k = dist / Math.Max(0.25, cos);
                r.Add((pts[i].x + mx * k, pts[i].y + my * k));
            }
            return r;
        }

        /// <summary>점 p가 선분 a→b 진행 방향의 왼쪽인지 (가장 가까운 선분 기준)</summary>
        public static bool IsLeft(IList<(double x, double y)> pts, double px, double py)
        {
            double best = double.MaxValue; bool left = true;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                double ax = pts[i].x, ay = pts[i].y, bx = pts[i + 1].x, by = pts[i + 1].y;
                double dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy;
                double t = l2 < Eps ? 0 : Math.Max(0, Math.Min(1, ((px - ax) * dx + (py - ay) * dy) / l2));
                double d = Sq(ax + t * dx - px) + Sq(ay + t * dy - py);
                if (d < best) { best = d; left = dx * (py - ay) - dy * (px - ax) > 0; }
            }
            return left;
        }

        private static readonly Regex NumRx = new Regex(@"[-+]?\d+(?:\.\d+)?", RegexOptions.Compiled);

        /// <summary>문자 내용의 맨 뒤 숫자 ("123AB456" → 456, "EL=123m" → 123, "EL=-1.5" → -1.5)</summary>
        public static double? LastNumber(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            var ms = NumRx.Matches(text.Replace(",", ""));
            if (ms.Count == 0) return null;
            var m = ms[ms.Count - 1];
            var v = m.Value;
            // "A-1" 처럼 글자 바로 뒤 '-'는 부호가 아니라 구분 문자
            if ((v[0] == '-' || v[0] == '+') && m.Index > 0 && char.IsLetterOrDigit(text.Replace(",", "")[m.Index - 1])) v = v.Substring(1);
            return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : (double?)null;
        }

        /// <summary>
        /// 두 지표면 비교 토공량 (격자 셀 가운데 높이 차 × 셀 면적). 둘 다 높이가 있는 셀만 센다.
        /// 계획 − 현황 &gt; 0 이면 쌓기(성토), &lt; 0 이면 깎기(절토).
        /// </summary>
        public static (double cut, double fill, double area, int cells) Volume(Func<double, double, double?> existing, Func<double, double, double?> design,
            double minX, double minY, double maxX, double maxY, double cell, Func<double, double, bool> inside = null)
        {
            double cut = 0, fill = 0, area = 0; int n = 0;
            if (cell <= 0) return (0, 0, 0, 0);
            int nx = (int)Math.Ceiling((maxX - minX) / cell), ny = (int)Math.Ceiling((maxY - minY) / cell);
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < ny; j++)
                {
                    double x = minX + (i + 0.5) * cell, y = minY + (j + 0.5) * cell;
                    if (inside != null && !inside(x, y)) continue;
                    var a = existing(x, y);
                    if (a == null) continue;
                    var b = design(x, y);
                    if (b == null) continue;
                    double dz = b.Value - a.Value, ca = cell * cell;
                    if (dz > 0) fill += dz * ca; else cut -= dz * ca;
                    area += ca; n++;
                }
            return (cut, fill, area, n);
        }

        /// <summary>점이 다각형 안인지 (짝홀 규칙)</summary>
        public static bool InPolygon(IList<(double x, double y)> poly, double x, double y)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if ((poly[i].y > y) != (poly[j].y > y) &&
                    x < (poly[j].x - poly[i].x) * (y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                    inside = !inside;
            return inside;
        }

        private static double Sq(double v) => v * v;
    }

    /// <summary>면적 단위 (축척 반영 후 ㎡ → 단위)</summary>
    public enum AreaUnit
    {
        [Core.Label("㎡")] M2,
        [Core.Label("㎢")] Km2,
        [Core.Label("평 (py)")] Py,
        [Core.Label("㎡(평)")] M2Py,
        [Core.Label("a (아르)")] A,
        [Core.Label("ha")] Ha,
        [Core.Label("in²")] In2,
        [Core.Label("ft²")] Ft2,
        [Core.Label("yd²")] Yd2,
    }

    /// <summary>면적 소수 처리 방식</summary>
    public enum RoundRule
    {
        [Core.Label("반올림")] Round,
        [Core.Label("올림")] Up,
        [Core.Label("내림")] Down,
        [Core.Label("오사오입 (지적)")] Even,
    }

    public static class AreaMath
    {
        /// <summary>소수 dec 자리에서 반올림·올림·내림·오사오입(짝수 맞춤). 부동소수 오차를 피하려 decimal로 계산.</summary>
        public static double Apply(double v, int dec, RoundRule rule)
        {
            if (double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > 7.9e27) return v;
            dec = Math.Max(0, Math.Min(10, dec));
            decimal d = (decimal)v, f = 1m;
            for (int i = 0; i < dec; i++) f *= 10m;
            decimal sign = d < 0 ? -1m : 1m, a = Math.Abs(d);
            switch (rule)
            {
                case RoundRule.Up: return (double)(sign * Math.Ceiling(a * f) / f);
                case RoundRule.Down: return (double)(sign * Math.Floor(a * f) / f);
                case RoundRule.Even: return (double)Math.Round(d, dec, MidpointRounding.ToEven);
                default: return (double)Math.Round(d, dec, MidpointRounding.AwayFromZero);
            }
        }

        /// <summary>머리말의 ? 를 증분 숫자로: ("[?]", 9, 2) → "[09]". ? 가 없으면 그대로.</summary>
        public static string IncPrefix(string prefix, int n, int digits)
        {
            if (string.IsNullOrEmpty(prefix) || prefix.IndexOf('?') < 0) return prefix ?? "";
            return prefix.Replace("?", n.ToString(CultureInfo.InvariantCulture).PadLeft(Math.Max(1, digits), '0'));
        }

        /// <summary>도면 면적 → ㎡. 축척 1000 = 도면 1이 1m, 축척 1 = 도면 1000이 1m.</summary>
        public static double ToM2(double drawingArea, double scale) => drawingArea * Math.Pow(scale / 1000.0, 2);

        /// <summary>도면 길이 → m</summary>
        public static double ToM(double drawingLength, double scale) => drawingLength * scale / 1000.0;

        public static double Convert(double m2, AreaUnit u)
        {
            switch (u)
            {
                case AreaUnit.Km2: return m2 / 1e6;
                case AreaUnit.Py: return m2 / 3.305785;
                case AreaUnit.A: return m2 / 100;
                case AreaUnit.Ha: return m2 / 1e4;
                case AreaUnit.In2: return m2 * 1550.0031;
                case AreaUnit.Ft2: return m2 * 10.763910417;
                case AreaUnit.Yd2: return m2 * 1.195990046;
                default: return m2;
            }
        }

        public static string Symbol(AreaUnit u)
        {
            switch (u)
            {
                case AreaUnit.Km2: return "㎢";
                case AreaUnit.Py: return "py";
                case AreaUnit.A: return "a";
                case AreaUnit.Ha: return "ha";
                case AreaUnit.In2: return "in²";
                case AreaUnit.Ft2: return "ft²";
                case AreaUnit.Yd2: return "yd²";
                default: return "㎡";
            }
        }

        /// <summary>면적 문자: "1,234.56㎡", ㎡(평)이면 "1,234.56㎡(373.46py)"</summary>
        public static string Format(double m2, AreaUnit u, int decimals, bool thousands, bool withUnit = true)
        {
            string N(double v) => v.ToString((thousands ? "#,##0" : "0") + (decimals > 0 ? "." + new string('0', decimals) : ""), CultureInfo.InvariantCulture);
            if (u == AreaUnit.M2Py)
                return N(m2) + (withUnit ? "㎡" : "") + "(" + N(Convert(m2, AreaUnit.Py)) + (withUnit ? "py" : "") + ")";
            return N(Convert(m2, u)) + (withUnit ? Symbol(u) : "");
        }

        /// <summary>번호 문자: 형식 0=(1) 1={1} 2=[1] 3=1, 자리 수만큼 0 채움</summary>
        public static string Number(int n, int digits, int format, string prefix, string suffix)
        {
            var s = n.ToString(CultureInfo.InvariantCulture).PadLeft(Math.Max(1, digits), '0');
            switch (format)
            {
                case 0: s = "(" + s + ")"; break;
                case 1: s = "{" + s + "}"; break;
                case 2: s = "[" + s + "]"; break;
            }
            return prefix + s + suffix;
        }

        /// <summary>수량 증감 (× ÷ + −)</summary>
        public static double Adjust(double v, char op, double k)
        {
            switch (op)
            {
                case '*': case 'x': case '×': return v * k;
                case '/': case '÷': return Math.Abs(k) < 1e-12 ? v : v / k;
                case '+': return v + k;
                case '-': return v - k;
                default: return v;
            }
        }
    }

    /// <summary>수치지형도 도곽 번호 (4등분 A~D, 나눈 순서)</summary>
    public static class SheetMath
    {
        /// <summary>"1234" + 'A' + "-" → 1234-A, 1234-B, 1234-C, 1234-D (왼쪽 위, 오른쪽 위, 왼쪽 아래, 오른쪽 아래)</summary>
        public static string[] QuarterNames(string number, string start, string sep)
        {
            var r = new string[4];
            for (int i = 0; i < 4; i++) r[i] = number + sep + Next(start, i);
            return r;
        }

        /// <summary>A + 2 → C, 1 + 2 → 3, a + 1 → b</summary>
        public static string Next(string start, int k)
        {
            if (int.TryParse(start, out var n)) return (n + k).ToString(CultureInfo.InvariantCulture);
            if (string.IsNullOrEmpty(start)) start = "A";
            return ((char)(start[0] + k)).ToString();
        }

        /// <summary>
        /// 사각형 네 꼭짓점 (반시계/시계 상관없이) → 4등분 사각형 [왼쪽 위, 오른쪽 위, 왼쪽 아래, 오른쪽 아래].
        /// 살짝 회전한 도곽도 된다 (꼭짓점 순서로 나눈다).
        /// </summary>
        public static List<(double x, double y)[]> Quarters(IList<(double x, double y)> quad)
        {
            // 가운데 기준 각도로 정렬해 왼쪽 아래부터 반시계: LL, LR, UR, UL
            double cx = quad.Average(p => p.x), cy = quad.Average(p => p.y);
            var q = quad.Take(4).OrderBy(p => Math.Atan2(p.y - cy, p.x - cx)).ToList();
            int ll = 0;
            for (int i = 1; i < 4; i++) if (q[i].x + q[i].y < q[ll].x + q[ll].y) ll = i;
            var c = Enumerable.Range(0, 4).Select(i => q[(ll + i) % 4]).ToList(); // LL, LR, UR, UL
            (double x, double y) M((double x, double y) a, (double x, double y) b) => ((a.x + b.x) / 2, (a.y + b.y) / 2);
            var bot = M(c[0], c[1]); var right = M(c[1], c[2]); var top = M(c[2], c[3]); var left = M(c[3], c[0]);
            var mid = (cx, cy);
            return new List<(double x, double y)[]>
            {
                new[] { left, mid, top, c[3] },     // 왼쪽 위
                new[] { mid, right, c[2], top },    // 오른쪽 위
                new[] { c[0], bot, mid, left },     // 왼쪽 아래
                new[] { bot, c[1], right, mid },    // 오른쪽 아래
            };
        }

        /// <summary>도곽 정렬 순서: 0 위→아래 후 좌→우(행 우선), 1 좌→우 후 위→아래(열 우선)... 같은 줄 판정은 높이의 절반</summary>
        public static List<int> Order(IList<(double cx, double cy, double h)> sheets, int mode)
        {
            var idx = Enumerable.Range(0, sheets.Count).ToList();
            double tol = sheets.Count > 0 ? sheets.Average(s => s.h) / 2 : 1;
            double Row(int i) => Math.Round(-sheets[i].cy / tol);
            double Col(int i) => Math.Round(sheets[i].cx / tol);
            switch (mode)
            {
                case 1: return idx.OrderBy(Col).ThenBy(i => -sheets[i].cy).ToList();           // 좌→우 우선, 위→아래
                case 2: return idx.OrderBy(Col).ThenBy(i => sheets[i].cy).ToList();            // 좌→우 우선, 아래→위
                case 3: return idx.OrderBy(i => -Row(i)).ThenBy(i => sheets[i].cx).ToList();   // 아래→위 우선, 좌→우
                default: return idx.OrderBy(Row).ThenBy(i => sheets[i].cx).ToList();           // 위→아래 우선, 좌→우
            }
        }
    }
}

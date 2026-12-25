using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DaonCad.Civil.Misc
{
    public enum AzFormat
    {
        [Core.Label("도-분-초 (10-20-30.00)")] Dash,
        [Core.Label("도°분'초\" (10°20'30.00\")")] Symbol,
        [Core.Label("도 단위 (10.3417)")] Degree,
        [Core.Label("방위 (N 10-20-30.00 E)")] Bearing,
    }

    /// <summary>방위각 (북 기준 시계 방향, 도)</summary>
    public static class AzMath
    {
        /// <summary>두 점 방위각 0 ≤ az &lt; 360 (캐드 Y = 북)</summary>
        public static double Azimuth(double dx, double dy)
        {
            double a = Math.Atan2(dx, dy) * 180 / Math.PI;
            return a < 0 ? a + 360 : a >= 360 ? a - 360 : a;
        }

        /// <summary>방위각 → 캐드 각도(라디안, X축 반시계)</summary>
        public static double ToCadAngle(double az) => (90 - az) * Math.PI / 180;

        /// <summary>"10-20-30.3", "10 20 30.3", "10°20'30.3\"", "10.5" → 도. 못 읽으면 null.</summary>
        public static double? ParseDms(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var parts = Regex.Split(s.Trim(), @"[\s\-°'""″′:dDmMsS]+").Where(p => p.Length > 0).ToList();
            bool neg = s.Trim().StartsWith("-");
            if (parts.Count == 0 || parts.Count > 3) return null;
            double v = 0, div = 1;
            foreach (var p in parts)
            {
                if (!double.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var x)) return null;
                v += x / div; div *= 60;
            }
            return neg ? -v : v;
        }

        /// <summary>도 → (도, 분, 초) — 초 반올림 올림 처리</summary>
        public static (int d, int m, double s) ToDms(double deg, int secDecimals)
        {
            deg = Math.Abs(deg);
            int d = (int)Math.Floor(deg);
            double mf = (deg - d) * 60;
            int m = (int)Math.Floor(mf);
            double s = Math.Round((mf - m) * 60, secDecimals);
            if (s >= 60) { s -= 60; m++; }
            if (m >= 60) { m -= 60; d++; }
            return (d, m, s);
        }

        public static string Format(double az, AzFormat f, int secDecimals, int degDecimals)
        {
            string Dms(double a, string s1, string s2, string s3)
            {
                var (d, m, s) = ToDms(a, secDecimals);
                var sf = secDecimals > 0 ? "00." + new string('0', secDecimals) : "00";
                return d + s1 + m.ToString("00") + s2 + s.ToString(sf, CultureInfo.InvariantCulture) + s3;
            }
            switch (f)
            {
                case AzFormat.Symbol: return Dms(az, "°", "'", "\"");
                case AzFormat.Degree: return az.ToString("0." + new string('0', Math.Max(1, degDecimals)), CultureInfo.InvariantCulture);
                case AzFormat.Bearing:
                    string ns, ew; double b;
                    if (az <= 90) { ns = "N"; ew = "E"; b = az; }
                    else if (az <= 180) { ns = "S"; ew = "E"; b = 180 - az; }
                    else if (az <= 270) { ns = "S"; ew = "W"; b = az - 180; }
                    else { ns = "N"; ew = "W"; b = 360 - az; }
                    return ns + " " + Dms(b, "-", "-", "") + " " + ew;
                default: return Dms(az, "-", "-", "");
            }
        }

        /// <summary>관측: 후시 방위각 + 관측각 (시계/반시계) → 관측 방위각</summary>
        public static double Observe(double backAz, double angle, bool clockwise)
        {
            double a = backAz + (clockwise ? angle : -angle);
            a %= 360;
            return a < 0 ? a + 360 : a;
        }
    }

    /// <summary>지적선 점 이격 검사 (CDGAP)</summary>
    public static class CadastralMath
    {
        public enum Issue { Gap, NoVertex }

        /// <summary>
        /// 다른 지적선과 떨어진 정점(eps &lt; 거리 ≤ search)과, 다른 지적선 변 위에 있지만 그 선에는 정점이 없는 정점을 찾는다.
        /// lines = 각 지적선 정점 (닫힘이면 closed).
        /// </summary>
        public static List<(double x, double y, Issue issue)> Check(IList<(IList<(double x, double y)> pts, bool closed)> lines, double eps, double search)
        {
            var segs = new List<(int line, double ax, double ay, double bx, double by)>();
            for (int i = 0; i < lines.Count; i++)
            {
                var p = lines[i].pts;
                int n = p.Count;
                for (int k = 0; k + 1 < n; k++) segs.Add((i, p[k].x, p[k].y, p[k + 1].x, p[k + 1].y));
                if (lines[i].closed && n > 2) segs.Add((i, p[n - 1].x, p[n - 1].y, p[0].x, p[0].y));
            }
            double cell = Math.Max(search, eps * 10) * 2;
            var grid = new Dictionary<(long, long), List<int>>();
            (long, long) Key(double x, double y) => ((long)Math.Floor(x / cell), (long)Math.Floor(y / cell));
            for (int s = 0; s < segs.Count; s++)
            {
                var g = segs[s];
                var k0 = Key(Math.Min(g.ax, g.bx) - search, Math.Min(g.ay, g.by) - search);
                var k1 = Key(Math.Max(g.ax, g.bx) + search, Math.Max(g.ay, g.by) + search);
                if ((k1.Item1 - k0.Item1 + 1) * (k1.Item2 - k0.Item2 + 1) > 1_000_000) continue;
                for (long a = k0.Item1; a <= k1.Item1; a++)
                    for (long b = k0.Item2; b <= k1.Item2; b++)
                    {
                        if (!grid.TryGetValue((a, b), out var l)) grid[(a, b)] = l = new List<int>();
                        l.Add(s);
                    }
            }
            var found = new List<(double x, double y, Issue issue)>();
            for (int i = 0; i < lines.Count; i++)
                foreach (var v in lines[i].pts)
                {
                    if (!grid.TryGetValue(Key(v.x, v.y), out var cand)) continue;
                    double best = double.MaxValue; int bestLine = -1;
                    foreach (var s in cand)
                    {
                        var g = segs[s];
                        if (g.line == i) continue;
                        double d = SegDist(v.x, v.y, g.ax, g.ay, g.bx, g.by);
                        if (d < best) { best = d; bestLine = g.line; }
                    }
                    if (bestLine < 0 || best > search) continue;
                    Issue? issue = null;
                    if (best > eps) issue = Issue.Gap;
                    else if (!lines[bestLine].pts.Any(q => Math.Abs(q.x - v.x) <= eps && Math.Abs(q.y - v.y) <= eps)) issue = Issue.NoVertex;
                    if (issue == null) continue;
                    if (found.Any(f => Math.Abs(f.x - v.x) <= eps && Math.Abs(f.y - v.y) <= eps)) continue;
                    found.Add((v.x, v.y, issue.Value));
                }
            return found;
        }

        public static double SegDist(double px, double py, double ax, double ay, double bx, double by)
        {
            double dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy;
            double t = l2 < 1e-24 ? 0 : Math.Max(0, Math.Min(1, ((px - ax) * dx + (py - ay) * dy) / l2));
            double qx = ax + dx * t - px, qy = ay + dy * t - py;
            return Math.Sqrt(qx * qx + qy * qy);
        }
    }

    /// <summary>EPANET 입력 파일 (*.inp)</summary>
    public static class EpanetMath
    {
        public sealed class Pipe
        {
            public string Id, From, To, SourceHandle;
            public double Length, Diameter;
            public List<(double x, double y)> Vertices = new List<(double, double)>();
        }

        private static readonly Regex DiaRx = new Regex(@"(?:D|Φ|φ|ø|Ø|∅)\s*=?\s*(\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);

        /// <summary>"D100", "φ150", "D=200" → 관경. 관경 표시가 없으면 null.</summary>
        public static double? Diameter(string text)
        {
            var m = DiaRx.Match(text ?? "");
            return m.Success ? double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : (double?)null;
        }

        /// <summary>관로 번호: 인식 문자가 있으면 그 뒤 숫자·문자, 없으면 문자 안의 첫 정수 (관경·L= 앞부분)</summary>
        public static string PipeId(string text, string key)
        {
            text = (text ?? "").Trim();
            if (!string.IsNullOrEmpty(key))
            {
                int i = text.IndexOf(key, StringComparison.OrdinalIgnoreCase);
                if (i < 0) return null;
                var m = Regex.Match(text.Substring(i + key.Length), @"^\s*([0-9A-Za-z\-_]+)");
                return m.Success ? key + m.Groups[1].Value : null;
            }
            var cleaned = DiaRx.Replace(text, " ");
            cleaned = Regex.Replace(cleaned, @"L\s*=\s*\d+(\.\d+)?", " ", RegexOptions.IgnoreCase);
            var n = Regex.Match(cleaned, @"(?<![\d.])(\d+)(?![\d.])");
            return n.Success ? n.Groups[1].Value : null;
        }

        public static string Build(string title, IList<(string id, double x, double y)> nodes, IList<Pipe> pipes, double roughness, int decimals)
        {
            string F(double v) => v.ToString("0." + new string('0', Math.Max(0, decimals)), CultureInfo.InvariantCulture);
            var sb = new StringBuilder();
            sb.Append("[TITLE]\r\n").Append(title).Append("\r\n\r\n");
            sb.Append("[JUNCTIONS]\r\n;ID\tElev\tDemand\tPattern\r\n");
            foreach (var n in nodes) sb.Append(' ').Append(n.id).Append("\t0\t0\t;\r\n");
            sb.Append("\r\n[PIPES]\r\n;ID\tNode1\tNode2\tLength\tDiameter\tRoughness\tMinorLoss\tStatus\r\n");
            foreach (var p in pipes)
                sb.Append(' ').Append(p.Id).Append('\t').Append(p.From).Append('\t').Append(p.To).Append('\t').Append(F(p.Length)).Append('\t')
                  .Append(F(p.Diameter)).Append('\t').Append(F(roughness)).Append("\t0\tOpen\t;\r\n");
            sb.Append("\r\n[COORDINATES]\r\n;Node\tX-Coord\tY-Coord\r\n");
            foreach (var n in nodes) sb.Append(' ').Append(n.id).Append('\t').Append(F(n.x)).Append('\t').Append(F(n.y)).Append("\r\n");
            sb.Append("\r\n[VERTICES]\r\n;Link\tX-Coord\tY-Coord\r\n");
            foreach (var p in pipes)
                foreach (var v in p.Vertices) sb.Append(' ').Append(p.Id).Append('\t').Append(F(v.x)).Append('\t').Append(F(v.y)).Append("\r\n");
            sb.Append("\r\n[OPTIONS]\r\n Units\tCMH\r\n Headloss\tH-W\r\n\r\n[END]\r\n");
            return sb.ToString();
        }

        /// <summary>
        /// 관로 검토: 유속·손실수두가 기준을 넘으면 사유를 돌려준다(초과 없으면 둘 다 "").
        /// 기준 값(max)이 0 이하이면 그 항목은 검사하지 않는다.
        /// </summary>
        public static (string velCheck, string lossCheck) ReviewPipe(double velocity, double headloss, double maxVelocity, double maxHeadloss)
        {
            string v = (maxVelocity > 0 && velocity > maxVelocity) ? "유속 초과" : "";
            string l = (maxHeadloss > 0 && headloss > maxHeadloss) ? "손실수두 초과" : "";
            return (v, l);
        }

        /// <summary>관로가 어느 한 기준이라도 초과하면 true.</summary>
        public static bool PipeExceeds(double velocity, double headloss, double maxVelocity, double maxHeadloss)
        {
            var (v, l) = ReviewPipe(velocity, headloss, maxVelocity, maxHeadloss);
            return v.Length > 0 || l.Length > 0;
        }

        /// <summary>
        /// 절점 검토: 압력이 최소 미만이면 "압력 부족", 최대 초과면 "과압", 정상이면 ""(검토 대상 아님).
        /// </summary>
        public static string ReviewNode(double pressure, double minPressure, double maxPressure)
        {
            if (pressure < minPressure) return "압력 부족";
            if (pressure > maxPressure) return "과압";
            return "";
        }
    }
}

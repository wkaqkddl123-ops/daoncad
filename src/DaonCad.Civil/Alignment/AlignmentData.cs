using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DaonCad.Civil.Alignment
{
    // 도면/Excel 없이 검증할 수 있는 제원 입출력 및 측점 처리.
    public static class AlignmentData
    {
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        public static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n);

        public static List<IpSpec> ReadIps(IEnumerable<string[]> rows)
        {
            var result = new List<IpSpec>();
            int line = 0, layout = 0;
            foreach (var row in rows)
            {
                line++;
                if (row.All(string.IsNullOrWhiteSpace)) continue;
                if (row.Length < 3 || row.Length > 6 && row.Length != 15)
                    throw new ArgumentException($"{line}행: IP 기본 3~6열이나 제원표 15열을 선택하세요.");
                int current = row.Length == 15 ? 4 : 3;
                if (layout != 0 && layout != current) throw new ArgumentException($"{line}행의 제원 열 구성이 다릅니다.");
                layout = current;
                if (result.Count == 0 && row[1].Trim().Equals("X", StringComparison.OrdinalIgnoreCase)
                    && row[2].Trim().Equals("Y", StringComparison.OrdinalIgnoreCase)) continue;
                double Value(int j)
                {
                    if (j >= 3 && (j >= row.Length || string.IsNullOrWhiteSpace(row[j]))) return 0;
                    if (!double.TryParse(row[j], NumberStyles.Float | NumberStyles.AllowThousands, Ci, out var d)
                        || !Finite(d) || (j >= 3 && d < 0))
                        throw new ArgumentException($"{line}행 {j + 1}열의 제원 값이 잘못되었습니다.");
                    return d;
                }
                double r = Value(layout), a = Value(layout + 1), b = Value(layout + 2);
                if (r == 0 && (a > 0 || b > 0)) throw new ArgumentException($"{line}행: 완화곡선에는 R이 필요합니다.");
                result.Add(new IpSpec(Value(1), Value(2), r, a, b, row[0].Trim()));
            }
            if (result.Count < 2) throw new ArgumentException("BP, EP를 포함해 두 행 이상 필요합니다.");
            for (int i = 0; i < result.Count; i++)
                if (result[i].Name.Length == 0) result[i].Name = i == 0 ? "BP" : i == result.Count - 1 ? "EP" : "IP" + i;
            return result;
        }

        public static List<double> Regular(double start, double end, double step)
        {
            if (!Finite(start) || !Finite(end) || end < start || !Finite(step) || step <= 0)
                throw new ArgumentException("시작·종점 거리와 양수인 측점 간격을 확인하세요.");
            if ((end - start) / step > 200000)
                throw new ArgumentException("측점이 20만 개를 넘습니다. 구간을 분할하거나 간격을 늘리세요.");
            var list = new List<double> { start };
            double first = Math.Floor(start / step) + 1;
            for (int i = 0; i <= Math.Ceiling((end - start) / step); i++)
            {
                double next = (first + i) * step;
                if (next >= end - 1e-6) break;
                if (next > list[list.Count - 1] + 1e-6) list.Add(next);
            }
            if (end > start + 1e-6) list.Add(end);
            return list;
        }

        public static string Distance(string first, string second, StationKind kind, double interval,
            int decimals, bool thousands, string prefix, string suffix)
        {
            if (kind == StationKind.No && (!Finite(interval) || interval <= 0)) return null;
            var a = AlignMath.ParseStaText(first, kind, interval);
            var b = AlignMath.ParseStaText(second, kind, interval);
            if (!a.HasValue || !b.HasValue || !Finite(b.Value - a.Value)) return null;
            return prefix + AlignMath.Thousands(Math.Abs(b.Value - a.Value), Math.Min(12, Math.Max(0, decimals)), thousands) + suffix;
        }

        // IP 사이의 직선, 진입 완화곡선, 원호, 진출 완화곡선 순서로 실제 누가거리를 평가한다.
        public static (double x, double y, double angle) At(HzAlignment al, IList<IpSpec> ips, double distance)
        {
            if (!Finite(distance) || distance < -1e-6 || distance > al.Length + 1e-6)
                throw new ArgumentOutOfRangeException(nameof(distance));
            double Heading(int i) => Math.Atan2(ips[i + 1].Y - ips[i].Y, ips[i + 1].X - ips[i].X);
            int lo = 0, hi = al.Curves.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (al.Curves[mid].StaSt <= distance) lo = mid + 1;
                else hi = mid;
            }
            double angle = Heading(lo);
            if (lo == al.Curves.Count || distance < al.Curves[lo].StaTs)
            {
                double d = distance - (lo > 0 ? al.Curves[lo - 1].StaSt : 0);
                var origin = lo > 0 ? al.Curves[lo - 1].St : (ips[0].X, ips[0].Y);
                return (origin.Item1 + d * Math.Cos(angle), origin.Item2 + d * Math.Sin(angle), angle);
            }
            var c = al.Curves[lo];
            if (distance < c.StaSc || distance >= c.StaCs && c.L2 > 0)
            {
                bool entry = distance < c.StaSc;
                double d = entry ? distance - c.StaTs : c.StaSt - distance;
                double a = entry ? c.Ip.A1 : c.Ip.A2;
                var q = AlignMath.Clothoid(a, d);
                var pt = entry ? c.Ts : c.St;
                double dir = entry ? angle : Heading(lo + 1);
                int sign = entry ? 1 : -1;
                return (pt.x + sign * q.x * Math.Cos(dir) - c.Side * q.y * Math.Sin(dir),
                    pt.y + sign * q.x * Math.Sin(dir) + c.Side * q.y * Math.Cos(dir),
                    dir + sign * c.Side * d * d / (2 * a * a));
            }
            double theta = angle + c.Side * (c.L1 / 2 + distance - c.StaSc) / c.Ip.R;
            return (c.Center.x + c.Side * c.Ip.R * Math.Sin(theta),
                c.Center.y - c.Side * c.Ip.R * Math.Cos(theta), theta);
        }

        // RTF의 유니코드 표기는 부호 있는 UTF-16 한 단위씩 기록한다.
        public static string Report(HzAlignment alignment, IList<IpSpec> ips, double start, int digits)
        {
            var r = new StringBuilder(@"{\rtf1\ansi\deff0\uc1{\fonttbl{\f0\fnil\fcharset129 Gulim;}}\f0\fs21 ");
            void Text(string value)
            {
                foreach (char ch in value ?? "")
                {
                    if (ch == '\\' || ch == '{' || ch == '}') r.Append('\\').Append(ch);
                    else if (ch >= 128) r.Append(@"\u").Append(unchecked((short)ch).ToString(Ci)).Append('?');
                    else r.Append(ch < 32 ? ' ' : ch);
                }
            }
            string N(double d) => d.ToString("F" + Math.Max(0, Math.Min(12, digits)), Ci);
            void Row(params string[] cells)
            {
                r.Append(@"\trowd\trgaph65");
                for (int i = 1; i <= cells.Length; i++) r.Append(@"\cellx").Append(8800 * i / cells.Length);
                r.Append(@"\pard\intbl ");
                foreach (var cell in cells) { Text(cell); r.Append(@"\cell "); }
                r.Append(@"\row\pard ");
            }
            r.Append(@"\b\fs30 "); Text("다온CAD 평면 선형 계산서"); r.Append(@"\b0\fs21\par ");
            Text($"시작 {N(start)} m    종점 {N(start + alignment.Length)} m    연장 {N(alignment.Length)} m");
            r.Append(@"\par ");
            Row("점", "X", "Y", "R", "A1", "A2");
            foreach (var ip in ips) Row(ip.Name, N(ip.X), N(ip.Y), N(ip.R), N(ip.A1), N(ip.A2));
            r.Append(@"\par ");
            Row("IP", "교각", "T1", "T2", "CL", "E");
            foreach (var c in alignment.Curves)
                Row(c.Ip.Name, AlignMath.Dms(c.I, DmsStyle.Symbol), N(c.T1), N(c.T2), N(c.Length), N(c.External));
            r.Append(@"\par ");
            Row("IP", "BC(TS)", "SC", "CS", "EC(ST)");
            foreach (var c in alignment.Curves)
                Row(c.Ip.Name, N(start + c.StaTs), c.L1 > 0 ? N(start + c.StaSc) : "",
                    c.L2 > 0 ? N(start + c.StaCs) : "", N(start + c.StaSt));
            foreach (string warning in alignment.Warnings) { Text("주의 " + warning); r.Append(@"\par "); }
            return r.Append('}').ToString();
        }
    }
}

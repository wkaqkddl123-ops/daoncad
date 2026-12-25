using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DaonCad.General.Xl
{
    public enum XlH { General, Left, Center, Right }
    public enum XlV { Top, Center, Bottom }

    public sealed class XlCell
    {
        public string Text = "";
        public XlH H = XlH.General;
        public XlV V = XlV.Center;
        public double FontSize = 11;
        public int? Color;      // 글자 색 0xRRGGBB
        public int? Back;       // 배경 색
        public bool Vertical;   // 세로 문자
        public bool IsNumber => XlText.Number(Text) != null;
    }

    /// <summary>
    /// 엑셀 표·캐드 표 공용 모형. 칸 크기(RowH·ColW), 병합, 테두리(칸 경계마다 있음/없음)를 갖는다.
    /// 행 0이 맨 위. HLine[r,c] = 행 경계 r(0=맨 위, Rows=맨 아래)의 열 c 구간, VLine[r,c] = 열 경계 c의 행 r 구간.
    /// </summary>
    public sealed class XlTable
    {
        public int Rows, Cols;
        public double[] RowH, ColW;
        public bool[] RowHidden, ColHidden;
        public XlCell[,] Cells;
        public bool[,] HLine, VLine;
        public List<(int r1, int c1, int r2, int c2)> Merges = new List<(int, int, int, int)>();

        public XlTable(int rows, int cols)
        {
            Rows = rows; Cols = cols;
            RowH = Enumerable.Repeat(1.0, rows).ToArray();
            ColW = Enumerable.Repeat(1.0, cols).ToArray();
            RowHidden = new bool[rows];
            ColHidden = new bool[cols];
            Cells = new XlCell[rows, cols];
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) Cells[r, c] = new XlCell();
            HLine = new bool[rows + 1, cols];
            VLine = new bool[rows, cols + 1];
        }

        /// <summary>글자 배열로 표 (테두리 모두 있음)</summary>
        public static XlTable FromGrid(IList<string[]> rows)
        {
            int cols = rows.Count == 0 ? 0 : rows.Max(r => r.Length);
            var t = new XlTable(rows.Count, cols);
            for (int r = 0; r < rows.Count; r++)
                for (int c = 0; c < rows[r].Length; c++) t.Cells[r, c].Text = rows[r][c] ?? "";
            t.AllBorders(true);
            return t;
        }

        public void AllBorders(bool on)
        {
            for (int r = 0; r <= Rows; r++) for (int c = 0; c < Cols; c++) HLine[r, c] = on;
            for (int r = 0; r < Rows; r++) for (int c = 0; c <= Cols; c++) VLine[r, c] = on;
            if (on) ClearInsideMerges();
        }

        /// <summary>병합 안쪽 경계선을 지운다</summary>
        public void ClearInsideMerges()
        {
            foreach (var (r1, c1, r2, c2) in Merges)
            {
                for (int r = r1 + 1; r <= r2; r++) for (int c = c1; c <= c2; c++) HLine[r, c] = false;
                for (int r = r1; r <= r2; r++) for (int c = c1 + 1; c <= c2; c++) VLine[r, c] = false;
            }
        }

        /// <summary>(r,c)를 덮는 병합 (없으면 그 칸 하나)</summary>
        public (int r1, int c1, int r2, int c2) MergeAt(int r, int c)
        {
            foreach (var m in Merges) if (r >= m.r1 && r <= m.r2 && c >= m.c1 && c <= m.c2) return m;
            return (r, c, r, c);
        }

        /// <summary>내용을 갖는 칸인지 (병합의 왼쪽 위 또는 병합 아님)</summary>
        public bool IsOwner(int r, int c)
        {
            var m = MergeAt(r, c);
            return m.r1 == r && m.c1 == c;
        }

        public string[,] Texts()
        {
            var a = new string[Rows, Cols];
            for (int r = 0; r < Rows; r++) for (int c = 0; c < Cols; c++) a[r, c] = IsOwner(r, c) ? Cells[r, c].Text : "";
            return a;
        }

        /// <summary>숨긴 행·열을 뺀 표. 병합은 남은 범위로 줄이고, 모두 숨겨진 병합은 없앤다.</summary>
        public XlTable Compact()
        {
            var rows = Enumerable.Range(0, Rows).Where(r => !RowHidden[r]).ToList();
            var cols = Enumerable.Range(0, Cols).Where(c => !ColHidden[c]).ToList();
            if (rows.Count == Rows && cols.Count == Cols) return this;
            var t = new XlTable(rows.Count, cols.Count);
            for (int i = 0; i < rows.Count; i++) t.RowH[i] = RowH[rows[i]];
            for (int j = 0; j < cols.Count; j++) t.ColW[j] = ColW[cols[j]];
            for (int i = 0; i < rows.Count; i++)
                for (int j = 0; j < cols.Count; j++) t.Cells[i, j] = Cells[rows[i], cols[j]];
            for (int i = 0; i <= rows.Count; i++)
                for (int j = 0; j < cols.Count; j++)
                    t.HLine[i, j] = i < rows.Count ? HLine[rows[i], cols[j]] : HLine[Rows, cols[j]];
            for (int i = 0; i < rows.Count; i++)
                for (int j = 0; j <= cols.Count; j++)
                    t.VLine[i, j] = j < cols.Count ? VLine[rows[i], cols[j]] : VLine[rows[i], Cols];
            foreach (var m in Merges)
            {
                var mr = rows.Select((r, i) => (r, i)).Where(x => x.r >= m.r1 && x.r <= m.r2).Select(x => x.i).ToList();
                var mc = cols.Select((c, i) => (c, i)).Where(x => x.c >= m.c1 && x.c <= m.c2).Select(x => x.i).ToList();
                if (mr.Count == 0 || mc.Count == 0) continue;
                // 병합 왼쪽 위가 숨겨졌으면 내용을 남은 첫 칸으로
                t.Cells[mr[0], mc[0]] = Cells[m.r1, m.c1];
                // 병합 위·왼쪽 경계는 원래 병합 테두리
                for (int j = mc[0]; j <= mc[mc.Count - 1]; j++) t.HLine[mr[0], j] = HLine[m.r1, cols[j]];
                for (int i = mr[0]; i <= mr[mr.Count - 1]; i++) t.VLine[i, mc[0]] = VLine[rows[i], m.c1];
                if (mr.Count > 1 || mc.Count > 1) t.Merges.Add((mr[0], mc[0], mr[mr.Count - 1], mc[mc.Count - 1]));
            }
            return t;
        }

        /// <summary>
        /// 테두리 선분. 같은 줄에서 이어지는 구간은 하나로. 좌표: x = 열 경계 위치(왼쪽부터), y = 행 경계 위치(위부터, 아래로 갈수록 작아짐).
        /// </summary>
        public List<(double x1, double y1, double x2, double y2)> Segments(double[] xs, double[] ys)
        {
            var res = new List<(double, double, double, double)>();
            for (int r = 0; r <= Rows; r++)
            {
                int start = -1;
                for (int c = 0; c <= Cols; c++)
                {
                    bool on = c < Cols && HLine[r, c];
                    if (on && start < 0) start = c;
                    if (!on && start >= 0) { res.Add((xs[start], ys[r], xs[c], ys[r])); start = -1; }
                }
            }
            for (int c = 0; c <= Cols; c++)
            {
                int start = -1;
                for (int r = 0; r <= Rows; r++)
                {
                    bool on = r < Rows && VLine[r, c];
                    if (on && start < 0) start = r;
                    if (!on && start >= 0) { res.Add((xs[c], ys[start], xs[c], ys[r])); start = -1; }
                }
            }
            return res;
        }

        /// <summary>열 경계 x (왼쪽 x0부터), 행 경계 y (위 y0부터 아래로)</summary>
        public double[] Xs(double x0)
        {
            var xs = new double[Cols + 1];
            xs[0] = x0;
            for (int c = 0; c < Cols; c++) xs[c + 1] = xs[c] + ColW[c];
            return xs;
        }

        public double[] Ys(double y0)
        {
            var ys = new double[Rows + 1];
            ys[0] = y0;
            for (int r = 0; r < Rows; r++) ys[r + 1] = ys[r] - RowH[r];
            return ys;
        }

        public double Width => ColW.Sum();
        public double Height => RowH.Sum();
    }

    // ── 캐드 선·문자 표 인식 ─────────────────────────────────────────────────

    public sealed class XlTextItem
    {
        public string Text = "";
        public double MinX, MinY, MaxX, MaxY, Height = 1;
        public bool Vertical;
        public object Tag;
        public int Row = -1, Col = -1;   // 인식 뒤 들어간 칸 (병합이면 왼쪽 위)
        public double CX => (MinX + MaxX) / 2;
        public double CY => (MinY + MaxY) / 2;
    }

    public static class XlRecognize
    {
        /// <summary>
        /// 선분(가로·세로만 사용)과 문자로 표를 만든다. 끊긴 선·겹친 선도 같은 줄로 본다.
        /// 칸 경계에 선이 없으면 이웃 칸과 병합(직사각형일 때만). 선이 부족해 표가 안 되면 null.
        /// </summary>
        public static XlTable Build(IEnumerable<(double x1, double y1, double x2, double y2)> lines, IEnumerable<XlTextItem> texts, double tol)
        {
            var hs = new List<(double y, double a, double b)>();
            var vs = new List<(double x, double a, double b)>();
            foreach (var (x1, y1, x2, y2) in lines)
            {
                double dx = Math.Abs(x2 - x1), dy = Math.Abs(y2 - y1);
                if (dx < tol && dy < tol) continue;
                if (dy <= tol && dx > tol) hs.Add(((y1 + y2) / 2, Math.Min(x1, x2), Math.Max(x1, x2)));
                else if (dx <= tol && dy > tol) vs.Add(((x1 + x2) / 2, Math.Min(y1, y2), Math.Max(y1, y2)));
            }
            if (hs.Count < 2 || vs.Count < 2) return null;
            var xs = Cluster(vs.Select(v => v.x), tol);
            var ys = Cluster(hs.Select(h => h.y), tol);
            ys.Reverse();   // 위부터
            if (xs.Count < 2 || ys.Count < 2) return null;
            int rows = ys.Count - 1, cols = xs.Count - 1;
            var t = new XlTable(rows, cols);
            for (int c = 0; c < cols; c++) t.ColW[c] = xs[c + 1] - xs[c];
            for (int r = 0; r < rows; r++) t.RowH[r] = ys[r] - ys[r + 1];

            for (int r = 0; r <= rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    double mx = (xs[c] + xs[c + 1]) / 2, y = ys[r];
                    t.HLine[r, c] = hs.Any(h => Math.Abs(h.y - y) <= tol && h.a <= mx + tol && h.b >= mx - tol);
                }
            for (int r = 0; r < rows; r++)
                for (int c = 0; c <= cols; c++)
                {
                    double my = (ys[r] + ys[r + 1]) / 2, x = xs[c];
                    t.VLine[r, c] = vs.Any(v => Math.Abs(v.x - x) <= tol && v.a <= my + tol && v.b >= my - tol);
                }

            // 병합: 경계선 없는 이웃 칸끼리 묶기
            var parent = Enumerable.Range(0, rows * cols).ToArray();
            int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[Math.Max(a, b)] = Math.Min(a, b); }
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    if (c + 1 < cols && !t.VLine[r, c + 1]) Union(r * cols + c, r * cols + c + 1);
                    if (r + 1 < rows && !t.HLine[r + 1, c]) Union(r * cols + c, (r + 1) * cols + c);
                }
            foreach (var g in Enumerable.Range(0, rows * cols).GroupBy(Find))
            {
                if (g.Count() < 2) continue;
                int r1 = g.Min(i => i / cols), r2 = g.Max(i => i / cols), c1 = g.Min(i => i % cols), c2 = g.Max(i => i % cols);
                if ((r2 - r1 + 1) * (c2 - c1 + 1) != g.Count()) continue;   // 직사각형이 아니면 병합 안 함
                t.Merges.Add((r1, c1, r2, c2));
            }

            // 문자 넣기
            var byCell = new Dictionary<(int, int), List<XlTextItem>>();
            foreach (var tx in texts)
            {
                int c = Index(xs, tx.CX, false), r = Index(ys, tx.CY, true);
                if (r < 0 || c < 0) continue;
                var m = t.MergeAt(r, c);
                tx.Row = m.r1; tx.Col = m.c1;
                if (!byCell.TryGetValue((m.r1, m.c1), out var list)) byCell[(m.r1, m.c1)] = list = new List<XlTextItem>();
                list.Add(tx);
            }
            foreach (var kv in byCell)
            {
                var (r, c) = kv.Key;
                var m = t.MergeAt(r, c);
                double left = xs[m.c1], right = xs[m.c2 + 1], top = ys[m.r1], bottom = ys[m.r2 + 1];
                var items = kv.Value;
                var cell = t.Cells[r, c];
                cell.Vertical = items.All(i => i.Vertical);
                cell.Text = Join(items);
                double minX = items.Min(i => i.MinX), maxX = items.Max(i => i.MaxX);
                double gl = minX - left, gr = right - maxX, w = right - left;
                cell.H = cell.Vertical ? XlH.Center : Math.Abs(gl - gr) < w * 0.15 ? XlH.Center : gl < gr ? XlH.Left : XlH.Right;
                double minY = items.Min(i => i.MinY), maxY = items.Max(i => i.MaxY);
                double gt = top - maxY, gb = minY - bottom, h = top - bottom;
                cell.V = Math.Abs(gt - gb) < h * 0.2 ? XlV.Center : gt < gb ? XlV.Top : XlV.Bottom;
                cell.FontSize = items.Max(i => i.Height);
            }
            return t;
        }

        /// <summary>한 칸의 문자들: 위 → 아래 줄, 같은 줄은 왼쪽부터 띄어 붙임</summary>
        public static string Join(List<XlTextItem> items)
        {
            if (items.Count == 1) return items[0].Text;
            var lines = new List<List<XlTextItem>>();
            foreach (var it in items.OrderByDescending(i => i.CY))
            {
                var line = lines.LastOrDefault();
                if (line != null && Math.Abs(line[0].CY - it.CY) <= Math.Max(line[0].Height, it.Height) * 0.5) line.Add(it);
                else lines.Add(new List<XlTextItem> { it });
            }
            return string.Join("\n", lines.Select(l => string.Join(" ", l.OrderBy(i => i.CX).Select(i => i.Text))));
        }

        /// <summary>값들을 tol 안에서 묶은 대표값 (오름차순)</summary>
        public static List<double> Cluster(IEnumerable<double> values, double tol)
        {
            var res = new List<double>();
            var group = new List<double>();
            foreach (var v in values.OrderBy(v => v))
            {
                if (group.Count > 0 && v - group[group.Count - 1] > tol) { res.Add(group.Average()); group.Clear(); }
                group.Add(v);
            }
            if (group.Count > 0) res.Add(group.Average());
            return res;
        }

        /// <summary>경계 목록에서 값이 들어가는 칸 번호 (desc = 경계가 내림차순)</summary>
        private static int Index(List<double> bounds, double v, bool desc)
        {
            for (int i = 0; i + 1 < bounds.Count; i++)
            {
                double a = bounds[i], b = bounds[i + 1];
                if (desc ? v <= a && v >= b : v >= a && v <= b) return i;
            }
            return -1;
        }
    }

    // ── 엑셀 → 캐드 크기 계산 ───────────────────────────────────────────────

    public enum XlSizeMode
    {
        [Core.Label("자동")] Auto,
        [Core.Label("자동 - 정수 맞춤")] AutoInt,
        [Core.Label("사용자 값")] Fixed,
        [Core.Label("단위 값 반올림")] Round,
        [Core.Label("엑셀 값 × 비율")] Excel,
    }

    public static class XlSize
    {
        /// <summary>엑셀에서 문자 높이 대비 셀 크기 기본 비율 (약 1/0.75)</summary>
        public const double DefaultRatio = 4.0 / 3.0;

        /// <summary>
        /// 엑셀 크기(포인트) → 도면 크기. 자동: 포인트 × (문자 높이 / 기준 글꼴 크기) × (셀 비율 / 기본 비율).
        /// excelValue는 엑셀 표시 값(행 높이 포인트, 열 너비 글자 수) — Excel 방식에서만 씀.
        /// </summary>
        public static double Convert(double points, double excelValue, XlSizeMode mode, double textHeight, double refFont, double ratio, double value)
        {
            double auto = points * textHeight / Math.Max(refFont, 1e-9) * (ratio > 0 ? ratio / DefaultRatio : 1);
            switch (mode)
            {
                case XlSizeMode.AutoInt: return Math.Max(1, Math.Round(auto));
                case XlSizeMode.Fixed: return value > 0 ? value : auto;
                case XlSizeMode.Round: return value > 0 ? Math.Max(value, Math.Round(auto / value) * value) : auto;
                case XlSizeMode.Excel: return excelValue * (value > 0 ? value : 1);
                default: return auto;
            }
        }
    }

    // ── 문자 정렬·거르기·CSV ────────────────────────────────────────────────

    public enum XlTextOrder
    {
        [Core.Label("좌 → 우")] LeftRight,
        [Core.Label("우 → 좌")] RightLeft,
        [Core.Label("위 → 아래")] TopDown,
        [Core.Label("아래 → 위")] BottomUp,
        [Core.Label("위 → 아래 우선, 좌 → 우")] RowsTop,
        [Core.Label("좌 → 우 우선, 아래 → 위")] ColsBottom,
        [Core.Label("좌 → 우 우선, 위 → 아래")] ColsTop,
        [Core.Label("아래 → 위 우선, 좌 → 우")] RowsBottom,
        [Core.Label("내용 오름차순")] TextAsc,
        [Core.Label("내용 내림차순")] TextDesc,
        [Core.Label("선택한 대로")] Picked,
    }

    public enum XlNumberCond
    {
        [Core.Label("모든 숫자")] Any,
        [Core.Label("같음")] Equal,
        [Core.Label("이상")] AtLeast,
        [Core.Label("이하")] AtMost,
        [Core.Label("이상 ~ 이하")] Between,
    }

    public static class XlText
    {
        /// <summary>점 (x, y, 내용) 정렬. tol 안의 차이는 같은 줄(열)로 본다. 원래 번호 순서.</summary>
        public static List<int> Sort(IList<(double x, double y, string text)> items, XlTextOrder order, double tol)
        {
            var idx = Enumerable.Range(0, items.Count).ToList();
            switch (order)
            {
                case XlTextOrder.LeftRight: return idx.OrderBy(i => items[i].x).ToList();
                case XlTextOrder.RightLeft: return idx.OrderByDescending(i => items[i].x).ToList();
                case XlTextOrder.TopDown: return idx.OrderByDescending(i => items[i].y).ToList();
                case XlTextOrder.BottomUp: return idx.OrderBy(i => items[i].y).ToList();
                case XlTextOrder.TextAsc: return idx.OrderBy(i => items[i].text, Layer.LayerNaming.NaturalComparer.Instance).ToList();
                case XlTextOrder.TextDesc: return idx.OrderByDescending(i => items[i].text, Layer.LayerNaming.NaturalComparer.Instance).ToList();
                case XlTextOrder.Picked: return idx;
            }
            bool rows = order == XlTextOrder.RowsTop || order == XlTextOrder.RowsBottom;
            Func<int, double> main = rows ? (Func<int, double>)(i => items[i].y) : i => items[i].x;
            Func<int, double> sub = rows ? (Func<int, double>)(i => items[i].x) : i => items[i].y;
            bool mainDesc = order == XlTextOrder.RowsTop;
            bool subDesc = order == XlTextOrder.ColsTop;
            var sorted = mainDesc ? idx.OrderByDescending(main).ToList() : idx.OrderBy(main).ToList();
            var groups = new List<List<int>>();
            foreach (var i in sorted)
            {
                if (groups.Count > 0 && Math.Abs(main(groups[groups.Count - 1][0]) - main(i)) <= tol) groups[groups.Count - 1].Add(i);
                else groups.Add(new List<int> { i });
            }
            return groups.SelectMany(g => subDesc ? g.OrderByDescending(sub) : g.OrderBy(sub)).ToList();
        }

        /// <summary>숫자 글자 (천 단위 쉼표·앞뒤 공백 허용). 숫자가 아니면 null.</summary>
        public static double? Number(string s)
        {
            var t = (s ?? "").Trim().Replace(",", "");
            if (t.Length == 0) return null;
            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null;
        }

        public static bool NumberOk(string s, XlNumberCond cond, double a, double b)
        {
            var v = Number(s);
            if (v == null) return false;
            const double e = 1e-9;
            switch (cond)
            {
                case XlNumberCond.Equal: return Math.Abs(v.Value - a) <= e;
                case XlNumberCond.AtLeast: return v.Value >= a - e;
                case XlNumberCond.AtMost: return v.Value <= a + e;
                case XlNumberCond.Between: return v.Value >= Math.Min(a, b) - e && v.Value <= Math.Max(a, b) + e;
                default: return true;
            }
        }

        public static bool ContainsAny(string s, string words) =>
            string.IsNullOrWhiteSpace(words) || words.Split(',').Select(w => w.Trim()).Where(w => w.Length > 0).Any(w => (s ?? "").IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);

        /// <summary>MText 서식 코드를 지운 글자 (\P는 줄바꿈)</summary>
        public static string StripMText(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '{' || ch == '}') continue;
                if (ch != '\\' || i + 1 >= s.Length) { sb.Append(ch); continue; }
                char k = s[++i];
                switch (k)
                {
                    case 'P': sb.Append('\n'); break;
                    case '\\': case '{': case '}': sb.Append(k); break;
                    case '~': sb.Append(' '); break;
                    case 'L': case 'l': case 'O': case 'o': case 'K': case 'k': break;
                    case 'S':
                        int e = s.IndexOf(';', i);
                        var frac = e > i ? s.Substring(i + 1, e - i - 1) : "";
                        sb.Append(frac.Replace('^', '/').Replace('#', '/'));
                        i = e > i ? e : s.Length;
                        break;
                    default:
                        // \f…; \H…; \W…; \C…; \c…; \Q…; \T…; \A…; \p…; 같은 코드는 ;까지 버림
                        int semi = s.IndexOf(';', i);
                        i = semi >= 0 ? semi : s.Length;
                        break;
                }
            }
            return sb.ToString();
        }

        // ── CSV / TSV ──

        public static string ToCsv(IEnumerable<string[]> rows, char sep = ',')
        {
            var sb = new StringBuilder();
            foreach (var r in rows)
            {
                sb.Append(string.Join(sep.ToString(), r.Select(v => Quote(v ?? "", sep))));
                sb.Append("\r\n");
            }
            return sb.ToString();
        }

        private static string Quote(string v, char sep) =>
            v.IndexOfAny(new[] { sep, '"', '\n', '\r' }) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;

        /// <summary>CSV(따옴표·줄바꿈 포함 값) 또는 TSV 읽기. 첫 줄에 탭이 있으면 TSV.</summary>
        public static List<string[]> ParseCsv(string text)
        {
            var rows = new List<string[]>();
            text = text ?? "";
            if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);
            int nl = text.IndexOf('\n');
            char sep = (nl >= 0 ? text.Substring(0, nl) : text).IndexOf('\t') >= 0 ? '\t' : ',';
            var row = new List<string>();
            var cur = new StringBuilder();
            bool q = false;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (q)
                {
                    if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"') { cur.Append('"'); i++; }
                    else if (ch == '"') q = false;
                    else cur.Append(ch);
                    continue;
                }
                if (ch == '"' && cur.Length == 0) { q = true; continue; }
                if (ch == sep) { row.Add(cur.ToString()); cur.Clear(); continue; }
                if (ch == '\r') continue;
                if (ch == '\n') { row.Add(cur.ToString()); cur.Clear(); rows.Add(row.ToArray()); row.Clear(); continue; }
                cur.Append(ch);
            }
            if (cur.Length > 0 || row.Count > 0) { row.Add(cur.ToString()); rows.Add(row.ToArray()); }
            return rows;
        }

        /// <summary>엑셀 열 이름 (0 → A, 26 → AA)</summary>
        public static string Column(int index)
        {
            var s = "";
            for (int n = index + 1; n > 0; n = (n - 1) / 26) s = (char)('A' + (n - 1) % 26) + s;
            return s;
        }

        /// <summary>"B3" → (행 2, 열 1). 잘못되면 null.</summary>
        public static (int row, int col)? ParseAddress(string a)
        {
            a = (a ?? "").Replace("$", "").Trim().ToUpperInvariant();
            int i = 0, col = 0;
            while (i < a.Length && a[i] >= 'A' && a[i] <= 'Z') col = col * 26 + (a[i++] - 'A' + 1);
            if (i == 0 || i == a.Length || !int.TryParse(a.Substring(i), out int row) || row < 1) return null;
            return (row - 1, col - 1);
        }
    }
}

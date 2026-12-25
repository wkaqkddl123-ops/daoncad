using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DaonCad.Core;

namespace DaonCad.General.Xl
{
    /// <summary>읽은 엑셀 표 + 엑셀 원래 값(행 높이 포인트, 열 너비 글자 수)과 연결 정보</summary>
    public sealed class XlSource
    {
        public XlTable Table;           // RowH·ColW = 포인트
        public double[] ColChars;       // 엑셀 열 너비 (글자 수)
        public string Book = "", Sheet = "";
        public int Row0, Col0;          // 범위 왼쪽 위 (0부터)
    }

    /// <summary>
    /// 엑셀(COM)·CSV 파일 입출력. 엑셀이 없거나 콘솔이면 CSV·TSV 파일을 쓴다.
    /// 엑셀 범위는 [엑셀에서 미리 고른 범위 사용]이면 묻지 않고 현재 선택을 쓴다(스크립트·반복 작업용).
    /// </summary>
    internal static class XlIo
    {
        // 엑셀 상수
        private const int xlNone = -4142, xlLeft = -4131, xlCenter = -4108, xlRight = -4152, xlTop = -4160, xlBottom = -4107,
            xlEdgeLeft = 7, xlEdgeTop = 8, xlEdgeBottom = 9, xlEdgeRight = 10, xlContinuous = 1, xlVertical = -4166;

        /// <summary>[엑셀(E)/파일(F)] 묻기. 콘솔이면 파일. 취소 null.</summary>
        public static string AskSource(string what, bool fileDefault = false)
        {
            if (Acad.IsConsole) return "F";
            return Acad.AskKeyword($"{what} [엑셀(E)/CSV·TSV 파일(F)] <{(fileDefault ? "파일" : "엑셀")}>: ", new[] { "E", "F" }, fileDefault ? "F" : "E");
        }

        // ── 읽기 ──────────────────────────────────────────────────────────

        /// <summary>엑셀 범위. useSelection이면 지금 선택된 범위, 아니면 범위 입력 상자. 시트 고르기 선택.</summary>
        public static dynamic PickRange(string prompt, bool useSelection, bool chooseSheet)
        {
            var app = ExcelLink.GetExcel(false);
            if (app == null) return null;
            if (chooseSheet && !useSelection && !ExcelLink.ChooseSheet(app)) return null;
            if (useSelection)
            {
                try { return app.Selection; } catch (Exception) { Acad.Write("\n엑셀에서 범위를 먼저 고르세요."); return null; }
            }
            return ExcelLink.PickRange(app, prompt);
        }

        /// <summary>엑셀 범위 → 표. detail이면 칸마다 서식·병합·테두리, 아니면 값만(테두리 모두).</summary>
        public static XlSource ReadRange(dynamic rng, bool detail)
        {
            int rows = (int)rng.Rows.Count, cols = (int)rng.Columns.Count;
            var t = new XlTable(rows, cols);
            var src = new XlSource { Table = t, ColChars = new double[cols] };
            try
            {
                src.Sheet = (string)rng.Worksheet.Name;
                src.Book = (string)rng.Worksheet.Parent.FullName;
                src.Row0 = (int)rng.Row - 1;
                src.Col0 = (int)rng.Column - 1;
            }
            catch (Exception) { }
            for (int r = 0; r < rows; r++)
            {
                dynamic row = rng.Rows[r + 1];
                t.RowH[r] = D(row.RowHeight, 15);
                t.RowHidden[r] = B(row.Hidden);
            }
            for (int c = 0; c < cols; c++)
            {
                dynamic col = rng.Columns[c + 1];
                t.ColW[c] = D(col.Width, 48);
                src.ColChars[c] = D(col.ColumnWidth, 8.43);
                t.ColHidden[c] = B(col.Hidden);
            }
            if (!detail)
            {
                var v = ExcelLink.Values(rng);
                for (int r = 0; r < rows; r++)
                    for (int c = 0; c < cols; c++) t.Cells[r, c].Text = CellString(v[r, c]);
                t.AllBorders(true);
                return src;
            }

            int r0 = (int)rng.Row, c0 = (int)rng.Column;
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    dynamic cell = rng.Cells[r + 1, c + 1];
                    var x = t.Cells[r, c];
                    string text = Convert.ToString(cell.Text);
                    if (string.IsNullOrEmpty(text) || text.Trim('#').Length == 0) text = CellString(cell.Value2);
                    x.Text = text ?? "";
                    x.H = HAlign(cell.HorizontalAlignment, cell.Value2);
                    x.V = VAlign(cell.VerticalAlignment);
                    x.FontSize = D(cell.Font.Size, 11);
                    var fc = cell.Font.Color;
                    if (fc is double fcd && (int)fcd != 0) x.Color = Bgr((int)fcd);
                    if (D(cell.Interior.ColorIndex, xlNone) != xlNone) x.Back = Bgr((int)D(cell.Interior.Color, 0xFFFFFF));
                    var ori = cell.Orientation;
                    x.Vertical = ori is double o && ((int)o == xlVertical || Math.Abs((int)o) == 90);

                    if (B(cell.MergeCells))
                    {
                        dynamic ma = cell.MergeArea;
                        int mr1 = (int)ma.Row - r0, mc1 = (int)ma.Column - c0;
                        if (mr1 == r && mc1 == c)
                        {
                            int mr2 = Math.Min(rows - 1, mr1 + (int)ma.Rows.Count - 1), mc2 = Math.Min(cols - 1, mc1 + (int)ma.Columns.Count - 1);
                            if (mr2 > mr1 || mc2 > mc1) t.Merges.Add((mr1, mc1, mr2, mc2));
                        }
                    }
                    dynamic b = cell.Borders;
                    if (Line(b[xlEdgeTop])) t.HLine[r, c] = true;
                    if (Line(b[xlEdgeBottom])) t.HLine[r + 1, c] = true;
                    if (Line(b[xlEdgeLeft])) t.VLine[r, c] = true;
                    if (Line(b[xlEdgeRight])) t.VLine[r, c + 1] = true;
                }
            // 병합 범위는 왼쪽 위 칸의 테두리만 보이므로 병합 바깥 테두리를 다시 맞춤
            foreach (var (mr1, mc1, mr2, mc2) in t.Merges)
            {
                bool top = Enumerable.Range(mc1, mc2 - mc1 + 1).Any(c => t.HLine[mr1, c]);
                bool bottom = Enumerable.Range(mc1, mc2 - mc1 + 1).Any(c => t.HLine[mr2 + 1, c]);
                bool left = Enumerable.Range(mr1, mr2 - mr1 + 1).Any(r => t.VLine[r, mc1]);
                bool right = Enumerable.Range(mr1, mr2 - mr1 + 1).Any(r => t.VLine[r, mc2 + 1]);
                for (int c = mc1; c <= mc2; c++) { t.HLine[mr1, c] = top; t.HLine[mr2 + 1, c] = bottom; }
                for (int r = mr1; r <= mr2; r++) { t.VLine[r, mc1] = left; t.VLine[r, mc2 + 1] = right; }
            }
            t.ClearInsideMerges();
            return src;
        }

        private static bool Line(dynamic border)
        {
            try { return D(border.LineStyle, xlNone) != xlNone; } catch (Exception) { return false; }
        }

        private static XlH HAlign(object a, object value)
        {
            int v = (int)D(a, 1);
            if (v == xlLeft) return XlH.Left;
            if (v == xlCenter || v == 7) return XlH.Center;
            if (v == xlRight) return XlH.Right;
            return value is double ? XlH.Right : XlH.Left;   // 일반: 숫자 오른쪽, 글자 왼쪽
        }

        private static XlV VAlign(object a)
        {
            int v = (int)D(a, xlBottom);
            return v == xlTop ? XlV.Top : v == xlCenter ? XlV.Center : XlV.Bottom;
        }

        private static int Bgr(int bgr) => ((bgr & 0xFF) << 16) | (bgr & 0xFF00) | ((bgr >> 16) & 0xFF);

        private static double D(object o, double def)
        {
            try { return o == null || o is DBNull ? def : Convert.ToDouble(o, CultureInfo.InvariantCulture); } catch (Exception) { return def; }
        }

        private static bool B(object o)
        {
            try { return o is bool b && b; } catch (Exception) { return false; }
        }

        public static string CellString(object v) =>
            v == null ? "" : v is double d ? d.ToString("G15", CultureInfo.InvariantCulture) : Convert.ToString(v, CultureInfo.InvariantCulture);

        /// <summary>CSV·TSV 파일 → 표 (테두리 모두, 크기는 글자 수로 대충)</summary>
        public static XlSource ReadFile(string path)
        {
            var rows = XlText.ParseCsv(File.ReadAllText(path, DetectEncoding(path)));
            var t = XlTable.FromGrid(rows);
            for (int c = 0; c < t.Cols; c++)
            {
                int len = Enumerable.Range(0, t.Rows).Select(r => Width(t.Cells[r, c].Text)).DefaultIfEmpty(4).Max();
                t.ColW[c] = Math.Max(4, len + 2) * 5.25;   // 글자 수 → 포인트 (11pt 기준 대략)
            }
            for (int r = 0; r < t.Rows; r++) t.RowH[r] = 15 * Math.Max(1, Enumerable.Range(0, t.Cols).Max(c => t.Cells[r, c].Text.Count(ch => ch == '\n') + 1));
            return new XlSource { Table = t, ColChars = t.ColW.Select(w => w / 5.25).ToArray(), Book = path, Sheet = "" };
        }

        /// <summary>한글은 두 칸으로 센 글자 폭</summary>
        public static int Width(string s) => (s ?? "").Split('\n').Select(l => l.Sum(ch => ch > 0x2E80 ? 2 : 1)).DefaultIfEmpty(0).Max();

        /// <summary>BOM 없는 파일은 UTF-8로 읽어 보고 깨지면 CP949</summary>
        public static Encoding DetectEncoding(string path)
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return Encoding.UTF8;
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode;
            try
            {
                new UTF8Encoding(false, true).GetString(bytes);
                return Encoding.UTF8;
            }
            catch (DecoderFallbackException)
            {
                try { return Encoding.GetEncoding(949); } catch (Exception) { return Encoding.Default; }
            }
        }

        /// <summary>표를 엑셀 범위 또는 파일로 읽기. 취소하면 null.</summary>
        public static XlSource Read(string what, bool detail, bool useSelection, bool chooseSheet)
        {
            var k = AskSource(what);
            if (k == null) return null;
            if (k == "F")
            {
                var f = Acad.PickFile(what + " 파일", "표 파일 (*.csv;*.tsv;*.txt)|*.csv;*.tsv;*.txt");
                if (f == null || !File.Exists(f)) return null;
                return ReadFile(f);
            }
            var rng = PickRange(what + " 범위를 고르세요", useSelection, chooseSheet);
            if (rng == null) return null;
            return ReadRange(rng, detail);
        }

        // ── 쓰기 ──────────────────────────────────────────────────────────

        /// <summary>엑셀 칸 하나 고르기 (표 왼쪽 위가 될 칸). 엑셀이 없으면 새로 띄운다.</summary>
        public static dynamic PickStart(string prompt, bool useSelection, bool chooseSheet)
        {
            var app = ExcelLink.GetExcel(true);
            if (app == null) return null;
            if (chooseSheet && !useSelection && !ExcelLink.ChooseSheet(app)) return null;
            dynamic r = useSelection ? app.ActiveCell : ExcelLink.PickRange(app, prompt);
            return r?.Cells[1, 1];
        }

        public sealed class WriteOptions
        {
            public bool Borders = true, AlwaysOutline, NoMerge, AutoFit = true, Colors, Fast;
            public int Align = -1;   // -1 표 그대로, 그 밖은 엑셀 HorizontalAlignment 값
            public bool NumbersRight;
        }

        /// <summary>표를 엑셀 start 칸부터 쓴다 (서식·병합·테두리). 쓴 범위 반환.</summary>
        public static dynamic WriteTable(dynamic start, XlTable t, WriteOptions o)
        {
            var vals = new object[t.Rows, t.Cols];
            var texts = t.Texts();
            for (int r = 0; r < t.Rows; r++)
                for (int c = 0; c < t.Cols; c++)
                {
                    var s = texts[r, c];
                    if (o.Fast) { vals[r, c] = s; continue; }
                    // 숫자로 써도 모양이 같으면 숫자, 아니면 글자 그대로
                    var n = XlText.Number(s);
                    vals[r, c] = n != null && n.Value.ToString("G15", CultureInfo.InvariantCulture) == s.Trim() ? (object)n.Value : s;
                }
            dynamic ws = start.Worksheet;
            dynamic all = start.Resize(t.Rows, t.Cols);
            if (!o.Fast)
                for (int r = 0; r < t.Rows; r++)
                    for (int c = 0; c < t.Cols; c++)
                        if (vals[r, c] is string sv && XlText.Number(sv) != null) start.Offset(r, c).NumberFormat = "@";
            ExcelLink.Write(start, vals);
            if (o.Fast) { if (o.AutoFit) all.Columns.AutoFit(); return all; }

            for (int r = 0; r < t.Rows; r++)
                for (int c = 0; c < t.Cols; c++)
                {
                    if (!t.IsOwner(r, c)) continue;
                    var cell = t.Cells[r, c];
                    var m = t.MergeAt(r, c);
                    dynamic rg = m.r2 > m.r1 || m.c2 > m.c1 ? ws.Range(start.Offset(m.r1, m.c1), start.Offset(m.r2, m.c2)) : start.Offset(r, c);
                    if (!o.NoMerge && (m.r2 > m.r1 || m.c2 > m.c1)) rg.Merge();
                    int h = o.Align != -1 ? o.Align
                        : o.NumbersRight ? (cell.IsNumber ? xlRight : xlCenter)
                        : cell.H == XlH.Left ? xlLeft : cell.H == XlH.Right ? xlRight : cell.H == XlH.Center ? xlCenter : 1;
                    rg.HorizontalAlignment = h;
                    rg.VerticalAlignment = cell.V == XlV.Top ? xlTop : cell.V == XlV.Bottom ? xlBottom : xlCenter;
                    if (cell.Text.Contains("\n")) rg.WrapText = true;
                    if (cell.Vertical) rg.Orientation = xlVertical;
                    if (o.Colors && cell.Color.HasValue) rg.Font.Color = Bgr(cell.Color.Value);
                    if (o.Colors && cell.Back.HasValue) rg.Interior.Color = Bgr(cell.Back.Value);
                }
            if (o.Borders)
            {
                for (int r = 0; r <= t.Rows; r++)
                    for (int c = 0; c < t.Cols; c++)
                        if (t.HLine[r, c] || o.AlwaysOutline && (r == 0 || r == t.Rows))
                        {
                            dynamic cell = r < t.Rows ? start.Offset(r, c) : start.Offset(r - 1, c);
                            cell.Borders[r < t.Rows ? xlEdgeTop : xlEdgeBottom].LineStyle = xlContinuous;
                        }
                for (int r = 0; r < t.Rows; r++)
                    for (int c = 0; c <= t.Cols; c++)
                        if (t.VLine[r, c] || o.AlwaysOutline && (c == 0 || c == t.Cols))
                        {
                            dynamic cell = c < t.Cols ? start.Offset(r, c) : start.Offset(r, c - 1);
                            cell.Borders[c < t.Cols ? xlEdgeLeft : xlEdgeRight].LineStyle = xlContinuous;
                        }
            }
            if (o.AutoFit)
            {
                try { all.Columns.AutoFit(); all.Rows.AutoFit(); } catch (Exception) { }
            }
            return all;
        }

        /// <summary>도면 경로: 열린 도면은 문서 이름(저장 안 한 새 도면도), 닫힌 도면은 파일 경로</summary>
        public static string DrawingPath(Autodesk.AutoCAD.DatabaseServices.Database db)
        {
            foreach (Autodesk.AutoCAD.ApplicationServices.Document d in Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager)
                if (d.Database == db) return d.Name;
            return db.Filename;
        }

        /// <summary>CSV 파일로 저장 (엑셀에서 바로 열리게 UTF-8 BOM)</summary>
        public static void WriteCsv(string path, IEnumerable<string[]> rows)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            bool tsv = path.EndsWith(".tsv", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);
            File.WriteAllText(path, XlText.ToCsv(rows, tsv ? '\t' : ','), new UTF8Encoding(true));
        }

        public static IEnumerable<string[]> Rows(XlTable t)
        {
            var x = t.Texts();
            for (int r = 0; r < t.Rows; r++) yield return Enumerable.Range(0, t.Cols).Select(c => x[r, c]).ToArray();
        }

        /// <summary>저장할 CSV 경로 묻기 (콘솔은 입력, 화면은 저장 창)</summary>
        public static string AskSavePath(string title, string defaultName)
        {
            if (Acad.IsConsole)
            {
                var p = Acad.GetString(title + " (CSV 경로): ", true)?.Trim().Trim('"');
                return string.IsNullOrEmpty(p) ? null : p;
            }
            return SaveDialog(title, defaultName);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static string SaveDialog(string title, string name)
        {
            var d = new Microsoft.Win32.SaveFileDialog { Title = "다온CAD — " + title, Filter = "CSV (*.csv)|*.csv|TSV (*.tsv)|*.tsv", FileName = name };
            return d.ShowDialog() == true ? d.FileName : null;
        }
    }
}

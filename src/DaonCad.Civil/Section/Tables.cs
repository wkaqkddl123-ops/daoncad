using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Core;

namespace DaonCad.Civil.Section
{
    /// <summary>결과 표: 엑셀(또는 콘솔·엑셀 없음이면 CSV 파일)과 도면 표</summary>
    public static class Tables
    {
        /// <summary>엑셀 새 통합문서(또는 열린 엑셀의 현재 셀)에 쓴다. 엑셀을 못 쓰면 CSV 경로를 묻는다.</summary>
        public static bool ToExcel(IList<string> header, IList<object[]> rows)
        {
            if (!Acad.IsConsole)
            {
                try
                {
                    var app = ExcelLink.GetExcel(true);
                    if (app != null)
                    {
                        var vals = Grid(header, rows);
                        ExcelLink.Write(app.ActiveCell, vals);
                        Acad.Write($"\n엑셀에 {rows.Count}행을 썼습니다.");
                        return true;
                    }
                }
                catch (Exception ex) { Acad.Write("\n엑셀에 쓰지 못했습니다: " + ex.Message); }
            }
            // 엑셀(COM) 없을 때: 다온CAD 고유 스타일 .xlsx 직접 저장 (기본), CSV 대안.
            var path = PickSaveFile("결과 저장", "Excel 파일 (*.xlsx)|*.xlsx|CSV 파일 (*.csv)|*.csv", "결과.xlsx");
            if (string.IsNullOrWhiteSpace(path)) return false;
            if (path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
                XlsxWriter.Write(path, "다온CAD 보고서", header, rows);
            else
                ToCsv(path, header, rows);
            Acad.Write($"\n{rows.Count}행 저장: {path}");
            return true;
        }

        /// <summary>다온CAD 고유 스타일 .xlsx로 직접 저장 (엑셀·COM 불필요). 일반 보고서 공용.</summary>
        public static bool ToXlsx(string path, IList<string> header, IList<object[]> rows, string sheetTitle = "다온CAD 보고서")
        {
            try { XlsxWriter.Write(path, sheetTitle, header, rows, sheetTitle); return true; }
            catch { return false; }
        }

        /// <summary>저장할 파일 고르기. 콘솔에서는 경로를 입력받는다.</summary>
        public static string PickSaveFile(string title, string filter, string defaultName)
        {
            if (Acad.IsConsole) return Acad.GetString(title + " (파일 경로, 엔터 = 취소): ", allowSpaces: true)?.Trim('"');
            return SaveDialog(title, filter, defaultName);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static string SaveDialog(string title, string filter, string defaultName)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog { Title = "다온CAD — " + title, Filter = filter, FileName = defaultName, OverwritePrompt = true };
            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }

        public static void ToCsv(string path, IList<string> header, IList<object[]> rows)
        {
            string Cell(object o)
            {
                var s = o is double d ? d.ToString("0.######", CultureInfo.InvariantCulture) : Convert.ToString(o, CultureInfo.InvariantCulture) ?? "";
                return s.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
            }
            var sb = new StringBuilder();
            sb.Append(string.Join(",", header.Select(Cell))).Append("\r\n");
            foreach (var r in rows) sb.Append(string.Join(",", r.Select(Cell))).Append("\r\n");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }

        private static object[,] Grid(IList<string> header, IList<object[]> rows)
        {
            int cols = header.Count;
            var v = new object[rows.Count + 1, cols];
            for (int j = 0; j < cols; j++) v[0, j] = header[j];
            for (int i = 0; i < rows.Count; i++)
                for (int j = 0; j < cols && j < rows[i].Length; j++) v[i + 1, j] = rows[i][j];
            return v;
        }

        /// <summary>도면에 표를 그린다 (topLeft = 왼쪽 위). 칸 폭은 글자 수로 정한다.</summary>
        public static void Draw(Transaction tr, Point3d topLeft, IList<string> header, IList<object[]> rows, double h, string layer, int decimals = 2)
        {
            Acad.EnsureLayer(tr, layer, 7);
            string S(object o) => o is double d ? Acad.Fmt(d, decimals) : Convert.ToString(o, CultureInfo.InvariantCulture) ?? "";
            int cols = header.Count;
            var widths = new double[cols];
            for (int j = 0; j < cols; j++)
            {
                int chars = Width(header[j]);
                foreach (var r in rows) if (j < r.Length) chars = Math.Max(chars, Width(S(r[j])));
                widths[j] = chars * h * 0.8 + h * 2;
            }
            double rowH = h * 2.2, total = widths.Sum();
            int n = rows.Count + 1;
            for (int i = 0; i <= n; i++)
                Acad.AddLine(tr, new Point3d(topLeft.X, topLeft.Y - i * rowH, 0), new Point3d(topLeft.X + total, topLeft.Y - i * rowH, 0), layer);
            double x = topLeft.X;
            for (int j = 0; j <= cols; j++)
            {
                Acad.AddLine(tr, new Point3d(x, topLeft.Y, 0), new Point3d(x, topLeft.Y - n * rowH, 0), layer);
                if (j < cols) x += widths[j];
            }
            for (int i = 0; i < n; i++)
            {
                x = topLeft.X;
                for (int j = 0; j < cols; j++)
                {
                    var text = i == 0 ? header[j] : j < rows[i - 1].Length ? S(rows[i - 1][j]) : "";
                    if (text.Length > 0)
                        Acad.AddText(tr, new Point3d(x + widths[j] / 2, topLeft.Y - (i + 0.5) * rowH, 0), h, text, layer, 0,
                            TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                    x += widths[j];
                }
            }
        }

        /// <summary>한글은 두 칸으로 센다</summary>
        private static int Width(string s) => s.Sum(c => c > 0x2E80 ? 2 : 1);
    }
}

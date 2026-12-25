using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace DaonCad.Core
{
    /// <summary>
    /// 열려 있는 엑셀과 주고받기 (COM 늦은 바인딩: 엑셀 버전과 무관).
    /// 범위 선택은 엑셀의 범위 입력 상자(InputBox Type 8)를 띄워 사용자가 엑셀에서 직접 고른다.
    /// </summary>
    public static class ExcelLink
    {
        [DllImport("ole32.dll", CharSet = CharSet.Unicode)]
        private static extern int CLSIDFromProgID(string progId, out Guid clsid);

        [DllImport("oleaut32.dll")]
        private static extern int GetActiveObject(ref Guid clsid, IntPtr reserved, [MarshalAs(UnmanagedType.IUnknown)] out object obj);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        /// <summary>실행 중인 엑셀. 없으면 create=true일 때 새로 띄우고, 아니면 안내 후 null.</summary>
        public static dynamic GetExcel(bool create)
        {
            if (CLSIDFromProgID("Excel.Application", out var clsid) != 0)
            {
                Acad.Write("\n엑셀이 설치되어 있지 않습니다.");
                return null;
            }
            if (GetActiveObject(ref clsid, IntPtr.Zero, out var obj) == 0 && obj != null)
                return obj;
            if (!create)
            {
                Acad.Write("\n엑셀 파일을 먼저 열어 주세요.");
                return null;
            }
            dynamic app = Activator.CreateInstance(Type.GetTypeFromProgID("Excel.Application"));
            app.Visible = true;
            app.Workbooks.Add();
            return app;
        }

        /// <summary>엑셀에서 범위를 고르게 한다. 취소하면 null.</summary>
        /// <param name="minimize">선택 후 엑셀 창을 최소화해 캐드로 돌아오기 쉽게</param>
        public static dynamic PickRange(dynamic app, string prompt, bool minimize = false)
        {
            app.Visible = true;
            try { SetForegroundWindow(new IntPtr((long)app.Hwnd)); } catch (Exception) { }

            object m = Missing.Value;
            object r = app.InputBox(prompt, "다온CAD", m, m, m, m, m, 8);
            const int xlMinimized = -4140;
            if (minimize) try { app.WindowState = xlMinimized; } catch (Exception) { }
            BackToCad();
            return r is bool ? null : r;
        }

        /// <summary>
        /// 열려 있는 통합문서·시트 목록에서 하나를 골라 활성화한다 ("엑셀 시트 선택 기능 사용").
        /// 시트가 하나뿐이거나 목록을 못 읽으면 지금 시트 그대로. 취소하면 false.
        /// </summary>
        public static bool ChooseSheet(dynamic app)
        {
            var names = new System.Collections.Generic.List<string>();
            var sheets = new System.Collections.Generic.List<dynamic>();
            try
            {
                foreach (dynamic wb in app.Workbooks)
                    foreach (dynamic ws in wb.Worksheets)
                    {
                        names.Add(wb.Name + "  ›  " + ws.Name);
                        sheets.Add(ws);
                    }
            }
            catch (Exception) { return true; }
            if (sheets.Count <= 1) return true;

            int i = SettingsDialog.ChooseFromList("엑셀 시트 선택", names);
            if (i < 0) return false;
            try
            {
                sheets[i].Parent.Activate();
                sheets[i].Activate();
            }
            catch (Exception) { }
            return true;
        }

        /// <summary>범위 값을 [행, 열] 0부터 시작하는 2차원 배열로</summary>
        public static object[,] Values(dynamic range)
        {
            object v = range.Value2;
            if (!(v is object[,] arr))
                return new object[1, 1] { { v } };

            int r0 = arr.GetLowerBound(0), c0 = arr.GetLowerBound(1);
            int rows = arr.GetLength(0), cols = arr.GetLength(1);
            var res = new object[rows, cols];
            for (int i = 0; i < rows; i++)
                for (int j = 0; j < cols; j++)
                    res[i, j] = arr[r0 + i, c0 + j];
            return res;
        }

        /// <summary>start 셀부터 아래/오른쪽으로 값을 쓴다</summary>
        public static void Write(dynamic start, object[,] values)
        {
            int rows = values.GetLength(0), cols = values.GetLength(1);
            if (rows == 0 || cols == 0) return;
            var arr = Array.CreateInstance(typeof(object), new[] { rows, cols }, new[] { 1, 1 });
            for (int i = 0; i < rows; i++)
                for (int j = 0; j < cols; j++)
                    arr.SetValue(values[i, j], i + 1, j + 1);
            dynamic target = start.Resize(rows, cols);
            target.Value2 = arr;
        }

        /// <summary>엑셀 셀 값을 숫자로 (빈칸/문자는 null). 측점 형식은 Station.Parse를 쓴다.</summary>
        public static double? Number(object cell)
        {
            if (cell == null) return null;
            if (cell is double d) return d;
            return Acad.ParseNumber(Convert.ToString(cell, System.Globalization.CultureInfo.InvariantCulture));
        }

        public static void BackToCad()
        {
            try { SetForegroundWindow(Process.GetCurrentProcess().MainWindowHandle); } catch (Exception) { }
        }
    }
}

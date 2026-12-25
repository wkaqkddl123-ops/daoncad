using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DaonCad.General.Vp
{
    public enum VpSortOrder
    {
        [Core.Label("선택한 순서대로")] Picked,
        [Core.Label("위 → 아래, 같은 줄은 왼쪽부터")] TopLeft,
        [Core.Label("왼쪽 → 오른쪽, 같은 열은 아래부터")] LeftBottom,
        [Core.Label("왼쪽 → 오른쪽, 같은 열은 위부터")] LeftTop,
        [Core.Label("아래 → 위, 같은 줄은 왼쪽부터")] BottomLeft,
    }

    public enum ExportNaming
    {
        [Core.Label("도면 이름_배치 이름")] DrawingLayout,
        [Core.Label("배치 이름_도면 이름")] LayoutDrawing,
        [Core.Label("도면 이름(번호)")] DrawingNumber,
        [Core.Label("배치 이름")] Layout,
        [Core.Label("사용자 이름(번호)")] CustomNumber,
    }

    /// <summary>뷰포트 명령의 AutoCAD 없이 검사할 수 있는 계산</summary>
    public static class VpMath
    {
        /// <summary>축척 글자: "0.5", "1/100", "1:100". 0 이하나 잘못된 글자면 null.</summary>
        public static double? ParseScale(string text)
        {
            var t = (text ?? "").Trim().Replace(" ", "");
            if (t.Length == 0) return null;
            int i = t.IndexOfAny(new[] { '/', ':' });
            double v;
            if (i > 0)
            {
                if (!double.TryParse(t.Substring(0, i), NumberStyles.Float, CultureInfo.InvariantCulture, out var a)
                    || !double.TryParse(t.Substring(i + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var b) || b == 0) return null;
                v = a / b;
            }
            else if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return null;
            return v > 0 && !double.IsInfinity(v) ? v : (double?)null;
        }

        /// <summary>
        /// 경계 정렬. 기준점은 객체의 왼쪽 위 (minX, maxY). 같은 줄(열)인지는 tol 안의 차이로 본다.
        /// 돌려주는 값은 원래 번호 순서.
        /// </summary>
        public static List<int> Sort(IList<(double minX, double maxY)> keys, VpSortOrder order, double tol)
        {
            var idx = Enumerable.Range(0, keys.Count).ToList();
            if (order == VpSortOrder.Picked) return idx;
            bool rows = order == VpSortOrder.TopLeft || order == VpSortOrder.BottomLeft;
            // 줄(행)이면 Y로, 열이면 X로 묶는다
            Func<int, double> main = rows ? (Func<int, double>)(i => keys[i].maxY) : i => keys[i].minX;
            Func<int, double> sub = rows ? (Func<int, double>)(i => keys[i].minX) : i => keys[i].maxY;
            bool mainDesc = order == VpSortOrder.TopLeft;
            bool subDesc = order == VpSortOrder.LeftTop;

            var sorted = mainDesc ? idx.OrderByDescending(main).ToList() : idx.OrderBy(main).ToList();
            var groups = new List<List<int>>();
            foreach (var i in sorted)
            {
                if (groups.Count > 0 && Math.Abs(main(groups[groups.Count - 1][0]) - main(i)) <= tol) groups[groups.Count - 1].Add(i);
                else groups.Add(new List<int> { i });
            }
            return groups.SelectMany(g => subDesc ? g.OrderByDescending(sub) : g.OrderBy(sub)).ToList();
        }

        /// <summary>"평면" → 평면(1), 평면(2)… 이미 있는 이름은 건너뛴다.</summary>
        public static List<string> NumberedNames(string baseName, int count, IEnumerable<string> existing)
        {
            var used = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
            var res = new List<string>();
            for (int n = 1; res.Count < count; n++)
            {
                var name = $"{baseName}({n})";
                if (used.Add(name)) res.Add(name);
            }
            return res;
        }

        /// <summary>배치를 모형 도면으로 바꿀 때 저장할 파일 이름 (확장자 없이, 파일 이름에 못 쓰는 글자는 _)</summary>
        public static string ExportName(ExportNaming mode, string drawing, string layout, int number, string custom)
        {
            string n;
            switch (mode)
            {
                case ExportNaming.LayoutDrawing: n = layout + "_" + drawing; break;
                case ExportNaming.DrawingNumber: n = $"{drawing}({number})"; break;
                case ExportNaming.Layout: n = layout; break;
                case ExportNaming.CustomNumber: n = $"{(string.IsNullOrWhiteSpace(custom) ? "모형" : custom.Trim())}({number})"; break;
                default: n = drawing + "_" + layout; break;
            }
            var bad = Path.GetInvalidFileNameChars();
            return new string(n.Select(c => bad.Contains(c) ? '_' : c).ToArray()).Trim();
        }

        /// <summary>같은 이름이 있으면 이름(2), 이름(3)…</summary>
        public static string Unique(string name, Func<string, bool> exists)
        {
            if (!exists(name)) return name;
            for (int i = 2; ; i++) if (!exists($"{name}({i})")) return $"{name}({i})";
        }

        /// <summary>두 점을 수평으로 놓는 회전각 (라디안, -π/2~π/2 — 글자가 거꾸로 서지 않게)</summary>
        public static double LevelAngle(double x1, double y1, double x2, double y2)
        {
            double a = Math.Atan2(y2 - y1, x2 - x1);
            if (a > Math.PI / 2) a -= Math.PI;
            if (a < -Math.PI / 2) a += Math.PI;
            return a;
        }

        /// <summary>좌표 문자: 측량식(X=북, Y=동)이면 X에 y값을 쓴다.</summary>
        public static string CoordText(double x, double y, int decimals, bool survey)
        {
            string f = "F" + Math.Max(0, Math.Min(8, decimals));
            return survey
                ? $"X={y.ToString(f, CultureInfo.InvariantCulture)}  Y={x.ToString(f, CultureInfo.InvariantCulture)}"
                : $"X={x.ToString(f, CultureInfo.InvariantCulture)}  Y={y.ToString(f, CultureInfo.InvariantCulture)}";
        }
    }
}

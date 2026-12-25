using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DaonCad.General.Xl;

namespace DaonCad.General.Fr
{
    public enum FrameBasis
    {
        [Core.Label("도곽 왼쪽 아래")] LeftBottom,
        [Core.Label("도곽 왼쪽 위")] LeftTop,
        [Core.Label("도곽 오른쪽 아래")] RightBottom,
        [Core.Label("도곽 오른쪽 위")] RightTop,
        [Core.Label("도곽 삽입점")] Insert,
    }

    /// <summary>등록 도곽 안의 항목: W = 위치 문자, A = 도곽 속성, B = 영역 안 속성 블록 값</summary>
    public sealed class FrameItem
    {
        public string Title = "", Kind = "W", Tag = "";
        public double X1, Y1, X2, Y2;      // 도곽 기준 좌표 영역
        public bool TopDown = true, Trim;
        public string Joiner = "", Prefix = "", Suffix = "";

        public bool Inside(double x, double y) =>
            x >= Math.Min(X1, X2) && x <= Math.Max(X1, X2) && y >= Math.Min(Y1, Y2) && y <= Math.Max(Y1, Y2);
    }

    /// <summary>
    /// 등록 도곽: 블록(외부참조 포함, Kind B) 또는 도곽마다 하나씩 있는 특정 문자(Kind T).
    /// 좌표는 모두 '도곽 기준 좌표' — 블록은 블록 정의 좌표, 문자는 등록한 문자의 삽입점·각도·높이 기준.
    /// </summary>
    public sealed class FrameDef
    {
        public string Kind = "B", Name = "";
        public double RefHeight = 1;
        public double X1, Y1, X2, Y2;
        public bool HasArea, HasOrigin, Enabled = true;
        public double OX, OY;
        public List<FrameItem> Items = new List<FrameItem>();

        public string Label => (Kind == "T" ? "문자 '" + Name + "'" : Name) + (Enabled ? "" : " (끔)");

        public FrameItem Item(string title) => Items.FirstOrDefault(i => string.Equals(i.Title, title, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 도곽 등록 목록 저장: %APPDATA%\DaonCAD\frames\frames.tsv (테스트는 DAONCAD_SETTINGS_DIR 옆).
    /// F 줄 = 도곽, 그 아래 I 줄 = 항목.
    /// </summary>
    public static class FrameStore
    {
        public static string Folder
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("DAONCAD_SETTINGS_DIR");
                return string.IsNullOrEmpty(env) ? Path.Combine(Core.UserPrefs.Folder, "frames") : Path.Combine(env, "frames");
            }
        }

        public static string FilePath => Path.Combine(Folder, "frames.tsv");

        private static string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);
        private static double D(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0;
        private static bool B(string s) => s == "1" || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase);
        private static string B(bool v) => v ? "1" : "0";

        public static string Format(IEnumerable<FrameDef> defs)
        {
            var rows = new List<string[]> { new[] { "#다온CAD 도곽 등록", "F=도곽(종류 B 블록/T 문자, 이름, 기준 높이, 영역, 원점, 사용) I=항목(제목, 종류 W/A/B, 태그, 영역, 위→아래, 사이 글자, 공백 제거, 머리말, 꼬리말)" } };
            foreach (var d in defs)
            {
                rows.Add(new[] { "F", d.Kind, d.Name, F(d.RefHeight), F(d.X1), F(d.Y1), F(d.X2), F(d.Y2), B(d.HasArea), F(d.OX), F(d.OY), B(d.HasOrigin), B(d.Enabled) });
                foreach (var i in d.Items)
                    rows.Add(new[] { "I", i.Title, i.Kind, i.Tag, F(i.X1), F(i.Y1), F(i.X2), F(i.Y2), B(i.TopDown), i.Joiner, B(i.Trim), i.Prefix, i.Suffix });
            }
            return XlText.ToCsv(rows, '\t');
        }

        public static List<FrameDef> Parse(string text)
        {
            var res = new List<FrameDef>();
            foreach (var r in XlText.ParseCsv(text))
            {
                if (r.Length == 0) continue;
                string At(int k) => k < r.Length ? r[k] : "";
                if (r[0] == "F")
                    res.Add(new FrameDef
                    {
                        Kind = At(1) == "T" ? "T" : "B", Name = At(2), RefHeight = D(At(3)) > 0 ? D(At(3)) : 1,
                        X1 = D(At(4)), Y1 = D(At(5)), X2 = D(At(6)), Y2 = D(At(7)), HasArea = B(At(8)),
                        OX = D(At(9)), OY = D(At(10)), HasOrigin = B(At(11)), Enabled = At(12) == "" || B(At(12)),
                    });
                else if (r[0] == "I" && res.Count > 0)
                    res[res.Count - 1].Items.Add(new FrameItem
                    {
                        Title = At(1), Kind = At(2) == "A" || At(2) == "B" ? At(2) : "W", Tag = At(3),
                        X1 = D(At(4)), Y1 = D(At(5)), X2 = D(At(6)), Y2 = D(At(7)),
                        TopDown = At(8) == "" || B(At(8)), Joiner = At(9), Trim = B(At(10)), Prefix = At(11), Suffix = At(12),
                    });
            }
            return res;
        }

        public static List<FrameDef> Load() => File.Exists(FilePath) ? Parse(File.ReadAllText(FilePath, Encoding.UTF8)) : new List<FrameDef>();

        public static void Save(List<FrameDef> defs)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, Format(defs), new UTF8Encoding(true));
        }

        /// <summary>모든 도곽 항목 제목 (등록 순서, 중복 없이)</summary>
        public static List<string> Titles(IEnumerable<FrameDef> defs) =>
            defs.SelectMany(d => d.Items.Select(i => i.Title)).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>도곽 명령의 AutoCAD 없이 검사할 수 있는 계산</summary>
    public static class FrameMath
    {
        /// <summary>도곽 네 모서리(LB, RB, RT, LT)와 삽입점 중 정렬 기준점</summary>
        public static (double x, double y) Basis((double x, double y)[] corners, (double x, double y) insert, FrameBasis b)
        {
            switch (b)
            {
                case FrameBasis.LeftTop: return (corners.Min(c => c.x), corners.Max(c => c.y));
                case FrameBasis.RightBottom: return (corners.Max(c => c.x), corners.Min(c => c.y));
                case FrameBasis.RightTop: return (corners.Max(c => c.x), corners.Max(c => c.y));
                case FrameBasis.Insert: return insert;
                default: return (corners.Min(c => c.x), corners.Min(c => c.y));
            }
        }

        /// <summary>영역 안 문자들 합치기: 위 → 아래(같은 줄은 왼쪽부터) 또는 왼쪽 → 오른쪽</summary>
        public static string Join(IEnumerable<(double x, double y, double h, string text)> texts, bool topDown, string joiner, bool trim)
        {
            var list = texts.Where(t => !string.IsNullOrEmpty(t.text)).ToList();
            IEnumerable<(double x, double y, double h, string text)> sorted;
            if (topDown)
            {
                double tol = list.Count == 0 ? 0 : list.Average(t => t.h) * 0.5;
                sorted = XlText.Sort(list.Select(t => (t.x, t.y, t.text)).ToList(), XlTextOrder.RowsTop, tol).Select(i => list[i]);
            }
            else sorted = list.OrderBy(t => t.x).ThenByDescending(t => t.y);
            var s = string.Join(joiner ?? "", sorted.Select(t => t.text.Trim()));
            return trim ? s.Replace(" ", "") : s;
        }

        /// <summary>항목 값에 머리말·꼬리말 (값이 비면 빈 글자)</summary>
        public static string Decorate(FrameItem it, string value) =>
            string.IsNullOrEmpty(value) ? "" : (it.Prefix ?? "") + (it.Trim ? value.Replace(" ", "") : value) + (it.Suffix ?? "");

        /// <summary>번호 글자: 머리말 + 0 채운 숫자, 또는 사용자 글자의 '?'를 숫자로</summary>
        public static string Number(string prefix, int start, int step, int index, int digits, string custom = null)
        {
            var n = (start + step * index).ToString(new string('0', Math.Max(1, digits)), CultureInfo.InvariantCulture);
            if (!string.IsNullOrEmpty(custom)) return custom.Contains("?") ? custom.Replace("?", n) : custom + n;
            return (prefix ?? "") + n;
        }

        /// <summary>글자 속 마지막 숫자를 by만큼 바꾼다 (0 채움 자리 수 유지, 음수는 0에서 멈춤). 숫자가 없으면 그대로.</summary>
        public static string Increment(string s, int by)
        {
            s = s ?? "";
            int end = s.Length - 1;
            while (end >= 0 && !char.IsDigit(s[end])) end--;
            if (end < 0) return s;
            int start = end;
            while (start > 0 && char.IsDigit(s[start - 1])) start--;
            var digits = s.Substring(start, end - start + 1);
            if (!long.TryParse(digits, out var n)) return s;
            var v = Math.Max(0, n + by).ToString(new string('0', digits.Length), CultureInfo.InvariantCulture);
            return s.Substring(0, start) + v + s.Substring(end + 1);
        }

        /// <summary>축척 글자: 도곽 축척 × 배수, 머리말, 천 단위 쉼표</summary>
        public static string Scale(double blockScale, double mult, string prefix, bool thousands)
        {
            double v = Math.Abs(blockScale) * (mult == 0 ? 1 : mult);
            var r = Math.Round(v, 6);
            string s = r == Math.Round(r) ? r.ToString(thousands ? "#,##0" : "0", CultureInfo.InvariantCulture) : r.ToString(thousands ? "#,##0.######" : "0.######", CultureInfo.InvariantCulture);
            return (prefix ?? "") + s;
        }

        /// <summary>파일 이름으로 쓸 수 없는 글자를 _로, 앞뒤 공백·마침표 정리</summary>
        public static string SafeName(string s)
        {
            var bad = Path.GetInvalidFileNameChars();
            var t = new string((s ?? "").Select(c => bad.Contains(c) ? '_' : c).ToArray()).Replace("\n", " ").Trim().TrimEnd('.', ' ');
            return t.Length == 0 ? "이름없음" : t;
        }

        /// <summary>새 이름이 겹치면 (2), (3)… — taken은 이미 쓰인 이름(대소문자 무시)</summary>
        public static string Unique(string name, ISet<string> taken)
        {
            if (!taken.Contains(name)) { taken.Add(name); return name; }
            for (int i = 2; ; i++)
            {
                var n = $"{name}({i})";
                if (!taken.Contains(n)) { taken.Add(n); return n; }
            }
        }

        /// <summary>
        /// 재배치 위치: n번째 도곽의 왼쪽 아래를 둘 점. 가로 배치면 한 줄에 count개(오른쪽으로, 줄은 아래로),
        /// 세로 배치면 한 열에 count개(아래로, 열은 오른쪽으로). 칸 크기 = 가장 큰 도곽 + 간격.
        /// start는 첫 도곽 왼쪽 위.
        /// </summary>
        public static (double x, double y) Grid(int index, int count, bool horizontal, double cellW, double cellH, double gapX, double gapY, double sx, double sy, double h)
        {
            count = Math.Max(1, count);
            int a = index % count, b = index / count;
            int col = horizontal ? a : b, row = horizontal ? b : a;
            return (sx + col * (cellW + gapX), sy - row * (cellH + gapY) - h);
        }

        /// <summary>
        /// 방향 이동: 현재 도곽 가운데에서 dir 방향(1=오른쪽,2=위,3=왼쪽,4=아래)으로 가장 가까운 도곽. 없으면 -1.
        /// 정면(±45°) 안 도곽 중 거리 + 옆으로 벗어난 정도로 고른다.
        /// </summary>
        public static int Neighbor(IList<(double x, double y)> centers, int cur, int dir)
        {
            var (cx, cy) = centers[cur];
            int best = -1; double bestScore = double.MaxValue;
            for (int i = 0; i < centers.Count; i++)
            {
                if (i == cur) continue;
                double dx = centers[i].x - cx, dy = centers[i].y - cy;
                double along = dir == 1 ? dx : dir == 3 ? -dx : dir == 2 ? dy : -dy;
                double side = dir == 1 || dir == 3 ? Math.Abs(dy) : Math.Abs(dx);
                if (along <= 1e-9 || side > along) continue;
                double score = along + side * 2;
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }
    }
}

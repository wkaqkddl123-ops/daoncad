using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace DaonCad.General.Layer
{
    /// <summary>표준·즐겨찾기 목록의 레이어 한 줄. 색상은 "번호" 또는 "R,G,B", 선가중치는 mm 글자("0.25", 빈칸 = 기본값).</summary>
    public sealed class StdLayer
    {
        public string Field = "", Group = "", Name = "", Color = "7", Linetype = "Continuous", LineWeight = "", Desc = "";
        public bool Plot = true;

        public StdLayer Clone() => (StdLayer)MemberwiseClone();

        public override string ToString() => Name;
    }

    /// <summary>
    /// 표준 레이어 목록 (분야 › 공종 › 레이어). 내장 다온CAD 기본 목록, 사용자 정의 목록,
    /// 엑셀·TSV로 가져온 목록(예: 공식 CALS 목록)을 같은 형식으로 다룬다. AutoCAD 없이 쓰는 순수 로직.
    /// </summary>
    public sealed class StdCatalog
    {
        public string Title = "";
        public string Path;                       // 내장 목록이면 null
        public List<StdLayer> Layers = new List<StdLayer>();

        public static readonly string[] Header = { "분야", "공종", "레이어", "색상", "선종류", "선가중치", "플롯", "설명" };

        public IEnumerable<string> Fields() => Layers.Select(l => l.Field).Distinct(StringComparer.OrdinalIgnoreCase);

        public IEnumerable<string> Groups(string field) =>
            Layers.Where(l => string.Equals(l.Field, field, StringComparison.OrdinalIgnoreCase)).Select(l => l.Group).Distinct(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// 검색: 띄어쓰기로 나눈 낱말이 모두 레이어 이름이나 설명에 들어 있는 것.
        /// field/group이 null이면 전체에서 찾는다.
        /// </summary>
        public List<StdLayer> Find(string text, string field = null, string group = null) =>
            Layers.Where(l => (field == null || string.Equals(l.Field, field, StringComparison.OrdinalIgnoreCase))
                              && (group == null || string.Equals(l.Group, group, StringComparison.OrdinalIgnoreCase))
                              && Matches(l, text)).ToList();

        public static bool Matches(StdLayer l, string text)
        {
            var words = (text ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            return words.All(w => l.Name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0
                                  || l.Desc.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0
                                  || l.Group.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public StdLayer Get(string name) =>
            Layers.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));

        // ── 읽기·쓰기 ──────────────────────────────────────────────────────

        /// <summary>
        /// 표 형태(엑셀 범위·TSV·CSV 줄)를 읽는다. 첫 줄에 머리글이 있으면 열 이름으로 찾고
        /// (분야/공종·분류/레이어·이름/색상/선종류/선가중치/플롯/설명), 없으면 위 순서대로 본다.
        /// 레이어 열만 있어도 된다. 이름이 비었거나 쓸 수 없는 이름인 줄은 bad에 센다.
        /// </summary>
        public static StdCatalog FromRows(IEnumerable<string[]> rows, string title, out int bad, string defaultField = "가져온 목록")
        {
            var cat = new StdCatalog { Title = title };
            bad = 0;
            int[] col = null;
            foreach (var raw in rows)
            {
                var r = raw.Select(c => (c ?? "").Trim()).ToArray();
                if (r.All(c => c.Length == 0)) continue;
                if (col == null)
                {
                    col = HeaderColumns(r);
                    if (col != null) continue;
                    col = r.Length == 1 ? new[] { -1, -1, 0, -1, -1, -1, -1, -1 } : Enumerable.Range(0, Header.Length).ToArray();
                }
                string At(int k) => col[k] >= 0 && col[k] < r.Length ? r[col[k]] : "";
                var name = At(2);
                if (name.Length == 0 || !LayerNaming.IsValid(name)) { bad++; continue; }
                var l = new StdLayer
                {
                    Field = At(0).Length > 0 ? At(0) : defaultField,
                    Group = At(1).Length > 0 ? At(1) : "일반",
                    Name = name,
                    Desc = At(7),
                };
                var c = At(3);
                if (c.Length > 0 && LayerNaming.ParseColor(c, out _, out _, out _, out _)) l.Color = c;
                if (At(4).Length > 0) l.Linetype = At(4);
                var lw = At(5);
                if (lw.Length > 0 && LayerNaming.ParseLineWeight(lw) is int w && w >= 0) l.LineWeight = (w / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                l.Plot = ParsePlot(At(6));
                cat.Layers.Add(l);
            }
            return cat;
        }

        /// <summary>머리글 줄이면 열 번호 배열(없는 열은 -1), 아니면 null</summary>
        private static int[] HeaderColumns(string[] r)
        {
            string[][] names =
            {
                new[] { "분야", "field", "discipline" },
                new[] { "공종", "분류", "group", "category" },
                new[] { "레이어", "레이어명", "레이어 이름", "이름", "layer", "name" },
                new[] { "색상", "색", "color" },
                new[] { "선종류", "linetype" },
                new[] { "선가중치", "선굵기", "lineweight" },
                new[] { "플롯", "출력", "plot" },
                new[] { "설명", "내용", "description", "desc" },
            };
            var col = names.Select(ns => Array.FindIndex(r, c => ns.Any(n => string.Equals(c, n, StringComparison.OrdinalIgnoreCase)))).ToArray();
            return col[2] >= 0 ? col : null;
        }

        public static bool ParsePlot(string s)
        {
            var t = (s ?? "").Trim().ToLowerInvariant();
            return !(t == "x" || t == "n" || t == "no" || t == "0" || t == "false" || t == "아니오" || t == "안함" || t == "비출력");
        }

        public static StdCatalog Parse(string text, string title, out int bad) =>
            FromRows(LayerNaming.SplitLines(text), title, out bad);

        public string Format()
        {
            var sb = new StringBuilder();
            sb.Append(string.Join("\t", Header)).Append("\r\n");
            foreach (var l in Layers)
                sb.Append(string.Join("\t", new[] { l.Field, l.Group, l.Name, l.Color, l.Linetype, l.LineWeight, l.Plot ? "" : "X", l.Desc }.Select(Clean))).Append("\r\n");
            return sb.ToString();
        }

        private static string Clean(string s) => (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

        public static StdCatalog Load(string path, string title = null)
        {
            var c = Parse(File.ReadAllText(path, Encoding.UTF8), title ?? System.IO.Path.GetFileNameWithoutExtension(path), out _);
            c.Path = path;
            return c;
        }

        public void Save(string path = null)
        {
            path = path ?? Path;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            File.WriteAllText(path, Format(), new UTF8Encoding(true));
            Path = path;
        }

        /// <summary>내장 다온CAD 기본 목록 (Resources/std_layers.tsv)</summary>
        public static StdCatalog Builtin()
        {
            using (var s = typeof(StdCatalog).Assembly.GetManifestResourceStream("DaonCad.std_layers.tsv"))
            using (var r = new StreamReader(s, Encoding.UTF8))
                return Parse(r.ReadToEnd(), BuiltinTitle, out _);
        }

        public const string BuiltinTitle = "다온CAD 기본";
        public const string UserTitle = "사용자 정의";
    }

    /// <summary>
    /// 사용자 레이어 자료 폴더: %APPDATA%\DaonCAD\layers (테스트는 DAONCAD_SETTINGS_DIR 옆 layers).
    /// favorites.tsv = 즐겨찾기(분류 = 공종 열), user.tsv = 사용자 정의 표준, 그 밖의 *.tsv = 가져온 표준 목록.
    /// </summary>
    public static class LayerLibrary
    {
        public static string Folder
        {
            get
            {
                var env = Environment.GetEnvironmentVariable("DAONCAD_SETTINGS_DIR");
                return string.IsNullOrEmpty(env)
                    ? Path.Combine(Core.UserPrefs.Folder, "layers")
                    : Path.Combine(env, "layers");
            }
        }

        public static string FavoritesPath => Path.Combine(Folder, "favorites.tsv");
        public static string UserPath => Path.Combine(Folder, "user.tsv");

        /// <summary>쓸 수 있는 표준 목록: 내장 기본 → 사용자 정의 → 가져온 목록들</summary>
        public static List<StdCatalog> Catalogs()
        {
            var list = new List<StdCatalog> { StdCatalog.Builtin(), User() };
            if (Directory.Exists(Folder))
                foreach (var f in Directory.GetFiles(Folder, "*.tsv").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
                {
                    var n = Path.GetFileName(f);
                    if (n.Equals("favorites.tsv", StringComparison.OrdinalIgnoreCase) || n.Equals("user.tsv", StringComparison.OrdinalIgnoreCase)) continue;
                    try { list.Add(StdCatalog.Load(f)); } catch (IOException) { }
                }
            return list;
        }

        public static StdCatalog User()
        {
            var c = File.Exists(UserPath) ? StdCatalog.Load(UserPath, StdCatalog.UserTitle) : new StdCatalog { Title = StdCatalog.UserTitle, Path = UserPath };
            c.Title = StdCatalog.UserTitle;
            return c;
        }

        /// <summary>즐겨찾기. 처음이면 '기본' 분류에 레이어 0 하나.</summary>
        public static StdCatalog Favorites()
        {
            if (File.Exists(FavoritesPath)) return StdCatalog.Load(FavoritesPath, "즐겨찾기");
            var c = new StdCatalog { Title = "즐겨찾기", Path = FavoritesPath };
            c.Layers.Add(new StdLayer { Field = "즐겨찾기", Group = "기본", Name = "0" });
            return c;
        }

        /// <summary>가져온 목록 저장 경로 (이름에 못 쓰는 글자는 _)</summary>
        public static string ImportPath(string title)
        {
            var bad = Path.GetInvalidFileNameChars();
            var safe = new string(title.Select(ch => bad.Contains(ch) ? '_' : ch).ToArray()).Trim();
            if (safe.Length == 0 || safe.Equals("favorites", StringComparison.OrdinalIgnoreCase) || safe.Equals("user", StringComparison.OrdinalIgnoreCase)) safe = "가져온목록_" + safe;
            return Path.Combine(Folder, safe + ".tsv");
        }
    }

    /// <summary>색상 글자("번호" 또는 "R,G,B") → 화면 표시용 RGB. 캐드 색상표(ACI)를 계산으로 근사한다.</summary>
    public static class AciColor
    {
        public static (byte r, byte g, byte b) ToRgb(string color)
        {
            if (!LayerNaming.ParseColor(color, out var aci, out var r, out var g, out var b)) return (255, 255, 255);
            return aci > 0 ? ToRgb(aci) : (r, g, b);
        }

        public static (byte r, byte g, byte b) ToRgb(int aci)
        {
            switch (aci)
            {
                case 1: return (255, 0, 0);
                case 2: return (255, 255, 0);
                case 3: return (0, 255, 0);
                case 4: return (0, 255, 255);
                case 5: return (0, 0, 255);
                case 6: return (255, 0, 255);
                case 8: return (128, 128, 128);
                case 9: return (192, 192, 192);
            }
            if (aci >= 250 && aci <= 255) { var v = (byte)(51 + (aci - 250) * 40.8); return (v, v, v); }
            if (aci < 10 || aci > 249) return (255, 255, 255);
            double hue = (aci / 10 - 1) * 15.0, val = new[] { 255, 165, 127, 76, 38 }[(aci % 10) / 2] / 255.0, sat = aci % 2 == 1 ? 0.5 : 1.0;
            double c = val * sat, x = c * (1 - Math.Abs(hue / 60 % 2 - 1)), m = val - c;
            double rr = 0, gg = 0, bb = 0;
            if (hue < 60) { rr = c; gg = x; }
            else if (hue < 120) { rr = x; gg = c; }
            else if (hue < 180) { gg = c; bb = x; }
            else if (hue < 240) { gg = x; bb = c; }
            else if (hue < 300) { rr = x; bb = c; }
            else { rr = c; bb = x; }
            byte B(double t) => (byte)Math.Round((t + m) * 255);
            return (B(rr), B(gg), B(bb));
        }
    }

    /// <summary>즐겨찾기 분류 다루기 (분류 = Group, 분류 순서 = 처음 나온 순서)</summary>
    public static class Favorites
    {
        public static List<string> Categories(StdCatalog fav) =>
            fav.Layers.Select(l => l.Group).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>분류에 레이어 추가. 같은 분류에 같은 이름이 있으면 특성만 바꾼다. 추가했으면 true.</summary>
        public static bool Add(StdCatalog fav, string category, StdLayer l)
        {
            var copy = l.Clone();
            copy.Field = "즐겨찾기";
            copy.Group = category;
            int i = fav.Layers.FindIndex(x => Same(x, category, l.Name));
            if (i >= 0) { fav.Layers[i] = copy; return false; }
            int last = fav.Layers.FindLastIndex(x => string.Equals(x.Group, category, StringComparison.OrdinalIgnoreCase));
            fav.Layers.Insert(last >= 0 ? last + 1 : fav.Layers.Count, copy);
            return true;
        }

        public static bool Remove(StdCatalog fav, string category, string name) =>
            fav.Layers.RemoveAll(x => Same(x, category, name)) > 0;

        /// <summary>다른 분류로 옮기거나(copy=false) 복사</summary>
        public static void MoveTo(StdCatalog fav, string from, string name, string to, bool copy)
        {
            var l = fav.Layers.FirstOrDefault(x => Same(x, from, name));
            if (l == null || string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) return;
            if (!copy) Remove(fav, from, name);
            Add(fav, to, l);
        }

        public static void RenameCategory(StdCatalog fav, string from, string to)
        {
            foreach (var l in fav.Layers.Where(x => string.Equals(x.Group, from, StringComparison.OrdinalIgnoreCase))) l.Group = to;
        }

        public static int RemoveCategory(StdCatalog fav, string category) =>
            fav.Layers.RemoveAll(x => string.Equals(x.Group, category, StringComparison.OrdinalIgnoreCase));

        private static bool Same(StdLayer x, string category, string name) =>
            string.Equals(x.Group, category, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 표준 레이어 변환표 (다스의 표준레이어 변환 참고): 첫 줄 = 기준 이름들(예: 다온CAD | CALS | 사내),
    /// 줄마다 같은 뜻의 레이어 이름. 한 기준에서 다른 기준으로 도면 레이어 이름을 바꾸는 계획을 만든다.
    /// </summary>
    public static class StdConvert
    {
        /// <summary>
        /// 변환 계획. 도면에 있는 레이어 중 from 열 이름과 같은 것(대소문자 무시)을 to 열 이름으로.
        /// from 열에 와일드카드(*,?)가 있으면 패턴으로 비교한다. to가 비었거나 같으면 뺀다.
        /// </summary>
        public static List<(string from, string to)> Plan(IList<string[]> table, int fromCol, int toCol, IEnumerable<string> drawingLayers)
        {
            var plan = new List<(string, string)>();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var layers = drawingLayers.ToList();
            foreach (var row in table.Skip(1))
            {
                string f = fromCol < row.Length ? (row[fromCol] ?? "").Trim() : "";
                string t = toCol < row.Length ? (row[toCol] ?? "").Trim() : "";
                if (f.Length == 0 || t.Length == 0 || !LayerNaming.IsValid(t)) continue;
                bool wild = f.IndexOfAny(new[] { '*', '?' }) >= 0;
                foreach (var n in layers)
                {
                    if (used.Contains(n) || n == "0") continue;
                    if (wild ? !Wild(n, f) : !string.Equals(n, f, StringComparison.OrdinalIgnoreCase)) continue;
                    if (string.Equals(n, t, StringComparison.OrdinalIgnoreCase)) continue;
                    plan.Add((n, t));
                    used.Add(n);
                }
            }
            return plan;
        }

        private static bool Wild(string name, string pattern) =>
            System.Text.RegularExpressions.Regex.IsMatch(name,
                "^" + System.Text.RegularExpressions.Regex.Escape(pattern).Replace(@"\*", ".*").Replace(@"\?", ".") + "$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
    }
}

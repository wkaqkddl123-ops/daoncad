using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace DaonCad.Core
{
    /// <summary>사용자별 즐겨찾기/최근 사용 명령(내부 ID). %APPDATA%\DaonCAD\prefs.txt 에 한 줄씩 저장.</summary>
    public static class UserPrefs
    {
        private const int MaxRecent = 20;

        public static string Folder { get; } =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DaonCAD");

        private static string FilePath => Path.Combine(Folder, "prefs.txt");

        private static readonly List<string> _favorites = new List<string>();
        private static readonly List<string> _recent = new List<string>();
        private static bool _loaded;

        /// <summary>즐겨찾기나 최근 목록이 바뀌면 발생</summary>
        public static event EventHandler Changed;

        private static bool _autoPalette = true;
        private static bool _hidePvTabs = true;
        private static bool _palettePlaced;

        /// <summary>다온PV 플러그인 자체 리본 탭을 숨기고 다온CAD의 "다온PV" 탭만 쓸지 (기본: 켬)</summary>
        public static bool HideDaonPvTabs
        {
            get { EnsureLoaded(); return _hidePvTabs; }
            set { EnsureLoaded(); _hidePvTabs = value; Save(); }
        }

        /// <summary>팔레트를 한 번이라도 띄웠는지 (그 뒤로는 AutoCAD가 기억한 위치를 그대로 쓴다)</summary>
        public static bool PalettePlaced
        {
            get { EnsureLoaded(); return _palettePlaced; }
            set { EnsureLoaded(); _palettePlaced = value; Save(); }
        }

        /// <summary>AutoCAD를 켜면 명령 팔레트를 바로 띄울지 (기본: 켬)</summary>
        public static bool AutoShowPalette
        {
            get { EnsureLoaded(); return _autoPalette; }
            set { EnsureLoaded(); _autoPalette = value; Save(); }
        }

        public static IReadOnlyList<string> Favorites { get { EnsureLoaded(); return _favorites; } }
        public static IReadOnlyList<string> Recent { get { EnsureLoaded(); return _recent; } }

        public static bool IsFavorite(string id)
        {
            EnsureLoaded();
            return _favorites.Contains(CommandCatalog.ResolveId(id), StringComparer.OrdinalIgnoreCase);
        }

        public static void ToggleFavorite(string id)
        {
            EnsureLoaded();
            id = CommandCatalog.ResolveId(id);
            if (_favorites.RemoveAll(c => string.Equals(c, id, StringComparison.OrdinalIgnoreCase)) == 0)
                _favorites.Add(id);
            Save();
        }

        public static void AddRecent(string id)
        {
            EnsureLoaded();
            id = CommandCatalog.ResolveId(id);
            _recent.RemoveAll(c => string.Equals(c, id, StringComparison.OrdinalIgnoreCase));
            _recent.Insert(0, id);
            if (_recent.Count > MaxRecent) _recent.RemoveRange(MaxRecent, _recent.Count - MaxRecent);
            Save();
        }

        private static void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    var i = line.IndexOf(':');
                    if (i <= 0) continue;
                    var key = line.Substring(0, i);
                    var val = line.Substring(i + 1).Trim();
                    if (key == "fav") _favorites.Add(CommandCatalog.ResolveId(val));
                    else if (key == "recent") _recent.Add(CommandCatalog.ResolveId(val));
                    else if (key == "autopalette") _autoPalette = val != "0";
                    else if (key == "hidepvtabs") _hidePvTabs = val != "0";
                    else if (key == "paletteplaced") _palettePlaced = val == "1";
                }
            }
            catch (IOException) { }
        }

        private static void Save()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllLines(FilePath,
                    new[] { "autopalette:" + (_autoPalette ? "1" : "0"), "hidepvtabs:" + (_hidePvTabs ? "1" : "0"), "paletteplaced:" + (_palettePlaced ? "1" : "0") }
                        .Concat(_favorites.Select(c => "fav:" + c))
                        .Concat(_recent.Select(c => "recent:" + c)));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Changed?.Invoke(null, EventArgs.Empty);
        }
    }
}

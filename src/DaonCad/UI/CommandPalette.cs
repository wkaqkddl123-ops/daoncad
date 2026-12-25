using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DaonCad.Core;

namespace DaonCad.UI
{
    /// <summary>
    /// 팔레트 내용: 검색창 + [전체 | 즐겨찾기 | 최근] + 명령 목록.
    /// 검색은 코드, 이름(레이어 잠금), 초성(ㄹㅇㅇ ㅈㄱ) 모두 된다. 행을 클릭하면 실행, ★로 즐겨찾기.
    /// </summary>
    public sealed class CommandPalette : UserControl
    {
        private enum Mode { All, Favorites, Recent }

        private readonly TextBox _search;
        private readonly TextBlock _placeholder;
        private readonly DispatcherTimer _searchDelay;
        private readonly StackPanel _list;
        private readonly ScrollViewer _scroll;
        private readonly Dictionary<Mode, Button> _modeButtons = new Dictionary<Mode, Button>();
        private readonly HashSet<string> _collapsedTabs = new HashSet<string>();
        private readonly WrapPanel _categoryBar;
        private readonly Dictionary<string, Button> _categoryButtons = new Dictionary<string, Button>();
        private readonly WrapPanel _pvPanelBar;
        private readonly Dictionary<string, Button> _pvPanelButtons = new Dictionary<string, Button>();
        private static readonly string[] PvQuickPanels =
        {
            "설계 초안", "배열·도면변환", "구조물", "전기", "좌표·지도",
            "GeoEngine", "다온어스·AI", "결과·공유", "설정·관리"
        };
        private Mode _mode = Mode.All;
        private string _category; // null = 전체 분류
        private string _pvPanel;  // null = 다온PV의 모든 작업군
        private bool _pvScope;    // true: 다온PV(태양광) 명령, false: 다온CAD 명령
        private readonly Grid _scopeBar = new Grid();
        private readonly Dictionary<bool, Button> _scopeButtons = new Dictionary<bool, Button>();
        private readonly TextBlock _title, _count;
        private const int MaxRenderedSearchResults = 80;

        public CommandPalette()
        {
            Background = DaonTheme.Background;
            FontFamily = Neon.Body;
            FontSize = 12;

            var root = new DockPanel { LastChildFill = true };

            // 한 글자마다 수백 개 행을 즉시 만들면 AutoCAD UI가 멈춘 것처럼 보인다.
            // 짧은 입력 휴지 시간 뒤에 한 번만 다시 그린다.
            _searchDelay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            _searchDelay.Tick += (s, e) =>
            {
                _searchDelay.Stop();
                if (_search.Text.Length > 0) Refresh();
            };
            foreach (var tab in CommandCatalog.Tabs) _collapsedTabs.Add(tab);

            // 머리글: 네온 제목 + 아래 시안 선
            _count = new TextBlock { Foreground = Neon.B(Neon.Magenta), FontFamily = Neon.Mono, VerticalAlignment = VerticalAlignment.Center, ToolTip = "구현된 명령 / 전체 명령" };
            _title = new TextBlock
            {
                Text = "다온CAD 네비게이터",
                Foreground = Neon.B(Neon.Cyan),
                FontFamily = Neon.Mono,
                FontSize = 17,
                FontWeight = FontWeights.Bold,
            };
            var header = new Border
            {
                Background = DaonTheme.Background,
                BorderBrush = Neon.B(Neon.Line),
                BorderThickness = new Thickness(0, 0, 0, 2),
                Padding = new Thickness(12, 10, 12, 8),
                Child = new DockPanel
                {
                    Children =
                    {
                        Dock(_count, System.Windows.Controls.Dock.Right),
                        _title,
                    },
                },
            };
            DockPanel.SetDock(header, System.Windows.Controls.Dock.Top);
            root.Children.Add(header);

            // 다온PV | 다온CAD 전환 (다온PV 플러그인이 로드됐을 때만 보인다)
            foreach (var (pv, text) in new[] { (true, "☀ 다온PV"), (false, "◆ 다온CAD") })
            {
                var b = new Button { Content = text, Template = Neon.FlatTemplate(), FontFamily = Neon.Mono, FontWeight = FontWeights.Bold, Padding = new Thickness(0, 6, 0, 6), Margin = new Thickness(1, 0, 1, 0), Cursor = Cursors.Hand };
                b.Click += (s, e) => { _pvScope = pv; _scopeTouched = true; _category = null; _pvPanel = null; _mode = Mode.All; _search.Clear(); Refresh(); };
                _scopeButtons[pv] = b;
                _scopeBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Grid.SetColumn(b, _scopeBar.ColumnDefinitions.Count - 1);
                _scopeBar.Children.Add(b);
            }
            _scopeBar.Margin = new Thickness(8, 8, 8, 0);
            DockPanel.SetDock(_scopeBar, System.Windows.Controls.Dock.Top);
            root.Children.Add(_scopeBar);

            // 검색창
            _search = new TextBox
            {
                Padding = new Thickness(8, 6, 8, 6),
                BorderThickness = new Thickness(1),
                BorderBrush = Neon.B(Neon.Cyan, 0x90),
                Background = DaonTheme.Surface,
                Foreground = Neon.B(Neon.Cyan),
                CaretBrush = Neon.B(Neon.Cyan),
                FontFamily = Neon.Mono,
            };
            _placeholder = new TextBlock
            {
                Text = "> 명령 검색  (PFV, 종단, ㅈㄷ)_",
                FontFamily = Neon.Mono,
                Foreground = DaonTheme.SubText,
                Margin = new Thickness(11, 7, 0, 0),
                IsHitTestVisible = false,
            };
            _search.TextChanged += (s, e) =>
            {
                _placeholder.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                _searchDelay.Stop();
                if (_search.Text.Length == 0) Refresh();
                else _searchDelay.Start();
            };
            _search.KeyDown += OnSearchKey;
            var searchBox = new Grid { Margin = new Thickness(8, 8, 8, 4), Children = { _search, _placeholder } };
            DockPanel.SetDock(searchBox, System.Windows.Controls.Dock.Top);
            root.Children.Add(searchBox);

            // 보기 전환
            var modes = new UniformGrid3();
            foreach (var (m, text) in new[] { (Mode.All, "전체"), (Mode.Favorites, "★ 즐겨찾기"), (Mode.Recent, "최근") })
            {
                var b = new Button { Content = text, Template = Neon.FlatTemplate(), FontFamily = Neon.Mono, Padding = new Thickness(0, 5, 0, 5), Margin = new Thickness(1, 0, 1, 0), Cursor = Cursors.Hand };
                b.Click += (s, e) => { _mode = m; Refresh(); };
                _modeButtons[m] = b;
                modes.Add(b);
            }
            modes.Panel.Margin = new Thickness(8, 0, 8, 6);
            DockPanel.SetDock(modes.Panel, System.Windows.Controls.Dock.Top);
            root.Children.Add(modes.Panel);

            // 분류 선택 (리본의 분류 버튼과 같은 역할)
            _categoryBar = new WrapPanel { Margin = new Thickness(6, 0, 6, 6) };
            foreach (var cat in new string[] { null }.Concat(CommandCatalog.Tabs))
            {
                var b = new Button
                {
                    Content = cat == null ? "모두" : LockManager.LockPrefix(LockManager.IsTabLocked(cat)) + cat,
                    Template = Neon.FlatTemplate(),
                    FontFamily = Neon.Mono,
                    Padding = new Thickness(8, 3, 8, 3),
                    Margin = new Thickness(2),
                    Cursor = Cursors.Hand,
                };
                b.Click += (s, e) => ShowCategory(cat);
                _categoryButtons[cat ?? ""] = b;
                _categoryBar.Children.Add(b);
            }
            DockPanel.SetDock(_categoryBar, System.Windows.Controls.Dock.Top);
            root.Children.Add(_categoryBar);

            // 다온PV 빠른 선택: 태양광 작업군을 즐겨찾기 아래에서 바로 거른다.
            _pvPanelBar = new WrapPanel { Margin = new Thickness(6, 0, 6, 6) };
            foreach (var panel in new string[] { null }.Concat(PvQuickPanels))
            {
                var b = new Button
                {
                    Content = panel ?? "모두",
                    Template = Neon.FlatTemplate(),
                    FontFamily = Neon.Mono,
                    Padding = new Thickness(8, 3, 8, 3),
                    Margin = new Thickness(2),
                    Cursor = Cursors.Hand,
                };
                var capturedPanel = panel;
                b.Click += (s, e) => { _pvPanel = capturedPanel; _category = null; _mode = Mode.All; _search.Clear(); Refresh(); };
                _pvPanelButtons[panel ?? ""] = b;
                _pvPanelBar.Children.Add(b);
            }
            DockPanel.SetDock(_pvPanelBar, System.Windows.Controls.Dock.Top);
            root.Children.Add(_pvPanelBar);

            // 하단 안내
            var footer = new TextBlock
            {
                Text = "클릭: 실행   ★: 즐겨찾기   Enter: 첫 결과 실행",
                Foreground = DaonTheme.SubText,
                FontSize = 11,
                Margin = new Thickness(10, 4, 10, 6),
            };
            DockPanel.SetDock(footer, System.Windows.Controls.Dock.Bottom);
            root.Children.Add(footer);

            // 목록
            _list = new StackPanel();
            _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = _list };
            root.Children.Add(_scroll);

            Content = root;
            UserPrefs.Changed += (s, e) => Dispatcher.BeginInvoke(new Action(Refresh));
            Refresh();
        }

        /// <summary>전체 보기에서 한 분류만 보여준다. null이면 모든 분류.</summary>
        public void ShowCategory(string category)
        {
            _mode = Mode.All;
            _category = category == RibbonBuilder.SolarCategory ? null : category;
            _pvPanel = null;
            if (category != null) _pvScope = category == RibbonBuilder.SolarCategory;
            if (category != null) _collapsedTabs.Remove(category);
            _search.Clear();
            Refresh();
        }

        public void ShowFavorites()
        {
            _mode = Mode.Favorites;
            _search.Clear();
            Refresh();
        }

        public void ShowRecent()
        {
            _mode = Mode.Recent;
            _search.Clear();
            Refresh();
        }

        /// <summary>구현 상태가 바뀌었을 때 다시 그린다 (다온PV가 늦게 로드되면 다온PV 쪽을 기본으로)</summary>
        public void Reload()
        {
            if (RibbonBuilder.SolarLoaded && !_scopeTouched) _pvScope = true;
            Refresh();
        }
        private bool _scopeTouched;

        public void FocusSearch()
        {
            Dispatcher.BeginInvoke(new Action(() => { _search.Focus(); _search.SelectAll(); }));
        }

        private void OnSearchKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                _searchDelay.Stop();
                var first = Search(_search.Text).FirstOrDefault();
                if (first != null) CommandRunner.Run(first);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                _search.Clear();
                e.Handled = true;
            }
        }

        private bool InScope(string tab) => (tab == RibbonBuilder.SolarCategory) == _pvScope;

        private void Refresh()
        {
            // 다온PV | 다온CAD 전환
            bool solar = RibbonBuilder.SolarLoaded;
            if (!solar) _pvScope = false;
            _scopeBar.Visibility = solar ? Visibility.Visible : Visibility.Collapsed;
            foreach (var kv in _scopeButtons)
            {
                bool on = kv.Key == _pvScope;
                var c = kv.Key ? DaonTheme.ForTab(RibbonBuilder.SolarCategory) : Neon.Cyan;
                kv.Value.Background = on ? Neon.B(c) : Neon.B(c, 0x14);
                kv.Value.Foreground = on ? DaonTheme.Background : Neon.B(c);
                kv.Value.BorderBrush = Neon.B(c, on ? (byte)0xFF : (byte)0x70);
            }
            var scoped = CommandCatalog.All.Where(c => InScope(c.Tab) && RibbonLayout.IsMenuVisible(c)).ToList();
            _title.Text = _pvScope ? "다온PV 네비게이터" : "다온CAD 네비게이터";
            _count.Text = $"[{scoped.Count(c => c.IsImplemented)}/{scoped.Count}]";

            foreach (var kv in _modeButtons)
            {
                bool on = kv.Key == _mode && _search.Text.Length == 0;
                kv.Value.Background = on ? Neon.B(Neon.Magenta, 0x30) : DaonTheme.Surface;
                kv.Value.Foreground = on ? Neon.B(Neon.Magenta) : DaonTheme.SubText;
                kv.Value.BorderBrush = on ? Neon.B(Neon.Magenta) : DaonTheme.Border;
            }

            bool showCategories = _mode == Mode.All && _search.Text.Length == 0 && !_pvScope;
            _categoryBar.Visibility = showCategories ? Visibility.Visible : Visibility.Collapsed;
            foreach (var kv in _categoryButtons)
            {
                var cat = kv.Key.Length == 0 ? null : kv.Key;
                kv.Value.Visibility = cat == RibbonBuilder.SolarCategory ? Visibility.Collapsed : Visibility.Visible;
                var color = cat == null ? DaonTheme.Brand : DaonTheme.ForTab(cat);
                bool on = cat == _category;
                kv.Value.Background = on ? Neon.B(color) : Neon.B(color, 0x12);
                kv.Value.Foreground = on ? DaonTheme.Background : Neon.B(color);
                kv.Value.BorderBrush = Neon.B(color, on ? (byte)0xFF : (byte)0x80);
            }

            bool showPvPanels = _mode == Mode.All && _search.Text.Length == 0 && _pvScope;
            _pvPanelBar.Visibility = showPvPanels ? Visibility.Visible : Visibility.Collapsed;
            foreach (var kv in _pvPanelButtons)
            {
                var panel = kv.Key.Length == 0 ? null : kv.Key;
                bool on = panel == _pvPanel;
                var color = DaonTheme.ForTab(RibbonBuilder.SolarCategory);
                kv.Value.Background = on ? Neon.B(color) : Neon.B(color, 0x12);
                kv.Value.Foreground = on ? DaonTheme.Background : Neon.B(color);
                kv.Value.BorderBrush = Neon.B(color, on ? (byte)0xFF : (byte)0x80);
            }

            _list.Children.Clear();
            var query = _search.Text.Trim();

            if (query.Length > 0)
            {
                var hits = Search(query).ToList();
                if (hits.Count == 0) AddNote("검색 결과가 없습니다.");
                else if (hits.Count > MaxRenderedSearchResults)
                    AddNote($"검색 결과 {hits.Count}개 · 상위 {MaxRenderedSearchResults}개 표시 (검색어를 더 입력하세요)");
                else AddNote($"검색 결과 {hits.Count}개");
                foreach (var c in hits.Take(MaxRenderedSearchResults)) _list.Children.Add(Row(c, showPath: true));
            }
            else if (_mode == Mode.Favorites)
            {
                var favs = UserPrefs.Favorites.Select(CommandCatalog.Find).Where(c => c != null && RibbonLayout.IsMenuVisible(c)).ToList();
                if (favs.Count == 0) AddNote("명령 오른쪽의 ☆을 눌러 즐겨찾기에 추가하세요.");
                foreach (var c in favs) _list.Children.Add(Row(c, showPath: true));
            }
            else if (_mode == Mode.Recent)
            {
                var recent = UserPrefs.Recent.Select(CommandCatalog.Find).Where(c => c != null).ToList();
                if (recent.Count == 0) AddNote("최근 실행한 명령이 없습니다.");
                foreach (var c in recent) _list.Children.Add(Row(c, showPath: true));
            }
            else
            {
                BuildTree();
            }
            _scroll.ScrollToTop();
        }

        private void BuildTree()
        {
            foreach (var tab in CommandCatalog.Tabs.Where(t => InScope(t) && (_category == null || t == _category)))
            {
                var color = DaonTheme.ForTab(tab);
                bool collapsed = _category == null && _collapsedTabs.Contains(tab);
                // 네비게이터와 리본은 반드시 같은 작업 흐름과 하위 명령 순서를 쓴다.
                // 다온PV는 자체 리본이 카탈로그 순서를 사용하므로 그 순서를 유지한다.
                var panelOrder = tab == RibbonBuilder.SolarCategory
                    ? CommandCatalog.All.Where(c => c.Tab == tab && RibbonLayout.IsMenuVisible(c)).GroupBy(c => c.Panel)
                        .Select(g => new KeyValuePair<string, IEnumerable<CommandInfo>>(g.Key, g))
                    : RibbonLayout.Plan(tab)
                        .Select(slot => new KeyValuePair<string, IEnumerable<CommandInfo>>(slot.Group, slot.Cmds));
                var panels = panelOrder
                    .Select(p => new KeyValuePair<string, List<CommandInfo>>(p.Key,
                        p.Value.Where(c => _pvPanel == null || c.Panel == _pvPanel).ToList()))
                    .Where(p => p.Value.Count > 0)
                    .ToList();
                var cmds = panels.SelectMany(p => p.Value).ToList();
                if (cmds.Count == 0) continue;

                var head = new Border
                {
                    Background = Neon.B(color, 0x14),
                    BorderBrush = DaonTheme.Frozen(color),
                    BorderThickness = new Thickness(3, 0, 0, 1),
                    Margin = new Thickness(0, 3, 0, 0),
                    Padding = new Thickness(8, 6, 8, 6),
                    Cursor = Cursors.Hand,
                    Child = new DockPanel
                    {
                        Children =
                        {
                            Dock(new TextBlock { Text = cmds.Count.ToString("00"), Foreground = Neon.B(color, 0xA0), FontFamily = Neon.Mono }, System.Windows.Controls.Dock.Right),
                            new TextBlock { Text = (collapsed ? "▸ " : "▾ ") + LockManager.LockPrefix(LockManager.IsTabLocked(tab)) + tab.ToUpperInvariant(), Foreground = Neon.B(color), FontFamily = Neon.Mono, FontWeight = FontWeights.Bold },
                        },
                    },
                };
                head.MouseLeftButtonUp += (s, e) =>
                {
                    if (!_collapsedTabs.Remove(tab)) _collapsedTabs.Add(tab);
                    Refresh();
                };
                _list.Children.Add(head);
                if (collapsed) continue;

                foreach (var panel in panels)
                {
                    _list.Children.Add(new TextBlock
                    {
                        Text = LockManager.LockPrefix(LockManager.AreAllLocked(panel.Value)) + (tab == RibbonBuilder.SolarCategory ? panel.Key : RibbonLayout.Pretty(panel.Key)),
                        Foreground = Neon.B(color, 0xC0),
                        FontFamily = Neon.Mono,
                        FontWeight = FontWeights.SemiBold,
                        Margin = new Thickness(14, 6, 0, 2),
                    });
                    foreach (var c in panel.Value) _list.Children.Add(Row(c, showPath: false));
                }
            }
        }

        private UIElement Row(CommandInfo cmd, bool showPath)
        {
            bool locked = LockManager.IsLocked(cmd);
            var textBrush = (locked || !cmd.IsImplemented) ? DaonTheme.Disabled : DaonTheme.Text;
            var star = new TextBlock
            {
                Text = UserPrefs.IsFavorite(cmd.Id) ? "★" : "☆",
                Foreground = UserPrefs.IsFavorite(cmd.Id) ? Neon.B(Neon.Yellow) : DaonTheme.Disabled,
                FontSize = 14,
                Padding = new Thickness(6, 0, 2, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                ToolTip = "즐겨찾기",
            };
            star.MouseLeftButtonUp += (s, e) => { UserPrefs.ToggleFavorite(cmd.Id); e.Handled = true; };

            var name = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            name.Children.Add(new TextBlock { Text = (locked ? "🔒 " : "") + cmd.Name, Foreground = textBrush, TextTrimming = TextTrimming.CharacterEllipsis });
            if (showPath)
                name.Children.Add(new TextBlock { Text = cmd.Tab + " › " + cmd.Panel, Foreground = DaonTheme.SubText, FontSize = 10.5 });

            var line = new DockPanel
            {
                Children =
                {
                    Dock(star, System.Windows.Controls.Dock.Right),
                    Dock(new Image { Source = IconFactory.ForCommand(cmd, 16), Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center }, System.Windows.Controls.Dock.Left),
                    Dock(new TextBlock { Text = ShortCode(cmd.Code), Width = cmd.Code.IndexOf('_') >= 0 ? 0 : 54, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = cmd.IsImplemented ? Neon.B(DaonTheme.ForTab(cmd.Tab)) : textBrush, FontFamily = Neon.Mono, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center }, System.Windows.Controls.Dock.Left),
                    name,
                },
            };

            var accent = DaonTheme.ForTab(cmd.Tab);
            var row = new Border
            {
                Padding = new Thickness(12, 3, 8, 3),
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(2, 0, 0, 0),
                Cursor = Cursors.Hand,
                Child = line,
                ToolTip = locked
                    ? $"{cmd.Name} — 잠김 (고도화 개발 진행 중)"
                    : (cmd.IsImplemented ? $"{cmd.Name} (명령: {cmd.Code})" : $"{cmd.Name} — 준비 중"),
            };
            row.MouseEnter += (s, e) => { row.Background = Neon.B(accent, 0x1C); row.BorderBrush = Neon.B(accent); };
            row.MouseLeave += (s, e) => { row.Background = Brushes.Transparent; row.BorderBrush = Brushes.Transparent; };
            row.MouseLeftButtonUp += (s, e) => CommandRunner.Run(cmd);
            return row;
        }

        /// <summary>다온PV 명령(DAON_…, TPV_…)은 머리말을 빼고 보여준다 (전체 이름은 툴팁)</summary>
        private static string ShortCode(string code)
        {
            foreach (var p in new[] { "DAON_", "TPV_" })
                if (code.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return code.Substring(p.Length);
            return code;
        }

        private void AddNote(string text) =>
            _list.Children.Add(new TextBlock { Text = text, Foreground = DaonTheme.SubText, Margin = new Thickness(12, 8, 12, 4), TextWrapping = TextWrapping.Wrap });

        // ── 검색 ──────────────────────────────────────────────

        private static IEnumerable<CommandInfo> Search(string query)
        {
            query = query.Trim();
            if (query.Length == 0) return Enumerable.Empty<CommandInfo>();
            var q = query.Replace(" ", "");
            bool chosungOnly = q.All(IsChosung);

            return CommandCatalog.All.Where(RibbonLayout.IsMenuVisible)
                .Select(c => (c, score: Score(c, q, chosungOnly)))
                .Where(x => x.score > 0)
                .OrderByDescending(x => x.score)
                .ThenBy(x => x.c.Name)
                .Select(x => x.c)
                .GroupBy(c => c.Id, StringComparer.OrdinalIgnoreCase)   // 두 탭에 있는 명령은 한 번만
                .Select(g => g.First());
        }

        private static int Score(CommandInfo c, string q, bool chosungOnly)
        {
            if (c.HasCode && string.Equals(c.Code, q, StringComparison.OrdinalIgnoreCase)) return 100;
            if (c.HasCode && c.Code.StartsWith(q, StringComparison.OrdinalIgnoreCase)) return 80;
            var name = c.Name.Replace(" ", "");
            if (name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return 60;
            if (chosungOnly && Chosung(name).Contains(q)) return 50;
            if (c.HasCode && c.Code.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return 30;
            return 0;
        }

        private static readonly char[] ChosungTable =
            "ㄱㄲㄴㄷㄸㄹㅁㅂㅃㅅㅆㅇㅈㅉㅊㅋㅌㅍㅎ".ToCharArray();

        private static bool IsChosung(char ch) => Array.IndexOf(ChosungTable, ch) >= 0;

        private static string Chosung(string s)
        {
            var chars = s.Select(ch => ch >= '가' && ch <= '힣' ? ChosungTable[(ch - '가') / 588] : ch);
            return new string(chars.ToArray());
        }

        // ── 작은 도우미 ───────────────────────────────────────

        private static UIElement Dock(UIElement e, System.Windows.Controls.Dock side)
        {
            DockPanel.SetDock(e, side);
            return e;
        }

        /// <summary>버튼 세 개를 같은 폭으로 나란히 놓는 줄</summary>
        private sealed class UniformGrid3
        {
            public readonly Grid Panel = new Grid();
            public void Add(UIElement e)
            {
                Panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Grid.SetColumn(e, Panel.ColumnDefinitions.Count - 1);
                Panel.Children.Add(e);
            }
        }
    }
}

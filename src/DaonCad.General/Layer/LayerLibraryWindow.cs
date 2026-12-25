using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DaonCad.Core;

namespace DaonCad.General.Layer
{
    /// <summary>
    /// 창이 도면에 하는 일. 창 클래스에는 AutoCAD 형식을 두지 않아 미리보기 도구에서도 만들 수 있다
    /// (실제 구현은 LayerLibraryCommands.AcadHost).
    /// </summary>
    public interface ILayerLibraryHost
    {
        HashSet<string> DrawingLayers();
        /// <summary>객체를 골라 이 레이어로 바꾼다 (명령으로 넘겨 실행)</summary>
        void Apply(StdLayer layer, string code);
        /// <summary>도면에 레이어 만들기. update면 이미 있는 레이어 특성도 목록대로. 만든 개수.</summary>
        int Create(IList<StdLayer> layers, bool update);
        /// <summary>on / off / only / current</summary>
        void SetState(IList<StdLayer> layers, string op);
        /// <summary>도면에서 객체를 골라 그 레이어들의 특성을 목록 형식으로</summary>
        List<StdLayer> FromDrawing();
        string ChooseColor(string current);
        IList<string> Linetypes();
        void ShowSettings(string code);
        bool SingleClick(string code);
        List<string[]> ExcelRows();
        string PickFile();
        string SaveFile(string name);
        void OpenFolder(string path);
        void Message(string text);
    }

    /// <summary>
    /// 표준 레이어(LYSTD)·즐겨찾기 레이어(LYFAV) 창. 띄워 둔 채로 레이어를 두 번 눌러 객체에 적용한다.
    /// 표준: 왼쪽 = 분야 › 공종(맨 위 ★ 즐겨찾기), 오른쪽 = 레이어. 즐겨찾기: 왼쪽 = 분류.
    /// </summary>
    public sealed class LayerLibraryWindow
    {
        /// <summary>실제 창. 이 클래스가 Window를 상속하면 WPF가 테마를 찾으며 이 어셈블리의 AutoCAD 특성을 읽어 미리보기에서 실패한다.</summary>
        public readonly Window Win = new Window();

        private sealed class GroupItem
        {
            public string Field, Group, Label;
            public bool Fav;
            public override string ToString() => Label;
        }

        private ILayerLibraryHost _host;
        private bool _favMode;
        private string _code;
        private List<StdCatalog> _catalogs;
        private int _catIndex;
        private StdCatalog _fav;
        private HashSet<string> _existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private readonly ListBox _groups = new ListBox();
        private readonly ListBox _layers = new ListBox();
        private readonly TextBox _search = new TextBox();
        private CheckBox _searchAll;
        private TextBlock _status;
        private Button _catalogBox;

        private StdCatalog Catalog => _catalogs[_catIndex];
        private bool UserCatalog => Catalog.Title == StdCatalog.UserTitle;

        /// <summary>창 만들기 (띄우지는 않음). host가 null이면 미리보기.</summary>
        public static LayerLibraryWindow Create(bool favorites, ILayerLibraryHost host, List<StdCatalog> catalogs, StdCatalog fav)
        {
            var w = new LayerLibraryWindow { _host = host, _favMode = favorites, _code = favorites ? "LYFAV" : "LYSTD", _catalogs = catalogs, _fav = fav };
            w.Build();
            w.Refresh();
            return w;
        }

        // ── 화면 ────────────────────────────────────────────────────────────

        private void Build()
        {
            Win.Title = _favMode ? "다온CAD — 즐겨찾기 레이어" : "다온CAD — 표준 레이어";
            Win.Width = _favMode ? 560 : 680; Win.Height = 620; Win.MinWidth = 440; Win.MinHeight = 380;
            Win.WindowStyle = WindowStyle.ToolWindow;
            Win.Background = Neon.B(Neon.Bg);
            Win.Foreground = Neon.B(Neon.Ink);
            Win.FontFamily = Neon.Body;
            Win.ShowInTaskbar = false;

            var root = new DockPanel { Margin = new Thickness(10) };

            var top = new StackPanel();
            top.Children.Add(new TextBlock
            {
                Text = _favMode ? "즐겨찾기 레이어" : "표준 레이어",
                FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Neon.B(Neon.Ink), Margin = new Thickness(2, 0, 0, 2),
            });
            top.Children.Add(new TextBlock
            {
                Text = "레이어를 두 번 누르면 객체를 골라 그 레이어로 바꿉니다. 도면에 있는 레이어는 ● 표시.",
                FontSize = 11, Foreground = Neon.B(Neon.Dim), Margin = new Thickness(2, 0, 0, 6), TextWrapping = TextWrapping.Wrap,
            });
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            if (!_favMode)
            {
                _catalogBox = Neon.DropDown(_catalogs.Select(c => c.Title).ToList(), 0, i => { _catIndex = i; FillGroups(); });
                _catalogBox.Width = 170;
                _catalogBox.Margin = new Thickness(0, 0, 6, 0);
                _catalogBox.ToolTip = "표준 목록 (다온CAD 기본 / 사용자 정의 / 가져온 목록)";
                DockPanel.SetDock(_catalogBox, Dock.Left);
                row.Children.Add(_catalogBox);
            }
            _searchAll = Neon.CheckBox(_favMode ? "모든 분류" : "모든 분야", true);
            _searchAll.Margin = new Thickness(6, 0, 0, 0);
            _searchAll.VerticalAlignment = VerticalAlignment.Center;
            _searchAll.Checked += (s, e) => FillLayers();
            _searchAll.Unchecked += (s, e) => FillLayers();
            DockPanel.SetDock(_searchAll, Dock.Right);
            row.Children.Add(_searchAll);
            Dress(_search, "검색 (레이어 이름·설명, 띄어쓰기로 여러 낱말)");
            _search.TextChanged += (s, e) => FillLayers();
            row.Children.Add(_search);
            top.Children.Add(row);
            DockPanel.SetDock(top, Dock.Top);
            root.Children.Add(top);

            var bottom = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            var buttons = new WrapPanel();
            foreach (var (text, color, act) in BottomButtons())
            {
                var b = Neon.Button(text, color, text == "객체에 적용");
                b.Margin = new Thickness(0, 0, 4, 4);
                b.Click += (s, e) => act((Button)s);
                buttons.Children.Add(b);
            }
            bottom.Children.Add(buttons);
            _status = new TextBlock { Foreground = Neon.B(Neon.Dim), FontSize = 11, Margin = new Thickness(2, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            bottom.Children.Add(_status);
            DockPanel.SetDock(bottom, Dock.Bottom);
            root.Children.Add(bottom);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(_favMode ? 150 : 170) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            StyleList(_groups, Neon.Body);
            _groups.SelectionChanged += (s, e) => FillLayers();
            _groups.MouseRightButtonUp += (s, e) => GroupMenu();
            grid.Children.Add(_groups);
            StyleList(_layers, Neon.Mono);
            _layers.SelectionMode = SelectionMode.Extended;
            _layers.MouseDoubleClick += (s, e) => { if (!SingleClick()) ApplySelected(); };
            _layers.PreviewMouseLeftButtonUp += (s, e) => { if (SingleClick() && _layers.SelectedItems.Count == 1) ApplySelected(); };
            _layers.MouseRightButtonUp += (s, e) => LayerMenu();
            _layers.KeyDown += (s, e) => { if (e.Key == Key.Enter) ApplySelected(); if (e.Key == Key.Delete && Editable()) DeleteSelected(); };
            Grid.SetColumn(_layers, 2);
            grid.Children.Add(_layers);
            root.Children.Add(grid);

            Win.Content = root;
            Win.KeyDown += (s, e) => { if (e.Key == Key.Escape) Win.Close(); };
            Win.Activated += (s, e) => RefreshExisting();
        }

        private IEnumerable<(string, Color, Action<Button>)> BottomButtons()
        {
            yield return ("객체에 적용", Neon.Cyan, b => ApplySelected());
            if (_favMode)
            {
                yield return ("레이어 추가", Neon.Teal, b => AddLayer());
                yield return ("도면에서 추가", Neon.Teal, b => AddFromDrawing());
                yield return ("분류 ▾", Neon.Purple, b => Popup(b, GroupActions()));
            }
            else
            {
                yield return ("도면에 만들기", Neon.Teal, b => CreateSelected(false));
                yield return ("★ 즐겨찾기", Neon.Amber, b => AddToFavorites(Selected()));
                yield return ("사용자 레이어 ▾", Neon.Purple, b => Popup(b, UserActions()));
                yield return ("목록 파일 ▾", Neon.Purple, b => Popup(b, FileActions()));
            }
            yield return ("설정", Neon.Dim, b => _host?.ShowSettings(_code));
        }

        private static void Popup(Button b, List<(string, Action)> items)
        {
            var m = Neon.Menu(items.Select(i => i.Item1).ToList(), i => items[i].Item2());
            m.PlacementTarget = b;
            m.Placement = System.Windows.Controls.Primitives.PlacementMode.Top;
            m.IsOpen = true;
        }

        private static void StyleList(ListBox l, FontFamily font)
        {
            l.Background = Neon.B(Neon.Panel);
            l.Foreground = Neon.B(Neon.Ink);
            l.BorderBrush = Neon.B(Neon.Line);
            l.FontFamily = font;
            l.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        }

        private static void Dress(TextBox t, string tip)
        {
            t.Background = Neon.B(Neon.Panel);
            t.Foreground = Neon.B(Neon.Ink);
            t.CaretBrush = Neon.B(Neon.Cyan);
            t.BorderBrush = Neon.B(Neon.Line);
            t.Padding = new Thickness(5, 3, 5, 3);
            t.ToolTip = tip;
        }

        // ── 목록 채우기 ──────────────────────────────────────────────────────

        private void Refresh()
        {
            RefreshExisting();
            FillGroups();
        }

        private void RefreshExisting()
        {
            if (_host == null) return;
            try { _existing = _host.DrawingLayers(); } catch (System.Exception) { _existing.Clear(); }
            FillLayers();
        }

        private void FillGroups()
        {
            var keep = Group;
            _groups.Items.Clear();
            if (_favMode)
            {
                AddGroup(new GroupItem { Label = "(전체)", Fav = true });
                foreach (var c in Favorites.Categories(_fav)) AddGroup(new GroupItem { Group = c, Label = c, Fav = true });
            }
            else
            {
                AddGroup(new GroupItem { Label = "★ 즐겨찾기", Fav = true });
                foreach (var f in Catalog.Fields())
                {
                    AddGroup(new GroupItem { Field = f, Label = "■ " + f });
                    foreach (var g in Catalog.Groups(f)) AddGroup(new GroupItem { Field = f, Group = g, Label = "    " + g });
                }
            }
            var items = _groups.Items.Cast<TextBlock>().ToList();
            var again = items.FirstOrDefault(t => t.Tag is GroupItem i && keep != null && i.Fav == keep.Fav && i.Field == keep.Field && i.Group == keep.Group);
            _groups.SelectedItem = again ?? items.ElementAtOrDefault(_favMode ? 0 : Math.Min(1, items.Count - 1));
            FillLayers();
        }

        // 목록 항목은 TextBlock으로 넣는다 (사용자 형식을 그대로 넣으면 WPF가 이 어셈블리에서 표시 틀을 찾는다)
        private void AddGroup(GroupItem g) =>
            _groups.Items.Add(new TextBlock
            {
                Text = g.Label, Tag = g,
                Foreground = Neon.B(g.Group == null && !g.Fav ? Neon.Cyan : g.Fav && g.Group == null ? Neon.Amber : Neon.Ink),
                FontWeight = g.Group == null ? FontWeights.Bold : FontWeights.Normal,
            });

        private GroupItem Group => (_groups.SelectedItem as FrameworkElement)?.Tag as GroupItem;

        private IEnumerable<StdLayer> Shown()
        {
            var text = _search.Text.Trim();
            var g = Group;
            bool all = text.Length > 0 && _searchAll.IsChecked == true;
            if (g == null) return Enumerable.Empty<StdLayer>();
            if (g.Fav) return _fav.Find(text, null, all ? null : g.Group);
            return Catalog.Find(text, all ? null : g.Field, all ? null : g.Group);
        }

        private bool FavView => Group?.Fav == true;
        private bool Editable() => FavView || UserCatalog;

        private void FillLayers()
        {
            if (_layers == null || _catalogs == null && !_favMode) return;
            var keep = new HashSet<StdLayer>(_layers.SelectedItems.Cast<FrameworkElement>().Select(x => (StdLayer)x.Tag));
            _layers.Items.Clear();
            int n = 0;
            foreach (var l in Shown())
            {
                var item = Row(l);
                _layers.Items.Add(item);
                if (keep.Contains(l)) _layers.SelectedItems.Add(item);
                n++;
            }
            if (_status != null) _status.Text = Group == null ? "" : $"{n}개" + (FavView ? "" : $"  ·  {Catalog.Title}") + (_search.Text.Trim().Length > 0 ? "  ·  검색 중" : "");
        }

        private FrameworkElement Row(StdLayer l)
        {
            var (r, g, b) = AciColor.ToRgb(l.Color);
            bool has = _existing.Contains(l.Name);
            var swatch = new Border { Width = 12, Height = 12, Background = Neon.B(Color.FromRgb(r, g, b)), BorderBrush = Neon.B(Neon.Line), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            var mark = new TextBlock { Text = has ? "●" : " ", Width = 14, Foreground = Neon.B(Neon.Green), VerticalAlignment = VerticalAlignment.Center };
            var name = new TextBlock { Text = l.Name, Foreground = Neon.B(has ? Neon.Cyan : Neon.Ink), FontWeight = has ? FontWeights.Bold : FontWeights.Normal, MinWidth = 120, VerticalAlignment = VerticalAlignment.Center };
            var props = new TextBlock
            {
                Text = $"{l.Linetype}  {(l.LineWeight.Length > 0 ? l.LineWeight : "기본")}{(l.Plot ? "" : "  플롯X")}",
                Foreground = Neon.B(Neon.Dim), FontSize = 10.5, Margin = new Thickness(8, 0, 8, 0), MinWidth = 140, VerticalAlignment = VerticalAlignment.Center,
            };
            var desc = new TextBlock { Text = l.Desc, Foreground = Neon.B(Neon.Ink, 0xB0), FontFamily = Neon.Body, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var dock = new DockPanel { Tag = l, ToolTip = $"{l.Name}\n색상 {l.Color} · {l.Linetype} · 선가중치 {(l.LineWeight.Length > 0 ? l.LineWeight : "기본값")}{(l.Plot ? "" : " · 플롯 안 함")}\n{l.Field} › {l.Group}\n{l.Desc}" };
            foreach (var e in new FrameworkElement[] { mark, swatch, name, props }) { DockPanel.SetDock(e, Dock.Left); dock.Children.Add(e); }
            dock.Children.Add(desc);
            return dock;
        }

        private List<StdLayer> Selected() => _layers.SelectedItems.Cast<FrameworkElement>().Select(x => (StdLayer)x.Tag).ToList();

        private bool SingleClick()
        {
            try { return _host != null && _host.SingleClick(_code); } catch (System.Exception) { return false; }
        }

        private void Say(string text)
        {
            if (_status != null) _status.Text = text;
        }

        // ── 동작 ────────────────────────────────────────────────────────────

        private void ApplySelected()
        {
            var sel = Selected();
            if (sel.Count != 1) { Say("적용할 레이어를 하나 고르세요."); return; }
            _host?.Apply(sel[0], _code);
        }

        private void CreateSelected(bool update)
        {
            var sel = Selected();
            if (sel.Count == 0) { Say("만들 레이어를 고르세요 (Ctrl·Shift로 여러 개)."); return; }
            if (_host == null) return;
            int n = _host.Create(sel, update);
            RefreshExisting();
            Say(update ? $"레이어 {sel.Count}개를 목록대로 맞췄습니다." : $"레이어 {n}개를 만들었습니다." + (n < sel.Count ? $" (이미 있는 {sel.Count - n}개는 그대로)" : ""));
        }

        private void LayerMenu()
        {
            var sel = Selected();
            if (sel.Count == 0) return;
            var items = new List<(string, Action)>
            {
                ("객체에 적용", ApplySelected),
                ("선택한 레이어 만들기", () => CreateSelected(false)),
                ("도면 레이어 특성을 목록대로", () => CreateSelected(true)),
                ("현재 레이어로", () => { _host?.SetState(sel, "current"); RefreshExisting(); }),
            };
            if (FavView)
            {
                items.Add(("수정…", () => EditLayer(sel[0])));
                items.Add(("다른 분류로 이동…", () => MoveSelected(false)));
                items.Add(("다른 분류로 복사…", () => MoveSelected(true)));
                items.Add(("위로", () => Shift(sel, -1)));
                items.Add(("아래로", () => Shift(sel, 1)));
                items.Add(("즐겨찾기에서 삭제", DeleteSelected));
            }
            else
            {
                items.Add(("즐겨찾기에 추가…", () => AddToFavorites(sel)));
                if (UserCatalog)
                {
                    items.Add(("수정…", () => EditLayer(sel[0])));
                    items.Add(("삭제", DeleteSelected));
                }
                else items.Add(("사용자 정의로 복사", () => CopyToUser(sel)));
            }
            var m = Neon.Menu(items.Select(i => i.Item1).ToList(), i => items[i].Item2());
            m.PlacementTarget = _layers;
            m.IsOpen = true;
        }

        private void GroupMenu()
        {
            if (!_favMode) return;
            Popup(null, GroupActions());
        }

        private List<(string, Action)> GroupActions()
        {
            var list = new List<(string, Action)>
            {
                ("분류 추가…", AddCategory),
            };
            var g = Group;
            if (g != null && g.Group != null)
            {
                list.Add(("분류 이름 변경…", () =>
                {
                    var to = Ask("분류 이름 변경", "새 이름", null, g.Group);
                    if (string.IsNullOrWhiteSpace(to)) return;
                    Favorites.RenameCategory(_fav, g.Group, to.Trim());
                    SaveFav();
                    FillGroups();
                }));
                list.Add(("분류 삭제", () =>
                {
                    if (MessageBox.Show(Win, $"'{g.Group}' 분류와 그 안의 레이어 등록을 지웁니다.", "분류 삭제", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
                    Favorites.RemoveCategory(_fav, g.Group);
                    SaveFav();
                    FillGroups();
                }));
            }
            var shown = Shown().ToList();
            if (shown.Count > 0)
            {
                list.Add(("분류 레이어 모두 만들기", () => { int n = _host?.Create(shown, false) ?? 0; RefreshExisting(); Say($"레이어 {n}개를 만들었습니다."); }));
                list.Add(("분류 레이어 켜기", () => _host?.SetState(shown, "on")));
                list.Add(("분류 레이어 끄기", () => _host?.SetState(shown, "off")));
                list.Add(("이 분류 레이어만 켜기", () => _host?.SetState(shown, "only")));
            }
            return list;
        }

        private List<(string, Action)> UserActions() => new List<(string, Action)>
        {
            ("사용자 레이어 추가…", () => AddUser(null)),
            ("도면에서 객체 선택 추가", () =>
            {
                var got = _host?.FromDrawing();
                if (got == null || got.Count == 0) return;
                var user = UserCat();
                var field = Ask("사용자 정의에 추가", "분야", user.Fields().ToList(), "사용자");
                if (field == null) return;
                foreach (var l in got) { l.Field = field.Trim().Length > 0 ? field.Trim() : "사용자"; l.Group = "도면에서"; Upsert(user, l); }
                user.Save();
                ShowUser();
                Say($"레이어 {got.Count}개를 사용자 정의에 넣었습니다.");
            }),
        };

        private List<(string, Action)> FileActions() => new List<(string, Action)>
        {
            ("엑셀에서 표준 목록 가져오기…", () => Import(_host?.ExcelRows())),
            ("TSV·CSV 파일에서 가져오기…", () =>
            {
                var f = _host?.PickFile();
                if (f == null) return;
                Import(LayerNaming.SplitLines(System.IO.File.ReadAllText(f, System.Text.Encoding.UTF8)).ToList(), System.IO.Path.GetFileNameWithoutExtension(f));
            }),
            ("현재 목록을 TSV로 내보내기…", () =>
            {
                var f = _host?.SaveFile(Catalog.Title);
                if (f == null) return;
                System.IO.File.WriteAllText(f, Catalog.Format(), new System.Text.UTF8Encoding(true));
                Say("내보냈습니다: " + f);
            }),
            ("목록 폴더 열기", () => { System.IO.Directory.CreateDirectory(LayerLibrary.Folder); _host?.OpenFolder(LayerLibrary.Folder); }),
        };

        private void Import(List<string[]> rows, string title = null)
        {
            if (rows == null || rows.Count == 0) return;
            title = Ask("표준 목록 가져오기", "목록 이름 (예: CALS 2012)", null, title ?? "가져온 목록");
            if (string.IsNullOrWhiteSpace(title)) return;
            var cat = StdCatalog.FromRows(rows, title.Trim(), out int bad);
            if (cat.Layers.Count == 0) { Say("가져올 레이어가 없습니다. 레이어 열이 있는지 확인하세요."); return; }
            cat.Save(LayerLibrary.ImportPath(cat.Title));
            _catalogs = LayerLibrary.Catalogs();
            _catIndex = Math.Max(0, _catalogs.FindIndex(c => string.Equals(c.Path, cat.Path, StringComparison.OrdinalIgnoreCase)));
            ResetCatalogBox();
            Say($"'{cat.Title}' 레이어 {cat.Layers.Count}개를 가져왔습니다." + (bad > 0 ? $" (이름이 잘못된 {bad}줄 제외)" : ""));
        }

        private void ResetCatalogBox()
        {
            if (_catalogBox == null) return;
            var parent = (DockPanel)_catalogBox.Parent;
            int at = parent.Children.IndexOf(_catalogBox);
            parent.Children.Remove(_catalogBox);
            var w = _catalogBox.Width;
            _catalogBox = Neon.DropDown(_catalogs.Select(c => c.Title).ToList(), _catIndex, i => { _catIndex = i; FillGroups(); });
            _catalogBox.Width = w;
            _catalogBox.Margin = new Thickness(0, 0, 6, 0);
            DockPanel.SetDock(_catalogBox, Dock.Left);
            parent.Children.Insert(at, _catalogBox);
            FillGroups();
        }

        private StdCatalog UserCat() => _catalogs.First(c => c.Title == StdCatalog.UserTitle);

        private void ShowUser()
        {
            _catIndex = _catalogs.FindIndex(c => c.Title == StdCatalog.UserTitle);
            ResetCatalogBox();
        }

        private static void Upsert(StdCatalog cat, StdLayer l)
        {
            int i = cat.Layers.FindIndex(x => string.Equals(x.Name, l.Name, StringComparison.OrdinalIgnoreCase));
            if (i >= 0) cat.Layers[i] = l; else cat.Layers.Add(l);
        }

        private void CopyToUser(List<StdLayer> sel)
        {
            var user = UserCat();
            foreach (var l in sel) Upsert(user, l.Clone());
            user.Save();
            Say($"레이어 {sel.Count}개를 사용자 정의로 복사했습니다.");
        }

        private void AddUser(StdLayer start)
        {
            var user = UserCat();
            var l = LayerEditDialog.Edit(Win, _host, start ?? new StdLayer { Field = "사용자", Group = "일반" }, true, user.Fields().ToList(), "사용자 레이어 추가");
            if (l == null) return;
            Upsert(user, l);
            user.Save();
            ShowUser();
        }

        private void AddToFavorites(List<StdLayer> sel)
        {
            if (sel.Count == 0) { Say("즐겨찾기에 넣을 레이어를 고르세요."); return; }
            var cats = Favorites.Categories(_fav);
            var cat = Ask("즐겨찾기에 추가", "분류", cats, cats.FirstOrDefault() ?? "기본");
            if (string.IsNullOrWhiteSpace(cat)) return;
            foreach (var l in sel) Favorites.Add(_fav, cat.Trim(), l);
            SaveFav();
            if (FavView) FillGroups();
            Say($"레이어 {sel.Count}개를 즐겨찾기 '{cat.Trim()}'에 넣었습니다.");
        }

        private void AddCategory()
        {
            var name = Ask("분류 추가", "분류 이름", null, "");
            if (string.IsNullOrWhiteSpace(name)) return;
            // 빈 분류는 저장할 줄이 없으므로 이름만 고르고 레이어 추가로 이어간다
            AddLayer(name.Trim());
        }

        private void AddLayer(string category = null)
        {
            var cats = Favorites.Categories(_fav);
            var l = LayerEditDialog.Edit(Win, _host, new StdLayer { Group = category ?? Group?.Group ?? cats.FirstOrDefault() ?? "기본" }, true, cats, "즐겨찾기 레이어 추가", "분류");
            if (l == null) return;
            Favorites.Add(_fav, l.Group, l);
            SaveFav();
            FillGroups();
        }

        private void AddFromDrawing()
        {
            var got = _host?.FromDrawing();
            if (got == null || got.Count == 0) return;
            var cats = Favorites.Categories(_fav);
            var cat = Ask("도면에서 추가", "넣을 분류", cats, Group?.Group ?? cats.FirstOrDefault() ?? "기본");
            if (string.IsNullOrWhiteSpace(cat)) return;
            foreach (var l in got) Favorites.Add(_fav, cat.Trim(), l);
            SaveFav();
            FillGroups();
            Say($"레이어 {got.Count}개를 '{cat.Trim()}'에 넣었습니다.");
        }

        private void EditLayer(StdLayer l)
        {
            if (FavView)
            {
                var cats = Favorites.Categories(_fav);
                var e = LayerEditDialog.Edit(Win, _host, l, true, cats, "즐겨찾기 레이어 수정", "분류");
                if (e == null) return;
                int i = _fav.Layers.IndexOf(l);
                if (i >= 0 && string.Equals(e.Group, l.Group, StringComparison.OrdinalIgnoreCase)) _fav.Layers[i] = e;
                else { Favorites.Remove(_fav, l.Group, l.Name); Favorites.Add(_fav, e.Group, e); }
                SaveFav();
                FillGroups();
            }
            else if (UserCatalog)
            {
                var user = UserCat();
                var e = LayerEditDialog.Edit(Win, _host, l, true, user.Fields().ToList(), "사용자 레이어 수정");
                if (e == null) return;
                int i = user.Layers.IndexOf(l);
                if (i >= 0) user.Layers[i] = e;
                user.Save();
                FillGroups();
            }
        }

        private void DeleteSelected()
        {
            var sel = Selected();
            if (sel.Count == 0) return;
            if (FavView) { foreach (var l in sel) Favorites.Remove(_fav, l.Group, l.Name); SaveFav(); }
            else if (UserCatalog) { var user = UserCat(); user.Layers.RemoveAll(sel.Contains); user.Save(); }
            else return;
            FillGroups();
        }

        private void MoveSelected(bool copy)
        {
            var sel = Selected();
            var cats = Favorites.Categories(_fav);
            var to = Ask(copy ? "다른 분류로 복사" : "다른 분류로 이동", "분류", cats, "");
            if (string.IsNullOrWhiteSpace(to)) return;
            foreach (var l in sel) Favorites.MoveTo(_fav, l.Group, l.Name, to.Trim(), copy);
            SaveFav();
            FillGroups();
        }

        private void Shift(List<StdLayer> sel, int dir)
        {
            foreach (var l in dir < 0 ? sel : Enumerable.Reverse(sel))
            {
                int i = _fav.Layers.IndexOf(l), j = i + dir;
                if (i < 0 || j < 0 || j >= _fav.Layers.Count) continue;
                _fav.Layers[i] = _fav.Layers[j];
                _fav.Layers[j] = l;
            }
            SaveFav();
            FillLayers();
            foreach (FrameworkElement x in _layers.Items) if (sel.Contains((StdLayer)x.Tag)) _layers.SelectedItems.Add(x);
        }

        private void SaveFav()
        {
            try { _fav.Save(); }
            catch (System.Exception ex) { Say("즐겨찾기를 저장하지 못했습니다: " + ex.Message); }
        }

        private string Ask(string title, string label, IList<string> options, string initial) =>
            LayerEditDialog.AskText(Win, title, label, options, initial);
    }

    /// <summary>레이어 한 줄 입력 창, 글자 하나 묻는 창</summary>
    internal static class LayerEditDialog
    {
        private static Window Frame(Window owner, string title, double height)
        {
            var w = new Window
            {
                Title = "다온CAD — " + title,
                Width = 380, Height = height, ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.ToolWindow,
                Background = Neon.B(Neon.Bg), Foreground = Neon.B(Neon.Ink), FontFamily = Neon.Body,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false,
            };
            if (owner != null && owner.IsVisible) w.Owner = owner;
            return w;
        }

        private static TextBlock Label(string t) => new TextBlock { Text = t, Foreground = Neon.B(Neon.Dim), Margin = new Thickness(0, 6, 0, 2) };

        private static ComboBox Combo(IEnumerable<string> items, string text)
        {
            var c = new ComboBox { IsEditable = true, Text = text ?? "", FontFamily = Neon.Mono };
            foreach (var i in items ?? Enumerable.Empty<string>()) c.Items.Add(i);
            c.Text = text ?? "";
            return c;
        }

        private static TextBox Box(string text)
        {
            var t = new TextBox { Text = text ?? "", FontFamily = Neon.Mono, Background = Neon.B(Neon.Panel), Foreground = Neon.B(Neon.Ink), CaretBrush = Neon.B(Neon.Cyan), BorderBrush = Neon.B(Neon.Line), Padding = new Thickness(4, 2, 4, 2) };
            return t;
        }

        private static StackPanel OkCancel(Window w, Func<bool> ok)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
            var b1 = Neon.Button("확인", Neon.Cyan, true);
            var b2 = Neon.Button("취소", Neon.Dim);
            b1.Margin = new Thickness(0, 0, 6, 0);
            b1.IsDefault = true; b2.IsCancel = true;
            b1.Click += (s, e) => { if (ok()) { w.DialogResult = true; } };
            b2.Click += (s, e) => w.DialogResult = false;
            row.Children.Add(b1);
            row.Children.Add(b2);
            return row;
        }

        public static string AskText(Window owner, string title, string label, IList<string> options, string initial)
        {
            var w = Frame(owner, title, 170);
            var p = new StackPanel { Margin = new Thickness(12) };
            p.Children.Add(Label(label));
            var c = Combo(options, initial);
            p.Children.Add(c);
            p.Children.Add(OkCancel(w, () => c.Text.Trim().Length > 0));
            w.Content = p;
            w.Loaded += (s, e) => c.Focus();
            return w.ShowDialog() == true ? c.Text.Trim() : null;
        }

        /// <summary>레이어 이름·색상·선종류·선가중치·플롯·설명과 분야(또는 분류) 입력. 취소하면 null.</summary>
        public static StdLayer Edit(Window owner, ILayerLibraryHost host, StdLayer start, bool nameEditable, IList<string> groups, string title, string groupLabel = "분야")
        {
            var l = start.Clone();
            var w = Frame(owner, title, 470);
            var p = new StackPanel { Margin = new Thickness(12) };
            bool fav = groupLabel == "분류";

            p.Children.Add(Label(groupLabel));
            var grp = Combo(groups, fav ? l.Group : l.Field);
            p.Children.Add(grp);
            ComboBox sub = null;
            if (!fav)
            {
                p.Children.Add(Label("공종"));
                sub = Combo(null, l.Group);
                p.Children.Add(sub);
            }
            p.Children.Add(Label("레이어 이름"));
            var name = Box(l.Name);
            name.IsEnabled = nameEditable;
            p.Children.Add(name);

            p.Children.Add(Label("색상 (번호 또는 R,G,B)"));
            var colorRow = new DockPanel();
            var pick = Neon.Button("선택…", Neon.Teal);
            pick.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(pick, Dock.Right);
            var color = Box(l.Color);
            pick.Click += (s, e) => { var c = host?.ChooseColor(color.Text); if (c != null) color.Text = c; };
            colorRow.Children.Add(pick);
            colorRow.Children.Add(color);
            p.Children.Add(colorRow);

            p.Children.Add(Label("선종류"));
            IList<string> lts;
            try { lts = host?.Linetypes(); } catch (System.Exception) { lts = null; }
            var lt = Combo(lts ?? new[] { "Continuous", "CENTER", "DASHED", "HIDDEN", "PHANTOM", "DOT", "DASHDOT" }, l.Linetype);
            p.Children.Add(lt);
            p.Children.Add(Label("선가중치 (mm)"));
            var lw = Combo(LayerNaming.LineWeightOptions.Split(','), l.LineWeight.Length > 0 ? l.LineWeight : "기본값");
            p.Children.Add(lw);
            var plot = Neon.CheckBox("플롯", l.Plot);
            plot.Margin = new Thickness(0, 8, 0, 0);
            p.Children.Add(plot);
            p.Children.Add(Label("설명"));
            var desc = Box(l.Desc);
            p.Children.Add(desc);
            var err = new TextBlock { Foreground = Neon.B(Neon.Magenta), Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
            p.Children.Add(err);

            p.Children.Add(OkCancel(w, () =>
            {
                var n = name.Text.Trim();
                if (n.Length == 0 || !LayerNaming.IsValid(n)) { err.Text = "레이어 이름이 비었거나 쓸 수 없는 글자가 있습니다: " + LayerNaming.Invalid; return false; }
                if (!LayerNaming.ParseColor(color.Text, out _, out _, out _, out _)) { err.Text = "색상은 1~255 번호나 R,G,B로 적어 주세요."; return false; }
                var w8 = LayerNaming.ParseLineWeight(lw.Text);
                if (w8 == null) { err.Text = "선가중치를 목록에서 고르세요."; return false; }
                l.Name = n;
                l.Color = color.Text.Trim();
                l.Linetype = lt.Text.Trim().Length > 0 ? lt.Text.Trim() : "Continuous";
                l.LineWeight = w8.Value < 0 ? "" : (w8.Value / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                l.Plot = plot.IsChecked == true;
                l.Desc = desc.Text.Trim();
                var g = grp.Text.Trim();
                if (fav) l.Group = g.Length > 0 ? g : "기본";
                else
                {
                    l.Field = g.Length > 0 ? g : "사용자";
                    l.Group = sub.Text.Trim().Length > 0 ? sub.Text.Trim() : "일반";
                }
                return true;
            }));
            w.Content = new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            return w.ShowDialog() == true ? l : null;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace DaonCad.Core
{
    /// <summary>설정창 아래쪽 버튼 하나 (Key는 명령 코드에서 구분용, Text는 화면 글자)</summary>
    public sealed class DialogAction
    {
        public string Key { get; }
        public string Text { get; }
        public bool Enabled { get; set; } = true;
        /// <summary>설정 값에 따라 켜고 끈다 ([Setting]의 EnableIf와 같은 규칙, 예: "Mode=Single")</summary>
        public string EnableIf { get; set; }
        public DialogAction(string key, string text) { Key = key; Text = text; }
    }

    /// <summary>
    /// 모든 명령이 같은 모양으로 쓰는 설정창 (사이버펑크 테마). 설정 객체의 [Setting] 속성으로 입력란을 만들고,
    /// 누른 버튼의 Key를 돌려준다 (닫기/취소는 null). 값은 SettingsStore에 저장된다.
    /// [Setting]의 Column/Tab/Radio/EnableIf로 왼쪽·오른쪽 칸, 탭, 라디오 버튼, 조건부 활성화를 정한다.
    /// 화면이 없는 accoreconsole에서는 창 없이 저장된 설정 그대로 실행한다.
    /// </summary>
    public static class SettingsDialog
    {
        public static string Show<T>(string storeName, string title, string description, T settings,
            IList<DialogAction> actions, string info = null)
        {
            if (Acad.IsConsole)
                return AskInConsole(actions, settings);

            while (true)
            {
                var key = ShowWindow(storeName, title, description, settings, actions, info);
                if (key != null && key.StartsWith(PickPrefix))
                {
                    // 도면에서 집어오기: 창을 닫고 객체를 고른 뒤 값을 채워 다시 연다
                    PickFromDrawing(settings, key.Substring(PickPrefix.Length));
                    SettingsStore.Save(storeName, settings);
                    continue;
                }
                if (key != null) SettingsStore.Save(storeName, settings);
                return key;
            }
        }

        private const string PickPrefix = "__pick:";

        /// <summary>목록에서 하나 고르기 (네온 창). 취소하면 -1. 콘솔에서는 0.</summary>
        public static int ChooseFromList(string title, IList<string> items)
        {
            if (items.Count == 0) return -1;
            if (Acad.IsConsole) return 0;
            return ChooseWindow(title, items);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int ChooseWindow(string title, IList<string> items)
        {
            int result = -1;
            var win = new Window
            {
                Title = "다온CAD — " + title,
                Width = 420,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.None,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false,
                Background = Neon.B(Neon.Bg),
                BorderBrush = Neon.B(Neon.Line),
                BorderThickness = new Thickness(1),
                FontFamily = Neon.Body,
            };
            win.KeyDown += (s, e) => { if (e.Key == Key.Escape) win.Close(); };
            var list = new StackPanel { Margin = new Thickness(12) };
            list.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Neon.B(Neon.Ink), Margin = new Thickness(4, 0, 0, 8) });
            for (int i = 0; i < items.Count; i++)
            {
                int k = i;
                var b = Neon.Button(items[i], Neon.Cyan);
                b.HorizontalContentAlignment = HorizontalAlignment.Left;
                b.Margin = new Thickness(0, 2, 0, 2);
                b.Click += (s, e) => { result = k; win.DialogResult = true; };
                list.Children.Add(b);
            }
            var cancel = Neon.Button("닫기", Neon.Magenta);
            cancel.HorizontalAlignment = HorizontalAlignment.Right;
            cancel.Margin = new Thickness(0, 10, 0, 0);
            cancel.Click += (s, e) => win.Close();
            list.Children.Add(cancel);
            win.Content = new ScrollViewer { Content = list, MaxHeight = 560, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Autodesk.AutoCAD.ApplicationServices.Application.ShowModalWindow(win);
            return result;
        }

        /// <summary>레이어/문자 스타일/문자 높이를 도면 객체에서 가져온다</summary>
        private static void PickFromDrawing(object settings, string propName)
        {
            var prop = settings.GetType().GetProperty(propName);
            var attr = prop?.GetCustomAttribute<SettingAttribute>();
            if (attr == null) return;

            var what = attr.Pick == PickKind.Layer ? "레이어" : attr.Pick == PickKind.TextStyle ? "문자 스타일" : attr.Pick == PickKind.Color ? "색상" : "문자 높이";
            var r = Acad.Ed.GetEntity("\n" + what + "을(를) 가져올 객체 선택: ");
            if (r.Status != Autodesk.AutoCAD.EditorInput.PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var ent = (Autodesk.AutoCAD.DatabaseServices.Entity)tr.GetObject(r.ObjectId, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead);
                object value = null;
                switch (attr.Pick)
                {
                    case PickKind.Layer:
                        value = ent.Layer;
                        break;
                    case PickKind.TextStyle:
                        var styleId = ent is Autodesk.AutoCAD.DatabaseServices.DBText t ? t.TextStyleId
                            : ent is Autodesk.AutoCAD.DatabaseServices.MText m ? m.TextStyleId : Autodesk.AutoCAD.DatabaseServices.ObjectId.Null;
                        if (!styleId.IsNull)
                            value = ((Autodesk.AutoCAD.DatabaseServices.TextStyleTableRecord)tr.GetObject(styleId, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead)).Name;
                        break;
                    case PickKind.TextHeight:
                        if (ent is Autodesk.AutoCAD.DatabaseServices.DBText th) value = th.Height;
                        else if (ent is Autodesk.AutoCAD.DatabaseServices.MText mh) value = mh.TextHeight;
                        break;
                    case PickKind.Color:
                        // 객체 색 (ByLayer면 레이어 색). 문자열 설정은 "R,G,B", 정수 설정은 ACI.
                        var col = ent.Color;
                        if (col.IsByLayer)
                            col = ((Autodesk.AutoCAD.DatabaseServices.LayerTableRecord)tr.GetObject(ent.LayerId, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead)).Color;
                        if (prop.PropertyType == typeof(string)) value = $"{col.Red},{col.Green},{col.Blue}";
                        else value = (int)col.ColorIndex;
                        break;
                }
                if (value == null) { Acad.Write("\n선택한 객체에서 " + what + "을(를) 찾지 못했습니다."); return; }
                prop.SetValue(settings, prop.PropertyType == typeof(double) ? Convert.ToDouble(value) : prop.PropertyType == typeof(int) ? Convert.ToInt32(value) : value);
                Acad.Write("\n" + attr.Label + ": " + value);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string ShowWindow(string code, string title, string description, object settings, IList<DialogAction> actions, string info)
        {
            var win = CreateWindow(code, title, description, settings, actions, info);
            Autodesk.AutoCAD.ApplicationServices.Application.ShowModalWindow(win);
            return win.Tag as string;
        }

        /// <summary>창이 없는 콘솔: 버튼이 하나면 그것, 여럿이면 명령행에서 Key를 고른다 (엔터 = 닫기)</summary>
        private static string AskInConsole(IList<DialogAction> actions, object settings)
        {
            var enabled = actions.Where(a => a.Enabled && RuleHolds(a.EnableIf, n => settings.GetType().GetProperty(n)?.GetValue(settings))).ToList();
            if (enabled.Count <= 1) return enabled.FirstOrDefault()?.Key;

            var o = new Autodesk.AutoCAD.EditorInput.PromptKeywordOptions("\n실행할 기능 [" + string.Join("/", enabled.Select(a => a.Key)) + "]: ")
            {
                AllowNone = true,
                AppendKeywordsToMessage = false,
            };
            foreach (var a in enabled) o.Keywords.Add(a.Key);
            var r = Acad.Ed.GetKeywords(o);
            return r.Status == Autodesk.AutoCAD.EditorInput.PromptStatus.OK ? r.StringResult : null;
        }

        /// <summary>입력란 하나: 저장할 때 읽기(read, 형식 오류면 예외), 조건 판단용 현재 값(peek)</summary>
        private sealed class Editor
        {
            public PropertyInfo Prop;
            public SettingAttribute Attr;
            public Func<object> Read;
            public Func<object> Peek;
            public FrameworkElement Element;
            public Control Focus;
            /// <summary>설정창에 놓을 모양 (Focus를 감싼 것일 수 있음)</summary>
            public FrameworkElement View;
        }

        /// <summary>설정창을 만든다 (띄우지는 않음). 누른 버튼의 Key는 창을 닫은 뒤 Tag에 들어 있다. 미리보기 도구도 쓴다.</summary>
        public static Window CreateWindow(string code, string title, string description, object settings, IList<DialogAction> actions, string info)
        {
            var items = SettingsStore.Describe(settings.GetType()).ToList();
            bool twoColumns = items.Any(i => i.attr.Column == 1);
            var editors = new Dictionary<string, Editor>();

            var win = new Window
            {
                Title = "다온CAD — " + title,
                Width = twoColumns ? 900 : 460,
                SizeToContent = SizeToContent.Height,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.None,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false,
                FontFamily = Neon.Body,
                FontSize = 12,
                Foreground = Neon.B(Neon.Ink),
                Background = Neon.B(Neon.Bg),
                BorderBrush = Neon.B(Neon.Line),
                BorderThickness = new Thickness(1),
            };
            win.KeyDown += (s, e) => { if (e.Key == Key.Escape) win.Close(); };

            var root = new DockPanel();

            // 제목줄: 끌어서 이동, ✕ 닫기
            var titleBar = new DockPanel { Background = Neon.B(Neon.Panel) };
            var x = Neon.Button("✕", Neon.Magenta);
            x.Padding = new Thickness(10, 2, 10, 2);
            x.BorderThickness = new Thickness(0);
            x.Click += (s, e) => win.Close();
            DockPanel.SetDock(x, Dock.Right);
            titleBar.Children.Add(x);
            titleBar.Children.Add(new TextBlock
            {
                Text = "다온CAD  ·  " + code,
                Foreground = Neon.B(Neon.Dim),
                FontFamily = Neon.Mono,
                FontSize = 11,
                Margin = new Thickness(12, 5, 0, 5),
            });
            titleBar.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) win.DragMove(); };
            DockPanel.SetDock(titleBar, Dock.Top);
            root.Children.Add(titleBar);

            // 머리글: 제목 + 설명, 아래 가는 구분선 (리본과 같은 차분한 모양)
            var head = new StackPanel { Margin = new Thickness(18, 12, 18, 10) };
            head.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = Neon.B(Neon.Ink),
            });
            if (!string.IsNullOrEmpty(description))
                head.Children.Add(new TextBlock { Text = description, Foreground = Neon.B(Neon.Dim), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            var stripe = new Border { Height = 1, Background = Neon.B(Neon.Line) };
            var headBox = new StackPanel { Children = { head, stripe } };
            DockPanel.SetDock(headBox, Dock.Top);
            root.Children.Add(headBox);

            // 버튼 줄
            var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12, 8, 14, 14) };
            var ruledButtons = new List<(Button b, string rule)>();
            bool first = true;
            foreach (var a in actions)
            {
                var b = Neon.Button(a.Text, first ? Neon.Cyan : Neon.Teal, filled: first);
                b.Margin = new Thickness(6, 6, 0, 0);
                b.IsEnabled = a.Enabled;
                b.IsDefault = first;
                if (!string.IsNullOrEmpty(a.EnableIf) && a.Enabled) ruledButtons.Add((b, a.EnableIf));
                var act = a;
                b.Click += (s, e) =>
                {
                    if (!ReadAll(editors.Values, settings)) return;
                    win.Tag = act.Key;
                    win.DialogResult = true;
                };
                buttons.Children.Add(b);
                first = false;
            }
            var close = Neon.Button("닫기", Neon.Magenta);
            close.Margin = new Thickness(6, 6, 0, 0);
            close.IsCancel = true;
            buttons.Children.Add(close);
            DockPanel.SetDock(buttons, Dock.Bottom);
            root.Children.Add(buttons);

            // 안내 (계산 결과 등)
            if (!string.IsNullOrEmpty(info))
            {
                var infoBox = new Border
                {
                    Background = Neon.B(Neon.Yellow, 0x10),
                    BorderBrush = Neon.B(Neon.Yellow),
                    BorderThickness = new Thickness(2, 0, 0, 0),
                    Padding = new Thickness(10, 6, 10, 6),
                    Margin = new Thickness(18, 6, 18, 0),
                    Child = new TextBlock { Text = info, TextWrapping = TextWrapping.Wrap, FontFamily = Neon.Mono, Foreground = Neon.B(Neon.Yellow) },
                };
                DockPanel.SetDock(infoBox, Dock.Bottom);
                root.Children.Add(infoBox);
            }

            // 설정 입력란: 왼쪽 칸 / 오른쪽 칸(공통 영역 + 탭)
            Action changed = null;
            void OnChanged() => changed?.Invoke();
            Action<string> onPick = name =>
            {
                if (!ReadAll(editors.Values, settings)) return;
                win.Tag = PickPrefix + name;
                win.DialogResult = true;
            };

            var left = new StackPanel();
            foreach (var g in items.Where(i => i.attr.Column == 0).GroupBy(i => i.attr.Group))
                left.Children.Add(Section(g.Key, g.ToList(), settings, editors, OnChanged, onPick));

            UIElement body;
            if (!twoColumns)
            {
                body = new ScrollViewer { Content = new Border { Padding = new Thickness(18, 4, 18, 6), Child = left }, MaxHeight = 600, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            }
            else
            {
                var right = new StackPanel();
                foreach (var g in items.Where(i => i.attr.Column == 1 && i.attr.Tab == null).GroupBy(i => i.attr.Group))
                    right.Children.Add(Section(g.Key, g.ToList(), settings, editors, OnChanged, onPick));

                var tabbed = items.Where(i => i.attr.Column == 1 && i.attr.Tab != null).ToList();
                if (tabbed.Count > 0) right.Children.Add(Tabs(tabbed, settings, editors, OnChanged, onPick));

                var grid = new Grid { Margin = new Thickness(18, 4, 18, 6) };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.15, GridUnitType.Star) });
                var divider = new Border { Width = 1, Background = Neon.B(Neon.Line), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 12, 0, 0) };
                Grid.SetColumn(divider, 1);
                Grid.SetColumn(right, 2);
                grid.Children.Add(left);
                grid.Children.Add(divider);
                grid.Children.Add(right);
                body = new ScrollViewer { Content = grid, MaxHeight = 640, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            }
            root.Children.Add(body);

            // 조건부 활성화
            void SaveLastValues()
            {
                foreach (var editor in editors.Values)
                {
                    try { editor.Prop.SetValue(settings, editor.Read()); }
                    catch (Exception ex) when (ex is FormatException || ex is ArgumentException || ex is OverflowException)
                    {
                        // 숫자 입력 중의 빈칸·부호는 마지막 유효값을 유지한다.
                    }
                }
                SettingsStore.Save(code, settings);
            }
            changed = () =>
            {
                ApplyEnableRules(editors, ruledButtons);
                SaveLastValues();
            };
            win.Closed += (s, e) => SaveLastValues();
            ApplyEnableRules(editors, ruledButtons);

            win.Content = root;
            return win;
        }

        // ── 묶음 / 탭 ─────────────────────────────────────────

        private static FrameworkElement Section(string group, List<(PropertyInfo prop, SettingAttribute attr)> list,
            object settings, Dictionary<string, Editor> editors, Action onChanged, Action<string> onPick, bool heading = true)
        {
            var panel = new StackPanel();
            if (heading)
                panel.Children.Add(new TextBlock
                {
                    Text = group,
                    FontFamily = Neon.Mono,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Neon.B(Neon.Cyan),
                    Margin = new Thickness(0, 12, 0, 5),
                });

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            foreach (var (prop, attr) in list)
            {
                var ed = MakeEditor(prop, attr, prop.GetValue(settings), onChanged);
                if (attr.Pick != PickKind.None)
                {
                    // 오른쪽에 "도면에서 집어오기" 버튼
                    var pick = Neon.Button("⌖", Neon.Magenta);
                    pick.Padding = new Thickness(7, 1, 7, 1);
                    pick.Margin = new Thickness(3, 0, 0, 0);
                    pick.ToolTip = "도면 객체를 선택해 가져오기";
                    var name = prop.Name;
                    pick.Click += (s, e) => onPick(name);
                    var dock = new DockPanel();
                    DockPanel.SetDock(pick, Dock.Right);
                    dock.Children.Add(pick);
                    dock.Children.Add(ed.View);
                    ed.View = dock;
                }
                int row = grid.RowDefinitions.Count;
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                FrameworkElement cell;
                if (prop.PropertyType == typeof(bool) || attr.Radio)
                {
                    cell = ed.View;
                    Grid.SetColumnSpan(cell, 2);
                }
                else
                {
                    var label = new TextBlock { Text = attr.Label, Foreground = Neon.B(Neon.Ink), VerticalAlignment = VerticalAlignment.Center, ToolTip = attr.Tip, TextWrapping = TextWrapping.Wrap };
                    var pair = new Grid();
                    pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
                    pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    Grid.SetColumn(ed.View, 1);
                    pair.Children.Add(label);
                    pair.Children.Add(ed.View);
                    cell = pair;
                    Grid.SetColumnSpan(cell, 2);
                }
                cell.Margin = new Thickness(0, 2, 0, 2);
                if (attr.Tip != null) cell.ToolTip = attr.Tip;
                Grid.SetRow(cell, row);
                grid.Children.Add(cell);
                ed.Element = cell;
                editors[prop.Name] = ed;
            }
            panel.Children.Add(grid);
            return panel;
        }

        private static FrameworkElement Tabs(List<(PropertyInfo prop, SettingAttribute attr)> list, object settings,
            Dictionary<string, Editor> editors, Action onChanged, Action<string> onPick)
        {
            var tabs = new TabControl
            {
                Background = Neon.B(Neon.Panel),
                BorderBrush = Neon.B(Neon.Line),
                Margin = new Thickness(0, 12, 0, 0),
                Padding = new Thickness(12, 4, 12, 10),
            };
            foreach (var tab in list.GroupBy(i => i.attr.Tab))
            {
                var content = new StackPanel();
                var groups = tab.GroupBy(i => i.attr.Group).ToList();
                foreach (var g in groups)
                    content.Children.Add(Section(g.Key, g.ToList(), settings, editors, onChanged, onPick, heading: groups.Count > 1));
                tabs.Items.Add(new TabItem { Header = tab.Key, Content = content, Template = TabTemplate(), Cursor = Cursors.Hand });
            }
            tabs.SelectionChanged += (s, e) => StyleTabs(tabs);
            tabs.SelectedIndex = 0;
            StyleTabs(tabs);
            return tabs;
        }

        private static void StyleTabs(TabControl tabs)
        {
            foreach (TabItem t in tabs.Items)
            {
                bool on = t.IsSelected;
                t.Foreground = Neon.B(on ? Neon.Cyan : Neon.Dim);
                t.BorderBrush = on ? Neon.B(Neon.Cyan) : Brushes.Transparent;
                t.Background = on ? Neon.B(Neon.Cyan, 0x18) : Brushes.Transparent;
            }
        }

        /// <summary>탭 머리: 글자 + 아래 네온 밑줄 (기본 Windows 탭 모양 대신)</summary>
        private static ControlTemplate TabTemplate()
        {
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0, 0, 0, 2));
            border.SetValue(Border.PaddingProperty, new Thickness(12, 5, 12, 5));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            border.AppendChild(cp);
            return new ControlTemplate(typeof(TabItem)) { VisualTree = border };
        }

        // ── 입력란 ───────────────────────────────────────────

        private static Editor MakeEditor(PropertyInfo prop, SettingAttribute attr, object value, Action onChanged)
        {
            var t = prop.PropertyType;
            var ed = new Editor { Prop = prop, Attr = attr };

            if (t == typeof(bool))
            {
                var cb = Neon.CheckBox(attr.Label, (bool)value);
                cb.Checked += (s, e) => onChanged();
                cb.Unchecked += (s, e) => onChanged();
                ed.Focus = cb;
                ed.View = cb;
                ed.Read = ed.Peek = () => cb.IsChecked == true;
                return ed;
            }

            if (t.IsEnum && attr.Radio)
            {
                var values = Enum.GetValues(t).Cast<object>().ToList();
                var box = new StackPanel();
                box.Children.Add(new TextBlock { Text = attr.Label, Foreground = Neon.B(Neon.Dim), Margin = new Thickness(0, 0, 0, 3) });
                var group = prop.Name + Guid.NewGuid().ToString("N");
                var radios = new List<RadioButton>();
                var wrap = new WrapPanel();
                foreach (var v in values)
                {
                    var rb = Neon.Radio(LabelAttribute.Of(v), group, Equals(v, value));
                    rb.Margin = new Thickness(0, 3, 18, 3);
                    rb.Checked += (s, e) => onChanged();
                    radios.Add(rb);
                    wrap.Children.Add(rb);
                }
                box.Children.Add(wrap);
                ed.Focus = radios[0];
                ed.View = box;
                ed.Read = ed.Peek = () => values[Math.Max(0, radios.FindIndex(r => r.IsChecked == true))];
                return ed;
            }

            if (t.IsEnum)
            {
                var values = Enum.GetValues(t).Cast<object>().ToList();
                var dd = Neon.DropDown(values.Select(LabelAttribute.Of).ToList(), values.IndexOf(value), i => onChanged());
                ed.Focus = dd;
                ed.View = dd;
                ed.Read = ed.Peek = () => values[Math.Max(0, (int)dd.Tag)];
                return ed;
            }

            var tb = new TextBox
            {
                Text = SettingsStore.Format(value),
                Padding = new Thickness(5, 3, 5, 3),
                Background = Neon.B(Neon.Panel),
                Foreground = Neon.B(Neon.Cyan),
                CaretBrush = Neon.B(Neon.Cyan),
                BorderBrush = Neon.B(Neon.Line),
                FontFamily = Neon.Mono,
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            tb.GotFocus += (s, e) => tb.BorderBrush = Neon.B(Neon.Cyan);
            tb.LostFocus += (s, e) => tb.BorderBrush = Neon.B(Neon.Line);
            tb.TextChanged += (s, e) => onChanged();
            ed.Focus = tb;
            ed.View = tb;
            ed.Read = () => SettingsStore.Parse(tb.Text, t);
            ed.Peek = () => tb.Text;

            // 추천 값이 있으면 오른쪽 ▾ 버튼으로 골라 넣기
            if (!string.IsNullOrEmpty(attr.Options))
            {
                var options = attr.Options.Split(',').Select(o => o.Trim()).ToList();
                var pick = Neon.Button("▾", Neon.Cyan);
                pick.Padding = new Thickness(8, 2, 8, 2);
                pick.Margin = new Thickness(2, 0, 0, 0);
                pick.Click += (s, e) =>
                {
                    var menu = Neon.Menu(options, i => tb.Text = options[i]);
                    menu.PlacementTarget = tb;
                    menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                    menu.MinWidth = tb.ActualWidth;
                    menu.IsOpen = true;
                };
                var dock = new DockPanel();
                DockPanel.SetDock(pick, Dock.Right);
                dock.Children.Add(pick);
                dock.Children.Add(tb);
                ed.View = dock;
            }

            // 모든 공통 설정창의 ACI 색상 입력에는 색상 견본/선택 아이콘을 함께 제공한다.
            // 숫자 직접 입력도 유지하므로 기존 설정 파일과 명령행 사용은 그대로 호환된다.
            if (t == typeof(int) && attr.Label.IndexOf("색상", StringComparison.Ordinal) >= 0)
            {
                var colorPick = Neon.Button("■", AciPreview(value is int i ? i : 256));
                colorPick.Padding = new Thickness(9, 2, 9, 2);
                colorPick.Margin = new Thickness(3, 0, 0, 0);
                colorPick.ToolTip = "색상 선택 창 열기";
                Action refreshColor = () =>
                {
                    int aci;
                    colorPick.Foreground = int.TryParse(tb.Text, out aci) ? Neon.B(AciPreview(aci)) : Neon.B(Neon.Dim);
                };
                refreshColor();
                tb.TextChanged += (s, e) => refreshColor();
                colorPick.Click += (s, e) =>
                {
                    int aci;
                    int.TryParse(tb.Text, out aci);
                    var initial = Autodesk.AutoCAD.Colors.Color.FromColorIndex(
                        aci == 0 ? Autodesk.AutoCAD.Colors.ColorMethod.ByBlock :
                        aci == 256 ? Autodesk.AutoCAD.Colors.ColorMethod.ByLayer : Autodesk.AutoCAD.Colors.ColorMethod.ByAci,
                        (short)aci);
                    // ColorDialog는 AutoCAD가 WinForms 형식으로 반환한다. 코어는 WPF 전용으로 유지하기 위해 동적 호출한다.
                    dynamic dialog = new Autodesk.AutoCAD.Windows.ColorDialog { IncludeByBlockByLayer = true, Color = initial };
                    if (!string.Equals(Convert.ToString(dialog.ShowDialog()), "OK", StringComparison.OrdinalIgnoreCase)) return;
                    dynamic selected = dialog.Color;
                    tb.Text = selected.IsByLayer ? "256" : selected.IsByBlock ? "0" : selected.ColorIndex.ToString();
                };
                var dock = new DockPanel();
                DockPanel.SetDock(colorPick, Dock.Right);
                dock.Children.Add(colorPick);
                dock.Children.Add(ed.View);
                ed.View = dock;
            }

            // 문자 스타일은 도면에 등록된 스타일을 이름과 견본으로 고를 수 있게 한다.
            if (t == typeof(string) && attr.Pick == PickKind.TextStyle)
            {
                var stylePick = Neon.Button("A", Neon.Cyan);
                stylePick.Padding = new Thickness(9, 2, 9, 2);
                stylePick.Margin = new Thickness(3, 0, 0, 0);
                stylePick.FontWeight = FontWeights.Bold;
                stylePick.ToolTip = "도면 문자 스타일 목록에서 선택";
                stylePick.Click += (s, e) => ShowTextStyleGallery(stylePick, tb);
                var dock = new DockPanel();
                DockPanel.SetDock(stylePick, Dock.Right);
                dock.Children.Add(stylePick);
                dock.Children.Add(ed.View);
                ed.View = dock;
            }
            return ed;
        }

        private static void ShowTextStyleGallery(FrameworkElement owner, TextBox target)
        {
            var names = new List<string>();
            try
            {
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var table = (Autodesk.AutoCAD.DatabaseServices.TextStyleTable)tr.GetObject(
                        Acad.Db.TextStyleTableId, Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead);
                    foreach (Autodesk.AutoCAD.DatabaseServices.ObjectId id in table)
                        names.Add(((Autodesk.AutoCAD.DatabaseServices.TextStyleTableRecord)tr.GetObject(id,
                            Autodesk.AutoCAD.DatabaseServices.OpenMode.ForRead)).Name);
                }
            }
            catch { }
            if (!names.Contains("Standard")) names.Insert(0, "Standard");
            names = names.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();

            var menu = new ContextMenu { PlacementTarget = owner, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
            var cards = new WrapPanel { Margin = new Thickness(5), MaxWidth = 360 };
            foreach (var name in names)
            {
                var captured = name;
                var card = new Button
                {
                    Template = Neon.FlatTemplate(),
                    Background = Neon.B(Neon.Panel), BorderBrush = Neon.B(Neon.Line),
                    Foreground = Neon.B(Neon.Ink), Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(2),
                    ToolTip = captured,
                    Content = new StackPanel
                    {
                        Children =
                        {
                            new TextBlock { Text = "AaBb123", FontSize = 15, Foreground = Neon.B(Neon.Ink) },
                            new TextBlock { Text = captured, FontSize = 10, Foreground = Neon.B(Neon.Dim), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 92 },
                        }
                    }
                };
                card.Click += (s, e) => { target.Text = captured; menu.IsOpen = false; };
                cards.Children.Add(card);
            }
            menu.Items.Add(new ScrollViewer { Content = cards, MaxHeight = 250, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            menu.IsOpen = true;
        }

        private static Color AciPreview(int aci)
        {
            switch (aci)
            {
                case 1: return Color.FromRgb(255, 70, 70);
                case 2: return Color.FromRgb(255, 230, 60);
                case 3: return Color.FromRgb(80, 235, 120);
                case 4: return Color.FromRgb(60, 225, 225);
                case 5: return Color.FromRgb(80, 150, 255);
                case 6: return Color.FromRgb(220, 85, 255);
                case 7: return Color.FromRgb(235, 235, 235);
                case 256: return Neon.Dim;
                default: return Color.FromRgb(205, 160, 80);
            }
        }

        // ── 조건부 활성화 ────────────────────────────────────

        private static void ApplyEnableRules(Dictionary<string, Editor> editors, List<(Button b, string rule)> buttons)
        {
            Func<string, object> peek = n => editors.TryGetValue(n, out var e) ? e.Peek() : null;
            foreach (var ed in editors.Values)
            {
                if (string.IsNullOrEmpty(ed.Attr.EnableIf)) continue;
                bool on = RuleHolds(ed.Attr.EnableIf, peek);
                ed.Element.IsEnabled = on;
                ed.Element.Opacity = on ? 1 : 0.35;
            }
            foreach (var (b, rule) in buttons) b.IsEnabled = RuleHolds(rule, peek);
        }

        /// <summary>"속성", "!속성", "속성=값1|값2" 조건을 쉼표로 이은 규칙 (모두 만족해야 참). 없는 속성은 참.</summary>
        public static bool RuleHolds(string rule, Func<string, object> value)
        {
            if (string.IsNullOrEmpty(rule)) return true;
            foreach (var raw in rule.Split(','))
            {
                var cond = raw.Trim();
                bool negate = cond.StartsWith("!");
                if (negate) cond = cond.Substring(1);
                var parts = cond.Split('=');
                var v = value(parts[0]);
                if (v == null) continue;
                bool ok = parts.Length == 1
                    ? v is bool flag && flag
                    : parts[1].Split('|').Any(x => string.Equals(x, v.ToString(), StringComparison.OrdinalIgnoreCase));
                if (negate ? ok : !ok) return false;
            }
            return true;
        }

        private static bool ReadAll(IEnumerable<Editor> editors, object settings)
        {
            foreach (var ed in editors)
            {
                try
                {
                    ed.Prop.SetValue(settings, ed.Read());
                }
                catch (Exception ex) when (ex is FormatException || ex is ArgumentException || ex is OverflowException)
                {
                    ed.Focus.BorderBrush = Neon.B(Neon.Magenta);
                    ed.Focus.Focus();
                    MessageBox.Show("입력 값을 확인하세요: " + ed.Attr.Label, "다온CAD");
                    return false;
                }
            }
            return true;
        }
    }
}

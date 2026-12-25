using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DaonCad.Core
{
    /// <summary>
    /// 검색되는 목록에서 하나 또는 여러 개 고르기 (네온 창). 레이어·외부참조·배치·백업 목록 등에 쓴다.
    /// 항목마다 오른쪽에 작은 설명(상태 등)을 붙일 수 있다. 취소하면 null, 콘솔에서는 미리 고른 항목(없으면 첫 항목).
    /// </summary>
    public static class ListPicker
    {
        public static List<int> Choose(string title, IList<string> items, bool multi, IList<string> details = null, ICollection<int> preselected = null)
        {
            if (items.Count == 0) return null;
            if (Acad.IsConsole)
                return preselected != null && preselected.Count > 0 ? preselected.ToList() : new List<int> { 0 };
            return ShowWindow(title, items, multi, details, preselected);
        }

        // 창(WPF·acmgd) 코드는 따로 둬서 콘솔에서는 JIT 되지 않게 한다
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static List<int> ShowWindow(string title, IList<string> items, bool multi, IList<string> details, ICollection<int> preselected)
        {
            var win = CreateWindow(title, items, multi, details, preselected);
            Autodesk.AutoCAD.ApplicationServices.Application.ShowModalWindow(win);
            return win.Tag as List<int>;
        }

        public static int ChooseOne(string title, IList<string> items, IList<string> details = null)
        {
            var r = Choose(title, items, false, details);
            return r == null || r.Count == 0 ? -1 : r[0];
        }

        /// <summary>창을 만든다 (띄우지는 않음). 고른 번호 목록은 닫은 뒤 Tag. 미리보기 도구도 쓴다.</summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static Window CreateWindow(string title, IList<string> items, bool multi, IList<string> details = null, ICollection<int> preselected = null)
        {
            var win = new Window
            {
                Title = "다온CAD — " + title,
                Width = 500,
                Height = 560,
                MinWidth = 320,
                MinHeight = 300,
                ResizeMode = ResizeMode.CanResizeWithGrip,
                WindowStyle = WindowStyle.None,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false,
                Background = Neon.B(Neon.Bg),
                BorderBrush = Neon.B(Neon.Line),
                BorderThickness = new Thickness(1),
                FontFamily = Neon.Body,
            };

            var chosen = new HashSet<int>(preselected ?? Array.Empty<int>());
            var root = new DockPanel { Margin = new Thickness(12) };

            var head = new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Neon.B(Neon.Ink), Margin = new Thickness(4, 0, 0, 8) };
            head.MouseLeftButtonDown += (s, e) => win.DragMove();
            DockPanel.SetDock(head, Dock.Top);
            root.Children.Add(head);

            var search = new TextBox
            {
                Background = Neon.B(Neon.Panel),
                Foreground = Neon.B(Neon.Ink),
                CaretBrush = Neon.B(Neon.Cyan),
                BorderBrush = Neon.B(Neon.Line),
                Padding = new Thickness(6, 4, 6, 4),
                FontFamily = Neon.Mono,
                ToolTip = "검색 — 이름 일부를 입력",
                Margin = new Thickness(0, 0, 0, 6),
            };
            DockPanel.SetDock(search, Dock.Top);
            root.Children.Add(search);

            var count = new TextBlock { Foreground = Neon.B(Neon.Dim), FontSize = 11, Margin = new Thickness(2, 0, 0, 6) };
            DockPanel.SetDock(count, Dock.Top);
            root.Children.Add(count);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
            DockPanel.SetDock(buttons, Dock.Bottom);
            root.Children.Add(buttons);

            var list = new StackPanel();
            root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });

            void Finish(List<int> result)
            {
                win.Tag = result;
                win.Close();
            }

            void Fill()
            {
                list.Children.Clear();
                var q = search.Text.Trim();
                int shown = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    if (q.Length > 0 && items[i].IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    shown++;
                    int k = i;
                    var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
                    if (details != null && k < details.Count && !string.IsNullOrEmpty(details[k]))
                    {
                        var d = new TextBlock { Text = details[k], Foreground = Neon.B(Neon.Dim), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0) };
                        DockPanel.SetDock(d, Dock.Right);
                        row.Children.Add(d);
                    }
                    if (multi)
                    {
                        var cb = Neon.CheckBox(items[k], chosen.Contains(k));
                        cb.Checked += (s, e) => { chosen.Add(k); Count(); };
                        cb.Unchecked += (s, e) => { chosen.Remove(k); Count(); };
                        row.Children.Add(cb);
                    }
                    else
                    {
                        var b = Neon.Button(items[k], Neon.Cyan);
                        b.HorizontalContentAlignment = HorizontalAlignment.Left;
                        b.Click += (s, e) => Finish(new List<int> { k });
                        row.Children.Add(b);
                    }
                    list.Children.Add(row);
                }
                Count(shown);
            }

            int lastShown = items.Count;
            void Count(int? shown = null)
            {
                if (shown.HasValue) lastShown = shown.Value;
                count.Text = $"{lastShown} / {items.Count}개" + (multi ? $"  ·  선택 {chosen.Count}" : "");
            }

            search.TextChanged += (s, e) => Fill();

            if (multi)
            {
                var all = Neon.Button("모두 선택", Neon.Teal);
                all.Click += (s, e) => { foreach (var i in Visible()) chosen.Add(i); Fill(); };
                var none = Neon.Button("해제", Neon.Teal);
                none.Click += (s, e) => { chosen.Clear(); Fill(); };
                var ok = Neon.Button("확인", Neon.Cyan, filled: true);
                ok.Click += (s, e) => Finish(chosen.OrderBy(i => i).ToList());
                foreach (var b in new[] { all, none, ok }) { b.Margin = new Thickness(0, 0, 6, 0); buttons.Children.Add(b); }
            }
            var cancel = Neon.Button("닫기", Neon.Magenta);
            cancel.Click += (s, e) => win.Close();
            buttons.Children.Add(cancel);

            IEnumerable<int> Visible()
            {
                var q = search.Text.Trim();
                for (int i = 0; i < items.Count; i++)
                    if (q.Length == 0 || items[i].IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) yield return i;
            }

            win.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) win.Close();
                else if (e.Key == Key.Enter && multi) Finish(chosen.OrderBy(i => i).ToList());
            };
            win.Loaded += (s, e) => search.Focus();
            win.Content = root;
            Fill();
            return win;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DaonCad.Core
{
    /// <summary>
    /// 다온CAD 화면 테마 (리본 시안과 같은 색): 차분한 남회색 바탕 + 부드러운 청록·산호·파랑.
    /// 이름(Cyan, Magenta …)은 예전 그대로 두고 값만 리본 색으로 바꿨다. 팔레트, 설정창, 아이콘이 모두 이 색을 쓴다.
    /// </summary>
    public static class Neon
    {
        public static readonly Color Cyan = Color.FromRgb(0x5D, 0xCA, 0xA5);
        public static readonly Color Magenta = Color.FromRgb(0xF0, 0x99, 0x7B);
        public static readonly Color Yellow = Color.FromRgb(0xFA, 0xC7, 0x75);
        public static readonly Color Green = Color.FromRgb(0x97, 0xC4, 0x59);
        public static readonly Color Purple = Color.FromRgb(0xAF, 0xA9, 0xEC);
        public static readonly Color Orange = Color.FromRgb(0xEF, 0x9F, 0x27);
        public static readonly Color Teal = Color.FromRgb(0x85, 0xB7, 0xEB);
        public static readonly Color Pink = Color.FromRgb(0xED, 0x93, 0xB1);
        public static readonly Color Amber = Color.FromRgb(0xFA, 0xC7, 0x75);

        public static readonly Color Bg = Color.FromRgb(0x1B, 0x1F, 0x2A);
        public static readonly Color Panel = Color.FromRgb(0x23, 0x28, 0x38);
        public static readonly Color Line = Color.FromRgb(0x3A, 0x41, 0x57);
        public static readonly Color HoverBg = Color.FromRgb(0x2F, 0x36, 0x50);
        public static readonly Color Ink = Color.FromRgb(0xE6, 0xE9, 0xF2);
        public static readonly Color Dim = Color.FromRgb(0x9A, 0xA3, 0xB8);
        public static readonly Color Off = Color.FromRgb(0x5A, 0x62, 0x78);

        // 예전 고정폭(Mono) 자리도 리본과 같은 본문 글꼴을 쓴다
        public static readonly FontFamily Mono = new FontFamily("Malgun Gothic");
        public static readonly FontFamily Body = new FontFamily("Malgun Gothic");

        public static SolidColorBrush B(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        public static SolidColorBrush B(Color c, byte alpha) => B(Color.FromArgb(alpha, c.R, c.G, c.B));

        /// <summary>
        /// 네온 테두리 버튼. filled=true면 네온색으로 채운 주 버튼.
        /// 기본 Windows 버튼 모양 대신 단순한 테두리 템플릿을 쓴다.
        /// </summary>
        public static Button Button(string text, Color accent, bool filled = false)
        {
            var normalBg = filled ? B(accent) : B(accent, 0x14);
            var hoverBg = filled ? B(accent, 0xD0) : B(accent, 0x38);
            var b = new Button
            {
                Content = text,
                Template = FlatTemplate(),
                Background = normalBg,
                BorderBrush = B(accent),
                Foreground = filled ? B(Bg) : B(accent),
                FontFamily = Mono,
                FontWeight = FontWeights.Normal,
                Padding = new Thickness(14, 5, 14, 5),
                Cursor = Cursors.Hand,
            };
            b.MouseEnter += (s, e) => b.Background = hoverBg;
            b.MouseLeave += (s, e) => b.Background = normalBg;
            b.IsEnabledChanged += (s, e) => b.Opacity = b.IsEnabled ? 1 : 0.35;
            return b;
        }

        /// <summary>Background/BorderBrush/Padding을 그대로 그리는 단순 버튼 템플릿 (Windows 기본 효과 없음)</summary>
        public static ControlTemplate FlatTemplate()
        {
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            return new ControlTemplate(typeof(Button)) { VisualTree = border };
        }

        // ── 체크 상자 / 라디오 버튼 / 드롭다운 (Windows 기본 모양은 어두운 바탕에서 표시가 안 보인다) ──

        public static CheckBox CheckBox(string text, bool isChecked) =>
            new CheckBox { Content = text, IsChecked = isChecked, Template = ToggleTemplate(typeof(CheckBox), round: false), Foreground = B(Ink), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center };

        public static RadioButton Radio(string text, string group, bool isChecked) =>
            new RadioButton { Content = text, GroupName = group, IsChecked = isChecked, Template = ToggleTemplate(typeof(RadioButton), round: true), Foreground = B(Ink), Cursor = Cursors.Hand };

        /// <summary>네모(체크) 또는 동그라미(라디오) 표시 + 글자. 켜지면 시안으로 빛난다.</summary>
        private static ControlTemplate ToggleTemplate(Type target, bool round)
        {
            var root = new FrameworkElementFactory(typeof(StackPanel));
            root.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            root.SetValue(System.Windows.Controls.Panel.BackgroundProperty, Brushes.Transparent);

            var box = new FrameworkElementFactory(typeof(Border), "box");
            box.SetValue(FrameworkElement.WidthProperty, 15.0);
            box.SetValue(FrameworkElement.HeightProperty, 15.0);
            box.SetValue(Border.BorderThicknessProperty, new Thickness(1.2));
            box.SetValue(Border.BorderBrushProperty, B(Cyan, 0xA0));
            box.SetValue(Border.BackgroundProperty, B(Panel));
            box.SetValue(Border.CornerRadiusProperty, new CornerRadius(round ? 7.5 : 3));
            box.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 7, 0));
            box.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            FrameworkElementFactory mark;
            if (round)
            {
                mark = new FrameworkElementFactory(typeof(System.Windows.Shapes.Ellipse), "mark");
                mark.SetValue(FrameworkElement.WidthProperty, 7.0);
                mark.SetValue(FrameworkElement.HeightProperty, 7.0);
                mark.SetValue(System.Windows.Shapes.Shape.FillProperty, B(Cyan));
            }
            else
            {
                mark = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path), "mark");
                mark.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M 2,7 L 5.5,10.5 L 12,3"));
                mark.SetValue(System.Windows.Shapes.Shape.StrokeProperty, B(Cyan));
                mark.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 2.0);
                mark.SetValue(FrameworkElement.MarginProperty, new Thickness(0.5, 0, 0, 0));
            }
            mark.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
            mark.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            mark.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            box.AppendChild(mark);

            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            root.AppendChild(box);
            root.AppendChild(content);

            var t = new ControlTemplate(target) { VisualTree = root };
            var on = new Trigger { Property = System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, Value = true };
            on.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "mark"));
            on.Setters.Add(new Setter(Border.BorderBrushProperty, B(Cyan), "box"));
            on.Setters.Add(new Setter(Border.BackgroundProperty, B(Cyan, 0x22), "box"));
            t.Triggers.Add(on);
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, B(Cyan), "box"));
            t.Triggers.Add(hover);
            return t;
        }

        /// <summary>
        /// 드롭다운: 현재 값을 보여주는 버튼, 누르면 어두운 목록이 펼쳐진다. 선택 번호는 Tag(int).
        /// </summary>
        public static Button DropDown(IList<string> items, int selected, Action<int> onSelect)
        {
            var label = new TextBlock { Text = selected >= 0 && selected < items.Count ? items[selected] : "", TextTrimming = TextTrimming.CharacterEllipsis };
            var arrow = new TextBlock { Text = "▾", Foreground = B(Cyan), Margin = new Thickness(8, 0, 0, 0) };
            var dock = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(arrow, Dock.Right);
            dock.Children.Add(arrow);
            dock.Children.Add(label);

            var b = new Button
            {
                Content = dock,
                Tag = selected,
                Template = FlatTemplate(),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = B(Panel),
                BorderBrush = B(Line),
                Foreground = B(Ink),
                FontFamily = Mono,
                Padding = new Thickness(6, 3, 6, 3),
                Cursor = Cursors.Hand,
            };
            // 버튼 안 내용을 가로로 꽉 채우도록
            dock.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.SizeChanged += (s, e) => dock.Width = Math.Max(0, b.ActualWidth - 14);
            b.MouseEnter += (s, e) => b.BorderBrush = B(Cyan);
            b.MouseLeave += (s, e) => b.BorderBrush = B(Line);
            b.Click += (s, e) =>
            {
                var menu = Menu(items, i =>
                {
                    b.Tag = i;
                    label.Text = items[i];
                    onSelect?.Invoke(i);
                });
                menu.PlacementTarget = b;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                menu.MinWidth = b.ActualWidth;
                menu.IsOpen = true;
            };
            return b;
        }

        /// <summary>어두운 네온 목록 메뉴</summary>
        public static ContextMenu Menu(IList<string> items, Action<int> onPick)
        {
            var menu = new ContextMenu
            {
                Background = B(Panel),
                BorderBrush = B(Line),
                Foreground = B(Ink),
                FontFamily = Mono,
                Padding = new Thickness(0, 2, 0, 2),
            };
            for (int i = 0; i < items.Count; i++)
            {
                int k = i;
                var text = new TextBlock { Text = items[i], Foreground = B(Ink), Padding = new Thickness(10, 4, 16, 4) };
                var row = new Border { Child = text, Background = Brushes.Transparent, Cursor = Cursors.Hand };
                row.MouseEnter += (s, e) => { row.Background = B(HoverBg); text.Foreground = B(Ink); };
                row.MouseLeave += (s, e) => { row.Background = Brushes.Transparent; text.Foreground = B(Ink); };
                row.MouseLeftButtonUp += (s, e) => { menu.IsOpen = false; onPick(k); };
                menu.Items.Add(row);
            }
            return menu;
        }
    }
}

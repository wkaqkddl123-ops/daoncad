using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DaonCad.Core;

namespace DaonCad.UI
{
    /// <summary>
    /// 명령 아이콘을 코드로 그린다 (사이버펑크): 짙은 바탕 + 오른쪽 위를 깎은 네온 테두리 + 빛나는 글자.
    /// 이미지 파일 없이 모든 아이콘을 같은 모양으로 만든다.
    /// </summary>
    public static class IconFactory
    {
        private static readonly Dictionary<string, ImageSource> Cache = new Dictionary<string, ImageSource>();
        private static readonly Typeface Face = new Typeface(new FontFamily("Consolas, Malgun Gothic"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

        /// <summary>명령 아이콘: 이름을 해석한 대상 그림 + 동작 배지 (CommandGlyphs). 준비 중인 명령은 흐리게.</summary>
        public static ImageSource ForCommand(CommandInfo cmd, int size, bool bright = false)
        {
            var (subject, badge) = CommandGlyphs.For(cmd);
            return Composite(subject, badge, IconColors.For(cmd), size, !bright && !cmd.IsImplemented);
        }

        /// <summary>판 없는 선 그림 + 오른쪽 아래 둥근 배지 (배지 = 분류 색 원 안에 짙은 선 그림)</summary>
        public static ImageSource Composite(string subject, string badge, Color color, int size, bool dimmed = false)
        {
            var key = $"c|{subject}|{badge}|{color}|{size}|{dimmed}";
            if (Cache.TryGetValue(key, out var img)) return img;
            if (dimmed) color = Color.FromArgb(0x78, color.R, color.G, color.B);
            double s = size;
            bool small = size <= 16;
            if (small) badge = null;   // 16px는 배지가 안 보이므로 큰 그림만
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                double span = badge == null ? s * 0.9 : s * 0.74;
                double off = badge == null ? s * 0.05 : 0;
                DrawPath(dc, subject, off, off, span, Neon.B(color), small ? 1.2 : 1.9);
                if (badge != null)
                {
                    double r = s * 0.3, cx = s - r - 0.3, cy = s - r - 0.3;
                    dc.DrawEllipse(Neon.B(color), new Pen(Neon.B(Neon.Bg), small ? 0.8 : 1.2), new Point(cx, cy), r, r);
                    double g = r * 1.45;
                    DrawPath(dc, badge, cx - g / 2, cy - g / 2, g, Neon.B(Neon.Bg), 1.7);
                }
            }
            var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            Cache[key] = bmp;
            return bmp;
        }

        /// <summary>24×24 경로를 (x, y)에서 한 변 span 크기로 둥근 끝 선으로 그린다</summary>
        private static void DrawPath(DrawingContext dc, string path, double x, double y, double span, Brush brush, double width)
        {
            if (string.IsNullOrEmpty(path)) return;
            var geo = Geometry.Parse(path).Clone();
            double k = span / 24.0;
            geo.Transform = new MatrixTransform(k, 0, 0, k, x, y);
            dc.DrawGeometry(null, new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, geo);
        }

        /// <summary>예전 글자 아이콘 (명령어·이름 앞 글자)</summary>
        public static ImageSource ForCommandText(CommandInfo cmd, int size) =>
            Get(Label(cmd), DaonTheme.ForTab(cmd.Tab), size, !cmd.IsImplemented);

        /// <summary>
        /// 아이콘 글자: 다온CAD 명령은 명령어(SVI, PFV), 명령이 없거나 다온PV 명령(DAON_…, TPV_…)은 이름 앞 글자.
        /// 숫자 순서 표시("1. 외곽경계")는 떼고 쓴다.
        /// </summary>
        private static string Label(CommandInfo cmd)
        {
            bool longCode = cmd.Code.IndexOf('_') >= 0;
            if (cmd.HasCode && !longCode) return cmd.Code;
            var name = cmd.Name;
            int dot = name.IndexOf(". ");
            if (dot > 0 && dot <= 2) name = name.Substring(dot + 2);
            return new string(name.Where(ch => !char.IsWhiteSpace(ch) && ch != '(' && ch != '.').ToArray());
        }

        public static ImageSource Get(string label, Color color, int size, bool dimmed = false)
        {
            var key = $"{label}|{color}|{size}|{dimmed}";
            if (Cache.TryGetValue(key, out var img)) return img;

            if (dimmed) color = Color.FromArgb(0x70, color.R, color.G, color.B);
            // 16px 아이콘은 두 글자, 32px는 네 글자까지
            var text = size <= 16 ? Trim(label, 2) : Trim(label, 4);

            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                double s = size, cut = s * 0.28, t = size <= 16 ? 1.0 : 1.5;
                double h = t / 2;

                // 오른쪽 위 모서리를 깎은 판
                var plate = new StreamGeometry();
                using (var g = plate.Open())
                {
                    g.BeginFigure(new Point(h, h), true, true);
                    g.LineTo(new Point(s - cut, h), true, false);
                    g.LineTo(new Point(s - h, cut), true, false);
                    g.LineTo(new Point(s - h, s - h), true, false);
                    g.LineTo(new Point(h, s - h), true, false);
                }
                plate.Freeze();
                dc.DrawGeometry(Neon.B(Neon.Bg), new Pen(Neon.B(color), t), plate);

                // 깎인 모서리 강조 선
                if (size > 16)
                    dc.DrawLine(new Pen(Neon.B(color), t * 2), new Point(s - cut + t, h + t), new Point(s - h - t, cut - t));

                double em = s * (text.Length <= 2 ? 0.46 : text.Length == 3 ? 0.36 : 0.28);
                var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    Face, em, Neon.B(color), 1.0);
                var origin = new Point((s - ft.Width) / 2, (s - ft.Height) / 2 + s * 0.04);

                // 글로우: 반투명 굵은 외곽선 뒤에 글자
                var geo = ft.BuildGeometry(origin);
                if (size > 16)
                    dc.DrawGeometry(null, new Pen(Neon.B(color, 0x50), em * 0.22), geo);
                dc.DrawGeometry(Neon.B(color), null, geo);
            }

            var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(dv);
            bmp.Freeze();
            Cache[key] = bmp;
            return bmp;
        }

        /// <summary>그림 아이콘 (리본 그룹): 판 없는 깔끔한 선 그림. 경로가 없으면 글자 아이콘.</summary>
        public static ImageSource Glyph(string path, string fallbackLabel, Color color, int size) =>
            string.IsNullOrEmpty(path) ? Get(fallbackLabel, color, size) : Composite(path, null, color, size);

        private static string Trim(string s, int n) => s.Length <= n ? s : s.Substring(0, n);
    }
}

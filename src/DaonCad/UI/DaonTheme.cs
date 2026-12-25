using System.Collections.Generic;
using System.Windows.Media;
using DaonCad.Core;

namespace DaonCad.UI
{
    /// <summary>다온CAD 화면 색상 (리본 시안과 같은 차분한 테마). 분류 색은 리본 아이콘 색과 같다.</summary>
    public static class DaonTheme
    {
        public static readonly Color Brand = Neon.Cyan;

        /// <summary>분류 색 = 리본 아이콘 색 (IconColors)과 같게</summary>
        public static Color ForTab(string tab) => tab == null ? Brand : IconColors.ForTab(tab);

        public static Brush Background => Neon.B(Neon.Bg);
        public static Brush Surface => Neon.B(Neon.Panel);
        public static Brush Text => Neon.B(Neon.Ink);
        public static Brush SubText => Neon.B(Neon.Dim);
        public static Brush Disabled => Neon.B(Neon.Off);
        public static Brush Border => Neon.B(Neon.Line);
        public static Brush Hover => Neon.B(Neon.HoverBg);

        public static SolidColorBrush Frozen(Color c) => Neon.B(c);
    }
}

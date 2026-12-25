using System.Collections.Generic;
using System.Windows.Media;
using DaonCad.Core;

namespace DaonCad.UI
{
    /// <summary>
    /// 아이콘 색: 리본을 볼 때 작업 단계가 바로 구분되도록 가공·편집·산출·관리마다 서로 다른 강조색을 쓴다.
    /// 다온PV는 칸(하위 그룹)마다 색. 창 테마(DaonTheme 네온)와는 따로 쓴다.
    /// </summary>
    public static class IconColors
    {
        private static Color C(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);

        public static readonly Color Teal = C(0x5DCAA5), Amber = C(0xEF9F27), Blue = C(0x85B7EB), Purple = C(0xAFA9EC),
            Coral = C(0xF0997B), Gray = C(0xB4B2A9), Green = C(0x97C459), Pink = C(0xED93B1);

        private static readonly Dictionary<string, Color> Tabs = new Dictionary<string, Color>
        {
            ["지형·측량"] = Teal,
            ["토목·인프라"] = Amber,
            ["스마트 도면화"] = Blue,
            ["스마트 텍스트"] = Purple,
            ["치수·주석"] = Coral,
            ["심볼·블록"] = Green,
            ["정밀 기하가공"] = Coral,
            ["고급 객체편집"] = Purple,
            ["수량산출·엑셀"] = Teal,
            ["도면 감사·유틸리티"] = Amber,
            ["태양광"] = Green,
            ["측량"] = Teal, ["토목"] = Amber, ["도면"] = Blue, ["문자"] = Purple, ["치수·블록"] = Coral,
            ["수정"] = Coral, ["편집"] = Purple, ["도구"] = Amber,
        };

        private static readonly Dictionary<string, Color> PvPanels = new Dictionary<string, Color>
        {
            ["설계 초안"] = Green, ["배열·도면변환"] = Green, ["구조물"] = Pink, ["전기"] = Amber, ["좌표·지도"] = Blue,
            ["GeoEngine"] = Blue, ["다온어스·AI"] = Purple, ["결과·공유"] = Teal, ["설정·관리"] = Gray,
        };

        public static Color ForTab(string tab) => tab != null && Tabs.TryGetValue(tab, out var c) ? c : Teal;

        /// <summary>칸 색: 다온PV는 칸마다, 나머지는 분류 색</summary>
        public static Color For(string tab, string panel) =>
            tab == RibbonBuilder.SolarCategory && panel != null && PvPanels.TryGetValue(panel, out var c) ? c : ForTab(tab);

        public static Color For(CommandInfo cmd) => For(cmd.Tab, cmd.Panel);
    }
}

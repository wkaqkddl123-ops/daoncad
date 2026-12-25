using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Autodesk.Windows;
using DaonCad.Core;

namespace DaonCad.UI
{
    /// <summary>
    /// 리본 구성:
    ///  · 다온PV: 설계 초안, 배열·도면변환, 구조물(2D). 맨 앞은 작업 네비게이터(다온 빠레트).
    ///  · 다온PV2: 구조물 3D, 전기, 특수PV/연동. 맨 앞은 작업 네비게이터.
    ///  · 다온PV3: 토목·인프라, 설정·관리. 맨 앞은 작업 네비게이터.
    ///  · 다온어스: 좌표·지도, GeoEngine, 다온어스·AI, 결과·공유 (GIS/공간정보/지적도/구글어스). 맨 앞은 작업 네비게이터.
    ///  · 다온CAD / 다온CAD2 / 다온CAD3: 토목, 측량, 도면, 문자, 치수·블록, 수정, 편집, 도구 패널. 맨 앞은 작업 네비게이터.
    /// 다온PV 플러그인이 만드는 구버전 자체 탭(TPV_*)은 설정에 따라 자동 숨김 처리한다.
    /// </summary>
    public static class RibbonBuilder
    {
        private const string TabIdPrefix = "DAONCAD_TAB_";
        private const int Rows = 3;
        public const string SolarCategory = "태양광";

        /// <summary>다온PV 플러그인이 만드는 리본 탭 Id</summary>
        private static readonly string[] DaonPvTabIds = { "TPV_RIBBON_TAB", "TPV_UPDATE_TEST_TAB", "TPV_DAS_RECOVERY_TAB" };

        public static void Build()
        {
            var ribbon = ComponentManager.Ribbon;
            if (ribbon == null) return;

            Remove(ribbon);
            HideDaonPvTabs(ribbon);

            if (SolarLoaded)
            {
                var solarGroups = CommandCatalog.All.Where(c => c.Tab == SolarCategory).GroupBy(c => c.Panel).ToList();

                var pv1Panels = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "설계 초안", "배열·도면변환", "구조물" };
                var pv2Panels = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "구조물 3D", "전기" };
                var pv3Panels = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "부재 가공·타공", "다온PV" };
                var pv4Panels = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "지형·인프라", "토목·인프라", "설정·관리" };
                var earthPanels = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "좌표·지도", "GeoEngine", "다온어스·AI", "결과·공유" };

                // 1. 다온PV 탭: 설계 초안, 배열·도면변환, 구조물 2D (2D 기본 및 모듈/기초 변환, 일괄산출)
                var pv = new RibbonTab { Title = "다온PV", Id = TabIdPrefix + "PV" };
                pv.Panels.Add(BuildPalettePanel());
                foreach (var group in solarGroups.Where(g => pv1Panels.Contains(g.Key)))
                    pv.Panels.Add(BuildSolarPanel(group.Key, group.ToList()));
                LockTabTitle(pv, solarGroups.Where(g => pv1Panels.Contains(g.Key)).SelectMany(g => g));
                ribbon.Tabs.Add(pv);

                // 2. 다온PV2 탭: 구조물 3D 모델링, 시공, 전기 계통
                var pv2 = new RibbonTab { Title = "다온PV2", Id = TabIdPrefix + "PV2" };
                pv2.Panels.Add(BuildPalettePanel());
                foreach (var group in solarGroups.Where(g => pv2Panels.Contains(g.Key)))
                    pv2.Panels.Add(BuildSolarPanel(group.Key, group.ToList()));
                LockTabTitle(pv2, solarGroups.Where(g => pv2Panels.Contains(g.Key)).SelectMany(g => g));
                ribbon.Tabs.Add(pv2);

                // 3. 다온PV3 탭: 부재 가공·타공, 3D 단면 승인도, 전개도 (CNC 타공 일람표, 특수연동)
                var pv3 = new RibbonTab { Title = "다온PV3", Id = TabIdPrefix + "PV3" };
                pv3.Panels.Add(BuildPalettePanel());
                foreach (var group in solarGroups.Where(g => pv3Panels.Contains(g.Key)))
                    pv3.Panels.Add(BuildSolarPanel(group.Key, group.ToList()));
                LockTabTitle(pv3, solarGroups.Where(g => pv3Panels.Contains(g.Key)).SelectMany(g => g));
                ribbon.Tabs.Add(pv3);

                // 4. 다온PV4 탭: 지형 안착(Drop), 경로 배열(Path), 부대토목·배수로, 캐드 관리
                var pv4 = new RibbonTab { Title = "다온PV4", Id = TabIdPrefix + "PV4" };
                pv4.Panels.Add(BuildPalettePanel());
                foreach (var group in solarGroups.Where(g => pv4Panels.Contains(g.Key)))
                    pv4.Panels.Add(BuildSolarPanel(group.Key, group.ToList()));
                LockTabTitle(pv4, solarGroups.Where(g => pv4Panels.Contains(g.Key)).SelectMany(g => g));
                ribbon.Tabs.Add(pv4);

                // 5. 다온어스 탭: 좌표·지도, GeoEngine, 다온어스·AI, 결과·공유 (지도, 지적도, 수치지형도, KML, 위성사진)
                var earth = new RibbonTab { Title = "다온어스", Id = TabIdPrefix + "EARTH" };
                earth.Panels.Add(BuildPalettePanel());
                foreach (var group in solarGroups.Where(g => earthPanels.Contains(g.Key)))
                    earth.Panels.Add(BuildSolarPanel(group.Key, group.ToList()));
                LockTabTitle(earth, solarGroups.Where(g => earthPanels.Contains(g.Key)).SelectMany(g => g));
                ribbon.Tabs.Add(earth);
            }

            var allCategories = CommandCatalog.Tabs.Where(t => t != SolarCategory).ToList();
            var tab1Categories = allCategories.Take(3).ToList();
            var tab2Categories = allCategories.Skip(3).Take(3).ToList();
            var tab3Categories = allCategories.Skip(6).ToList();

            var tab = new RibbonTab { Title = "다온CAD", Id = TabIdPrefix + "MAIN" };
            // 명령 팔레트가 맨 앞 (사용자 요청)
            tab.Panels.Add(BuildPalettePanel());
            foreach (var category in tab1Categories)
                tab.Panels.Add(BuildCategoryPanel(category));
            LockTabTitle(tab, CommandCatalog.All.Where(c => tab1Categories.Contains(c.Tab)));
            ribbon.Tabs.Add(tab);

            if (tab2Categories.Count > 0)
            {
                var tab2 = new RibbonTab { Title = "다온CAD2", Id = TabIdPrefix + "MAIN2" };
                tab2.Panels.Add(BuildPalettePanel());
                foreach (var category in tab2Categories)
                    tab2.Panels.Add(BuildCategoryPanel(category));
                LockTabTitle(tab2, CommandCatalog.All.Where(c => tab2Categories.Contains(c.Tab)));
                ribbon.Tabs.Add(tab2);
            }

            if (tab3Categories.Count > 0)
            {
                var tab3 = new RibbonTab { Title = "다온CAD3", Id = TabIdPrefix + "MAIN3" };
                tab3.Panels.Add(BuildPalettePanel());
                foreach (var category in tab3Categories)
                    tab3.Panels.Add(BuildCategoryPanel(category));
                LockTabTitle(tab3, CommandCatalog.All.Where(c => tab3Categories.Contains(c.Tab)));
                ribbon.Tabs.Add(tab3);
            }
        }

        /// <summary>무료배포용: 탭(상위메뉴) 안의 명령이 모두 잠겼으면 탭 제목에 자물쇠를 붙인다.</summary>
        private static void LockTabTitle(RibbonTab tab, IEnumerable<CommandInfo> cmds)
        {
            if (LockManager.AreAllLocked(cmds.ToList())) tab.Title = LockManager.LockPrefix(true) + tab.Title;
        }

        /// <summary>다온PV 플러그인 명령이 하나라도 등록돼 있는지</summary>
        public static bool SolarLoaded => CommandCatalog.All.Any(c => c.Tab == SolarCategory && c.IsImplemented);

        /// <summary>다온PV 자체 탭 숨기기 (설정이 켜져 있고 다온CAD의 다온PV 탭이 대신할 때)</summary>
        public static bool HideDaonPvTabs(RibbonControl ribbon)
        {
            if (!UserPrefs.HideDaonPvTabs || !SolarLoaded) return false;
            var stale = ribbon.Tabs.Where(t => (t.Id != null && DaonPvTabIds.Contains(t.Id)) || (t.Title != null && t.Title.Equals("다온PV") && (t.Id == null || !t.Id.StartsWith(TabIdPrefix)))).ToList();
            foreach (var t in stale) ribbon.Tabs.Remove(t);
            return stale.Count > 0;
        }

        /// <summary>다온PV 패널: 앞 명령 몇 개는 큰 아이콘 버튼(이름 두 줄), 나머지는 3단 작은 버튼</summary>
        private static RibbonPanel BuildSolarPanel(string group, List<CommandInfo> cmds)
        {
            var src = new RibbonPanelSource
            {
                Title = LockManager.LockPrefix(LockManager.AreAllLocked(cmds)) + group,
                DialogLauncher = new RibbonCommandItem
                {
                    Text = "태양광 네비게이터",
                    CommandHandler = new ActionCommand(() => PaletteHost.ShowCategory(SolarCategory)),
                },
            };
            int large = RibbonLayout.SolarLarge(cmds.Count);
            foreach (var cmd in cmds.Take(large))
            {
                var b = CommandButton(cmd);
                b.Text = RibbonLayout.TwoLines(RibbonLayout.Short(cmd.Name));
                b.Size = RibbonItemSize.Large;
                b.Orientation = Orientation.Vertical;
                src.Items.Add(b);
            }
            var rest = cmds.Skip(large).ToList();
            for (int i = 0; i < rest.Count; i += Rows)
            {
                var col = new RibbonRowPanel();
                for (int j = i; j < Math.Min(i + Rows, rest.Count); j++)
                {
                    if (j > i) col.Items.Add(new RibbonRowBreak());
                    var b = CommandButton(rest[j]);
                    b.Text = RibbonLayout.Short(rest[j].Name);
                    b.Size = RibbonItemSize.Standard;
                    col.Items.Add(b);
                }
                src.Items.Add(col);
            }
            return new RibbonPanel { Source = src };
        }

        public static void Remove(RibbonControl ribbon)
        {
            if (ribbon == null) return;
            foreach (var t in ribbon.Tabs.Where(t => t.Id != null && t.Id.StartsWith(TabIdPrefix)).ToList())
                ribbon.Tabs.Remove(t);
        }

        /// <summary>다온CAD 및 다온PV와 관련된 모든 리본 탭을 완전히 제거(클린 언로드)합니다.</summary>
        public static int RemoveAllRibbons(RibbonControl ribbon)
        {
            if (ribbon == null) return 0;
            var targetTabs = ribbon.Tabs.Where(t => 
                (t.Id != null && (t.Id.StartsWith(TabIdPrefix, StringComparison.OrdinalIgnoreCase) || 
                                  t.Id.StartsWith("TPV_", StringComparison.OrdinalIgnoreCase) ||
                                  DaonPvTabIds.Contains(t.Id))) ||
                (t.Title != null && (t.Title.StartsWith("다온", StringComparison.OrdinalIgnoreCase) ||
                                     t.Title.Contains("다온PV") ||
                                     t.Title.Contains("다온CAD") ||
                                     t.Title.Contains("다온어스") ||
                                     t.Title.Contains("업데이트 TEST") ||
                                     t.Title.Contains("구현 중")))
            ).ToList();

            int count = targetTabs.Count;
            foreach (var t in targetTabs)
            {
                try { ribbon.Tabs.Remove(t); } catch { }
            }
            try { ribbon.UpdateLayout(); } catch { }
            return count;
        }

        private static RibbonPanel BuildCategoryPanel(string category)
        {
            var color = IconColors.ForTab(category);
            var src = new RibbonPanelSource
            {
                Title = LockManager.LockPrefix(LockManager.IsTabLocked(category)) + category,
                DialogLauncher = new RibbonCommandItem
                {
                    Text = category + " 네비게이터",
                    CommandHandler = new ActionCommand(() => PaletteHost.ShowCategory(category)),
                },
            };

            var slots = RibbonLayout.Plan(category);
            foreach (var big in slots.Where(x => x.Large))
                src.Items.Add(GroupMenu(big, color));
            var small = slots.Where(x => !x.Large).ToList();
            for (int i = 0; i < small.Count; i += Rows)
            {
                var col = new RibbonRowPanel();
                for (int j = i; j < Math.Min(i + Rows, small.Count); j++)
                {
                    if (j > i) col.Items.Add(new RibbonRowBreak());
                    col.Items.Add(GroupMenu(small[j], color));
                }
                src.Items.Add(col);
            }
            return new RibbonPanel { Source = src };
        }

        /// <summary>하위 그룹 드롭다운: 누르면 그룹의 명령 목록이 펼쳐진다. 큰 칸은 그림 위·이름 아래 두 줄.</summary>
        private static RibbonSplitButton GroupMenu(RibbonSlot slot, Color color)
        {
            var menu = new RibbonSplitButton
            {
                Text = LockManager.LockPrefix(LockManager.AreAllLocked(slot.Cmds)) + slot.Label,
                ShowText = true,
                ShowImage = true,
                Size = slot.Large ? RibbonItemSize.Large : RibbonItemSize.Standard,
                Orientation = slot.Large ? Orientation.Vertical : Orientation.Horizontal,
                Image = IconFactory.Glyph(slot.Glyph, ShortLabel(slot.Group), color, 16),
                LargeImage = IconFactory.Glyph(slot.Glyph, ShortLabel(slot.Group), color, 32),
                IsSplit = false,
                IsSynchronizedWithCurrentItem = false,
                ListStyle = RibbonSplitButtonListStyle.List,
                ListImageSize = RibbonImageSize.Standard,
                ToolTip = LockManager.AreAllLocked(slot.Cmds) ? $"🔒 {RibbonLayout.Pretty(slot.Group)} — 잠김 (무료배포용 미개방)" : $"{RibbonLayout.Pretty(slot.Group)} — 명령 {slot.Cmds.Count}개",
            };
            foreach (var cmd in slot.Cmds)
                menu.Items.Add(CommandButton(cmd));
            return menu;
        }

        private static RibbonButton CommandButton(CommandInfo cmd)
        {
            bool locked = LockManager.IsLocked(cmd);
            string displayText = cmd.HasCode ? $"{cmd.Name}  ({cmd.Code})" : cmd.Name;
            if (locked) displayText = "🔒 " + displayText;

            return new RibbonButton
            {
                Text = displayText,
                ShowText = true,
                ShowImage = true,
                Image = IconFactory.ForCommand(cmd, 16),
                LargeImage = IconFactory.ForCommand(cmd, 32),
                ToolTip = new RibbonToolTip
                {
                    Title = locked ? $"🔒 {cmd.Name} (개발 진행 중)" : cmd.Name,
                    Command = cmd.Code,
                    Content = locked
                        ? "현재 기능 고도화 개발 및 검증 진행 중입니다.\n차기 업데이트를 통해 오픈될 예정입니다."
                        : (cmd.IsImplemented ? cmd.Tab + " › " + cmd.Panel : "준비 중인 기능입니다."),
                },
                CommandHandler = new ActionCommand(() => CommandRunner.Run(cmd)),
            };
        }

        private static RibbonPanel BuildPalettePanel()
        {
            bool navLocked = LockManager.IsNavigatorLocked;
            var src = new RibbonPanelSource { Title = LockManager.LockPrefix(navLocked) + "작업 네비게이터" };
            src.Items.Add(new RibbonButton
            {
                Text = LockManager.LockPrefix(navLocked) + "작업\n네비게이터",
                ShowText = true,
                ShowImage = true,
                Size = RibbonItemSize.Large,
                Orientation = Orientation.Vertical,
                LargeImage = IconFactory.Glyph(RibbonGlyphs.Named("paletteui"), "다온", IconColors.Teal, 32),
                Image = IconFactory.Glyph(RibbonGlyphs.Named("paletteui"), "다", IconColors.Teal, 16),
                ToolTip = navLocked ? "🔒 다온CAD 작업 네비게이터 — 잠김 (무료배포용 미개방)" : "다온CAD 작업 네비게이터 (DAONPALETTE)",
                CommandHandler = new ActionCommand(() => PaletteHost.Show()),
            });

            var col = new RibbonRowPanel();
            col.Items.Add(SmallButton(LockManager.LockPrefix(navLocked) + "즐겨찾기", IconFactory.Glyph(RibbonGlyphs.Named("star"), "★", IconColors.Teal, 16), PaletteHost.ShowFavorites));
            col.Items.Add(new RibbonRowBreak());
            col.Items.Add(SmallButton(LockManager.LockPrefix(navLocked) + "최근 사용", IconFactory.Glyph(RibbonGlyphs.Named("clock"), "↺", IconColors.Teal, 16), PaletteHost.ShowRecent));
            src.Items.Add(col);
            return new RibbonPanel { Source = src };
        }

        private static RibbonButton SmallButton(string text, ImageSource image, Action action) =>
            new RibbonButton
            {
                Text = text,
                ShowText = true,
                ShowImage = true,
                Size = RibbonItemSize.Standard,
                Image = image,
                CommandHandler = new ActionCommand(action),
            };

        /// <summary>아이콘에 넣을 두 글자 (변경/변환 → 변경, 치수 작성 → 치수)</summary>
        private static string ShortLabel(string text) =>
            new string(text.Where(ch => !char.IsWhiteSpace(ch) && ch != '·' && ch != '/').Take(2).ToArray());

        private sealed class ActionCommand : ICommand
        {
            private readonly Action _action;
            public ActionCommand(Action action) { _action = action; }
            public event EventHandler CanExecuteChanged { add { } remove { } }
            public bool CanExecute(object parameter) => true;
            public void Execute(object parameter) => _action();
        }
    }
}

using System;
using System.Collections.Specialized;
using System.Linq;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.Windows;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace DaonCad.UI
{
    /// <summary>
    /// 리본이 준비되면 다온 탭을 만들고, 작업공간(WSCURRENT)이 바뀌어 리본이 다시 그려지면 탭을 다시 붙인다.
    /// 다온PV 플러그인이 나중에 로드되거나 자기 탭을 다시 만들면, 다온PV 탭을 갱신하고 그쪽 탭은 숨긴다.
    /// 처음 한 번은 (설정이 켜져 있으면) 명령 팔레트도 띄운다.
    /// </summary>
    internal static class RibbonHook
    {
        private static bool _queued;
        private static bool _watchingTabs;
        public static bool SuppressAutoBuild { get; set; }

        public static void Attach()
        {
            if (ComponentManager.Ribbon != null)
                Queue();
            else
                ComponentManager.ItemInitialized += OnItemInitialized;

            AcApp.SystemVariableChanged += OnSysVarChanged;
            Core.CommandCatalog.RegistryChanged += (s, e) => Queue();
            AcApp.DocumentManager.DocumentCreated += (s, e) => TryShowPalette();
            AcApp.DocumentManager.DocumentActivated += (s, e) => TryShowPalette();
        }

        /// <summary>다음 유휴 시간에 한 번만 리본을 다시 만든다</summary>
        private static void Queue()
        {
            if (_queued) return;
            _queued = true;
            AcApp.Idle += BuildOnIdle;
        }

        private static void OnItemInitialized(object sender, RibbonItemEventArgs e)
        {
            if (ComponentManager.Ribbon == null) return;
            ComponentManager.ItemInitialized -= OnItemInitialized;
            Queue();
        }

        private static void OnSysVarChanged(object sender, SystemVariableChangedEventArgs e)
        {
            if (string.Equals(e.Name, "WSCURRENT", StringComparison.OrdinalIgnoreCase))
                Queue();
        }

        /// <summary>다온PV가 자기 탭을 (다시) 추가하면 숨기도록 리본 탭 목록을 지켜본다</summary>
        private static void WatchTabs(RibbonControl ribbon)
        {
            if (_watchingTabs || !(ribbon.Tabs is INotifyCollectionChanged watched)) return;
            _watchingTabs = true;
            watched.CollectionChanged += (s, e) =>
            {
                if (e.NewItems == null) return;
                if (e.NewItems.OfType<RibbonTab>().Any(t => t.Id != null && t.Id.StartsWith("TPV_", StringComparison.OrdinalIgnoreCase)))
                    Queue();
            };
        }

        private static bool _paletteShown;

        private static void BuildOnIdle(object sender, EventArgs e)
        {
            AcApp.Idle -= BuildOnIdle;
            _queued = false;
            if (SuppressAutoBuild) return;
            try
            {
                RibbonBuilder.Build();
                if (ComponentManager.Ribbon != null) WatchTabs(ComponentManager.Ribbon);
                PaletteHost.RefreshIfOpen();
            }
            catch (Exception ex) { DaonApp.Write($"\n[다온CAD] 리본 생성 실패: {ex.Message}\n"); }

            TryShowPalette();
        }

        private static void TryShowPalette()
        {
            if (_paletteShown || !Core.UserPrefs.AutoShowPalette || AcApp.DocumentManager.MdiActiveDocument == null) return;
            _paletteShown = true;
            try { PaletteHost.Show(silentWhenLocked: true); }
            catch (Exception ex) { DaonApp.Write($"\n[다온CAD] 팔레트 열기 실패: {ex.Message}\n"); }
        }
    }
}

using System;
using System.Drawing;
using Autodesk.AutoCAD.Windows;

namespace DaonCad.UI
{
    /// <summary>다온 작업 네비게이터 창(PaletteSet). 위치/도킹 상태는 GUID 기준으로 AutoCAD가 기억한다.</summary>
    public static class PaletteHost
    {
        private static readonly Guid PaletteId = new Guid("6C0F2B5E-3D1A-4E8B-9A44-D40C0ADC0A01");
        private static PaletteSet _set;
        private static CommandPalette _content;

        /// <summary>팔레트를 열고 해당 분류만 보여준다. null이면 전체.</summary>
        public static void ShowCategory(string category)
        {
            // 무료배포용: 잠긴 상위메뉴의 네비게이터는 열지 않는다. (태양광 분류는 다온PV 전체 범위)
            if (category != null && Core.LockManager.IsTabLocked(category))
            {
                Core.CommandRunner.Alert(Core.LockManager.GetLockedMessage(category + " 네비게이터"));
                return;
            }
            if (!Show()) return;
            _content.ShowCategory(category);
        }

        public static void ShowFavorites()
        {
            if (!Show()) return;
            _content.ShowFavorites();
        }

        public static void ShowRecent()
        {
            if (!Show()) return;
            _content.ShowRecent();
        }

        /// <summary>구현 명령이 바뀌었을 때 (다온PV 로드 등) 열려 있는 팔레트를 다시 그린다</summary>
        public static void RefreshIfOpen() => _content?.Reload();

        /// <summary>네비게이터를 연다. 무료배포용에서 개방된 기능이 없으면 잠금 안내만 하고 false.</summary>
        public static bool Show(bool silentWhenLocked = false)
        {
            if (Core.LockManager.IsNavigatorLocked)
            {
                if (!silentWhenLocked) Core.CommandRunner.Alert(Core.LockManager.GetLockedMessage("작업 네비게이터"));
                return false;
            }
            if (_set == null)
            {
                _set = new PaletteSet("다온 작업 네비게이터", "DAONPALETTE", PaletteId)
                {
                    Style = PaletteSetStyles.ShowAutoHideButton | PaletteSetStyles.ShowCloseButton | PaletteSetStyles.Snappable,
                    MinimumSize = new Size(260, 320),
                };
                _content = new CommandPalette();
                _set.AddVisual("명령", _content);
                // 처음 한 번만 오른쪽에 놓는다. 그 뒤로는 사용자가 옮긴 위치·크기를 AutoCAD가 기억한다.
                // (매번 왼쪽으로 붙이면 다른 플러그인 팔레트와 자리를 다툰다)
                if (!Core.UserPrefs.PalettePlaced)
                {
                    _set.Size = new Size(320, 640);
                    _set.Dock = DockSides.Right;
                    Core.UserPrefs.PalettePlaced = true;
                }
            }
            _set.Visible = true;
            _content.FocusSearch();
            return true;
        }

        /// <summary>팔레트 창을 닫고 리소스를 해제합니다.</summary>
        public static void Close()
        {
            if (_set != null)
            {
                try
                {
                    _set.Visible = false;
                    _set.Dispose();
                }
                catch { }
                _set = null;
                _content = null;
            }
        }
    }
}

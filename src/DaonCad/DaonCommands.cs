using System.Linq;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace DaonCad
{
    /// <summary>다온CAD 자체 명령(팔레트, 리본, 정보)</summary>
    public sealed class DaonCommands
    {
        [CommandMethod("DAONCAD", "DAONPALETTE", CommandFlags.Modal)]
        public void ShowPalette() => UI.PaletteHost.Show();

        /// <summary>AutoCAD를 켤 때 팔레트를 자동으로 띄울지 켜고 끈다</summary>
        [CommandMethod("DAONCAD", "DAONPALETTEAUTO", CommandFlags.Modal)]
        public void TogglePaletteAuto()
        {
            UserPrefs.AutoShowPalette = !UserPrefs.AutoShowPalette;
            DaonApp.Write(UserPrefs.AutoShowPalette
                ? "\n시작할 때 명령 팔레트를 자동으로 띄웁니다.\n"
                : "\n시작할 때 명령 팔레트를 띄우지 않습니다. (DAONPALETTE로 열기)\n");
        }

        /// <summary>다온PV 플러그인 자체 리본 탭(다온PV/업데이트 TEST/구현 중) 숨기기를 켜고 끈다</summary>
        [CommandMethod("DAONCAD", "DAONPVTABS", CommandFlags.Modal)]
        public void ToggleDaonPvTabs()
        {
            UserPrefs.HideDaonPvTabs = !UserPrefs.HideDaonPvTabs;
            DaonApp.Write(UserPrefs.HideDaonPvTabs
                ? "\n다온PV 자체 리본 탭을 숨기고 다온CAD의 다온PV 탭을 씁니다.\n"
                : "\n다온PV 자체 리본 탭을 다시 보이게 합니다. AutoCAD를 다시 시작하면 다온PV가 탭을 만듭니다.\n");
            UI.RibbonBuilder.Build();
        }

        [CommandMethod("DAONCAD", "DAONRIBBON", CommandFlags.Modal)]
        public void RebuildRibbon()
        {
            UI.RibbonHook.SuppressAutoBuild = false;
            UI.RibbonBuilder.Build();
            DaonApp.Write("\n다온CAD 리본을 다시 만들었습니다.\n");
        }

        /// <summary>
        /// 다온CAD 리본 메뉴 및 팔레트를 화면에서 완전히 언로드하고 클린 삭제합니다.
        /// </summary>
        [CommandMethod("DAONCAD", "DNCLEAN", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "DNCLEANUP", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "DAONCLEAN", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "DNUNLOAD", CommandFlags.Modal)]
        public void CleanUI()
        {
            UI.RibbonHook.SuppressAutoBuild = true;
            int removedTabs = 0;
            try
            {
                if (Autodesk.Windows.ComponentManager.Ribbon != null)
                {
                    removedTabs = UI.RibbonBuilder.RemoveAllRibbons(Autodesk.Windows.ComponentManager.Ribbon);
                }
            }
            catch (System.Exception ex)
            {
                DaonApp.Write($"\n[다온CAD] 리본 정리 중 오류: {ex.Message}\n");
            }

            try
            {
                UI.PaletteHost.Close();
            }
            catch (System.Exception ex)
            {
                DaonApp.Write($"\n[다온CAD] 팔레트 정리 중 오류: {ex.Message}\n");
            }

            // 다온PV 팔레트도 함께 정리
            try
            {
                var pvAsm = System.AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => a.GetName().Name != null && a.GetName().Name.StartsWith("DaonCad.Pv", System.StringComparison.OrdinalIgnoreCase));
                if (pvAsm != null)
                {
                    var ribbonMgrType = pvAsm.GetType("TPV.Acad.UI.RibbonManager");
                    ribbonMgrType?.GetMethod("RemoveRibbon", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.Invoke(null, null);

                    var tpvPalType = pvAsm.GetType("TPV.Acad.UI.TpvPalette");
                    tpvPalType?.GetMethod("DisposePalette", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.Invoke(null, null);

                    var dasPalType = pvAsm.GetType("TPV.Acad.UI.DasRecoveryPalette");
                    dasPalType?.GetMethod("DisposePalette", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.Invoke(null, null);

                    var aiPalType = pvAsm.GetType("TPV.Acad.AI.AiChatPalette");
                    aiPalType?.GetMethod("DisposePalette", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)?.Invoke(null, null);
                }
            }
            catch { }

            DaonApp.Write($"\n[다온CAD] 리본 메뉴(탭 {removedTabs}개) 및 명령 팔레트가 완전히 클린 삭제(언로드)되었습니다.\n");
            AcApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage("\n★ 다온CAD UI 클린 삭제 완료! (다시 표시하려면 'DAONRIBBON' 또는 'DN'을 실행하세요)\n");
        }

        [CommandMethod("DAONCAD", "DAONABOUT", CommandFlags.Modal)]
        public void About()
        {
            var ver = typeof(DaonCommands).Assembly.GetName().Version;
            int done = CommandCatalog.All.Count(c => c.IsImplemented);
            var msg = $"다온CAD {ver.Major}.{ver.Minor}.{ver.Build}\n\n" +
                $"구현된 명령: {done} / {CommandCatalog.All.Count}";
            // 콘솔(accoreconsole)에서는 알림 창을 띄울 수 없어 명령창에 출력한다.
            // (ShowAlertDialog 는 콘솔에서 명령을 멈춘다.)
            if (Acad.IsConsole)
                AcApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage("\n" + msg.Replace("\n", " | ") + "\n");
            else
                AcApp.ShowAlertDialog(msg);
        }

        /// <summary>
        /// 다온CAD 독자 실행기: DN
        /// </summary>
        [CommandMethod("DAONCAD", "DN", CommandFlags.Modal)]
        public void DaonRun()
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var pCmd = doc.Editor.GetString("\n[다온CAD 독자 실행] 명령어 입력 (예: DQ001, DQ004, CURVE2G / 엔터: 팔레트): ");
            if (pCmd.Status != Autodesk.AutoCAD.EditorInput.PromptStatus.OK || string.IsNullOrWhiteSpace(pCmd.StringResult))
            {
                UI.PaletteHost.Show();
                return;
            }

            string target = pCmd.StringResult.Trim().ToUpperInvariant();
            if (target.StartsWith("DN_")) target = target.Substring(3);

            doc.SendStringToExecute("\x03\x03_DAONCAD." + target + " ", true, false, false);
        }
    }
}

using Autodesk.AutoCAD.ApplicationServices;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace DaonCad.Core
{
    /// <summary>리본/팔레트에서 명령을 실행한다. 아직 구현되지 않은 명령은 안내만 띄운다.</summary>
    public static class CommandRunner
    {
        public static void Run(CommandInfo cmd)
        {
            if (cmd == null) return;

            if (!cmd.IsImplemented)
            {
                Alert($"{cmd.Name}\n\n이 기능은 준비 중입니다.");
                return;
            }

            if (LockManager.IsLocked(cmd))
            {
                Alert(LockManager.GetLockedMessage(cmd.Name));
                return;
            }

            Document doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;

            UserPrefs.AddRecent(cmd.Id);
            try { TelemetryService.TrackCommand(cmd.Code, cmd.Name); } catch { }
            // AutoCAD 명령행 호출: 글로벌 명령 코드 그대로 전송하여 실행 보장.
            // 접두어(_DAONCAD.)를 붙이면 AutoCAD 인터프리터가 인식하지 못해 '알 수 없는 명령'이 된다.
            string command = cmd.Code;
            doc.SendStringToExecute("\x03\x03" + command + " ", true, false, false);
        }

        /// <summary>콘솔(accoreconsole)에서는 알림 창 대신 명령창에 출력한다.</summary>
        public static void Alert(string msg)
        {
            if (Acad.IsConsole)
                AcApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage("\n" + msg.Replace("\n", " | ") + "\n");
            else
                AcApp.ShowAlertDialog(msg);
        }
    }
}

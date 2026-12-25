using System;
using Autodesk.AutoCAD.ApplicationServices;
using DaonCad.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace DaonCad
{
    /// <summary>
    /// 무료배포용(Public) 잠금 강제: 명령창에 직접 입력하거나 다른 경로로 실행해도
    /// 잠긴 다온CAD 기능 명령은 시작 전에 거부(Veto)한다.
    /// 카탈로그(commands.tsv)에 있는 기능 명령만 대상이며 AutoCAD 기본 명령은 건드리지 않는다.
    /// </summary>
    internal static class CommandGuard
    {
        private static bool _attached;

        public static void Attach()
        {
            if (_attached || !LockManager.IsRestricted) return;
            _attached = true;
            AcApp.DocumentManager.DocumentLockModeChanged += OnLockModeChanged;
        }

        private static void OnLockModeChanged(object sender, DocumentLockModeChangedEventArgs e)
        {
            try
            {
                var name = Normalize(e.GlobalCommandName);
                if (name.Length == 0 || !LockManager.IsCatalogCommand(name)) return;
                if (LockManager.IsLocked(name))
                {
                    e.Veto();
                    e.Document?.Editor.WriteMessage("\n" + LockManager.GetLockedMessage(name).Replace("\n", " ") + "\n");
                    return;
                }

                // 잠기지 않은 정상 카탈로그 명령어 실행 기록
                try { TelemetryService.TrackCommand(name, name); } catch { }
            }
            catch
            {
                // 잠금 검사 실패가 AutoCAD 명령 흐름을 막지 않도록 무시한다.
            }
        }

        /// <summary>"#COXY", "_DAONCAD.COXY" 같은 표기를 명령 코드로 정리한다.</summary>
        private static string Normalize(string raw)
        {
            var s = (raw ?? "").Trim().TrimStart('#', '_', '.', '\'');
            int dot = s.LastIndexOf('.');
            if (dot >= 0) s = s.Substring(dot + 1);
            return s.Trim();
        }
    }
}

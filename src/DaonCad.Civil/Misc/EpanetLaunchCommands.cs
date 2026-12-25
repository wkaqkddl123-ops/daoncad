using System;
using System.Diagnostics;
using System.IO;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Misc.EpanetLaunchCommands))]
namespace DaonCad.Civil.Misc
{
    /// <summary>별도 설치된 EPANET으로 다온CAD가 생성한 INP 프로젝트를 연다.</summary>
    public sealed class EpanetLaunchCommands
    {
        public sealed class EpanetLaunchSettings
        {
            [Setting("EPANET 실행 파일", "실행 설정", Tip = "epanet2w.exe 등 설치된 EPANET 실행 파일을 한 번 지정하면 이 PC에 저장됩니다.")]
            public string ExecutablePath { get; set; } = "";
        }

        [CommandMethod("DAONCAD", "EPANETRUN", CommandFlags.Modal)]
        public void Run()
        {
            const string code = "EPANETRUN";
            var s = SettingsStore.Load<EpanetLaunchSettings>(code);
            if (string.IsNullOrWhiteSpace(s.ExecutablePath) || !File.Exists(s.ExecutablePath))
            {
                s.ExecutablePath = Pick("EPANET 실행 파일 선택", "EPANET 실행 파일 (*.exe)|*.exe");
                if (string.IsNullOrWhiteSpace(s.ExecutablePath)) { Acad.Write("\nEPANET 실행 파일을 지정하지 않았습니다."); return; }
                SettingsStore.Save(code, s);
            }
            var inp = Pick("열 EPANET INP 파일 선택", "EPANET 프로젝트 (*.inp)|*.inp"); if (string.IsNullOrWhiteSpace(inp)) return;
            try { Process.Start(new ProcessStartInfo { FileName = s.ExecutablePath, Arguments = "\"" + inp + "\"", UseShellExecute = true }); Acad.Write("\nEPANET 실행: " + Path.GetFileName(inp)); }
            catch (System.Exception ex) { Acad.Write("\nEPANET 실행 실패: " + ex.Message); }
        }
        private static string Pick(string title, string filter) { if (Acad.IsConsole) return Acad.GetString(title + " 경로 (엔터 = 취소): ", true)?.Trim('\"'); var dlg = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true }; return dlg.ShowDialog() == true ? dlg.FileName : null; }
    }
}

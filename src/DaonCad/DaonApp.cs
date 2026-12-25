using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

[assembly: ExtensionApplication(typeof(DaonCad.DaonApp))]
[assembly: CommandClass(typeof(DaonCad.DaonCommands))]

namespace DaonCad
{
    /// <summary>
    /// 다온CAD 진입점. 같은 폴더의 기능 모듈(DaonCad.*.dll)을 불러오고 리본을 만든다.
    /// 모듈을 추가할 때는 DQ012만 폴더에 넣으면 된다.
    /// </summary>
    public sealed class DaonApp : IExtensionApplication
    {
        public static bool IsConsole { get; } =
            System.Diagnostics.Process.GetCurrentProcess().ProcessName.IndexOf("accoreconsole", StringComparison.OrdinalIgnoreCase) >= 0;

        public void Initialize()
        {
            try
            {
                CommandCatalog.ScanAssembly(typeof(DaonApp).Assembly);
                LoadModules();
                CommandCatalog.WatchPartners();
                CommandGuard.Attach();

                try
                {
                    var cadVer = AcApp.Version != null ? AcApp.Version.ToString() : "AutoCAD";
                    TelemetryService.Initialize("v0.28.7", cadVer);
                }
                catch { }

                if (!IsConsole)
                    UiStartup();

                // FILEDIA=1 고정: 파일 대화상자가 항상 열리도록 유지한다.
                // 로드 시 세팅 + 새 도면이 열릴 때마다 재강제해 중간에 0으로 바뀌지 않게 한다.
                ForceFilediaOne();
                AcApp.DocumentManager.DocumentCreated += (s, e) => ForceFilediaOne();

                Write("\n다온CAD 로드됨 — 명령 팔레트: DAONPALETTE\n");
            }
            catch (System.Exception ex)
            {
                Write($"\n[다온CAD] 초기화 실패: {ex}\n");
            }
        }

        public void Terminate() { }

        /// <summary>FILEDIA 시스템 변수를 항상 1로 유지한다 (파일 대화상자 강제 사용).</summary>
        private static void ForceFilediaOne()
        {
            try { AcApp.SetSystemVariable("FILEDIA", 1); }
            catch { /* 콘솔 세션 등에서는 무시 */ }
        }

        private static void LoadModules()
        {
            var dir = Path.GetDirectoryName(typeof(DaonApp).Assembly.Location);
            var skip = new[] { "DaonCad.dll", "DaonCad.Core.dll" };

            foreach (var path in Directory.GetFiles(dir, "DaonCad.*.dll")
                         .Where(p => !skip.Contains(Path.GetFileName(p), StringComparer.OrdinalIgnoreCase)))
            {
                // PackageContents에서 직접 올린 모듈(PV 등)은 중복 로드하지 않는다.
                // AutoCAD가 직접 로드한 경우에만 [CommandMethod] 등록이 보장된다.
                var moduleName = Path.GetFileNameWithoutExtension(path);
                var alreadyLoaded = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(a => string.Equals(a.GetName().Name, moduleName, StringComparison.OrdinalIgnoreCase));
                if (alreadyLoaded != null)
                {
                    CommandCatalog.ScanAssembly(alreadyLoaded);
                    continue;
                }
                try
                {
                    // AutoCAD 등록 로더로 불러야 각 모듈의 [CommandMethod]가 명령창에 등록된다.
                    // 단순 Assembly.LoadFrom은 팔레트에는 명령이 보이지만 DAON_* 명령이 "알 수 없는 명령"이 될 수 있다.
                    // 진단 목적으로만 DAONCAD_LOADMODE=assembly일 때 직접 로드를 허용한다.
                    if (Environment.GetEnvironmentVariable("DAONCAD_LOADMODE") == "assembly") Assembly.LoadFrom(path);
                    else ExtensionLoader.Load(path);
                    var asm = AppDomain.CurrentDomain.GetAssemblies()
                        .FirstOrDefault(a => !a.IsDynamic && (string.Equals(a.GetName().Name, moduleName, StringComparison.OrdinalIgnoreCase)
                                                              || (a.Location != null && string.Equals(a.Location, path, StringComparison.OrdinalIgnoreCase))));
                    if (asm != null) CommandCatalog.ScanAssembly(asm);
                }
                catch (System.Exception ex)
                {
                    Write($"\n[다온CAD] 모듈 로드 실패: {Path.GetFileName(path)} — {ex.Message}\n");
                }
            }
        }

        private static bool StandalonePvAvailable()
        {
            if (AppDomain.CurrentDomain.GetAssemblies().Any(a => (a.GetName().Name ?? "").StartsWith("TPV.Acad", StringComparison.OrdinalIgnoreCase))) return true;
            try
            {
                var bundle = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Autodesk", "ApplicationPlugins", "DAONPV.bundle");
                return File.Exists(Path.Combine(bundle, "PackageContents.xml"));
            }
            catch { return false; }
        }

        // UI(acmgd/AdWindows)는 accoreconsole에 없으므로 별도 메서드로 분리해 콘솔에서는 JIT 되지 않게 한다.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void UiStartup()
        {
            UI.RibbonHook.Attach();
        }

        internal static void Write(string msg)
        {
            AcApp.DocumentManager.MdiActiveDocument?.Editor.WriteMessage(msg);
        }
    }
}

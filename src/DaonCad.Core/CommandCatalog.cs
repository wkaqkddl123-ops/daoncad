using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Autodesk.AutoCAD.Runtime;

namespace DaonCad.Core
{
    /// <summary>
    /// 메뉴에 올라가는 명령 하나.
    /// Id는 매뉴얼 대조용 내부 값(사용자에게 보이지 않음), Code는 사용자가 입력하는 다온CAD 명령(비어 있으면 아직 없음).
    /// </summary>
    public sealed class CommandInfo
    {
        public string Id { get; }
        public string Code { get; }
        public string Name { get; }
        public string Tab { get; }
        public string Panel { get; }
        public bool HasCode => Code.Length > 0;
        public bool IsImplemented => HasCode && CommandCatalog.IsRegistered(Code);

        public CommandInfo(string id, string code, string name, string tab, string panel)
        {
            Id = id;
            Code = code;
            Name = name;
            Tab = tab;
            Panel = panel;
        }
    }

    /// <summary>Resources/commands.tsv(tools/build_menu.py 생성)에서 읽은 전체 명령 목록과 실제 구현 여부.</summary>
    public static class CommandCatalog
    {
        private static readonly Dictionary<string, string> LegacyIdAliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
        };
        private static List<CommandInfo> _all;
        private static readonly HashSet<string> Registered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static IReadOnlyList<CommandInfo> All => _all ?? (_all = Load());

        /// <summary>분류 순서 (파일에 나온 순서 그대로)</summary>
        public static IEnumerable<string> Tabs => All.Select(c => c.Tab).Distinct();

        public static string ResolveId(string id) => id != null && LegacyIdAliases.TryGetValue(id, out var current) ? current : id;

        public static CommandInfo Find(string id) =>
            All.FirstOrDefault(c => string.Equals(c.Id, ResolveId(id), StringComparison.OrdinalIgnoreCase));

        public static bool IsRegistered(string commandName) => Registered.Contains(commandName);

        /// <summary>미리보기·테스트용: 실제 로드 없이 명령을 구현됨으로 표시</summary>
        public static void MarkRegistered(IEnumerable<string> commandNames)
        {
            foreach (var n in commandNames) Registered.Add(n);
        }

        /// <summary>구현된 명령 목록이 바뀌면 (다른 플러그인 DQ012이 늦게 로드될 때 등)</summary>
        public static event EventHandler RegistryChanged;

        /// <summary>함께 쓰는 다른 플러그인(다온PV: TPV.*)의 어셈블리 이름 머리말</summary>
        private static readonly string[] PartnerPrefixes = { "TPV." };

        /// <summary>
        /// 이미 로드된 협력 플러그인 어셈블리를 훑고, 앞으로 로드되는 것도 감시한다.
        /// 다온PV가 다온CAD보다 먼저든 나중이든 로드되면 그 명령이 메뉴에서 "구현됨"으로 바뀐다.
        /// </summary>
        public static void WatchPartners()
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies()) ScanPartner(asm);
            AppDomain.CurrentDomain.AssemblyLoad += (s, e) =>
            {
                if (ScanPartner(e.LoadedAssembly)) RegistryChanged?.Invoke(null, EventArgs.Empty);
            };
        }

        private static bool ScanPartner(Assembly asm)
        {
            if (asm.IsDynamic) return false;
            var name = asm.GetName().Name ?? "";
            if (!PartnerPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase))) return false;
            int before = Registered.Count;
            try { ScanAssembly(asm); } catch (System.Exception) { return false; }
            return Registered.Count != before;
        }

        /// <summary>어셈블리 안의 [CommandMethod] 명령을 구현 목록에 올린다.</summary>
        public static void ScanAssembly(Assembly asm)
        {
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types.Where(t => t != null).ToArray(); }

            foreach (var t in types)
            foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
            foreach (CommandMethodAttribute a in m.GetCustomAttributes(typeof(CommandMethodAttribute), false))
            {
                if (!string.IsNullOrEmpty(a.GlobalName)) Registered.Add(a.GlobalName);
            }
        }

        private static List<CommandInfo> Load()
        {
            var list = new List<CommandInfo>();
            using (var s = typeof(CommandCatalog).Assembly.GetManifestResourceStream("DaonCad.commands.tsv"))
            using (var r = new StreamReader(s, System.Text.Encoding.UTF8))
            {
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    if (line.Length == 0 || line[0] == '#') continue;
                    var f = line.Split('\t');
                    if (f.Length >= 5) list.Add(new CommandInfo(f[0], f[1], f[2], f[3], f[4]));
                }
            }
            return list;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Section;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Misc.EpanetReviewCommands))]
namespace DaonCad.Civil.Misc
{
    /// <summary>EPANET 관로 결과에서 유속·손실수두 기준 초과 항목을 검토표로 추린다.</summary>
    public sealed class EpanetReviewCommands
    {
        public sealed class ReviewSettings
        {
            [Setting("최대 유속", "판정 기준", Tip = "이 값 초과 관로를 주의로 분류합니다.")] public double MaxVelocity { get; set; } = 3.0;
            [Setting("최대 손실수두", "판정 기준")] public double MaxHeadloss { get; set; } = 10.0;
        }
        [CommandMethod("DAONCAD", "EPANETREVIEW", CommandFlags.Modal)]
        public void Review()
        {
            const string code = "EPANETREVIEW"; var s = SettingsStore.Load<ReviewSettings>(code);
            if (SettingsDialog.Show(code, "EPANET 관로 결과 검토", "유속 또는 손실수두 기준을 초과한 관로만 검토표로 만듭니다.", s, new[] { new DialogAction("go", "검토표 생성") }) == null) return;
            var file = Pick(); if (string.IsNullOrWhiteSpace(file)) return; var lines = File.ReadAllLines(file); if (lines.Length < 2) return;
            var h = lines[0].Split(',').Select(x => x.Trim().ToUpperInvariant()).ToList(); var id = Find(h, "LINK", "ID", "PIPE"); var flow = Find(h, "FLOW", "유량"); var vel = Find(h, "VELOCITY", "유속"); var loss = Find(h, "HEADLOSS", "LOSS", "손실수두"); if (id < 0) { Acad.Write("\nLINK 또는 ID 열이 필요합니다."); return; }
            var outRows = new List<object[]>(); foreach (var line in lines.Skip(1)) { var r = line.Split(','); double v = Num(r, vel), l = Num(r, loss); var (vc, lc) = EpanetMath.ReviewPipe(v, l, s.MaxVelocity, s.MaxHeadloss); if (vc.Length > 0 || lc.Length > 0) outRows.Add(new object[] { Get(r,id), Get(r,flow), v, l, vc, lc }); }
            if (outRows.Count == 0) { Acad.Write("\n설정한 기준을 초과한 관로가 없습니다."); return; } Tables.ToExcel(new[] { "LINK_ID", "FLOW", "VELOCITY", "HEADLOSS", "VELOCITY_CHECK", "HEADLOSS_CHECK" }, outRows); Acad.Write("\nEPANET 검토 대상 " + outRows.Count + "개를 만들었습니다.");
        }
        private static int Find(List<string> h, params string[] n) => h.FindIndex(x => n.Any(y => x == y || x.Contains(y)));
        private static string Get(string[] r, int i) => i >= 0 && i < r.Length ? r[i] : "";
        private static double Num(string[] r, int i) { double.TryParse(Get(r,i), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n); return n; }
        private static string Pick() { if (Acad.IsConsole) return Acad.GetString("EPANET 관로 결과 CSV 경로: ", true)?.Trim('\"'); var d = new Microsoft.Win32.OpenFileDialog { Title = "EPANET 관로 결과 CSV", Filter = "CSV (*.csv)|*.csv" }; return d.ShowDialog() == true ? d.FileName : null; }
    }
}

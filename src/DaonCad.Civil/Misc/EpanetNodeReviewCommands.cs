using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Section;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Misc.EpanetNodeReviewCommands))]
namespace DaonCad.Civil.Misc
{
    /// <summary>EPANET 절점 결과에서 부족압·과압 절점만 검토표로 추린다.</summary>
    public sealed class EpanetNodeReviewCommands
    {
        public sealed class Settings { [Setting("최소 압력", "판정 기준")] public double MinPressure { get; set; } = 15; [Setting("최대 압력", "판정 기준")] public double MaxPressure { get; set; } = 70; }
        [CommandMethod("DAONCAD", "EPANETNODEREVIEW", CommandFlags.Modal)]
        public void Review()
        {
            const string code = "EPANETNODEREVIEW"; var s = SettingsStore.Load<Settings>(code);
            if (SettingsDialog.Show(code, "EPANET 절점 압력 검토", "최소 압력 미만 또는 최대 압력 초과 절점만 검토표로 만듭니다.", s, new[] { new DialogAction("go", "검토표 생성") }) == null) return;
            var file = Pick(); if (string.IsNullOrWhiteSpace(file)) return; var lines = File.ReadAllLines(file); if (lines.Length < 2) return; var h = lines[0].Split(',').Select(x => x.Trim().ToUpperInvariant()).ToList(); int id = Find(h, "NODE", "ID"), pressure = Find(h, "PRESSURE", "압력"), head = Find(h, "HEAD", "수두"); if (id < 0 || pressure < 0) { Acad.Write("\nNODE/ID 및 PRESSURE 열이 필요합니다."); return; }
            var rows = new List<object[]>(); foreach (var line in lines.Skip(1)) { var r = line.Split(','); var p = Num(r, pressure); var chk = EpanetMath.ReviewNode(p, s.MinPressure, s.MaxPressure); if (chk.Length > 0) rows.Add(new object[] { Get(r,id), p, Get(r,head), chk }); }
            if (rows.Count == 0) { Acad.Write("\n압력 기준을 벗어난 절점이 없습니다."); return; } Tables.ToExcel(new[] { "NODE_ID", "PRESSURE", "HEAD", "CHECK" }, rows); Acad.Write("\nEPANET 절점 검토 대상 " + rows.Count + "개를 만들었습니다.");
        }
        private static int Find(List<string> h, params string[] n) => h.FindIndex(x => n.Any(y => x == y || x.Contains(y)));
        private static string Get(string[] r, int i) => i >= 0 && i < r.Length ? r[i] : "";
        private static double Num(string[] r, int i) { double.TryParse(Get(r,i), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var n); return n; }
        private static string Pick() { if (Acad.IsConsole) return Acad.GetString("EPANET 절점 결과 CSV 경로: ", true)?.Trim('\"'); var d = new Microsoft.Win32.OpenFileDialog { Title = "EPANET 절점 결과 CSV", Filter = "CSV (*.csv)|*.csv" }; return d.ShowDialog() == true ? d.FileName : null; }
    }
}

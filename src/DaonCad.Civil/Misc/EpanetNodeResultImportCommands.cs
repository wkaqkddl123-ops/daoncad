using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Misc.EpanetNodeResultImportCommands))]
namespace DaonCad.Civil.Misc
{
    /// <summary>EPANET 절점 결과 CSV의 압력·수두를 생성 당시 절점 좌표에 표기한다.</summary>
    public sealed class EpanetNodeResultImportCommands
    {
        [CommandMethod("DAONCAD", "EPANETNODERESULTIMPORT", CommandFlags.Modal)]
        public void Import()
        {
            var map = Pick("다온CAD EPANET 절점 연결표 선택", "절점 연결표 (*.csv)|*.csv"); var result = Pick("EPANET 절점 결과 CSV 선택", "CSV (*.csv)|*.csv"); if (string.IsNullOrWhiteSpace(map) || string.IsNullOrWhiteSpace(result)) return;
            var points = File.ReadAllLines(map, Encoding.UTF8).Skip(1).Select(x => x.Split(',')).Where(x => x.Length >= 3).ToDictionary(x => x[0], x => new Point3d(double.Parse(x[1], System.Globalization.CultureInfo.InvariantCulture), double.Parse(x[2], System.Globalization.CultureInfo.InvariantCulture), 0), StringComparer.OrdinalIgnoreCase);
            var rows = File.ReadAllLines(result, Encoding.UTF8).Select(x => x.Split(',')).ToList(); if (rows.Count < 2) return; var h = rows[0].Select(x => x.Trim().ToUpperInvariant()).ToList(); int id = h.FindIndex(x => x == "NODE" || x == "ID"), pressure = h.FindIndex(x => x.Contains("PRESSURE") || x.Contains("압력")), head = h.FindIndex(x => x == "HEAD" || x.Contains("수두")); if (id < 0) { Acad.Write("\n결과 CSV에 NODE 또는 ID 열이 필요합니다."); return; }
            using (var tr = Acad.Db.TransactionManager.StartTransaction()) { Acad.EnsureLayer(tr, "DC-EPANET-절점", 1); var n = 0; foreach (var r in rows.Skip(1)) if (r.Length > id && points.TryGetValue(r[id].Trim(), out var p)) { var text = "P=" + (pressure >= 0 && r.Length > pressure ? r[pressure] : "-") + " H=" + (head >= 0 && r.Length > head ? r[head] : "-"); Acad.AddText(tr, p + new Vector3d(1.5, 1.5, 0), 1.2, text, "DC-EPANET-절점", 0); n++; } global::DaonCad.Core.AnnotationFont.Commit(tr); Acad.Write("\nEPANET 절점 결과 표기 완료: " + n + "개"); }
        }
        private static string Pick(string title, string filter) { if (Acad.IsConsole) return Acad.GetString(title + " 경로 (엔터 = 취소): ", true)?.Trim('\"'); var d = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true }; return d.ShowDialog() == true ? d.FileName : null; }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Misc.EpanetResultImportCommands))]
namespace DaonCad.Civil.Misc
{
    /// <summary>EPANET 링크 결과 CSV를 CAD 관로에 유량·유속·손실수두로 표기한다.</summary>
    public sealed class EpanetResultImportCommands
    {
        [CommandMethod("DAONCAD", "EPANETRESULTIMPORT", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "PIPENET3DRESULT", CommandFlags.Modal)]
        public void Import()
        {
            var mapPath = Pick("다온CAD EPANET 연결표 선택", "다온 연결표 (*.csv)|*.csv"); if (string.IsNullOrWhiteSpace(mapPath)) return;
            var resultPath = Pick("EPANET 링크 결과 CSV 선택", "CSV (*.csv)|*.csv"); if (string.IsNullOrWhiteSpace(resultPath)) return;
            var handles = File.ReadAllLines(mapPath, Encoding.UTF8).Skip(1).Select(Csv).Where(x => x.Count >= 2).ToDictionary(x => x[0], x => x[1], StringComparer.OrdinalIgnoreCase);
            var rows = File.ReadAllLines(resultPath, Encoding.UTF8).Select(Csv).ToList(); if (rows.Count < 2) { Acad.Write("\n결과 CSV에 데이터가 없습니다."); return; }
            var header = rows[0].Select(x => x.Trim().ToUpperInvariant()).ToList(); int id = Find(header, "LINK", "ID", "PIPE"), flow = Find(header, "FLOW", "유량"), velocity = Find(header, "VELOCITY", "유속"), loss = Find(header, "HEADLOSS", "LOSS", "손실수두");
            if (id < 0) { Acad.Write("\n결과 CSV에 LINK 또는 ID 열이 필요합니다."); return; }
            var layer = "DC-EPANET-결과"; var drawn = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, layer, 3);
                foreach (var row in rows.Skip(1))
                {
                    if (row.Count <= id || !handles.TryGetValue(row[id], out var handle)) continue;
                    try { var oid = Acad.Db.GetObjectId(false, new Handle(Convert.ToInt64(handle, 16)), 0); var curve = tr.GetObject(oid, OpenMode.ForRead) as Curve; if (curve == null) continue; var p = curve.GetPointAtDist(curve.GetDistanceAtParameter(curve.EndParam) / 2.0); var text = "Q=" + Val(row, flow) + "  V=" + Val(row, velocity) + "  HL=" + Val(row, loss); Acad.AddText(tr, p + new Vector3d(0, 1.5, 0), 1.2, text, layer, 0); drawn++; } catch (System.Exception) { }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\nEPANET 결과 표기 완료: " + drawn.ToString("N0") + "개 관로 (Q=유량, V=유속, HL=손실수두)");
        }
        private static int Find(List<string> h, params string[] names) { for (var i = 0; i < h.Count; i++) if (names.Any(n => h[i] == n || h[i].Contains(n))) return i; return -1; }
        private static string Val(List<string> r, int i) => i >= 0 && i < r.Count ? r[i] : "-";
        private static List<string> Csv(string s) { var r = new List<string>(); var b = new StringBuilder(); var q = false; foreach (var c in s) { if (c == '\"') q = !q; else if (c == ',' && !q) { r.Add(b.ToString().Trim()); b.Clear(); } else b.Append(c); } r.Add(b.ToString().Trim()); return r; }
        private static string Pick(string title, string filter) { if (Acad.IsConsole) return Acad.GetString(title + " 경로 (엔터 = 취소): ", true)?.Trim('\"'); var dlg = new Microsoft.Win32.OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true }; return dlg.ShowDialog() == true ? dlg.FileName : null; }
    }
}

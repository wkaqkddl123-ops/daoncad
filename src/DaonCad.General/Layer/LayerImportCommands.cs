using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Layer.LayerImportCommands))]
namespace DaonCad.General.Layer
{
    /// <summary>LAYEREXPORT 형식 CSV에서 레이어의 색상·상태를 생성 또는 갱신한다.</summary>
    public sealed class LayerImportCommands
    {
        [CommandMethod("DAONCAD", "LAYERIMPORT", CommandFlags.Modal)]
        public void Import()
        {
            var file = PickOpen(); if (string.IsNullOrWhiteSpace(file) || !File.Exists(file)) return;
            var rows = new List<List<string>>(); foreach (var line in File.ReadAllLines(file, Encoding.UTF8)) { var fields = Csv(line); if (fields.Count >= 8 && !string.Equals(fields[0], "LAYER", StringComparison.OrdinalIgnoreCase)) rows.Add(fields); }
            if (rows.Count == 0) { Acad.Write("\n반영할 레이어 행이 없습니다."); return; }
            var created = 0; var updated = 0; var protectedCount = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var table = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForWrite); var current = Acad.Db.Clayer;
                foreach (var r in rows)
                {
                    if (!short.TryParse(r[1], out var aci)) aci = 7; LayerTableRecord layer;
                    if (!table.Has(r[0])) { layer = new LayerTableRecord { Name = r[0] }; table.Add(layer); global::DaonCad.Core.AnnotationFont.Register(tr, layer, true); created++; }
                    else { layer = (LayerTableRecord)tr.GetObject(table[r[0]], OpenMode.ForWrite); updated++; }
                    layer.Color = Color.FromColorIndex(ColorMethod.ByAci, aci);
                    var isCurrent = layer.ObjectId == current; if (isCurrent && (r[4] != "Y" || r[5] == "Y")) { protectedCount++; continue; }
                    layer.IsOff = r[4] != "Y"; layer.IsFrozen = r[5] == "Y"; layer.IsLocked = r[6] == "Y"; layer.IsPlottable = r[7] == "Y";
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\n레이어 CSV 반영: 새 레이어 " + created + "개, 갱신 " + updated + "개" + (protectedCount > 0 ? ", 현재 레이어 보호 " + protectedCount + "개" : ""));
        }
        private static List<string> Csv(string text) { var r = new List<string>(); var b = new StringBuilder(); var q = false; for (var i = 0; i < text.Length; i++) { if (text[i] == '\"') { if (q && i + 1 < text.Length && text[i + 1] == '\"') { b.Append('\"'); i++; } else q = !q; } else if (text[i] == ',' && !q) { r.Add(b.ToString()); b.Clear(); } else b.Append(text[i]); } r.Add(b.ToString()); return r; }
        private static string PickOpen() { if (Acad.IsConsole) return Acad.GetString("레이어 CSV 경로 (엔터 = 취소): ", true)?.Trim('\"'); var dlg = new Microsoft.Win32.OpenFileDialog { Title = "다온CAD - 레이어 CSV 불러오기", Filter = "CSV (*.csv)|*.csv", CheckFileExists = true }; return dlg.ShowDialog() == true ? dlg.FileName : null; }
    }
}

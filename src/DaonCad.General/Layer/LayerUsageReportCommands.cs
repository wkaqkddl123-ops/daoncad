using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Layer.LayerUsageReportCommands))]
namespace DaonCad.General.Layer
{
    /// <summary>현재 공간의 레이어별 객체 사용량을 도면 정리용 CSV로 산출한다.</summary>
    public sealed class LayerUsageReportCommands
    {
        [CommandMethod("DAONCAD", "LAYERUSAGEREPORT", CommandFlags.Modal)]
        public void Export()
        {
            var file = PickSave(); if (string.IsNullOrWhiteSpace(file)) return; if (!file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) file += ".csv";
            var usage = new Dictionary<string, Dictionary<string, int>>(StringComparer.OrdinalIgnoreCase);
            using (var tr = Acad.Db.TransactionManager.StartTransaction()) using (var writer = new StreamWriter(file, false, new UTF8Encoding(true)))
            {
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                foreach (ObjectId id in space) { var e = tr.GetObject(id, OpenMode.ForRead) as Entity; if (e == null) continue; if (!usage.TryGetValue(e.Layer, out var kinds)) usage[e.Layer] = kinds = new Dictionary<string, int>(); var name = e.GetType().Name; kinds[name] = kinds.TryGetValue(name, out var n) ? n + 1 : 1; }
                var table = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead); writer.WriteLine("LAYER,ENTITY_COUNT,TYPE_COUNT,TYPES");
                foreach (ObjectId id in table) { var layer = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead); usage.TryGetValue(layer.Name, out var kinds); kinds = kinds ?? new Dictionary<string, int>(); writer.WriteLine(Q(layer.Name) + "," + kinds.Values.Sum() + "," + kinds.Count + "," + Q(string.Join("; ", kinds.OrderBy(x => x.Key).Select(x => x.Key + "=" + x.Value)))); }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\n레이어 사용량 CSV 저장: 사용 레이어 " + usage.Count.ToString("N0") + "개 — " + file);
        }
        private static string Q(string v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
        private static string PickSave() { if (Acad.IsConsole) return Acad.GetString("레이어 사용량 CSV 저장 경로 (엔터 = 취소): ", true)?.Trim('\"'); var dlg = new Microsoft.Win32.SaveFileDialog { Title = "다온CAD - 레이어 사용량 보고서", Filter = "CSV (*.csv)|*.csv", FileName = "layer_usage.csv", OverwritePrompt = true }; return dlg.ShowDialog() == true ? dlg.FileName : null; }
    }
}

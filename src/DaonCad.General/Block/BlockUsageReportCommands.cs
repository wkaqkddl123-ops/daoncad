using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Block.BlockUsageReportCommands))]
namespace DaonCad.General.Block
{
    /// <summary>현재 공간의 블록별 삽입·속성 사용량을 CSV로 정리한다.</summary>
    public sealed class BlockUsageReportCommands
    {
        [CommandMethod("DAONCAD", "BLOCKUSAGEREPORT", CommandFlags.Modal)]
        public void Export()
        {
            var file = PickSave(); if (string.IsNullOrWhiteSpace(file)) return; if (!file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) file += ".csv";
            var blocks = new Dictionary<string, (int count, int attributes, HashSet<string> layers)>(StringComparer.OrdinalIgnoreCase);
            using (var tr = Acad.Db.TransactionManager.StartTransaction()) using (var writer = new StreamWriter(file, false, new UTF8Encoding(true)))
            {
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                foreach (ObjectId id in space) { var block = tr.GetObject(id, OpenMode.ForRead) as BlockReference; if (block == null) continue; var name = block.Name; if (!blocks.TryGetValue(name, out var stat)) stat = (0, 0, new HashSet<string>(StringComparer.OrdinalIgnoreCase)); stat.count++; stat.attributes += block.AttributeCollection.Count; stat.layers.Add(block.Layer); blocks[name] = stat; }
                writer.WriteLine("BLOCK_NAME,INSERT_COUNT,ATTRIBUTE_COUNT,LAYERS"); foreach (var pair in blocks.OrderBy(x => x.Key)) writer.WriteLine(Q(pair.Key) + "," + pair.Value.count + "," + pair.Value.attributes + "," + Q(string.Join(";", pair.Value.layers.OrderBy(x => x)))); global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\n블록 사용량 CSV 저장: 블록 종류 " + blocks.Count.ToString("N0") + "개 — " + file);
        }
        private static string Q(string v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
        private static string PickSave() { if (Acad.IsConsole) return Acad.GetString("블록 사용량 CSV 저장 경로 (엔터 = 취소): ", true)?.Trim('\"'); var dlg = new Microsoft.Win32.SaveFileDialog { Title = "다온CAD - 블록 사용량 보고서", Filter = "CSV (*.csv)|*.csv", FileName = "block_usage.csv", OverwritePrompt = true }; return dlg.ShowDialog() == true ? dlg.FileName : null; }
    }
}

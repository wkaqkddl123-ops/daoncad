using System;
using System.IO;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Layer.LayerExportCommands))]
namespace DaonCad.General.Layer
{
    /// <summary>도면 레이어 구성과 상태를 표준화·검수용 CSV로 저장한다.</summary>
    public sealed class LayerExportCommands
    {
        [CommandMethod("DAONCAD", "LAYEREXPORT", CommandFlags.Modal)]
        public void Export()
        {
            var file = PickSave(); if (string.IsNullOrWhiteSpace(file)) return; if (!file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) file += ".csv";
            var count = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction()) using (var writer = new StreamWriter(file, false, new UTF8Encoding(true)))
            {
                writer.WriteLine("LAYER,COLOR,LINETYPE,LINEWEIGHT,ON,FROZEN,LOCKED,PLOTTABLE");
                var table = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                foreach (ObjectId id in table)
                {
                    var layer = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead); var lt = tr.GetObject(layer.LinetypeObjectId, OpenMode.ForRead) as LinetypeTableRecord;
                    writer.WriteLine(Q(layer.Name) + "," + layer.Color.ColorIndex + "," + Q(lt?.Name) + "," + Q(layer.LineWeight.ToString()) + "," + B(!layer.IsOff) + "," + B(layer.IsFrozen) + "," + B(layer.IsLocked) + "," + B(layer.IsPlottable)); count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\n레이어 CSV 저장: " + count.ToString("N0") + "개 — " + file);
        }
        private static string B(bool b) => b ? "Y" : "N";
        private static string Q(string v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
        private static string PickSave() { if (Acad.IsConsole) return Acad.GetString("레이어 CSV 저장 경로 (엔터 = 취소): ", true)?.Trim('\"'); var dlg = new Microsoft.Win32.SaveFileDialog { Title = "다온CAD - 레이어 목록 내보내기", Filter = "CSV (*.csv)|*.csv", FileName = "layers.csv", OverwritePrompt = true }; return dlg.ShowDialog() == true ? dlg.FileName : null; }
    }
}

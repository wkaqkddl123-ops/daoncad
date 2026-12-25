using System;
using System.IO;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tools.TlBlockAttributeExportCommands))]
namespace DaonCad.General.Tools
{
    /// <summary>블록 참조의 속성값을 자산·수량 검수용 CSV로 저장한다.</summary>
    public sealed class TlBlockAttributeExportCommands
    {
        [CommandMethod("DAONCAD", "BLOCKATTREXPORT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Export()
        {
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n속성값을 내보낼 블록 선택: " }, new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") })); if (sel.Status != PromptStatus.OK) return;
            var file = PickSave(); if (string.IsNullOrWhiteSpace(file)) return; if (!file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) file += ".csv";
            var count = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction()) using (var writer = new StreamWriter(file, false, new UTF8Encoding(true)))
            {
                writer.WriteLine("HANDLE,BLOCK_NAME,LAYER,X,Y,Z,TAG,VALUE");
                foreach (var id in sel.Value.GetObjectIds())
                {
                    var block = tr.GetObject(id, OpenMode.ForRead) as BlockReference; if (block == null) continue;
                    var name = block.Name; foreach (ObjectId attId in block.AttributeCollection)
                    {
                        var att = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference; if (att == null) continue;
                        writer.WriteLine(Q(block.Handle.ToString()) + "," + Q(name) + "," + Q(block.Layer) + "," + block.Position.X.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "," + block.Position.Y.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "," + block.Position.Z.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "," + Q(att.Tag) + "," + Q(att.TextString)); count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\n블록 속성 CSV 저장: " + count.ToString("N0") + "개 — " + file);
        }
        private static string Q(string v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
        private static string PickSave() { if (Acad.IsConsole) return Acad.GetString("블록 속성 CSV 저장 경로 (엔터 = 취소): ", true)?.Trim('\"'); var dlg = new Microsoft.Win32.SaveFileDialog { Title = "다온CAD - 블록 속성 내보내기", Filter = "CSV (*.csv)|*.csv", FileName = "block_attributes.csv", OverwritePrompt = true }; return dlg.ShowDialog() == true ? dlg.FileName : null; }
    }
}

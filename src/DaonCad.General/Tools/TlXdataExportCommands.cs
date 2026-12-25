using System;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tools.TlXdataExportCommands))]
namespace DaonCad.General.Tools
{
    /// <summary>선택 객체의 응용프로그램 확장속성(XDATA)을 검수용 CSV로 내보낸다.</summary>
    public sealed class TlXdataExportCommands
    {
        [CommandMethod("DAONCAD", "XDATAEXPORT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Export()
        {
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nXDATA를 내보낼 객체 선택: " }); if (sel.Status != PromptStatus.OK) return;
            var file = PickSave(); if (string.IsNullOrWhiteSpace(file)) return; if (!file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) file += ".csv";
            var records = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction()) using (var writer = new StreamWriter(file, false, new UTF8Encoding(true)))
            {
                writer.WriteLine("HANDLE,TYPE,LAYER,APP,DXF_CODE,VALUE");
                foreach (var id in sel.Value.GetObjectIds())
                {
                    var e = tr.GetObject(id, OpenMode.ForRead) as Entity; if (e == null) continue;
                    using (var rb = e.XData)
                    {
                        if (rb == null) continue; string app = "";
                        foreach (var value in rb.AsArray())
                        {
                            if (value.TypeCode == (int)DxfCode.ExtendedDataRegAppName) app = Convert.ToString(value.Value) ?? "";
                            writer.WriteLine(Q(e.Handle.ToString()) + "," + Q(e.GetType().Name) + "," + Q(e.Layer) + "," + Q(app) + "," + value.TypeCode + "," + Q(Convert.ToString(value.Value))); records++;
                        }
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\nXDATA CSV 저장: " + records.ToString("N0") + "개 항목 — " + file);
        }
        private static string Q(string v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
        private static string PickSave() { if (Acad.IsConsole) return Acad.GetString("XDATA CSV 저장 경로 (엔터 = 취소): ", true)?.Trim('\"'); var dlg = new Microsoft.Win32.SaveFileDialog { Title = "다온CAD - XDATA 내보내기", Filter = "CSV (*.csv)|*.csv", FileName = "xdata.csv", OverwritePrompt = true }; return dlg.ShowDialog() == true ? dlg.FileName : null; }
    }
}

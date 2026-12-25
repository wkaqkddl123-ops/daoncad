using System;
using System.Globalization;
using System.IO;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tools.TlImageStatusCommands))]
namespace DaonCad.General.Tools
{
    /// <summary>현재 공간 래스터 이미지의 원본 경로와 누락 여부를 CSV로 점검한다.</summary>
    public sealed class TlImageStatusCommands
    {
        [CommandMethod("DAONCAD", "IMGSTATUS", CommandFlags.Modal)]
        public void ExportStatus()
        {
            var file = PickSave(); if (string.IsNullOrWhiteSpace(file)) return; if (!file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) file += ".csv";
            var total = 0; var missing = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction()) using (var writer = new StreamWriter(file, false, new UTF8Encoding(true)))
            {
                writer.WriteLine("HANDLE,LAYER,STATUS,SOURCE_FILE");
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                foreach (ObjectId id in space)
                {
                    var image = tr.GetObject(id, OpenMode.ForRead) as RasterImage; if (image == null) continue;
                    var def = tr.GetObject(image.ImageDefId, OpenMode.ForRead) as RasterImageDef; var source = def?.SourceFileName ?? ""; var exists = File.Exists(source); total++; if (!exists) missing++;
                    writer.WriteLine(Q(image.Handle.ToString()) + "," + Q(image.Layer) + "," + Q(exists ? "정상" : "누락") + "," + Q(source));
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\n이미지 상태 CSV 저장: " + total.ToString("N0", CultureInfo.InvariantCulture) + "개, 누락 " + missing.ToString("N0", CultureInfo.InvariantCulture) + "개 — " + file);
        }
        private static string Q(string v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
        private static string PickSave() { if (Acad.IsConsole) return Acad.GetString("이미지 상태 CSV 저장 경로 (엔터 = 취소): ", true)?.Trim('\"'); var dlg = new Microsoft.Win32.SaveFileDialog { Title = "다온CAD - 이미지 상태 점검", Filter = "CSV (*.csv)|*.csv", FileName = "image_status.csv", OverwritePrompt = true }; return dlg.ShowDialog() == true ? dlg.FileName : null; }
    }
}

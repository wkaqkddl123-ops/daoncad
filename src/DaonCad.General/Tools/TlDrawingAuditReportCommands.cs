using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tools.TlDrawingAuditReportCommands))]
namespace DaonCad.General.Tools
{
    /// <summary>도면 인계 전 객체 구성과 누락 이미지 위험요소를 CSV 요약으로 남긴다.</summary>
    public sealed class TlDrawingAuditReportCommands
    {
        [CommandMethod("DAONCAD", "DWGAUDITREPORT", CommandFlags.Modal)]
        public void Export()
        {
            var file = PickSave(); if (string.IsNullOrWhiteSpace(file)) return; if (!file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) file += ".csv";
            var types = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase); var images = 0; var missing = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction()) using (var writer = new StreamWriter(file, false, new UTF8Encoding(true)))
            {
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                foreach (ObjectId id in space)
                {
                    var e = tr.GetObject(id, OpenMode.ForRead) as Entity; if (e == null) continue; var type = e.GetType().Name; types[type] = types.TryGetValue(type, out var n) ? n + 1 : 1;
                    if (e is RasterImage image) { images++; var def = tr.GetObject(image.ImageDefId, OpenMode.ForRead) as RasterImageDef; if (def == null || !File.Exists(def.SourceFileName)) missing++; }
                }
                var layers = ((LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead)).Cast<ObjectId>().Count();
                writer.WriteLine("CATEGORY,ITEM,COUNT"); writer.WriteLine("SUMMARY,LAYERS," + layers); writer.WriteLine("SUMMARY,ENTITIES," + types.Values.Sum()); writer.WriteLine("SUMMARY,RASTER_IMAGES," + images); writer.WriteLine("SUMMARY,MISSING_IMAGES," + missing);
                foreach (var pair in types.OrderBy(x => x.Key)) writer.WriteLine("ENTITY," + Q(pair.Key) + "," + pair.Value);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\n도면 검수 CSV 저장: 객체 " + types.Values.Sum().ToString("N0") + "개, 누락 이미지 " + missing.ToString("N0") + "개 — " + file);
        }
        private static string Q(string v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
        private static string PickSave() { if (Acad.IsConsole) return Acad.GetString("도면 검수 CSV 저장 경로 (엔터 = 취소): ", true)?.Trim('\"'); var dlg = new Microsoft.Win32.SaveFileDialog { Title = "다온CAD - 도면 검수 보고서", Filter = "CSV (*.csv)|*.csv", FileName = "drawing_audit.csv", OverwritePrompt = true }; return dlg.ShowDialog() == true ? dlg.FileName : null; }
    }
}

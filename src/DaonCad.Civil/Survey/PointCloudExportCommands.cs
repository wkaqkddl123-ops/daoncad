using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Terrain;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.PointCloudExportCommands))]

namespace DaonCad.Civil.Survey
{
    /// <summary>도면 지형 점을 XYZ CSV로 저장해 LAS/CSV 점군 작업과 왕복한다.</summary>
    public sealed class PointCloudExportCommands
    {
        [CommandMethod("DAONCAD", "PCEXPORT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ExportXyz()
        {
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n내보낼 점·선·폴리선·블록 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "POINT,LINE,LWPOLYLINE,POLYLINE,INSERT") }));
            if (sel.Status != PromptStatus.OK) return;
            var file = PickSave(); if (string.IsNullOrWhiteSpace(file)) return;
            if (!file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) file += ".csv";
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            using (var writer = new StreamWriter(file, false, new UTF8Encoding(true)))
            {
                writer.WriteLine("X,Y,Z,LAYER,HANDLE"); var count = 0;
                foreach (var id in sel.Value.GetObjectIds())
                {
                    var entity = tr.GetObject(id, OpenMode.ForRead) as Entity; if (entity == null) continue;
                    foreach (var point in TerrainSource.Vertices(entity, tr, out _, out _))
                    {
                        writer.WriteLine(string.Join(",", point.X.ToString("R", CultureInfo.InvariantCulture), point.Y.ToString("R", CultureInfo.InvariantCulture), point.Z.ToString("R", CultureInfo.InvariantCulture), Csv(entity.Layer), entity.Handle.ToString())); count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr); Acad.Write($"\nXYZ 점군 {count:N0}개 저장: {file}");
            }
        }
        private static string Csv(string value) => "\"" + (value ?? "").Replace("\"", "\"\"") + "\"";
        private static string PickSave()
        {
            if (Acad.IsConsole) return Acad.GetString("XYZ CSV 저장 경로 (엔터 = 취소): ", true)?.Trim('"');
            var dlg = new Microsoft.Win32.SaveFileDialog { Title = "다온CAD - XYZ 점군 내보내기", Filter = "XYZ CSV (*.csv)|*.csv", FileName = "pointcloud.csv", OverwritePrompt = true };
            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }
    }
}

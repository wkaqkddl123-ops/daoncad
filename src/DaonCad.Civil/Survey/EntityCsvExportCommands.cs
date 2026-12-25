using System;
using System.Collections.Generic;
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

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.EntityCsvExportCommands))]

namespace DaonCad.Civil.Survey
{
    /// <summary>선택 도면객체의 기하·식별정보를 GIS/엑셀 검수용 CSV로 저장한다.</summary>
    public sealed class EntityCsvExportCommands
    {
        [CommandMethod("DAONCAD", "ENTITYCSVEXPORT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Export()
        {
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nCSV로 내보낼 도면 객체 선택: " });
            if (sel.Status != PromptStatus.OK) return;
            var file = Section.Tables.PickSaveFile("객체 CSV 내보내기", "CSV (*.csv)|*.csv", "entities.csv");
            if (string.IsNullOrWhiteSpace(file)) return;
            if (!file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) file += ".csv";
            int count = 0, skipped = 0;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            using (var writer = new StreamWriter(file, false, new UTF8Encoding(true)))
            {
                // 앞 10열은 기존과 같다 (뒤에 열 추가)
                writer.WriteLine("TYPE,HANDLE,LAYER,VERTEX_COUNT,MIN_X,MIN_Y,MIN_Z,MAX_X,MAX_Y,MAX_Z,LENGTH,AREA,CLOSED,COLOR,CONTENT");
                foreach (var id in sel.Value.GetObjectIds())
                {
                    var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (e == null) continue;
                    var pts = TerrainSource.Vertices(e, tr, out _, out _);
                    if (pts.Count == 0)
                    {
                        // 문자·원·해치 등은 정점 대신 범위로
                        try { var ex = e.GeometricExtents; pts = new List<Point3d> { ex.MinPoint, ex.MaxPoint }; }
                        catch (System.Exception) { skipped++; continue; }
                    }
                    double len = 0, area = 0; bool closed = false;
                    if (e is Curve c)
                    {
                        try { len = c.GetDistanceAtParameter(c.EndParam); } catch (System.Exception) { }
                        try { closed = c.Closed; if (closed) area = Math.Abs(c.Area); } catch (System.Exception) { }
                    }
                    else if (e is Hatch h) { try { area = h.Area; } catch (System.Exception) { } }
                    else if (e is Region rg) { try { area = rg.Area; } catch (System.Exception) { } }
                    string content = e is DBText t ? t.TextString : e is MText m ? m.Text
                        : e is BlockReference br ? BlockName(tr, br) : "";
                    writer.WriteLine(string.Join(",", Q(e.GetType().Name), Q(e.Handle.ToString()), Q(e.Layer), pts.Count,
                        N(pts.Min(p => p.X)), N(pts.Min(p => p.Y)), N(pts.Min(p => p.Z)), N(pts.Max(p => p.X)), N(pts.Max(p => p.Y)), N(pts.Max(p => p.Z)),
                        N(len), N(area), closed ? "1" : "0", e.ColorIndex, Q(content)));
                    count++;
                }
            }
            Acad.Write("\n객체 CSV " + count.ToString("N0") + "개 저장: " + file + (skipped > 0 ? $" (범위를 구할 수 없는 객체 {skipped}개 제외)" : ""));
        }

        private static string BlockName(Transaction tr, BlockReference br)
        {
            var id = br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord;
            return ((BlockTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name;
        }

        private static string N(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);
        private static string Q(string v) => "\"" + (v ?? "").Replace("\"", "\"\"").Replace("\r", " ").Replace("\n", " ") + "\"";
    }
}

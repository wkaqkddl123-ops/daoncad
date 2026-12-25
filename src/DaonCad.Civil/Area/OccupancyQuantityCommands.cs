using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Section;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Area.OccupancyQuantityCommands))]
namespace DaonCad.Civil.Area
{
    public sealed class OccupancyQuantityCommands
    {
        [CommandMethod("DAONCAD", "OCCUPANCYQTY", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Export()
        {
            var s = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n영구점용 수량을 낼 선·폴리선 선택: " }, new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE") }));
            if (s.Status != PromptStatus.OK) return;
            var width = Acad.Ed.GetDouble(new PromptDoubleOptions("\n기본 점용폭(m) <1.0>: ") { DefaultValue = 1.0, UseDefaultValue = true, AllowNegative = false, AllowZero = false });
            if (width.Status != PromptStatus.OK) return;
            var rows = new List<object[]>(); var totalLength = 0.0; var totalArea = 0.0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var no = 1;
                foreach (var id in s.Value.GetObjectIds())
                {
                    var curve = tr.GetObject(id, OpenMode.ForRead) as Curve; if (curve == null) continue;
                    var length = curve.GetDistanceAtParameter(curve.EndParam) - curve.GetDistanceAtParameter(curve.StartParam);
                    var pl = curve as Polyline; var area = pl != null && pl.Closed ? Math.Abs(pl.Area) : length * width.Value;
                    rows.Add(new object[] { no++, curve.Handle.ToString(), curve.Layer, length, width.Value, area, pl != null && pl.Closed ? "폐합면적" : "연장×폭" });
                    totalLength += length; totalArea += area;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            if (rows.Count == 0) return;
            rows.Add(new object[] { "합계", "", "", totalLength, "", totalArea, "" });
            Tables.ToExcel(new[] { "NO", "HANDLE", "LAYER", "LENGTH_M", "WIDTH_M", "OCCUPANCY_M2", "CALCULATION" }, rows);
            Acad.Write("\n영구점용구간 수량표 완료: " + (rows.Count - 1) + "개, " + totalArea.ToString("0.00") + "㎡");
        }
    }
}

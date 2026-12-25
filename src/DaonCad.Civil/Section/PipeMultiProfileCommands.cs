using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Section;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Section.PipeMultiProfileCommands))]

namespace DaonCad.Civil.Section
{
    public static class PipeMultiProfileMath
    {
        // 관로 구배는 입체 길이가 아닌 평면 누가거리를 분모로 쓴다.
        public static (double length3d, double planLength, double slopePct) Summarize(
            IList<(double x, double y, double z)> points)
        {
            if (points == null || points.Count < 2) throw new ArgumentException("관로 정점이 두 개 이상 필요합니다.");
            double spatial = 0, plan = 0;
            for (int i = 1; i < points.Count; i++)
            {
                double dx = points[i].x - points[i - 1].x;
                double dy = points[i].y - points[i - 1].y;
                double dz = points[i].z - points[i - 1].z;
                plan += Math.Sqrt(dx * dx + dy * dy);
                spatial += Math.Sqrt(dx * dx + dy * dy + dz * dz);
            }
            if (double.IsNaN(plan) || double.IsInfinity(plan) || plan <= 1e-9)
                throw new ArgumentException("관로의 평면 연장이 0이거나 좌표가 잘못되었습니다.");
            return (spatial, plan, (points[points.Count - 1].z - points[0].z) / plan * 100);
        }
    }

    /// <summary>여러 관로 중심선의 종단 기본값을 한 표로 산출한다.</summary>
    public sealed class PipeMultiProfileCommands
    {
        [CommandMethod("DAONCAD", "PIPEMULTIPROFILE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        [CommandMethod("DAONCAD", "PIPENETEXCELCHECK", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ExportMultiProfile()
        {
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n종단 요약할 관로 선·폴리선 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE") }));
            if (sel.Status != PromptStatus.OK) return;
            var rows = new List<object[]>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var no = 1;
                foreach (var id in sel.Value.GetObjectIds())
                {
                    var curve = tr.GetObject(id, OpenMode.ForRead) as Curve; if (curve == null) continue;
                    var a = curve.StartPoint; var b = curve.EndPoint;
                    double length = curve.GetDistanceAtParameter(curve.EndParam) - curve.GetDistanceAtParameter(curve.StartParam);
                    double planLength;
                    double slope;
                    if (curve is Polyline3d poly3d)
                    {
                        var points = new List<(double x, double y, double z)>();
                        foreach (ObjectId vertexId in poly3d)
                        {
                            var point = ((PolylineVertex3d)tr.GetObject(vertexId, OpenMode.ForRead)).Position;
                            points.Add((point.X, point.Y, point.Z));
                        }
                        try
                        {
                            var summary = PipeMultiProfileMath.Summarize(points);
                            planLength = summary.planLength;
                            length = summary.length3d;
                            slope = summary.slopePct;
                        }
                        catch (ArgumentException) { continue; }
                    }
                    else
                    {
                        // 2D 폴리선의 호 길이를 보존하고, 높이 차가 있는 선은 평면 투영 연장을 쓴다.
                        planLength = curve is Line
                            ? Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2)) : length;
                        if (planLength <= 1e-9 || double.IsNaN(planLength) || double.IsInfinity(planLength)) continue;
                        slope = (b.Z - a.Z) / planLength * 100.0;
                    }
                    rows.Add(new object[] { no++, curve.Handle.ToString(), curve.Layer, length, planLength,
                        a.X, a.Y, a.Z, b.X, b.Y, b.Z, slope });
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            if (rows.Count == 0) { Acad.Write("\n관로 선형 객체가 없습니다."); return; }
            var header = new[] { "NO", "HANDLE", "LAYER", "LENGTH_M", "PLAN_LENGTH_M",
                "START_X", "START_Y", "START_EL", "END_X", "END_Y", "END_EL", "SLOPE_PCT" };
            if (Tables.ToExcel(header, rows)) Acad.Write("\n관로 다중 종단 요약표 " + rows.Count.ToString("N0", CultureInfo.InvariantCulture) + "개를 만들었습니다.");
        }
    }
}

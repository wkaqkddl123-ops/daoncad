using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Draw.PipeNetwork3DCommands))]

namespace DaonCad.Civil.Draw
{
    /// <summary>평면 관로를 절점 표고와 구배로 3D 관망 객체로 전환한다.</summary>
    public sealed class PipeNetwork3DCommands
    {
        [CommandMethod("DAONCAD", "PIPENET3D", CommandFlags.Modal | CommandFlags.UsePickSet)]
        [CommandMethod("DAONCAD", "PIPENET3DPROFILE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Create3dNetwork()
        {
            var selection = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n3D 관망으로 만들 평면 관로 선·폴리선 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE") }));
            if (selection.Status != PromptStatus.OK) return;

            var first = Acad.Ed.GetDouble(new PromptDoubleOptions("\n첫 관로 시작 관저고 EL <0.00>: ") { DefaultValue = 0, UseDefaultValue = true });
            if (first.Status != PromptStatus.OK) return;
            var slope = Acad.Ed.GetDouble(new PromptDoubleOptions("\n진행 방향 구배(%) <0.50>: ") { DefaultValue = 0.5, UseDefaultValue = true, AllowNegative = true });
            if (slope.Status != PromptStatus.OK) return;
            var dia = Acad.Ed.GetDouble(new PromptDoubleOptions("\n관경(mm) <600>: ") { DefaultValue = 600, UseDefaultValue = true, AllowNegative = false, AllowZero = false });
            if (dia.Status != PromptStatus.OK) return;

            var elevation = first.Value;
            var made = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, "DC-관망-3D", 4);
                Acad.EnsureLayer(tr, "DC-관망-3D-라벨", 7);
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                foreach (var id in selection.Value.GetObjectIds())
                {
                    var curve = tr.GetObject(id, OpenMode.ForRead) as Curve;
                    if (curve == null) continue;
                    var length = curve.GetDistanceAtParameter(curve.EndParam) - curve.GetDistanceAtParameter(curve.StartParam);
                    if (length <= 1e-6) continue;
                    var start = curve.StartPoint;
                    var end = curve.EndPoint;
                    var endElevation = elevation - length * slope.Value / 100.0;
                    var line = new Line(new Point3d(start.X, start.Y, elevation), new Point3d(end.X, end.Y, endElevation))
                    {
                        Layer = "DC-관망-3D"
                    };
                    space.AppendEntity(line); global::DaonCad.Core.AnnotationFont.Register(tr, line, true);
                    var labelPoint = line.GetPointAtParameter(0.5);
                    Acad.AddText(tr, labelPoint + new Vector3d(0, 0, Math.Max(0.2, dia.Value / 2000.0)), Math.Max(0.8, dia.Value / 1000.0),
                        "D" + dia.Value.ToString("0") + " L=" + length.ToString("0.00") + " S=" + slope.Value.ToString("0.###") + "%", "DC-관망-3D-라벨", 0);
                    elevation = endElevation;
                    made++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\n3D 관망 생성 완료: " + made + "개 구간. 시작 관저고·구배·관경은 다음 Excel/종단 연계의 기본값으로 사용됩니다.");
        }

        [CommandMethod("DAONCAD", "PIPENETLABEL", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void LabelPipes()
        {
            var selection = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n라벨을 붙일 관로 선·폴리선 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE") }));
            if (selection.Status != PromptStatus.OK) return;
            var h = Acad.Ed.GetDouble(new PromptDoubleOptions("\n문자 높이 <1.5>: ") { DefaultValue = 1.5, UseDefaultValue = true, AllowNegative = false, AllowZero = false });
            if (h.Status != PromptStatus.OK) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, "DC-관망-라벨", 7);
                var no = 1;
                foreach (var id in selection.Value.GetObjectIds())
                {
                    var curve = tr.GetObject(id, OpenMode.ForRead) as Curve; if (curve == null) continue;
                    var length = curve.GetDistanceAtParameter(curve.EndParam) - curve.GetDistanceAtParameter(curve.StartParam);
                    if (length <= 1e-6) continue;
                    var slope = (curve.EndPoint.Z - curve.StartPoint.Z) / length * 100.0;
                    var p = curve.GetPointAtParameter((curve.StartParam + curve.EndParam) / 2.0);
                    Acad.AddText(tr, p, h.Value, "P-" + no++ + "  L=" + length.ToString("0.00") + "m  S=" + slope.ToString("0.###") + "%", "DC-관망-라벨", 0);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\n관로 라벨 배치 완료.");
        }
    }
}

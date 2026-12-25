using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tools.TlPolylineSmoothCommands))]
namespace DaonCad.General.Tools
{
    /// <summary>Chaikin 절단법으로 폴리선을 복사해 부드러운 선형을 만든다.</summary>
    public sealed class TlPolylineSmoothCommands
    {
        [CommandMethod("DAONCAD", "PLSMOOTH", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Smooth()
        {
            var opt = new PromptEntityOptions("\n부드럽게 할 2D 폴리선 선택: "); opt.SetRejectMessage("\n2D 폴리선만 선택하세요."); opt.AddAllowedClass(typeof(Polyline), true);
            var res = Acad.Ed.GetEntity(opt); if (res.Status != PromptStatus.OK) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var source = tr.GetObject(res.ObjectId, OpenMode.ForRead) as Polyline; if (source == null || source.NumberOfVertices < 2) return;
                var pts = new List<Point2d>(); for (var i = 0; i < source.NumberOfVertices; i++) pts.Add(source.GetPoint2dAt(i));
                var closed = source.Closed; if (closed) pts.Add(pts[0]);
                var output = new List<Point2d> { pts[0] };
                for (var i = 0; i < pts.Count - 1; i++) { var a = pts[i]; var b = pts[i + 1]; output.Add(new Point2d(a.X * .75 + b.X * .25, a.Y * .75 + b.Y * .25)); output.Add(new Point2d(a.X * .25 + b.X * .75, a.Y * .25 + b.Y * .75)); }
                if (!closed) output.Add(pts[pts.Count - 1]);
                var pl = new Polyline(); for (var i = 0; i < output.Count - (closed ? 1 : 0); i++) pl.AddVertexAt(i, output[i], 0, 0, 0);
                pl.Closed = closed; pl.Layer = source.Layer; pl.Color = source.Color; pl.Linetype = source.Linetype; pl.LineWeight = source.LineWeight;
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite); space.AppendEntity(pl); global::DaonCad.Core.AnnotationFont.Register(tr, pl, true); global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n부드러운 폴리선을 생성했습니다. 원본은 유지됩니다.");
            }
        }
    }
}

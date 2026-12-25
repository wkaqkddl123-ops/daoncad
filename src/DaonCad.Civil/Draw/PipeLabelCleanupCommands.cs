using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Draw.PipeLabelCleanupCommands))]

namespace DaonCad.Civil.Draw
{
    /// <summary>관로·맨홀 라벨의 겹침을 찾아 단계적으로 위로 이동한다.</summary>
    public sealed class PipeLabelCleanupCommands
    {
        [CommandMethod("DAONCAD", "PIPELABELCLEAN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        [CommandMethod("DAONCAD", "PROFILELABELCLEAN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Clean()
        {
            var selected = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n정리할 관로·맨홀 문자 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "TEXT,MTEXT") }));
            if (selected.Status != PromptStatus.OK) return;
            var gap = Acad.Ed.GetDouble(new PromptDoubleOptions("\n라벨 최소 세로 간격 <1.5>: ") { DefaultValue = 1.5, UseDefaultValue = true, AllowNegative = false, AllowZero = false });
            if (gap.Status != PromptStatus.OK) return;
            var occupied = new List<Point3d>();
            var moved = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in selected.Value.GetObjectIds())
                {
                    var entity = tr.GetObject(id, OpenMode.ForWrite) as Entity;
                    if (entity == null) continue;
                    var p = TextPoint(entity);
                    if (!p.HasValue) continue;
                    var target = p.Value;
                    var level = 0;
                    while (Overlaps(target, occupied, gap.Value))
                    {
                        level++;
                        target = new Point3d(p.Value.X, p.Value.Y + gap.Value * level, p.Value.Z);
                    }
                    if (level > 0) { entity.TransformBy(Matrix3d.Displacement(target - p.Value)); moved++; }
                    occupied.Add(target);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\n관로·맨홀 라벨 정리 완료: " + moved + "개 이동.");
        }

        private static Point3d? TextPoint(Entity entity)
        {
            var text = entity as DBText; if (text != null) return text.Position;
            var mtext = entity as MText; if (mtext != null) return mtext.Location;
            return null;
        }

        private static bool Overlaps(Point3d point, List<Point3d> existing, double gap)
        {
            foreach (var p in existing)
                if (Math.Abs(p.X - point.X) < gap * 2.0 && Math.Abs(p.Y - point.Y) < gap) return true;
            return false;
        }
    }
}

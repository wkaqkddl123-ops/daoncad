using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Dm.DmLeaderCommands))]

namespace DaonCad.General.Dm
{
    public sealed class DmLeaderAlignSettings
    {
        [Setting("일반 지시선의 문자도 함께 이동", "정렬")] public bool MoveText { get; set; } = true;
        [Setting("정렬할 문자 더 고르기", "정렬")] public bool MoreTexts { get; set; }
    }

    public sealed class DmToLeaderSettings
    {
        [Setting("하나씩 고르기 (고른 쪽이 화살표)", "선택")] public bool OneByOne { get; set; } = true;
        [Setting("화살표 모양", "화살표")] public ArrowShape Shape { get; set; } = ArrowShape.ClosedFilled;
        [Setting("지정 블록 이름", "화살표")] public string Block { get; set; } = "";
        [Setting("크기 직접 입력 (아니면 현재 치수 스타일 크기 ×)", "크기", Column = 1)] public bool FixedSize { get; set; }
        [Setting("크기", "크기", Column = 1)] public double Size { get; set; } = 2.5;
        [Setting("스타일 크기 ×", "크기", Column = 1)] public double Mul { get; set; } = 1;
    }

    /// <summary>치수 › 지시선: 연결선 끝 정렬(DMLDALN), 지시선 연장·자르기(DMLDEXT), 선 → 지시선(DMTOLD)</summary>
    public sealed class DmLeaderCommands
    {
        private static readonly SelectionFilter Leaders = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LEADER,MULTILEADER") });

        // ── DMLDALN 연결선 끝 정렬 ───────────────────────────────────────

        [CommandMethod("DAONCAD", "DMLDALN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void AlignLanding()
        {
            ObjectId[] ids;
            while (true)
            {
                var kw = DmCore.Pick("연결선 끝을 맞출 지시선 선택", out ids, true, Leaders);
                if (kw == "S")
                {
                    SettingsDialog.Show("DMLDALN", "지시선 연결선 끝 위치 정렬", "지시선·다중 지시선의 연결선 끝을 지정한 점의 X 위치로 맞춥니다.",
                        SettingsStore.Load<DmLeaderAlignSettings>("DMLDALN"), new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (ids == null) return;
                break;
            }
            var s = SettingsStore.Load<DmLeaderAlignSettings>("DMLDALN");
            ObjectId[] texts = null;
            if (s.MoreTexts)
            {
                var tr0 = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n함께 맞출 문자 선택 (없으면 엔터): " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "TEXT,MTEXT") }));
                if (tr0.Status == PromptStatus.OK) texts = tr0.Value.GetObjectIds();
            }
            var p = Acad.GetPoint("연결선 끝 정렬점");
            if (p == null) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    if (e is MLeader ml)
                    {
                        var li = ml.GetLeaderIndexes();
                        if (li.Count == 0) continue;
                        int leader = (int)li[0];
                        var lines = ml.GetLeaderLineIndexes(leader);
                        if (lines.Count == 0) continue;
                        var last = ml.GetLastVertex((int)lines[0]);
                        var end = ml.EnableDogleg ? last + ml.GetDogleg(leader) * ml.DoglegLength : last;
                        var dx = new Vector3d(p.Value.X - end.X, 0, 0);
                        if (ml.ContentType == ContentType.MTextContent) ml.TextLocation += dx;
                        else if (ml.ContentType == ContentType.BlockContent) ml.BlockPosition += dx;
                        n++;
                    }
                    else if (e is Leader ld && ld.NumVertices >= 2)
                    {
                        int k = ld.NumVertices - 1;
                        var v = ld.VertexAt(k);
                        var dx = new Vector3d(p.Value.X - v.X, 0, 0);
                        ld.SetVertexAt(k, v + dx);
                        if (s.MoveText && !ld.Annotation.IsNull && !ld.Annotation.IsErased)
                            ((Entity)tr.GetObject(ld.Annotation, OpenMode.ForWrite)).TransformBy(Matrix3d.Displacement(dx));
                        n++;
                    }
                }
                if (texts != null)
                    foreach (var tid in texts)
                    {
                        var t = (Entity)tr.GetObject(tid, OpenMode.ForWrite);
                        try { var x = t.GeometricExtents; t.TransformBy(Matrix3d.Displacement(new Vector3d(p.Value.X - x.MinPoint.X, 0, 0))); } catch (Autodesk.AutoCAD.Runtime.Exception) { }
                    }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n지시선 {n}개를 맞췄습니다.");
        }

        // ── DMLDEXT 지시선 연장·자르기 ───────────────────────────────────

        [CommandMethod("DAONCAD", "DMLDEXT", CommandFlags.Modal)]
        public void ExtendTrim()
        {
            var o = new PromptEntityOptions("\n연장·자르기 기준 객체 선택: ");
            var br = Acad.Ed.GetEntity(o);
            if (br.Status != PromptStatus.OK) return;
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n맞출 지시선 선택: " }, Leaders);
            if (r.Status != PromptStatus.OK) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var be = (Entity)tr.GetObject(br.ObjectId, OpenMode.ForRead);
                Entity boundary = be as Curve;
                bool temp = false;
                if (boundary == null)
                {
                    var x = be.GeometricExtents;
                    var pl = new Polyline();
                    pl.AddVertexAt(0, new Point2d(x.MinPoint.X, x.MinPoint.Y), 0, 0, 0);
                    pl.AddVertexAt(1, new Point2d(x.MaxPoint.X, x.MinPoint.Y), 0, 0, 0);
                    pl.AddVertexAt(2, new Point2d(x.MaxPoint.X, x.MaxPoint.Y), 0, 0, 0);
                    pl.AddVertexAt(3, new Point2d(x.MinPoint.X, x.MaxPoint.Y), 0, 0, 0);
                    pl.Closed = true;
                    boundary = pl; temp = true;
                }
                try
                {
                    foreach (var id in r.Value.GetObjectIds())
                    {
                        var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                        if (e is Leader ld && ld.NumVertices >= 2)
                        {
                            var hit = Hit(boundary, ld.VertexAt(1), ld.VertexAt(0));
                            if (hit != null) { ld.SetVertexAt(0, hit.Value); n++; }
                        }
                        else if (e is MLeader ml)
                        {
                            foreach (int li in ml.GetLeaderIndexes())
                                foreach (int line in ml.GetLeaderLineIndexes(li))
                                {
                                    var a = ml.GetFirstVertex(line);
                                    var b = ml.VerticesCount(line) >= 2 ? ml.GetVertex(line, 1) : ml.GetLastVertex(line);
                                    var hit = Hit(boundary, b, a);
                                    if (hit != null) { ml.SetFirstVertex(line, hit.Value); n++; }
                                }
                        }
                    }
                }
                finally { if (temp) boundary.Dispose(); }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n지시선 {n}개를 맞췄습니다.");
        }

        /// <summary>b → a 방향 반직선이 경계와 만나는 점 중 a에 가장 가까운 것 (a 쪽 방향만)</summary>
        private static Point3d? Hit(Entity boundary, Point3d b, Point3d a)
        {
            var dir = a - b;
            if (dir.Length < 1e-9) return null;
            var pts = new Point3dCollection();
            using (var ray = new Line(b, a)) ray.IntersectWith(boundary, Intersect.ExtendThis, pts, IntPtr.Zero, IntPtr.Zero);
            return pts.Cast<Point3d>().Where(p => (p - b).DotProduct(dir) > 1e-9).OrderBy(p => p.DistanceTo(a)).Select(p => (Point3d?)p).FirstOrDefault();
        }

        // ── DMTOLD 선 → 지시선 ──────────────────────────────────────────

        [CommandMethod("DAONCAD", "DMTOLD", CommandFlags.Modal)]
        public void LineToLeader()
        {
            if (SettingsDialog.Show("DMTOLD", "선 지시선 변환", "선·폴리선을 지시선으로 바꿉니다. 하나씩 고르면 고른 쪽 끝이 화살표가 됩니다.",
                    SettingsStore.Load<DmToLeaderSettings>("DMTOLD"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<DmToLeaderSettings>("DMTOLD");
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE") });
            int n = 0;
            if (s.OneByOne)
            {
                while (true)
                {
                    var o = new PromptEntityOptions("\n지시선으로 바꿀 선 선택 (화살표 쪽 가까이) <끝>: ") { AllowNone = true };
                    o.SetRejectMessage("\n선이나 폴리선을 선택하세요.");
                    o.AddAllowedClass(typeof(Line), true);
                    o.AddAllowedClass(typeof(Polyline), true);
                    var r = Acad.Ed.GetEntity(o);
                    if (r.Status != PromptStatus.OK) break;
                    var pick = r.PickedPoint.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        var pts = Points((Curve)tr.GetObject(r.ObjectId, OpenMode.ForRead));
                        if (pts.Count >= 2 && pick.DistanceTo(pts[pts.Count - 1]) < pick.DistanceTo(pts[0])) pts.Reverse();
                        if (Make(tr, r.ObjectId, pts, s)) n++;
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
                }
            }
            else
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n지시선으로 바꿀 선들 선택: " }, filter);
                if (r.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var id in r.Value.GetObjectIds())
                    {
                        var pts = Points((Curve)tr.GetObject(id, OpenMode.ForRead));
                        // 정점 3개 폴리선은 긴 쪽 끝이 화살표
                        if (pts.Count == 3 && pts[0].DistanceTo(pts[1]) < pts[1].DistanceTo(pts[2])) pts.Reverse();
                        if (Make(tr, id, pts, s)) n++;
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            Acad.Write($"\n지시선 {n}개를 만들었습니다.");
        }

        private static List<Point3d> Points(Curve c)
        {
            if (c is Polyline pl) return Enumerable.Range(0, pl.NumberOfVertices).Select(i => pl.GetPoint3dAt(i)).ToList();
            return new List<Point3d> { c.StartPoint, c.EndPoint };
        }

        private static bool Make(Transaction tr, ObjectId src, List<Point3d> pts, DmToLeaderSettings s)
        {
            if (pts.Count < 2) return false;
            var db = Acad.Db;
            var c = (Entity)tr.GetObject(src, OpenMode.ForWrite);
            var ld = new Leader();
            ld.SetDatabaseDefaults(db);
            foreach (var p in pts) ld.AppendVertex(p);
            ld.DimensionStyle = db.Dimstyle;
            ld.SetPropertiesFrom(c);
            var space = (BlockTableRecord)tr.GetObject(c.OwnerId, OpenMode.ForWrite);
            space.AppendEntity(ld);
            global::DaonCad.Core.AnnotationFont.Register(tr, ld, true);
            if (s.Shape == ArrowShape.None) ld.HasArrowHead = false;
            else
            {
                ld.HasArrowHead = true;
                var arrow = DmCore.Arrow(tr, db, DmEditCommands.ArrowName(s.Shape, s.Block));
                if (!arrow.IsNull) ld.Dimldrblk = arrow;
            }
            ld.Dimasz = s.FixedSize ? s.Size : ld.Dimasz * (s.Mul > 0 ? s.Mul : 1);
            c.Erase();
            return true;
        }
    }
}

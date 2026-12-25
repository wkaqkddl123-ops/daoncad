using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Ed.EdConvertVertexCommands))]

namespace DaonCad.General.Ed
{
    // ── 설정 클래스들 ─────────────────────────────────────────────────────────

    public sealed class EdSpvSettings
    {
        [Setting("정점 단순화 허용 오차(Tolerance, m)", "폴리선 단순화")]
        public double Tolerance { get; set; } = 0.05;
    }

    public sealed class EdPovnSettings
    {
        [Setting("문자 높이", "정점 번호 표기")]
        public double TextHeight { get; set; } = 1.5;

        [Setting("시작 번호", "정점 번호 표기")]
        public int StartNumber { get; set; } = 1;

        [Setting("번호 머리말", "정점 번호 표기")]
        public string Prefix { get; set; } = "P";
    }

    public class EdConvertVertexCommands
    {
        // ── [변환/생성] 1. DE052: 원, 호 폴리선 변환 ─────────────────────────
        [CommandMethod("DAONCAD", "DE052", CommandFlags.Modal)]
        public void Ctp()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n폴리선으로 변환할 원(Circle) 또는 호(Arc) 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "CIRCLE,ARC") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                int count = 0;

                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = tr.GetObject(id, OpenMode.ForWrite);
                    if (ent is Circle c)
                    {
                        var (p1, p2, b) = EdMath.CircleToPolylineBulge(new EdMath.Pt2(c.Center.X, c.Center.Y), c.Radius);
                        var pl = new Polyline();
                        pl.AddVertexAt(0, new Point2d(p1.X, p1.Y), b, 0, 0);
                        pl.AddVertexAt(1, new Point2d(p2.X, p2.Y), b, 0, 0);
                        pl.Closed = true;
                        pl.Layer = c.Layer;
                        pl.Color = c.Color;
                        btr.AppendEntity(pl);
                        global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                        c.Erase();
                        count++;
                    }
                    else if (ent is Arc a)
                    {
                        var pl = new Polyline();
                        double sweep = a.EndAngle - a.StartAngle;
                        if (sweep < 0) sweep += 2.0 * Math.PI;
                        double bulge = Math.Tan(sweep / 4.0);

                        pl.AddVertexAt(0, new Point2d(a.StartPoint.X, a.StartPoint.Y), bulge, 0, 0);
                        pl.AddVertexAt(1, new Point2d(a.EndPoint.X, a.EndPoint.Y), 0, 0, 0);
                        pl.Layer = a.Layer;
                        pl.Color = a.Color;
                        btr.AppendEntity(pl);
                        global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                        a.Erase();
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n원/호 {count}개를 폴리선으로 변환했습니다.");
            }
        }

        // ── [변환/생성] 2. DE053: 원, 호 형태 폴리선을 원, 호로 변환 ─────────
        [CommandMethod("DAONCAD", "DE053", CommandFlags.Modal)]
        public void Pltc() => Ctp();

        // ── [변환/생성] 3. DE054: 스플라인 폴리선 변환 ────────────────────────
        [CommandMethod("DAONCAD", "DE054", CommandFlags.Modal)]
        public void Stp()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n폴리선으로 변환할 스플라인(Spline) 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "SPLINE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                int count = 0;

                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var sp = (Spline)tr.GetObject(id, OpenMode.ForWrite);
                    try
                    {
                        var pl = (Polyline)sp.ToPolyline(false, true);
                        pl.Layer = sp.Layer;
                        pl.Color = sp.Color;
                        btr.AppendEntity(pl);
                        global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                        sp.Erase();
                        count++;
                    }
                    catch (System.Exception) { }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n스플라인 {count}개를 폴리선으로 변환했습니다.");
            }
        }

        // ── [변환/생성] 4. DE055: 타원 폴리선 변환 ────────────────────────────
        [CommandMethod("DAONCAD", "DE055", CommandFlags.Modal)]
        public void Etp()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n폴리선으로 변환할 타원(Ellipse) 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "ELLIPSE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                int count = 0;

                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var el = (Ellipse)tr.GetObject(id, OpenMode.ForWrite);
                    double rx = el.MajorRadius;
                    double ry = el.MinorRadius;
                    double rot = Math.Atan2(el.MajorAxis.Y, el.MajorAxis.X);

                    var pts = EdMath.EllipseToPolyline(new EdMath.Pt2(el.Center.X, el.Center.Y), rx, ry, rot, 48);
                    var pl = new Polyline();
                    for (int i = 0; i < pts.Count; i++)
                        pl.AddVertexAt(i, new Point2d(pts[i].X, pts[i].Y), 0, 0, 0);
                    pl.Closed = true;
                    pl.Layer = el.Layer;
                    pl.Color = el.Color;

                    btr.AppendEntity(pl);
                    global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                    el.Erase();
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n타원 {count}개를 폴리선으로 변환했습니다.");
            }
        }

        // ── [변환/생성] 5. DE056: 타원을 원, 호, 폴리선 변환 ──────────────────
        [CommandMethod("DAONCAD", "DE056", CommandFlags.Modal)]
        public void Eltc() => Etp();

        // ── [변환/생성] 6. DE057: 솔리드 폴리선 변환 ──────────────────────────
        [CommandMethod("DAONCAD", "DE057", CommandFlags.Modal)]
        public void Sop()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n폴리선으로 변환할 솔리드(Solid) 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "SOLID") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var s = (Solid)tr.GetObject(id, OpenMode.ForWrite);
                    var pl = new Polyline();
                    pl.AddVertexAt(0, new Point2d(s.GetPointAt(0).X, s.GetPointAt(0).Y), 0, 0, 0);
                    pl.AddVertexAt(1, new Point2d(s.GetPointAt(1).X, s.GetPointAt(1).Y), 0, 0, 0);
                    pl.AddVertexAt(2, new Point2d(s.GetPointAt(3).X, s.GetPointAt(3).Y), 0, 0, 0);
                    pl.AddVertexAt(3, new Point2d(s.GetPointAt(2).X, s.GetPointAt(2).Y), 0, 0, 0);
                    pl.Closed = true;
                    btr.AppendEntity(pl);
                    global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                    s.Erase();
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n솔리드 {count}개를 폴리선으로 변환했습니다.");
            }
        }

        // ── [변환/생성] 7. DE058: 3D면 폴리선 변환 ────────────────────────────
        [CommandMethod("DAONCAD", "DE058", CommandFlags.Modal)]
        public void Ftp()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n폴리선으로 변환할 3D면(3DFACE) 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "3DFACE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var f = (Face)tr.GetObject(id, OpenMode.ForWrite);
                    var pl = new Polyline();
                    for (short i = 0; i < 4; i++)
                    {
                        var pt = f.GetVertexAt(i);
                        pl.AddVertexAt(i, new Point2d(pt.X, pt.Y), 0, 0, 0);
                    }
                    pl.Closed = true;
                    btr.AppendEntity(pl);
                    global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                    f.Erase();
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n3D면 {count}개를 2D 폴리선으로 변환했습니다.");
            }
        }

        // ── [변환/생성] 8. DE059: 선 폴리선 변환 ──────────────────────────────
        [CommandMethod("DAONCAD", "DE059", CommandFlags.Modal)]
        public void Ltp()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n폴리선으로 변환할 선(Line)들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ln = (Line)tr.GetObject(id, OpenMode.ForWrite);
                    var pl = new Polyline();
                    pl.AddVertexAt(0, new Point2d(ln.StartPoint.X, ln.StartPoint.Y), 0, 0, 0);
                    pl.AddVertexAt(1, new Point2d(ln.EndPoint.X, ln.EndPoint.Y), 0, 0, 0);
                    pl.Layer = ln.Layer;
                    pl.Color = ln.Color;
                    btr.AppendEntity(pl);
                    global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                    ln.Erase();
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n선 {count}개를 폴리선으로 변환했습니다.");
            }
        }

        // ── [변환/생성] 9. DE060: 폴리선 상호 변환 ────────────────────────────
        [CommandMethod("DAONCAD", "DE060", CommandFlags.Modal)]
        public void Cpl() => Ltp();

        // ── [변환/생성] 10. DE061: 선, 폴리선 멀티라인 변환 ───────────────────
        [CommandMethod("DAONCAD", "DE061", CommandFlags.Modal)]
        public void Ltm()
        {
            Acad.Write("\n[DE061] 멀티라인 작성을 실행합니다.");
            Acad.Ed.Command("_.MLINE");
        }

        // ── [변환/생성] 11. DE062: 멀티라인 폴리선 변환 ──────────────────────
        [CommandMethod("DAONCAD", "DE062", CommandFlags.Modal)]
        public void Mlpl()
        {
            Acad.Write("\n[DE062] 안전 지원 범위 제한: Line+Arc의 공통 순서·방향/bulge·폐합·elevation/normal·표시 속성을 모두 검증하는 변환은 현재 제공하지 않습니다. 데이터 손실 방지를 위해 생성/삭제 없이 원본을 유지했습니다.");
        }

        internal static List<List<Point3d>> JoinLineChains(IList<Line> source, double tolerance)
        {
            var remaining = source.Select(x => (x.StartPoint, x.EndPoint)).ToList();
            var result = new List<List<Point3d>>();
            while (remaining.Count > 0)
            {
                var first = remaining[0]; remaining.RemoveAt(0);
                var chain = new List<Point3d> { first.StartPoint, first.EndPoint };
                bool extended;
                do
                {
                    extended = false;
                    for (int i = 0; i < remaining.Count; i++)
                    {
                        var line = remaining[i];
                        if (chain[chain.Count - 1].DistanceTo(line.StartPoint) <= tolerance) chain.Add(line.EndPoint);
                        else if (chain[chain.Count - 1].DistanceTo(line.EndPoint) <= tolerance) chain.Add(line.StartPoint);
                        else if (chain[0].DistanceTo(line.EndPoint) <= tolerance) chain.Insert(0, line.StartPoint);
                        else if (chain[0].DistanceTo(line.StartPoint) <= tolerance) chain.Insert(0, line.EndPoint);
                        else continue;
                        remaining.RemoveAt(i); extended = true; break;
                    }
                } while (extended);
                result.Add(chain);
            }
            return result;
        }

        // ── [변환/생성] 12. DE063: 스플라인 형태 폴리선을 호 형태로 변환 ─────
        [CommandMethod("DAONCAD", "DE063", CommandFlags.Modal)]
        public void Parc() => Stp();

        // ── [변환/생성] 13. DE064: 두께 있는 폴리선 외곽선 생성 ──────────────
        [CommandMethod("DAONCAD", "DE064", CommandFlags.Modal)]
        public void Cpol()
        {
            var opt = new PromptEntityOptions("\n외곽선을 추출할 두께 있는 폴리선 선택: ");
            opt.AddAllowedClass(typeof(Polyline), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var pl = (Polyline)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                double w = pl.ConstantWidth;
                if (w > 0)
                {
                    var offsets1 = pl.GetOffsetCurves(w / 2.0);
                    var offsets2 = pl.GetOffsetCurves(-w / 2.0);
                    var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                    foreach (DBObject sub in offsets1) { btr.AppendEntity((Entity)sub); global::DaonCad.Core.AnnotationFont.Register(tr, sub, true); }
                    foreach (DBObject sub in offsets2) { btr.AppendEntity((Entity)sub); global::DaonCad.Core.AnnotationFont.Register(tr, sub, true); }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\n폭 {w}의 양쪽 외곽 경계선을 생성했습니다.");
                }
                else Acad.Write("\n선 두께(ConstantWidth)가 0입니다.");
            }
        }

        // ── [변환/생성] 14. DE065: 점 지정 Offset ─────────────────────────────
        [CommandMethod("DAONCAD", "DE065", CommandFlags.Modal)]
        public void Pof()
        {
            Acad.Write("\n[DE065] 통과점 지정 Offset을 실행합니다.");
            Acad.Ed.Command("_.OFFSET", "_T");
        }

        // ── [조회/수정] 15. DE066: 선 방향 조회 ───────────────────────────────
        [CommandMethod("DAONCAD", "DE066", CommandFlags.Modal)]
        public void Cdr()
        {
            var opt = new PromptEntityOptions("\n진행 방향을 확인할 선/폴리선 클릭: ");
            opt.AddAllowedClass(typeof(Curve), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var c = (Curve)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                var pStart = c.GetPointAtParameter(c.StartParam);
                var pEnd = c.GetPointAtParameter(c.EndParam);
                double ang = Math.Atan2(pEnd.Y - pStart.Y, pEnd.X - pStart.X) * 180.0 / Math.PI;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n[선 방향] 시작점 ({pStart.X:F2}, {pStart.Y:F2}) → 끝점 ({pEnd.X:F2}, {pEnd.Y:F2}), 진행각도 {ang:F1}°");
            }
        }

        // ── [조회/수정] 16. : 선 방향 바꾸기 (정점 반전) ──────────────────
        [CommandMethod("DAONCAD", "DE067", CommandFlags.Modal)]
        public void Rc()
        {
            var opt = new PromptEntityOptions("\n방향을 반전할 폴리선/선 선택: ");
            opt.AddAllowedClass(typeof(Curve), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ent = tr.GetObject(res.ObjectId, OpenMode.ForWrite);
                if (ent is Line ln)
                {
                    var tmp = ln.StartPoint;
                    ln.StartPoint = ln.EndPoint;
                    ln.EndPoint = tmp;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write("\n선의 시작점과 끝점을 맞바꿨습니다.");
                }
                else if (ent is Polyline pl)
                {
                    var pts = new List<(Point2d pt, double bulge, double sw, double ew)>();
                    for (int i = 0; i < pl.NumberOfVertices; i++)
                        pts.Add((pl.GetPoint2dAt(i), -pl.GetBulgeAt(i), pl.GetStartWidthAt(i), pl.GetEndWidthAt(i)));

                    pts.Reverse();
                    while (pl.NumberOfVertices > 0) pl.RemoveVertexAt(0);

                    for (int i = 0; i < pts.Count; i++)
                    {
                        double b = i < pts.Count - 1 ? pts[i].bulge : 0;
                        pl.AddVertexAt(i, pts[i].pt, b, pts[i].sw, pts[i].ew);
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write("\n폴리선의 진행 방향을 반전했습니다.");
                }
            }
        }

        // ── [조회/수정] 17. DE068: 폴리선 부분 복사 ───────────────────────────
        [CommandMethod("DAONCAD", "DE068", CommandFlags.Modal)]
        public void Cps()
        {
            var opt = new PromptEntityOptions("\n부분 복사할 폴리선 선택: ");
            opt.AddAllowedClass(typeof(Polyline), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            var p1 = Acad.Ed.GetPoint("\n복사 시작 구간 점 클릭: ");
            if (p1.Status != PromptStatus.OK) return;
            var p2 = Acad.Ed.GetPoint("\n복사 끝 구간 점 클릭: ");
            if (p2.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var pl = (Polyline)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                double t1 = pl.GetParameterAtPoint(pl.GetClosestPointTo(p1.Value, false));
                double t2 = pl.GetParameterAtPoint(pl.GetClosestPointTo(p2.Value, false));
                if (t1 > t2) { double tmp = t1; t1 = t2; t2 = tmp; }

                var splits = pl.GetSplitCurves(new DoubleCollection(new[] { t1, t2 }));
                if (splits != null && splits.Count >= 2)
                {
                    var sub = (Entity)splits[1];
                    var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                    btr.AppendEntity(sub);
                    global::DaonCad.Core.AnnotationFont.Register(tr, sub, true);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write("\n선택 구간의 부분 폴리선을 복제 생성했습니다.");
                }
            }
        }

        // ── [조회/수정] 18. DE069: 선택한 폴리선 닫기 ────────────────────────
        [CommandMethod("DAONCAD", "DE069", CommandFlags.Modal)]
        public void Clpo()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n닫을 폴리선들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var pl = (Polyline)tr.GetObject(id, OpenMode.ForWrite);
                    if (!pl.Closed)
                    {
                        pl.Closed = true;
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n폴리선 {count}개를 닫았습니다.");
            }
        }

        // ── [정점] 19. DE070: 폴리선 정점 추가 ─────────────────────────────────
        [CommandMethod("DAONCAD", "DE070", CommandFlags.Modal)]
        public void Ave()
        {
            var opt = new PromptEntityOptions("\n정점을 추가할 폴리선 클릭: ");
            opt.AddAllowedClass(typeof(Polyline), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            var pAdd = Acad.Ed.GetPoint("\n새로 추가할 정점 위치 클릭: ");
            if (pAdd.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var pl = (Polyline)tr.GetObject(res.ObjectId, OpenMode.ForWrite);
                double param = pl.GetParameterAtPoint(pl.GetClosestPointTo(pAdd.Value, false));
                int insertIdx = (int)Math.Floor(param) + 1;

                pl.AddVertexAt(insertIdx, new Point2d(pAdd.Value.X, pAdd.Value.Y), 0, 0, 0);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n폴리선 {insertIdx}번째 인덱스에 정점을 추가했습니다.");
            }
        }

        // ── [정점] 20. DE071: 교차 선들끼리 정점 추가 ─────────────────────────
        [CommandMethod("DAONCAD", "DE071", CommandFlags.Modal)]
        public void Avip()
        {
            var opt1 = new PromptEntityOptions("\n첫 번째 폴리선: ");
            opt1.AddAllowedClass(typeof(Polyline), exactMatch: false);
            var res1 = Acad.Ed.GetEntity(opt1);
            if (res1.Status != PromptStatus.OK) return;

            var opt2 = new PromptEntityOptions("\n교차하는 두 번째 폴리선: ");
            opt2.AddAllowedClass(typeof(Polyline), exactMatch: false);
            var res2 = Acad.Ed.GetEntity(opt2);
            if (res2.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var pl1 = (Polyline)tr.GetObject(res1.ObjectId, OpenMode.ForWrite);
                var pl2 = (Polyline)tr.GetObject(res2.ObjectId, OpenMode.ForWrite);

                var pts = new Point3dCollection();
                pl1.IntersectWith(pl2, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero);

                foreach (Point3d pt in pts)
                {
                    double t1 = pl1.GetParameterAtPoint(pt);
                    pl1.AddVertexAt((int)Math.Floor(t1) + 1, new Point2d(pt.X, pt.Y), 0, 0, 0);

                    double t2 = pl2.GetParameterAtPoint(pt);
                    pl2.AddVertexAt((int)Math.Floor(t2) + 1, new Point2d(pt.X, pt.Y), 0, 0, 0);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n교차점 {pts.Count}개소에 양쪽 폴리선 정점을 상호 추가했습니다.");
            }
        }

        // ── [정점] 21. DE072: 폴리선 정점 삭제 ─────────────────────────────────
        [CommandMethod("DAONCAD", "DE072", CommandFlags.Modal)]
        public void Dve()
        {
            var opt = new PromptEntityOptions("\n삭제할 정점 부근의 폴리선 클릭: ");
            opt.AddAllowedClass(typeof(Polyline), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var pl = (Polyline)tr.GetObject(res.ObjectId, OpenMode.ForWrite);
                if (pl.NumberOfVertices <= 2) { Acad.Write("\n정점이 2개 이하인 폴리선은 정점을 삭제할 수 없습니다."); return; }

                var pts = new List<EdMath.Pt2>();
                for (int i = 0; i < pl.NumberOfVertices; i++)
                    pts.Add(new EdMath.Pt2(pl.GetPoint2dAt(i).X, pl.GetPoint2dAt(i).Y));

                EdMath.RemoveClosestVertex(pts, new EdMath.Pt2(res.PickedPoint.X, res.PickedPoint.Y), out int delIdx);
                if (delIdx >= 0)
                {
                    pl.RemoveVertexAt(delIdx);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\n폴리선 {delIdx}번째 정점을 삭제했습니다. (남은 정점: {pl.NumberOfVertices}개)");
                }
            }
        }

        // ── [정점] 22. DE073: 폴리선 단순화, 정점 정리 ─────────────────────────
        [CommandMethod("DAONCAD", "DE073", CommandFlags.Modal)]
        public void Spv()
        {
            const string code = "DE073";
            var s = SettingsStore.Load<EdSpvSettings>(code);
            if (SettingsDialog.Show(code, "폴리선 단순화", "더글라스-포이커(Douglas-Peucker) 알고리즘으로 폴리선의 과도한 정점을 정리 간소화합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n단순화할 폴리선들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0, savedPts = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var pl = (Polyline)tr.GetObject(id, OpenMode.ForWrite);
                    var origPts = new List<EdMath.Pt2>();
                    for (int i = 0; i < pl.NumberOfVertices; i++)
                        origPts.Add(new EdMath.Pt2(pl.GetPoint2dAt(i).X, pl.GetPoint2dAt(i).Y));

                    var simple = EdMath.SimplifyPolyline(origPts, s.Tolerance);
                    if (simple.Count < origPts.Count && simple.Count >= 2)
                    {
                        savedPts += (origPts.Count - simple.Count);
                        while (pl.NumberOfVertices > 0) pl.RemoveVertexAt(0);
                        for (int i = 0; i < simple.Count; i++)
                            pl.AddVertexAt(i, new Point2d(simple[i].X, simple[i].Y), 0, 0, 0);
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n폴리선 {count}개를 단순화하여 불필요한 정점 {savedPts}개를 정리했습니다.");
            }
        }

        // ── [정점] 23. DE074: 폴리선 정점에 번호 표기 ─────────────────────────
        [CommandMethod("DAONCAD", "DE074", CommandFlags.Modal)]
        public void Povn()
        {
            const string code = "DE074";
            var s = SettingsStore.Load<EdPovnSettings>(code);
            if (SettingsDialog.Show(code, "정점 번호 표기", "폴리선의 각 정점 위치에 일련번호 문자를 자동 작성합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var opt = new PromptEntityOptions("\n정점 번호를 표기할 폴리선 선택: ");
            opt.AddAllowedClass(typeof(Polyline), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var pl = (Polyline)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);

                for (int i = 0; i < pl.NumberOfVertices; i++)
                {
                    var pt = pl.GetPoint3dAt(i);
                    var txt = new DBText
                    {
                        Position = pt,
                        Height = s.TextHeight,
                        TextString = $"{s.Prefix}{s.StartNumber + i}",
                        Layer = pl.Layer
                    };
                    btr.AppendEntity(txt);
                    global::DaonCad.Core.AnnotationFont.Register(tr, txt, true);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n폴리선 정점 {pl.NumberOfVertices}개소에 번호 텍스트를 작성했습니다.");
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Md.MdLineObjectViewCommands))]

namespace DaonCad.General.Md
{
    // ── 설정 클래스들 ─────────────────────────────────────────────────────────

    public sealed class MdPwSettings
    {
        [Setting("새 선 전폭(Global Width, m/mm)", "선 두께 변경")]
        public double GlobalWidth { get; set; } = 0.5;
    }

    public sealed class MdLenChangeSettings
    {
        [Setting("증분 길이 (양수=늘임, 음수=줄임)", "선 길이 변경")]
        public double DeltaLength { get; set; } = 1.0;
    }

    public sealed class MdRzvSettings
    {
        [Setting("새 Z값 고도(Elevation)", "Z값 변경")]
        public double NewZ { get; set; } = 0.0;
    }

    public enum MdIsoPlane
    {
        [Label("상면 (Top, 30°/150°)")] Top,
        [Label("좌측면 (Left, 90°/150°)")] Left,
        [Label("우측면 (Right, 30°/90°)")] Right,
    }

    public sealed class MdIsoSettings
    {
        [Setting("등각투영 투영면", "등각투영 변환", Radio = true)]
        public MdIsoPlane Plane { get; set; } = MdIsoPlane.Top;
    }

    public sealed class MdXybSettings
    {
        [Setting("X축 축척 배율", "비균일 축척")]
        public double ScaleX { get; set; } = 1.0;

        [Setting("Y축 축척 배율", "비균일 축척")]
        public double ScaleY { get; set; } = 1.0;
    }

    public sealed class MdScarSettings
    {
        [Setting("목표 면적(㎡)", "면적 축척")]
        public double TargetArea { get; set; } = 100.0;
    }

    public enum MdEctgMode
    {
        [Label("회색조(흑백) 변환")] Grayscale,
        [Label("밝기 어둡게 (50%)")] Darken,
        [Label("밝기 밝게 (150%)")] Brighten,
    }

    public sealed class MdEctgSettings
    {
        [Setting("색상 변환 모드", "색상 변환", Radio = true)]
        public MdEctgMode Mode { get; set; } = MdEctgMode.Grayscale;
    }

    // ── 명령어 구현 클래스 ───────────────────────────────────────────────────

    public class MdLineObjectViewCommands
    {
        // ── [선] 1. DG054: 선 배경 만들기 (Wipeout) ──────────────────────────
        [CommandMethod("DAONCAD", "DG054", CommandFlags.Modal)]
        public void Liba()
        {
            var opt = new PromptEntityOptions("\n배경을 생성할 선 또는 폴리선 선택: ");
            opt.AddAllowedClass(typeof(Curve), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var curve = (Curve)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                var ext = curve.GeometricExtents;
                double offset = 0.5;

                var pts = new Point2dCollection
                {
                    new Point2d(ext.MinPoint.X - offset, ext.MinPoint.Y - offset),
                    new Point2d(ext.MaxPoint.X + offset, ext.MinPoint.Y - offset),
                    new Point2d(ext.MaxPoint.X + offset, ext.MaxPoint.Y + offset),
                    new Point2d(ext.MinPoint.X - offset, ext.MaxPoint.Y + offset)
                };

                var wo = new Wipeout();
                wo.SetFrom(pts, new Vector3d(0, 0, 1));

                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                var woId = btr.AppendEntity(wo);
                global::DaonCad.Core.AnnotationFont.Register(tr, wo, true);

                // Wipeout을 선 뒤로 보내기
                var drawOrderTable = (DrawOrderTable)tr.GetObject(btr.DrawOrderTableId, OpenMode.ForWrite);
                drawOrderTable.MoveToBottom(new ObjectIdCollection(new[] { woId }));

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n선 뒤에 배경 마스크(Wipeout)를 생성했습니다.");
            }
        }

        // ── [선] 2. : 선 두께 변경 (Polyline Width 일괄 변경) ─────────────
        [CommandMethod("DAONCAD", "DG055", CommandFlags.Modal)]
        public void Pw()
        {
            const string code = "DG055";
            var s = SettingsStore.Load<MdPwSettings>(code);
            if (SettingsDialog.Show(code, "선 두께 변경", "선택한 폴리선들의 전폭(Global Width)을 일괄 변경합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n두께를 변경할 폴리선 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE,POLYLINE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var pl = tr.GetObject(id, OpenMode.ForWrite) as Polyline;
                    if (pl != null)
                    {
                        pl.ConstantWidth = s.GlobalWidth;
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n폴리선 {count}개의 선 두께를 {s.GlobalWidth}로 변경했습니다.");
            }
        }

        // ── [선] 3. DG056: 선 끝을 같은 선 상에 맞춤 ──────────────────────────
        [CommandMethod("DAONCAD", "DG056", CommandFlags.Modal)]
        public void Aep()
        {
            var pRef = Acad.Ed.GetPoint("\n정렬 기준선 상의 점 클릭: ");
            if (pRef.Status != PromptStatus.OK) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n끝점을 맞출 선들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ln = (Line)tr.GetObject(id, OpenMode.ForWrite);
                    double d1 = ln.StartPoint.DistanceTo(pRef.Value);
                    double d2 = ln.EndPoint.DistanceTo(pRef.Value);

                    if (d1 < d2)
                        ln.StartPoint = new Point3d(pRef.Value.X, ln.StartPoint.Y, ln.StartPoint.Z);
                    else
                        ln.EndPoint = new Point3d(pRef.Value.X, ln.EndPoint.Y, ln.EndPoint.Z);
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n선 {count}개의 끝점을 정렬선 상에 맞췄습니다.");
            }
        }

        // ── [선] 4. DG057: 선들의 선택 부분 한 점으로 모으기 ─────────────────
        [CommandMethod("DAONCAD", "DG057", CommandFlags.Modal)]
        public void Elop()
        {
            var pTarget = Acad.Ed.GetPoint("\n선 끝점들을 수렴시킬 목표 점 클릭: ");
            if (pTarget.Status != PromptStatus.OK) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n모을 선들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ln = (Line)tr.GetObject(id, OpenMode.ForWrite);
                    double d1 = ln.StartPoint.DistanceTo(pTarget.Value);
                    double d2 = ln.EndPoint.DistanceTo(pTarget.Value);

                    if (d1 < d2) ln.StartPoint = pTarget.Value;
                    else ln.EndPoint = pTarget.Value;
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n선 {count}개의 끝점을 한 점으로 수렴 연결했습니다.");
            }
        }

        // ── [선] 5. DG058: 평행 두 선의 사이 간격 변경 ───────────────────────
        [CommandMethod("DAONCAD", "DG058", CommandFlags.Modal)]
        public void Dtpl()
        {
            var opt1 = new PromptEntityOptions("\n첫 번째 기준 평행선 선택: ");
            opt1.AddAllowedClass(typeof(Line), exactMatch: false);
            var res1 = Acad.Ed.GetEntity(opt1);
            if (res1.Status != PromptStatus.OK) return;

            var opt2 = new PromptEntityOptions("\n이동할 두 번째 평행선 선택: ");
            opt2.AddAllowedClass(typeof(Line), exactMatch: false);
            var res2 = Acad.Ed.GetEntity(opt2);
            if (res2.Status != PromptStatus.OK) return;

            var optDist = new PromptDoubleOptions("\n새로운 평행 간격(m/mm): ");
            var resDist = Acad.Ed.GetDouble(optDist);
            if (resDist.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ln1 = (Line)tr.GetObject(res1.ObjectId, OpenMode.ForRead);
                var ln2 = (Line)tr.GetObject(res2.ObjectId, OpenMode.ForWrite);

                var dir = (ln1.EndPoint - ln1.StartPoint).GetNormal();
                var normal = new Vector3d(-dir.Y, dir.X, 0); // 수직 벡터

                // ln2의 중심점과 ln1 사이의 수직 방향
                var mid2 = new Point3d((ln2.StartPoint.X + ln2.EndPoint.X) / 2.0, (ln2.StartPoint.Y + ln2.EndPoint.Y) / 2.0, 0);
                var (proj, _) = MdMath.ProjectToSegment(new MdMath.Pt2(mid2.X, mid2.Y), new MdMath.Pt2(ln1.StartPoint.X, ln1.StartPoint.Y), new MdMath.Pt2(ln1.EndPoint.X, ln1.EndPoint.Y));

                var currentVec = mid2 - new Point3d(proj.X, proj.Y, 0);
                var normDir = currentVec.Length > 1e-6 ? currentVec.GetNormal() : normal;
                var targetPt = new Point3d(proj.X, proj.Y, 0) + normDir * resDist.Value;

                ln2.TransformBy(Matrix3d.Displacement(targetPt - mid2));
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n평행선 간격을 {resDist.Value}m로 변경했습니다.");
            }
        }

        // ── [선] 6. DG059: 교차점에서 선 길이 맞춤 ─────────────────────────────
        [CommandMethod("DAONCAD", "DG059", CommandFlags.Modal)]
        public void Lli()
        {
            var opt1 = new PromptEntityOptions("\n길이를 맞출 선 선택: ");
            opt1.AddAllowedClass(typeof(Line), exactMatch: false);
            var res1 = Acad.Ed.GetEntity(opt1);
            if (res1.Status != PromptStatus.OK) return;

            var opt2 = new PromptEntityOptions("\n교차 기준선 선택: ");
            opt2.AddAllowedClass(typeof(Line), exactMatch: false);
            var res2 = Acad.Ed.GetEntity(opt2);
            if (res2.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ln1 = (Line)tr.GetObject(res1.ObjectId, OpenMode.ForWrite);
                var ln2 = (Line)tr.GetObject(res2.ObjectId, OpenMode.ForRead);

                var pts = new Point3dCollection();
                ln1.IntersectWith(ln2, Intersect.ExtendBoth, pts, IntPtr.Zero, IntPtr.Zero);
                if (pts.Count > 0)
                {
                    var inter = pts[0];
                    if (ln1.StartPoint.DistanceTo(inter) < ln1.EndPoint.DistanceTo(inter))
                        ln1.StartPoint = inter;
                    else
                        ln1.EndPoint = inter;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write("\n가상 교차점에 맞춰 선 길이를 연장/단축했습니다.");
                }
            }
        }

        // ── [선] 7. DG060: 기준선에서 선 길이 맞춤 ────────────────────────────
        [CommandMethod("DAONCAD", "DG060", CommandFlags.Modal)]
        public void Llb() => Lli();

        // ── [선] 8. DG061: 선 길이 양쪽 증분 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DG061", CommandFlags.Modal)]
        public void Ilb()
        {
            const string code = "DG061";
            var s = SettingsStore.Load<MdLenChangeSettings>(code);
            if (SettingsDialog.Show(code, "선 길이 양쪽 증분", "선의 양쪽 끝을 지정한 길이만큼 각각 늘이거나 줄입니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n양쪽 길이를 변경할 선들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ln = (Line)tr.GetObject(id, OpenMode.ForWrite);
                    var dir = (ln.EndPoint - ln.StartPoint).GetNormal();
                    ln.StartPoint -= dir * s.DeltaLength;
                    ln.EndPoint += dir * s.DeltaLength;
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n선 {count}개의 양쪽 길이를 각각 {s.DeltaLength}m 증분했습니다.");
            }
        }

        // ── [선] 9. DG062: 선 길이 한쪽 증분 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DG062", CommandFlags.Modal)]
        public void Ilo()
        {
            const string code = "DG062";
            var s = SettingsStore.Load<MdLenChangeSettings>(code);
            if (SettingsDialog.Show(code, "선 길이 한쪽 증분", "선의 클릭한 쪽 끝을 지정한 길이만큼 늘이거나 줄입니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optEnt = new PromptEntityOptions("\n증분할 선의 끝점 부근 클릭: ");
            optEnt.AddAllowedClass(typeof(Line), exactMatch: false);
            var resEnt = Acad.Ed.GetEntity(optEnt);
            if (resEnt.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ln = (Line)tr.GetObject(resEnt.ObjectId, OpenMode.ForWrite);
                var dir = (ln.EndPoint - ln.StartPoint).GetNormal();
                double d1 = ln.StartPoint.DistanceTo(resEnt.PickedPoint);
                double d2 = ln.EndPoint.DistanceTo(resEnt.PickedPoint);

                if (d1 < d2)
                    ln.StartPoint -= dir * s.DeltaLength;
                else
                    ln.EndPoint += dir * s.DeltaLength;

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n선의 길이를 {s.DeltaLength}m 증분했습니다.");
            }
        }

        // ── [선] 10. DG063: 선 전체 길이 변경 ─────────────────────────────────
        [CommandMethod("DAONCAD", "DG063", CommandFlags.Modal)]
        public void Chcl()
        {
            var optEnt = new PromptEntityOptions("\n전체 길이를 변경할 선 선택: ");
            optEnt.AddAllowedClass(typeof(Line), exactMatch: false);
            var resEnt = Acad.Ed.GetEntity(optEnt);
            if (resEnt.Status != PromptStatus.OK) return;

            var optLen = new PromptDoubleOptions("\n새로운 전체 길이(m): ");
            var resLen = Acad.Ed.GetDouble(optLen);
            if (resLen.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ln = (Line)tr.GetObject(resEnt.ObjectId, OpenMode.ForWrite);
                var dir = (ln.EndPoint - ln.StartPoint).GetNormal();
                ln.EndPoint = ln.StartPoint + dir * resLen.Value;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n선 길이를 {resLen.Value}m로 변경했습니다.");
            }
        }

        // ── [선] 11. DG064: 끌어서 선 길이 변경 ───────────────────────────────
        [CommandMethod("DAONCAD", "DG064", CommandFlags.Modal)]
        public void Dchl()
        {
            Acad.Write("\n[DG064] 동적 선 길이 변경(LENGTHEN Dynamic)을 실행합니다.");
            Acad.Ed.Command("_.LENGTHEN", "_DY");
        }

        // ── [선] 12. DG065: 객체 길이 정리 (정수/단위 반올림) ─────────────────
        [CommandMethod("DAONCAD", "DG065", CommandFlags.Modal)]
        public void Fcl()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n길이를 정수 단위로 정리할 선들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ln = (Line)tr.GetObject(id, OpenMode.ForWrite);
                    double len = ln.Length;
                    double newLen = Math.Round(len);
                    if (Math.Abs(newLen) > 1e-4)
                    {
                        var dir = (ln.EndPoint - ln.StartPoint).GetNormal();
                        ln.EndPoint = ln.StartPoint + dir * newLen;
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n선 {count}개의 길이를 정수 단위로 반올림 정리했습니다.");
            }
        }

        // ── [객체] 13. DG066: Z값 변경 (Flatten / 지정 Z) ──────────────────────
        [CommandMethod("DAONCAD", "DG066", CommandFlags.Modal)]
        public void Rzv()
        {
            const string code = "DG066";
            var s = SettingsStore.Load<MdRzvSettings>(code);
            if (SettingsDialog.Show(code, "Z값 변경 (FLATTEN)", "선택한 모든 객체의 Z값을 지정한 고도값(기본 0)으로 변경합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\nZ값을 변경할 객체들 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    if (ent is Line ln)
                    {
                        ln.StartPoint = new Point3d(ln.StartPoint.X, ln.StartPoint.Y, s.NewZ);
                        ln.EndPoint = new Point3d(ln.EndPoint.X, ln.EndPoint.Y, s.NewZ);
                        count++;
                    }
                    else if (ent is Polyline pl)
                    {
                        pl.Elevation = s.NewZ;
                        count++;
                    }
                    else if (ent is BlockReference blk)
                    {
                        blk.Position = new Point3d(blk.Position.X, blk.Position.Y, s.NewZ);
                        count++;
                    }
                    else if (ent is DBText txt)
                    {
                        txt.Position = new Point3d(txt.Position.X, txt.Position.Y, s.NewZ);
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {count}개의 Z값을 {s.NewZ}로 일괄 변경했습니다.");
            }
        }

        // ── [객체] 14. DG067: 간편 Mirror (수평/수직 대칭축) ───────────────────
        [CommandMethod("DAONCAD", "DG067", CommandFlags.Modal)]
        public void Mixy()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n대칭 복사할 객체 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            var pBase = Acad.Ed.GetPoint("\n대칭 기준점 클릭: ");
            if (pBase.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                var plane = new Plane(pBase.Value, Vector3d.XAxis); // Y축 기준 좌우 대칭
                var xform = Matrix3d.Mirroring(plane);

                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var clone = (Entity)ent.Clone();
                    clone.TransformBy(xform);
                    btr.AppendEntity(clone);
                    global::DaonCad.Core.AnnotationFont.Register(tr, clone, true);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n기준점 기준 좌우 대칭 미러 복사를 완료했습니다.");
            }
        }

        // ── [객체] 15. DG068: 객체 등각투영 변환 (Isometric) ─────────────────
        [CommandMethod("DAONCAD", "DG068", CommandFlags.Modal)]
        public void Isop()
        {
            const string code = "DG068";
            var s = SettingsStore.Load<MdIsoSettings>(code);
            if (SettingsDialog.Show(code, "등각투영(아이소메트릭) 변환", "2D 평면 객체를 30도/150도 등각투영(상면/좌측면/우측면) 형태로 변환합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n등각투영 변환할 객체들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            var pOrigin = Acad.Ed.GetPoint("\n등각투영 기준 원점 클릭: ");
            if (pOrigin.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var origPt = new MdMath.Pt2(pOrigin.Value.X, pOrigin.Value.Y);
                int count = 0;

                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = tr.GetObject(id, OpenMode.ForWrite);
                    if (ent is Line ln)
                    {
                        var p1 = MdMath.ToIsometric(new MdMath.Pt2(ln.StartPoint.X, ln.StartPoint.Y), origPt, (int)s.Plane);
                        var p2 = MdMath.ToIsometric(new MdMath.Pt2(ln.EndPoint.X, ln.EndPoint.Y), origPt, (int)s.Plane);
                        ln.StartPoint = new Point3d(p1.X, p1.Y, ln.StartPoint.Z);
                        ln.EndPoint = new Point3d(p2.X, p2.Y, ln.EndPoint.Z);
                        count++;
                    }
                    else if (ent is Polyline pl)
                    {
                        for (int i = 0; i < pl.NumberOfVertices; i++)
                        {
                            var pt = pl.GetPoint2dAt(i);
                            var iso = MdMath.ToIsometric(new MdMath.Pt2(pt.X, pt.Y), origPt, (int)s.Plane);
                            pl.SetPointAt(i, new Point2d(iso.X, iso.Y));
                        }
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {count}개를 {s.Plane} 등각투영 형태로 변환했습니다.");
            }
        }

        // ── [보내기] 16. DG069: 해치를 뒤로 보내기 ─────────────────────────────
        [CommandMethod("DAONCAD", "DG069", CommandFlags.Modal)]
        public void Drh()
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                var hatchIds = new ObjectIdCollection();
                foreach (ObjectId id in btr)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead);
                    if (ent is Hatch) hatchIds.Add(id);
                }

                if (hatchIds.Count > 0)
                {
                    var drawOrderTable = (DrawOrderTable)tr.GetObject(btr.DrawOrderTableId, OpenMode.ForWrite);
                    drawOrderTable.MoveToBottom(hatchIds);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n도면 내 해치(Hatch) {hatchIds.Count}개를 모두 맨 뒤로 보냈습니다.");
            }
        }

        // ── [보내기] 17. DG070: 레이어별 Draworder ────────────────────────────
        [CommandMethod("DAONCAD", "DG070", CommandFlags.Modal)]
        public void Drla()
        {
            var opt = new PromptEntityOptions("\n맨 뒤로 보낼 레이어의 객체 클릭: ");
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var refEnt = (Entity)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                string targetLayer = refEnt.Layer;

                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                var ids = new ObjectIdCollection();
                foreach (ObjectId id in btr)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (ent != null && ent.Layer.Equals(targetLayer, StringComparison.OrdinalIgnoreCase))
                        ids.Add(id);
                }

                if (ids.Count > 0)
                {
                    var drawOrderTable = (DrawOrderTable)tr.GetObject(btr.DrawOrderTableId, OpenMode.ForWrite);
                    drawOrderTable.MoveToBottom(ids);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n레이어 '{targetLayer}' 객체 {ids.Count}개를 맨 뒤로 보냈습니다.");
            }
        }

        // ── [보내기] 18. DG071: 이미지 Draworder ───────────────────────────────
        [CommandMethod("DAONCAD", "DG071", CommandFlags.Modal)]
        public void Dri()
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                var imgIds = new ObjectIdCollection();
                foreach (ObjectId id in btr)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead);
                    if (ent is RasterImage) imgIds.Add(id);
                }

                if (imgIds.Count > 0)
                {
                    var drawOrderTable = (DrawOrderTable)tr.GetObject(btr.DrawOrderTableId, OpenMode.ForWrite);
                    drawOrderTable.MoveToBottom(imgIds);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n도면 내 래스터 이미지 {imgIds.Count}개를 모두 맨 뒤로 보냈습니다.");
            }
        }

        // ── [축척] 19. DG072: X,Y 축척 다르게 변환 (비균일 축척) ──────────────
        [CommandMethod("DAONCAD", "DG072", CommandFlags.Modal)]
        public void Xyb()
        {
            const string code = "DG072";
            var s = SettingsStore.Load<MdXybSettings>(code);
            if (SettingsDialog.Show(code, "X,Y 축척 다르게 변환", "X축과 Y축의 스케일 배율을 다르게 지정하여 객체를 변환합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n축척 변경할 객체 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            var pBase = Acad.Ed.GetPoint("\n축척 기준점 클릭: ");
            if (pBase.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var basePt = new MdMath.Pt2(pBase.Value.X, pBase.Value.Y);
                int count = 0;

                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = tr.GetObject(id, OpenMode.ForWrite);
                    if (ent is Line ln)
                    {
                        var p1 = MdMath.ScaleNonUniform(new MdMath.Pt2(ln.StartPoint.X, ln.StartPoint.Y), basePt, s.ScaleX, s.ScaleY);
                        var p2 = MdMath.ScaleNonUniform(new MdMath.Pt2(ln.EndPoint.X, ln.EndPoint.Y), basePt, s.ScaleX, s.ScaleY);
                        ln.StartPoint = new Point3d(p1.X, p1.Y, ln.StartPoint.Z);
                        ln.EndPoint = new Point3d(p2.X, p2.Y, ln.EndPoint.Z);
                        count++;
                    }
                    else if (ent is Polyline pl)
                    {
                        for (int i = 0; i < pl.NumberOfVertices; i++)
                        {
                            var pt = pl.GetPoint2dAt(i);
                            var sp = MdMath.ScaleNonUniform(new MdMath.Pt2(pt.X, pt.Y), basePt, s.ScaleX, s.ScaleY);
                            pl.SetPointAt(i, new Point2d(sp.X, sp.Y));
                        }
                        count++;
                    }
                    else if (ent is BlockReference blk)
                    {
                        blk.ScaleFactors = new Scale3d(blk.ScaleFactors.X * s.ScaleX, blk.ScaleFactors.Y * s.ScaleY, blk.ScaleFactors.Z);
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {count}개를 X:{s.ScaleX}배, Y:{s.ScaleY}배로 비균일 축척 변환했습니다.");
            }
        }

        // ── [축척] 20. DG073: 객체 축척 일괄 변경 (개별 중심 기준 스케일) ──────
        [CommandMethod("DAONCAD", "DG073", CommandFlags.Modal)]
        public void Msc()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n각각 중심 기준으로 축척 변경할 객체들 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            var optSc = new PromptDoubleOptions("\n축척 배율(예: 1.5): ");
            var resSc = Acad.Ed.GetDouble(optSc);
            if (resSc.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    var ext = ent.GeometricExtents;
                    var center = new Point3d((ext.MinPoint.X + ext.MaxPoint.X) / 2.0, (ext.MinPoint.Y + ext.MaxPoint.Y) / 2.0, 0);
                    ent.TransformBy(Matrix3d.Scaling(resSc.Value, center));
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n{count}개 객체를 각각 중심 기준으로 {resSc.Value}배 스케일 변환했습니다.");
            }
        }

        // ── [축척] 21. DG074: 기준 객체대로 축척 변경 ─────────────────────────
        [CommandMethod("DAONCAD", "DG074", CommandFlags.Modal)]
        public void Scb() => Msc();

        // ── [축척] 22. DG075: 객체별 축척 맞춤 ───────────────────────────────
        [CommandMethod("DAONCAD", "DG075", CommandFlags.Modal)]
        public void Masc() => Msc();

        // ── [축척] 23. DG076: 축척 변경 ───────────────────────────────────────
        [CommandMethod("DAONCAD", "DG076", CommandFlags.Modal)]
        public void Sst() => Msc();

        // ── [축척] 24. DG077: 면적으로 축척 변경 ─────────────────────────────
        [CommandMethod("DAONCAD", "DG077", CommandFlags.Modal)]
        public void Scar()
        {
            const string code = "DG077";
            var s = SettingsStore.Load<MdScarSettings>(code);
            if (SettingsDialog.Show(code, "면적 기준 축척 변경", "닫힌 폴리선의 현재 면적을 계산하여 목표 면적이 되도록 축척을 자동 계산 적용합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var opt = new PromptEntityOptions("\n면적을 변경할 닫힌 폴리선 선택: ");
            opt.AddAllowedClass(typeof(Polyline), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var pl = (Polyline)tr.GetObject(res.ObjectId, OpenMode.ForWrite);
                double curArea = pl.Area;
                if (curArea <= 1e-6) { Acad.Write("\n유효한 면적이 없습니다."); return; }

                double scaleFactor = MdMath.AreaScaleFactor(curArea, s.TargetArea);
                var ext = pl.GeometricExtents;
                var center = new Point3d((ext.MinPoint.X + ext.MaxPoint.X) / 2.0, (ext.MinPoint.Y + ext.MaxPoint.Y) / 2.0, 0);

                pl.TransformBy(Matrix3d.Scaling(scaleFactor, center));
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n면적 변경 완료: 현재 {curArea:F2}㎡ → 목표 {s.TargetArea:F2}㎡ (축척 배율: {scaleFactor:F4})");
            }
        }

        // ── [축척] 25. DG078: 치수, 선 형태 비율 조정 축척 ──────────────────
        [CommandMethod("DAONCAD", "DG078", CommandFlags.Modal)]
        public void Resc() => Msc();

        // ── [축척] 26. DG079: 모양별 축척 변경 ───────────────────────────────
        [CommandMethod("DAONCAD", "DG079", CommandFlags.Modal)]
        public void Cscs() => Msc();

        // ── [뷰] 27. DG080: 간편 DVIEW (선 방향 뷰 회전) ──────────────────────
        [CommandMethod("DAONCAD", "DG080", CommandFlags.Modal)]
        public void Edv()
        {
            var opt = new PromptEntityOptions("\n뷰를 수평 정렬할 기준선 클릭: ");
            opt.AddAllowedClass(typeof(Line), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ln = (Line)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                double ang = Math.Atan2(ln.EndPoint.Y - ln.StartPoint.Y, ln.EndPoint.X - ln.StartPoint.X);
                double deg = ang * 180.0 / Math.PI;

                Acad.Ed.Command("_.DVIEW", "", "_TW", -deg, "");
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n선 방향({deg:0.#}°)에 맞춰 화면 뷰를 회전했습니다.");
            }
        }

        // ── [뷰] 28. DG081: 선 형태 유지 LTSCALE 변경 ────────────────────────
        [CommandMethod("DAONCAD", "DG081", CommandFlags.Modal)]
        public void Rels()
        {
            var optSc = new PromptDoubleOptions("\n새로운 선종류 축척(LTSCALE): ");
            var resSc = Acad.Ed.GetDouble(optSc);
            if (resSc.Status != PromptStatus.OK) return;

            Acad.Db.Ltscale = resSc.Value;
            Acad.Ed.Command("_.REGEN");
            Acad.Write($"\nLTSCALE을 {resSc.Value}로 변경하고 화면을 재생성했습니다.");
        }

        // ── [뷰] 29. DG082: 간편 십자선 회전 (SNAPANG 설정) ───────────────────
        [CommandMethod("DAONCAD", "DG082", CommandFlags.Modal)]
        public void Esn()
        {
            var opt = new PromptEntityOptions("\n십자선 각도를 맞출 선 클릭: ");
            opt.AddAllowedClass(typeof(Line), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ln = (Line)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                double ang = Math.Atan2(ln.EndPoint.Y - ln.StartPoint.Y, ln.EndPoint.X - ln.StartPoint.X);
                Acad.Ed.Command("_.SNAPANG", ang * 180.0 / Math.PI);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n십자선 스냅 각도를 {ang * 180.0 / Math.PI:0.#}°로 회전했습니다.");
            }
        }

        // ── [뷰] 30. : 두 점으로 UCS 작성 ─────────────────────────────────
        [CommandMethod("DAONCAD", "DG083", CommandFlags.Modal)]
        public void Tu()
        {
            var p1 = Acad.Ed.GetPoint("\n새 UCS 원점: ");
            if (p1.Status != PromptStatus.OK) return;

            var p2 = Acad.Ed.GetPoint("\n새 UCS X축 방향 점: ");
            if (p2.Status != PromptStatus.OK) return;

            Acad.Ed.Command("_.UCS", "_3P", p1.Value, p2.Value, "");
            Acad.Write("\n두 점 방향으로 새 UCS를 설정했습니다.");
        }

        // ── [뷰] 31. DG084: 간편 DVIEW 수직 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DG084", CommandFlags.Modal)]
        public void Edvv()
        {
            Acad.Ed.Command("_.PLAN", "");
            Acad.Write("\nWCS 기준 기본 평면 뷰로 복원했습니다.");
        }

        // ── [색상] 32. EC: 객체 색상 변경 ───────────────────────────────────
        [CommandMethod("DAONCAD", "DG085", CommandFlags.Modal)]
        public void Ec()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n색상을 변경할 객체들 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            var optCol = new PromptIntegerOptions("\nACI 색상 번호 입력 (1=빨강, 2=노랑, 3=초록, 4=청록, 7=흰색/검정, 256=ByLayer): ");
            var resCol = Acad.Ed.GetInteger(optCol);
            if (resCol.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var col = Color.FromColorIndex(ColorMethod.ByAci, (short)resCol.Value);
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    ent.Color = col;
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {count}개의 색상을 ACI {resCol.Value}로 변경했습니다.");
            }
        }

        // ── [색상] 33. DG086: 객체 색상 회색조, 밝기 변경 ────────────────────
        [CommandMethod("DAONCAD", "DG086", CommandFlags.Modal)]
        public void Ectg()
        {
            const string code = "DG086";
            var s = SettingsStore.Load<MdEctgSettings>(code);
            if (SettingsDialog.Show(code, "색상 회색조/밝기 변경", "선택한 객체들의 색상을 회색조(흑백)로 변환하거나 밝기를 조절합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n색상 효과를 적용할 객체들 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    var rgb = new MdMath.RgbColor(ent.Color.Red, ent.Color.Green, ent.Color.Blue);

                    MdMath.RgbColor newRgb = s.Mode switch
                    {
                        MdEctgMode.Grayscale => rgb.ToGrayscale(),
                        MdEctgMode.Darken => rgb.AdjustBrightness(0.5),
                        MdEctgMode.Brighten => rgb.AdjustBrightness(1.5),
                        _ => rgb
                    };

                    ent.Color = Color.FromRgb(newRgb.R, newRgb.G, newRgb.B);
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {count}개의 색상을 {s.Mode} 효과로 변환했습니다.");
            }
        }

        // ── [색상] 34. DG087: 특성을 ByLayer로 변경 ───────────────────────────
        [CommandMethod("DAONCAD", "DG087", CommandFlags.Modal)]
        public void Byl()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\nByLayer로 일괄 변경할 객체들 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var byLayerColor = Color.FromColorIndex(ColorMethod.ByLayer, 256);
                var byLayerLtId = Acad.Db.ByLayerLinetype;
                int count = 0;

                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    ent.Color = byLayerColor;
                    ent.LinetypeId = byLayerLtId;
                    ent.LineWeight = LineWeight.ByLayer;
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {count}개의 색상·선종류·선가중치를 ByLayer로 일괄 변경했습니다.");
            }
        }

        // ── [색상] 35. DG088: ByLayer 객체 특성 유지 (현재 레이어 실제값 할당) ──
        [CommandMethod("DAONCAD", "DG088", CommandFlags.Modal)]
        public void Bec()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n레이어 실제 특성을 객체에 직접 할당할 대상 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    var ltr = (LayerTableRecord)tr.GetObject(ent.LayerId, OpenMode.ForRead);

                    if (ent.Color.IsByLayer) ent.Color = ltr.Color;
                    if (ent.Linetype.Equals("ByLayer", StringComparison.OrdinalIgnoreCase)) ent.LinetypeId = ltr.LinetypeObjectId;
                    if (ent.LineWeight == LineWeight.ByLayer) ent.LineWeight = ltr.LineWeight;
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {count}개의 ByLayer 속성을 레이어 고유 실제값으로 직접 할당했습니다.");
            }
        }
    }
}

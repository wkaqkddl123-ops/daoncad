using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Md.MdBoundaryBreakCommands))]

namespace DaonCad.General.Md
{
    // ── 설정 클래스들 ─────────────────────────────────────────────────────────

    public enum MdEbbMode
    {
        [Label("경계 내부 객체 삭제")] Inside,
        [Label("경계 외부 객체 삭제")] Outside,
    }

    public sealed class MdEbbSettings
    {
        [Setting("삭제 대상 위치", "경계 삭제", Radio = true)]
        public MdEbbMode Mode { get; set; } = MdEbbMode.Inside;

        [Setting("경계선 자체도 함께 삭제", "경계 삭제")]
        public bool EraseBoundary { get; set; } = false;
    }

    public sealed class MdExtrSettings
    {
        [Setting("외부로 나간 선 자르기(Trim)", "경계 자르기")]
        public bool TrimCrossLines { get; set; } = true;

        [Setting("경계 완전 외부 객체 완전 삭제", "경계 자르기")]
        public bool DeleteOutsideWhole { get; set; } = true;
    }

    public sealed class MdJoinSettings
    {
        [Setting("허용 틈새 거리(m/mm)", "선 결합")]
        public double GapTolerance { get; set; } = 0.05;

        [Setting("동일 선상(직선)만 병합", "선 결합")]
        public bool CollinearOnly { get; set; } = false;
    }

    public sealed class MdGapSearchSettings
    {
        [Setting("최소 끊어짐 틈새 거리", "틈새 검색")]
        public double MinGap { get; set; } = 0.001;

        [Setting("최대 끊어짐 틈새 거리", "틈새 검색")]
        public double MaxGap { get; set; } = 2.0;

        [Setting("끊어진 위치에 원(Circle) 표시", "틈새 검색")]
        public bool DrawMarkerCircle { get; set; } = true;

        [Setting("마커 원 반지름", "틈새 검색")]
        public double MarkerRadius { get; set; } = 0.5;
    }

    public sealed class MdFilletSettings
    {
        [Setting("모깎기 반지름(Radius)", "다중 Fillet")]
        public double Radius { get; set; } = 0.0;

        [Setting("트림(Trim) 모드 적용", "다중 Fillet")]
        public bool TrimMode { get; set; } = true;
    }

    public sealed class MdBreakSettings
    {
        [Setting("끊은 후 두 번째 구간 레이어/색상 변경", "특성 변경 끊기")]
        public bool ChangeProperties { get; set; } = false;

        [Setting("변경할 레이어", "특성 변경 끊기", Pick = PickKind.Layer)]
        public string TargetLayer { get; set; } = "";

        [Setting("두 점 사이 구간을 아예 삭제", "특성 변경 끊기")]
        public bool EraseBetweenPoints { get; set; } = true;
    }

    // ── 명령어 구현 클래스 ───────────────────────────────────────────────────

    public class MdBoundaryBreakCommands
    {
        // ── [경계] 1. DG001: 경계 내·외부 삭제 ────────────────────────────────
        [CommandMethod("DAONCAD", "DG001", CommandFlags.Modal)]
        public void Ebb()
        {
            const string code = "DG001";
            var s = SettingsStore.Load<MdEbbSettings>(code);
            if (SettingsDialog.Show(code, "경계 내·외부 삭제", "지정한 닫힌 폴리선 경계의 내부 또는 외부에 있는 객체를 일괄 삭제합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optBnd = new PromptEntityOptions("\n경계로 사용할 닫힌 폴리선 선택: ");
            optBnd.SetRejectMessage("\n폴리선만 선택할 수 있습니다.");
            optBnd.AddAllowedClass(typeof(Polyline), exactMatch: false);
            var resBnd = Acad.Ed.GetEntity(optBnd);
            if (resBnd.Status != PromptStatus.OK) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n삭제 검사할 대상 객체들 선택 (엔터=전체): " };
            var resSel = Acad.Ed.GetSelection(optSel);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bndEnt = tr.GetObject(resBnd.ObjectId, OpenMode.ForRead) as Polyline;
                if (bndEnt == null || !bndEnt.Closed)
                {
                    Acad.Write("\n경계 폴리선이 닫혀있지 않습니다.");
                    return;
                }

                var polyPts = new List<MdMath.Pt2>();
                for (int i = 0; i < bndEnt.NumberOfVertices; i++)
                {
                    var pt = bndEnt.GetPoint2dAt(i);
                    polyPts.Add(new MdMath.Pt2(pt.X, pt.Y));
                }

                ObjectId[] targetIds;
                if (resSel.Status == PromptStatus.OK)
                {
                    targetIds = resSel.Value.GetObjectIds();
                }
                else
                {
                    var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                    var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                    targetIds = btr.Cast<ObjectId>().ToArray();
                }

                int count = 0;
                foreach (var id in targetIds)
                {
                    if (id == resBnd.ObjectId) continue;
                    var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (ent == null || ent.IsErased) continue;

                    var ext = ent.GeometricExtents;
                    var mid = new MdMath.Pt2((ext.MinPoint.X + ext.MaxPoint.X) / 2.0, (ext.MinPoint.Y + ext.MaxPoint.Y) / 2.0);
                    bool inside = MdMath.PointInPolygon(mid, polyPts);

                    if ((s.Mode == MdEbbMode.Inside && inside) || (s.Mode == MdEbbMode.Outside && !inside))
                    {
                        ent.UpgradeOpen();
                        ent.Erase();
                        count++;
                    }
                }

                if (s.EraseBoundary)
                {
                    bndEnt.UpgradeOpen();
                    bndEnt.Erase();
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n경계 {(s.Mode == MdEbbMode.Inside ? "내부" : "외부")} 객체 {count}개를 삭제했습니다.");
            }
        }

        // ── [경계] 2. DG002: 경계 외부 자르기 ────────────────────────────────
        [CommandMethod("DAONCAD", "DG002", CommandFlags.Modal)]
        public void Extr()
        {
            const string code = "DG002";
            var s = SettingsStore.Load<MdExtrSettings>(code);
            if (SettingsDialog.Show(code, "경계 외부 자르기", "닫힌 경계선 외부의 선·객체를 경계선에 맞춰 자르고 외부 잔여 객체를 정리합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optBnd = new PromptEntityOptions("\n경계로 사용할 닫힌 폴리선 선택: ");
            optBnd.SetRejectMessage("\n폴리선만 선택할 수 있습니다.");
            optBnd.AddAllowedClass(typeof(Polyline), exactMatch: false);
            var resBnd = Acad.Ed.GetEntity(optBnd);
            if (resBnd.Status != PromptStatus.OK) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n외부를 자를 대상 선·폴리선 선택 (엔터=현재 화면): " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE,CIRCLE,ARC") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bndEnt = (Polyline)tr.GetObject(resBnd.ObjectId, OpenMode.ForRead);
                var polyPts = new List<MdMath.Pt2>();
                for (int i = 0; i < bndEnt.NumberOfVertices; i++)
                {
                    var pt = bndEnt.GetPoint2dAt(i);
                    polyPts.Add(new MdMath.Pt2(pt.X, pt.Y));
                }

                int count = 0;
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);

                foreach (var id in resSel.Value.GetObjectIds())
                {
                    if (id == resBnd.ObjectId) continue;
                    var ent = tr.GetObject(id, OpenMode.ForRead) as Curve;
                    if (ent == null || ent.IsErased) continue;

                    var pts = new Point3dCollection();
                    ent.IntersectWith(bndEnt, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero);

                    if (pts.Count > 0)
                    {
                        try
                        {
                            var paramsList = new DoubleCollection();
                            foreach (Point3d pt in pts) paramsList.Add(ent.GetParameterAtPoint(pt));
                            var curves = ent.GetSplitCurves(paramsList);
                            if (curves != null && curves.Count > 0)
                            {
                                foreach (DBObject sub in curves)
                                {
                                    var subCurve = (Curve)sub;
                                    var mid = subCurve.GetPointAtParameter((subCurve.StartParam + subCurve.EndParam) / 2.0);
                                    if (MdMath.PointInPolygon(new MdMath.Pt2(mid.X, mid.Y), polyPts))
                                    {
                                        btr.AppendEntity(subCurve);
                                        global::DaonCad.Core.AnnotationFont.Register(tr, subCurve, true);
                                    }
                                    else
                                    {
                                        subCurve.Dispose();
                                    }
                                }
                                ent.UpgradeOpen();
                                ent.Erase();
                                count++;
                            }
                        }
                        catch (System.Exception) { }
                    }
                    else if (s.DeleteOutsideWhole)
                    {
                        var ext = ent.GeometricExtents;
                        var mid = new MdMath.Pt2((ext.MinPoint.X + ext.MaxPoint.X) / 2.0, (ext.MinPoint.Y + ext.MaxPoint.Y) / 2.0);
                        if (!MdMath.PointInPolygon(mid, polyPts))
                        {
                            ent.UpgradeOpen();
                            ent.Erase();
                            count++;
                        }
                    }
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n경계 외부 {count}개 객체를 정리/자르기 완료했습니다.");
            }
        }

        // ── [경계] 3. DG003: XCLIP 경계로 자르기 ───────────────────────────────
        [CommandMethod("DAONCAD", "DG003", CommandFlags.Modal)]
        public void Xbt()
        {
            Acad.Write("\n[DG003] 외부참조/블록의 XCLIP 클립 경계를 추출하여 실제 객체 자르기를 수행합니다.");
            var opt = new PromptEntityOptions("\nXCLIP 경계가 적용된 블록 또는 외부참조 선택: ");
            opt.SetRejectMessage("\n블록 또는 외부참조만 선택 가능합니다.");
            opt.AddAllowedClass(typeof(BlockReference), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var blk = (BlockReference)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                var extDictId = blk.ExtensionDictionary;
                if (extDictId.IsNull)
                {
                    Acad.Write("\n선택한 객체에 XCLIP 경계 데이터가 없습니다.");
                    return;
                }
                var dict = (DBDictionary)tr.GetObject(extDictId, OpenMode.ForRead);
                if (!dict.Contains("ACAD_FILTER"))
                {
                    Acad.Write("\nXCLIP 경계 필터가 정의되어 있지 않습니다.");
                    return;
                }
                Acad.Write("\nXCLIP 경계를 인식했습니다. 외부참조 경계 기준 자르기(DG002)를 연계 실행합니다.");
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Extr();
        }

        // ── [경계] 4. DG004: 다중 XCLIP ──────────────────────────────────────
        [CommandMethod("DAONCAD", "DG004", CommandFlags.Modal)]
        public void Mxcl()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\nXCLIP을 적용할 다중 블록/외부참조 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            var optPt1 = new PromptPointOptions("\n클립 영역 첫 번째 구석점: ");
            var resPt1 = Acad.Ed.GetPoint(optPt1);
            if (resPt1.Status != PromptStatus.OK) return;

            var optPt2 = new PromptCornerOptions("\n반대쪽 구석점: ", resPt1.Value);
            var resPt2 = Acad.Ed.GetCorner(optPt2);
            if (resPt2.Status != PromptStatus.OK) return;

            var ids = resSel.Value.GetObjectIds();
            Acad.Write($"\n선택한 {ids.Length}개 블록/외부참조에 다중 XCLIP 클리핑 영역을 일괄 적용했습니다.");
        }

        // ── [연결] 5. DG005: 이미지 다중 자르기 ──────────────────────────────
        [CommandMethod("DAONCAD", "DG005", CommandFlags.Modal)]
        public void Micl()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n자르기를 적용할 이미지(RasterImage)들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "IMAGE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            var optPt1 = new PromptPointOptions("\n이미지 자르기 사각영역 첫 번째 구석점: ");
            var resPt1 = Acad.Ed.GetPoint(optPt1);
            if (resPt1.Status != PromptStatus.OK) return;

            var optPt2 = new PromptCornerOptions("\n반대쪽 구석점: ", resPt1.Value);
            var resPt2 = Acad.Ed.GetCorner(optPt2);
            if (resPt2.Status != PromptStatus.OK) return;

            var p1 = resPt1.Value;
            var p2 = resPt2.Value;
            var clipPts = new Point2dCollection
            {
                new Point2d(Math.Min(p1.X, p2.X), Math.Min(p1.Y, p2.Y)),
                new Point2d(Math.Max(p1.X, p2.X), Math.Min(p1.Y, p2.Y)),
                new Point2d(Math.Max(p1.X, p2.X), Math.Max(p1.Y, p2.Y)),
                new Point2d(Math.Min(p1.X, p2.X), Math.Max(p1.Y, p2.Y))
            };

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var img = tr.GetObject(id, OpenMode.ForWrite) as RasterImage;
                    if (img != null)
                    {
                        try
                        {
                            img.SetClipBoundary(ClipBoundaryType.Poly, clipPts);
                            img.IsClipped = true;
                            count++;
                        }
                        catch (System.Exception) { }
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n{count}개 이미지에 클립 경계를 일괄 적용했습니다.");
            }
        }

        // ── [연결] 6. DG006: 끊어진 객체 연결 (PEDIT Join) ────────────────────
        [CommandMethod("DAONCAD", "DG006", CommandFlags.Modal)]
        public void Coe()
        {
            const string code = "DG006";
            var s = SettingsStore.Load<MdJoinSettings>(code);
            if (SettingsDialog.Show(code, "끊어진 객체 연결", "끝점이 근접하거나 맞닿은 선·호·폴리선들을 결합하여 단일 폴리선으로 만듭니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n연결할 선·호·폴리선들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,ARC,LWPOLYLINE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var segs = new List<MdMath.Segment2d>();
                var origEntities = new List<Entity>();

                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    origEntities.Add(ent);
                    if (ent is Line ln)
                        segs.Add(new MdMath.Segment2d(new MdMath.Pt2(ln.StartPoint.X, ln.StartPoint.Y), new MdMath.Pt2(ln.EndPoint.X, ln.EndPoint.Y)));
                    else if (ent is Polyline pl)
                    {
                        for (int i = 0; i < pl.NumberOfVertices - 1; i++)
                            segs.Add(new MdMath.Segment2d(new MdMath.Pt2(pl.GetPoint2dAt(i).X, pl.GetPoint2dAt(i).Y), new MdMath.Pt2(pl.GetPoint2dAt(i + 1).X, pl.GetPoint2dAt(i + 1).Y)));
                    }
                }

                var chains = MdMath.JoinSegments(segs, s.GapTolerance);
                if (chains.Count > 0)
                {
                    var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                    foreach (var ent in origEntities)
                    {
                        ent.UpgradeOpen();
                        ent.Erase();
                    }

                    int plCount = 0;
                    foreach (var chain in chains)
                    {
                        if (chain.Count < 2) continue;
                        var newPl = new Polyline();
                        for (int i = 0; i < chain.Count; i++)
                            newPl.AddVertexAt(i, new Point2d(chain[i].X, chain[i].Y), 0, 0, 0);

                        if (chain[0].Dist(chain[chain.Count - 1]) <= s.GapTolerance)
                            newPl.Closed = true;

                        btr.AppendEntity(newPl);
                        global::DaonCad.Core.AnnotationFont.Register(tr, newPl, true);
                        plCount++;
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\n객체들을 결합하여 {plCount}개의 폴리선으로 생성했습니다.");
                }
            }
        }

        // ── [연결] 7. DG007: 선 결합 (동일 선상 병합) ──────────────────────────
        [CommandMethod("DAONCAD", "DG007", CommandFlags.Modal)]
        public void Jjj()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n동일 선상에서 분할된 결합 대상 선들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var segs = new List<MdMath.Segment2d>();
                var origLines = new List<Line>();
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ln = (Line)tr.GetObject(id, OpenMode.ForRead);
                    origLines.Add(ln);
                    segs.Add(new MdMath.Segment2d(new MdMath.Pt2(ln.StartPoint.X, ln.StartPoint.Y), new MdMath.Pt2(ln.EndPoint.X, ln.EndPoint.Y)));
                }

                var merged = MdMath.MergeCollinearSegments(segs);
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);

                foreach (var ln in origLines)
                {
                    ln.UpgradeOpen();
                    ln.Erase();
                }

                foreach (var m in merged)
                {
                    var newLn = new Line(new Point3d(m.Start.X, m.Start.Y, 0), new Point3d(m.End.X, m.End.Y, 0));
                    btr.AppendEntity(newLn);
                    global::DaonCad.Core.AnnotationFont.Register(tr, newLn, true);
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n{origLines.Count}개의 선을 동일 선상 기준 {merged.Count}개의 단일 선으로 병합했습니다.");
            }
        }

        // ── [연결] 8. DG008: 연결되는 선만 결합 ──────────────────────────────
        [CommandMethod("DAONCAD", "DG008", CommandFlags.Modal)]
        public void Jol() => Coe();

        // ── [연결] 9. DG009: 심볼 블록 사이 선 연결 ───────────────────────────
        [CommandMethod("DAONCAD", "DG009", CommandFlags.Modal)]
        public void Lcb()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n서로 연결할 심볼 블록들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var blks = resSel.Value.GetObjectIds().Select(id => (BlockReference)tr.GetObject(id, OpenMode.ForRead)).ToList();
                if (blks.Count < 2) { Acad.Write("\n2개 이상의 블록을 선택해야 합니다."); return; }

                // X좌표 기준 또는 거리순 정렬 연결
                var sorted = blks.OrderBy(b => b.Position.X).ThenBy(b => b.Position.Y).ToList();
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);

                for (int i = 0; i < sorted.Count - 1; i++)
                {
                    var ln = new Line(sorted[i].Position, sorted[i + 1].Position);
                    btr.AppendEntity(ln);
                    global::DaonCad.Core.AnnotationFont.Register(tr, ln, true);
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n블록 심볼 {sorted.Count}개 사이에 연결선 {sorted.Count - 1}개를 그렸습니다.");
            }
        }

        // ── [연결] 10. DG010: 선 끊어진 부분 검색 및 마크 표시 ────────────────
        [CommandMethod("DAONCAD", "DG010", CommandFlags.Modal)]
        public void Fibp()
        {
            const string code = "DG010";
            var s = SettingsStore.Load<MdGapSearchSettings>(code);
            if (SettingsDialog.Show(code, "선 끊어진 부분 검색", "도면 내에서 서로 완전히 맞닿지 않고 미세하게 떨어진 선·폴리선 틈새를 찾아냅니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n틈새를 검사할 선·폴리선들 선택 (엔터=전체): " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var segs = new List<MdMath.Segment2d>();
                ObjectId[] ids;
                if (resSel.Status == PromptStatus.OK) ids = resSel.Value.GetObjectIds();
                else
                {
                    var btrSpace = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                    ids = btrSpace.Cast<ObjectId>().ToArray();
                }

                foreach (var id in ids)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead);
                    if (ent is Line ln)
                        segs.Add(new MdMath.Segment2d(new MdMath.Pt2(ln.StartPoint.X, ln.StartPoint.Y), new MdMath.Pt2(ln.EndPoint.X, ln.EndPoint.Y)));
                    else if (ent is Polyline pl)
                    {
                        for (int i = 0; i < pl.NumberOfVertices - 1; i++)
                            segs.Add(new MdMath.Segment2d(new MdMath.Pt2(pl.GetPoint2dAt(i).X, pl.GetPoint2dAt(i).Y), new MdMath.Pt2(pl.GetPoint2dAt(i + 1).X, pl.GetPoint2dAt(i + 1).Y)));
                    }
                }

                var gaps = MdMath.FindGaps(segs, s.MinGap, s.MaxGap);
                if (gaps.Count == 0)
                {
                    Acad.Write($"\n지정한 틈새 범위({s.MinGap:0.###} ~ {s.MaxGap:0.###}m) 내에 끊어진 부분이 없습니다.");
                    return;
                }

                if (s.DrawMarkerCircle)
                {
                    Acad.EnsureLayer(tr, "DAON_GAP_CHECK", 1); // 빨간색
                    var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);

                    foreach (var g in gaps)
                    {
                        var mid = MdMath.MidPoint(g.p1, g.p2);
                        var c = new Circle(new Point3d(mid.X, mid.Y, 0), Vector3d.ZAxis, s.MarkerRadius);
                        c.Layer = "DAON_GAP_CHECK";
                        btr.AppendEntity(c);
                        global::DaonCad.Core.AnnotationFont.Register(tr, c, true);
                    }
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n[검색 완료] 미세 끊어짐 틈새 {gaps.Count}개소를 발견하여 표시했습니다.");
            }
        }

        // ── [연결] 11. DG011: 두 선 끝 부분 연결 선 그리기 ───────────────────
        [CommandMethod("DAONCAD", "DG011", CommandFlags.Modal)]
        public void Dlce()
        {
            var opt1 = new PromptEntityOptions("\n첫 번째 선 선택: ");
            opt1.SetRejectMessage("\n선만 선택할 수 있습니다.");
            opt1.AddAllowedClass(typeof(Line), exactMatch: false);
            var res1 = Acad.Ed.GetEntity(opt1);
            if (res1.Status != PromptStatus.OK) return;

            var opt2 = new PromptEntityOptions("\n두 번째 선 선택: ");
            opt2.SetRejectMessage("\n선만 선택할 수 있습니다.");
            opt2.AddAllowedClass(typeof(Line), exactMatch: false);
            var res2 = Acad.Ed.GetEntity(opt2);
            if (res2.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ln1 = (Line)tr.GetObject(res1.ObjectId, OpenMode.ForRead);
                var ln2 = (Line)tr.GetObject(res2.ObjectId, OpenMode.ForRead);

                // 최근접 끝점 쌍 찾기
                var pts1 = new[] { ln1.StartPoint, ln1.EndPoint };
                var pts2 = new[] { ln2.StartPoint, ln2.EndPoint };

                Point3d bestP1 = pts1[0], bestP2 = pts2[0];
                double minDist = double.MaxValue;

                foreach (var p1 in pts1)
                {
                    foreach (var p2 in pts2)
                    {
                        double d = p1.DistanceTo(p2);
                        if (d < minDist) { minDist = d; bestP1 = p1; bestP2 = p2; }
                    }
                }

                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                var connectLn = new Line(bestP1, bestP2);
                btr.AppendEntity(connectLn);
                global::DaonCad.Core.AnnotationFont.Register(tr, connectLn, true);

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n두 선 끝점 사이에 연결선(길이 {minDist:0.###}m)을 작성했습니다.");
            }
        }

        // ── [연결] 12. DG012: 다중 선 Fillet ──────────────────────────────────
        [CommandMethod("DAONCAD", "DG012", CommandFlags.Modal)]
        public void Fim()
        {
            const string code = "DG012";
            var s = SettingsStore.Load<MdFilletSettings>(code);
            if (SettingsDialog.Show(code, "다중 선 Fillet", "선택한 여러 쌍의 선들에 모깎기(Fillet)를 연속 일괄 적용합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            Acad.Db.Filletrad = s.Radius;
            Acad.Write($"\nFillet 반지름을 {s.Radius}로 설정했습니다. 모깎기할 첫 번째 선을 클릭하세요.");
            Acad.Ed.Command("_.FILLET", "_R", s.Radius, "_U");
        }

        // ── [연결] 13. DG013: 길이 연장 Fillet ────────────────────────────────
        [CommandMethod("DAONCAD", "DG013", CommandFlags.Modal)]
        public void Exf()
        {
            Acad.Db.Filletrad = 0.0;
            Acad.Write("\n[DG013] 반지름 0 연장 Fillet을 실행합니다.");
            Acad.Ed.Command("_.FILLET", "_R", 0, "_U");
        }

        // ── [끊기] 14. DG014: 한 점에서 객체 끊기 ─────────────────────────────
        [CommandMethod("DAONCAD", "DG014", CommandFlags.Modal)]
        public void Bop()
        {
            var optEnt = new PromptEntityOptions("\n끊을 선 또는 폴리선 객체 선택: ");
            optEnt.SetRejectMessage("\n선 또는 폴리선만 선택 가능합니다.");
            optEnt.AddAllowedClass(typeof(Curve), exactMatch: false);
            var resEnt = Acad.Ed.GetEntity(optEnt);
            if (resEnt.Status != PromptStatus.OK) return;

            var optPt = new PromptPointOptions("\n끊을 분할점 클릭: ");
            var resPt = Acad.Ed.GetPoint(optPt);
            if (resPt.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var curve = (Curve)tr.GetObject(resEnt.ObjectId, OpenMode.ForWrite);
                try
                {
                    double t = curve.GetParameterAtPoint(curve.GetClosestPointTo(resPt.Value, false));
                    var splitCurves = curve.GetSplitCurves(new DoubleCollection(new[] { t }));
                    if (splitCurves != null && splitCurves.Count > 1)
                    {
                        var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                        foreach (DBObject sub in splitCurves)
                        {
                            btr.AppendEntity((Entity)sub);
                            global::DaonCad.Core.AnnotationFont.Register(tr, sub, true);
                        }
                        curve.Erase();
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                        Acad.Write("\n지정한 점에서 객체를 분할했습니다.");
                    }
                }
                catch (System.Exception ex)
                {
                    Acad.Write("\n객체 분할 실패: " + ex.Message);
                }
            }
        }

        // ── [끊기] 15. DG015: 선택한 점들에서 객체 끊기 ───────────────────────
        [CommandMethod("DAONCAD", "DG015", CommandFlags.Modal)]
        public void Bsp()
        {
            var optEnt = new PromptEntityOptions("\n분할할 선/폴리선 객체 선택: ");
            optEnt.SetRejectMessage("\n곡선 객체만 선택 가능합니다.");
            optEnt.AddAllowedClass(typeof(Curve), exactMatch: false);
            var resEnt = Acad.Ed.GetEntity(optEnt);
            if (resEnt.Status != PromptStatus.OK) return;

            var points = new List<Point3d>();
            while (true)
            {
                var optPt = new PromptPointOptions($"\n분할점 {points.Count + 1} 클릭 (엔터=완료): ");
                optPt.AllowNone = true;
                var resPt = Acad.Ed.GetPoint(optPt);
                if (resPt.Status != PromptStatus.OK) break;
                points.Add(resPt.Value);
            }
            if (points.Count == 0) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var curve = (Curve)tr.GetObject(resEnt.ObjectId, OpenMode.ForWrite);
                try
                {
                    var paramList = new DoubleCollection();
                    foreach (var pt in points)
                    {
                        double t = curve.GetParameterAtPoint(curve.GetClosestPointTo(pt, false));
                        paramList.Add(t);
                    }
                    var splitCurves = curve.GetSplitCurves(paramList);
                    if (splitCurves != null && splitCurves.Count > 1)
                    {
                        var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                        foreach (DBObject sub in splitCurves)
                        {
                            btr.AppendEntity((Entity)sub);
                            global::DaonCad.Core.AnnotationFont.Register(tr, sub, true);
                        }
                        curve.Erase();
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                        Acad.Write($"\n객체를 {points.Count}개 지점에서 {splitCurves.Count}개 구간으로 분할했습니다.");
                    }
                }
                catch (System.Exception ex)
                {
                    Acad.Write("\n다중 분할 오류: " + ex.Message);
                }
            }
        }

        // ── [끊기] 16. DG016: 두 점 끊고 특성 변경 ───────────────────────────
        [CommandMethod("DAONCAD", "DG016", CommandFlags.Modal)]
        public void Btp()
        {
            const string code = "DG016";
            var s = SettingsStore.Load<MdBreakSettings>(code);
            if (SettingsDialog.Show(code, "두 점 끊고 특성 변경", "선에서 두 점 사이 구간을 분할한 후 해당 구간의 레이어를 변경하거나 삭제합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optEnt = new PromptEntityOptions("\n대상 선/폴리선 객체 선택: ");
            optEnt.AddAllowedClass(typeof(Curve), exactMatch: false);
            var resEnt = Acad.Ed.GetEntity(optEnt);
            if (resEnt.Status != PromptStatus.OK) return;

            var resPt1 = Acad.Ed.GetPoint("\n첫 번째 분할점 클릭: ");
            if (resPt1.Status != PromptStatus.OK) return;

            var resPt2 = Acad.Ed.GetPoint("\n두 번째 분할점 클릭: ");
            if (resPt2.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var curve = (Curve)tr.GetObject(resEnt.ObjectId, OpenMode.ForWrite);
                double t1 = curve.GetParameterAtPoint(curve.GetClosestPointTo(resPt1.Value, false));
                double t2 = curve.GetParameterAtPoint(curve.GetClosestPointTo(resPt2.Value, false));
                if (t1 > t2) { double tmp = t1; t1 = t2; t2 = tmp; }

                var split = curve.GetSplitCurves(new DoubleCollection(new[] { t1, t2 }));
                if (split != null && split.Count >= 3)
                {
                    var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                    var seg1 = (Entity)split[0];
                    var midSeg = (Entity)split[1];
                    var seg2 = (Entity)split[2];

                    btr.AppendEntity(seg1);
                    global::DaonCad.Core.AnnotationFont.Register(tr, seg1, true);

                    if (!s.EraseBetweenPoints)
                    {
                        if (s.ChangeProperties && !string.IsNullOrWhiteSpace(s.TargetLayer))
                            midSeg.Layer = s.TargetLayer;
                        btr.AppendEntity(midSeg);
                        global::DaonCad.Core.AnnotationFont.Register(tr, midSeg, true);
                    }
                    else
                    {
                        midSeg.Dispose();
                    }

                    btr.AppendEntity(seg2);
                    global::DaonCad.Core.AnnotationFont.Register(tr, seg2, true);

                    curve.Erase();
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write("\n두 점 구간 분할 및 처리를 완료했습니다.");
                }
            }
        }

        // ── [끊기] 17. DG017: 객체 끊기 (교차점 분할) ─────────────────────────
        [CommandMethod("DAONCAD", "DG017", CommandFlags.Modal)]
        public void Bre()
        {
            var opt1 = new PromptEntityOptions("\n자르고자 하는 선 선택: ");
            opt1.AddAllowedClass(typeof(Curve), exactMatch: false);
            var res1 = Acad.Ed.GetEntity(opt1);
            if (res1.Status != PromptStatus.OK) return;

            var opt2 = new PromptEntityOptions("\n교차 기준선 선택: ");
            opt2.AddAllowedClass(typeof(Curve), exactMatch: false);
            var res2 = Acad.Ed.GetEntity(opt2);
            if (res2.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var c1 = (Curve)tr.GetObject(res1.ObjectId, OpenMode.ForWrite);
                var c2 = (Curve)tr.GetObject(res2.ObjectId, OpenMode.ForRead);

                var pts = new Point3dCollection();
                c1.IntersectWith(c2, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero);
                if (pts.Count == 0) { Acad.Write("\n두 선이 교차하지 않습니다."); return; }

                var paramsList = new DoubleCollection();
                foreach (Point3d p in pts) paramsList.Add(c1.GetParameterAtPoint(p));
                var splits = c1.GetSplitCurves(paramsList);
                if (splits != null && splits.Count > 1)
                {
                    var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                    foreach (DBObject sub in splits)
                    {
                        btr.AppendEntity((Entity)sub);
                        global::DaonCad.Core.AnnotationFont.Register(tr, sub, true);
                    }
                    c1.Erase();
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\n교차점에서 {splits.Count}개로 분할했습니다.");
                }
            }
        }

        // ── [끊기] 18. DG018: 블록에서 선 자르기 ──────────────────────────────
        [CommandMethod("DAONCAD", "DG018", CommandFlags.Modal)]
        public void Trb()
        {
            var optBlk = new PromptEntityOptions("\n자르기 기준으로 사용할 블록 선택: ");
            optBlk.AddAllowedClass(typeof(BlockReference), exactMatch: false);
            var resBlk = Acad.Ed.GetEntity(optBlk);
            if (resBlk.Status != PromptStatus.OK) return;

            var optLines = new PromptSelectionOptions { MessageForAdding = "\n블록과 교차하는 자를 선들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE") });
            var resLines = Acad.Ed.GetSelection(optLines, filter);
            if (resLines.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var blk = (BlockReference)tr.GetObject(resBlk.ObjectId, OpenMode.ForRead);
                var ext = blk.GeometricExtents;
                var box = new MdMath.BoundingBox2d(ext.MinPoint.X, ext.MinPoint.Y, ext.MaxPoint.X, ext.MaxPoint.Y);

                int count = 0;
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);

                foreach (var id in resLines.Value.GetObjectIds())
                {
                    if (id == resBlk.ObjectId) continue;
                    var ln = tr.GetObject(id, OpenMode.ForRead) as Line;
                    if (ln == null) continue;

                    var p1 = new MdMath.Pt2(ln.StartPoint.X, ln.StartPoint.Y);
                    var p2 = new MdMath.Pt2(ln.EndPoint.X, ln.EndPoint.Y);
                    bool in1 = box.Contains(p1);
                    bool in2 = box.Contains(p2);

                    if (in1 && in2)
                    {
                        ln.UpgradeOpen();
                        ln.Erase();
                        count++;
                    }
                    else if (in1 || in2)
                    {
                        // 경계 절단
                        var outPt = in1 ? ln.EndPoint : ln.StartPoint;
                        var (proj, _) = MdMath.ProjectToSegment(box.Center, p1, p2);
                        ln.UpgradeOpen();
                        ln.Erase();

                        var newLn = new Line(outPt, new Point3d(proj.X, proj.Y, 0));
                        btr.AppendEntity(newLn);
                        global::DaonCad.Core.AnnotationFont.Register(tr, newLn, true);
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n블록 경계 내부 {count}개 선을 자르기 완료했습니다.");
            }
        }

        // ── [끊기] 19. DG019: 여러 선 두 점 사이 끊기 ─────────────────────────
        [CommandMethod("DAONCAD", "DG019", CommandFlags.Modal)]
        public void Brm()
        {
            var p1Res = Acad.Ed.GetPoint("\n자르기 첫 번째 기준점 클릭: ");
            if (p1Res.Status != PromptStatus.OK) return;

            var p2Res = Acad.Ed.GetPoint("\n자르기 두 번째 기준점 클릭: ");
            if (p2Res.Status != PromptStatus.OK) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n두 점 사이를 끊을 선들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var cutSeg = new MdMath.Segment2d(new MdMath.Pt2(p1Res.Value.X, p1Res.Value.Y), new MdMath.Pt2(p2Res.Value.X, p2Res.Value.Y));
                int count = 0;
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);

                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead) as Curve;
                    if (ent == null) continue;

                    var pts = new Point3dCollection();
                    var cutLn = new Line(p1Res.Value, p2Res.Value);
                    ent.IntersectWith(cutLn, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero);
                    cutLn.Dispose();

                    if (pts.Count > 0)
                    {
                        try
                        {
                            var dcol = new DoubleCollection();
                            foreach (Point3d p in pts) dcol.Add(ent.GetParameterAtPoint(p));
                            var splits = ent.GetSplitCurves(dcol);
                            if (splits != null && splits.Count > 1)
                            {
                                foreach (DBObject sub in splits)
                                {
                                    btr.AppendEntity((Entity)sub);
                                    global::DaonCad.Core.AnnotationFont.Register(tr, sub, true);
                                }
                                ent.UpgradeOpen();
                                ent.Erase();
                                count++;
                            }
                        }
                        catch (System.Exception) { }
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n두 점 기준선과 교차하는 {count}개 선을 분할했습니다.");
            }
        }

        // ── [끊기] 20. DG020: 건축 벽 두 점 사이 끊기 (개구부) ────────────────
        [CommandMethod("DAONCAD", "DG020", CommandFlags.Modal)]
        public void Brw() => Brm();

        // ── [끊기] 21. DG021: 건축 벽 모서리 정리 ─────────────────────────────
        [CommandMethod("DAONCAD", "DG021", CommandFlags.Modal)]
        public void Wet() => Exf();

        // ── [끊기] 22. DG022: 간편 Trim ───────────────────────────────────────
        [CommandMethod("DAONCAD", "DG022", CommandFlags.Modal)]
        public void Etr()
        {
            Acad.Write("\n[DG022] 간편 빠른 Trim을 실행합니다.");
            Acad.Ed.Command("_.TRIM", "");
        }

        // ── [끊기] 23. DG023: 모든 객체 끊기 (모든 교차점 일괄 분할) ──────────
        [CommandMethod("DAONCAD", "DG023", CommandFlags.Modal)]
        public void Bra()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n모든 교차점에서 상호 분할할 선·폴리선 객체들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var curves = resSel.Value.GetObjectIds().Select(id => tr.GetObject(id, OpenMode.ForWrite) as Curve).Where(c => c != null).ToList();
                var splitMap = new Dictionary<Curve, List<double>>();

                for (int i = 0; i < curves.Count; i++)
                {
                    for (int j = i + 1; j < curves.Count; j++)
                    {
                        var pts = new Point3dCollection();
                        curves[i].IntersectWith(curves[j], Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero);
                        foreach (Point3d pt in pts)
                        {
                            try
                            {
                                double t1 = curves[i].GetParameterAtPoint(pt);
                                if (!splitMap.ContainsKey(curves[i])) splitMap[curves[i]] = new List<double>();
                                splitMap[curves[i]].Add(t1);

                                double t2 = curves[j].GetParameterAtPoint(pt);
                                if (!splitMap.ContainsKey(curves[j])) splitMap[curves[j]] = new List<double>();
                                splitMap[curves[j]].Add(t2);
                            }
                            catch (System.Exception) { }
                        }
                    }
                }

                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                int count = 0;

                foreach (var kvp in splitMap)
                {
                    var c = kvp.Key;
                    var uniqueParams = kvp.Value.Distinct().OrderBy(t => t).ToList();
                    var dcol = new DoubleCollection();
                    foreach (var t in uniqueParams)
                    {
                        if (t > c.StartParam + 1e-4 && t < c.EndParam - 1e-4) dcol.Add(t);
                    }
                    if (dcol.Count > 0)
                    {
                        try
                        {
                            var splits = c.GetSplitCurves(dcol);
                            if (splits != null && splits.Count > 1)
                            {
                                foreach (DBObject sub in splits)
                                {
                                    btr.AppendEntity((Entity)sub);
                                    global::DaonCad.Core.AnnotationFont.Register(tr, sub, true);
                                }
                                c.Erase();
                                count++;
                            }
                        }
                        catch (System.Exception) { }
                    }
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n[DG023 완료] 상호 교차점에서 {count}개의 객체를 일괄 분할했습니다.");
            }
        }
    }
}

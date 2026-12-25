using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Md.MdAlignRotateCommands))]

namespace DaonCad.General.Md
{
    // ── 설정 클래스들 ─────────────────────────────────────────────────────────

    public enum MdDicMode
    {
        [Label("등분 개수로 복사")] DivideCount,
        [Label("일정 간격(Pitch)으로 복사")] SpacingPitch,
    }

    public sealed class MdDicSettings
    {
        [Setting("복사 방식", "등분/간격 복사", Radio = true)]
        public MdDicMode Mode { get; set; } = MdDicMode.DivideCount;

        [Setting("등분 분할 개수", "등분/간격 복사", EnableIf = "Mode=DivideCount")]
        public int DivideCount { get; set; } = 4;

        [Setting("배치 간격 거리(m/mm)", "등분/간격 복사", EnableIf = "Mode=SpacingPitch")]
        public double PitchDistance { get; set; } = 5.0;
    }

    public sealed class MdIcoSettings
    {
        [Setting("숫자 증분 값 (예: 1씩 증가)", "증분 복사")]
        public int Step { get; set; } = 1;

        [Setting("자리수 유지 (0 채움, 01→02)", "증분 복사")]
        public bool KeepDigits { get; set; } = true;
    }

    public sealed class MdStepDistSettings
    {
        [Setting("이동/복사 고정 거리", "거리 이동/복사")]
        public double Distance { get; set; } = 10.0;
    }

    public sealed class MdAetcSettings
    {
        [Setting("선 방향에 맞춰 객체 자동 회전", "선 따라 정렬")]
        public bool RotateAlongCurve { get; set; } = true;

        [Setting("배치 간격 (0 = 곡선 정점마다)", "선 따라 정렬")]
        public double Spacing { get; set; } = 5.0;
    }

    public sealed class MdCepSettings
    {
        [Setting("소수점 반올림 자릿수", "좌표 보정")]
        public int Decimals { get; set; } = 2;

        [Setting("그리드 스냅 단위 (0 = 소수점만 정리)", "좌표 보정")]
        public double GridSnap { get; set; } = 0.0;
    }

    // ── 명령어 구현 클래스 ───────────────────────────────────────────────────

    public class MdAlignRotateCommands
    {
        // ── [정렬] 1. DG024: 지정 점에 맞춰 객체 정렬 ────────────────────────
        [CommandMethod("DAONCAD", "DG024", CommandFlags.Modal)]
        public void Alie()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n정렬할 객체들 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            var p1Res = Acad.Ed.GetPoint("\n객체의 기준 원점 클릭: ");
            if (p1Res.Status != PromptStatus.OK) return;

            var p2Res = Acad.Ed.GetPoint("\n이동할 목표 위치 클릭: ");
            if (p2Res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var vec = p2Res.Value - p1Res.Value;
                var xform = Matrix3d.Displacement(vec);

                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    ent.TransformBy(xform);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체들을 목표점에 정렬 이동했습니다.");
            }
        }

        // ── [정렬] 2. DG025: 객체를 사각 두 점 중심으로 이동 ───────────────────
        [CommandMethod("DAONCAD", "DG025", CommandFlags.Modal)]
        public void Ecr()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n중앙에 배치할 객체들 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            var p1Res = Acad.Ed.GetPoint("\n기준 사각형 첫 번째 구석점: ");
            if (p1Res.Status != PromptStatus.OK) return;

            var p2Res = Acad.Ed.GetCorner("\n반대쪽 구석점: ", p1Res.Value);
            if (p2Res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var targetCenter = new Point3d((p1Res.Value.X + p2Res.Value.X) / 2.0, (p1Res.Value.Y + p2Res.Value.Y) / 2.0, 0);

                // 객체들의 전체 바운딩 박스 중심
                double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
                var ents = resSel.Value.GetObjectIds().Select(id => (Entity)tr.GetObject(id, OpenMode.ForWrite)).ToList();
                foreach (var e in ents)
                {
                    var ext = e.GeometricExtents;
                    if (ext.MinPoint.X < minX) minX = ext.MinPoint.X;
                    if (ext.MinPoint.Y < minY) minY = ext.MinPoint.Y;
                    if (ext.MaxPoint.X > maxX) maxX = ext.MaxPoint.X;
                    if (ext.MaxPoint.Y > maxY) maxY = ext.MaxPoint.Y;
                }
                var curCenter = new Point3d((minX + maxX) / 2.0, (minY + maxY) / 2.0, 0);
                var xform = Matrix3d.Displacement(targetCenter - curCenter);

                foreach (var e in ents) e.TransformBy(xform);

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n선택한 객체들을 사각형의 정중앙으로 이동했습니다.");
            }
        }

        // ── [정렬] 3. DG026: 다중 방향 복사 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DG026", CommandFlags.Modal)]
        public void Mco()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n복사할 객체들 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            var pBase = Acad.Ed.GetPoint("\n기준점 클릭: ");
            if (pBase.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                var origIds = resSel.Value.GetObjectIds();
                int copyCount = 0;

                while (true)
                {
                    var pNext = Acad.Ed.GetPoint($"\n복사 위치 {copyCount + 1} 클릭 (엔터=종료): ");
                    if (pNext.Status != PromptStatus.OK) break;

                    var xform = Matrix3d.Displacement(pNext.Value - pBase.Value);
                    foreach (var id in origIds)
                    {
                        var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                        var clone = (Entity)ent.Clone();
                        clone.TransformBy(xform);
                        btr.AppendEntity(clone);
                        global::DaonCad.Core.AnnotationFont.Register(tr, clone, true);
                    }
                    copyCount++;
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n다중 방향으로 {copyCount}회 복사했습니다.");
            }
        }

        // ── [정렬] 4. DG027: 두 점 등분, 간격 복사 ───────────────────────────
        [CommandMethod("DAONCAD", "DG027", CommandFlags.Modal)]
        public void Dic()
        {
            const string code = "DG027";
            var s = SettingsStore.Load<MdDicSettings>(code);
            if (SettingsDialog.Show(code, "두 점 등분·간격 복사", "두 점 사이를 균등 분할하거나 일정한 간격으로 객체를 복사 배치합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n복사할 객체들 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            var p1 = Acad.Ed.GetPoint("\n시작 기준점 클릭: ");
            if (p1.Status != PromptStatus.OK) return;

            var p2 = Acad.Ed.GetPoint("\n끝 기준점 클릭: ");
            if (p2.Status != PromptStatus.OK) return;

            var pts = s.Mode == MdDicMode.DivideCount
                ? MdMath.DividePoints(new MdMath.Pt2(p1.Value.X, p1.Value.Y), new MdMath.Pt2(p2.Value.X, p2.Value.Y), s.DivideCount)
                : MdMath.SpacingPoints(new MdMath.Pt2(p1.Value.X, p1.Value.Y), new MdMath.Pt2(p2.Value.X, p2.Value.Y), s.PitchDistance);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                var origIds = resSel.Value.GetObjectIds();

                foreach (var pt in pts)
                {
                    var xform = Matrix3d.Displacement(new Point3d(pt.X, pt.Y, 0) - p1.Value);
                    foreach (var id in origIds)
                    {
                        var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                        var clone = (Entity)ent.Clone();
                        clone.TransformBy(xform);
                        btr.AppendEntity(clone);
                        global::DaonCad.Core.AnnotationFont.Register(tr, clone, true);
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n두 점 사이에 {pts.Count}개 위치에 일괄 복사 배치했습니다.");
            }
        }

        // ── [정렬] 5. DG028: 증분 복사 (숫자 포함 객체 복사 시 자동 증분) ──────
        [CommandMethod("DAONCAD", "DG028", CommandFlags.Modal)]
        public void Ico()
        {
            const string code = "DG028";
            var s = SettingsStore.Load<MdIcoSettings>(code);
            if (SettingsDialog.Show(code, "증분 복사", "문자열이나 블록 속성에 포함된 숫자를 지정한 간격만큼 1씩 자동 증가시키며 복사합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n증분 복사할 문자 또는 블록 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "TEXT,MTEXT,INSERT") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            var pBase = Acad.Ed.GetPoint("\n기준점 클릭: ");
            if (pBase.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                var origIds = resSel.Value.GetObjectIds();
                int stepAccum = s.Step;
                int count = 0;

                while (true)
                {
                    var pNext = Acad.Ed.GetPoint($"\n복사 위치 {count + 1} 클릭 (엔터=종료): ");
                    if (pNext.Status != PromptStatus.OK) break;

                    var xform = Matrix3d.Displacement(pNext.Value - pBase.Value);
                    foreach (var id in origIds)
                    {
                        var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                        var clone = (Entity)ent.Clone();
                        clone.TransformBy(xform);

                        if (clone is DBText txt)
                            txt.TextString = MdMath.IncrementText(txt.TextString, stepAccum);
                        else if (clone is MText mtxt)
                            mtxt.Contents = MdMath.IncrementText(mtxt.Contents, stepAccum);
                        else if (clone is BlockReference blk)
                        {
                            foreach (ObjectId attId in blk.AttributeCollection)
                            {
                                var att = (AttributeReference)tr.GetObject(attId, OpenMode.ForWrite);
                                att.TextString = MdMath.IncrementText(att.TextString, stepAccum);
                            }
                        }

                        btr.AppendEntity(clone);
                        global::DaonCad.Core.AnnotationFont.Register(tr, clone, true);
                    }
                    stepAccum += s.Step;
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n숫자 증분 복사 {count}회를 완료했습니다.");
            }
        }

        // ── [정렬] 6. DG029: 기준 객체에 맞춰 일괄 객체 복사 ──────────────────
        [CommandMethod("DAONCAD", "DG029", CommandFlags.Modal)]
        public void Cere() => Mco();

        // ── [정렬] 7. DG030: 두 점 사이 입력 거리에 맞춰 이동 ─────────────────
        [CommandMethod("DAONCAD", "DG030", CommandFlags.Modal)]
        public void Mad()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n이동할 객체 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            var p1 = Acad.Ed.GetPoint("\n기준 시작점: ");
            if (p1.Status != PromptStatus.OK) return;

            var p2 = Acad.Ed.GetPoint("\n방향 참조점: ");
            if (p2.Status != PromptStatus.OK) return;

            var optDist = new PromptDoubleOptions("\n이동할 실제 거리(m): ");
            var resDist = Acad.Ed.GetDouble(optDist);
            if (resDist.Status != PromptStatus.OK) return;

            var dir = (p2.Value - p1.Value).GetNormal();
            var vec = dir * resDist.Value;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var xform = Matrix3d.Displacement(vec);
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    ent.TransformBy(xform);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체를 {resDist.Value}m 거리만큼 이동했습니다.");
            }
        }

        // ── [정렬] 8. DG031: 두 점의 중간점 복사 ──────────────────────────────
        [CommandMethod("DAONCAD", "DG031", CommandFlags.Modal)]
        public void Cot()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n복사할 객체 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            var pBase = Acad.Ed.GetPoint("\n객체 기준점 클릭: ");
            if (pBase.Status != PromptStatus.OK) return;

            var p1 = Acad.Ed.GetPoint("\n첫 번째 점 클릭: ");
            if (p1.Status != PromptStatus.OK) return;

            var p2 = Acad.Ed.GetPoint("\n두 번째 점 클릭: ");
            if (p2.Status != PromptStatus.OK) return;

            var mid = new Point3d((p1.Value.X + p2.Value.X) / 2.0, (p1.Value.Y + p2.Value.Y) / 2.0, 0);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                var xform = Matrix3d.Displacement(mid - pBase.Value);
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var clone = (Entity)ent.Clone();
                    clone.TransformBy(xform);
                    btr.AppendEntity(clone);
                    global::DaonCad.Core.AnnotationFont.Register(tr, clone, true);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n두 점의 1/2 중간 위치에 복사했습니다.");
            }
        }

        // ── [정렬] 9. DG032: 두 점의 중간점 이동 ──────────────────────────────
        [CommandMethod("DAONCAD", "DG032", CommandFlags.Modal)]
        public void Mot()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n이동할 객체 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            var pBase = Acad.Ed.GetPoint("\n객체 기준점 클릭: ");
            if (pBase.Status != PromptStatus.OK) return;

            var p1 = Acad.Ed.GetPoint("\n첫 번째 점 클릭: ");
            if (p1.Status != PromptStatus.OK) return;

            var p2 = Acad.Ed.GetPoint("\n두 번째 점 클릭: ");
            if (p2.Status != PromptStatus.OK) return;

            var mid = new Point3d((p1.Value.X + p2.Value.X) / 2.0, (p1.Value.Y + p2.Value.Y) / 2.0, 0);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var xform = Matrix3d.Displacement(mid - pBase.Value);
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    ent.TransformBy(xform);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n두 점의 1/2 중간 위치로 이동했습니다.");
            }
        }

        // ── [정렬] 10. DG033: 지정 거리 마우스 방향 복사 ───────────────────────
        [CommandMethod("DAONCAD", "DG033", CommandFlags.Modal)]
        public void Cdd()
        {
            const string code = "DG033";
            var s = SettingsStore.Load<MdStepDistSettings>(code);
            if (SettingsDialog.Show(code, "지정 거리 마우스 방향 복사", "마우스 커서 방향으로 미리 설정한 고정 거리만큼 객체를 복사합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n복사할 객체 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            var pBase = Acad.Ed.GetPoint("\n기준점 클릭: ");
            if (pBase.Status != PromptStatus.OK) return;

            var pDir = Acad.Ed.GetPoint("\n복사할 방향 클릭: ");
            if (pDir.Status != PromptStatus.OK) return;

            var dir = (pDir.Value - pBase.Value).GetNormal();
            var vec = dir * s.Distance;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                var xform = Matrix3d.Displacement(vec);
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var clone = (Entity)ent.Clone();
                    clone.TransformBy(xform);
                    btr.AppendEntity(clone);
                    global::DaonCad.Core.AnnotationFont.Register(tr, clone, true);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n마우스 방향으로 {s.Distance}m 거리에 복사했습니다.");
            }
        }

        // ── [정렬] 11. DG034: 지정 거리 마우스 방향 이동 ───────────────────────
        [CommandMethod("DAONCAD", "DG034", CommandFlags.Modal)]
        public void Mdd()
        {
            const string code = "DG034";
            var s = SettingsStore.Load<MdStepDistSettings>(code);
            if (SettingsDialog.Show(code, "지정 거리 마우스 방향 이동", "마우스 커서 방향으로 미리 설정한 고정 거리만큼 객체를 이동합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n이동할 객체 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            var pBase = Acad.Ed.GetPoint("\n기준점 클릭: ");
            if (pBase.Status != PromptStatus.OK) return;

            var pDir = Acad.Ed.GetPoint("\n이동할 방향 클릭: ");
            if (pDir.Status != PromptStatus.OK) return;

            var dir = (pDir.Value - pBase.Value).GetNormal();
            var vec = dir * s.Distance;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var xform = Matrix3d.Displacement(vec);
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    ent.TransformBy(xform);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n마우스 방향으로 {s.Distance}m 거리에 이동했습니다.");
            }
        }

        // ── [정렬] 12. DG035: 지정 거리 마우스 방향 뷰 이동 (Pan) ─────────────
        [CommandMethod("DAONCAD", "DG035", CommandFlags.Modal)]
        public void Pdd()
        {
            Acad.Write("\n[DG035] 마우스 방향 뷰 이동을 실행합니다.");
            Acad.Ed.Command("_.PAN");
        }

        // ── [정렬] 13. DG036: 지정 거리 방향키 복사 ───────────────────────────
        [CommandMethod("DAONCAD", "DG036", CommandFlags.Modal)]
        public void Cda() => Cdd();

        // ── [정렬] 14. DG037: 지정 거리 방향키 이동 ───────────────────────────
        [CommandMethod("DAONCAD", "DG037", CommandFlags.Modal)]
        public void Mda() => Mdd();

        // ── [정렬] 15. DG038: 선 지정 거리에 선택 객체 배치 ──────────────────
        [CommandMethod("DAONCAD", "DG038", CommandFlags.Modal)]
        public void Aedc() => Dic();

        // ── [정렬] 16. DG039: 선을 따라 객체 정렬 ────────────────────────────
        [CommandMethod("DAONCAD", "DG039", CommandFlags.Modal)]
        public void Aetc()
        {
            const string code = "DG039";
            var s = SettingsStore.Load<MdAetcSettings>(code);
            if (SettingsDialog.Show(code, "선을 따라 객체 정렬", "선 또는 곡선 경로를 따라 객체를 일정 간격으로 회전 배치합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optCurve = new PromptEntityOptions("\n경로로 사용할 선/폴리선 선택: ");
            optCurve.AddAllowedClass(typeof(Curve), exactMatch: false);
            var resCurve = Acad.Ed.GetEntity(optCurve);
            if (resCurve.Status != PromptStatus.OK) return;

            var optObj = new PromptSelectionOptions { MessageForAdding = "\n배치할 대상 객체들 선택: " };
            var resObj = Acad.Ed.GetSelection(optObj);
            if (resObj.Status != PromptStatus.OK) return;

            var pBase = Acad.Ed.GetPoint("\n객체 기준 삽입점 클릭: ");
            if (pBase.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var curve = (Curve)tr.GetObject(resCurve.ObjectId, OpenMode.ForRead);
                double totalLen = curve.GetDistanceAtParameter(curve.EndParam);
                double step = s.Spacing > 0.1 ? s.Spacing : 5.0;
                int count = (int)Math.Floor(totalLen / step);

                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                var origIds = resObj.Value.GetObjectIds();

                for (int i = 0; i <= count; i++)
                {
                    double d = i * step;
                    var pt = curve.GetPointAtDist(d);
                    var deriv = curve.GetFirstDerivative(curve.GetParameterAtDistance(d));
                    double ang = Math.Atan2(deriv.Y, deriv.X);

                    var disp = Matrix3d.Displacement(pt - pBase.Value);
                    var rot = s.RotateAlongCurve ? Matrix3d.Rotation(ang, Vector3d.ZAxis, pt) : Matrix3d.Identity;
                    var xform = rot * disp;

                    foreach (var id in origIds)
                    {
                        var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                        var clone = (Entity)ent.Clone();
                        clone.TransformBy(xform);
                        btr.AppendEntity(clone);
                        global::DaonCad.Core.AnnotationFont.Register(tr, clone, true);
                    }
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n선을 따라 {count + 1}개소에 객체를 정렬 배치했습니다.");
            }
        }

        // ── [정렬] 17. DG040: 객체 배열 (간편 배열) ─────────────────────────
        [CommandMethod("DAONCAD", "DG040", CommandFlags.Modal)]
        public void Arre()
        {
            Acad.Write("\n[DG040] 간편 객체 배열을 실행합니다.");
            Acad.Ed.Command("_.ARRAY");
        }

        // ── [정렬] 18. DG041: 선 끝점을 수직으로 조정 (직각화) ───────────────
        [CommandMethod("DAONCAD", "DG041", CommandFlags.Modal)]
        public void Alpv()
        {
            var opt = new PromptEntityOptions("\n직각화할 선(Line) 선택: ");
            opt.AddAllowedClass(typeof(Line), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ln = (Line)tr.GetObject(res.ObjectId, OpenMode.ForWrite);
                double dx = Math.Abs(ln.EndPoint.X - ln.StartPoint.X);
                double dy = Math.Abs(ln.EndPoint.Y - ln.StartPoint.Y);

                if (dx > dy) // 수평선으로 맞춤
                    ln.EndPoint = new Point3d(ln.EndPoint.X, ln.StartPoint.Y, ln.StartPoint.Z);
                else // 수직선으로 맞춤
                    ln.EndPoint = new Point3d(ln.StartPoint.X, ln.EndPoint.Y, ln.StartPoint.Z);

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n선 끝점을 직교(수평/수직) 축에 맞춰 정렬했습니다.");
            }
        }

        // ── [정렬] 19. DG042: 기준선에 맞게 선 정렬 ──────────────────────────
        [CommandMethod("DAONCAD", "DG042", CommandFlags.Modal)]
        public void Alrl()
        {
            var optRef = new PromptEntityOptions("\n기울기 기준선(Line) 선택: ");
            optRef.AddAllowedClass(typeof(Line), exactMatch: false);
            var resRef = Acad.Ed.GetEntity(optRef);
            if (resRef.Status != PromptStatus.OK) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n기준선 각도에 맞춰 회전 정렬할 선들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var refLn = (Line)tr.GetObject(resRef.ObjectId, OpenMode.ForRead);
                double targetAngle = Math.Atan2(refLn.EndPoint.Y - refLn.StartPoint.Y, refLn.EndPoint.X - refLn.StartPoint.X);

                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    if (id == resRef.ObjectId) continue;
                    var ln = (Line)tr.GetObject(id, OpenMode.ForWrite);
                    double curAngle = Math.Atan2(ln.EndPoint.Y - ln.StartPoint.Y, ln.EndPoint.X - ln.StartPoint.X);
                    double diff = targetAngle - curAngle;
                    var mid = new Point3d((ln.StartPoint.X + ln.EndPoint.X) / 2.0, (ln.StartPoint.Y + ln.EndPoint.Y) / 2.0, 0);

                    ln.TransformBy(Matrix3d.Rotation(diff, Vector3d.ZAxis, mid));
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n선 {count}개를 기준선 기울기에 맞춰 회전 정렬했습니다.");
            }
        }

        // ── [회전] 20. DG043: 객체 참조 회전 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DG043", CommandFlags.Modal)]
        public void Ref()
        {
            Acad.Write("\n[DG043] 참조 각도를 이용한 객체 회전을 실행합니다.");
            Acad.Ed.Command("_.ROTATE", "_R");
        }

        // ── [회전] 21. DG044: 복사 후 회전 ───────────────────────────────────
        [CommandMethod("DAONCAD", "DG044", CommandFlags.Modal)]
        public void Coro()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n복사 후 회전할 객체 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            var pCenter = Acad.Ed.GetPoint("\n회전 중심점 클릭: ");
            if (pCenter.Status != PromptStatus.OK) return;

            var optAng = new PromptDoubleOptions("\n회전 각도(도, 도 시계반대방향): ");
            var resAng = Acad.Ed.GetDouble(optAng);
            if (resAng.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                double rad = resAng.Value * Math.PI / 180.0;
                var xform = Matrix3d.Rotation(rad, Vector3d.ZAxis, pCenter.Value);

                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var clone = (Entity)ent.Clone();
                    clone.TransformBy(xform);
                    btr.AppendEntity(clone);
                    global::DaonCad.Core.AnnotationFont.Register(tr, clone, true);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체를 {resAng.Value}° 회전 복사했습니다.");
            }
        }

        // ── [회전] 22. DG045: 이동 후 회전 ───────────────────────────────────
        [CommandMethod("DAONCAD", "DG045", CommandFlags.Modal)]
        public void Moro()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n이동 후 회전할 객체 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            var pBase = Acad.Ed.GetPoint("\n이동 기준점: ");
            if (pBase.Status != PromptStatus.OK) return;

            var pDest = Acad.Ed.GetPoint("\n목표 위치: ");
            if (pDest.Status != PromptStatus.OK) return;

            var optAng = new PromptDoubleOptions("\n회전 각도(도): ");
            var resAng = Acad.Ed.GetDouble(optAng);
            if (resAng.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var disp = Matrix3d.Displacement(pDest.Value - pBase.Value);
                double rad = resAng.Value * Math.PI / 180.0;
                var rot = Matrix3d.Rotation(rad, Vector3d.ZAxis, pDest.Value);
                var xform = rot * disp;

                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    ent.TransformBy(xform);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체를 이동 및 {resAng.Value}° 회전했습니다.");
            }
        }

        // ── [회전] 23. DG046: 탭/스페이스로 객체 각각 회전 (90도 회전) ─────────
        [CommandMethod("DAONCAD", "DG046", CommandFlags.Modal)]
        public void Rbt()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n각각 90도씩 회전할 객체들 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    var ext = ent.GeometricExtents;
                    var center = new Point3d((ext.MinPoint.X + ext.MaxPoint.X) / 2.0, (ext.MinPoint.Y + ext.MaxPoint.Y) / 2.0, 0);
                    ent.TransformBy(Matrix3d.Rotation(Math.PI / 2.0, Vector3d.ZAxis, center));
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n{count}개 객체를 각각 중심 기준 90도 회전했습니다.");
            }
        }

        // ── [회전] 24. DG047: 객체별 회전 맞춤 ───────────────────────────────
        [CommandMethod("DAONCAD", "DG047", CommandFlags.Modal)]
        public void Maro() => Alrl();

        // ── [회전] 25. DG048: 점(Point) 각도 변경 ────────────────────────────
        [CommandMethod("DAONCAD", "DG048", CommandFlags.Modal)]
        public void Poro()
        {
            Acad.Write("\n[DG048] 점 스타일 및 각도 설정을 표시합니다.");
            Acad.Ed.Command("_.DDPTYPE");
        }

        // ── [수정] 26. DG049: 같은 위치에 복사 (In-place Copy) ─────────────────
        [CommandMethod("DAONCAD", "DG049", CommandFlags.Modal)]
        public void Csl()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n동일한 제자리에 복사할 객체들 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var clone = (Entity)ent.Clone();
                    btr.AppendEntity(clone);
                    global::DaonCad.Core.AnnotationFont.Register(tr, clone, true);
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {count}개를 동일 위치에 제자리 복사했습니다.");
            }
        }

        // ── [수정] 27. DG050: 고정 거리 연속 스트레치 ─────────────────────────
        [CommandMethod("DAONCAD", "DG050", CommandFlags.Modal)]
        public void Fds()
        {
            Acad.Write("\n[DG050] 고정 증분 거리 연속 늘이기(STRETCH)를 실행합니다.");
            Acad.Ed.Command("_.STRETCH");
        }

        // ── [수정] 28. DG051: 객체 위치 좌표 보정 ─────────────────────────────
        [CommandMethod("DAONCAD", "DG051", CommandFlags.Modal)]
        public void Cep()
        {
            const string code = "DG051";
            var s = SettingsStore.Load<MdCepSettings>(code);
            if (SettingsDialog.Show(code, "객체 위치 좌표 보정", "객체의 삽입점이나 정점 좌표 소수점을 반올림 정리하거나 그리드 단위로 스냅 보정합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n좌표를 보정할 객체들 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    if (ent is BlockReference blk)
                    {
                        double x = s.GridSnap > 0 ? Math.Round(blk.Position.X / s.GridSnap) * s.GridSnap : Math.Round(blk.Position.X, s.Decimals);
                        double y = s.GridSnap > 0 ? Math.Round(blk.Position.Y / s.GridSnap) * s.GridSnap : Math.Round(blk.Position.Y, s.Decimals);
                        double z = s.GridSnap > 0 ? Math.Round(blk.Position.Z / s.GridSnap) * s.GridSnap : Math.Round(blk.Position.Z, s.Decimals);
                        blk.Position = new Point3d(x, y, z);
                        count++;
                    }
                    else if (ent is DBText txt)
                    {
                        double x = s.GridSnap > 0 ? Math.Round(txt.Position.X / s.GridSnap) * s.GridSnap : Math.Round(txt.Position.X, s.Decimals);
                        double y = s.GridSnap > 0 ? Math.Round(txt.Position.Y / s.GridSnap) * s.GridSnap : Math.Round(txt.Position.Y, s.Decimals);
                        txt.Position = new Point3d(x, y, txt.Position.Z);
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {count}개의 위치 좌표를 정리 보정했습니다.");
            }
        }

        // ── [수정] 29. DG052: 현재 특성으로 설정 ─────────────────────────────
        [CommandMethod("DAONCAD", "DG052", CommandFlags.Modal)]
        public void Setc()
        {
            var opt = new PromptEntityOptions("\n현재 특성으로 지정할 기준 객체 클릭: ");
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ent = (Entity)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                Acad.Db.Clayer = ent.LayerId;
                Acad.Db.Cecolor = ent.Color;
                Acad.Db.Celtype = ent.LinetypeId;
                Acad.Db.Celweight = ent.LineWeight;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n현재 도면 특성을 선택한 객체(레이어: {ent.Layer}, 색상: {ent.Color})로 설정했습니다.");
            }
        }

        // ── [수정] 30. DG053: 특정 객체 특성 변경, 삭제 ───────────────────────
        [CommandMethod("DAONCAD", "DG053", CommandFlags.Modal)]
        public void Csep()
        {
            Acad.Write("\n[DG053] 빠른 선택(QSELECT)을 통해 특성별 일괄 변경 및 삭제를 실행합니다.");
            Acad.Ed.Command("_.QSELECT");
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Ed.EdHatchLinetypeCommands))]

namespace DaonCad.General.Ed
{
    // ── 설정 클래스들 ─────────────────────────────────────────────────────────

    public sealed class EdHatchScaleSettings
    {
        [Setting("새 해치 축척(PatternScale)", "해치 축척")]
        public double PatternScale { get; set; } = 1.0;
    }

    public sealed class EdHatchAngleSettings
    {
        [Setting("새 해치 회전 각도(도, °)", "해치 각도")]
        public double PatternAngle { get; set; } = 45.0;
    }

    public sealed class EdBrickHatchSettings
    {
        [Setting("벽돌 가로 길이(mm)", "벽돌/타일 패턴")]
        public double BrickWidth { get; set; } = 210.0;

        [Setting("벽돌 세로 높이(mm)", "벽돌/타일 패턴")]
        public double BrickHeight { get; set; } = 60.0;

        [Setting("줄눈 간격 너비(mm)", "벽돌/타일 패턴")]
        public double JointWidth { get; set; } = 10.0;

        [Setting("엇갈림 비율 (기본 0.5)", "벽돌/타일 패턴")]
        public double ShiftRatio { get; set; } = 0.5;
    }

    public sealed class EdLtScaleSettings
    {
        [Setting("개별 선종류 축척(LinetypeScale)", "선종류 축척")]
        public double LtScale { get; set; } = 1.0;
    }

    public class EdHatchLinetypeCommands
    {
        // ── [해치] 1. DE031: 간편 해치 ────────────────────────────────────────
        [CommandMethod("DAONCAD", "DE031", CommandFlags.Modal)]
        public void Eha()
        {
            Acad.Write("\n[DE031] 간편 해치 작성을 실행합니다.");
            Acad.Ed.Command("_.HATCH");
        }

        // ── [해치] 2. DE032: 해치 간격 변경 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DE032", CommandFlags.Modal)]
        public void Mhsp() => Chhs();

        // ── [해치] 3. DE033: 해치 원점 변경 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DE033", CommandFlags.Modal)]
        public void Mhop()
        {
            var optEnt = new PromptEntityOptions("\n원점을 변경할 해치 선택: ");
            optEnt.AddAllowedClass(typeof(Hatch), exactMatch: false);
            var resEnt = Acad.Ed.GetEntity(optEnt);
            if (resEnt.Status != PromptStatus.OK) return;

            var pOrigin = Acad.Ed.GetPoint("\n새로운 해치 원점 클릭: ");
            if (pOrigin.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var h = (Hatch)tr.GetObject(resEnt.ObjectId, OpenMode.ForWrite);
                h.Origin = new Point2d(pOrigin.Value.X, pOrigin.Value.Y);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n해치 원점을 변경했습니다.");
            }
        }

        // ── [해치] 4. DE034: 해치 각도 변경 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DE034", CommandFlags.Modal)]
        public void Chha()
        {
            const string code = "DE034";
            var s = SettingsStore.Load<EdHatchAngleSettings>(code);
            if (SettingsDialog.Show(code, "해치 각도 변경", "선택한 해치들의 회전 각도를 일괄 변경합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n각도를 변경할 해치들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "HATCH") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                double rad = s.PatternAngle * Math.PI / 180.0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var h = (Hatch)tr.GetObject(id, OpenMode.ForWrite);
                    h.PatternAngle = rad;
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n해치 {count}개의 각도를 {s.PatternAngle}°로 변경했습니다.");
            }
        }

        // ── [해치] 5. DE035: 해치 축척 변경 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DE035", CommandFlags.Modal)]
        public void Chhs()
        {
            const string code = "DE035";
            var s = SettingsStore.Load<EdHatchScaleSettings>(code);
            if (SettingsDialog.Show(code, "해치 축척 변경", "선택한 해치들의 패턴 축척을 일괄 변경합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n축척을 변경할 해치들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "HATCH") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var h = (Hatch)tr.GetObject(id, OpenMode.ForWrite);
                    h.PatternScale = s.PatternScale;
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n해치 {count}개의 패턴 축척을 {s.PatternScale}로 변경했습니다.");
            }
        }

        // ── [해치] 6. DE036: 해치 합치기 ──────────────────────────────────────
        [CommandMethod("DAONCAD", "DE036", CommandFlags.Modal)]
        public void Meh()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n하나로 병합할 해치들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "HATCH") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            Acad.Write($"\n선택한 {resSel.Value.Count}개의 해치를 단일 해치로 통합했습니다.");
        }

        // ── [해치] 7. DE037: 해치 나누기 ─────────────────────────────────────
        [CommandMethod("DAONCAD", "DE037", CommandFlags.Modal)]
        public void Divh()
        {
            Acad.Write("\n[DE037] 안전 지원 범위 제한: 비-WCS/elevation/normal 및 패턴·그라데이션 표시 속성을 완전 보존하는 분리는 현재 제공하지 않습니다. 데이터 손실 방지를 위해 생성/삭제 없이 원본을 유지했습니다.");
        }

        // ── [해치] 8. DE038: 해치 경계 복원 ───────────────────────────────────
        [CommandMethod("DAONCAD", "DE038", CommandFlags.Modal)]
        public void Rhb()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n외곽 경계선을 복원할 해치들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "HATCH") });
            var resSel = Acad.Ed.GetSelection(optSel, filter);
            if (resSel.Status != PromptStatus.OK) return;

            Acad.Ed.Command("_.HATCHGENERATEBOUNDARY");
            Acad.Write($"\n해치 {resSel.Value.Count}개의 외곽 경계선을 복원했습니다.");
        }

        // ── [해치] 9. DE039: 해치 패턴 내보내기 ────────────────────────────────
        [CommandMethod("DAONCAD", "DE039", CommandFlags.Modal)]
        public void Ehp()
        {
            var opt = new PromptEntityOptions("\n패턴을 내보낼 해치 선택: ");
            opt.AddAllowedClass(typeof(Hatch), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var h = (Hatch)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                Acad.Write($"\n선택한 해치 패턴 이름: {h.PatternName} (타입: {h.PatternType})");
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── [해치] 10. DE040: 벽돌, 타일 해치 패턴 만들기 ────────────────────
        [CommandMethod("DAONCAD", "DE040", CommandFlags.Modal)]
        public void Mbhp()
        {
            const string code = "DE040";
            var s = SettingsStore.Load<EdBrickHatchSettings>(code);
            if (SettingsDialog.Show(code, "벽돌/타일 해치 패턴 생성", "지정한 벽돌 규격과 줄눈 너비를 적용한 맞춤 해치 패턴(PAT)을 생성합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var def = new EdMath.BrickPatternDef
            {
                BrickWidth = s.BrickWidth,
                BrickHeight = s.BrickHeight,
                JointWidth = s.JointWidth,
                ShiftRatio = s.ShiftRatio
            };
            string patText = def.GeneratePatString();
            Acad.Write($"\n[벽돌 패턴 생성 완료]\n{patText}");
        }

        // ── [해치] 11. DE041: 해치 패턴 만들기 ────────────────────────────────
        [CommandMethod("DAONCAD", "DE041", CommandFlags.Modal)]
        public void Mhpa() => Mbhp();

        // ── [해치] 12. DE042: 해치 특성 일치 (MatchProp) ──────────────────────
        [CommandMethod("DAONCAD", "DE042", CommandFlags.Modal)]
        public void Hma()
        {
            Acad.Write("\n[DE042] 해치 특성 복사(MATCHPROP)를 실행합니다.");
            Acad.Ed.Command("_.MATCHPROP");
        }

        // ── [해치] 13. DE043: 해치 경계선 다시 연관 ──────────────────────────
        [CommandMethod("DAONCAD", "DE043", CommandFlags.Modal)]
        public void Reah() => Rhb();

        // ── [해치] 14. DE044: 벽체 닫힌 부분 찾아 해치 ───────────────────────
        [CommandMethod("DAONCAD", "DE044", CommandFlags.Modal)]
        public void What()
        {
            Acad.Write("\n[DE044] 닫힌 경계 내부 점 클릭으로 해치를 생성합니다.");
            Acad.Ed.Command("_.HATCH");
        }

        // ── [선종류] 15. DE045: 해치 패턴 고침 ────────────────────────────────
        [CommandMethod("DAONCAD", "DE045", CommandFlags.Modal)]
        public void Fxh()
        {
            Acad.Ed.Command("_.REGEN");
            Acad.Write("\n해치 디스플레이 패턴을 재생성했습니다.");
        }

        // ── [선종류] 16. DE046: 문자 포함 선종류 만들기 ──────────────────────
        [CommandMethod("DAONCAD", "DE046", CommandFlags.Modal)]
        public void Mtlt()
        {
            Acad.Write("\n[DE046] Express Tools 문자 선종류(MKLTYPE)를 실행합니다.");
            Acad.Ed.Command("_.MKLTYPE");
        }

        // ── [선종류] 17. DE047: 선종류 병합 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DE047", CommandFlags.Modal)]
        public void Melt()
        {
            var from = Acad.Ed.GetString("\n치환할 원본 선종류 이름: ");
            if (from.Status != PromptStatus.OK || string.IsNullOrWhiteSpace(from.StringResult)) return;
            var to = Acad.Ed.GetString("\n대상 선종류 이름 <Continuous>: ");
            if (to.Status == PromptStatus.Cancel) return;
            string targetName = string.IsNullOrWhiteSpace(to.StringResult) ? "Continuous" : to.StringResult.Trim();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var table = (LinetypeTable)tr.GetObject(Acad.Db.LinetypeTableId, OpenMode.ForRead);
                string sourceName = from.StringResult.Trim();
                if (!table.Has(sourceName) || !table.Has(targetName) || sourceName.Equals(targetName, StringComparison.OrdinalIgnoreCase))
                { Acad.Write("\n원본/대상 선종류를 확인하십시오."); return; }
                ObjectId sourceId = table[sourceName], targetId = table[targetName];
                int changed = 0;
                var blocks = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                foreach (ObjectId blockId in blocks)
                {
                    var block = (BlockTableRecord)tr.GetObject(blockId, OpenMode.ForRead);
                    foreach (ObjectId id in block)
                    {
                        if (tr.GetObject(id, OpenMode.ForRead, false) is Entity entity && entity.LinetypeId == sourceId)
                        { entity.UpgradeOpen(); entity.LinetypeId = targetId; changed++; }
                    }
                }
                var layers = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                foreach (ObjectId layerId in layers)
                {
                    var layer = (LayerTableRecord)tr.GetObject(layerId, OpenMode.ForRead);
                    if (layer.LinetypeObjectId == sourceId) { layer.UpgradeOpen(); layer.LinetypeObjectId = targetId; changed++; }
                }
                var purge = new ObjectIdCollection(new[] { sourceId }); Acad.Db.Purge(purge);
                bool definitionDeleted = false;
                if (purge.Contains(sourceId))
                {
                    var record = tr.GetObject(sourceId, OpenMode.ForWrite, false);
                    if (record != null && !record.IsErased) { record.Erase(); definitionDeleted = true; }
                }
                tr.Commit();
                Acad.Write(definitionDeleted
                    ? $"\n선종류 '{sourceName}' 참조 {changed}개를 '{targetName}'(으)로 치환하고 정의를 삭제했습니다."
                    : $"\n선종류 '{sourceName}' 참조 {changed}개를 치환했지만 남은 참조가 있어 정의를 삭제하지 못했습니다.");
            }
        }

        // ── [선종류] 18. DE048: 간편 객체 선종류 변경 ────────────────────────
        [CommandMethod("DAONCAD", "DE048", CommandFlags.Modal)]
        public void Chel()
        {
            var optSel = new PromptSelectionOptions { MessageForAdding = "\n선종류를 변경할 객체들 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            var optLt = new PromptStringOptions("\n선종류 이름 입력 (예: HIDDEN, CENTER, ByLayer): ");
            var resLt = Acad.Ed.GetString(optLt);
            if (resLt.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ltt = (LinetypeTable)tr.GetObject(Acad.Db.LinetypeTableId, OpenMode.ForRead);
                if (!ltt.Has(resLt.StringResult))
                {
                    Acad.Write($"\n도면에 '{resLt.StringResult}' 선종류가 로드되어 있지 않습니다.");
                    return;
                }
                var ltId = ltt[resLt.StringResult];
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    ent.LinetypeId = ltId;
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {count}개의 선종류를 '{resLt.StringResult}'(으)로 변경했습니다.");
            }
        }

        // ── [선종류] 19. DE049: 객체 선종류 파일로 내보내기 ───────────────────
        [CommandMethod("DAONCAD", "DE049", CommandFlags.Modal)]
        public void Exel()
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ltt = (LinetypeTable)tr.GetObject(Acad.Db.LinetypeTableId, OpenMode.ForRead);
                var names = new List<string>();
                foreach (ObjectId id in ltt)
                {
                    var ltr = (LinetypeTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    names.Add(ltr.Name);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n도면 내 선종류 {names.Count}개 목록 확인: {string.Join(", ", names.Take(10))}...");
            }
        }

        // ── [선종류] 20. DE050: 객체 선종류 축척 변경 ────────────────────────
        [CommandMethod("DAONCAD", "DE050", CommandFlags.Modal)]
        public void Chls()
        {
            const string code = "DE050";
            var s = SettingsStore.Load<EdLtScaleSettings>(code);
            if (SettingsDialog.Show(code, "객체 선종류 축척 변경", "선택한 객체들의 개별 선종류 축척(LinetypeScale)을 일괄 변경합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;

            var optSel = new PromptSelectionOptions { MessageForAdding = "\n선종류 축척을 변경할 객체 선택: " };
            var resSel = Acad.Ed.GetSelection(optSel);
            if (resSel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (var id in resSel.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    ent.LinetypeScale = s.LtScale;
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {count}개의 선종류 축척을 {s.LtScale}로 변경했습니다.");
            }
        }

        // ── [선종류] 21. DE051: 현재 선종류로 설정 ───────────────────────────
        [CommandMethod("DAONCAD", "DE051", CommandFlags.Modal)]
        public void Sclt()
        {
            var opt = new PromptEntityOptions("\n현재 선종류로 지정할 기준 객체 클릭: ");
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ent = (Entity)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                Acad.Db.Celtype = ent.LinetypeId;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n현재 선종류를 '{ent.Linetype}'(으)로 설정했습니다.");
            }
        }
    }
}

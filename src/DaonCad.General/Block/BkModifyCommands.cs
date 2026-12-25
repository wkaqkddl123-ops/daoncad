using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Bk.BkModifyCommands))]

namespace DaonCad.General.Bk
{
    public enum BkMergeEraseMode
    {
        [Label("선택한 추가 블록만 삭제")] EraseSelected,
        [Label("추가 후 원본 유지")] KeepOriginal,
        [Label("도면 내 같은 이름 블록 모두 삭제")] EraseAllSameName,
    }

    public sealed class BkMergeSettings
    {
        [Setting("합친 블록을 새 이름으로 생성 (끄면 기준 블록 정의에 통합)", "블록 합치기")] public bool CreateNewName { get; set; }
        [Setting("새 블록 이름 (비우면 기준이름_MERGED 자동)", "블록 합치기")] public string NewBlockName { get; set; } = "";
        [Setting("합친 후 추가 블록 처리", "블록 합치기", Radio = true)] public BkMergeEraseMode EraseMode { get; set; } = BkMergeEraseMode.EraseSelected;
    }

    public sealed class BkAddSettings
    {
        [Setting("선택한 대상 블록만 다른 이름으로 자동 분리", "객체 추가")] public bool SeparateTargetBlock { get; set; }
        [Setting("블록에 편입한 후 원본 객체 삭제", "객체 추가")] public bool EraseSource { get; set; } = true;
    }

    public sealed class BkExtractSettings
    {
        [Setting("동일 이름의 다른 블록 참조 위치에도 모두 복제", "객체 빼내기")] public bool CopyToAllSameBlocks { get; set; }
        [Setting("빼낸 후 이동점 지정", "객체 빼내기")] public bool MoveAfterExtract { get; set; }
        [Setting("잠긴 레이어 객체도 허용", "객체 빼내기")] public bool AllowLocked { get; set; } = true;
    }

    public sealed class BkEraseSettings
    {
        [Setting("내부 객체가 하위 블록일 때 하위 블록 자체를 삭제", "내부 삭제")] public bool EraseSubBlockWhole { get; set; } = true;
        [Setting("특정 레이어 객체만 삭제 (비우면 전체)", "내부 삭제", Pick = PickKind.Layer)] public string LayerFilter { get; set; } = "";
    }

    public enum BkMatchLayerDir
    {
        [Label("내부 객체 레이어를 블록 참조 레이어로 통일")] InnerToBlock,
        [Label("블록 참조 레이어를 내부 주 객체 레이어로 맞춤")] BlockToInner,
    }

    public sealed class BkMatchLayerSettings
    {
        [Setting("레이어 맞춤 방향", "레이어 맞춤", Radio = true)] public BkMatchLayerDir Direction { get; set; } = BkMatchLayerDir.InnerToBlock;
        [Setting("내부 객체 색상 처리", "레이어 맞춤", Radio = true)] public BkColorTarget ColorMode { get; set; } = BkColorTarget.Keep;
    }

    public enum BkBackHatchMode
    {
        [Label("솔리드(SOLID) 해치만")] SolidOnly,
        [Label("모든 해치")] AllHatches,
        [Label("지정 패턴 이름만")] SpecificPattern,
    }

    public sealed class BkBackSettings
    {
        [Setting("객체 가리기(Wipeout) 맨 뒤로 이동", "맨 뒤로 보내기")] public bool MoveWipeout { get; set; } = true;
        [Setting("해치(Hatch) 맨 뒤로 이동", "맨 뒤로 보내기")] public bool MoveHatch { get; set; } = true;
        [Setting("적용할 해치 종류", "맨 뒤로 보내기", Radio = true)] public BkBackHatchMode HatchMode { get; set; } = BkBackHatchMode.AllHatches;
        [Setting("특정 해치 패턴 이름 (쉼표 구분)", "맨 뒤로 보내기")] public string PatternNames { get; set; } = "SOLID";
    }

    public sealed class BkPasteRotSettings
    {
        [Setting("붙여넣은 후 즉시 폭파", "붙여넣기 및 회전")] public bool ExplodeAfter { get; set; }
        [Setting("기본 회전 각도 (도)", "붙여넣기 및 회전")] public double DefaultAngleDeg { get; set; } = 0.0;
    }

    public enum BkRotLineMode
    {
        [Label("블록 주변 가장 가까운 선에 맞춰 자동 회전")] NearestLine,
        [Label("기준 선 하나를 직접 선택해 맞춰 회전")] PickedLine,
        [Label("지정 각도로 일괄 회전")] FixedAngle,
        [Label("현재 각도에 지정 각도를 더해 회전")] AddAngle,
    }

    public sealed class BkRotLineSettings
    {
        [Setting("회전 방식", "선에 맞춰 회전", Radio = true)] public BkRotLineMode Mode { get; set; } = BkRotLineMode.NearestLine;
        [Setting("주변 선 검색 최대 거리", "선에 맞춰 회전")] public double SearchDistance { get; set; } = 100.0;
        [Setting("선 각도에 더할 각도 / 지정 각도 (도)", "선에 맞춰 회전")] public double AngleDeg { get; set; } = 0.0;
        [Setting("회전 후 가장 가까운 선 위로 블록 이동", "선에 맞춰 회전", Column = 1)] public bool MoveToLine { get; set; }
        [Setting("블록 외곽 중심 기준으로 회전 (끄면 삽입점 기준)", "선에 맞춰 회전", Column = 1)] public bool UseBoundingCenter { get; set; }
        [Setting("특정 레이어 선만 검색 (비우면 모든 선)", "선에 맞춰 회전", Column = 1, Pick = PickKind.Layer)] public string LineLayerFilter { get; set; } = "";
    }

    public sealed class BkTableSettings
    {
        [Setting("수평 정렬", "표 내부 정렬", Radio = true)] public BkHAlign HAlign { get; set; } = BkHAlign.Center;
        [Setting("수직 정렬", "표 내부 정렬", Radio = true)] public BkVAlign VAlign { get; set; } = BkVAlign.Middle;
        [Setting("셀 경계선과 블록 끝 사이 여백 거리", "표 내부 정렬")] public double Margin { get; set; } = 1.0;
        [Setting("특정 레이어 선만 표 격자선으로 인식 (비우면 전체)", "표 내부 정렬", Column = 1, Pick = PickKind.Layer)] public string TableLayerFilter { get; set; } = "";
    }

    public sealed class BkMoveCenSettings
    {
        [Setting("블록 외곽 중심을 사각 중심에 맞춤 (끄면 블록 삽입점 기준)", "중심 이동")] public bool UseBoundingCenter { get; set; }
    }

    public sealed class BkRotTxtSettings
    {
        [Setting("블록 주변 문자 검색 최대 거리", "문자 각도 회전")] public double SearchDistance { get; set; } = 50.0;
        [Setting("문자 각도에 추가로 더할 각도 (도)", "문자 각도 회전")] public double AddAngleDeg { get; set; } = 0.0;
        [Setting("현재 블록 각도에 문자 값을 누적 더하기 (끄면 절대 각도)", "문자 각도 회전")] public bool Cumulative { get; set; }
    }

    public sealed class BkElevSettings
    {
        [Setting("블록 삽입점의 Z 좌표에 표고 반영", "표고 추출 (BKELEV)")] public bool UpdatePositionZ { get; set; } = true;
        [Setting("블록 속성(Attribute)에 표고 문자열 기록", "표고 추출 (BKELEV)")] public bool UpdateAttribute { get; set; } = true;
        [Setting("기록할 속성 태그 (쉼표 구분, 비우면 첫 속성)", "표고 추출 (BKELEV)")] public string AttributeTags { get; set; } = "EL,ELEV,Z,표고,고도";
        [Setting("속성이 없을 때 블록 옆에 표고 문자 생성", "표고 추출 (BKELEV)")] public bool WriteSideTextIfNoAttr { get; set; } = true;
        [Setting("주변 표고점·문자 탐색 반경", "형식 및 레이어", Column = 1)] public double SearchRadius { get; set; } = 50.0;
        [Setting("소수 자리수", "형식 및 레이어", Column = 1)] public int Decimals { get; set; } = 2;
        [Setting("표고 접두사 (예: EL= 또는 비움)", "형식 및 레이어", Column = 1)] public string Prefix { get; set; } = "";
        [Setting("표고 접미사", "형식 및 레이어", Column = 1)] public string Suffix { get; set; } = "";
        [Setting("표고가 변경된 블록을 옮길 레이어 (비우면 유지)", "형식 및 레이어", Column = 1, Pick = PickKind.Layer)] public string ChangedLayer { get; set; } = "";
    }

    /// <summary>
    /// 치수·블록 › 블록 수정 11개 + 지형 표고 블록 입력(BKELEV) 1개 = 12개 명령
    /// </summary>
    public sealed class BkModifyCommands
    {
        // ═══════════════════════════════════════════════════════════════════
        // 1. BKMERGE (블록 합치기)
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKMERGE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void MergeBlocks()
        {
            var srcIds = BkCore.SelectBlocksWithSettings<BkMergeSettings>(
                "합쳐질(추가할) 블록들 선택", "BKMERGE", "블록 합치기",
                "선택한 여러 블록들의 내부 객체를 대상 블록에 통합하여 하나의 블록으로 합칩니다.");
            if (srcIds == null || srcIds.Length == 0) return;

            var targetId = BkCore.PickSingleBlock("합칠 기준(대상) 블록 하나 선택", out _, out _);
            if (targetId.IsNull) return;

            var s = SettingsStore.Load<BkMergeSettings>("BKMERGE");
            int mergedCount = 0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (!(tr.GetObject(targetId, OpenMode.ForWrite) is BlockReference dstBr)) return;
                var dstBtrId = BkCore.EffectiveBtrId(dstBr);

                if (s.CreateNewName)
                {
                    var existing = BkCore.GetBlockNames(tr, Acad.Db, true, true);
                    var rawName = !string.IsNullOrWhiteSpace(s.NewBlockName)
                        ? s.NewBlockName.Trim()
                        : BkCore.EffectiveName(tr, dstBr) + "_MERGED";
                    var newName = BkMath.NextUniqueName(rawName, existing, paren: true, digits: 1, allowBaseIfFree: true);
                    dstBtrId = BkCore.CloneDefinition(tr, Acad.Db, dstBtrId, newName);
                    dstBr.BlockTableRecord = dstBtrId;
                }

                var dstBtr = (BlockTableRecord)tr.GetObject(dstBtrId, OpenMode.ForWrite);
                var toDstLocal = dstBr.BlockTransform.Inverse();
                var srcNamesToEraseAll = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var sid in srcIds)
                {
                    if (sid == targetId) continue;
                    if (!(tr.GetObject(sid, OpenMode.ForWrite) is BlockReference srcBr)) continue;
                    var srcBtr = (BlockTableRecord)tr.GetObject(srcBr.BlockTableRecord, OpenMode.ForRead);
                    if (srcBtr.IsLayout || srcBtr.IsFromExternalReference) continue;

                    var xform = toDstLocal * srcBr.BlockTransform;
                    foreach (ObjectId eid in srcBtr)
                    {
                        if (!(tr.GetObject(eid, OpenMode.ForRead) is Entity ent) || ent is AttributeDefinition) continue;
                        var clone = (Entity)ent.Clone();
                        clone.TransformBy(xform);
                        dstBtr.AppendEntity(clone);
                        global::DaonCad.Core.AnnotationFont.Register(tr, clone, true);
                    }

                    if (s.EraseMode == BkMergeEraseMode.EraseAllSameName)
                        srcNamesToEraseAll.Add(BkCore.EffectiveName(tr, srcBr));
                    else if (s.EraseMode == BkMergeEraseMode.EraseSelected)
                        srcBr.Erase();

                    mergedCount++;
                }

                if (s.EraseMode == BkMergeEraseMode.EraseAllSameName && srcNamesToEraseAll.Count > 0)
                {
                    var allRefs = BkCore.FindBlockRefs(tr, Acad.Db, (br, name) => srcNamesToEraseAll.Contains(name) && br.ObjectId != targetId);
                    foreach (var br in allRefs)
                    {
                        br.UpgradeOpen();
                        br.Erase();
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 {mergedCount}개를 대상 블록에 합쳤습니다.");
        }

        // ═══════════════════════════════════════════════════════════════════
        // 2. BKADD (블록에 객체 추가)
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKADD", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void AddEntitiesToBlock()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkAddSettings>("BKADD", "블록에 객체 추가",
                    "선택한 도면 객체들을 대상 블록 정의 내부에 현재 위치 그대로 편입시킵니다."))
                return;
            ObjectId[] entIds = null;
            var im = Acad.Ed.SelectImplied();
            if (im.Status == PromptStatus.OK) entIds = im.Value.GetObjectIds();
            while (entIds == null)
            {
                var kw = Layer.LayerChangeCommands.SelectWithKeywords(
                    "블록에 추가할 객체 선택",
                    new[] { ("S", "설정 변경(S)") },
                    null,
                    out entIds);
                if (kw == "S")
                {
                    BkCore.ShowSettings<BkAddSettings>("BKADD", "블록에 객체 추가",
                        "선택한 도면 객체들을 대상 블록 정의 내부에 현재 위치 그대로 편입시킵니다.");
                    continue;
                }
                if (entIds == null) return;
            }
            if (entIds.Length == 0) return;

            var targetId = BkCore.PickSingleBlock("객체를 추가할 대상 블록 선택", out _, out _);
            if (targetId.IsNull) return;

            var s = SettingsStore.Load<BkAddSettings>("BKADD");
            int added = 0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (!(tr.GetObject(targetId, OpenMode.ForWrite) is BlockReference dstBr)) return;
                var dstBtrId = BkCore.EffectiveBtrId(dstBr);

                if (s.SeparateTargetBlock)
                {
                    var existing = BkCore.GetBlockNames(tr, Acad.Db, true, true);
                    var newName = BkMath.NextUniqueName(BkCore.EffectiveName(tr, dstBr), existing, paren: false, digits: 1);
                    dstBtrId = BkCore.CloneDefinition(tr, Acad.Db, dstBtrId, newName);
                    dstBr.BlockTableRecord = dstBtrId;
                }

                var toLocal = dstBr.BlockTransform.Inverse();
                var srcCol = new ObjectIdCollection();
                foreach (var id in entIds)
                {
                    if (id != targetId && !id.IsErased)
                        srcCol.Add(id);
                }

                if (srcCol.Count > 0)
                {
                    var map = new IdMapping();
                    Acad.Db.DeepCloneObjects(srcCol, dstBtrId, map, false);
                    foreach (IdPair p in map)
                    {
                        if (!p.IsPrimary || !p.IsCloned) continue;
                        if (!(tr.GetObject(p.Value, OpenMode.ForWrite) is Entity cloned)) continue;
                        cloned.TransformBy(toLocal);
                        added++;
                    }

                    if (s.EraseSource)
                    {
                        foreach (ObjectId id in srcCol)
                        {
                            var orig = tr.GetObject(id, OpenMode.ForWrite) as Entity;
                            orig?.Erase();
                        }
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n객체 {added}개를 블록 내부에 추가했습니다.");
        }

        // ═══════════════════════════════════════════════════════════════════
        // 3. BKEXTRACT (블록 내부 객체 빼내기)
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKEXTRACT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ExtractNestedEntity()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkExtractSettings>("BKEXTRACT", "블록 내부 객체 빼내기",
                    "블록 내부 객체를 모형 공간으로 꺼내고 블록 정의에서는 제거합니다."))
                return;
            var s = SettingsStore.Load<BkExtractSettings>("BKEXTRACT");
            int extracted = 0;

            if (Acad.IsConsole)
            {
                var ids = BkCore.SelectBlocksWithSettings<BkExtractSettings>(
                    "내부 객체를 빼낼 블록 선택", "BKEXTRACT", "블록 내부 객체 빼내기",
                    "블록 내부 객체를 모형 공간으로 꺼내고 블록 정의에서는 제거합니다.");
                if (ids == null || ids.Length == 0) return;

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var bid in ids)
                    {
                        if (!(tr.GetObject(bid, OpenMode.ForRead) is BlockReference br)) continue;
                        var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                        if (btr.IsFromExternalReference || btr.IsDependent) continue;

                        Entity targetEnt = null;
                        foreach (ObjectId eid in btr)
                        {
                            if (tr.GetObject(eid, OpenMode.ForRead) is Entity e && !(e is AttributeDefinition))
                            {
                                targetEnt = e;
                                break;
                            }
                        }
                        if (targetEnt != null)
                        {
                            var clone = (Entity)targetEnt.Clone();
                            clone.TransformBy(br.BlockTransform);
                            Acad.Add(tr, clone);
                            // 블록 내 객체가 최소 2개 이상일 때만 원본 제거 (빈 블록 방지)
                            int countInBtr = 0;
                            foreach (ObjectId _ in btr) countInBtr++;
                            if (countInBtr > 1)
                            {
                                targetEnt.UpgradeOpen();
                                targetEnt.Erase();
                            }
                            extracted++;
                        }
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Write($"\n블록 내부 객체 {extracted}개를 모형 공간으로 빼냈습니다.");
                return;
            }

            while (true)
            {
                var pno = new PromptNestedEntityOptions("\n블록에서 빼낼 내부 객체 선택 또는 [설정 변경(S)] <종료>: ")
                {
                    AllowNone = true,
                    AppendKeywordsToMessage = false,
                };
                pno.Keywords.Add("S");
                var res = Acad.Ed.GetNestedEntity(pno);
                if (res.Status == PromptStatus.Keyword && res.StringResult == "S")
                {
                    BkCore.ShowSettings<BkExtractSettings>("BKEXTRACT", "블록 내부 객체 빼내기",
                        "블록 내부 객체를 모형 공간으로 꺼내고 블록 정의에서는 제거합니다.");
                    s = SettingsStore.Load<BkExtractSettings>("BKEXTRACT");
                    continue;
                }
                if (res.Status != PromptStatus.OK) break;

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var ent = tr.GetObject(res.ObjectId, OpenMode.ForWrite) as Entity;
                    if (ent == null || ent is AttributeReference || ent is AttributeDefinition)
                    {
                        Acad.Write("\n속성 문자는 빼낼 수 없습니다.");
                        continue;
                    }

                    if (s.CopyToAllSameBlocks && res.GetContainers().Length > 0)
                    {
                        var topContainer = tr.GetObject(res.GetContainers().Last(), OpenMode.ForRead) as BlockReference;
                        if (topContainer != null)
                        {
                            var btrId = BkCore.EffectiveBtrId(topContainer);
                            var sameRefs = BkCore.FindBlockRefs(tr, Acad.Db, (b, _) => BkCore.EffectiveBtrId(b) == btrId, true);
                            foreach (var r in sameRefs)
                            {
                                var c = (Entity)ent.Clone();
                                c.TransformBy(r.BlockTransform);
                                Acad.Add(tr, c);
                            }
                        }
                    }
                    else
                    {
                        var clone = (Entity)ent.Clone();
                        clone.TransformBy(res.Transform);
                        Acad.Add(tr, clone);
                    }

                    ent.Erase();
                    extracted++;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Ed.Regen();
            }
            Acad.Write($"\n블록 내부 객체 {extracted}개를 빼냈습니다.");
        }

        // ═══════════════════════════════════════════════════════════════════
        // 4. BKERASE (블록 내부 객체 삭제)
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKERASE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void EraseEntityInBlock()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkEraseSettings>("BKERASE", "블록 내부 객체 삭제",
                    "블록 편집기를 열지 않고 블록 내부에서 선택한 객체를 즉시 삭제합니다."))
                return;
            var s = SettingsStore.Load<BkEraseSettings>("BKERASE");
            int erased = 0;

            if (Acad.IsConsole)
            {
                var ids = BkCore.SelectBlocksWithSettings<BkEraseSettings>(
                    "내부 객체를 삭제할 블록 선택", "BKERASE", "블록 내부 객체 삭제",
                    "블록 정의 내부의 객체를 삭제합니다.");
                if (ids == null || ids.Length == 0) return;

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var bid in ids)
                    {
                        if (!(tr.GetObject(bid, OpenMode.ForRead) is BlockReference br)) continue;
                        var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                        if (btr.IsFromExternalReference || btr.IsDependent) continue;

                        var candidates = new List<Entity>();
                        foreach (ObjectId eid in btr)
                        {
                            if (!(tr.GetObject(eid, OpenMode.ForRead) is Entity e) || e is AttributeDefinition) continue;
                            if (!string.IsNullOrWhiteSpace(s.LayerFilter) && !BkMath.WildcardMatch(e.Layer, s.LayerFilter))
                                continue;
                            candidates.Add(e);
                        }
                        if (candidates.Count > 1)
                        {
                            var last = candidates.Last();
                            last.UpgradeOpen();
                            last.Erase();
                            erased++;
                        }
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Write($"\n블록 내부 객체 {erased}개를 삭제했습니다.");
                return;
            }

            while (true)
            {
                var pno = new PromptNestedEntityOptions("\n블록 내부에서 삭제할 객체 선택 또는 [설정 변경(S)] <종료>: ")
                {
                    AllowNone = true,
                    AppendKeywordsToMessage = false,
                };
                pno.Keywords.Add("S");
                var res = Acad.Ed.GetNestedEntity(pno);
                if (res.Status == PromptStatus.Keyword && res.StringResult == "S")
                {
                    BkCore.ShowSettings<BkEraseSettings>("BKERASE", "블록 내부 객체 삭제",
                        "블록 편집기를 열지 않고 블록 내부에서 선택한 객체를 즉시 삭제합니다.");
                    s = SettingsStore.Load<BkEraseSettings>("BKERASE");
                    continue;
                }
                if (res.Status != PromptStatus.OK) break;

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var containers = res.GetContainers();
                    ObjectId targetToErase = res.ObjectId;
                    if (s.EraseSubBlockWhole && containers.Length >= 2)
                        targetToErase = containers[0]; // 가장 안쪽 하위 BlockReference 삭제

                    var ent = tr.GetObject(targetToErase, OpenMode.ForWrite) as Entity;
                    if (ent != null && !(ent is AttributeReference) && !(ent is AttributeDefinition))
                    {
                        ent.Erase();
                        erased++;
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Ed.Regen();
            }
            Acad.Write($"\n블록 내부 객체 {erased}개를 삭제했습니다.");
        }

        // ═══════════════════════════════════════════════════════════════════
        // 5. BKMATCHLY (블록과 내부 객체 레이어 맞춤)
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKMATCHLY", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void MatchBlockAndInnerLayer()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkMatchLayerSettings>(
                "내부 객체와 레이어를 맞출 블록 선택", "BKMATCHLY", "블록과 내부 객체 레이어 맞춤",
                "블록 참조의 레이어와 블록 내부 객체들의 레이어를 서로 같게 통일합니다.");
            if (ids == null || ids.Length == 0) return;

            var s = SettingsStore.Load<BkMatchLayerSettings>("BKMATCHLY");
            int count = 0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var visitedBtrs = new HashSet<ObjectId>();
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForWrite) is BlockReference br)) continue;
                    var btrId = BkCore.EffectiveBtrId(br);
                    var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                    if (btr.IsLayout || btr.IsFromExternalReference || btr.IsDependent) continue;

                    if (s.Direction == BkMatchLayerDir.InnerToBlock)
                    {
                        var targetLayerId = br.LayerId;
                        if (visitedBtrs.Add(btrId))
                        {
                            foreach (ObjectId eid in btr)
                            {
                                if (!(tr.GetObject(eid, OpenMode.ForWrite) is Entity ent)) continue;
                                if (s.ColorMode == BkColorTarget.Preserve)
                                    BkCore.PreserveEntityVisualProps(tr, ent);
                                ent.LayerId = targetLayerId;
                                if (s.ColorMode == BkColorTarget.ByLayer) ent.ColorIndex = 256;
                                else if (s.ColorMode == BkColorTarget.ByBlock) ent.ColorIndex = 0;
                            }
                        }
                        count++;
                    }
                    else
                    {
                        // 내부 주 객체 레이어로 블록 참조 레이어 변경
                        var layerCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        foreach (ObjectId eid in btr)
                        {
                            if (!(tr.GetObject(eid, OpenMode.ForRead) is Entity ent)) continue;
                            layerCounts[ent.Layer] = (layerCounts.TryGetValue(ent.Layer, out var c) ? c : 0) + 1;
                        }
                        if (layerCounts.Count > 0)
                        {
                            var mainLayer = layerCounts.OrderByDescending(kv => kv.Value).First().Key;
                            br.Layer = mainLayer;
                            count++;
                        }
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 {count}개의 레이어 맞춤을 완료했습니다.");
        }

        // ═══════════════════════════════════════════════════════════════════
        // 6. BKBACK (블록 안 객체 가리기, 해치 맨 뒤로)
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKBACK", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void SendWipeoutHatchToBackInBlocks()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkBackSettings>("BKBACK", "블록 안 객체 가리기, 해치 맨 뒤로",
                    "블록 정의 내부의 Wipeout과 Hatch를 블록 그리기 순서 맨 뒤로 이동시킵니다."))
                return;
            ObjectId[] picked = null;
            var im = Acad.Ed.SelectImplied();
            if (im.Status == PromptStatus.OK) picked = im.Value.GetObjectIds();
            if (picked == null)
            {
                while (true)
                {
                    var kw = BkCore.PickBlocks("객체 가리기·해치를 맨 뒤로 보낼 블록 선택 (엔터 = 전체 블록)", out picked, false);
                    if (kw == "S")
                    {
                        BkCore.ShowSettings<BkBackSettings>("BKBACK", "블록 안 객체 가리기, 해치 맨 뒤로",
                            "블록 정의 내부의 Wipeout과 Hatch를 블록 그리기 순서 맨 뒤로 이동시킵니다.");
                        continue;
                    }
                    break;
                }
            }

            var s = SettingsStore.Load<BkBackSettings>("BKBACK");
            int movedBlocks = 0, movedEntities = 0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var targetBtrs = new HashSet<ObjectId>();
                if (picked != null && picked.Length > 0)
                {
                    foreach (var id in picked)
                        if (tr.GetObject(id, OpenMode.ForRead) is BlockReference br)
                            targetBtrs.Add(BkCore.EffectiveBtrId(br));
                }
                else
                {
                    var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                    foreach (ObjectId btrId in bt)
                    {
                        var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                        if (!btr.IsLayout && !btr.IsFromExternalReference && !btr.IsDependent)
                            targetBtrs.Add(btrId);
                    }
                }

                foreach (var btrId in targetBtrs)
                {
                    var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                    if (btr.IsLayout || btr.IsFromExternalReference || btr.IsDependent) continue;

                    var toBottom = new ObjectIdCollection();
                    foreach (ObjectId eid in btr)
                    {
                        var ent = tr.GetObject(eid, OpenMode.ForRead) as Entity;
                        if (ent is Wipeout && s.MoveWipeout)
                        {
                            toBottom.Add(eid);
                        }
                        else if (ent is Hatch h && s.MoveHatch)
                        {
                            if (s.HatchMode == BkBackHatchMode.SolidOnly && !string.Equals(h.PatternName, "SOLID", StringComparison.OrdinalIgnoreCase))
                                continue;
                            if (s.HatchMode == BkBackHatchMode.SpecificPattern && !BkMath.WildcardMatch(h.PatternName, s.PatternNames))
                                continue;
                            toBottom.Add(eid);
                        }
                    }

                    if (toBottom.Count > 0)
                    {
                        var dot = (DrawOrderTable)tr.GetObject(btr.DrawOrderTableId, OpenMode.ForWrite);
                        dot.MoveToBottom(toBottom);
                        movedBlocks++;
                        movedEntities += toBottom.Count;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 {movedBlocks}종 내부의 해치·가리기 객체 {movedEntities}개를 맨 뒤로 보냈습니다.");
        }

        // ═══════════════════════════════════════════════════════════════════
        // 7. BKPASTEROT (블록으로 붙여넣은 후 회전)
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKPASTEROT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void PasteAsBlockAndRotate()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkPasteRotSettings>("BKPASTEROT", "블록으로 붙여넣은 후 회전",
                    "선택한 객체들을 블록으로 묶어 지정한 위치에 삽입하고 즉시 회전 각도를 적용합니다."))
                return;
            ObjectId[] ids = null;
            var im = Acad.Ed.SelectImplied();
            if (im.Status == PromptStatus.OK) ids = im.Value.GetObjectIds();
            while (ids == null)
            {
                var kw = Layer.LayerChangeCommands.SelectWithKeywords(
                    "블록으로 묶어 붙여넣고 회전할 객체 선택",
                    new[] { ("S", "설정 변경(S)") },
                    null,
                    out ids);
                if (kw == "S")
                {
                    BkCore.ShowSettings<BkPasteRotSettings>("BKPASTEROT", "블록으로 붙여넣은 후 회전",
                        "선택한 객체들을 블록으로 묶어 지정한 위치에 삽입하고 즉시 회전 각도를 적용합니다.");
                    continue;
                }
                if (ids == null) return;
            }
            if (ids.Length == 0) return;

            var s = SettingsStore.Load<BkPasteRotSettings>("BKPASTEROT");
            var insPt = Acad.GetPoint("블록으로 붙여넣을 삽입점 지정");
            if (insPt == null) return;

            var angDeg = Acad.GetDouble("회전 각도 입력(도)", s.DefaultAngleDeg, true) ?? s.DefaultAngleDeg;
            s.DefaultAngleDeg = angDeg;
            SettingsStore.Save("BKPASTEROT", s);

            string blockName;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var existing = BkCore.GetBlockNames(tr, Acad.Db, true, true);
                blockName = BkMath.NextUniqueName("PASTE_BLK", existing, paren: false, digits: 3);

                Point3d basePt = insPt.Value;
                if (BkCore.TryGetCombinedExtents(tr, ids, out var ext))
                {
                    var (cx, cy) = BkMath.AnchorPoint(ext.MinPoint.X, ext.MinPoint.Y, ext.MaxPoint.X, ext.MaxPoint.Y, BkAnchor.MiddleCenter);
                    basePt = new Point3d(cx, cy, 0);
                }

                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForWrite);
                var btr = new BlockTableRecord { Name = blockName, Origin = Point3d.Origin };
                var btrId = bt.Add(btr);
                global::DaonCad.Core.AnnotationFont.Register(tr, btr, true);

                var map = new IdMapping();
                Acad.Db.DeepCloneObjects(new ObjectIdCollection(ids), btrId, map, false);
                var shift = Matrix3d.Displacement(basePt.GetVectorTo(Point3d.Origin));
                foreach (IdPair p in map)
                {
                    if (p.IsPrimary && p.IsCloned && tr.GetObject(p.Value, OpenMode.ForWrite) is Entity ent)
                        ent.TransformBy(shift);
                }

                var br = BkCore.InsertBlockRef(tr, Acad.Db, Acad.Db.CurrentSpaceId, btrId, insPt.Value, new Scale3d(1, 1, 1), angDeg * Math.PI / 180.0);
                if (s.ExplodeAfter)
                    BkCore.ExplodeBlockRef(tr, Acad.Db, br, true, null, null, false, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 '{blockName}'을(를) 붙여넣고 {angDeg:0.##}° 회전했습니다.");
        }

        // ═══════════════════════════════════════════════════════════════════
        // 8. BKROTLINE (선에 맞춰 블록 회전)
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKROTLINE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void RotateBlocksToLine()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkRotLineSettings>(
                "선에 맞춰 회전할 블록 선택", "BKROTLINE", "선에 맞춰 블록 회전",
                "선택한 블록 참조들을 주변 선·폴리선·호의 접선 각도 또는 지정 각도에 맞춰 일괄 회전합니다.");
            if (ids == null || ids.Length == 0) return;

            var s = SettingsStore.Load<BkRotLineSettings>("BKROTLINE");
            ObjectId pickedCurveId = ObjectId.Null;
            if (s.Mode == BkRotLineMode.PickedLine)
            {
                pickedCurveId = Acad.PickCurve("회전 기준이 될 선·폴리선 선택", allowNone: true);
            }

            int rotated = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var curves = new List<Curve>();
                if (!pickedCurveId.IsNull && tr.GetObject(pickedCurveId, OpenMode.ForRead) is Curve pc)
                {
                    curves.Add(pc);
                }
                else if (s.Mode == BkRotLineMode.NearestLine || s.Mode == BkRotLineMode.PickedLine)
                {
                    var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                    foreach (ObjectId oid in space)
                    {
                        if (!(tr.GetObject(oid, OpenMode.ForRead) is Curve c)) continue;
                        if (!(c is Line || c is Polyline || c is Arc)) continue;
                        if (!string.IsNullOrWhiteSpace(s.LineLayerFilter) && !BkMath.WildcardMatch(c.Layer, s.LineLayerFilter))
                            continue;
                        curves.Add(c);
                    }
                }

                double addRad = s.AngleDeg * Math.PI / 180.0;
                double maxDist = s.SearchDistance > 0 ? s.SearchDistance : double.MaxValue;

                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForWrite) is BlockReference br)) continue;
                    var pivot = s.UseBoundingCenter ? BkCore.GetAnchorPoint(br, BkAnchor.MiddleCenter) : br.Position;

                    if (s.Mode == BkRotLineMode.FixedAngle)
                    {
                        br.Rotation = addRad;
                        rotated++;
                        continue;
                    }
                    if (s.Mode == BkRotLineMode.AddAngle)
                    {
                        br.Rotation = BkMath.NormalizeAngleRad(br.Rotation + addRad);
                        rotated++;
                        continue;
                    }

                    Curve bestCurve = null;
                    Point3d bestFoot = Point3d.Origin;
                    double bestDist = maxDist;

                    foreach (var c in curves)
                    {
                        try
                        {
                            var foot = c.GetClosestPointTo(pivot, false);
                            double d = foot.DistanceTo(pivot);
                            if (d <= bestDist)
                            {
                                bestDist = d;
                                bestFoot = foot;
                                bestCurve = c;
                            }
                        }
                        catch (System.Exception) { }
                    }

                    if (bestCurve != null)
                    {
                        double param = bestCurve.GetParameterAtPoint(bestFoot);
                        var deriv = bestCurve.GetFirstDerivative(param);
                        double targetRot = BkMath.NormalizeAngleRad(Math.Atan2(deriv.Y, deriv.X) + addRad);
                        br.Rotation = targetRot;
                        if (s.MoveToLine)
                            br.Position += (bestFoot - pivot);
                        rotated++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 {rotated}개를 선 각도에 맞춰 회전했습니다.");
        }

        // ═══════════════════════════════════════════════════════════════════
        // 9. BKTABLE (표 내부 블록 정렬)
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKTABLE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void AlignBlocksInTable()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkTableSettings>("BKTABLE", "표 내부 블록 정렬",
                    "표 격자 선들과 블록들을 선택해 각 블록이 속한 표 셀의 좌/중/우 및 상/중/하로 일괄 정렬합니다."))
                return;
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT,LINE,LWPOLYLINE") });
            ObjectId[] ids = null;
            var im = Acad.Ed.SelectImplied();
            if (im.Status == PromptStatus.OK) ids = im.Value.GetObjectIds();
            while (ids == null)
            {
                var kw = Layer.LayerChangeCommands.SelectWithKeywords(
                    "표 격자선과 정렬할 블록들을 함께 선택",
                    new[] { ("S", "설정 변경(S)") },
                    filter,
                    out ids);
                if (kw == "S")
                {
                    BkCore.ShowSettings<BkTableSettings>("BKTABLE", "표 내부 블록 정렬",
                        "표 격자 선들과 블록들을 선택해 각 블록이 속한 표 셀의 좌/중/우 및 상/중/하로 일괄 정렬합니다.");
                    continue;
                }
                if (ids == null) return;
            }
            if (ids.Length == 0) return;

            var s = SettingsStore.Load<BkTableSettings>("BKTABLE");
            int aligned = 0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var vLinesX = new List<double>();
                var hLinesY = new List<double>();
                var blocks = new List<BlockReference>();

                void AddSegment(Point3d a, Point3d b)
                {
                    double dx = Math.Abs(b.X - a.X);
                    double dy = Math.Abs(b.Y - a.Y);
                    if (dx < 1e-2 && dy > 1e-2) vLinesX.Add((a.X + b.X) * 0.5);
                    else if (dy < 1e-2 && dx > 1e-2) hLinesY.Add((a.Y + b.Y) * 0.5);
                }

                void ExtractLinesFromEntity(Entity ent)
                {
                    if (!string.IsNullOrWhiteSpace(s.TableLayerFilter) && !BkMath.WildcardMatch(ent.Layer, s.TableLayerFilter))
                        return;
                    if (ent is Line ln)
                    {
                        AddSegment(ln.StartPoint, ln.EndPoint);
                    }
                    else if (ent is Polyline pl)
                    {
                        int n = pl.NumberOfVertices;
                        int segs = pl.Closed ? n : n - 1;
                        for (int i = 0; i < segs; i++)
                            AddSegment(pl.GetPoint3dAt(i), pl.GetPoint3dAt((i + 1) % n));
                    }
                }

                foreach (var id in ids)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (ent is BlockReference br)
                        blocks.Add(br);
                    else if (ent != null)
                        ExtractLinesFromEntity(ent);
                }

                // 선택에 선이 없으면 현재 공간에서 표 격자선 자동 탐색
                if (vLinesX.Count < 2 || hLinesY.Count < 2)
                {
                    var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                    foreach (ObjectId oid in space)
                    {
                        if (tr.GetObject(oid, OpenMode.ForRead) is Entity ent && !(ent is BlockReference))
                            ExtractLinesFromEntity(ent);
                    }
                }

                foreach (var br in blocks)
                {
                    if (!BkMath.FindTableCell(br.Position.X, br.Position.Y, vLinesX, hLinesY,
                            out var left, out var right, out var bottom, out var top))
                        continue;

                    BkCore.TryGetExtents(br, out var ext);
                    var (nx, ny) = BkMath.AlignInCell(
                        br.Position.X, br.Position.Y,
                        ext.MinPoint.X, ext.MinPoint.Y, ext.MaxPoint.X, ext.MaxPoint.Y,
                        left, right, bottom, top,
                        s.HAlign, s.VAlign, s.Margin);

                    br.UpgradeOpen();
                    br.Position = new Point3d(nx, ny, br.Position.Z);
                    aligned++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n표 셀 내부 블록 {aligned}개를 정렬했습니다.");
        }

        // ═══════════════════════════════════════════════════════════════════
        // 10. BKMOVECEN (사각 두점 중심으로 블록 이동)
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKMOVECEN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void MoveBlockToRectCenter()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkMoveCenSettings>(
                "사각 중심으로 이동할 블록 선택", "BKMOVECEN", "사각 두점 중심으로 블록 이동",
                "선택한 블록을 지정한 사각형 대각선 두 점의 정중앙으로 이동합니다.");
            if (ids == null || ids.Length == 0) return;

            var p1 = Acad.GetPoint("사각형 첫 번째 모서리 점 지정");
            if (p1 == null) return;
            var p2 = Acad.GetPoint("사각형 반대쪽 대각선 점 지정", p1);
            if (p2 == null) return;

            var s = SettingsStore.Load<BkMoveCenSettings>("BKMOVECEN");
            int moved = 0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForWrite) is BlockReference br)) continue;
                    var refPt = s.UseBoundingCenter ? BkCore.GetAnchorPoint(br, BkAnchor.MiddleCenter) : br.Position;
                    var (_, _, nx, ny) = BkMath.MoveToRectCenter(
                        p1.Value.X, p1.Value.Y,
                        p2.Value.X, p2.Value.Y,
                        br.Position.X, br.Position.Y,
                        refPt.X, refPt.Y);
                    br.Position = new Point3d(nx, ny, br.Position.Z);
                    moved++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 {moved}개를 사각 두점의 정중앙으로 이동했습니다.");
        }

        // ═══════════════════════════════════════════════════════════════════
        // 11. BKROTTXT (문자 값으로 블록 회전)
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKROTTXT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void RotateBlocksByTextValue()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkRotTxtSettings>(
                "주변 문자 값으로 회전할 블록 선택", "BKROTTXT", "문자 값으로 블록 회전",
                "각 블록 주변에서 가장 가까운 문자의 숫자 각도값(도)을 읽어 블록을 일괄 회전합니다.");
            if (ids == null || ids.Length == 0) return;

            var s = SettingsStore.Load<BkRotTxtSettings>("BKROTTXT");
            int rotated = 0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var texts = new List<(double tx, double ty, string text)>();
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                foreach (ObjectId oid in space)
                {
                    var ent = tr.GetObject(oid, OpenMode.ForRead) as Entity;
                    if (ent is DBText dt && !string.IsNullOrWhiteSpace(dt.TextString))
                        texts.Add((dt.Position.X, dt.Position.Y, dt.TextString));
                    else if (ent is MText mt && !string.IsNullOrWhiteSpace(mt.Text))
                        texts.Add((mt.Location.X, mt.Location.Y, mt.Text));
                }

                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForWrite) is BlockReference br)) continue;
                    if (!BkMath.MatchNearestTextAngle(br.Position.X, br.Position.Y, texts, s.SearchDistance, out var deg))
                        continue;

                    double rad = (deg + s.AddAngleDeg) * Math.PI / 180.0;
                    br.Rotation = s.Cumulative ? BkMath.NormalizeAngleRad(br.Rotation + rad) : BkMath.NormalizeAngleRad(rad);
                    rotated++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 {rotated}개를 주변 문자 각도값으로 회전했습니다.");
        }

        // ═══════════════════════════════════════════════════════════════════
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKELEV", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void UpdateBlockElevation()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkElevSettings>(
                "지형 표고를 입력할 블록 선택", "BKELEV", "지형 표고로 블록 Z값·속성 입력",
                "도면 내 삼각망(3DFACE), 등고선, 점, 표고 문자로부터 블록 삽입점의 표고를 보간·추출하여 Z값과 속성에 일괄 반영합니다.");
            if (ids == null || ids.Length == 0) return;

            var s = SettingsStore.Load<BkElevSettings>("BKELEV");
            int updated = 0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var triangles = new List<(double x1, double y1, double z1, double x2, double y2, double z2, double x3, double y3, double z3)>();
                var samplePts = new List<(double x, double y, double z)>();

                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                foreach (ObjectId oid in space)
                {
                    var ent = tr.GetObject(oid, OpenMode.ForRead) as Entity;
                    switch (ent)
                    {
                        case Face f:
                            var v0 = f.GetVertexAt(0);
                            var v1 = f.GetVertexAt(1);
                            var v2 = f.GetVertexAt(2);
                            var v3 = f.GetVertexAt(3);
                            triangles.Add((v0.X, v0.Y, v0.Z, v1.X, v1.Y, v1.Z, v2.X, v2.Y, v2.Z));
                            if (v2.DistanceTo(v3) > 1e-6)
                                triangles.Add((v0.X, v0.Y, v0.Z, v2.X, v2.Y, v2.Z, v3.X, v3.Y, v3.Z));
                            break;
                        case DBPoint pt when Math.Abs(pt.Position.Z) > 1e-9:
                            samplePts.Add((pt.Position.X, pt.Position.Y, pt.Position.Z));
                            break;
                        case Polyline pl when Math.Abs(pl.Elevation) > 1e-9:
                            for (int i = 0; i < pl.NumberOfVertices; i++)
                            {
                                var p2 = pl.GetPoint2dAt(i);
                                samplePts.Add((p2.X, p2.Y, pl.Elevation));
                            }
                            break;
                        case Polyline3d pl3:
                            foreach (ObjectId vid in pl3)
                                if (tr.GetObject(vid, OpenMode.ForRead) is PolylineVertex3d pv)
                                    samplePts.Add((pv.Position.X, pv.Position.Y, pv.Position.Z));
                            break;
                        case DBText dt:
                            var tz = BkMath.ParseAngleFromText(dt.TextString);
                            if (tz.HasValue)
                                samplePts.Add((dt.Position.X, dt.Position.Y, tz.Value));
                            break;
                        case MText mt:
                            var mz = BkMath.ParseAngleFromText(mt.Text);
                            if (mz.HasValue)
                                samplePts.Add((mt.Location.X, mt.Location.Y, mz.Value));
                            break;
                    }
                }

                if (!string.IsNullOrWhiteSpace(s.ChangedLayer))
                    Layer.LayerDb.Ensure(tr, Acad.Db, s.ChangedLayer.Trim(), 7);

                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForWrite) is BlockReference br)) continue;
                    var elev = BkMath.InterpolateElevation(br.Position.X, br.Position.Y, triangles, samplePts, s.SearchRadius);
                    if (!elev.HasValue) continue;

                    double z = elev.Value;
                    if (s.UpdatePositionZ)
                        br.Position = new Point3d(br.Position.X, br.Position.Y, z);

                    var formatted = BkMath.FormatElevation(z, s.Prefix, s.Decimals, s.Suffix);
                    bool wroteAttr = false;

                    if (s.UpdateAttribute && br.AttributeCollection != null && br.AttributeCollection.Count > 0)
                    {
                        foreach (ObjectId attId in br.AttributeCollection)
                        {
                            if (!(tr.GetObject(attId, OpenMode.ForWrite) is AttributeReference ar)) continue;
                            if (string.IsNullOrWhiteSpace(s.AttributeTags) || BkMath.WildcardMatch(ar.Tag, s.AttributeTags))
                            {
                                ar.TextString = formatted;
                                ar.AdjustAlignment(Acad.Db);
                                wroteAttr = true;
                                break;
                            }
                        }
                        if (!wroteAttr)
                        {
                            // 매칭되는 태그가 없으면 첫 번째 속성에 기입
                            foreach (ObjectId attId in br.AttributeCollection)
                            {
                                if (tr.GetObject(attId, OpenMode.ForWrite) is AttributeReference ar)
                                {
                                    ar.TextString = formatted;
                                    ar.AdjustAlignment(Acad.Db);
                                    wroteAttr = true;
                                    break;
                                }
                            }
                        }
                    }

                    if (!wroteAttr && s.WriteSideTextIfNoAttr)
                    {
                        Acad.AddText(tr, new Point3d(br.Position.X + 1.0, br.Position.Y, z), 2.0, formatted, br.Layer);
                    }

                    if (!string.IsNullOrWhiteSpace(s.ChangedLayer))
                        br.Layer = s.ChangedLayer.Trim();

                    updated++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 {updated}개에 지형 표고(Z값·속성)를 입력했습니다.");
        }
    }
}

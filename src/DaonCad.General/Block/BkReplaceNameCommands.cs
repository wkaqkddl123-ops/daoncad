using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Bk.BkReplaceNameCommands))]

namespace DaonCad.General.Bk
{
    public enum BkChgMode
    {
        [Label("블록 및 내부 객체 레이어·색상 변경")] LayerAndColor,
        [Label("지정 블록으로 블록 교체")] ReplaceBlock,
        [Label("블록 내부 특정 색상만 다른 색으로 변경")] MapInnerColor,
    }

    public enum BkChgScope
    {
        [Label("블록 참조 + 내부 객체 모두")] Both,
        [Label("블록 내부 객체만")] InnerOnly,
        [Label("블록 참조만")] RefOnly,
    }

    public enum BkColorTarget
    {
        [Label("변경 없음")] Keep,
        [Label("ByLayer")] ByLayer,
        [Label("ByBlock")] ByBlock,
        [Label("보이는 색상 유지(Preserve)")] Preserve,
        [Label("지정 색상(ACI)")] CustomAci,
    }

    public sealed class BkChgSettings
    {
        [Setting("작업 모드", "변경 모드", Radio = true)] public BkChgMode Mode { get; set; } = BkChgMode.LayerAndColor;
        [Setting("적용 대상", "레이어·색상 변경", Radio = true)] public BkChgScope Scope { get; set; } = BkChgScope.Both;
        [Setting("변경할 레이어 (비우면 레이어 변경 안 함)", "레이어·색상 변경", Pick = PickKind.Layer)] public string TargetLayer { get; set; } = "";
        [Setting("색상 처리", "레이어·색상 변경", Radio = true)] public BkColorTarget ColorMode { get; set; } = BkColorTarget.ByLayer;
        [Setting("지정 색상 번호 (ACI 1~255)", "레이어·색상 변경")] public int CustomAci { get; set; } = 7;
        [Setting("내부 치수(Dimension) 제외", "필터 및 교체", Column = 1)] public bool SkipDims { get; set; }
        [Setting("내부 해치(Hatch) 제외", "필터 및 교체", Column = 1)] public bool SkipHatch { get; set; }
        [Setting("잠긴 레이어 객체 제외", "필터 및 교체", Column = 1)] public bool SkipLocked { get; set; } = true;
        [Setting("교체할 블록 이름 (블록 교체 모드)", "필터 및 교체", Column = 1)] public string ReplaceBlockName { get; set; } = "";
        [Setting("변경 전 내부 색상 (ACI 1~255)", "특정 색상 변경", Column = 1)] public int FromAci { get; set; } = 1;
        [Setting("변경 후 내부 색상 (ACI 1~255)", "특정 색상 변경", Column = 1)] public int ToAci { get; set; } = 8;
    }

    public sealed class BkRepSettings
    {
        [Setting("축척을 대상 블록대로 유지 (끄면 교체 블록 축척)", "교체 설정")] public bool KeepTargetScale { get; set; } = true;
        [Setting("회전을 대상 블록대로 유지 (끄면 교체 블록 회전)", "교체 설정")] public bool KeepTargetRotation { get; set; } = true;
        [Setting("레이어를 대상 블록대로 유지 (끄면 교체 블록 레이어)", "교체 설정")] public bool KeepTargetLayer { get; set; } = true;
        [Setting("같은 태그의 속성값 유지", "교체 설정")] public bool MatchAttributes { get; set; } = true;
        [Setting("잠긴 레이어 블록 제외", "교체 설정")] public bool SkipLocked { get; set; } = true;
        [Setting("축척 추가 배수 (대상 축척 × 배수)", "교체 설정", Column = 1)] public double ScaleMultiplier { get; set; } = 1.0;
        [Setting("교체될 대상 블록 이름 패턴 (비우면 선택한 블록)", "다중 도면 교체(BKREPDWG)", Column = 1)] public string TargetPattern { get; set; } = "";
        [Setting("교체할 외부 DWG 경로 (비우면 도면 내 블록 선택)", "다중 도면 교체(BKREPDWG)", Column = 1)] public string ExternalDwgPath { get; set; } = "";
    }

    public sealed class BkWriteNameSettings
    {
        [Setting("표기 위치", "이름 표기")] public BkAnchor Anchor { get; set; } = BkAnchor.Insertion;
        [Setting("문자 높이", "이름 표기", Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("문자 폭 비율", "이름 표기")] public double WidthFactor { get; set; } = 1.0;
        [Setting("경계 이격 간격 (문자 높이 배수)", "이름 표기")] public double GapFactor { get; set; } = 0.5;
        [Setting("머리말", "꾸미기 및 레이어", Column = 1)] public string Prefix { get; set; } = "";
        [Setting("꼬리말", "꾸미기 및 레이어", Column = 1)] public string Suffix { get; set; } = "";
        [Setting("문자 레이어 (비우면 현재 레이어)", "꾸미기 및 레이어", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("문자 색상 (ACI, 256=ByLayer)", "꾸미기 및 레이어", Column = 1)] public int ColorAci { get; set; } = 256;
        [Setting("블록 회전 각도대로 문자도 회전", "꾸미기 및 레이어", Column = 1)] public bool RotateWithBlock { get; set; }
    }

    public sealed class BkRenSettings
    {
        [Setting("선택한 블록 참조만 분리하여 이름 변경 (끄면 동일 블록 전체)", "이름 변경")] public bool SelectedOnly { get; set; }
        [Setting("블록 내부의 하위 블록도 이름 변경", "이름 변경")] public bool RenameNested { get; set; }
        [Setting("내부 ByLayer 객체의 현재 보이는 특성 유지", "이름 변경")] public bool PreserveByLayer { get; set; }
        [Setting("새 블록 이름 (콘솔/자동 실행 시 기본값)", "이름 변경")] public string DefaultNewName { get; set; } = "";
    }

    public sealed class BkRenAllSettings
    {
        [Setting("대상 블록 이름 패턴 (* = 전체)", "이름 규칙")] public string TargetPattern { get; set; } = "*";
        [Setting("찾을 문자열", "이름 규칙")] public string Find { get; set; } = "";
        [Setting("바꿀 문자열", "이름 규칙")] public string Replace { get; set; } = "";
        [Setting("머리말(접두사) 추가", "이름 규칙")] public string Prefix { get; set; } = "NEW_";
        [Setting("꼬리말(접미사) 추가", "이름 규칙")] public string Suffix { get; set; } = "";
        [Setting("일련번호 붙이기", "일련번호 및 충돌", Column = 1)] public bool AddSerial { get; set; }
        [Setting("시작 번호", "일련번호 및 충돌", Column = 1)] public int SerialStart { get; set; } = 1;
        [Setting("증분", "일련번호 및 충돌", Column = 1)] public int SerialStep { get; set; } = 1;
        [Setting("자릿수", "일련번호 및 충돌", Column = 1)] public int SerialDigits { get; set; } = 2;
        [Setting("외부참조 결합($0$) 정리", "일련번호 및 충돌", Column = 1)] public bool CleanXrefDollar { get; set; } = true;
        [Setting("$0$를 하이픈(-)으로 유지 (끄면 앞부분 삭제)", "일련번호 및 충돌", Column = 1)] public bool KeepXrefPrefix { get; set; }
        [Setting("이미 같은 이름이 있을 때 처리", "일련번호 및 충돌", Column = 1, Radio = true)] public BkNameConflict Conflict { get; set; } = BkNameConflict.AppendNumber;
    }

    public sealed class BkRenRndSettings
    {
        [Setting("날짜+시간 형식 이름 사용 (끄면 8자리 난수 이름)", "임의 이름 설정")] public bool DateTimeFormat { get; set; }
        [Setting("이름 머리말(접두사)", "임의 이름 설정")] public string Prefix { get; set; } = "BLK_";
        [Setting("선택한 블록들만 기존 블록에서 분리 (끄면 정의 자체 변경)", "임의 이름 설정")] public bool SelectedOnly { get; set; } = true;
        [Setting("블록 내부 하위 블록도 함께 변경", "임의 이름 설정")] public bool IncludeNested { get; set; } = true;
        [Setting("내부 ByLayer 객체의 현재 보이는 특성 유지", "임의 이름 설정")] public bool PreserveByLayer { get; set; }
    }

    public sealed class BkBaseSettings
    {
        [Setting("점을 직접 지정하지 않을 때 자동 기준점 위치", "기준점 설정")] public BkAnchor AutoAnchor { get; set; } = BkAnchor.MiddleCenter;
    }

    public sealed class BkTxtPropSettings
    {
        [Setting("문자 높이 변경", "문자 특성")] public bool ChangeHeight { get; set; } = true;
        [Setting("새 문자 높이", "문자 특성", Pick = PickKind.TextHeight)] public double Height { get; set; } = 2.5;
        [Setting("폭 비율 변경", "문자 특성")] public bool ChangeWidth { get; set; }
        [Setting("새 폭 비율", "문자 특성")] public double WidthFactor { get; set; } = 1.0;
        [Setting("문자 스타일 변경", "문자 특성")] public bool ChangeStyle { get; set; }
        [Setting("새 문자 스타일", "문자 특성", Pick = PickKind.TextStyle)] public string TextStyle { get; set; } = "";
        [Setting("레이어 변경", "레이어·색상·속성", Column = 1)] public bool ChangeLayer { get; set; }
        [Setting("새 레이어", "레이어·색상·속성", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("색상 변경", "레이어·색상·속성", Column = 1)] public bool ChangeColor { get; set; }
        [Setting("새 색상 (ACI, 256=ByLayer, 0=ByBlock)", "레이어·색상·속성", Column = 1)] public int ColorAci { get; set; } = 256;
        [Setting("속성(Attribute)도 함께 변경", "레이어·색상·속성", Column = 1)] public bool IncludeAttributes { get; set; } = true;
        [Setting("특정 속성 태그만 (쉼표 구분, 비우면 전체)", "레이어·색상·속성", Column = 1)] public string AttributeTagFilter { get; set; } = "";
        [Setting("블록 내부 일반 문자를 모두 삭제", "레이어·색상·속성", Column = 1)] public bool EraseInnerTexts { get; set; }
    }

    public sealed class BkLtypeSettings
    {
        [Setting("변경할 선종류 이름 (예: Continuous, ByLayer, ByBlock)", "선종류 설정")] public string TargetLinetype { get; set; } = "ByLayer";
        [Setting("특정 선종류만 변경 (비우면 모든 선종류)", "선종류 설정")] public string SourceLinetypeFilter { get; set; } = "";
        [Setting("선종류 축척(LinetypeScale)도 변경", "선종류 설정")] public bool ChangeScale { get; set; }
        [Setting("새 선종류 축척", "선종류 설정")] public double LinetypeScale { get; set; } = 1.0;
        [Setting("하위 중첩 블록 내부도 처리", "선종류 설정")] public bool IncludeNested { get; set; } = true;
    }

    public sealed class BkCircleSettings
    {
        [Setting("원(Circle) 객체를 블록으로 변환", "변환 대상")] public bool ConvertCircle { get; set; } = true;
        [Setting("도넛(Donut) 객체를 블록으로 변환", "변환 대상")] public bool ConvertDonut { get; set; } = true;
        [Setting("기존 블록 이름 사용 (비우면 새 원형 블록 자동 생성)", "블록 옵션")] public string ExistingBlockName { get; set; } = "";
        [Setting("기준 블록 지름 크기", "블록 옵션")] public double BaseSize { get; set; } = 1.0;
        [Setting("원/도넛 크기에 맞게 블록 축척 자동 조정", "블록 옵션", Column = 1)] public bool ScaleToFit { get; set; } = true;
        [Setting("변환 후 원본 원/도넛 객체 삭제", "블록 옵션", Column = 1)] public bool EraseOriginal { get; set; } = true;
    }

    public sealed class BkXrefSettings
    {
        [Setting("외부참조 DWG 저장 폴더 (비우면 도면 폴더/임시 폴더)", "외부참조 변환")] public string SaveFolder { get; set; } = "";
        [Setting("변환 후 외부참조 레이어 (비우면 기존 레이어 유지)", "외부참조 변환", Pick = PickKind.Layer)] public string TargetLayer { get; set; } = "";
        [Setting("상대 경로 사용 가능 시 상대 경로 적용", "외부참조 변환")] public bool PreferRelativePath { get; set; } = true;
    }

    public sealed class BkMirrorSettings
    {
        [Setting("대칭 방향", "제자리 Mirror", Radio = true)] public BkMirrorMode Mode { get; set; } = BkMirrorMode.LeftRight;
        [Setting("대칭 기준 위치 (블록 삽입점 또는 정중앙)", "제자리 Mirror")] public bool UseBoundingCenter { get; set; }
        [Setting("각도별 대칭 시 상하 대칭할 각도 (쉼표 구분, 도)", "각도별 대칭", Column = 1)] public string HorizontalAngles { get; set; } = "0,180";
        [Setting("각도 허용 오차 (도)", "각도별 대칭", Column = 1)] public double AngleTolerance { get; set; } = 1.0;
    }

    public sealed class BkWblockSettings
    {
        [Setting("저장할 폴더 경로 (비우면 현재 도면 폴더/임시 폴더)", "파일 저장")] public string SaveFolder { get; set; } = "";
        [Setting("동일 이름 파일 존재 시 덮어쓰기 (끄면 번호 부여)", "파일 저장")] public bool Overwrite { get; set; } = true;
    }

    /// <summary>
    /// 치수·블록 › 블록 (교체/이름 8 + 변경/변환 9 = 17개 명령)
    /// </summary>
    public sealed class BkReplaceNameCommands
    {
        // ═══════════════════════════════════════════════════════════════════
        // 1. 블록 교체/이름 (BKCHG, BKREP, BKREPDWG, BKWNAME, BKREN, BKRENALL, BKRENSEL, BKRENRND)
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKCHG", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ChangeBlockLayerColorOrReplace()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkChgSettings>(
                "레이어·색상을 변경하거나 교체할 블록 선택", "BKCHG", "블록 레이어, 색상 변경 및 교체",
                "블록 및 내부 객체의 레이어·색상을 일괄 변경하거나 다른 블록으로 교체합니다.");
            if (ids == null || ids.Length == 0) return;

            var s = SettingsStore.Load<BkChgSettings>("BKCHG");
            int count = 0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                if (s.Mode == BkChgMode.ReplaceBlock && !string.IsNullOrWhiteSpace(s.ReplaceBlockName) && bt.Has(s.ReplaceBlockName.Trim()))
                {
                    var repBtrId = bt[s.ReplaceBlockName.Trim()];
                    var repBtr = (BlockTableRecord)tr.GetObject(repBtrId, OpenMode.ForRead);
                    foreach (var id in ids)
                    {
                        if (!(tr.GetObject(id, OpenMode.ForWrite) is BlockReference br)) continue;
                        var attrs = BkCore.ReadAttributes(tr, br);
                        br.BlockTableRecord = repBtrId;
                        if (repBtr.HasAttributeDefinitions)
                            BkCore.SyncAttributes(tr, br, repBtr, attrs);
                        count++;
                    }
                }
                else
                {
                    ObjectId targetLayerId = ObjectId.Null;
                    if (!string.IsNullOrWhiteSpace(s.TargetLayer))
                        targetLayerId = Layer.LayerDb.Ensure(tr, Acad.Db, s.TargetLayer.Trim(), (short)Math.Max(1, Math.Min(255, s.CustomAci)));

                    var locked = s.SkipLocked ? Layer.LayerDb.Locked(tr, Acad.Db) : null;
                    var visitedBtrs = new HashSet<ObjectId>();

                    foreach (var id in ids)
                    {
                        if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br)) continue;
                        if (locked != null && locked.Contains(br.Layer)) continue;

                        if (s.Mode == BkChgMode.LayerAndColor && s.Scope != BkChgScope.InnerOnly)
                        {
                            ApplyEntityLayerColor(tr, br, targetLayerId, s);
                        }

                        var btrId = BkCore.EffectiveBtrId(br);
                        if (s.Scope != BkChgScope.RefOnly && visitedBtrs.Add(btrId))
                        {
                            ModifyBlockDefinitionEntities(tr, btrId, targetLayerId, locked, s, visitedBtrs);
                        }
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 {count}개의 레이어·색상 변경을 완료했습니다.");
        }

        private static void ModifyBlockDefinitionEntities(
            Transaction tr,
            ObjectId btrId,
            ObjectId targetLayerId,
            HashSet<string> locked,
            BkChgSettings s,
            HashSet<ObjectId> visited)
        {
            var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
            if (btr.IsLayout || btr.IsFromExternalReference || btr.IsDependent) return;

            foreach (ObjectId eid in btr)
            {
                if (!(tr.GetObject(eid, OpenMode.ForRead) is Entity ent)) continue;
                if (locked != null && locked.Contains(ent.Layer)) continue;
                if (s.SkipDims && ent is Dimension) continue;
                if (s.SkipHatch && ent is Hatch) continue;

                if (s.Mode == BkChgMode.MapInnerColor)
                {
                    if (ent.Color.ColorIndex == s.FromAci)
                    {
                        ent.UpgradeOpen();
                        ent.Color = Tx.TxDraw.Aci(s.ToAci);
                    }
                }
                else
                {
                    ApplyEntityLayerColor(tr, ent, targetLayerId, s);
                }

                if (ent is BlockReference childBr && visited.Add(childBr.BlockTableRecord))
                    ModifyBlockDefinitionEntities(tr, childBr.BlockTableRecord, targetLayerId, locked, s, visited);
            }
        }

        private static void ApplyEntityLayerColor(Transaction tr, Entity ent, ObjectId targetLayerId, BkChgSettings s)
        {
            if (!ent.IsWriteEnabled) ent.UpgradeOpen();
            if (s.ColorMode == BkColorTarget.Preserve)
                BkCore.PreserveEntityVisualProps(tr, ent);

            if (!targetLayerId.IsNull)
                ent.LayerId = targetLayerId;

            switch (s.ColorMode)
            {
                case BkColorTarget.ByLayer:
                    ent.ColorIndex = 256;
                    break;
                case BkColorTarget.ByBlock:
                    ent.ColorIndex = 0;
                    break;
                case BkColorTarget.CustomAci:
                    ent.Color = Tx.TxDraw.Aci(s.CustomAci);
                    break;
            }
        }

        [CommandMethod("DAONCAD", "BKREP", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ReplaceWithSelectedBlock()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkRepSettings>("BKREP", "선택 블록으로 블록 교체",
                    "교체할 기준 블록을 선택하고 대상 블록들을 선택해 위치·축척·회전·속성값을 유지하며 교체합니다."))
                return;
            ObjectId srcId = ObjectId.Null;
            while (srcId.IsNull)
            {
                srcId = BkCore.PickSingleBlock("교체할 기준(원본) 블록 선택 [설정 변경(S)]", out _, out var kw, ("S", "설정 변경(S)"));
                if (kw == "S")
                {
                    BkCore.ShowSettings<BkRepSettings>("BKREP", "선택 블록으로 블록 교체",
                        "교체할 기준 블록을 선택하고 대상 블록들을 선택해 위치·축척·회전·속성값을 유지하며 교체합니다.");
                    continue;
                }
                if (srcId.IsNull) return;
            }

            ObjectId[] targetIds = null;
            while (targetIds == null)
            {
                var kw = BkCore.PickBlocks("교체될 대상 블록들 선택", out targetIds, false, BkCore.BlocksFilter, ("E", "이름 패턴(E)"), ("N", "목록(N)"));
                if (kw == "S")
                {
                    BkCore.ShowSettings<BkRepSettings>("BKREP", "선택 블록으로 블록 교체",
                        "교체할 기준 블록을 선택하고 대상 블록들을 선택해 위치·축척·회전·속성값을 유지하며 교체합니다.");
                    continue;
                }
                if (kw == "E")
                {
                    var pat = Acad.GetString("대상 블록 이름 패턴 (예: A*): ", false);
                    if (!string.IsNullOrWhiteSpace(pat))
                    {
                        using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                        {
                            targetIds = BkCore.FindBlockRefs(tr, Acad.Db, (br, name) => BkMath.WildcardMatch(name, pat), true)
                                .Select(b => b.ObjectId).ToArray();
                        }
                    }
                    break;
                }
                if (kw == "N")
                {
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    {
                        var names = BkCore.GetBlockNames(tr, Acad.Db);
                        var chosen = ListPicker.Choose("교체될 대상 블록 이름 선택", names, multi: true);
                        if (chosen == null || chosen.Count == 0) return;
                        var set = new HashSet<string>(chosen.Select(i => names[i]), StringComparer.OrdinalIgnoreCase);
                        targetIds = BkCore.FindBlockRefs(tr, Acad.Db, (br, name) => set.Contains(name), true)
                            .Select(b => b.ObjectId).ToArray();
                    }
                    break;
                }
                if (targetIds == null) return;
            }

            if (targetIds == null || targetIds.Length == 0) return;
            var s = SettingsStore.Load<BkRepSettings>("BKREP");
            int replaced = 0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (!(tr.GetObject(srcId, OpenMode.ForRead) is BlockReference srcBr)) return;
                var srcBtrId = BkCore.EffectiveBtrId(srcBr);
                var srcBtr = (BlockTableRecord)tr.GetObject(srcBtrId, OpenMode.ForRead);
                var locked = s.SkipLocked ? Layer.LayerDb.Locked(tr, Acad.Db) : null;
                double mul = Math.Abs(s.ScaleMultiplier) > 1e-9 ? s.ScaleMultiplier : 1.0;

                foreach (var tid in targetIds)
                {
                    if (tid == srcId) continue;
                    if (!(tr.GetObject(tid, OpenMode.ForWrite) is BlockReference dstBr)) continue;
                    if (locked != null && locked.Contains(dstBr.Layer)) continue;

                    var savedAttrs = s.MatchAttributes ? BkCore.ReadAttributes(tr, dstBr) : null;
                    dstBr.BlockTableRecord = srcBtrId;
                    if (s.KeepTargetScale)
                    {
                        var sc = dstBr.ScaleFactors;
                        dstBr.ScaleFactors = new Scale3d(sc.X * mul, sc.Y * mul, sc.Z * mul);
                    }
                    else
                    {
                        dstBr.ScaleFactors = srcBr.ScaleFactors;
                    }
                    if (!s.KeepTargetRotation) dstBr.Rotation = srcBr.Rotation;
                    if (!s.KeepTargetLayer) dstBr.Layer = srcBr.Layer;

                    if (srcBtr.HasAttributeDefinitions)
                        BkCore.SyncAttributes(tr, dstBr, srcBtr, savedAttrs);
                    replaced++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n대상 블록 {replaced}개를 선택한 기준 블록으로 교체했습니다.");
        }

        [CommandMethod("DAONCAD", "BKREPDWG", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ReplaceBlocksInDrawings()
        {
            var s = SettingsStore.Load<BkRepSettings>("BKREPDWG");
            var targetIds = BkCore.SelectBlocksWithSettings<BkRepSettings>(
                "교체될 대상 블록 선택", "BKREPDWG", "여러 도면 블록 교체/재정의",
                "현재 도면 또는 여러 도면에서 특정 블록을 지정 블록이나 외부 DWG 파일로 일괄 교체합니다.");
            s = SettingsStore.Load<BkRepSettings>("BKREPDWG");

            ObjectId srcId = ObjectId.Null;
            if (string.IsNullOrWhiteSpace(s.ExternalDwgPath) || !File.Exists(s.ExternalDwgPath.Trim('"')))
            {
                srcId = BkCore.PickSingleBlock("교체할 새 기준 블록 선택", out _, out _);
                if (srcId.IsNull && (targetIds == null || targetIds.Length == 0)) return;
            }

            int count = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                ObjectId repBtrId = ObjectId.Null;
                if (!string.IsNullOrWhiteSpace(s.ExternalDwgPath) && File.Exists(s.ExternalDwgPath.Trim('"')))
                {
                    repBtrId = BkCore.ImportDwgAsBlock(tr, Acad.Db, s.ExternalDwgPath.Trim('"'), null, true);
                }
                else if (!srcId.IsNull && tr.GetObject(srcId, OpenMode.ForRead) is BlockReference srcBr)
                {
                    repBtrId = BkCore.EffectiveBtrId(srcBr);
                }

                if (repBtrId.IsNull) return;
                var repBtr = (BlockTableRecord)tr.GetObject(repBtrId, OpenMode.ForRead);
                var targetNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (targetIds != null)
                {
                    foreach (var tid in targetIds)
                        if (tr.GetObject(tid, OpenMode.ForRead) is BlockReference br)
                            targetNames.Add(BkCore.EffectiveName(tr, br));
                }

                var refs = BkCore.FindBlockRefs(tr, Acad.Db, (br, name) =>
                    targetNames.Contains(name) || (!string.IsNullOrWhiteSpace(s.TargetPattern) && BkMath.WildcardMatch(name, s.TargetPattern)),
                    false, s.SkipLocked);

                double mul = Math.Abs(s.ScaleMultiplier) > 1e-9 ? s.ScaleMultiplier : 1.0;
                foreach (var dstBr in refs)
                {
                    if (dstBr.ObjectId == srcId) continue;
                    dstBr.UpgradeOpen();
                    var attrs = s.MatchAttributes ? BkCore.ReadAttributes(tr, dstBr) : null;
                    dstBr.BlockTableRecord = repBtrId;
                    if (Math.Abs(mul - 1.0) > 1e-9)
                    {
                        var sc = dstBr.ScaleFactors;
                        dstBr.ScaleFactors = new Scale3d(sc.X * mul, sc.Y * mul, sc.Z * mul);
                    }
                    if (repBtr.HasAttributeDefinitions)
                        BkCore.SyncAttributes(tr, dstBr, repBtr, attrs);
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n도면 내 블록 {count}개를 일괄 교체했습니다.");
        }

        [CommandMethod("DAONCAD", "BKWNAME", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void WriteBlockNames()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkWriteNameSettings>(
                "블록 이름을 표기할 블록 선택", "BKWNAME", "블록 이름 쓰기",
                "선택한 블록 참조들의 삽입점 또는 외곽 경계 위치에 블록 이름을 문자로 표기합니다.");
            if (ids == null || ids.Length == 0) return;

            var s = SettingsStore.Load<BkWriteNameSettings>("BKWNAME");
            int written = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                string layer = !string.IsNullOrWhiteSpace(s.Layer) ? s.Layer.Trim() : null;
                if (layer != null) Acad.EnsureLayer(tr, layer, 7);
                var col = Tx.TxDraw.Aci(s.ColorAci);
                double h = s.TextHeight > 0 ? s.TextHeight : 2.5;
                double gap = h * s.GapFactor;

                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br)) continue;
                    var name = (s.Prefix ?? "") + BkCore.EffectiveName(tr, br) + (s.Suffix ?? "");
                    var pt = BkCore.GetAnchorPoint(br, s.Anchor);
                    if (s.Anchor == BkAnchor.TopLeft || s.Anchor == BkAnchor.TopCenter || s.Anchor == BkAnchor.TopRight)
                        pt = new Point3d(pt.X, pt.Y + gap, pt.Z);
                    else if (s.Anchor == BkAnchor.BottomLeft || s.Anchor == BkAnchor.BottomCenter || s.Anchor == BkAnchor.BottomRight)
                        pt = new Point3d(pt.X, pt.Y - gap - h, pt.Z);
                    else if (s.Anchor == BkAnchor.MiddleRight)
                        pt = new Point3d(pt.X + gap, pt.Y, pt.Z);
                    else if (s.Anchor == BkAnchor.MiddleLeft)
                        pt = new Point3d(pt.X - gap, pt.Y, pt.Z);

                    double rot = s.RotateWithBlock ? br.Rotation : 0.0;
                    var dt = Tx.TxCore.NewText(tr, name, pt, h, rot, layer ?? br.Layer, ObjectId.Null,
                        TextHorizontalMode.TextLeft, TextVerticalMode.TextBase, s.WidthFactor > 0 ? s.WidthFactor : 1.0);
                    dt.Color = col;
                    written++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 {written}개의 이름을 도면에 표기했습니다.");
        }

        [CommandMethod("DAONCAD", "BKREN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void RenameBlock()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkRenSettings>("BKREN", "블록 이름 변경",
                    "선택한 블록의 정의 이름을 새 이름으로 변경합니다."))
                return;
            ObjectId id = ObjectId.Null;
            var im = Acad.Ed.SelectImplied();
            if (im.Status == PromptStatus.OK && im.Value.Count > 0)
                id = im.Value.GetObjectIds()[0];
            while (id.IsNull)
            {
                id = BkCore.PickSingleBlock("이름을 변경할 블록 선택 [설정 변경(S)]", out _, out var kw, ("S", "설정 변경(S)"));
                if (kw == "S")
                {
                    BkCore.ShowSettings<BkRenSettings>("BKREN", "블록 이름 변경",
                        "선택한 블록의 정의 이름을 새 이름으로 변경합니다.");
                    continue;
                }
                if (id.IsNull) return;
            }

            var s = SettingsStore.Load<BkRenSettings>("BKREN");
            var newNameInput = Acad.GetString("새 블록 이름 입력: ", false);
            if (string.IsNullOrWhiteSpace(newNameInput))
                newNameInput = s.DefaultNewName;

            string oldName, finalName;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (!(tr.GetObject(id, OpenMode.ForWrite) is BlockReference br)) return;
                var btrId = BkCore.EffectiveBtrId(br);
                var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForWrite);
                if (btr.IsFromExternalReference || btr.IsDependent || btr.IsLayout)
                {
                    Acad.Write("\n외부참조 또는 종속 블록은 이름을 변경할 수 없습니다.");
                    return;
                }
                oldName = btr.Name;
                var existing = BkCore.GetBlockNames(tr, Acad.Db, true, true);
                var targetRaw = string.IsNullOrWhiteSpace(newNameInput) ? oldName + "_REN" : newNameInput.Trim();
                finalName = BkMath.NextUniqueName(targetRaw, existing, paren: true, digits: 1, allowBaseIfFree: true);

                if (s.SelectedOnly)
                {
                    var clonedBtrId = BkCore.CloneDefinition(tr, Acad.Db, btrId, finalName, s.PreserveByLayer, s.RenameNested);
                    br.BlockTableRecord = clonedBtrId;
                }
                else
                {
                    btr.Name = finalName;
                    if (s.PreserveByLayer)
                    {
                        foreach (ObjectId eid in btr)
                            if (tr.GetObject(eid, OpenMode.ForWrite) is Entity ent)
                                BkCore.PreserveEntityVisualProps(tr, ent);
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 이름을 '{oldName}' → '{finalName}'(으)로 변경했습니다.");
        }

        [CommandMethod("DAONCAD", "BKRENALL", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void RenameBlocksBatch()
        {
            var s = SettingsStore.Load<BkRenAllSettings>("BKRENALL");
            if (SettingsDialog.Show("BKRENALL", "블록 이름 일괄 변경",
                    "찾기/바꾸기, 머리말/꼬리말, 일련번호, $0$ 제거 규칙으로 도면 내 여러 블록 이름을 한꺼번에 변경합니다.",
                    s, new[] { new DialogAction("run", "실행") }) == null)
                return;
            s = SettingsStore.Load<BkRenAllSettings>("BKRENALL");

            int renamed = 0, merged = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var allNames = BkCore.GetBlockNames(tr, Acad.Db, false, false);
                var targets = allNames.Where(n => BkMath.WildcardMatch(n, s.TargetPattern)).ToList();

                // $0$ 정리 선행
                var cleanedTargets = targets.Select(n => s.CleanXrefDollar ? BkMath.CleanXrefBoundName(n, s.KeepXrefPrefix) : n).ToList();
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);

                var plan = BkMath.PlanBatchRename(
                    targets, allNames,
                    s.Find, s.Replace, s.Prefix, s.Suffix,
                    s.AddSerial, s.SerialStart, s.SerialStep, s.SerialDigits,
                    s.Conflict);

                foreach (var (from, to, isMerge) in plan)
                {
                    if (!bt.Has(from)) continue;
                    var fromBtrId = bt[from];
                    if (isMerge && bt.Has(to))
                    {
                        var toBtrId = bt[to];
                        var toBtr = (BlockTableRecord)tr.GetObject(toBtrId, OpenMode.ForRead);
                        var refs = BkCore.FindBlockRefs(tr, Acad.Db, (br, name) => string.Equals(name, from, StringComparison.OrdinalIgnoreCase));
                        foreach (var br in refs)
                        {
                            br.UpgradeOpen();
                            var attrs = BkCore.ReadAttributes(tr, br);
                            br.BlockTableRecord = toBtrId;
                            if (toBtr.HasAttributeDefinitions)
                                BkCore.SyncAttributes(tr, br, toBtr, attrs);
                        }
                        BkCore.PurgeUnusedBlocks(tr, Acad.Db, new[] { fromBtrId });
                        merged++;
                    }
                    else if (!bt.Has(to))
                    {
                        var btr = (BlockTableRecord)tr.GetObject(fromBtrId, OpenMode.ForWrite);
                        btr.Name = to;
                        renamed++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 이름 {renamed}개 변경, {merged}개 통합을 완료했습니다.");
        }

        [CommandMethod("DAONCAD", "BKRENSEL", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void RenameSelectedBlocksOnly()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkRenSettings>(
                "다른 이름으로 분리할 블록들 선택", "BKRENSEL", "선택 블록들만 다른 이름 변경",
                "같은 블록 중 선택한 블록 참조들만 새로운 블록 정의로 복제·분리하여 이름을 따로 부여합니다.");
            if (ids == null || ids.Length == 0) return;

            var s = SettingsStore.Load<BkRenSettings>("BKRENSEL");
            var baseInput = Acad.GetString("새 블록 기본 이름 입력 (엔터 = 원래이름(번호) 자동): ", false);

            int changed = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var byBtr = ids
                    .Select(id => tr.GetObject(id, OpenMode.ForRead) as BlockReference)
                    .Where(br => br != null)
                    .GroupBy(BkCore.EffectiveBtrId);

                foreach (var grp in byBtr)
                {
                    var srcBtr = (BlockTableRecord)tr.GetObject(grp.Key, OpenMode.ForRead);
                    if (srcBtr.IsFromExternalReference || srcBtr.IsDependent) continue;

                    var existing = BkCore.GetBlockNames(tr, Acad.Db, true, true);
                    var seedName = !string.IsNullOrWhiteSpace(baseInput) ? baseInput.Trim() : srcBtr.Name;
                    var newName = BkMath.NextUniqueName(seedName, existing, paren: true, digits: 1, allowBaseIfFree: !string.IsNullOrWhiteSpace(baseInput));
                    var newBtrId = BkCore.CloneDefinition(tr, Acad.Db, grp.Key, newName, s.PreserveByLayer, s.RenameNested);
                    var newBtr = (BlockTableRecord)tr.GetObject(newBtrId, OpenMode.ForRead);

                    foreach (var br in grp)
                    {
                        br.UpgradeOpen();
                        var attrs = BkCore.ReadAttributes(tr, br);
                        br.BlockTableRecord = newBtrId;
                        if (newBtr.HasAttributeDefinitions)
                            BkCore.SyncAttributes(tr, br, newBtr, attrs);
                        changed++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n선택한 블록 참조 {changed}개만 새 이름으로 분리 변경했습니다.");
        }

        [CommandMethod("DAONCAD", "BKRENRND", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void RenameBlocksRandomly()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkRenRndSettings>(
                "임의 이름으로 변경할 블록들 선택", "BKRENRND", "블록 이름 임의 이름으로 변경",
                "선택한 블록들의 이름을 겹치지 않는 난수 또는 날짜시간 형식의 임의 이름으로 즉시 변경합니다.");
            if (ids == null || ids.Length == 0) return;

            var s = SettingsStore.Load<BkRenRndSettings>("BKRENRND");
            int count = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var groups = ids
                    .Select(id => tr.GetObject(id, OpenMode.ForRead) as BlockReference)
                    .Where(br => br != null)
                    .GroupBy(BkCore.EffectiveBtrId);

                int seed = Environment.TickCount;
                foreach (var grp in groups)
                {
                    var srcBtr = (BlockTableRecord)tr.GetObject(grp.Key, OpenMode.ForWrite);
                    if (srcBtr.IsFromExternalReference || srcBtr.IsDependent || srcBtr.IsLayout) continue;

                    var existing = BkCore.GetBlockNames(tr, Acad.Db, true, true);
                    var rndName = BkMath.RandomName(s.Prefix, seed++, s.DateTimeFormat, DateTime.Now, existing);

                    if (s.SelectedOnly)
                    {
                        var newBtrId = BkCore.CloneDefinition(tr, Acad.Db, grp.Key, rndName, s.PreserveByLayer, s.IncludeNested);
                        foreach (var br in grp)
                        {
                            br.UpgradeOpen();
                            br.BlockTableRecord = newBtrId;
                        }
                    }
                    else
                    {
                        srcBtr.Name = rndName;
                        if (s.PreserveByLayer)
                        {
                            foreach (ObjectId eid in srcBtr)
                                if (tr.GetObject(eid, OpenMode.ForWrite) is Entity ent)
                                    BkCore.PreserveEntityVisualProps(tr, ent);
                        }
                    }
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 {count}종을 임의 이름으로 변경했습니다.");
        }

        // ═══════════════════════════════════════════════════════════════════
        // 2. 블록 변경/변환 (BKBASE, BKSCALE, BKTXTP, BKLTYPE, BKCIRCLE, BKXREF, BKDYN, BKMIRROR, BKWBLOCK)
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKBASE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ChangeBlockBasePoint()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkBaseSettings>("BKBASE", "블록 기준점 변경",
                    "도면상 블록 위치를 그대로 유지하면서 블록의 삽입 기준점을 새 위치로 변경합니다."))
                return;
            ObjectId id = ObjectId.Null;
            var im = Acad.Ed.SelectImplied();
            if (im.Status == PromptStatus.OK && im.Value.Count > 0)
                id = im.Value.GetObjectIds()[0];
            while (id.IsNull)
            {
                id = BkCore.PickSingleBlock("기준점을 변경할 블록 선택 [설정 변경(S)]", out _, out var kw, ("S", "설정 변경(S)"));
                if (kw == "S")
                {
                    BkCore.ShowSettings<BkBaseSettings>("BKBASE", "블록 기준점 변경",
                        "도면상 블록 위치를 그대로 유지하면서 블록의 삽입 기준점을 새 위치로 변경합니다.");
                    continue;
                }
                if (id.IsNull) return;
            }

            var s = SettingsStore.Load<BkBaseSettings>("BKBASE");
            var newPt = Acad.GetPoint("새 기준점 지정 (엔터 = 외곽 중심 자동)");

            int updated;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br)) return;
                var btrId = BkCore.EffectiveBtrId(br);
                Point3d targetWorld = newPt ?? BkCore.GetAnchorPoint(br, s.AutoAnchor);

                var (lx, ly) = BkMath.WorldToLocalDelta(
                    br.Position.X, br.Position.Y,
                    br.ScaleFactors.X, br.ScaleFactors.Y,
                    br.Rotation,
                    targetWorld.X, targetWorld.Y);
                updated = BkCore.ChangeBasePoint(tr, Acad.Db, btrId, new Vector3d(lx, ly, 0));
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 기준점을 변경하고 도면 내 참조 {updated}개의 위치를 보정했습니다.");
        }

        [CommandMethod("DAONCAD", "BKSCALE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ChangeBlockScale()
        {
            BkCore.PickBlocks("축척을 변경할 블록들 선택", out var ids);
            if (ids == null || ids.Length == 0) return;

            var input = Acad.GetString("변경할 축척 입력 (예: 2 = 절대값, 2x = 현재축척×2배) <1>: ", false);
            if (input == null) return;
            if (string.IsNullOrWhiteSpace(input)) input = "1";

            int count = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForWrite) is BlockReference br)) continue;
                    double curX = Math.Abs(br.ScaleFactors.X) > 1e-9 ? Math.Abs(br.ScaleFactors.X) : 1.0;
                    var parsed = Dm.DmMath.ParseScale(input, curX);
                    if (!parsed.HasValue || parsed.Value <= 1e-9) continue;

                    double ratio = parsed.Value / curX;
                    var sc = br.ScaleFactors;
                    br.ScaleFactors = new Scale3d(
                        (sc.X < 0 ? -1 : 1) * Math.Abs(sc.X) * ratio,
                        (sc.Y < 0 ? -1 : 1) * Math.Abs(sc.Y) * ratio,
                        (sc.Z < 0 ? -1 : 1) * Math.Abs(sc.Z) * ratio);
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 {count}개의 축척을 변경했습니다.");
        }

        [CommandMethod("DAONCAD", "BKTXTP", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ChangeBlockTextProperties()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkTxtPropSettings>(
                "내부 문자 특성을 변경할 블록 선택", "BKTXTP", "블록 내부 문자 특성 변경",
                "블록 정의 내부의 문자(DBText, MText) 및 속성(Attribute)의 높이·폭비율·스타일·레이어·색상을 변경하거나 삭제합니다.");
            if (ids == null || ids.Length == 0) return;

            var s = SettingsStore.Load<BkTxtPropSettings>("BKTXTP");
            int modified = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                ObjectId styleId = ObjectId.Null;
                if (s.ChangeStyle && !string.IsNullOrWhiteSpace(s.TextStyle))
                {
                    var tst = (TextStyleTable)tr.GetObject(Acad.Db.TextStyleTableId, OpenMode.ForRead);
                    if (tst.Has(s.TextStyle.Trim())) styleId = tst[s.TextStyle.Trim()];
                }
                ObjectId layerId = ObjectId.Null;
                if (s.ChangeLayer && !string.IsNullOrWhiteSpace(s.Layer))
                    layerId = Layer.LayerDb.Ensure(tr, Acad.Db, s.Layer.Trim(), 7);
                var col = s.ChangeColor ? Tx.TxDraw.Aci(s.ColorAci) : null;

                var visitedBtrs = new HashSet<ObjectId>();
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br)) continue;
                    var btrId = BkCore.EffectiveBtrId(br);
                    if (visitedBtrs.Add(btrId))
                    {
                        var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                        if (!btr.IsFromExternalReference && !btr.IsDependent && !btr.IsLayout)
                        {
                            foreach (ObjectId eid in btr)
                            {
                                var ent = tr.GetObject(eid, OpenMode.ForRead) as Entity;
                                if (ent is AttributeDefinition ad)
                                {
                                    if (!s.IncludeAttributes) continue;
                                    if (!string.IsNullOrWhiteSpace(s.AttributeTagFilter) && !BkMath.WildcardMatch(ad.Tag, s.AttributeTagFilter))
                                        continue;
                                    ad.UpgradeOpen();
                                    if (s.ChangeHeight && s.Height > 0) ad.Height = s.Height;
                                    if (s.ChangeWidth && s.WidthFactor > 0) ad.WidthFactor = s.WidthFactor;
                                    if (!styleId.IsNull) ad.TextStyleId = styleId;
                                    if (!layerId.IsNull) ad.LayerId = layerId;
                                    if (col != null) ad.Color = col;
                                    modified++;
                                }
                                else if (ent is DBText dt)
                                {
                                    dt.UpgradeOpen();
                                    if (s.EraseInnerTexts) { dt.Erase(); modified++; continue; }
                                    if (s.ChangeHeight && s.Height > 0) dt.Height = s.Height;
                                    if (s.ChangeWidth && s.WidthFactor > 0) dt.WidthFactor = s.WidthFactor;
                                    if (!styleId.IsNull) dt.TextStyleId = styleId;
                                    if (!layerId.IsNull) dt.LayerId = layerId;
                                    if (col != null) dt.Color = col;
                                    dt.AdjustAlignment(Acad.Db);
                                    modified++;
                                }
                                else if (ent is MText mt)
                                {
                                    mt.UpgradeOpen();
                                    if (s.EraseInnerTexts) { mt.Erase(); modified++; continue; }
                                    if (s.ChangeHeight && s.Height > 0) mt.TextHeight = s.Height;
                                    if (!styleId.IsNull) mt.TextStyleId = styleId;
                                    if (!layerId.IsNull) mt.LayerId = layerId;
                                    if (col != null) mt.Color = col;
                                    modified++;
                                }
                            }
                        }
                    }

                    if (s.IncludeAttributes && br.AttributeCollection != null)
                    {
                        foreach (ObjectId attId in br.AttributeCollection)
                        {
                            if (!(tr.GetObject(attId, OpenMode.ForWrite) is AttributeReference ar)) continue;
                            if (!string.IsNullOrWhiteSpace(s.AttributeTagFilter) && !BkMath.WildcardMatch(ar.Tag, s.AttributeTagFilter))
                                continue;
                            if (s.ChangeHeight && s.Height > 0) ar.Height = s.Height;
                            if (s.ChangeWidth && s.WidthFactor > 0) ar.WidthFactor = s.WidthFactor;
                            if (!styleId.IsNull) ar.TextStyleId = styleId;
                            if (!layerId.IsNull) ar.LayerId = layerId;
                            if (col != null) ar.Color = col;
                            ar.AdjustAlignment(Acad.Db);
                            modified++;
                        }
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 내부 문자·속성 {modified}개를 변경했습니다.");
        }

        [CommandMethod("DAONCAD", "BKLTYPE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ChangeBlockLinetype()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkLtypeSettings>(
                "내부 선종류를 변경할 블록 선택", "BKLTYPE", "블록 내부 객체 선종류 변경",
                "선택한 블록 정의 내부 객체들의 선종류 및 선종류 축척을 일괄 변경합니다.");
            if (ids == null || ids.Length == 0) return;

            var s = SettingsStore.Load<BkLtypeSettings>("BKLTYPE");
            int modified = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ltt = (LinetypeTable)tr.GetObject(Acad.Db.LinetypeTableId, OpenMode.ForRead);
                string ltName = string.IsNullOrWhiteSpace(s.TargetLinetype) ? "ByLayer" : s.TargetLinetype.Trim();
                if (!ltt.Has(ltName))
                {
                    try { Acad.Db.LoadLineTypeFile(ltName, "acad.lin"); } catch (System.Exception) { ltName = "ByLayer"; }
                }

                var visited = new HashSet<ObjectId>();
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br)) continue;
                    var btrId = BkCore.EffectiveBtrId(br);
                    if (visited.Add(btrId))
                        modified += ApplyLinetypeInBtr(tr, btrId, ltName, s, visited);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 내부 객체 {modified}개의 선종류를 변경했습니다.");
        }

        private static int ApplyLinetypeInBtr(Transaction tr, ObjectId btrId, string ltName, BkLtypeSettings s, HashSet<ObjectId> visited)
        {
            var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
            if (btr.IsLayout || btr.IsFromExternalReference || btr.IsDependent) return 0;

            int cnt = 0;
            foreach (ObjectId eid in btr)
            {
                if (!(tr.GetObject(eid, OpenMode.ForWrite) is Entity ent)) continue;
                if (string.IsNullOrWhiteSpace(s.SourceLinetypeFilter) || BkMath.WildcardMatch(ent.Linetype, s.SourceLinetypeFilter))
                {
                    ent.Linetype = ltName;
                    if (s.ChangeScale && s.LinetypeScale > 0)
                        ent.LinetypeScale = s.LinetypeScale;
                    cnt++;
                }
                if (s.IncludeNested && ent is BlockReference childBr && visited.Add(childBr.BlockTableRecord))
                    cnt += ApplyLinetypeInBtr(tr, childBr.BlockTableRecord, ltName, s, visited);
            }
            return cnt;
        }

        [CommandMethod("DAONCAD", "BKCIRCLE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ConvertCircleDonutToBlock()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkCircleSettings>("BKCIRCLE", "원, 도넛을 블록으로 변경",
                    "선택한 원(Circle) 및 도넛(Donut) 객체를 중심 위치의 블록 참조로 일괄 변환합니다."))
                return;
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "CIRCLE,LWPOLYLINE") });
            ObjectId[] ids = null;
            var im = Acad.Ed.SelectImplied();
            if (im.Status == PromptStatus.OK) ids = im.Value.GetObjectIds();
            while (ids == null)
            {
                var kw = Layer.LayerChangeCommands.SelectWithKeywords(
                    "블록으로 변환할 원·도넛 선택",
                    new[] { ("S", "설정 변경(S)") },
                    filter,
                    out ids);
                if (kw == "S")
                {
                    BkCore.ShowSettings<BkCircleSettings>("BKCIRCLE", "원, 도넛을 블록으로 변경",
                        "선택한 원(Circle) 및 도넛(Donut) 객체를 중심 위치의 블록 참조로 일괄 변환합니다.");
                    continue;
                }
                if (ids == null) return;
            }
            if (ids.Length == 0) return;

            var s = SettingsStore.Load<BkCircleSettings>("BKCIRCLE");
            int converted = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                ObjectId btrId = ObjectId.Null;
                double baseDia = s.BaseSize > 1e-9 ? s.BaseSize : 1.0;

                if (!string.IsNullOrWhiteSpace(s.ExistingBlockName) && bt.Has(s.ExistingBlockName.Trim()))
                {
                    btrId = bt[s.ExistingBlockName.Trim()];
                }
                else
                {
                    var existing = BkCore.GetBlockNames(tr, Acad.Db, true, true);
                    var newName = BkMath.NextUniqueName("DAON_CIR", existing, paren: false, digits: 2);
                    bt.UpgradeOpen();
                    var btr = new BlockTableRecord { Name = newName, Origin = Point3d.Origin };
                    btrId = bt.Add(btr);
                    global::DaonCad.Core.AnnotationFont.Register(tr, btr, true);

                    var c = new Circle(Point3d.Origin, Vector3d.ZAxis, baseDia * 0.5) { Layer = "0", ColorIndex = 0 };
                    btr.AppendEntity(c);
                    global::DaonCad.Core.AnnotationFont.Register(tr, c, true);
                }

                foreach (var id in ids)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    Point3d center;
                    double dia;

                    if (ent is Circle cir && s.ConvertCircle)
                    {
                        center = cir.Center;
                        dia = cir.Radius * 2.0;
                    }
                    else if (ent is Polyline pl && s.ConvertDonut)
                    {
                        var verts = new List<(double x, double y, double bulge, double width)>();
                        for (int i = 0; i < pl.NumberOfVertices; i++)
                        {
                            var pt2 = pl.GetPoint2dAt(i);
                            verts.Add((pt2.X, pt2.Y, pl.GetBulgeAt(i), pl.GetStartWidthAt(i)));
                        }
                        if (!BkMath.IsDonut(pl.Closed, verts, out var cx, out var cy, out dia))
                            continue;
                        center = new Point3d(cx, cy, pl.Elevation);
                    }
                    else
                    {
                        continue;
                    }

                    double sc = BkMath.CircleToBlockScale(dia, baseDia, s.ScaleToFit);
                    BkCore.InsertBlockRef(tr, Acad.Db, ent.OwnerId, btrId, center, new Scale3d(sc, sc, sc), 0, ent.Layer, ent.Color);
                    if (s.EraseOriginal)
                    {
                        ent.UpgradeOpen();
                        ent.Erase();
                    }
                    converted++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n원·도넛 객체 {converted}개를 블록으로 변환했습니다.");
        }

        [CommandMethod("DAONCAD", "BKXREF", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ConvertBlockToXref()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkXrefSettings>(
                "외부참조로 변환할 블록 선택", "BKXREF", "블록 외부참조로 변환",
                "선택한 블록 정의를 외부 DWG 파일로 저장한 뒤 도면 내 블록들을 외부참조로 전환합니다.");
            if (ids == null || ids.Length == 0) return;

            var s = SettingsStore.Load<BkXrefSettings>("BKXREF");
            string folder = !string.IsNullOrWhiteSpace(s.SaveFolder) && Directory.Exists(s.SaveFolder)
                ? s.SaveFolder
                : Path.Combine(Path.GetTempPath(), "daoncad_xrefs");
            Directory.CreateDirectory(folder);

            var btrNames = new List<(ObjectId btrId, string name)>();
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var seen = new HashSet<ObjectId>();
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br)) continue;
                    var btrId = BkCore.EffectiveBtrId(br);
                    if (!seen.Add(btrId)) continue;
                    var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                    if (btr.IsFromExternalReference || btr.IsDependent || btr.IsLayout || btr.IsDynamicBlock || btr.HasAttributeDefinitions)
                        continue;
                    btrNames.Add((btrId, btr.Name));
                }
            }

            int converted = 0;
            foreach (var (btrId, name) in btrNames)
            {
                var safeFile = BkMath.SanitizeName(name, "XREF_BLK") + ".dwg";
                var dwgPath = Path.Combine(folder, safeFile);
                try
                {
                    using (var wdb = Acad.Db.Wblock(btrId))
                    {
                        wdb.SaveAs(dwgPath, DwgVersion.Current);
                    }
                    var xrefName = BkMath.SanitizeName(name + "_XREF", "XREF_BLK");
                    var xrefId = Acad.Db.AttachXref(dwgPath, xrefName);
                    if (!xrefId.IsNull)
                    {
                        using (var tr = Acad.Db.TransactionManager.StartTransaction())
                        {
                            var refs = BkCore.FindBlockRefs(tr, Acad.Db, (br, n) => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
                            foreach (var br in refs)
                            {
                                br.UpgradeOpen();
                                br.BlockTableRecord = xrefId;
                                if (!string.IsNullOrWhiteSpace(s.TargetLayer))
                                {
                                    Layer.LayerDb.Ensure(tr, Acad.Db, s.TargetLayer.Trim(), 7);
                                    br.Layer = s.TargetLayer.Trim();
                                }
                            }
                            global::DaonCad.Core.AnnotationFont.Commit(tr);
                        }
                        converted++;
                    }
                }
                catch (System.Exception ex)
                {
                    Acad.Write($"\n'{name}' 외부참조 변환 건너뜀: {ex.Message}");
                }
            }
            Acad.Write($"\n블록 {converted}종을 외부참조 파일로 분리·전환했습니다.");
        }

        [CommandMethod("DAONCAD", "BKDYN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ConvertDynamicToRegularBlock()
        {
            BkCore.PickBlocks("일반 블록으로 변환할 동적 블록 선택", out var ids);
            if (ids == null || ids.Length == 0) return;

            int converted = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForWrite) is BlockReference br)) continue;
                    var effName = BkCore.EffectiveName(tr, br);
                    var existing = BkCore.GetBlockNames(tr, Acad.Db, true, true);
                    var staticName = BkMath.NextUniqueName(effName + "_REG", existing, paren: false, digits: 2, allowBaseIfFree: true);

                    // 현재 모양(익명 블록 또는 정의 블록) 그대로 일반 기명 블록으로 복제
                    var newBtrId = BkCore.CloneDefinition(tr, Acad.Db, br.BlockTableRecord, staticName);
                    var attrs = BkCore.ReadAttributes(tr, br);
                    br.BlockTableRecord = newBtrId;
                    var newBtr = (BlockTableRecord)tr.GetObject(newBtrId, OpenMode.ForRead);
                    if (newBtr.HasAttributeDefinitions)
                        BkCore.SyncAttributes(tr, br, newBtr, attrs);
                    converted++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 {converted}개를 일반 정적 블록으로 변환했습니다.");
        }

        [CommandMethod("DAONCAD", "BKMIRROR", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void MirrorBlocksInPlace()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkMirrorSettings>("BKMIRROR", "블록 제자리 Mirror",
                    "선택한 각 블록을 제자리에서 좌우, 상하, 각도별, 상하좌우로 대칭 반전합니다."))
                return;
            var s = SettingsStore.Load<BkMirrorSettings>("BKMIRROR");
            ObjectId[] ids = null;
            var im = Acad.Ed.SelectImplied();
            if (im.Status == PromptStatus.OK) ids = im.Value.GetObjectIds();

            while (ids == null)
            {
                var kw = BkCore.PickBlocks(
                    "제자리 Mirror할 블록 선택",
                    out ids,
                    false,
                    BkCore.BlocksFilter,
                    ("X", "좌우 대칭(X)"),
                    ("Y", "상하 대칭(Y)"),
                    ("E", "각도별 대칭(E)"),
                    ("XY", "상하좌우 대칭(XY)"));
                if (kw == "S")
                {
                    BkCore.ShowSettings<BkMirrorSettings>("BKMIRROR", "블록 제자리 Mirror",
                        "선택한 각 블록을 제자리에서 좌우, 상하, 각도별, 상하좌우로 대칭 반전합니다.");
                    s = SettingsStore.Load<BkMirrorSettings>("BKMIRROR");
                    continue;
                }
                if (kw == "X") { s.Mode = BkMirrorMode.LeftRight; SettingsStore.Save("BKMIRROR", s); continue; }
                if (kw == "Y") { s.Mode = BkMirrorMode.UpDown; SettingsStore.Save("BKMIRROR", s); continue; }
                if (kw == "E") { s.Mode = BkMirrorMode.ByAngle; SettingsStore.Save("BKMIRROR", s); continue; }
                if (kw == "XY") { s.Mode = BkMirrorMode.BothXY; SettingsStore.Save("BKMIRROR", s); continue; }
                if (ids == null) return;
            }
            if (ids.Length == 0) return;

            var hAngles = (s.HorizontalAngles ?? "0,180")
                .Split(',')
                .Select(x => double.TryParse(x.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null)
                .Where(v => v.HasValue)
                .Select(v => v.Value)
                .ToList();

            int count = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForWrite) is BlockReference br)) continue;
                    Point3d beforeCenter = s.UseBoundingCenter ? BkCore.GetAnchorPoint(br, BkAnchor.MiddleCenter) : br.Position;

                    var (nx, ny, nRot) = BkMath.MirrorInPlace(
                        br.ScaleFactors.X,
                        br.ScaleFactors.Y,
                        br.Rotation,
                        s.Mode,
                        hAngles,
                        s.AngleTolerance);

                    br.ScaleFactors = new Scale3d(nx, ny, br.ScaleFactors.Z);
                    br.Rotation = nRot;

                    if (s.UseBoundingCenter)
                    {
                        Point3d afterCenter = BkCore.GetAnchorPoint(br, BkAnchor.MiddleCenter);
                        br.Position += (beforeCenter - afterCenter);
                    }
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 {count}개를 제자리 대칭 반전했습니다.");
        }

        [CommandMethod("DAONCAD", "BKWBLOCK", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ExportBlocksToFiles()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkWblockSettings>(
                "파일로 저장할 블록 선택", "BKWBLOCK", "블록을 파일로 저장",
                "선택한 블록 정의들을 지정 폴더에 <블록이름>.dwg 파일로 일괄 내보냅니다.");
            if (ids == null || ids.Length == 0) return;

            var s = SettingsStore.Load<BkWblockSettings>("BKWBLOCK");
            string folder = !string.IsNullOrWhiteSpace(s.SaveFolder) && Directory.Exists(s.SaveFolder)
                ? s.SaveFolder
                : Path.Combine(Path.GetTempPath(), "daoncad_wblocks");
            Directory.CreateDirectory(folder);

            var toExport = new List<(ObjectId btrId, string name)>();
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var seen = new HashSet<ObjectId>();
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br)) continue;
                    var btrId = BkCore.EffectiveBtrId(br);
                    if (!seen.Add(btrId)) continue;
                    var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                    if (btr.IsLayout || btr.IsFromExternalReference || btr.IsDependent) continue;
                    toExport.Add((btrId, btr.Name));
                }
            }

            int saved = 0;
            foreach (var (btrId, name) in toExport)
            {
                var baseFile = BkMath.SanitizeName(name, "BLOCK");
                var outPath = Path.Combine(folder, baseFile + ".dwg");
                if (!s.Overwrite && File.Exists(outPath))
                {
                    int k = 1;
                    while (File.Exists(outPath))
                        outPath = Path.Combine(folder, $"{baseFile}({k++}).dwg");
                }
                try
                {
                    using (var wdb = Acad.Db.Wblock(btrId))
                    {
                        wdb.SaveAs(outPath, DwgVersion.Current);
                        saved++;
                    }
                }
                catch (System.Exception ex)
                {
                    Acad.Write($"\n'{name}' 저장 실패: {ex.Message}");
                }
            }
            Acad.Write($"\n블록 {saved}개를 '{folder}' 폴더에 DWG 파일로 저장했습니다.");
        }
    }
}

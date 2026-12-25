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

[assembly: CommandClass(typeof(DaonCad.General.Bk.BkManageCommands))]

namespace DaonCad.General.Bk
{
    public enum BkInsertLayerMode
    {
        [Label("현재 레이어")] Current,
        [Label("지정 레이어")] Custom,
    }

    public sealed class BkManSettings
    {
        [Setting("삽입 축척", "삽입 설정")] public double Scale { get; set; } = 1.0;
        [Setting("회전 각도 (도)", "삽입 설정")] public double RotationDeg { get; set; } = 0.0;
        [Setting("삽입 후 폭파", "삽입 설정")] public bool ExplodeAfter { get; set; }
        [Setting("연속 삽입", "삽입 설정")] public bool Continuous { get; set; }
        [Setting("동일 이름 블록 재정의", "삽입 설정")] public bool Redefine { get; set; }
        [Setting("레이어 설정", "레이어", Column = 1, Radio = true)] public BkInsertLayerMode LayerMode { get; set; } = BkInsertLayerMode.Current;
        [Setting("지정 레이어 이름", "레이어", Column = 1, Pick = PickKind.Layer)] public string CustomLayer { get; set; } = "";
        [Setting("외부 DWG 파일 경로 (비우면 현재 도면 블록 목록)", "외부 블록", Column = 1)] public string ExternalDwgPath { get; set; } = "";
    }

    public enum BkFindScope
    {
        [Label("현재 공간 전체")] CurrentSpace,
        [Label("선택한 객체 중에서")] Selection,
    }

    public sealed class BkFindSettings
    {
        [Setting("검색 범위", "검색 옵션", Radio = true)] public BkFindScope Scope { get; set; } = BkFindScope.CurrentSpace;
        [Setting("블록 내부의 중첩 블록도 검색", "검색 옵션")] public bool IncludeNested { get; set; } = true;
        [Setting("연결선 색상 (ACI 1~255)", "표시 설정")] public int LineColor { get; set; } = 1;
        [Setting("기준점에 블록 이름·개수 문자 표기", "표시 설정", Column = 1)] public bool WriteLabel { get; set; } = true;
        [Setting("표기 문자 높이", "표기 설정", Column = 1, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 3.0;
        [Setting("표시 레이어 (비우면 현재 레이어)", "표기 설정", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "";
    }

    public enum BkDelScope
    {
        [Label("현재 도면 전체에서 삭제")] EntireDrawing,
        [Label("선택한 영역 안에서만 삭제")] SelectionArea,
    }

    public sealed class BkDelSettings
    {
        [Setting("삭제 범위", "삭제 설정", Radio = true)] public BkDelScope Scope { get; set; } = BkDelScope.EntireDrawing;
        [Setting("잠긴 레이어 블록 제외", "삭제 설정")] public bool SkipLocked { get; set; } = true;
        [Setting("삭제 후 미사용 블록 정의 퍼지(Purge)", "삭제 설정")] public bool PurgeAfter { get; set; } = true;
    }

    public enum BkQuickNameMode
    {
        [Label("날짜+일련번호 자동 생성")] AutoDateSeq,
        [Label("접두사+일련번호 자동 생성")] PrefixSeq,
        [Label("실행 중 직접 이름 입력")] PromptInput,
    }

    public enum BkInnerPropMode
    {
        [Label("변경 없음 (원래 특성 유지)")] Keep,
        [Label("색상·선종류를 ByBlock으로")] ByBlock,
        [Label("레이어 0 + ByLayer로")] Layer0ByLayer,
    }

    public sealed class BkQuickSettings
    {
        [Setting("이름 생성 방식", "블록 이름", Radio = true)] public BkQuickNameMode NameMode { get; set; } = BkQuickNameMode.AutoDateSeq;
        [Setting("이름 머리말(접두사)", "블록 이름")] public string Prefix { get; set; } = "DAON_BLK";
        [Setting("일련번호 자릿수", "블록 이름")] public int Digits { get; set; } = 3;
        [Setting("객체 선택 후 기준점 직접 지정", "기준점 및 특성")] public bool PromptBasePoint { get; set; } = true;
        [Setting("자동 기준점 위치 (직접 지정 끌 때)", "기준점 및 특성")] public BkAnchor AutoAnchor { get; set; } = BkAnchor.MiddleCenter;
        [Setting("내부 객체 특성 정리", "기준점 및 특성", Column = 1, Radio = true)] public BkInnerPropMode InnerMode { get; set; } = BkInnerPropMode.Keep;
        [Setting("균일 축척(Uniform Scale) 적용", "기준점 및 특성", Column = 1)] public bool UniformScale { get; set; }
        [Setting("원본 객체 유지 (복사본으로 생성)", "기준점 및 특성", Column = 1)] public bool KeepOriginal { get; set; }
        [Setting("블록 생성 레이어 (비우면 현재 레이어)", "기준점 및 특성", Column = 1, Pick = PickKind.Layer)] public string TargetLayer { get; set; } = "";
    }

    public enum BkCopyNameMode
    {
        [Label("기존 이름 + (숫자) 자동 증분")] AppendNumber,
        [Label("실행 중 새 이름 직접 입력")] PromptName,
        [Label("임의 이름 자동 생성")] RandomName,
    }

    public sealed class BkCopySettings
    {
        [Setting("새 블록 이름 설정", "복사 설정", Radio = true)] public BkCopyNameMode NameMode { get; set; } = BkCopyNameMode.AppendNumber;
        [Setting("임의 이름 접두사", "복사 설정")] public string Prefix { get; set; } = "COPY_";
        [Setting("새 위치에 복사본 삽입 (끄면 선택 블록을 제자리 교체)", "복사 설정")] public bool InsertAtNewPoint { get; set; } = true;
    }

    public sealed class BkNCopySettings
    {
        [Setting("현재 레이어로 복사 (끄면 원본 객체 레이어 유지)", "내부 객체 복사")] public bool UseCurrentLayer { get; set; } = true;
        [Setting("속성 문자를 일반 문자로 변환 복사", "내부 객체 복사")] public bool ConvertAttrToText { get; set; } = true;
        [Setting("복사 완료 후 이동점 지정", "내부 객체 복사")] public bool MoveAfterCopy { get; set; }
    }

    public sealed class BkNumSettings
    {
        [Setting("정렬 순서", "번호 매기기", Radio = true)] public BkSortOrder Order { get; set; } = BkSortOrder.LeftToRightTopToBottom;
        [Setting("줄 정렬 허용 오차", "번호 매기기")] public double Tolerance { get; set; } = 1.0;
        [Setting("시작 번호", "번호 매기기")] public int StartNumber { get; set; } = 1;
        [Setting("증분 값", "번호 매기기")] public int Step { get; set; } = 1;
        [Setting("숫자 자릿수 (0 채움)", "번호 매기기")] public int Digits { get; set; } = 1;
        [Setting("머리말 (예: A-)", "번호 매기기")] public string Prefix { get; set; } = "";
        [Setting("꼬리말", "번호 매기기")] public string Suffix { get; set; } = "";
        [Setting("표기 기준 위치", "문자/속성 설정", Column = 1)] public BkAnchor PositionAnchor { get; set; } = BkAnchor.MiddleRight;
        [Setting("문자 높이", "문자/속성 설정", Column = 1, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("기준점 이격 거리 X", "문자/속성 설정", Column = 1)] public double OffsetX { get; set; } = 1.0;
        [Setting("기준점 이격 거리 Y", "문자/속성 설정", Column = 1)] public double OffsetY { get; set; } = 0.0;
        [Setting("문자 레이어 (비우면 현재 레이어)", "문자/속성 설정", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("속성 블록일 때 속성값에 기록 (끄면 옆에 문자 생성)", "문자/속성 설정", Column = 1)] public bool WriteToAttribute { get; set; }
        [Setting("기록할 특정 속성 태그 (비우면 첫 번째 속성)", "문자/속성 설정", Column = 1)] public string AttributeTag { get; set; } = "";
    }

    public enum BkVertInsertKind
    {
        [Label("도면에서 선택한 블록 삽입")] PickedBlock,
        [Label("이름 지정 블록 삽입")] NamedBlock,
        [Label("점(Point) 객체 삽입")] PointEntity,
    }

    public sealed class BkVertSettings
    {
        [Setting("삽입할 객체 종류", "삽입 객체", Radio = true)] public BkVertInsertKind Kind { get; set; } = BkVertInsertKind.PickedBlock;
        [Setting("블록 이름 (이름 지정 모드일 때)", "삽입 객체")] public string BlockName { get; set; } = "";
        [Setting("삽입 축척", "삽입 객체")] public double Scale { get; set; } = 1.0;
        [Setting("삽입 후 폭파", "삽입 객체")] public bool ExplodeAfter { get; set; }
        [Setting("정점·끝점에 삽입", "삽입 위치", Column = 1)] public bool AtVertices { get; set; } = true;
        [Setting("선분/호 중간점에 삽입", "삽입 위치", Column = 1)] public bool AtMidpoints { get; set; }
        [Setting("원/호 중심점에 삽입", "삽입 위치", Column = 1)] public bool AtCenters { get; set; } = true;
        [Setting("객체 간 교차점에 삽입", "삽입 위치", Column = 1)] public bool AtIntersections { get; set; }
        [Setting("선·폴리선 접선 각도에 맞춰 블록 회전", "삽입 위치", Column = 1)] public bool AlignToCurve { get; set; }
    }

    public enum BkExplodeLayerMode
    {
        [Label("블록 참조의 레이어로")] BlockLayer,
        [Label("블록 이름과 같은 레이어로")] BlockNameLayer,
        [Label("지정 레이어로")] CustomLayer,
        [Label("레이어 변경 없음 (내부 객체 레이어 유지)")] KeepInner,
    }

    public enum BkExplodeColorMode
    {
        [Label("변경 없음")] Keep,
        [Label("모두 ByLayer")] ByLayer,
        [Label("모두 ByBlock")] ByBlock,
        [Label("블록 내부 객체 보이는 색상 유지")] PreserveVisual,
    }

    public sealed class BkExplodeSettings
    {
        [Setting("폭파 후 레이어 처리", "폭파 설정", Radio = true)] public BkExplodeLayerMode LayerMode { get; set; } = BkExplodeLayerMode.BlockLayer;
        [Setting("지정 레이어 이름", "폭파 설정", Pick = PickKind.Layer)] public string CustomLayer { get; set; } = "";
        [Setting("폭파 후 색상 처리", "폭파 설정", Radio = true)] public BkExplodeColorMode ColorMode { get; set; } = BkExplodeColorMode.Keep;
        [Setting("속성값을 일반 문자로 유지", "기타", Column = 1)] public bool KeepAttrAsText { get; set; } = true;
        [Setting("블록 내부 중첩 블록도 함께 폭파", "기타", Column = 1)] public bool ExplodeNested { get; set; }
        [Setting("선택한 루트 블록은 유지하고 내부 블록만 폭파 (BKXNEST)", "기타", Column = 1)] public bool InnerOnly { get; set; }
        [Setting("폭파 후 원본 블록 삭제", "기타", Column = 1)] public bool EraseOriginal { get; set; } = true;
        [Setting("폭파 후 미사용 블록 퍼지", "기타", Column = 1)] public bool PurgeAfter { get; set; }
    }

    /// <summary>
    /// 치수·블록 › 블록 (일반/찾기 3 + 작성/복사 6 + 폭파 5 = 14개 명령)
    /// </summary>
    public sealed class BkManageCommands
    {
        // ═══════════════════════════════════════════════════════════════════
        // 1. 블록 일반/찾기 (BKMAN, BKFIND, BKDEL)
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKMAN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        [CommandMethod("DAONCAD", "DAON_BLOCK_MAN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        [CommandMethod("DAONCAD", "DAON_BLOCK_MANAGER", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void BlockManager()
        {
            var s = SettingsStore.Load<BkManSettings>("BKMAN");
            if (SettingsDialog.Show("BKMAN", "블록 관리 및 삽입",
                    "현재 도면의 블록 목록 또는 외부 DWG 파일을 검색·선택하여 지정한 위치·축척·회전각으로 삽입합니다.",
                    s, new[] { new DialogAction("run", "실행") }) == null)
                return;
            s = SettingsStore.Load<BkManSettings>("BKMAN");

            string chosenName = null;
            ObjectId btrId = ObjectId.Null;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (!string.IsNullOrWhiteSpace(s.ExternalDwgPath) && File.Exists(s.ExternalDwgPath.Trim('"')))
                {
                    var extPath = s.ExternalDwgPath.Trim('"');
                    btrId = BkCore.ImportDwgAsBlock(tr, Acad.Db, extPath, null, s.Redefine);
                    if (!btrId.IsNull)
                        chosenName = ((BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead)).Name;
                }
                else
                {
                    var names = BkCore.GetBlockNames(tr, Acad.Db);
                    if (names.Count == 0)
                    {
                        Acad.Write("\n현재 도면에 등록된 사용자 블록이 없습니다.");
                        return;
                    }
                    var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                    var details = names.Select(n =>
                    {
                        var btr = (BlockTableRecord)tr.GetObject(bt[n], OpenMode.ForRead);
                        int cnt = 0;
                        foreach (ObjectId _ in btr) cnt++;
                        return $"객체 {cnt}개" + (btr.HasAttributeDefinitions ? " · 속성" : "");
                    }).ToList();

                    int idx = ListPicker.ChooseOne("삽입할 블록 선택", names, details);
                    if (idx < 0) return;
                    chosenName = names[idx];
                    btrId = bt[chosenName];
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            if (btrId.IsNull) return;
            int inserted = 0;
            while (true)
            {
                var pt = Acad.GetPoint($"'{chosenName}' 블록을 삽입할 위치 지정");
                if (pt == null) break;

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var layer = s.LayerMode == BkInsertLayerMode.Custom && !string.IsNullOrWhiteSpace(s.CustomLayer)
                        ? s.CustomLayer.Trim()
                        : null;
                    double sc = Math.Abs(s.Scale) > 1e-9 ? s.Scale : 1.0;
                    double rot = s.RotationDeg * Math.PI / 180.0;
                    var br = BkCore.InsertBlockRef(tr, Acad.Db, Acad.Db.CurrentSpaceId, btrId, pt.Value, new Scale3d(sc, sc, sc), rot, layer);
                    if (s.ExplodeAfter)
                        BkCore.ExplodeBlockRef(tr, Acad.Db, br, true, layer, null, false, true);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    inserted++;
                }

                if (!s.Continuous || Acad.IsConsole) break;
            }
            Acad.Write($"\n'{chosenName}' 블록을 {inserted}개 삽입했습니다.");
        }

        [CommandMethod("DAONCAD", "BKFIND", CommandFlags.Modal | CommandFlags.UsePickSet)]
        [CommandMethod("DAONCAD", "DAON_BLOCK_FIND", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void FindAndMarkBlocks()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkFindSettings>("BKFIND", "동일 블록 찾아 선으로 표시",
                    "선택한 블록과 같은 이름의 블록 참조 위치를 찾아 지정한 점에서 방사형 선으로 표시합니다."))
                return;
            string targetName = null;
            while (targetName == null)
            {
                var id = BkCore.PickSingleBlock(
                    "찾을 기준 블록 선택 또는 [목록(N)/설정 변경(S)]",
                    out _, out var kw,
                    ("N", "목록(N)"), ("S", "설정 변경(S)"));
                if (kw == "S")
                {
                    BkCore.ShowSettings<BkFindSettings>("BKFIND", "동일 블록 찾아 선으로 표시",
                        "선택한 블록과 같은 이름의 블록 참조 위치를 찾아 지정한 점에서 방사형 선으로 표시합니다.");
                    continue;
                }
                if (kw == "N")
                {
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    {
                        var names = BkCore.GetBlockNames(tr, Acad.Db);
                        int i = ListPicker.ChooseOne("찾을 블록 이름 선택", names);
                        if (i >= 0) targetName = names[i];
                    }
                    if (targetName == null) return;
                    break;
                }
                if (id.IsNull) return;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var br = (BlockReference)tr.GetObject(id, OpenMode.ForRead);
                    targetName = BkCore.EffectiveName(tr, br);
                }
            }

            var s = SettingsStore.Load<BkFindSettings>("BKFIND");
            ObjectId[] scopeIds = null;
            if (s.Scope == BkFindScope.Selection)
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n블록을 검색할 대상 객체들 선택: " }, BkCore.BlocksFilter);
                if (r.Status != PromptStatus.OK) return;
                scopeIds = r.Value.GetObjectIds();
            }

            var basePt = Acad.GetPoint($"'{targetName}' 블록 위치를 표시할 기준점 지정");
            if (basePt == null) return;

            int foundCount = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var positions = new List<Point3d>();
                var candidates = new List<BlockReference>();
                if (scopeIds != null)
                {
                    foreach (var oid in scopeIds)
                        if (tr.GetObject(oid, OpenMode.ForRead) is BlockReference br)
                            candidates.Add(br);
                }
                else
                {
                    var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                    foreach (ObjectId oid in space)
                        if (tr.GetObject(oid, OpenMode.ForRead) is BlockReference br)
                            candidates.Add(br);
                }

                foreach (var br in candidates)
                {
                    if (string.Equals(BkCore.EffectiveName(tr, br), targetName, StringComparison.OrdinalIgnoreCase))
                        positions.Add(br.Position);

                    if (s.IncludeNested)
                        CollectNestedBlockPositions(tr, br.BlockTableRecord, br.BlockTransform, targetName, positions, 0);
                }

                string layer = !string.IsNullOrWhiteSpace(s.Layer) ? s.Layer.Trim() : null;
                if (layer != null) Acad.EnsureLayer(tr, layer, (short)Math.Max(1, Math.Min(255, s.LineColor)));
                var col = Tx.TxDraw.Aci(Math.Max(1, Math.Min(255, s.LineColor)));

                foreach (var pos in positions)
                {
                    var ln = new Line(basePt.Value, pos) { Color = col };
                    Acad.Add(tr, ln, layer);
                }
                if (s.WriteLabel && positions.Count > 0)
                {
                    var txt = $"{targetName} ({positions.Count}개)";
                    var dtId = Acad.AddText(tr, basePt.Value, s.TextHeight > 0 ? s.TextHeight : 3.0, txt, layer);
                    ((Entity)tr.GetObject(dtId, OpenMode.ForWrite)).Color = col;
                }
                foundCount = positions.Count;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n'{targetName}' 블록 {foundCount}개를 찾아 기준선으로 표시했습니다.");
        }

        private static void CollectNestedBlockPositions(
            Transaction tr,
            ObjectId btrId,
            Matrix3d parentTransform,
            string targetName,
            List<Point3d> output,
            int depth)
        {
            if (depth > 8 || btrId.IsNull) return;
            var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
            if (btr.IsLayout || btr.IsFromExternalReference) return;
            foreach (ObjectId id in btr)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference child)) continue;
                var worldTransform = parentTransform * child.BlockTransform;
                if (string.Equals(BkCore.EffectiveName(tr, child), targetName, StringComparison.OrdinalIgnoreCase))
                    output.Add(child.Position.TransformBy(parentTransform));
                CollectNestedBlockPositions(tr, child.BlockTableRecord, worldTransform, targetName, output, depth + 1);
            }
        }

        [CommandMethod("DAONCAD", "BKDEL", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DeleteSpecificBlocks()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkDelSettings>("BKDEL", "특정 블록 일괄 삭제",
                    "선택한 블록과 같은 이름의 모든 블록 참조를 도면에서 찾아 삭제하고 미사용 정의를 정리합니다."))
                return;
            var namesToDelete = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ObjectId[] pickedIds = null;
            while (true)
            {
                var kw = BkCore.PickBlocks("삭제할 특정 블록 선택", out pickedIds, true, BkCore.BlocksFilter, ("N", "목록 선택(N)"));
                if (kw == "S")
                {
                    BkCore.ShowSettings<BkDelSettings>("BKDEL", "특정 블록 일괄 삭제",
                        "선택한 블록과 같은 이름의 모든 블록 참조를 도면에서 찾아 삭제하고 미사용 정의를 정리합니다.");
                    continue;
                }
                if (kw == "N")
                {
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    {
                        var allNames = BkCore.GetBlockNames(tr, Acad.Db, includeAnonymous: true);
                        var chosen = ListPicker.Choose("삭제할 블록 이름 선택", allNames, multi: true);
                        if (chosen == null || chosen.Count == 0) return;
                        foreach (var idx in chosen) namesToDelete.Add(allNames[idx]);
                    }
                    break;
                }
                if (pickedIds == null || pickedIds.Length == 0) return;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    foreach (var id in pickedIds)
                    {
                        if (tr.GetObject(id, OpenMode.ForRead) is BlockReference br)
                            namesToDelete.Add(BkCore.EffectiveName(tr, br));
                    }
                }
                break;
            }

            if (namesToDelete.Count == 0) return;
            var s = SettingsStore.Load<BkDelSettings>("BKDEL");
            int deleted = 0;
            int purged = 0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                List<BlockReference> targets;
                if (s.Scope == BkDelScope.SelectionArea && pickedIds != null && pickedIds.Length > 0)
                {
                    var locked = s.SkipLocked ? Layer.LayerDb.Locked(tr, Acad.Db) : null;
                    targets = pickedIds
                        .Select(id => tr.GetObject(id, OpenMode.ForRead) as BlockReference)
                        .Where(br => br != null && (locked == null || !locked.Contains(br.Layer)) && namesToDelete.Contains(BkCore.EffectiveName(tr, br)))
                        .ToList();
                }
                else
                {
                    targets = BkCore.FindBlockRefs(tr, Acad.Db, (br, name) => namesToDelete.Contains(name), false, s.SkipLocked);
                }

                var btrCandidates = new HashSet<ObjectId>();
                foreach (var br in targets)
                {
                    btrCandidates.Add(BkCore.EffectiveBtrId(br));
                    btrCandidates.Add(br.BlockTableRecord);
                    br.UpgradeOpen();
                    br.Erase();
                    deleted++;
                }
                if (s.PurgeAfter && btrCandidates.Count > 0)
                    purged = BkCore.PurgeUnusedBlocks(tr, Acad.Db, btrCandidates);

                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 참조 {deleted}개를 삭제했습니다" + (purged > 0 ? $" (미사용 정의 {purged}개 퍼지)." : "."));
        }

        // ═══════════════════════════════════════════════════════════════════
        // 2. 블록 작성/복사 (BKQUICK, BKEDIT, BKCOPY, BKNCOPY, BKNUM, BKVERT)
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKQUICK", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void QuickMakeBlock()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkQuickSettings>("BKQUICK", "빠른 블록 만들기",
                    "선택한 객체들을 지정 기준점(또는 외곽 자동 기준점)과 자동 이름으로 즉시 블록화합니다."))
                return;
            ObjectId[] ids = null;
            var im = Acad.Ed.SelectImplied();
            if (im.Status == PromptStatus.OK) ids = im.Value.GetObjectIds();
            while (ids == null)
            {
                var kw = Layer.LayerChangeCommands.SelectWithKeywords(
                    "블록으로 만들 객체 선택",
                    new[] { ("S", "설정 변경(S)") },
                    null,
                    out ids);
                if (kw == "S")
                {
                    BkCore.ShowSettings<BkQuickSettings>("BKQUICK", "빠른 블록 만들기",
                        "선택한 객체들을 지정 기준점(또는 외곽 자동 기준점)과 자동 이름으로 즉시 블록화합니다.");
                    continue;
                }
                if (ids == null) return;
            }
            if (ids.Length == 0) return;

            var s = SettingsStore.Load<BkQuickSettings>("BKQUICK");
            Point3d? userBasePt = null;
            if (s.PromptBasePoint)
            {
                userBasePt = Acad.GetPoint("블록 기준점 지정 (엔터 = 중심 자동)");
            }

            string customName = null;
            if (s.NameMode == BkQuickNameMode.PromptInput)
            {
                customName = Acad.GetString("새 블록 이름 입력: ", false);
                if (string.IsNullOrWhiteSpace(customName)) customName = null;
            }

            string createdName;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var existing = BkCore.GetBlockNames(tr, Acad.Db, true, true);
                if (!string.IsNullOrWhiteSpace(customName))
                {
                    createdName = BkMath.NextUniqueName(customName, existing, paren: true, digits: 1, allowBaseIfFree: true);
                }
                else if (s.NameMode == BkQuickNameMode.AutoDateSeq)
                {
                    var basePrefix = $"{BkMath.SanitizeName(s.Prefix, "DAON_BLK")}_{DateTime.Now:yyyyMMdd}";
                    createdName = BkMath.NextUniqueName(basePrefix, existing, paren: false, digits: s.Digits);
                }
                else
                {
                    createdName = BkMath.NextUniqueName(s.Prefix, existing, paren: false, digits: s.Digits);
                }

                Point3d basePt;
                if (userBasePt.HasValue)
                {
                    basePt = userBasePt.Value;
                }
                else if (BkCore.TryGetCombinedExtents(tr, ids, out var ext))
                {
                    var (ax, ay) = BkMath.AnchorPoint(ext.MinPoint.X, ext.MinPoint.Y, ext.MaxPoint.X, ext.MaxPoint.Y, s.AutoAnchor);
                    basePt = new Point3d(ax, ay, 0);
                }
                else
                {
                    basePt = Point3d.Origin;
                }

                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForWrite);
                var btr = new BlockTableRecord
                {
                    Name = createdName,
                    Origin = Point3d.Origin,
                    BlockScaling = s.UniformScale ? BlockScaling.Uniform : BlockScaling.Any,
                };
                var btrId = bt.Add(btr);
                global::DaonCad.Core.AnnotationFont.Register(tr, btr, true);

                var srcCol = new ObjectIdCollection(ids);
                var map = new IdMapping();
                Acad.Db.DeepCloneObjects(srcCol, btrId, map, false);
                var shiftToLocal = Matrix3d.Displacement(basePt.GetVectorTo(Point3d.Origin));

                foreach (IdPair p in map)
                {
                    if (!p.IsPrimary || !p.IsCloned) continue;
                    if (!(tr.GetObject(p.Value, OpenMode.ForWrite) is Entity ent)) continue;
                    ent.TransformBy(shiftToLocal);
                    if (s.InnerMode == BkInnerPropMode.ByBlock)
                    {
                        ent.ColorIndex = 0;
                        ent.Linetype = "ByBlock";
                        ent.LineWeight = LineWeight.ByBlock;
                    }
                    else if (s.InnerMode == BkInnerPropMode.Layer0ByLayer)
                    {
                        ent.Layer = "0";
                        ent.ColorIndex = 256;
                        ent.Linetype = "ByLayer";
                        ent.LineWeight = LineWeight.ByLayer;
                    }
                }

                if (!s.KeepOriginal)
                {
                    foreach (var id in ids)
                    {
                        if (id.IsErased) continue;
                        var ent = tr.GetObject(id, OpenMode.ForWrite) as Entity;
                        ent?.Erase();
                    }
                }

                string targetLayer = !string.IsNullOrWhiteSpace(s.TargetLayer) ? s.TargetLayer.Trim() : null;
                BkCore.InsertBlockRef(tr, Acad.Db, Acad.Db.CurrentSpaceId, btrId, basePt, new Scale3d(1, 1, 1), 0, targetLayer);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n객체 {ids.Length}개를 빠른 블록 '{createdName}'(으)로 만들었습니다.");
        }

        [CommandMethod("DAONCAD", "BKEDIT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void EditSelectedBlock()
        {
            ObjectId id = ObjectId.Null;
            var im = Acad.Ed.SelectImplied();
            if (im.Status == PromptStatus.OK && im.Value.Count > 0)
                id = im.Value.GetObjectIds()[0];
            if (id.IsNull)
                id = BkCore.PickSingleBlock("편집할 블록 선택", out _, out _);
            if (id.IsNull) return;

            string blockName;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br))
                {
                    Acad.Write("\n선택한 객체가 블록 참조가 아닙니다.");
                    return;
                }
                var btrId = BkCore.EffectiveBtrId(br);
                var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                if (btr.IsFromExternalReference)
                {
                    Acad.Write("\n외부참조는 블록 편집기로 열 수 없습니다.");
                    return;
                }
                blockName = btr.Name;
                if (btr.HasAttributeDefinitions)
                    BkCore.SyncAttributes(tr, br, btr);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            if (!Acad.IsConsole)
            {
                try
                {
                    Acad.Doc.SendStringToExecute($"_.BEDIT {blockName}\n", true, false, false);
                }
                catch (System.Exception) { }
            }
            Acad.Write($"\n블록 '{blockName}' 편집 및 속성 동기화를 실행했습니다.");
        }

        [CommandMethod("DAONCAD", "BKCOPY", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void CopyBlockAsNewName()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkCopySettings>("BKCOPY", "블록 다른 이름으로 복사",
                    "선택한 블록 정의를 새 이름으로 복제하여 새 위치에 삽입하거나 제자리에서 교체합니다."))
                return;
            ObjectId id = ObjectId.Null;
            var im = Acad.Ed.SelectImplied();
            if (im.Status == PromptStatus.OK && im.Value.Count > 0)
                id = im.Value.GetObjectIds()[0];

            while (id.IsNull)
            {
                id = BkCore.PickSingleBlock("다른 이름으로 복사할 블록 선택 [설정 변경(S)]", out _, out var kw, ("S", "설정 변경(S)"));
                if (kw == "S")
                {
                    BkCore.ShowSettings<BkCopySettings>("BKCOPY", "블록 다른 이름으로 복사",
                        "선택한 블록 정의를 새 이름으로 복제하여 새 위치에 삽입하거나 제자리에서 교체합니다.");
                    continue;
                }
                if (id.IsNull) return;
            }

            var s = SettingsStore.Load<BkCopySettings>("BKCOPY");
            string requestedName = null;
            if (s.NameMode == BkCopyNameMode.PromptName)
            {
                requestedName = Acad.GetString("복사할 새 블록 이름 입력: ", false);
                if (string.IsNullOrWhiteSpace(requestedName)) return;
            }

            Point3d? insertPt = null;
            if (s.InsertAtNewPoint)
            {
                insertPt = Acad.GetPoint("복사된 새 블록을 삽입할 점 지정");
                if (insertPt == null) return;
            }

            string oldName, finalName;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference srcBr)) return;
                oldName = BkCore.EffectiveName(tr, srcBr);
                var existing = BkCore.GetBlockNames(tr, Acad.Db, true, true);

                if (s.NameMode == BkCopyNameMode.PromptName && !string.IsNullOrWhiteSpace(requestedName))
                    finalName = BkMath.NextUniqueName(requestedName, existing, paren: true, digits: 1, allowBaseIfFree: true);
                else if (s.NameMode == BkCopyNameMode.RandomName)
                    finalName = BkMath.RandomName(s.Prefix, Environment.TickCount, false, DateTime.Now, existing);
                else
                    finalName = BkMath.NextUniqueName(oldName, existing, paren: true, digits: 1);

                var srcBtrId = BkCore.EffectiveBtrId(srcBr);
                var newBtrId = BkCore.CloneDefinition(tr, Acad.Db, srcBtrId, finalName);
                var attrs = BkCore.ReadAttributes(tr, srcBr);

                if (s.InsertAtNewPoint && insertPt.HasValue)
                {
                    BkCore.InsertBlockRef(tr, Acad.Db, Acad.Db.CurrentSpaceId, newBtrId, insertPt.Value, srcBr.ScaleFactors, srcBr.Rotation, srcBr.Layer, srcBr.Color, attrs);
                }
                else
                {
                    srcBr.UpgradeOpen();
                    srcBr.BlockTableRecord = newBtrId;
                    var newBtr = (BlockTableRecord)tr.GetObject(newBtrId, OpenMode.ForRead);
                    if (newBtr.HasAttributeDefinitions)
                        BkCore.SyncAttributes(tr, srcBr, newBtr, attrs);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 '{oldName}'을(를) 새 이름 '{finalName}'(으)로 복사했습니다.");
        }

        [CommandMethod("DAONCAD", "BKNCOPY", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void CopyNestedEntities()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkNCopySettings>("BKNCOPY", "블록/외부참조 내부 객체 복사",
                    "블록 또는 외부참조 내부의 객체를 현재 공간으로 변환 복사합니다."))
                return;
            var s = SettingsStore.Load<BkNCopySettings>("BKNCOPY");
            int copied = 0;
            var createdIds = new List<ObjectId>();

            if (Acad.IsConsole)
            {
                var ids = BkCore.SelectBlocksWithSettings<BkNCopySettings>(
                    "내부 객체를 복사할 블록 선택", "BKNCOPY", "블록/외부참조 내부 객체 복사",
                    "블록 또는 외부참조 내부의 객체를 현재 공간으로 변환 복사합니다.");
                if (ids == null || ids.Length == 0) return;

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var curLayer = ((LayerTableRecord)tr.GetObject(Acad.Db.Clayer, OpenMode.ForRead)).Name;
                    foreach (var bid in ids)
                    {
                        if (!(tr.GetObject(bid, OpenMode.ForRead) is BlockReference br)) continue;
                        var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                        foreach (ObjectId eid in btr)
                        {
                            if (!(tr.GetObject(eid, OpenMode.ForRead) is Entity ent) || ent is AttributeDefinition) continue;
                            var clone = (Entity)ent.Clone();
                            clone.TransformBy(br.BlockTransform);
                            if (s.UseCurrentLayer) clone.Layer = curLayer;
                            createdIds.Add(Acad.Add(tr, clone));
                            copied++;
                        }
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Write($"\n블록 내부 객체 {copied}개를 현재 공간에 복사했습니다.");
                return;
            }

            while (true)
            {
                var pno = new PromptNestedEntityOptions("\n블록/외부참조 내부 복사할 객체 선택 또는 [블록 전체 내부복사(B)/설정 변경(S)] <종료>: ")
                {
                    AllowNone = true,
                    AppendKeywordsToMessage = false,
                };
                pno.Keywords.Add("B");
                pno.Keywords.Add("S");
                var res = Acad.Ed.GetNestedEntity(pno);
                if (res.Status == PromptStatus.Keyword)
                {
                    if (res.StringResult == "S")
                    {
                        BkCore.ShowSettings<BkNCopySettings>("BKNCOPY", "블록/외부참조 내부 객체 복사",
                            "블록 또는 외부참조 내부의 객체를 현재 공간으로 변환 복사합니다.");
                        s = SettingsStore.Load<BkNCopySettings>("BKNCOPY");
                        continue;
                    }
                    if (res.StringResult == "B")
                    {
                        var bid = BkCore.PickSingleBlock("내부 객체를 모두 복사할 블록 선택", out _, out _);
                        if (!bid.IsNull)
                        {
                            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                            {
                                var curLayer = ((LayerTableRecord)tr.GetObject(Acad.Db.Clayer, OpenMode.ForRead)).Name;
                                var br = (BlockReference)tr.GetObject(bid, OpenMode.ForRead);
                                var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                                foreach (ObjectId eid in btr)
                                {
                                    if (!(tr.GetObject(eid, OpenMode.ForRead) is Entity ent) || ent is AttributeDefinition) continue;
                                    var clone = (Entity)ent.Clone();
                                    clone.TransformBy(br.BlockTransform);
                                    if (s.UseCurrentLayer) clone.Layer = curLayer;
                                    createdIds.Add(Acad.Add(tr, clone));
                                    copied++;
                                }
                                global::DaonCad.Core.AnnotationFont.Commit(tr);
                            }
                        }
                        break;
                    }
                }
                if (res.Status != PromptStatus.OK) break;

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var curLayer = ((LayerTableRecord)tr.GetObject(Acad.Db.Clayer, OpenMode.ForRead)).Name;
                    var ent = tr.GetObject(res.ObjectId, OpenMode.ForRead) as Entity;
                    if (ent != null)
                    {
                        Entity clone;
                        if (ent is AttributeReference ar && s.ConvertAttrToText)
                        {
                            clone = new DBText
                            {
                                TextString = ar.TextString ?? "",
                                Height = ar.Height > 0 ? ar.Height : 2.5,
                                Rotation = ar.Rotation,
                                Position = ar.Position,
                                TextStyleId = ar.TextStyleId,
                                WidthFactor = ar.WidthFactor,
                            };
                        }
                        else
                        {
                            clone = (Entity)ent.Clone();
                            if (!(ent is AttributeReference))
                                clone.TransformBy(res.Transform);
                        }
                        if (s.UseCurrentLayer) clone.Layer = curLayer;
                        createdIds.Add(Acad.Add(tr, clone));
                        copied++;
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }

            if (s.MoveAfterCopy && createdIds.Count > 0)
            {
                var p1 = Acad.GetPoint("복사한 객체 이동 기준점 지정");
                if (p1.HasValue)
                {
                    var p2 = Acad.GetPoint("이동할 위치 점 지정", p1);
                    if (p2.HasValue)
                    {
                        var disp = Matrix3d.Displacement(p1.Value.GetVectorTo(p2.Value));
                        using (var tr = Acad.Db.TransactionManager.StartTransaction())
                        {
                            foreach (var cid in createdIds)
                                ((Entity)tr.GetObject(cid, OpenMode.ForWrite)).TransformBy(disp);
                            global::DaonCad.Core.AnnotationFont.Commit(tr);
                        }
                    }
                }
            }
            Acad.Write($"\n내부 객체 {copied}개를 복사했습니다.");
        }

        [CommandMethod("DAONCAD", "BKNUM", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void NumberBlocks()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkNumSettings>(
                "번호를 표기할 블록들 선택", "BKNUM", "블록 일련번호 표기",
                "선택한 블록들을 정렬 순서에 따라 일련번호 문자로 표기하거나 블록 속성값에 기록합니다.");
            if (ids == null || ids.Length == 0) return;

            var s = SettingsStore.Load<BkNumSettings>("BKNUM");
            int count = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var refs = ids
                    .Select(id => tr.GetObject(id, OpenMode.ForRead) as BlockReference)
                    .Where(br => br != null)
                    .ToList();
                var pts = refs.Select(br => (br.Position.X, br.Position.Y)).ToList();
                var sortedIdx = BkMath.SortIndices(pts, s.Order, s.Tolerance);

                string layer = !string.IsNullOrWhiteSpace(s.Layer) ? s.Layer.Trim() : null;
                if (layer != null) Acad.EnsureLayer(tr, layer, 7);

                for (int k = 0; k < sortedIdx.Count; k++)
                {
                    var br = refs[sortedIdx[k]];
                    var label = BkMath.FormatNumber(s.Prefix, s.StartNumber, s.Step, k, s.Digits, s.Suffix);

                    bool wroteAttr = false;
                    if (s.WriteToAttribute && br.AttributeCollection != null && br.AttributeCollection.Count > 0)
                    {
                        foreach (ObjectId attId in br.AttributeCollection)
                        {
                            if (!(tr.GetObject(attId, OpenMode.ForWrite) is AttributeReference ar)) continue;
                            if (string.IsNullOrWhiteSpace(s.AttributeTag) ||
                                BkMath.WildcardMatch(ar.Tag, s.AttributeTag))
                            {
                                ar.TextString = label;
                                ar.AdjustAlignment(Acad.Db);
                                wroteAttr = true;
                                break;
                            }
                        }
                    }

                    if (!wroteAttr)
                    {
                        var anchorPt = BkCore.GetAnchorPoint(br, s.PositionAnchor);
                        var pos = new Point3d(anchorPt.X + s.OffsetX, anchorPt.Y + s.OffsetY, br.Position.Z);
                        Acad.AddText(tr, pos, s.TextHeight > 0 ? s.TextHeight : 2.5, label, layer ?? br.Layer);
                    }
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 {count}개에 일련번호를 표기했습니다.");
        }

        [CommandMethod("DAONCAD", "BKVERT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void InsertBlockAtVertices()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkVertSettings>("BKVERT", "정점·교차점에 블록/객체 삽입",
                    "선·폴리선·호·원의 정점, 끝점, 중간점, 중심점 또는 교차점에 블록이나 점을 일괄 삽입합니다."))
                return;
            var s = SettingsStore.Load<BkVertSettings>("BKVERT");
            ObjectId sampleBtrId = ObjectId.Null;

            if (s.Kind == BkVertInsertKind.PickedBlock)
            {
                while (true)
                {
                    var bid = BkCore.PickSingleBlock("정점·교차점에 삽입할 기준 블록 선택 [설정 변경(S)]", out _, out var kw, ("S", "설정 변경(S)"));
                    if (kw == "S")
                    {
                        BkCore.ShowSettings<BkVertSettings>("BKVERT", "정점·교차점에 블록/객체 삽입",
                            "선·폴리선·호·원의 정점, 끝점, 중간점, 중심점 또는 교차점에 블록이나 점을 일괄 삽입합니다.");
                        s = SettingsStore.Load<BkVertSettings>("BKVERT");
                        if (s.Kind != BkVertInsertKind.PickedBlock) break;
                        continue;
                    }
                    if (bid.IsNull) return;
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                        sampleBtrId = BkCore.EffectiveBtrId((BlockReference)tr.GetObject(bid, OpenMode.ForRead));
                    break;
                }
            }
            else if (s.Kind == BkVertInsertKind.NamedBlock)
            {
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                    if (!string.IsNullOrWhiteSpace(s.BlockName) && bt.Has(s.BlockName.Trim()))
                    {
                        sampleBtrId = bt[s.BlockName.Trim()];
                    }
                    else
                    {
                        var names = BkCore.GetBlockNames(tr, Acad.Db);
                        int idx = ListPicker.ChooseOne("정점·교차점에 삽입할 블록 선택", names);
                        if (idx < 0) return;
                        sampleBtrId = bt[names[idx]];
                    }
                }
            }

            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE,ARC,CIRCLE,POINT,TEXT,MTEXT") });
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n정점·교차점을 추출할 대상 객체들 선택: " }, filter);
            if (sel.Status != PromptStatus.OK) return;

            int inserted = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var placements = new List<(Point3d pt, double angle)>();
                var curves = new List<Curve>();

                foreach (var oid in sel.Value.GetObjectIds())
                {
                    var ent = tr.GetObject(oid, OpenMode.ForRead) as Entity;
                    if (ent is Curve c) curves.Add(c);

                    switch (ent)
                    {
                        case Line ln:
                            double lnAng = s.AlignToCurve ? Math.Atan2(ln.EndPoint.Y - ln.StartPoint.Y, ln.EndPoint.X - ln.StartPoint.X) : 0;
                            if (s.AtVertices) { placements.Add((ln.StartPoint, lnAng)); placements.Add((ln.EndPoint, lnAng)); }
                            if (s.AtMidpoints) placements.Add((ln.StartPoint + (ln.EndPoint - ln.StartPoint) * 0.5, lnAng));
                            break;
                        case Polyline pl:
                            int vn = pl.NumberOfVertices;
                            if (s.AtVertices)
                            {
                                for (int i = 0; i < vn; i++)
                                {
                                    var vp = pl.GetPoint3dAt(i);
                                    double ang = 0;
                                    if (s.AlignToCurve)
                                    {
                                        try
                                        {
                                            var deriv = pl.GetFirstDerivative(i);
                                            ang = Math.Atan2(deriv.Y, deriv.X);
                                        }
                                        catch (System.Exception) { }
                                    }
                                    placements.Add((vp, ang));
                                }
                            }
                            if (s.AtMidpoints)
                            {
                                int segs = pl.Closed ? vn : vn - 1;
                                for (int i = 0; i < segs; i++)
                                {
                                    double midParam = i + 0.5;
                                    var mp = pl.GetPointAtParameter(midParam);
                                    var deriv = pl.GetFirstDerivative(midParam);
                                    placements.Add((mp, s.AlignToCurve ? Math.Atan2(deriv.Y, deriv.X) : 0));
                                }
                            }
                            break;
                        case Arc arc:
                            if (s.AtVertices) { placements.Add((arc.StartPoint, 0)); placements.Add((arc.EndPoint, 0)); }
                            if (s.AtCenters) placements.Add((arc.Center, 0));
                            if (s.AtMidpoints)
                            {
                                var mp = arc.GetPointAtDist(arc.Length * 0.5);
                                var d = arc.GetFirstDerivative(arc.GetParameterAtPoint(mp));
                                placements.Add((mp, s.AlignToCurve ? Math.Atan2(d.Y, d.X) : 0));
                            }
                            break;
                        case Circle cir:
                            if (s.AtCenters || s.AtVertices) placements.Add((cir.Center, 0));
                            break;
                        case DBPoint dpt:
                            placements.Add((dpt.Position, 0));
                            break;
                        case DBText dt:
                            placements.Add((dt.Position, s.AlignToCurve ? dt.Rotation : 0));
                            break;
                        case MText mt:
                            placements.Add((mt.Location, s.AlignToCurve ? mt.Rotation : 0));
                            break;
                    }
                }

                if (s.AtIntersections && curves.Count >= 2)
                {
                    for (int i = 0; i < curves.Count; i++)
                    {
                        for (int j = i + 1; j < curves.Count; j++)
                        {
                            var pts = new Point3dCollection();
                            curves[i].IntersectWith(curves[j], Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero);
                            foreach (Point3d ip in pts)
                            {
                                double ang = 0;
                                if (s.AlignToCurve)
                                {
                                    try
                                    {
                                        var d = curves[i].GetFirstDerivative(curves[i].GetParameterAtPoint(curves[i].GetClosestPointTo(ip, false)));
                                        ang = Math.Atan2(d.Y, d.X);
                                    }
                                    catch (System.Exception) { }
                                }
                                placements.Add((ip, ang));
                            }
                        }
                    }
                }

                // 중복 위치 제거
                var unique = new List<(Point3d pt, double angle)>();
                foreach (var item in placements)
                {
                    if (!unique.Any(u => u.pt.DistanceTo(item.pt) < 1e-4))
                        unique.Add(item);
                }

                double sc = Math.Abs(s.Scale) > 1e-9 ? s.Scale : 1.0;
                foreach (var (pt, ang) in unique)
                {
                    if (s.Kind == BkVertInsertKind.PointEntity || sampleBtrId.IsNull)
                    {
                        Acad.EnsureVisiblePoints();
                        Acad.Add(tr, new DBPoint(pt));
                    }
                    else
                    {
                        var br = BkCore.InsertBlockRef(tr, Acad.Db, Acad.Db.CurrentSpaceId, sampleBtrId, pt, new Scale3d(sc, sc, sc), ang);
                        if (s.ExplodeAfter)
                            BkCore.ExplodeBlockRef(tr, Acad.Db, br, true, null, null, false, true);
                    }
                    inserted++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n정점·교차점 {inserted}곳에 객체를 삽입했습니다.");
        }

        // ═══════════════════════════════════════════════════════════════════
        // 3. 블록 폭파 (BKXNAME, BKXMINS, BKXNEST, BKXLAYER, BKXALLOW)
        // ═══════════════════════════════════════════════════════════════════

        [CommandMethod("DAONCAD", "BKXNAME", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ExplodeSpecificBlocks()
        {
            if (!BkCore.PromptSettingsIfInteractive<BkExplodeSettings>("BKXNAME", "특정 블록 폭파",
                    "선택하거나 목록에서 지정한 특정 이름의 블록 참조들만 골라 일괄 폭파합니다."))
                return;
            var namesToExplode = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (true)
            {
                var kw = BkCore.PickBlocks("폭파할 특정 블록 선택", out var picked, true, BkCore.BlocksFilter, ("N", "목록 선택(N)"));
                if (kw == "S")
                {
                    BkCore.ShowSettings<BkExplodeSettings>("BKXNAME", "특정 블록 폭파",
                        "선택하거나 목록에서 지정한 특정 이름의 블록 참조들만 골라 일괄 폭파합니다.");
                    continue;
                }
                if (kw == "N")
                {
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    {
                        var names = BkCore.GetBlockNames(tr, Acad.Db, true);
                        var chosen = ListPicker.Choose("폭파할 블록 이름 선택", names, multi: true);
                        if (chosen == null || chosen.Count == 0) return;
                        foreach (var idx in chosen) namesToExplode.Add(names[idx]);
                    }
                    break;
                }
                if (picked == null || picked.Length == 0) return;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    foreach (var id in picked)
                        if (tr.GetObject(id, OpenMode.ForRead) is BlockReference br)
                            namesToExplode.Add(BkCore.EffectiveName(tr, br));
                }
                break;
            }

            var s = SettingsStore.Load<BkExplodeSettings>("BKXNAME");
            int count = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var targets = BkCore.FindBlockRefs(tr, Acad.Db, (br, name) => namesToExplode.Contains(name), false, true);
                foreach (var br in targets)
                {
                    ExplodeWithSettings(tr, Acad.Db, br, s);
                    count++;
                }
                if (s.PurgeAfter) BkCore.PurgeUnusedBlocks(tr, Acad.Db);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n특정 블록 {count}개를 폭파했습니다.");
        }

        [CommandMethod("DAONCAD", "BKXMINS", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ExplodeMInsertBlocks()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkExplodeSettings>(
                "폭파할 다중 삽입 블록(MInsert) 선택", "BKXMINS", "다중 삽입 블록 폭파",
                "다중 행·열 배열 블록(MInsertBlock)을 개별 블록 참조들로 분리하거나 완전 폭파합니다.");
            if (ids == null || ids.Length == 0) return;

            var s = SettingsStore.Load<BkExplodeSettings>("BKXMINS");
            int processed = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var obj = tr.GetObject(id, OpenMode.ForRead);
                    if (obj is MInsertBlock mib)
                    {
                        var positions = BkMath.MInsertPositions(
                            mib.Position.X, mib.Position.Y,
                            mib.Rotation,
                            mib.Columns, mib.Rows,
                            mib.ColumnSpacing, mib.RowSpacing);
                        var attrs = BkCore.ReadAttributes(tr, mib);
                        foreach (var (px, py) in positions)
                        {
                            var singleBr = BkCore.InsertBlockRef(
                                tr, Acad.Db, mib.OwnerId, mib.BlockTableRecord,
                                new Point3d(px, py, mib.Position.Z),
                                mib.ScaleFactors, mib.Rotation, mib.Layer, mib.Color, attrs);
                            if (s.ExplodeNested)
                                ExplodeWithSettings(tr, Acad.Db, singleBr, s);
                        }
                        mib.UpgradeOpen();
                        mib.Erase();
                        processed++;
                    }
                    else if (obj is BlockReference br)
                    {
                        ExplodeWithSettings(tr, Acad.Db, br, s);
                        processed++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n다중 삽입 블록 {processed}개를 분해했습니다.");
        }

        [CommandMethod("DAONCAD", "BKXNEST", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ExplodeNestedBlocks()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkExplodeSettings>(
                "하위 블록까지 모두 폭파할 블록 선택", "BKXNEST", "블록 안에 블록 모두 폭파",
                "선택한 블록과 그 내부에 중첩된 하위 블록까지 재귀적으로 모두 폭파합니다.");
            if (ids == null || ids.Length == 0) return;

            var s = SettingsStore.Load<BkExplodeSettings>("BKXNEST");
            int count = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br)) continue;
                    string targetLayer = ResolveExplodeLayer(tr, br, s);
                    Color overrideColor = ResolveExplodeColor(s);
                    count += BkCore.ExplodeNested(tr, Acad.Db, br, !s.InnerOnly, targetLayer, overrideColor);
                }
                if (s.PurgeAfter) BkCore.PurgeUnusedBlocks(tr, Acad.Db);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n중첩 블록 {count}개를 모두 폭파했습니다.");
        }

        [CommandMethod("DAONCAD", "BKXLAYER", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ExplodeBlocksToLayer()
        {
            var ids = BkCore.SelectBlocksWithSettings<BkExplodeSettings>(
                "지정 레이어로 폭파할 블록 선택", "BKXLAYER", "블록을 레이어로 폭파",
                "선택한 블록을 폭파하면서 폭파된 모든 객체를 블록 레이어·블록 이름 레이어·지정 레이어로 변경합니다.");
            if (ids == null || ids.Length == 0) return;

            var s = SettingsStore.Load<BkExplodeSettings>("BKXLAYER");
            int count = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br)) continue;
                    ExplodeWithSettings(tr, Acad.Db, br, s);
                    count++;
                }
                if (s.PurgeAfter) BkCore.PurgeUnusedBlocks(tr, Acad.Db);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 {count}개를 레이어로 폭파했습니다.");
        }

        private static void ExplodeWithSettings(Transaction tr, Database db, BlockReference br, BkExplodeSettings s)
        {
            string targetLayer = ResolveExplodeLayer(tr, br, s);
            Color overrideColor = ResolveExplodeColor(s);
            if (s.ExplodeNested)
                BkCore.ExplodeNested(tr, db, br, !s.InnerOnly, targetLayer, overrideColor);
            else
                BkCore.ExplodeBlockRef(tr, db, br, s.KeepAttrAsText, targetLayer, overrideColor, s.ColorMode == BkExplodeColorMode.PreserveVisual, s.EraseOriginal);
        }

        private static string ResolveExplodeLayer(Transaction tr, BlockReference br, BkExplodeSettings s)
        {
            switch (s.LayerMode)
            {
                case BkExplodeLayerMode.BlockLayer:
                    return br.Layer;
                case BkExplodeLayerMode.BlockNameLayer:
                    return BkMath.SanitizeName(BkCore.EffectiveName(tr, br), br.Layer);
                case BkExplodeLayerMode.CustomLayer:
                    return !string.IsNullOrWhiteSpace(s.CustomLayer) ? s.CustomLayer.Trim() : br.Layer;
                default:
                    return null;
            }
        }

        private static Color ResolveExplodeColor(BkExplodeSettings s)
        {
            switch (s.ColorMode)
            {
                case BkExplodeColorMode.ByLayer:
                    return Color.FromColorIndex(ColorMethod.ByLayer, 256);
                case BkExplodeColorMode.ByBlock:
                    return Color.FromColorIndex(ColorMethod.ByBlock, 0);
                default:
                    return null;
            }
        }

        [CommandMethod("DAONCAD", "BKXALLOW", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void SetBlockExplodable()
        {
            ObjectId[] picked = null;
            var im = Acad.Ed.SelectImplied();
            if (im.Status == PromptStatus.OK) picked = im.Value.GetObjectIds();
            if (picked == null)
                BkCore.PickBlocks("폭파 가능 설정을 바꿀 블록 선택 (엔터 = 전체 블록)", out picked, false);

            var allow = Acad.AskYesNo("선택(또는 전체) 블록의 폭파(Explode)를 허용하시겠습니까?", true);
            if (allow == null) return;

            int changed = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var targetBtrIds = new HashSet<ObjectId>();
                if (picked != null && picked.Length > 0)
                {
                    foreach (var id in picked)
                    {
                        if (tr.GetObject(id, OpenMode.ForRead) is BlockReference br)
                            targetBtrIds.Add(BkCore.EffectiveBtrId(br));
                    }
                }
                else
                {
                    var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                    foreach (ObjectId btrId in bt)
                    {
                        var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                        if (!btr.IsLayout && !btr.IsFromExternalReference && !btr.IsDependent)
                            targetBtrIds.Add(btrId);
                    }
                }

                foreach (var btrId in targetBtrIds)
                {
                    var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForWrite);
                    if (btr.Explodable != allow.Value)
                    {
                        btr.Explodable = allow.Value;
                        changed++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n블록 정의 {changed}개의 폭파 가능 여부를 '{(allow.Value ? "허용" : "금지")}'(으)로 설정했습니다.");
        }
    }
}

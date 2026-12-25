using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.LayerManager;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Layer.LayerPropCommands))]

namespace DaonCad.General.Layer
{
    // ── 설정 ────────────────────────────────────────────────────────────────

    /// <summary>LYPR 한 레이어 특성 (창을 열 때 선택한 레이어 값으로 채운다)</summary>
    public sealed class LayerPropSettings
    {
        [Setting("레이어 이름", "레이어")] public string Name { get; set; } = "";
        [Setting("색상 (번호 또는 R,G,B)", "레이어")] public string Color { get; set; } = "7";
        [Setting("선종류", "레이어", Options = "Continuous,HIDDEN,CENTER,DASHED,PHANTOM,DOT,DASHDOT,BORDER")] public string Linetype { get; set; } = "Continuous";
        [Setting("선가중치 (mm)", "레이어", Options = LayerNaming.LineWeightOptions)] public string LineWeight { get; set; } = "기본값";
        [Setting("투명도 (0~90)", "레이어")] public int Transparency { get; set; }
        [Setting("설명", "레이어")] public string Description { get; set; } = "";
        [Setting("켜기", "상태", Column = 1)] public bool On { get; set; } = true;
        [Setting("동결", "상태", Column = 1)] public bool Frozen { get; set; }
        [Setting("잠금", "상태", Column = 1)] public bool Locked { get; set; }
        [Setting("플롯", "상태", Column = 1)] public bool Plot { get; set; } = true;
        [Setting("특성 변경 없이 아래 레이어에 병합", "병합", Column = 1)] public bool MergeInstead { get; set; }
        [Setting("병합할 레이어", "병합", Column = 1, EnableIf = "MergeInstead", Pick = PickKind.Layer)] public string MergeInto { get; set; } = "";
        [Setting("병합 후 레이어 퍼지", "병합", Column = 1, EnableIf = "MergeInstead")] public bool Purge { get; set; } = true;
    }

    public enum LayerScope
    {
        [Label("모든 레이어")] All,
        [Label("이름 조건에 맞는 레이어")] Named,
    }

    public sealed class BulkPropSettings
    {
        [Setting("대상", "레이어", Radio = true)] public LayerScope Scope { get; set; } = LayerScope.Named;
        [Setting("레이어 이름 (쉼표로 여러 개, *, ? 가능)", "레이어", EnableIf = "Scope=Named", Pick = PickKind.Layer)] public string Names { get; set; } = "";
        [Setting("전체 이름이 같은 레이어만", "레이어", EnableIf = "Scope=Named", Tip = "끄면 이름 일부만 같아도 바꿉니다.")] public bool Exact { get; set; } = true;
        [Setting("외부참조 레이어도", "레이어")] public bool IncludeXref { get; set; }

        [Setting("색상 바꾸기", "바꿀 특성", Column = 1, Order = 1)] public bool SetColor { get; set; }
        [Setting("  색상 (번호 또는 R,G,B)", "바꿀 특성", Column = 1, Order = 2, EnableIf = "SetColor")] public string Color { get; set; } = "8";
        [Setting("선종류 바꾸기", "바꿀 특성", Column = 1, Order = 3)] public bool SetLinetype { get; set; }
        [Setting("  선종류", "바꿀 특성", Column = 1, Order = 4, EnableIf = "SetLinetype", Options = "Continuous,HIDDEN,CENTER,DASHED,PHANTOM,DOT")] public string Linetype { get; set; } = "Continuous";
        [Setting("선가중치 바꾸기", "바꿀 특성", Column = 1, Order = 5)] public bool SetLineWeight { get; set; }
        [Setting("  선가중치 (mm)", "바꿀 특성", Column = 1, Order = 6, EnableIf = "SetLineWeight", Options = LayerNaming.LineWeightOptions)] public string LineWeight { get; set; } = "기본값";
        [Setting("켜기 상태 바꾸기", "바꿀 특성", Column = 1, Order = 7)] public bool SetOn { get; set; }
        [Setting("  켬", "바꿀 특성", Column = 1, Order = 8, EnableIf = "SetOn")] public bool On { get; set; } = true;
        [Setting("동결 상태 바꾸기", "바꿀 특성", Column = 1, Order = 9)] public bool SetFrozen { get; set; }
        [Setting("  동결", "바꿀 특성", Column = 1, Order = 10, EnableIf = "SetFrozen")] public bool Frozen { get; set; }
        [Setting("잠금 상태 바꾸기", "바꿀 특성", Column = 1, Order = 11)] public bool SetLocked { get; set; }
        [Setting("  잠금", "바꿀 특성", Column = 1, Order = 12, EnableIf = "SetLocked")] public bool Locked { get; set; }
        [Setting("플롯 상태 바꾸기", "바꿀 특성", Column = 1, Order = 13)] public bool SetPlot { get; set; }
        [Setting("  플롯", "바꿀 특성", Column = 1, Order = 14, EnableIf = "SetPlot")] public bool Plot { get; set; } = true;
    }

    public sealed class LayerStateApplySettings
    {
        [Setting("켜기/끄기", "적용할 특성")] public bool On { get; set; } = true;
        [Setting("동결", "적용할 특성")] public bool Frozen { get; set; } = true;
        [Setting("잠금", "적용할 특성")] public bool Locked { get; set; } = true;
        [Setting("플롯", "적용할 특성")] public bool Plot { get; set; } = true;
        [Setting("색상", "적용할 특성", Column = 1)] public bool Color { get; set; } = true;
        [Setting("선종류", "적용할 특성", Column = 1)] public bool Linetype { get; set; } = true;
        [Setting("선가중치", "적용할 특성", Column = 1)] public bool LineWeight { get; set; } = true;
        [Setting("투명도", "적용할 특성", Column = 1)] public bool Transparency { get; set; } = true;
    }

    public enum ColorAsk
    {
        [Label("색상 번호 입력")] Number,
        [Label("색상 선택 창")] Dialog,
        [Label("항상 같은 색")] Fixed,
        [Label("색을 가져올 객체 선택")] FromObject,
    }

    public sealed class LayerColorSettings
    {
        [Setting("색상 지정 방식", "색상", Radio = true)] public ColorAsk Ask { get; set; } = ColorAsk.Dialog;
        [Setting("항상 쓸 색 (번호 또는 R,G,B)", "색상", EnableIf = "Ask=Fixed")] public string Fixed { get; set; } = "8";
    }

    public sealed class RenameSettings
    {
        [Setting("찾을 글자", "문자 교체")] public string Find { get; set; } = "";
        [Setting("바꿀 글자", "문자 교체")] public string Replace { get; set; } = "";
        [Setting("삭제 시작 위치 (0 = 안 함)", "문자 삭제")] public int DeleteFrom { get; set; }
        [Setting("삭제할 글자 수", "문자 삭제")] public int DeleteCount { get; set; }
        [Setting("대·소문자", "대·소문자", Radio = true)] public CaseChange Case { get; set; } = CaseChange.None;
        [Setting("머리말", "문자 추가", Column = 1)] public string Prefix { get; set; } = "";
        [Setting("중간말", "문자 추가", Column = 1)] public string Middle { get; set; } = "";
        [Setting("중간말 위치 (몇 번째 글자 뒤, 0 = 안 함)", "문자 추가", Column = 1)] public int MiddleAt { get; set; }
        [Setting("꼬리말", "문자 추가", Column = 1)] public string Suffix { get; set; } = "";
        [Setting("일련 번호 넣기", "일련 번호", Column = 1)] public bool Serial { get; set; }
        [Setting("시작 번호", "일련 번호", Column = 1, EnableIf = "Serial")] public int SerialStart { get; set; } = 1;
        [Setting("증분", "일련 번호", Column = 1, EnableIf = "Serial")] public int SerialStep { get; set; } = 1;
        [Setting("자릿수", "일련 번호", Column = 1, EnableIf = "Serial")] public int SerialDigits { get; set; } = 2;
        [Setting("이름 뒤에 (끄면 앞에)", "일련 번호", Column = 1, EnableIf = "Serial")] public bool SerialAtEnd { get; set; } = true;

        public LayerNaming.RenameRule Rule() => new LayerNaming.RenameRule
        {
            Find = Find, Replace = Replace, DeleteFrom = DeleteFrom, DeleteCount = DeleteCount, Case = Case,
            Prefix = Prefix, Suffix = Suffix, Middle = Middle, MiddleAt = MiddleAt,
            Serial = Serial, SerialStart = SerialStart, SerialStep = SerialStep, SerialDigits = SerialDigits, SerialAtEnd = SerialAtEnd,
        };
    }

    public sealed class XrefColorSettings
    {
        [Setting("색상 지정 방식", "색상", Radio = true)] public ColorAsk Ask { get; set; } = ColorAsk.Fixed;
        [Setting("항상 쓸 색 (번호 또는 R,G,B)", "색상", EnableIf = "Ask=Fixed")] public string Fixed { get; set; } = "8";
        [Setting("Xref 안의 ByLayer 아닌 객체도 같은 색으로 (XREFOVERRIDE=1)", "기타", Column = 1)] public bool Override { get; set; }
    }

    public enum AfterSelect
    {
        [Label("대상 레이어 객체 선택")] PickObject,
        [Label("레이어 목록 창 보기")] List,
    }

    public sealed class ToLayerSettings
    {
        [Setting("객체 선택 후", "실행", Radio = true)] public AfterSelect Then { get; set; } = AfterSelect.PickObject;
        [Setting("잠긴 레이어 객체 제외", "대상")] public bool SkipLocked { get; set; } = true;
        [Setting("블록 내부 객체도 적용 (변경만)", "대상")] public bool BlockInner { get; set; }
        [Setting("색상", "특성 처리", Column = 1, Radio = true)] public PropMode Color { get; set; } = PropMode.Keep;
        [Setting("선종류", "특성 처리", Column = 1, Radio = true)] public PropMode Linetype { get; set; } = PropMode.Keep;
        [Setting("선가중치", "특성 처리", Column = 1, Radio = true)] public PropMode LineWeight { get; set; } = PropMode.Keep;
        [Setting("투명도", "특성 처리", Column = 1, Radio = true)] public PropMode Transparency { get; set; } = PropMode.Keep;

        internal LayerDb.MoveOptions Options() => new LayerDb.MoveOptions
        {
            SkipLocked = SkipLocked, BlockInner = BlockInner, Color = Color, Linetype = Linetype, LineWeight = LineWeight, Transparency = Transparency,
        };
    }

    public sealed class NewLayerToSettings
    {
        [Setting("새 레이어 이름", "새 레이어")] public string Name { get; set; } = "";
        [Setting("색상 (번호 또는 R,G,B)", "새 레이어")] public string Color { get; set; } = "7";
        [Setting("선종류", "새 레이어", Options = "Continuous,HIDDEN,CENTER,DASHED,PHANTOM,DOT")] public string Linetype { get; set; } = "Continuous";
        [Setting("선가중치 (mm)", "새 레이어", Options = LayerNaming.LineWeightOptions)] public string LineWeight { get; set; } = "기본값";
        [Setting("플롯", "새 레이어")] public bool Plot { get; set; } = true;
        [Setting("블록 내부 객체도 적용", "옮긴 객체", Column = 1)] public bool BlockInner { get; set; }
        [Setting("색상", "옮긴 객체", Column = 1, Radio = true)] public PropMode ObjColor { get; set; } = PropMode.Keep;
        [Setting("선종류", "옮긴 객체", Column = 1, Radio = true)] public PropMode ObjLinetype { get; set; } = PropMode.Keep;
    }

    /// <summary>도면 › 레이어 관리 (2): 특성 변경·일괄 수정·상태 적용·색상·이름·외부참조·다른 레이어로</summary>
    public sealed class LayerPropCommands
    {
        // ── LYPR 레이어 특성 변경 ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "LYPR", CommandFlags.Modal)]
        public void EditLayer()
        {
            var r = Acad.Ed.GetNestedEntity(new PromptNestedEntityOptions("\n특성을 바꿀 레이어의 객체 선택: "));
            if (r.Status != PromptStatus.OK) return;
            var s = SettingsStore.Load<LayerPropSettings>("LYPR");
            string layer;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var e = (Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                layer = e.Layer;
                var rec = (LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForRead);
                s.Name = rec.Name; s.Color = LayerInput.ColorText(rec.Color); s.Linetype = LayerInput.LinetypeName(tr, rec.LinetypeObjectId);
                s.LineWeight = rec.LineWeight < 0 ? "기본값" : ((int)rec.LineWeight / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                s.Transparency = rec.Transparency.IsByAlpha ? (int)Math.Round((255 - rec.Transparency.Alpha) * 100 / 255.0) : 0;
                s.Description = rec.Description; s.On = !rec.IsOff; s.Frozen = rec.IsFrozen; s.Locked = rec.IsLocked; s.Plot = rec.IsPlottable;
                s.MergeInstead = false;
            }
            if (SettingsDialog.Show("LYPR", "레이어 특성 변경 — " + layer, "선택한 객체의 레이어 특성을 바꿉니다. 0·외부참조 레이어는 이름을 바꿀 수 없습니다.", s,
                    new[] { new DialogAction("go", "확인") }) == null) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                if (s.MergeInstead)
                {
                    if (string.IsNullOrWhiteSpace(s.MergeInto)) { Acad.Write("\n병합할 레이어를 정하세요."); return; }
                    var tid = LayerDb.Ensure(tr, Acad.Db, s.MergeInto.Trim());
                    if (lt[layer] == Acad.Db.Clayer) Acad.Db.Clayer = tid;
                    int n = LayerDb.MergeInto(tr, Acad.Db, new[] { layer }, tid, new LayerDb.MoveOptions());
                    var p = s.Purge ? LayerDb.Purge(tr, Acad.Db, new[] { layer }) : new List<string>();
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\n'{layer}' 객체 {n}개를 '{s.MergeInto}'(으)로 병합했습니다." + (p.Count > 0 ? " 레이어를 지웠습니다." : ""));
                    return;
                }
                var rec = (LayerTableRecord)tr.GetObject(lt[layer], OpenMode.ForWrite);
                var name = s.Name.Trim();
                if (name != rec.Name)
                {
                    if (rec.Name == "0" || rec.IsDependent) Acad.Write("\n0·외부참조 레이어는 이름을 바꿀 수 없어 이름은 그대로 둡니다.");
                    else if (!LayerNaming.IsValid(name)) Acad.Write($"\n이름에 쓸 수 없는 글자({LayerNaming.Invalid})가 있어 이름은 그대로 둡니다.");
                    else if (lt.Has(name)) Acad.Write($"\n'{name}' 레이어가 이미 있습니다. 합치려면 '병합'을 쓰세요.");
                    else rec.Name = name;
                }
                ApplyLayerProps(tr, Acad.Db, rec, s.Color, s.Linetype, s.LineWeight);
                rec.Transparency = new Transparency((byte)Math.Round(255 * (100 - Math.Max(0, Math.Min(90, s.Transparency))) / 100.0));
                rec.Description = s.Description ?? "";
                rec.IsOff = !s.On;
                if (rec.ObjectId != Acad.Db.Clayer) rec.IsFrozen = s.Frozen;
                rec.IsLocked = s.Locked;
                rec.IsPlottable = s.Plot;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Ed.Regen();
            Acad.Write($"\n레이어 '{layer}' 특성을 바꿨습니다.");
        }

        private static void ApplyLayerProps(Transaction tr, Database db, LayerTableRecord rec, string color, string linetype, string lineWeight)
        {
            var c = LayerInput.ParseColor(color);
            if (c != null) rec.Color = c;
            if (!string.IsNullOrWhiteSpace(linetype)) rec.LinetypeObjectId = LayerInput.Linetype(tr, db, linetype.Trim());
            var lw = LayerNaming.ParseLineWeight(lineWeight);
            if (lw.HasValue) rec.LineWeight = (LineWeight)lw.Value;
        }

        // ── LYPRA 특정 레이어 특성 일괄 수정 ────────────────────────────────

        [CommandMethod("DAONCAD", "LYPRA", CommandFlags.Session)]
        public void BulkProps()
        {
            var s = SettingsStore.Load<BulkPropSettings>("LYPRA");
            using (Acad.Doc.LockDocument())
                if (SettingsDialog.Show("LYPRA", "특정 레이어 특성 일괄 수정", "모든 레이어 또는 이름 조건에 맞는 레이어의 체크한 특성만 바꿉니다. 여러 도면에 한 번에 적용할 수 있습니다.", s,
                        new[] { new DialogAction("go", "실행") }) == null) return;
            var files = DrawingBatch.AskTargets("특성을 바꿀");
            if (files == null) return;
            LayerManageCommands.RunOn(files, (db, tr) =>
            {
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                int n = 0;
                foreach (ObjectId id in lt)
                {
                    var rec = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    if (rec.IsErased || (!s.IncludeXref && rec.IsDependent)) continue;
                    if (s.Scope == LayerScope.Named && !Matches(rec.Name, s.Names, s.Exact)) continue;
                    rec.UpgradeOpen();
                    ApplyLayerProps(tr, db, rec, s.SetColor ? s.Color : null, s.SetLinetype ? s.Linetype : null, s.SetLineWeight ? s.LineWeight : null);
                    if (s.SetOn) rec.IsOff = !s.On;
                    if (s.SetFrozen && id != db.Clayer) rec.IsFrozen = s.Frozen;
                    if (s.SetLocked) rec.IsLocked = s.Locked;
                    if (s.SetPlot && !rec.Name.Equals("Defpoints", StringComparison.OrdinalIgnoreCase)) rec.IsPlottable = s.Plot;
                    n++;
                }
                return $"레이어 {n}개 수정";
            }, true);
        }

        internal static bool Matches(string name, string names, bool exact)
        {
            foreach (var raw in (names ?? "").Split(','))
            {
                var p = raw.Trim();
                if (p.Length == 0) continue;
                if (p.IndexOf('*') >= 0 || p.IndexOf('?') >= 0) { if (LayerRules.NameMatches(name, p)) return true; }
                else if (exact ? string.Equals(name, p, StringComparison.OrdinalIgnoreCase) : name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        // ── LYST 레이어 상태 일괄 적용 ──────────────────────────────────────

        [CommandMethod("DAONCAD", "LYST", CommandFlags.Session)]
        public void LayerStates()
        {
            var s = SettingsStore.Load<LayerStateApplySettings>("LYST");
            while (true)
            {
                List<string> names;
                using (Acad.Doc.LockDocument())
                {
                    var lsm = Acad.Db.LayerStateManager;
                    names = StateNames(Acad.Db);
                    var k = Acad.AskKeyword($"레이어 상태 [저장(S)/다른 도면에 적용(A)/삭제(D)/적용 특성(P)] <적용> (저장된 상태 {names.Count}개): ",
                        new[] { "S", "A", "D", "P" }, names.Count > 0 ? "A" : "S");
                    if (k == null) return;
                    if (k == "P")
                    {
                        SettingsDialog.Show("LYST", "레이어 상태 일괄 적용", "다른 도면에 적용할 때 되돌릴 특성입니다.", s, new[] { new DialogAction("ok", "확인") });
                        continue;
                    }
                    if (k == "S")
                    {
                        var def = "다온_" + DateTime.Now.ToString("MMdd_HHmm");
                        var n = Acad.GetString($"상태 이름 <{def}>: ", true);
                        if (n == null) return;
                        n = n.Trim().Length == 0 ? def : n.Trim();
                        if (lsm.HasLayerState(n)) lsm.DeleteLayerState(n);
                        lsm.SaveLayerState(n, Mask(s), ObjectId.Null);
                        Acad.Write($"\n레이어 상태 '{n}'을(를) 저장했습니다. 다른 도면에 적용하려면 LYST → A.");
                        return;
                    }
                    if (names.Count == 0) { Acad.Write("\n저장된 레이어 상태가 없습니다. 먼저 저장(S)하세요."); continue; }
                    var i = ListPicker.ChooseOne(k == "D" ? "삭제할 레이어 상태" : "적용할 레이어 상태", names);
                    if (i < 0) return;
                    if (k == "D") { lsm.DeleteLayerState(names[i]); Acad.Write($"\n'{names[i]}'을(를) 지웠습니다."); return; }

                    var state = names[i];
                    var files = DrawingBatch.PickDrawings();
                    if (files == null || files.Count == 0) return;
                    var las = Path.Combine(Path.GetTempPath(), "daoncad_" + Guid.NewGuid().ToString("N") + ".las");
                    lsm.ExportLayerState(state, las);
                    var mask = Mask(s);
                    int done = DrawingBatch.Run(files, (db, tr) =>
                    {
                        var m = db.LayerStateManager;
                        if (m.HasLayerState(state)) m.DeleteLayerState(state);
                        m.ImportLayerState(las);
                        m.RestoreLayerState(state, ObjectId.Null, 0, mask);
                        return $"'{state}' 적용";
                    }, true);
                    try { File.Delete(las); } catch (System.Exception) { }
                    Acad.Write($"\n도면 {done}/{files.Count}개에 적용했습니다. 닫힌 도면은 저장했고 .bak 사본을 남겼습니다.");
                    return;
                }
            }
        }

        private static List<string> StateNames(Database db)
        {
            var res = new List<string>();
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var id = db.LayerStateManager.LayerStatesDictionaryId(false);
                if (!id.IsNull)
                    foreach (DBDictionaryEntry e in (DBDictionary)tr.GetObject(id, OpenMode.ForRead)) res.Add(e.Key);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            return res.OrderBy(n => n, LayerNaming.NaturalComparer.Instance).ToList();
        }

        private static LayerStateMasks Mask(LayerStateApplySettings s)
        {
            var m = LayerStateMasks.None;
            if (s.On) m |= LayerStateMasks.On;
            if (s.Frozen) m |= LayerStateMasks.Frozen;
            if (s.Locked) m |= LayerStateMasks.Locked;
            if (s.Plot) m |= LayerStateMasks.Plot;
            if (s.Color) m |= LayerStateMasks.Color;
            if (s.Linetype) m |= LayerStateMasks.LineType;
            if (s.LineWeight) m |= LayerStateMasks.LineWeight;
            if (s.Transparency) m |= LayerStateMasks.Transparency;
            return m;
        }

        // ── LYC 레이어 색상 변경 ────────────────────────────────────────────

        [CommandMethod("DAONCAD", "LYC", CommandFlags.Modal)]
        public void LayerColor()
        {
            void Apply(IEnumerable<string> layers)
            {
                var s = SettingsStore.Load<LayerColorSettings>("LYC");
                var c = AskColorBy(s.Ask, s.Fixed);
                if (c == null) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                    foreach (var n in layers.Where(lt.Has)) ((LayerTableRecord)tr.GetObject(lt[n], OpenMode.ForWrite)).Color = c;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Write($"\n{string.Join(", ", layers)} → 색 {LayerInput.ColorText(c)}");
            }
            var picked = LayerPicker.Collect("색상을 바꿀 레이어의 객체 선택", false, layer => Apply(new[] { layer }));
            if (picked == null) return;
            if (SettingsStore.Load<LayerPickSettings>(LayerPicker.Store).Mode == LayerPickMode.Window && picked.Layers.Count > 0) Apply(picked.Layers);
        }

        internal static Color AskColorBy(ColorAsk ask, string fixedColor)
        {
            switch (ask)
            {
                case ColorAsk.Number:
                    var s = Acad.GetString("색상 번호 또는 R,G,B: ", true);
                    return LayerInput.ParseColor(s);
                case ColorAsk.Fixed:
                    return LayerInput.ParseColor(fixedColor);
                case ColorAsk.FromObject:
                    var r = Acad.Ed.GetEntity("\n색을 가져올 객체 선택: ");
                    if (r.Status != PromptStatus.OK) return null;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        var e = (Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                        return e.Color.IsByLayer ? ((LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForRead)).Color : e.Color;
                    }
                default:
                    return LayerInput.AskColor();
            }
        }

        // ── LYVPC 레이어 VP 색상 변경 ───────────────────────────────────────

        [CommandMethod("DAONCAD", "LYVPC", CommandFlags.Modal)]
        public void ViewportColor()
        {
            if (Acad.Db.TileMode || Convert.ToInt32(Autodesk.AutoCAD.ApplicationServices.Core.Application.GetSystemVariable("CVPORT")) == 1)
            {
                Acad.Write("\n배치의 뷰포트 안(모형 공간)에서 실행하세요.");
                return;
            }
            var vpId = Acad.Ed.CurrentViewportObjectId;
            var r = Acad.Ed.GetNestedEntity(new PromptNestedEntityOptions("\nVP 색상을 바꿀 레이어의 객체 선택: "));
            if (r.Status != PromptStatus.OK) return;
            var c = LayerInput.AskColor();
            if (c == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var e = (Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                var rec = (LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForWrite);
                var ovr = rec.GetViewportOverrides(vpId);
                ovr.Color = c;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n레이어 '{rec.Name}'의 이 뷰포트 색을 {LayerInput.ColorText(c)}(으)로 바꿨습니다.");
            }
            Acad.Ed.Regen();
        }

        // ── LYRNM 레이어 이름 일괄 변환 (대응표) ─────────────────────────────

        [CommandMethod("DAONCAD", "LYRNM", CommandFlags.Session)]
        public void RenameByMap()
        {
            List<(string from, string to, short? color)> map;
            using (Acad.Doc.LockDocument())
            {
                var k = Acad.AskKeyword("이름 대응표 [엑셀 범위(E)/텍스트 파일(T)] <엑셀>: ", new[] { "E", "T" }, "E");
                if (k == null) return;
                if (k == "E")
                {
                    var rows = LayerInput.ExcelRows("원래 이름, 새 이름, (색상) 범위");
                    if (rows == null) return;
                    map = LayerNaming.ParseMap(rows);
                }
                else
                {
                    var f = Acad.PickFile("레이어 이름 대응표", "텍스트 (*.txt;*.csv;*.tsv)|*.txt;*.csv;*.tsv");
                    if (f == null) return;
                    map = LayerNaming.ParseMap(LayerNaming.SplitLines(File.ReadAllText(f)));
                }
            }
            if (map.Count == 0) { Acad.Write("\n대응표가 비어 있습니다 (원래 이름, 새 이름)."); return; }
            Acad.Write($"\n대응 {map.Count}개를 읽었습니다.");
            var files = DrawingBatch.AskTargets("이름을 바꿀");
            if (files == null) return;
            LayerManageCommands.RunOn(files, (db, tr) =>
            {
                int renamed = 0, merged = 0;
                foreach (var (from, to, color) in map)
                {
                    if (!LayerDb.Rename(tr, db, from, LayerNaming.Clean(to), out var m)) continue;
                    if (m) merged++; else renamed++;
                    if (color.HasValue)
                    {
                        var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                        var n = LayerNaming.Clean(to);
                        if (lt.Has(n)) ((LayerTableRecord)tr.GetObject(lt[n], OpenMode.ForWrite)).Color = Color.FromColorIndex(ColorMethod.ByAci, color.Value);
                    }
                }
                return $"이름 변경 {renamed}개, 병합 {merged}개";
            }, true);
        }

        // ── LYRN 레이어 이름 변경 (규칙) ────────────────────────────────────

        [CommandMethod("DAONCAD", "LYRN", CommandFlags.Modal)]
        public void Rename()
        {
            var chosen = LayerInput.ChooseLayers("이름을 바꿀 레이어");
            if (chosen == null) return;
            chosen = chosen.OrderBy(n => n, LayerNaming.NaturalComparer.Instance).ToList();
            var s = SettingsStore.Load<RenameSettings>("LYRN");
            while (true)
            {
                if (SettingsDialog.Show("LYRN", "레이어 이름 변경", $"고른 레이어 {chosen.Count}개의 이름을 교체·삭제·대소문자·머리말·꼬리말·일련 번호로 바꿉니다.", s,
                        new[] { new DialogAction("go", "미리보기") }) == null) return;
                List<string> existing;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    existing = LayerAccess.Read(tr, Acad.Db).Select(l => l.Name).ToList();
                var rule = s.Rule();
                var plan = LayerNaming.Plan(chosen, existing, (n, i) => LayerNaming.Rename(n, rule, i));
                if (plan.Count == 0) { Acad.Write("\n바뀌는 이름이 없습니다."); continue; }
                var ok = ListPicker.Choose("바꿀 이름 확인 (체크한 것만 바꿈)", plan.Select(p => $"{p.from}  →  {p.to}").ToList(), true,
                    plan.Select(p => p.merge ? "병합" : "").ToList(), Enumerable.Range(0, plan.Count).ToList());
                if (ok == null) continue;
                int renamed = 0, merged = 0;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var i in ok)
                        if (LayerDb.Rename(tr, Acad.Db, plan[i].from, plan[i].to, out var m)) { if (m) merged++; else renamed++; }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Write($"\n이름 변경 {renamed}개" + (merged > 0 ? $", 같은 이름 레이어로 병합 {merged}개" : ""));
                return;
            }
        }

        // ── LYXC 외부참조 색상 변경 ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "LYXC", CommandFlags.Modal)]
        public void XrefColor()
        {
            while (true)
            {
                var s = SettingsStore.Load<XrefColorSettings>("LYXC");
                var xrefs = PickXrefs("레이어 색상을 바꿀 외부참조 선택 [목록(N)/설정 변경(S)]: ", allowSettings: true, out var wantSettings);
                if (wantSettings)
                {
                    SettingsDialog.Show("LYXC", "외부참조 색상 변경", "외부참조의 모든 레이어 색을 한 색으로 바꿔 지금 작업과 구분합니다.", s, new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (xrefs == null || xrefs.Count == 0) return;
                var c = AskColorBy(s.Ask, s.Fixed);
                if (c == null) return;
                int n = 0;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (ObjectId id in (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead))
                    {
                        var rec = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                        var x = new LayerState { Name = rec.Name }.XrefName;
                        if (x == null || !xrefs.Contains(x, StringComparer.OrdinalIgnoreCase)) continue;
                        rec.UpgradeOpen();
                        rec.Color = c;
                        n++;
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                if (s.Override)
                    try { Autodesk.AutoCAD.ApplicationServices.Core.Application.SetSystemVariable("XREFOVERRIDE", 1); }
                    catch (System.Exception) { Acad.Write("\nXREFOVERRIDE를 설정하지 못했습니다 (AutoCAD 2016 이상)."); }
                Acad.Ed.Regen();
                Acad.Write($"\n외부참조 {xrefs.Count}개, 레이어 {n}개 색을 {LayerInput.ColorText(c)}(으)로 바꿨습니다.");
                return;
            }
        }

        /// <summary>외부참조 고르기: 도면에서 선택 또는 N = 목록. 이름 목록.</summary>
        private static List<string> PickXrefs(string prompt, bool allowSettings, out bool wantSettings)
        {
            wantSettings = false;
            var o = new PromptEntityOptions("\n" + prompt) { AppendKeywordsToMessage = false };
            o.Keywords.Add("N");
            if (allowSettings) o.Keywords.Add("S");
            var r = Acad.Ed.GetEntity(o);
            if (r.Status == PromptStatus.Keyword)
            {
                if (r.StringResult.ToUpperInvariant() == "S") { wantSettings = true; return null; }
                var all = XrefNames();
                if (all.Count == 0) { Acad.Write("\n도면에 외부참조가 없습니다."); return null; }
                var c = ListPicker.Choose("외부참조", all, true);
                return c?.Select(i => all[i]).ToList();
            }
            if (r.Status != PromptStatus.OK) return null;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (!(tr.GetObject(r.ObjectId, OpenMode.ForRead) is BlockReference br)) { Acad.Write("\n외부참조가 아닙니다."); return null; }
                var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                if (!btr.IsFromExternalReference) { Acad.Write("\n외부참조가 아닙니다."); return null; }
                return new List<string> { btr.Name };
            }
        }

        private static List<string> XrefNames()
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                return bt.Cast<ObjectId>().Select(id => (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead))
                    .Where(b => b.IsFromExternalReference).Select(b => b.Name).OrderBy(n => n).ToList();
            }
        }

        // ── LYXRS 외부참조 레이어 상태 복원 ─────────────────────────────────

        [CommandMethod("DAONCAD", "LYXRS", CommandFlags.Modal)]
        public void XrefReset()
        {
            var k = Acad.AskKeyword("[선택한 외부참조(S)/모든 외부참조(A)] <선택>: ", new[] { "S", "A" }, "S");
            if (k == null) return;
            var names = k == "A" ? XrefNames() : PickXrefs("레이어 상태를 원본대로 되돌릴 외부참조 선택 [목록(N)]: ", false, out _);
            if (names == null || names.Count == 0) return;
            var ids = new ObjectIdCollection();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                foreach (var n in names) if (bt.Has(n)) ids.Add(bt[n]);
            }
            // VISRETAIN=0으로 다시 불러오면 외부참조 레이어가 원본 도면 상태로 돌아간다
            var old = Acad.Db.Visretain;
            try
            {
                Acad.Db.Visretain = false;
                Acad.Db.ReloadXrefs(ids);
            }
            finally { Acad.Db.Visretain = old; }
            Acad.Ed.Regen();
            Acad.Write($"\n외부참조 {ids.Count}개의 레이어 상태를 원본대로 다시 불러왔습니다.");
        }

        // ── LYXM 외부참조 레이어 특성을 다른 참조에 적용 ─────────────────────

        [CommandMethod("DAONCAD", "LYXM", CommandFlags.Modal)]
        public void XrefMatch()
        {
            var all = XrefNames();
            if (all.Count < 2) { Acad.Write("\n외부참조가 두 개 이상 있어야 합니다."); return; }
            var src = ListPicker.ChooseOne("특성을 가져올(원본) 외부참조", all);
            if (src < 0) return;
            var others = all.Where((n, i) => i != src).ToList();
            var tgt = ListPicker.Choose("적용할 외부참조", others, true);
            if (tgt == null || tgt.Count == 0) return;

            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                var prefix = all[src] + "|";
                foreach (ObjectId id in lt)
                {
                    var a = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    if (!a.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    var tail = a.Name.Substring(prefix.Length);
                    foreach (var t in tgt.Select(i => others[i] + "|" + tail).Where(lt.Has))
                    {
                        var b = (LayerTableRecord)tr.GetObject(lt[t], OpenMode.ForWrite);
                        b.Color = a.Color; b.LinetypeObjectId = a.LinetypeObjectId; b.LineWeight = a.LineWeight; b.Transparency = a.Transparency;
                        b.IsOff = a.IsOff; b.IsFrozen = a.IsFrozen; b.IsLocked = a.IsLocked; b.IsPlottable = a.IsPlottable;
                        n++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Ed.Regen();
            Acad.Write($"\n같은 이름 레이어 {n}개에 '{all[src]}' 특성을 적용했습니다.");
        }

        // ── LYCPTO 다른 레이어로 복사 / LYMV 다른 레이어로 변경 ──────────────

        [CommandMethod("DAONCAD", "LYCPTO", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void CopyTo() => ToLayer("LYCPTO", "다른 레이어로 복사", copy: true);

        [CommandMethod("DAONCAD", "LYMV", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void MoveTo() => ToLayer("LYMV", "다른 레이어로 변경", copy: false);

        private static void ToLayer(string code, string title, bool copy)
        {
            ObjectId[] ids = null;
            var implied = Acad.Ed.SelectImplied();
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            while (ids == null)
            {
                var kw = LayerChangeCommands.SelectWithKeywords($"{title} 할 객체 선택", new[] { ("S", "설정 변경(S)") }, null, out ids);
                if (kw == "S")
                {
                    SettingsDialog.Show(code, title, "옮길 레이어를 고르는 방법과 객체 특성 처리를 정합니다.", SettingsStore.Load<ToLayerSettings>(code), new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (ids == null) return;
            }
            var s = SettingsStore.Load<ToLayerSettings>(code);
            var layer = s.Then == AfterSelect.List ? LayerInput.ChooseOne("대상 레이어") : PickTargetLayer();
            if (layer == null) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lid = LayerDb.Ensure(tr, Acad.Db, layer);
                int n = copy ? LayerDb.CopyToLayer(tr, Acad.Db, ids, lid, s.Options()).Count : LayerDb.MoveToLayer(tr, Acad.Db, ids, lid, s.Options());
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {n}개를 '{layer}' 레이어로 {(copy ? "복사했습니다" : "옮겼습니다")}.");
            }
        }

        private static string PickTargetLayer()
        {
            var o = new PromptNestedEntityOptions("\n대상 레이어의 객체 선택 [레이어 목록(N)/이름 입력(E)]: ") { AppendKeywordsToMessage = false };
            o.Keywords.Add("N"); o.Keywords.Add("E");
            var r = Acad.Ed.GetNestedEntity(o);
            if (r.Status == PromptStatus.Keyword)
            {
                if (r.StringResult.ToUpperInvariant() == "N") return LayerChangeCommands.ChooseLayer("대상 레이어");
                var n = Acad.GetString("레이어 이름 (없으면 새로 만듦): ", true)?.Trim();
                return string.IsNullOrEmpty(n) || !LayerNaming.IsValid(n) ? null : n;
            }
            if (r.Status != PromptStatus.OK) return null;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                return ((Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead)).Layer;
        }

        // ── LYMVN 새 레이어로 변경 ──────────────────────────────────────────

        [CommandMethod("DAONCAD", "LYMVN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void MoveToNew()
        {
            ObjectId[] ids;
            var implied = Acad.Ed.SelectImplied();
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n새 레이어로 옮길 객체 선택: " });
                if (r.Status != PromptStatus.OK) return;
                ids = r.Value.GetObjectIds();
            }
            var s = SettingsStore.Load<NewLayerToSettings>("LYMVN");
            s.Name = "";
            while (true)
            {
                if (SettingsDialog.Show("LYMVN", "새 레이어로 변경", $"객체 {ids.Length}개를 새 레이어를 만들어 옮깁니다. 이름은 꼭 입력하세요.", s,
                        new[] { new DialogAction("go", "만들고 옮기기") }) == null) return;
                if (LayerNaming.IsValid(s.Name?.Trim())) break;
                Acad.Write($"\n레이어 이름을 입력하세요 (쓸 수 없는 글자: {LayerNaming.Invalid}).");
                if (Acad.IsConsole) return;
            }
            var name = s.Name.Trim();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                bool existed = lt.Has(name);
                var lid = LayerDb.Ensure(tr, Acad.Db, name);
                if (!existed)
                {
                    var rec = (LayerTableRecord)tr.GetObject(lid, OpenMode.ForWrite);
                    ApplyLayerProps(tr, Acad.Db, rec, s.Color, s.Linetype, s.LineWeight);
                    rec.IsPlottable = s.Plot;
                }
                int n = LayerDb.MoveToLayer(tr, Acad.Db, ids, lid, new LayerDb.MoveOptions { BlockInner = s.BlockInner, Color = s.ObjColor, Linetype = s.ObjLinetype });
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n{(existed ? "이미 있는" : "새")} 레이어 '{name}'(으)로 객체 {n}개를 옮겼습니다.");
            }
        }
    }
}

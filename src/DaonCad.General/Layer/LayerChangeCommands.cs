using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Layer.LayerChangeCommands))]

namespace DaonCad.General.Layer
{
    /// <summary>레이어를 바꿀 때 객체의 색상·선종류·선가중치·투명도 처리</summary>
    public enum PropMode
    {
        [Label("변경 없음")] Keep,
        [Label("보존 (보이는 모양 유지)")] Preserve,
        [Label("ByLayer")] ByLayer,
        [Label("ByBlock")] ByBlock,
    }

    public enum CurrentLayerMode
    {
        [Label("객체 레이어만 현재로")] LayerOnly,
        [Label("객체 레이어와 색상을 현재로")] LayerAndColor,
    }

    /// <summary>LYTO(현재 레이어로 변경)·LYM(레이어 일치)이 함께 쓰는 설정</summary>
    public sealed class ChangeLayerSettings
    {
        [Setting("잠긴 레이어 객체 제외", "대상", Tip = "끄면 잠긴 레이어 객체도 바꿉니다.")]
        public bool SkipLocked { get; set; } = true;

        [Setting("블록 내부 객체도 적용", "대상",
            Tip = "블록 정의 안의 객체 레이어도 바꿉니다. 같은 블록을 쓰는 도면 전체가 함께 바뀝니다.")]
        public bool BlockInner { get; set; }

        [Setting("색상", "특성 처리", Column = 1, Radio = true)]
        public PropMode Color { get; set; } = PropMode.Keep;

        [Setting("선종류", "특성 처리", Column = 1, Radio = true)]
        public PropMode Linetype { get; set; } = PropMode.Keep;

        [Setting("선가중치", "특성 처리", Column = 1, Radio = true)]
        public PropMode LineWeight { get; set; } = PropMode.Keep;

        [Setting("투명도", "특성 처리", Column = 1, Radio = true)]
        public PropMode Transparency { get; set; } = PropMode.Keep;
    }

    public sealed class CopyToLayerSettings
    {
        [Setting("복사 후 이동", "복사")]
        public bool MoveAfter { get; set; }

        [Setting("잠긴 레이어 객체는 복사 제외", "복사")]
        public bool SkipLocked { get; set; } = true;

        [Setting("복사한 객체 색상", "복사", Radio = true)]
        public PropMode Color { get; set; } = PropMode.ByLayer;
    }

    public sealed class SetCurrentSettings
    {
        [Setting("현재로 설정", "현재 레이어", Radio = true)]
        public CurrentLayerMode Mode { get; set; } = CurrentLayerMode.LayerOnly;

        [Setting("사용자 레이어 1", "번호로 바로 설정 (1~9 입력)", Column = 1, Pick = PickKind.Layer, Order = 1)] public string L1 { get; set; } = "";
        [Setting("사용자 레이어 2", "번호로 바로 설정 (1~9 입력)", Column = 1, Pick = PickKind.Layer, Order = 2)] public string L2 { get; set; } = "";
        [Setting("사용자 레이어 3", "번호로 바로 설정 (1~9 입력)", Column = 1, Pick = PickKind.Layer, Order = 3)] public string L3 { get; set; } = "";
        [Setting("사용자 레이어 4", "번호로 바로 설정 (1~9 입력)", Column = 1, Pick = PickKind.Layer, Order = 4)] public string L4 { get; set; } = "";
        [Setting("사용자 레이어 5", "번호로 바로 설정 (1~9 입력)", Column = 1, Pick = PickKind.Layer, Order = 5)] public string L5 { get; set; } = "";
        [Setting("사용자 레이어 6", "번호로 바로 설정 (1~9 입력)", Column = 1, Pick = PickKind.Layer, Order = 6)] public string L6 { get; set; } = "";
        [Setting("사용자 레이어 7", "번호로 바로 설정 (1~9 입력)", Column = 1, Pick = PickKind.Layer, Order = 7)] public string L7 { get; set; } = "";
        [Setting("사용자 레이어 8", "번호로 바로 설정 (1~9 입력)", Column = 1, Pick = PickKind.Layer, Order = 8)] public string L8 { get; set; } = "";
        [Setting("사용자 레이어 9", "번호로 바로 설정 (1~9 입력)", Column = 1, Pick = PickKind.Layer, Order = 9)] public string L9 { get; set; } = "";

        public string User(int n) => new[] { L1, L2, L3, L4, L5, L6, L7, L8, L9 }[n - 1];
    }

    /// <summary>도면 › 레이어: 현재 레이어로 설정·변경·복사, 레이어 일치</summary>
    public sealed class LayerChangeCommands
    {
        // ── LYCUR 현재 레이어로 설정 ──────────────────────────────────────────

        [CommandMethod("DAONCAD", "LYCUR", CommandFlags.Modal)]
        public void SetCurrent()
        {
            while (true)
            {
                var s = SettingsStore.Load<SetCurrentSettings>("LYCUR");
                var o = new PromptEntityOptions("\n현재로 설정할 레이어의 객체 선택 [0 레이어(0)/사용자 레이어(1~9)/설정 변경(S)]: ")
                {
                    AllowNone = true,
                    AppendKeywordsToMessage = false,
                };
                foreach (var k in new[] { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", "S" }) o.Keywords.Add(k);
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    if (r.StringResult.ToUpperInvariant() == "S")
                    {
                        SettingsDialog.Show("LYCUR", "현재 레이어로 설정", "객체를 골라 현재 레이어를 바꿉니다. 1~9를 누르면 등록한 레이어가 현재가 됩니다.", s,
                            new[] { new DialogAction("ok", "확인") });
                        continue;
                    }
                    int n = int.Parse(r.StringResult);
                    var name = n == 0 ? "0" : s.User(n);
                    if (string.IsNullOrWhiteSpace(name)) { Acad.Write($"\n사용자 레이어 {n}이(가) 비어 있습니다. S로 등록하세요."); continue; }
                    MakeCurrent(name, null);
                    return;
                }
                if (r.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var e = (Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                    MakeCurrent(e.Layer, s.Mode == CurrentLayerMode.LayerAndColor ? e.Color : null);
                }
                return;
            }
        }

        private static void MakeCurrent(string layer, Color color)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var id = Acad.EnsureLayer(tr, layer, 7);
                var rec = (LayerTableRecord)tr.GetObject(id, OpenMode.ForWrite);
                if (rec.IsFrozen) rec.IsFrozen = false;
                if (rec.IsOff) rec.IsOff = false;
                Acad.Db.Clayer = id;
                if (color != null) Acad.Db.Cecolor = color;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n현재 레이어: {layer}" + (color != null ? $"  색상: {color.ColorNameForDisplay}" : ""));
        }

        // ── LYTO 현재 레이어로 변경 ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "LYTO", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ToCurrent()
        {
            var ids = SelectWithSettings("현재 레이어로 바꿀 객체 선택", "LYTO", "현재 레이어로 변경");
            if (ids == null) return;
            var s = SettingsStore.Load<ChangeLayerSettings>("LYTO");
            string layer;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                layer = LayerAccess.Current(tr, Acad.Db);
            int n = ChangeLayer(ids, layer, s);
            Acad.Write($"\n객체 {n}개를 현재 레이어 '{layer}'(으)로 바꿨습니다.");
        }

        // ── LYM 레이어 일치 ──────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "LYM", CommandFlags.Modal)]
        public void Match()
        {
            string layer = null;
            while (layer == null)
            {
                var o = new PromptEntityOptions("\n원본 객체 선택 [레이어 입력(E)/목록(N)/설정 변경(S)]: ") { AppendKeywordsToMessage = false };
                o.Keywords.Add("E"); o.Keywords.Add("N"); o.Keywords.Add("S");
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    var k = r.StringResult.ToUpperInvariant();
                    if (k == "E") layer = Acad.GetString("레이어 이름 (없으면 새로 만듦): ", true)?.Trim();
                    else if (k == "N") layer = ChooseLayer("적용할 레이어");
                    else ShowChangeSettings("LYM", "레이어 일치");
                    if (string.IsNullOrEmpty(layer)) layer = null;
                    continue;
                }
                if (r.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    layer = ((Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead)).Layer;
            }
            Acad.Write($"\n적용할 레이어: {layer}");

            var ids = SelectWithSettings("레이어를 바꿀 객체 선택", "LYM", "레이어 일치");
            if (ids == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, layer, 7);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            int n = ChangeLayer(ids, layer, SettingsStore.Load<ChangeLayerSettings>("LYM"));
            Acad.Write($"\n객체 {n}개를 '{layer}' 레이어로 바꿨습니다.");
        }

        // ── LYCOPY 현재 레이어로 복사 ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "LYCOPY", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void CopyToCurrent()
        {
            ObjectId[] ids = null;
            var implied = Acad.Ed.SelectImplied();
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            while (ids == null)
            {
                var kw = SelectWithKeywords("현재 레이어로 복사할 객체 선택", new[] { ("T", "선택 객체 종류만 복사(T)"), ("S", "설정 변경(S)") }, null, out ids);
                if (kw == "S")
                {
                    SettingsDialog.Show("LYCOPY", "현재 레이어로 복사", "선택한 객체를 같은 자리에 현재 레이어로 복사합니다.",
                        SettingsStore.Load<CopyToLayerSettings>("LYCOPY"), new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (kw == "T")
                {
                    // 견본 객체의 종류만 남기고 고른다
                    Acad.Write("\n복사할 종류의 견본 객체를 고르세요.");
                    var sample = Acad.Ed.GetSelection();
                    if (sample.Status != PromptStatus.OK) return;
                    var kinds = sample.Value.GetObjectIds().Select(i => i.ObjectClass.DxfName).Distinct().ToArray();
                    Acad.Write($"\n종류: {string.Join(", ", kinds)}");
                    var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, string.Join(",", kinds)) });
                    var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n복사할 객체 선택 (견본 종류만): " }, filter);
                    if (r.Status != PromptStatus.OK) return;
                    ids = r.Value.GetObjectIds();
                    continue;
                }
                if (kw == null && ids == null) return;
            }

            var s = SettingsStore.Load<CopyToLayerSettings>("LYCOPY");
            var copies = new List<ObjectId>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lockedLayers = LockedLayers(tr);
                var src = new ObjectIdCollection();
                ObjectId owner = ObjectId.Null;
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    if (s.SkipLocked && lockedLayers.Contains(e.Layer)) continue;
                    owner = e.OwnerId;
                    src.Add(id);
                }
                if (src.Count == 0) { Acad.Write("\n복사할 객체가 없습니다 (잠긴 레이어 객체 제외)."); return; }

                var map = new IdMapping();
                Acad.Db.DeepCloneObjects(src, owner, map, false);
                foreach (IdPair p in map)
                {
                    if (!p.IsPrimary || !p.IsCloned) continue;
                    var c = (Entity)tr.GetObject(p.Value, OpenMode.ForWrite);
                    var oldLayer = c.LayerId;
                    c.LayerId = Acad.Db.Clayer;
                    LayerDb.ApplyProps(tr, c, oldLayer, new LayerDb.MoveOptions { Color = s.Color });
                    copies.Add(p.Value);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n객체 {copies.Count}개를 현재 레이어로 복사했습니다.");

            if (s.MoveAfter && copies.Count > 0)
            {
                var a = Acad.GetPoint("이동 기준점 지정: ");
                if (a == null) return;
                var b = Acad.GetPoint("이동할 점 지정: ", a);
                if (b == null) return;
                var m = Matrix3d.Displacement(a.Value.GetVectorTo(b.Value));
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var id in copies) ((Entity)tr.GetObject(id, OpenMode.ForWrite)).TransformBy(m);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
        }

        // ── 공통 ────────────────────────────────────────────────────────────

        private static void ShowChangeSettings(string code, string title) =>
            SettingsDialog.Show(code, title, "레이어를 바꿀 때 잠긴 레이어·블록 내부 객체와 색상 등 특성을 어떻게 할지 정합니다.",
                SettingsStore.Load<ChangeLayerSettings>(code), new[] { new DialogAction("ok", "확인") });

        /// <summary>미리 고른 객체가 있으면 그것, 없으면 [설정 변경(S)] 키워드가 있는 선택</summary>
        private static ObjectId[] SelectWithSettings(string prompt, string code, string title)
        {
            var implied = Acad.Ed.SelectImplied();
            if (implied.Status == PromptStatus.OK) return implied.Value.GetObjectIds();
            while (true)
            {
                var kw = SelectWithKeywords(prompt, new[] { ("S", "설정 변경(S)") }, null, out var ids);
                if (kw == "S") { ShowChangeSettings(code, title); continue; }
                return ids;
            }
        }

        /// <summary>키워드가 있는 객체 선택. 키워드를 누르면 그 글자를 돌려주고 ids는 null.</summary>
        internal static string SelectWithKeywords(string prompt, (string key, string text)[] keywords, SelectionFilter filter, out ObjectId[] ids)
        {
            ids = null;
            var o = new PromptSelectionOptions();
            foreach (var (key, text) in keywords) o.Keywords.Add(key, key, text);
            o.MessageForAdding = "\n" + prompt + " " + o.Keywords.GetDisplayString(true);
            string kw = null;
            o.KeywordInput += (sender, e) =>
            {
                kw = e.Input.ToUpperInvariant();
                throw new Autodesk.AutoCAD.Runtime.Exception(ErrorStatus.OK);
            };
            PromptSelectionResult r;
            try { r = filter == null ? Acad.Ed.GetSelection(o) : Acad.Ed.GetSelection(o, filter); }
            catch (Autodesk.AutoCAD.Runtime.Exception) when (kw != null) { return kw; }
            if (r.Status == PromptStatus.OK) ids = r.Value.GetObjectIds();
            return null;
        }

        internal static string ChooseLayer(string title)
        {
            List<LayerState> layers;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                layers = LayerAccess.Read(tr, Acad.Db).OrderBy(l => l.Name).ToList();
            var i = ListPicker.ChooseOne(title, layers.Select(l => l.Name).ToList(), layers.Select(Badge).ToList());
            return i < 0 ? null : layers[i].Name;
        }

        internal static string Badge(LayerState l) =>
            string.Join(" ", new[] { l.On ? null : "꺼짐", l.Frozen ? "동결" : null, l.Locked ? "잠김" : null, l.Plot ? null : "플롯X" }.Where(x => x != null));

        private static HashSet<string> LockedLayers(Transaction tr) =>
            new HashSet<string>(LayerAccess.Read(tr, Acad.Db).Where(l => l.Locked).Select(l => l.Name), StringComparer.OrdinalIgnoreCase);

        /// <summary>객체들의 레이어를 바꾼다. 잠긴 레이어 객체는 설정에 따라 건너뛰거나 강제로 연다.</summary>
        private static int ChangeLayer(ObjectId[] ids, string layer, ChangeLayerSettings s)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                int n = LayerDb.MoveToLayer(tr, Acad.Db, ids, lt[layer], LayerDb.Options(s));
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                return n;
            }
        }
    }
}

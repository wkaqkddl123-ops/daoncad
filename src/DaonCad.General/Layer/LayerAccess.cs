using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using DaonCad.Core;

namespace DaonCad.General.Layer
{
    /// <summary>도면 레이어 표 읽기·쓰기</summary>
    internal static class LayerAccess
    {
        public static List<LayerState> Read(Transaction tr, Database db)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            var res = new List<LayerState>();
            foreach (ObjectId id in lt)
            {
                var r = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (r.IsErased) continue;
                res.Add(new LayerState { Name = r.Name, On = !r.IsOff, Frozen = r.IsFrozen, Locked = r.IsLocked, Plot = r.IsPlottable });
            }
            return res;
        }

        public static string Current(Transaction tr, Database db) =>
            ((LayerTableRecord)tr.GetObject(db.Clayer, OpenMode.ForRead)).Name;

        /// <summary>
        /// 결과를 도면에 쓴다. 현재 레이어를 바꿔야 하면 먼저 보이게 될 레이어를 켠 뒤 현재를 옮기고 나머지를 끈다
        /// (동결된 레이어는 현재로 할 수 없고, 현재 레이어는 동결할 수 없으므로).
        /// </summary>
        public static void Write(Transaction tr, Database db, LayerRules.Result r)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            var changed = new HashSet<string>(r.Changed, StringComparer.OrdinalIgnoreCase);
            var todo = r.Layers.Where(l => changed.Contains(l.Name) && lt.Has(l.Name)).ToList();

            foreach (var l in todo.Where(l => l.On && !l.Frozen)) Set(tr, lt[l.Name], l);
            if (r.NewCurrent != null && lt.Has(r.NewCurrent)) db.Clayer = lt[r.NewCurrent];
            foreach (var l in todo.Where(l => !(l.On && !l.Frozen))) Set(tr, lt[l.Name], l);
        }

        private static void Set(Transaction tr, ObjectId id, LayerState l)
        {
            var rec = (LayerTableRecord)tr.GetObject(id, OpenMode.ForWrite);
            if (rec.IsOff == l.On) rec.IsOff = !l.On;
            if (rec.IsFrozen != l.Frozen) rec.IsFrozen = l.Frozen;
            if (rec.IsLocked != l.Locked) rec.IsLocked = l.Locked;
            if (rec.IsPlottable != l.Plot) rec.IsPlottable = l.Plot;
        }

        /// <summary>레이어가 없으면 만든다 (색 7)</summary>
        public static ObjectId Ensure(Transaction tr, Database db, string name) => Acad.EnsureLayer(tr, name, 7);

        /// <summary>블록(외부참조 포함) 안 객체들의 레이어. 중첩 블록도 따라 들어간다.</summary>
        public static void CollectInner(Transaction tr, ObjectId btrId, HashSet<string> layers, HashSet<ObjectId> seen)
        {
            if (!seen.Add(btrId)) return;
            var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
            foreach (ObjectId id in btr)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is Entity e)) continue;
                layers.Add(e.Layer);
                if (e is BlockReference br) CollectInner(tr, br.BlockTableRecord, layers, seen);
            }
        }

        public static List<string> Names(IEnumerable<LayerState> layers, string pattern) =>
            layers.Where(l => LayerRules.NameMatches(l.Name, pattern)).Select(l => l.Name).ToList();

        public static void Report(LayerRules.Result r, string what)
        {
            if (r.Changed.Count == 0) Acad.Write($"\n바뀐 레이어가 없습니다.");
            else if (r.Changed.Count <= 8) Acad.Write($"\n{what}: {string.Join(", ", r.Changed)}");
            else Acad.Write($"\n{what}: 레이어 {r.Changed.Count}개");
            if (r.Skipped.Count > 0) Acad.Write($"\n현재 레이어는 동결할 수 없어 건너뜀: {string.Join(", ", r.Skipped.Distinct())}");
            if (r.NewCurrent != null) Acad.Write($"\n현재 레이어를 '{r.NewCurrent}'(으)로 바꿨습니다.");
        }
    }

    public enum LayerPickMode
    {
        [Label("개별 선택 — 블록·외부참조 안의 객체도 하나씩")] Nested,
        [Label("윈도우로 여러 개 선택")] Window,
    }

    /// <summary>객체를 골라 레이어를 정하는 명령들이 함께 쓰는 선택 설정</summary>
    public sealed class LayerPickSettings
    {
        [Setting("객체 선택 방식", "선택", Radio = true)]
        public LayerPickMode Mode { get; set; } = LayerPickMode.Nested;

        [Setting("블록은 블록 내부 객체 레이어도 처리", "선택", EnableIf = "Mode=Window",
            Tip = "블록 레이어가 A, 안의 객체 레이어가 B면 A와 B를 모두 처리합니다. 끄면 블록 자체 레이어 A만.")]
        public bool BlockInner { get; set; } = true;
    }

    /// <summary>
    /// 레이어를 고르는 공통 입력: 객체 선택(개별/윈도우), N = 이름 조건, S = 선택 설정.
    /// each가 있으면 개별 선택 때 고를 때마다 바로 적용한다(끄기·동결·잠금처럼 하나씩 하는 명령).
    /// </summary>
    internal static class LayerPicker
    {
        public const string Store = "LAYERPICK";

        public sealed class Picked
        {
            public HashSet<string> Layers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public bool ByName;
        }

        public static Picked Collect(string prompt, bool allowName, Action<string> each = null)
        {
            var picked = new Picked();
            while (true)
            {
                var s = SettingsStore.Load<LayerPickSettings>(Store);
                string kw = s.Mode == LayerPickMode.Nested
                    ? PickNested(prompt, allowName, picked, each)
                    : PickWindow(prompt, allowName, picked, s.BlockInner);

                if (kw == null) return picked.Layers.Count > 0 || each != null ? picked : null;
                if (kw == "") return picked;
                if (kw == "S")
                {
                    SettingsDialog.Show(Store, "레이어 선택 설정", "객체를 골라 레이어를 정할 때의 선택 방식입니다.", s,
                        new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (kw == "N")
                {
                    var pattern = Acad.GetString("레이어 이름에 포함된 글자 (와일드카드 *, ? 가능, 쉼표로 여러 개): ", true);
                    if (string.IsNullOrWhiteSpace(pattern)) continue;
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                        foreach (var n in LayerAccess.Names(LayerAccess.Read(tr, Acad.Db), pattern)) picked.Layers.Add(n);
                    if (picked.Layers.Count == 0) { Acad.Write("\n맞는 레이어가 없습니다."); continue; }
                    picked.ByName = true;
                    Acad.Write($"\n이름 조건에 맞는 레이어 {picked.Layers.Count}개");
                    return picked;
                }
            }
        }

        /// <summary>하나씩 고르기. 엔터 = 끝(""), 취소 = null, 키워드는 그 글자.</summary>
        private static string PickNested(string prompt, bool allowName, Picked picked, Action<string> each)
        {
            while (true)
            {
                var o = new PromptNestedEntityOptions("\n" + prompt + (allowName ? " [설정 변경(S)/특정 이름 포함만(N)]: " : " [설정 변경(S)]: "))
                {
                    AllowNone = true,
                    AppendKeywordsToMessage = false,
                };
                o.Keywords.Add("S");
                if (allowName) o.Keywords.Add("N");
                var r = Acad.Ed.GetNestedEntity(o);
                if (r.Status == PromptStatus.Keyword) return r.StringResult.ToUpperInvariant();
                if (r.Status == PromptStatus.None) return "";
                if (r.Status != PromptStatus.OK) return null;

                string layer;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    layer = ((Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead)).Layer;
                if (!picked.Layers.Add(layer)) continue;
                if (each != null) each(layer);
                else Acad.Write($"\n레이어: {layer}");
            }
        }

        private static string PickWindow(string prompt, bool allowName, Picked picked, bool blockInner)
        {
            SelectionSet ss = null;
            var implied = Acad.Ed.SelectImplied();
            if (implied.Status == PromptStatus.OK && implied.Value.Count > 0)
            {
                ss = implied.Value;
                Acad.Ed.SetImpliedSelection(Array.Empty<ObjectId>());
            }
            else
            {
                var o = new PromptSelectionOptions();
                o.Keywords.Add("S", "S", "설정 변경(S)");
                if (allowName) o.Keywords.Add("N", "N", "특정 이름 포함만(N)");
                o.MessageForAdding = "\n" + prompt + " " + o.Keywords.GetDisplayString(true);
                string kw = null;
                o.KeywordInput += (sender, e) =>
                {
                    kw = e.Input.ToUpperInvariant();
                    // 선택을 끝내고 키워드를 처리하도록 빠져나온다
                    throw new Autodesk.AutoCAD.Runtime.Exception(Autodesk.AutoCAD.Runtime.ErrorStatus.OK);
                };
                PromptSelectionResult r;
                try { r = Acad.Ed.GetSelection(o); }
                catch (Autodesk.AutoCAD.Runtime.Exception) when (kw != null) { return kw; }
                if (r.Status != PromptStatus.OK) return null;
                ss = r.Value;
            }

            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var seen = new HashSet<ObjectId>();
                foreach (ObjectId id in ss.GetObjectIds())
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    picked.Layers.Add(e.Layer);
                    if (blockInner && e is BlockReference br) LayerAccess.CollectInner(tr, br.BlockTableRecord, picked.Layers, seen);
                }
            }
            return "";
        }
    }
}

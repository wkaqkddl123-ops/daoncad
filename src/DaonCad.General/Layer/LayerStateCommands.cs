using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Layer.LayerStateCommands))]

namespace DaonCad.General.Layer
{
    /// <summary>
    /// 객체를 골라 하는 명령은 공통 선택 설정(S)과 이름 조건(N)을 쓴다.
    /// </summary>
    public sealed class LayerStateCommands
    {
        private const CommandFlags Pick = CommandFlags.Modal | CommandFlags.UsePickSet;

        // ── 객체를 골라 하나씩 바로 적용 ──────────────────────────────────────────

        [CommandMethod("DAONCAD", "LYOFF", Pick)]
        public void Off() => PickEach("끌 레이어의 객체 선택", LayerOp.Off, "끈 레이어");

        [CommandMethod("DAONCAD", "LYFRZ", Pick)]
        public void Freeze() => PickEach("동결할 레이어의 객체 선택", LayerOp.Freeze, "동결한 레이어");

        [CommandMethod("DAONCAD", "LYLCK", Pick)]
        public void Lock() => PickEach("잠글 레이어의 객체 선택", LayerOp.Lock, "잠근 레이어", allowName: false);

        [CommandMethod("DAONCAD", "LYULK", Pick)]
        public void Unlock() => PickEach("잠금 해제할 레이어의 객체 선택", LayerOp.Unlock, "잠금 해제한 레이어", allowName: false);

        [CommandMethod("DAONCAD", "LYNP", Pick)]
        public void NoPlot() => PickEach("플롯하지 않을 레이어의 객체 선택", LayerOp.NoPlot, "플롯 안 됨", allowName: false);

        [CommandMethod("DAONCAD", "LYP", Pick)]
        public void Plot() => PickEach("플롯되도록 할 레이어의 객체 선택", LayerOp.Plot, "플롯 가능", allowName: false);

        // ── 객체를 다 고른 뒤 한 번에 (선택한 것만 남기기) ─────────────────────────

        [CommandMethod("DAONCAD", "LYISO", Pick)]
        public void Isolate() => PickAll("남길(켤) 레이어의 객체 선택", LayerOp.Isolate, "켜 둔 레이어", true);

        [CommandMethod("DAONCAD", "LYFRZX", Pick)]
        public void FreezeOthers() => PickAll("동결하지 않을 레이어의 객체 선택", LayerOp.FreezeOthers, "동결하지 않은 레이어", false);

        [CommandMethod("DAONCAD", "LYLCKX", Pick)]
        public void LockOthers() => PickAll("잠그지 않을 레이어의 객체 선택", LayerOp.LockOthers, "잠그지 않은 레이어", false);

        // ── 선택 없이 바로 ──────────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "LYON", CommandFlags.Modal)]
        public void OnAll() => Run(LayerOp.OnAll, null, "켠 레이어");

        [CommandMethod("DAONCAD", "LYONF", CommandFlags.Modal)]
        public void OnlyFrozen() => Run(LayerOp.OnlyFrozen, null, "동결돼 있던 레이어만 켬 — 바뀐 레이어");

        [CommandMethod("DAONCAD", "LYONFO", CommandFlags.Modal)]
        public void OnlyFrozenOrOff() => Run(LayerOp.OnlyFrozenOrOff, null, "동결·꺼진 레이어만 켬 — 바뀐 레이어");

        [CommandMethod("DAONCAD", "LYONO", CommandFlags.Modal)]
        public void OnlyOff() => Run(LayerOp.OnlyOff, null, "꺼진 레이어만 켬 — 바뀐 레이어");

        [CommandMethod("DAONCAD", "LYONP", CommandFlags.Modal)]
        public void OnlyPlot() => Run(LayerOp.OnlyPlot, null, "플롯되는 레이어만 켬 — 바뀐 레이어");

        [CommandMethod("DAONCAD", "LYONNP", CommandFlags.Modal)]
        public void OnlyNoPlot() => Run(LayerOp.OnlyNoPlot, null, "플롯 안 되는 레이어만 켬 — 바뀐 레이어");

        [CommandMethod("DAONCAD", "LYTHW", CommandFlags.Modal)]
        public void ThawAll() => Run(LayerOp.ThawAll, null, "동결 해제한 레이어");

        [CommandMethod("DAONCAD", "LYLCKA", CommandFlags.Modal)]
        public void LockAll() => Run(LayerOp.LockAll, null, "잠근 레이어");

        [CommandMethod("DAONCAD", "LYULKA", CommandFlags.Modal)]
        public void UnlockAll() => Run(LayerOp.UnlockAll, null, "잠금 해제한 레이어");

        // ── 외부참조 ────────────────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "LYXOFF", CommandFlags.Modal)]
        public void XrefOff()
        {
            var o = new PromptEntityOptions("\n레이어를 끌 외부참조 선택: ");
            o.SetRejectMessage("\n외부참조(블록 참조)를 선택하세요.");
            o.AddAllowedClass(typeof(BlockReference), false);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status != PromptStatus.OK) return;

            string xref;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var br = (BlockReference)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                if (!btr.IsFromExternalReference) { Acad.Write("\n선택한 객체는 외부참조가 아닙니다."); return; }
                xref = btr.Name;
            }
            RunOnXrefs(new[] { xref }, on: false);
        }

        [CommandMethod("DAONCAD", "LYXON", CommandFlags.Modal)]
        public void XrefOnOff()
        {
            List<string> xrefs;
            List<string> state;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                xrefs = bt.Cast<ObjectId>().Select(id => (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead))
                    .Where(b => b.IsFromExternalReference).Select(b => b.Name).OrderBy(n => n).ToList();
                var layers = LayerAccess.Read(tr, Acad.Db);
                state = xrefs.Select(x => LayerRules.XrefSummary(layers, x)).ToList();
            }
            if (xrefs.Count == 0) { Acad.Write("\n도면에 외부참조가 없습니다."); return; }

            var chosen = ListPicker.Choose("외부참조 레이어 켜기/끄기", xrefs, true, state);
            if (chosen == null || chosen.Count == 0) return;
            var on = Acad.AskKeyword("선택한 외부참조 레이어 [켜기(O)/끄기(F)] <켜기>: ", new[] { "O", "F" }, "O");
            if (on == null) return;
            RunOnXrefs(chosen.Select(i => xrefs[i]), on == "O");
        }

        private static void RunOnXrefs(IEnumerable<string> xrefs, bool on)
        {
            var names = new HashSet<string>(xrefs, StringComparer.OrdinalIgnoreCase);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var layers = LayerAccess.Read(tr, Acad.Db);
                var targets = layers.Where(l => l.XrefName != null && names.Contains(l.XrefName)).Select(l => l.Name).ToList();
                // 켜기는 대상 레이어만 켠다 (OnAll은 전체를 켜므로 쓰지 않음)
                var r = on ? TurnOn(layers, targets) : LayerRules.Apply(layers, LayerAccess.Current(tr, Acad.Db), LayerOp.Off, targets);
                LayerAccess.Write(tr, Acad.Db, r);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                LayerAccess.Report(r, on ? "켠 외부참조 레이어" : "끈 외부참조 레이어");
            }
        }

        private static LayerRules.Result TurnOn(List<LayerState> layers, ICollection<string> targets)
        {
            var set = new HashSet<string>(targets, StringComparer.OrdinalIgnoreCase);
            var r = new LayerRules.Result { Layers = layers.Select(l => l.Clone()).ToList() };
            foreach (var l in r.Layers.Where(l => set.Contains(l.Name) && !l.On)) { l.On = true; r.Changed.Add(l.Name); }
            return r;
        }

        // ── 공통 ────────────────────────────────────────────────────────────────

        /// <summary>선택 없이 규칙 하나 적용</summary>
        internal static void Run(LayerOp op, ICollection<string> targets, string what)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var r = LayerRules.Apply(LayerAccess.Read(tr, Acad.Db), LayerAccess.Current(tr, Acad.Db), op, targets);
                LayerAccess.Write(tr, Acad.Db, r);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                LayerAccess.Report(r, what);
            }
            if (op != LayerOp.Lock && op != LayerOp.Unlock && op != LayerOp.LockAll && op != LayerOp.UnlockAll && op != LayerOp.LockOthers)
                Acad.Ed.Regen();
        }

        /// <summary>개별 선택이면 고를 때마다 바로, 윈도우·이름 조건이면 다 고른 뒤 한 번에</summary>
        private static void PickEach(string prompt, LayerOp op, string what, bool allowName = true)
        {
            var picked = LayerPicker.Collect(prompt, allowName, layer => Run(op, new[] { layer }, what));
            if (picked == null) return;
            bool appliedEach = SettingsStore.Load<LayerPickSettings>(LayerPicker.Store).Mode == LayerPickMode.Nested && !picked.ByName;
            if (!appliedEach && picked.Layers.Count > 0) Run(op, picked.Layers, what);
        }

        private static void PickAll(string prompt, LayerOp op, string what, bool allowName)
        {
            var picked = LayerPicker.Collect(prompt, allowName);
            if (picked == null || picked.Layers.Count == 0) return;
            Run(op, picked.Layers, what + " " + string.Join(", ", picked.Layers.Take(8)) + (picked.Layers.Count > 8 ? " …" : "") + " — 바뀐 레이어");
        }
    }
}

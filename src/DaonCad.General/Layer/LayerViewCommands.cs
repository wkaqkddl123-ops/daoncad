using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Layer.LayerViewCommands))]

namespace DaonCad.General.Layer
{
    public sealed class LayerBackupSettings
    {
        [Setting("끄기 상태", "백업·복원할 상태")] public bool On { get; set; } = true;
        [Setting("동결 상태", "백업·복원할 상태")] public bool Frozen { get; set; } = true;
        [Setting("잠금 상태", "백업·복원할 상태")] public bool Locked { get; set; } = true;
    }

    public sealed class VpFreezeSettings
    {
        [Setting("외부참조 레이어도 목록에 표시", "목록")] public bool IncludeXref { get; set; }
    }

    /// <summary>도면 › 레이어: 뷰포트 VP 동결(LYVPF, LYVPL), 레이어 상태 백업·복원(LYSAVE)</summary>
    public sealed class LayerViewCommands
    {
        private const string BackupDict = "DAONCAD_LAYER_BACKUP";

        // ── LYVPF 선택 레이어를 선택한 뷰포트에서 VP 동결 ──────────────────────

        [CommandMethod("DAONCAD", "LYVPF", CommandFlags.Modal)]
        public void FreezeInViewports()
        {
            if (Acad.Db.TileMode) { Acad.Write("\n배치 탭에서 실행하세요."); return; }
            var plan = AskPlan("LYVPF");
            if (plan == null) return;

            // 뷰포트 안(모형 공간)에 있으면 종이 공간으로 나와야 뷰포트를 고를 수 있다
            if (Convert.ToInt32(Autodesk.AutoCAD.ApplicationServices.Core.Application.GetSystemVariable("CVPORT")) != 1)
                Acad.Ed.SwitchToPaperSpace();
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "VIEWPORT") });
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n적용할 뷰포트 선택: " }, filter);
            if (r.Status != PromptStatus.OK) return;
            int n = Apply(plan, r.Value.GetObjectIds());
            Acad.Write($"\n뷰포트 {n}개에 적용했습니다.");
        }

        // ── LYVPL 선택 레이어를 지정 배치의 모든 뷰포트에서 VP 동결 ─────────────

        [CommandMethod("DAONCAD", "LYVPL", CommandFlags.Modal)]
        public void FreezeInLayouts()
        {
            var plan = AskPlan("LYVPL");
            if (plan == null) return;

            var layouts = new List<(string name, ObjectId btr)>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var dict = (DBDictionary)tr.GetObject(Acad.Db.LayoutDictionaryId, OpenMode.ForRead);
                foreach (DBDictionaryEntry de in dict)
                {
                    var lo = (Autodesk.AutoCAD.DatabaseServices.Layout)tr.GetObject(de.Value, OpenMode.ForRead);
                    if (!lo.ModelType) layouts.Add((lo.LayoutName, lo.BlockTableRecordId));
                }
            }
            if (layouts.Count == 0) { Acad.Write("\n배치가 없습니다."); return; }
            var chosen = ListPicker.Choose("적용할 배치", layouts.Select(l => l.name).ToList(), true);
            if (chosen == null || chosen.Count == 0) return;

            var vps = new List<ObjectId>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                foreach (var i in chosen)
                {
                    // 배치 블록의 첫 뷰포트는 종이 공간 자체 → 건너뛴다
                    bool first = true;
                    foreach (ObjectId id in (BlockTableRecord)tr.GetObject(layouts[i].btr, OpenMode.ForRead))
                    {
                        if (id.ObjectClass.DxfName != "VIEWPORT") continue;
                        if (first) { first = false; continue; }
                        vps.Add(id);
                    }
                }
            int n = Apply(plan, vps.ToArray());
            Acad.Write($"\n배치 {chosen.Count}개, 뷰포트 {n}개에 적용했습니다.");
        }

        private sealed class VpPlan
        {
            public string Action;          // F 동결, T 해제, I 선택만 켜기
            public List<ObjectId> Layers;
            public List<ObjectId> Others;  // I일 때 동결할 나머지
        }

        private static VpPlan AskPlan(string code)
        {
            var act = Acad.AskKeyword("레이어 적용 [동결(F)/해제(T)/선택 레이어만 켜기(I)/설정(S)] <동결>: ", new[] { "F", "T", "I", "S" }, "F");
            if (act == null) return null;
            if (act == "S")
            {
                SettingsDialog.Show(code, "뷰포트 레이어", "레이어 목록에 외부참조 레이어를 넣을지 정합니다.",
                    SettingsStore.Load<VpFreezeSettings>(code), new[] { new DialogAction("ok", "확인") });
                return AskPlan(code);
            }
            var s = SettingsStore.Load<VpFreezeSettings>(code);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                var all = LayerAccess.Read(tr, Acad.Db).Where(l => s.IncludeXref || !l.IsXref).OrderBy(l => l.Name).ToList();
                var title = act == "F" ? "뷰포트에서 동결할 레이어" : act == "T" ? "뷰포트에서 동결 해제할 레이어" : "뷰포트에서 켤(남길) 레이어";
                var chosen = ListPicker.Choose(title, all.Select(l => l.Name).ToList(), true, all.Select(LayerChangeCommands.Badge).ToList());
                if (chosen == null || chosen.Count == 0) return null;
                var picked = new HashSet<string>(chosen.Select(i => all[i].Name), StringComparer.OrdinalIgnoreCase);
                return new VpPlan
                {
                    Action = act,
                    Layers = picked.Select(n => lt[n]).ToList(),
                    Others = act == "I" ? LayerAccess.Read(tr, Acad.Db).Where(l => !picked.Contains(l.Name)).Select(l => lt[l.Name]).ToList() : null,
                };
            }
        }

        private static int Apply(VpPlan plan, ObjectId[] vps)
        {
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in vps)
                {
                    var vp = (Viewport)tr.GetObject(id, OpenMode.ForWrite);
                    if (plan.Action == "F") vp.FreezeLayersInViewport(plan.Layers.GetEnumerator());
                    else
                    {
                        vp.ThawLayersInViewport(plan.Layers.GetEnumerator());
                        if (plan.Action == "I" && plan.Others.Count > 0) vp.FreezeLayersInViewport(plan.Others.GetEnumerator());
                    }
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Ed.Regen();
            return n;
        }

        // ── LYSAVE 레이어 끄기·동결·잠금 상태 백업, 복원 ──────────────────────

        [CommandMethod("DAONCAD", "LYSAVE", CommandFlags.Modal)]
        public void BackupRestore()
        {
            while (true)
            {
                var s = SettingsStore.Load<LayerBackupSettings>("LYSAVE");
                var names = ListBackups();
                var k = Acad.AskKeyword($"레이어 상태 [백업(B)/복원(R)/삭제(D)/설정(S)] <{(names.Count > 0 ? "복원" : "백업")}> (저장된 백업 {names.Count}개): ",
                    new[] { "B", "R", "D", "S" }, names.Count > 0 ? "R" : "B");
                if (k == null) return;
                if (k == "S")
                {
                    SettingsDialog.Show("LYSAVE", "레이어 상태 백업·복원", "체크한 상태만 백업하고 복원합니다. 백업은 도면 안에 저장됩니다.", s,
                        new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (k == "B") { Backup(s); return; }
                if (names.Count == 0) { Acad.Write("\n저장된 백업이 없습니다."); continue; }
                var i = ListPicker.ChooseOne(k == "R" ? "복원할 백업" : "삭제할 백업", names);
                if (i < 0) return;
                if (k == "R") Restore(names[i], s); else Delete(names[i]);
                return;
            }
        }

        private static void Backup(LayerBackupSettings s)
        {
            var def = DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss");
            var name = Acad.GetString($"백업 이름 <{def}>: ", true);
            if (name == null) return;
            if (name.Trim().Length == 0) name = def;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var snap = LayerSnapshot.Take(name, LayerAccess.Read(tr, Acad.Db), s.On, s.Frozen, s.Locked);
                var dict = Dict(tr, true);
                if (dict.Contains(name)) tr.GetObject(dict.GetAt(name), OpenMode.ForWrite).Erase();
                var xr = new Xrecord { Data = Pack(snap.Format()) };
                dict.SetAt(name, xr);
                global::DaonCad.Core.AnnotationFont.Register(tr, xr, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n레이어 {snap.Layers.Count}개의 상태를 '{name}'(으)로 백업했습니다.");
            }
        }

        private static void Restore(string name, LayerBackupSettings s)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var xr = (Xrecord)tr.GetObject(Dict(tr, false).GetAt(name), OpenMode.ForRead);
                var snap = LayerSnapshot.Parse(name, Unpack(xr.Data));
                if (snap == null) { Acad.Write("\n백업을 읽지 못했습니다."); return; }
                var r = snap.Restore(LayerAccess.Read(tr, Acad.Db), LayerAccess.Current(tr, Acad.Db), s.On, s.Frozen, s.Locked);
                LayerAccess.Write(tr, Acad.Db, r);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                LayerAccess.Report(r, $"'{name}' 복원 — 바뀐 레이어");
            }
            Acad.Ed.Regen();
        }

        private static void Delete(string name)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var d = Dict(tr, false);
                tr.GetObject(d.GetAt(name), OpenMode.ForWrite).Erase();
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n백업 '{name}'을(를) 지웠습니다.");
        }

        private static List<string> ListBackups()
        {
            var names = new List<string>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var d = Dict(tr, false);
                if (d != null)
                    foreach (DBDictionaryEntry e in d) names.Add(e.Key);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            return names.OrderByDescending(n => n).ToList();
        }

        private static DBDictionary Dict(Transaction tr, bool create)
        {
            var nod = (DBDictionary)tr.GetObject(Acad.Db.NamedObjectsDictionaryId, OpenMode.ForRead);
            if (nod.Contains(BackupDict)) return (DBDictionary)tr.GetObject(nod.GetAt(BackupDict), create ? OpenMode.ForWrite : OpenMode.ForRead);
            if (!create) return null;
            nod.UpgradeOpen();
            var d = new DBDictionary();
            nod.SetAt(BackupDict, d);
            global::DaonCad.Core.AnnotationFont.Register(tr, d, true);
            return d;
        }

        // Xrecord 문자열 하나는 길이 제한이 있어 나눠 담는다
        private static ResultBuffer Pack(string text)
        {
            var rb = new ResultBuffer();
            for (int i = 0; i < text.Length; i += 200)
                rb.Add(new TypedValue((int)DxfCode.Text, text.Substring(i, Math.Min(200, text.Length - i))));
            return rb;
        }

        private static string Unpack(ResultBuffer rb) =>
            rb == null ? "" : string.Concat(rb.AsArray().Select(v => v.Value as string));
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Dm.DmStyleCommands))]

namespace DaonCad.General.Dm
{
    public enum FavRegister { [Label("치수의 스타일 값")] Style, [Label("치수 자체 설정 값 (재지정 포함)")] Own }

    public enum FavExists
    {
        [Label("덮어쓰지 않고 도면 스타일 사용")] UseDrawing,
        [Label("덮어쓰고 그 스타일 치수 갱신")] Overwrite,
        [Label("덮어쓰고 기존 스타일 이름 바꿈 (이름(1))")] Rename,
    }

    public sealed class DmFavSettings
    {
        [Setting("등록할 값", "등록")] public FavRegister Register { get; set; } = FavRegister.Style;
        [Setting("적용 후 현재 스타일로", "적용")] public bool SetCurrent { get; set; } = true;
        [Setting("도면에 같은 이름이 있으면", "적용")] public FavExists Exists { get; set; } = FavExists.UseDrawing;
    }

    public sealed class DmMergeSettings
    {
        [Setting("도면의 모든 치수 스타일 (아니면 아래 이름만)", "병합할 스타일")] public bool AllStyles { get; set; } = true;
        [Setting("병합할 스타일 이름 (쉼표, * 가능)", "병합할 스타일")] public string Names { get; set; } = "";
        [Setting("이 스타일로", "병합할 스타일")] public string Into { get; set; } = "Standard";
        [Setting("기존 치수를 이 스타일 설정대로 다시 맞춤", "설정", Column = 1)] public bool Update { get; set; }
        [Setting("병합 후 이전 스타일 소거", "설정", Column = 1)] public bool Purge { get; set; } = true;
    }

    /// <summary>치수 › 스타일: 즐겨찾기(DMFAV), 여러 도면 스타일 병합(DMSTMRG), 현재 스타일로(DMSTCUR)</summary>
    public sealed class DmStyleCommands
    {
        private static string FavFolder => Path.Combine(SettingsStore.Folder, "dimfav");

        // ── DMFAV ──────────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "DMFAV", CommandFlags.Modal)]
        public void Favorites()
        {
            var s = SettingsStore.Load<DmFavSettings>("DMFAV");
            var files = Directory.Exists(FavFolder) ? Directory.GetFiles(FavFolder, "*.dwg").OrderBy(f => f).ToList() : new List<string>();
            Acad.Write($"\n등록된 치수 스타일 {files.Count}개" + (files.Count > 0 ? ": " + string.Join(", ", files.Select(Path.GetFileNameWithoutExtension).Take(12)) : ""));
            string k;
            if (!Acad.IsConsole)
            {
                var action = SettingsDialog.Show("DMFAV", "치수 스타일 즐겨찾기", "치수 스타일을 파일로 저장해 두고 다른 도면에 꺼내 씁니다.",
                    s, new[] { new DialogAction("A", "적용"), new DialogAction("R", "등록"), new DialogAction("D", "삭제") });
                if (action == null) return;
                k = action;
            }
            else
            {
                var kAsk = Acad.AskKeyword("[등록(R)/적용(A)/삭제(D)/설정(S)] <적용>: ", new[] { "R", "A", "D", "S" }, "A");
                if (kAsk == null) return;
                if (kAsk == "S")
                {
                    SettingsDialog.Show("DMFAV", "치수 스타일 즐겨찾기", "치수 스타일을 파일로 저장해 두고 다른 도면에 꺼내 씁니다.", s, new[] { new DialogAction("ok", "확인") });
                    return;
                }
                k = kAsk;
            }
            if (k == "R") { Register(s); return; }
            if (files.Count == 0) { Acad.Write("\n등록된 스타일이 없습니다."); return; }
            var names = files.Select(Path.GetFileNameWithoutExtension).ToList();
            var pick = ListPicker.Choose(k == "A" ? "도면에 적용할 치수 스타일" : "목록에서 지울 치수 스타일", names, k == "D");
            if (pick == null || pick.Count == 0) return;
            if (k == "D") { foreach (var i in pick) File.Delete(files[i]); Acad.Write($"\n{pick.Count}개를 지웠습니다."); return; }
            Apply(files[pick[0]], s);
        }

        private static void Register(DmFavSettings s)
        {
            var o = new PromptEntityOptions("\n등록할 치수 선택: ");
            o.SetRejectMessage("\n치수를 선택하세요.");
            o.AddAllowedClass(typeof(Dimension), false);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status != PromptStatus.OK) return;
            Directory.CreateDirectory(FavFolder);
            var db = Acad.Db;
            ObjectId styleId; string name; bool temp = false;
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var d = (Dimension)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                var st = (DimStyleTableRecord)tr.GetObject(d.DimensionStyle, OpenMode.ForRead);
                name = st.Name;
                styleId = st.ObjectId;
                if (s.Register == FavRegister.Own)
                {
                    // 재지정까지 담은 설정을 잠깐 새 스타일로 만들어 저장한 뒤 지운다
                    var rec = d.GetDimstyleData();
                    var dst = (DimStyleTable)tr.GetObject(db.DimStyleTableId, OpenMode.ForWrite);
                    rec.Name = Unique(dst, name + "_자체");
                    name = rec.Name;
                    styleId = dst.Add(rec);
                    global::DaonCad.Core.AnnotationFont.Register(tr, rec, true);
                    temp = true;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            var path = Path.Combine(FavFolder, Safe(name) + ".dwg");
            using (var side = new Database(true, true))
            {
                db.WblockCloneObjects(new ObjectIdCollection(new[] { styleId }), side.DimStyleTableId, new IdMapping(), DuplicateRecordCloning.Replace, false);
                side.SaveAs(path, DwgVersion.Current);
            }
            if (temp)
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    tr.GetObject(styleId, OpenMode.ForWrite).Erase();
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            Acad.Write($"\n'{name}' 치수 스타일을 등록했습니다.");
        }

        private static string Unique(SymbolTable t, string name)
        {
            if (!t.Has(name)) return name;
            for (int i = 1; ; i++) if (!t.Has($"{name}({i})")) return $"{name}({i})";
        }

        private static string Safe(string n) => string.Concat(n.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));

        private static void Apply(string file, DmFavSettings s)
        {
            var db = Acad.Db;
            using (var side = new Database(false, true))
            {
                side.ReadDwgFile(file, FileShare.Read, true, "");
                side.CloseInput(true);
                ObjectId srcId; string name;
                using (var st = side.TransactionManager.StartTransaction())
                {
                    var t = (DimStyleTable)st.GetObject(side.DimStyleTableId, OpenMode.ForRead);
                    var rec = t.Cast<ObjectId>().Select(id => (DimStyleTableRecord)st.GetObject(id, OpenMode.ForRead))
                        .FirstOrDefault(x => x.Name.Equals(Path.GetFileNameWithoutExtension(file), StringComparison.OrdinalIgnoreCase))
                        ?? t.Cast<ObjectId>().Select(id => (DimStyleTableRecord)st.GetObject(id, OpenMode.ForRead)).First(x => !x.Name.Equals("Standard", StringComparison.OrdinalIgnoreCase) || t.Cast<ObjectId>().Count() == 1);
                    srcId = rec.ObjectId; name = rec.Name;
                    global::DaonCad.Core.AnnotationFont.Commit(st);
                }
                bool exists;
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var dst = (DimStyleTable)tr.GetObject(db.DimStyleTableId, OpenMode.ForRead);
                    exists = dst.Has(name);
                    if (exists && s.Exists == FavExists.Rename)
                    {
                        var old = (DimStyleTableRecord)tr.GetObject(dst[name], OpenMode.ForWrite);
                        old.Name = Unique(dst, name);
                        exists = false;
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                if (!exists || s.Exists != FavExists.UseDrawing)
                    side.WblockCloneObjects(new ObjectIdCollection(new[] { srcId }), db.DimStyleTableId, new IdMapping(), DuplicateRecordCloning.Replace, false);
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var dst = (DimStyleTable)tr.GetObject(db.DimStyleTableId, OpenMode.ForRead);
                    var id = dst[name];
                    if (exists && s.Exists == FavExists.Overwrite) Refresh(tr, db, id);
                    if (s.SetCurrent)
                    {
                        db.Dimstyle = id;
                        db.SetDimstyleData((DimStyleTableRecord)tr.GetObject(id, OpenMode.ForRead));
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Write($"\n'{name}' 치수 스타일을 적용했습니다." + (s.SetCurrent ? " (현재 스타일)" : ""));
            }
        }

        /// <summary>그 스타일을 쓰는 치수 모양 다시 계산</summary>
        private static void Refresh(Transaction tr, Database db, ObjectId style)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId bid in bt)
                foreach (ObjectId id in (BlockTableRecord)tr.GetObject(bid, OpenMode.ForRead))
                    if (id.ObjectClass.DxfName == "DIMENSION" && tr.GetObject(id, OpenMode.ForRead) is Dimension d && d.DimensionStyle == style)
                    {
                        d.UpgradeOpen();
                        d.RecomputeDimensionBlock(true);
                    }
        }

        // ── DMSTMRG 여러 도면 치수 스타일 병합 ─────────────────────────────

        [CommandMethod("DAONCAD", "DMSTMRG", CommandFlags.Session)]
        public void Merge()
        {
            if (SettingsDialog.Show("DMSTMRG", "치수 스타일 병합", "치수 스타일들을 하나로 합칩니다. 대상 도면에 그 스타일이 없으면 현재 도면에서 복사해 갑니다.",
                    SettingsStore.Load<DmMergeSettings>("DMSTMRG"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<DmMergeSettings>("DMSTMRG");
            var files = DrawingBatch.AskTargets("치수 스타일을 병합할");
            if (files == null) return;
            var srcDb = Acad.Db;
            if (files.Count == 0)
            {
                using (Acad.Doc.LockDocument())
                using (var tr = srcDb.TransactionManager.StartTransaction())
                {
                    Acad.Write("\n" + MergeDb(srcDb, tr, s, srcDb));
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                return;
            }
            DrawingBatch.Run(files, (db, tr) => MergeDb(db, tr, s, srcDb), true);
        }

        private static string MergeDb(Database db, Transaction tr, DmMergeSettings s, Database src)
        {
            var into = (s.Into ?? "").Trim();
            var dst = (DimStyleTable)tr.GetObject(db.DimStyleTableId, OpenMode.ForRead);
            if (!dst.Has(into) && db != src)
            {
                using (var stx = src.TransactionManager.StartOpenCloseTransaction())
                {
                    var t = (DimStyleTable)stx.GetObject(src.DimStyleTableId, OpenMode.ForRead);
                    if (t.Has(into)) src.WblockCloneObjects(new ObjectIdCollection(new[] { t[into] }), db.DimStyleTableId, new IdMapping(), DuplicateRecordCloning.Ignore, false);
                }
            }
            if (!dst.Has(into)) return $"'{into}' 치수 스타일이 없습니다.";
            var intoId = dst[into];
            var from = new HashSet<ObjectId>();
            foreach (ObjectId id in dst)
            {
                var r = (DimStyleTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (id == intoId || r.IsDependent || r.Name.Contains("$")) continue;
                if (s.AllStyles || TxNames(r.Name, s.Names)) from.Add(id);
            }
            var intoRec = (DimStyleTableRecord)tr.GetObject(intoId, OpenMode.ForRead);
            int n = 0;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId bid in bt)
            {
                var b = (BlockTableRecord)tr.GetObject(bid, OpenMode.ForRead);
                if (b.IsFromExternalReference || b.IsDependent) continue;
                foreach (ObjectId id in b)
                {
                    var e = tr.GetObject(id, OpenMode.ForRead);
                    if (e is Dimension d && from.Contains(d.DimensionStyle))
                    {
                        d.UpgradeOpen();
                        d.DimensionStyle = intoId;
                        if (s.Update) d.SetDimstyleData(intoRec);
                        n++;
                    }
                    else if (e is Leader l && from.Contains(l.DimensionStyle)) { l.UpgradeOpen(); l.DimensionStyle = intoId; n++; }
                }
            }
            if (from.Contains(db.Dimstyle)) db.Dimstyle = intoId;
            int purged = 0;
            if (s.Purge)
            {
                var c = new ObjectIdCollection(from.ToArray());
                db.Purge(c);
                foreach (ObjectId id in c) { try { tr.GetObject(id, OpenMode.ForWrite).Erase(); purged++; } catch (Autodesk.AutoCAD.Runtime.Exception) { } }
            }
            return $"치수 스타일 {from.Count}개 → '{into}', 치수 {n}개" + (purged > 0 ? $", 소거 {purged}개" : "");
        }

        private static bool TxNames(string name, string patterns) => Tx.TxEdit.NameLike(name, patterns) && Tx.TxGeom.SplitList(patterns).Count > 0;

        // ── DMSTCUR 현재 치수 스타일로 ───────────────────────────────────

        [CommandMethod("DAONCAD", "DMSTCUR", CommandFlags.Modal)]
        public void SetCurrent()
        {
            var o = new PromptEntityOptions("\n스타일을 가져올 치수 선택: ");
            o.SetRejectMessage("\n치수를 선택하세요.");
            o.AddAllowedClass(typeof(Dimension), false);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status != PromptStatus.OK) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var d = (Dimension)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                Acad.Db.Dimstyle = d.DimensionStyle;
                Acad.Db.SetDimstyleData(d.GetDimstyleData());
                var name = ((DimStyleTableRecord)tr.GetObject(d.DimensionStyle, OpenMode.ForRead)).Name;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n현재 치수 스타일: {name} (고른 치수의 재지정 값까지)");
            }
        }
    }
}

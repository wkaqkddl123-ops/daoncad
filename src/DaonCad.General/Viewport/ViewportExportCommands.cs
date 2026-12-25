using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcViewport = Autodesk.AutoCAD.DatabaseServices.Viewport;

[assembly: CommandClass(typeof(DaonCad.General.Vp.ViewportExportCommands))]

namespace DaonCad.General.Vp
{
    public sealed class VpExportSettings
    {
        [Setting("저장 폴더 (비우면 원본 도면과 같은 폴더)", "저장")] public string Folder { get; set; } = "";
        [Setting("저장 이름", "저장", Radio = true)] public ExportNaming Naming { get; set; } = ExportNaming.DrawingLayout;
        [Setting("사용자 이름 (사용자 이름(번호)일 때)", "저장")] public string Custom { get; set; } = "모형";
        [Setting("여러 도면: 첫 배치만", "저장")] public bool FirstOnly { get; set; }

        [Setting("뷰포트 경계로 자르기 (블록 + XCLIP)", "변환", Column = 1,
            Tip = "뷰포트마다 모형 객체를 블록 하나로 묶어 경계로 자릅니다. 치수·해치를 폭파하지 않습니다. 끄면 경계에 걸리는 객체도 통째로 옮깁니다.")]
        public bool Clip { get; set; } = true;
        [Setting("VP 동결·동결된 레이어 객체 제외", "변환", Column = 1)] public bool SkipFrozen { get; set; } = true;
        [Setting("사각 뷰포트 경계선 남기기", "변환", Column = 1)] public bool Border { get; set; } = true;
        [Setting("변환한 도면 열기", "변환", Column = 1)] public bool OpenAfter { get; set; }
    }

    /// <summary>도면 › 뷰포트: 배치 → 모형 도면 변환(VPEXP), 모형 뷰포트 상태 다른 도면에 복사(VPMDL)</summary>
    public sealed class ViewportExportCommands
    {
        // ── VPEXP ────────────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "VPEXP", CommandFlags.Session)]
        public void ExportLayouts()
        {
            if (!Acad.IsConsole && SettingsDialog.Show("VPEXP", "배치도면 모형도면으로 변환", "배치에 보이는 그대로(배치 객체 + 뷰포트 안 모형)를 1:1 모형 도면으로 저장합니다. 원본 도면은 바꾸지 않습니다.", SettingsStore.Load<VpExportSettings>("VPEXP"), new[] { new DialogAction("ok", "실행") }) == null) return;
            var doc = Acad.Doc;
            List<string> files;
            // 입력은 문서 잠금 밖에서 받는다 (잠근 채 물으면 콘솔에서 멈춤). 도면을 고칠 때만 잠근다.
            while (true)
            {
                var k = Acad.AskKeyword("배치를 모형 도면으로 [현재 도면(C)/여러 도면(M)/설정(S)] <현재 도면>: ", new[] { "C", "M", "S" }, "C");
                if (k == null) return;
                if (k == "S")
                {
                    SettingsDialog.Show("VPEXP", "배치도면 모형도면으로 변환",
                        "배치에 보이는 그대로(배치 객체 + 뷰포트 안 모형)를 1:1 모형 도면으로 저장합니다. 원본 도면은 바꾸지 않습니다.",
                        SettingsStore.Load<VpExportSettings>("VPEXP"), new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (k == "C") { files = null; break; }
                files = DrawingBatch.PickDrawings();
                if (files == null || files.Count == 0) return;
                break;
            }
            var s = SettingsStore.Load<VpExportSettings>("VPEXP");
            var saved = new List<string>();

            if (files == null)
            {
                List<string> layouts;
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                    layouts = VpCore.Layouts(tr, doc.Database).Select(l => l.name).ToList();
                if (layouts.Count == 0) { Acad.Write("\n배치가 없습니다."); return; }
                var cur = layouts.IndexOf(LayoutManager.Current.CurrentLayout);
                var chosen = ListPicker.Choose("모형 도면으로 바꿀 배치", layouts, true, null, new[] { Math.Max(0, cur) });
                if (chosen == null || chosen.Count == 0) return;
                using (doc.LockDocument())
                {
                    var srcPath = doc.Database.Filename;
                    int k = 0;
                    foreach (var i in chosen)
                    {
                        var path = OutPath(s, srcPath, doc.Name, layouts[i], ++k);
                        using (var tr = doc.Database.TransactionManager.StartTransaction())
                        {
                            Acad.Write("\n  " + Export(doc.Database, tr, layouts[i], path, s));
                            global::DaonCad.Core.AnnotationFont.Commit(tr);
                        }
                        saved.Add(path);
                    }
                }
            }
            else
            {
                int k = 0;
                DrawingBatch.Run(files, (db, tr) =>
                    {
                        var layouts = VpCore.Layouts(tr, db).Select(l => l.name).ToList();
                        if (s.FirstOnly) layouts = layouts.Take(1).ToList();
                        var log = new List<string>();
                        foreach (var lo in layouts)
                        {
                            var path = OutPath(s, db.Filename, db.Filename, lo, ++k);
                            log.Add(Export(db, tr, lo, path, s));
                            saved.Add(path);
                        }
                        return layouts.Count == 0 ? "배치 없음" : string.Join(" / ", log);
                    }, false);
            }
            saved = saved.Where(File.Exists).ToList();
            Acad.Write($"\n모형 도면 {saved.Count}개를 저장했습니다." + (saved.Count > 0 ? $" ({Path.GetDirectoryName(saved[0])})" : ""));
            if (s.OpenAfter && !Acad.IsConsole)
                OpenFiles(saved.Take(10));
        }

        // acmgd(화면 있는 AutoCAD 전용)를 쓰는 코드는 따로 둬서 콘솔에서 JIT 되지 않게 한다
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void OpenFiles(IEnumerable<string> files)
        {
            foreach (var f in files) Autodesk.AutoCAD.ApplicationServices.DocumentCollectionExtension.Open(AcApp.DocumentManager, f, false);
        }

        private static string OutPath(VpExportSettings s, string srcPath, string docName, string layout, int number)
        {
            var dir = !string.IsNullOrWhiteSpace(s.Folder) ? s.Folder.Trim()
                : !string.IsNullOrEmpty(srcPath) && File.Exists(srcPath) ? Path.GetDirectoryName(srcPath)
                : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            Directory.CreateDirectory(dir);
            var name = VpMath.ExportName(s.Naming, Path.GetFileNameWithoutExtension(docName), layout, number, s.Custom);
            var full = Path.Combine(dir, name + ".dwg");
            // 원본을 덮어쓰지 않는다
            if (!string.IsNullOrEmpty(srcPath) && string.Equals(Path.GetFullPath(full), Path.GetFullPath(srcPath), StringComparison.OrdinalIgnoreCase))
                full = Path.Combine(dir, name + "_모형.dwg");
            return full;
        }

        /// <summary>
        /// 배치 하나를 모형 도면 파일로. 배치 객체는 그대로, 뷰포트 안 모형은 배치 좌표로 옮겨(필요하면 블록 + XCLIP) 새 도면 모형에 넣는다.
        /// 원본에 잠시 만든 블록·참조는 끝에 지운다.
        /// </summary>
        internal static string Export(Database db, Transaction tr, string layout, string path, VpExportSettings s)
        {
            var lo = VpCore.Layouts(tr, db).FirstOrDefault(l => l.name == layout);
            if (lo.btr.IsNull) return $"{layout}: 배치 없음";
            var btr = (BlockTableRecord)tr.GetObject(lo.btr, OpenMode.ForRead);
            var vps = VpCore.AllViewports(tr, lo.btr);
            var ids = new ObjectIdCollection();
            foreach (ObjectId id in btr)
                if (id.ObjectClass.DxfName != "VIEWPORT") ids.Add(id);

            var temp = new List<ObjectId>();
            int used = 0;
            foreach (var vid in vps)
            {
                var vp = (AcViewport)tr.GetObject(vid, OpenMode.ForRead);
                if (!vp.On) continue;
                var made = ViewportCopyCommands.CopyModel(tr, db, vp, lo.btr, s.Clip, s.SkipFrozen, s.Border && !vp.NonRectClipOn);
                foreach (var m in made) { ids.Add(m); temp.Add(m); }
                used++;
            }

            using (var dst = new Database(true, true))
            {
                var map = new IdMapping();
                db.WblockCloneObjects(ids, SymbolUtilityServices.GetBlockModelSpaceId(dst), map, DuplicateRecordCloning.Ignore, false);
                dst.Insunits = db.Insunits;
                dst.SaveAs(path, DwgVersion.Current);
            }

            // 원본 정리: 임시 참조·경계선, 임시 블록 정의
            var defs = new HashSet<ObjectId>();
            foreach (var id in temp)
            {
                var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                if (e is BlockReference br) defs.Add(br.BlockTableRecord);
                e.Erase();
            }
            foreach (var d in defs) tr.GetObject(d, OpenMode.ForWrite).Erase();
            return $"{layout} → {Path.GetFileName(path)} (뷰포트 {used}개)";
        }

        // ── VPMDL 모형 뷰포트 상태를 다른 도면에 ─────────────────────────────

        [CommandMethod("DAONCAD", "VPMDL", CommandFlags.Session)]
        public void CopyModelViewports()
        {
            var doc = Acad.Doc;
            if (!doc.Database.TileMode) { Acad.Write("\n모형 탭에서 실행하세요."); return; }
            List<string> files;
            var src = new List<ViewportTableRecord>();
            using (doc.LockDocument())
            {
                doc.Editor.UpdateTiledViewportsInDatabase();
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var vt = (ViewportTable)tr.GetObject(doc.Database.ViewportTableId, OpenMode.ForRead);
                    foreach (ObjectId id in vt)
                    {
                        var r = (ViewportTableRecord)tr.GetObject(id, OpenMode.ForRead);
                        if (r.Name.Equals("*Active", StringComparison.OrdinalIgnoreCase)) src.Add((ViewportTableRecord)r.Clone());
                    }
                }
            }
            Acad.Write($"\n현재 도면 모형 뷰포트 {src.Count}개");
            files = DrawingBatch.PickDrawings();
            if (files != null && files.Count > 0)
            {
                files = files.Where(f => !string.Equals(Path.GetFullPath(f), Path.GetFullPath(doc.Name), StringComparison.OrdinalIgnoreCase)).ToList();
                int n = DrawingBatch.Run(files, (db, tr) =>
                {
                    var vt = (ViewportTable)tr.GetObject(db.ViewportTableId, OpenMode.ForWrite);
                    var act = vt.Cast<ObjectId>().Select(i => (ViewportTableRecord)tr.GetObject(i, OpenMode.ForWrite))
                        .Where(r => r.Name.Equals("*Active", StringComparison.OrdinalIgnoreCase)).ToList();
                    for (int i = 0; i < src.Count; i++)
                    {
                        ViewportTableRecord r;
                        if (i < act.Count) r = act[i];
                        else
                        {
                            r = new ViewportTableRecord { Name = "*Active" };
                            vt.Add(r);
                            global::DaonCad.Core.AnnotationFont.Register(tr, r, true);
                        }
                        Copy(src[i], r);
                    }
                    for (int i = src.Count; i < act.Count; i++) act[i].Erase();
                    return $"모형 뷰포트 {src.Count}개";
                }, true);
                Acad.Write($"\n도면 {n}개에 모형 뷰포트 상태를 복사했습니다. (열려 있는 도면은 저장 후 다시 열면 보입니다)");
            }
            foreach (var r in src) r.Dispose();
        }

        private static void Copy(ViewportTableRecord a, ViewportTableRecord b)
        {
            b.LowerLeftCorner = a.LowerLeftCorner;
            b.UpperRightCorner = a.UpperRightCorner;
            b.CenterPoint = a.CenterPoint;
            b.Height = a.Height;
            b.Width = a.Width;
            b.ViewDirection = a.ViewDirection;
            b.Target = a.Target;
            b.ViewTwist = a.ViewTwist;
            b.LensLength = a.LensLength;
            b.GridEnabled = a.GridEnabled;
            b.SnapEnabled = a.SnapEnabled;
            b.IconEnabled = a.IconEnabled;
        }
    }
}
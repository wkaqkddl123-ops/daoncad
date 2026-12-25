using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Vp;
using DaonCad.General.Xl;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcViewport = Autodesk.AutoCAD.DatabaseServices.Viewport;

[assembly: CommandClass(typeof(DaonCad.General.Fr.FrameLayoutCommands))]

namespace DaonCad.General.Fr
{
    public enum SplitFolder
    {
        [Label("원본 도면 폴더")] Same,
        [Label("원본 아래 하위 폴더")] Sub,
        [Label("지정 폴더")] Custom,
    }

    public enum SplitName
    {
        [Label("도곽 항목으로 (예: 도면번호 도면명)")] Items,
        [Label("머리말 + 번호")] Number,
        [Label("원본 이름 + 번호")] Original,
    }

    public enum ScaleAdjust
    {
        [Label("바꾸지 않음")] None,
        [Label("도곽 축척 × 배수")] FrameScale,
    }

    public sealed class FrameSplitSettings : FrameSearchSettings
    {
        [Setting("저장 위치", "저장", Column = 1, Radio = true)] public SplitFolder Folder { get; set; } = SplitFolder.Sub;
        [Setting("하위 폴더 이름 / 지정 폴더 경로", "저장", Column = 1)] public string FolderName { get; set; } = "분할";
        [Setting("같은 이름 파일이 있으면 덮어쓰기 (끄면 이름(2))", "저장", Column = 1)] public bool Overwrite { get; set; }
        [Setting("파일 이름", "이름", Column = 1, Radio = true)] public SplitName Name { get; set; } = SplitName.Items;
        [Setting("이름 만들 항목 (쉼표)", "이름", Column = 1)] public string Items { get; set; } = "도면번호,도면명";
        [Setting("항목 사이 글자", "이름", Column = 1)] public string Joiner { get; set; } = " ";
        [Setting("번호 머리말", "이름", Column = 1)] public string Prefix { get; set; } = "";
        [Setting("시작 번호", "이름", Column = 1)] public int Start { get; set; } = 1;
        [Setting("자리 수", "이름", Column = 1)] public int Digits { get; set; } = 3;
        [Setting("도곽을 원점(0,0)으로 (등록 원점, 없으면 영역 왼쪽 아래)", "도면")] public bool ToOrigin { get; set; } = true;
        [Setting("꺼짐·동결 레이어 객체도 넣기", "도면")] public bool Hidden { get; set; }
        [Setting("도곽 영역으로 LIMITS", "도면")] public bool Limits { get; set; } = true;
        [Setting("LTSCALE", "도면")] public ScaleAdjust Lt { get; set; } = ScaleAdjust.None;
        [Setting("LTSCALE 배수", "도면")] public double LtMult { get; set; } = 1;
        [Setting("DIMSCALE", "도면")] public ScaleAdjust Dim { get; set; } = ScaleAdjust.None;
        [Setting("DIMSCALE 배수", "도면")] public double DimMult { get; set; } = 1;
    }

    public enum MergeMode
    {
        [Label("블록으로 삽입")] Insert,
        [Label("블록으로 삽입 후 폭파")] Explode,
        [Label("외부참조 부착")] Attach,
        [Label("외부참조 중첩")] Overlay,
    }

    public enum MergePlace
    {
        [Label("원래 좌표")] Original,
        [Label("격자 (가로 개수 × 간격)")] Grid,
        [Label("도면 크기 + 사이 간격으로 이어서")] Sequence,
    }

    public sealed class FrameMergeSettings
    {
        [Setting("방식", "삽입", Radio = true)] public MergeMode Mode { get; set; } = MergeMode.Insert;
        [Setting("놓는 위치", "삽입", Radio = true)] public MergePlace Place { get; set; } = MergePlace.Original;
        [Setting("가로 개수 (격자·이어서)", "삽입")] public int Columns { get; set; } = 5;
        [Setting("X 간격 (격자: 칸 간격, 이어서: 도면 사이)", "삽입")] public double Dx { get; set; } = 1000;
        [Setting("Y 간격", "삽입")] public double Dy { get; set; } = 1000;
        [Setting("축척", "삽입")] public double Scale { get; set; } = 1;
        [Setting("외부참조 상대 경로", "삽입")] public bool Relative { get; set; } = true;
    }

    public sealed class FrameArrangeSettings : FrameSearchSettings
    {
        [Setting("가로로 놓기 (끄면 세로로)", "재배치", Column = 1)] public bool Horizontal { get; set; } = true;
        [Setting("한 줄(열) 개수", "재배치", Column = 1)] public int Count { get; set; } = 5;
        [Setting("가로 간격", "재배치", Column = 1)] public double GapX { get; set; } = 50;
        [Setting("세로 간격", "재배치", Column = 1)] public double GapY { get; set; } = 50;
        [Setting("하나씩 골라 순서 정하기", "재배치", Column = 1)] public bool OneByOne { get; set; }
    }

    public enum OriginBasis
    {
        [Label("등록 도곽 (원점 또는 영역 왼쪽 아래)")] Frame,
        [Label("특정 레이어 사각형 왼쪽 아래")] LayerRect,
        [Label("도면 전체 왼쪽 아래")] Extents,
    }

    public sealed class FrameOriginSettings
    {
        [Setting("원점 기준", "원점", Radio = true)] public OriginBasis Basis { get; set; } = OriginBasis.Frame;
        [Setting("사각형 레이어", "원점", Pick = PickKind.Layer)] public string Layer { get; set; } = "";
    }

    public sealed class FrameNavSettings : FrameSearchSettings
    {
        [Setting("화면 여유 (1 = 꽉 차게, 최대 5)", "탐색", Column = 1)] public double Zoom { get; set; } = 1.1;
    }

    public sealed class FrameLayoutSettings : FrameSearchSettings
    {
        [Setting("배치 이름 항목 (비우면 머리말 + 번호)", "배치", Column = 1)] public string NameItem { get; set; } = "도면번호";
        [Setting("배치 이름 머리말", "배치", Column = 1)] public string Prefix { get; set; } = "도면";
        [Setting("뷰포트 레이어", "배치", Column = 1, Pick = PickKind.Layer)] public string VpLayer { get; set; } = "G-WORK-VPRT";
        [Setting("뷰포트 잠금", "배치", Column = 1)] public bool Lock { get; set; } = true;
    }

    /// <summary>도면 › 도곽 (2): 도면 분할(FRSPLIT), 다중 도면 삽입(FRMERGE), 정렬 재배치(FRARR), 원점 이동(FRORG), 도곽 탐색(FRNAV), 도곽마다 배치(FRLAYOUT)</summary>
    public sealed class FrameLayoutCommands
    {
        // ── FRSPLIT 도면 분할 ──────────────────────────────────────────────

        [CommandMethod("DAONCAD", "FRSPLIT", CommandFlags.Session)]
        public void Split()
        {
            var k = FrameCommands.Menu<FrameSplitSettings>("FRSPLIT", "도면 분할",
                "등록 도곽마다 도곽 영역의 객체를 한 장씩 새 도면으로 저장합니다. 배치의 도곽은 뷰포트 안 모형까지 잘라 넣습니다. 원본은 바꾸지 않습니다.",
                "도면 분할 [모든 도곽(A)/등록(R)/설정(S)] <모든 도곽>: ", new[] { "A" }, "A");
            if (k == null) return;
            var defs = FrameRegistry.LoadOrRegister();
            if (defs.Count == 0) return;
            var s = SettingsStore.Load<FrameSplitSettings>("FRSPLIT");
            var files = DrawingBatch.AskTargets("나눌");
            if (files == null) return;
            if (files.Count == 0) files.Add(Acad.Doc.Name);
            var saved = new List<string>();
            int serial = 0;
            DrawingBatch.Run(files, (db, tr) =>
            {
                var src = XlIo.DrawingPath(db);
                var dir = s.Folder == SplitFolder.Custom && !string.IsNullOrWhiteSpace(s.FolderName) ? s.FolderName.Trim()
                    : Path.Combine(File.Exists(src) ? Path.GetDirectoryName(src) : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                                   s.Folder == SplitFolder.Sub ? FrameMath.SafeName(s.FolderName ?? "분할") : "");
                Directory.CreateDirectory(dir);
                var hits = s.Find(tr, db, defs);
                var texts = new Dictionary<ObjectId, List<FrameText>>();
                int n = 0;
                foreach (var h in hits)
                {
                    if (!texts.TryGetValue(h.Space, out var tl)) texts[h.Space] = tl = FrameFinder.Texts(tr, h.Space);
                    var name = FileName(s, h, tr, tl, Path.GetFileNameWithoutExtension(src), serial++);
                    var path = Path.Combine(dir, name + ".dwg");
                    if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(src), StringComparison.OrdinalIgnoreCase)) path = Path.Combine(dir, name + "_분할.dwg");
                    if (!s.Overwrite) for (int i = 2; File.Exists(path); i++) path = Path.Combine(dir, $"{name}({i}).dwg");
                    SaveFrame(db, tr, h, s, path);
                    saved.Add(path);
                    n++;
                }
                return $"도곽 {n}개 → {dir}";
            }, false);
            Acad.Write($"\n도면 {saved.Count}장으로 나눠 저장했습니다.");
        }

        private static string FileName(FrameSplitSettings s, FrameHit h, Transaction tr, List<FrameText> tl, string original, int serial)
        {
            if (s.Name == SplitName.Items)
            {
                var parts = (s.Items ?? "").Split(',').Select(t => h.Def.Item(t.Trim())).Where(it => it != null)
                    .Select(it => FrameMath.Decorate(it, FrameFinder.Read(tr, h, it, tl))).Where(v => v.Length > 0).ToList();
                if (parts.Count > 0) return FrameMath.SafeName(string.Join(s.Joiner ?? " ", parts));
            }
            var num = FrameMath.Number(s.Prefix, s.Start, 1, serial, s.Digits);
            return FrameMath.SafeName(s.Name == SplitName.Original ? $"{original}_{num}" : num);
        }

        /// <summary>도곽 하나를 새 도면으로: 영역에 걸친 객체(+ 배치면 뷰포트 안 모형) → 원점 이동 → 축척·LIMITS</summary>
        private static void SaveFrame(Database db, Transaction tr, FrameHit h, FrameSplitSettings s, string path)
        {
            var ids = FrameFinder.InFrame(tr, h, false);
            var hidden = s.Hidden ? null : new HashSet<ObjectId>(Layer.LayerAccess.Read(tr, db).Where(l => !l.On || l.Frozen)
                .Select(l => ((LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead))[l.Name]));
            var keep = new ObjectIdCollection();
            var temp = new List<ObjectId>();
            foreach (var id in ids)
            {
                var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                if (hidden != null && hidden.Contains(e.LayerId)) continue;
                if (e is AcViewport vp)
                {
                    if (vp.Number == 1 || !vp.On) continue;
                    foreach (var m in ViewportCopyCommands.CopyModel(tr, db, vp, h.Space, true, true, false)) { keep.Add(m); temp.Add(m); }
                    continue;
                }
                keep.Add(id);
            }
            var origin = s.ToOrigin ? (h.Def.HasOrigin ? h.ToWorld(h.Def.OX, h.Def.OY) : h.Corners[0]) : Point3d.Origin;
            using (var dst = new Database(true, true))
            {
                var map = new IdMapping();
                db.WblockCloneObjects(keep, SymbolUtilityServices.GetBlockModelSpaceId(dst), map, DuplicateRecordCloning.Ignore, false);
                using (var dtr = dst.TransactionManager.StartTransaction())
                {
                    if (s.ToOrigin && origin.DistanceTo(Point3d.Origin) > 0)
                    {
                        var mv = Matrix3d.Displacement(Point3d.Origin - origin);
                        foreach (IdPair p in map)
                            if (p.IsPrimary && p.IsCloned && dtr.GetObject(p.Value, OpenMode.ForWrite) is Entity ce) ce.TransformBy(mv);
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(dtr);
                }
                dst.Insunits = db.Insunits;
                dst.Ltscale = s.Lt == ScaleAdjust.FrameScale ? h.Scale * (s.LtMult == 0 ? 1 : s.LtMult) : db.Ltscale;
                dst.Dimscale = s.Dim == ScaleAdjust.FrameScale ? h.Scale * (s.DimMult == 0 ? 1 : s.DimMult) : db.Dimscale;
                if (s.Limits)
                {
                    var b = h.Box;
                    var shift = s.ToOrigin ? origin - Point3d.Origin : new Vector3d();
                    dst.Limmin = new Point2d(b.MinPoint.X - shift.X, b.MinPoint.Y - shift.Y);
                    dst.Limmax = new Point2d(b.MaxPoint.X - shift.X, b.MaxPoint.Y - shift.Y);
                }
                dst.SaveAs(path, DwgVersion.Current);
            }
            // 배치 분할에서 잠시 만든 블록·참조 지우기
            var defs = new HashSet<ObjectId>();
            foreach (var id in temp)
            {
                var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                if (e is BlockReference br) defs.Add(br.BlockTableRecord);
                e.Erase();
            }
            foreach (var d in defs) tr.GetObject(d, OpenMode.ForWrite).Erase();
        }

        // ── FRMERGE 다중 도면 삽입·외부참조 ─────────────────────────────────

        [CommandMethod("DAONCAD", "FRMERGE", CommandFlags.Modal)]
        public void Merge()
        {
            if (!Acad.IsConsole)
            {
                if (SettingsDialog.Show("FRMERGE", "다중 도면 삽입, Xref", "여러 도면을 현재 도면에 블록(폭파 가능) 또는 외부참조로 원래 좌표·격자·이어서 놓습니다.",
                    SettingsStore.Load<FrameMergeSettings>("FRMERGE"), new[] { new DialogAction("F", "도면 고르기") }) == null) return;
            }
            var k = !Acad.IsConsole ? "F" : Acad.AskKeyword("다중 도면 삽입 [도면 고르기(F)/설정(S)] <도면 고르기>: ", new[] { "F", "S" }, "F");
            while (k == "S")
            {
                SettingsDialog.Show("FRMERGE", "다중 도면 삽입, Xref", "여러 도면을 현재 도면에 블록(폭파 가능) 또는 외부참조로 원래 좌표·격자·이어서 놓습니다.",
                    SettingsStore.Load<FrameMergeSettings>("FRMERGE"), new[] { new DialogAction("ok", "확인") });
                k = Acad.AskKeyword("다중 도면 삽입 [도면 고르기(F)/설정(S)] <도면 고르기>: ", new[] { "F", "S" }, "F");
            }
            if (k == null) return;
            var files = DrawingBatch.PickDrawings();
            if (files == null || files.Count == 0) return;
            var s = SettingsStore.Load<FrameMergeSettings>("FRMERGE");
            Point3d basePt = Point3d.Origin;
            if (s.Place != MergePlace.Original)
            {
                var p = Acad.GetPoint("첫 도면을 놓을 점");
                if (p == null) return;
                basePt = p.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
            }
            double sc = s.Scale > 0 ? s.Scale : 1, curX = basePt.X, curY = basePt.Y, rowH = 0;
            int n = 0, col = 0;
            var host = Acad.Db.Filename;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                foreach (var f in files)
                {
                    try
                    {
                        Point3d min, max;
                        ObjectId btrId;
                        var name = VpMath.Unique(FrameMath.SafeName(Path.GetFileNameWithoutExtension(f)), x => ((BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead)).Has(x));
                        using (var src = new Database(false, true))
                        {
                            src.ReadDwgFile(f, FileShare.Read, true, "");
                            src.CloseInput(true);
                            min = src.Extmin; max = src.Extmax;
                            if (min.X > max.X) { min = Point3d.Origin; max = Point3d.Origin; }
                            if (s.Mode == MergeMode.Insert || s.Mode == MergeMode.Explode) btrId = Acad.Db.Insert(name, src, true);
                            else btrId = ObjectId.Null;
                        }
                        if (btrId.IsNull)
                        {
                            var p = s.Relative && !string.IsNullOrEmpty(host) && File.Exists(host) ? Relative(host, f) : f;
                            btrId = s.Mode == MergeMode.Overlay ? Acad.Db.OverlayXref(p, name) : Acad.Db.AttachXref(p, name);
                        }
                        double w = (max.X - min.X) * sc, hgt = (max.Y - min.Y) * sc;
                        Point3d at;
                        if (s.Place == MergePlace.Original) at = Point3d.Origin;
                        else if (s.Place == MergePlace.Grid)
                            at = new Point3d(basePt.X + (n % Math.Max(1, s.Columns)) * s.Dx, basePt.Y - (n / Math.Max(1, s.Columns)) * s.Dy, 0);
                        else
                        {
                            if (col >= Math.Max(1, s.Columns)) { col = 0; curX = basePt.X; curY -= rowH + s.Dy; rowH = 0; }
                            at = new Point3d(curX - min.X * sc, curY - max.Y * sc, 0);
                            curX += w + s.Dx; rowH = Math.Max(rowH, hgt); col++;
                        }
                        var br = new BlockReference(at, btrId) { ScaleFactors = new Scale3d(sc) };
                        br.SetDatabaseDefaults(Acad.Db);
                        space.AppendEntity(br);
                        global::DaonCad.Core.AnnotationFont.Register(tr, br, true);
                        if (s.Mode == MergeMode.Explode)
                        {
                            br.ExplodeToOwnerSpace();
                            br.Erase();
                        }
                        n++;
                    }
                    catch (System.Exception ex) { Acad.Write($"\n  {Path.GetFileName(f)}: 실패 — {ex.Message}"); }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n도면 {n}개를 {LabelAttribute.Of(s.Mode)}했습니다.");
        }

        private static string Relative(string from, string to)
        {
            try
            {
                var a = new Uri(Path.GetFullPath(from)); var b = new Uri(Path.GetFullPath(to));
                if (!string.Equals(Path.GetPathRoot(from), Path.GetPathRoot(to), StringComparison.OrdinalIgnoreCase)) return to;
                return Uri.UnescapeDataString(a.MakeRelativeUri(b).ToString()).Replace('/', '\\');
            }
            catch (System.Exception) { return to; }
        }

        // ── FRARR 도곽 정렬 재배치 ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "FRARR", CommandFlags.Modal)]
        public void Arrange()
        {
            var k = FrameCommands.Menu<FrameArrangeSettings>("FRARR", "도곽 정렬 재배치",
                "현재 공간의 등록 도곽을 순서대로 지정 개수·간격의 격자로 다시 놓습니다. 도곽 영역에 걸친 객체가 함께 움직입니다.",
                "도곽 재배치 [실행(A)/등록(R)/설정(S)] <실행>: ", new[] { "A" }, "A");
            if (k == null) return;
            var defs = FrameRegistry.LoadOrRegister();
            if (defs.Count == 0) return;
            var s = SettingsStore.Load<FrameArrangeSettings>("FRARR");
            List<FrameHit> hits;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                hits = FrameFinder.Sort(FrameFinder.Find(tr, Acad.Db, defs, XlSpace.Current, ""), s.Order, s.Basis, s.Tol);
            }
            if (hits.Count == 0) { Acad.Write("\n현재 공간에 등록 도곽이 없습니다."); return; }
            if (s.OneByOne)
            {
                var order = new List<FrameHit>();
                while (true)
                {
                    var r = Acad.Ed.GetEntity(new PromptEntityOptions($"\n{order.Count + 1}번째 도곽 선택 (엔터: 끝): ") { AllowNone = true });
                    if (r.Status != PromptStatus.OK) break;
                    var h = hits.FirstOrDefault(x => x.Id == r.ObjectId);
                    if (h == null || order.Contains(h)) { Acad.Write("\n등록 도곽이 아니거나 이미 골랐습니다."); continue; }
                    order.Add(h);
                }
                if (order.Count == 0) return;
                hits = order;
            }
            var p = Acad.GetPoint("재배치 시작점 (첫 도곽 왼쪽 위)");
            if (p == null) return;
            var sp = p.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
            double cw = hits.Max(h => h.Box.MaxPoint.X - h.Box.MinPoint.X), ch = hits.Max(h => h.Box.MaxPoint.Y - h.Box.MinPoint.Y);
            int moved = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var plans = new List<(List<ObjectId> ids, Vector3d d)>();
                for (int i = 0; i < hits.Count; i++)
                {
                    var h = hits[i];
                    double hh = h.Box.MaxPoint.Y - h.Box.MinPoint.Y;
                    var (x, y) = FrameMath.Grid(i, s.Count, s.Horizontal, cw, ch, s.GapX, s.GapY, sp.X, sp.Y, hh);
                    var ids = FrameFinder.InFrame(tr, h, false);
                    if (!ids.Contains(h.Id)) ids.Add(h.Id);
                    plans.Add((ids, new Vector3d(x - h.Box.MinPoint.X, y - h.Box.MinPoint.Y, 0)));
                }
                // 한 객체가 두 도곽에 걸쳐 있으면 처음 도곽만 따른다 (모두 계산한 뒤 옮김)
                var done = new HashSet<ObjectId>();
                foreach (var (ids, d) in plans)
                    foreach (var id in ids)
                    {
                        if (!done.Add(id)) continue;
                        ((Entity)tr.GetObject(id, OpenMode.ForWrite, false, true)).TransformBy(Matrix3d.Displacement(d));
                        moved++;
                    }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n도곽 {hits.Count}개(객체 {moved}개)를 다시 배치했습니다.");
        }

        // ── FRORG 도곽 원점 이동 ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "FRORG", CommandFlags.Session)]
        public void ToOrigin()
        {
            var k = !Acad.IsConsole
                ? FrameCommands.Menu<FrameOriginSettings>("FRORG", "도곽 원점 이동", "도면마다 모형 전체를 옮겨 도곽(또는 기준 사각형·도면 전체)의 왼쪽 아래가 원점(0,0)이 되게 합니다.", "", new[] { "A" }, "A")
                : Acad.AskKeyword("도곽 원점 이동 [실행(A)/등록(R)/설정(S)] <실행>: ", new[] { "A", "R", "S" }, "A");
            while (k == "R" || k == "S")
            {
                if (k == "R") FrameRegistry.Manage();
                else SettingsDialog.Show("FRORG", "도곽 원점 이동", "도면마다 모형 전체를 옮겨 도곽(또는 기준 사각형·도면 전체)의 왼쪽 아래가 원점(0,0)이 되게 합니다.",
                    SettingsStore.Load<FrameOriginSettings>("FRORG"), new[] { new DialogAction("ok", "확인") });
                k = Acad.AskKeyword("도곽 원점 이동 [실행(A)/등록(R)/설정(S)] <실행>: ", new[] { "A", "R", "S" }, "A");
            }
            if (k == null) return;
            var s = SettingsStore.Load<FrameOriginSettings>("FRORG");
            var defs = s.Basis == OriginBasis.Frame ? FrameRegistry.LoadOrRegister() : new List<FrameDef>();
            if (s.Basis == OriginBasis.Frame && defs.Count == 0) return;
            var files = DrawingBatch.AskTargets("원점으로 옮길");
            if (files == null) return;
            if (files.Count == 0) files.Add(Acad.Doc.Name);
            DrawingBatch.Run(files, (db, tr) =>
            {
                Point3d? o = null;
                var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
                if (s.Basis == OriginBasis.Frame)
                {
                    var hits = FrameFinder.Find(tr, db, defs, XlSpace.Model, "");
                    if (hits.Count > 1) return $"도곽이 {hits.Count}개라 건너뜀 (모형에 하나만 있어야 함)";
                    if (hits.Count == 1) o = hits[0].Def.HasOrigin ? hits[0].ToWorld(hits[0].Def.OX, hits[0].Def.OY) : hits[0].Corners[0];
                }
                else if (s.Basis == OriginBasis.LayerRect)
                {
                    foreach (ObjectId id in ms)
                        if (tr.GetObject(id, OpenMode.ForRead) is Polyline pl && pl.Closed && string.Equals(pl.Layer, s.Layer?.Trim(), StringComparison.OrdinalIgnoreCase))
                        { o = pl.GeometricExtents.MinPoint; break; }
                }
                else
                {
                    var ext = new Extents3d();
                    bool any = false;
                    foreach (ObjectId id in ms)
                        if (VpCore.Extents((Entity)tr.GetObject(id, OpenMode.ForRead)) is Extents3d x) { ext.AddExtents(x); any = true; }
                    if (any) o = ext.MinPoint;
                }
                if (o == null) return "기준을 찾지 못함";
                var mv = Matrix3d.Displacement(Point3d.Origin - new Point3d(o.Value.X, o.Value.Y, 0));
                int n = 0;
                foreach (ObjectId id in ms) { ((Entity)tr.GetObject(id, OpenMode.ForWrite, false, true)).TransformBy(mv); n++; }
                return $"객체 {n}개를 ({Acad.Fmt(-o.Value.X, 3)}, {Acad.Fmt(-o.Value.Y, 3)})만큼 옮김";
            }, true);
        }

        // ── FRNAV 도곽 탐색 ────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "FRNAV", CommandFlags.Modal)]
        public void Navigate()
        {
            var k = FrameCommands.Menu<FrameNavSettings>("FRNAV", "도곽 탐색",
                "현재 공간의 등록 도곽(또는 도곽 안 일부 영역)을 다음·이전·상하좌우로 옮겨 가며 확대해 봅니다.",
                "도곽 탐색 [도곽 전체(A)/도곽 안 일부 영역(P)/등록(R)/설정(S)] <도곽 전체>: ", new[] { "A", "P" }, "A");
            if (k == null) return;
            var defs = FrameRegistry.LoadOrRegister();
            if (defs.Count == 0) return;
            var s = SettingsStore.Load<FrameNavSettings>("FRNAV");
            List<FrameHit> hits;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                hits = FrameFinder.Sort(FrameFinder.Find(tr, Acad.Db, defs, XlSpace.Current, ""), s.Order, s.Basis, s.Tol);
            if (hits.Count == 0) { Acad.Write("\n현재 공간에 등록 도곽이 없습니다."); return; }
            // 일부 영역: 첫 도곽 기준 좌표로 기억해 두고 도곽마다 같은 자리
            (double x1, double y1, double x2, double y2)? part = null;
            int cur = 0;
            if (k == "P")
            {
                var r = Acad.Ed.GetEntity("\n탐색을 시작할 도곽 선택: ");
                if (r.Status != PromptStatus.OK) return;
                cur = Math.Max(0, hits.FindIndex(h => h.Id == r.ObjectId));
                var a = Acad.GetPoint("볼 영역 한쪽 모서리");
                if (a == null) return;
                var b = Acad.Ed.GetCorner("\n반대쪽 모서리: ", a.Value);
                if (b.Status != PromptStatus.OK) return;
                var u = Acad.Ed.CurrentUserCoordinateSystem;
                var pa = hits[cur].ToLocal(a.Value.TransformBy(u)); var pb = hits[cur].ToLocal(b.Value.TransformBy(u));
                part = (Math.Min(pa.X, pb.X), Math.Min(pa.Y, pb.Y), Math.Max(pa.X, pb.X), Math.Max(pa.Y, pb.Y));
            }
            var centers = hits.Select(h => ((h.Box.MinPoint.X + h.Box.MaxPoint.X) / 2, (h.Box.MinPoint.Y + h.Box.MaxPoint.Y) / 2)).ToList();
            while (true)
            {
                Show(hits[cur], part, s.Zoom);
                var kw = Acad.AskKeyword($"도곽 {cur + 1}/{hits.Count} [다음(N)/이전(P)/위(W)/아래(S)/왼쪽(A)/오른쪽(D)/끝(X)] <다음>: ",
                    new[] { "N", "P", "W", "S", "A", "D", "X" }, "N");
                if (kw == null || kw == "X") return;
                int next = kw == "N" ? (cur + 1) % hits.Count : kw == "P" ? (cur - 1 + hits.Count) % hits.Count
                    : FrameMath.Neighbor(centers, cur, kw == "D" ? 1 : kw == "W" ? 2 : kw == "A" ? 3 : 4);
                if (next < 0) { Acad.Write("\n그쪽에는 도곽이 없습니다."); continue; }
                cur = next;
            }
        }

        private static void Show(FrameHit h, (double x1, double y1, double x2, double y2)? part, double zoom)
        {
            Extents3d ext;
            if (part is var p && p.HasValue)
                ext = VpCore.ExtentsOf(new[] { h.ToWorld(p.Value.x1, p.Value.y1), h.ToWorld(p.Value.x2, p.Value.y1), h.ToWorld(p.Value.x2, p.Value.y2), h.ToWorld(p.Value.x1, p.Value.y2) });
            else ext = h.Box;
            double z = Math.Max(1, Math.Min(5, zoom));
            var c = new Point3d((ext.MinPoint.X + ext.MaxPoint.X) / 2, (ext.MinPoint.Y + ext.MaxPoint.Y) / 2, 0);
            var half = (ext.MaxPoint - ext.MinPoint) * (z / 2);
            Acad.ZoomTo(new Extents3d(c - half, c + half));
        }


        [CommandMethod("DAONCAD", "FRLAYOUT", CommandFlags.Modal)]
        public void Layouts()
        {
            var k = FrameCommands.Menu<FrameLayoutSettings>("FRLAYOUT", "도곽마다 배치 만들기",
                "모형의 등록 도곽마다 배치를 하나씩 만들고, 도곽 영역을 1:1 종이 크기(도곽 축척으로 나눔)로 보여 주는 뷰포트를 넣습니다.",
                "도곽마다 배치 [실행(A)/등록(R)/설정(S)] <실행>: ", new[] { "A" }, "A");
            if (k == null) return;
            var defs = FrameRegistry.LoadOrRegister();
            if (defs.Count == 0) return;
            var s = SettingsStore.Load<FrameLayoutSettings>("FRLAYOUT");
            if (!Acad.Db.TileMode) AcApp.SetSystemVariable("TILEMODE", 1);
            List<(FrameHit h, string name)> plan;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var hits = FrameFinder.Sort(FrameFinder.Find(tr, Acad.Db, defs, XlSpace.Model, ""), s.Order, s.Basis, s.Tol);
                var tl = FrameFinder.Texts(tr, SymbolUtilityServices.GetBlockModelSpaceId(Acad.Db));
                var existing = new HashSet<string>(VpCore.Layouts(tr, Acad.Db).Select(l => l.name), StringComparer.OrdinalIgnoreCase);
                plan = new List<(FrameHit, string)>();
                int i = 0;
                foreach (var h in hits)
                {
                    var it = string.IsNullOrWhiteSpace(s.NameItem) ? null : h.Def.Item(s.NameItem.Trim());
                    var v = it == null ? "" : FrameMath.Decorate(it, FrameFinder.Read(tr, h, it, tl));
                    var name = v.Length > 0 ? v : $"{s.Prefix}{++i}";
                    name = new string(name.Where(c => "<>/\\\":;?*|,=`".IndexOf(c) < 0).ToArray()).Trim();
                    if (name.Length > 255) name = name.Substring(0, 255);
                    plan.Add((h, FrameMath.Unique(name.Length > 0 ? name : "도면", existing)));
                }
            }
            if (plan.Count == 0) { Acad.Write("\n모형에 등록 도곽이 없습니다."); return; }
            foreach (var (h, name) in plan)
            {
                VpCore.ActivateLayout(name, true);
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var space = (BlockTableRecord)tr.GetObject(VpCore.CurrentLayoutBtr(tr, Acad.Db), OpenMode.ForWrite);
                    double sc = 1 / Math.Max(1e-12, h.Scale);
                    double twist = -Math.Atan2(h.M.CoordinateSystem3d.Xaxis.Y, h.M.CoordinateSystem3d.Xaxis.X);
                    // 도곽 기준 좌표 영역 크기 = 종이 크기
                    var lb = h.ToLocal(h.Corners[0]); var rt = h.ToLocal(h.Corners[2]);
                    double w = Math.Abs(rt.X - lb.X) * h.Scale * sc, hh = Math.Abs(rt.Y - lb.Y) * h.Scale * sc;
                    var rect = VpCore.ToPolyline(new[] { new Point3d(0, 0, 0), new Point3d(w, 0, 0), new Point3d(w, hh, 0), new Point3d(0, hh, 0) });
                    var vp = VpCore.AddViewport(tr, space, rect, true);
                    var mc = new Point3d((h.Corners[0].X + h.Corners[2].X) / 2, (h.Corners[0].Y + h.Corners[2].Y) / 2, 0);
                    VpCore.SetView(vp, mc, sc, twist);
                    if (!string.IsNullOrWhiteSpace(s.VpLayer)) { Layer.LayerDb.Ensure(tr, Acad.Db, s.VpLayer.Trim(), 8); vp.Layer = s.VpLayer.Trim(); }
                    vp.Locked = s.Lock;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            Acad.Ed.Regen();
            Acad.Write($"\n배치 {plan.Count}개를 만들었습니다: {string.Join(", ", plan.Take(8).Select(p => p.name))}{(plan.Count > 8 ? " …" : "")}");
        }
    }
}

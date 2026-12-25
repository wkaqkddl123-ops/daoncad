using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Section;
using DaonCad.Core;
using Exception = System.Exception;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.MapSheetCommands))]

namespace DaonCad.Civil.Survey
{
    public enum SheetPick
    {
        [Label("경계 레이어 모두")] All,
        [Label("사용자 선택")] Pick,
    }

    public enum CrossingKeep
    {
        [Label("경계에 걸친 객체도 넣기")] Crossing,
        [Label("가운데가 안에 있는 객체만")] Center,
    }

    public enum CutFail
    {
        [Label("그대로 넣기")] Keep,
        [Label("지우기")] Delete,
        [Label("블록은 삽입점이 안에 있는 것만")] BlockInside,
    }

    public enum SheetOrder
    {
        [Label("위→아래 우선, 좌→우")] RowsTopDown,
        [Label("좌→우 우선, 위→아래")] ColsTopDown,
        [Label("좌→우 우선, 아래→위")] ColsBottomUp,
        [Label("아래→위 우선, 좌→우")] RowsBottomUp,
    }

    public sealed class MapSplitSettings
    {
        [Setting("도곽 경계 레이어", "경계", Pick = PickKind.Layer, Tip = "수치지형도 도곽 사각형이 있는 레이어")]
        public string SheetLayer { get; set; } = "도곽";

        [Setting("대상", "경계", Radio = true)]
        public SheetPick Pick { get; set; } = SheetPick.All;

        [Setting("경계에 걸친 객체", "경계", Radio = true)]
        public CrossingKeep Keep { get; set; } = CrossingKeep.Crossing;

        [Setting("경계에서 선 자르기", "경계", EnableIf = "Keep=Crossing", Tip = "선·폴리선·호 등은 도곽선에서 잘라 안쪽만 저장")]
        public bool ClipCurves { get; set; } = true;

        [Setting("자를 수 없는 객체 (문자·블록·해치 등)", "경계", Radio = true, EnableIf = "Keep=Crossing")]
        public CutFail NonCurve { get; set; } = CutFail.Keep;

        [Setting("저장 폴더 (비우면 도면 폴더\\도곽분리)", "저장")]
        public string Folder { get; set; } = "";

        [Setting("순서", "저장")]
        public SheetOrder Order { get; set; } = SheetOrder.RowsTopDown;

        [Setting("도면 이름은 도곽 안 도엽 번호 문자", "도면 이름", Column = 1, Tip = "해제하면 머리말 + 번호")]
        public bool NameFromText { get; set; } = true;

        [Setting("도엽 번호 레이어 (비우면 모든 문자)", "도면 이름", Column = 1, EnableIf = "NameFromText", Pick = PickKind.Layer)]
        public string NumberLayer { get; set; } = "";

        [Setting("머리말", "도면 이름", Column = 1)]
        public string Prefix { get; set; } = "도곽";

        [Setting("꼬리말", "도면 이름", Column = 1)]
        public string Suffix { get; set; } = "";

        [Setting("시작 번호", "도면 이름", Column = 1)]
        public int StartNumber { get; set; } = 1;

        [Setting("자리 수", "도면 이름", Column = 1)]
        public int Digits { get; set; } = 3;

        [Setting("도곽 가운데에 도면 이름 쓰기 (이 도면)", "도면 이름", Column = 1)]
        public bool WriteName { get; set; }

        [Setting("이름 문자 높이", "도면 이름", Column = 1, EnableIf = "WriteName")]
        public double NameHeight { get; set; } = 20;

        [Setting("이름 문자 레이어", "도면 이름", Column = 1, EnableIf = "WriteName", Pick = PickKind.Layer)]
        public string NameLayer { get; set; } = "DC-도곽-이름";
    }

    public sealed class MapQuarterSettings
    {
        [Setting("도곽 경계 레이어", "대상", Pick = PickKind.Layer)]
        public string SheetLayer { get; set; } = "도곽";

        [Setting("4등분 도곽 레이어 (비우면 원래 레이어)", "대상", Pick = PickKind.Layer)]
        public string OutLayer { get; set; } = "";

        [Setting("도엽 번호 레이어 (비우면 모든 문자)", "번호", Pick = PickKind.Layer)]
        public string NumberLayer { get; set; } = "";

        [Setting("시작 문자", "번호", Options = "A,1,a")]
        public string Start { get; set; } = "A";

        [Setting("구분 문자", "번호")]
        public string Separator { get; set; } = "-";

        [Setting("새 번호 레이어 (비우면 원래 번호 레이어)", "번호", Pick = PickKind.Layer)]
        public string NewNumberLayer { get; set; } = "";

        [Setting("원래 도곽·번호 지우기", "번호")]
        public bool DeleteOriginal { get; set; } = true;
    }

    /// <summary>
    /// SVMS 수치지형도 도곽별 분리 — 도곽 사각형마다 안의 객체를 도면 파일로 따로 저장.
    /// SVM4 수치지형도 도곽 4등분 — 도곽을 넷으로 나누고 도엽 번호 -A~-D.
    /// </summary>
    public sealed class MapSheetCommands
    {
        private sealed class Sheet
        {
            public ObjectId Id;
            public List<(double x, double y)> Poly;
            public double MinX, MinY, MaxX, MaxY;
            public string Number;
            public ObjectId NumberText;
            public double cx => (MinX + MaxX) / 2;
            public double cy => (MinY + MaxY) / 2;
        }

        private static List<Sheet> Sheets(Transaction tr, string layer, bool pick, string what)
        {
            var tv = new List<TypedValue> { new TypedValue((int)DxfCode.Start, "LWPOLYLINE,POLYLINE") };
            if (!string.IsNullOrWhiteSpace(layer)) tv.Add(new TypedValue((int)DxfCode.LayerName, string.Join(",", Layers(layer))));
            var f = new SelectionFilter(tv.ToArray());
            var r = pick ? Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n" + what }, f) : Acad.Ed.SelectAll(f);
            if (r.Status != PromptStatus.OK) { Acad.Write($"\n'{layer}' 레이어에 도곽 사각형(폴리선)이 없습니다."); return null; }
            var list = new List<Sheet>();
            foreach (var id in r.Value.GetObjectIds())
            {
                var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                if (ent.OwnerId != Acad.Db.CurrentSpaceId) continue;
                var v = Terrain.TerrainSource.Vertices(ent, tr, out _, out _).Select(p => (p.X, p.Y)).ToList();
                if (v.Count > 1 && Math.Abs(v[0].X - v[v.Count - 1].X) + Math.Abs(v[0].Y - v[v.Count - 1].Y) < 1e-9) v.RemoveAt(v.Count - 1);
                if (v.Count < 4) continue;
                list.Add(new Sheet { Id = id, Poly = v, MinX = v.Min(p => p.X), MaxX = v.Max(p => p.X), MinY = v.Min(p => p.Y), MaxY = v.Max(p => p.Y) });
            }
            return list;
        }

        private static string[] Layers(string list) => (list ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();

        /// <summary>도곽 안 문자 중 숫자가 가장 긴 것을 도엽 번호로</summary>
        private static void FindNumbers(Transaction tr, List<Sheet> sheets, string layer)
        {
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
            var lays = new HashSet<string>(Layers(layer), StringComparer.OrdinalIgnoreCase);
            var texts = new List<(ObjectId id, double x, double y, string t)>();
            foreach (ObjectId id in space)
            {
                var o = tr.GetObject(id, OpenMode.ForRead);
                if (!(o is DBText || o is MText)) continue;
                var e = (Entity)o;
                if (lays.Count > 0 && !lays.Contains(e.Layer)) continue;
                SiteCommands.TextInfo(o, out var ins, out _, out var t);
                var b = e.Bounds;
                double x = b.HasValue ? (b.Value.MinPoint.X + b.Value.MaxPoint.X) / 2 : ins.X, y = b.HasValue ? (b.Value.MinPoint.Y + b.Value.MaxPoint.Y) / 2 : ins.Y;
                texts.Add((id, x, y, (t ?? "").Trim()));
            }
            foreach (var s in sheets)
            {
                var hit = texts.Where(t => t.x >= s.MinX && t.x <= s.MaxX && t.y >= s.MinY && t.y <= s.MaxY && SectionMath.InPolygon(s.Poly, t.x, t.y))
                    .OrderByDescending(t => t.t.Count(char.IsDigit)).ThenBy(t => Math.Abs(t.x - s.cx) + Math.Abs(t.y - s.cy)).FirstOrDefault();
                if (hit.t != null && hit.t.Any(char.IsDigit)) { s.Number = hit.t; s.NumberText = hit.id; }
            }
        }

        [CommandMethod("DAONCAD", "SVMS", CommandFlags.Modal)]
        public void Split()
        {
            const string code = "SVMS";
            var s = SettingsStore.Load<MapSplitSettings>(code);
            if (SettingsDialog.Show(code, "수치지형도 도곽별 분리", "수치지형도 도곽 사각형마다 그 안의 객체를 도면 파일 하나씩으로 저장합니다.", s,
                    new[] { new DialogAction("go", "분리") }) == null) return;

            string folder = s.Folder.Trim();
            if (folder.Length == 0)
            {
                var dwg = Acad.Doc.Name;
                folder = Path.Combine(Path.IsPathRooted(dwg) && File.Exists(dwg) ? Path.GetDirectoryName(dwg) : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "도곽분리");
            }
            Directory.CreateDirectory(folder);

            int saved = 0, clipped = 0;
            var names = new List<string>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var sheets = Sheets(tr, s.SheetLayer, s.Pick == SheetPick.Pick, "분리할 도곽 사각형 선택: ");
                if (sheets == null || sheets.Count == 0) return;
                if (s.NameFromText) FindNumbers(tr, sheets, s.NumberLayer);
                var order = SheetMath.Order(sheets.Select(x => (x.cx, x.cy, x.MaxY - x.MinY)).ToList(), (int)s.Order);

                // 모든 객체 범위 한 번만
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                var ents = new List<(ObjectId id, Extents3d e)>();
                foreach (ObjectId id in space)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is Entity e)) continue;
                    try { ents.Add((id, e.GeometricExtents)); } catch (Exception) { }
                }
                int seq = s.StartNumber;
                var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var i in order)
                {
                    var sh = sheets[i];
                    var ids = new ObjectIdCollection();
                    foreach (var (id, e) in ents)
                    {
                        if (e.MaxPoint.X < sh.MinX || e.MinPoint.X > sh.MaxX || e.MaxPoint.Y < sh.MinY || e.MinPoint.Y > sh.MaxY) continue;
                        double cx = (e.MinPoint.X + e.MaxPoint.X) / 2, cy = (e.MinPoint.Y + e.MaxPoint.Y) / 2;
                        if (s.Keep == CrossingKeep.Center && !SectionMath.InPolygon(sh.Poly, cx, cy)) continue;
                        ids.Add(id);
                    }
                    string name = s.NameFromText && !string.IsNullOrEmpty(sh.Number) ? sh.Number
                        : s.Prefix + seq.ToString().PadLeft(Math.Max(1, s.Digits), '0') + s.Suffix;
                    seq++;
                    name = string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
                    var baseName = name;
                    for (int k = 2; !used.Add(name); k++) name = baseName + "_" + k;
                    if (ids.Count == 0) continue;
                    using (var db = Acad.Db.Wblock(ids, Point3d.Origin))
                    {
                        if (s.Keep == CrossingKeep.Crossing) clipped += Clip(db, sh.Poly, s);
                        db.SaveAs(Path.Combine(folder, name + ".dwg"), DwgVersion.Current);
                    }
                    names.Add(name);
                    saved++;
                    if (s.WriteName)
                    {
                        string nl = string.IsNullOrWhiteSpace(s.NameLayer) ? "DC-도곽-이름" : s.NameLayer.Trim();
                        Acad.EnsureLayer(tr, nl, 2);
                        Acad.AddText(tr, new Point3d(sh.cx, sh.cy, 0), s.NameHeight, name, nl, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            if (clipped > 0) Acad.Write($"\n경계에서 자르거나 정리한 객체 {clipped}개.");
            Acad.Write($"\n도곽 {saved}개 저장: {folder}" + (names.Count > 0 ? $" ({string.Join(", ", names.Take(6))}{(names.Count > 6 ? " …" : "")})" : ""));
        }

        /// <summary>
        /// 분리 도면(db)에서 도곽에 걸친 객체 정리: 선은 도곽선에서 잘라 안쪽 조각만, 자를 수 없는 객체는 설정대로.
        /// 반환 = 바꾼(자르거나 지운) 객체 수.
        /// </summary>
        private static int Clip(Database db, List<(double x, double y)> poly, MapSplitSettings s)
        {
            int changed = 0;
            bool In(Point3d p) => SectionMath.InPolygon(poly, p.X, p.Y);
            using (var border = new Polyline())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                for (int i = 0; i < poly.Count; i++) border.AddVertexAt(i, new Point2d(poly[i].x, poly[i].y), 0, 0, 0);
                border.Closed = true;
                var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForWrite);
                var ids = new List<ObjectId>();
                foreach (ObjectId id in ms) ids.Add(id);
                foreach (var id in ids)
                {
                    var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (e == null) continue;
                    Extents3d ex;
                    try { ex = e.GeometricExtents; } catch (Exception) { continue; }
                    if (In(ex.MinPoint) && In(ex.MaxPoint) && In(new Point3d(ex.MinPoint.X, ex.MaxPoint.Y, 0)) && In(new Point3d(ex.MaxPoint.X, ex.MinPoint.Y, 0))) continue;
                    try
                    {
                        if (e is Curve c && s.ClipCurves)
                        {
                            var hits = new Point3dCollection();
                            c.IntersectWith(border, Intersect.OnBothOperands, new Plane(Point3d.Origin, Vector3d.ZAxis), hits, IntPtr.Zero, IntPtr.Zero);
                            if (hits.Count == 0)
                            {
                                if (!In(c.GetPointAtDist(c.GetDistanceAtParameter(c.EndParam) / 2))) { e.UpgradeOpen(); e.Erase(); changed++; }
                                continue;
                            }
                            var pars = new List<double>();
                            foreach (Point3d h in hits)
                            {
                                var q = c.GetClosestPointTo(h, Vector3d.ZAxis, false);
                                pars.Add(c.GetParameterAtPoint(q));
                            }
                            pars = pars.Distinct().OrderBy(x => x).ToList();
                            var dc = new DoubleCollection(pars.ToArray());
                            var pieces = c.GetSplitCurves(dc);
                            foreach (DBObject o in pieces)
                            {
                                var pc = (Curve)o;
                                double len = 0;
                                try { len = pc.GetDistanceAtParameter(pc.EndParam) - pc.GetDistanceAtParameter(pc.StartParam); } catch (Exception) { }
                                if (len > 1e-9 && In(pc.GetPointAtDist(len / 2))) { ms.AppendEntity(pc); tr.AddNewlyCreatedDBObject(pc, true); }
                                else pc.Dispose();
                            }
                            e.UpgradeOpen(); e.Erase(); changed++;
                        }
                        else if (!(e is Curve))
                        {
                            if (s.NonCurve == CutFail.Delete) { e.UpgradeOpen(); e.Erase(); changed++; }
                            else if (s.NonCurve == CutFail.BlockInside && e is BlockReference br && !In(br.Position)) { e.UpgradeOpen(); e.Erase(); changed++; }
                        }
                    }
                    catch (Exception) { }
                }
                tr.Commit();
            }
            return changed;
        }

        [CommandMethod("DAONCAD", "SVM4", CommandFlags.Modal)]
        public void Quarter()
        {
            const string code = "SVM4";
            var s = SettingsStore.Load<MapQuarterSettings>(code);
            if (SettingsDialog.Show(code, "수치지형도 도곽 4등분", "도곽 사각형을 넷으로 나누고 도엽 번호를 1234-A ~ 1234-D로 씁니다 (왼쪽 위부터 Z 순서).", s,
                    new[] { new DialogAction("go", "선택해 4등분") }) == null) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var sheets = Sheets(tr, s.SheetLayer, true, "4등분할 도곽 사각형 선택: ");
                if (sheets == null || sheets.Count == 0) return;
                FindNumbers(tr, sheets, s.NumberLayer);
                foreach (var sh in sheets)
                {
                    var src = (Entity)tr.GetObject(sh.Id, OpenMode.ForRead);
                    string layer = string.IsNullOrWhiteSpace(s.OutLayer) ? src.Layer : s.OutLayer.Trim();
                    Acad.EnsureLayer(tr, layer, 7);
                    var quads = SheetMath.Quarters(sh.Poly);
                    foreach (var q in quads)
                    {
                        var id = Acad.AddPolyline(tr, q.Select(p => new Point2d(p.x, p.y)).ToList(), layer);
                        var pl = (Polyline)tr.GetObject(id, OpenMode.ForWrite);
                        pl.Closed = true;
                        pl.Color = src.Color;
                    }
                    if (!string.IsNullOrEmpty(sh.Number))
                    {
                        var old = (Entity)tr.GetObject(sh.NumberText, OpenMode.ForRead);
                        double h = old is DBText t ? t.Height : old is MText m ? m.TextHeight : 10;
                        string nl = string.IsNullOrWhiteSpace(s.NewNumberLayer) ? old.Layer : s.NewNumberLayer.Trim();
                        Acad.EnsureLayer(tr, nl, 2);
                        var names = SheetMath.QuarterNames(sh.Number, s.Start, s.Separator);
                        for (int k = 0; k < 4; k++)
                        {
                            double cx = quads[k].Average(p => p.x), cy = quads[k].Average(p => p.y);
                            var tid = Acad.AddText(tr, new Point3d(cx, cy, 0), h, names[k], nl, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                            if (old is DBText ot) ((DBText)tr.GetObject(tid, OpenMode.ForWrite)).TextStyleId = ot.TextStyleId;
                        }
                        if (s.DeleteOriginal) { old.UpgradeOpen(); old.Erase(); }
                    }
                    if (s.DeleteOriginal) { src.UpgradeOpen(); src.Erase(); }
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n도곽 {n}개 4등분");
        }
    }
}

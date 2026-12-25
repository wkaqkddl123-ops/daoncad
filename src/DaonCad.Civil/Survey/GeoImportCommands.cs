using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Terrain;
using DaonCad.Core;
using Exception = System.Exception;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.GeoImportCommands))]

namespace DaonCad.Civil.Survey
{
    public sealed class OrthoSettings
    {
        [Setting("좌표 배율", "좌표", Options = "1,1000", Tip = "월드 파일 좌표(m)에 곱한다. mm 도면이면 1000")]
        public double Factor { get; set; } = 1;

        [Setting("좌표 정보가 없으면 삽입점·픽셀 크기 묻기", "좌표")]
        public bool AskIfNoGeo { get; set; } = true;

        [Setting("레이어", "도면", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-정사영상";

        [Setting("맨 뒤로 보내기", "도면")]
        public bool SendToBack { get; set; } = true;

        [Setting("넣은 뒤 그 범위로 화면 맞추기", "도면")]
        public bool ZoomAfter { get; set; } = true;
    }

    public enum DemOutput
    {
        [Label("삼각망 (3D면) — SVC·SVV·PFT·XST가 바로 씀")] Tin,
        [Label("점 (Z 값)")] Points,
    }

    public sealed class DemSettings
    {
        [Setting("표본 간격 (픽셀)", "읽기", Tip = "2면 2픽셀마다 하나. 큰 DEM은 크게")]
        public int Step { get; set; } = 1;

        [Setting("일부 범위만 (창 지정)", "읽기")]
        public bool ClipWindow { get; set; }

        [Setting("좌표 배율", "읽기", Options = "1,1000")]
        public double Factor { get; set; } = 1;

        [Setting("높이 배율", "읽기", Tip = "cm 단위 DEM이면 0.01")]
        public double ZFactor { get; set; } = 1;

        [Setting("최대 점 수", "읽기", Tip = "넘으면 표본 간격을 늘리라고 알린다")]
        public int MaxPoints { get; set; } = 2000000;

        [Setting("만들 것", "도면", Radio = true)]
        public DemOutput Output { get; set; } = DemOutput.Tin;

        [Setting("삼각망 레이어", "도면", EnableIf = "Output=Tin", Pick = PickKind.Layer)]
        public string TinLayer { get; set; } = "DC-삼각망";

        [Setting("점 레이어", "도면", EnableIf = "Output=Points", Pick = PickKind.Layer)]
        public string PointLayer { get; set; } = "DC-DEM-점";
    }

    public sealed class DwgTerrainSettings
    {
        [Setting("선", "가져올 객체")]
        public bool Lines { get; set; } = true;

        [Setting("폴리선 (등고선)", "가져올 객체")]
        public bool Polylines { get; set; } = true;

        [Setting("3D 폴리선", "가져올 객체")]
        public bool Poly3d { get; set; } = true;

        [Setting("점", "가져올 객체")]
        public bool Points { get; set; } = true;

        [Setting("3D면 (삼각망)", "가져올 객체")]
        public bool Faces { get; set; } = true;

        [Setting("블록 (표고점)", "가져올 객체")]
        public bool Blocks { get; set; }

        [Setting("문자 (EL 문자)", "가져올 객체")]
        public bool Texts { get; set; }

        [Setting("Z 값이 있는 것만", "조건", Tip = "문자는 숫자가 있는 것만")]
        public bool OnlyZ { get; set; } = true;

        [Setting("레이어 이름 조건 (*, ? 쉼표로, 비우면 모두)", "조건", Tip = "예: *등고*,*표고*,F001*")]
        public string LayerPattern { get; set; } = "";
    }

    public enum LxOutput
    {
        [Label("삼각망 (3D면)")] Faces,
        [Label("점")] Points,
        [Label("삼각망과 점")] Both,
    }

    public sealed class LandXmlSettings
    {
        [Setting("만들 것", "도면", Radio = true)]
        public LxOutput Output { get; set; } = LxOutput.Faces;

        [Setting("지표면이 여럿이면 모두", "도면", Tip = "해제하면 목록에서 하나 고르기")]
        public bool AllSurfaces { get; set; } = true;

        [Setting("지표면 이름을 레이어 뒤에 붙이기", "도면")]
        public bool LayerPerSurface { get; set; } = true;

        [Setting("레이어", "도면", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-삼각망";

        [Setting("좌표 배율", "도면", Options = "1,1000")]
        public double Factor { get; set; } = 1;
    }

    public enum ShpLayerMode
    {
        [Label("파일 이름 레이어 하나")] File,
        [Label("속성 값마다 레이어")] Field,
    }

    public sealed class ShpSettings
    {
        [Setting("레이어", "레이어", Radio = true)]
        public ShpLayerMode LayerMode { get; set; } = ShpLayerMode.File;

        [Setting("레이어 머리말", "레이어")]
        public string LayerPrefix { get; set; } = "SHP-";

        [Setting("레이어 나눌 속성 이름", "레이어", EnableIf = "LayerMode=Field", Tip = "예: 지목, LAYER")]
        public string LayerField { get; set; } = "";

        [Setting("문자로 쓸 속성 이름 (비우면 안 씀)", "문자", Tip = "예: 지번, JIBUN, PNU")]
        public string LabelField { get; set; } = "";

        [Setting("문자 높이", "문자", Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1;

        [Setting("Z가 있는 도형은 3D 폴리선", "도형")]
        public bool Use3d { get; set; } = true;

        [Setting("좌표 배율", "도형", Options = "1,1000")]
        public double Factor { get; set; } = 1;

        [Setting("넣은 뒤 그 범위로 화면 맞추기", "도형")]
        public bool ZoomAfter { get; set; } = true;
    }

    /// <summary>
    /// 자료 가져오기: SVO 정사영상(GeoTIFF·월드 파일), DS001 DEM(GeoTIFF → 삼각망·점), SVDWG 다른 DXF·DWG의 지형 객체,
    /// SVLX LandXML 지표면, DS002 SHP(지적·수치지도).
    /// </summary>
    public sealed class GeoImportCommands
    {
        // ── SVO ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "SVO", CommandFlags.Modal)]
        public void Ortho()
        {
            const string code = "SVO";
            var s = SettingsStore.Load<OrthoSettings>(code);
            if (SettingsDialog.Show(code, "정사영상 불러오기", "드론 정사영상(GeoTIFF 또는 JPG·PNG·TIF + 월드 파일 tfw·jgw·pgw)을 좌표에 맞춰 넣습니다.", s,
                    new[] { new DialogAction("go", "불러오기") }) == null) return;
            var path = Acad.PickFile("정사영상 선택", "영상 (*.tif;*.tiff;*.jpg;*.jpeg;*.png;*.bmp)|*.tif;*.tiff;*.jpg;*.jpeg;*.png;*.bmp|모든 파일 (*.*)|*.*");
            if (string.IsNullOrEmpty(path)) return;
            if (!File.Exists(path)) { Acad.Write("\n파일이 없습니다: " + path); return; }

            var size = ImageHeader.Size(path);
            GeoAffine? g = null;
            string how = null;
            var wf = GeoAffine.FindWorldFile(path);
            if (wf != null) { g = GeoAffine.FromWorldFile(File.ReadAllText(wf)); how = "월드 파일 " + Path.GetFileName(wf); }
            if (g == null && Regex.IsMatch(path, @"\.tiff?$", RegexOptions.IgnoreCase))
                try { var t = GeoTiff.Open(path); g = t.Affine(); size = (t.Width, t.Height); how = "GeoTIFF 좌표"; } catch (Exception) { }
            if (size == null) { Acad.Write("\n영상 크기를 읽지 못했습니다."); return; }
            if (g == null)
            {
                if (!s.AskIfNoGeo) { Acad.Write("\n좌표 정보(월드 파일·GeoTIFF)가 없습니다."); return; }
                var p = Acad.GetPoint("좌표 정보가 없습니다. 영상 왼쪽 아래 삽입점 지정: ");
                if (p == null) return;
                var px = Acad.GetDouble("픽셀 하나의 크기 (m) <0.05>: ", 0.05, false);
                if (px == null) return;
                g = new GeoAffine { A = px.Value, E = -px.Value, C = p.Value.X, F = p.Value.Y + px.Value * size.Value.h };
                how = "직접 지정";
            }
            var aff = g.Value;
            int w = size.Value.w, h = size.Value.h;
            (double x, double y) M(double c, double r) { var q = aff.Map(c, r); return (q.x * s.Factor, q.y * s.Factor); }
            var ll = M(0, h); var lr = M(w, h); var ul = M(0, 0);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var dictId = RasterImageDef.GetImageDictionary(Acad.Db);
                if (dictId.IsNull) dictId = RasterImageDef.CreateImageDictionary(Acad.Db);
                var dict = (DBDictionary)tr.GetObject(dictId, OpenMode.ForWrite);
                string name = Path.GetFileNameWithoutExtension(path);
                for (int k = 2; dict.Contains(name); k++) name = Path.GetFileNameWithoutExtension(path) + "_" + k;
                var def = new RasterImageDef { SourceFileName = path };
                try { def.Load(); } catch (Exception ex) { Acad.Write("\n영상을 미리 읽지 못했습니다 (도면에는 넣습니다): " + ex.Message); }
                var defId = dict.SetAt(name, def);
                global::DaonCad.Core.AnnotationFont.Register(tr, def, true);

                Acad.EnsureLayer(tr, s.Layer, 7);
                var img = new RasterImage { ImageDefId = defId, ShowImage = true };
                img.Orientation = new CoordinateSystem3d(new Point3d(ll.x, ll.y, 0), new Vector3d(lr.x - ll.x, lr.y - ll.y, 0), new Vector3d(ul.x - ll.x, ul.y - ll.y, 0));
                var id = Acad.Add(tr, img, s.Layer);
                img.AssociateRasterDef(def);
                if (s.SendToBack) TinCommands.SendToBack(tr, new List<ObjectId> { id });
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n정사영상 {Path.GetFileName(path)} {w}×{h}픽셀, 픽셀 {Math.Abs(aff.A * s.Factor):0.####} ({how})");
            if (s.ZoomAfter) Acad.ZoomTo(new Extents3d(new Point3d(Math.Min(ll.x, ul.x), Math.Min(ll.y, ul.y), 0), new Point3d(Math.Max(lr.x, ul.x), Math.Max(ul.y, lr.y), 0)));
        }

        // ── DS001 ───────────────────────────────────────

        [CommandMethod("DAONCAD", "DS001", CommandFlags.Modal)]
        public void Dem()
        {
            const string code = "DS001";
            var s = SettingsStore.Load<DemSettings>(code);
            if (SettingsDialog.Show(code, "DEM 불러오기", "DEM(GeoTIFF 높이 영상)을 읽어 삼각망(3D면)이나 Z 값 점으로 만듭니다. 압축 없음·LZW·Deflate를 읽습니다.", s,
                    new[] { new DialogAction("go", "불러오기") }) == null) return;
            var path = Acad.PickFile("DEM 선택", "GeoTIFF (*.tif;*.tiff)|*.tif;*.tiff|모든 파일 (*.*)|*.*");
            if (string.IsNullOrEmpty(path)) return;
            if (!File.Exists(path)) { Acad.Write("\n파일이 없습니다: " + path); return; }
            GeoTiff t;
            try { t = GeoTiff.Open(path); }
            catch (Exception ex) { Acad.Write("\nDEM을 읽지 못했습니다: " + ex.Message); return; }
            var g = t.Affine();
            var wf = GeoAffine.FindWorldFile(path);
            if (g == null && wf != null) g = GeoAffine.FromWorldFile(File.ReadAllText(wf));
            if (g == null) { Acad.Write("\nDEM에 좌표 정보(GeoTIFF 태그·월드 파일)가 없습니다."); return; }
            var aff = g.Value;

            double? cx1 = null, cy1 = null, cx2 = null, cy2 = null;
            if (s.ClipWindow)
            {
                var a = Acad.GetPoint("읽을 범위 첫 모서리 지정: ");
                if (a == null) return;
                var cr = Acad.Ed.GetCorner(new PromptCornerOptions("\n반대 모서리 지정: ", a.Value));
                if (cr.Status != PromptStatus.OK) return;
                cx1 = Math.Min(a.Value.X, cr.Value.X); cx2 = Math.Max(a.Value.X, cr.Value.X);
                cy1 = Math.Min(a.Value.Y, cr.Value.Y); cy2 = Math.Max(a.Value.Y, cr.Value.Y);
            }
            int step = Math.Max(1, s.Step);
            long est = (long)(t.Width / step + 1) * (t.Height / step + 1);
            if (!s.ClipWindow && est > s.MaxPoints) { Acad.Write($"\n점이 너무 많습니다 (약 {est:N0}개). 표본 간격을 늘리거나 범위를 지정하세요."); return; }

            int pts = 0, faces = 0;
            try
            {
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    string layer = s.Output == DemOutput.Tin ? s.TinLayer : s.PointLayer;
                    Acad.EnsureLayer(tr, layer, 8);
                    var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                    Point3d?[] prev = null;
                    foreach (var (row, vals) in t.Rows(step))
                    {
                        var cur = new Point3d?[vals.Length];
                        for (int k = 0; k < vals.Length; k++)
                        {
                            if (t.IsNoData(vals[k])) continue;
                            var q = aff.Map(k * step + 0.5, row + 0.5);
                            double x = q.x * s.Factor, y = q.y * s.Factor;
                            if (cx1 != null && (x < cx1 || x > cx2 || y < cy1 || y > cy2)) continue;
                            cur[k] = new Point3d(x, y, vals[k] * s.ZFactor);
                        }
                        if (s.Output == DemOutput.Points)
                            foreach (var p in cur.Where(p => p != null))
                            {
                                var e = new DBPoint(p.Value) { Layer = layer };
                                space.AppendEntity(e); global::DaonCad.Core.AnnotationFont.Register(tr, e, true); pts++;
                            }
                        else if (prev != null)
                            for (int k = 0; k + 1 < cur.Length; k++)
                            {
                                var a = prev[k]; var b = prev[k + 1]; var c = cur[k + 1]; var d = cur[k];
                                foreach (var tri in Split(a, b, c, d))
                                {
                                    var f = new Face(tri[0], tri[1], tri[2], tri[2], true, true, true, true) { Layer = layer };
                                    space.AppendEntity(f); global::DaonCad.Core.AnnotationFont.Register(tr, f, true); faces++;
                                }
                            }
                        pts += s.Output == DemOutput.Tin ? cur.Count(p => p != null) : 0;
                        prev = cur;
                        if (pts > s.MaxPoints) { Acad.Write($"\n최대 점 수({s.MaxPoints:N0})를 넘어 멈춥니다. 표본 간격을 늘려 주세요."); break; }
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            catch (InvalidDataException ex) { Acad.Write("\nDEM을 읽지 못했습니다: " + ex.Message); return; }
            Acad.Write($"\nDEM {t.Width}×{t.Height} ({t.Bits}비트, 압축 {t.Compression}): " + (s.Output == DemOutput.Tin ? $"삼각망 {faces:N0}개" : $"점 {pts:N0}개") +
                       $", 픽셀 {Math.Abs(aff.A * s.Factor * step):0.###}m 간격");
        }

        /// <summary>격자 한 칸 (a b / d c) → 삼각형 1~2개 (빈 꼭짓점 하나면 하나)</summary>
        private static IEnumerable<Point3d[]> Split(Point3d? a, Point3d? b, Point3d? c, Point3d? d)
        {
            var all = new[] { a, b, c, d };
            int n = all.Count(p => p != null);
            if (n == 4) { yield return new[] { a.Value, b.Value, c.Value }; yield return new[] { a.Value, c.Value, d.Value }; }
            else if (n == 3) yield return all.Where(p => p != null).Select(p => p.Value).ToArray();
        }

        // ── SVDWG ───────────────────────────────────────

        [CommandMethod("DAONCAD", "SVDWG", CommandFlags.Modal)]
        public void DwgTerrain()
        {
            const string code = "SVDWG";
            var s = SettingsStore.Load<DwgTerrainSettings>(code);
            if (SettingsDialog.Show(code, "DXF·DWG 지형 불러오기", "다른 DXF·DWG 파일(드론 소프트웨어 등고선, 수치지형도)에서 Z 값이 있는 지형 객체만 골라 가져옵니다.", s,
                    new[] { new DialogAction("go", "불러오기") }) == null) return;
            var path = Acad.PickFile("지형 도면 선택", "도면 (*.dwg;*.dxf)|*.dwg;*.dxf|모든 파일 (*.*)|*.*");
            if (string.IsNullOrEmpty(path)) return;
            if (!File.Exists(path)) { Acad.Write("\n파일이 없습니다: " + path); return; }
            var rx = string.IsNullOrWhiteSpace(s.LayerPattern) ? null
                : new Regex("^(" + string.Join("|", s.LayerPattern.Split(',').Select(p => Regex.Escape(p.Trim()).Replace("\\*", ".*").Replace("\\?", "."))) + ")$", RegexOptions.IgnoreCase);
            int n = 0;
            var byType = new Dictionary<string, int>();
            using (var src = new Database(false, true))
            {
                try
                {
                    if (path.EndsWith(".dxf", StringComparison.OrdinalIgnoreCase)) src.DxfIn(path, Path.Combine(Path.GetTempPath(), "daoncad_dxfin.log"));
                    else src.ReadDwgFile(path, FileOpenMode.OpenForReadAndAllShare, true, "");
                }
                catch (Exception ex) { Acad.Write("\n도면을 열지 못했습니다: " + ex.Message); return; }
                var ids = new ObjectIdCollection();
                using (var tr = src.TransactionManager.StartTransaction())
                {
                    var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(src), OpenMode.ForRead);
                    foreach (ObjectId id in ms)
                    {
                        if (!(tr.GetObject(id, OpenMode.ForRead) is Entity e)) continue;
                        if (rx != null && !rx.IsMatch(e.Layer)) continue;
                        string kind = Kind(e, s);
                        if (kind == null) continue;
                        if (s.OnlyZ && !HasZ(e, tr)) continue;
                        ids.Add(id);
                        byType[kind] = byType.TryGetValue(kind, out var c) ? c + 1 : 1;
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                if (ids.Count == 0) { Acad.Write("\n조건에 맞는 지형 객체가 없습니다."); return; }
                var map = new IdMapping();
                src.WblockCloneObjects(ids, SymbolUtilityServices.GetBlockModelSpaceId(Acad.Db), map, DuplicateRecordCloning.Ignore, false);
                n = ids.Count;
            }
            Acad.Write($"\n{Path.GetFileName(path)}에서 {n:N0}개 가져옴 (" + string.Join(", ", byType.Select(kv => kv.Key + " " + kv.Value.ToString("N0"))) + ")");
        }

        private static string Kind(Entity e, DwgTerrainSettings s)
        {
            switch (e)
            {
                case Line _ when s.Lines: return "선";
                case Polyline _ when s.Polylines: return "폴리선";
                case Polyline2d _ when s.Polylines: return "폴리선";
                case Polyline3d _ when s.Poly3d: return "3D 폴리선";
                case DBPoint _ when s.Points: return "점";
                case Face _ when s.Faces: return "3D면";
                case BlockReference _ when s.Blocks: return "블록";
                case DBText _ when s.Texts: return "문자";
                case MText _ when s.Texts: return "문자";
            }
            return null;
        }

        private static bool HasZ(Entity e, Transaction tr)
        {
            if (e is DBText || e is MText) { SiteCommands.TextInfo(e, out _, out _, out var t); return Section.SectionMath.LastNumber(t) != null; }
            if (e is Face f) return Enumerable.Range(0, 4).Any(i => Math.Abs(f.GetVertexAt((short)i).Z) > 1e-9);
            return TerrainSource.Vertices(e, tr, out _, out _).Any(p => Math.Abs(p.Z) > 1e-9);
        }

        // ── SVLX ────────────────────────────────────────

        [CommandMethod("DAONCAD", "SVLX", CommandFlags.Modal)]
        public void LandXmlImport()
        {
            const string code = "SVLX";
            var s = SettingsStore.Load<LandXmlSettings>(code);
            if (SettingsDialog.Show(code, "LandXML 지표면 불러오기", "LandXML(드론·Civil 3D·측량 프로그램 지표면)의 점과 삼각형을 삼각망(3D면)으로 넣습니다.", s,
                    new[] { new DialogAction("go", "불러오기") }) == null) return;
            var path = Acad.PickFile("LandXML 선택", "LandXML (*.xml;*.landxml)|*.xml;*.landxml|모든 파일 (*.*)|*.*");
            if (string.IsNullOrEmpty(path)) return;
            if (!File.Exists(path)) { Acad.Write("\n파일이 없습니다: " + path); return; }
            List<LandXmlSurface> surfs;
            try { using (var fs = File.OpenRead(path)) surfs = LandXml.Read(fs); }
            catch (Exception ex) { Acad.Write("\nLandXML을 읽지 못했습니다: " + ex.Message); return; }
            surfs = surfs.Where(x => x.Points.Count > 0).ToList();
            if (surfs.Count == 0) { Acad.Write("\n지표면(Surface)이 없습니다."); return; }
            if (surfs.Count > 1 && !s.AllSurfaces)
            {
                int k = ListPicker.ChooseOne("가져올 지표면", surfs.Select(x => $"{x.Name} (점 {x.Points.Count:N0}, 삼각형 {x.Faces.Count:N0})").ToList());
                if (k < 0) return;
                surfs = new List<LandXmlSurface> { surfs[k] };
            }
            int nf = 0, np = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                foreach (var sf in surfs)
                {
                    string layer = s.LayerPerSurface && surfs.Count > 1 ? s.Layer + "-" + Safe(sf.Name) : s.Layer;
                    Acad.EnsureLayer(tr, layer, 8);
                    Point3d P((double x, double y, double z) v) => new Point3d(v.x * s.Factor, v.y * s.Factor, v.z);
                    if (s.Output != LxOutput.Points)
                        foreach (var (a, b, c) in sf.Faces)
                        {
                            if (!sf.Points.TryGetValue(a, out var pa) || !sf.Points.TryGetValue(b, out var pb) || !sf.Points.TryGetValue(c, out var pc)) continue;
                            var f = new Face(P(pa), P(pb), P(pc), P(pc), true, true, true, true) { Layer = layer };
                            space.AppendEntity(f); global::DaonCad.Core.AnnotationFont.Register(tr, f, true); nf++;
                        }
                    if (s.Output != LxOutput.Faces || sf.Faces.Count == 0)
                        foreach (var v in sf.Points.Values)
                        {
                            var e = new DBPoint(P(v)) { Layer = layer };
                            space.AppendEntity(e); global::DaonCad.Core.AnnotationFont.Register(tr, e, true); np++;
                        }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\nLandXML 지표면 {surfs.Count}개: 삼각망 {nf:N0}개" + (np > 0 ? $", 점 {np:N0}개" : "") + $" ({string.Join(", ", surfs.Select(x => x.Name))})");
        }

        private static string Safe(string name) => Regex.Replace(name ?? "", @"[<>/\\"":;?*|,=`]", "_");

        // ── DS002 ───────────────────────────────────────

        [CommandMethod("DAONCAD", "DS002", CommandFlags.Modal)]
        public void ShpImport()
        {
            const string code = "DS002";
            var s = SettingsStore.Load<ShpSettings>(code);
            if (SettingsDialog.Show(code, "SHP 불러오기", "지적도·수치지도 SHP(.shp + .dbf)를 폴리선·점으로 넣고, 지번 같은 속성을 문자로 씁니다.", s,
                    new[] { new DialogAction("go", "불러오기") }) == null) return;
            var path = Acad.PickFile("SHP 선택", "Shapefile (*.shp)|*.shp|모든 파일 (*.*)|*.*");
            if (string.IsNullOrEmpty(path)) return;
            if (!File.Exists(path)) { Acad.Write("\n파일이 없습니다: " + path); return; }
            List<ShpShape> shapes;
            List<string> fields = new List<string>();
            List<string[]> rows = new List<string[]>();
            try
            {
                using (var fs = File.OpenRead(path)) shapes = Shapefile.ReadShp(fs);
                var dbf = Path.ChangeExtension(path, ".dbf");
                if (File.Exists(dbf)) using (var fs = File.OpenRead(dbf)) (fields, rows) = Shapefile.ReadDbf(fs, Shapefile.DbfEncoding(path));
            }
            catch (Exception ex) { Acad.Write("\nSHP를 읽지 못했습니다: " + ex.Message); return; }
            int labelCol = Col(fields, s.LabelField), layerCol = s.LayerMode == ShpLayerMode.Field ? Col(fields, s.LayerField) : -1;
            if (!string.IsNullOrWhiteSpace(s.LabelField) && labelCol < 0) Acad.Write($"\n속성 '{s.LabelField}'이(가) 없습니다. 있는 속성: {string.Join(", ", fields)}");
            if (s.LayerMode == ShpLayerMode.Field && layerCol < 0) Acad.Write($"\n속성 '{s.LayerField}'이(가) 없어 파일 이름 레이어를 씁니다.");

            string fileLayer = s.LayerPrefix + Safe(Path.GetFileNameWithoutExtension(path));
            int nl = 0, np = 0, nt = 0;
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var layers = new HashSet<string>();
                for (int i = 0; i < shapes.Count; i++)
                {
                    var sh = shapes[i];
                    if (sh.Parts.Count == 0) continue;
                    string layer = layerCol >= 0 && i < rows.Count && rows[i][layerCol].Length > 0 ? s.LayerPrefix + Safe(rows[i][layerCol]) : fileLayer;
                    if (layers.Add(layer)) Acad.EnsureLayer(tr, layer, 7);
                    foreach (var part in sh.Parts)
                    {
                        var pts = part.Select(p => new Point3d(p.x * s.Factor, p.y * s.Factor, p.z)).ToList();
                        foreach (var p in pts) { minX = Math.Min(minX, p.X); minY = Math.Min(minY, p.Y); maxX = Math.Max(maxX, p.X); maxY = Math.Max(maxY, p.Y); }
                        if (sh.IsPoint) { Acad.Add(tr, new DBPoint(pts[0]), layer); np++; continue; }
                        bool closed = sh.IsPolygon && pts.Count > 2 && pts[0].DistanceTo(pts[pts.Count - 1]) < 1e-9;
                        if (closed) pts.RemoveAt(pts.Count - 1);
                        if (pts.Count < 2) continue;
                        if (sh.HasZ && s.Use3d && pts.Any(p => Math.Abs(p.Z) > 1e-9))
                            Acad.Add(tr, new Polyline3d(Poly3dType.SimplePoly, new Point3dCollection(pts.ToArray()), closed || sh.IsPolygon), layer);
                        else
                        {
                            var id = Acad.AddPolyline(tr, pts.Select(p => new Point2d(p.X, p.Y)).ToList(), layer);
                            if (closed || sh.IsPolygon) ((Polyline)tr.GetObject(id, OpenMode.ForWrite)).Closed = true;
                        }
                        nl++;
                    }
                    if (labelCol >= 0 && i < rows.Count && rows[i][labelCol].Length > 0)
                    {
                        var at = LabelPoint(sh);
                        Acad.AddText(tr, new Point3d(at.x * s.Factor, at.y * s.Factor, 0), s.TextHeight, rows[i][labelCol], layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                        nt++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\nSHP {Path.GetFileName(path)}: 도형 {shapes.Count:N0}개 → 선 {nl:N0}, 점 {np:N0}" + (nt > 0 ? $", 문자 {nt:N0}" : "") + (fields.Count > 0 ? $" (속성: {string.Join(", ", fields.Take(10))})" : ""));
            if (s.ZoomAfter && maxX > minX) Acad.ZoomTo(new Extents3d(new Point3d(minX, minY, 0), new Point3d(maxX, maxY, 0)));
        }

        private static int Col(List<string> fields, string name) =>
            string.IsNullOrWhiteSpace(name) ? -1 : fields.FindIndex(f => string.Equals(f, name.Trim(), StringComparison.OrdinalIgnoreCase));

        /// <summary>문자 위치: 점은 그 점, 면은 가장 긴 부분의 넓이 중심, 선은 가운데 정점</summary>
        private static (double x, double y) LabelPoint(ShpShape sh)
        {
            var part = sh.Parts.OrderByDescending(p => p.Count).First();
            if (sh.IsPoint || part.Count < 3) return (part[0].x, part[0].y);
            if (!sh.IsPolygon) return (part[part.Count / 2].x, part[part.Count / 2].y);
            double a = 0, cx = 0, cy = 0;
            for (int i = 0, j = part.Count - 1; i < part.Count; j = i++)
            {
                double f = part[j].x * part[i].y - part[i].x * part[j].y;
                a += f; cx += (part[j].x + part[i].x) * f; cy += (part[j].y + part[i].y) * f;
            }
            if (Math.Abs(a) < 1e-12) return (part.Average(p => p.x), part.Average(p => p.y));
            return (cx / (3 * a), cy / (3 * a));
        }
    }
}

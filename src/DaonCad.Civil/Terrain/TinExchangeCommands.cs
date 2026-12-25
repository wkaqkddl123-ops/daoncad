using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Terrain.TinExchangeCommands))]

namespace DaonCad.Civil.Terrain
{
    public enum TinFileFormat
    {
        [Label("LandXML (.xml) — 토목 설계 프로그램 공통 지표면 형식")] LandXml,
        [Label("CSV (.csv) — 삼각형 한 줄에 x1,y1,z1,x2,y2,z2,x3,y3,z3")] Csv,
    }

    public sealed class TinExportSettings
    {
        [Setting("파일 형식", "내보내기", Radio = true)]
        public TinFileFormat Format { get; set; } = TinFileFormat.LandXml;

        [Setting("지표면 이름 (LandXML)", "내보내기", EnableIf = "Format=LandXml")]
        public string SurfaceName { get; set; } = "현황지반";

        [Setting("소수 자리", "내보내기", Options = "3,4,6")]
        public int Decimals { get; set; } = 4;
    }

    public sealed class TinImportSettings
    {
        [Setting("레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-삼각망";

        [Setting("색상 (ACI, 256=ByLayer)", "레이어 및 색상")]
        public int Color { get; set; } = 256;

        [Setting("그린 후 맨 뒤로 보내기", "설정")]
        public bool SendToBack { get; set; } = true;

        [Setting("Z 축척 (과장)", "설정", Tip = "1 = 그대로. 지형을 과장해 보려면 2~5")]
        public double ZScale { get; set; } = 1.0;
    }

    public sealed class SurfEditSettings
    {
        [Setting("평면 위치 유지 (Z만 바꾸기)", "설정", Tip = "해제하면 새 위치의 X·Y·Z로 옮긴다")]
        public bool ZOnly { get; set; } = true;
    }

    /// <summary>TIN 지표면 파일 교환 (LandXML·CSV) 및 연결된 3D면 꼭짓점 편집.</summary>
    public sealed class TinExchangeCommands
    {
        // ── TINEXPORT ─────────────────────────────────────────
        [CommandMethod("DAONCAD", "TINEXPORT", CommandFlags.Modal)]
        public void ExportTin()
        {
            const string code = "TINEXPORT";
            var s = SettingsStore.Load<TinExportSettings>(code);
            if (SettingsDialog.Show(code, "TIN 삼각망 파일 내보내기", "삼각망(3D면)을 LandXML 또는 CSV 파일로 저장합니다.\n사각형 3D면은 삼각형 두 개로 나눠 저장합니다.", s,
                    new[] { new DialogAction("go", "삼각망 선택") }) == null) return;
            var selected = TerrainSource.SelectFaces("내보낼 삼각망 3D면 선택: ");
            if (selected == null || selected.Length == 0) return;

            var tris = new List<Point3d[]>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in selected)
                    if (tr.GetObject(id, OpenMode.ForRead) is Face f) tris.AddRange(Triangles(f));
                tr.Commit();
            }
            if (tris.Count == 0) { Acad.Write("\n내보낼 삼각형이 없습니다."); return; }

            bool xml = s.Format == TinFileFormat.LandXml;
            var file = PickSaveFile(xml);
            if (string.IsNullOrWhiteSpace(file)) return;
            int d = Math.Max(1, Math.Min(8, s.Decimals));
            string F(double v) => v.ToString("F" + d, CultureInfo.InvariantCulture);
            try
            {
                if (xml) WriteLandXml(file, string.IsNullOrWhiteSpace(s.SurfaceName) ? "Surface" : s.SurfaceName.Trim(), tris, F, out int pc);
                else
                    using (var w = new StreamWriter(file, false, new System.Text.UTF8Encoding(true)))
                    {
                        w.WriteLine("# DaonCAD TIN CSV v1: x1,y1,z1,x2,y2,z2,x3,y3,z3");
                        foreach (var p in tris) w.WriteLine(string.Join(",", p.SelectMany(v => new[] { F(v.X), F(v.Y), F(v.Z) })));
                    }
            }
            catch (System.Exception ex) { Acad.Write("\n저장 실패: " + ex.Message); return; }
            Acad.Write($"\nTIN 삼각형 {tris.Count:N0}개를 저장했습니다 ({(xml ? "LandXML" : "CSV")}): {file}");
        }

        private static void WriteLandXml(string file, string name, List<Point3d[]> tris, Func<double, string> F, out int pointCount)
        {
            XNamespace ns = "http://www.landxml.org/schema/LandXML-1.2";
            var index = new Dictionary<(long, long, long), int>();
            var pnts = new XElement(ns + "Pnts");
            var faces = new XElement(ns + "Faces");
            int Id(Point3d p)
            {
                var k = ((long)Math.Round(p.X * 10000), (long)Math.Round(p.Y * 10000), (long)Math.Round(p.Z * 10000));
                if (index.TryGetValue(k, out int id)) return id;
                id = index.Count + 1; index[k] = id;
                pnts.Add(new XElement(ns + "P", new XAttribute("id", id), $"{F(p.Y)} {F(p.X)} {F(p.Z)}"));   // LandXML: 북(Y) 동(X) 높이
                return id;
            }
            foreach (var t in tris) faces.Add(new XElement(ns + "F", $"{Id(t[0])} {Id(t[1])} {Id(t[2])}"));
            pointCount = index.Count;
            var now = DateTime.Now;
            var doc = new XDocument(new XDeclaration("1.0", "UTF-8", null),
                new XElement(ns + "LandXML",
                    new XAttribute("version", "1.2"),
                    new XAttribute("date", now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                    new XAttribute("time", now.ToString("HH:mm:ss", CultureInfo.InvariantCulture)),
                    new XElement(ns + "Units", new XElement(ns + "Metric",
                        new XAttribute("areaUnit", "squareMeter"), new XAttribute("linearUnit", "meter"),
                        new XAttribute("volumeUnit", "cubicMeter"), new XAttribute("temperatureUnit", "celsius"), new XAttribute("pressureUnit", "milliBars"))),
                    new XElement(ns + "Application", new XAttribute("name", "DaonCAD"), new XAttribute("manufacturer", "DaonCAD")),
                    new XElement(ns + "Surfaces", new XElement(ns + "Surface", new XAttribute("name", name),
                        new XElement(ns + "Definition", new XAttribute("surfType", "TIN"), pnts, faces)))));
            doc.Save(file);
        }

        // ── TINIMPORT ─────────────────────────────────────────
        [CommandMethod("DAONCAD", "TINIMPORT", CommandFlags.Modal)]
        public void ImportTin()
        {
            const string code = "TINIMPORT";
            var s = SettingsStore.Load<TinImportSettings>(code);
            if (SettingsDialog.Show(code, "TIN 삼각망 파일 불러오기", "LandXML 지표면(TIN) 또는 다온CAD TIN CSV 파일을 3D면 삼각망으로 그립니다.", s,
                    new[] { new DialogAction("go", "파일 선택") }) == null) return;
            var file = Acad.PickFile("TIN 삼각망 불러오기", "TIN 파일 (*.xml;*.csv)|*.xml;*.csv|LandXML (*.xml)|*.xml|CSV (*.csv)|*.csv");
            if (string.IsNullOrWhiteSpace(file)) return;

            List<Point3d[]> triangles;
            try
            {
                triangles = file.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ? ReadLandXml(file) : ReadCsv(file);
            }
            catch (System.Exception ex) { Acad.Write("\n파일을 읽지 못했습니다: " + ex.Message); return; }
            if (triangles == null || triangles.Count == 0) { Acad.Write("\n가져올 TIN 삼각형이 없습니다."); return; }

            double zs = Math.Abs(s.ZScale) > 1e-9 ? s.ZScale : 1;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 8);
                var ids = new List<ObjectId>();
                foreach (var p in triangles)
                {
                    Point3d Z(Point3d q) => new Point3d(q.X, q.Y, q.Z * zs);
                    var face = new Face(Z(p[0]), Z(p[1]), Z(p[2]), Z(p[2]), true, true, true, true) { Layer = s.Layer };
                    TinCommands.Colorize(face, s.Color);
                    ids.Add(Acad.Add(tr, face));
                }
                if (s.SendToBack) TinCommands.SendToBack(tr, ids);
                tr.Commit();
            }
            Acad.Write($"\nTIN 삼각형 {triangles.Count:N0}개를 불러왔습니다 (레이어 {s.Layer}" + (Math.Abs(zs - 1) > 1e-9 ? $", Z 축척 {zs:0.##}" : "") + ").");
        }

        private static List<Point3d[]> ReadCsv(string file)
        {
            var triangles = new List<Point3d[]>();
            int lineNo = 0, bad = 0;
            foreach (var raw in File.ReadLines(file))
            {
                lineNo++;
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var cells = line.Split(new[] { ',', ';', '\t' });
                if (cells.Length < 9) { if (bad++ < 10) Acad.Write($"\n{lineNo}행을 건너뜀: 좌표 9개가 필요합니다."); continue; }
                var n = new double[9];
                bool valid = true;
                for (int i = 0; i < 9; i++) if (!double.TryParse(cells[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out n[i])) { valid = false; break; }
                if (valid) triangles.Add(new[] { new Point3d(n[0], n[1], n[2]), new Point3d(n[3], n[4], n[5]), new Point3d(n[6], n[7], n[8]) });
                else if (bad++ < 10) Acad.Write($"\n{lineNo}행을 건너뜀: 숫자 형식이 아닙니다.");
            }
            if (bad > 10) Acad.Write($"\n… 건너뛴 행 모두 {bad}개.");
            return triangles;
        }

        /// <summary>LandXML 첫 TIN 지표면 (여러 개면 이름을 물음). 점은 "북 동 높이" 순서, 숨김 면(i="1")은 뺀다.</summary>
        private static List<Point3d[]> ReadLandXml(string file)
        {
            var doc = XDocument.Load(file);
            var surfaces = doc.Descendants().Where(e => e.Name.LocalName == "Surface").ToList();
            if (surfaces.Count == 0) { Acad.Write("\nLandXML에 지표면(Surface)이 없습니다."); return null; }
            var surf = surfaces[0];
            if (surfaces.Count > 1)
            {
                var names = surfaces.Select((e, i) => $"{i + 1}={(string)e.Attribute("name") ?? "(이름 없음)"}");
                Acad.Write("\n지표면: " + string.Join(", ", names));
                var k = Acad.GetString($"불러올 지표면 번호 (1~{surfaces.Count}) <1>: ");
                if (int.TryParse(k, out int no) && no >= 1 && no <= surfaces.Count) surf = surfaces[no - 1];
            }
            var pts = new Dictionary<string, Point3d>();
            foreach (var p in surf.Descendants().Where(e => e.Name.LocalName == "P"))
            {
                var v = p.Value.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
                if (v.Length < 3) continue;
                if (double.TryParse(v[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double n) &&
                    double.TryParse(v[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double e) &&
                    double.TryParse(v[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
                    pts[(string)p.Attribute("id") ?? ""] = new Point3d(e, n, z);
            }
            var res = new List<Point3d[]>();
            int hidden = 0, missing = 0;
            foreach (var f in surf.Descendants().Where(e => e.Name.LocalName == "F"))
            {
                if ((string)f.Attribute("i") == "1") { hidden++; continue; }
                var ids = f.Value.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
                if (ids.Length < 3 || !pts.TryGetValue(ids[0], out var a) || !pts.TryGetValue(ids[1], out var b) || !pts.TryGetValue(ids[2], out var c)) { missing++; continue; }
                res.Add(new[] { a, b, c });
            }
            Acad.Write($"\n지표면 '{(string)surf.Attribute("name")}': 점 {pts.Count:N0}개, 삼각형 {res.Count:N0}개" +
                       (hidden > 0 ? $", 숨김 면 {hidden}개 제외" : "") + (missing > 0 ? $", 점 번호를 못 찾은 면 {missing}개" : "") + ".");
            return res;
        }

        // ── SURFEDIT ──────────────────────────────────────────
        [CommandMethod("DAONCAD", "SURFEDIT", CommandFlags.Modal)]
        public void EditSurfaceVertex()
        {
            const string code = "SURFEDIT";
            var s = SettingsStore.Load<SurfEditSettings>(code);
            if (SettingsDialog.Show(code, "연결된 지표면 꼭짓점 수정", "3D면 꼭짓점 하나를 옮기면 그 꼭짓점을 함께 쓰는 이웃 3D면도 같이 고쳐집니다.\n여러 꼭짓점의 높이를 한꺼번에 고치려면 ELEDIT를 쓰세요.", s,
                    new[] { new DialogAction("go", "꼭짓점 선택") }) == null) return;
            var ucs = Acad.Ed.CurrentUserCoordinateSystem;
            while (true)
            {
                var opt = new PromptEntityOptions("\n고칠 꼭짓점 가까이의 3D면 선택 (엔터 = 끝): ") { AllowNone = true };
                opt.SetRejectMessage("\n3D면만 선택할 수 있습니다.");
                opt.AddAllowedClass(typeof(Face), true);
                var picked = Acad.Ed.GetEntity(opt);
                if (picked.Status != PromptStatus.OK) return;

                Point3d oldPoint;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var face = (Face)tr.GetObject(picked.ObjectId, OpenMode.ForRead);
                    var pp = picked.PickedPoint.TransformBy(ucs);
                    oldPoint = Enumerable.Range(0, 4).Select(i => face.GetVertexAt((short)i))
                        .OrderBy(v => Math.Sqrt((v.X - pp.X) * (v.X - pp.X) + (v.Y - pp.Y) * (v.Y - pp.Y))).First();
                    tr.Commit();
                }
                Acad.Write($"\n꼭짓점 ({oldPoint.X:F3}, {oldPoint.Y:F3}, Z {oldPoint.Z:F3})");

                Point3d newPoint;
                if (s.ZOnly)
                {
                    var z = Acad.GetDouble($"새 지반고 Z <{oldPoint.Z.ToString("F3", CultureInfo.InvariantCulture)}>: ", oldPoint.Z, true);
                    if (z == null) return;
                    newPoint = new Point3d(oldPoint.X, oldPoint.Y, z.Value);
                }
                else
                {
                    var r = Acad.Ed.GetPoint(new PromptPointOptions("\n새 꼭짓점 위치 (X,Y,Z): ") { BasePoint = oldPoint.TransformBy(ucs.Inverse()), UseBasePoint = true });
                    if (r.Status != PromptStatus.OK) return;
                    newPoint = r.Value.TransformBy(ucs);
                }

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    int changed = 0, faces = 0;
                    foreach (var id in TerrainSource.AllFaces(tr))
                    {
                        var f = (Face)tr.GetObject(id, OpenMode.ForRead);
                        bool hit = false;
                        for (short i = 0; i < 4; i++)
                            if (f.GetVertexAt(i).DistanceTo(oldPoint) < 1e-4)
                            {
                                if (!hit) { f.UpgradeOpen(); hit = true; faces++; }
                                f.SetVertexAt(i, newPoint);   // 삼각형 3D면의 3·4번(같은 점)도 함께
                                changed++;
                            }
                    }
                    tr.Commit();
                    Acad.Write($"\n3D면 {faces:N0}개의 꼭짓점을 고쳤습니다.");
                }
            }
        }

        /// <summary>3D면을 삼각형으로 (사각형이면 둘)</summary>
        private static IEnumerable<Point3d[]> Triangles(Face f)
        {
            Point3d a = f.GetVertexAt(0), b = f.GetVertexAt(1), c = f.GetVertexAt(2), d = f.GetVertexAt(3);
            yield return new[] { a, b, c };
            if (d.DistanceTo(c) > 1e-9 && d.DistanceTo(a) > 1e-9) yield return new[] { a, c, d };
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static string PickSaveFile(bool xml)
        {
            if (Acad.IsConsole) return Acad.GetString("TIN 파일 저장 경로 (엔터 = 취소): ", true)?.Trim('"');
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "다온CAD - TIN 삼각망 저장",
                Filter = xml ? "LandXML (*.xml)|*.xml" : "CSV (*.csv)|*.csv",
                FileName = xml ? "surface.xml" : "surface.tin.csv",
                OverwritePrompt = true
            };
            return dialog.ShowDialog() == true ? dialog.FileName : null;
        }
    }
}

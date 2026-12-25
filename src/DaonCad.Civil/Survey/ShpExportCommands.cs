using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Terrain;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.ShpExportCommands))]

namespace DaonCad.Civil.Survey
{
    public enum ShpPrj
    {
        [Label("도면 좌표계 (TILEMAPCRS)")] Drawing,
        [Label("지정 EPSG")] Specified,
        [Label("만들지 않음")] None,
    }

    public sealed class ShpExportSettings
    {
        [Setting("Z 값 포함 (PointZ·PolyLineZ·PolygonZ)", "도형", Tip = "해제하면 2D 도형")]
        public bool IncludeZ { get; set; } = true;

        [Setting("닫힌 선은 면(Polygon)으로", "도형", Tip = "해제하면 닫힌 선도 선(PolyLine)으로")]
        public bool ClosedAsPolygon { get; set; } = true;

        [Setting("좌표계 파일 (.prj)", "좌표계", Radio = true)]
        public ShpPrj Prj { get; set; } = ShpPrj.Drawing;

        [Setting("EPSG", "좌표계", EnableIf = "Prj=Specified", Tip = "5186 중부원점(GRS80) · 5185 서부 · 5187 동부 · 5188 동해 · 5179 UTM-K · 4326 위경도")]
        public int Epsg { get; set; } = 5186;

        [Setting("길이·면적 속성 (LENGTH·AREA)", "속성")]
        public bool Measures { get; set; } = true;

        [Setting("레이어별로 파일 나누기", "파일", Tip = "파일이름_레이어_line.shp 처럼 저장")]
        public bool SplitByLayer { get; set; }
    }

    /// <summary>점·블록·선·폴리선을 ESRI SHP/SHX/DBF(+PRJ·CPG)로 내보낸다.</summary>
    public sealed class ShpExportCommands
    {
        [CommandMethod("DAONCAD", "SHPEXPORT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ExportLines()
        {
            const string code = "SHPEXPORT";
            var s = SettingsStore.Load<ShpExportSettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "SHP 내보내기",
                    "점·블록은 점, 선·폴리선은 선, 닫힌 폴리선은 면으로 SHP/SHX/DBF를 만듭니다. 좌표계 .prj 와 한글 속성용 .cpg 도 함께 씁니다.",
                    s, new[] { new DialogAction("go", "객체 선택") }) == null) return;

            int epsg = s.Prj == ShpPrj.Specified ? s.Epsg : s.Prj == ShpPrj.Drawing ? (TileMapCore.DrawingEpsg() ?? 0) : 0;
            string prj = epsg > 0 ? PrjWkt(epsg) : null;
            if (s.Prj == ShpPrj.Drawing && epsg == 0) Acad.Write("\n도면 좌표계가 없어 .prj 를 만들지 않습니다 (TILEMAPCRS 로 설정하거나 'EPSG 지정').");
            else if (epsg > 0 && prj == null) Acad.Write($"\nEPSG:{epsg} 는 .prj 를 만들 수 없습니다 (5185~5188·5179·4326 지원).");

            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nSHP로 내보낼 점·블록·선·폴리선 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "POINT,INSERT,LINE,LWPOLYLINE,POLYLINE") }));
            if (sel.Status != PromptStatus.OK) return;
            var file = Section.Tables.PickSaveFile("SHP 내보내기", "Shapefile (*.shp)|*.shp", "export.shp");
            if (string.IsNullOrWhiteSpace(file)) return;
            if (!file.EndsWith(".shp", StringComparison.OrdinalIgnoreCase)) file += ".shp";

            var records = new List<Record>();
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (var id in sel.Value.GetObjectIds())
                {
                    var entity = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (entity == null) continue;
                    var points = TerrainSource.Vertices(entity, tr, out var isLine, out _);
                    if (points.Count == 0) continue;
                    var curve = entity as Curve;
                    bool closed = curve != null && curve.Closed;
                    int kind = !isLine || curve == null ? 1 : (closed && s.ClosedAsPolygon ? 5 : 3);
                    if (kind == 1) points = new List<Point3d> { points[0] };
                    if (kind == 3 && closed && points.Count > 1 && points[0].DistanceTo(points[points.Count - 1]) > 1e-9) points.Add(points[0]);
                    if (kind != 1 && points.Count < 2) continue;
                    if (kind == 5 && points.Count < 3) kind = 3;
                    double len = 0, area = 0;
                    if (curve != null)
                    {
                        try { len = curve.GetDistanceAtParameter(curve.EndParam); } catch (System.Exception) { }
                        if (closed) try { area = Math.Abs(curve.Area); } catch (System.Exception) { }
                    }
                    records.Add(new Record { Points = points, Layer = entity.Layer, Handle = entity.Handle.ToString(), Kind = kind, Length = len, Area = area });
                }
            }
            if (records.Count == 0) { Acad.Write("\n내보낼 객체가 없습니다."); return; }

            var groups = records.GroupBy(r => (r.Kind, Layer: s.SplitByLayer ? r.Layer : "")).OrderBy(g => g.Key.Layer).ThenBy(g => g.Key.Kind).ToList();
            try
            {
                var names = new List<string>();
                string dir = Path.GetDirectoryName(file), stem = Path.GetFileNameWithoutExtension(file);
                foreach (var g in groups)
                {
                    string suffix = (g.Key.Layer.Length > 0 ? "_" + SafeName(g.Key.Layer) : "") + (groups.Count == 1 ? "" : g.Key.Kind == 1 ? "_point" : g.Key.Kind == 5 ? "_polygon" : "_line");
                    var output = Path.Combine(dir, stem + suffix + ".shp");
                    int type = s.IncludeZ ? g.Key.Kind + 10 : g.Key.Kind;   // 11 PointZ · 13 PolyLineZ · 15 PolygonZ
                    ShpWriter.Write(output, g.ToList(), type, s.Measures);
                    if (prj != null) File.WriteAllText(Path.ChangeExtension(output, ".prj"), prj, new UTF8Encoding(false));
                    names.Add(Path.GetFileName(output) + " (" + g.Count() + ")");
                }
                Acad.Write($"\nSHP 내보내기 완료 ({dir}): " + string.Join(", ", names) + (prj != null ? $" · EPSG:{epsg}" : ""));
            }
            catch (System.Exception ex) { Acad.Write("\nSHP 내보내기 실패: " + ex.Message); }
        }

        private static string SafeName(string s)
        {
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s;
        }

        /// <summary>국내 GRS80 TM·UTM-K·WGS84 의 ESRI 형식 WKT. 지원하지 않으면 null.</summary>
        internal static string PrjWkt(int epsg)
        {
            const string geog = "GEOGCS[\"GCS_Korea_2000\",DATUM[\"D_Korea_2000\",SPHEROID[\"GRS_1980\",6378137.0,298.257222101]],PRIMEM[\"Greenwich\",0.0],UNIT[\"Degree\",0.0174532925199433]]";
            if (epsg == 4326)
                return "GEOGCS[\"GCS_WGS_1984\",DATUM[\"D_WGS_1984\",SPHEROID[\"WGS_1984\",6378137.0,298.257223563]],PRIMEM[\"Greenwich\",0.0],UNIT[\"Degree\",0.0174532925199433]]";
            string name;
            switch (epsg)
            {
                case 5179: name = "Korea_2000_Korea_Unified_Coordinate_System"; break;
                case 5185: name = "Korea_2000_Korea_West_Belt_2010"; break;
                case 5186: name = "Korea_2000_Korea_Central_Belt_2010"; break;
                case 5187: name = "Korea_2000_Korea_East_Belt_2010"; break;
                case 5188: name = "Korea_2000_Korea_East_Sea_Belt_2010"; break;
                default: return null;
            }
            var p = GeoTransform.GetTm(epsg);
            if (p == null) return null;
            string F(double v) => v.ToString("0.0###########", CultureInfo.InvariantCulture);
            return $"PROJCS[\"{name}\",{geog},PROJECTION[\"Transverse_Mercator\"],PARAMETER[\"False_Easting\",{F(p.FalseE)}],PARAMETER[\"False_Northing\",{F(p.FalseN)}]," +
                   $"PARAMETER[\"Central_Meridian\",{F(p.Lon0)}],PARAMETER[\"Scale_Factor\",{F(p.K0)}],PARAMETER[\"Latitude_Of_Origin\",{F(p.Lat0)}],UNIT[\"Meter\",1.0]]";
        }

        internal sealed class Record
        {
            public List<Point3d> Points; public string Layer; public string Handle;
            public int Kind; public double Length, Area;
        }

        internal static class ShpWriter
        {
            public static void Write(string shp, List<Record> records, int type, bool measures)
            {
                bool z = type > 10;
                int baseType = z ? type - 10 : type;
                var contents = records.Select(r => Content(r, type, baseType, z)).ToList();
                var all = records.SelectMany(r => r.Points).ToList();
                double minX = all.Min(p => p.X), minY = all.Min(p => p.Y), maxX = all.Max(p => p.X), maxY = all.Max(p => p.Y);
                double minZ = z ? all.Min(p => p.Z) : 0, maxZ = z ? all.Max(p => p.Z) : 0;
                var shx = Path.ChangeExtension(shp, ".shx");
                using (var fs = File.Create(shp)) using (var bw = new BinaryWriter(fs))
                {
                    Header(bw, (100 + contents.Sum(c => 8 + c.Length)) / 2, type, minX, minY, maxX, maxY, minZ, maxZ);
                    for (var i = 0; i < contents.Count; i++) { Be(bw, i + 1); Be(bw, contents[i].Length / 2); bw.Write(contents[i]); }
                }
                using (var fs = File.Create(shx)) using (var bw = new BinaryWriter(fs))
                {
                    Header(bw, (100 + contents.Count * 8) / 2, type, minX, minY, maxX, maxY, minZ, maxZ);
                    var offset = 50;
                    foreach (var content in contents) { Be(bw, offset); Be(bw, content.Length / 2); offset += 4 + content.Length / 2; }
                }
                WriteDbf(Path.ChangeExtension(shp, ".dbf"), records, measures);
                File.WriteAllText(Path.ChangeExtension(shp, ".cpg"), "UTF-8", new UTF8Encoding(false));
            }

            /// <summary>면적 부호 (XY, 시계 반대 = 양수)</summary>
            internal static double SignedArea(IList<Point3d> p)
            {
                double a = 0;
                for (int i = 0; i < p.Count; i++) { var q = p[(i + 1) % p.Count]; a += p[i].X * q.Y - q.X * p[i].Y; }
                return a / 2;
            }

            private static byte[] Content(Record record, int type, int baseType, bool z)
            {
                using (var ms = new MemoryStream()) using (var bw = new BinaryWriter(ms))
                {
                    var p = record.Points.ToList();
                    bw.Write(type);
                    if (baseType == 1)
                    {
                        bw.Write(p[0].X); bw.Write(p[0].Y);
                        if (z) { bw.Write(p[0].Z); bw.Write(0.0); }
                        return ms.ToArray();
                    }
                    if (baseType == 5)
                    {
                        if (p[0].DistanceTo(p[p.Count - 1]) > 1e-9) p.Add(p[0]);
                        if (SignedArea(p) > 0) p.Reverse();   // SHP 바깥 고리는 시계 방향 (반대면 구멍으로 읽힘)
                    }
                    bw.Write(p.Min(x => x.X)); bw.Write(p.Min(x => x.Y)); bw.Write(p.Max(x => x.X)); bw.Write(p.Max(x => x.Y));
                    bw.Write(1); bw.Write(p.Count); bw.Write(0);
                    foreach (var v in p) { bw.Write(v.X); bw.Write(v.Y); }
                    if (z)
                    {
                        bw.Write(p.Min(x => x.Z)); bw.Write(p.Max(x => x.Z));
                        foreach (var v in p) bw.Write(v.Z);
                        bw.Write(0.0); bw.Write(0.0);
                        foreach (var v in p) bw.Write(0.0);
                    }
                    return ms.ToArray();
                }
            }

            private static void Header(BinaryWriter bw, int words, int type, double minX, double minY, double maxX, double maxY, double minZ, double maxZ)
            {
                Be(bw, 9994); for (var i = 0; i < 5; i++) Be(bw, 0); Be(bw, words); bw.Write(1000); bw.Write(type);
                bw.Write(minX); bw.Write(minY); bw.Write(maxX); bw.Write(maxY); bw.Write(minZ); bw.Write(maxZ); bw.Write(0.0); bw.Write(0.0);
            }

            private static void Be(BinaryWriter bw, int value) { bw.Write((byte)(value >> 24)); bw.Write((byte)(value >> 16)); bw.Write((byte)(value >> 8)); bw.Write((byte)value); }

            private static void WriteDbf(string path, List<Record> records, bool measures)
            {
                var fields = new List<(string name, char type, int len, int dec)> { ("LAYER", 'C', 80, 0), ("HANDLE", 'C', 16, 0) };
                if (measures) { fields.Add(("LENGTH", 'N', 18, 3)); fields.Add(("AREA", 'N', 18, 3)); }
                int headerLen = 32 + 32 * fields.Count + 1, recordLen = 1 + fields.Sum(f => f.len);
                using (var bw = new BinaryWriter(File.Create(path)))
                {
                    var now = DateTime.Now;
                    bw.Write((byte)3); bw.Write((byte)(now.Year - 1900)); bw.Write((byte)now.Month); bw.Write((byte)now.Day);
                    bw.Write(records.Count); bw.Write((short)headerLen); bw.Write((short)recordLen); bw.Write(new byte[20]);
                    foreach (var f in fields)
                    {
                        var n = new byte[11]; Encoding.ASCII.GetBytes(f.name).CopyTo(n, 0);
                        bw.Write(n); bw.Write((byte)f.type); bw.Write(new byte[4]); bw.Write((byte)f.len); bw.Write((byte)f.dec); bw.Write(new byte[14]);
                    }
                    bw.Write((byte)0x0D);
                    foreach (var r in records)
                    {
                        bw.Write((byte)' ');
                        Text(bw, r.Layer, 80); Text(bw, r.Handle, 16);
                        if (measures) { Num(bw, r.Length, 18, 3); Num(bw, r.Area, 18, 3); }
                    }
                    bw.Write((byte)0x1A);
                }
            }

            /// <summary>UTF-8 글자 경계에서 자르고 공백으로 채운다 (DBF 문자 필드 규칙)</summary>
            private static void Text(BinaryWriter bw, string value, int len)
            {
                var enc = new UTF8Encoding(false);
                string v = value ?? "";
                var data = enc.GetBytes(v);
                while (data.Length > len && v.Length > 0) { v = v.Substring(0, v.Length - 1); data = enc.GetBytes(v); }
                bw.Write(data);
                for (int i = data.Length; i < len; i++) bw.Write((byte)' ');
            }

            private static void Num(BinaryWriter bw, double v, int len, int dec)
            {
                string t = v.ToString("F" + dec, CultureInfo.InvariantCulture);
                if (t.Length > len) t = t.Substring(0, len);
                bw.Write(Encoding.ASCII.GetBytes(t.PadLeft(len)));
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Net.Http;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Core;

namespace DaonCad.Civil.Survey
{
    /// <summary>
    /// 타일맵 공용: 도면 좌표계(EPSG) 저장·읽기, 이미지 저장 폴더, 웹타일 받기·병합·지리참조 삽입.
    /// TILEMAPFETCH·TILEMAPPREV·TILEMAPCRS·TILEMAPIMG 가 같이 쓴다.
    /// </summary>
    internal static class TileMapCore
    {
        internal const string AppName = "DAONCAD_TILEMAP";
        internal const string TileLayer = "DC-GIS-타일맵";
        private static readonly HttpClient Http = CreateHttp();

        private static HttpClient CreateHttp()
        {
            var h = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
            h.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (DaonCAD)");
            return h;
        }

        /// <summary>도면에 저장된 좌표계(EPSG). 없거나 숫자가 아니면 null.</summary>
        internal static int? DrawingEpsg()
        {
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var nd = (DBDictionary)tr.GetObject(Acad.Db.NamedObjectsDictionaryId, OpenMode.ForRead);
                if (!nd.Contains(AppName + "_EPSG")) return null;
                var xr = tr.GetObject(nd.GetAt(AppName + "_EPSG"), OpenMode.ForRead) as Xrecord;
                if (xr?.Data == null) return null;
                foreach (TypedValue tv in xr.Data)
                    if (tv.TypeCode == (int)DxfCode.Text && int.TryParse(Convert.ToString(tv.Value).Trim(), out var e)) return e;
                return null;
            }
        }

        internal static void StoreEpsg(int code)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var nd = (DBDictionary)tr.GetObject(Acad.Db.NamedObjectsDictionaryId, OpenMode.ForWrite);
                string key = AppName + "_EPSG";
                if (nd.Contains(key)) nd.Remove(key);
                var xr = new Xrecord { Data = new ResultBuffer(new TypedValue((int)DxfCode.Text, code.ToString())) };
                nd.SetAt(key, xr);
                tr.AddNewlyCreatedDBObject(xr, true);
                tr.Commit();
            }
        }

        /// <summary>지원 EPSG 인지 (4326 = 위경도 도면)</summary>
        internal static bool Supported(int epsg) => epsg == 4326 || GeoTransform.GetTm(epsg) != null;

        /// <summary>
        /// 타일 이미지 저장 폴더: 저장된 도면이면 "도면폴더\도면이름_타일맵" (도면과 함께 옮기기 쉬움),
        /// 새 도면이면 문서\DaonCAD_타일맵. 임시 폴더는 정리되면 이미지가 사라지므로 쓰지 않는다.
        /// </summary>
        internal static string ImageFolder()
        {
            string dwg = Acad.Doc?.Name ?? "";
            string folder = Path.IsPathRooted(dwg) && File.Exists(dwg)
                ? Path.Combine(Path.GetDirectoryName(dwg), Path.GetFileNameWithoutExtension(dwg) + "_타일맵")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DaonCAD_타일맵");
            Directory.CreateDirectory(folder);
            return folder;
        }

        /// <summary>
        /// 도면 영역(min~max)의 웹타일을 받아 병합 → PNG 저장 → 지리참조 RasterImage 삽입.
        /// url(z, x, y) 로 타일 주소를 만든다. 반환 = 결과 메시지 (실패면 이유).
        /// </summary>
        internal static string FetchInsert(Point2d min, Point2d max, int epsg, int zoom, Func<int, int, int, string> url,
            string layer, string prefix, int maxTiles, out ObjectId imageId)
        {
            imageId = ObjectId.Null;
            var tm = epsg == 4326 ? null : GeoTransform.GetTm(epsg);
            if (epsg != 4326 && tm == null) return $"지원하지 않는 좌표계 EPSG:{epsg} 입니다 (TILEMAPCRS 로 확인).";
            double lonMin, latMin, lonMax, latMax;
            if (tm == null) { lonMin = min.X; lonMax = max.X; latMin = min.Y; latMax = max.Y; }
            else
            {
                var sw = GeoTransform.TmToWgs84(min.X, min.Y, tm);
                var ne = GeoTransform.TmToWgs84(max.X, max.Y, tm);
                lonMin = Math.Min(sw.lon, ne.lon); latMin = Math.Min(sw.lat, ne.lat);
                lonMax = Math.Max(sw.lon, ne.lon); latMax = Math.Max(sw.lat, ne.lat);
            }
            if (lonMin < 120 || lonMax > 135 || latMin < 30 || latMax > 45)
                Acad.Write($"\n[확인] 범위가 한반도 밖입니다 (경도 {lonMin:F3}~{lonMax:F3}, 위도 {latMin:F3}~{latMax:F3}). 좌표계(EPSG:{epsg})가 맞는지 확인하세요.");

            int z = Math.Max(1, Math.Min(20, zoom));
            var t0 = GeoTransform.DegToTile(lonMin, latMax, z);
            var t1 = GeoTransform.DegToTile(lonMax, latMin, z);
            int x0 = Math.Min(t0.x, t1.x), x1 = Math.Max(t0.x, t1.x);
            int y0 = Math.Min(t0.y, t1.y), y1 = Math.Max(t0.y, t1.y);
            int cols = x1 - x0 + 1, rows = y1 - y0 + 1;
            if (cols * rows > maxTiles) return $"요청 타일이 너무 많습니다 ({cols}×{rows}). 줌을 낮추거나 영역을 줄이세요.";

            Acad.Write($"\n타일 {cols}×{rows} 받는 중... (z{z})");
            var tiles = new Dictionary<(int, int), byte[]>();
            int fail = 0;
            string firstError = null;
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    try { tiles[(c, r)] = Http.GetByteArrayAsync(url(z, x0 + c, y0 + r)).GetAwaiter().GetResult(); }
                    catch (Exception ex) { fail++; if (firstError == null) firstError = ex.GetBaseException().Message; }
                }
            if (tiles.Count == 0) return "타일을 받지 못했습니다" + (firstError != null ? $" ({firstError})" : "") + ". 네트워크·주소·인증키를 확인하세요.";

            string png = Path.Combine(ImageFolder(), prefix + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png");
            int w, h;
            using (var merged = Merge(tiles, cols, rows)) { merged.Save(png, ImageFormat.Png); w = merged.Width; h = merged.Height; }

            var nw = GeoTransform.TileToDeg(x0, y0, z);
            var se = GeoTransform.TileToDeg(x1 + 1, y1 + 1, z);
            Point3d tl, br;
            if (tm == null) { tl = new Point3d(nw.lon, nw.lat, 0); br = new Point3d(se.lon, se.lat, 0); }
            else
            {
                var a = GeoTransform.Wgs84ToTm(nw.lon, nw.lat, tm);
                var b = GeoTransform.Wgs84ToTm(se.lon, se.lat, tm);
                tl = new Point3d(a.E, a.N, 0); br = new Point3d(b.E, b.N, 0);
            }
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var dictId = RasterImageDef.GetImageDictionary(Acad.Db);
                if (dictId.IsNull) dictId = RasterImageDef.CreateImageDictionary(Acad.Db);
                var dict = (DBDictionary)tr.GetObject(dictId, OpenMode.ForWrite);
                var def = new RasterImageDef { SourceFileName = png };
                try { def.Load(); } catch (Exception) { }
                var defId = dict.SetAt(Path.GetFileNameWithoutExtension(png), def);
                tr.AddNewlyCreatedDBObject(def, true);
                Acad.EnsureLayer(tr, layer, 7);
                var img = new RasterImage { ImageDefId = defId, ShowImage = true };
                // 아래쪽 왼쪽 원점, 가로·세로 벡터 (위쪽 왼쪽 원점으로 주면 이미지가 뒤집힘)
                img.Orientation = new CoordinateSystem3d(new Point3d(tl.X, br.Y, 0), new Vector3d(br.X - tl.X, 0, 0), new Vector3d(0, tl.Y - br.Y, 0));
                imageId = Acad.Add(tr, img, layer);
                img.AssociateRasterDef(def);
                tr.MoveToBottom(imageId);
                tr.Commit();
            }
            return $"웹타일 이미지 {w}×{h} 삽입 (실패 타일 {fail}) — 파일: {png}";
        }

        private static void MoveToBottom(this Transaction tr, ObjectId id)
        {
            try
            {
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                var dot = (DrawOrderTable)tr.GetObject(space.DrawOrderTableId, OpenMode.ForWrite);
                dot.MoveToBottom(new ObjectIdCollection(new[] { id }));
            }
            catch (Exception) { }
        }

        private static Bitmap Merge(Dictionary<(int, int), byte[]> tiles, int cols, int rows)
        {
            const int tw = 256, th = 256;
            var canvas = new Bitmap(cols * tw, rows * th, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.White);
                foreach (var kv in tiles)
                    try { using (var b = new Bitmap(new MemoryStream(kv.Value))) g.DrawImage(b, kv.Key.Item1 * tw, kv.Key.Item2 * th, tw, th); }
                    catch (Exception) { }
            }
            return canvas;
        }

        /// <summary>현재 공간의 타일맵·미리보기 이미지 (레이어 목록 중)</summary>
        internal static List<ObjectId> Images(Transaction tr, params string[] layers)
        {
            var list = new List<ObjectId>();
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
            foreach (ObjectId id in space)
                if (id.ObjectClass.DxfName == "IMAGE" && tr.GetObject(id, OpenMode.ForRead) is RasterImage ri
                    && layers.Any(l => string.Equals(ri.Layer, l, StringComparison.OrdinalIgnoreCase))) list.Add(id);
            return list;
        }
    }
}

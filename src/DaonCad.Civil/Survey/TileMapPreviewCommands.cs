using System;
using System.IO;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.TileMapPreviewCommands))]

namespace DaonCad.Civil.Survey
{
    /// <summary>
    /// TILEMAPPREV 선택 객체 지도 미리보기.
    /// 선택 객체 범위를 위경도로 바꿔 지도 타일(TILEMAPFETCH 의 지도 종류·좌표계 설정)을 받아
    /// 미리보기 레이어에 표시하고, 확인 후 유지/삭제를 고른다.
    /// </summary>
    public sealed class TileMapPreviewCommands
    {
        private const string PreviewLayer = "DC-GIS-미리보기";

        [CommandMethod("DAONCAD", "TILEMAPPREV", CommandFlags.Modal)]
        public void Preview()
        {
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n지도 미리보기를 볼 객체 선택: " });
            if (sel.Status != PromptStatus.OK) return;

            Extents3d? ext = null;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                foreach (var id in sel.Value.GetObjectIds())
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is Entity e)) continue;
                    try { var ge = e.GeometricExtents; if (ext.HasValue) { var x = ext.Value; x.AddExtents(ge); ext = x; } else ext = ge; }
                    catch (System.Exception) { }
                }
            if (!ext.HasValue) { Acad.Write("\n미리보기 객체의 범위를 구하지 못했습니다."); return; }
            var min = ext.Value.MinPoint; var max = ext.Value.MaxPoint;
            double pad = Math.Max(max.X - min.X, max.Y - min.Y) * 0.1;   // 주변이 조금 보이게
            var pmin = new Point2d(min.X - pad, min.Y - pad); var pmax = new Point2d(max.X + pad, max.Y + pad);

            var fs = SettingsStore.Load<TileMapFetchSettings>("TILEMAPFETCH");
            int epsg = TileMapCore.DrawingEpsg() ?? fs.Epsg;
            int auto = AutoZoom(pmin, pmax);
            var zr = Acad.GetDouble($"줌 레벨 (8~19) <{auto}>: ", auto, false);
            if (zr == null) return;
            int z = Math.Max(1, Math.Min(20, (int)Math.Round(zr.Value)));
            var service = fs.Service;
            if ((service == FetchMap.VWorldBase || service == FetchMap.VWorldSatellite || service == FetchMap.VWorldHybrid) && string.IsNullOrWhiteSpace(fs.VWorldKey)) service = FetchMap.Esri;
            var url = TileMapFetchCommands.UrlMaker(service, fs.VWorldKey, out string name);

            var msg = TileMapCore.FetchInsert(pmin, pmax, epsg, z, url, PreviewLayer, "미리보기_" + name, 2000, out var imgId);
            Acad.Write($"\n[{name}, EPSG:{epsg}] " + msg);
            if (imgId.IsNull) return;

            if (Acad.AskYesNo("\n미리보기를 유지합니까?", false) == true)
            {
                Acad.Write($"\n지도 미리보기 유지 — '{PreviewLayer}' 레이어 (TILEMAPDEL 로 삭제 가능).");
                return;
            }
            string file = null;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var img = (RasterImage)tr.GetObject(imgId, OpenMode.ForWrite);
                var defId = img.ImageDefId;
                img.Erase();
                if (tr.GetObject(defId, OpenMode.ForWrite) is RasterImageDef def)
                {
                    file = def.SourceFileName;
                    var dict = (DBDictionary)tr.GetObject(RasterImageDef.GetImageDictionary(Acad.Db), OpenMode.ForWrite);
                    foreach (DBDictionaryEntry en in dict) if (en.Value == defId) { dict.Remove(en.Key); break; }
                    def.Erase();
                }
                tr.Commit();
            }
            try { if (file != null && File.Exists(file)) File.Delete(file); } catch (System.Exception) { }
            Acad.Write("\n지도 미리보기를 삭제했습니다 (이미지 파일 포함).");
        }

        /// <summary>범위가 약 1000~2000픽셀에 들어오는 줌 (위도 37° 근사)</summary>
        private static int AutoZoom(Point2d min, Point2d max)
        {
            double span = Math.Max(max.X - min.X, max.Y - min.Y);
            if (span <= 0) return 16;
            double mPerPx = span / 1500.0;
            int z = (int)Math.Floor(Math.Log(156543.03392 * Math.Cos(37 * Math.PI / 180) / mPerPx, 2));
            return Math.Max(8, Math.Min(19, z));
        }
    }
}

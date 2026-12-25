using System;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.TileMapFetchCommands))]

namespace DaonCad.Civil.Survey
{
    /// <summary>직접 타일 다운로드 설정.</summary>
    public sealed class TileMapFetchSettings
    {
        [Setting("도면 좌표계(TILEMAPCRS) 우선", "불러오기", Tip = "도면에 EPSG가 저장돼 있으면 아래 값 대신 그것을 쓴다")]
        public bool UseDrawingEpsg { get; set; } = true;

        [Setting("좌표계(EPSG)", "불러오기", Tip = "5186 중부원점(GRS80) · 5185 서부 · 5187 동부 · 5188 동해 · 5179 UTM-K · 4326 위경도")]
        public int Epsg { get; set; } = 5186;

        [Setting("줌 레벨 (17~19 권장)", "불러오기", Tip = "높을수록 선명, 범위가 크면 느림")]
        public int Zoom { get; set; } = 18;

        [Setting("지도 종류", "불러오기", Radio = true, Tip = "자동: TILEMAPSRV 사용자 서비스(XYZ)가 켜져 있으면 그것, 아니면 Esri 위성")]
        public FetchMap Service { get; set; } = FetchMap.Auto;

        [Setting("브이월드 인증키", "브이월드", Tip = "브이월드 오픈API에서 발급. 개인 설정에만 저장됨")]
        public string VWorldKey { get; set; } = "";

        [Setting("결과 레이어", "불러오기", Pick = PickKind.Layer)]
        public string Layer { get; set; } = TileMapCore.TileLayer;
    }

    public enum FetchMap
    {
        [Core.Label("자동(사용자 서비스 또는 Esri 위성)")] Auto,
        [Core.Label("Esri 위성")] Esri,
        [Core.Label("OpenStreetMap")] Osm,
        [Core.Label("브이월드 일반")] VWorldBase,
        [Core.Label("브이월드 위성")] VWorldSatellite,
        [Core.Label("브이월드 하이브리드(라벨)")] VWorldHybrid,
    }

    /// <summary>
    /// 직접 웹타일 다운로드·병합 (TILEMAPFETCH).
    /// 도면 영역(사각·폴리선)을 국내 TM 좌표에서 위경도로 변환해, 지정 줌레벨의 Web Mercator
    /// 타일을 받아 병합한 뒤 지리참조 RasterImage로 삽입한다 (이미지 파일은 도면 옆 "_타일맵" 폴더).
    /// </summary>
    public sealed class TileMapFetchCommands
    {
        [CommandMethod("DAONCAD", "TILEMAPFETCH", CommandFlags.Modal)]
        public void Fetch()
        {
            const string code = "TILEMAPFETCH";
            var s = SettingsStore.Load<TileMapFetchSettings>(code);
            if (SettingsDialog.Show(code, "웹타일 직접 불러오기",
                "도면 영역을 위경도로 변환해 웹타일(Esri·OSM·브이월드·사용자 서비스)을 받아 지리참조 이미지로 삽입합니다.", s,
                    new[] { new DialogAction("go", "불러오기") }, Status(s)) == null) return;
            SettingsStore.Save(code, s);
            Run(s);
        }

        internal static string Status(TileMapFetchSettings s)
        {
            var de = TileMapCore.DrawingEpsg();
            return (de.HasValue ? $"도면 좌표계 EPSG:{de}" : "도면 좌표계 미설정 (TILEMAPCRS)") + " · " +
                   (TileMapEngine.HasActiveCustom ? $"사용자 서비스 '{TileMapEngine.ActiveCustomName}' 켜짐" : "사용자 서비스 꺼짐");
        }

        internal static void Run(TileMapFetchSettings s)
        {
            var kw = Acad.AskKeyword("\n영역 [지정범위(R)/폴리선(P)/현재 화면(V)] <지정범위>: ", new[] { "R", "P", "V" }, "R");
            if (kw == null) return;
            Point2d min, max;
            if (kw == "P")
            {
                var po = new PromptEntityOptions("\n영역을 나타내는 폴리선 선택: ");
                po.SetRejectMessage("\n폴리선을 선택하세요.");
                po.AddAllowedClass(typeof(Polyline), true);
                po.AddAllowedClass(typeof(Polyline3d), true);
                var pr = Acad.Ed.GetEntity(po);
                if (pr.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var ex = ((Entity)tr.GetObject(pr.ObjectId, OpenMode.ForRead)).GeometricExtents;
                    min = new Point2d(ex.MinPoint.X, ex.MinPoint.Y);
                    max = new Point2d(ex.MaxPoint.X, ex.MaxPoint.Y);
                }
            }
            else if (kw == "V")
            {
                if (!ViewBounds(out min, out max)) return;
            }
            else
            {
                var p1 = Acad.GetPoint("영역 첫 모서리: ");
                if (p1 == null) return;
                var cr = Acad.Ed.GetCorner(new PromptCornerOptions("\n대각 모서리: ", p1.Value));
                if (cr.Status != PromptStatus.OK) return;
                var p2 = cr.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                min = new Point2d(Math.Min(p1.Value.X, p2.X), Math.Min(p1.Value.Y, p2.Y));
                max = new Point2d(Math.Max(p1.Value.X, p2.X), Math.Max(p1.Value.Y, p2.Y));
            }

            int epsg = s.UseDrawingEpsg && TileMapCore.DrawingEpsg() is int de ? de : s.Epsg;
            var service = s.Service;
            if (service == FetchMap.Auto && TileMapEngine.HasActiveCustom && TileMapEngine.ActiveCustomKind != TileMapEngine.CustomMapKind.Xyz)
                Acad.Write("\n사용자 서비스가 WMS라 타일로 받을 수 없어 Esri 위성을 씁니다.");
            if ((service == FetchMap.VWorldBase || service == FetchMap.VWorldSatellite || service == FetchMap.VWorldHybrid) && string.IsNullOrWhiteSpace(s.VWorldKey))
            { Acad.Write("\n브이월드 인증키를 설정에 입력하세요."); return; }
            var url = UrlMaker(service, s.VWorldKey, out string name);
            var msg = TileMapCore.FetchInsert(min, max, epsg, s.Zoom, url, string.IsNullOrWhiteSpace(s.Layer) ? TileMapCore.TileLayer : s.Layer, "타일_" + name, 4000, out _);
            Acad.Write($"\n[{name}, EPSG:{epsg}] " + msg);
        }

        /// <summary>현재 화면 범위 (WCS, 비틀림 없는 평면도 기준)</summary>
        internal static bool ViewBounds(out Point2d min, out Point2d max)
        {
            var v = Acad.Ed.GetCurrentView();
            var dcs2wcs = Matrix3d.PlaneToWorld(v.ViewDirection).PreMultiplyBy(Matrix3d.Displacement(v.Target - Point3d.Origin))
                .PreMultiplyBy(Matrix3d.Rotation(-v.ViewTwist, v.ViewDirection, v.Target));
            var pts = new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) }
                .Select(k => new Point3d(v.CenterPoint.X + k.Item1 * v.Width / 2, v.CenterPoint.Y + k.Item2 * v.Height / 2, 0).TransformBy(dcs2wcs)).ToList();
            min = new Point2d(pts.Min(p => p.X), pts.Min(p => p.Y));
            max = new Point2d(pts.Max(p => p.X), pts.Max(p => p.Y));
            return max.X > min.X && max.Y > min.Y;
        }

        internal static Func<int, int, int, string> UrlMaker(FetchMap service, string vkey, out string name)
        {
            string k = (vkey ?? "").Trim();
            switch (service)
            {
                case FetchMap.Osm: name = "OSM"; return (z, x, y) => $"https://tile.openstreetmap.org/{z}/{x}/{y}.png";
                case FetchMap.Esri: name = "Esri위성"; return EsriUrl;
                case FetchMap.VWorldBase: name = "브이월드일반"; return (z, x, y) => $"https://api.vworld.kr/req/wmts/1.0.0/{k}/Base/{z}/{y}/{x}.png";
                case FetchMap.VWorldSatellite: name = "브이월드위성"; return (z, x, y) => $"https://api.vworld.kr/req/wmts/1.0.0/{k}/Satellite/{z}/{y}/{x}.jpeg";
                case FetchMap.VWorldHybrid: name = "브이월드하이브리드"; return (z, x, y) => $"https://api.vworld.kr/req/wmts/1.0.0/{k}/Hybrid/{z}/{y}/{x}.png";
                default:
                    if (TileMapEngine.HasActiveCustom && TileMapEngine.ActiveCustomKind == TileMapEngine.CustomMapKind.Xyz)
                    {
                        name = string.IsNullOrWhiteSpace(TileMapEngine.ActiveCustomName) ? "사용자서비스" : TileMapEngine.ActiveCustomName;
                        return (z, x, y) => TileMapEngine.ApplyTemplate(TileMapEngine.ActiveCustomUrl, TileMapEngine.CustomMapKind.Xyz, z, x, y, TileMapEngine.ActiveCustomKey);
                    }
                    name = "Esri위성"; return EsriUrl;
            }
        }

        private static string EsriUrl(int z, int x, int y) => $"https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}";
    }
}

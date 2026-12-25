using System;
using System.IO;
using DaonCad.Core;

namespace DaonCad.Civil.Survey
{
    /// <summary>타일 배경 지도 공급자 정보 및 URL/월드파일 생성 엔진</summary>
    public static class TileMapEngine
    {
        public enum TileProvider
        {
            VWorld,
            EsriSatellite,
            OpenStreetMap
        }

        public enum MapType
        {
            Base,       // 일반 지도
            Satellite,  // 항공/위성
            Hybrid      // 하이브리드(위성+라벨)
        }

        /// <summary>활성화된 사용자(커스텀) 지도서비스. TILEMAPSRV로 등록·선택하며, 활성이면 타일 URL을 우선 사용한다.</summary>
        // 읽을 때 저장된 TILEMAPSRV 설정을 한 번 불러온다 (새 AutoCAD 세션에서도 '자동'이 사용자 서비스를 쓰도록)
        private static bool _has; private static CustomMapKind _kind; private static string _url, _key, _name;
        public static bool HasActiveCustom { get { EnsureCustomLoading(); return _has; } private set => _has = value; }
        public static CustomMapKind ActiveCustomKind { get { EnsureCustomLoading(); return _kind; } private set => _kind = value; }
        public static string ActiveCustomUrl { get { EnsureCustomLoading(); return _url; } private set => _url = value; }
        public static string ActiveCustomKey { get { EnsureCustomLoading(); return _key; } private set => _key = value; }
        public static string ActiveCustomName { get { EnsureCustomLoading(); return _name; } private set => _name = value; }
        private static bool _customLoaded;

        private static void EnsureCustomLoading()
        {
            if (_customLoaded) return;
            _customLoaded = true;
            try
            {
                var s = SettingsStore.Load<MapServiceSettings>("TILEMAPSRV");
                if (s != null && s.Active && !string.IsNullOrWhiteSpace(s.Url))
                {
                    HasActiveCustom = true;
                    ActiveCustomName = s.Name;
                    ActiveCustomKind = s.Kind;
                    ActiveCustomUrl = s.Url;
                    ActiveCustomKey = s.ApiKey;
                }
            }
            catch { /* 설정이 없으면 무시 */ }
        }

        /// <summary>다온PV 타일엔진이 호출하는 커스텀 상태를 반영 (TILEMAPSRV 저장 직후 즉시 적용용).</summary>
        public static void SetActiveCustom(bool active, MapServiceSettings s)
        {
            _customLoaded = true;
            HasActiveCustom = active && s != null && !string.IsNullOrWhiteSpace(s.Url);
            ActiveCustomKind = s?.Kind ?? CustomMapKind.Xyz;
            ActiveCustomUrl = s?.Url ?? "";
            ActiveCustomKey = s?.ApiKey ?? "";
            ActiveCustomName = s?.Name ?? "";
        }

        public static string GetTileUrl(TileProvider provider, MapType mapType, int z, int x, int y, string apiKey = "")
        {
            EnsureCustomLoading();
            if (HasActiveCustom && ActiveCustomKind == CustomMapKind.Xyz)
                return ApplyTemplate(ActiveCustomUrl, CustomMapKind.Xyz, z, x, y, ActiveCustomKey);
            switch (provider)
            {
                case TileProvider.EsriSatellite:
                    return $"https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}";
                case TileProvider.OpenStreetMap:
                    return $"https://tile.openstreetmap.org/{z}/{x}/{y}.png";
                case TileProvider.VWorld:
                default:
                    string layer = mapType == MapType.Satellite ? "Satellite" : (mapType == MapType.Hybrid ? "Hybrid" : "Base");
                    return $"https://api.vworld.kr/req/wmts/1.0.0/{apiKey}/{layer}/{z}/{y}/{x}.jpeg";
            }
        }

        /// <summary>커스텀 지도서비스 종류</summary>
        public enum CustomMapKind
        {
            [Core.Label("XYZ/TMS (슬라이스 타일)")] Xyz,
            [Core.Label("WMS (Web Map Service)")] Wms,
        }

        /// <summary>
        /// 커스텀 XYZ/WMS URL 템플릿의 토큰을 치환한다.
        ///  · XYZ : {z} {x} {y}  + 키 {key}
        ///  · WMS : {bbox} (minx,miny,maxx,maxy) · {width} {height} + 키 {key}
        /// </summary>
        public static string ApplyTemplate(string template, CustomMapKind kind, int z, int x, int y, string apiKey, string bbox = "0,0,0,0", int width = 256, int height = 256)
        {
            if (string.IsNullOrWhiteSpace(template)) return template;
            string s = template;
            s = s.Replace("{z}", z.ToString()).Replace("{x}", x.ToString()).Replace("{y}", y.ToString()).Replace("{key}", (apiKey ?? ""));
            if (kind == CustomMapKind.Wms)
            {
                s = s.Replace("{bbox}", bbox ?? "0,0,0,0").Replace("{width}", width.ToString()).Replace("{height}", height.ToString());
            }
            return s;
        }

        /// <summary>
        /// ESRI PGW(World File) 6개 매개변수 생성
        /// Line 1: X 픽셀 크기 (m/pixel)
        /// Line 2: Y 회전값 (0)
        /// Line 3: X 회전값 (0)
        /// Line 4: -Y 픽셀 크기 (-m/pixel)
        /// Line 5: 좌측 상단 픽셀 중심 X 좌표
        /// Line 6: 좌측 상단 픽셀 중심 Y 좌표
        /// </summary>
        public static string GeneratePgwContent(double minX, double maxY, double pixelSizeX, double pixelSizeY)
        {
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0:F6}\r\n0.000000\r\n0.000000\r\n-{1:F6}\r\n{2:F6}\r\n{3:F6}\r\n",
                pixelSizeX, pixelSizeY, minX + pixelSizeX / 2.0, maxY - pixelSizeY / 2.0);
        }
    }
}

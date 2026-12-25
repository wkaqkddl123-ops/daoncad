using System;
using System.Collections.Generic;

namespace DaonCad.Civil.Survey
{
    /// <summary>
    /// 도면 좌표계(EPSG) → WGS84 위경도 → Web Mercator(EPSG:3857) 타일 좌표 변환.
    /// 목적: 다온CAD에서 지정한 국내 TM 좌표를 온라인 지도 타일(브이월드/커스텀 WMS·XYZ)의
    ///   위경도·타일 번호로 바꿔 직접 다운로드할 수 있게 한다.
    /// 국내 측지계는 GRS80 타원체 기반 TM 원점(중부·동부·서부·제주)을 지원한다.
    /// </summary>
    public static class GeoTransform
    {
        public sealed class TmParams
        {
            public double A;          // 장반경
            public double E2;         // 2f - f^2
            public double Lat0;       // 원점 위도 (도)
            public double Lon0;       // 원점 경도 (도)
            public double K0;         // 축척계수
            public double FalseE;     // 가산 N
            public double FalseN;     // 가산 E
            public string Name;
        }

        private const double GRS80_A = 6378137.0;
        private const double GRS80_F = 1.0 / 298.257222101;

        /// <summary>국내 TM 원점 파라미터 (EPSG:5174~5182 GRS80).</summary>
        private static readonly Dictionary<int, TmParams> Tm = new Dictionary<int, TmParams>
        {
            // 중부원점(서부 일부에서도 사용)·동부·서부·제주·동해
            { 5174, TmP(38.0, 127.0, 1.0, 200000, 600000, "서부") },
            { 5176, TmP(38.0, 127.0, 1.0, 200000, 400000, "중부(구)") },
            { 5177, TmP(38.0, 127.5, 1.0, 200000, 500000, "중부") },
            { 5178, TmP(38.0, 128.0, 1.0, 200000, 500000, "동부") },
            { 5179, TmP(38.0, 127.5, 0.9996, 1000000, 2000000, "UTM-K") },
            { 5180, TmP(38.0, 125.0, 1.0, 200000, 500000, "서부") },
            { 5181, TmP(38.0, 127.0, 1.0, 200000, 500000, "중부(구2)") },
            { 5182, TmP(36.0, 127.1, 1.0, 200000, 500000, "제주") },
            // 현행 국가기준 (GRS80, 가산 N 600000) — 지적·측량 도면에 가장 많이 쓰임
            { 5185, TmP(38.0, 125.0, 1.0, 200000, 600000, "서부원점(GRS80)") },
            { 5186, TmP(38.0, 127.0, 1.0, 200000, 600000, "중부원점(GRS80)") },
            { 5187, TmP(38.0, 129.0, 1.0, 200000, 600000, "동부원점(GRS80)") },
            { 5188, TmP(38.0, 131.0, 1.0, 200000, 600000, "동해원점(GRS80)") },
        };

        private static TmParams TmP(double lat0, double lon0, double k0, double fe, double fn, string name)
            => new TmParams { A = GRS80_A, E2 = 2 * GRS80_F - GRS80_F * GRS80_F, Lat0 = lat0, Lon0 = lon0, K0 = k0, FalseE = fe, FalseN = fn, Name = name };

        /// <summary>EPSG 코드 → TM 파라미터. 없으면 null.</summary>
        public static TmParams GetTm(int epsg) => Tm.TryGetValue(epsg, out var p) ? p : null;

        private const double DegToRad = Math.PI / 180.0;

        /// <summary>국내 TM(평면) → WGS84 경위도 (라디안). 도면 좌표가 해당 EPSG의 미터 평면좌표라고 가정.</summary>
        public static (double lon, double lat) TmToWgs84(double E, double N, TmParams p)
        {
            double x = E - p.FalseE, y = N - p.FalseN;
            double a = p.A, e2 = p.E2, k0 = p.K0;
            double lat0 = p.Lat0 * DegToRad, lon0 = p.Lon0 * DegToRad;

            double ep2 = e2 / (1 - e2);
            // m = 자오선 호(M(φ)) − M(φ0) 이므로, M(φ0)을 더해 적도 기준 호로 만든다.
            double m = y / k0 + MeridionalArc(a, e2, lat0);
            double e1 = (1 - Math.Sqrt(1 - e2)) / (1 + Math.Sqrt(1 - e2));
            double mu = m / (a * (1 - e2 / 4 - 3 * e2 * e2 / 64 - 5 * e2 * e2 * e2 / 256));
            double phi1 = mu
                + (3 * e1 / 2 - 27 * e1 * e1 * e1 / 32) * Math.Sin(2 * mu)
                + (21 * e1 * e1 / 16 - 55 * e1 * e1 * e1 * e1 / 32) * Math.Sin(4 * mu)
                + (151 * e1 * e1 * e1 / 96) * Math.Sin(6 * mu)
                + (1097 * e1 * e1 * e1 * e1 / 512) * Math.Sin(8 * mu);

            double sinP = Math.Sin(phi1), cosP = Math.Cos(phi1), tanP = Math.Tan(phi1);
            double n = a / Math.Sqrt(1 - e2 * sinP * sinP);
            double t = tanP * tanP, tmp = e2 * cosP * cosP;
            double c = ep2 * cosP * cosP;
            double r = a * (1 - e2) / Math.Pow(1 - e2 * sinP * sinP, 1.5);
            double d = x / (n * k0);

            double phi = phi1 - (n * tanP / r) * (
                  d * d / 2
                - (5 + 3 * t + 10 * c - 4 * c * c - 9 * ep2) * d * d * d * d / 24
                + (61 + 90 * t + 298 * c + 45 * t * t - 252 * ep2 - 3 * c * c) * d * d * d * d * d * d / 720);
            double lam = lon0 + (
                  d
                - (1 + 2 * t + c) * d * d * d / 6
                + (5 - 2 * c + 28 * t - 3 * c * c + 8 * ep2 + 24 * t * t) * d * d * d * d * d / 120
                ) / cosP;

            return (lam, phi);
        }

        /// <summary>WGS84 경위도 → 국내 TM(평면) 좌표.</summary>
        public static (double E, double N) Wgs84ToTm(double lonDeg, double latDeg, TmParams p)
        {
            double lon = lonDeg * DegToRad, lat = latDeg * DegToRad;
            double lat0 = p.Lat0 * DegToRad, lon0 = p.Lon0 * DegToRad;
            double a = p.A, e2 = p.E2, k0 = p.K0;
            double ep2 = e2 / (1 - e2);
            double sinP = Math.Sin(lat), cosP = Math.Cos(lat), tanP = Math.Tan(lat);
            double n = a / Math.Sqrt(1 - e2 * sinP * sinP);
            double t = tanP * tanP, c = ep2 * cosP * cosP;
            double M0 = MeridionalArc(a, e2, lat0), M = MeridionalArc(a, e2, lat);
            double lam = lon - lon0;
            double x = p.FalseE + k0 * n * (lam * cosP + (1 - t + c) * lam * lam * lam * cosP / 6 + (5 - 18 * t + t * t + 72 * c - 58 * ep2) * lam * lam * lam * lam * lam * cosP / 120);
            double y = p.FalseN + k0 * (M - M0 + n * tanP * (lam * lam / 2 + (5 - t + 9 * c + 4 * c * c) * lam * lam * lam * lam / 24 + (61 - 58 * t + t * t + 600 * c - 330 * ep2) * lam * lam * lam * lam * lam * lam / 720));
            return (x, y);
        }

        /// <summary>타원체 자오선 호(적도 기준, φ 라디안).</summary>
        private static double MeridionalArc(double a, double e2, double phi)
        {
            return a * (
                  (1 - e2 / 4 - 3 * e2 * e2 / 64 - 5 * e2 * e2 * e2 / 256) * phi
                - (3 * e2 / 8 + 3 * e2 * e2 / 32 + 45 * e2 * e2 * e2 / 1024) * Math.Sin(2 * phi)
                + (15 * e2 * e2 / 256 + 45 * e2 * e2 * e2 / 1024) * Math.Sin(4 * phi)
                - (35 * e2 * e2 * e2 / 3072) * Math.Sin(6 * phi));
        }

        /// <summary>EPSG:4326 위경도 → Web Mercator(EPSG:3857) 미터.</summary>
        public static (double x, double y) Wgs84ToWebMercator(double lonDeg, double latDeg)
        {
            double lon = lonDeg * DegToRad, lat = latDeg * DegToRad;
            double x = 6378137.0 * lon;
            double y = 6378137.0 * Math.Log(Math.Tan(Math.PI / 4 + lat / 2));
            return (x, y);
        }

        /// <summary>Web Mercator에서 줌 레벨 z의 XYZ 타일 번호. (표준: WGS84 기반)</summary>
        public static (int x, int y) DegToTile(double lonDeg, double latDeg, int z)
        {
            double n = Math.Pow(2, z);
            double xt = (lonDeg + 180.0) / 360.0 * n;
            double latRad = latDeg * DegToRad;
            double yt = (1.0 - Math.Log(Math.Tan(latRad) + 1.0 / Math.Cos(latRad)) / Math.PI) / 2.0 * n;
            return ((int)Math.Floor(xt), (int)Math.Floor(yt));
        }

        /// <summary>특정 타일의 좌상단(북서) 모서리 위경도.</summary>
        public static (double lon, double lat) TileToDeg(int tx, int ty, int z)
        {
            double n = Math.Pow(2, z);
            double lon = tx / n * 360.0 - 180.0;
            double latRad = Math.Atan(Math.Sinh(Math.PI * (1 - 2.0 * ty / n)));
            return (lon, latRad / DegToRad);
        }
    }
}

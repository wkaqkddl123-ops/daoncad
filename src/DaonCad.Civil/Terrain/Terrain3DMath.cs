using System;
using System.Collections.Generic;
using System.Linq;

namespace DaonCad.Civil.Terrain
{
    /// <summary>
    /// 산지 태양광 및 드론 3D 지형 연산 엔진 (순수 수학/기하 로직, 단위 테스트 가능):
    /// 1. 드론 영상 UV 및 3D 메쉬 그리드
    /// 2. 2D 선·폴리선 3D 지형 투영 밀착 (ClampToGround)
    /// 3. 블록 고도(Z값 및 속성 태그) 지반면 자동 주입
    /// 4. 산지관리법 규격 경사도 분석 (SlopeAnalysis)
    /// 5. 3D 지표면 실시간 슬라이스 단면/종횡단 추출 (SurfaceSection)
    /// 6. 부지/블록 격망법 절성토량 계산 (BlockEarthwork)
    /// </summary>
    public static class Terrain3DMath
    {
        // ── 1. 정사영상 경계 & UV 매핑 ────────────────────────────────────

        public sealed class ImageBounds
        {
            public double X0, Y0;       // 좌측 하단(원점)
            public double Udx, Udy;     // 가로 방향 단위 벡터
            public double Vdx, Vdy;     // 세로 방향 단위 벡터
            public double Width, Height; // 가로, 세로 실거리 (m)
            public string FilePath;     // 이미지 파일 경로

            public (double u, double v) UVAt(double x, double y)
            {
                double dx = x - X0, dy = y - Y0;
                double du = dx * Udx + dy * Udy;
                double dv = dx * Vdx + dy * Vdy;
                return (Width > 0 ? du / Width : 0, Height > 0 ? dv / Height : 0);
            }
        }

        // ── 2. 지형 투영 밀착 (ClampToGround) ────────────────────────────

        /// <summary>
        /// 2D 폴리선 정점들을 TIN 지형면에 투영 밀착.
        /// step > 0 이면 선분을 일정 간격으로 분할하여 지형의 굴곡을 완벽히 따라가도록 절점을 삽입한다.
        /// </summary>
        public static List<(double x, double y, double z)> ClampToGround(
            IList<(double x, double y)> pts,
            Tin tin,
            double step = 2.0,
            double offsetZ = 0.0)
        {
            var res = new List<(double x, double y, double z)>();
            if (pts == null || pts.Count == 0 || tin == null) return res;

            for (int i = 0; i < pts.Count; i++)
            {
                var p1 = pts[i];
                double? z1 = tin.ZAt(p1.x, p1.y);
                double curZ1 = (z1 ?? 0.0) + offsetZ;
                if (res.Count == 0 || Math.Abs(res[res.Count - 1].x - p1.x) > 1e-4 || Math.Abs(res[res.Count - 1].y - p1.y) > 1e-4)
                    res.Add((p1.x, p1.y, curZ1));

                if (i < pts.Count - 1)
                {
                    var p2 = pts[i + 1];
                    double dist = Math.Sqrt((p2.x - p1.x) * (p2.x - p1.x) + (p2.y - p1.y) * (p2.y - p1.y));
                    if (step > 0.1 && dist > step)
                    {
                        int n = (int)Math.Floor(dist / step);
                        for (int k = 1; k <= n; k++)
                        {
                            double t = (double)k / (n + 1);
                            double sx = p1.x + (p2.x - p1.x) * t;
                            double sy = p1.y + (p2.y - p1.y) * t;
                            double? sz = tin.ZAt(sx, sy);
                            double curSz = sz.HasValue ? sz.Value + offsetZ : curZ1;
                            res.Add((sx, sy, curSz));
                        }
                    }
                }
            }
            return res;
        }

        // ── 3. 블록 고도 계산 & 속성 포맷 ─────────────────────────────────

        public sealed class BlockElevResult
        {
            public double X, Y;
            public double OldZ;
            public double NewZ;
            public string FormattedText;
            public bool Success;
        }

        public static BlockElevResult EvalBlockElev(
            double x, double y, double oldZ,
            Tin tin,
            double offsetZ = 0.0,
            int decimals = 3,
            string prefix = "EL.")
        {
            if (tin == null) return new BlockElevResult { X = x, Y = y, OldZ = oldZ, NewZ = oldZ, Success = false };
            var z = tin.ZAt(x, y);
            if (!z.HasValue) return new BlockElevResult { X = x, Y = y, OldZ = oldZ, NewZ = oldZ, Success = false };

            double nz = z.Value + offsetZ;
            string num = nz.ToString("F" + Math.Max(0, Math.Min(6, decimals)), System.Globalization.CultureInfo.InvariantCulture);
            string pfx = string.IsNullOrWhiteSpace(prefix) ? "" : (prefix.EndsWith(" ") || prefix.EndsWith("+") || prefix.EndsWith("=") || prefix.EndsWith(":") ? prefix : prefix + " ");
            string txt = $"{pfx}{num}".Trim();
            return new BlockElevResult
            {
                X = x,
                Y = y,
                OldZ = oldZ,
                NewZ = nz,
                FormattedText = txt,
                Success = true
            };
        }

        // ── 4. 산지관리법 규격 경사도 분석 (SlopeAnalysis) ─────────────────

        public sealed class SlopeCell
        {
            public double X, Y;           // 격자 중심 좌표
            public double Size;           // 격자 크기 (m)
            public double SlopeDeg;       // 경사각 (도 °)
            public double SlopePercent;   // 경사율 (%)
            public int Grade;             // 1~5등급
            public int AciColor;          // ACI 색상
        }

        public sealed class SlopeGradeStat
        {
            public int Grade;             // 1~5
            public string Label;          // "10° 이하", "10~15°", "15~20°", "20~25°", "25° 이상"
            public int Count;             // 격자 수
            public double Area;           // 면적 (㎡)
            public double Ratio;          // 면적 비율 (%)
            public int AciColor;          // ACI 색상
        }

        public sealed class SlopeAnalysisResult
        {
            public List<SlopeCell> Cells = new List<SlopeCell>();
            public List<SlopeGradeStat> Stats = new List<SlopeGradeStat>();
            public double TotalArea;
            public double AverageSlopeDeg;
            public double MaxSlopeDeg;
            public double MinSlopeDeg;
        }

        /// <summary>
        /// 산지관리법 산지태양광 기준 경사도 분석:
        /// 10m×10m 표준 격자로 부지 내부의 경사각(도, °)을 분석하고 5구간으로 등급화한다.
        /// </summary>
        public static SlopeAnalysisResult AnalyzeSlopes(
            Tin tin,
            IList<(double x, double y)> boundary,
            double gridSize = 10.0,
            double[] customLimits = null)
        {
            var res = new SlopeAnalysisResult();
            if (tin == null || boundary == null || boundary.Count < 3) return res;

            double[] limits = customLimits ?? new[] { 10.0, 15.0, 20.0, 25.0 };
            // ACI 색상: 10도이하=녹색(3), 10~15=청록(4), 15~20=노랑(2), 20~25=주황(30), 25이상=빨강(1)
            int[] colors = { 3, 4, 2, 30, 1 };
            string[] labels = {
                $"{limits[0]:0.#}° 이하",
                $"{limits[0]:0.#}° ~ {limits[1]:0.#}°",
                $"{limits[1]:0.#}° ~ {limits[2]:0.#}°",
                $"{limits[2]:0.#}° ~ {limits[3]:0.#}°",
                $"{limits[3]:0.#}° 이상"
            };

            double minX = boundary.Min(p => p.x), maxX = boundary.Max(p => p.x);
            double minY = boundary.Min(p => p.y), maxY = boundary.Max(p => p.y);
            double gs = Math.Max(1.0, gridSize);

            double sumSlopeArea = 0.0;
            double cellArea = gs * gs;
            double maxSlope = 0.0, minSlope = double.MaxValue;

            for (double x = minX + gs / 2; x <= maxX; x += gs)
            {
                // 산지관리법 규정: 격자 시점 = 서·북 경계 접선 교점(NW 모서리) → 행을 북쪽 접선(maxY) 기준으로 정렬.
                for (double y = maxY - gs / 2; y >= minY; y -= gs)
                {
                    if (!PointInPolygon(x, y, boundary)) continue;

                    // 중심점 및 4방향 표고 샘플링으로 정밀 법선 계산
                    double d = gs * 0.4;
                    double? zE = tin.ZAt(x + d, y);
                    double? zW = tin.ZAt(x - d, y);
                    double? zN = tin.ZAt(x, y + d);
                    double? zS = tin.ZAt(x, y - d);
                    double? zC = tin.ZAt(x, y);

                    if (!zC.HasValue && !zE.HasValue && !zW.HasValue) continue;

                    double zx = (zE.HasValue && zW.HasValue) ? (zE.Value - zW.Value) / (2 * d)
                              : (zE.HasValue && zC.HasValue) ? (zE.Value - zC.Value) / d
                              : (zC.HasValue && zW.HasValue) ? (zC.Value - zW.Value) / d : 0.0;

                    double zy = (zN.HasValue && zS.HasValue) ? (zN.Value - zS.Value) / (2 * d)
                              : (zN.HasValue && zC.HasValue) ? (zN.Value - zC.Value) / d
                              : (zC.HasValue && zS.HasValue) ? (zC.Value - zS.Value) / d : 0.0;

                    double grad = Math.Sqrt(zx * zx + zy * zy);
                    double deg = Math.Atan(grad) * (180.0 / Math.PI);
                    double pct = grad * 100.0;

                    int grade = 0;
                    if (deg <= limits[0]) grade = 1;
                    else if (deg <= limits[1]) grade = 2;
                    else if (deg <= limits[2]) grade = 3;
                    else if (deg <= limits[3]) grade = 4;
                    else grade = 5;

                    res.Cells.Add(new SlopeCell
                    {
                        X = x,
                        Y = y,
                        Size = gs,
                        SlopeDeg = deg,
                        SlopePercent = pct,
                        Grade = grade,
                        AciColor = colors[grade - 1]
                    });

                    sumSlopeArea += deg * cellArea;
                    res.TotalArea += cellArea;
                    if (deg > maxSlope) maxSlope = deg;
                    if (deg < minSlope) minSlope = deg;
                }
            }

            if (res.Cells.Count > 0)
            {
                res.AverageSlopeDeg = sumSlopeArea / res.TotalArea;
                res.MaxSlopeDeg = maxSlope;
                res.MinSlopeDeg = minSlope;
            }

            for (int g = 1; g <= 5; g++)
            {
                int count = res.Cells.Count(c => c.Grade == g);
                double area = count * cellArea;
                double ratio = res.TotalArea > 0 ? (area / res.TotalArea) * 100.0 : 0.0;
                res.Stats.Add(new SlopeGradeStat
                {
                    Grade = g,
                    Label = labels[g - 1],
                    Count = count,
                    Area = area,
                    Ratio = ratio,
                    AciColor = colors[g - 1]
                });
            }

            return res;
        }

        // ── 4b. 표고분석도 (Elevation Map) ───────────────────────────────

        public sealed class ElevationCell
        {
            public double X, Y, Size;
            public double Elevation;
            public int Band;
            public short AciColor;
        }

        public sealed class ElevationGradeStat
        {
            public int Band;
            public string Label;
            public int Count;
            public double Area;
            public double Ratio;
            public short AciColor;
        }

        public sealed class ElevationAnalysisResult
        {
            public List<ElevationCell> Cells = new List<ElevationCell>();
            public List<ElevationGradeStat> Stats = new List<ElevationGradeStat>();
            public double TotalArea;
            public double MinElevation = double.MaxValue;
            public double MaxElevation = double.MinValue;
            public double AvgElevation;
            public int BandCount;
        }

        /// <summary>
        /// 부지 내부 표고를 등간격 밴드로 색상화한 표고분석도 셀 데이터를 생성한다.
        /// 셀 중심 표고는 TIN 보간(tin.ZAt)으로 구한다.
        /// </summary>
        public static ElevationAnalysisResult AnalyzeElevation(
            Tin tin,
            IList<(double x, double y)> boundary,
            double gridSize = 10.0,
            int bandCount = 10,
            IReadOnlyList<double> customLimits = null)
        {
            var res = new ElevationAnalysisResult { BandCount = bandCount };
            bool custom = customLimits != null && customLimits.Count > 0;
            if (tin == null || boundary == null || boundary.Count < 3) return res;
            if (!custom && bandCount < 1) return res;

            double minX = boundary.Min(p => p.x), maxX = boundary.Max(p => p.x);
            double minY = boundary.Min(p => p.y), maxY = boundary.Max(p => p.y);
            double gs = Math.Max(1.0, gridSize);

            var temp = new List<(double x, double y, double z)>();
            for (double x = minX + gs / 2; x <= maxX; x += gs)
                // 산지관리법 규정: 격자 시점 = 서·북 경계 접선 교점(NW 모서리) → 행을 북쪽 접선(maxY) 기준으로 정렬.
                for (double y = maxY - gs / 2; y >= minY; y -= gs)
                {
                    if (!PointInPolygon(x, y, boundary)) continue;
                    double? z = tin.ZAt(x, y);
                    if (z.HasValue) temp.Add((x, y, z.Value));
                }
            if (temp.Count == 0) return res;

            double zMin = temp.Min(t => t.z), zMax = temp.Max(t => t.z);
            double span = zMax - zMin;
            double cellArea = gs * gs;

            // 표고 밴드 팔레트 (하이소메트릭 틴트 계열, 밴드 수 초과 시 반복)
            short[] Palette = { 9, 3, 4, 2, 30, 1, 5, 6, 40, 3, 4, 2 };
            // 사용자 지정 구간(절대 표고)이 있으면 그대로, 없으면 등간격 밴드
            int effBands = custom ? customLimits.Count + 1 : bandCount;
            res.BandCount = effBands;

            foreach (var c in temp)
            {
                int band;
                if (custom)
                {
                    band = 1;
                    foreach (var lim in customLimits) if (c.z > lim) band++;
                    band = Math.Min(band, effBands);
                }
                else
                {
                    band = Math.Min(effBands, (int)Math.Floor(span <= 0 ? 0 : (c.z - zMin) / span * effBands) + 1);
                    if (band < 1) band = 1;
                }
                res.Cells.Add(new ElevationCell
                {
                    X = c.x, Y = c.y, Size = gs, Elevation = c.z, Band = band,
                    AciColor = Palette[(band - 1) % Palette.Length]
                });
            }

            res.TotalArea = cellArea * res.Cells.Count;
            res.MinElevation = zMin;
            res.MaxElevation = zMax;
            res.AvgElevation = temp.Average(t => t.z);

            for (int b = 1; b <= effBands; b++)
            {
                int count = res.Cells.Count(c => c.Band == b);
                string label;
                if (custom)
                {
                    if (b == 1) label = $"{customLimits[0]:0.#} 이하";
                    else if (b == effBands) label = $"{customLimits[effBands - 2]:0.#} 이상";
                    else label = $"{customLimits[b - 2]:0.#}~{customLimits[b - 1]:0.#} m";
                }
                else
                {
                    double lo = zMin + span * (b - 1) / effBands;
                    double hi = zMin + span * b / effBands;
                    label = span <= 0 ? $"{zMin:0.#} m" : $"{lo:0.#}~{hi:0.#} m";
                }
                res.Stats.Add(new ElevationGradeStat
                {
                    Band = b,
                    Label = label,
                    Count = count,
                    Area = count * cellArea,
                    Ratio = res.TotalArea > 0 ? (count * cellArea) / res.TotalArea * 100.0 : 0.0,
                    AciColor = Palette[(b - 1) % Palette.Length]
                });
            }
            return res;
        }

        // ── 5. 지표면 실시간 슬라이스 단면 (SurfaceSection) ───────────────

        public sealed class ProfilePoint
        {
            public double Station;  // 누가거리 (m)
            public double X, Y;     // 평면 좌표
            public double Elevation;// 지반고 (m)
        }

        public sealed class SectionSliceResult
        {
            public List<ProfilePoint> Points = new List<ProfilePoint>();
            public List<List<ProfilePoint>> Runs = new List<List<ProfilePoint>>();
            public double TotalLength;
            public double MinElev;
            public double MaxElev;
            public double DatumElev;
        }

        /// <summary>
        /// 선·폴리선을 따라 TIN 3D 지표면을 칼로 자르듯 슬라이스하여
        /// 측점(누가거리)과 지반고(Z)의 단면 프로파일 점들을 추출한다.
        /// </summary>
        public static SectionSliceResult SliceSurface(
            Tin tin,
            IList<(double x, double y)> path,
            double sampleStep = 1.0)
        {
            var res = new SectionSliceResult();
            if (tin == null || path == null || path.Count < 2) return res;
            if (double.IsNaN(sampleStep) || double.IsInfinity(sampleStep) || sampleStep <= 0)
                throw new ArgumentException("단면 샘플 간격은 유한한 양수여야 합니다.");

            double curStation = 0.0;
            double step = Math.Max(0.2, sampleStep);
            List<ProfilePoint> run = null;
            int totalSamples = 0;

            for (int i = 0; i < path.Count - 1; i++)
            {
                var p1 = path[i];
                var p2 = path[i + 1];
                double segLen = Math.Sqrt((p2.x - p1.x) * (p2.x - p1.x) + (p2.y - p1.y) * (p2.y - p1.y));
                if (segLen < 1e-6) continue;

                if (double.IsNaN(segLen) || double.IsInfinity(segLen) || segLen / step > 200000 - totalSamples)
                    throw new ArgumentException("절단선 샘플이 20만 개를 넘거나 좌표가 잘못되었습니다.");
                int steps = Math.Max(1, (int)Math.Ceiling(segLen / step));
                totalSamples += steps + 1;
                for (int s = (i == 0 ? 0 : 1); s <= steps; s++)
                {
                    double t = (double)s / steps;
                    double x = p1.x + (p2.x - p1.x) * t;
                    double y = p1.y + (p2.y - p1.y) * t;
                    double sta = curStation + segLen * t;

                    double? z = tin.ZAt(x, y);
                    if (z.HasValue && !double.IsNaN(z.Value) && !double.IsInfinity(z.Value))
                    {
                        if (run == null) { run = new List<ProfilePoint>(); res.Runs.Add(run); }
                        var point = new ProfilePoint { Station = sta, X = x, Y = y, Elevation = z.Value };
                        res.Points.Add(point);
                        run.Add(point);
                    }
                    else run = null;
                }
                curStation += segLen;
            }

            res.TotalLength = curStation;
            if (res.Points.Count > 0)
            {
                res.MinElev = res.Points.Min(p => p.Elevation);
                res.MaxElev = res.Points.Max(p => p.Elevation);
                // 기준선 Datum은 최저고에서 5m 내림한 10단위 반올림
                res.DatumElev = Math.Floor((res.MinElev - 5.0) / 10.0) * 10.0;
            }

            return res;
        }

        // ── 6. 부지/블록 격망법 토공량 계산 (BlockEarthwork) ───────────────

        public enum EarthworkMode
        {
            Flat,       // 평탄 계획고 (일정 EL)
            Average,    // 평균 지반고 기준
            Slope       // 기준점 + 경사면
        }

        public sealed class EarthworkPlan
        {
            public EarthworkMode Mode = EarthworkMode.Flat;
            public double BaseElevation = 100.0;
            public double SlopePercent = 0.0;       // % 경사
            public double SlopeDirectionRad = 0.0;   // 경사 방향 (라디안, 0 = X+ 동쪽)
            public double BaseX, BaseY;

            public double ElevationAt(double x, double y)
            {
                if (Mode == EarthworkMode.Flat || Mode == EarthworkMode.Average) return BaseElevation;
                // 경사면 계획고: 기준점에서의 투영 거리 * tan(경사)
                double dx = x - BaseX, dy = y - BaseY;
                double dist = dx * Math.Cos(SlopeDirectionRad) + dy * Math.Sin(SlopeDirectionRad);
                return BaseElevation + dist * (SlopePercent / 100.0);
            }
        }

        public sealed class EarthworkCell
        {
            public double X, Y;         // 격자 중심
            public double Size;         // 격자 크기
            public double GH;           // 지반고 (m)
            public double FH;           // 계획고 (m)
            public double CutHeight;    // 절토고 = max(0, GH - FH)
            public double FillHeight;   // 성토고 = max(0, FH - GH)
            public double CutVolume;    // 절토량 (㎥)
            public double FillVolume;   // 성토량 (㎥)
        }

        public sealed class EarthworkResult
        {
            public List<EarthworkCell> Cells = new List<EarthworkCell>();
            public double TotalCutVolume;   // 총 절토량 (㎥)
            public double TotalFillVolume;  // 총 성토량 (㎥)
            public double NetVolume;        // 순토공량 (절토 - 성토)
            public double TotalCutArea;     // 절토 면적 (㎡)
            public double TotalFillArea;    // 성토 면적 (㎡)
            public double TotalArea;        // 총 부지 면적 (㎡)
            public double AverageGH;        // 평균 지반고
            public double AverageFH;        // 평균 계획고
        }

        /// <summary>
        /// 부지 외곽선 내부를 격자망(Grid/Prism)으로 분할하여
        /// 지반고(GH)와 계획고(FH)의 차이로 절토량·성토량 토적표를 산출한다.
        /// </summary>
        public static EarthworkResult CalculateBlockEarthwork(
            Tin tin,
            IList<(double x, double y)> boundary,
            EarthworkPlan plan,
            double gridSize = 5.0)
        {
            var res = new EarthworkResult();
            if (tin == null || boundary == null || boundary.Count < 3 || plan == null) return res;

            double minX = boundary.Min(p => p.x), maxX = boundary.Max(p => p.x);
            double minY = boundary.Min(p => p.y), maxY = boundary.Max(p => p.y);
            double gs = Math.Max(1.0, gridSize);
            double cellArea = gs * gs;

            // 평균지반고 모드일 경우 먼저 부지 내 평균 지반고를 계산하여 계획고로 설정
            if (plan.Mode == EarthworkMode.Average)
            {
                var samples = new List<double>();
                for (double x = minX + gs / 2; x <= maxX; x += gs)
                    for (double y = minY + gs / 2; y <= maxY; y += gs)
                        if (PointInPolygon(x, y, boundary))
                        {
                            var z = tin.ZAt(x, y);
                            if (z.HasValue) samples.Add(z.Value);
                        }
                if (samples.Count > 0) plan.BaseElevation = Math.Round(samples.Average(), 3);
            }

            double sumGH = 0.0, sumFH = 0.0;

            for (double x = minX + gs / 2; x <= maxX; x += gs)
            {
                for (double y = minY + gs / 2; y <= maxY; y += gs)
                {
                    if (!PointInPolygon(x, y, boundary)) continue;

                    double? gh = tin.ZAt(x, y);
                    if (!gh.HasValue) continue;

                    double fh = plan.ElevationAt(x, y);
                    double diff = gh.Value - fh;

                    double cutH = diff > 0.001 ? diff : 0.0;
                    double fillH = diff < -0.001 ? -diff : 0.0;

                    double cutV = cutH * cellArea;
                    double fillV = fillH * cellArea;

                    res.Cells.Add(new EarthworkCell
                    {
                        X = x,
                        Y = y,
                        Size = gs,
                        GH = gh.Value,
                        FH = fh,
                        CutHeight = cutH,
                        FillHeight = fillH,
                        CutVolume = cutV,
                        FillVolume = fillV
                    });

                    res.TotalCutVolume += cutV;
                    res.TotalFillVolume += fillV;
                    res.TotalArea += cellArea;
                    if (cutH > 0.001) res.TotalCutArea += cellArea;
                    if (fillH > 0.001) res.TotalFillArea += cellArea;

                    sumGH += gh.Value * cellArea;
                    sumFH += fh * cellArea;
                }
            }

            res.NetVolume = res.TotalCutVolume - res.TotalFillVolume;
            if (res.TotalArea > 0)
            {
                res.AverageGH = sumGH / res.TotalArea;
                res.AverageFH = sumFH / res.TotalArea;
            }

            return res;
        }

        // ── 공통 다각형 내부 판별 ───────────────────────────────────────

        public static bool PointInPolygon(double x, double y, IList<(double x, double y)> poly)
        {
            if (poly == null || poly.Count < 3) return false;
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                double xi = poly[i].x, yi = poly[i].y;
                double xj = poly[j].x, yj = poly[j].y;
                if (((yi > y) != (yj > y)) && (x < (xj - xi) * (y - yi) / (yj - yi) + xi))
                    inside = !inside;
            }
            return inside;
        }
    }
}

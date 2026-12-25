using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DaonCad.Civil.Survey
{
    /// <summary>
    /// 산지관리법 시행규칙 규격 평균경사도 및 표고 분석 엔진
    /// </summary>
    public static class AvgSlopeEngine
    {
        public sealed class SlopeGrade
        {
            public string Name { get; set; } = "";
            public double MinDegree { get; set; }
            public double MaxDegree { get; set; }
            public double AreaM2 { get; set; }
            public double AreaPyeong => AreaM2 * 0.3025;
            public double RatioPercent { get; set; }
            public int TriangleCount { get; set; }
        }

        public sealed class AvgSlopeReportResult
        {
            public double TotalAreaM2 { get; set; }
            public double TotalAreaPyeong => TotalAreaM2 * 0.3025;
            public double WeightedAvgSlopeDeg { get; set; }     // 가중평균경사도 (도, °)
            public double WeightedAvgSlopePercent { get; set; } // 가중평균경사도 (%)
            public double MinSlopeDeg { get; set; }
            public double MaxSlopeDeg { get; set; }

            public double MinElevation { get; set; }
            public double MaxElevation { get; set; }
            public double ElevationDifference => MaxElevation - MinElevation;
            public double AvgElevation { get; set; }

            public List<SlopeGrade> Grades { get; set; } = new List<SlopeGrade>();

            // 산지관리법 허가 심의 지표 (25도 이상 면적 비율)
            public double Over25DegAreaM2 { get; set; }
            public double Over25DegRatioPercent { get; set; }
            public bool IsPermitFeasible => Over25DegRatioPercent <= 40.0; // 조례 통상 30~40% 기준

            // 최신 산지관리법(시행령 별표4 비고) 기준 지표 — 평균경사도 25° + 100㎡분할 40%를 함께 본다.
            public const double PermitAvgLimitDeg = 25.0;          // 평균경사도 기본 상한 (스키장 35°는 별도)
            public const double PermitAvgLimitDegRelief = 27.5;    // 지형여건 불합리 시 위원회 심의 10% 완화
            public bool AvgSlopeWithinLimit => WeightedAvgSlopeDeg <= PermitAvgLimitDeg;
            public bool ReliefEligible => WeightedAvgSlopeDeg > PermitAvgLimitDeg && WeightedAvgSlopeDeg <= PermitAvgLimitDegRelief;

            public const double PermitAreaLimitRatio = 40.0;      // 100㎡ 분할 시 25° 이상 지역 면적 기본 상한(%)
            public const double PermitAreaReliefRatio = 50.0;     // 완화(위원회 심의) 상한(%)
            public bool Over25AreaWithinLimit => Over25DegRatioPercent <= PermitAreaLimitRatio;
            /// <summary>평균경사도(25°)와 100㎡·25° 이상 40% 모두 충족하는 기본 적합.</summary>
            public bool IsFullyFeasible => AvgSlopeWithinLimit && Over25AreaWithinLimit;
            /// <summary>기본 부적합이지만 10% 완화(평균 27.5°·면적 50%) 범위로 위원회 심의 가능한지.</summary>
            public bool IsReliefEligible => !IsFullyFeasible && WeightedAvgSlopeDeg <= PermitAvgLimitDegRelief && Over25DegRatioPercent <= PermitAreaReliefRatio;
        }

        public sealed class TriangleMeshInput
        {
            public (double X, double Y, double Z) P1 { get; set; }
            public (double X, double Y, double Z) P2 { get; set; }
            public (double X, double Y, double Z) P3 { get; set; }

            public double Area2D
            {
                get
                {
                    return Math.Abs((P2.X - P1.X) * (P3.Y - P1.Y) - (P2.Y - P1.Y) * (P3.X - P1.X)) * 0.5;
                }
            }

            public (double SlopePercent, double SlopeDegree) Slope
            {
                get
                {
                    double ux = (P2.Y - P1.Y) * (P3.Z - P1.Z) - (P2.Z - P1.Z) * (P3.Y - P1.Y);
                    double uy = (P2.Z - P1.Z) * (P3.X - P1.X) - (P2.X - P1.X) * (P3.Z - P1.Z);
                    double uz = (P2.X - P1.X) * (P3.Y - P1.Y) - (P2.Y - P1.Y) * (P3.X - P1.X);

                    double h = Math.Sqrt(ux * ux + uy * uy);
                    if (Math.Abs(uz) < 1e-9) return (0.0, 0.0);

                    double slopePct = (h / Math.Abs(uz)) * 100.0;
                    double slopeDeg = Math.Atan(h / Math.Abs(uz)) * (180.0 / Math.PI);
                    return (slopePct, slopeDeg);
                }
            }
        }

        /// <summary>
        /// 산정부·산자락하단부·표고(산자락하단부 기준 산정부 높이)·표고 50% 고도선 산출.
        /// 산자락하단부는 임상도(1/25,000) 기반 임경지가 필요하나 CAD 도면에는 없으므로,
        /// 분석 사면(삼각망 정점)의 최저 표고로 근사한다. 법적 정확도는 임상도 확인이 필요하다.
        /// </summary>
        public sealed class SummitFootResult
        {
            /// <summary>고려한 삼각망 정점 수.</summary>
            public int VertexCount;
            /// <summary>산정부 표고(EL): 사면 최고 정점.</summary>
            public double SummitElevation;
            /// <summary>산정부 평면 좌표(X, Y).</summary>
            public double SummitX, SummitY;
            /// <summary>산자락하단부 표고(EL): 사면 최저 정점(임상도 부재 시 근사).</summary>
            public double FootElevation;
            /// <summary>산자락하단부 평면 좌표(X, Y).</summary>
            public double FootX, FootY;
            /// <summary>표고 = 산자락하단부 기준 산정부 높이.</summary>
            public double Height => SummitElevation - FootElevation;
            /// <summary>표고 50% 고도선(EL): 전용 산지는 이 고도 미만에 위치해야 함(경관보전).</summary>
            public double Elevation50PctLine => FootElevation + Height * 0.5;
            public override string ToString() =>
                $"산정부 EL {SummitElevation:F2}m / 산자락하단부 EL {FootElevation:F2}m / 표고 {Height:F2}m / 표고50%선 EL {Elevation50PctLine:F2}m";
        }

        /// <summary>
        /// 사면 삼각망으로부터 산정부·산자락하단부·표고·표고50% 고도선을 계산한다.
        /// </summary>
        public static SummitFootResult AnalyzeSummitAndFoot(IEnumerable<TriangleMeshInput> triangles)
        {
            var r = new SummitFootResult();
            double maxZ = double.MinValue, minZ = double.MaxValue, maxX = 0, maxY = 0, minX = 0, minY = 0;
            int vc = 0;
            foreach (var tri in triangles)
            {
                if (tri.P1.Z > maxZ) { maxZ = tri.P1.Z; maxX = tri.P1.X; maxY = tri.P1.Y; }
                if (tri.P2.Z > maxZ) { maxZ = tri.P2.Z; maxX = tri.P2.X; maxY = tri.P2.Y; }
                if (tri.P3.Z > maxZ) { maxZ = tri.P3.Z; maxX = tri.P3.X; maxY = tri.P3.Y; }
                if (tri.P1.Z < minZ) { minZ = tri.P1.Z; minX = tri.P1.X; minY = tri.P1.Y; }
                if (tri.P2.Z < minZ) { minZ = tri.P2.Z; minX = tri.P2.X; minY = tri.P2.Y; }
                if (tri.P3.Z < minZ) { minZ = tri.P3.Z; minX = tri.P3.X; minY = tri.P3.Y; }
                vc += 3;
            }
            r.VertexCount = vc;
            r.SummitElevation = vc == 0 ? 0.0 : maxZ;
            r.SummitX = maxX; r.SummitY = maxY;
            r.FootElevation = vc == 0 ? 0.0 : minZ;
            r.FootX = minX; r.FootY = minY;
            return r;
        }

        // ── 암노출도 (Rock Exposure) ────────────────────────────────────────

        public sealed class RockExposureCell
        {
            public ((double x, double y, double z) a, (double x, double y, double z) b, (double x, double y, double z) c) Tri;
            public double Area2D, Area3D, SlopeDeg;
            public int Grade;   // 1~4 (토사/풍화암/연암/경암)
            public short AciColor;
        }

        public sealed class RockGradeStat
        {
            public int Grade;
            public string Name;
            public int Count;
            public double Area2D, Area3D;
            public double Ratio;
            public double AvgSlopeDeg;
            public short AciColor;
        }

        public sealed class RockExposureResult
        {
            public List<RockExposureCell> Cells = new List<RockExposureCell>();
            public List<RockGradeStat> Grades = new List<RockGradeStat>();
            public double TotalArea3D;
        }

        private static double TriArea3D((double x, double y, double z) a, (double x, double y, double z) b, (double x, double y, double z) c)
        {
            double ux = b.x - a.x, uy = b.y - a.y, uz = b.z - a.z;
            double vx = c.x - a.x, vy = c.y - a.y, vz = c.z - a.z;
            double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            return Math.Sqrt(nx * nx + ny * ny + nz * nz) / 2.0;
        }

        /// <summary>
        /// 경사 기반 암종 분류 + (선택) 시추 심도(depth-to-rock) 보정.
        /// depthToRockM가 삼각형 수와 동일한 개수로 주어지고 해당 깊이가 임계(rockDepthThresholdM) 이내면
        /// 저경사에서도 암반 노출(최소 풍화암)로 상향한다(시추로 얕은 암반 확인 시).
        /// </summary>
        public static RockExposureResult AnalyzeRockExposure(
            IEnumerable<TriangleMeshInput> triangles,
            double[] limits = null,
            IReadOnlyList<double> depthToRockM = null,
            double rockDepthThresholdM = 3.0)
        {
            var res = new RockExposureResult();
            double[] L = limits ?? new[] { 20.0, 35.0, 50.0 };
            if (L.Length < 3) return res;
            string[] names = { "토사", "풍화암", "연암", "경암" };
            short[] colors = { 3, 2, 30, 1 };

            var cells = new List<RockExposureCell>();
            int idx = 0;
            foreach (var tri in triangles)
            {
                if (tri.Area2D < 1e-6) { idx++; continue; }
                double a3 = TriArea3D(tri.P1, tri.P2, tri.P3);
                double deg = tri.Slope.SlopeDegree;
                int g = deg <= L[0] ? 1 : (deg <= L[1] ? 2 : (deg <= L[2] ? 3 : 4));
                // 시추 심도 보정: 얕은 암반 확인 시 노출 상향
                if (depthToRockM != null && idx < depthToRockM.Count)
                {
                    double d = depthToRockM[idx];
                    if (d >= 0.0 && d <= rockDepthThresholdM && g == 1) g = 2;
                }
                idx++;
                cells.Add(new RockExposureCell
                {
                    Tri = (tri.P1, tri.P2, tri.P3),
                    Area2D = tri.Area2D, Area3D = a3, SlopeDeg = deg, Grade = g, AciColor = colors[g - 1]
                });
            }
            res.Cells = cells;
            double tot3 = 0.0; foreach (var c in cells) tot3 += c.Area3D;
            res.TotalArea3D = tot3;

            for (int gi = 1; gi <= 4; gi++)
            {
                double a2 = 0, a3 = 0, sw = 0; int cnt = 0;
                foreach (var c in cells)
                    if (c.Grade == gi) { a2 += c.Area2D; a3 += c.Area3D; sw += c.SlopeDeg * c.Area3D; cnt++; }
                res.Grades.Add(new RockGradeStat
                {
                    Grade = gi, Name = names[gi - 1], Count = cnt, Area2D = a2, Area3D = a3,
                    Ratio = tot3 > 0 ? a3 / tot3 * 100.0 : 0.0,
                    AvgSlopeDeg = a3 > 0 ? sw / a3 : 0.0,
                    AciColor = colors[gi - 1]
                });
            }
            return res;
        }

        /// <summary>
        /// 3D 삼각망 목록으로부터 산지관리법 표준 경사도 및 표고 분석을 수행
        /// </summary>
        public static AvgSlopeReportResult Analyze(IEnumerable<TriangleMeshInput> triangles)
        {
            var result = new AvgSlopeReportResult();

            var gradeDefs = new List<(string Name, double Min, double Max)>
            {
                ("5° 미만", 0.0, 5.0),
                ("5° ~ 10° 미만", 5.0, 10.0),
                ("10° ~ 15° 미만", 10.0, 15.0),
                ("15° ~ 20° 미만", 15.0, 20.0),
                ("20° ~ 25° 미만", 20.0, 25.0),
                ("25° 이상", 25.0, 90.0)
            };

            foreach (var def in gradeDefs)
            {
                result.Grades.Add(new SlopeGrade
                {
                    Name = def.Name,
                    MinDegree = def.Min,
                    MaxDegree = def.Max
                });
            }

            double sumArea = 0.0;
            double sumWeightedDeg = 0.0;
            double sumWeightedPct = 0.0;
            double minSlope = double.MaxValue;
            double maxSlope = 0.0;
            double minEl = double.MaxValue;
            double maxEl = double.MinValue;
            double sumElWeighted = 0.0;

            foreach (var tri in triangles)
            {
                double area = tri.Area2D;
                if (area < 1e-6) continue;

                var (slopePct, slopeDeg) = tri.Slope;

                sumArea += area;
                sumWeightedDeg += slopeDeg * area;
                sumWeightedPct += slopePct * area;

                if (slopeDeg < minSlope) minSlope = slopeDeg;
                if (slopeDeg > maxSlope) maxSlope = slopeDeg;

                double zAvg = (tri.P1.Z + tri.P2.Z + tri.P3.Z) / 3.0;
                double zMin = Math.Min(tri.P1.Z, Math.Min(tri.P2.Z, tri.P3.Z));
                double zMax = Math.Max(tri.P1.Z, Math.Max(tri.P2.Z, tri.P3.Z));

                if (zMin < minEl) minEl = zMin;
                if (zMax > maxEl) maxEl = zMax;
                sumElWeighted += zAvg * area;

                // 등급 분류
                foreach (var g in result.Grades)
                {
                    if (slopeDeg >= g.MinDegree && (slopeDeg < g.MaxDegree || (g.MaxDegree >= 90.0 && slopeDeg <= 90.0)))
                    {
                        g.AreaM2 += area;
                        g.TriangleCount++;
                        break;
                    }
                }
            }

            if (sumArea > 0)
            {
                result.TotalAreaM2 = sumArea;
                result.WeightedAvgSlopeDeg = sumWeightedDeg / sumArea;
                result.WeightedAvgSlopePercent = sumWeightedPct / sumArea;
                result.MinSlopeDeg = minSlope == double.MaxValue ? 0.0 : minSlope;
                result.MaxSlopeDeg = maxSlope;
                result.MinElevation = minEl == double.MaxValue ? 0.0 : minEl;
                result.MaxElevation = maxEl == double.MinValue ? 0.0 : maxEl;
                result.AvgElevation = sumElWeighted / sumArea;

                foreach (var g in result.Grades)
                {
                    g.RatioPercent = (g.AreaM2 / sumArea) * 100.0;
                    if (g.MinDegree >= 25.0)
                    {
                        result.Over25DegAreaM2 += g.AreaM2;
                    }
                }

                result.Over25DegRatioPercent = (result.Over25DegAreaM2 / sumArea) * 100.0;
            }

            return result;
        }

        /// <summary>산정부·산자락하단부 근사 고지 문구 (임상도 미지원 안내).</summary>
        public const string SummitFootDisclaimer =
            "※ 산정부·산자락하단부는 산지관리법상 임상도(1/25,000) 기반이나, CAD 도면에 임상도가 없어 사면의 최저 정점(삼각망)으로 근사 산정했습니다. 법적 확정을 위해선 임상도 확인이 필요합니다.";

        public sealed class ZoneSlopeResult
        {
            public string Name;
            public AvgSlopeReportResult Result;
        }

        /// <summary>지구단위계획 등 여러 구역(zone)을 각각 평균경사도·표고로 분석한다.</summary>
        public static List<ZoneSlopeResult> AnalyzeZones(IReadOnlyList<(string name, IList<TriangleMeshInput> tris)> zones)
        {
            var list = new List<ZoneSlopeResult>();
            foreach (var z in zones)
                list.Add(new ZoneSlopeResult { Name = z.name, Result = Analyze(z.tris) });
            return list;
        }

        // ── 시·도 조례별 경사도 완화 기준 (2025.1.7 시행령 개정 반영) ────────────
        // 공용 규정 DB: DaonCad.Core.SlopeReliefCatalog (다온CAD·다온PV 단일 소스). 여기선 위임 래퍼만 둔다.

        /// <summary>시·도 조례별 완화 기준 — DaonCad.Core.SlopeReliefCatalog 위임 래퍼.</summary>
        public static class SlopeReliefCatalog
        {
            public static DaonCad.Core.SlopeReliefRule National => DaonCad.Core.SlopeReliefCatalog.National;
            public static DaonCad.Core.SlopeReliefRule Relief10 => DaonCad.Core.SlopeReliefCatalog.Relief10;
            public static IReadOnlyList<DaonCad.Core.SlopeReliefRule> Regional => DaonCad.Core.SlopeReliefCatalog.Regional;
            public static DaonCad.Core.SlopeReliefRule Find(string region) => DaonCad.Core.SlopeReliefCatalog.Find(region);
            public static IEnumerable<DaonCad.Core.SlopeReliefRule> All => DaonCad.Core.SlopeReliefCatalog.All;
        }

        /// <summary>분석 결과를 시·도 조례별 완화 기준으로 평가해 판정 문자열을 반환한다.</summary>
        public static string EvaluateAgainst(AvgSlopeReportResult r, DaonCad.Core.SlopeReliefRule rule)
            => DaonCad.Core.SlopeReliefJudge.Evaluate(r?.WeightedAvgSlopeDeg ?? 0, r?.Over25DegRatioPercent ?? 0, rule);

        /// <summary>
        /// 평균경사도 조사서를 .xlsx 파일로 직접 생성한다(엑셀 설치·COM 불필요).
        /// </summary>
        public static bool ExportToXlsx(string path, AvgSlopeReportResult result, string projectName = "사업지구", SummitFootResult summitFoot = null)
        {
            var head = new List<string> { "항목", "값" };
            var rows = new List<object[]>();
            rows.Add(new object[] { "프로젝트명", projectName });
            rows.Add(new object[] { "분석일시", DateTime.Now.ToString("yyyy-MM-dd HH:mm") });
            rows.Add(new object[] { "총 대상면적(㎡)", Math.Round(result.TotalAreaM2, 2) });
            rows.Add(new object[] { "총 대상면적(평)", Math.Round(result.TotalAreaPyeong, 2) });
            rows.Add(new object[] { "가중평균경사도(°)", Math.Round(result.WeightedAvgSlopeDeg, 2) });
            rows.Add(new object[] { "가중평균경사도(%)", Math.Round(result.WeightedAvgSlopePercent, 2) });
            rows.Add(new object[] { "최소/최대 경사도(°)", result.MinSlopeDeg.ToString("F2") + " / " + result.MaxSlopeDeg.ToString("F2") });
            rows.Add(new object[] { "25° 이상 급경사지 면적(㎡)", Math.Round(result.Over25DegAreaM2, 2) });
            rows.Add(new object[] { "25° 이상 급경사지 비율(%)", Math.Round(result.Over25DegRatioPercent, 1) });
            rows.Add(new object[] { "인허가 25°이하 40%기준", result.IsPermitFeasible ? "적합 (기준 충족)" : "재검토 요망 (급경사지 초과)" });
            rows.Add(new object[] { "평균경사도 25° 이내", result.AvgSlopeWithinLimit });
            rows.Add(new object[] { "완화 심의 검토 대상 (평균 " + AvgSlopeReportResult.PermitAvgLimitDegRelief.ToString("F1") + "°·면적 " + AvgSlopeReportResult.PermitAreaReliefRatio.ToString("F0") + "%)", result.ReliefEligible });
            rows.Add(new object[] { "100㎡ 분할 25°이상 40% 이내", result.Over25AreaWithinLimit });
            rows.Add(new object[] { "종합 판정 (기본 적합)", result.IsFullyFeasible });
            rows.Add(new object[] { "최저/최고 표고(EL)", result.MinElevation.ToString("F2") + " / " + result.MaxElevation.ToString("F2") });
            rows.Add(new object[] { "표고차(m)", Math.Round(result.ElevationDifference, 2) });
            rows.Add(new object[] { "가중평균 표고(EL)", Math.Round(result.AvgElevation, 2) });
            if (summitFoot != null)
            {
                rows.Add(new object[] { "산정부(EL)", Math.Round(summitFoot.SummitElevation, 2) });
                rows.Add(new object[] { "산자락하단부(EL, 근사)", Math.Round(summitFoot.FootElevation, 2) });
                rows.Add(new object[] { "표고(m)", Math.Round(summitFoot.Height, 2) });
                    rows.Add(new object[] { "표고 50% 고도선(EL)", Math.Round(summitFoot.Elevation50PctLine, 2) });
                rows.Add(new object[] { "근사 고지", SummitFootDisclaimer });
            }
            rows.Add(new object[] { "경사도 등급별 면적", "" });
            foreach (var g in result.Grades)
                rows.Add(new object[] { g.Name, Math.Round(g.AreaM2, 2) + "㎡ (" + g.RatioPercent.ToString("F1") + "%)" });
            try
            {
                DaonCad.Civil.Section.XlsxWriter.Write(path, "평균경사도조사서", head, rows,
                    "산지전용 인허가용 평균경사도 및 표고분석 조사서");
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// 평균경사도조사서 표준양식 엑셀(.xlsx)을 생성한다.
        /// 평균경사도조사서는 산지전용(허가·일시사용) 신청 시 첨부하는 조사서(시행규칙 제10조제2항제1호아목)로,
        /// 별지 서식은 아니며 자격자(산림공학기술자, 산림기사·토목기사·측량및지형공간정보기사 이상 등)가 작성한다.
        /// 표준양식(법령/관공서 템플릿)은 다온CAD 브랜드 스타일을 적용하지 않고 규정 그대로(styled=false)로 쓴다.
        /// </summary>
        public static bool ExportToXlsxStandardForm(string path, AvgSlopeReportResult result, string projectName = "사업지구", SummitFootResult summitFoot = null)
        {
            var header = new List<string> { "항목", "내용" };
            var rows = new List<object[]>();
            rows.Add(new object[] { "사 업 명", projectName });
            rows.Add(new object[] { "작성일시", DateTime.Now.ToString("yyyy-MM-dd HH:mm") });
            rows.Add(new object[] { "산지 소재지", "" });   // 사업지구 지번 입력란
            rows.Add(new object[] { "산지 구분", "" });
            rows.Add(new object[] { "총 대상면적", Math.Round(result.TotalAreaM2, 2) + "㎡ / " + Math.Round(result.TotalAreaPyeong, 2) + "평" });
            rows.Add(new object[] { "측정방법", "지형도(DEM·수치표고) 삼각망 기반 자동측정 (100㎡ 격자 분할)" });
            rows.Add(new object[] { "", "" });
            rows.Add(new object[] { "경사도 등급구분", "면적(㎡) / 구성비(%)" });
            foreach (var g in result.Grades)
                rows.Add(new object[] { g.Name, Math.Round(g.AreaM2, 2) + "㎡ / " + g.RatioPercent.ToString("F1") + "%" });
            rows.Add(new object[] { "합 계", Math.Round(result.TotalAreaM2, 2) + "㎡ / 100.0%" });
            rows.Add(new object[] { "", "" });
            rows.Add(new object[] { "가중평균경사도", result.WeightedAvgSlopeDeg.ToString("F2") + "° / " + result.WeightedAvgSlopePercent.ToString("F2") + "%" });
            rows.Add(new object[] { "평균경사도 25° 이내", result.AvgSlopeWithinLimit });
            rows.Add(new object[] { "100㎡·25°이상 40% 이내", result.Over25AreaWithinLimit });
            rows.Add(new object[] { "종합 판정", result.IsFullyFeasible ? "기준 충족" : (result.IsReliefEligible ? "완화 심의 검토 대상" : "기준 미충족") });
            rows.Add(new object[] { "최저/최고 표고(EL)", result.MinElevation.ToString("F2") + " / " + result.MaxElevation.ToString("F2") + "m" });
            if (summitFoot != null)
            {
                rows.Add(new object[] { "산정부(EL)", Math.Round(summitFoot.SummitElevation, 2) + "m" });
                rows.Add(new object[] { "산자락하단부(EL, 근사)", Math.Round(summitFoot.FootElevation, 2) + "m" });
                rows.Add(new object[] { "표고 50% 고도선(EL)", Math.Round(summitFoot.Elevation50PctLine, 2) + "m" });
            }
            rows.Add(new object[] { "근사 고지", SummitFootDisclaimer });
            rows.Add(new object[] { "조사·작성 자격", "산림공학기술자 또는 산림기사·토목기사·측량및지형공간정보기사 이상(수치지형도 원본 저장장치 포함)" });
            rows.Add(new object[] { "작성자 / 서명", "" });
            try
            {
                DaonCad.Civil.Section.XlsxWriter.Write(path, "평균경사도조사서", header, rows,
                    "평 균 경 사 도 조 사 서\n(산지전용허가·일시사용 신청 첨부 — 시행규칙 제10조제2항제1호아목)\n※ 자격자(산림공학기술자 등) 작성, 기재란은 사업지구 현황에 맞게 작성", styled: false);
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// 산지관리법 규격 관공서 제출용 표준 엑셀/CSV 보고서 문자열 생성
        /// </summary>
        public static string ExportToCsv(AvgSlopeReportResult result, string projectName = "사업지구", SummitFootResult summitFoot = null)
        {
            var sb = new StringBuilder();

            sb.AppendLine($"[산지전용 인허가용 평균경사도 및 표고분석 조사서]");
            sb.AppendLine($"프로젝트명,{projectName}");
            sb.AppendLine($"분석일시,{DateTime.Now:yyyy-MM-dd HH:mm}");
            sb.AppendLine($"총 대상면적,{result.TotalAreaM2:F2} ㎡ ({result.TotalAreaPyeong:F2} 평)");
            sb.AppendLine();

            sb.AppendLine($"[1. 경사도 등급별 분석 결과 (산지관리법 시행규칙 제10조의2)]");
            sb.AppendLine("경사도 구분,면적(㎡),면적(평),구성비(%),삼각형 수");
            foreach (var g in result.Grades)
            {
                sb.AppendLine($"{g.Name},{g.AreaM2:F2},{g.AreaPyeong:F2},{g.RatioPercent:F1}%,{g.TriangleCount}");
            }
            sb.AppendLine($"합계,{result.TotalAreaM2:F2},{result.TotalAreaPyeong:F2},100.0%,-");
            sb.AppendLine();

            sb.AppendLine($"[2. 핵심 인허가 심의 지표]");
            sb.AppendLine($"가중평균경사도,{result.WeightedAvgSlopeDeg:F2}° ({result.WeightedAvgSlopePercent:F2}%)");
            sb.AppendLine($"최소 / 최대 경사도,{result.MinSlopeDeg:F2}° / {result.MaxSlopeDeg:F2}°");
            sb.AppendLine($"25° 이상 급경사지 면적,{result.Over25DegAreaM2:F2} ㎡ ({result.Over25DegRatioPercent:F1}%)");
            sb.AppendLine($"인허가 적합 여부 (25°이하 40%기준),{(result.IsPermitFeasible ? "적합 (기준 충족)" : "재검토 요망 (급경사지 초과)")}");
            sb.AppendLine();

            sb.AppendLine("[2-1. 완화·종합 판정 (시행령 별표4)]");
            sb.AppendLine($"평균경사도 25° 이내,{result.AvgSlopeWithinLimit}");
            sb.AppendLine($"100㎡ 분할 25°이상 40% 이내,{result.Over25AreaWithinLimit}");
            sb.AppendLine($"종합 판정 (기본 적합: 평균25° + 40%),{result.IsFullyFeasible}");
            sb.AppendLine($"완화 심의 검토 대상 (평균{AvgSlopeReportResult.PermitAvgLimitDegRelief:F1}°·면적 {AvgSlopeReportResult.PermitAreaReliefRatio:F0}%),{result.IsReliefEligible}");
            sb.AppendLine();

            sb.AppendLine($"[3. 표고 분석 결과]");
            sb.AppendLine($"최저 표고 (EL),{result.MinElevation:F2} m");
            sb.AppendLine($"최고 표고 (EL),{result.MaxElevation:F2} m");
            sb.AppendLine($"표고차 (H),{result.ElevationDifference:F2} m");
            sb.AppendLine($"가중평균 표고,{result.AvgElevation:F2} m");
            sb.AppendLine();

            if (summitFoot != null)
            {
                sb.AppendLine("[4. 산정부·산자락하단부·표고 분석 (시행규칙 별표1의3)]");
                sb.AppendLine($"산정부 (EL,m),{summitFoot.SummitElevation.ToString("F2", CultureInfo.InvariantCulture)}");
                sb.AppendLine($"산자락하단부 (EL,m, 임상도 부재 → 삼각망 최저 근사),{summitFoot.FootElevation.ToString("F2", CultureInfo.InvariantCulture)}");
                sb.AppendLine($"표고 (산자락하단부 기준 산정부 높이,m),{summitFoot.Height.ToString("F2", CultureInfo.InvariantCulture)}");
                sb.AppendLine($"표고 50% 고도선 (EL,m),{summitFoot.Elevation50PctLine.ToString("F2", CultureInfo.InvariantCulture)}");
                sb.AppendLine();
                sb.AppendLine(SummitFootDisclaimer);
                sb.AppendLine();
            }

            return sb.ToString();
        }
    }
}

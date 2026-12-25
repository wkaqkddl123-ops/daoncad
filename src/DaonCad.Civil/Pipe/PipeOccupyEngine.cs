using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DaonCad.Civil.Pipe
{
    /// <summary>
    /// AutoCAD DQ012 독립 2D 좌표 구조체 (단위 테스트 및 순수 기하 연산용)
    /// </summary>
    public readonly struct Pt2 : IEquatable<Pt2>
    {
        public double X { get; }
        public double Y { get; }

        public Pt2(double x, double y)
        {
            X = x;
            Y = y;
        }

        public static Pt2 operator +(Pt2 a, Pt2 b) => new Pt2(a.X + b.X, a.Y + b.Y);
        public static Pt2 operator -(Pt2 a, Pt2 b) => new Pt2(a.X - b.X, a.Y - b.Y);
        public static Pt2 operator *(Pt2 a, double d) => new Pt2(a.X * d, a.Y * d);
        public static Pt2 operator /(Pt2 a, double d) => new Pt2(a.X / d, a.Y / d);

        public double Length => Math.Sqrt(X * X + Y * Y);

        public Pt2 GetNormal()
        {
            double len = Length;
            return len > 1e-12 ? new Pt2(X / len, Y / len) : new Pt2(0, 0);
        }

        public double DotProduct(Pt2 other) => X * other.X + Y * other.Y;

        public double DistanceTo(Pt2 other)
        {
            double dx = X - other.X;
            double dy = Y - other.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }

        public bool Equals(Pt2 other) => Math.Abs(X - other.X) < 1e-9 && Math.Abs(Y - other.Y) < 1e-9;
        public override bool Equals(object obj) => obj is Pt2 other && Equals(other);
        public override int GetHashCode() => (X, Y).GetHashCode();
        public override string ToString() => $"({X:F3}, {Y:F3})";
    }

    /// <summary>
    /// 지적 필지 입력 정보
    /// </summary>
    public sealed class CadastralInput
    {
        public string ParcelNumber { get; set; } = "";
        public string LandCategory { get; set; } = "전";
        public string OwnerType { get; set; } = "사유지";
        public double DeclaredArea { get; set; }
        public List<Pt2> Boundary { get; set; } = new List<Pt2>();
    }

    /// <summary>
    /// 산출된 필지별 점용 내역
    /// </summary>
    public sealed class OccupyParcel
    {
        public string ParcelNumber { get; set; } = "";
        public string LandCategory { get; set; } = "";
        public string OwnerType { get; set; } = "";
        public double TotalArea { get; set; }
        public double PermArea { get; set; }
        public double TempArea { get; set; }
        public double PermRatio => TotalArea > 0 ? (PermArea / TotalArea) * 100.0 : 0.0;
        public string Remarks { get; set; } = "";
    }

    /// <summary>
    /// 점용구간 전체 산출 결과
    /// </summary>
    public sealed class OccupyResult
    {
        public double PermWidth { get; set; }
        public double TempWidth { get; set; }
        public List<OccupyParcel> Parcels { get; set; } = new List<OccupyParcel>();
        public List<Pt2> PermBufferPolygon { get; set; } = new List<Pt2>();
        public List<Pt2> TempBufferPolygon { get; set; } = new List<Pt2>();

        public double TotalPermArea => Parcels.Sum(p => p.PermArea);
        public double TotalTempArea => Parcels.Sum(p => p.TempArea);
        public double StateLandPermArea => Parcels.Where(p => p.OwnerType == "국유지" || p.OwnerType == "공유지").Sum(p => p.PermArea);
        public double PrivateLandPermArea => Parcels.Where(p => p.OwnerType == "사유지" || p.OwnerType == "법인" || p.OwnerType == "종중").Sum(p => p.PermArea);
    }

    /// <summary>
    /// 관로 영구/일시 점용구간 조서 산출 계산 엔진
    /// </summary>
    public static class PipeOccupyEngine
    {
        /// <summary>
        /// 폴리선 중심선 기준 좌우 버퍼 다각형(폴리곤) 좌표 생성
        /// </summary>
        public static List<Pt2> CreateBufferPolygon(IReadOnlyList<Pt2> centerLine, double totalWidth)
        {
            if (centerLine == null || centerLine.Count < 2) return new List<Pt2>();

            double half = Math.Max(0.1, totalWidth / 2.0);
            var leftSide = new List<Pt2>();
            var rightSide = new List<Pt2>();

            for (int i = 0; i < centerLine.Count; i++)
            {
                Pt2 dir;
                if (i == 0)
                {
                    dir = (centerLine[1] - centerLine[0]).GetNormal();
                }
                else if (i == centerLine.Count - 1)
                {
                    dir = (centerLine[i] - centerLine[i - 1]).GetNormal();
                }
                else
                {
                    var d1 = (centerLine[i] - centerLine[i - 1]).GetNormal();
                    var d2 = (centerLine[i + 1] - centerLine[i]).GetNormal();
                    dir = (d1 + d2).GetNormal();
                    if (dir.Length < 1e-4) dir = d1;
                }

                // 법선 벡터 (좌측 90도 회전)
                var normal = new Pt2(-dir.Y, dir.X);

                leftSide.Add(centerLine[i] + normal * half);
                rightSide.Add(centerLine[i] - normal * half);
            }

            // 시계/반시계 방향으로 폐합 폴리곤 결합
            var result = new List<Pt2>(leftSide);
            rightSide.Reverse();
            result.AddRange(rightSide);
            return result;
        }

        /// <summary>
        /// 다각형 면적 계산 (Shoelace formula)
        /// </summary>
        public static double CalculatePolygonArea(IReadOnlyList<Pt2> polygon)
        {
            if (polygon == null || polygon.Count < 3) return 0.0;
            double area = 0.0;
            for (int i = 0; i < polygon.Count; i++)
            {
                var p1 = polygon[i];
                var p2 = polygon[(i + 1) % polygon.Count];
                area += (p1.X * p2.Y) - (p2.X * p1.Y);
            }
            return Math.Abs(area) * 0.5;
        }

        /// <summary>
        /// 두 다각형의 근사 교차 면적 계산 (격자 샘플링 + 바운딩 박스)
        /// </summary>
        public static double CalculateIntersectArea(IReadOnlyList<Pt2> polyA, IReadOnlyList<Pt2> polyB)
        {
            if (polyA == null || polyA.Count < 3 || polyB == null || polyB.Count < 3) return 0.0;

            double minX = Math.Max(polyA.Min(p => p.X), polyB.Min(p => p.X));
            double maxX = Math.Min(polyA.Max(p => p.X), polyB.Max(p => p.X));
            double minY = Math.Max(polyA.Min(p => p.Y), polyB.Min(p => p.Y));
            double maxY = Math.Min(polyA.Max(p => p.Y), polyB.Max(p => p.Y));

            if (minX >= maxX || minY >= maxY) return 0.0;

            int nx = 60;
            int ny = 60;
            double dx = (maxX - minX) / nx;
            double dy = (maxY - minY) / ny;
            double cellArea = dx * dy;

            int insideCount = 0;
            for (int ix = 0; ix < nx; ix++)
            {
                double x = minX + (ix + 0.5) * dx;
                for (int iy = 0; iy < ny; iy++)
                {
                    double y = minY + (iy + 0.5) * dy;
                    var pt = new Pt2(x, y);
                    if (IsPointInPolygon(pt, polyA) && IsPointInPolygon(pt, polyB))
                    {
                        insideCount++;
                    }
                }
            }

            return insideCount * cellArea;
        }

        /// <summary>
        /// 점의 다각형 내부 포함 판정 (Ray casting)
        /// </summary>
        public static bool IsPointInPolygon(Pt2 pt, IReadOnlyList<Pt2> poly)
        {
            if (poly == null || poly.Count < 3) return false;
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                if (((poly[i].Y > pt.Y) != (poly[j].Y > pt.Y)) &&
                    (pt.X < (poly[j].X - poly[i].X) * (pt.Y - poly[i].Y) / (poly[j].Y - poly[i].Y + 1e-12) + poly[i].X))
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        /// <summary>
        /// 관로 선형과 지적 필지 목록을 교차 분석하여 점용조서 결과 산출
        /// </summary>
        public static OccupyResult AnalyzeOccupy(
            IReadOnlyList<Pt2> pipeLine,
            double permWidth,
            double tempWidth,
            IReadOnlyList<CadastralInput> parcels)
        {
            var result = new OccupyResult
            {
                PermWidth = permWidth,
                TempWidth = tempWidth,
                PermBufferPolygon = CreateBufferPolygon(pipeLine, permWidth),
                TempBufferPolygon = CreateBufferPolygon(pipeLine, tempWidth)
            };

            if (parcels == null || parcels.Count == 0) return result;

            foreach (var parcel in parcels)
            {
                double polyArea = CalculatePolygonArea(parcel.Boundary);
                double totalArea = parcel.DeclaredArea > 0 ? parcel.DeclaredArea : polyArea;

                double permArea = CalculateIntersectArea(result.PermBufferPolygon, parcel.Boundary);
                double tempArea = CalculateIntersectArea(result.TempBufferPolygon, parcel.Boundary);

                if (tempArea < permArea) tempArea = permArea;

                if (permArea > 0.05 || tempArea > 0.05)
                {
                    result.Parcels.Add(new OccupyParcel
                    {
                        ParcelNumber = parcel.ParcelNumber,
                        LandCategory = parcel.LandCategory,
                        OwnerType = parcel.OwnerType,
                        TotalArea = Math.Round(totalArea, 2),
                        PermArea = Math.Round(permArea, 2),
                        TempArea = Math.Round(tempArea, 2),
                        Remarks = parcel.OwnerType == "국유지" ? "국유재산 사용허가" : "토지소유자 보상협의"
                    });
                }
            }

            return result;
        }

        /// <summary>
        /// 엑셀/공문서 호환 CSV 보고서 문자열 생성
        /// </summary>
        public static string GenerateCsvReport(OccupyResult result)
        {
            var sb = new StringBuilder();
            sb.AppendLine("관로 공사 영구 및 일시 점용 편입 조서");
            sb.AppendLine($"영구점용 폭(m),{result.PermWidth},일시점용 폭(m),{result.TempWidth}");
            sb.AppendLine($"총 영구점용 면적(㎡),{result.TotalPermArea:F2},총 일시점용 면적(㎡),{result.TotalTempArea:F2}");
            sb.AppendLine($"국·공유지 영구점용(㎡),{result.StateLandPermArea:F2},사유지 영구점용(㎡),{result.PrivateLandPermArea:F2}");
            sb.AppendLine();
            sb.AppendLine("연번,지번,지목,소유구분,총면적(㎡),영구점용(㎡),일시점용(㎡),편입비율(%),비고");

            int idx = 1;
            foreach (var p in result.Parcels)
            {
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "{0},{1},{2},{3},{4:F2},{5:F2},{6:F2},{7:F1}%,{8}",
                    idx++,
                    p.ParcelNumber,
                    p.LandCategory,
                    p.OwnerType,
                    p.TotalArea,
                    p.PermArea,
                    p.TempArea,
                    p.PermRatio,
                    p.Remarks));
            }

            return sb.ToString();
        }
    }
}

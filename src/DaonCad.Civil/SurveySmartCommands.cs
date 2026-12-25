using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using DaonCad.Core;

namespace DaonCad.Civil
{
    /// <summary>
    /// 스마트 지반 보링 데이터 모델 (SmartCAD 제7부 평면보링 및 ROCKLINE 연계)
    /// </summary>
    public sealed class BoringHoleInfo
    {
        public string HoleNo { get; set; } = "BH-1";
        public double X { get; set; }
        public double Y { get; set; }
        public double GroundEl { get; set; }
        public double SoilDepth { get; set; }        // 토사층 두께 (m)
        public double WeatheredRockDepth { get; set; } // 풍화암 심도 (m)
        public double SoftRockDepth { get; set; }      // 연암 심도 (m)
        public double HardRockDepth { get; set; }      // 경암 심도 (m)

        public double SoilEl => GroundEl - SoilDepth;
        public double WeatheredRockEl => GroundEl - WeatheredRockDepth;
        public double SoftRockEl => GroundEl - SoftRockDepth;
        public double HardRockEl => GroundEl - HardRockDepth;

        public string ToBorLine()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "{0},{1:F3},{2:F3},{3:F2},{4:F2},{5:F2},{6:F2},{7:F2}",
                HoleNo, X, Y, GroundEl, SoilDepth, WeatheredRockDepth, SoftRockDepth, HardRockDepth);
        }

        public static BoringHoleInfo Parse(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return null;
            var parts = line.Split(new[] { ',', '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 4) return null;

            var info = new BoringHoleInfo
            {
                HoleNo = parts[0].Trim(),
                X = double.Parse(parts[1], CultureInfo.InvariantCulture),
                Y = double.Parse(parts[2], CultureInfo.InvariantCulture),
                GroundEl = double.Parse(parts[3], CultureInfo.InvariantCulture)
            };

            if (parts.Length > 4) info.SoilDepth = double.Parse(parts[4], CultureInfo.InvariantCulture);
            if (parts.Length > 5) info.WeatheredRockDepth = double.Parse(parts[5], CultureInfo.InvariantCulture);
            if (parts.Length > 6) info.SoftRockDepth = double.Parse(parts[6], CultureInfo.InvariantCulture);
            if (parts.Length > 7) info.HardRockDepth = double.Parse(parts[7], CultureInfo.InvariantCulture);

            return info;
        }
    }

    /// <summary>
    /// 국토지리정보원 표준 수치지도 레이어 분석기 (SmartCAD 제4부 나. 수치지도 가져오기)
    /// </summary>
    public static class NationalMapLayerClassifier
    {
        public enum ContourType
        {
            Unknown,
            IndexContour,      // 계곡선 (굵은선, 5m 또는 10m 간격)
            IntermediateContour, // 주곡선 (기본선, 1m 또는 2m 간격)
            HalfIntervalContour, // 간곡선
            AuxiliaryContour    // 조곡선
        }

        public static (bool IsContour, ContourType Type, bool IsDepression) Classify(string layerName)
        {
            if (string.IsNullOrWhiteSpace(layerName)) return (false, ContourType.Unknown, false);
            string trimmed = layerName.Trim().ToUpperInvariant();

            // 국토지리정보원 표준 4자리 레이어 코드 (7111 ~ 7124)
            if (trimmed.Contains("7111")) return (true, ContourType.IntermediateContour, false);
            if (trimmed.Contains("7112")) return (true, ContourType.HalfIntervalContour, false);
            if (trimmed.Contains("7113")) return (true, ContourType.AuxiliaryContour, false);
            if (trimmed.Contains("7114")) return (true, ContourType.IndexContour, false);

            // 오목지(Depression) 등고선
            if (trimmed.Contains("7121")) return (true, ContourType.IntermediateContour, true);
            if (trimmed.Contains("7122")) return (true, ContourType.HalfIntervalContour, true);
            if (trimmed.Contains("7123")) return (true, ContourType.AuxiliaryContour, true);
            if (trimmed.Contains("7124")) return (true, ContourType.IndexContour, true);

            // 일반 CAD 레이어 네이밍 규칙
            if (trimmed.Contains("CONTOUR") || trimmed.Contains("등고선"))
            {
                if (trimmed.Contains("INDEX") || trimmed.Contains("계곡선") || trimmed.Contains("10M") || trimmed.Contains("5M"))
                    return (true, ContourType.IndexContour, false);
                return (true, ContourType.IntermediateContour, false);
            }

            return (false, ContourType.Unknown, false);
        }
    }

    /// <summary>
    /// 전자야장 및 원시 측량 데이터 파서 (SmartCAD 제2부 측량자료 관리)
    /// </summary>
    public static class SurveyDataParser
    {
        public sealed class RawSurveyPoint
        {
            public string PointNo { get; set; }
            public double X { get; set; }
            public double Y { get; set; }
            public double Z { get; set; }
            public string Code { get; set; }

            public void Offset(double dx, double dy, double dz)
            {
                X += dx;
                Y += dy;
                Z += dz;
            }
        }

        public static List<RawSurveyPoint> ParseSurveyText(string text)
        {
            var result = new List<RawSurveyPoint>();
            if (string.IsNullOrWhiteSpace(text)) return result;

            using (var reader = new StringReader(text))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (string.IsNullOrEmpty(line) || line.StartsWith("#") || line.StartsWith("//")) continue;

                    var parts = line.Split(new[] { ',', '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 4) continue;

                    if (double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double x) &&
                        double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double y) &&
                        double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
                    {
                        result.Add(new RawSurveyPoint
                        {
                            PointNo = parts[0],
                            X = x,
                            Y = y,
                            Z = z,
                            Code = parts.Length > 4 ? parts[4] : ""
                        });
                    }
                }
            }
            return result;
        }

        public static (double MinX, double MaxX, double MinY, double MaxY, double MinZ, double MaxZ) GetBounds(IEnumerable<RawSurveyPoint> points)
        {
            var pts = points.ToList();
            if (!pts.Any()) return (0, 0, 0, 0, 0, 0);

            return (
                pts.Min(p => p.X), pts.Max(p => p.X),
                pts.Min(p => p.Y), pts.Max(p => p.Y),
                pts.Min(p => p.Z), pts.Max(p => p.Z)
            );
        }
    }

    /// <summary>
    /// 지적도 필지 클립 및 토지조서 생성 엔진 (LANDCLIP 신기능)
    /// </summary>
    public static class LandClipCalculator
    {
        public sealed class LandParcel
        {
            public string Pnu { get; set; }
            public string Jibun { get; set; }
            public string Jimok { get; set; }
            public double TotalArea { get; set; }
            public double IncludedArea { get; set; } // 편입면적
            public string Owner { get; set; }

            public double RemainArea => Math.Max(0, TotalArea - IncludedArea);
        }

        public static LandParcel CreateSampleParcel(string jibun, string jimok, double totalArea, double includedRatio, string owner = "사유")
        {
            double inc = Math.Round(totalArea * Math.Max(0.0, Math.Min(1.0, includedRatio)), 2);
            return new LandParcel
            {
                Pnu = "46830310211" + jibun.Replace("-", "").PadLeft(4, '0'),
                Jibun = jibun,
                Jimok = jimok,
                TotalArea = totalArea,
                IncludedArea = inc,
                Owner = owner
            };
        }
    }
}

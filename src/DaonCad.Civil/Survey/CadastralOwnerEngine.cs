using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace DaonCad.Civil.Survey
{
    /// <summary>
    /// 연속지적도(SHP/DBF) 및 지적 폴리선의 소유구분 자동 판별, 스타일 매핑, 토지조서 생성 엔진
    /// </summary>
    public static class CadastralOwnerEngine
    {
        public sealed class ParcelFeature
        {
            public int Index { get; set; }
            public string Pnu { get; set; } = "";
            public string Jibun { get; set; } = "";
            public string Jimok { get; set; } = "";
            public string OwnerName { get; set; } = "";
            public CadastralOwnerClassifier.OwnerType OwnerType { get; set; }
            public string OwnerTypeName { get; set; } = "";
            public double AreaM2 { get; set; }
            public double AreaPyeong => AreaM2 * 0.3025;
            public List<List<(double X, double Y, double Z)>> Polygons { get; set; } = new List<List<(double X, double Y, double Z)>>();
        }

        public sealed class OwnerTypeSummary
        {
            public CadastralOwnerClassifier.OwnerType Type { get; set; }
            public string TypeName { get; set; } = "";
            public int ParcelCount { get; set; }
            public double TotalAreaM2 { get; set; }
            public double TotalAreaPyeong => TotalAreaM2 * 0.3025;
            public double AreaRatioPercent { get; set; }
            public short ColorIndex { get; set; }
            public string LayerName { get; set; } = "";
        }

        public sealed class CadastralAnalysisResult
        {
            public List<ParcelFeature> Parcels { get; set; } = new List<ParcelFeature>();
            public List<OwnerTypeSummary> Summaries { get; set; } = new List<OwnerTypeSummary>();
            public int TotalParcels => Parcels.Count;
            public double TotalAreaM2 => Parcels.Sum(p => p.AreaM2);
            public double TotalAreaPyeong => TotalAreaM2 * 0.3025;
        }

        /// <summary>
        /// 연속지적도 Shapefile(SHP+DBF) 스트림을 파싱하여 소유구분 판별 및 토지조서 구축
        /// </summary>
        public static CadastralAnalysisResult ParseShapefile(Stream shpStream, Stream dbfStream, Encoding enc = null)
        {
            enc = enc ?? Encoding.GetEncoding(949); // 지자체 연속지적도 표준 인코딩
            var result = new CadastralAnalysisResult();

            var shapes = Shapefile.ReadShp(shpStream);
            var (fields, rows) = Shapefile.ReadDbf(dbfStream, enc);

            int pnuIdx = FindField(fields, "PNU", "고유번호", "필지고유번호");
            int jibunIdx = FindField(fields, "JIBUN", "지번", "JIBUN_NO");
            int jimokIdx = FindField(fields, "JIMOK", "지목", "JMK");
            int ownerIdx = FindField(fields, "OWNER", "소유자", "소유구분", "POSS_SE", "OWN_GBN");
            int areaIdx = FindField(fields, "AREA", "면적", "CAL_AREA");

            int count = Math.Min(shapes.Count, rows.Count);

            for (int i = 0; i < count; i++)
            {
                var shape = shapes[i];
                var row = rows[i];

                string pnu = pnuIdx >= 0 && pnuIdx < row.Length ? row[pnuIdx] : "";
                string jibun = jibunIdx >= 0 && jibunIdx < row.Length ? row[jibunIdx] : "";
                string jimok = jimokIdx >= 0 && jimokIdx < row.Length ? row[jimokIdx] : "";
                string owner = ownerIdx >= 0 && ownerIdx < row.Length ? row[ownerIdx] : "";

                double area = 0.0;
                if (areaIdx >= 0 && areaIdx < row.Length && double.TryParse(row[areaIdx], NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedArea))
                {
                    area = parsedArea;
                }
                else
                {
                    // SHP 기하 도형에서 면적 직접 계산 (Shoelace formula)
                    area = CalculateTotalArea(shape.Parts);
                }

                var (ownerType, ownerTypeName) = CadastralOwnerClassifier.ClassifyOwner(owner);

                var parcel = new ParcelFeature
                {
                    Index = i + 1,
                    Pnu = pnu,
                    Jibun = jibun,
                    Jimok = jimok,
                    OwnerName = owner,
                    OwnerType = ownerType,
                    OwnerTypeName = ownerTypeName,
                    AreaM2 = area,
                    Polygons = shape.Parts
                };

                result.Parcels.Add(parcel);
            }

            // 소유구분별 집계 생성
            result.Summaries = GenerateSummaries(result.Parcels, result.TotalAreaM2);
            return result;
        }

        public static List<OwnerTypeSummary> GenerateSummaries(List<ParcelFeature> parcels, double totalArea)
        {
            var summaries = new List<OwnerTypeSummary>();
            var grouped = parcels.GroupBy(p => p.OwnerType);

            foreach (var g in grouped.OrderBy(x => (int)x.Key))
            {
                var style = CadastralOwnerClassifier.GetStyle(g.Key);
                double groupArea = g.Sum(x => x.AreaM2);
                double ratio = totalArea > 0 ? (groupArea / totalArea * 100.0) : 0.0;

                summaries.Add(new OwnerTypeSummary
                {
                    Type = g.Key,
                    TypeName = g.First().OwnerTypeName,
                    ParcelCount = g.Count(),
                    TotalAreaM2 = groupArea,
                    AreaRatioPercent = ratio,
                    ColorIndex = style.ColorIndex,
                    LayerName = style.LayerName
                });
            }

            return summaries;
        }

        /// <summary>
        /// 토지조서 및 소유구분 집계표를 CSV 문자열로 생성
        /// </summary>
        public static string ExportToCsv(CadastralAnalysisResult result)
        {
            var sb = new StringBuilder();

            // 1. 소유구분별 총괄 집계표
            sb.AppendLine("[지적도 소유구분별 총괄 집계표]");
            sb.AppendLine("구분,레이어,색상번호,필지수,면적(㎡),면적(평),구성비(%)");

            foreach (var s in result.Summaries)
            {
                sb.AppendLine($"{s.TypeName},{s.LayerName},{s.ColorIndex},{s.ParcelCount},{s.TotalAreaM2:F2},{s.TotalAreaPyeong:F2},{s.AreaRatioPercent:F1}%");
            }
            sb.AppendLine($"합계,-,-,{result.TotalParcels},{result.TotalAreaM2:F2},{result.TotalAreaPyeong:F2},100.0%");
            sb.AppendLine();

            // 2. 개별 필지 토지조서
            sb.AppendLine("[개별 필지별 편입 토지조서]");
            sb.AppendLine("연번,PNU,지번,지목,소유구분,소유자(기관),면적(㎡),면적(평)");

            foreach (var p in result.Parcels)
            {
                sb.AppendLine($"{p.Index},{p.Pnu},{p.Jibun},{p.Jimok},{p.OwnerTypeName},{p.OwnerName},{p.AreaM2:F2},{p.AreaPyeong:F2}");
            }

            return sb.ToString();
        }

        private static int FindField(List<string> fields, params string[] candidates)
        {
            for (int i = 0; i < fields.Count; i++)
            {
                string f = fields[i].Trim().ToUpperInvariant();
                foreach (var c in candidates)
                {
                    if (f.Equals(c.ToUpperInvariant(), StringComparison.OrdinalIgnoreCase) || f.Contains(c.ToUpperInvariant()))
                        return i;
                }
            }
            return -1;
        }

        private static double CalculateTotalArea(List<List<(double X, double Y, double Z)>> parts)
        {
            double total = 0.0;
            foreach (var part in parts)
            {
                if (part.Count < 3) continue;
                double a = 0.0;
                for (int i = 0; i < part.Count; i++)
                {
                    var p1 = part[i];
                    var p2 = part[(i + 1) % part.Count];
                    a += (p1.X * p2.Y) - (p2.X * p1.Y);
                }
                total += Math.Abs(a) * 0.5;
            }
            return total;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using DaonCad.Civil.Survey;

namespace DaonCad.Civil.Pipe
{
    /// <summary>
    /// 국토부 지하시설물 및 관망 SHP(선/점) 데이터를 3D 관망 모델로 파싱·구축하는 엔진
    /// </summary>
    public static class PipeShpEngine
    {
        public sealed class Pipe3DFeature
        {
            public string PipeId { get; set; } = "";
            public string FromMh { get; set; } = "";
            public string ToMh { get; set; } = "";
            public double DiameterMm { get; set; } = 300.0;
            public string Material { get; set; } = "DIP";
            public (double X, double Y, double Z) StartPt { get; set; }
            public (double X, double Y, double Z) EndPt { get; set; }
            public double Length => Math.Sqrt(Math.Pow(EndPt.X - StartPt.X, 2) + Math.Pow(EndPt.Y - StartPt.Y, 2) + Math.Pow(EndPt.Z - StartPt.Z, 2));
            public double SlopePercent => Length > 0 ? (EndPt.Z - StartPt.Z) / Length * 100.0 : 0.0;
        }

        public sealed class Manhole3DFeature
        {
            public string MhId { get; set; } = "";
            public (double X, double Y, double Z) Position { get; set; }
            public double GroundEl { get; set; }
            public double InvertEl { get; set; }
            public double Depth => GroundEl - InvertEl;
            public double DiameterMm { get; set; } = 900.0;
        }

        public sealed class PipeImportSummary
        {
            public int TotalPipes { get; set; }
            public double TotalLengthM { get; set; }
            public int TotalManholes { get; set; }
            public Dictionary<string, double> LengthByMaterial { get; set; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, double> LengthByDiameter { get; set; } = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        }

        public sealed class PipeImportResult
        {
            public List<Pipe3DFeature> Pipes { get; set; } = new List<Pipe3DFeature>();
            public List<Manhole3DFeature> Manholes { get; set; } = new List<Manhole3DFeature>();
            public PipeImportSummary Summary { get; set; } = new PipeImportSummary();
            public PipeShpMapper.ShpFieldMapping Mapping { get; set; } = new PipeShpMapper.ShpFieldMapping();
        }

        /// <summary>
        /// 관로 또는 맨홀 Shapefile(SHP+DBF) 스트림을 파싱하여 3D 관망 데이터로 변환
        /// </summary>
        public static PipeImportResult ParseShapefile(Stream shpStream, Stream dbfStream, Encoding enc = null)
        {
            enc = enc ?? Encoding.GetEncoding(949); // 기본 CP949 (한국어 지자체 표준)
            var result = new PipeImportResult();

            var shapes = Shapefile.ReadShp(shpStream);
            var (fields, rows) = Shapefile.ReadDbf(dbfStream, enc);

            result.Mapping = PipeShpMapper.AutoDetectFields(fields);
            var fieldMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < fields.Count; i++) fieldMap[fields[i]] = i;

            int count = Math.Min(shapes.Count, rows.Count);

            for (int i = 0; i < count; i++)
            {
                var shape = shapes[i];
                var row = rows[i];

                var attrDict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int k = 0; k < fields.Count && k < row.Length; k++)
                {
                    attrDict[fields[k]] = row[k];
                }

                if (shape.IsPoint)
                {
                    // 맨홀 객체 파싱
                    if (shape.Parts.Count > 0 && shape.Parts[0].Count > 0)
                    {
                        var pt = shape.Parts[0][0];
                        string mhId = GetVal(attrDict, result.Mapping.MhIdField);
                        if (string.IsNullOrWhiteSpace(mhId)) mhId = $"MH-{i + 1:D4}";

                        double gl = GetNum(attrDict, result.Mapping.GroundElField) ?? pt.Item3;
                        double il = GetNum(attrDict, result.Mapping.InvertElField) ?? (gl - 1.5);

                        result.Manholes.Add(new Manhole3DFeature
                        {
                            MhId = mhId,
                            Position = (pt.Item1, pt.Item2, il),
                            GroundEl = gl,
                            InvertEl = il,
                            DiameterMm = 900.0
                        });
                    }
                }
                else
                {
                    // 관로 선형 파싱 (Polyline / Line)
                    if (shape.Parts.Count > 0 && shape.Parts[0].Count >= 2)
                    {
                        var pts = shape.Parts[0];
                        var pStart = pts[0];
                        var pEnd = pts[pts.Count - 1];

                        string pipeId = GetVal(attrDict, result.Mapping.PipeIdField);
                        if (string.IsNullOrWhiteSpace(pipeId)) pipeId = $"PIPE-{i + 1:D4}";

                        double dia = GetNum(attrDict, result.Mapping.DiameterField) ?? 300.0;
                        string mat = GetVal(attrDict, result.Mapping.MaterialField);
                        if (string.IsNullOrWhiteSpace(mat)) mat = "DIP";

                        double startInv = GetNum(attrDict, result.Mapping.StartInvField) ?? pStart.Item3;
                        double endInv = GetNum(attrDict, result.Mapping.EndInvField) ?? pEnd.Item3;

                        var feature = new Pipe3DFeature
                        {
                            PipeId = pipeId,
                            FromMh = GetVal(attrDict, result.Mapping.FromMhField),
                            ToMh = GetVal(attrDict, result.Mapping.ToMhField),
                            DiameterMm = dia,
                            Material = mat,
                            StartPt = (pStart.Item1, pStart.Item2, startInv),
                            EndPt = (pEnd.Item1, pEnd.Item2, endInv)
                        };

                        result.Pipes.Add(feature);
                    }
                }
            }

            // 요약 집계
            result.Summary.TotalPipes = result.Pipes.Count;
            result.Summary.TotalManholes = result.Manholes.Count;
            result.Summary.TotalLengthM = result.Pipes.Sum(p => p.Length);

            foreach (var p in result.Pipes)
            {
                string matKey = string.IsNullOrWhiteSpace(p.Material) ? "기타" : p.Material;
                result.Summary.LengthByMaterial[matKey] = result.Summary.LengthByMaterial.TryGetValue(matKey, out var len) ? len + p.Length : p.Length;

                string diaKey = $"D{p.DiameterMm:F0}";
                result.Summary.LengthByDiameter[diaKey] = result.Summary.LengthByDiameter.TryGetValue(diaKey, out var dlen) ? dlen + p.Length : p.Length;
            }

            return result;
        }

        /// <summary>관망 연결성 분석 결과.</summary>
        public sealed class ConnectivityReport
        {
            public List<string> IsolatedManholeIds { get; set; } = new List<string>();
            public List<string> UnconnectedPipeIds { get; set; } = new List<string>();
            /// <summary>관로 ID → 개방(연결 안 된) 끝 ("From"/"/""To"/"From/To")</summary>
            public Dictionary<string, string> PipeOpenEnds { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public int ConnectedManholeCount { get; set; }
            public int ConnectedPipeCount { get; set; }
            public int IsolatedManholeCount => IsolatedManholeIds.Count;
            public int UnconnectedPipeCount => UnconnectedPipeIds.Count;
        }

        /// <summary>
        /// 미연결 관로(개방 말단)와 고립 맨홀(연결 관로가 없는 맨홀)을 검출한다.
        /// 끝점 연결 판정: ① 관로의 From/To 맨홀 속성이 실제 맨홀 ID와 일치하거나 ② 끝점이 맨홀 위치와 tolerance 이내(기하 스냅).
        /// </summary>
        public static ConnectivityReport AnalyzeConnectivity(PipeImportResult r, double endpointTolM = 1.0)
        {
            var rep = new ConnectivityReport();
            var mhById = new Dictionary<string, Manhole3DFeature>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in r.Manholes) if (!string.IsNullOrWhiteSpace(m.MhId) && !mhById.ContainsKey(m.MhId)) mhById[m.MhId] = m;

            // ① 관로별 개방 말단 검출 + 맨홀 참조 집계
            var manholeRefCount = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in r.Manholes) manholeRefCount[m.MhId] = 0;

            foreach (var p in r.Pipes)
            {
                bool fromAttr = !string.IsNullOrWhiteSpace(p.FromMh) && mhById.ContainsKey(p.FromMh);
                bool toAttr = !string.IsNullOrWhiteSpace(p.ToMh) && mhById.ContainsKey(p.ToMh);
                bool fromGeo = fromAttr || HasManholeNear(mhById, p.StartPt.X, p.StartPt.Y, endpointTolM);
                bool toGeo = toAttr || HasManholeNear(mhById, p.EndPt.X, p.EndPt.Y, endpointTolM);

                if (fromAttr) manholeRefCount[p.FromMh]++;
                if (toAttr) manholeRefCount[p.ToMh]++;

                if (fromGeo && toGeo) { rep.ConnectedPipeCount++; continue; }
                var openEnds = new List<string>();
                if (!fromGeo) openEnds.Add("From");
                if (!toGeo) openEnds.Add("To");
                rep.UnconnectedPipeIds.Add(p.PipeId);
                rep.PipeOpenEnds[p.PipeId] = string.Join("+", openEnds);
            }

            // ② 맨홀이 관로로부터 연결되었는지 검출 (속성 참조 or 기하 인접)
            foreach (var m in r.Manholes)
            {
                bool attrConnected = manholeRefCount.TryGetValue(m.MhId, out var cnt) && cnt > 0;
                bool geoConnected = PipeEndNearManhole(r.Pipes, m, endpointTolM);
                if (attrConnected || geoConnected) rep.ConnectedManholeCount++;
                else rep.IsolatedManholeIds.Add(m.MhId);
            }
            return rep;
        }

        private static bool HasManholeNear(Dictionary<string, Manhole3DFeature> mhById, double x, double y, double tol)
        {
            foreach (var m in mhById.Values)
                if ((Math.Abs(m.Position.X - x) <= tol) && (Math.Abs(m.Position.Y - y) <= tol)) return true;
            return false;
        }

        private static bool PipeEndNearManhole(IEnumerable<Pipe3DFeature> pipes, Manhole3DFeature mh, double tol)
        {
            foreach (var p in pipes)
            {
                if (Math.Abs(p.StartPt.X - mh.Position.X) <= tol && Math.Abs(p.StartPt.Y - mh.Position.Y) <= tol) return true;
                if (Math.Abs(p.EndPt.X - mh.Position.X) <= tol && Math.Abs(p.EndPt.Y - mh.Position.Y) <= tol) return true;
            }
            return false;
        }

        private static string GetVal(Dictionary<string, string> dict, string key)
        {
            if (string.IsNullOrEmpty(key)) return "";
            return dict.TryGetValue(key, out var v) ? v.Trim() : "";
        }

        private static double? GetNum(Dictionary<string, string> dict, string key)
        {
            string val = GetVal(dict, key);
            if (string.IsNullOrWhiteSpace(val)) return null;
            if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out double n))
                return n;
            return null;
        }
    }
}

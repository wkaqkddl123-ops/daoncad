using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;

namespace DaonCad.Civil.Pipe
{
    /// <summary>관망 3D 가져오기 한 행 (관로 1개)</summary>
    public sealed class PipeRecord
    {
        public int Row;                 // 원본 파일 행 번호 (1부터, 머리글 포함)
        public string PipeId;
        public string StartMh;
        public string EndMh;
        public double StartInvert;
        public double EndInvert;
        public double? DiameterMm;
        public string Material;
        public double? GroundStart;
        public double? GroundEnd;
        public double? SlopePct;        // 파일에 적힌 구배 (없으면 null)
        public double? Flow;
        public double? Velocity;
        public string Handle;           // 선택 열: 도면 객체 핸들

        /// <summary>시점 토피 (지반고 − 관저고 − 관경). 지반고가 없으면 null</summary>
        public double? CoverStart => GroundStart.HasValue ? GroundStart.Value - StartInvert - (DiameterMm ?? 0) / 1000.0 : (double?)null;
        public double? CoverEnd => GroundEnd.HasValue ? GroundEnd.Value - EndInvert - (DiameterMm ?? 0) / 1000.0 : (double?)null;
    }

    /// <summary>가져오기 오류·경고 한 줄</summary>
    public sealed class PipeImportIssue
    {
        public int Row;
        public string PipeId;
        public string Kind;    // 열 누락, ID 누락, 중복 ID, 표고 누락, 숫자 오류, 매칭 실패, 맨홀 표고 불일치 …
        public string Message;
        public bool IsError = true;   // false면 경고(처리는 계속)
        public override string ToString() => $"{Row}\t{PipeId}\t{Kind}\t{Message}";
    }

    /// <summary>맨홀 집계 결과</summary>
    public sealed class ManholeInfo
    {
        public string Id;
        public double? Ground;       // 지반고
        public double Invert;        // 연결 관로 중 최저 관저고
        public double MaxInvert;     // 연결 관로 중 최고 관저고 (단차 확인용)
        public int PipeCount;
        public double? Depth => Ground.HasValue ? Ground.Value - Invert : (double?)null;
        public double Drop => MaxInvert - Invert;
    }

    public sealed class PipeImportResult
    {
        public List<PipeRecord> Pipes = new List<PipeRecord>();
        public List<PipeImportIssue> Issues = new List<PipeImportIssue>();
        public Dictionary<string, ManholeInfo> Manholes = new Dictionary<string, ManholeInfo>(StringComparer.OrdinalIgnoreCase);
        public bool HasFatal;   // 필수 열이 없어 진행 불가
        public int ErrorCount => Issues.Count(i => i.IsError);
    }

    /// <summary>도면의 평면 관로 후보 (명령에서 채워 넘김)</summary>
    public sealed class PipeCandidate
    {
        public string Handle;
        public string XDataPipeId;    // DAONCAD_PIPE XData의 PIPE_ID
        public string LabelText;      // 관로 중앙 근처 문자 (있으면)
        public string Layer;
    }

    /// <summary>
    /// 관망 3D 가져오기 엔진: CSV/Excel 행 → 관로·맨홀 모델 + 오류 목록.
    /// AutoCAD에 의존하지 않으므로 단위 테스트에서 그대로 검증한다.
    /// </summary>
    public static class PipeNetImport
    {
        public const string XDataApp = "DAONCAD_PIPE";

        // 열 이름 별칭 (대소문자·공백·밑줄·괄호 무시)
        private static readonly Dictionary<string, string[]> Aliases = new Dictionary<string, string[]>
        {
            ["PIPE_ID"] = new[] { "PIPEID", "PIPE", "ID", "관로ID", "관로번호", "관번호", "관로" },
            ["START_MH"] = new[] { "STARTMH", "FROMMH", "FROM", "UPMH", "시점맨홀", "상류맨홀", "시점MH", "시작맨홀" },
            ["END_MH"] = new[] { "ENDMH", "TOMH", "TO", "DOWNMH", "종점맨홀", "하류맨홀", "종점MH", "끝맨홀" },
            ["START_INVERT"] = new[] { "STARTINVERT", "STARTINV", "UPINV", "INV1", "시점관저고", "상류관저고", "시작관저고" },
            ["END_INVERT"] = new[] { "ENDINVERT", "ENDINV", "DOWNINV", "INV2", "종점관저고", "하류관저고", "끝관저고" },
            ["DIAMETER_MM"] = new[] { "DIAMETERMM", "DIAMETER", "DIA", "D", "관경", "관경MM" },
            ["MATERIAL"] = new[] { "MATERIAL", "MAT", "관종", "재질" },
            ["GROUND_START"] = new[] { "GROUNDSTART", "GLSTART", "GL1", "시점지반고", "상류지반고" },
            ["GROUND_END"] = new[] { "GROUNDEND", "GLEND", "GL2", "종점지반고", "하류지반고" },
            ["SLOPE_PCT"] = new[] { "SLOPEPCT", "SLOPE", "구배", "구배%", "경사" },
            ["FLOW"] = new[] { "FLOW", "Q", "유량" },
            ["VELOCITY"] = new[] { "VELOCITY", "V", "유속" },
            ["HANDLE"] = new[] { "HANDLE", "핸들" },
        };

        public static readonly string[] Required = { "PIPE_ID", "START_MH", "END_MH", "START_INVERT", "END_INVERT" };

        private static string Norm(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder();
            foreach (var c in s.Trim().TrimStart('\uFEFF'))
                if (!char.IsWhiteSpace(c) && c != '_' && c != '-' && c != '(' && c != ')' && c != '[' && c != ']' && c != '.') sb.Append(char.ToUpperInvariant(c));
            return sb.ToString();
        }

        /// <summary>머리글 → 표준 열 이름별 열 번호. 표준 이름 자체도 인식한다.</summary>
        public static Dictionary<string, int> MapHeader(string[] header)
        {
            var map = new Dictionary<string, int>();
            for (int i = 0; i < header.Length; i++)
            {
                var h = Norm(header[i]);
                if (h.Length == 0) continue;
                foreach (var kv in Aliases)
                {
                    if (map.ContainsKey(kv.Key)) continue;
                    if (h == Norm(kv.Key) || kv.Value.Any(a => Norm(a) == h)) { map[kv.Key] = i; break; }
                }
            }
            return map;
        }

        private static bool TryNum(string s, out double v)
        {
            v = 0;
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Trim().Replace(",", "");
            if (s.StartsWith("EL", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2).TrimStart('=', ' ', '.');
            if (s.EndsWith("%")) s = s.TrimEnd('%');
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
        }

        /// <summary>표 행(첫 행 = 머리글, '#' 주석·빈 행은 건너뜀)을 관로 모델로 해석</summary>
        public static PipeImportResult Parse(IList<string[]> rows)
        {
            var res = new PipeImportResult();
            int headerIdx = -1;
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (r == null || r.All(string.IsNullOrWhiteSpace)) continue;
                if ((r[0] ?? "").TrimStart('\uFEFF').TrimStart().StartsWith("#")) continue;
                headerIdx = i; break;
            }
            if (headerIdx < 0)
            {
                res.HasFatal = true;
                res.Issues.Add(new PipeImportIssue { Row = 0, Kind = "빈 파일", Message = "머리글 행을 찾지 못했습니다." });
                return res;
            }

            var map = MapHeader(rows[headerIdx]);
            var missing = Required.Where(k => !map.ContainsKey(k)).ToList();
            if (missing.Count > 0)
            {
                res.HasFatal = true;
                res.Issues.Add(new PipeImportIssue { Row = headerIdx + 1, Kind = "열 누락", Message = "필수 열이 없습니다: " + string.Join(", ", missing) });
                return res;
            }

            string Cell(string[] r, string key) => map.TryGetValue(key, out var c) && c < r.Length ? (r[c] ?? "").Trim() : "";
            double? Opt(string[] r, string key, int rowNo, string id)
            {
                var s = Cell(r, key);
                if (s.Length == 0) return null;
                if (TryNum(s, out var v)) return v;
                res.Issues.Add(new PipeImportIssue { Row = rowNo, PipeId = id, Kind = "숫자 오류", Message = key + " 값 '" + s + "'를 숫자로 읽지 못해 비워 둡니다.", IsError = false });
                return null;
            }

            var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = headerIdx + 1; i < rows.Count; i++)
            {
                var r = rows[i];
                int rowNo = i + 1;
                if (r == null || r.All(string.IsNullOrWhiteSpace)) continue;
                if ((r[0] ?? "").TrimStart().StartsWith("#")) continue;

                var id = Cell(r, "PIPE_ID");
                if (id.Length == 0) { res.Issues.Add(new PipeImportIssue { Row = rowNo, Kind = "ID 누락", Message = "PIPE_ID가 비어 있습니다." }); continue; }
                if (seen.TryGetValue(id, out var firstRow)) { res.Issues.Add(new PipeImportIssue { Row = rowNo, PipeId = id, Kind = "중복 ID", Message = firstRow + "행과 PIPE_ID가 같습니다. 이 행은 건너뜁니다." }); continue; }

                var sMh = Cell(r, "START_MH"); var eMh = Cell(r, "END_MH");
                if (sMh.Length == 0 || eMh.Length == 0) { res.Issues.Add(new PipeImportIssue { Row = rowNo, PipeId = id, Kind = "맨홀 누락", Message = "START_MH/END_MH가 비어 있습니다." }); continue; }
                if (string.Equals(sMh, eMh, StringComparison.OrdinalIgnoreCase)) { res.Issues.Add(new PipeImportIssue { Row = rowNo, PipeId = id, Kind = "맨홀 오류", Message = "시점과 종점 맨홀이 같습니다: " + sMh }); continue; }

                var sInvS = Cell(r, "START_INVERT"); var eInvS = Cell(r, "END_INVERT");
                if (!TryNum(sInvS, out var sInv) || !TryNum(eInvS, out var eInv))
                {
                    res.Issues.Add(new PipeImportIssue { Row = rowNo, PipeId = id, Kind = "표고 누락", Message = "시점/종점 관저고를 숫자로 읽지 못했습니다 ('" + sInvS + "', '" + eInvS + "')." });
                    continue;
                }

                seen[id] = rowNo;
                var p = new PipeRecord
                {
                    Row = rowNo, PipeId = id, StartMh = sMh, EndMh = eMh, StartInvert = sInv, EndInvert = eInv,
                    DiameterMm = Opt(r, "DIAMETER_MM", rowNo, id), Material = Cell(r, "MATERIAL"),
                    GroundStart = Opt(r, "GROUND_START", rowNo, id), GroundEnd = Opt(r, "GROUND_END", rowNo, id),
                    SlopePct = Opt(r, "SLOPE_PCT", rowNo, id), Flow = Opt(r, "FLOW", rowNo, id), Velocity = Opt(r, "VELOCITY", rowNo, id),
                    Handle = Cell(r, "HANDLE"),
                };
                if (p.DiameterMm.HasValue && (p.DiameterMm <= 0 || p.DiameterMm > 10000))
                {
                    res.Issues.Add(new PipeImportIssue { Row = rowNo, PipeId = id, Kind = "관경 오류", Message = "관경 " + p.DiameterMm + "mm는 범위(0~10000)를 벗어나 비워 둡니다.", IsError = false });
                    p.DiameterMm = null;
                }
                if (p.CoverStart < 0 || p.CoverEnd < 0)
                    res.Issues.Add(new PipeImportIssue { Row = rowNo, PipeId = id, Kind = "토피 부족", Message = "관 상단이 지반고보다 높습니다 (지반고·관저고·관경 확인).", IsError = false });
                res.Pipes.Add(p);
            }

            BuildManholes(res);
            return res;
        }

        /// <summary>관로 끝점 정보로 맨홀 지반고·최저 관저고·깊이 집계</summary>
        private static void BuildManholes(PipeImportResult res)
        {
            void Touch(string id, double inv, double? gl, PipeRecord p)
            {
                if (!res.Manholes.TryGetValue(id, out var m)) res.Manholes[id] = m = new ManholeInfo { Id = id, Invert = inv, MaxInvert = inv };
                m.Invert = Math.Min(m.Invert, inv);
                m.MaxInvert = Math.Max(m.MaxInvert, inv);
                m.PipeCount++;
                if (gl.HasValue)
                {
                    if (m.Ground.HasValue && Math.Abs(m.Ground.Value - gl.Value) > 0.005)
                        res.Issues.Add(new PipeImportIssue { Row = p.Row, PipeId = p.PipeId, Kind = "맨홀 지반고 불일치", Message = id + " 지반고가 " + m.Ground.Value.ToString("0.###", CultureInfo.InvariantCulture) + " / " + gl.Value.ToString("0.###", CultureInfo.InvariantCulture) + "로 다릅니다. 먼저 읽은 값을 씁니다.", IsError = false });
                    else if (!m.Ground.HasValue) m.Ground = gl;
                }
            }
            foreach (var p in res.Pipes)
            {
                Touch(p.StartMh, p.StartInvert, p.GroundStart, p);
                Touch(p.EndMh, p.EndInvert, p.GroundEnd, p);
            }
        }

        /// <summary>평면 길이로 구배(%) 계산. 하류로 내려가면 양수.</summary>
        public static double SlopePct(double startInvert, double endInvert, double planLength) =>
            planLength <= 1e-9 ? 0 : (startInvert - endInvert) / planLength * 100.0;

        /// <summary>
        /// 관로 레코드와 도면 후보 매칭. 우선순위: XData PIPE_ID → HANDLE 열 → PIPE_ID가 핸들과 같음 → 중앙 라벨 문자.
        /// 반환: PIPE_ID → 후보 Handle. 매칭 실패·후보 중복 사용은 Issues에 추가.
        /// </summary>
        public static Dictionary<string, string> Match(PipeImportResult res, IList<PipeCandidate> candidates)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var used = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // handle → pipeId
            ILookup<string, PipeCandidate> byX = candidates.Where(c => !string.IsNullOrWhiteSpace(c.XDataPipeId)).ToLookup(c => c.XDataPipeId.Trim(), StringComparer.OrdinalIgnoreCase);
            ILookup<string, PipeCandidate> byLabel = candidates.Where(c => !string.IsNullOrWhiteSpace(c.LabelText)).ToLookup(c => c.LabelText.Trim(), StringComparer.OrdinalIgnoreCase);
            var byHandle = candidates.Where(c => !string.IsNullOrEmpty(c.Handle)).GroupBy(c => c.Handle, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            foreach (var p in res.Pipes)
            {
                PipeCandidate hit = null; string how = null;
                if (byX.Contains(p.PipeId)) { var list = byX[p.PipeId].ToList(); hit = list[0]; how = "XData"; if (list.Count > 1) Warn(res, p, "후보 중복", "XData PIPE_ID가 같은 관로가 " + list.Count + "개입니다. 첫 번째를 사용합니다."); }
                else if (!string.IsNullOrEmpty(p.Handle) && byHandle.TryGetValue(p.Handle, out var hc)) { hit = hc; how = "HANDLE"; }
                else if (byHandle.TryGetValue(p.PipeId, out var hc2)) { hit = hc2; how = "핸들=ID"; }
                else if (byLabel.Contains(p.PipeId)) { var list = byLabel[p.PipeId].ToList(); hit = list[0]; how = "라벨"; if (list.Count > 1) Warn(res, p, "후보 중복", "같은 라벨 문자 옆 관로가 " + list.Count + "개입니다. 첫 번째를 사용합니다."); }

                if (hit == null)
                {
                    res.Issues.Add(new PipeImportIssue { Row = p.Row, PipeId = p.PipeId, Kind = "매칭 실패", Message = "도면에서 같은 PIPE_ID(XData/핸들/라벨)의 관로를 찾지 못했습니다." });
                    continue;
                }
                if (used.TryGetValue(hit.Handle, out var other))
                {
                    res.Issues.Add(new PipeImportIssue { Row = p.Row, PipeId = p.PipeId, Kind = "매칭 충돌", Message = "관로 " + other + "와 같은 도면 객체(" + hit.Handle + ")에 매칭되어 건너뜁니다 (" + how + ")." });
                    continue;
                }
                used[hit.Handle] = p.PipeId;
                result[p.PipeId] = hit.Handle;
            }
            return result;
        }

        private static void Warn(PipeImportResult res, PipeRecord p, string kind, string msg) =>
            res.Issues.Add(new PipeImportIssue { Row = p.Row, PipeId = p.PipeId, Kind = kind, Message = msg, IsError = false });

        /// <summary>관경별 ACI 색상 (소구경 → 대구경: 초록·청록·파랑·자홍·빨강)</summary>
        public static short ColorFor(double? diameterMm)
        {
            if (!diameterMm.HasValue) return 8;          // 관경 없음: 회색
            var d = diameterMm.Value;
            if (d < 300) return 3;
            if (d < 500) return 4;
            if (d < 800) return 5;
            if (d < 1200) return 6;
            return 1;
        }

        /// <summary>관경별 선가중치 (1/100 mm 단위, AutoCAD LineWeight 값과 같음)</summary>
        public static int LineWeightFor(double? diameterMm)
        {
            if (!diameterMm.HasValue) return 25;
            var d = diameterMm.Value;
            if (d < 300) return 30;
            if (d < 500) return 40;
            if (d < 800) return 50;
            if (d < 1200) return 70;
            return 100;
        }

        /// <summary>관로 라벨: "D600 흄관 L=25.00 S=0.500%"</summary>
        public static string PipeLabel(PipeRecord p, double planLength)
        {
            var sb = new StringBuilder();
            if (p.DiameterMm.HasValue) sb.Append("D").Append(p.DiameterMm.Value.ToString("0", CultureInfo.InvariantCulture)).Append(' ');
            if (!string.IsNullOrWhiteSpace(p.Material)) sb.Append(p.Material.Trim()).Append(' ');
            sb.Append("L=").Append(planLength.ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(" S=").Append(SlopePct(p.StartInvert, p.EndInvert, planLength).ToString("0.000", CultureInfo.InvariantCulture)).Append('%');
            return sb.ToString();
        }

        /// <summary>맨홀 라벨 줄들</summary>
        public static string[] ManholeLabel(ManholeInfo m)
        {
            var lines = new List<string> { m.Id };
            if (m.Ground.HasValue) lines.Add("GL=" + m.Ground.Value.ToString("0.000", CultureInfo.InvariantCulture));
            lines.Add("IL=" + m.Invert.ToString("0.000", CultureInfo.InvariantCulture));
            if (m.Depth.HasValue) lines.Add("H=" + m.Depth.Value.ToString("0.00", CultureInfo.InvariantCulture));
            return lines.ToArray();
        }

        /// <summary>파일에 적힌 구배와 관저고·평면길이로 계산한 구배가 0.05%p 넘게 다르면 경고</summary>
        public static void CheckSlope(PipeImportResult res, PipeRecord p, double planLength)
        {
            if (!p.SlopePct.HasValue || planLength <= 1e-6) return;
            var calc = SlopePct(p.StartInvert, p.EndInvert, planLength);
            if (Math.Abs(calc - p.SlopePct.Value) > 0.05)
                Warn(res, p, "구배 불일치", "파일 구배 " + p.SlopePct.Value.ToString("0.###", CultureInfo.InvariantCulture) + "% / 계산 구배 " + calc.ToString("0.###", CultureInfo.InvariantCulture) + "% (평면길이 " + planLength.ToString("0.00", CultureInfo.InvariantCulture) + "m)");
        }

        /// <summary>오류 보고서 CSV (UTF-8 BOM → 엑셀에서 한글이 깨지지 않음)</summary>
        public static string IssueCsv(IEnumerable<PipeImportIssue> issues)
        {
            var sb = new StringBuilder();
            sb.AppendLine("행,PIPE_ID,구분,등급,내용");
            foreach (var i in issues)
                sb.Append(i.Row).Append(',').Append(Q(i.PipeId)).Append(',').Append(Q(i.Kind)).Append(',').Append(i.IsError ? "오류" : "경고").Append(',').Append(Q(i.Message)).AppendLine();
            return sb.ToString();
        }

        private static string Q(string s)
        {
            s = s ?? "";
            return s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }

        public static void WriteIssueCsv(string path, IEnumerable<PipeImportIssue> issues) =>
            File.WriteAllText(path, IssueCsv(issues), new UTF8Encoding(true));

        // ───────────────────────── 파일 읽기 ─────────────────────────

        /// <summary>CSV/TSV/TXT 또는 XLSX(첫 시트)를 문자열 표로 읽는다.</summary>
        public static List<string[]> ReadTable(string path)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".xlsx" || ext == ".xlsm") return ReadXlsx(path);
            if (ext == ".xls") throw new ArgumentException("구형 .xls는 지원하지 않습니다. 엑셀에서 .xlsx 또는 CSV로 저장해 주세요.");
            return ParseDelimited(ReadTextAuto(path));
        }

        /// <summary>BOM이 있으면 그 인코딩, 없으면 UTF-8 검사 후 실패 시 CP949</summary>
        public static string ReadTextAuto(string path)
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
            try { return new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException)
            {
                try
                {
#if NET5_0_OR_GREATER
                    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
                    return Encoding.GetEncoding(949).GetString(bytes);
                }
                catch { return Encoding.Default.GetString(bytes); }
            }
        }

        /// <summary>쉼표/탭 자동 판별 + 따옴표·줄바꿈 처리</summary>
        public static List<string[]> ParseDelimited(string text) => ParseDelimited(text, false);

        public static List<string[]> ParseDelimited(string text, bool civilSeparators)
        {
            var rows = new List<string[]>();
            if (string.IsNullOrEmpty(text)) return rows;
            text = text.TrimStart('\uFEFF');
            // 첫 레코드에서 따옴표로 감싼 셀의 구분 기호는 세지 않는다.
            char sep = ',';
            bool quoted = false, start = true;
            int commas = 0, tabs = 0, semis = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (quoted)
                {
                    if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') i++;
                    else if (c == '"') quoted = false;
                    continue;
                }
                if (start && c == '#')
                {
                    while (i < text.Length && text[i] != '\n') i++;
                    continue;
                }
                if (c == '\n' || c == '\r')
                {
                    if (commas + tabs + semis > 0) break;
                    start = true;
                    continue;
                }
                if (!char.IsWhiteSpace(c)) start = false;
                if (c == '"' && (i == 0 || ",\t;\r\n".IndexOf(text[i - 1]) >= 0)) quoted = true;
                else if (c == ',') commas++;
                else if (c == '\t') tabs++;
                else if (c == ';' && civilSeparators) semis++;
            }
            if (tabs > commas && tabs >= semis) sep = '\t';
            else if (semis > commas) sep = ';';
            var cur = new List<string>(); var cell = new StringBuilder(); bool q = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (q)
                {
                    if (c == '"') { if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; } else q = false; }
                    else cell.Append(c);
                    continue;
                }
                if (c == '"' && cell.Length == 0) { q = true; continue; }
                if (c == sep) { cur.Add(cell.ToString()); cell.Clear(); continue; }
                if (c == '\r') continue;
                if (c == '\n') { cur.Add(cell.ToString()); cell.Clear(); rows.Add(cur.ToArray()); cur = new List<string>(); continue; }
                cell.Append(c);
            }
            if (cell.Length > 0 || cur.Count > 0) { cur.Add(cell.ToString()); rows.Add(cur.ToArray()); }
            return rows;
        }

        /// <summary>XLSX 첫 시트의 값만 읽는다 (매크로·외부 연결·수식 실행 없음, 수식은 저장된 결과값).</summary>
        public static List<string[]> ReadXlsx(string path)
        {
            using (var fs = File.OpenRead(path))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                XmlDocument Load(string entryPath)
                {
                    var e = zip.GetEntry(entryPath);
                    if (e == null) return null;
                    if (e.Length > 50_000_000) throw new ArgumentException("엑셀 시트가 너무 큽니다: " + entryPath);
                    var doc = new XmlDocument { XmlResolver = null };
                    using (var s = e.Open())
                    using (var r = XmlReader.Create(s, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
                        doc.Load(r);
                    return doc;
                }

                var wb = Load("xl/workbook.xml") ?? throw new ArgumentException("엑셀 통합 문서를 읽을 수 없습니다.");
                var sheet = wb.SelectSingleNode("//*[local-name()='sheet']") as XmlElement ?? throw new ArgumentException("시트가 없습니다.");
                var rid = sheet.GetAttribute("id", "http://schemas.openxmlformats.org/officeDocument/2006/relationships");
                string target = "xl/worksheets/sheet1.xml";
                var rels = Load("xl/_rels/workbook.xml.rels");
                var rel = rels?.SelectNodes("//*[local-name()='Relationship']").Cast<XmlElement>().FirstOrDefault(e => e.GetAttribute("Id") == rid);
                if (rel != null && rel.GetAttribute("TargetMode") != "External")
                {
                    var t = rel.GetAttribute("Target").Replace('\\', '/');
                    if (t.Contains("..")) throw new ArgumentException("지원하지 않는 시트 경로입니다.");
                    target = t.StartsWith("/") ? t.TrimStart('/') : "xl/" + t;
                }

                var shared = new List<string>();
                var ss = Load("xl/sharedStrings.xml");
                if (ss != null)
                    foreach (XmlNode si in ss.SelectNodes("//*[local-name()='si']"))
                        shared.Add(string.Concat(si.SelectNodes(".//*[local-name()='t']").Cast<XmlNode>().Select(n => n.InnerText)));

                var ws = Load(target) ?? throw new ArgumentException("시트 내용을 읽을 수 없습니다: " + target);
                var rows = new List<string[]>();
                int lastRow = 0;
                foreach (XmlElement row in ws.SelectNodes("//*[local-name()='sheetData']/*[local-name()='row']"))
                {
                    int rn = int.TryParse(row.GetAttribute("r"), out var x) ? x : lastRow + 1;
                    while (lastRow + 1 < rn) { rows.Add(new string[0]); lastRow++; }   // 빈 행 유지 → 행 번호 일치
                    var cells = new List<string>();
                    foreach (XmlElement c in row.SelectNodes("*[local-name()='c']"))
                    {
                        int col = 0;
                        foreach (char ch in c.GetAttribute("r")) { if (ch < 'A' || ch > 'Z') break; col = col * 26 + ch - 'A' + 1; }
                        if (col <= 0) col = cells.Count + 1;
                        if (col > 16384) continue;
                        while (cells.Count < col - 1) cells.Add("");
                        string v = c.SelectSingleNode("*[local-name()='v']")?.InnerText ?? "";
                        var type = c.GetAttribute("t");
                        if (type == "s") v = int.TryParse(v, out var si) && si >= 0 && si < shared.Count ? shared[si] : "";
                        else if (type == "inlineStr") v = string.Concat(c.SelectNodes(".//*[local-name()='t']").Cast<XmlNode>().Select(n => n.InnerText));
                        if (cells.Count == col - 1) cells.Add(v); else cells[col - 1] = v;
                    }
                    rows.Add(cells.ToArray());
                    lastRow = rn;
                }
                return rows;
            }
        }
    }
}

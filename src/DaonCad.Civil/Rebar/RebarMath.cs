using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace DaonCad.Civil.Rebar
{
    public enum RebarShapeCode
    {
        [DaonCad.Core.Label("① 직선 (L = a)")] Straight,
        [DaonCad.Core.Label("② L형 절곡 (L = a + b)")] LHook,
        [DaonCad.Core.Label("③ ㄷ형 / 양단절곡 (L = a + b + c)")] UBar,
        [DaonCad.Core.Label("④ Z형 / 헌치철근 (L = a + b + c)")] ZBar,
        [DaonCad.Core.Label("⑤ 사각 스터럽 (L = 2(a + b) + 2c)")] Stirrup,
        [DaonCad.Core.Label("⑥ 양단 갈고리 직선 (L = a + 2b)")] HookBoth,
        [DaonCad.Core.Label("⑦ 5구간 절곡 (L = a + b + c + d + e)")] FiveSeg,
        [DaonCad.Core.Label("⑧ 사용자 수식 지정")] CustomFormula,
    }

    public enum RebarCheckIssueKind
    {
        MissingInDetail,
        MissingInStruct,
        SpecMismatch,
        DuplicateInDetail,
    }

    /// <summary>
    /// 토목 › 구조(철근) 8개 명령 순수 계산 로직 (AutoCAD 의존 없음 — 단위 테스트 가능).
    /// KS D 3504 표준 이형철근/원형철근 단위중량 및 절곡·집계·비교·평균·원 내 문자 맞춤.
    /// </summary>
    public static class RebarMath
    {
        private const double Eps = 1e-9;

        /// <summary>KS D 3504 이형철근 호칭지름(mm)별 단위중량(kg/m) 표준표</summary>
        private static readonly Dictionary<int, double> KsUnitWeights = new Dictionary<int, double>
        {
            [6] = 0.222,
            [8] = 0.395,
            [10] = 0.560,
            [12] = 0.888,
            [13] = 0.995,
            [14] = 1.210,
            [16] = 1.560,
            [19] = 2.250,
            [20] = 2.470,
            [22] = 3.040,
            [25] = 3.980,
            [29] = 5.040,
            [32] = 6.230,
            [35] = 7.510,
            [38] = 8.950,
            [41] = 10.500,
            [51] = 15.900,
        };

        /// <summary>호칭지름(mm, 예: 10~51)에 대한 단위중량(kg/m) 반환. 표준표에 없으면 0.006165 * d².</summary>
        public static double UnitWeight(int diaMm)
        {
            if (diaMm <= 0) return 0;
            if (KsUnitWeights.TryGetValue(diaMm, out double w)) return w;
            return Math.Round(0.0061654 * diaMm * diaMm, 3);
        }

        /// <summary>European Size 단위중량(kg/m) = 0.006165 × d² (EN 10080 공칭 단면적 × 7850kg/m³)</summary>
        public static double UnitWeightEuro(int diaMm) => diaMm <= 0 ? 0 : Math.Round(0.0061654 * diaMm * diaMm, 3);

        /// <summary>규격 문자열(예: "HD16", "D25", "SD400-D19", "H22@200")에서 단위중량(kg/m) 반환.</summary>
        public static double UnitWeight(string spec)
        {
            var (_, dia, _) = ParseSpec(spec);
            return UnitWeight(dia);
        }

        private static readonly Regex SpecRx = new Regex(
            @"(?<prefix>HD|SD|SHD|UHD|[DHSUΦφ])?\s*(?<dia>10|12|13|14|16|19|20|22|25|29|32|35|38|41|51|6|8)(?:\s*@\s*(?<sp>\d+(?:\.\d+)?))?",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// 철근 규격 문자열("HD16@200", "D25", "H13")에서 (강종기호, 직경mm, 간격mm) 추출.
        /// </summary>
        public static (string prefix, int diaMm, double spacingMm) ParseSpec(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return ("D", 0, 0);
            // SD300, SD400, SD500 등 강종 표기를 먼저 제거한 뒤 직경 검색
            string cleaned = Regex.Replace(text, @"U?S?H?D\s*[3456]00\b", " ", RegexOptions.IgnoreCase);
            var m = SpecRx.Match(cleaned);
            if (!m.Success) m = SpecRx.Match(text);
            if (!m.Success) return ("D", 0, 0);

            string p = m.Groups["prefix"].Success ? m.Groups["prefix"].Value.ToUpperInvariant() : "D";
            if (p == "Φ" || p == "φ") p = "D";
            int dia = int.Parse(m.Groups["dia"].Value, CultureInfo.InvariantCulture);
            double sp = m.Groups["sp"].Success
                ? double.Parse(m.Groups["sp"].Value, CultureInfo.InvariantCulture)
                : 0;
            return (p, dia, sp);
        }

        /// <summary>표준 규격명 정규화 (예: "h16@200" -> "H16", "19" -> "D19")</summary>
        public static string NormalizeSpec(string text, string defaultPrefix = "D")
        {
            var (p, dia, _) = ParseSpec(text);
            if (dia <= 0) return (text ?? "").Trim().ToUpperInvariant();
            string pref = string.IsNullOrEmpty(p) ? defaultPrefix : p;
            return $"{pref}{dia}";
        }

        // ── 1~2. RBTABLE / RBTABLES (철근 재료표·간소화 재료표 집계) ────

        public sealed class RebarEntry
        {
            public string Category { get; set; } = "주구조물";
            public string Mark { get; set; } = "B1";
            public string Spec { get; set; } = "D16";
            public double LengthM { get; set; } = 1.0;
            public int Count { get; set; } = 1;
            public int Sets { get; set; } = 1;
            public string Remark { get; set; } = "";
        }

        public sealed class RebarScheduleRow
        {
            public string Category { get; set; }
            public string Mark { get; set; }
            public string Spec { get; set; }
            public int DiaMm { get; set; }
            public double UnitLengthM { get; set; }
            public int TotalCount { get; set; }
            public double TotalLengthM { get; set; }
            public double UnitWeightKgM { get; set; }
            public double TotalWeightKg { get; set; }
            public double TotalWeightTon { get; set; }
            public string Remark { get; set; }
        }

        public sealed class RebarSummaryRow
        {
            public string Spec { get; set; }
            public int DiaMm { get; set; }
            public double TotalLengthM { get; set; }
            public double UnitWeightKgM { get; set; }
            public double NetWeightKg { get; set; }
            public double NetWeightTon { get; set; }
            public double WastageTon { get; set; }
            public double GrossWeightTon { get; set; }
        }

        public sealed class RebarTableResult
        {
            public List<RebarScheduleRow> Rows { get; set; } = new List<RebarScheduleRow>();
            public List<RebarSummaryRow> SummaryByDiameter { get; set; } = new List<RebarSummaryRow>();
            public double TotalNetKg { get; set; }
            public double TotalNetTon { get; set; }
            public double TotalGrossTon { get; set; }
        }

        /// <summary>
        /// 철근 목록을 집계하여 개별 행과 직경별 소계/할증 포함 총괄표를 생성한다.
        /// </summary>
        public static RebarTableResult BuildSchedule(
            IList<RebarEntry> entries, double wastagePct = 3.0, int lenDecimals = 3, int weightDecimals = 3, bool european = false)
        {
            var res = new RebarTableResult();
            if (entries == null || entries.Count == 0) return res;

            double wasteFactor = 1.0 + Math.Max(0, wastagePct) / 100.0;

            foreach (var e in entries)
            {
                var (pref, dia, _) = ParseSpec(e.Spec);
                if (dia <= 0) dia = 16;
                string normSpec = $"{pref}{dia}";
                int cnt = Math.Max(0, e.Count) * Math.Max(1, e.Sets);
                double unitL = Math.Round(Math.Max(0, e.LengthM), Math.Max(0, lenDecimals));
                double totL = Math.Round(unitL * cnt, Math.Max(0, lenDecimals));
                double uw = european ? UnitWeightEuro(dia) : UnitWeight(dia);
                double totKg = Math.Round(totL * uw, Math.Max(0, weightDecimals));
                double totTon = Math.Round(totKg / 1000.0, Math.Max(0, weightDecimals));

                res.Rows.Add(new RebarScheduleRow
                {
                    Category = string.IsNullOrWhiteSpace(e.Category) ? "일반" : e.Category.Trim(),
                    Mark = (e.Mark ?? "").Trim(),
                    Spec = normSpec,
                    DiaMm = dia,
                    UnitLengthM = unitL,
                    TotalCount = cnt,
                    TotalLengthM = totL,
                    UnitWeightKgM = uw,
                    TotalWeightKg = totKg,
                    TotalWeightTon = totTon,
                    Remark = e.Remark ?? "",
                });
            }

            foreach (var grp in res.Rows.GroupBy(r => (r.Spec, r.DiaMm)).OrderBy(g => g.Key.DiaMm).ThenBy(g => g.Key.Spec))
            {
                double sumL = Math.Round(grp.Sum(x => x.TotalLengthM), Math.Max(0, lenDecimals));
                double uw = european ? UnitWeightEuro(grp.Key.DiaMm) : UnitWeight(grp.Key.DiaMm);
                double netKg = Math.Round(sumL * uw, Math.Max(0, weightDecimals));
                double netTon = Math.Round(netKg / 1000.0, Math.Max(0, weightDecimals));
                double grossTon = Math.Round(netTon * wasteFactor, Math.Max(0, weightDecimals));
                double wasteTon = Math.Round(grossTon - netTon, Math.Max(0, weightDecimals));

                res.SummaryByDiameter.Add(new RebarSummaryRow
                {
                    Spec = grp.Key.Spec,
                    DiaMm = grp.Key.DiaMm,
                    TotalLengthM = sumL,
                    UnitWeightKgM = uw,
                    NetWeightKg = netKg,
                    NetWeightTon = netTon,
                    WastageTon = wasteTon,
                    GrossWeightTon = grossTon,
                });
            }

            res.TotalNetKg = Math.Round(res.SummaryByDiameter.Sum(s => s.NetWeightKg), Math.Max(0, weightDecimals));
            res.TotalNetTon = Math.Round(res.SummaryByDiameter.Sum(s => s.NetWeightTon), Math.Max(0, weightDecimals));
            res.TotalGrossTon = Math.Round(res.SummaryByDiameter.Sum(s => s.GrossWeightTon), Math.Max(0, weightDecimals));
            return res;
        }

        /// <summary>"B1:HD16:3.45:24;B2:HD19:5.20:18;S1:HD13:1.80:40" 형식 문자열을 파싱한다.</summary>
        public static List<RebarEntry> ParseEntrySpecString(string specLines)
        {
            var list = new List<RebarEntry>();
            if (string.IsNullOrWhiteSpace(specLines)) return list;
            foreach (var raw in specLines.Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = raw.Split(new[] { ':', ',' }).Select(x => x.Trim()).ToArray();
                if (p.Length < 4) continue;
                if (!double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double len)) continue;
                if (!int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int cnt)) continue;
                // 길이가 50 이상이면 mm 단위로 간주해 m로 변환
                if (len >= 50.0) len /= 1000.0;
                list.Add(new RebarEntry
                {
                    Mark = p[0],
                    Spec = p[1],
                    LengthM = len,
                    Count = cnt,
                    Category = p.Length >= 5 ? p[4] : "일반",
                });
            }
            return list;
        }


        public sealed class RebarDetailGeom
        {
            public List<(double x, double y)> BarPolyline { get; set; } = new List<(double x, double y)>();
            public List<((double x, double y) pos, string text)> SegmentLabels { get; set; } = new List<((double x, double y) pos, string text)>();
            public double TotalLengthMm { get; set; }
            public double TotalLengthM => TotalLengthMm / 1000.0;
            public string FormulaSummary { get; set; }
        }

        /// <summary>
        /// 절곡 형태 코드(Straight, LHook, UBar, ZBar, Stirrup, HookBoth, FiveSeg, CustomFormula)와
        /// 치수 a, b, c, d, e, j(이음장) (단위: mm)로 상세도 도형 좌표와 총길이(mm)를 계산한다.
        /// </summary>
        public static RebarDetailGeom BuildDetailShape(
            RebarShapeCode shape, double aMm, double bMm = 0, double cMm = 0, double dMm = 0, double eMm = 0,
            double jMm = 0, string customFormula = null, double drawWidth = 40.0)
        {
            var g = new RebarDetailGeom();
            double a = Math.Max(0, aMm), b = Math.Max(0, bMm), c = Math.Max(0, cMm), d = Math.Max(0, dMm), e = Math.Max(0, eMm), j = Math.Max(0, jMm);
            double w = Math.Max(5.0, drawWidth);
            double h = w * 0.32;

            switch (shape)
            {
                case RebarShapeCode.Straight:
                    g.TotalLengthMm = a + j;
                    g.BarPolyline.AddRange(new[] { (0.0, 0.0), (w, 0.0) });
                    g.SegmentLabels.Add(((w * 0.5, h * 0.25), $"a={a:0}"));
                    g.FormulaSummary = j > 0 ? $"L = a+j = {g.TotalLengthMm:0}mm" : $"L = a = {g.TotalLengthMm:0}mm";
                    break;

                case RebarShapeCode.LHook:
                    g.TotalLengthMm = a + b + j;
                    g.BarPolyline.AddRange(new[] { (0.0, h), (0.0, 0.0), (w, 0.0) });
                    g.SegmentLabels.Add(((-w * 0.08, h * 0.5), $"b={b:0}"));
                    g.SegmentLabels.Add(((w * 0.5, -h * 0.28), $"a={a:0}"));
                    g.FormulaSummary = $"L = a+b = {g.TotalLengthMm:0}mm";
                    break;

                case RebarShapeCode.UBar:
                    if (c <= 0) c = b;
                    g.TotalLengthMm = a + b + c + j;
                    g.BarPolyline.AddRange(new[] { (0.0, h), (0.0, 0.0), (w, 0.0), (w, h) });
                    g.SegmentLabels.Add(((-w * 0.08, h * 0.5), $"b={b:0}"));
                    g.SegmentLabels.Add(((w * 0.5, -h * 0.28), $"a={a:0}"));
                    g.SegmentLabels.Add(((w * 1.08, h * 0.5), $"c={c:0}"));
                    g.FormulaSummary = $"L = a+b+c = {g.TotalLengthMm:0}mm";
                    break;

                case RebarShapeCode.ZBar:
                    if (c <= 0) c = b;
                    g.TotalLengthMm = a + b + c + j;
                    g.BarPolyline.AddRange(new[] { (0.0, 0.0), (w * 0.3, 0.0), (w * 0.7, h), (w, h) });
                    g.SegmentLabels.Add(((w * 0.15, -h * 0.28), $"b={b:0}"));
                    g.SegmentLabels.Add(((w * 0.5, h * 0.55), $"a={a:0}"));
                    g.SegmentLabels.Add(((w * 0.85, h * 1.15), $"c={c:0}"));
                    g.FormulaSummary = $"L = a+b+c = {g.TotalLengthMm:0}mm";
                    break;

                case RebarShapeCode.Stirrup:
                    if (c <= 0) c = 120;
                    g.TotalLengthMm = 2.0 * (a + b) + 2.0 * c + j;
                    g.BarPolyline.AddRange(new[] { (0.0, 0.0), (w * 0.7, 0.0), (w * 0.7, h), (0.0, h), (0.0, 0.0), (w * 0.15, h * 0.3) });
                    g.SegmentLabels.Add(((w * 0.35, -h * 0.28), $"a={a:0}"));
                    g.SegmentLabels.Add(((w * 0.78, h * 0.5), $"b={b:0}"));
                    g.SegmentLabels.Add(((w * 0.22, h * 0.45), $"c={c:0}×2"));
                    g.FormulaSummary = $"L = 2(a+b)+2c = {g.TotalLengthMm:0}mm";
                    break;

                case RebarShapeCode.HookBoth:
                    g.TotalLengthMm = a + 2.0 * b + j;
                    g.BarPolyline.AddRange(new[] { (w * 0.12, h * 0.45), (0.0, 0.0), (w, 0.0), (w * 0.88, h * 0.45) });
                    g.SegmentLabels.Add(((w * 0.5, -h * 0.28), $"a={a:0}"));
                    g.SegmentLabels.Add(((w * 0.06, h * 0.55), $"b={b:0}×2"));
                    g.FormulaSummary = $"L = a+2b = {g.TotalLengthMm:0}mm";
                    break;

                case RebarShapeCode.FiveSeg:
                    g.TotalLengthMm = a + b + c + d + e + j;
                    g.BarPolyline.AddRange(new[] { (0.0, h * 0.4), (0.0, h), (w * 0.2, 0.0), (w * 0.8, 0.0), (w, h), (w, h * 0.4) });
                    g.SegmentLabels.Add(((w * 0.5, -h * 0.28), $"a={a:0}, b={b:0}, c={c:0}"));
                    g.FormulaSummary = $"L = a+b+c+d+e = {g.TotalLengthMm:0}mm";
                    break;

                case RebarShapeCode.CustomFormula:
                    var vars = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["a"] = a, ["b"] = b, ["c"] = c, ["d"] = d, ["e"] = e, ["j"] = j
                    };
                    g.TotalLengthMm = EvalFormula(customFormula, vars) ?? (a + b + c + d + e + j);
                    g.BarPolyline.AddRange(new[] { (0.0, h), (0.0, 0.0), (w, 0.0), (w, h) });
                    g.SegmentLabels.Add(((w * 0.5, -h * 0.28), $"a={a:0} b={b:0}"));
                    g.FormulaSummary = $"L = {customFormula ?? "a+b"} = {g.TotalLengthMm:0}mm";
                    break;
            }
            return g;
        }

        /// <summary>
        /// 사용자 정의 수식 평가: "a+2b", "a+2*(b+c)+j" 등 암묵적 곱셈(2b, 2(b+c))을 지원한다.
        /// </summary>
        public static double? EvalFormula(string expr, IDictionary<string, double> vars)
        {
            if (string.IsNullOrWhiteSpace(expr)) return null;
            string s = expr.Trim();
            // 2b -> 2*b, 2( -> 2*(
            s = Regex.Replace(s, @"(\d+(?:\.\d+)?)\s*([a-zA-Z(])", "$1*$2");
            s = Regex.Replace(s, @"\)\s*(\d+|[a-zA-Z(])", ")*$1");
            if (vars != null)
            {
                foreach (var kv in vars.OrderByDescending(k => k.Key.Length))
                {
                    s = Regex.Replace(s, $@"\b{Regex.Escape(kv.Key)}\b", kv.Value.ToString(CultureInfo.InvariantCulture), RegexOptions.IgnoreCase);
                }
            }
            try
            {
                var dt = new System.Data.DataTable();
                var val = dt.Compute(s, null);
                return Convert.ToDouble(val, CultureInfo.InvariantCulture);
            }
            catch
            {
                return null;
            }
        }

        // ── 4. RBCHECK (구조도/상세도 철근 목록 비교 검사) ───────

        public sealed class RebarCheckIssue
        {
            public string Mark { get; set; }
            public string StructSpec { get; set; }
            public string DetailSpec { get; set; }
            public RebarCheckIssueKind Kind { get; set; }
            public string Description { get; set; }
        }

        /// <summary>
        /// 구조도 철근 목록(번호, 규격)과 상세도 철근 목록(번호, 규격)을 비교하여 누락·중복·규격 불일치를 검출한다.
        /// </summary>
        public static List<RebarCheckIssue> CompareStructAndDetail(
            IList<(string mark, string spec)> structItems,
            IList<(string mark, string spec)> detailItems)
        {
            var issues = new List<RebarCheckIssue>();
            var sGroups = (structItems ?? Array.Empty<(string, string)>())
                .Where(x => !string.IsNullOrWhiteSpace(x.mark))
                .GroupBy(x => x.mark.Trim().ToUpperInvariant())
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

            var dGroups = (detailItems ?? Array.Empty<(string, string)>())
                .Where(x => !string.IsNullOrWhiteSpace(x.mark))
                .GroupBy(x => x.mark.Trim().ToUpperInvariant())
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

            foreach (var dg in dGroups)
            {
                if (dg.Value.Count > 1)
                {
                    issues.Add(new RebarCheckIssue
                    {
                        Mark = dg.Key,
                        DetailSpec = NormalizeSpec(dg.Value[0].spec),
                        Kind = RebarCheckIssueKind.DuplicateInDetail,
                        Description = $"상세도에 철근 번호 '{dg.Key}'가 {dg.Value.Count}회 중복 존재",
                    });
                }
            }

            foreach (var sg in sGroups.OrderBy(k => k.Key))
            {
                string mark = sg.Key;
                string sSpec = NormalizeSpec(sg.Value[0].spec);
                if (!dGroups.TryGetValue(mark, out var dList))
                {
                    issues.Add(new RebarCheckIssue
                    {
                        Mark = mark,
                        StructSpec = sSpec,
                        DetailSpec = "-",
                        Kind = RebarCheckIssueKind.MissingInDetail,
                        Description = $"구조도 '{mark}({sSpec})' 철근이 상세도에 누락됨",
                    });
                }
                else
                {
                    string dSpec = NormalizeSpec(dList[0].spec);
                    var (_, sDia, _) = ParseSpec(sSpec);
                    var (_, dDia, _) = ParseSpec(dSpec);
                    if (sDia > 0 && dDia > 0 && sDia != dDia || (!string.IsNullOrEmpty(sSpec) && !string.IsNullOrEmpty(dSpec) && !string.Equals(sSpec, dSpec, StringComparison.OrdinalIgnoreCase)))
                    {
                        issues.Add(new RebarCheckIssue
                        {
                            Mark = mark,
                            StructSpec = sSpec,
                            DetailSpec = dSpec,
                            Kind = RebarCheckIssueKind.SpecMismatch,
                            Description = $"철근 '{mark}' 규격 불일치 (구조도: {sSpec} ≠ 상세도: {dSpec})",
                        });
                    }
                }
            }

            foreach (var dg in dGroups.OrderBy(k => k.Key))
            {
                if (!sGroups.ContainsKey(dg.Key))
                {
                    string dSpec = NormalizeSpec(dg.Value[0].spec);
                    issues.Add(new RebarCheckIssue
                    {
                        Mark = dg.Key,
                        StructSpec = "-",
                        DetailSpec = dSpec,
                        Kind = RebarCheckIssueKind.MissingInStruct,
                        Description = $"상세도 '{dg.Key}({dSpec})' 철근이 구조도에 없음",
                    });
                }
            }

            return issues;
        }

        // ── 6. RBAVG (철근 평균 길이 산출) ────────────────────

        public sealed class RebarAvgResult
        {
            public List<double> SortedLengthsM { get; set; } = new List<double>();
            public double MinM { get; set; }
            public double MaxM { get; set; }
            public double SumM { get; set; }
            public double AvgM { get; set; }
            public int Count => SortedLengthsM.Count;
            public string FormulaText { get; set; }
        }

        /// <summary>선택된 가변 철근들의 길이(m) 목록에서 최소·최대·합계·평균 및 산출식을 계산한다.</summary>
        public static RebarAvgResult ComputeAverageLengths(
            IList<double> rawLengths, double scale = 1000, bool ascending = true, int decimals = 3)
        {
            var res = new RebarAvgResult();
            if (rawLengths == null || rawLengths.Count == 0) return res;
            double u = 1000.0 / (scale <= 0 ? 1000 : scale);
            var list = rawLengths.Select(l => Math.Round(Math.Abs(l) / u, Math.Max(0, decimals))).Where(l => l > Eps).ToList();
            if (list.Count == 0) return res;

            res.SortedLengthsM = ascending ? list.OrderBy(x => x).ToList() : list.OrderByDescending(x => x).ToList();
            res.MinM = list.Min();
            res.MaxM = list.Max();
            res.SumM = Math.Round(list.Sum(), Math.Max(0, decimals));
            res.AvgM = Math.Round(list.Average(), Math.Max(0, decimals));
            string fmt = "F" + Math.Max(0, decimals);
            string terms = string.Join("+", res.SortedLengthsM.Select(v => v.ToString(fmt, CultureInfo.InvariantCulture)));
            res.FormulaText = $"({terms})/{res.Count} = {res.AvgM.ToString(fmt, CultureInfo.InvariantCulture)}m";
            return res;
        }

        // ── 7. RBLEN (철근 상세도 길이 계산) ───────────────────

        private static readonly Regex LapTokenRx = new Regex(
            @"(?<val>\d+(?:[.,]\d+)?)\s*(?:[xX×*]\s*(?<cnt>\d+))?",
            RegexOptions.Compiled);

        private static readonly Regex KeyValRx = new Regex(
            @"^(?<key>[a-zA-Z]\d?)\s*=\s*(?<rest>.+)$",
            RegexOptions.Compiled);

        /// <summary>
        /// 철근 상세도 제원 문자열들(예: "a=1500", "b=300", "300", "j=480x2", "x1=45")에서
        /// 제외 문자(x1~x4)를 빼고 구간 치수와 이음장 합계를 계산한다.
        /// 입력 단위가 mm(>= 50)이면 m로 자동 변환하거나 mm 합계를 반환한다.
        /// </summary>
        public static (double totalMm, double totalM, Dictionary<string, double> vars) CalculateDetailTextsLength(
            IEnumerable<string> texts, string excludeKeys = "x1,x2,x3,x4,r", string lapKey = "j",
            IDictionary<string, int> multipliers = null, bool roundAtSecondDecimal = false)
        {
            var excl = new HashSet<string>(
                (excludeKeys ?? "").Split(',').Select(s => s.Trim()),
                StringComparer.OrdinalIgnoreCase);
            string lap = string.IsNullOrWhiteSpace(lapKey) ? "j" : lapKey.Trim();

            var vars = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            double sumMm = 0;

            foreach (var raw in texts ?? Array.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string t = raw.Trim();
                // L= 문자는 결과 표기 대상이므로 합산에서 제외
                if (t.StartsWith("L=", StringComparison.OrdinalIgnoreCase) || t.StartsWith("L =", StringComparison.OrdinalIgnoreCase))
                    continue;

                var kv = KeyValRx.Match(t);
                if (kv.Success)
                {
                    string key = kv.Groups["key"].Value;
                    string rest = kv.Groups["rest"].Value.Trim();
                    if (excl.Contains(key)) continue;

                    if (string.Equals(key, lap, StringComparison.OrdinalIgnoreCase))
                    {
                        // 이음장 예: j=480, 550x2 또는 j=440X2
                        double lapSum = 0;
                        foreach (var part in rest.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            var lm = LapTokenRx.Match(part.Replace(",", ""));
                            if (lm.Success && double.TryParse(lm.Groups["val"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double lv))
                            {
                                int lc = lm.Groups["cnt"].Success ? int.Parse(lm.Groups["cnt"].Value, CultureInfo.InvariantCulture) : 1;
                                lapSum += ToMm(lv) * lc;
                            }
                        }
                        vars[key] = lapSum;
                        sumMm += lapSum;
                        continue;
                    }

                    // 가변 길이 "1200~1800" 처리 -> 평균값
                    double segVal = ParseSingleOrRangeMm(rest);
                    int mult = multipliers != null && multipliers.TryGetValue(key, out int mCnt) ? mCnt : 1;
                    vars[key] = segVal;
                    sumMm += segVal * mult;
                }
                else
                {
                    // 순수 숫자만 적힌 치수 문자 (예: "1200", "350")
                    if (Regex.IsMatch(t, @"^\d+(?:[.,]\d+)?(?:\s*~\s*\d+(?:[.,]\d+)?)?$"))
                    {
                        sumMm += ParseSingleOrRangeMm(t);
                    }
                }
            }

            double totalM = sumMm / 1000.0;
            if (roundAtSecondDecimal)
                totalM = Math.Round(totalM, 2, MidpointRounding.AwayFromZero);
            else
                totalM = Math.Round(totalM, 3, MidpointRounding.AwayFromZero);

            return (Math.Round(totalM * 1000.0, 1), totalM, vars);
        }

        private static double ParseSingleOrRangeMm(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return 0;
            if (s.Contains("~"))
            {
                var sp = s.Split('~');
                if (sp.Length == 2 &&
                    double.TryParse(sp[0].Trim().Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out double v1) &&
                    double.TryParse(sp[1].Trim().Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out double v2))
                    return ToMm((v1 + v2) * 0.5);
            }
            var m = LapTokenRx.Match(s.Replace(",", ""));
            if (!m.Success || !double.TryParse(m.Groups["val"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                return 0;
            int cnt = m.Groups["cnt"].Success ? int.Parse(m.Groups["cnt"].Value, CultureInfo.InvariantCulture) : 1;
            return ToMm(v) * cnt;
        }

        private static double ToMm(double v) => v > 0 && v < 30.0 ? v * 1000.0 : v;

        // ── 8. RBCIRTXT (원 안의 문자폭 맞춤) ─────────────────

        /// <summary>
        /// 원 반지름(radius)과 폭비율=1.0일 때의 문자 가로 폭(widthAtFactor1), 여백 비율(fillRatio, 기본 0.8)로부터
        /// 원 안에 들어맞는 최적 WidthFactor(0.1 ~ 1.0)를 계산한다.
        /// </summary>
        public static double CalcCircleFitWidthFactor(
            double radius, double widthAtFactor1, double fillRatio = 0.80,
            bool resetSmallerToOne = true, double currentWidthFactor = 1.0)
        {
            if (radius <= Eps || widthAtFactor1 <= Eps) return Math.Max(0.1, currentWidthFactor);
            double maxAllowedWidth = 2.0 * radius * Math.Max(0.2, Math.Min(0.98, fillRatio));
            if (widthAtFactor1 <= maxAllowedWidth)
                return resetSmallerToOne ? 1.0 : Math.Min(1.0, Math.Max(0.1, currentWidthFactor));

            double factor = maxAllowedWidth / widthAtFactor1;
            return Math.Max(0.15, Math.Min(1.0, Math.Round(factor, 3)));
        }

        // ── 철근 상세 문자 인식 (원 + 번호 + 제원 문자) ─────────────

        /// <summary>철근 상세 1건의 문자 해석 결과</summary>
        public sealed class DetailTextInfo
        {
            public string Symbol { get; set; } = "";      // 도면 구분 기호 (D, H, S, U ...)
            public int DiaMm { get; set; }
            public string SpecText { get; set; } = "";    // 인식된 규격 원문 (예: H16)
            public double LengthMm { get; set; }          // L= 값 (가변이면 평균)
            public string LengthText { get; set; } = "";  // L= 원문
            public int Count { get; set; }                // N= 값 (없으면 0)
            public Dictionary<string, string> Dims { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public bool HasSpec => DiaMm > 0;
        }

        /// <summary>"SD300=D, SD400=H, SD500=S, SD600=U" → 기호 → 강종 표기</summary>
        public static Dictionary<string, string> ParseSymbolMap(string map)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in (map ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split(new[] { '=', ':' }, 2);
                if (kv.Length != 2) continue;
                string grade = kv[0].Trim(), sym = kv[1].Trim();
                if (sym.Length == 0) continue;
                if (!d.ContainsKey(sym)) d[sym] = grade;
            }
            if (d.Count == 0) { d["D"] = "SD300"; d["H"] = "SD400"; d["S"] = "SD500"; d["U"] = "SD600"; }
            return d;
        }

        private static readonly Regex LenRx = new Regex(@"\bL\s*=\s*(?<v1>\d[\d,]*(?:\.\d+)?)(?:\s*~\s*(?<v2>\d[\d,]*(?:\.\d+)?))?", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex CntRx = new Regex(@"(?:\bN\s*=\s*(?<n>\d+))|(?:(?<n2>\d+)\s*(?:EA|개|본)\b)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex DimRx = new Regex(@"(?<![A-Za-z])(?<k>[a-eA-E]|[xX][1-4]|[rRjJ])\s*=\s*(?<v>[^=]+?)(?=(?:\s+(?:[a-eA-E]|[xX][1-4]|[rRjJ]|[LlNn])\s*=)|$)", RegexOptions.Compiled);

        /// <summary>
        /// 철근 상세 제원 문자들(예: "H16", "L=3,450", "N=24", "a=450", "j=480, 550x2")을 해석한다.
        /// symbols: 도면 철근 구분 기호 (예: D,H,S,U) — 이 기호 + 직경만 규격으로 인식.
        /// </summary>
        public static DetailTextInfo ParseDetailTexts(IEnumerable<string> texts, IEnumerable<string> symbols)
        {
            var info = new DetailTextInfo();
            var syms = (symbols ?? new[] { "D", "H", "S", "U" }).Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim().ToUpperInvariant()).OrderByDescending(x => x.Length).ToList();
            string symAlt = string.Join("|", syms.Select(Regex.Escape));
            var specRx = new Regex($@"(?<![A-Za-z])(?<s>{symAlt})\s*(?<d>\d{{1,2}})(?!\d)", RegexOptions.IgnoreCase);

            foreach (var raw in texts ?? Array.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string t = Regex.Replace(raw.Trim(), @"(?<![A-Za-z])HD(?=\s*\d)", "H", RegexOptions.IgnoreCase);
                // 강종 표기(SD400 등)는 규격으로 보지 않음
                string noGrade = Regex.Replace(t, @"\bS[DH]?\s*[3-7]00[A-Z]?\b", " ", RegexOptions.IgnoreCase);

                var lm = LenRx.Match(t);
                if (lm.Success && info.LengthMm <= 0)
                {
                    double v1 = ParseNum(lm.Groups["v1"].Value);
                    double v2 = lm.Groups["v2"].Success ? ParseNum(lm.Groups["v2"].Value) : v1;
                    info.LengthMm = ToMm((v1 + v2) * 0.5);
                    info.LengthText = lm.Value;
                    noGrade = noGrade.Replace(lm.Value, " ");
                }
                var cm = CntRx.Match(noGrade);
                if (cm.Success && info.Count <= 0)
                {
                    string n = cm.Groups["n"].Success ? cm.Groups["n"].Value : cm.Groups["n2"].Value;
                    if (int.TryParse(n, NumberStyles.Integer, CultureInfo.InvariantCulture, out int nv)) info.Count = nv;
                    noGrade = noGrade.Replace(cm.Value, " ");
                }
                foreach (Match dm in DimRx.Matches(noGrade))
                {
                    string k = dm.Groups["k"].Value.ToLowerInvariant();
                    if (!info.Dims.ContainsKey(k)) info.Dims[k] = dm.Groups["v"].Value.Trim().TrimEnd(',');
                }
                if (!info.HasSpec)
                {
                    string specSrc = DimRx.Replace(noGrade, " ");
                    var sm = specRx.Match(specSrc);
                    if (sm.Success && int.TryParse(sm.Groups["d"].Value, out int dia) && dia >= 6 && dia <= 57)
                    {
                        info.Symbol = sm.Groups["s"].Value.ToUpperInvariant();
                        info.DiaMm = dia;
                        info.SpecText = sm.Value;
                    }
                }
            }
            return info;
        }

        private static double ParseNum(string s) =>
            double.TryParse((s ?? "").Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;

        /// <summary>철근 길이 소수 셋째 자리 처리 방식</summary>
        public enum LengthRoundMode
        {
            [DaonCad.Core.Label("도면 길이 그대로")] AsIs,
            [DaonCad.Core.Label("소수 셋째 반올림")] Round,
            [DaonCad.Core.Label("소수 셋째 3사4입")] Sa4,
        }

        /// <summary>길이(m)의 소수 셋째 자리를 처리한다. 3사4입 = 셋째 자리 4 이상이면 올림.</summary>
        public static double ApplyLengthRound(double lengthM, LengthRoundMode mode)
        {
            switch (mode)
            {
                case LengthRoundMode.Round:
                    return Math.Round(lengthM, 2, MidpointRounding.AwayFromZero);
                case LengthRoundMode.Sa4:
                    double thousandths = Math.Round(Math.Abs(lengthM) * 1000.0, 6);
                    double v = Math.Floor((thousandths + 6.0) / 10.0) / 100.0;
                    return lengthM < 0 ? -v : v;
                default:
                    return lengthM;
            }
        }

        /// <summary>비고란 할증 표기 방식</summary>
        public enum AllowanceRemarkMode
        {
            [DaonCad.Core.Label("표기 안 함")] None,
            [DaonCad.Core.Label("'3% 할증' 표기")] Percent,
            [DaonCad.Core.Label("'ADD 3%' 표기")] Add,
            [DaonCad.Core.Label("소계 1.234(3%) 표기")] Subtotal,
        }

        public static string AllowanceRemark(AllowanceRemarkMode mode, double pct, double grossTon)
        {
            string p = pct.ToString("0.##", CultureInfo.InvariantCulture);
            switch (mode)
            {
                case AllowanceRemarkMode.Percent: return $"{p}% 할증";
                case AllowanceRemarkMode.Add: return $"ADD {p}%";
                case AllowanceRemarkMode.Subtotal: return $"{grossTon.ToString("0.000", CultureInfo.InvariantCulture)}({p}%)";
                default: return "";
            }
        }

        /// <summary>
        /// : 제원(a,b,c...)별 개수를 곱해 1본 길이(mm)를 계산한다. 제외 키는 빼고, 이음 키는 "480, 550x2" 형식 합산.
        /// 가변 값 "1200~1800"은 평균. 반환: (길이mm, 산출식 문자열)
        /// </summary>
        public static (double lengthMm, string formula) DetailLengthFromDims(
            IDictionary<string, string> dims, IDictionary<string, int> counts, string excludeKeys, string lapKeys)
        {
            var excl = new HashSet<string>((excludeKeys ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
            var laps = new HashSet<string>((lapKeys ?? "j").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
            double sum = 0;
            var terms = new List<string>();
            foreach (var kv in (dims ?? new Dictionary<string, string>()).OrderBy(k => laps.Contains(k.Key) ? 1 : 0).ThenBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            {
                if (excl.Contains(kv.Key)) continue;
                if (laps.Contains(kv.Key))
                {
                    foreach (var part in kv.Value.Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        var lm = LapTokenRx.Match(part.Replace(",", ""));
                        if (!lm.Success) continue;
                        double lv = ToMm(ParseNum(lm.Groups["val"].Value));
                        int lc = lm.Groups["cnt"].Success ? int.Parse(lm.Groups["cnt"].Value, CultureInfo.InvariantCulture) : 1;
                        sum += lv * lc;
                        terms.Add(lc > 1 ? $"{lv:0}×{lc}" : $"{lv:0}");
                    }
                    continue;
                }
                double v = ParseSingleOrRangeMm(kv.Value);
                int n = counts != null && counts.TryGetValue(kv.Key, out int c) ? c : 1;
                if (n <= 0) continue;
                sum += v * n;
                terms.Add(n > 1 ? $"{v:0}×{n}" : $"{v:0}");
            }
            return (sum, string.Join(" + ", terms) + $" = {sum:#,##0}");
        }

        /// <summary>문자열 안의 철근 직경 숫자를 새 직경으로 바꾼다 (예: "H16@200" + 19 → "H19@200").</summary>
        public static string ReplaceDiameter(string text, string symbol, int oldDia, int newDia)
        {
            if (string.IsNullOrEmpty(text) || oldDia <= 0 || newDia <= 0) return text;
            var rx = new Regex($@"(?<![A-Za-z])({Regex.Escape(symbol ?? "")})(\s*){oldDia}(?!\d)", RegexOptions.IgnoreCase);
            return rx.Replace(text, m => m.Groups[1].Value + m.Groups[2].Value + newDia.ToString(CultureInfo.InvariantCulture), 1);
        }
    }
}

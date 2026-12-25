using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DaonCad.Core;

namespace DaonCad.Civil.Area
{
    /// <summary>ARHV 산출표 구분</summary>
    public enum CavTableKind
    {
        [Label("표기 문자 순서별")] Order,
        [Label("표기 문자 색상별")] Color,
        [Label("색상별 합산")] ColorSum,
        [Label("색상별 개수·합산")] ColorCount,
    }

    /// <summary>ARCAD 번호 매김 순서</summary>
    public enum LotOrder
    {
        [Label("선형 측점 우선")] Station,
        [Label("선형 좌·우 우선 (좌측 먼저)")] LeftRight,
    }

    /// <summary>
    /// ARHV·ARCAD·XSEX 표 계산. AutoCAD 타입 미사용(순수) → 단위 테스트 가능.
    /// </summary>
    public static class AreaTableMath
    {
        // ── ARHV 도면 표기 문자 ──────────────────────────────

        /// <summary>
        /// ARHV 표기 문자 "(1) 3.456 x 5.000 = 17.280" 을 번호·산출식·인수·값으로 나눈다.
        /// 산출값이 없으면 인수의 곱. 숫자 천 단위 쉼표 허용. 읽을 수 없으면 false.
        /// </summary>
        public static bool ParseCavLabel(string text, out string no, out string formula, out List<double> factors, out double? value)
        {
            no = ""; formula = ""; factors = new List<double>(); value = null;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string left = text.Trim();
            int eq = left.LastIndexOf('=');
            if (eq >= 0)
            {
                if (TryNum(left.Substring(eq + 1).Trim(), out var v)) value = v;
                left = left.Substring(0, eq).Trim();
            }
            var tok = left.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            int start = -1;
            for (int i = 0; i + 1 < tok.Count; i++)
                if ((tok[i + 1] == "x" || tok[i + 1] == "X" || tok[i + 1] == "×") && TryNum(tok[i], out _)) { start = i; break; }
            if (start >= 0)
            {
                no = string.Join(" ", tok.Take(start));
                var ftok = tok.Skip(start).ToList();
                formula = string.Join(" ", ftok);
                foreach (var t in ftok) if (TryNum(t, out var f)) factors.Add(f);
                if (value == null && factors.Count > 0) value = factors.Aggregate(1.0, (a, b) => a * b);
            }
            else if (eq < 0 && tok.Count > 0 && TryNum(tok[tok.Count - 1], out var last) && !(tok.Count == 1 && LooksLikeNumberLabel(tok[0])))
            {
                value = last;
                no = string.Join(" ", tok.Take(tok.Count - 1));
            }
            else no = left;
            return value != null || no.Length > 0;
        }

        private static bool LooksLikeNumberLabel(string t) => t.StartsWith("(") || t.StartsWith("[") || t.StartsWith("{");

        public static bool TryNum(string s, out double v) =>
            double.TryParse((s ?? "").Replace(",", "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v);

        /// <summary>
        /// ARHV 산출표 행. items = (번호, 산출식, 인수, 값, 색 이름). splitCols 면 산출식 대신 인수를 열로.
        /// 반환 행: Order/Color = [번호, 산출식 또는 인수들…, 값, (Color면 비고)], ColorSum = [색, 값, 비고], ColorCount = [색, 개수, 값, 비고].
        /// 마지막 행은 합계.
        /// </summary>
        public static List<object[]> CavRows(IList<(string no, string formula, IList<double> factors, double value, string color)> items,
            CavTableKind kind, bool splitCols, int decimals)
        {
            var rows = new List<object[]>();
            int nf = splitCols ? Math.Max(1, items.Count == 0 ? 1 : items.Max(i => i.factors?.Count ?? 0)) : 1;
            double R(double v) => Math.Round(v, Math.Max(0, decimals));
            object[] Line((string no, string formula, IList<double> factors, double value, string color) it, bool remark)
            {
                var r = new List<object> { it.no };
                if (splitCols) for (int k = 0; k < nf; k++) r.Add(it.factors != null && k < it.factors.Count ? (object)it.factors[k] : "");
                else r.Add(it.formula);
                r.Add(R(it.value));
                if (remark) r.Add(it.color);
                return r.ToArray();
            }
            double total = items.Sum(i => i.value);
            switch (kind)
            {
                case CavTableKind.Order:
                    foreach (var it in items) rows.Add(Line(it, false));
                    break;
                case CavTableKind.Color:
                    foreach (var it in items.OrderBy(i => i.color, StringComparer.Ordinal)) rows.Add(Line(it, true));
                    break;
                case CavTableKind.ColorSum:
                    foreach (var g in items.GroupBy(i => i.color).OrderBy(g => g.Key, StringComparer.Ordinal))
                        rows.Add(new object[] { g.Key, R(g.Sum(i => i.value)), string.Join(",", g.Select(i => i.no)) });
                    break;
                default:
                    foreach (var g in items.GroupBy(i => i.color).OrderBy(g => g.Key, StringComparer.Ordinal))
                        rows.Add(new object[] { g.Key, g.Count(), R(g.Sum(i => i.value)), string.Join(",", g.Select(i => i.no)) });
                    break;
            }
            int cols = rows.Count > 0 ? rows[0].Length : 3;
            var sum = new object[cols];
            for (int k = 0; k < cols; k++) sum[k] = "";
            sum[0] = "합계";
            int valCol = kind == CavTableKind.ColorSum ? 1 : kind == CavTableKind.ColorCount ? 2 : (splitCols ? 1 + nf : 2);
            if (kind == CavTableKind.ColorCount) sum[1] = items.Count;
            if (valCol < cols) sum[valCol] = R(total);
            rows.Add(sum);
            return rows;
        }

        /// <summary>CavRows 에 맞는 머리글</summary>
        public static string[] CavHeader(CavTableKind kind, bool splitCols, int factorCount, string basisTitle, string[] factorTitles, string qtyTitle)
        {
            switch (kind)
            {
                case CavTableKind.ColorSum: return new[] { "색상", qtyTitle, "비고(번호)" };
                case CavTableKind.ColorCount: return new[] { "색상", "개수", qtyTitle, "비고(번호)" };
            }
            var h = new List<string> { "번호" };
            if (splitCols)
                for (int k = 0; k < Math.Max(1, factorCount); k++)
                    h.Add(factorTitles != null && k < factorTitles.Length && !string.IsNullOrWhiteSpace(factorTitles[k]) ? factorTitles[k] : "인수" + (k + 1));
            else h.Add(basisTitle);
            h.Add(qtyTitle);
            if (kind == CavTableKind.Color) h.Add("색상");
            return h.ToArray();
        }

        // ── ARCAD 지번·정렬 ─────────────────────────────────

        /// <summary>지번 끝의 지목 한 글자: "31-6창"→"창", "산12-3 임"→"임", "123"→""</summary>
        public static string Jimok(string lot)
        {
            var t = (lot ?? "").Trim();
            if (t.Length == 0) return "";
            char c = t[t.Length - 1];
            if (c >= '가' && c <= '힣' && t.Any(char.IsDigit)) return c.ToString();
            return "";
        }

        /// <summary>
        /// 편입 지적 번호 순서. 행정구역 이름 순(빈 이름은 마지막) → 정렬 방식.
        /// LeftRight = 좌측(offset<0) 전체를 측점 순으로 먼저, 그다음 우측.
        /// </summary>
        public static List<int> LotSequence(IList<(string zone, double sta, double offset)> items, LotOrder order)
        {
            var idx = Enumerable.Range(0, items.Count);
            var zoneOrder = idx.OrderBy(i => string.IsNullOrEmpty(items[i].zone) ? 1 : 0).ThenBy(i => items[i].zone ?? "", StringComparer.Ordinal);
            return order == LotOrder.LeftRight
                ? zoneOrder.ThenBy(i => items[i].offset < 0 ? 0 : 1).ThenBy(i => items[i].sta).ToList()
                : zoneOrder.ThenBy(i => items[i].sta).ToList();
        }

        /// <summary>행정구역마다 1부터(또는 start부터) 번호. seq 순서대로.</summary>
        public static int[] Numbers(IList<string> zones, IList<int> seq, int start)
        {
            var n = new int[zones.Count];
            var next = new Dictionary<string, int>();
            foreach (var i in seq)
            {
                var z = zones[i] ?? "";
                if (!next.TryGetValue(z, out var k)) k = start;
                n[i] = k;
                next[z] = k + 1;
            }
            return n;
        }

        /// <summary>
        /// 인출선 원 위치: 측점들을 순서대로 놓되 서로 spacing 이상 떨어지게 뒤로 민다 (정렬된 입력 기준, 결과도 같은 순서).
        /// 가운데 정렬: 민 뒤 전체 묶음을 원래 평균 쪽으로 되돌려 치우침을 줄인다.
        /// </summary>
        public static List<double> Spread(IList<double> sorted, double spacing)
        {
            var r = new List<double>(sorted);
            if (r.Count < 2 || spacing <= 0) return r;
            for (int i = 1; i < r.Count; i++) if (r[i] < r[i - 1] + spacing) r[i] = r[i - 1] + spacing;
            double shift = (sorted.Average() - r.Average());
            if (shift < 0) for (int i = 0; i < r.Count; i++) r[i] += shift;
            return r;
        }

        // ── XSEX 열 배치 ────────────────────────────────────

        /// <summary>
        /// 토적표 내보내기 열 구성. 첫 열 = 측점. withDistance 면 측점 다음에 누가거리 열,
        /// gap 이면 항목 사이마다 빈 열.
        /// </summary>
        public static (List<string> header, List<object[]> rows) Layout(IList<string> names, IList<(double? dist, object[] vals)> data, bool withDistance, bool gap)
        {
            var header = new List<string>();
            var map = new List<int>();   // 출력 열 → 원본 열 (-1 = 거리, -2 = 빈 열)
            for (int i = 0; i < names.Count; i++)
            {
                if (i > 0 && gap) { header.Add(""); map.Add(-2); }
                header.Add(names[i]); map.Add(i);
                if (i == 0 && withDistance) { header.Add("누가거리(m)"); map.Add(-1); }
            }
            var rows = new List<object[]>();
            foreach (var (dist, vals) in data)
                rows.Add(map.Select(m => m == -1 ? (object)(dist.HasValue ? Math.Round(dist.Value, 3) : (object)"") : m == -2 ? "" : (m < vals.Length ? vals[m] : "")).ToArray());
            return (header, rows);
        }
    }
}

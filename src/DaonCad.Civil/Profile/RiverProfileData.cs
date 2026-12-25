using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DaonCad.Civil
{
    /// <summary>하천 종단 열 종류 (제목 문자로 판단)</summary>
    public enum RiverColKind { Dist, Span, Sta, Line, Grade, Align, Leader }

    public sealed class RiverCol
    {
        public string Title = "";
        public RiverColKind Kind;
        public string Layer = "";
        public short Color = 7;
        public string Linetype = "";
        /// <summary>행마다 값 (null = 빈 칸)</summary>
        public List<double?> Vals = new List<double?>();
        /// <summary>행마다 'x' 끊기</summary>
        public List<bool> Breaks = new List<bool>();
        public string Text0 = "";
        public bool IsPlan => Title.Contains("계획");
    }

    /// <summary>
    /// 지반고 열 필수. 누가거리·구간거리·측점 칸은 자동 계산. 제목에 '경사'면 경사 칸, '곡선'·'선형'이면 선형 칸, '지시선'이면 지시선 문자(최대 3).
    /// EL 빈 칸은 표에 보간, 'x'면 선을 끊고 표에 안 씀. 지반고 없는 누가거리는 표에 안 씀(지시선만).
    /// </summary>
    public sealed class RiverProfileData
    {
        public List<double> Sta = new List<double>();
        public List<RiverCol> Cols = new List<RiverCol>();
        public int Ground = -1;
        public List<string[]> Leaders = new List<string[]>();

        public static readonly string[][] Sample =
        {
            new[] { "누가거리", "구간거리", "측점", "계획", "계획", "현황", "현황", "계획", "곡선", "지시선", "지시선", "지시선" },
            new[] { "", "", "", "홍수위", "제방고", "지반고", "하상고", "하상경사", "", "문자1", "문자2", "문자3" },
            new[] { "레이어", "", "", "DC-하천-홍수위", "DC-하천-제방고", "DC-하천-지반고", "DC-하천-하상고", "DC-하천-계획하상", "", "DC-하천-지시선", "", "" },
            new[] { "색상", "", "", "5", "1", "3", "8", "6", "", "2", "", "" },
            new[] { "선종류", "", "", "DASHED", "CONTINUOUS", "CONTINUOUS", "HIDDEN", "CONTINUOUS", "", "", "", "" },
            new[] { "0", "", "", "25.40", "26.90", "24.10", "21.80", "21.50", "", "기점", "", "" },
            new[] { "40", "", "", "", "", "24.60", "22.10", "", "", "", "", "" },
            new[] { "75", "", "", "", "", "", "", "", "", "○○교", "L=30.0", "" },
            new[] { "80", "", "", "", "", "25.30", "22.40", "", "", "", "", "" },
            new[] { "120", "", "", "25.70", "27.20", "x", "22.20", "21.70", "", "", "", "" },
            new[] { "160", "", "", "", "", "25.90", "22.60", "", "", "합류부", "", "" },
            new[] { "200", "", "", "26.00", "27.50", "26.20", "22.90", "21.90", "", "종점", "", "" },
        };

        public static double? Num(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var t = s.Trim().Replace(",", "");
            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null;
        }

        public static RiverColKind KindOf(string title)
        {
            var t = (title ?? "").Replace(" ", "");
            if (t.Contains("지시선")) return RiverColKind.Leader;
            if (t.Contains("누가거리")) return RiverColKind.Dist;
            if (t.Contains("구간거리") || t == "거리") return RiverColKind.Span;
            if (t.Contains("측점")) return RiverColKind.Sta;
            if (t.Contains("경사")) return RiverColKind.Grade;
            if (t.Contains("곡선") || t.Contains("선형")) return RiverColKind.Align;
            return RiverColKind.Line;
        }

        /// <summary>제목 포함 범위 → 자료. 첫 열이 숫자인 첫 행부터 자료, 그 앞 마지막 3행은 레이어·색상·선종류.</summary>
        public static RiverProfileData Parse(IList<string[]> rows)
        {
            int first = -1;
            for (int i = 0; i < rows.Count; i++) if (rows[i].Length > 0 && Num(rows[i][0]).HasValue) { first = i; break; }
            if (first < 0) throw new ArgumentException("누가거리 숫자가 있는 자료 행을 찾지 못했습니다.");
            int nTitle = Math.Max(1, first - 3);
            if (first < 4) throw new ArgumentException("제목 행과 레이어·색상·선종류 3행이 필요합니다 (제목 포함해서 범위를 선택하세요).");
            int ncol = rows.Max(r => r.Length);
            string Cell(int r, int c) => c < rows[r].Length ? (rows[r][c] ?? "").Trim() : "";
            var d = new RiverProfileData();
            // 병합된 제목은 왼쪽 값을 이어받는다
            var titles = new string[ncol];
            for (int c = 0; c < ncol; c++)
            {
                var parts = new List<string>();
                for (int r = 0; r < nTitle; r++)
                {
                    var v = Cell(r, c);
                    if (v.Length == 0 && r < nTitle - 1) for (int k = c - 1; k >= 0 && v.Length == 0; k--) v = Cell(r, k);
                    if (v.Length > 0 && !parts.Contains(v)) parts.Add(v);
                }
                titles[c] = string.Join(" ", parts);
            }
            if (titles[0].Length == 0) titles[0] = "누가거리";
            var leaderCols = new List<int>();
            for (int c = 1; c < ncol; c++)
            {
                var kind = KindOf(titles[c]);
                if (kind == RiverColKind.Leader) { leaderCols.Add(c); if (leaderCols.Count > 1) continue; }
                var col = new RiverCol
                {
                    Title = titles[c], Kind = kind, Layer = Cell(first - 3, c),
                    Color = short.TryParse(Cell(first - 2, c), out var cc) ? cc : (short)7, Linetype = Cell(first - 1, c),
                };
                d.Cols.Add(col);
            }
            d.Cols.Insert(0, new RiverCol { Title = titles[0], Kind = RiverColKind.Dist });
            var leaderCol = d.Cols.FirstOrDefault(x => x.Kind == RiverColKind.Leader);
            for (int r = first; r < rows.Count; r++)
            {
                var sta = Num(Cell(r, 0));
                if (sta == null) continue;
                d.Sta.Add(sta.Value);
                int ci = 1;
                for (int c = 1; c < ncol; c++)
                {
                    if (KindOf(titles[c]) == RiverColKind.Leader && leaderCols.IndexOf(c) > 0) continue;
                    var col = d.Cols[ci++];
                    var raw = Cell(r, c);
                    col.Breaks.Add(raw.Equals("x", StringComparison.OrdinalIgnoreCase));
                    col.Vals.Add(col.Kind == RiverColKind.Line || col.Kind == RiverColKind.Grade ? Num(raw) : null);
                }
                d.Cols[0].Vals.Add(sta); d.Cols[0].Breaks.Add(false);
                d.Leaders.Add(leaderCols.Take(3).Select(c => Cell(r, c)).Where(t => t.Length > 0).ToArray());
            }
            // 누가거리 순 정렬
            var order = Enumerable.Range(0, d.Sta.Count).OrderBy(i => d.Sta[i]).ToList();
            d.Sta = order.Select(i => d.Sta[i]).ToList();
            d.Leaders = order.Select(i => d.Leaders[i]).ToList();
            foreach (var col in d.Cols) { col.Vals = order.Select(i => col.Vals[i]).ToList(); col.Breaks = order.Select(i => col.Breaks[i]).ToList(); }
            d.Ground = d.Cols.FindIndex(x => x.Kind == RiverColKind.Line && x.Title.Replace(" ", "").Contains("지반고"));
            if (d.Ground < 0) throw new ArgumentException("'지반고' 항목(열)이 필요합니다.");
            return d;
        }

        /// <summary>표 값: 값 있으면 그대로, x면 null, 빈 칸이면 끊기지 않은 앞·뒤 값으로 보간</summary>
        public double? ValueAt(RiverCol col, int i)
        {
            if (col.Breaks[i]) return null;
            if (col.Vals[i].HasValue) return col.Vals[i];
            int a = i - 1, b = i + 1;
            while (a >= 0 && !col.Vals[a].HasValue && !col.Breaks[a]) a--;
            while (b < Sta.Count && !col.Vals[b].HasValue && !col.Breaks[b]) b++;
            if (a < 0 || b >= Sta.Count || col.Breaks[a] || col.Breaks[b]) return null;
            double t = (Sta[i] - Sta[a]) / (Sta[b] - Sta[a]);
            return col.Vals[a].Value + (col.Vals[b].Value - col.Vals[a].Value) * t;
        }

        /// <summary>선 그리기 조각: 값 있는 점끼리, 'x'에서 끊는다</summary>
        public List<List<(double sta, double el)>> Pieces(RiverCol col)
        {
            var list = new List<List<(double, double)>>();
            var cur = new List<(double, double)>();
            for (int i = 0; i < Sta.Count; i++)
            {
                if (col.Breaks[i]) { if (cur.Count >= 2) list.Add(cur); cur = new List<(double, double)>(); continue; }
                if (col.Vals[i].HasValue) cur.Add((Sta[i], col.Vals[i].Value));
            }
            if (cur.Count >= 2) list.Add(cur);
            return list;
        }

        /// <summary>표에 쓰는 누가거리 위치: 지반고 값이 있는 행</summary>
        public List<int> Marks() => Enumerable.Range(0, Sta.Count).Where(i => Cols[Ground].Vals[i].HasValue).ToList();

        /// <summary>경사 문자 1/n (n = 수평/수직), 수평이면 LEVEL</summary>
        public static string GradeText(double dSta, double dEl)
        {
            if (Math.Abs(dEl) < 1e-9) return "LEVEL";
            double n = Math.Abs(dSta / dEl);
            return "I=1/" + Math.Round(n).ToString(CultureInfo.InvariantCulture);
        }
    }

    /// <summary>종단 표 '평면 선형' 칸 자료: 곡선마다 이름, TS(BC), SC, CS, ST(EC), R(음수 = 좌곡선), A1, A2</summary>
    public sealed class PlanCurve
    {
        public string Name = "";
        public double Ts, Sc, Cs, St, R, A1, A2;
    }

    public static class PlanCurveData
    {
        /// <summary>
        /// 행 읽기: ① IP명, BC(TS), EC(ST), R, [A1], [A2] ② ALHA 제원 내보내기 15열(IP,X,Y,교각,R,A1,A2,T1,T2,CL,E,BC,SC,CS,EC).
        /// 측점은 숫자 또는 측점 문자. A가 있으면 완화곡선 길이 L = A²/|R|.
        /// </summary>
        public static List<PlanCurve> Parse(IEnumerable<string[]> rows, Func<string, double?> sta)
        {
            var list = new List<PlanCurve>();
            foreach (var r in rows)
            {
                string C(int i) => i < r.Length ? (r[i] ?? "").Trim() : "";
                PlanCurve c;
                if (r.Length >= 15)
                {
                    var R = RiverProfileData.Num(C(4)); var ts = sta(C(11)); var st = sta(C(14));
                    if (R == null || ts == null || st == null || R == 0) continue;
                    c = new PlanCurve { Name = C(0), R = R.Value, A1 = RiverProfileData.Num(C(5)) ?? 0, A2 = RiverProfileData.Num(C(6)) ?? 0, Ts = ts.Value, St = st.Value };
                    c.Sc = sta(C(12)) ?? c.Ts; c.Cs = sta(C(13)) ?? c.St;
                }
                else
                {
                    var ts = sta(C(1)); var st = sta(C(2)); var R = RiverProfileData.Num(C(3));
                    if (ts == null || st == null || R == null || R == 0) continue;
                    double a1 = RiverProfileData.Num(C(4)) ?? 0, a2 = RiverProfileData.Num(C(5)) ?? a1;
                    c = new PlanCurve { Name = C(0), Ts = ts.Value, St = st.Value, R = R.Value, A1 = a1, A2 = a2 };
                    double l1 = a1 > 0 ? a1 * a1 / Math.Abs(c.R) : 0, l2 = a2 > 0 ? a2 * a2 / Math.Abs(c.R) : 0;
                    c.Sc = c.Ts + l1; c.Cs = c.St - l2;
                    if (c.Cs < c.Sc) { double m = (c.Ts + c.St) / 2; c.Sc = c.Cs = m; }
                }
                if (c.St < c.Ts) { var x = c.Ts; c.Ts = c.St; c.St = x; }
                list.Add(c);
            }
            return list.OrderBy(c => c.Ts).ToList();
        }

        /// <summary>칸 안 꺾은선 (누가거리, 높이 비율 −1…+1): 직선 0, 원곡선 ±1 (우곡선 +), 완화곡선은 경사</summary>
        public static List<(double sta, double lvl)> Polyline(IList<PlanCurve> curves, double start, double end)
        {
            var p = new List<(double, double)>();
            foreach (var c in curves)
            {
                if (c.St < start || c.Ts > end) continue;
                double s = Math.Sign(c.R);
                p.Add((c.Ts, 0)); p.Add((c.Sc, s)); p.Add((c.Cs, s)); p.Add((c.St, 0));
            }
            p = p.Select((q, i) => (q.Item1, q.Item2, i)).OrderBy(q => q.Item1).ThenBy(q => q.i).Select(q => (q.Item1, q.Item2)).ToList();
            // 구간 [start, end]로 잘라 경계는 보간
            double LvlAt(double x)
            {
                for (int i = 0; i + 1 < p.Count; i++)
                    if (x >= p[i].Item1 - 1e-9 && x <= p[i + 1].Item1 + 1e-9)
                        return p[i + 1].Item1 - p[i].Item1 < 1e-12 ? p[i + 1].Item2 : p[i].Item2 + (p[i + 1].Item2 - p[i].Item2) * (x - p[i].Item1) / (p[i + 1].Item1 - p[i].Item1);
                return 0;
            }
            var clipped = new List<(double, double)> { (start, LvlAt(start)) };
            foreach (var q in p.Where(q => q.Item1 > start + 1e-9 && q.Item1 < end - 1e-9))
                if (Math.Abs(clipped[clipped.Count - 1].Item1 - q.Item1) > 1e-9 || Math.Abs(clipped[clipped.Count - 1].Item2 - q.Item2) > 1e-9) clipped.Add(q);
            clipped.Add((end, LvlAt(end)));
            return clipped;
        }
    }}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DaonCad.General.Tx
{
    public enum NumPick
    {
        [Core.Label("맨 뒤 숫자 (기본)")] Last,
        [Core.Label("앞에서 몇 글자만")] Front,
        [Core.Label("뒤에서 몇 글자만")] Back,
        [Core.Label("지정 글자 뒤만")] After,
        [Core.Label("지정 글자 앞만")] Before,
        [Core.Label("문자 안 모든 숫자")] All,
    }

    public enum RoundMode
    {
        [Core.Label("반올림")] Round,
        [Core.Label("올림")] Ceiling,
        [Core.Label("내림")] Floor,
    }

    public sealed class NumRule
    {
        public NumPick Pick = NumPick.Last;
        public int Count = 3;          // 앞·뒤 몇 글자
        public string Marker = "";     // 지정 글자
    }

    /// <summary>문자 안에서 찾은 숫자 한 덩어리 (원래 글자 속 위치)</summary>
    public struct NumSpan
    {
        public int Start, Length, Decimals;
        public double Value;
        public string Raw;
    }

    /// <summary>문자 명령의 AutoCAD 없이 검사할 수 있는 계산</summary>
    public static class TxMath
    {
        public const double M2PerPyeong = 400.0 / 121.0;   // 1평 = 3.305785…㎡

        /// <summary>글자 속 숫자들 (부호·소수점·천 단위 쉼표 포함, 쉼표는 숫자 사이일 때만)</summary>
        public static List<NumSpan> Numbers(string s, int offset = 0)
        {
            var res = new List<NumSpan>();
            s = s ?? "";
            for (int i = 0; i < s.Length; i++)
            {
                // ".5"처럼 점으로 시작하는 소수는 앞이 글자가 아닐 때만 (No.08의 점은 소수점이 아님)
                if (!char.IsDigit(s[i]) && !(s[i] == '.' && i + 1 < s.Length && char.IsDigit(s[i + 1]) && (i == 0 || !char.IsLetter(s[i - 1])))) continue;
                int st = i;
                // 앞의 - 는 앞이 숫자·글자가 아닐 때만 부호
                if (st > 0 && s[st - 1] == '-' && (st == 1 || !char.IsLetterOrDigit(s[st - 2]))) st--;
                int j = i;
                bool dot = false;
                while (j < s.Length)
                {
                    char c = s[j];
                    if (char.IsDigit(c)) { j++; continue; }
                    if (c == '.' && !dot && j + 1 < s.Length && char.IsDigit(s[j + 1])) { dot = true; j++; continue; }
                    if (c == ',' && !dot && j > i && Comma(s, j)) { j++; continue; }
                    break;
                }
                var raw = s.Substring(st, j - st);
                var clean = raw.Replace(",", "");
                if (double.TryParse(clean, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                {
                    int dp = clean.IndexOf('.');
                    res.Add(new NumSpan { Start = st + offset, Length = j - st, Value = v, Decimals = dp < 0 ? 0 : clean.Length - dp - 1, Raw = raw });
                }
                i = j - 1;
            }
            return res;
        }

        /// <summary>쉼표가 천 단위 구분인지: 뒤에 숫자가 정확히 3개</summary>
        private static bool Comma(string s, int j)
        {
            for (int k = 1; k <= 3; k++) if (j + k >= s.Length || !char.IsDigit(s[j + k])) return false;
            return j + 4 >= s.Length || !char.IsDigit(s[j + 4]);
        }

        /// <summary>규칙대로 계산에 쓸 숫자들 (All이 아니면 하나)</summary>
        public static List<NumSpan> Pick(string s, NumRule r)
        {
            s = s ?? "";
            r = r ?? new NumRule();
            switch (r.Pick)
            {
                case NumPick.All: return Numbers(s);
                case NumPick.Front: { int n = Math.Min(s.Length, Math.Max(0, r.Count)); return Last(Numbers(s.Substring(0, n))); }
                case NumPick.Back: { int n = Math.Min(s.Length, Math.Max(0, r.Count)); return Last(Numbers(s.Substring(s.Length - n), s.Length - n)); }
                case NumPick.After:
                {
                    int k = string.IsNullOrEmpty(r.Marker) ? -1 : s.IndexOf(r.Marker, StringComparison.Ordinal);
                    if (k < 0) return new List<NumSpan>();
                    int st = k + r.Marker.Length;
                    var after = Numbers(s.Substring(st), st);
                    return after.Count > 0 ? new List<NumSpan> { after[0] } : after;
                }
                case NumPick.Before:
                {
                    int k = string.IsNullOrEmpty(r.Marker) ? -1 : s.IndexOf(r.Marker, StringComparison.Ordinal);
                    if (k < 0) return new List<NumSpan>();
                    return Last(Numbers(s.Substring(0, k)));
                }
                default: return Last(Numbers(s));
            }
        }

        private static List<NumSpan> Last(List<NumSpan> l) => l.Count == 0 ? l : new List<NumSpan> { l[l.Count - 1] };

        /// <summary>계산에 쓸 값 하나 (All이면 합). 숫자가 없으면 null.</summary>
        public static double? Value(string s, NumRule r)
        {
            var p = Pick(s, r);
            return p.Count == 0 ? (double?)null : p.Sum(x => x.Value);
        }

        public static double RoundTo(double v, int decimals, RoundMode m)
        {
            double f = Math.Pow(10, decimals);
            switch (m)
            {
                case RoundMode.Ceiling: return Math.Ceiling(v * f - 1e-9) / f;
                case RoundMode.Floor: return Math.Floor(v * f + 1e-9) / f;
                default: return Math.Round(v * f, MidpointRounding.AwayFromZero) / f;
            }
        }

        /// <summary>숫자 글자 (소수 자리 고정, 음수 자리는 10·100 단위 반올림, 천 단위 쉼표)</summary>
        public static string Format(double v, int decimals, RoundMode m = RoundMode.Round, bool thousands = false)
        {
            v = RoundTo(v, decimals, m);
            int d = Math.Max(0, decimals);
            var s = v.ToString((thousands ? "#,##0" : "0") + (d > 0 ? "." + new string('0', d) : ""), CultureInfo.InvariantCulture);
            return s == "-0" || s.StartsWith("-0.") && s.Trim('-', '0', '.').Length == 0 ? s.TrimStart('-') : s;
        }

        /// <summary>숫자 부분만 새 값으로 바꾼 글자 (나머지 글자·천 단위 쉼표 유지)</summary>
        public static string Replace(string s, NumSpan n, string newNumber) =>
            s.Substring(0, n.Start) + newNumber + s.Substring(n.Start + n.Length);

        /// <summary>규칙대로 고른 숫자에 f를 적용 (All이면 모두). 소수 자리 = decimals, 음수면 원래 자리.</summary>
        public static string Apply(string s, NumRule r, Func<double, double> f, int decimals, RoundMode m, bool keepPadding = true)
        {
            var spans = Pick(s, r);
            foreach (var n in spans.OrderByDescending(x => x.Start))
            {
                int d = decimals < 0 ? n.Decimals : decimals;
                var nv = Format(f(n.Value), d, m, n.Raw.Contains(","));
                // 앞 0 채움 유지 (예: 009 → 010)
                var digits = n.Raw.TrimStart('-').Split('.')[0].Replace(",", "");
                if (keepPadding && digits.Length > 1 && digits[0] == '0' && !nv.StartsWith("-"))
                {
                    var parts = nv.Split('.');
                    parts[0] = parts[0].PadLeft(digits.Length, '0');
                    nv = string.Join(".", parts);
                }
                s = Replace(s, n, nv);
            }
            return s;
        }

        /// <summary>+ - 연산 결과 소수 자리 자동: 모두 같으면 그 자리, 다르면 가장 긴 자리</summary>
        public static int AutoDecimals(IEnumerable<NumSpan> ns) => ns.Select(n => n.Decimals).DefaultIfEmpty(0).Max();

        /// <summary>순서대로 사칙연산 (첫 값에 나머지를 op)</summary>
        public static double Fold(IList<double> v, char op)
        {
            if (v.Count == 0) return 0;
            double r = v[0];
            for (int i = 1; i < v.Count; i++)
                r = op == '+' ? r + v[i] : op == '-' ? r - v[i] : op == '*' ? r * v[i] : v[i] == 0 ? double.NaN : r / v[i];
            return r;
        }

        /// <summary>결과에 더 하는 연산 글자 "/1000", "*2.5", "+3" (잘못되면 그대로)</summary>
        public static double Extra(double v, string op)
        {
            op = (op ?? "").Trim();
            if (op.Length < 2) return v;
            if (!double.TryParse(op.Substring(1), NumberStyles.Float, CultureInfo.InvariantCulture, out var x)) return v;
            switch (op[0])
            {
                case '+': return v + x;
                case '-': return v - x;
                case '*': case '×': return v * x;
                case '/': case '÷': return x == 0 ? v : v / x;
                default: return v;
            }
        }

        // ── 수식 계산 ──────────────────────────────────────────────

        /// <summary>
        /// 수식 글자 계산: + - * / × ÷ ^ ² ³ ⁴, 괄호, √·sqrt, π·pi, sin cos tan cot(도), arcsin…(도로 결과), 단위·설명 글자는 무시.
        /// 계산할 수 없으면 null.
        /// </summary>
        public static double? Eval(string expr)
        {
            try
            {
                var p = new ExprParser(Normalize(expr));
                var v = p.Parse();
                return double.IsNaN(v) || double.IsInfinity(v) ? (double?)null : v;
            }
            catch (FormatException) { return null; }
        }

        private static string Normalize(string s)
        {
            var sb = new StringBuilder();
            s = (s ?? "").Replace("×", "*").Replace("÷", "/").Replace("²", "^2").Replace("³", "^3").Replace("⁴", "^4")
                .Replace("π", "pi").Replace("√", "sqrt").Replace("㎡", "").Replace("m2", "").Replace("m3", "").Replace("㎥", "")
                .Replace(",", "").Replace("（", "(").Replace("）", ")").Replace("x", "*").Replace("X", "*");
            // 함수 이름을 지키며 나머지 글자(단위·설명)는 버린다
            var words = new[] { "arcsin", "arccos", "arctan", "arccot", "sqrt", "sin", "cos", "tan", "cot", "pi" };
            for (int i = 0; i < s.Length;)
            {
                var w = words.FirstOrDefault(x => string.Compare(s, i, x, 0, x.Length, StringComparison.OrdinalIgnoreCase) == 0);
                if (w != null) { sb.Append(' ').Append(w.ToLowerInvariant()).Append(' '); i += w.Length; continue; }
                char c = s[i];
                if (char.IsDigit(c) || "+-*/^().".IndexOf(c) >= 0) sb.Append(c);
                else sb.Append(' ');
                i++;
            }
            return sb.ToString();
        }

        private sealed class ExprParser
        {
            private readonly string _s;
            private int _i;
            public ExprParser(string s) { _s = s; }

            public double Parse()
            {
                var v = Sum();
                Skip();
                if (_i != _s.Length) throw new FormatException();
                return v;
            }

            private void Skip() { while (_i < _s.Length && _s[_i] == ' ') _i++; }
            private bool Eat(char c) { Skip(); if (_i < _s.Length && _s[_i] == c) { _i++; return true; } return false; }

            private double Sum()
            {
                var v = Product();
                while (true)
                {
                    if (Eat('+')) v += Product();
                    else if (Eat('-')) v -= Product();
                    else return v;
                }
            }

            private double Product()
            {
                var v = Power();
                while (true)
                {
                    if (Eat('*')) v *= Power();
                    else if (Eat('/')) v /= Power();
                    else return v;
                }
            }

            private double Power()
            {
                var v = Unary();
                if (Eat('^')) return Math.Pow(v, Power());
                return v;
            }

            private double Unary()
            {
                if (Eat('-')) return -Unary();
                if (Eat('+')) return Unary();
                return Atom();
            }

            private double Atom()
            {
                Skip();
                if (Eat('(')) { var v = Sum(); if (!Eat(')')) throw new FormatException(); return v; }
                foreach (var f in new[] { "arcsin", "arccos", "arctan", "arccot", "sqrt", "sin", "cos", "tan", "cot", "pi" })
                {
                    if (string.Compare(_s, _i, f, 0, f.Length, StringComparison.Ordinal) != 0) continue;
                    _i += f.Length;
                    if (f == "pi") return Math.PI;
                    var a = Unary();
                    double r = Math.PI / 180, deg = 180 / Math.PI;
                    switch (f)
                    {
                        case "sqrt": return Math.Sqrt(a);
                        case "sin": return Math.Sin(a * r);
                        case "cos": return Math.Cos(a * r);
                        case "tan": return Math.Tan(a * r);
                        case "cot": return 1 / Math.Tan(a * r);
                        case "arcsin": return Math.Asin(a) * deg;
                        case "arccos": return Math.Acos(a) * deg;
                        case "arctan": return Math.Atan(a) * deg;
                        default: return Math.Atan(1 / a) * deg;
                    }
                }
                int st = _i;
                while (_i < _s.Length && (char.IsDigit(_s[_i]) || _s[_i] == '.')) _i++;
                if (st == _i) throw new FormatException();
                return double.Parse(_s.Substring(st, _i - st), CultureInfo.InvariantCulture);
            }
        }

        // ── 그 밖 ──────────────────────────────────────────────────────

        /// <summary>연속 증가 글자들: start 글자의 숫자부터 step씩 count개 (앞 0 채움 유지)</summary>
        public static List<string> Sequence(string start, NumRule r, double step, int count)
        {
            var res = new List<string>();
            for (int i = 0; i < count; i++)
            {
                int k = i;
                res.Add(Apply(start, r, v => v + step * k, -1, RoundMode.Round));
            }
            return res;
        }

        /// <summary>천 단위 쉼표 넣기·빼기 (숫자 부분만)</summary>
        public static string Thousands(string s, bool add)
        {
            var spans = Numbers(s);
            foreach (var n in spans.OrderByDescending(x => x.Start))
            {
                var clean = n.Raw.Replace(",", "");
                if (!add) { s = Replace(s, n, clean); continue; }
                var parts = clean.Split('.');
                bool neg = parts[0].StartsWith("-");
                var ip = parts[0].TrimStart('-');
                if (!long.TryParse(ip, out var iv) || ip.Length > 1 && ip[0] == '0') continue;   // 0 채움 번호는 그대로
                var withComma = iv.ToString("#,##0", CultureInfo.InvariantCulture);
                s = Replace(s, n, (neg ? "-" : "") + withComma + (parts.Length > 1 ? "." + parts[1] : ""));
            }
            return s;
        }

        /// <summary>머리말·중간말(위치)·꼬리말 붙이기. pos는 0부터, 글자 길이보다 크면 끝.</summary>
        public static string Affix(string s, string prefix, string middle, int pos, string suffix)
        {
            s = s ?? "";
            if (!string.IsNullOrEmpty(middle)) s = s.Insert(Math.Max(0, Math.Min(pos, s.Length)), middle);
            return (prefix ?? "") + s + (suffix ?? "");
        }

        /// <summary>㎡ ↔ 평</summary>
        public static double ToPyeong(double m2) => m2 / M2PerPyeong;
        public static double ToM2(double py) => py * M2PerPyeong;
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DaonCad.Core;

namespace DaonCad.General.Tx
{
    /// <summary>찾기 조건 (찾기·바꾸기·동일 문자 공용)</summary>
    public sealed class FindOptions
    {
        public bool Whole, MatchCase, Wildcard, IgnoreSpace, Multi;
    }

    /// <summary>찾는 내용 하나를 정규식으로 바꾼 것</summary>
    public sealed class FindPattern
    {
        public Regex Rx;
        public bool HasSlots;   // {*} 자리 (바꿀 때 그 자리만 바꿈)
        public string Source;
    }

    public enum CaseMode { [Label("모두 대문자")] Upper, [Label("모두 소문자")] Lower, [Label("단어 첫 글자만 대문자")] Title, [Label("대소문자 서로 바꾸기")] Toggle }

    public enum MarkerCut
    {
        [Label("지정 문자만 삭제")] Marker,
        [Label("지정 문자 앞 삭제")] Before,
        [Label("지정 문자 뒤 삭제")] After,
        [Label("지정 문자와 앞 삭제")] MarkerBefore,
        [Label("지정 문자와 뒤 삭제")] MarkerAfter,
    }

    public enum SpaceMode { [Label("그대로")] Keep, [Label("앞·뒤 공백만 제거")] Trim, [Label("모든 공백 제거")] All, [Label("글자 사이 공백 다시 넣기")] Between }

    public enum BracketMode { [Label("그대로")] Keep, [Label("앞·뒤에 괄호 넣기")] Add, [Label("앞·뒤 괄호 빼기")] Remove }

    /// <summary>문자 내용 일부 삭제(TXDEL) 조건. 위에서부터 차례로 적용.</summary>
    public sealed class DeleteRule
    {
        public bool UseMarker; public string Marker = ""; public MarkerCut Cut; public bool MarkerMulti; public bool MatchCase;
        public bool UseCount; public int Front, Back, MidFrom, MidCount;
        public SpaceMode Space; public int SpaceCount = 1;
        public string Prefix = "", Suffix = "";
        public BracketMode Bracket; public string Brackets = "()";
    }

    /// <summary>문자 합치기(TXJOIN) 글자 규칙</summary>
    public sealed class JoinRule
    {
        public int Spaces; public string Prefix = "", Joiner = "", Suffix = ""; public bool EachAffix;
    }

    /// <summary>
    /// 문자 II 계산 — 찾기 패턴(와일드카드 * #, {*} 자리, (?!제외) 뒤 조건), 바꾸기, 같은 내용 묶기, 일부 삭제, 대소문자, 자르기, 합치기,
    /// 속성 태그 이름, 레이어 이름 조건 (AutoCAD 없이 검사 가능)
    /// </summary>
    public static class TxEdit
    {
        /// <summary>찾는 내용들 (여러 개면 쉼표로 나눔)</summary>
        public static List<string> Terms(string find, bool multi) =>
            multi ? TxGeom.SplitList(find) : string.IsNullOrEmpty(find) ? new List<string>() : new List<string> { find };

        /// <summary>
        /// 찾는 내용 → 정규식. 와일드카드면 * = 아무 글자, # = 숫자 하나. {*} = 바꿀 자리(한 글자 이상).
        /// 맨 뒤 (?!A|B) = 그 내용이 바로 뒤에 오면 제외. 띄어쓰기 무시면 글자 사이 공백을 건너뛴다.
        /// </summary>
        public static FindPattern Build(string find, FindOptions o)
        {
            if (string.IsNullOrEmpty(find)) return null;
            string tail = "";
            var m = Regex.Match(find, @"\(\?!([^()]*)\)$");
            if (m.Success) { tail = "(?!" + string.Join("|", m.Groups[1].Value.Split('|').Select(Regex.Escape)) + ")"; find = find.Substring(0, m.Index); }
            if (o.IgnoreSpace) find = Regex.Replace(find, @"\s+", "");
            var sb = new StringBuilder();
            bool slots = false;
            int slot = 0;
            for (int i = 0; i < find.Length; i++)
            {
                if (find.Length - i >= 3 && find.Substring(i, 3) == "{*}") { sb.Append("(?<s" + slot++ + ">.+?)"); slots = true; i += 2; }
                else if (o.Wildcard && find[i] == '*') sb.Append(".*");
                else if (o.Wildcard && find[i] == '#') sb.Append(@"\d");
                else sb.Append(Regex.Escape(find[i].ToString()));
                if (o.IgnoreSpace && i < find.Length - 1) sb.Append(@"\s*");
            }
            var core = sb.ToString() + tail;
            // {*}가 끝에 있으면 남은 글자를 모두 (게으른 .+? 가 한 글자만 먹지 않게)
            if (slots) core = Regex.Replace(core, @"\(\?<(s\d+)>\.\+\?\)(\(\?!.*\))?$", "(?<$1>.+)$2");
            var pattern = o.Whole || slots ? "^" + core + "$" : core;
            var opt = RegexOptions.CultureInvariant | (o.MatchCase ? RegexOptions.None : RegexOptions.IgnoreCase);
            return new FindPattern { Rx = new Regex(pattern, opt), HasSlots = slots, Source = find };
        }

        public static List<FindPattern> BuildAll(string find, FindOptions o) =>
            Terms(find, o.Multi).Select(t => Build(t, o)).Where(p => p != null).ToList();

        public static bool IsMatch(string text, IEnumerable<FindPattern> ps) => text != null && ps.Any(p => p.Rx.IsMatch(text));

        /// <summary>바꾸기: 맞는 부분을 바꿀 내용으로. {*}가 있으면 그 자리만 바꾼다. 안 맞으면 null.</summary>
        public static string Replace(string text, FindPattern p, string repl)
        {
            if (text == null || p == null) return null;
            var m = p.Rx.Match(text);
            if (!m.Success) return null;
            repl = repl ?? "";
            if (p.HasSlots)
            {
                var sb = new StringBuilder(text);
                foreach (var g in m.Groups.Cast<Group>().Skip(1).Where(g => g.Success && g.Name.StartsWith("s")).OrderByDescending(g => g.Index))
                    sb.Remove(g.Index, g.Length).Insert(g.Index, repl);
                return sb.ToString();
            }
            return p.Rx.Replace(text, repl.Replace("$", "$$"));
        }

        /// <summary>같은 내용 묶기 열쇠 (대소문자·띄어쓰기 구분 여부)</summary>
        public static string Key(string text, bool matchCase, bool ignoreSpace)
        {
            var t = text ?? "";
            if (ignoreSpace) t = Regex.Replace(t, @"\s+", "");
            return matchCase ? t : t.ToUpperInvariant();
        }

        /// <summary>와일드카드 이름 조건 (쉼표로 여러 개, * ?). 빈 조건은 모두 통과.</summary>
        public static bool NameLike(string name, string patterns)
        {
            var list = TxGeom.SplitList(patterns);
            if (list.Count == 0) return true;
            return list.Any(p => Regex.IsMatch(name ?? "", "^" + Regex.Escape(p).Replace(@"\*", ".*").Replace(@"\?", ".") + "$", RegexOptions.IgnoreCase));
        }

        // ── 일부 삭제 (TXDEL) ─────────────────────────────────────────

        public static string Delete(string text, DeleteRule r)
        {
            var s = text ?? "";
            if (r.UseMarker && !string.IsNullOrEmpty(r.Marker))
                foreach (var mk in r.MarkerMulti ? TxGeom.SplitList(r.Marker) : new List<string> { r.Marker })
                    s = Cut(s, mk, r.Cut, r.MatchCase);
            if (r.UseCount)
            {
                if (r.MidFrom > 0 && r.MidCount > 0 && r.MidFrom <= s.Length)
                    s = s.Remove(r.MidFrom - 1, Math.Min(r.MidCount, s.Length - r.MidFrom + 1));
                if (r.Front > 0) s = r.Front >= s.Length ? "" : s.Substring(r.Front);
                if (r.Back > 0) s = r.Back >= s.Length ? "" : s.Substring(0, s.Length - r.Back);
            }
            switch (r.Space)
            {
                case SpaceMode.Trim: s = s.Trim(); break;
                case SpaceMode.All: s = Regex.Replace(s, @"\s+", ""); break;
                case SpaceMode.Between:
                    var chars = Regex.Replace(s, @"\s+", "");
                    s = string.Join(new string(' ', Math.Max(0, r.SpaceCount)), chars.Select(c => c.ToString()));
                    break;
            }
            s = (r.Prefix ?? "") + s + (r.Suffix ?? "");
            var b = string.IsNullOrEmpty(r.Brackets) ? "()" : r.Brackets;
            string open = b.Substring(0, 1), close = b.Length > 1 ? b.Substring(b.Length - 1) : b;
            if (r.Bracket == BracketMode.Add) s = open + s + close;
            else if (r.Bracket == BracketMode.Remove)
            {
                if (s.StartsWith(open)) s = s.Substring(1);
                if (s.EndsWith(close)) s = s.Substring(0, s.Length - 1);
            }
            return s;
        }

        private static string Cut(string s, string mk, MarkerCut cut, bool matchCase)
        {
            var cmp = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            int i = s.IndexOf(mk, cmp);
            if (i < 0) return s;
            switch (cut)
            {
                case MarkerCut.Before: return s.Substring(i);
                case MarkerCut.After: return s.Substring(0, i + mk.Length);
                case MarkerCut.MarkerBefore: return s.Substring(i + mk.Length);
                case MarkerCut.MarkerAfter: return s.Substring(0, i);
                default: return Regex.Replace(s, Regex.Escape(mk), "", matchCase ? RegexOptions.None : RegexOptions.IgnoreCase);
            }
        }

        // ── 대소문자 (TXCASE) ─────────────────────────────────────────

        public static string Case(string s, CaseMode m)
        {
            s = s ?? "";
            switch (m)
            {
                case CaseMode.Upper: return s.ToUpperInvariant();
                case CaseMode.Lower: return s.ToLowerInvariant();
                case CaseMode.Title:
                    var sb = new StringBuilder(s.Length);
                    bool start = true;
                    foreach (var c in s)
                    {
                        sb.Append(start ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c));
                        start = !char.IsLetterOrDigit(c);
                    }
                    return sb.ToString();
                default:
                    return new string(s.Select(c => char.IsUpper(c) ? char.ToLowerInvariant(c) : char.IsLower(c) ? char.ToUpperInvariant(c) : c).ToArray());
            }
        }

        // ── 자르기 (TXSPLIT) ──────────────────────────────────────────

        /// <summary>
        /// 자를 위치들 (글자 번호). marker가 비면 공백마다. before = 지정 문자 앞에서, once = 처음 한 번만.
        /// </summary>
        public static List<int> SplitAt(string s, string marker, bool before, bool once)
        {
            var res = new List<int>();
            s = s ?? "";
            if (string.IsNullOrEmpty(marker))
            {
                foreach (Match m in Regex.Matches(s, @"\s+"))
                {
                    if (m.Index == 0 || m.Index + m.Length >= s.Length) continue;
                    res.Add(m.Index + m.Length);
                    if (once) break;
                }
                return res;
            }
            int from = 0;
            while (true)
            {
                int i = s.IndexOf(marker, from, StringComparison.Ordinal);
                if (i < 0) break;
                int at = before ? i : i + marker.Length;
                if (at > 0 && at < s.Length) res.Add(at);
                if (once) break;
                from = i + marker.Length;
            }
            return res;
        }

        /// <summary>자른 조각들 (trim이면 앞뒤 공백 제거, 빈 조각은 뺀다)</summary>
        public static List<(int start, string text)> Pieces(string s, IList<int> cuts, bool trim)
        {
            var res = new List<(int, string)>();
            int prev = 0;
            foreach (var c in cuts.Concat(new[] { s.Length }).Distinct().OrderBy(x => x))
            {
                var p = s.Substring(prev, c - prev);
                int start = prev;
                if (trim) { int lead = p.Length - p.TrimStart().Length; start += lead; p = p.Trim(); }
                if (p.Length > 0) res.Add((start, p));
                prev = c;
            }
            return res;
        }

        // ── 합치기 (TXJOIN) ───────────────────────────────────────────

        public static string Join(IList<string> parts, JoinRule r)
        {
            var items = parts.Select(p => r.EachAffix ? (r.Prefix ?? "") + p + (r.Suffix ?? "") : p);
            var sep = (r.Joiner ?? "") + new string(' ', Math.Max(0, r.Spaces));
            var s = string.Join(sep, items);
            return r.EachAffix ? s : (r.Prefix ?? "") + s + (r.Suffix ?? "");
        }

        /// <summary>속성 태그: 공백 빼고 대문자, 태그에 못 쓰는 글자는 _ (빈 값이면 TAG)</summary>
        public static string Tag(string text)
        {
            var t = Regex.Replace(text ?? "", @"\s+", "").ToUpper(CultureInfo.InvariantCulture);
            t = Regex.Replace(t, @"[<>/\\"":;?*|,=`!]", "_");
            return t.Length == 0 ? "TAG" : t.Length > 255 ? t.Substring(0, 255) : t;
        }

        /// <summary>최소·최대·평균 (값이 없으면 null)</summary>
        public static (double min, double max, double avg)? Stats(IEnumerable<double> values)
        {
            var v = values.ToList();
            if (v.Count == 0) return null;
            return (v.Min(), v.Max(), v.Average());
        }

        /// <summary>비교: op = "&gt;=", "&gt;", "&lt;=", "&lt;"</summary>
        public static bool Compare(double v, string op, double x)
        {
            switch (op)
            {
                case ">": return v > x;
                case "<=": return v <= x;
                case "<": return v < x;
                default: return v >= x;
            }
        }
    }
}

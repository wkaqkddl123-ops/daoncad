using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DaonCad.General.Layer
{
    public enum CaseChange
    {
        [Core.Label("그대로")] None,
        [Core.Label("대문자로")] Upper,
        [Core.Label("소문자로")] Lower,
    }

    /// <summary>
    /// 레이어 이름 규칙 (도면과 무관한 순수 계산 — 검사용): 이름 변경(LYRN), 이름 대응표(LYRNM),
    /// 레이어 만들기(LYNEW)의 숫자·날짜 이름, 색상별 레이어 대응(LYBYC).
    /// </summary>
    public static class LayerNaming
    {
        /// <summary>캐드 레이어 이름에 쓸 수 없는 글자</summary>
        public const string Invalid = "<>/\\\":;?*|,=`";

        public static bool IsValid(string name) =>
            !string.IsNullOrWhiteSpace(name) && name.Length <= 255 && name.IndexOfAny(Invalid.ToCharArray()) < 0 && name.Trim() == name;

        /// <summary>쓸 수 없는 글자를 _로 바꾸고 앞뒤 공백을 지운다</summary>
        public static string Clean(string name)
        {
            var sb = new StringBuilder();
            foreach (var ch in (name ?? "").Trim()) sb.Append(Invalid.IndexOf(ch) >= 0 || char.IsControl(ch) ? '_' : ch);
            return sb.ToString();
        }

        public sealed class RenameRule
        {
            public string Find = "", Replace = "";
            public int DeleteFrom, DeleteCount;   // 1부터 시작하는 위치, 0이면 안 함
            public CaseChange Case;
            public string Prefix = "", Suffix = "";
            public string Middle = ""; public int MiddleAt;   // MiddleAt번째 글자 뒤에 끼움 (0 = 안 함)
            public bool Serial; public int SerialStart = 1, SerialStep = 1, SerialDigits = 2; public bool SerialAtEnd = true;
        }

        /// <summary>
        /// 이름 변경 규칙을 순서대로 적용: 교체 → 일부 삭제 → 대소문자 → 중간말 → 머리말·꼬리말 → 일련 번호.
        /// index는 고른 레이어 중 몇 번째인지 (일련 번호용).
        /// </summary>
        public static string Rename(string name, RenameRule r, int index)
        {
            var s = name;
            if (!string.IsNullOrEmpty(r.Find)) s = ReplaceIgnoreCase(s, r.Find, r.Replace ?? "");
            if (r.DeleteFrom > 0 && r.DeleteCount > 0 && r.DeleteFrom <= s.Length)
                s = s.Remove(r.DeleteFrom - 1, Math.Min(r.DeleteCount, s.Length - r.DeleteFrom + 1));
            if (r.Case == CaseChange.Upper) s = s.ToUpperInvariant();
            else if (r.Case == CaseChange.Lower) s = s.ToLowerInvariant();
            if (!string.IsNullOrEmpty(r.Middle) && r.MiddleAt > 0) s = s.Insert(Math.Min(r.MiddleAt, s.Length), r.Middle);
            s = (r.Prefix ?? "") + s + (r.Suffix ?? "");
            if (r.Serial)
            {
                var n = (r.SerialStart + index * r.SerialStep).ToString(CultureInfo.InvariantCulture).PadLeft(Math.Max(1, r.SerialDigits), '0');
                s = r.SerialAtEnd ? s + n : n + s;
            }
            return s;
        }

        private static string ReplaceIgnoreCase(string s, string find, string rep)
        {
            var sb = new StringBuilder();
            int i = 0;
            while (true)
            {
                int j = s.IndexOf(find, i, StringComparison.OrdinalIgnoreCase);
                if (j < 0) break;
                sb.Append(s, i, j - i).Append(rep);
                i = j + find.Length;
            }
            return sb.Append(s, i, s.Length - i).ToString();
        }

        /// <summary>
        /// 이름 변경 계획: (원래 이름, 새 이름). 0·외부참조 레이어는 바꾸지 않고, 쓸 수 없는 이름·변화 없는 것은 뺀다.
        /// 새 이름이 이미 있는 레이어(또는 다른 레이어의 새 이름)와 겹치면 병합 대상(merge=true)으로 표시한다.
        /// </summary>
        public static List<(string from, string to, bool merge)> Plan(IList<string> chosen, IEnumerable<string> existing, Func<string, int, string> rename)
        {
            var exist = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
            var res = new List<(string, string, bool)>();
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < chosen.Count; i++)
            {
                var from = chosen[i];
                if (from == "0" || from.IndexOf('|') >= 0) continue;
                var to = rename(from, i);
                if (!IsValid(to) || string.Equals(from, to, StringComparison.Ordinal)) continue;
                bool caseOnly = string.Equals(from, to, StringComparison.OrdinalIgnoreCase);
                bool merge = !caseOnly && (exist.Contains(to) && !chosen.Contains(to, StringComparer.OrdinalIgnoreCase) || !taken.Add(to));
                res.Add((from, to, merge));
            }
            return res;
        }

        /// <summary>
        /// 대응표 읽기 (엑셀·텍스트): 한 줄에 "원래이름 [탭 또는 쉼표] 새이름 [색상]". 머리글·빈 줄은 건너뛴다.
        /// </summary>
        public static List<(string from, string to, short? color)> ParseMap(IEnumerable<string[]> rows)
        {
            var res = new List<(string, string, short?)>();
            foreach (var r in rows)
            {
                if (r == null || r.Length < 2) continue;
                var from = (r[0] ?? "").Trim();
                var to = (r[1] ?? "").Trim();
                if (from.Length == 0 || to.Length == 0) continue;
                if (from == "원본" || from == "원래 이름" || from.Equals("from", StringComparison.OrdinalIgnoreCase)) continue;
                short? color = null;
                if (r.Length > 2 && short.TryParse((r[2] ?? "").Trim(), out var c) && c >= 1 && c <= 255) color = c;
                res.Add((from, to, color));
            }
            return res;
        }

        public static IEnumerable<string[]> SplitLines(string text) =>
            (text ?? "").Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0)
                .Select(l => l.IndexOf('\t') >= 0 ? l.Split('\t') : l.Split(','));

        /// <summary>숫자 범위 레이어: 이름 = 머리말+숫자+꼬리말, 색 = 숫자 (1~255)</summary>
        public static List<(string name, short color)> Numbered(int from, int to, string prefix, string suffix)
        {
            var res = new List<(string, short)>();
            from = Math.Max(1, from); to = Math.Min(255, to);
            for (int i = from; i <= to; i++) res.Add(((prefix ?? "") + i + (suffix ?? ""), (short)i));
            return res;
        }

        public static string Today(DateTime now) => now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

        /// <summary>
        /// 색상별 레이어 대응: "1=벽, 2=문" 또는 줄마다 "1 벽". 없는 색은 자동 이름(머리말+번호).
        /// </summary>
        public static Dictionary<int, string> ParseColorMap(string text)
        {
            var map = new Dictionary<int, string>();
            foreach (var raw in (text ?? "").Replace("\r", "").Split('\n', ';', ','))
            {
                var t = raw.Trim();
                if (t.Length == 0) continue;
                int k = t.IndexOfAny(new[] { '=', ' ', '\t', ':' });
                if (k <= 0) continue;
                if (!int.TryParse(t.Substring(0, k).Trim(), out var c) || c < 1 || c > 255) continue;
                var name = t.Substring(k + 1).Trim(' ', '=', ':', '\t');
                if (name.Length > 0) map[c] = name;
            }
            return map;
        }

        public static string ColorLayer(int color, Dictionary<int, string> map, string prefix) =>
            map != null && map.TryGetValue(color, out var n) ? n : (prefix ?? "") + color;

        /// <summary>
        /// 색상 글자 읽기: "1"~"255" = 색 번호, "R,G,B" = 트루컬러. 틀리면 false.
        /// </summary>
        public static bool ParseColor(string text, out int aci, out byte r, out byte g, out byte b)
        {
            aci = -1; r = g = b = 0;
            var t = (text ?? "").Trim();
            var parts = t.Split(',');
            if (parts.Length == 3)
                return byte.TryParse(parts[0].Trim(), out r) && byte.TryParse(parts[1].Trim(), out g) && byte.TryParse(parts[2].Trim(), out b);
            return int.TryParse(t, out aci) && aci >= 1 && aci <= 255;
        }

        /// <summary>선가중치 글자: "기본값"/빈칸 = -3, "0.25" = 25 (1/100 mm). 틀리면 null.</summary>
        public static int? ParseLineWeight(string text)
        {
            var t = (text ?? "").Trim();
            if (t.Length == 0 || t == "기본값" || t.Equals("default", StringComparison.OrdinalIgnoreCase)) return -3;
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var mm) || mm < 0) return null;
            int v = (int)Math.Round(mm < 3 ? mm * 100 : mm);
            int[] valid = { 0, 5, 9, 13, 15, 18, 20, 25, 30, 35, 40, 50, 53, 60, 70, 80, 90, 100, 106, 120, 140, 158, 200, 211 };
            return valid.OrderBy(x => Math.Abs(x - v)).First();
        }

        public const string LineWeightOptions = "기본값,0.00,0.05,0.09,0.13,0.15,0.18,0.20,0.25,0.30,0.35,0.40,0.50,0.53,0.60,0.70,0.80,0.90,1.00,1.06,1.20,1.40,1.58,2.00,2.11";

        /// <summary>윈도우 탐색기처럼 숫자를 숫자로 비교하는 정렬 (A2 &lt; A10)</summary>
        public sealed class NaturalComparer : IComparer<string>
        {
            public static readonly NaturalComparer Instance = new NaturalComparer();
            public int Compare(string a, string b)
            {
                a = a ?? ""; b = b ?? "";
                int i = 0, j = 0;
                while (i < a.Length && j < b.Length)
                {
                    if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                    {
                        int si = i, sj = j;
                        while (i < a.Length && char.IsDigit(a[i])) i++;
                        while (j < b.Length && char.IsDigit(b[j])) j++;
                        var na = a.Substring(si, i - si).TrimStart('0');
                        var nb = b.Substring(sj, j - sj).TrimStart('0');
                        if (na.Length != nb.Length) return na.Length.CompareTo(nb.Length);
                        int c = string.CompareOrdinal(na, nb);
                        if (c != 0) return c;
                    }
                    else
                    {
                        int c = char.ToUpperInvariant(a[i]).CompareTo(char.ToUpperInvariant(b[j]));
                        if (c != 0) return c;
                        i++; j++;
                    }
                }
                return (a.Length - i).CompareTo(b.Length - j);
            }
        }
    }
}

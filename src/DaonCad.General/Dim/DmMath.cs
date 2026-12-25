using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace DaonCad.General.Dm
{
    /// <summary>치수 수정 계산 (AutoCAD 없이 검사 가능) — 간격 맞추기, 나누기·등분 위치, 합치기 범위, 좁은 치수 판정, 문자 재지정</summary>
    public static class DmMath
    {
        /// <summary>
        /// 치수선 간격 맞추기: 기준 치수선에서 잰 거리들(offsets, + 위 − 아래)을 같은 줄(오차 tol)끼리 묶고,
        /// 기준에 가까운 줄부터 gap 간격으로 다시 놓은 새 거리. 기준과 같은 줄(0 근처)은 0.
        /// </summary>
        public static double[] Space(IList<double> offsets, double gap, double tol)
        {
            var res = new double[offsets.Count];
            foreach (int sign in new[] { 1, -1 })
            {
                var idx = Enumerable.Range(0, offsets.Count).Where(i => offsets[i] * sign > tol).OrderBy(i => Math.Abs(offsets[i])).ToList();
                int level = 0;
                double last = double.NaN;
                foreach (var i in idx)
                {
                    if (double.IsNaN(last) || Math.Abs(Math.Abs(offsets[i]) - last) > tol) { level++; last = Math.Abs(offsets[i]); }
                    res[i] = sign * level * gap;
                }
            }
            return res;
        }

        /// <summary>등분 비율들 (n등분이면 1/n, 2/n …, 끝 제외)</summary>
        public static List<double> Equal(int n) => Enumerable.Range(1, Math.Max(n, 1) - 1).Select(i => (double)i / n).ToList();

        /// <summary>나눌 비율: 길이 len 치수에 거리 t들 (0~len 안만, 정렬, 겹침 제거)</summary>
        public static List<double> Cuts(double len, IEnumerable<double> t)
        {
            if (len <= 1e-12) return new List<double>();
            return t.Where(x => x > len * 1e-6 && x < len * (1 - 1e-6)).Select(x => x / len).OrderBy(x => x)
                .Aggregate(new List<double>(), (acc, x) => { if (acc.Count == 0 || x - acc[acc.Count - 1] > 1e-9) acc.Add(x); return acc; });
        }

        /// <summary>치수 문자 재지정: &lt;&gt;가 있으면 유지(keep), 아니면 빈 값</summary>
        public static string KeepOverride(string text, bool keep) =>
            keep && !string.IsNullOrEmpty(text) && text.Contains("<>") ? text : "";

        /// <summary>재지정 문자들의 숫자 합 (하나라도 숫자가 아니면 null)</summary>
        public static double? SumOverrides(IEnumerable<string> texts)
        {
            double sum = 0;
            foreach (var t in texts)
            {
                var s = Regex.Replace(t ?? "", @"\\[A-Za-z][^;]*;|[{}]", "").Replace(",", "").Trim();
                if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) return null;
                sum += v;
            }
            return sum;
        }

        /// <summary>좁은 치수인지: 치수 길이 ≤ 문자 길이(또는 90° 문자면 높이) × 배수</summary>
        public static bool Narrow(double length, double textWidth, double textHeight, bool rotated90, double mulFlat, double mulRot) =>
            rotated90 ? length <= textHeight * Math.Max(1, mulRot) : length <= textWidth * Math.Max(1, mulFlat);

        /// <summary>치수 문자를 아래로 (\X 줄바꿈) 또는 다시 위로 — 바뀐 재지정 문자</summary>
        public static string ToggleBelow(string text)
        {
            text = text ?? "";
            if (text.StartsWith("\\X")) return text.Substring(2) == "<>" ? "" : text.Substring(2);
            return "\\X" + (string.IsNullOrEmpty(text) ? "<>" : text);
        }

        /// <summary>줄바꿈(\X, \P) 지우기</summary>
        public static string StripBreaks(string text) => Regex.Replace(text ?? "", @"\\[XP]", "");

        /// <summary>축척 입력 해석: "2x" = 지금 축척의 2배, "100" = 100 (못 읽으면 null)</summary>
        public static double? ParseScale(string s, double current)
        {
            s = (s ?? "").Trim().ToLowerInvariant();
            bool mul = s.EndsWith("x");
            if (mul) s = s.Substring(0, s.Length - 1);
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) || v <= 0) return null;
            return mul ? current * v : v;
        }

        /// <summary>
        /// 같은 자리로 볼 좌표 묶기: 정렬한 값들에서 tol 안에 있는 것은 하나로 (첫 값 대표). 정렬된 대표 값 목록.
        /// </summary>
        public static List<double> Distinct(IEnumerable<double> values, double tol)
        {
            var res = new List<double>();
            foreach (var v in values.OrderBy(x => x))
                if (res.Count == 0 || v - res[res.Count - 1] > tol) res.Add(v);
            return res;
        }

        /// <summary>
        /// 연속 구간 길이들을 같은 길이끼리 묶기 (같은 간격 등분 표기): (시작 번호, 개수, 길이) 목록.
        /// </summary>
        public static List<(int start, int count, double len)> Runs(IList<double> lengths, double tol)
        {
            var res = new List<(int, int, double)>();
            for (int i = 0; i < lengths.Count;)
            {
                int j = i + 1;
                while (j < lengths.Count && Math.Abs(lengths[j] - lengths[i]) <= tol) j++;
                res.Add((i, j - i, lengths[i]));
                i = j;
            }
            return res;
        }

        /// <summary>
        /// 등분 간격 문자 "4@250=1000". 나눠지지 않으면 roundUp이면 올림 개수, 아니면 null. spaces = 단어 사이 공백.
        /// split이면 "n@s\X=전체" (위·아래 분리).
        /// </summary>
        public static string EqualText(double len, double step, string mark, bool total, bool roundUp, bool thousands, int spaces, bool split = false)
        {
            if (step <= 1e-12 || len <= 1e-12) return null;
            double q = len / step;
            int n = (int)Math.Round(q);
            if (Math.Abs(q - n) > 1e-6)
            {
                if (!roundUp) return null;
                n = (int)Math.Ceiling(q - 1e-9);
            }
            string F(double v) => thousands ? v.ToString("#,##0.###", CultureInfo.InvariantCulture) : v.ToString("0.###", CultureInfo.InvariantCulture);
            var sp = new string(' ', Math.Max(0, spaces));
            var head = $"{n}{sp}{(string.IsNullOrEmpty(mark) ? "@" : mark)}{sp}{F(step)}";
            if (!total) return head;
            return head + (split ? "\\X" : sp) + "=" + sp + F(n * step);
        }

        /// <summary>
        /// 번호 증분: 숫자면 +k, 영문이면 A→B … Z→AA (AB → AC). 숫자 자릿수(0 채움)는 유지.
        /// </summary>
        public static string NextLabel(string start, int k)
        {
            start = (start ?? "1").Trim();
            if (start.Length == 0) start = "1";
            if (start.All(char.IsDigit))
                return (long.Parse(start, CultureInfo.InvariantCulture) + k).ToString(new string('0', start.Length), CultureInfo.InvariantCulture);
            if (start.All(c => c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z'))
            {
                bool lower = char.IsLower(start[0]);
                long v = 0;
                foreach (var c in start.ToUpperInvariant()) v = v * 26 + (c - 'A' + 1);
                v += k;
                var sb = new System.Text.StringBuilder();
                while (v > 0) { v--; sb.Insert(0, (char)('A' + v % 26)); v /= 26; }
                return lower ? sb.ToString().ToLowerInvariant() : sb.ToString();
            }
            return start + k;
        }

        /// <summary>
        /// 대각 두 점 수평·수직 치수 위치 (HV): mode 1~6. (수평 치수가 위쪽인지, 수직 치수가 왼쪽인지)
        /// 1 = 수평 동적·시작점 쪽 수직, 2 = 수평 동적·대각점 쪽 수직, 3 위·왼, 4 위·오른, 5 아래·왼, 6 아래·오른.
        /// </summary>
        public static (bool top, bool left) HvSides(int mode, double x1, double y1, double x2, double y2)
        {
            switch (mode)
            {
                case 3: return (true, true);
                case 4: return (true, false);
                case 5: return (false, true);
                case 6: return (false, false);
                case 2: return (y1 > y2, x2 < x1);
                default: return (y1 > y2, x1 < x2);
            }
        }

        /// <summary>문자 각도를 거꾸로 (0 ↔ π)</summary>
        public static double Flip(double a)
        {
            a = (a + Math.PI) % (2 * Math.PI);
            return a < 0 ? a + 2 * Math.PI : a;
        }
    }
}

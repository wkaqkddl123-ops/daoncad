using System;
using System.Globalization;
using DaonCad.Core;

namespace DaonCad.Civil
{
    public enum StationKind
    {
        [Label("STA (0+000.000)")] Sta,
        [Label("NO (NO.0+00.00)")] No,
    }

    /// <summary>측점 ↔ 누가거리 변환. STA는 km+m, NO는 번호×간격+나머지.</summary>
    public static class Station
    {
        /// <param name="prefix">true면 "STA." / "NO." 머리말을 붙인다</param>
        public static string Format(double dist, StationKind kind, double noInterval, int decimals = 3, bool prefix = false)
        {
            // 먼저 표시 정밀도로 반올림해야 999.9996과 19.999가 다음 측점으로 넘어간다.
            int digits = Math.Min(kind == StationKind.No ? 2 : 12, Math.Max(0, decimals));
            string head = !prefix ? "" : kind == StationKind.No ? "NO." : "STA.";
            return Alignment.AlignMath.StaText(dist, kind, noInterval, digits, head, dropPlusZero: true);
        }

        /// <summary>"1+803.6", "STA.1+803.600", "NO.5+10", "1803.6" → 누가거리. 실패하면 null.</summary>
        public static double? Parse(string s, StationKind kind, double noInterval)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = s.Trim().ToUpperInvariant();
            // 머리말이 있으면 설정보다 머리말을 따른다 (STA 설정에서 "NO.3+5" 입력 등)
            bool noPrefix = s.StartsWith("NO");
            if (noPrefix) kind = StationKind.No;
            else if (s.StartsWith("STA")) kind = StationKind.Sta;
            s = s.Replace("STA", "").Replace("NO", "").Replace(" ", "").TrimStart('.');
            bool neg = s.StartsWith("-");
            if (neg) s = s.Substring(1);

            double result;
            int plus = s.IndexOf('+');
            if (plus >= 0)
            {
                if (!TryNum(s.Substring(0, plus), out var a)) return null;
                var restText = s.Substring(plus + 1);
                double b = 0;
                if (restText.Length > 0 && !TryNum(restText, out b)) return null;
                result = (kind == StationKind.Sta ? a * 1000 : a * noInterval) + b;
            }
            else
            {
                if (!TryNum(s, out result)) return null;
                // "NO.5" = 5번 측점 (머리말 없는 숫자는 누가거리)
                if (noPrefix) result *= noInterval;
            }
            if (double.IsInfinity(result) || double.IsNaN(result)) return null;
            return neg ? -result : result;
        }

        /// <summary>엑셀 셀 값(숫자 또는 측점 문자)을 누가거리로</summary>
        public static double? FromCell(object cell, StationKind kind, double noInterval)
        {
            if (cell == null) return null;
            if (cell is double d) return double.IsNaN(d) || double.IsInfinity(d) ? (double?)null : d;
            return Parse(Convert.ToString(cell, CultureInfo.InvariantCulture), kind, noInterval);
        }

        private static bool TryNum(string s, out double v) =>
            double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
    }
}

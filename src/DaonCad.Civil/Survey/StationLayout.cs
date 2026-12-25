using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DaonCad.Civil.Survey
{
    /// <summary>
    /// DS008·STAGRD 공용 측점·오프셋 배치 계산. AutoCAD 타입 미사용(순수) → 단위 테스트 가능.
    /// </summary>
    public static class StationLayout
    {
        /// <summary>
        /// 기준선 위 측점 거리 목록 (기준선 시작부터의 거리, 0 ~ length).
        /// startDist = 첫 측점 위치, interval 간격, count ≤ 0 이면 끝까지, includeEnd 면 끝점을 마지막 측점으로 추가.
        /// snapToInterval 이면 시작 측점값(startSta)이 간격 배수가 아닐 때 다음 배수부터 찍는다 (예: 시작 0+013, 간격 20 → 0+013, 0+020, 0+040 …).
        /// </summary>
        public static List<double> Distances(double length, double startDist, double interval, int count, bool includeEnd,
            double startSta = 0, bool snapToInterval = false)
        {
            var list = new List<double>();
            if (length <= 0 || interval <= 0 || startDist > length + 1e-9) return list;
            startDist = Math.Max(0, startDist);
            int max = count > 0 ? count : int.MaxValue;
            list.Add(startDist);
            double first = interval;
            if (snapToInterval)
            {
                double next = Math.Ceiling((startSta + 1e-9) / interval) * interval;
                first = next - startSta;
                if (first < 1e-6) first = interval;
            }
            for (double d = startDist + first; d <= length + 1e-9 && list.Count < max; d += interval)
                list.Add(Math.Min(d, length));
            if (includeEnd && list.Count < max && length - list[list.Count - 1] > 1e-6) list.Add(length);
            return list;
        }

        /// <summary>
        /// "-10,-5,0,5,10" 또는 "L10,L5,C,R5,R10" 또는 "10" (= ±10) → 정렬된 오프셋(좌 음수). 잘못된 항목은 건너뜀.
        /// 부호·L/R 없는 양수 하나만 있으면 좌·우 대칭으로 본다.
        /// </summary>
        public static List<double> ParseOffsets(string s)
        {
            var set = new SortedSet<double>();
            var items = (s ?? "").Split(new[] { ',', ';', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim().ToUpperInvariant()).ToList();
            bool symmetric = items.Count > 0 && items.All(x => x.Length > 0 && char.IsDigit(x[0]));
            foreach (var it in items)
            {
                if (it == "C" || it == "CL") { set.Add(0); continue; }
                double sign = 1; string num = it;
                if (it.StartsWith("L")) { sign = -1; num = it.Substring(1); }
                else if (it.StartsWith("R")) num = it.Substring(1);
                if (!double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) continue;
                v = Math.Round(sign * v, 6);
                set.Add(v);
                if (symmetric && v > 0) set.Add(-v);
            }
            return set.ToList();
        }

        /// <summary>좌측 폭~우측 폭을 step 간격으로 나눈 오프셋 (0 포함, 양 끝 포함)</summary>
        public static List<double> GridOffsets(double left, double right, double step)
        {
            var set = new SortedSet<double> { 0 };
            if (step <= 0) { set.Add(-Math.Abs(left)); set.Add(Math.Abs(right)); return set.ToList(); }
            for (double o = 0; o <= Math.Abs(left) + 1e-9; o += step) set.Add(-Math.Round(Math.Min(o, Math.Abs(left)), 6));
            for (double o = 0; o <= Math.Abs(right) + 1e-9; o += step) set.Add(Math.Round(Math.Min(o, Math.Abs(right)), 6));
            set.Add(-Math.Abs(left)); set.Add(Math.Abs(right));
            return set.Select(x => x == 0 ? 0 : x).Distinct().ToList();
        }

        /// <summary>오프셋 이름: 0 → "C", -10 → "L10", 5.5 → "R5.5"</summary>
        public static string OffsetName(double off) =>
            Math.Abs(off) < 1e-9 ? "C" : (off < 0 ? "L" : "R") + Math.Abs(off).ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>좌표 문자. civil = 토목 좌표(X=북 = CAD Y, Y=동 = CAD X)</summary>
        public static string CoordText(double cadX, double cadY, bool civil, int decimals, string sep = "  ")
        {
            string f = "F" + Math.Max(0, Math.Min(6, decimals));
            double x = civil ? cadY : cadX, y = civil ? cadX : cadY;
            return "X=" + x.ToString(f, CultureInfo.InvariantCulture) + sep + "Y=" + y.ToString(f, CultureInfo.InvariantCulture);
        }
    }
}

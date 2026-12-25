using System;
using System.Collections.Generic;

namespace DaonCad.Civil.Section
{
    /// <summary>
    /// 시추 지층(암선) 보간·지하수위 계산. AutoCAD 비의존 순수 로직 → 헤드리스 테스트 가능.
    /// </summary>
    public static class RockStrataMath
    {
        /// <summary>
        /// 지하수위 EL. depth는 지반 아래 깊이(m, 양수). depth&lt;=0 이면 지하수위 없음(null).
        /// </summary>
        public static double? GwlEl(double groundEl, double depthBelowGround)
            => depthBelowGround > 0 ? groundEl - depthBelowGround : (double?)null;

        /// <summary>
        /// 오프셋 오름차순으로 정렬된 (off, el) 점들 사이에서 offset 위치의 값을 선형 보간한다.
        /// 범위를 벗어나면 양 끝값으로 클램프한다.
        /// </summary>
        public static double InterpolateLinear(IReadOnlyList<(double off, double el)> pts, double offset)
        {
            if (pts == null || pts.Count == 0) throw new ArgumentException("점이 없습니다.", nameof(pts));
            if (pts.Count == 1) return pts[0].el;
            if (offset <= pts[0].off) return pts[0].el;
            if (offset >= pts[pts.Count - 1].off) return pts[pts.Count - 1].el;
            for (int i = 1; i < pts.Count; i++)
            {
                if (offset <= pts[i].off)
                {
                    double x0 = pts[i - 1].off, x1 = pts[i].off;
                    double y0 = pts[i - 1].el, y1 = pts[i].el;
                    if (Math.Abs(x1 - x0) < 1e-12) return y1;
                    double t = (offset - x0) / (x1 - x0);
                    return y0 + t * (y1 - y0);
                }
            }
            return pts[pts.Count - 1].el;
        }

        /// <summary>
        /// 지층선을 곡선(Catmull-Rom)으로 매끄럽게 샘플링한다.
        /// 점이 3개 미만이거나 step&lt;=0 이면 입력을 그대로 복사해 반환(직선과 동일).
        /// 반환 점들의 off는 단조 증가하며, 입력 꼭짓점을 모두 지난다(통과 보간).
        /// </summary>
        public static List<(double off, double el)> CatmullRom(IReadOnlyList<(double off, double el)> pts, double step)
        {
            var outPts = new List<(double, double)>();
            if (pts == null || pts.Count == 0) return outPts;
            if (pts.Count < 3 || step <= 0)
            {
                foreach (var p in pts) outPts.Add(p);
                return outPts;
            }

            for (int i = 0; i < pts.Count - 1; i++)
            {
                var p0 = pts[i == 0 ? 0 : i - 1];
                var p1 = pts[i];
                var p2 = pts[i + 1];
                var p3 = pts[i + 2 < pts.Count ? i + 2 : pts.Count - 1];

                double segLen = Math.Abs(p2.off - p1.off);
                int n = Math.Max(1, (int)Math.Ceiling(segLen / step));
                for (int k = 0; k < n; k++)
                {
                    double t = (double)k / n;
                    outPts.Add(CatmullPoint(p0, p1, p2, p3, t));
                }
            }
            outPts.Add(pts[pts.Count - 1]);
            return outPts;
        }

        private static (double, double) CatmullPoint(
            (double off, double el) p0, (double off, double el) p1,
            (double off, double el) p2, (double off, double el) p3, double t)
        {
            double t2 = t * t, t3 = t2 * t;
            double x = 0.5 * ((2 * p1.off) + (-p0.off + p2.off) * t +
                        (2 * p0.off - 5 * p1.off + 4 * p2.off - p3.off) * t2 +
                        (-p0.off + 3 * p1.off - 3 * p2.off + p3.off) * t3);
            double y = 0.5 * ((2 * p1.el) + (-p0.el + p2.el) * t +
                        (2 * p0.el - 5 * p1.el + 4 * p2.el - p3.el) * t2 +
                        (-p0.el + 3 * p1.el - 3 * p2.el + p3.el) * t3);
            return (x, y);
        }
    }
}

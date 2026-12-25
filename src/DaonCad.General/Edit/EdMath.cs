using System;
using System.Collections.Generic;
using System.Linq;

namespace DaonCad.General.Ed
{
    /// <summary>
    /// 편집(Edit) 74개 명령어 기하/수학 연산 엔진 (순수 연산, 단위 테스트 가능)
    /// </summary>
    public static class EdMath
    {
        public struct Pt2
        {
            public double X, Y;
            public Pt2(double x, double y) { X = x; Y = y; }
            public double Dist(Pt2 other) => Math.Sqrt((X - other.X) * (X - other.X) + (Y - other.Y) * (Y - other.Y));
            public static Pt2 operator +(Pt2 a, Pt2 b) => new Pt2(a.X + b.X, a.Y + b.Y);
            public static Pt2 operator -(Pt2 a, Pt2 b) => new Pt2(a.X - b.X, a.Y - b.Y);
            public static Pt2 operator *(Pt2 a, double s) => new Pt2(a.X * s, a.Y * s);
        }

        // ── 1. 오프셋 계산 (DE007, DE008, DE009, DE011, DE012) ────────────────────

        /// <summary>증분 오프셋 거리 목록 생성 (DE007, DE008)</summary>
        public static List<double> GenerateOffsetDistances(double baseDist, double step, int count, bool bothSides = false)
        {
            var list = new List<double>();
            double cur = baseDist;
            for (int i = 0; i < count; i++)
            {
                list.Add(cur);
                if (bothSides) list.Add(-cur);
                cur += step;
            }
            return list;
        }

        // ── 2. 곡선/객체 변환 기하 (DE052, DE053, DE054, DE055, DE056, DE057, DE058, DE059) ──

        /// <summary>원(Circle)을 2개 호 세그먼트(Bulge=1.0) 폴리선 정점으로 변환 (DE052)</summary>
        public static (Pt2 p1, Pt2 p2, double bulge) CircleToPolylineBulge(Pt2 center, double radius)
        {
            var p1 = new Pt2(center.X - radius, center.Y);
            var p2 = new Pt2(center.X + radius, center.Y);
            return (p1, p2, 1.0); // 반원 bulge = 1.0 (tan(180/4))
        }

        /// <summary>타원(Ellipse)을 N개 근사 폴리선 정점 리스트로 변환 (DE055)</summary>
        public static List<Pt2> EllipseToPolyline(Pt2 center, double radiusX, double radiusY, double rotRad = 0.0, int segments = 36)
        {
            var pts = new List<Pt2>();
            int n = Math.Max(12, segments);
            double cosRot = Math.Cos(rotRad), sinRot = Math.Sin(rotRad);

            for (int i = 0; i < n; i++)
            {
                double theta = 2.0 * Math.PI * i / n;
                double x = radiusX * Math.Cos(theta);
                double y = radiusY * Math.Sin(theta);
                double rx = x * cosRot - y * sinRot;
                double ry = x * sinRot + y * cosRot;
                pts.Add(new Pt2(center.X + rx, center.Y + ry));
            }
            return pts;
        }

        // ── 3. 정점 편집 및 단순화 (DE070, DE072, DE073, DE069) ─────────────────

        /// <summary>선분 리스트 반전 (선 방향 바꾸기)</summary>
        public static List<Pt2> ReversePoints(IList<Pt2> pts)
        {
            if (pts == null) return new List<Pt2>();
            var res = new List<Pt2>(pts);
            res.Reverse();
            return res;
        }

        /// <summary>지정 인덱스에 새 정점 삽입 (DE070)</summary>
        public static List<Pt2> InsertVertex(IList<Pt2> pts, int index, Pt2 newPt)
        {
            var res = new List<Pt2>(pts);
            int idx = Math.Max(0, Math.Min(res.Count, index));
            res.Insert(idx, newPt);
            return res;
        }

        /// <summary>최근접 정점 삭제 (DE072)</summary>
        public static List<Pt2> RemoveClosestVertex(IList<Pt2> pts, Pt2 pickPt, out int removedIndex)
        {
            removedIndex = -1;
            if (pts == null || pts.Count <= 2) return pts != null ? new List<Pt2>(pts) : new List<Pt2>();

            double minDist = double.MaxValue;
            for (int i = 0; i < pts.Count; i++)
            {
                double d = pts[i].Dist(pickPt);
                if (d < minDist) { minDist = d; removedIndex = i; }
            }

            var res = new List<Pt2>(pts);
            if (removedIndex >= 0) res.RemoveAt(removedIndex);
            return res;
        }

        /// <summary>더글라스-포이커(Douglas-Peucker) 폴리선 정점 단순화 (DE073)</summary>
        public static List<Pt2> SimplifyPolyline(IList<Pt2> pts, double tolerance)
        {
            if (pts == null || pts.Count < 3 || tolerance <= 1e-9)
                return pts != null ? new List<Pt2>(pts) : new List<Pt2>();

            return DouglasPeucker(pts, 0, pts.Count - 1, tolerance);
        }

        private static List<Pt2> DouglasPeucker(IList<Pt2> pts, int first, int last, double tol)
        {
            double maxDist = 0.0;
            int index = first;
            var p1 = pts[first];
            var p2 = pts[last];

            for (int i = first + 1; i < last; i++)
            {
                double dist = PerpendicularDistance(pts[i], p1, p2);
                if (dist > maxDist)
                {
                    maxDist = dist;
                    index = i;
                }
            }

            if (maxDist > tol)
            {
                var left = DouglasPeucker(pts, first, index, tol);
                var right = DouglasPeucker(pts, index, last, tol);
                var result = new List<Pt2>(left);
                result.RemoveAt(result.Count - 1);
                result.AddRange(right);
                return result;
            }
            return new List<Pt2> { pts[first], pts[last] };
        }

        private static double PerpendicularDistance(Pt2 pt, Pt2 line1, Pt2 line2)
        {
            double dx = line2.X - line1.X, dy = line2.Y - line1.Y;
            double lenSq = dx * dx + dy * dy;
            if (lenSq < 1e-12) return pt.Dist(line1);
            return Math.Abs((pt.X - line1.X) * dy - (pt.Y - line1.Y) * dx) / Math.Sqrt(lenSq);
        }

        // ── 4. 해치 패턴 파라미터 (DE040: 벽돌/타일 패턴) ──────────────────────

        public struct BrickPatternDef
        {
            public double BrickWidth;   // 벽돌 가로 (mm)
            public double BrickHeight;  // 벽돌 세로 (mm)
            public double JointWidth;   // 줄눈 너비 (mm)
            public double ShiftRatio;   // 엇갈림 비율 (기본 0.5)

            public string GeneratePatString(string patternName = "BRICK_CUSTOM")
            {
                double w = BrickWidth + JointWidth;
                double h = BrickHeight + JointWidth;
                double shift = w * ShiftRatio;
                // AutoCAD PAT 형식 라인 정의:
                // angle, x-origin, y-origin, delta-x, delta-y, dash, space
                return $"*{patternName}, Custom Brick Pattern\n0, 0,0, 0,{h:F2}, {w:F2}, 0\n90, 0,0, {h:F2},{shift:F2}, {BrickHeight:F2}, -{JointWidth:F2}\n";
            }
        }
    }
}

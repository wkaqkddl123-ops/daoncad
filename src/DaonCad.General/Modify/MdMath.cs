using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace DaonCad.General.Md
{
    /// <summary>
    /// 수정(Modify) 88개 명령어의 기하/수학/변환 핵심 엔진 (순수 연산, 단위 테스트 가능)
    /// </summary>
    public static class MdMath
    {
        // ── 1. 기본 기하 구조체 ─────────────────────────────────────────────

        public struct Pt2
        {
            public double X, Y;
            public Pt2(double x, double y) { X = x; Y = y; }
            public double Dist(Pt2 other) => Math.Sqrt((X - other.X) * (X - other.X) + (Y - other.Y) * (Y - other.Y));
            public double DistSq(Pt2 other) => (X - other.X) * (X - other.X) + (Y - other.Y) * (Y - other.Y);
            public static Pt2 operator +(Pt2 a, Pt2 b) => new Pt2(a.X + b.X, a.Y + b.Y);
            public static Pt2 operator -(Pt2 a, Pt2 b) => new Pt2(a.X - b.X, a.Y - b.Y);
            public static Pt2 operator *(Pt2 a, double s) => new Pt2(a.X * s, a.Y * s);
            public static Pt2 operator /(Pt2 a, double s) => new Pt2(a.X / s, a.Y / s);
        }

        public struct BoundingBox2d
        {
            public double MinX, MinY, MaxX, MaxY;
            public BoundingBox2d(double minX, double minY, double maxX, double maxY)
            {
                MinX = minX; MinY = minY; MaxX = maxX; MaxY = maxY;
            }
            public double Width => Math.Max(0, MaxX - MinX);
            public double Height => Math.Max(0, MaxY - MinY);
            public Pt2 Center => new Pt2((MinX + MaxX) / 2.0, (MinY + MaxY) / 2.0);
            public bool Contains(Pt2 p) => p.X >= MinX - 1e-6 && p.X <= MaxX + 1e-6 && p.Y >= MinY - 1e-6 && p.Y <= MaxY + 1e-6;
        }

        // ── 2. 경계 (DG001, DG002) 다각형 내외 판정 & 클리핑 ───────────────────

        /// <summary>점의 다각형 내부 포함 여부 (Ray Casting)</summary>
        public static bool PointInPolygon(Pt2 pt, IList<Pt2> poly)
        {
            if (poly == null || poly.Count < 3) return false;
            bool inside = false;
            int n = poly.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                if (((poly[i].Y > pt.Y) != (poly[j].Y > pt.Y)) &&
                    (pt.X < (poly[j].X - poly[i].X) * (pt.Y - poly[i].Y) / (poly[j].Y - poly[i].Y + 1e-12) + poly[i].X))
                {
                    inside = !inside;
                }
            }
            return inside;
        }

        /// <summary>다각형 외곽 바운딩 박스</summary>
        public static BoundingBox2d GetBounds(IEnumerable<Pt2> pts)
        {
            double minX = double.MaxValue, minY = double.MaxValue;
            double maxX = double.MinValue, maxY = double.MinValue;
            foreach (var p in pts)
            {
                if (p.X < minX) minX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.X > maxX) maxX = p.X;
                if (p.Y > maxY) maxY = p.Y;
            }
            return new BoundingBox2d(minX, minY, maxX, maxY);
        }

        // ── 3. 선분 교차 및 분할 (DG017, DG023, DG014, DG015, DG016) ─────────────────

        /// <summary>두 2D 선분의 교차점 계산 (교차하지 않으면 null)</summary>
        public static Pt2? LineSegmentIntersection(Pt2 p1, Pt2 p2, Pt2 p3, Pt2 p4, double tol = 1e-6)
        {
            double d = (p2.X - p1.X) * (p4.Y - p3.Y) - (p2.Y - p1.Y) * (p4.X - p3.X);
            if (Math.Abs(d) < tol) return null; // 평행

            double u = ((p3.X - p1.X) * (p4.Y - p3.Y) - (p3.Y - p1.Y) * (p4.X - p3.X)) / d;
            double v = ((p3.X - p1.X) * (p2.Y - p1.Y) - (p3.Y - p1.Y) * (p2.X - p1.X)) / d;

            if (u >= -tol && u <= 1.0 + tol && v >= -tol && v <= 1.0 + tol)
            {
                return new Pt2(p1.X + u * (p2.X - p1.X), p1.Y + u * (p2.Y - p1.Y));
            }
            return null;
        }

        /// <summary>선분 위에 점 투영 (수선의 발 및 t 파라미터 [0..1])</summary>
        public static (Pt2 proj, double t) ProjectToSegment(Pt2 pt, Pt2 p1, Pt2 p2)
        {
            double dx = p2.X - p1.X, dy = p2.Y - p1.Y;
            double lenSq = dx * dx + dy * dy;
            if (lenSq < 1e-12) return (p1, 0.0);
            double t = ((pt.X - p1.X) * dx + (pt.Y - p1.Y) * dy) / lenSq;
            double clampedT = Math.Max(0.0, Math.Min(1.0, t));
            return (new Pt2(p1.X + clampedT * dx, p1.Y + clampedT * dy), clampedT);
        }

        /// <summary>
        /// 선분을 분할 점들의 t 매개변수에 따라 정렬하여 여러 구간의 하위 선분으로 분할
        /// </summary>
        public static List<(Pt2 start, Pt2 end)> SplitSegment(Pt2 p1, Pt2 p2, IEnumerable<Pt2> splitPoints, double tol = 1e-4)
        {
            var tList = new List<double> { 0.0, 1.0 };
            double dx = p2.X - p1.X, dy = p2.Y - p1.Y;
            double lenSq = dx * dx + dy * dy;
            if (lenSq > 1e-12)
            {
                foreach (var sp in splitPoints)
                {
                    var (proj, t) = ProjectToSegment(sp, p1, p2);
                    if (proj.Dist(sp) <= tol && t > 1e-4 && t < 1.0 - 1e-4)
                        tList.Add(t);
                }
            }
            tList.Sort();
            // 중복 제거
            var uniqueT = new List<double>();
            for (int i = 0; i < tList.Count; i++)
                if (i == 0 || tList[i] - tList[i - 1] > 1e-4)
                    uniqueT.Add(tList[i]);

            var segments = new List<(Pt2 start, Pt2 end)>();
            for (int i = 0; i < uniqueT.Count - 1; i++)
            {
                var s = new Pt2(p1.X + uniqueT[i] * dx, p1.Y + uniqueT[i] * dy);
                var e = new Pt2(p1.X + uniqueT[i + 1] * dx, p1.Y + uniqueT[i + 1] * dy);
                if (s.Dist(e) > 1e-4) segments.Add((s, e));
            }
            return segments;
        }

        // ── 4. 선 결합 및 틈새 탐색 (DG006, DG007, DG008, DG010, DG011) ──────────────

        public struct Segment2d
        {
            public Pt2 Start, End;
            public Segment2d(Pt2 start, Pt2 end) { Start = start; End = end; }
            public double Length => Start.Dist(End);
        }

        /// <summary>
        /// 끊어진 선분들을 허용 오차 내에서 체인으로 연결하여 폴리선 정점 리스트들로 결합
        /// </summary>
        public static List<List<Pt2>> JoinSegments(IList<Segment2d> segments, double gapTolerance = 1e-2)
        {
            var res = new List<List<Pt2>>();
            if (segments == null || segments.Count == 0) return res;

            var remaining = new List<Segment2d>(segments);

            while (remaining.Count > 0)
            {
                var cur = remaining[0];
                remaining.RemoveAt(0);

                var chain = new List<Pt2> { cur.Start, cur.End };
                bool extended = true;

                while (extended)
                {
                    extended = false;
                    for (int i = 0; i < remaining.Count; i++)
                    {
                        var cand = remaining[i];
                        // chain 끝과 cand 시작 일치
                        if (chain[chain.Count - 1].Dist(cand.Start) <= gapTolerance)
                        {
                            chain.Add(cand.End);
                            remaining.RemoveAt(i);
                            extended = true;
                            break;
                        }
                        // chain 끝과 cand 끝 일치 (반전)
                        if (chain[chain.Count - 1].Dist(cand.End) <= gapTolerance)
                        {
                            chain.Add(cand.Start);
                            remaining.RemoveAt(i);
                            extended = true;
                            break;
                        }
                        // chain 시작과 cand 끝 일치
                        if (chain[0].Dist(cand.End) <= gapTolerance)
                        {
                            chain.Insert(0, cand.Start);
                            remaining.RemoveAt(i);
                            extended = true;
                            break;
                        }
                        // chain 시작과 cand 시작 일치 (반전)
                        if (chain[0].Dist(cand.Start) <= gapTolerance)
                        {
                            chain.Insert(0, cand.End);
                            remaining.RemoveAt(i);
                            extended = true;
                            break;
                        }
                    }
                }
                res.Add(chain);
            }
            return res;
        }

        /// <summary>
        /// 동일 직선상의 인접/중첩 선분들을 하나의 직선으로 병합 (DG007)
        /// </summary>
        public static List<Segment2d> MergeCollinearSegments(IList<Segment2d> segs, double angleTolDeg = 0.5, double distTol = 1e-2)
        {
            var res = new List<Segment2d>();
            if (segs == null || segs.Count == 0) return res;

            var groups = new List<List<Segment2d>>();

            foreach (var s in segs)
            {
                if (s.Length < 1e-6) continue;
                double dx = s.End.X - s.Start.X, dy = s.End.Y - s.Start.Y;
                double ang = Math.Atan2(dy, dx);
                if (ang < 0) ang += Math.PI;

                bool matched = false;
                foreach (var grp in groups)
                {
                    var rep = grp[0];
                    double rdx = rep.End.X - rep.Start.X, rdy = rep.End.Y - rep.Start.Y;
                    double rang = Math.Atan2(rdy, rdx);
                    if (rang < 0) rang += Math.PI;

                    double angDiff = Math.Abs(ang - rang) * 180.0 / Math.PI;
                    if (angDiff > 180) angDiff = 360 - angDiff;
                    if (angDiff > 90) angDiff = Math.Abs(angDiff - 180);

                    if (angDiff <= angleTolDeg)
                    {
                        // 무한 직선에서의 수직 거리 확인
                        double cross1 = Math.Abs((s.Start.X - rep.Start.X) * rdy - (s.Start.Y - rep.Start.Y) * rdx) / Math.Sqrt(rdx * rdx + rdy * rdy);
                        double cross2 = Math.Abs((s.End.X - rep.Start.X) * rdy - (s.End.Y - rep.Start.Y) * rdx) / Math.Sqrt(rdx * rdx + rdy * rdy);
                        if (cross1 <= distTol && cross2 <= distTol)
                        {
                            grp.Add(s);
                            matched = true;
                            break;
                        }
                    }
                }
                if (!matched) groups.Add(new List<Segment2d> { s });
            }

            foreach (var grp in groups)
            {
                if (grp.Count == 1) { res.Add(grp[0]); continue; }
                // 축 방향으로 투영하여 min, max 점 선택
                var dir = grp[0].End - grp[0].Start;
                double len = dir.Dist(new Pt2(0, 0));
                var u = dir / (len > 1e-9 ? len : 1.0);
                var o = grp[0].Start;

                double minT = double.MaxValue, maxT = double.MinValue;
                Pt2 minPt = o, maxPt = o;

                foreach (var s in grp)
                {
                    double t1 = (s.Start.X - o.X) * u.X + (s.Start.Y - o.Y) * u.Y;
                    double t2 = (s.End.X - o.X) * u.X + (s.End.Y - o.Y) * u.Y;
                    if (t1 < minT) { minT = t1; minPt = s.Start; }
                    if (t1 > maxT) { maxT = t1; maxPt = s.Start; }
                    if (t2 < minT) { minT = t2; minPt = s.End; }
                    if (t2 > maxT) { maxT = t2; maxPt = s.End; }
                }
                res.Add(new Segment2d(minPt, maxPt));
            }

            return res;
        }

        /// <summary>
        /// 선 끝점들 사이 미세 끊어짐(틈새) 탐색 (DG010)
        /// </summary>
        public static List<(Pt2 p1, Pt2 p2, double gap)> FindGaps(IList<Segment2d> segs, double minGap = 1e-4, double maxGap = 5.0)
        {
            var gaps = new List<(Pt2 p1, Pt2 p2, double gap)>();
            if (segs == null || segs.Count < 2) return gaps;

            var endPoints = new List<Pt2>();
            foreach (var s in segs) { endPoints.Add(s.Start); endPoints.Add(s.End); }

            for (int i = 0; i < endPoints.Count; i++)
            {
                for (int j = i + 1; j < endPoints.Count; j++)
                {
                    double d = endPoints[i].Dist(endPoints[j]);
                    if (d >= minGap && d <= maxGap)
                    {
                        gaps.Add((endPoints[i], endPoints[j], d));
                    }
                }
            }
            return gaps;
        }

        // ── 5. 정렬, 복사, 증분 (DG024, DG025, DG027, DG028, DG031, DG032) ─────────────

        /// <summary>두 점 사이 등분점 및 증분 간격 복사 좌표 리스트 (DG027)</summary>
        public static List<Pt2> DividePoints(Pt2 p1, Pt2 p2, int divisions)
        {
            var res = new List<Pt2>();
            if (divisions < 1) return res;
            for (int i = 1; i < divisions; i++)
            {
                double t = (double)i / divisions;
                res.Add(new Pt2(p1.X + (p2.X - p1.X) * t, p1.Y + (p2.Y - p1.Y) * t));
            }
            return res;
        }

        /// <summary>지정 간격(pitch)으로 두 점 사이 배치할 점들 (DG027 간격 모드)</summary>
        public static List<Pt2> SpacingPoints(Pt2 p1, Pt2 p2, double pitch)
        {
            var res = new List<Pt2>();
            double totalDist = p1.Dist(p2);
            if (pitch <= 1e-6 || totalDist < pitch) return res;

            int count = (int)Math.Floor(totalDist / pitch);
            double dx = (p2.X - p1.X) / totalDist;
            double dy = (p2.Y - p1.Y) / totalDist;

            for (int i = 1; i <= count; i++)
            {
                res.Add(new Pt2(p1.X + dx * pitch * i, p1.Y + dy * pitch * i));
            }
            return res;
        }

        /// <summary>문자열 내부 숫자 자동 증분 계산 (DG028)</summary>
        public static string IncrementText(string text, int step = 1)
        {
            if (string.IsNullOrEmpty(text)) return text;
            var match = Regex.Match(text, @"(\d+)(?!.*\d)"); // 가장 마지막 숫자
            if (!match.Success) return text;

            string numStr = match.Groups[1].Value;
            if (long.TryParse(numStr, out long val))
            {
                long nextVal = val + step;
                string newNumStr = nextVal.ToString().PadLeft(numStr.Length, '0');
                return text.Substring(0, match.Index) + newNumStr + text.Substring(match.Index + match.Length);
            }
            return text;
        }

        /// <summary>사각 두 점의 정중앙 좌표 (DG025, DG031, DG032)</summary>
        public static Pt2 MidPoint(Pt2 p1, Pt2 p2) => new Pt2((p1.X + p2.X) / 2.0, (p1.Y + p2.Y) / 2.0);

        // ── 6. 기하 변환: 회전, 축척, 아이소메트릭, 미러 ───────────────────

        /// <summary>점 기준 2D 회전 (라디안)</summary>
        public static Pt2 RotatePoint(Pt2 p, Pt2 center, double angleRad)
        {
            double cos = Math.Cos(angleRad), sin = Math.Sin(angleRad);
            double dx = p.X - center.X, dy = p.Y - center.Y;
            return new Pt2(center.X + dx * cos - dy * sin, center.Y + dx * sin + dy * cos);
        }

        /// <summary>비균일 축척 변환 (DG072)</summary>
        public static Pt2 ScaleNonUniform(Pt2 p, Pt2 basePt, double scaleX, double scaleY)
        {
            return new Pt2(basePt.X + (p.X - basePt.X) * scaleX, basePt.Y + (p.Y - basePt.Y) * scaleY);
        }

        /// <summary>면적 기준 축척 계수 계산 (DG077: 현재 면적 → 목표 면적)</summary>
        public static double AreaScaleFactor(double currentArea, double targetArea)
        {
            if (currentArea <= 1e-12 || targetArea <= 1e-12) return 1.0;
            return Math.Sqrt(targetArea / currentArea);
        }

        /// <summary>
        /// 평면 2D 객체를 30도/60도 등각투영(아이소메트릭) 좌표로 변환 (DG068)
        /// plane: 0 = Top(상면, 30°/150°), 1 = Left(좌측면, 90°/150°), 2 = Right(우측면, 30°/90°)
        /// </summary>
        public static Pt2 ToIsometric(Pt2 p, Pt2 origin, int plane = 0)
        {
            double dx = p.X - origin.X, dy = p.Y - origin.Y;
            double cos30 = Math.Cos(Math.PI / 6.0); // 0.866025
            double sin30 = Math.Sin(Math.PI / 6.0); // 0.5

            double isoX = 0, isoY = 0;
            switch (plane)
            {
                case 0: // Top
                    isoX = (dx - dy) * cos30;
                    isoY = (dx + dy) * sin30;
                    break;
                case 1: // Left
                    isoX = -dx * cos30;
                    isoY = dx * sin30 + dy;
                    break;
                case 2: // Right
                    isoX = dx * cos30;
                    isoY = dx * sin30 + dy;
                    break;
            }
            return new Pt2(origin.X + isoX, origin.Y + isoY);
        }

        /// <summary>수평 또는 수직 대칭 미러 (DG067)</summary>
        public static Pt2 MirrorQuick(Pt2 p, Pt2 axisPt, bool verticalAxis)
        {
            if (verticalAxis) // X = axisPt.X 기준 좌우 대칭
                return new Pt2(2 * axisPt.X - p.X, p.Y);
            else // Y = axisPt.Y 기준 상하 대칭
                return new Pt2(p.X, 2 * axisPt.Y - p.Y);
        }

        // ── 7. 색상 변환: 회색조, 밝기, 트루컬러 (DG086) ──────────────────────

        public struct RgbColor
        {
            public byte R, G, B;
            public RgbColor(byte r, byte g, byte b) { R = r; G = g; B = b; }

            public RgbColor ToGrayscale()
            {
                byte gray = (byte)Math.Round(0.299 * R + 0.587 * G + 0.114 * B);
                return new RgbColor(gray, gray, gray);
            }

            public RgbColor AdjustBrightness(double factor) // factor: 0.5 = 어둡게, 1.5 = 밝게
            {
                byte r = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(R * factor)));
                byte g = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(G * factor)));
                byte b = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(B * factor)));
                return new RgbColor(r, g, b);
            }
        }
    }
}

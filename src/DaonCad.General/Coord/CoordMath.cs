using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DaonCad.General.Co
{
    public enum CoordSystem
    {
        [Core.Label("토목 좌표 (X=북, Y=동)")] Civil,
        [Core.Label("수학 좌표 (캐드 그대로)")] Math,
    }

    public enum LabelShape
    {
        [Core.Label("숫자만")] None,
        [Core.Label("원")] Circle,
        [Core.Label("삼각형")] Triangle,
        [Core.Label("사각형")] Square,
    }

    /// <summary>좌표 글자 만들기 설정 (XY·좌표 내보내기·표 공용)</summary>
    public sealed class CoordFormat
    {
        public CoordSystem System = CoordSystem.Civil;
        public int Decimals = 3, ZDecimals = 3;
        public bool MmToM, Thousands, Letters = true, Abs;
        public string Sep = "=", XLetter = "X", YLetter = "Y", ZLetter = "Z";

        /// <summary>표기할 (X, Y) 값: 토목이면 X=캐드 y, Y=캐드 x</summary>
        public (double x, double y) Values(double cx, double cy)
        {
            double k = MmToM ? 0.001 : 1;
            var (a, b) = System == CoordSystem.Civil ? (cy, cx) : (cx, cy);
            a *= k; b *= k;
            if (Abs) { a = Math.Abs(a); b = Math.Abs(b); }
            return (a, b);
        }

        public string Number(double v, int dec) =>
            v.ToString((Thousands ? "#,##0" : "0") + (dec > 0 ? "." + new string('0', Math.Min(dec, 10)) : ""), CultureInfo.InvariantCulture);

        /// <summary>(X 글자, Y 글자) 예: "X=1,234.500"</summary>
        public (string x, string y) Texts(double cx, double cy)
        {
            var (a, b) = Values(cx, cy);
            return (Letters ? XLetter + Sep + Number(a, Decimals) : Number(a, Decimals),
                    Letters ? YLetter + Sep + Number(b, Decimals) : Number(b, Decimals));
        }

        public string ZText(double z)
        {
            double v = (MmToM ? z * 0.001 : z);
            if (Abs) v = Math.Abs(v);
            return Letters ? ZLetter + Sep + Number(v, ZDecimals) : Number(v, ZDecimals);
        }
    }

    /// <summary>좌표 명령의 AutoCAD 없이 검사할 수 있는 계산</summary>
    public static class CoordMath
    {
        /// <summary>최근접 점 사이의 지배적인 방향으로 실제 어레이 줄 방향을 찾는다.
        /// 블록 내부 모듈 방향과 삽입 회전각이 90도 다른 도면도 처리한다.</summary>
        public static double ArrayAngle(IList<(double x, double y, string text)> points, double fallback)
        {
            var directions = new List<(double angle, double distance)>();
            for (int i = 0; i < points.Count; i++)
            {
                double best = double.PositiveInfinity, dx = 0, dy = 0;
                for (int j = 0; j < points.Count; j++)
                {
                    double x = points[j].x - points[i].x, y = points[j].y - points[i].y;
                    double distance = x * x + y * y;
                    if (i != j && distance > 1e-16 && distance < best)
                    { best = distance; dx = x; dy = y; }
                }
                if (!double.IsInfinity(best)) directions.Add((Math.Atan2(dy, dx), best));
            }
            if (directions.Count == 0) return fallback;
            double Difference(double a, double b) => Math.Abs(Math.Atan2(Math.Sin(2 * (a - b)), Math.Cos(2 * (a - b)))) / 2;
            var cluster = directions.Select(d => directions.Where(e => Difference(d.angle, e.angle) < Math.PI / 90).ToList())
                .OrderByDescending(g => g.Count).ThenBy(g => g.Average(d => d.distance)).First();
            return 0.5 * Math.Atan2(cluster.Sum(d => Math.Sin(2 * d.angle)), cluster.Sum(d => Math.Cos(2 * d.angle)));
        }

        /// <summary>어레이 기울기를 제거한 축에서 선택한 정렬 방식을 적용한다.</summary>
        public static List<int> SortArray(IList<(double x, double y, string text)> points,
            double angle, bool columns, Xl.XlTextOrder order, double tolerance)
        {
            // 좌→우 진행축으로 부호를 고정한다(180도 회전 블록도 동일 순서).
            angle = 0.5 * Math.Atan2(Math.Sin(2 * angle), Math.Cos(2 * angle));
            double ux = Math.Cos(angle), uy = Math.Sin(angle);
            var local = points.Select(p =>
            {
                double along = p.x * ux + p.y * uy;
                double left = -p.x * uy + p.y * ux;
                return columns ? (along, left, p.text) : (-left, along, p.text);
            }).ToList();
            return Xl.XlText.Sort(local, order, Math.Max(1e-9, tolerance));
        }

        /// <summary>일련 번호 글자: 머리말 + 0 채운 숫자 + 꼬리말</summary>
        public static string Serial(int start, int step, int index, int digits, string prefix, string suffix) =>
            (prefix ?? "") + (start + step * index).ToString(new string('0', Math.Max(1, digits)), CultureInfo.InvariantCulture) + (suffix ?? "");

        /// <summary>tol 안에 겹치는 점은 하나만 (처음 것)</summary>
        public static List<int> Dedupe(IList<(double x, double y)> pts, double tol)
        {
            var res = new List<int>();
            foreach (var i in Enumerable.Range(0, pts.Count))
                if (!res.Any(j => Math.Abs(pts[j].x - pts[i].x) <= tol && Math.Abs(pts[j].y - pts[i].y) <= tol)) res.Add(i);
            return res;
        }

        /// <summary>부호 있는 면적 (반시계 +)</summary>
        public static double SignedArea(IList<(double x, double y)> p)
        {
            double a = 0;
            for (int i = 0; i < p.Count; i++)
            {
                var (x1, y1) = p[i]; var (x2, y2) = p[(i + 1) % p.Count];
                a += x1 * y2 - x2 * y1;
            }
            return a / 2;
        }

        /// <summary>닫힌 다각형에서 이웃 두 변과 한 직선 위에 있는(꺾이지 않는) 꼭짓점 번호</summary>
        public static HashSet<int> Collinear(IList<(double x, double y)> p, double tolAngle = 1e-6)
        {
            var res = new HashSet<int>();
            int n = p.Count;
            if (n < 3) return res;
            for (int i = 0; i < n; i++)
            {
                var a = p[(i - 1 + n) % n]; var b = p[i]; var c = p[(i + 1) % n];
                double ux = b.x - a.x, uy = b.y - a.y, vx = c.x - b.x, vy = c.y - b.y;
                double lu = Math.Sqrt(ux * ux + uy * uy), lv = Math.Sqrt(vx * vx + vy * vy);
                if (lu < 1e-12 || lv < 1e-12) { res.Add(i); continue; }
                double cross = (ux * vy - uy * vx) / (lu * lv), dot = (ux * vx + uy * vy) / (lu * lv);
                if (Math.Abs(cross) <= tolAngle && dot > 0) res.Add(i);
            }
            return res;
        }

        /// <summary>점 (px,py)에서 가장 가까운 꼭짓점 번호</summary>
        public static int Nearest(IList<(double x, double y)> p, double px, double py) =>
            Enumerable.Range(0, p.Count).OrderBy(i => (p[i].x - px) * (p[i].x - px) + (p[i].y - py) * (p[i].y - py)).FirstOrDefault();

        /// <summary>start부터 다시 번호 매긴 순서</summary>
        public static List<int> Rotate(int count, int start) => Enumerable.Range(0, count).Select(i => (start + i) % count).ToList();

        /// <summary>
        /// 꼭짓점의 바깥(outward=true) 또는 안쪽 방향 단위 벡터: 이웃 두 변의 바깥 법선 합.
        /// 다각형 방향(시계·반시계)과 관계없이 바깥을 가리킨다.
        /// </summary>
        public static (double x, double y) Bisector(IList<(double x, double y)> p, int i, bool outward)
        {
            int n = p.Count;
            double sign = SignedArea(p) >= 0 ? 1 : -1;   // 반시계면 오른쪽 법선이 바깥
            (double, double) Normal((double x, double y) a, (double x, double y) b)
            {
                double dx = b.x - a.x, dy = b.y - a.y, l = Math.Sqrt(dx * dx + dy * dy);
                return l < 1e-12 ? (0, 0) : (sign * dy / l, -sign * dx / l);
            }
            var n1 = Normal(p[(i - 1 + n) % n], p[i]);
            var n2 = Normal(p[i], p[(i + 1) % n]);
            double x = n1.Item1 + n2.Item1, y = n1.Item2 + n2.Item2, len = Math.Sqrt(x * x + y * y);
            if (len < 1e-12) { x = n1.Item1; y = n1.Item2; len = 1; }
            double s = outward ? 1 : -1;
            return (s * x / len, s * y / len);
        }

        /// <summary>
        /// 사각 도곽 네 모서리: 겹친 점·한 직선 위 점을 빼고 꼭짓점이 넷이면 (왼쪽 아래, 오른쪽 아래, 오른쪽 위, 왼쪽 위). 아니면 null.
        /// 조금 돌아간 도곽도 된다.
        /// </summary>
        public static (double x, double y)[] RectCorners(IList<(double x, double y)> pts, double tol)
        {
            var uniq = Dedupe(pts, tol).Select(i => pts[i]).ToList();
            if (uniq.Count > 1 && Math.Abs(uniq[0].x - uniq[uniq.Count - 1].x) <= tol && Math.Abs(uniq[0].y - uniq[uniq.Count - 1].y) <= tol) uniq.RemoveAt(uniq.Count - 1);
            var skip = Collinear(uniq, 1e-4);
            var c = uniq.Where((p, i) => !skip.Contains(i)).ToList();
            if (c.Count != 4) return null;
            double cx = c.Average(p => p.x), cy = c.Average(p => p.y);
            // 반시계 순서로 놓고 x+y가 가장 작은 점(왼쪽 아래)부터
            var ccw = c.OrderBy(p => Math.Atan2(p.y - cy, p.x - cx)).ToList();
            int s = Enumerable.Range(0, 4).OrderBy(i => ccw[i].x + ccw[i].y).First();
            return Enumerable.Range(0, 4).Select(i => ccw[(s + i) % 4]).ToArray();
        }

        /// <summary>목록을 n개씩 나눈다 (n ≤ 0이면 나누지 않음)</summary>
        public static List<List<T>> Chunks<T>(IList<T> items, int n)
        {
            var res = new List<List<T>>();
            if (n <= 0) { res.Add(items.ToList()); return res; }
            for (int i = 0; i < items.Count; i += n) res.Add(items.Skip(i).Take(n).ToList());
            if (res.Count == 0) res.Add(new List<T>());
            return res;
        }

        /// <summary>도형 꼭짓점 (가운데 cx,cy, 크기 size = 한 변 또는 지름). 원은 null.</summary>
        public static List<(double x, double y)> Shape(LabelShape shape, double cx, double cy, double size)
        {
            switch (shape)
            {
                case LabelShape.Square:
                    double h = size / 2;
                    return new List<(double, double)> { (cx - h, cy - h), (cx + h, cy - h), (cx + h, cy + h), (cx - h, cy + h) };
                case LabelShape.Triangle:
                    // 무게중심이 가운데인 정삼각형
                    double r = size / Math.Sqrt(3);
                    return Enumerable.Range(0, 3).Select(i => (cx + r * Math.Cos(Math.PI / 2 + i * 2 * Math.PI / 3), cy + r * Math.Sin(Math.PI / 2 + i * 2 * Math.PI / 3))).ToList();
                default: return null;
            }
        }
    }
}

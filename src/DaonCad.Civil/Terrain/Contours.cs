using System;
using System.Collections.Generic;
using System.Linq;

namespace DaonCad.Civil.Terrain
{
    /// <summary>등고선 한 줄 (실제 좌표)</summary>
    public sealed class ContourLine
    {
        public double Level;
        public bool Closed;
        public List<(double x, double y)> Points = new List<(double x, double y)>();
    }

    /// <summary>
    /// 삼각망에서 등고선을 뽑는다. 각 삼각형에서 높이 L을 지나는 두 변의 점을 이어 선분을 만들고,
    /// 같은 변을 공유하는 선분끼리 이어 붙인다. 점의 높이가 L과 정확히 같으면 L보다 낮은 것으로 본다(겹침 방지).
    /// </summary>
    public static class ContourBuilder
    {
        public static List<ContourLine> Build(Tin tin, IList<double> levels)
        {
            var result = new List<ContourLine>();
            if (tin.TriangleCount == 0 || levels.Count == 0) return result;
            var lv = levels.Distinct().OrderBy(v => v).ToArray();

            // 높이마다 지나는 삼각형 모으기
            var perLevel = new List<int>[lv.Length];
            for (int t = 0; t < tin.TriangleCount; t++)
            {
                if (!tin.Alive[t]) continue;
                int a = tin.Triangles[3 * t], b = tin.Triangles[3 * t + 1], c = tin.Triangles[3 * t + 2];
                double lo = Math.Min(tin.Z[a], Math.Min(tin.Z[b], tin.Z[c]));
                double hi = Math.Max(tin.Z[a], Math.Max(tin.Z[b], tin.Z[c]));
                // lo ≤ L < hi 인 높이 (꼭짓점 높이 = L 이면 아래쪽으로 보므로 lo도 포함)
                int k = LowerBound(lv, lo);
                for (; k < lv.Length && lv[k] < hi; k++)
                    (perLevel[k] ?? (perLevel[k] = new List<int>())).Add(t);
            }

            for (int k = 0; k < lv.Length; k++)
                if (perLevel[k] != null) result.AddRange(Trace(tin, perLevel[k], lv[k]));
            return result;
        }

        /// <summary>a[i] ≥ v 인 첫 번호</summary>
        private static int LowerBound(double[] a, double v)
        {
            int lo = 0, hi = a.Length;
            while (lo < hi) { int m = (lo + hi) / 2; if (a[m] < v) lo = m + 1; else hi = m; }
            return lo;
        }

        private static long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

        private static IEnumerable<ContourLine> Trace(Tin tin, List<int> tris, double level)
        {
            var segs = new List<(long k1, long k2)>();
            var ends = new Dictionary<long, List<int>>();
            var pos = new Dictionary<long, (double x, double y)>();

            foreach (var t in tris)
            {
                var keys = new long[2];
                int n = 0;
                for (int i = 0; i < 3 && n < 2; i++)
                {
                    int p = tin.Triangles[3 * t + i], q = tin.Triangles[3 * t + (i + 1) % 3];
                    bool ap = tin.Z[p] > level, aq = tin.Z[q] > level;
                    if (ap == aq) continue;
                    long key = Key(p, q);
                    if (!pos.ContainsKey(key))
                    {
                        double f = (level - tin.Z[p]) / (tin.Z[q] - tin.Z[p]);
                        pos[key] = (tin.X[p] + f * (tin.X[q] - tin.X[p]) + tin.OriginX, tin.Y[p] + f * (tin.Y[q] - tin.Y[p]) + tin.OriginY);
                    }
                    keys[n++] = key;
                }
                if (n != 2) continue;
                int id = segs.Count;
                segs.Add((keys[0], keys[1]));
                foreach (var k in keys)
                {
                    if (!ends.TryGetValue(k, out var l)) ends[k] = l = new List<int>(2);
                    l.Add(id);
                }
            }

            var used = new bool[segs.Count];
            // 열린 선(끝이 한 선분에만 붙은 점)부터, 그다음 닫힌 고리
            var starts = ends.Where(kv => kv.Value.Count == 1).Select(kv => kv.Key).ToList();
            foreach (var s in starts.Concat(segs.Select(x => x.k1)))
            {
                if (!ends.TryGetValue(s, out var first) || first.All(i => used[i])) continue;
                var line = new ContourLine { Level = level };
                long cur = s;
                line.Points.Add(pos[cur]);
                while (true)
                {
                    int next = ends[cur].FirstOrDefault(i => !used[i]);
                    if (ends[cur].All(i => used[i])) break;
                    used[next] = true;
                    var sg = segs[next];
                    cur = sg.k1 == cur ? sg.k2 : sg.k1;
                    line.Points.Add(pos[cur]);
                }
                if (line.Points.Count >= 2)
                {
                    line.Closed = line.Points.Count > 3 && cur == s;
                    if (line.Closed) line.Points.RemoveAt(line.Points.Count - 1);
                    yield return line;
                }
            }
        }

        // ── 단순화 / 부드럽게 ────────────────────────────────

        /// <summary>더글러스-포이커 단순화 (tol보다 덜 벗어나는 정점 제거)</summary>
        public static List<(double x, double y)> Simplify(List<(double x, double y)> pts, double tol, bool closed)
        {
            if (pts.Count < 3 || tol <= 0) return pts;
            if (closed)
            {
                // 고리는 가장 먼 두 점에서 나눠 각각 단순화
                int far = 0; double best = -1;
                for (int i = 1; i < pts.Count; i++) { var d = D2(pts[0], pts[i]); if (d > best) { best = d; far = i; } }
                var a = Simplify(pts.Take(far + 1).ToList(), tol, false);
                var b = Simplify(pts.Skip(far).Concat(new[] { pts[0] }).ToList(), tol, false);
                var res = a.Concat(b.Skip(1)).ToList();
                res.RemoveAt(res.Count - 1);
                return res.Count >= 3 ? res : pts;
            }
            var keep = new bool[pts.Count];
            keep[0] = keep[pts.Count - 1] = true;
            var stack = new Stack<(int, int)>();
            stack.Push((0, pts.Count - 1));
            double tol2 = tol * tol;
            while (stack.Count > 0)
            {
                var (s, e) = stack.Pop();
                double maxD = 0; int idx = -1;
                for (int i = s + 1; i < e; i++)
                {
                    var d = SegDist2(pts[i], pts[s], pts[e]);
                    if (d > maxD) { maxD = d; idx = i; }
                }
                if (idx >= 0 && maxD > tol2) { keep[idx] = true; stack.Push((s, idx)); stack.Push((idx, e)); }
            }
            return pts.Where((p, i) => keep[i]).ToList();
        }

        /// <summary>차이킨 모서리 깎기 (반복 횟수만큼 부드럽게). 열린 선은 양 끝 유지.</summary>
        public static List<(double x, double y)> Smooth(List<(double x, double y)> pts, int iterations, bool closed)
        {
            for (int it = 0; it < iterations && pts.Count >= 3; it++)
            {
                var r = new List<(double x, double y)>(pts.Count * 2);
                int n = pts.Count;
                if (!closed) r.Add(pts[0]);
                int last = closed ? n : n - 1;
                for (int i = 0; i < last; i++)
                {
                    var p = pts[i];
                    var q = pts[(i + 1) % n];
                    r.Add((0.75 * p.x + 0.25 * q.x, 0.75 * p.y + 0.25 * q.y));
                    r.Add((0.25 * p.x + 0.75 * q.x, 0.25 * p.y + 0.75 * q.y));
                }
                if (!closed) r.Add(pts[n - 1]);
                pts = r;
            }
            return pts;
        }

        private static double D2((double x, double y) a, (double x, double y) b) { double dx = a.x - b.x, dy = a.y - b.y; return dx * dx + dy * dy; }

        private static double SegDist2((double x, double y) p, (double x, double y) a, (double x, double y) b)
        {
            double dx = b.x - a.x, dy = b.y - a.y, l = dx * dx + dy * dy;
            if (l == 0) return D2(p, a);
            double t = Math.Max(0, Math.Min(1, ((p.x - a.x) * dx + (p.y - a.y) * dy) / l));
            return D2(p, (a.x + t * dx, a.y + t * dy));
        }

        /// <summary>
        /// 등고선 높이 목록. 단위가 cm이면 간격도 cm 값(10의 배수)으로 받는다.
        /// </summary>
        public static List<double> Levels(double zmin, double zmax, double interval)
        {
            var list = new List<double>();
            if (interval <= 0) return list;
            for (double v = Math.Ceiling(zmin / interval - 1e-9) * interval; v <= zmax + 1e-9; v += interval)
                list.Add(Math.Round(v, 6));
            return list;
        }
    }
}

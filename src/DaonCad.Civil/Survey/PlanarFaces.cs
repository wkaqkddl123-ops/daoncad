using System;
using System.Collections.Generic;
using System.Linq;

namespace DaonCad.Civil.Survey
{
    /// <summary>
    /// 평면 직선 그래프(PSLG)의 유계면(bounded faces) 추적.
    /// 선분들을 교차점·끝점 스냅으로 분할한 뒤 각 닫힌 면을 좌측-면 규칙으로 폴리곤으로 추출한다.
    /// DS007(내부 경계선)의 내부 구획 폐합 로직. AutoCAD 타입 미사용(순수 좌표) → 단위 테스트 가능.
    /// </summary>
    public static class PlanarFaces
    {
        /// <summary>선분 집합으로부터 유계면(닫힌 폴리곤)을 반환. 각 폴리곤은 (x,y) 순서열.</summary>
        public static List<List<(double x, double y)>> Trace(IList<((double x, double y) a, (double x, double y) b)> segs, double tol)
        {
            var result = new List<List<(double x, double y)>>();
            if (segs == null || segs.Count == 0 || tol < 0) return result;
            double tol2 = tol * tol;

            // 1) 앵커 점(끝점 + 교차점) 수집
            var raw = new List<(double x, double y)>();
            foreach (var s in segs) { raw.Add(s.a); raw.Add(s.b); }
            int S = segs.Count;
            for (int i = 0; i < S; i++)
                for (int j = i + 1; j < S; j++)
                {
                    var p = SegInter(segs[i].a, segs[i].b, segs[j].a, segs[j].b, tol);
                    if (p.HasValue) raw.Add(p.Value);
                }

            // 2) 끝점 스냅 클러스터 → 정점
            var cluster = new List<int>(raw.Count);
            var verts = new List<(double x, double y)>();
            for (int i = 0; i < raw.Count; i++)
            {
                int found = -1;
                for (int v = 0; v < verts.Count; v++) if (Dist2(verts[v], raw[i]) <= tol2) { found = v; break; }
                if (found >= 0) cluster.Add(found);
                else { cluster.Add(verts.Count); verts.Add(raw[i]); }
            }

            // 3) 각 선분을 위에 놓인 정점으로 분할하여 모서리 생성
            var edgeSet = new HashSet<(int, int)>();
            for (int si = 0; si < S; si++)
            {
                var a = segs[si].a; var b = segs[si].b;
                double len2 = Dist2(a, b);
                if (len2 <= tol2) continue;
                var on = new List<(double t, int v)>();
                for (int p = 0; p < raw.Count; p++)
                {
                    if (PointSegDist2(raw[p], a, b, len2) <= tol2)
                    {
                        double t = (((raw[p].x - a.x) * (b.x - a.x) + (raw[p].y - a.y) * (b.y - a.y)) / len2);
                        if (t >= -1e-9 && t <= 1 + 1e-9) on.Add((t, cluster[p]));
                    }
                }
                on = on.GroupBy(o => o.v).Select(g => g.First()).OrderBy(o => o.t).ToList();
                for (int k = 0; k + 1 < on.Count; k++)
                {
                    int u = on[k].v, v2 = on[k + 1].v;
                    if (u == v2) continue;
                    edgeSet.Add(u < v2 ? (u, v2) : (v2, u));
                }
            }

            // 4) 인접 리스트 (CCW 정렬)
            var vertArr = verts.ToArray();
            var adj = new Dictionary<int, List<(int nbgr, double ang)>>();
            foreach (var (u, v) in edgeSet)
            {
                AddAdj(adj, u, v, vertArr);
                AddAdj(adj, v, u, vertArr);
            }
            foreach (var l in adj.Values) l.Sort((x, y) => x.ang.CompareTo(y.ang)); // CCW 각도 정렬

            // 5) 좌측-면 face tracing
            var visited = new HashSet<(int, int)>();
            foreach (var (u, v) in edgeSet)
            {
                foreach (var (su, sv) in new[] { (u, v), (v, u) })
                {
                    if (visited.Contains((su, sv))) continue;
                    var loop = TraceFace(su, sv, adj, vertArr, visited, tol);
                    if (loop == null) continue;
                    double area = SignedArea(loop);
                    // 좌측-면 유계면(내부)은 양의 부호(CCW), 외부면은 음수 → 양수만 채택
                    if (area > tol * tol * 2)
                        result.Add(loop);
                }
            }
            return result;
        }

        private static void AddAdj(Dictionary<int, List<(int nbgr, double ang)>> adj, int v, int u, (double x, double y)[] verts)
        {
            double ang = Math.Atan2(verts[u].y - verts[v].y, verts[u].x - verts[v].x);
            if (!adj.TryGetValue(v, out var l)) adj[v] = l = new List<(int, double)>();
            l.Add((u, ang));
        }

        private static List<(double x, double y)> TraceFace(int su, int sv, Dictionary<int, List<(int nbgr, double ang)>> adj,
            (double x, double y)[] verts, HashSet<(int, int)> visited, double tol)
        {
            var pts = new List<(double x, double y)>();
            int curU = su, curV = sv;
            (int, int) start = (su, sv);
            while (true)
            {
                if (!visited.Add((curU, curV))) return null;
                pts.Add(verts[curV]);
                if (!adj.TryGetValue(curV, out var outList)) return null;
                int ri = -1;
                for (int i = 0; i < outList.Count; i++) if (outList[i].nbgr == curU) { ri = i; break; }
                if (ri < 0) return null;
                int ni = (ri - 1 + outList.Count) % outList.Count;   // 전임자(좌측면 추적)
                int w = outList[ni].nbgr;
                curU = curV; curV = w;
                if (curU == start.Item1 && curV == start.Item2) break;
                if (pts.Count > 1_000_000) return null;
            }
            if (pts.Count < 3) return null;
            if (Dist2(pts[pts.Count - 1], pts[0]) <= tol * tol) pts.RemoveAt(pts.Count - 1);
            if (pts.Count < 3) return null;
            return pts;
        }

        /// <summary>두 선분의 교점. 단일 교차점만, 공선 겹침은 null(이분할 생략).</summary>
        private static (double x, double y)? SegInter(
            (double x, double y) a, (double x, double y) b, (double x, double y) c, (double x, double y) d, double tol)
        {
            double rx = b.x - a.x, ry = b.y - a.y, sx = d.x - c.x, sy = d.y - c.y;
            double denom = rx * sy - ry * sx;
            if (Math.Abs(denom) < 1e-12) return null;
            double cx = c.x - a.x, cy = c.y - a.y;
            double t = (cx * sy - cy * sx) / denom;
            double u = (cx * ry - cy * rx) / denom;
            if (t < -1e-9 || t > 1 + 1e-9 || u < -1e-9 || u > 1 + 1e-9) return null;
            if ((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y) <= tol * tol ||
                (c.x - d.x) * (c.x - d.x) + (c.y - d.y) * (c.y - d.y) <= tol * tol) return null;
            return (a.x + t * rx, a.y + t * ry);
        }

        private static double Dist2((double x, double y) p, (double x, double y) q)
        {
            double dx = p.x - q.x, dy = p.y - q.y; return dx * dx + dy * dy;
        }

        /// <summary>점→선분 거리 제곱.</summary>
        private static double PointSegDist2((double x, double y) p, (double x, double y) a, (double x, double y) b, double len2)
        {
            if (len2 <= 0) return Dist2(p, a);
            double t = ((p.x - a.x) * (b.x - a.x) + (p.y - a.y) * (b.y - a.y)) / len2;
            t = Math.Max(0, Math.Min(1, t));
            double dx = p.x - (a.x + t * (b.x - a.x)), dy = p.y - (a.y + t * (b.y - a.y));
            return dx * dx + dy * dy;
        }

        private static double SignedArea(IList<(double x, double y)> pts)
        {
            double area = 0; int n = pts.Count;
            for (int i = 0; i < n; i++) { int j = (i + 1) % n; area += pts[i].x * pts[j].y - pts[j].x * pts[i].y; }
            return area / 2;
        }
    }
}

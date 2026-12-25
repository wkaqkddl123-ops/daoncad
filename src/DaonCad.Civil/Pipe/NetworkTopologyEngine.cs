using System;
using System.Collections.Generic;
using System.Linq;

namespace DaonCad.Civil.Pipe
{
    /// <summary>
    /// 선·폴리선 관망의 위상 검사 (순수 계산, 테스트 대상).
    /// 절점 병합, 연결 관망(그룹), 막다른 절점, 끊김 의심(근접 끝점·선), 분기점 미분할(T), 중복 구간을 찾는다.
    /// </summary>
    public static class NetworkTopologyEngine
    {
        public sealed class Options
        {
            public double Tolerance = 0.01;   // 같은 절점으로 보는 거리
            public bool IgnoreZ = true;       // 평면(XY)으로만 연결 판단
            public double GapDistance = 0.5;  // 이 거리 안의 막다른 끝점·선은 '끊김 의심' (0 = 검사 안 함)
            public bool DetectTJunction = true;
            public bool DetectDuplicate = true;
        }

        public sealed class Node { public int Index; public double X, Y, Z; public int Degree; public int Group; public string Status = ""; }
        public sealed class Edge { public int A, B, Source; }
        public sealed class Issue
        {
            public string Kind;                // 막다름, 끊김 의심, 분기점 미분할, 중복 구간
            public double X, Y, Z;             // 표시 위치
            public double X2, Y2, Z2;          // 연결선 끝 (끊김 의심)
            public double Distance;
            public int Node = -1, Edge = -1, Edge2 = -1;
            public string Message;
        }

        public sealed class Result
        {
            public List<Node> Nodes = new List<Node>();
            public List<Edge> Edges = new List<Edge>();
            public int GroupCount;
            public List<Issue> Issues = new List<Issue>();
            public int Count(string kind) => Issues.Count(i => i.Kind == kind);
            /// <summary>원본(객체) 번호 → 그룹 번호(1부터)</summary>
            public Dictionary<int, int> SourceGroup = new Dictionary<int, int>();
        }

        public const string Dangling = "막다름", Gap = "끊김 의심", TJunction = "분기점 미분할", Duplicate = "중복 구간";

        /// <summary>polylines: 원본 번호별 꼭짓점 목록 (닫힌 경우 첫 점을 끝에 한 번 더 넣어 줄 것)</summary>
        public static Result Analyze(IList<(int source, IList<(double x, double y, double z)> pts)> polylines, Options o)
        {
            o = o ?? new Options();
            double tol = Math.Max(o.Tolerance, 1e-9);
            var res = new Result();
            var index = new Dictionary<(long, long, long), int>();
            int NodeOf((double x, double y, double z) p)
            {
                var key = ((long)Math.Round(p.x / tol), (long)Math.Round(p.y / tol), o.IgnoreZ ? 0L : (long)Math.Round(p.z / tol));
                if (!index.TryGetValue(key, out var i))
                {
                    i = res.Nodes.Count; index[key] = i;
                    res.Nodes.Add(new Node { Index = i, X = p.x, Y = p.y, Z = p.z });
                }
                return i;
            }
            foreach (var pl in polylines)
            {
                if (pl.pts == null) continue;
                for (int k = 1; k < pl.pts.Count; k++)
                {
                    int a = NodeOf(pl.pts[k - 1]), b = NodeOf(pl.pts[k]);
                    if (a == b) continue;
                    res.Edges.Add(new Edge { A = a, B = b, Source = pl.source });
                    res.Nodes[a].Degree++; res.Nodes[b].Degree++;
                }
            }
            int n = res.Nodes.Count;
            var parent = Enumerable.Range(0, n).ToArray();
            int Find(int x) { while (parent[x] != x) { parent[x] = parent[parent[x]]; x = parent[x]; } return x; }
            void Union(int a, int b) { a = Find(a); b = Find(b); if (a != b) parent[b] = a; }
            foreach (var e in res.Edges) Union(e.A, e.B);

            // 분기점 미분할: 막다른 끝점이 다른 구간 중간에 놓임 (연결로 보고 그룹 합침)
            var dangling = res.Nodes.Where(nd => nd.Degree == 1).ToList();
            var handled = new HashSet<int>();
            if (o.DetectTJunction)
                foreach (var nd in dangling)
                    for (int ei = 0; ei < res.Edges.Count; ei++)
                    {
                        var e = res.Edges[ei];
                        if (e.A == nd.Index || e.B == nd.Index) continue;
                        var d = DistToSegment(nd, res.Nodes[e.A], res.Nodes[e.B], o.IgnoreZ, out var t);
                        if (d <= tol && t > 1e-9 && t < 1 - 1e-9)
                        {
                            res.Issues.Add(new Issue { Kind = TJunction, X = nd.X, Y = nd.Y, Z = nd.Z, Node = nd.Index, Edge = ei, Distance = d, Message = "끝점이 다른 관로 중간에 닿음 (절점 분할 필요)" });
                            Union(nd.Index, e.A); handled.Add(nd.Index); break;
                        }
                    }

            // 끊김 의심: 막다른 끝점 근처(허용오차 초과 ~ GapDistance)의 다른 절점·구간
            if (o.GapDistance > tol)
                foreach (var nd in dangling)
                {
                    if (handled.Contains(nd.Index)) continue;
                    double best = double.MaxValue; (double x, double y, double z) to = (0, 0, 0); int edge = -1;
                    foreach (var other in res.Nodes)
                    {
                        if (other.Index == nd.Index || Adjacent(res, nd.Index, other.Index)) continue;
                        double d = Dist(nd, other, o.IgnoreZ);
                        if (d < best) { best = d; to = (other.X, other.Y, other.Z); edge = -1; }
                    }
                    for (int ei = 0; ei < res.Edges.Count; ei++)
                    {
                        var e = res.Edges[ei];
                        if (e.A == nd.Index || e.B == nd.Index) continue;
                        double d = DistToSegment(nd, res.Nodes[e.A], res.Nodes[e.B], o.IgnoreZ, out var t);
                        if (d < best - 1e-12)
                        {
                            best = d; edge = ei;
                            var a = res.Nodes[e.A]; var b = res.Nodes[e.B];
                            to = (a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Z + (b.Z - a.Z) * t);
                        }
                    }
                    if (best > tol && best <= o.GapDistance)
                        res.Issues.Add(new Issue { Kind = Gap, X = nd.X, Y = nd.Y, Z = nd.Z, X2 = to.x, Y2 = to.y, Z2 = to.z, Distance = best, Node = nd.Index, Edge = edge,
                            Message = $"막다른 끝점에서 {best:0.###} 떨어진 {(edge >= 0 ? "관로" : "절점")} — 연결 누락 의심" });
                }

            // 중복 구간: 같은 두 절점을 잇는 구간이 둘 이상
            if (o.DetectDuplicate)
            {
                var seen = new Dictionary<(int, int), int>();
                for (int ei = 0; ei < res.Edges.Count; ei++)
                {
                    var e = res.Edges[ei];
                    var key = e.A < e.B ? (e.A, e.B) : (e.B, e.A);
                    if (seen.TryGetValue(key, out var first))
                    {
                        var a = res.Nodes[e.A]; var b = res.Nodes[e.B];
                        res.Issues.Add(new Issue { Kind = Duplicate, X = (a.X + b.X) / 2, Y = (a.Y + b.Y) / 2, Z = (a.Z + b.Z) / 2, X2 = b.X, Y2 = b.Y, Z2 = b.Z,
                            Edge = ei, Edge2 = first, Message = "같은 두 절점을 잇는 구간이 겹침" });
                    }
                    else seen[key] = ei;
                }
            }

            // 그룹 번호(1부터, 크기 큰 순)
            var groups = Enumerable.Range(0, n).GroupBy(Find).OrderByDescending(g => g.Count()).ToList();
            for (int g = 0; g < groups.Count; g++) foreach (var i in groups[g]) res.Nodes[i].Group = g + 1;
            res.GroupCount = groups.Count;
            foreach (var e in res.Edges) if (!res.SourceGroup.ContainsKey(e.Source)) res.SourceGroup[e.Source] = res.Nodes[e.A].Group;

            foreach (var nd in res.Nodes)
            {
                nd.Status = nd.Degree == 1 ? Dangling : nd.Degree >= 3 ? "분기" : "연결";
                if (nd.Degree == 1 && !handled.Contains(nd.Index) && !res.Issues.Any(i => i.Node == nd.Index))
                    res.Issues.Add(new Issue { Kind = Dangling, X = nd.X, Y = nd.Y, Z = nd.Z, Node = nd.Index, Message = "막다른 절점 (관로 시·종점이면 정상)" });
            }
            foreach (var i in res.Issues.Where(i => i.Node >= 0)) if (i.Kind != Dangling) res.Nodes[i.Node].Status = i.Kind;
            return res;
        }

        private static bool Adjacent(Result r, int a, int b) => r.Edges.Any(e => (e.A == a && e.B == b) || (e.A == b && e.B == a));

        private static double Dist(Node a, Node b, bool ignoreZ)
        {
            double dx = a.X - b.X, dy = a.Y - b.Y, dz = ignoreZ ? 0 : a.Z - b.Z;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }

        /// <summary>점-선분 거리, t = 선분 위 투영 비율(0..1)</summary>
        public static double DistToSegment(Node p, Node a, Node b, bool ignoreZ, out double t)
        {
            double vx = b.X - a.X, vy = b.Y - a.Y, vz = ignoreZ ? 0 : b.Z - a.Z;
            double wx = p.X - a.X, wy = p.Y - a.Y, wz = ignoreZ ? 0 : p.Z - a.Z;
            double l2 = vx * vx + vy * vy + vz * vz;
            t = l2 > 1e-18 ? Math.Max(0, Math.Min(1, (wx * vx + wy * vy + wz * vz) / l2)) : 0;
            double dx = wx - t * vx, dy = wy - t * vy, dz = wz - t * vz;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }
}

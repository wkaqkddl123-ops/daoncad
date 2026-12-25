using System;
using System.Collections.Generic;
using System.Linq;

namespace DaonCad.Civil.Terrain
{
    /// <summary>
    /// 삼각망(TIN). 들로네 삼각분할(스위프 헐 방식) + 브레이크 라인(제약 변) + 외측 삼각형 정리 + 높이 보간.
    ///
    /// 자료 구조는 반변(half-edge) 배열:
    ///   Triangles[e] = 반변 e가 시작하는 점 번호, 삼각형 t의 반변은 3t, 3t+1, 3t+2 (반시계)
    ///   Halfedges[e] = 맞은편 삼각형의 반대 방향 반변 (없으면 -1 = 바깥 경계)
    /// 좌표는 정밀도를 위해 첫 점 기준 상대 좌표로 계산하고, 결과는 원래 좌표로 돌려준다.
    /// </summary>
    public sealed class Tin
    {
        public double[] X, Y, Z;
        public int[] Triangles = new int[0];
        public int[] Halfedges = new int[0];
        public bool[] Alive = new bool[0];
        public int PointCount => X.Length;
        public int TriangleCount { get; private set; }

        /// <summary>같은 XY라 합쳐진 점 수</summary>
        public int Duplicates { get; private set; }
        /// <summary>넣지 못한 브레이크 라인 구간 수 (서로 교차 등)</summary>
        public int FailedConstraints { get; private set; }

        private double _ox, _oy;
        private readonly HashSet<long> _constrained = new HashSet<long>();
        private int[] _vertEdge;

        public double OriginX => _ox;
        public double OriginY => _oy;

        private static int Next(int e) => e % 3 == 2 ? e - 2 : e + 1;
        private static int Prev(int e) => e % 3 == 0 ? e + 2 : e - 1;
        private static long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

        // ── 만들기 ───────────────────────────────────────────

        /// <summary>
        /// 점(실제 좌표)과 브레이크 라인(점 번호 쌍)으로 삼각망을 만든다.
        /// 같은 XY(1mm 이내) 점은 하나로 합친다 (먼저 나온 점 유지).
        /// </summary>
        public static Tin Build(IList<(double x, double y, double z)> pts, IList<(int a, int b)> constraints = null)
        {
            var tin = new Tin();
            tin.Triangulate(pts, constraints ?? new (int, int)[0]);
            return tin;
        }

        /// <summary>
        /// 이미 그려진 삼각형(3D면 등)으로 삼각망을 만든다. 같은 위치 꼭짓점은 공유하고 이웃 관계를 잇는다.
        /// </summary>
        public static Tin FromTriangles(IList<((double x, double y, double z) a, (double x, double y, double z) b, (double x, double y, double z) c)> faces)
        {
            var tin = new Tin();
            var index = new Dictionary<(long, long), int>();
            var xs = new List<double>(); var ys = new List<double>(); var zs = new List<double>();
            var tris = new List<int>();
            if (faces.Count > 0) { tin._ox = faces[0].a.x; tin._oy = faces[0].a.y; }
            int Id((double x, double y, double z) p)
            {
                var k = ((long)Math.Round(p.x * 1000), (long)Math.Round(p.y * 1000));
                if (!index.TryGetValue(k, out var i)) { index[k] = i = xs.Count; xs.Add(p.x - tin._ox); ys.Add(p.y - tin._oy); zs.Add(p.z); }
                return i;
            }
            foreach (var f in faces)
            {
                int a = Id(f.a), b = Id(f.b), c = Id(f.c);
                if (a == b || b == c || a == c) continue;
                double area = (xs[b] - xs[a]) * (ys[c] - ys[a]) - (ys[b] - ys[a]) * (xs[c] - xs[a]);
                if (Math.Abs(area) < 1e-12) continue;
                if (area < 0) { var t = b; b = c; c = t; }
                tris.Add(a); tris.Add(b); tris.Add(c);
            }
            tin.X = xs.ToArray(); tin.Y = ys.ToArray(); tin.Z = zs.ToArray();
            tin.Triangles = tris.ToArray();
            tin.TriangleCount = tris.Count / 3;
            tin.Alive = Enumerable.Repeat(true, tin.TriangleCount).ToArray();
            tin.Halfedges = Enumerable.Repeat(-1, tris.Count).ToArray();
            var open = new Dictionary<long, int>();
            for (int e = 0; e < tris.Count; e++)
            {
                int p = tris[e], q = tris[Next(e)];
                long rev = ((long)q << 32) | (uint)p;
                if (open.TryGetValue(rev, out var o)) { tin.Halfedges[e] = o; tin.Halfedges[o] = e; open.Remove(rev); }
                else open[((long)p << 32) | (uint)q] = e;
            }
            return tin;
        }

        private void Triangulate(IList<(double x, double y, double z)> input, IList<(int a, int b)> constraints)
        {
            // 중복 제거 (1mm 격자)
            var map = new int[input.Count];
            var seen = new Dictionary<(long, long), int>();
            var xs = new List<double>(); var ys = new List<double>(); var zs = new List<double>();
            if (input.Count > 0) { _ox = input[0].x; _oy = input[0].y; }
            for (int i = 0; i < input.Count; i++)
            {
                var k = ((long)Math.Round(input[i].x * 1000), (long)Math.Round(input[i].y * 1000));
                if (seen.TryGetValue(k, out var j)) { map[i] = j; Duplicates++; continue; }
                seen[k] = map[i] = xs.Count;
                xs.Add(input[i].x - _ox); ys.Add(input[i].y - _oy); zs.Add(input[i].z);
            }
            X = xs.ToArray(); Y = ys.ToArray(); Z = zs.ToArray();
            int n = X.Length;
            if (n < 3) return;

            Delaunay();
            if (TriangleCount == 0) return;
            Alive = Enumerable.Repeat(true, TriangleCount).ToArray();

            if (constraints.Count > 0)
            {
                BuildVertEdge();
                foreach (var (a0, b0) in constraints)
                {
                    int a = map[a0], b = map[b0];
                    if (a == b) continue;
                    if (!InsertConstraint(a, b, 0)) FailedConstraints++;
                }
            }
        }

        // ── 들로네 (스위프 헐) ───────────────────────────────

        private int _trianglesLen;
        private int[] _hullPrev, _hullNext, _hullTri, _hullHash;
        private int _hullStart, _hashSize;
        private double _cx, _cy;
        private int[] _edgeStack = new int[512];

        private void Delaunay()
        {
            int n = X.Length;
            int maxTri = Math.Max(2 * n - 5, 0);
            Triangles = new int[maxTri * 3];
            Halfedges = new int[maxTri * 3];
            _hashSize = (int)Math.Ceiling(Math.Sqrt(n));
            _hullPrev = new int[n]; _hullNext = new int[n]; _hullTri = new int[n];
            _hullHash = Enumerable.Repeat(-1, _hashSize).ToArray();

            double minX = X.Min(), minY = Y.Min(), maxX = X.Max(), maxY = Y.Max();
            double cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;

            int i0 = 0, i1 = 0, i2 = 0;
            double minD = double.MaxValue;
            for (int i = 0; i < n; i++) { var d = Dist2(cx, cy, X[i], Y[i]); if (d < minD) { i0 = i; minD = d; } }
            minD = double.MaxValue;
            for (int i = 0; i < n; i++) { if (i == i0) continue; var d = Dist2(X[i0], Y[i0], X[i], Y[i]); if (d < minD && d > 0) { i1 = i; minD = d; } }
            double minR = double.MaxValue;
            for (int i = 0; i < n; i++)
            {
                if (i == i0 || i == i1) continue;
                var r = Circumradius2(X[i0], Y[i0], X[i1], Y[i1], X[i], Y[i]);
                if (r < minR) { i2 = i; minR = r; }
            }
            if (double.IsInfinity(minR) || minR == double.MaxValue) { TriangleCount = 0; return; } // 모두 한 직선 위

            if (Orient(X[i0], Y[i0], X[i1], Y[i1], X[i2], Y[i2]) < 0) { var t = i1; i1 = i2; i2 = t; }
            Circumcenter(X[i0], Y[i0], X[i1], Y[i1], X[i2], Y[i2], out _cx, out _cy);

            var dists = new double[n];
            var ids = new int[n];
            for (int i = 0; i < n; i++) { ids[i] = i; dists[i] = Dist2(X[i], Y[i], _cx, _cy); }
            Array.Sort(dists, ids);

            _hullStart = i0;
            _hullNext[i0] = _hullPrev[i2] = i1;
            _hullNext[i1] = _hullPrev[i0] = i2;
            _hullNext[i2] = _hullPrev[i1] = i0;
            _hullTri[i0] = 0; _hullTri[i1] = 1; _hullTri[i2] = 2;
            _hullHash[HashKey(X[i0], Y[i0])] = i0;
            _hullHash[HashKey(X[i1], Y[i1])] = i1;
            _hullHash[HashKey(X[i2], Y[i2])] = i2;

            _trianglesLen = 0;
            AddTriangle(i0, i1, i2, -1, -1, -1);

            double xp = 0, yp = 0;
            for (int k = 0; k < n; k++)
            {
                int i = ids[k];
                double x = X[i], y = Y[i];
                if (k > 0 && Math.Abs(x - xp) <= 1e-12 && Math.Abs(y - yp) <= 1e-12) continue;
                xp = x; yp = y;
                if (i == i0 || i == i1 || i == i2) continue;

                // 보이는 헐 변 찾기
                int start = 0;
                for (int j = 0, key = HashKey(x, y); j < _hashSize; j++)
                {
                    start = _hullHash[(key + j) % _hashSize];
                    if (start != -1 && start != _hullNext[start]) break;
                }
                start = _hullPrev[start];
                int e = start, q;
                while (Orient(x, y, X[e], Y[e], X[q = _hullNext[e]], Y[q]) >= 0)
                {
                    e = q;
                    if (e == start) { e = -1; break; }
                }
                if (e == -1) continue; // 거의 같은 점

                int t0 = AddTriangle(e, i, _hullNext[e], -1, -1, _hullTri[e]);
                _hullTri[i] = Legalize(t0 + 2);
                _hullTri[e] = t0;

                int nn = _hullNext[e];
                while (Orient(x, y, X[nn], Y[nn], X[q = _hullNext[nn]], Y[q]) < 0)
                {
                    int t = AddTriangle(nn, i, q, _hullTri[i], -1, _hullTri[nn]);
                    _hullTri[i] = Legalize(t + 2);
                    _hullNext[nn] = nn; // 헐에서 제거
                    nn = q;
                }
                if (e == start)
                {
                    while (Orient(x, y, X[q = _hullPrev[e]], Y[q], X[e], Y[e]) < 0)
                    {
                        int t = AddTriangle(q, i, e, -1, _hullTri[e], _hullTri[q]);
                        Legalize(t + 2);
                        _hullTri[q] = t;
                        _hullNext[e] = e;
                        e = q;
                    }
                }
                _hullStart = _hullPrev[i] = e;
                _hullNext[e] = _hullPrev[nn] = i;
                _hullNext[i] = nn;
                _hullHash[HashKey(x, y)] = i;
                _hullHash[HashKey(X[e], Y[e])] = e;
            }

            Array.Resize(ref Triangles, _trianglesLen);
            Array.Resize(ref Halfedges, _trianglesLen);
            TriangleCount = _trianglesLen / 3;
        }

        private int HashKey(double x, double y)
        {
            double dx = x - _cx, dy = y - _cy;
            double p = dx / (Math.Abs(dx) + Math.Abs(dy));
            double a = (dy > 0 ? 3 - p : 1 + p) / 4;
            return (int)Math.Floor(a * _hashSize) % _hashSize;
        }

        private int AddTriangle(int i0, int i1, int i2, int a, int b, int c)
        {
            int t = _trianglesLen;
            Triangles[t] = i0; Triangles[t + 1] = i1; Triangles[t + 2] = i2;
            Link(t, a); Link(t + 1, b); Link(t + 2, c);
            _trianglesLen += 3;
            return t;
        }

        private void Link(int a, int b)
        {
            Halfedges[a] = b;
            if (b != -1) Halfedges[b] = a;
        }

        private int Legalize(int a)
        {
            int i = 0, ar;
            while (true)
            {
                int b = Halfedges[a];
                int a0 = a - a % 3;
                ar = a0 + (a + 2) % 3;
                if (b == -1)
                {
                    if (i == 0) break;
                    a = _edgeStack[--i];
                    continue;
                }
                int b0 = b - b % 3;
                int al = a0 + (a + 1) % 3;
                int bl = b0 + (b + 2) % 3;
                int p0 = Triangles[ar], pr = Triangles[a], pl = Triangles[al], p1 = Triangles[bl];

                if (InCircle(X[p0], Y[p0], X[pr], Y[pr], X[pl], Y[pl], X[p1], Y[p1]))
                {
                    Triangles[a] = p1;
                    Triangles[b] = p0;
                    int hbl = Halfedges[bl];
                    if (hbl == -1)
                    {
                        int e = _hullStart;
                        do
                        {
                            if (_hullTri[e] == bl) { _hullTri[e] = a; break; }
                            e = _hullPrev[e];
                        } while (e != _hullStart);
                    }
                    Link(a, hbl);
                    Link(b, Halfedges[ar]);
                    Link(ar, bl);
                    int br = b0 + (b + 1) % 3;
                    if (i < _edgeStack.Length) _edgeStack[i++] = br;
                    else { Array.Resize(ref _edgeStack, _edgeStack.Length * 2); _edgeStack[i++] = br; }
                }
                else
                {
                    if (i == 0) break;
                    a = _edgeStack[--i];
                }
            }
            return ar;
        }

        // ── 브레이크 라인 (제약 변) ─────────────────────────

        private void BuildVertEdge()
        {
            _vertEdge = Enumerable.Repeat(-1, X.Length).ToArray();
            for (int e = 0; e < Triangles.Length; e++)
            {
                int v = Triangles[e];
                // 경계 반변을 우선 (점을 시계 방향으로 돌 때 끝까지 갈 수 있게)
                if (_vertEdge[v] == -1 || Halfedges[Prev(e)] == -1) _vertEdge[v] = e;
            }
        }

        /// <summary>a에서 시작해 b로 가는 반변 (없으면 -1)</summary>
        private int FindEdge(int a, int b)
        {
            int start = _vertEdge[a];
            if (start == -1) return -1;
            int e = start;
            // 반시계로 돈다: 다음 바깥 반변 = Halfedges[Prev(e)]
            do
            {
                if (Triangles[Next(e)] == b) return e;
                int o = Halfedges[Prev(e)];
                if (o == -1) break;
                e = o;
            } while (e != start);
            // 반대 방향
            e = start;
            while (true)
            {
                int o = Halfedges[e];
                if (o == -1) break;
                e = Next(o);
                if (e == start) break;
                if (Triangles[Next(e)] == b) return e;
            }
            return -1;
        }

        public bool IsConstrained(int a, int b) => _constrained.Contains(Key(a, b));

        private bool InsertConstraint(int a, int b, int depth)
        {
            if (depth > 64) return false;
            if (FindEdge(a, b) != -1 || FindEdge(b, a) != -1) { _constrained.Add(Key(a, b)); return true; }

            var crossing = new List<int>();
            int through = FindCrossing(a, b, crossing);
            if (through == -2) return false;
            if (through >= 0)
                // 선이 다른 점을 지나가면 거기서 나눈다
                return InsertConstraint(a, through, depth + 1) & InsertConstraint(through, b, depth + 1);

            // Sloan: 교차 변을 뒤집어 a-b 변이 생길 때까지.
            // 뒤집으면 반변 번호가 다른 변을 가리킬 수 있어 대기열에는 꼭짓점 쌍을 넣는다.
            var queue = new Queue<(int p, int q)>(crossing.Select(e => (Triangles[e], Triangles[Next(e)])));
            var newEdges = new List<(int, int)>();
            int guard = crossing.Count * 50 + 100;
            while (queue.Count > 0 && guard-- > 0)
            {
                var (p, q) = queue.Dequeue();
                int e = FindEdge(p, q);
                if (e == -1) e = FindEdge(q, p);
                if (e == -1) continue;                     // 이미 다른 뒤집기로 없어진 변
                int o = Halfedges[e];
                if (o == -1) continue;
                p = Triangles[e]; q = Triangles[Next(e)];
                if (!SegmentsCross(a, b, p, q)) continue;  // 더는 교차하지 않음
                int r = Triangles[Prev(e)], s = Triangles[Prev(o)];
                // 볼록한 사각형이어야 뒤집을 수 있다
                if (!SegmentsCross(r, s, p, q)) { queue.Enqueue((p, q)); continue; }
                int diag = Flip(e);
                int u = Triangles[diag], v = Triangles[Next(diag)];
                if ((u == a && v == b) || (u == b && v == a)) continue;
                if (SegmentsCross(a, b, u, v)) queue.Enqueue((u, v));
                else newEdges.Add((u, v));
            }
            if (FindEdge(a, b) == -1 && FindEdge(b, a) == -1) return false;
            _constrained.Add(Key(a, b));

            // 들로네 회복 (제약 변 제외)
            for (int iter = 0; iter < 4; iter++)
            {
                bool changed = false;
                foreach (var (u, v) in newEdges.ToList())
                {
                    if (_constrained.Contains(Key(u, v))) continue;
                    int e = FindEdge(u, v);
                    if (e == -1 || Halfedges[e] == -1) continue;
                    int o = Halfedges[e];
                    int r = Triangles[Prev(e)], s = Triangles[Prev(o)];
                    if (InCircle(X[u], Y[u], X[v], Y[v], X[r], Y[r], X[s], Y[s]) && SegmentsCross(r, s, u, v))
                    {
                        int d = Flip(e);
                        newEdges.Remove((u, v));
                        newEdges.Add((Triangles[d], Triangles[Next(d)]));
                        changed = true;
                    }
                }
                if (!changed) break;
            }
            return true;
        }

        /// <summary>
        /// a→b 선분과 교차하는 반변들을 모은다. 선분이 점을 지나가면 그 점 번호, 실패하면 -2, 정상이면 -1.
        /// </summary>
        private int FindCrossing(int a, int b, List<int> crossing)
        {
            int start = _vertEdge[a];
            int e = start;
            int found = -1;
            // a 둘레 삼각형 중 a-b가 맞은편 변을 지나는 것
            var visited = new HashSet<int>();
            var around = new List<int>();
            e = start;
            do { around.Add(e); int o = Halfedges[Prev(e)]; if (o == -1) break; e = o; } while (e != start && around.Count < 1000);
            e = start;
            while (around.Count < 2000) { int o = Halfedges[e]; if (o == -1) break; e = Next(o); if (e == start) break; around.Add(e); }

            foreach (var t in around)
            {
                int x = Triangles[Next(t)], y = Triangles[Prev(t)];
                if (OnSegment(a, b, x)) return x;
                if (OnSegment(a, b, y)) return y;
                if (SegmentsCross(a, b, x, y)) { found = Next(t); break; }
            }
            if (found == -1) return -2;

            // 삼각형을 건너가며 교차 변 수집
            int c = found;
            for (int guard = 0; guard < X.Length * 3; guard++)
            {
                crossing.Add(c);
                int o = Halfedges[c];
                if (o == -1) return -2;
                int z = Triangles[Prev(o)];
                if (z == b) return -1;
                if (OnSegment(a, b, z)) return z;
                int e1 = Next(o), e2 = Prev(o); // e1: (start of Next) ... 두 변 중 교차하는 쪽
                int p1 = Triangles[e1], q1 = Triangles[Next(e1)];
                c = SegmentsCross(a, b, p1, q1) ? e1 : e2;
            }
            return -2;
        }

        /// <summary>반변 a를 뒤집는다. 새 대각선 반변(p0→p1)을 돌려준다.</summary>
        private int Flip(int a)
        {
            int b = Halfedges[a];
            int a0 = a - a % 3, b0 = b - b % 3;
            int al = a0 + (a + 1) % 3, ar = a0 + (a + 2) % 3;
            int bl = b0 + (b + 2) % 3, br = b0 + (b + 1) % 3;
            int p0 = Triangles[ar], pr = Triangles[a], pl = Triangles[al], p1 = Triangles[bl];
            int hbl = Halfedges[bl], har = Halfedges[ar];

            Triangles[a] = p1;
            Triangles[b] = p0;
            Link(a, hbl);
            Link(b, har);
            Link(ar, bl);

            if (_vertEdge != null)
            {
                _vertEdge[p1] = a; _vertEdge[pl] = al; _vertEdge[p0] = ar; _vertEdge[pr] = br;
                // 경계 점은 경계 반변을 가리키게 유지
                foreach (var v in new[] { p0, p1, pl, pr }) FixBoundaryVertEdge(v);
            }
            return ar;
        }

        private void FixBoundaryVertEdge(int v)
        {
            int start = _vertEdge[v], e = start;
            for (int guard = 0; guard < 1000; guard++)
            {
                int o = Halfedges[Prev(e)];
                if (o == -1) { _vertEdge[v] = e; return; }
                e = o;
                if (e == start) return; // 내부 점
            }
        }

        // ── 정리 / 질의 ──────────────────────────────────────

        /// <summary>살아 있는 삼각형 (점 번호 3개)</summary>
        public IEnumerable<(int a, int b, int c)> Faces()
        {
            for (int t = 0; t < TriangleCount; t++)
                if (Alive[t]) yield return (Triangles[3 * t], Triangles[3 * t + 1], Triangles[3 * t + 2]);
        }

        public int AliveCount => Alive.Count(a => a);

        public double EdgeLen(int e) { int p = Triangles[e], q = Triangles[Next(e)]; return Math.Sqrt(Dist2(X[p], Y[p], X[q], Y[q])); }

        public double MedianEdge()
        {
            if (Triangles.Length == 0) return 0;
            var lens = new List<double>(Triangles.Length / 2 + 1);
            for (int e = 0; e < Triangles.Length; e++)
                if (Halfedges[e] < e) lens.Add(EdgeLen(e));
            lens.Sort();
            return lens[lens.Count / 2];
        }

        /// <summary>
        /// 바깥 경계에서부터 긴 변을 가진 삼각형을 걷어낸다 (오목한 외곽의 불필요한 삼각형 제거).
        /// maxEdge보다 긴 바깥 변이 있는 경계 삼각형을 반복해서 지운다. 브레이크 라인 변은 지우지 않는다.
        /// </summary>
        public int PeelOuter(double maxEdge)
        {
            int removed = 0;
            var queue = new Queue<int>();
            for (int t = 0; t < TriangleCount; t++) if (IsBoundary(t)) queue.Enqueue(t);
            while (queue.Count > 0)
            {
                int t = queue.Dequeue();
                if (!Alive[t]) continue;
                bool kill = false;
                for (int k = 0; k < 3; k++)
                {
                    int e = 3 * t + k;
                    int o = Halfedges[e];
                    bool outer = o == -1 || !Alive[o / 3];
                    if (outer && EdgeLen(e) > maxEdge && !IsConstrained(Triangles[e], Triangles[Next(e)])) { kill = true; break; }
                }
                if (!kill) continue;
                Alive[t] = false;
                removed++;
                for (int k = 0; k < 3; k++)
                {
                    int o = Halfedges[3 * t + k];
                    if (o != -1 && Alive[o / 3]) queue.Enqueue(o / 3);
                }
            }
            return removed;
        }

        private bool IsBoundary(int t)
        {
            for (int k = 0; k < 3; k++) { int o = Halfedges[3 * t + k]; if (o == -1 || !Alive[o / 3]) return true; }
            return false;
        }

        /// <summary>삼각형 무게중심이 다각형(실제 좌표) 밖이면 지운다</summary>
        public void KeepInside(IList<(double x, double y)> polygon)
        {
            var poly = polygon.Select(p => (p.x - _ox, p.y - _oy)).ToList();
            for (int t = 0; t < TriangleCount; t++)
            {
                if (!Alive[t]) continue;
                int a = Triangles[3 * t], b = Triangles[3 * t + 1], c = Triangles[3 * t + 2];
                double gx = (X[a] + X[b] + X[c]) / 3, gy = (Y[a] + Y[b] + Y[c]) / 3;
                if (!PointInPolygon(gx, gy, poly)) Alive[t] = false;
            }
        }

        /// <summary>바깥 경계 고리들 (실제 좌표, 첫 고리가 가장 긴 외곽)</summary>
        public List<List<(double x, double y, double z)>> BoundaryLoops()
        {
            var next = new Dictionary<int, int>();
            for (int e = 0; e < Triangles.Length; e++)
            {
                if (!Alive[e / 3]) continue;
                int o = Halfedges[e];
                if (o == -1 || !Alive[o / 3]) next[Triangles[e]] = Triangles[Next(e)];
            }
            var loops = new List<List<(double, double, double)>>();
            var used = new HashSet<int>();
            foreach (var s in next.Keys)
            {
                if (used.Contains(s)) continue;
                var loop = new List<(double, double, double)>();
                int v = s;
                while (used.Add(v) && next.TryGetValue(v, out var w))
                {
                    loop.Add((X[v] + _ox, Y[v] + _oy, Z[v]));
                    v = w;
                }
                if (loop.Count >= 3) loops.Add(loop);
            }
            return loops.OrderByDescending(l => l.Count).ToList();
        }

        // ── 높이 보간 ────────────────────────────────────────

        private Dictionary<long, List<int>> _grid;
        private double _cell;

        /// <summary>실제 좌표 (x, y)의 높이. 삼각망 밖이면 null.</summary>
        public double? ZAt(double x, double y)
        {
            if (_grid == null) BuildGrid();
            x -= _ox; y -= _oy;
            if (!_grid.TryGetValue(CellKey(x, y), out var tris)) return null;
            foreach (var t in tris)
            {
                int a = Triangles[3 * t], b = Triangles[3 * t + 1], c = Triangles[3 * t + 2];
                double d = (Y[b] - Y[c]) * (X[a] - X[c]) + (X[c] - X[b]) * (Y[a] - Y[c]);
                if (Math.Abs(d) < 1e-15) continue;
                double l1 = ((Y[b] - Y[c]) * (x - X[c]) + (X[c] - X[b]) * (y - Y[c])) / d;
                double l2 = ((Y[c] - Y[a]) * (x - X[c]) + (X[a] - X[c]) * (y - Y[c])) / d;
                double l3 = 1 - l1 - l2;
                const double eps = -1e-9;
                if (l1 >= eps && l2 >= eps && l3 >= eps) return l1 * Z[a] + l2 * Z[b] + l3 * Z[c];
            }
            return null;
        }

        /// <summary>삼각형 t의 경사 (실제 좌표 기준 dz/dx, dz/dy)</summary>
        public (double gx, double gy) Gradient(int t)
        {
            int a = Triangles[3 * t], b = Triangles[3 * t + 1], c = Triangles[3 * t + 2];
            double x1 = X[b] - X[a], y1 = Y[b] - Y[a], z1 = Z[b] - Z[a];
            double x2 = X[c] - X[a], y2 = Y[c] - Y[a], z2 = Z[c] - Z[a];
            double nx = y1 * z2 - z1 * y2, ny = z1 * x2 - x1 * z2, nz = x1 * y2 - y1 * x2;
            if (Math.Abs(nz) < 1e-15) return (0, 0);
            return (-nx / nz, -ny / nz);
        }

        private void BuildGrid()
        {
            _cell = Math.Max(MedianEdge() * 2, 1e-6);
            _grid = new Dictionary<long, List<int>>();
            for (int t = 0; t < TriangleCount; t++)
            {
                if (!Alive[t]) continue;
                int a = Triangles[3 * t], b = Triangles[3 * t + 1], c = Triangles[3 * t + 2];
                double minX = Math.Min(X[a], Math.Min(X[b], X[c])), maxX = Math.Max(X[a], Math.Max(X[b], X[c]));
                double minY = Math.Min(Y[a], Math.Min(Y[b], Y[c])), maxY = Math.Max(Y[a], Math.Max(Y[b], Y[c]));
                long i0 = (long)Math.Floor(minX / _cell), i1 = (long)Math.Floor(maxX / _cell);
                long j0 = (long)Math.Floor(minY / _cell), j1 = (long)Math.Floor(maxY / _cell);
                if ((i1 - i0 + 1) * (j1 - j0 + 1) > 10000) { i1 = Math.Min(i1, i0 + 99); j1 = Math.Min(j1, j0 + 99); }
                for (long i = i0; i <= i1; i++)
                    for (long j = j0; j <= j1; j++)
                    {
                        long k = (i << 32) ^ (j & 0xFFFFFFFFL);
                        if (!_grid.TryGetValue(k, out var list)) _grid[k] = list = new List<int>();
                        list.Add(t);
                    }
            }
        }

        private long CellKey(double x, double y)
        {
            long i = (long)Math.Floor(x / _cell), j = (long)Math.Floor(y / _cell);
            return (i << 32) ^ (j & 0xFFFFFFFFL);
        }

        // ── 기하 ─────────────────────────────────────────────

        private static double Dist2(double ax, double ay, double bx, double by) { double dx = ax - bx, dy = ay - by; return dx * dx + dy * dy; }

        /// <summary>양수 = 반시계 (c가 a→b 왼쪽)</summary>
        private static double Orient(double ax, double ay, double bx, double by, double cx, double cy) =>
            (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);

        private double Orient(int a, int b, int c) => Orient(X[a], Y[a], X[b], Y[b], X[c], Y[c]);

        private bool SegmentsCross(int a, int b, int c, int d)
        {
            if (a == c || a == d || b == c || b == d) return false;
            double o1 = Orient(a, b, c), o2 = Orient(a, b, d), o3 = Orient(c, d, a), o4 = Orient(c, d, b);
            return ((o1 > 0 && o2 < 0) || (o1 < 0 && o2 > 0)) && ((o3 > 0 && o4 < 0) || (o3 < 0 && o4 > 0));
        }

        /// <summary>점 p가 a-b 선분 위(끝점 제외)에 있는지</summary>
        private bool OnSegment(int a, int b, int p)
        {
            if (p == a || p == b) return false;
            double len2 = Dist2(X[a], Y[a], X[b], Y[b]);
            double cross = Orient(a, b, p);
            if (cross * cross > 1e-12 * len2 * Math.Max(1, len2)) return false;
            double t = ((X[p] - X[a]) * (X[b] - X[a]) + (Y[p] - Y[a]) * (Y[b] - Y[a])) / len2;
            return t > 1e-9 && t < 1 - 1e-9;
        }

        private static double Circumradius2(double ax, double ay, double bx, double by, double cx, double cy)
        {
            double dx = bx - ax, dy = by - ay, ex = cx - ax, ey = cy - ay;
            double bl = dx * dx + dy * dy, cl = ex * ex + ey * ey, d = 0.5 / (dx * ey - dy * ex);
            double x = (ey * bl - dy * cl) * d, y = (dx * cl - ex * bl) * d;
            var r = x * x + y * y;
            return double.IsNaN(r) ? double.PositiveInfinity : r;
        }

        private static void Circumcenter(double ax, double ay, double bx, double by, double cx, double cy, out double x, out double y)
        {
            double dx = bx - ax, dy = by - ay, ex = cx - ax, ey = cy - ay;
            double bl = dx * dx + dy * dy, cl = ex * ex + ey * ey, d = 0.5 / (dx * ey - dy * ex);
            x = ax + (ey * bl - dy * cl) * d;
            y = ay + (dx * cl - ex * bl) * d;
        }

        /// <summary>p가 a,b,c(반시계) 외접원 안에 있는지 (행렬식 &gt; 0)</summary>
        private static bool InCircle(double ax, double ay, double bx, double by, double cx, double cy, double px, double py)
        {
            double dx = ax - px, dy = ay - py, ex = bx - px, ey = by - py, fx = cx - px, fy = cy - py;
            double ap = dx * dx + dy * dy, bp = ex * ex + ey * ey, cp = fx * fx + fy * fy;
            return dx * (ey * cp - bp * fy) - dy * (ex * cp - bp * fx) + ap * (ex * fy - ey * fx) > 0;
        }

        private static bool PointInPolygon(double x, double y, IList<(double x, double y)> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                if (((poly[i].y > y) != (poly[j].y > y)) &&
                    (x < (poly[j].x - poly[i].x) * (y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x))
                    inside = !inside;
            }
            return inside;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Terrain.SurfacePointEditCommands))]

namespace DaonCad.Civil.Terrain
{
    /// <summary>
    /// 지표면(3D면) 점 추가·제거.
    /// 점이 들어가거나 빠지는 둘레의 3D면만 다시 나누므로, 나머지 삼각망·브레이크라인 구성·레이어·색은 그대로다.
    /// (기존: 현재 공간의 모든 3D면을 지우고 전체를 다시 삼각분할 → 다른 지표면까지 합쳐지고 색이 초기화되던 문제)
    /// </summary>
    public sealed class SurfacePointEditCommands
    {
        private const double Tol = 1e-4;

        [CommandMethod("DAONCAD", "SURFADDPOINT", CommandFlags.Modal)]
        public void AddPoint()
        {
            while (true)
            {
                var r = Acad.Ed.GetPoint(new PromptPointOptions("\n지표면에 추가할 점 지정 (엔터 = 끝): ") { AllowNone = true });
                if (r.Status != PromptStatus.OK) return;
                var wp = r.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                if (!AddOne(wp)) return;
            }
        }

        private static bool AddOne(Point3d wp)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ids = TerrainSource.AllFaces(tr);
                if (ids.Count == 0) { Acad.Write("\n현재 공간에 삼각망 3D면이 없습니다."); return false; }

                // 점을 품은 3D면 찾기
                Face host = null; double hostZ = 0;
                foreach (var id in ids)
                {
                    var f = (Face)tr.GetObject(id, OpenMode.ForRead);
                    var poly = Corners(f);
                    if (poly.Count < 3) continue;
                    double? fz = ZInFace(poly, wp.X, wp.Y);
                    if (fz.HasValue) { host = f; hostZ = fz.Value; break; }
                }
                if (host == null) { Acad.Write("\n지표면(3D면) 안쪽 점이 아닙니다. 바깥으로 넓히려면 SVT로 삼각망을 다시 그리세요."); return true; }

                var corners = Corners(host);
                if (corners.Any(c => Math.Abs(c.X - wp.X) < Tol && Math.Abs(c.Y - wp.Y) < Tol)) { Acad.Write("\n이미 있는 꼭짓점입니다. 높이를 고치려면 ELEDIT를 쓰세요."); return true; }

                double defZ = Math.Abs(wp.Z) > 1e-9 ? wp.Z : hostZ;
                var z = Acad.GetDouble($"추가할 점의 지반고 Z <{defZ.ToString("F3", CultureInfo.InvariantCulture)}>: ", defZ, true);
                if (z == null) return false;
                var p = new Point3d(wp.X, wp.Y, z.Value);

                // 품은 면을 점 기준 부채꼴로 나눈다 (삼각형 → 3개, 사각형 → 4개)
                host.UpgradeOpen();
                int n = 0, removed = 1;
                for (int i = 0; i < corners.Count; i++)
                {
                    var a = corners[i]; var b = corners[(i + 1) % corners.Count];
                    if (Math.Abs(Cross(a, b, p)) < 1e-12) continue;   // 점이 변 위에 있으면 납작한 면은 건너뜀
                    AddFaceLike(tr, host, a, b, p); n++;
                }
                // 점이 변 위에 있으면 그 변을 공유하는 이웃 면도 둘로 나눈다
                int nb = 0;
                for (int i = 0; i < corners.Count; i++)
                {
                    var a = corners[i]; var b = corners[(i + 1) % corners.Count];
                    if (Math.Abs(Cross(a, b, p)) > 1e-9 * Math.Max(1, a.DistanceTo(b))) continue;
                    foreach (var id in ids)
                    {
                        if (id == host.ObjectId) continue;
                        var f = (Face)tr.GetObject(id, OpenMode.ForRead);
                        var cs = Corners(f);
                        int ia = cs.FindIndex(c => Same(c, a)), ib = cs.FindIndex(c => Same(c, b));
                        if (ia < 0 || ib < 0) continue;
                        f.UpgradeOpen();
                        for (int k = 0; k < cs.Count; k++)
                        {
                            var u = cs[k]; var v = cs[(k + 1) % cs.Count];
                            if ((Same(u, a) && Same(v, b)) || (Same(u, b) && Same(v, a))) continue;
                            AddFaceLike(tr, f, u, v, p);
                        }
                        f.Erase(); nb++; removed++; n += cs.Count - 1;
                        break;
                    }
                }
                host.Erase();
                tr.Commit();
                Acad.Write($"\n점 ({p.X:F2}, {p.Y:F2}, {p.Z:F3}) 추가 — 3D면 {removed}개를 {n}개로 나눴습니다.");
                return true;
            }
        }

        [CommandMethod("DAONCAD", "SURFDELPOINT", CommandFlags.Modal)]
        public void DeletePoint()
        {
            while (true)
            {
                var r = Acad.Ed.GetPoint(new PromptPointOptions("\n지울 지표면 꼭짓점 지정 (엔터 = 끝): ") { AllowNone = true });
                if (r.Status != PromptStatus.OK) return;
                var wp = r.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                DeleteOne(wp);
            }
        }

        private static void DeleteOne(Point3d wp)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ids = TerrainSource.AllFaces(tr);
                if (ids.Count == 0) { Acad.Write("\n현재 공간에 삼각망 3D면이 없습니다."); return; }

                // 가장 가까운 꼭짓점
                Point3d best = default; double bd = double.MaxValue;
                foreach (var id in ids)
                    foreach (var c in Corners((Face)tr.GetObject(id, OpenMode.ForRead)))
                    {
                        double d = Math.Sqrt((c.X - wp.X) * (c.X - wp.X) + (c.Y - wp.Y) * (c.Y - wp.Y));
                        if (d < bd) { bd = d; best = c; }
                    }
                if (bd > 0.5)
                {
                    var ok = Acad.AskYesNo($"가장 가까운 꼭짓점이 {bd:0.###}m 떨어져 있습니다 ({best.X:F2}, {best.Y:F2}). 이 꼭짓점을 지울까요?", false);
                    if (ok != true) return;
                }

                // 그 꼭짓점을 쓰는 면들(별 모양)과 바깥 둘레 변
                var star = new List<Face>();
                var edges = new List<(Point3d a, Point3d b)>();
                foreach (var id in ids)
                {
                    var f = (Face)tr.GetObject(id, OpenMode.ForRead);
                    var cs = Corners(f);
                    int k = cs.FindIndex(c => Same(c, best));
                    if (k < 0) continue;
                    star.Add(f);
                    for (int i = 0; i < cs.Count; i++)
                        if (i != k && (i + 1) % cs.Count != k) edges.Add((cs[i], cs[(i + 1) % cs.Count]));
                }
                var ring = Chain(edges);
                if (ring == null || ring.Count < 3) { Acad.Write("\n이 꼭짓점 둘레를 다시 나눌 수 없습니다 (가장자리의 외딴 점이거나 둘레가 끊어짐)."); return; }

                var tin = Tin.Build(ring.Select(p => (p.X, p.Y, p.Z)).ToList());
                tin.KeepInside(ring.Select(p => (p.X, p.Y)).ToList());
                if (tin.AliveCount == 0) { Acad.Write("\n둘레를 삼각형으로 나누지 못했습니다."); return; }

                var like = star[0];
                foreach (var (a, b, c) in tin.Faces())
                {
                    Point3d P(int i) => new Point3d(tin.X[i] + tin.OriginX, tin.Y[i] + tin.OriginY, tin.Z[i]);
                    AddFaceLike(tr, like, P(a), P(b), P(c));
                }
                foreach (var f in star) { f.UpgradeOpen(); f.Erase(); }
                tr.Commit();
                Acad.Write($"\n꼭짓점 ({best.X:F2}, {best.Y:F2}, Z {best.Z:F3}) 제거 — 3D면 {star.Count}개를 {tin.AliveCount}개로 다시 나눴습니다.");
            }
        }

        /// <summary>끊긴 변들을 이어 둘레 점열로 만든다 (닫히면 닫힌 고리, 가장자리 꼭짓점이면 열린 사슬)</summary>
        private static List<Point3d> Chain(List<(Point3d a, Point3d b)> edges)
        {
            if (edges.Count == 0) return null;
            var left = new List<(Point3d a, Point3d b)>(edges);
            // 열린 사슬이면 한 번만 나오는 끝점에서 시작 (면마다 감은 방향이 달라도 되게 양방향으로 잇는다)
            var ends = left.SelectMany(e => new[] { e.a, e.b }).ToList();
            Point3d? first = null;
            foreach (var q in ends) if (ends.Count(o => Same(o, q)) == 1) { first = q; break; }
            int start = 0;
            if (first.HasValue) start = left.FindIndex(e => Same(e.a, first.Value) || Same(e.b, first.Value));
            var s0 = left[start];
            bool flip = first.HasValue && Same(s0.b, first.Value);
            var res = new List<Point3d> { flip ? s0.b : s0.a, flip ? s0.a : s0.b };
            left.RemoveAt(start);
            while (left.Count > 0)
            {
                var tail = res[res.Count - 1];
                int i = left.FindIndex(e => Same(e.a, tail));
                bool rev = false;
                if (i < 0) { i = left.FindIndex(e => Same(e.b, tail)); rev = true; }
                if (i < 0) return null;
                var nx = rev ? left[i].a : left[i].b;
                left.RemoveAt(i);
                if (Same(nx, res[0])) break;
                res.Add(nx);
            }
            return left.Count == 0 ? res : null;
        }

        private static void AddFaceLike(Transaction tr, Face like, Point3d a, Point3d b, Point3d c)
        {
            var f = new Face(a, b, c, c, true, true, true, true);
            f.SetPropertiesFrom(like);
            Acad.Add(tr, f);
        }

        /// <summary>3D면 꼭짓점 (삼각형이면 3개, 사각형이면 4개; 겹친 꼭짓점 제외)</summary>
        private static List<Point3d> Corners(Face f)
        {
            var res = new List<Point3d>();
            for (short k = 0; k < 4; k++)
            {
                var p = f.GetVertexAt(k);
                if (res.Count == 0 || (!Same(res[res.Count - 1], p) && !(k == 3 && Same(res[0], p)))) res.Add(p);
            }
            return res;
        }

        /// <summary>면(볼록 다각형) 안이면 보간 Z, 밖이면 null</summary>
        private static double? ZInFace(List<Point3d> poly, double x, double y)
        {
            for (int t = 1; t + 1 < poly.Count; t++)
            {
                Point3d a = poly[0], b = poly[t], c = poly[t + 1];
                double d = (b.Y - c.Y) * (a.X - c.X) + (c.X - b.X) * (a.Y - c.Y);
                if (Math.Abs(d) < 1e-15) continue;
                double l1 = ((b.Y - c.Y) * (x - c.X) + (c.X - b.X) * (y - c.Y)) / d;
                double l2 = ((c.Y - a.Y) * (x - c.X) + (a.X - c.X) * (y - c.Y)) / d;
                double l3 = 1 - l1 - l2;
                if (l1 >= -1e-9 && l2 >= -1e-9 && l3 >= -1e-9) return l1 * a.Z + l2 * b.Z + l3 * c.Z;
            }
            return null;
        }

        private static double Cross(Point3d a, Point3d b, Point3d p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
        private static bool Same(Point3d a, Point3d b) => Math.Abs(a.X - b.X) < Tol && Math.Abs(a.Y - b.Y) < Tol;
    }
}

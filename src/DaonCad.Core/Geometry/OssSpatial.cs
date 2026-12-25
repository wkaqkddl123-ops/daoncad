using System;
using System.Collections.Generic;
using System.Linq;
using NetTopologySuite.Geometries;
using NetTopologySuite.Geometries.Prepared;
using NetTopologySuite.Triangulate;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace DaonCad.Core.Oss
{
    /// <summary>
    /// NetTopologySuite(BSD-3-Clause) 기반 공간 연산.
    ///  - PreparedGeometry 로 대량 배치 판정(포함/교차)을 빠르게 처리
    ///  - Buffer 로 내부 이격/제외구역 생성
    ///  - Conforming Delaunay 로 브레이크라인 포함 TIN 생성
    /// </summary>
    public static class OssSpatial
    {
        private static readonly GeometryFactory Factory = new GeometryFactory(new PrecisionModel(1e9), 0);

        /// <summary>외곽 루프(+구멍)를 NTS 폴리곤으로 만든다.</summary>
        public static Polygon ToPolygon(
            IReadOnlyList<(double X, double Y)> outer,
            IEnumerable<IReadOnlyList<(double X, double Y)>> holes = null)
        {
            if (outer == null || outer.Count < 3) return null;
            var shell = Factory.CreateLinearRing(CloseRing(outer));
            var rings = new List<LinearRing>();
            if (holes != null)
                foreach (var h in holes)
                    if (h != null && h.Count >= 3) rings.Add(Factory.CreateLinearRing(CloseRing(h)));
            return Factory.CreatePolygon(shell, rings.ToArray());
        }

        /// <summary>준비된(prepared) 폴리곤을 만들어 반복 판정에 재사용한다.</summary>
        public static IPreparedGeometry Prepare(Polygon polygon) =>
            polygon == null ? null : PreparedGeometryFactory.Prepare(polygon);

        public static bool ContainsPoint(IPreparedGeometry prepared, double x, double y) =>
            prepared != null && prepared.Contains(Factory.CreatePoint(new Coordinate(x, y)));

        /// <summary>폴리곤을 distance 만큼 확장(양수)/축소(음수)한다.</summary>
        public static List<List<(double X, double Y)>> Buffer(
            IReadOnlyList<(double X, double Y)> outer, double distance,
            IEnumerable<IReadOnlyList<(double X, double Y)>> holes = null)
        {
            var loops = new List<IReadOnlyList<(double X, double Y)>>();
            if (outer != null && outer.Count >= 3) loops.Add(outer);
            if (holes != null) loops.AddRange(holes.Where(h => h != null && h.Count >= 3));
            if (loops.Count == 0) return new List<List<(double, double)>>();
            return OssGeometry.Offset(loops, distance);
        }

        /// <summary>
        /// 구속 조건(브레이크라인)을 포함하는 Delaunay 삼각망.
        /// 반환값은 각 삼각형의 3점(반시계) 목록.
        /// </summary>
        public static List<List<(double X, double Y)>> Delaunay(
            IEnumerable<(double X, double Y)> sites,
            IEnumerable<((double X, double Y) A, (double X, double Y) B)> constraints = null)
        {
            var pts = sites?.ToList() ?? new List<(double, double)>();
            if (pts.Count < 3) return new List<List<(double, double)>>();

            var builder = new ConformingDelaunayTriangulationBuilder();
            builder.SetSites(Factory.CreateMultiPointFromCoords(pts.Select(p => new Coordinate(p.X, p.Y)).ToArray()));
            if (constraints != null)
            {
                var lines = constraints
                    .Select(c => Factory.CreateLineString(new[]
                    {
                        new Coordinate(c.A.X, c.A.Y), new Coordinate(c.B.X, c.B.Y)
                    }))
                    .ToList();
                if (lines.Count > 0) builder.Constraints = Factory.CreateMultiLineString(lines.ToArray());
            }
            builder.Tolerance = 1e-6;

            var triangles = new List<List<(double, double)>>();
            var geom = builder.GetTriangles(Factory);
            for (int i = 0; i < geom.NumGeometries; i++)
            {
                var poly = geom.GetGeometryN(i) as Polygon;
                if (poly == null) continue;
                var coords = poly.ExteriorRing.Coordinates;
                if (coords.Length < 4) continue;
                triangles.Add(new List<(double, double)>
                {
                    (coords[0].X, coords[0].Y),
                    (coords[1].X, coords[1].Y),
                    (coords[2].X, coords[2].Y)
                });
            }
            return triangles;
        }

        private static Coordinate[] CloseRing(IReadOnlyList<(double X, double Y)> ring)
        {
            var list = new List<Coordinate>(ring.Count + 1);
            foreach (var p in ring) list.Add(new Coordinate(p.X, p.Y));
            if (!list[0].Equals2D(list[list.Count - 1])) list.Add(new Coordinate(list[0].X, list[0].Y));
            return list.ToArray();
        }

        private static List<List<(double X, double Y)>> FromGeometry(NtsGeometry geom)
        {
            var result = new List<List<(double, double)>>();
            if (geom == null || geom.IsEmpty) return result;

            void AddRing(LineString ring)
            {
                var loop = new List<(double, double)>();
                var coords = ring.Coordinates;
                for (int i = 0; i < coords.Length - 1; i++) loop.Add((coords[i].X, coords[i].Y));
                if (loop.Count >= 3) result.Add(loop);
            }

            if (geom is Polygon poly)
            {
                AddRing(poly.ExteriorRing);
                for (int i = 0; i < poly.NumInteriorRings; i++) AddRing(poly.GetInteriorRingN(i));
            }
            else if (geom is MultiPolygon multi)
            {
                for (int i = 0; i < multi.NumGeometries; i++)
                    foreach (var loop in FromGeometry(multi.GetGeometryN(i))) result.Add(loop);
            }
            return result;
        }
    }
}

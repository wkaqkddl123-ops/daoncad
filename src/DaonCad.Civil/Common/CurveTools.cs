using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace DaonCad.Civil
{
    /// <summary>종단 선(지반선/계획선)을 다루는 도우미</summary>
    public static class CurveTools
    {
        /// <summary>도면 X 위치에서 선의 Y (수직선과 교차). 교차하지 않으면 null.</summary>
        public static double? YAtX(Curve c, double x)
        {
            var ext = c.GeometricExtents;
            if (x < ext.MinPoint.X - 1e-6 || x > ext.MaxPoint.X + 1e-6) return null;

            using (var xl = new Xline { BasePoint = new Point3d(x, ext.MinPoint.Y, 0), UnitDir = Vector3d.YAxis })
            {
                var pts = new Point3dCollection();
                c.IntersectWith(xl, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero);
                if (pts.Count == 0)
                {
                    // 선 끝점과 정확히 같은 X일 때 교차를 놓칠 수 있다
                    if (Math.Abs(c.StartPoint.X - x) < 1e-6) return c.StartPoint.Y;
                    if (Math.Abs(c.EndPoint.X - x) < 1e-6) return c.EndPoint.Y;
                    return null;
                }
                return pts.Cast<Point3d>().Max(p => p.Y);
            }
        }

        /// <summary>선의 꼭짓점 (X 오름차순). 폴리선/선/2D·3D 폴리선 지원.</summary>
        public static List<Point2d> Vertices(Curve c, Transaction tr)
        {
            var pts = new List<Point2d>();
            switch (c)
            {
                case Polyline pl:
                    for (int i = 0; i < pl.NumberOfVertices; i++) pts.Add(pl.GetPoint2dAt(i));
                    break;
                case Line ln:
                    pts.Add(new Point2d(ln.StartPoint.X, ln.StartPoint.Y));
                    pts.Add(new Point2d(ln.EndPoint.X, ln.EndPoint.Y));
                    break;
                case Polyline2d p2:
                    foreach (ObjectId id in p2)
                    {
                        var v = (Vertex2d)tr.GetObject(id, OpenMode.ForRead);
                        if (v.VertexType != Vertex2dType.SplineControlVertex) pts.Add(new Point2d(v.Position.X, v.Position.Y));
                    }
                    break;
                case Polyline3d p3:
                    foreach (ObjectId id in p3)
                    {
                        var v = (PolylineVertex3d)tr.GetObject(id, OpenMode.ForRead);
                        if (v.VertexType != Vertex3dType.ControlVertex) pts.Add(new Point2d(v.Position.X, v.Position.Y));
                    }
                    break;
                default:
                    pts.Add(new Point2d(c.StartPoint.X, c.StartPoint.Y));
                    pts.Add(new Point2d(c.EndPoint.X, c.EndPoint.Y));
                    break;
            }
            if (pts.Count > 1 && pts[0].X > pts[pts.Count - 1].X) pts.Reverse();
            return pts;
        }

        public static double MinX(Curve c) => Math.Min(c.StartPoint.X, c.EndPoint.X);
        public static double MaxX(Curve c) => Math.Max(c.StartPoint.X, c.EndPoint.X);

        /// <summary>start부터 end까지 interval 배수 위치의 누가거리 (끝 포함)</summary>
        public static List<double> IntervalStations(double start, double end, double interval, bool includeEnds)
        {
            var list = new List<double>();
            if (interval <= 0) return list;
            if (includeEnds) list.Add(start);
            for (double s = Math.Ceiling((start - 1e-6) / interval) * interval; s <= end + 1e-6; s += interval)
                if (!list.Any(v => Math.Abs(v - s) < 1e-6)) list.Add(Math.Round(s, 6));
            if (includeEnds && !list.Any(v => Math.Abs(v - end) < 1e-6)) list.Add(end);
            return list;
        }

        /// <summary>정체인(간격의 배수)인지</summary>
        public static bool IsFullChain(double sta, double interval) =>
            interval > 0 && Math.Abs(sta / interval - Math.Round(sta / interval)) < 1e-6;
    }
}

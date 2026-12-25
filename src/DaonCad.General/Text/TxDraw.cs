using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Core;

namespace DaonCad.General.Tx
{
    /// <summary>문자 상자 (가운데, 반폭, 반높이, 회전) — 문자 방향 기준</summary>
    internal struct TxBox
    {
        public Point3d C;
        public double Hw, Hh, Rot;
        public TxBox(Point3d c, double hw, double hh, double rot) { C = c; Hw = hw; Hh = hh; Rot = rot; }

        public Vector3d U => new Vector3d(Math.Cos(Rot), Math.Sin(Rot), 0);
        public Vector3d V => new Vector3d(-Math.Sin(Rot), Math.Cos(Rot), 0);

        /// <summary>도형 꼭짓점(가운데 기준 로컬)을 도면 점으로</summary>
        public Point3d At(double x, double y) => C + U * x + V * y;

        public TxBox Grow(double o) => new TxBox(C, Hw + o, Hh + o, Rot);

        public bool Contains(Point3d p)
        {
            var d = p - C;
            return Math.Abs(d.DotProduct(U)) <= Hw + 1e-9 && Math.Abs(d.DotProduct(V)) <= Hh + 1e-9;
        }

        public List<Point3d> Corners() => new List<Point3d> { At(-Hw, -Hh), At(Hw, -Hh), At(Hw, Hh), At(-Hw, Hh) };
    }

    /// <summary>문자 작성(2차) 도면 쪽 공용: 문자 상자, 도형 그리기, 그룹, 그리기 순서, 선 위 점, 선 자르기, 마스크</summary>
    internal static class TxDraw
    {
        public const string MaskGroup = "다온CAD 문자 마스크";

        /// <summary>문자 상자: 회전을 풀어 범위를 잰 뒤 다시 돌린다 (단일행·여러 줄 문자)</summary>
        public static TxBox? Box(Entity e)
        {
            try
            {
                double rot; Point3d pivot; Entity c;
                if (e is DBText d) { rot = d.Rotation; pivot = d.Position; var k = (DBText)d.Clone(); k.Rotation = 0; c = k; }
                else if (e is MText m) { rot = m.Rotation; pivot = m.Location; var k = (MText)m.Clone(); k.Rotation = 0; c = k; }
                else return null;
                var x = c.GeometricExtents;
                c.Dispose();
                var mid = new Point3d((x.MinPoint.X + x.MaxPoint.X) / 2, (x.MinPoint.Y + x.MaxPoint.Y) / 2, pivot.Z);
                var center = mid.RotateBy(rot, Vector3d.ZAxis, pivot);
                return new TxBox(center, (x.MaxPoint.X - x.MinPoint.X) / 2, (x.MaxPoint.Y - x.MinPoint.Y) / 2, rot);
            }
            catch (Autodesk.AutoCAD.Runtime.Exception) { return null; }
        }

        /// <summary>도형 그리기 (가운데 box.C, 문자 방향 box.Rot). 만든 객체 id들.</summary>
        public static List<ObjectId> Shape(Transaction tr, TxShape shape, TxBox at, double a, double b, double r, bool hex90, bool ellipsePoly,
            string layer, Color color = null, double width = 0)
        {
            var res = new List<ObjectId>();
            if (shape == TxShape.None) return res;
            Entity ent;
            if (shape == TxShape.Circle) ent = new Circle(at.C, Vector3d.ZAxis, a);
            else if (shape == TxShape.Ellipse && !ellipsePoly)
            {
                double big = Math.Max(a, b), small = Math.Min(a, b);
                var major = (a >= b ? at.U : at.V) * big;
                ent = new Ellipse(at.C, Vector3d.ZAxis, major, small / big, 0, 2 * Math.PI);
            }
            else
            {
                var v = TxGeom.Outline(shape, a, b, r, hex90, ellipsePoly);
                if (v == null) return res;
                ent = Poly(at, v, width);
            }
            res.Add(Add(tr, ent, layer, color));
            if (width > 0 && ent is Circle ci)
            {
                // 원은 선 두께가 없으므로 두께 있는 폴리선으로 바꾼다
                ci.Erase();
                res.Clear();
                res.Add(Add(tr, Poly(at, new List<TxVertex> { new TxVertex(-a, 0, 1), new TxVertex(a, 0, 1) }, width), layer, color));
            }
            return res;
        }

        public static Polyline Poly(TxBox at, IList<TxVertex> v, double width = 0)
        {
            var pl = new Polyline();
            for (int i = 0; i < v.Count; i++)
            {
                var p = at.At(v[i].X, v[i].Y);
                pl.AddVertexAt(i, new Point2d(p.X, p.Y), v[i].Bulge, 0, 0);
            }
            pl.Closed = true;
            pl.Elevation = at.C.Z;
            if (width > 0) pl.ConstantWidth = width;
            return pl;
        }

        public static ObjectId Add(Transaction tr, Entity e, string layer, Color color = null)
        {
            var db = Acad.Db;
            e.SetDatabaseDefaults(db);
            if (!string.IsNullOrWhiteSpace(layer)) { Layer.LayerDb.Ensure(tr, db, layer.Trim(), 7); e.Layer = layer.Trim(); }
            if (color != null) e.Color = color;
            var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            var id = space.AppendEntity(e);
            global::DaonCad.Core.AnnotationFont.Register(tr, e, true);
            return id;
        }

        /// <summary>ACI 색 (256 = 도면층별, 0 = 블록별)</summary>
        public static Color Aci(int i) =>
            i == 256 ? Color.FromColorIndex(ColorMethod.ByLayer, 256) : i == 0 ? Color.FromColorIndex(ColorMethod.ByBlock, 0) : Color.FromColorIndex(ColorMethod.ByAci, (short)Math.Max(1, Math.Min(255, i)));

        /// <summary>이름 없는 그룹으로 묶기 (설명 = 다온CAD 표시)</summary>
        public static void Group(Transaction tr, IEnumerable<ObjectId> ids, string description)
        {
            var list = ids.Where(i => !i.IsNull).Distinct().ToArray();
            if (list.Length < 2) return;
            var gd = (DBDictionary)tr.GetObject(Acad.Db.GroupDictionaryId, OpenMode.ForWrite);
            var g = new Group(description, true);
            gd.SetAt("*", g);
            global::DaonCad.Core.AnnotationFont.Register(tr, g, true);
            g.Append(new ObjectIdCollection(list));
        }

        /// <summary>객체가 들어 있는 그룹들 (설명이 같은 것만)</summary>
        public static List<Group> GroupsOf(Transaction tr, Entity e, string description)
        {
            var res = new List<Group>();
            var rs = e.GetPersistentReactorIds();
            if (rs == null) return res;
            foreach (ObjectId id in rs)
            {
                if (id.IsErased || !id.IsValid) continue;
                if (tr.GetObject(id, OpenMode.ForRead) is Group g && g.Description == description) res.Add(g);
            }
            return res;
        }

        /// <summary>ids를 기준 객체 아래로 (그리기 순서)</summary>
        public static void Below(Transaction tr, IEnumerable<ObjectId> ids, ObjectId target)
        {
            var list = ids.Where(i => !i.IsNull && i != target).ToArray();
            if (list.Length == 0) return;
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
            var dot = (DrawOrderTable)tr.GetObject(space.DrawOrderTableId, OpenMode.ForWrite);
            dot.MoveBelow(new ObjectIdCollection(list), target);
        }

        // ── 선 위 점 ───────────────────────────────────────────────────

        public static double Length(Curve c) => c.GetDistanceAtParameter(c.EndParam);

        /// <summary>거리 d의 점과 진행 방향 각도 (닫힌 선은 한 바퀴 돌려 맞춘다)</summary>
        public static (Point3d p, double ang) At(Curve c, double d)
        {
            double len = Length(c);
            if (c.Closed && len > 0) { d %= len; if (d < 0) d += len; }
            d = Math.Max(0, Math.Min(len, d));
            var p = c.GetPointAtDist(d);
            var t = c.GetFirstDerivative(c.GetParameterAtPoint(p));
            return (p, t.Length < 1e-12 ? 0 : Math.Atan2(t.Y, t.X));
        }

        /// <summary>폴리선 정점 거리들 (폴리선이 아니면 null)</summary>
        public static List<double> VertexDist(Curve c)
        {
            if (!(c is Polyline pl) || pl.NumberOfVertices < 3) return null;
            var res = new List<double>();
            int n = pl.Closed ? pl.NumberOfVertices + 1 : pl.NumberOfVertices;
            for (int i = 0; i < n; i++) res.Add(i == pl.NumberOfVertices ? Length(c) : pl.GetDistanceAtParameter(i));
            return res;
        }

        public static double DistOf(Curve c, Point3d p) => c.GetDistAtPoint(c.GetClosestPointTo(p, false));

        // ── 선 자르기 ──────────────────────────────────────────────────

        /// <summary>
        /// 상자 안으로 지나는 부분을 잘라낸다. 원래 선은 지우고 남은 조각 id들을 돌려준다 (안 걸리면 원래 id 그대로).
        /// </summary>
        public static List<ObjectId> TrimInside(Transaction tr, ObjectId id, TxBox box)
        {
            var keep = new List<ObjectId> { id };
            var c = tr.GetObject(id, OpenMode.ForRead) as Curve;
            if (c == null) return keep;
            var pts = new Point3dCollection();
            // 상자 외곽 폴리선과 만나는 점
            using (var pl = new Polyline())
            {
                var cs = box.Corners();
                for (int i = 0; i < cs.Count; i++) pl.AddVertexAt(i, new Point2d(cs[i].X, cs[i].Y), 0, 0, 0);
                pl.Closed = true;
                pl.Elevation = c.StartPoint.Z;
                c.IntersectWith(pl, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero);
            }
            if (pts.Count == 0) return keep;
            var prm = new List<double>();
            foreach (Point3d p in pts)
            {
                try { prm.Add(c.GetParameterAtPoint(c.GetClosestPointTo(p, false))); } catch (Autodesk.AutoCAD.Runtime.Exception) { }
            }
            prm = prm.Distinct().OrderBy(x => x).ToList();
            prm = prm.Where((x, i) => i == 0 || x - prm[i - 1] > 1e-9).ToList();
            if (prm.Count == 0) return keep;
            DBObjectCollection parts;
            try { parts = c.GetSplitCurves(new DoubleCollection(prm.ToArray())); }
            catch (Autodesk.AutoCAD.Runtime.Exception) { return keep; }
            var res = new List<ObjectId>();
            var space = (BlockTableRecord)tr.GetObject(c.OwnerId, OpenMode.ForWrite);
            foreach (DBObject o in parts)
            {
                var k = (Curve)o;
                double len = Length(k);
                if (len < 1e-9 || box.Contains(k.GetPointAtDist(len / 2))) { k.Dispose(); continue; }
                res.Add(space.AppendEntity(k));
                global::DaonCad.Core.AnnotationFont.Register(tr, k, true);
            }
            c.UpgradeOpen();
            c.Erase();
            return res;
        }

        /// <summary>배경 마스크 쓴 여러 줄 문자 (가운데 맞춤)</summary>
        public static MText MaskedText(Transaction tr, string s, Point3d at, double h, double rot, ObjectId style, double widthFactor, double scale, string layer, Color color = null)
        {
            var m = new MText();
            m.SetDatabaseDefaults(Acad.Db);
            if (!style.IsNull) m.TextStyleId = style;
            m.TextHeight = h;
            m.Attachment = AttachmentPoint.MiddleCenter;
            m.Location = at;
            m.Rotation = rot;
            m.Contents = (Math.Abs(widthFactor - 1) > 1e-9 ? "\\W" + widthFactor.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ";" : "") + TxCore.Escape(s);
            Add(tr, m, layer, color);
            m.BackgroundFill = true;
            m.UseBackgroundColor = true;
            m.BackgroundScaleFactor = Math.Max(1, Math.Min(5, scale));
            return m;
        }

        /// <summary>다각형 객체 가리기 (점 3개 미만이면 Null)</summary>
        public static ObjectId Wipe(Transaction tr, IList<Point3d> pts, string layer)
        {
            if (pts.Count < 3) return ObjectId.Null;
            var pc = new Point2dCollection(pts.Select(p => new Point2d(p.X, p.Y)).Concat(new[] { new Point2d(pts[0].X, pts[0].Y) }).ToArray());
            var w = new Wipeout();
            w.SetDatabaseDefaults(Acad.Db);
            w.SetFrom(pc, Vector3d.ZAxis);
            return Add(tr, w, layer);
        }

        /// <summary>다각형 솔리드 해치</summary>
        public static ObjectId Solid(Transaction tr, IList<Point3d> pts, string layer, Color color)
        {
            if (pts.Count < 3) return ObjectId.Null;
            var h = new Hatch();
            var id = Add(tr, h, layer, color);
            h.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
            h.Associative = false;
            h.Elevation = pts[0].Z;
            var loop = pts.Concat(new[] { pts[0] }).ToList();
            h.AppendLoop(HatchLoopTypes.Polyline | HatchLoopTypes.External,
                new Point2dCollection(loop.Select(p => new Point2d(p.X, p.Y)).ToArray()), new DoubleCollection(new double[loop.Count]));
            h.EvaluateHatch(true);
            return id;
        }

        /// <summary>현재 공간의 곡선들 중 상자 범위와 겹치는 것 (레이어 거르기)</summary>
        public static List<ObjectId> CurvesNear(Transaction tr, TxBox box, string layer)
        {
            var corners = box.Corners();
            double x0 = corners.Min(p => p.X), x1 = corners.Max(p => p.X), y0 = corners.Min(p => p.Y), y1 = corners.Max(p => p.Y);
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
            var res = new List<ObjectId>();
            foreach (ObjectId id in space)
            {
                if (!id.ObjectClass.IsDerivedFrom(Autodesk.AutoCAD.Runtime.RXObject.GetClass(typeof(Curve)))) continue;
                var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
                if (!(c is Line || c is Polyline || c is Arc || c is Circle || c is Ellipse || c is Spline)) continue;
                if (!string.IsNullOrWhiteSpace(layer) && !string.Equals(c.Layer, layer.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var x = c.GeometricExtents;
                    if (x.MaxPoint.X < x0 || x.MinPoint.X > x1 || x.MaxPoint.Y < y0 || x.MinPoint.Y > y1) continue;
                }
                catch (Autodesk.AutoCAD.Runtime.Exception) { continue; }
                res.Add(id);
            }
            return res;
        }
    }
}

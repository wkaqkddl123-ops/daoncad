using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcViewport = Autodesk.AutoCAD.DatabaseServices.Viewport;

namespace DaonCad.General.Vp
{
    /// <summary>뷰포트 명령 공용: 모형↔배치 변환, 뷰포트 고르기, 경계, 배치 만들기</summary>
    internal static class VpCore
    {
        // ── 좌표 변환 ───────────────────────────────────────────────────────

        /// <summary>뷰포트의 모형(WCS) → 배치(종이) 변환</summary>
        public static Matrix3d ModelToPaper(AcViewport vp)
        {
            var dcs2wcs = Matrix3d.Rotation(-vp.TwistAngle, vp.ViewDirection, vp.ViewTarget)
                          * Matrix3d.Displacement(vp.ViewTarget - Point3d.Origin)
                          * Matrix3d.PlaneToWorld(vp.ViewDirection);
            var dcs2ps = Matrix3d.Scaling(vp.CustomScale, vp.CenterPoint)
                         * Matrix3d.Displacement(vp.CenterPoint - new Point3d(vp.ViewCenter.X, vp.ViewCenter.Y, 0));
            return dcs2ps * dcs2wcs.Inverse();
        }

        public static Matrix3d PaperToModel(AcViewport vp) => ModelToPaper(vp).Inverse();

        /// <summary>
        /// 뷰를 정한다: 모형 점 modelCenter가 뷰포트 가운데, 축척 scale, 모형을 -twist만큼 돌려 보이게(= 뷰 비틀기 twist).
        /// 평면(위에서 본) 뷰만.
        /// </summary>
        public static void SetView(AcViewport vp, Point3d modelCenter, double scale, double twist)
        {
            vp.ViewDirection = Vector3d.ZAxis;
            vp.ViewTarget = Point3d.Origin;
            vp.TwistAngle = Norm(twist);
            var dcs = modelCenter.TransformBy(Matrix3d.Rotation(vp.TwistAngle, Vector3d.ZAxis, Point3d.Origin));
            vp.ViewCenter = new Point2d(dcs.X, dcs.Y);
            vp.CustomScale = scale;
        }

        private static double Norm(double a)
        {
            a %= Math.PI * 2;
            return a < 0 ? a + Math.PI * 2 : a;
        }

        // ── 경계 ──────────────────────────────────────────────────────────

        /// <summary>뷰포트 경계(종이 좌표). 자르기 객체가 있으면 그 모양(곡선은 잘게 나눔), 없으면 사각형.</summary>
        public static List<Point3d> PaperBoundary(Transaction tr, AcViewport vp)
        {
            if (vp.NonRectClipOn && !vp.NonRectClipEntityId.IsNull && !vp.NonRectClipEntityId.IsErased
                && tr.GetObject(vp.NonRectClipEntityId, OpenMode.ForRead) is Curve c)
                return Points(c);
            double w = vp.Width / 2, h = vp.Height / 2;
            var p = vp.CenterPoint;
            return new List<Point3d> { new Point3d(p.X - w, p.Y - h, 0), new Point3d(p.X + w, p.Y - h, 0), new Point3d(p.X + w, p.Y + h, 0), new Point3d(p.X - w, p.Y + h, 0) };
        }

        /// <summary>곡선을 점 목록으로 (호·곡선은 잘게 나눔)</summary>
        public static List<Point3d> Points(Curve c)
        {
            var pts = new List<Point3d>();
            if (c is Polyline pl)
            {
                for (int i = 0; i < pl.NumberOfVertices; i++)
                {
                    pts.Add(pl.GetPoint3dAt(i));
                    if (Math.Abs(pl.GetBulgeAt(i)) > 1e-9 && (i < pl.NumberOfVertices - 1 || pl.Closed))
                    {
                        double a = pl.GetParameterAtPoint(pl.GetPoint3dAt(i));
                        for (int k = 1; k < 16; k++) pts.Add(pl.GetPointAtParameter(a + k / 16.0));
                    }
                }
                return pts;
            }
            double s = c.StartParam, e = c.EndParam;
            const int n = 96;
            for (int k = 0; k < n; k++) pts.Add(c.GetPointAtParameter(s + (e - s) * k / n));
            return pts;
        }

        public static Polyline ToPolyline(IList<Point3d> pts)
        {
            var pl = new Polyline();
            for (int i = 0; i < pts.Count; i++) pl.AddVertexAt(i, new Point2d(pts[i].X, pts[i].Y), 0, 0, 0);
            pl.Closed = true;
            return pl;
        }

        /// <summary>닫힌 경계로 쓸 수 있는 객체인지 (폴리선은 열려 있어도 닫아서 씀)</summary>
        public static bool IsBoundary(Entity e) =>
            e is Polyline || e is Circle || (e is Ellipse el && el.Closed) || (e is Spline sp && sp.Closed);

        // ── 고르기 ──────────────────────────────────────────────────────────

        public static bool InPaper(Database db) => !db.TileMode;

        /// <summary>배치 탭에서 실행 중인지. 뷰포트 안(모형 공간)이면 종이 공간으로 나온다.</summary>
        public static bool RequirePaper(bool toPaper = true)
        {
            if (Acad.Db.TileMode) { Acad.Write("\n배치 탭에서 실행하세요. (모형에서는 실행되지 않습니다)"); return false; }
            if (toPaper && Convert.ToInt32(AcApp.GetSystemVariable("CVPORT")) != 1) Acad.Ed.SwitchToPaperSpace();
            return true;
        }

        public static SelectionFilter ViewportFilter() =>
            new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "VIEWPORT") });

        /// <summary>뷰포트 여러 개 고르기 (종이 공간의 첫 뷰포트 = 배치 자체는 뺀다)</summary>
        public static List<ObjectId> PickViewports(string msg)
        {
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n" + msg + ": " }, ViewportFilter());
            if (r.Status != PromptStatus.OK) return null;
            var res = new List<ObjectId>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                foreach (var id in r.Value.GetObjectIds())
                    if (tr.GetObject(id, OpenMode.ForRead) is AcViewport vp && vp.Number != 1) res.Add(id);
            if (res.Count == 0) Acad.Write("\n고른 뷰포트가 없습니다.");
            return res.Count > 0 ? res : null;
        }

        /// <summary>뷰포트 하나. 자르기 객체를 골라도 그 뷰포트로 찾아 준다.</summary>
        public static ObjectId PickViewport(string msg, bool allowNone = false)
        {
            while (true)
            {
                var o = new PromptEntityOptions("\n" + msg + ": ") { AllowNone = allowNone };
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.None) return ObjectId.Null;
                if (r.Status != PromptStatus.OK) return ObjectId.Null;
                var id = ViewportOf(r.ObjectId);
                if (!id.IsNull) return id;
                Acad.Write("\n뷰포트가 아닙니다.");
            }
        }

        /// <summary>뷰포트이거나 뷰포트 자르기 객체면 그 뷰포트 id</summary>
        public static ObjectId ViewportOf(ObjectId id)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var o = tr.GetObject(id, OpenMode.ForRead);
                if (o is AcViewport v) return v.Number == 1 ? ObjectId.Null : id;
                foreach (ObjectId vid in AllViewports(tr, o.OwnerId))
                    if (((AcViewport)tr.GetObject(vid, OpenMode.ForRead)).NonRectClipEntityId == id) return vid;
            }
            return ObjectId.Null;
        }

        /// <summary>배치 블록 안의 뷰포트들 (첫 번째 = 종이 공간 자체 제외)</summary>
        public static List<ObjectId> AllViewports(Transaction tr, ObjectId layoutBtr)
        {
            var res = new List<ObjectId>();
            if (!(tr.GetObject(layoutBtr, OpenMode.ForRead) is BlockTableRecord btr) || !btr.IsLayout) return res;
            foreach (ObjectId id in btr)
            {
                if (id.ObjectClass.DxfName != "VIEWPORT") continue;
                var vp = (AcViewport)tr.GetObject(id, OpenMode.ForRead);
                if (vp.Number == 1 || vp.IsErased) continue;
                // 꺼진(Number = -1) 뷰포트도 포함. 종이 공간 뷰포트는 배치 크기와 같은 첫 뷰포트
                res.Add(id);
            }
            // 배치가 한 번도 열리지 않으면 Number가 모두 -1이다 → 맨 앞 것을 종이 공간으로 본다
            if (res.Count > 0 && res.All(v => ((AcViewport)tr.GetObject(v, OpenMode.ForRead)).Number < 0))
            {
                var first = btr.Cast<ObjectId>().FirstOrDefault(i => i.ObjectClass.DxfName == "VIEWPORT");
                res.Remove(first);
            }
            return res;
        }

        /// <summary>현재 배치의 블록</summary>
        public static ObjectId CurrentLayoutBtr(Transaction tr, Database db)
        {
            var lo = (Layout)tr.GetObject(LayoutManager.Current.GetLayoutId(LayoutManager.Current.CurrentLayout), OpenMode.ForRead);
            return lo.BlockTableRecordId;
        }

        /// <summary>도면의 배치 이름들 (탭 순서)</summary>
        public static List<(string name, ObjectId layoutId, ObjectId btr)> Layouts(Transaction tr, Database db)
        {
            var list = new List<(string, ObjectId, ObjectId, int)>();
            var dict = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
            foreach (DBDictionaryEntry de in dict)
            {
                var lo = (Layout)tr.GetObject(de.Value, OpenMode.ForRead);
                if (!lo.ModelType) list.Add((lo.LayoutName, de.Value, lo.BlockTableRecordId, lo.TabOrder));
            }
            return list.OrderBy(l => l.Item4).Select(l => (l.Item1, l.Item2, l.Item3)).ToList();
        }

        /// <summary>
        /// 배치를 만들고(이미 있으면 그대로) 현재 배치로 한다. 새 배치에 기본 뷰포트가 생기지 않게 LAYOUTCREATEVIEWPORT를 잠시 끈다.
        /// </summary>
        public static void ActivateLayout(string name, bool create)
        {
            var lm = LayoutManager.Current;
            object old = null;
            try
            {
                old = AcApp.GetSystemVariable("LAYOUTCREATEVIEWPORT");
                AcApp.SetSystemVariable("LAYOUTCREATEVIEWPORT", 0);
            }
            catch (System.Exception) { }
            try
            {
                if (create && lm.GetLayoutId(name).IsNull) lm.CreateLayout(name);
                lm.CurrentLayout = name;
            }
            finally
            {
                if (old != null) try { AcApp.SetSystemVariable("LAYOUTCREATEVIEWPORT", old); } catch (System.Exception) { }
            }
        }

        /// <summary>
        /// 종이 공간에 뷰포트를 만든다. boundary(종이 좌표 닫힌 곡선)가 사각형이 아니면 자르기 객체로 쓴다(공간에 추가됨).
        /// 돌려준 뷰포트는 뷰를 아직 정하지 않은 상태.
        /// </summary>
        public static AcViewport AddViewport(Transaction tr, BlockTableRecord space, Curve boundary, bool rectangular)
        {
            var ext = boundary.GeometricExtents;
            var vp = new AcViewport
            {
                CenterPoint = new Point3d((ext.MinPoint.X + ext.MaxPoint.X) / 2, (ext.MinPoint.Y + ext.MaxPoint.Y) / 2, 0),
                Width = ext.MaxPoint.X - ext.MinPoint.X,
                Height = ext.MaxPoint.Y - ext.MinPoint.Y,
            };
            space.AppendEntity(vp);
            global::DaonCad.Core.AnnotationFont.Register(tr, vp, true);
            if (!rectangular)
            {
                if (boundary.ObjectId.IsNull)
                {
                    space.AppendEntity(boundary);
                    global::DaonCad.Core.AnnotationFont.Register(tr, boundary, true);
                }
                vp.NonRectClipEntityId = boundary.ObjectId;
                vp.NonRectClipOn = true;
            }
            try { vp.On = true; } catch (Autodesk.AutoCAD.Runtime.Exception) { }
            return vp;
        }

        /// <summary>네 꼭짓점이 축과 나란한 사각형인지</summary>
        public static bool IsAxisRect(Curve c)
        {
            if (!(c is Polyline pl) || pl.NumberOfVertices != 4 && !(pl.NumberOfVertices == 5 && pl.GetPoint2dAt(0).GetDistanceTo(pl.GetPoint2dAt(4)) < 1e-9)) return false;
            for (int i = 0; i < pl.NumberOfVertices; i++) if (Math.Abs(pl.GetBulgeAt(i)) > 1e-12) return false;
            var e = pl.GeometricExtents;
            double tol = Math.Max(e.MaxPoint.X - e.MinPoint.X, e.MaxPoint.Y - e.MinPoint.Y) * 1e-9;
            for (int i = 0; i < 4; i++)
            {
                var p = pl.GetPoint2dAt(i);
                bool onX = Math.Abs(p.X - e.MinPoint.X) < tol || Math.Abs(p.X - e.MaxPoint.X) < tol;
                bool onY = Math.Abs(p.Y - e.MinPoint.Y) < tol || Math.Abs(p.Y - e.MaxPoint.Y) < tol;
                if (!onX || !onY) return false;
            }
            return true;
        }

        /// <summary>닫힌 경계 객체 → 닫힌 곡선 복사본 (폴리선은 닫음, 2D 폴리선은 폴리선으로)</summary>
        public static Curve BoundaryCopy(Entity e)
        {
            switch (e)
            {
                case Polyline pl:
                    var c = (Polyline)pl.Clone();
                    c.Closed = true;
                    c.Elevation = 0;
                    return c;
                default:
                    return (Curve)e.Clone();
            }
        }

        /// <summary>객체 범위가 겹치는지 (2D)</summary>
        public static bool Overlaps(Extents3d a, Extents3d b) =>
            a.MinPoint.X <= b.MaxPoint.X && b.MinPoint.X <= a.MaxPoint.X && a.MinPoint.Y <= b.MaxPoint.Y && b.MinPoint.Y <= a.MaxPoint.Y;

        public static Extents3d? Extents(Entity e)
        {
            try { return e.GeometricExtents; }
            catch (Autodesk.AutoCAD.Runtime.Exception) { return null; }
        }

        public static Extents3d ExtentsOf(IEnumerable<Point3d> pts)
        {
            var e = new Extents3d();
            foreach (var p in pts) e.AddPoint(p);
            return e;
        }
    }
}

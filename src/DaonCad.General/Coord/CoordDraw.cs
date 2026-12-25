using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Core;

namespace DaonCad.General.Co
{
    /// <summary>좌표 명령 공용 그리기: 문자, 순번 도형, 선</summary>
    internal sealed class CoordDraw
    {
        private readonly Transaction _tr;
        private readonly BlockTableRecord _space;
        private readonly Database _db;
        public readonly List<ObjectId> Made = new List<ObjectId>();

        public CoordDraw(Transaction tr)
        {
            _tr = tr;
            _db = Acad.Db;
            _space = (BlockTableRecord)tr.GetObject(_db.CurrentSpaceId, OpenMode.ForWrite);
        }

        public ObjectId Add(Entity e, string layer)
        {
            e.SetDatabaseDefaults(_db);
            if (!string.IsNullOrWhiteSpace(layer))
            {
                Layer.LayerDb.Ensure(_tr, _db, layer.Trim(), 7);
                e.Layer = layer.Trim();
            }
            var id = _space.AppendEntity(e);
            global::DaonCad.Core.AnnotationFont.Register(_tr, e, true);
            Made.Add(id);
            return id;
        }

        public ObjectId Style(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return _db.Textstyle;
            var st = (TextStyleTable)_tr.GetObject(_db.TextStyleTableId, OpenMode.ForRead);
            return st.Has(name.Trim()) ? st[name.Trim()] : _db.Textstyle;
        }

        public DBText Text(string s, Point3d at, double h, double width, string style, string layer,
            TextHorizontalMode hm = TextHorizontalMode.TextCenter, TextVerticalMode vm = TextVerticalMode.TextVerticalMid, double rotation = 0)
        {
            var t = new DBText { TextString = s, Height = h, WidthFactor = width > 0 ? width : 1, Rotation = rotation, HorizontalMode = hm, VerticalMode = vm };
            t.TextStyleId = Style(style);
            if (hm == TextHorizontalMode.TextLeft && vm == TextVerticalMode.TextBase) t.Position = at;
            else { t.AlignmentPoint = at; t.Position = at; }
            Add(t, layer);
            t.TextStyleId = Style(style);
            t.AdjustAlignment(_db);
            return t;
        }

        public Line Line(Point3d a, Point3d b, string layer)
        {
            var l = new Line(a, b);
            Add(l, layer);
            return l;
        }

        /// <summary>순번 문자 + 도형 (원·삼각형·사각형). size = 지름 또는 한 변.</summary>
        public void Label(string s, Point3d c, LabelShape shape, double size, double h, double width, string style, string layer)
        {
            if (shape == LabelShape.Circle) Add(new Circle(c, Vector3d.ZAxis, size / 2), layer);
            else
            {
                var pts = CoordMath.Shape(shape, c.X, c.Y, size);
                if (pts != null)
                {
                    var pl = new Polyline();
                    for (int i = 0; i < pts.Count; i++) pl.AddVertexAt(i, new Point2d(pts[i].x, pts[i].y), 0, 0, 0);
                    pl.Closed = true;
                    pl.Elevation = c.Z;
                    Add(pl, layer);
                }
            }
            // 삼각형은 무게중심이 아래쪽이라 글자를 조금 내린다
            var at = shape == LabelShape.Triangle ? c + new Vector3d(0, -size * 0.08, 0) : c;
            Text(s, at, h, width, style, layer);
        }

        /// <summary>화살표 (끝이 tip, 길이 len, 방향 = tip에서 멀어지는 쪽 dir)</summary>
        public void Arrow(Point3d tip, Vector3d dir, double len, string layer)
        {
            if (dir.Length < 1e-12 || len <= 0) return;
            var u = dir.GetNormal();
            var pl = new Polyline();
            pl.AddVertexAt(0, new Point2d(tip.X, tip.Y), 0, 0, len / 3);
            pl.AddVertexAt(1, new Point2d(tip.X + u.X * len, tip.Y + u.Y * len), 0, 0, 0);
            pl.Elevation = tip.Z;
            Add(pl, layer);
        }

        /// <summary>만든 객체들을 이름 없는 그룹으로</summary>
        public void Group()
        {
            if (Made.Count < 2) return;
            var gd = (DBDictionary)_tr.GetObject(_db.GroupDictionaryId, OpenMode.ForWrite);
            var g = new Group("다온CAD 좌표", true);
            gd.SetAt("*", g);
            global::DaonCad.Core.AnnotationFont.Register(_tr, g, true);
            g.Append(new ObjectIdCollection(Made.ToArray()));
        }
    }
}

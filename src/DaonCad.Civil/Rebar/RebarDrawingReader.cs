using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Core;

namespace DaonCad.Civil.Rebar
{
    /// <summary>
    /// 도면의 철근 상세/마킹 인식기.
    /// 원(또는 블록 안 원) 안의 문자 = 철근 번호, 원 끝 ~ 원에 붙은 가로선 끝 범위(높이 = 원 지름 × 배수)의 문자 = 제원.
    /// 블록은 분해해서 원·선·문자를 읽고, 속성 문자는 ObjectId 를 유지한다(수정 가능).
    /// </summary>
    internal static class RebarDrawingReader
    {
        internal sealed class TextItem
        {
            public ObjectId Id;            // 실제 DBText/MText/AttributeReference (분해 문자는 Null)
            public string Text;
            public Point3d Pos;            // 문자 중심 근사
            public double Height;
        }

        internal sealed class RebarItem
        {
            public string Mark;
            public Point3d Center;
            public double Radius;
            public ObjectId MarkTextId;
            public RebarMath.DetailTextInfo Info;
            public List<TextItem> SpecTexts = new List<TextItem>();
            public Extents2d Region;
        }

        internal sealed class ReadOptions
        {
            public double MinDia;            // 원 지름 하한 (0 = 제한 없음)
            public double MaxDia;            // 원 지름 상한 (0 = 제한 없음)
            public double SearchHeight = 1.5; // 검색 범위 높이 (원 지름 배수, 위·아래 각각 절반)
            public double SearchWidth = 12;   // 가로선이 없을 때 검색 폭 (원 지름 배수)
            public bool BothSides;            // 가로선 없을 때 원 양쪽 검색 (구조도 마킹)
            public string[] Symbols = { "D", "H", "S", "U" };
        }

        private sealed class Raw
        {
            public readonly List<(Point3d c, double r)> Circles = new List<(Point3d, double)>();
            public readonly List<(Point3d a, Point3d b)> Lines = new List<(Point3d, Point3d)>();
            public readonly List<TextItem> Texts = new List<TextItem>();
        }

        public static List<RebarItem> Read(Transaction tr, IEnumerable<ObjectId> ids, ReadOptions o, out List<Point3d> unrecognized)
        {
            var raw = new Raw();
            foreach (var id in ids)
            {
                if (id.IsNull || id.IsErased) continue;
                if (tr.GetObject(id, OpenMode.ForRead) is Entity e) Collect(tr, e, raw, 0, true);
            }
            return Build(raw, o, out unrecognized);
        }

        private static void Collect(Transaction tr, Entity e, Raw raw, int depth, bool hasId)
        {
            switch (e)
            {
                case Circle c:
                    raw.Circles.Add((c.Center, c.Radius));
                    break;
                case Line ln:
                    raw.Lines.Add((ln.StartPoint, ln.EndPoint));
                    break;
                case Polyline pl:
                    for (int i = 0; i + 1 < pl.NumberOfVertices; i++)
                        if (pl.GetSegmentType(i) == SegmentType.Line) raw.Lines.Add((pl.GetPoint3dAt(i), pl.GetPoint3dAt(i + 1)));
                    break;
                case AttributeDefinition _:
                    break; // 분해된 블록의 속성 정의는 무시 (속성 참조로 따로 읽음)
                case DBText t:
                    if (!string.IsNullOrWhiteSpace(t.TextString))
                        raw.Texts.Add(new TextItem { Id = hasId ? t.ObjectId : ObjectId.Null, Text = t.TextString, Pos = TextCenter(t), Height = t.Height });
                    break;
                case MText m:
                    if (!string.IsNullOrWhiteSpace(m.Text))
                        raw.Texts.Add(new TextItem { Id = hasId ? m.ObjectId : ObjectId.Null, Text = m.Text, Pos = MTextCenter(m), Height = m.TextHeight });
                    break;
                case BlockReference br when depth < 4:
                    foreach (ObjectId aid in br.AttributeCollection)
                    {
                        if (!(tr.GetObject(aid, OpenMode.ForRead) is AttributeReference ar) || ar.Invisible) continue;
                        if (string.IsNullOrWhiteSpace(ar.TextString)) continue;
                        raw.Texts.Add(new TextItem { Id = hasId ? aid : ObjectId.Null, Text = ar.TextString, Pos = TextCenter(ar), Height = ar.Height });
                    }
                    var parts = new DBObjectCollection();
                    try { br.Explode(parts); } catch { break; }
                    foreach (DBObject o in parts)
                    {
                        if (o is Entity pe) Collect(tr, pe, raw, depth + 1, false);
                        o.Dispose();
                    }
                    break;
            }
        }

        private static Point3d TextCenter(DBText t)
        {
            try
            {
                var ex = t.GeometricExtents;
                return new Point3d((ex.MinPoint.X + ex.MaxPoint.X) * 0.5, (ex.MinPoint.Y + ex.MaxPoint.Y) * 0.5, 0);
            }
            catch
            {
                bool basePos = t.HorizontalMode == TextHorizontalMode.TextLeft && t.VerticalMode == TextVerticalMode.TextBase;
                var p = basePos ? t.Position : t.AlignmentPoint;
                return basePos ? new Point3d(p.X + t.Height * 0.5, p.Y + t.Height * 0.5, 0) : p;
            }
        }

        private static Point3d MTextCenter(MText m)
        {
            try
            {
                var ex = m.GeometricExtents;
                return new Point3d((ex.MinPoint.X + ex.MaxPoint.X) * 0.5, (ex.MinPoint.Y + ex.MaxPoint.Y) * 0.5, 0);
            }
            catch { return m.Location; }
        }

        private static List<RebarItem> Build(Raw raw, ReadOptions o, out List<Point3d> unrecognized)
        {
            unrecognized = new List<Point3d>();
            var items = new List<RebarItem>();
            // 같은 원이 블록·분해로 겹쳐 들어온 경우 하나로
            var circles = new List<(Point3d c, double r)>();
            foreach (var c in raw.Circles)
                if (!circles.Any(x => x.c.DistanceTo(c.c) < c.r * 0.05 && Math.Abs(x.r - c.r) < c.r * 0.05)) circles.Add(c);

            var markTexts = new HashSet<TextItem>();
            foreach (var (c, r) in circles)
            {
                double dia = 2 * r;
                if (o.MinDia > 0 && dia < o.MinDia) continue;
                if (o.MaxDia > 0 && dia > o.MaxDia) continue;
                var inside = raw.Texts.Where(t => t.Pos.DistanceTo(c) <= r * 1.05).OrderBy(t => t.Pos.DistanceTo(c)).FirstOrDefault();
                if (inside == null) continue;
                markTexts.Add(inside);

                // 원에 붙은 가로선 → 검색 끝
                double x0 = c.X - r, x1 = c.X + r;
                bool found = false;
                foreach (var (a, b) in raw.Lines)
                {
                    if (Math.Abs(a.Y - b.Y) > r * 0.15) continue;
                    double ly = (a.Y + b.Y) * 0.5;
                    if (Math.Abs(ly - c.Y) > r * 1.2) continue;
                    double lx0 = Math.Min(a.X, b.X), lx1 = Math.Max(a.X, b.X);
                    bool touchR = Math.Abs(lx0 - (c.X + r)) < r * 0.6 || (lx0 <= c.X + r && lx1 > c.X + r && lx0 >= c.X - r);
                    bool touchL = Math.Abs(lx1 - (c.X - r)) < r * 0.6 || (lx1 >= c.X - r && lx0 < c.X - r && lx1 <= c.X + r);
                    if (touchR) { x1 = Math.Max(x1, lx1); found = true; }
                    if (touchL) { x0 = Math.Min(x0, lx0); found = true; }
                }
                if (!found)
                {
                    x1 = c.X + r + dia * o.SearchWidth;
                    if (o.BothSides) x0 = c.X - r - dia * o.SearchWidth;
                }
                double hh = dia * Math.Max(0.5, o.SearchHeight) * 0.5;
                items.Add(new RebarItem
                {
                    Mark = Clean(inside.Text),
                    Center = c,
                    Radius = r,
                    MarkTextId = inside.Id,
                    Region = new Extents2d(x0, c.Y - hh, x1, c.Y + hh),
                });
            }

            foreach (var it in items)
            {
                var near = raw.Texts.Where(t => !markTexts.Contains(t)
                        && t.Pos.X >= it.Region.MinPoint.X && t.Pos.X <= it.Region.MaxPoint.X
                        && t.Pos.Y >= it.Region.MinPoint.Y && t.Pos.Y <= it.Region.MaxPoint.Y)
                    .OrderBy(t => Math.Abs(t.Pos.X - it.Center.X)).ToList();
                it.SpecTexts = near;
                it.Info = RebarMath.ParseDetailTexts(near.Select(t => t.Text), o.Symbols);
                if (!it.Info.HasSpec) unrecognized.Add(it.Center);
            }
            return items;
        }

        internal static string Clean(string s) => (s ?? "").Replace("\\P", " ").Trim().ToUpperInvariant();

        /// <summary>인식 안 된 철근 위치에 '철근-인식안됨' 레이어 광선(RAY)을 작도</summary>
        public static void MarkUnrecognized(Transaction tr, IEnumerable<Point3d> pts)
        {
            var list = pts.ToList();
            if (list.Count == 0) return;
            const string layer = "철근-인식안됨";
            Acad.EnsureLayer(tr, layer, 1);
            foreach (var p in list)
                Acad.Add(tr, new Ray { BasePoint = p, SecondPoint = p + new Vector3d(1, 1, 0) }, layer);
        }

        public static string[] SymbolsOf(string symbolText) =>
            (symbolText ?? "D,H,S,U").Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).ToArray();
    }
}

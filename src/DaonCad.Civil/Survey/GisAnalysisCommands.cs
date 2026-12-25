using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.Civil.Terrain;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.GisAnalysisCommands))]

namespace DaonCad.Civil.Survey
{
    // ── 설정 ─────────────────────────────────────────────────────

    public sealed class ConvexSettings
    {
        [Setting("바깥 여유 거리 (0 = 점에 딱 맞게)", "설정", Tip = "볼록 껍질을 바깥쪽으로 이만큼 띄워 그린다")]
        public double Offset { get; set; } = 0;

        [Setting("면적·둘레 문자 표기", "설정")]
        public bool Label { get; set; } = false;

        [Setting("문자 높이", "설정", EnableIf = "Label", Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2.5;

        [Setting("레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-GIS-볼록껍질";

        [Setting("색상 (ACI, 256=ByLayer)", "레이어 및 색상")]
        public int Color { get; set; } = 1;
    }

    public enum PtsOrder
    {
        [Label("선택 순서")] Selection,
        [Label("가까운 점 차례로 (첫 점부터)")] Nearest,
        [Label("X 좌표 순")] ByX,
        [Label("Y 좌표 순")] ByY,
    }

    public sealed class PtsLineSettings
    {
        [Setting("연결 순서", "연결", Radio = true)]
        public PtsOrder Order { get; set; } = PtsOrder.Selection;

        [Setting("닫힌 폴리선", "연결")]
        public bool Closed { get; set; } = false;

        [Setting("Z 값 유지 (3D 폴리선)", "연결", Tip = "해제하면 2D 폴리선")]
        public bool Keep3d { get; set; } = false;

        [Setting("레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-GIS-점연결";

        [Setting("색상 (ACI, 256=ByLayer)", "레이어 및 색상")]
        public int Color { get; set; } = 3;
    }

    public sealed class BufferSettings
    {
        [Setting("버퍼 거리 (반지름)", "설정")]
        public double Distance { get; set; } = 10;

        [Setting("원 근사 분할 수", "설정", Options = "16,24,36,48,72,96", Tip = "클수록 원에 가깝다")]
        public int Segments { get; set; } = 48;

        [Setting("원(CIRCLE)으로 그리기", "설정", Tip = "해제하면 폴리선(다각형) — GIS 내보내기·면적 계산용")]
        public bool AsCircle { get; set; } = false;

        [Setting("레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-GIS-버퍼";

        [Setting("색상 (ACI, 256=ByLayer)", "레이어 및 색상")]
        public int Color { get; set; } = 4;
    }

    public enum ThemeAttr
    {
        [Label("길이")] Length,
        [Label("면적")] Area,
        [Label("고도(Z)")] Elevation,
    }

    public enum ThemeMethod
    {
        [Label("같은 간격 (최소~최대 등분)")] Equal,
        [Label("같은 개수 (분위수)")] Quantile,
    }

    public sealed class ThemeSettings
    {
        [Setting("분류 속성", "분류", Radio = true)]
        public ThemeAttr Attr { get; set; } = ThemeAttr.Length;

        [Setting("등급 나누기", "분류", Radio = true, Tip = "값이 한쪽에 몰려 있으면 같은 개수가 보기 좋다")]
        public ThemeMethod Method { get; set; } = ThemeMethod.Equal;

        [Setting("등급 수", "분류", Options = "2,3,4,5,6,7,8,9")]
        public int Classes { get; set; } = 5;

        [Setting("객체 색상 바꾸기", "분류", Tip = "해제하면 범례만 작성")]
        public bool Recolor { get; set; } = true;

        [Setting("범례 문자 높이", "범례", Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2.5;

        [Setting("소수 자리", "범례")]
        public int Decimals { get; set; } = 2;

        [Setting("레이어", "범례", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-GIS-주제도";
    }

    public enum BookShape
    {
        [Label("객체 크기에 맞춤")] Fit,
        [Label("용지 비율 (가로:세로 = 1.414:1)")] Paper,
    }

    public sealed class BookSettings
    {
        [Setting("도곽 여백", "도곽")]
        public double Margin { get; set; } = 5;

        [Setting("도곽 모양", "도곽", Radio = true)]
        public BookShape Shape { get; set; } = BookShape.Fit;

        [Setting("선택 전체를 도곽 하나로", "도곽", Tip = "해제하면 객체마다 도곽")]
        public bool Single { get; set; } = false;

        [Setting("도곽 번호 쓰기", "번호")]
        public bool Number { get; set; } = true;

        [Setting("번호 머리말", "번호", EnableIf = "Number")]
        public string Prefix { get; set; } = "도엽-";

        [Setting("문자 높이", "번호", EnableIf = "Number", Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2.5;

        [Setting("레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-GIS-맵북";

        [Setting("색상 (ACI, 256=ByLayer)", "레이어 및 색상")]
        public int Color { get; set; } = 1;
    }

    /// <summary>GIS 지오메트리·주제도 분석 명령 모음 (볼록껍질, 점→폴리라인, 버퍼, 주제도, 맵북).</summary>
    public sealed class GisAnalysisCommands
    {
        private static string F(double v, int d) => v.ToString("F" + Math.Max(0, Math.Min(6, d)), CultureInfo.InvariantCulture);

        // ── CONVEX: 볼록 껍질 ────────────────────────────────────
        [CommandMethod("DAONCAD", "CONVEX", CommandFlags.Modal)]
        public void ConvexHull()
        {
            const string code = "CONVEX";
            var s = SettingsStore.Load<ConvexSettings>(code);
            if (SettingsDialog.Show(code, "볼록 껍질 생성", "선택한 점·블록·선의 꼭짓점을 모두 감싸는 가장 작은 볼록 다각형을 그립니다.", s,
                    new[] { new DialogAction("go", "객체 선택") }) == null) return;
            var ids = Pick("볼록 껍질을 만들 점·블록·원·선·폴리선 선택: ");
            if (ids == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var pts = Collect(tr, ids).Select(p => new Point2d(p.X, p.Y)).Distinct().ToList();
                if (pts.Count < 3) { Acad.Write("\n볼록 껍질에 필요한 점이 3개 미만입니다."); return; }
                var hull = Monotone(pts);
                if (hull.Count < 3) { Acad.Write("\n점이 한 직선 위에 있어 볼록 껍질을 만들 수 없습니다."); return; }
                Polyline pl = MakePoly(hull, true);
                if (s.Offset > 1e-9)
                {
                    var off = Outward(pl, s.Offset);
                    if (off != null) { pl.Dispose(); pl = off; }
                    else Acad.Write("\n바깥 여유 거리 적용에 실패해 점에 맞춘 껍질을 그립니다.");
                }
                Acad.EnsureLayer(tr, s.Layer, 1);
                pl.Layer = s.Layer;
                TinCommands.Colorize(pl, s.Color);
                Acad.Add(tr, pl);
                double area = Math.Abs(pl.Area), len = pl.Length;
                if (s.Label)
                {
                    var c = Centroid(hull);
                    Acad.AddText(tr, new Point3d(c.X, c.Y, 0), s.TextHeight, $"A={area:N2}㎡  L={len:N2}m", s.Layer, 0,
                        TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n볼록 껍질 생성: 점 {pts.Count}개 → 꼭짓점 {hull.Count}개, 면적 {area:N2}㎡, 둘레 {len:N2}m.");
            }
        }

        // ── PTSLINE: 점 → 폴리라인 ───────────────────────────────
        [CommandMethod("DAONCAD", "PTSLINE", CommandFlags.Modal)]
        public void PointsToPolyline()
        {
            const string code = "PTSLINE";
            var s = SettingsStore.Load<PtsLineSettings>(code);
            if (SettingsDialog.Show(code, "점을 폴리라인으로 연결", "점·블록 위치를 정한 순서대로 이어 폴리선을 그립니다.\n선택 순서는 하나씩 클릭해 고를 때만 지켜집니다(윈도 선택은 순서가 섞임).", s,
                    new[] { new DialogAction("go", "객체 선택") }) == null) return;
            var ids = Pick("폴리라인으로 연결할 점·블록·원 선택: ");
            if (ids == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var pts = DistinctXY(Collect(tr, ids, pointsOnly: true));
                if (pts.Count < 2) { Acad.Write("\n연결할 점이 2개 미만입니다."); return; }
                switch (s.Order)
                {
                    case PtsOrder.Nearest: pts = NearestOrder(pts); break;
                    case PtsOrder.ByX: pts = pts.OrderBy(p => p.X).ThenBy(p => p.Y).ToList(); break;
                    case PtsOrder.ByY: pts = pts.OrderBy(p => p.Y).ThenBy(p => p.X).ToList(); break;
                }
                Acad.EnsureLayer(tr, s.Layer, 3);
                Curve ent;
                if (s.Keep3d)
                    ent = new Polyline3d(Poly3dType.SimplePoly, new Point3dCollection(pts.ToArray()), s.Closed && pts.Count > 2);
                else
                    ent = MakePoly(pts.Select(p => new Point2d(p.X, p.Y)).ToList(), s.Closed && pts.Count > 2);
                ent.Layer = s.Layer;
                TinCommands.Colorize(ent, s.Color);
                Acad.Add(tr, ent);
                double len = ent.GetDistanceAtParameter(ent.EndParam);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n점 {pts.Count}개를 {(s.Keep3d ? "3D " : "")}폴리선으로 연결했습니다 (길이 {len:N2}m).");
            }
        }

        // ── BUFFER: 점 버퍼 폴리곤 ───────────────────────────────
        [CommandMethod("DAONCAD", "BUFFER", CommandFlags.Modal)]
        public void Buffer()
        {
            const string code = "BUFFER";
            var s = SettingsStore.Load<BufferSettings>(code);
            if (SettingsDialog.Show(code, "점 버퍼 폴리곤 생성", "점·블록·원 중심마다 지정 거리의 버퍼(원형 영역)를 그립니다.", s,
                    new[] { new DialogAction("go", "객체 선택") }) == null) return;
            if (s.Distance <= 0) { Acad.Write("\n버퍼 거리는 0보다 커야 합니다."); return; }
            var ids = Pick("버퍼를 만들 점·블록·원 선택: ");
            if (ids == null) return;
            int seg = Math.Max(8, Math.Min(360, s.Segments));
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var pts = DistinctXY(Collect(tr, ids, pointsOnly: true));
                if (pts.Count == 0) { Acad.Write("\n점·블록·원이 선택되지 않았습니다."); return; }
                Acad.EnsureLayer(tr, s.Layer, 4);
                foreach (var c in pts)
                {
                    Entity e;
                    if (s.AsCircle) e = new Circle(new Point3d(c.X, c.Y, 0), Vector3d.ZAxis, s.Distance);
                    else
                    {
                        var pl = new Polyline();
                        for (int i = 0; i < seg; i++)
                        {
                            double a = Math.PI * 2 * i / seg;
                            pl.AddVertexAt(i, new Point2d(c.X + s.Distance * Math.Cos(a), c.Y + s.Distance * Math.Sin(a)), 0, 0, 0);
                        }
                        pl.Closed = true;
                        e = pl;
                    }
                    e.Layer = s.Layer;
                    TinCommands.Colorize(e, s.Color);
                    Acad.Add(tr, e);
                }
                // 버퍼끼리 겹치는 쌍 수 (중심 거리 < 2r)
                int overlap = 0;
                if (pts.Count <= 5000)
                    for (int i = 0; i < pts.Count; i++)
                        for (int j = i + 1; j < pts.Count; j++)
                        {
                            double dx = pts[i].X - pts[j].X, dy = pts[i].Y - pts[j].Y;
                            if (dx * dx + dy * dy < 4 * s.Distance * s.Distance) overlap++;
                        }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n버퍼 {pts.Count}개 (반경 {s.Distance:0.###}) 생성." + (overlap > 0 ? $" 서로 겹치는 쌍 {overlap}개." : ""));
            }
        }

        // ── DS003: 주제도 + 범례 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DS003", CommandFlags.Modal)]
        public void Thematic()
        {
            const string code = "DS003";
            var s = SettingsStore.Load<ThemeSettings>(code);
            if (SettingsDialog.Show(code, "주제도 + 범례 작성", "선택한 객체를 길이·면적·고도로 등급을 나눠 색을 입히고 범례를 그립니다.", s,
                    new[] { new DialogAction("go", "객체 선택") }) == null) return;
            var ids = Pick("주제도로 분류할 객체(선·폴리선·원·해치·영역) 선택: ");
            if (ids == null) return;
            int cls = Math.Max(2, Math.Min(9, s.Classes));
            var ins = Acad.GetPoint("범례 시작점(왼쪽 위) 지정: ");
            if (ins == null) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var items = new List<(ObjectId id, double v)>();
                int skipped = 0;
                foreach (var id in ids)
                {
                    var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (e == null) continue;
                    double v = s.Attr == ThemeAttr.Length ? CurveLength(e) : s.Attr == ThemeAttr.Area ? CurvedArea(e) : EntityZ(e);
                    if (double.IsNaN(v)) { skipped++; continue; }
                    items.Add((id, v));
                }
                if (items.Count == 0) { Acad.Write("\n분류할 수 있는 객체가 없습니다 (길이는 선, 면적은 닫힌 선·원·해치·영역)."); return; }

                var values = items.Select(x => x.v).ToArray();
                double mn = values.Min(), mx = values.Max();
                var classes = s.Method == ThemeMethod.Quantile ? QuantileClassify(cls, values) : ThemeClassify(mn, mx, cls, values);
                int[] colors = { 1, 30, 2, 3, 4, 5, 6, 7, 8 };
                string[] cname = { "빨강", "주황", "노랑", "초록", "청록", "파랑", "보라", "흰색", "회색" };
                string unit = s.Attr == ThemeAttr.Length ? "길이 m" : s.Attr == ThemeAttr.Area ? "면적 ㎡" : "고도 EL";
                Acad.EnsureLayer(tr, s.Layer, 7);
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);

                if (s.Recolor)
                    foreach (var it in items)
                        if (tr.GetObject(it.id, OpenMode.ForWrite) is Entity ent)
                            ent.ColorIndex = colors[ClassOf(classes, it.v) % colors.Length];

                // 그래픽 범례: 제목 + 색상 스와치 + 구간·객체 수·비율 (크기는 문자 높이 기준)
                double h = s.TextHeight > 0 ? s.TextHeight : 2.5;
                double x0 = ins.Value.X, y = ins.Value.Y;
                Acad.AddText(tr, new Point3d(x0, y, 0), h * 1.3,
                    $"주제도 범례  ({unit} · {(s.Method == ThemeMethod.Quantile ? "같은 개수" : "같은 간격")} {classes.Count}등급 · 객체 {items.Count}개)",
                    s.Layer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextTop);
                y -= h * 2.2;
                double sw = h * 1.6, sh = h * 1.0;
                for (int i = 0; i < classes.Count; i++)
                {
                    var c = classes[i];
                    int col = colors[i % colors.Length];
                    // SOLID 꼭짓점 순서: 좌하·우하·좌상·우상 (1-2-4-3 순으로 채워짐)
                    var solid = new Solid(new Point3d(x0, y - sh, 0), new Point3d(x0 + sw, y - sh, 0), new Point3d(x0, y, 0), new Point3d(x0 + sw, y, 0))
                    { Layer = s.Layer, ColorIndex = col };
                    space.AppendEntity(solid); global::DaonCad.Core.AnnotationFont.Register(tr, solid, true);
                    Acad.AddText(tr, new Point3d(x0 + sw + h * 0.6, y - sh / 2, 0), h,
                        $"[{cname[i % cname.Length]}] {F(c.lo, s.Decimals)} ~ {F(c.hi, s.Decimals)}   ({c.count}개, {c.pct.ToString("0.#", CultureInfo.InvariantCulture)}%)",
                        s.Layer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                    y -= sh + h * 0.6;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n주제도: 객체 {items.Count}개를 {classes.Count}등급으로 분류" + (s.Recolor ? "·색상 표시" : "") + ", 범례 작성." +
                           (skipped > 0 ? $" 속성을 구할 수 없어 제외한 객체 {skipped}개." : ""));
            }
        }

        /// <summary>주제도 등급 구간·객체 수·비율. min~max를 cls등분. 마지막 값(mx)을 포함하도록 마지막 구간은 닫혀 있다.</summary>
        public static IReadOnlyList<(double lo, double hi, int count, double pct)> ThemeClassify(double mn, double mx, int cls, IReadOnlyList<double> values)
        {
            var res = new List<(double, double, int, double)>();
            if (cls <= 0) return res;
            double span = Math.Max(1e-9, mx - mn);
            for (int i = 0; i < cls; i++)
            {
                double lo = mn + span * i / cls, hi = mn + span * (i + 1) / cls;
                bool last = i == cls - 1;
                int cnt = last
                    ? values.Count(v => v >= lo - 1e-9 && v <= mx + 1e-9)
                    : values.Count(v => v >= lo - 1e-9 && v < hi);
                double pct = values.Count == 0 ? 0 : 100.0 * cnt / values.Count;
                res.Add((lo, hi, cnt, pct));
            }
            return res;
        }

        /// <summary>분위수(같은 개수) 등급. 같은 값이 많아 경계가 겹치면 등급 수가 줄어든다.</summary>
        public static IReadOnlyList<(double lo, double hi, int count, double pct)> QuantileClassify(int cls, IReadOnlyList<double> values)
        {
            var res = new List<(double, double, int, double)>();
            if (cls <= 0 || values.Count == 0) return res;
            var sorted = values.OrderBy(v => v).ToArray();
            var bounds = new List<double> { sorted[0] };
            for (int i = 1; i < cls; i++)
            {
                double b = sorted[Math.Min(sorted.Length - 1, (int)Math.Round((double)sorted.Length * i / cls))];
                if (b > bounds[bounds.Count - 1] + 1e-12) bounds.Add(b);
            }
            if (sorted[sorted.Length - 1] > bounds[bounds.Count - 1] + 1e-12 || bounds.Count == 1) bounds.Add(sorted[sorted.Length - 1]);
            for (int i = 0; i < bounds.Count - 1; i++)
            {
                double lo = bounds[i], hi = bounds[i + 1];
                bool last = i == bounds.Count - 2;
                int cnt = last ? sorted.Count(v => v >= lo - 1e-9) : sorted.Count(v => v >= lo - 1e-9 && v < hi);
                res.Add((lo, hi, cnt, 100.0 * cnt / sorted.Length));
            }
            return res;
        }

        private static int ClassOf(IReadOnlyList<(double lo, double hi, int count, double pct)> classes, double v)
        {
            for (int i = 0; i < classes.Count - 1; i++)
                if (v < classes[i].hi) return i;
            return Math.Max(0, classes.Count - 1);
        }

        // ── DS004: 객체 중심 맵북 도곽 ─────────────────────────────
        [CommandMethod("DAONCAD", "DS004", CommandFlags.Modal)]
        public void MapBook()
        {
            const string code = "DS004";
            var s = SettingsStore.Load<BookSettings>(code);
            if (SettingsDialog.Show(code, "객체 기준 맵북 도곽", "선택한 객체를 감싸는 도곽(사각형)을 여백을 두고 그립니다.", s,
                    new[] { new DialogAction("go", "객체 선택") }) == null) return;
            var ids = Pick("맵북 도곽을 만들 객체 선택: ");
            if (ids == null) return;
            double margin = Math.Max(0, s.Margin);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var boxes = new List<Extents3d>();
                int failed = 0;
                foreach (var id in ids)
                {
                    var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (e == null) continue;
                    try { boxes.Add(e.GeometricExtents); } catch { failed++; }
                }
                if (boxes.Count == 0) { Acad.Write("\n범위를 구할 수 있는 객체가 없습니다."); return; }
                if (s.Single)
                {
                    var all = boxes[0];
                    foreach (var b in boxes.Skip(1)) all.AddExtents(b);
                    boxes = new List<Extents3d> { all };
                }
                // 위→아래, 왼→오른쪽 순서로 번호
                boxes = boxes.OrderByDescending(b => Math.Round(b.MaxPoint.Y, 3)).ThenBy(b => b.MinPoint.X).ToList();

                Acad.EnsureLayer(tr, s.Layer, 1);
                int n = 0;
                foreach (var ex in boxes)
                {
                    double x0 = ex.MinPoint.X - margin, y0 = ex.MinPoint.Y - margin;
                    double w = ex.MaxPoint.X - ex.MinPoint.X + 2 * margin, h = ex.MaxPoint.Y - ex.MinPoint.Y + 2 * margin;
                    if (s.Shape == BookShape.Paper)
                    {
                        const double ratio = 1.41421356;
                        if (w / Math.Max(h, 1e-9) < ratio) { double nw = h * ratio; x0 -= (nw - w) / 2; w = nw; }
                        else { double nh = w / ratio; y0 -= (nh - h) / 2; h = nh; }
                    }
                    if (w < 1e-9 || h < 1e-9) { failed++; continue; }
                    var pl = new Polyline();
                    pl.AddVertexAt(0, new Point2d(x0, y0), 0, 0, 0);
                    pl.AddVertexAt(1, new Point2d(x0 + w, y0), 0, 0, 0);
                    pl.AddVertexAt(2, new Point2d(x0 + w, y0 + h), 0, 0, 0);
                    pl.AddVertexAt(3, new Point2d(x0, y0 + h), 0, 0, 0);
                    pl.Closed = true;
                    pl.Layer = s.Layer;
                    TinCommands.Colorize(pl, s.Color);
                    Acad.Add(tr, pl);
                    n++;
                    if (s.Number)
                        Acad.AddText(tr, new Point3d(x0 + s.TextHeight * 0.5, y0 + h - s.TextHeight * 0.5, 0), s.TextHeight,
                            (s.Prefix ?? "") + n, s.Layer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextTop);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n맵북 도곽 {n}개 생성 (여백 {margin:0.###}" + (s.Shape == BookShape.Paper ? ", 용지 비율" : "") + ")." +
                           (failed > 0 ? $" 범위를 구하지 못한 객체 {failed}개." : ""));
            }
        }

        // ── 헬퍼 ──────────────────────────────────────────────────
        private static ObjectId[] Pick(string msg)
        {
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n" + msg });
            return r.Status == PromptStatus.OK ? r.Value.GetObjectIds() : null;
        }

        /// <summary>선택 순서대로 좌표 수집. pointsOnly면 점·블록·원 중심만, 아니면 선류 꼭짓점도.</summary>
        private static List<Point3d> Collect(Transaction tr, ObjectId[] ids, bool pointsOnly = false)
        {
            var pts = new List<Point3d>();
            foreach (var id in ids)
            {
                var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                switch (e)
                {
                    case null: break;
                    case DBPoint d: pts.Add(d.Position); break;
                    case BlockReference br: pts.Add(br.Position); break;
                    case Circle ci: pts.Add(ci.Center); break;
                    default:
                        if (!pointsOnly) pts.AddRange(TerrainSource.Vertices(e, tr, out _, out _));
                        break;
                }
            }
            return pts;
        }

        private static List<Point3d> DistinctXY(List<Point3d> pts)
        {
            var seen = new HashSet<(long, long)>();
            var res = new List<Point3d>();
            foreach (var p in pts)
                if (seen.Add(((long)Math.Round(p.X * 1000), (long)Math.Round(p.Y * 1000)))) res.Add(p);
            return res;
        }

        private static List<Point3d> NearestOrder(List<Point3d> pts)
        {
            var left = new List<Point3d>(pts.Skip(1));
            var res = new List<Point3d> { pts[0] };
            while (left.Count > 0)
            {
                var cur = res[res.Count - 1];
                int bi = 0; double bd = double.MaxValue;
                for (int i = 0; i < left.Count; i++)
                {
                    double dx = left[i].X - cur.X, dy = left[i].Y - cur.Y, d = dx * dx + dy * dy;
                    if (d < bd) { bd = d; bi = i; }
                }
                res.Add(left[bi]); left.RemoveAt(bi);
            }
            return res;
        }

        private static Polyline MakePoly(List<Point2d> pts, bool closed)
        {
            var pl = new Polyline();
            for (int i = 0; i < pts.Count; i++) pl.AddVertexAt(i, pts[i], 0, 0, 0);
            pl.Closed = closed;
            return pl;
        }

        /// <summary>닫힌 폴리선을 바깥쪽으로 d만큼 띄운 곡선 (양쪽 시도 후 면적이 큰 쪽)</summary>
        private static Polyline Outward(Polyline pl, double d)
        {
            Polyline best = null;
            foreach (var sign in new[] { 1.0, -1.0 })
            {
                try
                {
                    foreach (DBObject o in pl.GetOffsetCurves(sign * d))
                    {
                        if (o is Polyline p && p.Closed && (best == null || Math.Abs(p.Area) > Math.Abs(best.Area))) { best?.Dispose(); best = p; }
                        else o.Dispose();
                    }
                }
                catch { }
            }
            if (best != null && Math.Abs(best.Area) > Math.Abs(pl.Area)) return best;
            best?.Dispose();
            return null;
        }

        private static Point2d Centroid(List<Point2d> poly)
        {
            double a = 0, cx = 0, cy = 0;
            for (int i = 0; i < poly.Count; i++)
            {
                var p = poly[i]; var q = poly[(i + 1) % poly.Count];
                double c = p.X * q.Y - q.X * p.Y;
                a += c; cx += (p.X + q.X) * c; cy += (p.Y + q.Y) * c;
            }
            if (Math.Abs(a) < 1e-12) return new Point2d(poly.Average(p => p.X), poly.Average(p => p.Y));
            return new Point2d(cx / (3 * a), cy / (3 * a));
        }

        // Andrew monotone chain (Convex Hull)
        private static List<Point2d> Monotone(List<Point2d> p)
        {
            var s = p.OrderBy(x => x.X).ThenBy(x => x.Y).ToList();
            if (s.Count <= 2) return s;
            List<Point2d> H = new List<Point2d>();
            foreach (var q in s)
            {
                while (H.Count >= 2 && Cross(H[H.Count - 2], H[H.Count - 1], q) <= 0) H.RemoveAt(H.Count - 1);
                H.Add(q);
            }
            int lower = H.Count + 1;
            for (int i = s.Count - 2; i >= 0; i--)
            {
                var q = s[i];
                while (H.Count >= lower && Cross(H[H.Count - 2], H[H.Count - 1], q) <= 0) H.RemoveAt(H.Count - 1);
                H.Add(q);
            }
            H.RemoveAt(H.Count - 1);
            return H;
        }
        private static double Cross(Point2d a, Point2d b, Point2d c)
            => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

        private static double CurveLength(Entity e)
        {
            try { return e is Curve c ? c.GetDistanceAtParameter(c.EndParam) : double.NaN; }
            catch { return double.NaN; }
        }

        private static double CurvedArea(Entity e)
        {
            try
            {
                switch (e)
                {
                    case Polyline p: return p.Closed ? Math.Abs(p.Area) : double.NaN;
                    case Circle ci: return ci.Area;
                    case Hatch h: return h.Area;
                    case Region r: return r.Area;
                    case Curve c: return c.Closed ? Math.Abs(c.Area) : double.NaN;
                }
            }
            catch { }
            return double.NaN;
        }

        private static double EntityZ(Entity e)
        {
            try
            {
                switch (e)
                {
                    case DBPoint d: return d.Position.Z;
                    case BlockReference br: return br.Position.Z;
                    case DBText t: return t.Position.Z;
                    case Polyline p: return p.Elevation;
                    case Curve c: return (c.StartPoint.Z + c.EndPoint.Z) / 2;
                }
                var ex = e.GeometricExtents;
                return (ex.MinPoint.Z + ex.MaxPoint.Z) / 2;
            }
            catch { return double.NaN; }
        }
    }
}

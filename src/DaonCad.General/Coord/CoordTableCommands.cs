using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Xl;

[assembly: CommandClass(typeof(DaonCad.General.Co.CoordTableCommands))]

namespace DaonCad.General.Co
{
    public enum CoordSource
    {
        [Label("폴리선 경계 정점")] Polyline,
        [Label("문자 (점 이름 = 문자 내용)")] Texts,
        [Label("블록 (점 이름 = 첫 속성 값)")] Blocks,
    }

    public sealed class CoordTableSettings
    {
        [Setting("좌표 가져올 곳", "좌표", Radio = true, Tip = "지적 좌표도처럼 문자·심볼 블록 위치로도 표를 만듭니다.")] public CoordSource Source { get; set; } = CoordSource.Polyline;
        [Setting("좌표", "좌표")] public CoordSystem System { get; set; } = CoordSystem.Civil;
        [Setting("소수 자리", "좌표")] public int Decimals { get; set; } = 3;
        [Setting("한 직선 위 중간 점 빼기", "좌표")] public bool SkipCollinear { get; set; } = true;
        [Setting("표는 그리지 않고 번호만", "좌표")] public bool LabelsOnly { get; set; }
        [Setting("CSV로도 저장", "좌표")] public bool SaveCsv { get; set; }

        [Setting("표 제목", "표")] public string Title { get; set; } = "좌 표 표";
        [Setting("비고 열", "표")] public bool Remark { get; set; }
        [Setting("표 나눌 행 수 (0 = 안 나눔)", "표")] public int SplitRows { get; set; }
        [Setting("문자 스타일", "표", Pick = PickKind.TextStyle)] public string Style { get; set; } = "";
        [Setting("문자 높이", "표", Pick = PickKind.TextHeight)] public double Height { get; set; } = 2.5;
        [Setting("문자 폭", "표")] public double Width { get; set; } = 1;
        [Setting("문자 레이어", "표", Pick = PickKind.Layer)] public string TextLayer { get; set; } = "G-ANNO-TEXT";
        [Setting("선 레이어", "표", Pick = PickKind.Layer)] public string LineLayer { get; set; } = "G-SHET-TABL";
        [Setting("한 칸 높이 (문자 높이 ×)", "표")] public double RowH { get; set; } = 2.4;
        [Setting("번호 열 너비 (문자 높이 ×)", "표")] public double ColNo { get; set; } = 4;
        [Setting("좌표 열 너비 (문자 높이 ×)", "표")] public double ColXY { get; set; } = 9;
        [Setting("비고 열 너비 (문자 높이 ×)", "표")] public double ColRemark { get; set; } = 6;

        [Setting("번호 모양", "번호 표기", Column = 1, Radio = true)] public LabelShape Shape { get; set; } = LabelShape.Circle;
        [Setting("시작 번호", "번호 표기", Column = 1)] public int Start { get; set; } = 1;
        [Setting("머리말", "번호 표기", Column = 1)] public string Prefix { get; set; } = "";
        [Setting("꼬리말", "번호 표기", Column = 1)] public string Suffix { get; set; } = "";
        [Setting("원 지름·사각형 한 변", "번호 표기", Column = 1)] public double Size { get; set; } = 4;
        [Setting("지시선 길이 (숫자만이면 정점~문자 거리)", "번호 표기", Column = 1)] public double Leader { get; set; } = 3;
        [Setting("경계 바깥쪽에 표기 (끄면 안쪽)", "번호 표기", Column = 1)] public bool Outside { get; set; } = true;
        [Setting("문자 높이", "번호 표기", Column = 1, Pick = PickKind.TextHeight)] public double LabelHeight { get; set; } = 2;
        [Setting("문자 폭", "번호 표기", Column = 1)] public double LabelWidth { get; set; } = 1;
        [Setting("문자 스타일", "번호 표기", Column = 1, Pick = PickKind.TextStyle)] public string LabelStyle { get; set; } = "";
        [Setting("레이어", "번호 표기", Column = 1, Pick = PickKind.Layer)] public string LabelLayer { get; set; } = "V-SURV-CODE";
    }

    public enum MapCoordFormat
    {
        [Label("모서리 바깥에 X·Y 두 줄")] Stacked,
        [Label("가로 변에 동(E)·세로 변에 북(N) 나눠 쓰기")] Split,
    }

    public enum MapCorners
    {
        [Label("네 모서리 모두")] All,
        [Label("왼쪽 아래 · 오른쪽 위")] LbRt,
        [Label("왼쪽 위 · 오른쪽 아래")] LtRb,
    }

    public sealed class MapCoordSettings
    {
        [Setting("좌표 형식", "표기", Radio = true)] public MapCoordFormat Format { get; set; } = MapCoordFormat.Stacked;
        [Setting("표기 위치", "표기", Radio = true)] public MapCorners Corners { get; set; } = MapCorners.All;
        [Setting("좌표", "표기")] public CoordSystem System { get; set; } = CoordSystem.Civil;
        [Setting("소수 자리", "표기")] public int Decimals { get; set; } = 2;
        [Setting("좌표 앞에 X·Y 글자", "표기")] public bool Letters { get; set; } = true;
        [Setting("문자 스타일", "문자", Column = 1, Pick = PickKind.TextStyle)] public string Style { get; set; } = "";
        [Setting("문자 높이", "문자", Column = 1, Pick = PickKind.TextHeight)] public double Height { get; set; } = 2.5;
        [Setting("문자 폭", "문자", Column = 1)] public double Width { get; set; } = 1;
        [Setting("가로 간격 X Offset (문자 높이 ×)", "문자", Column = 1, Tip = "문자 방향으로 볼 때 도곽선~문자 가로 간격")] public double Gap { get; set; } = 0.5;
        [Setting("세로 간격 Y Offset (문자 높이 ×)", "문자", Column = 1, Tip = "문자 방향으로 볼 때 도곽선~문자 세로 간격")] public double GapY { get; set; } = 0.5;
        [Setting("레이어", "문자", Column = 1, Pick = PickKind.Layer, Tip = "수치지형도 표준 레이어를 쓰려면 H0010601")] public string Layer { get; set; } = "G-SHET-GRID";
        [Setting("색상 (ACI, 256 = 레이어 색)", "문자", Column = 1)] public int Color { get; set; } = 256;
    }

    public sealed class CoordTableCommands
    {
        // ── COTB 경계 좌표 표 ──────────────────────────────────────────────

        [CommandMethod("DAONCAD", "COTB", CommandFlags.Modal)]
        public void BoundaryTable()
        {
            if (!Acad.IsConsole && SettingsDialog.Show("COTB", "경계 좌표 표", "폴리선 정점(또는 문자·블록 위치)의 좌표를 번호와 함께 표로 그립니다. 폴리선은 고른 곳에서 가까운 정점이 1번입니다.",
                SettingsStore.Load<CoordTableSettings>("COTB"), new[] { new DialogAction("ok", "객체 선택") }) == null) return;
            CoordTableSettings s;
            List<(Point3d p, string name)> pts;
            List<Point3d> poly = null;
            while (true)
            {
                s = SettingsStore.Load<CoordTableSettings>("COTB");
                var kw = Pick(s, out pts, out poly);
                if (kw == "S")
                {
                    SettingsDialog.Show("COTB", "경계 좌표 표", "폴리선 정점(또는 문자·블록 위치)의 좌표를 번호와 함께 표로 그립니다. 폴리선은 고른 곳에서 가까운 정점이 1번입니다.",
                        s, new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (pts == null || pts.Count == 0) return;
                break;
            }
            var f = new CoordFormat { System = s.System, Decimals = s.Decimals, Letters = false };

            // 경계 정점 번호 표기
            if (poly != null)
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var d = new CoordDraw(tr);
                    var all = poly.Select(p => (p.X, p.Y)).ToList();
                    foreach (var (p, name) in pts)
                    {
                        int i = all.FindIndex(q => Math.Abs(q.X - p.X) < 1e-9 && Math.Abs(q.Y - p.Y) < 1e-9);
                        var (bx, by) = CoordMath.Bisector(all, i, s.Outside);
                        var dir = new Vector3d(bx, by, 0);
                        if (s.Shape == LabelShape.None)
                            d.Text(name, p + dir * Math.Max(s.Leader, s.LabelHeight), s.LabelHeight, s.LabelWidth, s.LabelStyle, s.LabelLayer);
                        else
                        {
                            var edge = p + dir * s.Leader;
                            if (s.Leader > 0) d.Line(p, edge, s.LabelLayer);
                            d.Label(name, edge + dir * (s.Size / 2), s.Shape, s.Size, s.LabelHeight, s.LabelWidth, s.LabelStyle, s.LabelLayer);
                        }
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }

            var rows = pts.Select(t =>
            {
                var (x, y) = f.Values(t.p.X, t.p.Y);
                var r = new List<string> { t.name, f.Number(x, s.Decimals), f.Number(y, s.Decimals) };
                if (s.Remark) r.Add("");
                return r.ToArray();
            }).ToList();

            if (s.SaveCsv)
            {
                var path = XlIo.AskSavePath("좌표 저장", "좌표표.csv");
                if (path != null)
                {
                    var csv = new List<string[]> { s.Remark ? new[] { "번호", "X", "Y", "비고" } : new[] { "번호", "X", "Y" } };
                    csv.AddRange(rows);
                    XlIo.WriteCsv(path, csv);
                    Acad.Write($"\n저장했습니다: {path}");
                }
            }
            if (s.LabelsOnly) { Acad.Write($"\n번호 {pts.Count}개를 표기했습니다."); return; }

            var at = Acad.GetPoint("표 삽입점 (왼쪽 위)");
            if (at == null) return;
            var ip = at.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
            double h = s.Height;
            var widths = new List<double> { s.ColNo * h, s.ColXY * h, s.ColXY * h };
            if (s.Remark) widths.Add(s.ColRemark * h);
            var heads = s.Remark ? new[] { "번호", "X", "Y", "비고" } : new[] { "번호", "X", "Y" };
            int tables = 0;
            double x0 = ip.X;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var d = new CoordDraw(tr);
                foreach (var chunk in CoordMath.Chunks(rows, s.SplitRows))
                {
                    bool title = !string.IsNullOrWhiteSpace(s.Title);
                    int head = title ? 2 : 1;
                    var t = new XlTable(chunk.Count + head, widths.Count);
                    for (int c = 0; c < widths.Count; c++) t.ColW[c] = widths[c];
                    for (int r = 0; r < t.Rows; r++) t.RowH[r] = s.RowH * h;
                    if (title) { t.Cells[0, 0].Text = s.Title; t.Merges.Add((0, 0, 0, widths.Count - 1)); }
                    for (int c = 0; c < heads.Length; c++) t.Cells[head - 1, c].Text = heads[c];
                    for (int r = 0; r < chunk.Count; r++) for (int c = 0; c < chunk[r].Length; c++) t.Cells[r + head, c].Text = chunk[r][c];
                    t.AllBorders(true);
                    var xs = t.Xs(x0); var ys = t.Ys(ip.Y);
                    foreach (var (ax, ay, bx, by) in t.Segments(xs, ys)) d.Line(new Point3d(ax, ay, 0), new Point3d(bx, by, 0), s.LineLayer);
                    for (int r = 0; r < t.Rows; r++)
                        for (int c = 0; c < t.Cols; c++)
                        {
                            if (!t.IsOwner(r, c) || t.Cells[r, c].Text.Length == 0) continue;
                            var m = t.MergeAt(r, c);
                            var center = new Point3d((xs[m.c1] + xs[m.c2 + 1]) / 2, (ys[m.r1] + ys[m.r2 + 1]) / 2, 0);
                            d.Text(t.Cells[r, c].Text, center, h * (title && r == 0 ? 1.2 : 1), s.Width, s.Style, s.TextLayer);
                        }
                    x0 += t.Width + h * 4;
                    tables++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n좌표 {rows.Count}개를 표 {tables}개로 그렸습니다.");
        }

        /// <summary>좌표 점과 이름. 폴리선이면 poly = 전체 정점(번호 방향 계산용).</summary>
        private static string Pick(CoordTableSettings s, out List<(Point3d p, string name)> pts, out List<Point3d> poly)
        {
            pts = null; poly = null;
            string Name(int i) => CoordMath.Serial(s.Start, 1, i, 1, s.Prefix, s.Suffix);
            if (s.Source == CoordSource.Polyline)
            {
                var o = new PromptEntityOptions("\n경계 폴리선 선택 (1번이 될 정점 가까이) [설정(S)]: ") { AppendKeywordsToMessage = false };
                o.Keywords.Add("S");
                o.SetRejectMessage("\n폴리선을 고르세요.");
                o.AddAllowedClass(typeof(Polyline), true);
                o.AddAllowedClass(typeof(Polyline2d), true);
                o.AddAllowedClass(typeof(Polyline3d), true);
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword) return "S";
                if (r.Status != PromptStatus.OK) return null;
                var v = new List<Point3d>();
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var e = tr.GetObject(r.ObjectId, OpenMode.ForRead);
                    if (e is Polyline pl) for (int i = 0; i < pl.NumberOfVertices; i++) v.Add(pl.GetPoint3dAt(i));
                    else if (e is Polyline2d p2) foreach (ObjectId id in p2) v.Add(((Vertex2d)tr.GetObject(id, OpenMode.ForRead)).Position);
                    else if (e is Polyline3d p3) foreach (ObjectId id in p3) v.Add(((PolylineVertex3d)tr.GetObject(id, OpenMode.ForRead)).Position);
                }
                if (v.Count > 2 && v[0].DistanceTo(v[v.Count - 1]) < 1e-9) v.RemoveAt(v.Count - 1);
                var xy = v.Select(p => (p.X, p.Y)).ToList();
                var skip = s.SkipCollinear ? CoordMath.Collinear(xy, 1e-9) : new HashSet<int>();
                var pick = r.PickedPoint.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                var keep = Enumerable.Range(0, v.Count).Where(i => !skip.Contains(i)).ToList();
                int first = keep.OrderBy(i => v[i].DistanceTo(pick)).First();
                var order = CoordMath.Rotate(v.Count, first).Where(i => !skip.Contains(i)).ToList();
                pts = order.Select((i, n) => (v[i], Name(n))).ToList();
                poly = v;
                return null;
            }
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, s.Source == CoordSource.Texts ? "TEXT,MTEXT" : "INSERT") });
            var kw = Layer.LayerChangeCommands.SelectWithKeywords(s.Source == CoordSource.Texts ? "점 이름 문자들 선택" : "점 심볼 블록들 선택", new[] { ("S", "설정(S)") }, filter, out var ids);
            if (kw != null) return kw;
            if (ids == null) return null;
            var list = new List<(Point3d p, string name)>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int n = 0;
                foreach (var id in ids)
                {
                    var e = tr.GetObject(id, OpenMode.ForRead);
                    switch (e)
                    {
                        case DBText t:
                            list.Add((t.HorizontalMode == TextHorizontalMode.TextLeft && t.VerticalMode == TextVerticalMode.TextBase ? t.Position : t.AlignmentPoint, t.TextString.Trim()));
                            break;
                        case MText m: list.Add((m.Location, m.Text.Trim())); break;
                        case BlockReference br:
                            var first = br.AttributeCollection.Cast<ObjectId>().Select(a => ((AttributeReference)tr.GetObject(a, OpenMode.ForRead)).TextString).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
                            list.Add((br.Position, first?.Trim() ?? Name(n)));
                            break;
                    }
                    n++;
                }
            }
            // 위 → 아래, 같은 줄은 왼쪽부터 (이름이 숫자면 이름 순)
            bool numeric = list.All(x => XlText.Number(x.name) != null);
            pts = numeric
                ? list.OrderBy(x => x.name, Layer.LayerNaming.NaturalComparer.Instance).ToList()
                : XlText.Sort(list.Select(x => (x.p.X, x.p.Y, x.name)).ToList(), XlTextOrder.RowsTop, s.Height).Select(i => list[i]).ToList();
            return null;
        }

        // ── COMAP 수치지도 도곽 경계 좌표 ────────────────────────────────────

        [CommandMethod("DAONCAD", "COMAP", CommandFlags.Modal)]
        public void MapCornerCoords()
        {
            if (!Acad.IsConsole && SettingsDialog.Show("COMAP", "수치지도 도곽 경계 좌표 쓰기", "사각 도곽(조금 돌아간 수치지도 도곽도) 모서리 바깥에 좌표를 씁니다.",
                SettingsStore.Load<MapCoordSettings>("COMAP"), new[] { new DialogAction("ok", "도곽 선택") }) == null) return;
            MapCoordSettings s;
            (double x, double y)[] c;
            while (true)
            {
                s = SettingsStore.Load<MapCoordSettings>("COMAP");
                var o = new PromptEntityOptions("\n도곽 폴리선 선택 [영역 지정(W)/설정(S)]: ") { AppendKeywordsToMessage = false, AllowNone = false };
                o.Keywords.Add("W"); o.Keywords.Add("S");
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword && r.StringResult.ToUpperInvariant() == "S")
                {
                    SettingsDialog.Show("COMAP", "수치지도 도곽 경계 좌표 쓰기", "사각 도곽(조금 돌아간 수치지도 도곽도) 모서리 바깥에 좌표를 씁니다.",
                        s, new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (r.Status == PromptStatus.Keyword)
                {
                    var a = Acad.GetPoint("한쪽 모서리");
                    if (a == null) return;
                    var b = Acad.Ed.GetCorner("\n반대쪽 모서리: ", a.Value);
                    if (b.Status != PromptStatus.OK) return;
                    var u = Acad.Ed.CurrentUserCoordinateSystem;
                    var pa = a.Value.TransformBy(u); var pb = b.Value.TransformBy(u);
                    double x1 = Math.Min(pa.X, pb.X), x2 = Math.Max(pa.X, pb.X), y1 = Math.Min(pa.Y, pb.Y), y2 = Math.Max(pa.Y, pb.Y);
                    c = new[] { (x1, y1), (x2, y1), (x2, y2), (x1, y2) };
                    break;
                }
                if (r.Status != PromptStatus.OK) return;
                var pts = new List<(double x, double y)>();
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var e = tr.GetObject(r.ObjectId, OpenMode.ForRead);
                    if (e is Polyline pl) for (int i = 0; i < pl.NumberOfVertices; i++) { var p = pl.GetPoint2dAt(i); pts.Add((p.X, p.Y)); }
                    else if (e is Polyline2d p2) foreach (ObjectId id in p2) { var p = ((Vertex2d)tr.GetObject(id, OpenMode.ForRead)).Position; pts.Add((p.X, p.Y)); }
                    else if (e is Polyline3d p3) foreach (ObjectId id in p3) { var p = ((PolylineVertex3d)tr.GetObject(id, OpenMode.ForRead)).Position; pts.Add((p.X, p.Y)); }
                }
                double size = pts.Count > 1 ? Math.Max(pts.Max(p => p.x) - pts.Min(p => p.x), pts.Max(p => p.y) - pts.Min(p => p.y)) : 1;
                c = CoordMath.RectCorners(pts, size * 1e-6);
                if (c == null) { Acad.Write("\n사각형 도곽이 아닙니다. 하나로 이어진 폴리선이어야 합니다 (끊겼으면 PEDIT로 결합하거나 영역 지정(W))."); continue; }
                break;
            }

            var f = new CoordFormat { System = s.System, Decimals = s.Decimals, Letters = s.Letters, Sep = "=" };
            var lb = new Vector3d(c[0].x, c[0].y, 0);
            var u1 = new Vector3d(c[1].x - c[0].x, c[1].y - c[0].y, 0).GetNormal();   // 가로 변 방향
            var v1 = new Vector3d(-u1.Y, u1.X, 0);                                       // 세로 변 방향
            double rot = Math.Atan2(u1.Y, u1.X), h = s.Height, g = h * Math.Max(0, s.Gap), gy = h * Math.Max(0, s.GapY);
            var which = s.Corners == MapCorners.All ? new[] { 0, 1, 2, 3 } : s.Corners == MapCorners.LbRt ? new[] { 0, 2 } : new[] { 3, 1 };
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var d = new CoordDraw(tr);
                foreach (var i in which)
                {
                    var p = new Point3d(c[i].x, c[i].y, 0);
                    bool right = i == 1 || i == 2, top = i == 2 || i == 3;
                    var (tx, ty) = f.Texts(p.X, p.Y);
                    double su = right ? 1 : -1, sv = top ? 1 : -1;
                    if (s.Format == MapCoordFormat.Stacked)
                    {
                        var hm = right ? TextHorizontalMode.TextLeft : TextHorizontalMode.TextRight;
                        var a = p + u1 * su * g + v1 * sv * gy;
                        // 위 모서리는 문자를 위로 쌓고, 아래 모서리는 아래로
                        if (top)
                        {
                            d.Text(ty, a, h, s.Width, s.Style, s.Layer, hm, TextVerticalMode.TextBottom, rot);
                            d.Text(tx, a + v1 * h * 1.4, h, s.Width, s.Style, s.Layer, hm, TextVerticalMode.TextBottom, rot);
                        }
                        else
                        {
                            d.Text(tx, a, h, s.Width, s.Style, s.Layer, hm, TextVerticalMode.TextTop, rot);
                            d.Text(ty, a - v1 * h * 1.4, h, s.Width, s.Style, s.Layer, hm, TextVerticalMode.TextTop, rot);
                        }
                    }
                    else
                    {
                        // 가로 변을 따라 달라지는 값(캐드 x) = 토목이면 Y, 수학이면 X
                        string along = s.System == CoordSystem.Civil ? ty : tx, side = s.System == CoordSystem.Civil ? tx : ty;
                        d.Text(along, p + v1 * sv * gy, h, s.Width, s.Style, s.Layer, TextHorizontalMode.TextCenter, top ? TextVerticalMode.TextBottom : TextVerticalMode.TextTop, rot);
                        d.Text(side, p + u1 * su * g, h, s.Width, s.Style, s.Layer, TextHorizontalMode.TextCenter, right ? TextVerticalMode.TextTop : TextVerticalMode.TextBottom, rot + Math.PI / 2);
                    }
                }
                if (s.Color >= 0 && s.Color != 256 && s.Color <= 257)
                    foreach (var mid in d.Made)
                        if (tr.GetObject(mid, OpenMode.ForWrite) is Entity me) me.ColorIndex = s.Color;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n도곽 모서리 {which.Length}곳에 좌표를 썼습니다.");
        }
    }
}

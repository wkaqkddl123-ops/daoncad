using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Terrain.ContourCommands))]

namespace DaonCad.Civil.Terrain
{
    public enum ContourUnit
    {
        [Label("m")] M,
        [Label("cm")] Cm,
    }

    public sealed class ContourSettings : TerrainSourceSettings
    {
        [Setting("단위", "등고선 설정", Column = 1, Radio = true, Tip = "m: 1m 단위 / cm: 10cm 단위 (cm는 처리량이 10배라 오래 걸릴 수 있음)")]
        public ContourUnit Unit { get; set; } = ContourUnit.M;

        [Setting("계곡선 간격", "등고선 설정", Column = 1)]
        public double IndexInterval { get; set; } = 5;

        [Setting("계곡선 레이어", "등고선 설정", Column = 1, Pick = PickKind.Layer, Tip = "수치지도 표준: F0017114")]
        public string IndexLayer { get; set; } = "F0017114";

        [Setting("계곡선 색상 (ACI, 256=ByLayer)", "등고선 설정", Column = 1)]
        public int IndexColor { get; set; } = 256;

        [Setting("주곡선 간격", "등고선 설정", Column = 1)]
        public double MainInterval { get; set; } = 1;

        [Setting("주곡선 레이어", "등고선 설정", Column = 1, Pick = PickKind.Layer, Tip = "수치지도 표준: F0017111")]
        public string MainLayer { get; set; } = "F0017111";

        [Setting("주곡선 색상 (ACI, 256=ByLayer)", "등고선 설정", Column = 1)]
        public int MainColor { get; set; } = 256;

        [Setting("등고선 단순화", "등고선 모양", Column = 1)]
        public bool Simplify { get; set; } = true;

        [Setting("단순화 단계 (1~5)", "등고선 모양", Column = 1, EnableIf = "Simplify", Options = "1,2,3,4,5")]
        public int SimplifyLevel { get; set; } = 3;

        [Setting("등고선 부드럽게", "등고선 모양", Column = 1)]
        public bool Smooth { get; set; } = true;

        [Setting("부드럽게 단계 (1~5)", "등고선 모양", Column = 1, EnableIf = "Smooth", Options = "1,2,3,4,5")]
        public int SmoothLevel { get; set; } = 3;

        [Setting("삼각망 함께 생성", "등고선 모양", Column = 1)]
        public bool WithTin { get; set; }

        [Setting("특정 높이 등고선만 그리기", "등고선 모양", Column = 1)]
        public bool SpecificOnly { get; set; }

        [Setting("높이 (쉼표로 여러 개)", "등고선 모양", Column = 1, EnableIf = "SpecificOnly", Tip = "단위가 cm면 cm로 입력")]
        public string Levels { get; set; } = "";
    }

    public sealed class InterpolateSettings
    {
        [Setting("등분 수 (최소 2)", "설정")]
        public int Divisions { get; set; } = 2;

        [Setting("등고선 단순화", "설정")]
        public bool Simplify { get; set; } = true;

        [Setting("단순화 단계 (1~5)", "설정", EnableIf = "Simplify", Options = "1,2,3,4,5")]
        public int SimplifyLevel { get; set; } = 2;

        [Setting("등고선 부드럽게", "설정")]
        public bool Smooth { get; set; } = true;

        [Setting("부드럽게 단계 (1~5)", "설정", EnableIf = "Smooth", Options = "1,2,3,4,5")]
        public int SmoothLevel { get; set; } = 2;

        [Setting("보간되는 선의 Z 값도 보간", "설정")]
        public bool InterpolateZ { get; set; } = true;

        [Setting("실행 반복", "설정")]
        public bool Repeat { get; set; } = true;

        [Setting("레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "F0017111";

        [Setting("색상 (ACI, 256=ByLayer)", "레이어 및 색상")]
        public int Color { get; set; } = 256;
    }

    public sealed class ContourTextSettings
    {
        [Setting("문자 높이", "설정", Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1;

        [Setting("문자 폭", "설정")]
        public double WidthFactor { get; set; } = 1;

        [Setting("소수 자리", "설정")]
        public int Decimals { get; set; }

        [Setting("글꼴 (문자 스타일)", "설정", Pick = PickKind.TextStyle)]
        public string TextStyle { get; set; } = "";

        [Setting("레이어", "설정", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-등고선-높이";

        [Setting("색상 (ACI, 256=ByLayer)", "설정")]
        public int Color { get; set; } = 256;

        [Setting("단위 m 높이에만 쓰기", "설정")]
        public bool OnlyEvery { get; set; } = true;

        [Setting("단위 (m)", "설정", EnableIf = "OnlyEvery")]
        public double Unit { get; set; } = 5;

        [Setting("문자 배경 마스크 사용", "설정", Tip = "MTEXT 배경 마스크로 등고선이 끊겨 보이게")]
        public bool Mask { get; set; }

        [Setting("마스크 비율", "설정", EnableIf = "Mask")]
        public double MaskScale { get; set; } = 1.5;

        [Setting("Z 값 0 이하 등고선 제외", "설정")]
        public bool ExcludeZero { get; set; }
    }

    public sealed class ContourLayerSettings
    {
        [Setting("레이어 분리 높이 기준 (m)", "설정")]
        public double Interval { get; set; } = 5;

        [Setting("레이어 분리 머리말", "설정")]
        public string Prefix { get; set; } = "CON-";

        [Setting("높이별 단계 레이어 색상 지정", "설정")]
        public bool Gradient { get; set; } = true;

        [Setting("제일 낮은 높이 등고선 레이어 색 (R,G,B)", "설정", EnableIf = "Gradient", Pick = PickKind.Color, Tip = "도면 객체를 골라 색을 가져올 수 있다 (ByLayer면 레이어 색)")]
        public string BaseColor { get; set; } = "247,253,247";

        [Setting("레이어 명도 변화 단계", "설정", EnableIf = "Gradient", Options = "1,2,3,4,5")]
        public int Step { get; set; } = 2;
    }

    /// <summary>
    /// SVC 등고선 생성 / SVCI 등고선 보간 / SVCT 등고선 높이 문자 쓰기 / SVCL 등고선 높이별 레이어 분리
    /// </summary>
    public sealed class ContourCommands
    {
        // ── 등고선 생성 ──────────────────────────────────────

        [CommandMethod("DAONCAD", "SVC", CommandFlags.Modal)]
        public void CreateContours()
        {
            const string code = "SVC";
            var s = SettingsStore.Load<ContourSettings>(code);
            var key = SettingsDialog.Show(code, "등고선 생성", "Z 값이 있는 객체(또는 삼각망 3D면)로 계곡선·주곡선을 만듭니다. '객체+영역'은 선택한 영역 안쪽 등고선만 만듭니다.", s,
                new[] { new DialogAction("SEL", "객체 선택"), new DialogAction("FACE", "삼각망 3D면 선택"), new DialogAction("REG", "객체+영역") });
            if (key == null) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var tin = GatherTin(tr, s, key);
                if (tin == null) return;
                if (tin.AliveCount == 0) { Acad.Write("\n등고선을 만들 삼각망이 없습니다."); return; }
                IReadOnlyList<List<(double x, double y)>> rings = null;
                if (key == "REG")
                {
                    rings = SelectRegions("등고선을 남길 영역(닫힌 폴리선·원) 선택: ");
                    if (rings == null || rings.Count == 0) return;
                }
                DrawContours(tr, s, tin, rings);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        /// <summary>등고선 영역 편집 — 선택한 영역(폐합 경계) 안쪽에만 등고선을 그린다.</summary>
        [CommandMethod("DAONCAD", "SVCR", CommandFlags.Modal)]
        public void CreateContoursRegion()
        {
            const string code = "SVCR";
            var s = SettingsStore.Load<ContourSettings>(code);
            var key = SettingsDialog.Show(code, "등고선 영역 편집", "선택한 영역(폐합 폴리선·원) 안쪽의 등고선만 남기고, 경계를 벗어나는 등고선은 잘라냅니다.", s,
                new[] { new DialogAction("SEL", "객체 선택"), new DialogAction("FACE", "삼각망 3D면 선택") });
            if (key == null) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var tin = GatherTin(tr, s, key);
                if (tin == null) return;
                if (tin.AliveCount == 0) { Acad.Write("\n등고선을 만들 삼각망이 없습니다."); return; }
                var rings = SelectRegions("등고선을 남길 영역(닫힌 폴리선·원) 선택: ");
                if (rings == null || rings.Count == 0) return;
                DrawContours(tr, s, tin, rings);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        /// <summary>SEL/FACE 방식으로 삼각망을 만든다. 취소하면 null.</summary>
        private static Tin GatherTin(Transaction tr, ContourSettings s, string key)
        {
            if (key == "SEL" || key == "REG")
            {
                var src = new TerrainSource();
                if (!TinCommands.Gather(tr, s, src, "등고선 생성 대상 객체 선택: ")) return null;
                return src.BuildTin(s);
            }
            else
            {
                var faces = TerrainSource.SelectFaces("삼각망 3D면 선택: ");
                if (faces == null) return null;
                return TerrainSource.FromFaces(tr, faces);
            }
        }

        /// <summary>등고선을 그리고 쓴다. rings가 null이면 전체, 아니면 영역 안쪽만 남기고 잘라낸다.</summary>
        private static void DrawContours(Transaction tr, ContourSettings s, Tin tin, IReadOnlyList<List<(double x, double y)>> rings)
        {
            double f = s.Unit == ContourUnit.M ? 1 : 0.01;
            double main = s.MainInterval * f, index = s.IndexInterval * f;
            List<double> levels;
            if (s.SpecificOnly)
            {
                levels = s.Levels.Split(',').Select(x => double.TryParse(x.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v * f : double.NaN)
                    .Where(v => !double.IsNaN(v)).ToList();
                if (levels.Count == 0) { Acad.Write("\n그릴 높이를 입력하세요."); return; }
            }
            else
            {
                if (main <= 0) { Acad.Write("\n주곡선 간격을 0보다 크게 입력하세요."); return; }
                levels = ContourBuilder.Levels(tin.Z.Min(), tin.Z.Max(), main);
            }

            var lines = ContourBuilder.Build(tin, levels);
            double median = tin.MedianEdge();
            Acad.EnsureLayer(tr, s.IndexLayer, 7);
            Acad.EnsureLayer(tr, s.MainLayer, 30);
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
            int ni = 0, nm = 0;
            foreach (var line in lines)
            {
                var pts = line.Points;
                if (s.Simplify) pts = ContourBuilder.Simplify(pts, median * 0.02 * s.SimplifyLevel, line.Closed);
                if (s.Smooth) pts = ContourBuilder.Smooth(pts, s.SmoothLevel, line.Closed);
                bool isIndex = !s.SpecificOnly && index > 0 && Math.Abs(line.Level / index - Math.Round(line.Level / index)) < 1e-6;
                var layer = isIndex ? s.IndexLayer : s.MainLayer;
                var color = isIndex ? s.IndexColor : s.MainColor;

                if (rings != null && rings.Count > 0)
                {
                    foreach (var piece in ClipContour(pts, line.Closed, rings))
                    {
                        bool closed = piece.Count >= 3 && Math.Abs(piece[0].x - piece[piece.Count - 1].x) < 1e-9 && Math.Abs(piece[0].y - piece[piece.Count - 1].y) < 1e-9;
                        if (closed) piece.RemoveAt(piece.Count - 1);
                        var pl = MakePolyline(piece, closed, line.Level);
                        pl.Layer = layer;
                        TinCommands.Colorize(pl, color);
                        space.AppendEntity(pl);
                        global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                        if (isIndex) ni++; else nm++;
                    }
                }
                else
                {
                    var pl = MakePolyline(pts, line.Closed, line.Level);
                    pl.Layer = layer;
                    TinCommands.Colorize(pl, color);
                    space.AppendEntity(pl);
                    global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                    if (isIndex) ni++; else nm++;
                }
            }
            if (s.WithTin) TinCommands.DrawFaces(tr, tin, "DC-삼각망", 256);
            Acad.Write($"\n등고선 {(ni + nm):N0}개 작성 (계곡선 {ni:N0}, 주곡선 {nm:N0})  높이 {tin.Z.Min():0.##} ~ {tin.Z.Max():0.##}" +
                       (rings != null ? $" (영역 {rings.Count}개 안쪽)" : ""));
        }

        /// <summary>등고선 영역 선택. 닫힌 폴리선·원 꼭짓점을 링(=영역)으로 모은다. 취소면 null.</summary>
        private static List<List<(double x, double y)>> SelectRegions(string message)
        {
            var sel = Acad.Ed.GetSelection(
                new PromptSelectionOptions { MessageForAdding = "\n" + message },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE,POLYLINE,CIRCLE") }));
            if (sel.Status != PromptStatus.OK) return null;

            var rings = new List<List<(double x, double y)>>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in sel.Value.GetObjectIds())
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is Entity e)) continue;
                    if (e is Circle ci)
                    {
                        var ring = new List<(double x, double y)>();
                        const int N = 64;
                        for (int k = 0; k < N; k++)
                        {
                            double a = 2 * Math.PI * k / N;
                            ring.Add((ci.Center.X + ci.Radius * Math.Cos(a), ci.Center.Y + ci.Radius * Math.Sin(a)));
                        }
                        rings.Add(ring);
                        continue;
                    }
                    var verts = TerrainSource.Vertices(e, tr, out _, out bool closed);
                    if (verts.Count < 3) continue;
                    if (!closed) { Acad.Write("\n열린 객체는 영역으로 쓸 수 없습니다. 닫힌 폴리선·원을 선택하세요."); tr.Abort(); return null; }
                    rings.Add(verts.Select(v => (v.X, v.Y)).ToList());
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            if (rings.Count == 0) { Acad.Write("\n영역(폐합 경계)이 없습니다."); return null; }
            return rings;
        }

        // ── 등고선 영역 잘라내기 (평면 폴리선 ↔ 폴리곤) ──────────────

        /// <summary>다각형 링들의 합집합(union) 안쪽 여부. 링마다 even-odd로 concave를 판정한다.</summary>
        private static bool PointInRegions(double x, double y, IReadOnlyList<List<(double x, double y)>> rings)
        {
            foreach (var r in rings)
            {
                bool inside = false;
                for (int i = 0, j = r.Count - 1; i < r.Count; j = i++)
                {
                    var a = r[i]; var b = r[j];
                    if ((a.y > y) != (b.y > y) && x < (b.x - a.x) * (y - a.y) / (b.y - a.y) + a.x) inside = !inside;
                }
                if (inside) return true;
            }
            return false;
        }

        /// <summary>선분 A-B가 링의 변 C-D와 교차하면 교차점의 매개변수 t(0&lt;t&lt;1), 아니면 -1(경계 접점 포함).</summary>
        private static double SegCrossParam((double x, double y) A, (double x, double y) B, (double x, double y) C, (double x, double y) D)
        {
            double rx = B.x - A.x, ry = B.y - A.y, sx = D.x - C.x, sy = D.y - C.y;
            double d = rx * sy - ry * sx;
            if (Math.Abs(d) < 1e-12) return -1;
            double cx = C.x - A.x, cy = C.y - A.y;
            double t = (cx * sy - cy * sx) / d;
            double u = (cx * ry - cy * rx) / d;
            if (t > 1e-9 && t < 1 - 1e-9 && u > -1e-9 && u < 1 + 1e-9) return t;
            return -1;
        }

        /// <summary>등고선(pts)을 영역 합집합 안쪽 부분만 남겨 여러 폴리라인 조각으로 자른다.</summary>
        private static List<List<(double x, double y)>> ClipContour(List<(double x, double y)> pts, bool closed, IReadOnlyList<List<(double x, double y)>> rings)
        {
            var pieces = new List<(double x, double y)[]>();
            int n = pts.Count;
            int segCount = closed ? n : n - 1;
            if (segCount <= 0) return new List<List<(double x, double y)>>();

            for (int s = 0; s < segCount; s++)
            {
                var A = pts[s];
                var B = closed ? pts[(s + 1) % n] : pts[s + 1];
                bool aIn = PointInRegions(A.x, A.y, rings);
                var cs = new List<(double t, double x, double y)>();
                foreach (var r in rings)
                    for (int i = 0; i < r.Count; i++)
                    {
                        double t = SegCrossParam(A, B, r[i], r[(i + 1) % r.Count]);
                        if (t > 0) cs.Add((t, A.x + t * (B.x - A.x), A.y + t * (B.y - A.y)));
                    }
                cs.Sort((p, q) => p.t.CompareTo(q.t));

                bool inside = aIn;
                (double x, double y) fromStart = A;
                if (inside) pieces.Add(new (double x, double y)[] { fromStart, fromStart }); // (A가 내부면 이 선분 시작이 부분이 될 수 있음)
                foreach (var c in cs)
                {
                    if (inside) pieces.Add(new (double x, double y)[] { fromStart, (c.x, c.y) });
                    inside = !inside;
                    fromStart = (c.x, c.y);
                }
                if (inside) pieces.Add(new (double x, double y)[] { fromStart, B });
            }
            return GluePieces(pieces);
        }

        /// <summary>동일 끝점으로 연결된 선분 조각을 폴리라인으로 이어 붙인다. 닫힌 고리는 시작점을 다시 넣어 표시한다.</summary>
        private static List<List<(double x, double y)>> GluePieces(List<(double x, double y)[]> pieces)
        {
            var runs = new List<List<(double x, double y)>>();
            var open = new List<(double x, double y)[]>(pieces.Where(p =>
                Math.Abs(p[0].x - p[p.Length - 1].x) > 1e-9 || Math.Abs(p[0].y - p[p.Length - 1].y) > 1e-9));
            while (open.Count > 0)
            {
                var run = new List<(double x, double y)>(open[open.Count - 1]);
                open.RemoveAt(open.Count - 1);
                bool grew = true;
                while (grew)
                {
                    grew = false;
                    var head = run[0]; var tail = run[run.Count - 1];
                    for (int i = open.Count - 1; i >= 0; i--)
                    {
                        var p = open[i];
                        if (Near(p[0], tail)) { run.Add(p[p.Length - 1]); open.RemoveAt(i); grew = true; }
                        else if (Near(p[p.Length - 1], tail)) { run.Add(p[0]); open.RemoveAt(i); grew = true; }
                        else if (Near(p[p.Length - 1], head)) { run.Insert(0, p[0]); open.RemoveAt(i); grew = true; }
                        else if (Near(p[0], head)) { run.Insert(0, p[p.Length - 1]); open.RemoveAt(i); grew = true; }
                        if (grew) break;
                    }
                }
                if (run.Count >= 2) runs.Add(run);
            }
            return runs;
        }

        private static bool Near((double x, double y) a, (double x, double y) b) => Math.Abs(a.x - b.x) < 1e-9 && Math.Abs(a.y - b.y) < 1e-9;

        internal static Polyline MakePolyline(List<(double x, double y)> pts, bool closed, double elevation)
        {
            var pl = new Polyline();
            for (int i = 0; i < pts.Count; i++) pl.AddVertexAt(i, new Point2d(pts[i].x, pts[i].y), 0, 0, 0);
            pl.Closed = closed;
            pl.Elevation = elevation;
            return pl;
        }

        /// <summary>등고선 객체의 높이 (폴리선 고도, 3D 폴리선·스플라인·선은 시작점 Z)</summary>
        internal static double? Elevation(Entity e)
        {
            switch (e)
            {
                case Polyline p: return p.Elevation;
                case Polyline2d p2: return p2.Elevation;
                case Curve c: return c.StartPoint.Z;
            }
            return null;
        }

        // ── 등고선 보간 ──────────────────────────────────────

        [CommandMethod("DAONCAD", "SVCI", CommandFlags.Modal)]
        public void InterpolateContours()
        {
            const string code = "SVCI";
            var s = SettingsStore.Load<InterpolateSettings>(code);
            if (SettingsDialog.Show(code, "등고선 보간", "두 등고선 사이에 간곡선을 보간해 그립니다.", s, new[] { new DialogAction("go", "실행") }) == null) return;
            int n = Math.Max(2, s.Divisions);

            do
            {
                var a = Acad.PickCurve("보간할 첫 번째 등고선 선택: ");
                if (a.IsNull) return;
                var b = Acad.PickCurve("보간할 두 번째 등고선 선택: ");
                if (b.IsNull) return;

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var ca = (Curve)tr.GetObject(a, OpenMode.ForRead);
                    var cb = (Curve)tr.GetObject(b, OpenMode.ForRead);
                    int samples = 400;
                    var pa = Resample(ca, samples);
                    var pb = Resample(cb, samples);
                    bool closed = ca.Closed && cb.Closed;
                    if (closed) AlignClosed(pa, pb);
                    else if (pa[0].DistanceTo(pb[0]) + pa[samples].DistanceTo(pb[samples]) > pa[0].DistanceTo(pb[samples]) + pa[samples].DistanceTo(pb[0])) pb.Reverse();

                    double za = Elevation(ca) ?? 0, zb = Elevation(cb) ?? 0;
                    Acad.EnsureLayer(tr, s.Layer, 30);
                    var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                    double len = Math.Max(ca.GetDistanceAtParameter(ca.EndParam), cb.GetDistanceAtParameter(cb.EndParam));
                    for (int k = 1; k < n; k++)
                    {
                        double t = (double)k / n;
                        var pts = pa.Zip(pb, (p, q) => (p.X + (q.X - p.X) * t, p.Y + (q.Y - p.Y) * t)).ToList();
                        if (closed) pts.RemoveAt(pts.Count - 1);
                        if (s.Simplify) pts = ContourBuilder.Simplify(pts, len / samples * 0.5 * s.SimplifyLevel, closed);
                        if (s.Smooth) pts = ContourBuilder.Smooth(pts, s.SmoothLevel, closed);
                        var pl = MakePolyline(pts, closed, s.InterpolateZ ? za + (zb - za) * t : 0);
                        pl.Layer = s.Layer;
                        TinCommands.Colorize(pl, s.Color);
                        space.AppendEntity(pl);
                        global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\n간곡선 {n - 1}개를 그렸습니다." + (s.InterpolateZ ? $" (Z {za:0.###} ~ {zb:0.###})" : ""));
                }
            } while (s.Repeat);
        }

        /// <summary>곡선 길이를 n 등분한 n+1 점 (Z는 0)</summary>
        private static List<Point3d> Resample(Curve c, int n)
        {
            double len = c.GetDistanceAtParameter(c.EndParam);
            var pts = new List<Point3d>(n + 1);
            for (int i = 0; i <= n; i++)
            {
                var p = c.GetPointAtDist(Math.Min(len, len * i / n));
                pts.Add(new Point3d(p.X, p.Y, 0));
            }
            return pts;
        }

        /// <summary>닫힌 두 선: 두 번째 선의 시작을 첫 선 시작에 가장 가까운 점으로 돌리고 방향을 맞춘다</summary>
        private static void AlignClosed(List<Point3d> pa, List<Point3d> pb)
        {
            int n = pb.Count - 1;
            var ring = pb.Take(n).ToList();
            int best = 0;
            for (int i = 1; i < n; i++) if (ring[i].DistanceTo(pa[0]) < ring[best].DistanceTo(pa[0])) best = i;
            var rot = ring.Skip(best).Concat(ring.Take(best)).ToList();
            var rev = new List<Point3d> { rot[0] };
            rev.AddRange(Enumerable.Range(1, n - 1).Select(i => rot[n - i]));
            double d1 = rot[n / 4].DistanceTo(pa[n / 4]), d2 = rev[n / 4].DistanceTo(pa[n / 4]);
            var use = d1 <= d2 ? rot : rev;
            pb.Clear();
            pb.AddRange(use);
            pb.Add(use[0]);
        }

        // ── 등고선 높이 문자 ─────────────────────────────────

        [CommandMethod("DAONCAD", "SVCT", CommandFlags.Modal)]
        public void ContourText()
        {
            const string code = "SVCT";
            var s = SettingsStore.Load<ContourTextSettings>(code);
            if (SettingsDialog.Show(code, "등고선 높이 문자 쓰기", "두 점으로 가로지른 등고선에 높이를 등고선 방향대로 씁니다. 낮은 쪽 → 높은 쪽으로 지정하세요.", s,
                    new[] { new DialogAction("go", "실행") }) == null) return;

            while (true)
            {
                var p1 = Acad.GetPoint("높이를 표기할 범위의 첫 점 지정 (낮은 쪽, 끝내려면 엔터): ");
                if (p1 == null) return;
                var p2 = Acad.GetPoint("두 번째 점 지정 (높은 쪽): ", p1);
                if (p2 == null) return;

                var fence = Acad.Ed.SelectFence(new Point3dCollection { p1.Value, p2.Value },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE,POLYLINE,SPLINE") }));
                if (fence.Status != PromptStatus.OK) { Acad.Write("\n가로지른 등고선이 없습니다."); continue; }

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, s.Layer, 7);
                    Acad.UseTextStyle(tr, s.TextStyle);
                    var dir = (p2.Value - p1.Value).GetNormal();
                    int n = 0;
                    foreach (var id in fence.Value.GetObjectIds())
                    {
                        var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
                        var z = Elevation(c);
                        if (z == null) continue;
                        if (s.ExcludeZero && z <= 0) continue;
                        if (s.OnlyEvery && s.Unit > 0 && Math.Abs(z.Value / s.Unit - Math.Round(z.Value / s.Unit)) > 1e-6) continue;

                        var pts = new Point3dCollection();
                        using (var ln = new Line(new Point3d(p1.Value.X, p1.Value.Y, z.Value), new Point3d(p2.Value.X, p2.Value.Y, z.Value)))
                            c.IntersectWith(ln, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero);
                        foreach (Point3d at in pts)
                        {
                            var tan = c.GetFirstDerivative(c.GetClosestPointTo(at, false));
                            double ang = Math.Atan2(tan.Y, tan.X);
                            // 글자 위쪽이 높은 쪽(두 번째 점 방향)을 보게
                            var up = new Vector3d(-Math.Sin(ang), Math.Cos(ang), 0);
                            if (up.DotProduct(dir) < 0) ang += Math.PI;
                            WriteLabel(tr, s, at, ang, Acad.Fmt(z.Value, s.Decimals));
                            n++;
                        }
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\n높이 문자 {n}개 표기");
                }
            }
        }

        private static void WriteLabel(Transaction tr, ContourTextSettings s, Point3d at, double ang, string text)
        {
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
            if (s.Mask)
            {
                var m = new MText
                {
                    Location = at,
                    Attachment = AttachmentPoint.MiddleCenter,
                    Rotation = ang,
                    TextHeight = s.TextHeight,
                    Contents = Math.Abs(s.WidthFactor - 1) > 1e-9 ? $"\\W{s.WidthFactor.ToString(CultureInfo.InvariantCulture)};{text}" : text,
                    Layer = s.Layer,
                };
                TinCommands.Colorize(m, s.Color);
                space.AppendEntity(m);
                global::DaonCad.Core.AnnotationFont.Register(tr, m, true);
                m.BackgroundFill = true;
                m.UseBackgroundColor = true;
                m.BackgroundScaleFactor = s.MaskScale;
            }
            else
            {
                var id = Acad.AddText(tr, at, s.TextHeight, text, s.Layer, ang, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                var t = (DBText)tr.GetObject(id, OpenMode.ForWrite);
                t.WidthFactor = s.WidthFactor;
                TinCommands.Colorize(t, s.Color);
            }
        }

        // ── 높이별 레이어 분리 ───────────────────────────────

        [CommandMethod("DAONCAD", "SVCL", CommandFlags.Modal)]
        public void ContourLayers()
        {
            const string code = "SVCL";
            var s = SettingsStore.Load<ContourLayerSettings>(code);
            if (SettingsDialog.Show(code, "등고선 높이별 레이어 분리", "선택한 등고선 중 기준 간격 높이의 선을 높이별 레이어로 옮깁니다 (해치 작업용).", s,
                    new[] { new DialogAction("go", "실행") }) == null) return;
            if (s.Interval <= 0) { Acad.Write("\n분리 높이 기준을 0보다 크게 입력하세요."); return; }

            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n등고선 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE,POLYLINE,SPLINE,LINE") }));
            if (sel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var byLevel = new SortedDictionary<double, List<ObjectId>>();
                foreach (var id in sel.Value.GetObjectIds())
                {
                    var z = Elevation((Entity)tr.GetObject(id, OpenMode.ForRead));
                    if (z == null) continue;
                    double k = z.Value / s.Interval;
                    if (Math.Abs(k - Math.Round(k)) > 1e-6) continue;
                    double level = Math.Round(z.Value, 6);
                    if (!byLevel.TryGetValue(level, out var l)) byLevel[level] = l = new List<ObjectId>();
                    l.Add(id);
                }

                var baseRgb = ParseRgb(s.BaseColor);
                int idx = 0, moved = 0;
                foreach (var kv in byLevel)
                {
                    string name = s.Prefix + kv.Key.ToString("0.###", CultureInfo.InvariantCulture);
                    var layerId = Acad.EnsureLayer(tr, name, 7);
                    if (s.Gradient && baseRgb.HasValue)
                    {
                        var ltr = (LayerTableRecord)tr.GetObject(layerId, OpenMode.ForWrite);
                        var (r, g, b) = Darken(baseRgb.Value, s.Step * idx);
                        ltr.Color = Color.FromRgb(r, g, b);
                    }
                    foreach (var id in kv.Value)
                    {
                        var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                        e.Layer = name;
                        moved++;
                    }
                    idx++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n등고선 {moved:N0}개를 높이별 레이어 {byLevel.Count}개로 분리했습니다.");
            }
        }

        private static (byte r, byte g, byte b)? ParseRgb(string s)
        {
            var p = (s ?? "").Split(',');
            if (p.Length != 3) return null;
            if (byte.TryParse(p[0].Trim(), out var r) && byte.TryParse(p[1].Trim(), out var g) && byte.TryParse(p[2].Trim(), out var b)) return (r, g, b);
            return null;
        }

        /// <summary>HSL 명도를 percent(%)만큼 낮춘 색</summary>
        internal static (byte, byte, byte) Darken((byte r, byte g, byte b) c, double percent)
        {
            double r = c.r / 255.0, g = c.g / 255.0, b = c.b / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double l = (max + min) / 2, h = 0, sat = 0, d = max - min;
            if (d > 1e-12)
            {
                sat = l > 0.5 ? d / (2 - max - min) : d / (max + min);
                if (max == r) h = (g - b) / d + (g < b ? 6 : 0);
                else if (max == g) h = (b - r) / d + 2;
                else h = (r - g) / d + 4;
                h /= 6;
            }
            l = Math.Max(0, l - percent / 100);
            double Hue(double p, double q, double t)
            {
                if (t < 0) t += 1; if (t > 1) t -= 1;
                if (t < 1.0 / 6) return p + (q - p) * 6 * t;
                if (t < 0.5) return q;
                if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
                return p;
            }
            double qq = l < 0.5 ? l * (1 + sat) : l + sat - l * sat, pp = 2 * l - qq;
            byte B(double v) => (byte)Math.Round(Math.Max(0, Math.Min(1, v)) * 255);
            return sat == 0 ? (B(l), B(l), B(l)) : (B(Hue(pp, qq, h + 1.0 / 3)), B(Hue(pp, qq, h)), B(Hue(pp, qq, h - 1.0 / 3)));
        }
    }
}

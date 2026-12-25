using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Co;

[assembly: CommandClass(typeof(DaonCad.General.Tx.TxWriteCommands))]

namespace DaonCad.General.Tx
{
    public enum LeaderKind
    {
        [Label("없음")] None,
        [Label("직선 — 도형 가운데를 향해")] Center,
        [Label("직선 — 도형 위·아래에 붙임")] Edge,
        [Label("꺾인 폴리선")] Poly,
    }

    public enum ArrowKind { [Label("없음")] None, [Label("화살표")] Arrow, [Label("점")] Dot }

    public enum PolyAnchor { [Label("도형 가운데")] Center, [Label("도형 위")] Top, [Label("도형 아래")] Bottom }

    public sealed class TxPolySettings
    {
        [Setting("시작 값", "번호")] public double Start { get; set; } = 1;
        [Setting("증분 값", "번호")] public double Step { get; set; } = 1;
        [Setting("자리 수 (0 채움, 1 = 안 함)", "번호")] public int Digits { get; set; } = 1;
        [Setting("소수 자리", "번호")] public int Decimals { get; set; }
        [Setting("머리말", "번호")] public string Prefix { get; set; } = "";
        [Setting("꼬리말", "번호")] public string Suffix { get; set; } = "";
        [Setting("숫자 없이 머리말·꼬리말만 쓰기", "번호")] public bool NoNumber { get; set; }
        [Setting("문자 높이", "문자", Pick = PickKind.TextHeight)] public double Height { get; set; } = 2.5;
        [Setting("문자 폭", "문자")] public double Width { get; set; } = 1;
        [Setting("문자 스타일", "문자", Pick = PickKind.TextStyle)] public string Style { get; set; } = "";
        [Setting("레이어 (빈칸 = 현재)", "문자", Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("전체 축척 (문자·도형 크기 ×)", "문자")] public double Scale { get; set; } = 1;
        [Setting("도형 모양", "도형", Column = 1)] public TxShape Shape { get; set; } = TxShape.Circle;
        [Setting("크기 자동 (문자 높이 따라)", "도형", Column = 1)] public bool AutoSize { get; set; } = true;
        [Setting("자동에 곱할 값", "도형", Column = 1)] public double AutoMul { get; set; } = 1;
        [Setting("고정 가로 (원·정다각형은 지름)", "도형", Column = 1)] public double FixedW { get; set; } = 6;
        [Setting("고정 세로 (늘어나는 도형)", "도형", Column = 1)] public double FixedH { get; set; } = 4;
        [Setting("고정 가로를 문자 길이에 맞춤", "도형", Column = 1)] public bool FitLength { get; set; } = true;
        [Setting("라운드 모서리 반지름", "도형", Column = 1)] public double Round { get; set; } = 1;
        [Setting("정육각형 90° 돌리기", "도형", Column = 1)] public bool Hex90 { get; set; }
        [Setting("타원을 폴리선으로", "도형", Column = 1)] public bool EllipsePoly { get; set; }
        [Setting("지시선", "지시선", Column = 1)] public LeaderKind Leader { get; set; } = LeaderKind.None;
        [Setting("지시선 시작 표시", "지시선", Column = 1)] public ArrowKind Arrow { get; set; } = ArrowKind.Arrow;
        [Setting("화살표·점 크기", "지시선", Column = 1)] public double ArrowSize { get; set; } = 1.5;
        [Setting("지정 점에 맞출 곳 (지시선 없을 때)", "위치")] public PolyAnchor Anchor { get; set; } = PolyAnchor.Center;
        [Setting("지정 점에서 띄우기 (+X, +Y에 도형 가운데)", "위치")] public bool UseOffset { get; set; }
        [Setting("띄우기 X", "위치")] public double OffX { get; set; }
        [Setting("띄우기 Y", "위치")] public double OffY { get; set; } = 5;
    }

    public enum ShapeSize { [Label("크기 자동")] Auto, [Label("문자에서 띄우기")] Offset, [Label("크기 고정")] Fixed }

    public enum ScaleFrom { [Label("입력 배수")] Value, [Label("도면 DIMSCALE")] DimScale, [Label("선택 문자 높이")] TextHeight }

    public sealed class TxBoxSettings
    {
        [Setting("도형 모양", "도형")] public TxShape Shape { get; set; } = TxShape.Rect;
        [Setting("크기", "도형", Radio = true)] public ShapeSize Size { get; set; } = ShapeSize.Offset;
        [Setting("문자에서 띄울 값 (문자 높이 1 기준)", "도형")] public double Offset { get; set; } = 0.3;
        [Setting("고정 가로 (원·정다각형은 지름)", "도형")] public double FixedW { get; set; } = 4;
        [Setting("고정 세로", "도형")] public double FixedH { get; set; } = 1.6;
        [Setting("라운드 모서리 반지름", "도형")] public double Round { get; set; } = 0.3;
        [Setting("정육각형 90° 돌리기", "도형")] public bool Hex90 { get; set; }
        [Setting("이중 선", "도형")] public bool Double { get; set; }
        [Setting("이중 선 간격", "도형")] public double DoubleGap { get; set; } = 0.2;
        [Setting("도형 너비 반올림", "도형")] public bool RoundWidth { get; set; }
        [Setting("반올림 소수 자리 (음수 = 10·100 단위)", "도형")] public int WidthDecimals { get; set; } = 1;
        [Setting("전체 축척", "축척", Column = 1, Radio = true)] public ScaleFrom ScaleMode { get; set; } = ScaleFrom.TextHeight;
        [Setting("입력 배수", "축척", Column = 1)] public double ScaleValue { get; set; } = 1;
        [Setting("선택 문자와 같은 레이어", "레이어·색", Column = 1)] public bool SameLayer { get; set; } = true;
        [Setting("지정 레이어", "레이어·색", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("색 (256 = 도면층별)", "레이어·색", Column = 1)] public int Color { get; set; } = 256;
        [Setting("타원을 폴리선으로", "기타", Column = 1)] public bool EllipsePoly { get; set; }
        [Setting("도형 안 가리기 (객체 가리기)", "기타", Column = 1)] public bool Wipeout { get; set; }
        [Setting("선 두께 (0 = 없음)", "기타", Column = 1)] public double LineWidth { get; set; }
    }

    public enum ListMode { [Label("선택 문자 복사하며 쓰기")] Copy, [Label("선택 문자 내용 고치기")] Edit }

    public sealed class TxListSettings
    {
        [Setting("방식", "방식", Radio = true)] public ListMode Mode { get; set; } = ListMode.Copy;
        [Setting("쓸 목록 번호 (0부터)", "목록")] public int ListNo { get; set; }
    }

    public enum MidDir { [Label("읽기 쉽게 자동 회전")] Readable, [Label("선 진행 방향대로")] Line }

    public enum MidMode { [Label("두 점 지정, 점 사이 중간에")] TwoPoints, [Label("점 없이 선 중간에")] Middle }

    public sealed class TxMidSettings
    {
        [Setting("선 위 문자", "문자")] public string Upper { get; set; } = "";
        [Setting("선 아래 문자", "문자")] public string Lower { get; set; } = "";
        [Setting("문자 높이", "문자", Pick = PickKind.TextHeight)] public double Height { get; set; } = 2.5;
        [Setting("문자 폭", "문자")] public double Width { get; set; } = 1;
        [Setting("문자 스타일", "문자", Pick = PickKind.TextStyle)] public string Style { get; set; } = "";
        [Setting("레이어 (빈칸 = 현재)", "문자", Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("문자 방향", "문자")] public MidDir Dir { get; set; } = MidDir.Readable;
        [Setting("선과 간격", "문자")] public double Gap { get; set; } = 0.5;
        [Setting("실행 방식", "방식", Column = 1, Radio = true)] public MidMode Mode { get; set; } = MidMode.TwoPoints;
        [Setting("폴리선은 정점 사이 중간마다", "방식", Column = 1)] public bool PerSegment { get; set; } = true;
    }

    public enum CurvePos { [Label("선택한 선 중간")] Middle, [Label("선 위 지정 점")] User }

    public sealed class TxCurveSettings
    {
        [Setting("내용", "문자")] public string Content { get; set; } = "";
        [Setting("문자 높이", "문자", Pick = PickKind.TextHeight)] public double Height { get; set; } = 2.5;
        [Setting("문자 폭", "문자")] public double Width { get; set; } = 1;
        [Setting("기울기 (도)", "문자")] public double Oblique { get; set; }
        [Setting("문자 스타일", "문자", Pick = PickKind.TextStyle)] public string Style { get; set; } = "";
        [Setting("레이어 (빈칸 = 현재)", "문자", Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("글자 사이 간격", "배치", Column = 1)] public double Gap { get; set; } = 0.3;
        [Setting("선과 띄우기", "배치", Column = 1)] public double Offset { get; set; } = 0.5;
        [Setting("삽입 위치", "배치", Column = 1, Radio = true)] public CurvePos Pos { get; set; } = CurvePos.Middle;
        [Setting("끝나면 글자들을 그룹으로", "배치", Column = 1)] public bool Group { get; set; } = true;
    }

    /// <summary>
    /// 문자 › 작성: 다각형 번호 문자(TXPOLY), 문자 박스(TXBOX), 목록 순서대로 쓰기(TXLIST), 선 중간 문자(TXMID), 곡선 따라 문자(TXCURVE)
    /// </summary>
    public sealed class TxWriteCommands
    {
        private static readonly TypedValue[] CurveFilter = { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE,ARC,CIRCLE,ELLIPSE,SPLINE") };

        // ── TXPOLY 다각형 번호 문자 ─────────────────────────────────────

        private static string ShowPoly(string run) =>
            SettingsDialog.Show("TXPOLY", "다각형 문자 쓰기", "지정하는 점마다 번호(시작 값 + 증분)를 도형 안에 씁니다. 지시선·화살표를 함께 그릴 수 있습니다.",
                SettingsStore.Load<TxPolySettings>("TXPOLY"), new[] { new DialogAction("run", run) });

        [CommandMethod("DAONCAD", "TXPOLY", CommandFlags.Modal)]
        public void PolyText()
        {
            if (ShowPoly("그리기") == null) return;
            int k = 0;
            while (true)
            {
                var s = SettingsStore.Load<TxPolySettings>("TXPOLY");
                if (s.NoNumber && string.IsNullOrEmpty(s.Prefix) && string.IsNullOrEmpty(s.Suffix)) { Acad.Write("\n머리말이나 꼬리말을 넣어야 합니다."); return; }
                var label = TxGeom.Numbered(s.Start, s.Step, k, s.Digits, s.Decimals, s.Prefix, s.Suffix, s.NoNumber);
                var o = new PromptPointOptions($"\n'{label}' {(s.Leader == LeaderKind.None ? "놓을 점" : "지시선 시작점")} 지정 [시작 값(N)/설정 변경(S)] <끝>: ")
                    { AllowNone = true, AppendKeywordsToMessage = false };
                o.Keywords.Add("N");
                o.Keywords.Add("S");
                var r = Acad.Ed.GetPoint(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    if (r.StringResult == "S") ShowPoly("확인");
                    else
                    {
                        var v = Acad.GetDouble("시작 값", s.Start + s.Step * k);
                        if (v != null) { s.Start = v.Value; SettingsStore.Save("TXPOLY", s); k = 0; }
                    }
                    continue;
                }
                if (r.Status != PromptStatus.OK) break;
                var ucs = Acad.Ed.CurrentUserCoordinateSystem;
                var pts = new List<Point3d> { r.Value.TransformBy(ucs) };
                if (s.Leader != LeaderKind.None)
                {
                    var last = r.Value;
                    while (true)
                    {
                        bool more = s.Leader == LeaderKind.Poly && pts.Count >= 2;
                        var q = new PromptPointOptions(more ? "\n다음 점 <도형 위치로 끝>: " : "\n도형 위치 지정: ") { BasePoint = last, UseBasePoint = true, AllowNone = more };
                        var qr = Acad.Ed.GetPoint(q);
                        if (qr.Status != PromptStatus.OK) break;
                        last = qr.Value;
                        pts.Add(qr.Value.TransformBy(ucs));
                        if (s.Leader != LeaderKind.Poly) break;
                    }
                    if (pts.Count < 2) break;
                }
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    DrawPoly(tr, s, label, pts);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                k++;
            }
        }

        /// <summary>도형 크기 (가로 반, 세로 반). tw = 문자 폭, h = 문자 높이 (축척 적용됨).</summary>
        internal static (double a, double b) PolySize(TxPolySettings s, double tw, double h)
        {
            double sc = s.Scale > 0 ? s.Scale : 1;
            bool st = TxGeom.Stretches(s.Shape);
            if (s.AutoSize)
            {
                double m = s.AutoMul > 0 ? s.AutoMul : 1;
                if (!st) { var (a0, b0) = TxGeom.Around(s.Shape, h * 0.6, h * 0.5, h * 0.25); return (a0 * m, b0 * m); }
                return TxGeom.Around(s.Shape, Math.Max(tw / 2, h * 0.6), h * 0.5, h * 0.3 * m);
            }
            if (!st) return (s.FixedW / 2 * sc, s.FixedW / 2 * sc);
            double b = s.FixedH / 2 * sc, a = s.FixedW / 2 * sc;
            if (s.FitLength) a = Math.Max(a, TxGeom.Around(s.Shape, tw / 2, b * 0.5, b * 0.3).a);
            return (a, b);
        }

        private static void DrawPoly(Transaction tr, TxPolySettings s, string label, List<Point3d> pts)
        {
            double sc = s.Scale > 0 ? s.Scale : 1, h = s.Height * sc;
            var cd = new CoordDraw(tr);
            var at = pts[pts.Count - 1];
            var t = cd.Text(label, at, h, s.Width, s.Style, s.Layer);
            var (a, b) = PolySize(s, TxCore.Width(t), h);
            var c = at;
            if (pts.Count == 1)
            {
                if (s.UseOffset) c = at + new Vector3d(s.OffX * sc, s.OffY * sc, 0);
                else if (s.Anchor == PolyAnchor.Top) c = at - Vector3d.YAxis * b;
                else if (s.Anchor == PolyAnchor.Bottom) c = at + Vector3d.YAxis * b;
            }
            else if (s.Leader == LeaderKind.Edge) c = at + Vector3d.YAxis * (pts[pts.Count - 2].Y > at.Y ? -b : b);
            if (c != at) { t.AlignmentPoint = c; t.AdjustAlignment(Acad.Db); }
            var made = new List<ObjectId> { t.ObjectId };
            var shape = TxDraw.Shape(tr, s.Shape, new TxBox(c, 0, 0, 0), a, b, s.Round * sc, s.Hex90, s.EllipsePoly, s.Layer);
            made.AddRange(shape);
            if (pts.Count >= 2)
            {
                var line = pts.ToList();
                if (s.Leader == LeaderKind.Center || s.Leader == LeaderKind.Poly)
                    line[line.Count - 1] = Boundary(tr, shape, line[line.Count - 2], c);
                Entity le;
                if (line.Count == 2) le = new Line(line[0], line[1]);
                else
                {
                    var pl = new Polyline();
                    for (int i = 0; i < line.Count; i++) pl.AddVertexAt(i, new Point2d(line[i].X, line[i].Y), 0, 0, 0);
                    pl.Elevation = line[0].Z;
                    le = pl;
                }
                made.Add(cd.Add(le, s.Layer));
                double size = s.ArrowSize * sc;
                if (s.Arrow == ArrowKind.Arrow) { cd.Arrow(line[0], line[1] - line[0], size, s.Layer); made.Add(cd.Made.Last()); }
                else if (s.Arrow == ArrowKind.Dot) made.Add(cd.Add(Dot(line[0], size), s.Layer));
            }
            TxDraw.Group(tr, made, "다온CAD 다각형 문자");
        }

        /// <summary>from → c 직선이 도형 외곽과 만나는 점 (from에 가까운 것). 도형이 없으면 c.</summary>
        private static Point3d Boundary(Transaction tr, List<ObjectId> shape, Point3d from, Point3d c)
        {
            if (shape.Count == 0) return c;
            var pts = new Point3dCollection();
            using (var l = new Line(from, c))
                ((Entity)tr.GetObject(shape[0], OpenMode.ForRead)).IntersectWith(l, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero);
            return pts.Count == 0 ? c : pts.Cast<Point3d>().OrderBy(p => p.DistanceTo(from)).First();
        }

        /// <summary>속이 찬 점 (도넛)</summary>
        internal static Polyline Dot(Point3d c, double size)
        {
            var pl = new Polyline();
            double r = size / 4;
            pl.AddVertexAt(0, new Point2d(c.X - r, c.Y), 1, 0, 0);
            pl.AddVertexAt(1, new Point2d(c.X + r, c.Y), 1, 0, 0);
            pl.Closed = true;
            pl.ConstantWidth = size / 2;
            pl.Elevation = c.Z;
            return pl;
        }

        // ── TXBOX 문자 박스 ───────────────────────────────────────────

        private static void ShowBox() =>
            SettingsDialog.Show("TXBOX", "문자 박스 그리기", "선택한 문자마다 도형(사각형·원·타원·마름모·라운드 사각 …)을 그립니다.",
                SettingsStore.Load<TxBoxSettings>("TXBOX"), new[] { new DialogAction("ok", "확인") });

        [CommandMethod("DAONCAD", "TXBOX", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void TextBox()
        {
            ObjectId[] ids;
            var implied = Acad.Ed.SelectImplied();
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else
                while (true)
                {
                    var kw = TxCore.Select("도형을 그릴 문자 선택", false, out ids);
                    if (kw == "S") { ShowBox(); continue; }
                    if (ids == null) return;
                    break;
                }
            var s = SettingsStore.Load<TxBoxSettings>("TXBOX");
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var box = TxDraw.Box(e);
                    if (box == null) continue;
                    double k = s.ScaleMode == ScaleFrom.DimScale ? (Acad.Db.Dimscale > 0 ? Acad.Db.Dimscale : 1) : s.ScaleMode == ScaleFrom.TextHeight ? TxCore.Height(e) : s.ScaleValue;
                    var (a, b) = BoxSize(s, box.Value, k);
                    string layer = s.SameLayer ? e.Layer : s.Layer;
                    var color = TxDraw.Aci(s.Color);
                    var made = TxDraw.Shape(tr, s.Shape, box.Value, a, b, s.Round * k, s.Hex90, s.EllipsePoly, layer, color, s.LineWidth);
                    if (s.Double)
                    {
                        double g = s.Size == ShapeSize.Auto ? s.DoubleGap : s.DoubleGap * k;
                        made.AddRange(TxDraw.Shape(tr, s.Shape, box.Value, a + g, b + g, s.Round * k + g, s.Hex90, s.EllipsePoly, layer, color, s.LineWidth));
                    }
                    if (s.Wipeout && made.Count > 0)
                    {
                        var w = TxDraw.Wipe(tr, Polygon(s.Shape, box.Value, a, b, s.Round * k, s.Hex90), layer);
                        if (!w.IsNull) { TxDraw.Below(tr, new[] { w }, id); made.Add(w); }
                    }
                    if (made.Count > 0) n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개에 도형을 그렸습니다.");
        }

        /// <summary>TXBOX 도형 크기 (k = 전체 축척)</summary>
        internal static (double a, double b) BoxSize(TxBoxSettings s, TxBox box, double k)
        {
            double a, b;
            if (s.Size == ShapeSize.Fixed)
            {
                a = s.FixedW / 2 * k;
                b = TxGeom.Stretches(s.Shape) ? s.FixedH / 2 * k : a;
                return (a, b);
            }
            double o = s.Size == ShapeSize.Auto ? box.Hh * 0.5 : s.Offset * k;
            (a, b) = TxGeom.Around(s.Shape, box.Hw, box.Hh, o);
            if (s.RoundWidth && TxGeom.Stretches(s.Shape))
            {
                double w = TxMath.RoundTo(a * 2, s.WidthDecimals, RoundMode.Round);
                if (w > 0) a = w / 2;
            }
            return (a, b);
        }

        /// <summary>가리기용 다각형 (원·타원은 잘게 나눈 점)</summary>
        internal static List<Point3d> Polygon(TxShape shape, TxBox at, double a, double b, double r, bool hex90)
        {
            var v = shape == TxShape.Circle ? TxGeom.Outline(TxShape.Ellipse, a, a, 0, false, true)
                : shape == TxShape.Ellipse ? TxGeom.Outline(TxShape.Ellipse, a, b, 0, false, true)
                : TxGeom.Outline(shape == TxShape.RoundHalf || shape == TxShape.RoundRadius ? TxShape.Rect : shape, a, b, r, hex90);
            return v?.Select(p => at.At(p.X, p.Y)).ToList() ?? new List<Point3d>();
        }

        // ── TXLIST 목록 순서대로 쓰기 ───────────────────────────────────

        private static string ListFile => Path.Combine(SettingsStore.Folder, "TXLIST_목록.txt");

        internal static List<List<string>> LoadLists()
        {
            try
            {
                return File.Exists(ListFile) ? File.ReadAllLines(ListFile).Select(TxGeom.SplitList).Where(l => l.Count > 0).ToList() : new List<List<string>>();
            }
            catch (IOException) { return new List<List<string>>(); }
        }

        private static void SaveLists(List<List<string>> lists)
        {
            Directory.CreateDirectory(SettingsStore.Folder);
            File.WriteAllLines(ListFile, lists.Select(l => string.Join(",", l)));
        }

        /// <summary>목록 하나 새로 넣기 (쉼표 구분). 넣었으면 그 번호.</summary>
        private static int AddList(List<List<string>> lists)
        {
            var v = Acad.GetString("순서대로 쓸 내용 (쉼표로 구분, 예: 25A,32A,40A)", true);
            var l = TxGeom.SplitList(v);
            if (l.Count == 0) return -1;
            lists.Add(l);
            SaveLists(lists);
            return lists.Count - 1;
        }

        [CommandMethod("DAONCAD", "TXLIST", CommandFlags.Modal)]
        public void ListOrder()
        {
            var s = SettingsStore.Load<TxListSettings>("TXLIST");
            var lists = LoadLists();
            if (lists.Count == 0)
            {
                Acad.Write("\n저장된 목록이 없습니다.");
                int added = AddList(lists);
                if (added < 0) return;
                s.ListNo = added;
                SettingsStore.Save("TXLIST", s);
            }
            if (s.ListNo < 0 || s.ListNo >= lists.Count) s.ListNo = 0;
            var list = lists[s.ListNo];
            Acad.Write($"\n목록 {s.ListNo}: {string.Join(", ", list)}");
            int idx = 0;
            ObjectId src = ObjectId.Null;

            // 공통 키워드: 목록 번호(E)·목록 추가(N)·방식(M)
            bool Common(string kw)
            {
                if (kw == "E")
                {
                    int i = ListPicker.ChooseOne("쓸 목록 고르기", lists.Select((l, j) => $"{j}: {string.Join(", ", l)}").ToList());
                    if (i >= 0) { s.ListNo = i; list = lists[i]; idx = 0; }
                }
                else if (kw == "N")
                {
                    int i = AddList(lists);
                    if (i >= 0) { s.ListNo = i; list = lists[i]; idx = 0; }
                }
                else if (kw == "M") s.Mode = s.Mode == ListMode.Copy ? ListMode.Edit : ListMode.Copy;
                else if (kw == "A") idx = (idx - 1 + list.Count) % list.Count;
                else if (kw == "D") idx = (idx + 1) % list.Count;
                else if (kw == "Z") idx = 0;
                else return false;
                SettingsStore.Save("TXLIST", s);
                return true;
            }

            while (true)
            {
                if (s.Mode == ListMode.Edit)
                {
                    var o = new PromptEntityOptions($"\n'{list[idx]}' 넣을 문자 선택 [목록 번호(E)/목록 추가(N)/방식 바꾸기(M)/이전(A)/처음(Z)/다음(D)] <끝>: ")
                        { AllowNone = true, AppendKeywordsToMessage = false };
                    foreach (var k in new[] { "E", "N", "M", "A", "Z", "D" }) o.Keywords.Add(k);
                    var r = Acad.Ed.GetEntity(o);
                    if (r.Status == PromptStatus.Keyword) { Common(r.StringResult); continue; }
                    if (r.Status != PromptStatus.OK) return;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        var e = (Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                        if (TxCore.Get(e) == null) { Acad.Write("\n문자가 아닙니다."); continue; }
                        TxCore.Set(e, list[idx]);
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
                    idx = (idx + 1) % list.Count;
                    continue;
                }

                // 복사 방식: 원본 문자 → 기준점 → 삽입점마다
                if (src.IsNull)
                {
                    var o = new PromptEntityOptions("\n순서대로 쓸 문자 하나 선택 [목록 번호(E)/목록 추가(N)/방식 바꾸기(M)]: ") { AppendKeywordsToMessage = false };
                    foreach (var k in new[] { "E", "N", "M" }) o.Keywords.Add(k);
                    var r = Acad.Ed.GetEntity(o);
                    if (r.Status == PromptStatus.Keyword) { Common(r.StringResult); continue; }
                    if (r.Status != PromptStatus.OK) return;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        var t = TxCore.Get((Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead));
                        if (t == null) { Acad.Write("\n문자가 아닙니다."); continue; }
                        idx = TxGeom.NextAfter(list, t);
                    }
                    src = r.ObjectId;
                }
                var bp = Acad.Ed.GetPoint(new PromptPointOptions("\n복사 기준점: "));
                if (bp.Status != PromptStatus.OK) return;
                while (true)
                {
                    var o = new PromptPointOptions($"\n'{list[idx]}' 삽입점 지정 [이전(A)/처음(Z)/다음(D)] <끝>: ") { BasePoint = bp.Value, UseBasePoint = true, AllowNone = true, AppendKeywordsToMessage = false };
                    foreach (var k in new[] { "A", "Z", "D" }) o.Keywords.Add(k);
                    var r = Acad.Ed.GetPoint(o);
                    if (r.Status == PromptStatus.Keyword) { Common(r.StringResult); continue; }
                    if (r.Status != PromptStatus.OK) return;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        var e = (Entity)tr.GetObject(src, OpenMode.ForRead);
                        var u = Acad.Ed.CurrentUserCoordinateSystem;
                        TxCore.CopyLike(tr, e, list[idx], TxCore.Anchor(e) + (r.Value.TransformBy(u) - bp.Value.TransformBy(u)));
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
                    idx = (idx + 1) % list.Count;
                }
            }
        }

        // ── TXMID 두 점 사이·선 중간 문자 ───────────────────────────────

        private static string ShowMid(string run) =>
            SettingsDialog.Show("TXMID", "선 중간 문자 쓰기", "선 위 두 점 사이 중간 또는 선(폴리선은 정점 사이) 중간에 선 위·아래 문자를 씁니다.",
                SettingsStore.Load<TxMidSettings>("TXMID"), new[] { new DialogAction("run", run) });

        [CommandMethod("DAONCAD", "TXMID", CommandFlags.Modal)]
        public void MidText()
        {
            if (ShowMid("실행") == null) return;
            var s = SettingsStore.Load<TxMidSettings>("TXMID");
            if (string.IsNullOrEmpty(s.Upper) && string.IsNullOrEmpty(s.Lower)) { Acad.Write("\n선 위나 아래 문자를 넣어야 합니다."); return; }
            int n = 0;
            if (s.Mode == MidMode.Middle)
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n선 중간에 문자 쓸 선들 선택: " }, new SelectionFilter(CurveFilter));
                if (r.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var id in r.Value.GetObjectIds())
                    {
                        var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
                        foreach (var d in TxGeom.Stations(TxDraw.Length(c), TxCount.Middle, 0, s.PerSegment ? TxDraw.VertexDist(c) : null))
                        {
                            var (p, ang) = TxDraw.At(c, d);
                            MidWrite(tr, s, p, ang);
                            n++;
                        }
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Write($"\n{n}곳에 썼습니다.");
                return;
            }
            var curve = Acad.PickCurve("문자 표기할 선 선택: ");
            if (curve.IsNull) return;
            var ucs = Acad.Ed.CurrentUserCoordinateSystem;
            while (true)
            {
                var o = new PromptPointOptions("\n선 위 첫 번째 점 [새 선 선택(N)] <끝>: ") { AllowNone = true, AppendKeywordsToMessage = false };
                o.Keywords.Add("N");
                var r = Acad.Ed.GetPoint(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    var c2 = Acad.PickCurve("새 선 선택: ");
                    if (!c2.IsNull) curve = c2;
                    continue;
                }
                if (r.Status != PromptStatus.OK) break;
                var r2 = Acad.Ed.GetPoint(new PromptPointOptions("\n선 위 두 번째 점: ") { BasePoint = r.Value, UseBasePoint = true });
                if (r2.Status != PromptStatus.OK) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var c = (Curve)tr.GetObject(curve, OpenMode.ForRead);
                    double d = (TxDraw.DistOf(c, r.Value.TransformBy(ucs)) + TxDraw.DistOf(c, r2.Value.TransformBy(ucs))) / 2;
                    var (p, ang) = TxDraw.At(c, d);
                    MidWrite(tr, s, p, ang);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                n++;
            }
            Acad.Write($"\n{n}곳에 썼습니다.");
        }

        private static void MidWrite(Transaction tr, TxMidSettings s, Point3d p, double ang)
        {
            double a = s.Dir == MidDir.Readable ? TxGeom.Readable(ang) : TxGeom.Norm(ang);
            var nrm = new Vector3d(-Math.Sin(a), Math.Cos(a), 0);
            var cd = new CoordDraw(tr);
            if (!string.IsNullOrEmpty(s.Upper))
                cd.Text(s.Upper, p + nrm * s.Gap, s.Height, s.Width, s.Style, s.Layer, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom, a);
            if (!string.IsNullOrEmpty(s.Lower))
                cd.Text(s.Lower, p - nrm * s.Gap, s.Height, s.Width, s.Style, s.Layer, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop, a);
        }

        // ── TXCURVE 곡선 따라 문자 ─────────────────────────────────────

        private static string ShowCurve(string run) =>
            SettingsDialog.Show("TXCURVE", "곡선 따라 문자 쓰기", "선·폴리선·호·스플라인 모양을 따라 한 글자씩 놓습니다. 놓은 뒤 방향·반대쪽·높이·간격을 바꿀 수 있습니다.",
                SettingsStore.Load<TxCurveSettings>("TXCURVE"), new[] { new DialogAction("run", run) });

        [CommandMethod("DAONCAD", "TXCURVE", CommandFlags.Modal)]
        public void CurveText()
        {
            if (ShowCurve("선 선택") == null) return;
            var s = SettingsStore.Load<TxCurveSettings>("TXCURVE");
            if (string.IsNullOrEmpty(s.Content))
            {
                s.Content = Acad.GetString("곡선 따라 쓸 내용", true);
                if (string.IsNullOrEmpty(s.Content)) return;
                SettingsStore.Save("TXCURVE", s);
            }
            while (true)
            {
                var curve = Acad.PickCurve("문자를 따라 쓸 선 선택 <끝>: ", true);
                if (curve.IsNull) return;
                double center;
                bool reverse;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var c = (Curve)tr.GetObject(curve, OpenMode.ForRead);
                    center = TxDraw.Length(c) / 2;
                    if (s.Pos == CurvePos.User)
                    {
                        var p = Acad.GetPoint("선 위 문자 가운데 위치");
                        if (p == null) return;
                        center = TxDraw.DistOf(c, p.Value);
                    }
                    var (_, ang) = TxDraw.At(c, center);
                    reverse = Math.Abs(TxGeom.Readable(ang) - TxGeom.Norm(ang)) > 1e-9;
                }
                int side = 1;
                List<ObjectId> made = null;
                while (true)
                {
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        if (made != null) foreach (var id in made) if (!id.IsErased) tr.GetObject(id, OpenMode.ForWrite).Erase();
                        made = CurvePlace(tr, (Curve)tr.GetObject(curve, OpenMode.ForRead), s, center, reverse, side);
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
                    var k = Acad.AskKeyword("[방향 뒤집기(F)/선 반대쪽(O)/높이(H)/간격(G)/띄우기(D)] <끝>: ", new[] { "F", "O", "H", "G", "D" }, null);
                    if (k == null) break;
                    if (k == "F") reverse = !reverse;
                    else if (k == "O") side = -side;
                    else
                    {
                        var v = Acad.GetDouble(k == "H" ? "문자 높이" : k == "G" ? "글자 사이 간격" : "선과 띄우기", k == "H" ? s.Height : k == "G" ? s.Gap : s.Offset, k != "H");
                        if (v == null) continue;
                        if (k == "H" && v.Value > 0) s.Height = v.Value; else if (k == "G") s.Gap = v.Value; else if (k == "D") s.Offset = v.Value;
                        SettingsStore.Save("TXCURVE", s);
                    }
                }
                if (s.Group && made != null)
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        TxDraw.Group(tr, made, "다온CAD 곡선 문자");
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
            }
        }

        /// <summary>글자들을 곡선 따라 놓는다. side = 1 선 위, -1 선 아래.</summary>
        internal static List<ObjectId> CurvePlace(Transaction tr, Curve c, TxCurveSettings s, double center, bool reverse, int side)
        {
            var cd = new CoordDraw(tr);
            double h = s.Height > 0 ? s.Height : 2.5;
            var texts = new List<DBText>();
            var widths = new List<double>();
            foreach (var ch in s.Content.Where(x => x != '\r' && x != '\n'))
            {
                var t = cd.Text(ch.ToString(), Point3d.Origin, h, s.Width, s.Style, s.Layer, TextHorizontalMode.TextCenter, TextVerticalMode.TextBase);
                t.Oblique = s.Oblique * Math.PI / 180;
                texts.Add(t);
                double w = char.IsWhiteSpace(ch) ? h * 0.5 * (s.Width > 0 ? s.Width : 1) : TxCore.Width(t);
                widths.Add(w > 0 ? w : h * 0.7);
            }
            double len = TxDraw.Length(c);
            var ds = TxGeom.Spread(widths, s.Gap, 0);
            for (int i = 0; i < texts.Count; i++)
            {
                double d = center + (reverse ? -ds[i] : ds[i]);
                var (p, ang) = TxDraw.At(c, Math.Max(0, Math.Min(len, d)));
                // 열린 선 끝을 넘어가면 접선 방향으로 늘린다
                if (!c.Closed && (d < 0 || d > len)) p += new Vector3d(Math.Cos(ang), Math.Sin(ang), 0) * (d < 0 ? d : d - len);
                if (reverse) ang += Math.PI;
                var nrm = new Vector3d(-Math.Sin(ang), Math.Cos(ang), 0);
                var at = p + nrm * (side > 0 ? s.Offset : -(s.Offset + h));
                texts[i].Rotation = ang;
                texts[i].AlignmentPoint = at;
                texts[i].AdjustAlignment(Acad.Db);
            }
            return cd.Made.ToList();
        }
    }
}

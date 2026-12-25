using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Civil.Section;
using DaonCad.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace DaonCad.Civil.Alignment
{
    /// <summary>측점 문자 위치 (선형 진행 방향 기준)</summary>
    public enum StaTextPos
    {
        [Label("① 선형 방향 좌")] AlongLeft,
        [Label("② 선형 방향 우")] AlongRight,
        [Label("③ 수직 좌")] PerpLeft,
        [Label("④ 수직 좌 반대")] PerpLeftRev,
        [Label("⑤ 수직 우")] PerpRight,
        [Label("⑥ 수직 우 반대")] PerpRightRev,
        [Label("⑦ 수직 중간 측점 앞")] MidAhead,
        [Label("⑧ 수직 중간 측점 뒤")] MidBehind,
        [Label("⑨ 지정 점에 수평")] Horizontal,
    }

    /// <summary>측점 문자를 쓰는 명령의 공통 설정 (측점 구분·간격·시작·소수·머리말·형식)</summary>
    public class StaFormatSettings
    {
        [Setting("측점 구분", "측점", Radio = true)]
        public StationKind Kind { get; set; } = StationKind.Sta;

        [Setting("NO 측점 간격 (m)", "측점", EnableIf = "Kind=No")]
        public double NoInterval { get; set; } = 20;

        [Setting("선형 시작 거리", "측점", Tip = "첫 측점 체인 값. 숫자 또는 0+000 (Broken Chain, 분리 구간 등)")]
        public string StartDistance { get; set; } = "0";

        [Setting("측점 소수 자리", "측점")]
        public int Decimals { get; set; } = 0;

        [Setting("머리말", "측점", Tip = "예: STA. → STA.0+020 (NO 측점은 보통 'NO ')")]
        public string Prefix { get; set; } = "";

        [Setting("측점 0+000 형식 유지", "측점", EnableIf = "Kind=Sta", Tip = "해제하면 0+20")]
        public bool KeepZeros { get; set; } = true;

        [Setting("1km 단위만 km 숫자 표기", "측점", EnableIf = "Kind=Sta", Tip = "1+000, 100, 200 … 2+000")]
        public bool KmOnly { get; set; }

        [Setting("정체인 뒤 +0 버림", "측점", EnableIf = "Kind=No", Tip = "NO 0+0 → NO 0")]
        public bool DropPlusZero { get; set; } = true;

        [Setting("선형 시작 도면 지정", "측점", Tip = "시작 측점을 모를 때: 실행 중 측점을 아는 점을 지정하고 그 측점을 입력")]
        public bool StartByPick { get; set; }

        public double Start() => Station.Parse(StartDistance, Kind, NoInterval) ?? 0;

        public string Text(double sta, int? decimals = null) =>
            AlignMath.StaText(sta, Kind, NoInterval, decimals ?? Decimals, Prefix, KeepZeros, KmOnly, DropPlusZero);

        /// <summary>엑셀·명령창용 (머리말·km 생략 없이)</summary>
        public string Plain(double sta, int decimals = 3) => AlignMath.StaText(sta, Kind, NoInterval, decimals, "", true, false, false);
    }

    /// <summary>평면 선형 하나 (진행 방향·시작 거리 포함)</summary>
    public sealed class Align
    {
        public Curve C { get; }
        public double Start { get; }
        public bool Reversed { get; }
        public double Length { get; }
        public ObjectId Id { get; }

        public Align(Curve c, ObjectId id, double start, bool reversed)
        {
            C = c; Id = id; Start = start; Reversed = reversed;
            Length = c.GetDistanceAtParameter(c.EndParam);
        }

        /// <summary>선형 선택 — 고른 위치가 끝점 쪽이면 거꾸로 (선택 부분이 시점)</summary>
        public static Align Pick(Transaction tr, string msg, double start, bool pickedSideIsStart = true)
        {
            var (id, rev) = ProfileExtractCommand.PickAlignment(msg);
            if (id.IsNull) return null;
            var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
            return new Align(c, id, start, pickedSideIsStart && rev);
        }

        /// <summary>
        /// → (선형 시작 '도면 지정'이면) 측점을 아는 점 지정 + 그 점의 누가 거리·측점 입력으로 시작 거리 계산
        /// </summary>
        public static Align PickConfirm(Transaction tr, string msg, StaFormatSettings f, bool pickedSideIsStart = true)
        {
            var a = Pick(tr, msg, f.Start(), pickedSideIsStart);
            if (a == null) return null;
            try
            {
                var p = a.At(a.Start); var d = a.Dir(a.Start);
                double len = Math.Max(1, a.Length * 0.05);
                var tip = p + d * len;
                Acad.Ed.DrawVector(p, tip, 1, true);
                Acad.Ed.DrawVector(tip, tip + d.RotateBy(Math.PI * 5 / 6, Vector3d.ZAxis) * len * 0.3, 1, true);
                Acad.Ed.DrawVector(tip, tip + d.RotateBy(-Math.PI * 5 / 6, Vector3d.ZAxis) * len * 0.3, 1, true);
            }
            catch (Exception) { }
            var ok = Acad.AskYesNo("선형 진행 방향이 맞습니까?", true);
            if (ok == null) return null;
            if (ok == false) a = new Align(a.C, a.Id, a.Start, !a.Reversed);
            return ApplyStart(a, f);
        }

        public static Align ApplyStart(Align a, StaFormatSettings f)
        {
            if (!f.StartByPick) return a;
            var kp = Acad.GetPoint("측점을 알고 있는 선형 위 점 지정: ");
            if (kp == null) return null;
            double along = a.StaOf(kp.Value) - a.Start;
            var t = Acad.GetString("지정한 점의 누가 거리 또는 측점 입력 (예 1000, 1+000): ");
            var v = t == null ? null : Station.Parse(t, f.Kind, f.NoInterval);
            if (v == null) { Acad.Write("\n거리·측점을 읽지 못했습니다."); return null; }
            return new Align(a.C, a.Id, AlignMath.StartFromKnown(v.Value, along), a.Reversed);
        }

        public double End => Start + Length;

        private double D(double sta)
        {
            double d = Math.Max(0, Math.Min(Length, sta - Start));
            return Reversed ? Length - d : d;
        }

        public Point3d At(double sta) => Flat(C.GetPointAtDist(D(sta)));

        public Vector3d Dir(double sta)
        {
            var p = C.GetPointAtDist(D(sta));
            var v = C.GetFirstDerivative(C.GetParameterAtPoint(p));
            v = new Vector3d(v.X, v.Y, 0);
            if (v.Length < 1e-12) v = Vector3d.XAxis;
            v = v.GetNormal();
            return Reversed ? -v : v;
        }

        public Vector3d Left(double sta) => Dir(sta).RotateBy(Math.PI / 2, Vector3d.ZAxis);

        /// <summary>점에서 선형에 내린 수선의 측점 (연장 없음)</summary>
        public double StaOf(Point3d p)
        {
            var q = C.GetClosestPointTo(new Point3d(p.X, p.Y, C.StartPoint.Z), Vector3d.ZAxis, false);
            double d = C.GetDistAtPoint(q);
            return Start + (Reversed ? Length - d : d);
        }

        /// <summary>선형에서 점까지 거리 (+ 왼쪽, − 오른쪽)</summary>
        public double Offset(Point3d p)
        {
            double s = StaOf(p);
            var q = At(s);
            var v = new Vector3d(p.X - q.X, p.Y - q.Y, 0);
            return v.DotProduct(Left(s));
        }

        public bool Contains(double sta) => sta >= Start - 1e-6 && sta <= End + 1e-6;

        /// <summary>다른 곡선과의 교차점 측점들</summary>
        public List<double> Crossings(Curve other)
        {
            var pts = new Point3dCollection();
            try { C.IntersectWith(other, Intersect.OnBothOperands, new Plane(), pts, IntPtr.Zero, IntPtr.Zero); }
            catch (Exception) { }
            return pts.Cast<Point3d>().Select(StaOf).OrderBy(s => s).ToList();
        }

        public static Point3d Flat(Point3d p) => new Point3d(p.X, p.Y, 0);
    }

    /// <summary>선형 명령 공통 그리기·입력</summary>
    public static class AlignDraw
    {
        public static ObjectId Text(Transaction tr, Point3d p, double h, string text, string layer, double rot,
            TextHorizontalMode hm, TextVerticalMode vm, double width = 1)
        {
            var id = Acad.AddText(tr, p, h, text, layer, rot, hm, vm);
            if (Math.Abs(width - 1) > 1e-9 && width > 0)
            {
                var t = (DBText)tr.GetObject(id, OpenMode.ForWrite);
                t.WidthFactor = width;
                t.AdjustAlignment(Acad.Db);
            }
            return id;
        }

        /// <summary>읽기 쉬운 각도 (−90° 초과 ~ 90° 이하)</summary>
        public static double Readable(double ang)
        {
            while (ang > Math.PI) ang -= 2 * Math.PI;
            while (ang <= -Math.PI) ang += 2 * Math.PI;
            if (ang > Math.PI / 2 + 1e-9) ang -= Math.PI;
            else if (ang <= -Math.PI / 2 - 1e-9) ang += Math.PI;
            return ang;
        }

        /// <summary>측점 문자를 pos 방식으로 쓴다 (p = 선형 위 점, dir = 진행 방향 단위 벡터)</summary>
        public static ObjectId StaLabel(Transaction tr, Point3d p, Vector3d dir, string text, StaTextPos pos, double gap, double h, string layer, double width = 1)
        {
            var left = dir.RotateBy(Math.PI / 2, Vector3d.ZAxis);
            double a = Math.Atan2(dir.Y, dir.X);
            const double Q = Math.PI / 2;
            var BL = TextHorizontalMode.TextLeft; var BC = TextHorizontalMode.TextCenter; var BR = TextHorizontalMode.TextRight;
            var VM = TextVerticalMode.TextVerticalMid; var VB = TextVerticalMode.TextBottom; var VT = TextVerticalMode.TextTop;
            switch (pos)
            {
                case StaTextPos.AlongLeft: return Text(tr, p + left * gap, h, text, layer, a, BC, VB, width);
                case StaTextPos.AlongRight: return Text(tr, p - left * gap, h, text, layer, a, BC, VT, width);
                // 문자 위 방향 = 진행 방향 → 회전 = a − 90° (글줄이 오른쪽을 향함)
                case StaTextPos.PerpLeft: return Text(tr, p + left * gap, h, text, layer, a - Q, BR, VM, width);
                case StaTextPos.PerpLeftRev: return Text(tr, p + left * gap, h, text, layer, a + Q, BL, VM, width);
                case StaTextPos.PerpRight: return Text(tr, p - left * gap, h, text, layer, a - Q, BL, VM, width);
                case StaTextPos.PerpRightRev: return Text(tr, p - left * gap, h, text, layer, a + Q, BR, VM, width);
                case StaTextPos.MidAhead: return Text(tr, p + dir * (gap + h / 2), h, text, layer, a - Q, BC, VM, width);
                case StaTextPos.MidBehind: return Text(tr, p - dir * (gap + h / 2), h, text, layer, a - Q, BC, VM, width);
                default: return Text(tr, p + new Vector3d(0, h * 0.5, 0), h, text, layer, 0, BL, VB, width);
            }
        }

        public static ObjectId Circle(Transaction tr, Point3d c, double r, string layer) => Acad.Add(tr, new Circle(c, Vector3d.ZAxis, r), layer);

        /// <summary>폭 있는 폴리선 원 (CALS 큰 원)</summary>
        public static ObjectId WideCircle(Transaction tr, Point3d c, double r, double width, string layer)
        {
            if (width <= 0) return Circle(tr, c, r, layer);
            var pl = new Polyline();
            pl.AddVertexAt(0, new Point2d(c.X - r, c.Y), 1, width, width);
            pl.AddVertexAt(1, new Point2d(c.X + r, c.Y), 1, width, width);
            pl.Closed = true;
            return Acad.Add(tr, pl, layer);
        }

        /// <summary>점 표시 (채운 원)</summary>
        public static ObjectId Dot(Transaction tr, Point3d c, double dia, string layer)
        {
            double r = dia / 4;
            var pl = new Polyline();
            pl.AddVertexAt(0, new Point2d(c.X - r, c.Y), 1, dia / 2, dia / 2);
            pl.AddVertexAt(1, new Point2d(c.X + r, c.Y), 1, dia / 2, dia / 2);
            pl.Closed = true;
            return Acad.Add(tr, pl, layer);
        }

        /// <summary>정점(bulge) 목록 → 폴리선</summary>
        public static ObjectId Poly(Transaction tr, IList<AVertex> v, string layer, double width = 0)
        {
            var pl = new Polyline();
            for (int i = 0; i < v.Count; i++) pl.AddVertexAt(i, new Point2d(v[i].X, v[i].Y), v[i].Bulge, width, width);
            return Acad.Add(tr, pl, layer);
        }

        /// <summary>폴리선·선·호 → 정점(bulge) 목록</summary>
        public static List<AVertex> Vertices(Curve c)
        {
            var r = new List<AVertex>();
            if (c is Polyline pl)
            {
                for (int i = 0; i < pl.NumberOfVertices; i++)
                {
                    var p = pl.GetPoint2dAt(i);
                    r.Add(new AVertex(p.X, p.Y, pl.GetBulgeAt(i)));
                }
                if (pl.Closed && r.Count > 0) r.Add(new AVertex(r[0].X, r[0].Y));
            }
            else if (c is Line ln) { r.Add(new AVertex(ln.StartPoint.X, ln.StartPoint.Y)); r.Add(new AVertex(ln.EndPoint.X, ln.EndPoint.Y)); }
            else if (c is Arc arc)
            {
                double th = arc.EndAngle - arc.StartAngle;
                if (th < 0) th += 2 * Math.PI;
                r.Add(new AVertex(arc.StartPoint.X, arc.StartPoint.Y, Math.Tan(th / 4)));
                r.Add(new AVertex(arc.EndPoint.X, arc.EndPoint.Y));
            }
            else if (c is Polyline2d || c is Polyline3d)
            {
                int n = (int)Math.Round(c.EndParam);
                for (int i = 0; i <= n; i++) { var p = c.GetPointAtParameter(i); r.Add(new AVertex(p.X, p.Y)); }
            }
            return r;
        }

        public static List<AVertex> Reverse(List<AVertex> v)
        {
            var r = new List<AVertex>();
            for (int i = v.Count - 1; i >= 0; i--)
                r.Add(new AVertex(v[i].X, v[i].Y, i > 0 ? -v[i - 1].Bulge : 0));
            return r;
        }

        /// <summary>축척 1000 기준 문자 높이를 현재 축척으로 (DIMSCALE 적용이면 DIMSCALE × DIMTXT)</summary>
        public static double ScaledHeight(double h1000, double scale, bool dimScale)
        {
            if (dimScale)
            {
                double ds = Convert.ToDouble(AcApp.GetSystemVariable("DIMSCALE"), CultureInfo.InvariantCulture);
                double dt = Convert.ToDouble(AcApp.GetSystemVariable("DIMTXT"), CultureInfo.InvariantCulture);
                return Math.Max(1e-6, (ds <= 0 ? 1 : ds) * dt);
            }
            return h1000 * 1000.0 / (scale <= 0 ? 1000 : scale);
        }

        /// <summary>객체의 문자 내용 (단일행·여러 줄·속성·치수)</summary>
        public static string TextOf(DBObject o)
        {
            switch (o)
            {
                case AttributeReference a: return a.TextString;
                case DBText t: return t.TextString;
                case MText m: return m.Text;
                case Dimension d: return string.IsNullOrEmpty(d.DimensionText) || d.DimensionText.Contains("<>") ? d.Measurement.ToString(CultureInfo.InvariantCulture) : d.DimensionText;
                default: return null;
            }
        }

        /// <summary>문자 하나 고르기 → (id, 내용). 키워드를 고르면 (Null, 키워드).</summary>
        public static (ObjectId id, string text, string keyword) PickText(string msg, params string[] keywords)
        {
            while (true)
            {
                var o = new PromptEntityOptions("\n" + msg) { AllowNone = true };
                foreach (var k in keywords) o.Keywords.Add(k);
                o.AppendKeywordsToMessage = false;
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword) return (ObjectId.Null, null, r.StringResult);
                if (r.Status != PromptStatus.OK) return (ObjectId.Null, null, null);
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var t = TextOf(tr.GetObject(r.ObjectId, OpenMode.ForRead));
                    if (t != null) return (r.ObjectId, t, null);
                }
                Acad.Write("\n문자를 선택하세요.");
            }
        }

        /// <summary>
        /// "EL 값 문자 선택 또는 [EL값 입력(E)/…]" — 맨 뒤 숫자를 읽는다. 결과: (값, 키워드). 취소면 (null, null).
        /// inputMode면 바로 숫자를 묻는다 (문자 선택은 T).
        /// </summary>
        public static (double? el, string keyword) AskEl(string msg, bool inputMode, params string[] keywords)
        {
            LastWasInput = false;
            while (true)
            {
                if (inputMode)
                {
                    var o = new PromptDoubleOptions($"\n{msg} 입력 또는 [문자 선택(T){string.Concat(keywords.Select(k => "/" + k))}]: ") { AllowNone = false };
                    o.Keywords.Add("T");
                    foreach (var k in keywords) o.Keywords.Add(KeyOf(k));
                    o.AppendKeywordsToMessage = false;
                    var r = Acad.Ed.GetDouble(o);
                    if (r.Status == PromptStatus.OK) { LastWasInput = true; return (r.Value, null); }
                    if (r.Status != PromptStatus.Keyword) return (null, null);
                    if (r.StringResult == "T") { inputMode = false; continue; }
                    return (null, r.StringResult);
                }
                var keys = new[] { "E" }.Concat(keywords.Select(KeyOf)).ToArray();
                var (id, text, kw) = PickText($"{msg} 문자 선택 또는 [EL값 입력(E){string.Concat(keywords.Select(k => "/" + k))}]: ", keys);
                if (kw == "E") { inputMode = true; continue; }
                if (kw != null) return (null, kw);
                if (id.IsNull) return (null, null);
                var v = SectionMath.LastNumber(text);
                if (v.HasValue) return (v, null);
                Acad.Write("\n문자에서 숫자를 찾지 못했습니다.");
            }
        }

        /// <summary>마지막 AskEl이 직접 입력이었나 (입력 상태 유지 설정용)</summary>
        public static bool LastWasInput { get; private set; }

        /// <summary>"축척 변경(C)" → "C"</summary>
        private static string KeyOf(string label)
        {
            int a = label.LastIndexOf('('), b = label.LastIndexOf(')');
            return a >= 0 && b > a ? label.Substring(a + 1, b - a - 1) : label;
        }

        /// <summary>선형과 교차할 선들 고르기 (레이어 거르기)</summary>
        public static ObjectId[] SelectLines(string msg, string layers, string types = "LINE,LWPOLYLINE,POLYLINE,ARC,SPLINE")
        {
            var tv = new List<TypedValue> { new TypedValue((int)DxfCode.Start, types) };
            if (!string.IsNullOrWhiteSpace(layers)) tv.Add(new TypedValue((int)DxfCode.LayerName, string.Join(",", layers.Split(',').Select(l => l.Trim()))));
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n" + msg }, new SelectionFilter(tv.ToArray()));
            return r.Status == PromptStatus.OK ? r.Value.GetObjectIds() : null;
        }

        /// <summary>엑셀 범위 또는 CSV 파일의 행들 (콘솔·엑셀 없음이면 CSV)</summary>
        public static List<string[]> ReadRows(bool fromFile, string what, bool chooseSheet = false)
        {
            if (fromFile || Acad.IsConsole)
            {
                var path = Acad.PickFile(what + " 파일 선택", "CSV·TXT (*.csv;*.txt)|*.csv;*.txt|모든 파일 (*.*)|*.*");
                if (string.IsNullOrEmpty(path)) return null;
                if (!System.IO.File.Exists(path)) { Acad.Write("\n파일이 없습니다: " + path); return null; }
                return XsData.ReadCsv(path);
            }
            var app = ExcelLink.GetExcel(false);
            if (app == null) return null;
            if (chooseSheet && !ExcelLink.ChooseSheet(app)) return null;
            var range = ExcelLink.PickRange(app, what + " 범위를 선택하세요 (제목 제외).", true);
            if (range == null) return null;
            object[,] v = ExcelLink.Values(range);
            var rows = new List<string[]>();
            for (int i = 0; i < v.GetLength(0); i++)
                rows.Add(Enumerable.Range(0, v.GetLength(1)).Select(j => v[i, j] is double d ? d.ToString("R", CultureInfo.InvariantCulture)
                    : Convert.ToString(v[i, j], CultureInfo.InvariantCulture) ?? "").ToArray());
            return rows;
        }

        public static double? Num(string s) =>
            double.TryParse((s ?? "").Trim().Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null;
    }
}

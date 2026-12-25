using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tools.AreaTableCommands))]

namespace DaonCad.General.Tools
{
    // ── 공통: 면적 단위·반올림·표 ──────────────────────────────────

    public enum AreaUnitKind
    {
        [Label("㎡")] Sqm,
        [Label("㎢")] Sqkm,
        [Label("평(py)")] Py,
        [Label("㎡(평) 함께")] SqmPy,
        [Label("a (아르)")] Are,
        [Label("ha (헥타르)")] Ha,
        [Label("ft²")] Ft2,
        [Label("yd²")] Yd2,
        [Label("in²")] In2,
    }

    public enum RoundKind
    {
        [Label("반올림")] Round,
        [Label("올림")] Up,
        [Label("내림")] Down,
    }

    public enum LenUnitKind
    {
        [Label("m")] M,
        [Label("cm")] Cm,
        [Label("mm")] Mm,
    }

    internal static class AreaFmt
    {
        public const string ScaleTip = "도면 1단위가 몇 m인지: 1000 = m 도면(1m = 1), 1 = mm 도면(1m = 1000)";
        public const string ScaleOptions = "1,10,100,1000";

        public static double UnitsPerMeter(double scale) => 1000.0 / (scale > 0 ? scale : 1000);
        public static double ToSqm(double drawingArea, double scale) { double u = UnitsPerMeter(scale); return drawingArea / (u * u); }
        public static double ToM(double drawingLen, double scale) => drawingLen / UnitsPerMeter(scale);

        public static double Convert(double sqm, AreaUnitKind u)
        {
            switch (u)
            {
                case AreaUnitKind.Sqkm: return sqm / 1e6;
                case AreaUnitKind.Py: return sqm * 121.0 / 400.0;
                case AreaUnitKind.Are: return sqm / 100.0;
                case AreaUnitKind.Ha: return sqm / 1e4;
                case AreaUnitKind.Ft2: return sqm * 10.7639104167;
                case AreaUnitKind.Yd2: return sqm * 1.1959900463;
                case AreaUnitKind.In2: return sqm * 1550.0031000062;
                default: return sqm;
            }
        }

        public static string UnitText(AreaUnitKind u)
        {
            switch (u)
            {
                case AreaUnitKind.Sqkm: return "㎢";
                case AreaUnitKind.Py: return "py";
                case AreaUnitKind.Are: return "a";
                case AreaUnitKind.Ha: return "ha";
                case AreaUnitKind.Ft2: return "ft²";
                case AreaUnitKind.Yd2: return "yd²";
                case AreaUnitKind.In2: return "in²";
                default: return "㎡";
            }
        }

        public static double LenConvert(double m, LenUnitKind u) => u == LenUnitKind.Cm ? m * 100 : u == LenUnitKind.Mm ? m * 1000 : m;
        public static string LenText(LenUnitKind u) => u == LenUnitKind.Cm ? "cm" : u == LenUnitKind.Mm ? "mm" : "m";

        /// <summary>소수 자리 또는 단위값(step)으로 반올림·올림·내림</summary>
        public static double Apply(double v, int dec, RoundKind r, bool useStep, double step)
        {
            double unit = useStep && step > 0 ? step : Math.Pow(10, -Math.Max(0, Math.Min(10, dec)));
            double q = v / unit;
            q = Math.Round(q, 9);   // 부동소수 잔차 제거 (예: 2.0000000001)
            switch (r)
            {
                case RoundKind.Up: q = Math.Ceiling(q); break;
                case RoundKind.Down: q = Math.Floor(q); break;
                default: q = Math.Round(q, MidpointRounding.AwayFromZero); break;
            }
            return q * unit;
        }

        public static string Num(double v, int dec, bool thousands)
            => v.ToString((thousands ? "#,0" : "0") + (dec > 0 ? "." + new string('0', Math.Min(10, dec)) : ""), CultureInfo.InvariantCulture);

        /// <summary>㎡ 값을 단위·반올림을 적용해 문자로 (단위 포함)</summary>
        public static string Area(double sqm, AreaUnitKind u, int dec, bool th, RoundKind r, bool useStep, double step, bool withUnit = true)
        {
            if (u == AreaUnitKind.SqmPy)
            {
                double a = Apply(sqm, dec, r, useStep, step), p = Apply(Convert(sqm, AreaUnitKind.Py), dec, r, false, 0);
                return Num(a, dec, th) + (withUnit ? "㎡" : "") + "(" + Num(p, dec, th) + (withUnit ? "py" : "") + ")";
            }
            double v = Apply(Convert(sqm, u), dec, r, useStep, step);
            return Num(v, dec, th) + (withUnit ? UnitText(u) : "");
        }
    }

    /// <summary>선(표 테두리)·문자로 그리는 간단한 수량 표</summary>
    internal static class QtyTable
    {
        public static double TextWidth(string s, double h, double wf)
        {
            double w = 0;
            foreach (var c in s ?? "") w += (c > 0x7F ? 1.0 : 0.62) * h * wf;
            return w;
        }

        /// <summary>topLeft에 표를 그린다. numeric[i]면 그 열은 오른쪽 정렬. 합계·소계 행은 boldRows에 행 번호.</summary>
        public static List<ObjectId> Draw(Transaction tr, Point3d topLeft, string[] header, List<string[]> rows, bool[] numeric,
            double h, double wf, string textLayer, string lineLayer)
            => Draw(tr, topLeft, header, rows, numeric, h, wf, textLayer, lineLayer, null, out _, out _, out _);

        /// <summary>표를 그리고 열 왼쪽 X·열 너비·행 높이를 돌려준다. minWidth[c]가 있으면 그 열 최소 너비.</summary>
        public static List<ObjectId> Draw(Transaction tr, Point3d topLeft, string[] header, List<string[]> rows, bool[] numeric,
            double h, double wf, string textLayer, string lineLayer, double[] minWidth, out double[] colLeft, out double[] colWidth, out double rowH)
        {
            var ids = new List<ObjectId>();
            int nc = header.Length;
            var widths = new double[nc];
            for (int c = 0; c < nc; c++)
            {
                double w = TextWidth(header[c], h, wf);
                foreach (var r in rows) if (c < r.Length) w = Math.Max(w, TextWidth(r[c], h, wf));
                widths[c] = Math.Max(w + 2 * h, minWidth != null && c < minWidth.Length ? minWidth[c] : 0);
            }
            double rh = h * 2.0, total = widths.Sum();
            colWidth = widths; rowH = rh;
            colLeft = new double[nc];
            for (int c = 0; c < nc; c++) { colLeft[c] = topLeft.X + widths.Take(c).Sum(); }
            int nr = rows.Count + 1;
            double x0 = topLeft.X, y0 = topLeft.Y;
            for (int i = 0; i <= nr; i++)
                ids.Add(Acad.Add(tr, new Line(new Point3d(x0, y0 - i * rh, 0), new Point3d(x0 + total, y0 - i * rh, 0)), lineLayer));
            double x = x0;
            for (int c = 0; c <= nc; c++)
            {
                ids.Add(Acad.Add(tr, new Line(new Point3d(x, y0, 0), new Point3d(x, y0 - nr * rh, 0)), lineLayer));
                if (c < nc) x += widths[c];
            }
            for (int i = 0; i < nr; i++)
            {
                var cells = i == 0 ? header : rows[i - 1];
                double cy = y0 - i * rh - rh / 2;
                double cx = x0;
                for (int c = 0; c < nc; c++)
                {
                    string t = c < cells.Length ? cells[c] : "";
                    if (!string.IsNullOrEmpty(t))
                    {
                        bool right = i > 0 && numeric != null && c < numeric.Length && numeric[c];
                        var pos = right ? new Point3d(cx + widths[c] - h, cy, 0) : new Point3d(cx + widths[c] / 2, cy, 0);
                        ids.Add(Text(tr, pos, h, wf, t, textLayer, right ? TextHorizontalMode.TextRight : TextHorizontalMode.TextCenter));
                    }
                    cx += widths[c];
                }
            }
            return ids;
        }

        public static ObjectId Text(Transaction tr, Point3d pos, double h, double wf, string text, string layer,
            TextHorizontalMode hm = TextHorizontalMode.TextCenter, TextVerticalMode vm = TextVerticalMode.TextVerticalMid)
        {
            var id = Acad.AddText(tr, pos, h, text, layer, 0, hm, vm);
            if (Math.Abs(wf - 1) > 1e-9 && wf > 0 && tr.GetObject(id, OpenMode.ForWrite) is DBText t) t.WidthFactor = wf;
            return id;
        }

        public static void Group(Transaction tr, List<ObjectId> ids, string desc)
        {
            if (ids.Count < 2) return;
            var gd = (DBDictionary)tr.GetObject(Acad.Db.GroupDictionaryId, OpenMode.ForWrite);
            var g = new Group(desc, true);
            gd.SetAt("*", g);
            global::DaonCad.Core.AnnotationFont.Register(tr, g, true);
            g.Append(new ObjectIdCollection(ids.ToArray()));
        }

        public static string WidthTip => "문자 폭 비율 (1 = 기본)";
    }

    /// <summary>닫힌 객체의 면적·둘레·꼭짓점 (폴리선 호는 잘게 나눈 점)</summary>
    internal static class AreaGeom
    {
        public static bool TryArea(Entity e, out double area)
        {
            area = 0;
            try
            {
                switch (e)
                {
                    case Polyline p when p.Closed || (p.NumberOfVertices > 2 && p.GetPoint2dAt(0).GetDistanceTo(p.GetPoint2dAt(p.NumberOfVertices - 1)) < 1e-9):
                        area = Math.Abs(p.Area); return true;
                    case Circle c: area = c.Area; return true;
                    case Hatch h: area = h.Area; return true;
                    case Region r: area = r.Area; return true;
                    case Curve cv when cv.Closed: area = Math.Abs(cv.Area); return true;
                }
            }
            catch { }
            return false;
        }

        public static double Length(Entity e)
        {
            try { return e is Curve c ? c.GetDistanceAtParameter(c.EndParam) : double.NaN; }
            catch { return double.NaN; }
        }

        /// <summary>외곽 점열 (포함 판정용). 해치·영역은 null.</summary>
        public static List<Point2d> Ring(Entity e)
        {
            var pts = new List<Point2d>();
            switch (e)
            {
                case Polyline p:
                    for (int i = 0; i < p.NumberOfVertices; i++)
                    {
                        pts.Add(p.GetPoint2dAt(i));
                        double b = p.GetBulgeAt(i);
                        if (Math.Abs(b) > 1e-9 && (i < p.NumberOfVertices - 1 || p.Closed))
                        {
                            var arc = p.GetArcSegment2dAt(i);
                            int n = Math.Max(2, (int)Math.Ceiling(Math.Abs(4 * Math.Atan(b)) / (Math.PI / 36)));
                            double s0 = arc.GetParameterOf(arc.StartPoint), s1 = arc.GetParameterOf(arc.EndPoint);
                            for (int k = 1; k < n; k++) pts.Add(arc.EvaluatePoint(s0 + (s1 - s0) * k / n));
                        }
                    }
                    return pts;
                case Circle c:
                    for (int i = 0; i < 72; i++) { double a = Math.PI * 2 * i / 72; pts.Add(new Point2d(c.Center.X + c.Radius * Math.Cos(a), c.Center.Y + c.Radius * Math.Sin(a))); }
                    return pts;
                case Curve cv when cv.Closed:
                    try
                    {
                        double p0 = cv.StartParam, p1 = cv.EndParam;
                        for (int i = 0; i < 96; i++) { var q = cv.GetPointAtParameter(p0 + (p1 - p0) * i / 96); pts.Add(new Point2d(q.X, q.Y)); }
                        return pts;
                    }
                    catch { return null; }
            }
            return null;
        }

        public static bool Inside(List<Point2d> poly, Point2d p)
        {
            bool c = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if ((poly[i].Y > p.Y) != (poly[j].Y > p.Y) &&
                    p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X) c = !c;
            return c;
        }

        /// <summary>직사각형 폴리선이면 두 변 길이 (짧은 변, 긴 변)</summary>
        public static bool Rect(Entity e, out double a, out double b)
        {
            a = b = 0;
            if (!(e is Polyline p)) return false;
            var v = new List<Point2d>();
            for (int i = 0; i < p.NumberOfVertices; i++)
            {
                if (Math.Abs(p.GetBulgeAt(i)) > 1e-9) return false;
                var q = p.GetPoint2dAt(i);
                if (v.Count == 0 || v[v.Count - 1].GetDistanceTo(q) > 1e-9) v.Add(q);
            }
            if (v.Count == 5 && v[0].GetDistanceTo(v[4]) < 1e-9) v.RemoveAt(4);
            if (v.Count != 4) return false;
            for (int i = 0; i < 4; i++)
            {
                var u = v[(i + 1) % 4] - v[i]; var w = v[(i + 2) % 4] - v[(i + 1) % 4];
                if (u.Length < 1e-9 || w.Length < 1e-9 || Math.Abs(u.DotProduct(w)) > 1e-6 * u.Length * w.Length) return false;
            }
            double s1 = v[0].GetDistanceTo(v[1]), s2 = v[1].GetDistanceTo(v[2]);
            a = Math.Min(s1, s2); b = Math.Max(s1, s2);
            return true;
        }

        public static Extents3d? Ext(Entity e) { try { return e.GeometricExtents; } catch { return null; } }
    }

    // ── DQ001 설정 ─────────────────────────────────────────────────

    public enum SeatGroupBy
    {
        [Label("레이어 이름")] Layer,
        [Label("색상 번호")] Color,
        [Label("구분 없음")] None,
    }

    public enum SeatOrder
    {
        [Label("레이어(색상) 순서대로")] ByGroup,
        [Label("좌표 순서대로 (위→아래, 왼→오른)")] ByPosition,
        [Label("선택한 순서대로")] BySelection,
        [Label("면적 크기 순서대로 (작은 것부터)")] BySize,
    }

    public enum NumFormat
    {
        [Label("1")] Plain,
        [Label("(1)")] Paren,
        [Label("[1]")] Bracket,
        [Label("원 안에 1")] Circle,
    }

    public enum LabelPosKind
    {
        [Label("객체 중심")] Center,
        [Label("객체 위")] Top,
    }

    public sealed class SeatSettings
    {
        // 산출 대상
        [Setting("폴리선", "산출 대상", Column = 0)] public bool UsePolyline { get; set; } = true;
        [Setting("원", "산출 대상", Column = 0)] public bool UseCircle { get; set; } = true;
        [Setting("해치", "산출 대상", Column = 0)] public bool UseHatch { get; set; } = true;
        [Setting("영역(REGION)", "산출 대상", Column = 0)] public bool UseRegion { get; set; } = true;
        [Setting("타원·스플라인", "산출 대상", Column = 0)] public bool UseCurve { get; set; } = true;
        [Setting("잠긴 레이어 제외", "산출 대상", Column = 0)] public bool ExcludeLocked { get; set; } = true;
        [Setting("면적 표기 구분", "산출 대상", Column = 0, Radio = true)] public SeatGroupBy GroupBy { get; set; } = SeatGroupBy.Layer;
        [Setting("산출 순서", "산출 대상", Column = 0, Radio = true)] public SeatOrder Order { get; set; } = SeatOrder.ByGroup;

        // 면적
        [Setting("산출 축척", "면적 설정", Column = 1, Options = AreaFmt.ScaleOptions, Tip = AreaFmt.ScaleTip)] public double Scale { get; set; } = 1000;
        [Setting("단위", "면적 설정", Column = 1)] public AreaUnitKind Unit { get; set; } = AreaUnitKind.Sqm;
        [Setting("소수 자리", "면적 설정", Column = 1)] public int Decimals { get; set; } = 2;
        [Setting("천 단위 구분 기호", "면적 설정", Column = 1)] public bool Thousands { get; set; } = true;
        [Setting("소수 적용", "면적 설정", Column = 1)] public RoundKind Round { get; set; } = RoundKind.Round;
        [Setting("단위값 적용", "면적 설정", Column = 1, Tip = "예: 5 → 1002는 1000, 1003은 1005")] public bool UseStep { get; set; } = false;
        [Setting("단위값", "면적 설정", Column = 1, EnableIf = "UseStep")] public double Step { get; set; } = 5;
        [Setting("표에 길이 값 산출 (둘레)", "면적 설정", Column = 1)] public bool ShowLength { get; set; } = false;
        [Setting("객체·표에 일련 번호 표기", "면적 설정", Column = 1, Tip = "구분 없음이면 켜는 것이 좋다")] public bool Number { get; set; } = true;
        [Setting("번호 시작", "면적 설정", Column = 1, EnableIf = "Number")] public int NumStart { get; set; } = 1;
        [Setting("번호 형식", "면적 설정", Column = 1, EnableIf = "Number")] public NumFormat NumFormat { get; set; } = NumFormat.Plain;
        [Setting("머리말", "면적 설정", Column = 1, EnableIf = "Number")] public string NumPrefix { get; set; } = "";
        [Setting("자리 수 (0 채움, 1=안 채움)", "면적 설정", Column = 1, EnableIf = "Number")] public int NumDigits { get; set; } = 1;
        [Setting("레이어별(색상별) 소계 삽입", "면적 설정", Column = 1, EnableIf = "Order=ByGroup,GroupBy=Layer|Color")] public bool Subtotal { get; set; } = false;
        [Setting("레이어별(색상별) 일련 번호", "면적 설정", Column = 1, EnableIf = "Number,Order=ByGroup,GroupBy=Layer|Color", Tip = "A1, A2 … B1처럼 구분마다 따로")] public bool NumberPerGroup { get; set; } = false;
        [Setting("레이어별(색상별) 합산 표 추가", "면적 설정", Column = 1, EnableIf = "GroupBy=Layer|Color")] public bool GroupSummary { get; set; } = false;
        [Setting("포함된 특정 레이어 객체 면적 빼내기", "면적 설정", Column = 1)] public bool Subtract { get; set; } = false;
        [Setting("빼낼 레이어 (쉼표로 여러 개)", "면적 설정", Column = 1, EnableIf = "Subtract", Pick = PickKind.Layer)] public string SubtractLayers { get; set; } = "";
        [Setting("빼낸 객체는 면적 산출도 제외", "면적 설정", Column = 1, EnableIf = "Subtract")] public bool SubtractExclude { get; set; } = true;

        // 기타
        [Setting("객체에 레이어·면적·길이 표기", "기타 설정", Column = 2)] public bool LabelObjects { get; set; } = false;
        [Setting("직사각형은 산출 근거 표기 (가로×세로)", "기타 설정", Column = 2)] public bool RectBasis { get; set; } = false;
        [Setting("객체 문자 위치", "기타 설정", Column = 2, Radio = true)] public LabelPosKind LabelPos { get; set; } = LabelPosKind.Center;
        [Setting("객체 문자·번호 높이", "기타 설정", Column = 2, Pick = PickKind.TextHeight)] public double LabelHeight { get; set; } = 2.5;
        [Setting("객체 문자·번호 레이어는 객체와 동일", "기타 설정", Column = 2)] public bool LabelLayerSame { get; set; } = false;

        // 표
        [Setting("문자 글꼴 (문자 스타일)", "문자 및 표 설정", Column = 2, Pick = PickKind.TextStyle)] public string TextStyle { get; set; } = "";
        [Setting("문자 높이", "문자 및 표 설정", Column = 2, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("문자 폭", "문자 및 표 설정", Column = 2)] public double WidthFactor { get; set; } = 1.0;
        [Setting("문자 레이어", "문자 및 표 설정", Column = 2, Pick = PickKind.Layer)] public string TextLayer { get; set; } = "DC-면적표-문자";
        [Setting("표 레이어", "문자 및 표 설정", Column = 2, Pick = PickKind.Layer)] public string TableLayer { get; set; } = "DC-면적표";
        [Setting("표에 합계 표기", "문자 및 표 설정", Column = 2)] public bool ShowTotal { get; set; } = true;
        [Setting("표 그룹으로 묶기", "문자 및 표 설정", Column = 2)] public bool GroupTable { get; set; } = false;
    }

    public sealed class SlatSettings
    {
        [Setting("산출 순서", "면적 설정", Radio = true)] public SlatOrder Order { get; set; } = SlatOrder.ByPosition;
        [Setting("도면 축척", "면적 설정", Options = AreaFmt.ScaleOptions, Tip = AreaFmt.ScaleTip)] public double Scale { get; set; } = 1000;
        [Setting("산출 단위 (길이)", "면적 설정")] public LenUnitKind LenUnit { get; set; } = LenUnitKind.M;
        [Setting("면적 단위", "면적 설정")] public AreaUnitKind Unit { get; set; } = AreaUnitKind.Sqm;
        [Setting("소수 자리", "면적 설정")] public int Decimals { get; set; } = 2;
        [Setting("천 단위 구분 기호", "면적 설정")] public bool Thousands { get; set; } = true;
        [Setting("객체에 산출근거·면적 표기", "면적 설정")] public bool LabelObjects { get; set; } = false;

        [Setting("문자 글꼴 (문자 스타일)", "표 설정", Column = 1, Pick = PickKind.TextStyle)] public string TextStyle { get; set; } = "";
        [Setting("문자 높이", "표 설정", Column = 1, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("문자 폭", "표 설정", Column = 1)] public double WidthFactor { get; set; } = 1.0;
        [Setting("문자 레이어", "표 설정", Column = 1, Pick = PickKind.Layer)] public string TextLayer { get; set; } = "DC-슬래브면적-문자";
        [Setting("표 레이어", "표 설정", Column = 1, Pick = PickKind.Layer)] public string TableLayer { get; set; } = "DC-슬래브면적";
        [Setting("표 그룹으로 묶기", "표 설정", Column = 1)] public bool GroupTable { get; set; } = false;
    }

    public enum SlatOrder
    {
        [Label("좌표 순서대로 (위→아래, 왼→오른)")] ByPosition,
        [Label("선택한 순서대로")] BySelection,
    }

    public enum DivaMode
    {
        [Label("개수 (같은 면적으로 등분)")] Count,
        [Label("면적 (지정 면적씩 자르고 나머지)")] Area,
    }

    public enum DivaOutput
    {
        [Label("선 (분할선만)")] Lines,
        [Label("폴리선 영역 (조각마다 닫힌 폴리선)")] Regions,
    }

    public sealed class DivaSettings
    {
        [Setting("도면 축척", "설정", Options = AreaFmt.ScaleOptions, Tip = AreaFmt.ScaleTip)] public double Scale { get; set; } = 1000;
        [Setting("분할 기준", "설정", Radio = true)] public DivaMode Mode { get; set; } = DivaMode.Count;
        [Setting("개수", "설정", EnableIf = "Mode=Count")] public int Count { get; set; } = 2;
        [Setting("면적 (㎡)", "설정", EnableIf = "Mode=Area")] public double TargetArea { get; set; } = 1000;
        [Setting("분할 구분", "설정", Radio = true)] public DivaOutput Output { get; set; } = DivaOutput.Lines;
        [Setting("레이어", "설정", Pick = PickKind.Layer)] public string Layer { get; set; } = "DC-면적분할";
        [Setting("색상 (ACI, 256=ByLayer)", "설정")] public int Color { get; set; } = 1;

        [Setting("면적 문자 표기", "면적 문자 표기", Column = 1)] public bool Label { get; set; } = true;
        [Setting("면적 단위", "면적 문자 표기", Column = 1, EnableIf = "Label")] public AreaUnitKind Unit { get; set; } = AreaUnitKind.Sqm;
        [Setting("소수 자리", "면적 문자 표기", Column = 1, EnableIf = "Label")] public int Decimals { get; set; } = 2;
        [Setting("문자 글꼴 (문자 스타일)", "면적 문자 표기", Column = 1, EnableIf = "Label", Pick = PickKind.TextStyle)] public string TextStyle { get; set; } = "";
        [Setting("문자 높이", "면적 문자 표기", Column = 1, EnableIf = "Label", Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("문자 폭", "면적 문자 표기", Column = 1, EnableIf = "Label")] public double WidthFactor { get; set; } = 1.0;
        [Setting("머리말", "면적 문자 표기", Column = 1, EnableIf = "Label")] public string Prefix { get; set; } = "A=";
        [Setting("꼬리말", "면적 문자 표기", Column = 1, EnableIf = "Label")] public string Suffix { get; set; } = "";
    }

    /// <summary>폐합면적 산출: DQ001(선택 객체 면적 표), DQ002(슬래브 면적 집계 표), DQ003(면적 분할)</summary>
    public sealed class AreaTableCommands
    {
        private sealed class Item
        {
            public ObjectId Id;
            public int SelIndex;
            public string Layer;
            public int Color;
            public string Key;          // 구분 값 (레이어 이름 / "색 n" / "")
            public double Area;         // 도면 단위
            public double Length = double.NaN;
            public Extents3d Ext;
            public List<Point2d> Ring;
            public bool IsRect; public double RectA, RectB;
            public string No = "";
            public string Symbol = "";
        }

        // ── DQ001 ─────────────────────────────────────────────────
        [CommandMethod("DAONCAD", "DQ001", CommandFlags.Modal)]
        public void Seat()
        {
            const string code = "DQ001";
            var s = SettingsStore.Load<SeatSettings>(code);
            if (SettingsDialog.Show(code, "선택 객체 면적 표 그리기", "선택한 닫힌 객체들의 개별 면적을 레이어·색상별로 구분해 표로 그립니다.\n번호·소계·합계, 포함된 객체 면적 빼기를 쓸 수 있습니다.", s,
                    new[] { new DialogAction("go", "객체 선택") }) == null) return;

            var types = new List<string>();
            if (s.UsePolyline) types.Add("LWPOLYLINE,POLYLINE");
            if (s.UseCircle) types.Add("CIRCLE");
            if (s.UseHatch) types.Add("HATCH");
            if (s.UseRegion) types.Add("REGION");
            if (s.UseCurve) types.Add("ELLIPSE,SPLINE");
            if (types.Count == 0) { Acad.Write("\n산출 대상 객체 종류를 하나 이상 고르세요."); return; }
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n면적을 구할 객체 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, string.Join(",", types)) }));
            if (sel.Status != PromptStatus.OK) return;
            var ids = sel.Value.GetObjectIds();

            var subLayers = new HashSet<string>((s.SubtractLayers ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
            var items = new List<Item>();
            var subs = new List<Item>();
            int skipped = 0, locked = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                for (int i = 0; i < ids.Length; i++)
                {
                    if (!(tr.GetObject(ids[i], OpenMode.ForRead) is Entity e)) continue;
                    if (s.ExcludeLocked && tr.GetObject(e.LayerId, OpenMode.ForRead) is LayerTableRecord lr && lr.IsLocked) { locked++; continue; }
                    if (!AreaGeom.TryArea(e, out double a)) { skipped++; continue; }
                    var ext = AreaGeom.Ext(e);
                    if (ext == null) { skipped++; continue; }
                    int col = e.ColorIndex;
                    if (col == 256 && tr.GetObject(e.LayerId, OpenMode.ForRead) is LayerTableRecord ly) col = ly.Color.ColorIndex;
                    var it = new Item
                    {
                        Id = ids[i], SelIndex = i, Layer = e.Layer, Color = col, Area = a, Ext = ext.Value,
                        Length = e is Hatch || e is Region ? double.NaN : AreaGeom.Length(e),
                        Ring = AreaGeom.Ring(e),
                    };
                    it.IsRect = AreaGeom.Rect(e, out it.RectA, out it.RectB);
                    it.Key = s.GroupBy == SeatGroupBy.Layer ? it.Layer : s.GroupBy == SeatGroupBy.Color ? "색 " + col : "";
                    if (s.Subtract && subLayers.Contains(e.Layer)) subs.Add(it);
                    if (!(s.Subtract && s.SubtractExclude && subLayers.Contains(e.Layer))) items.Add(it);
                }
                tr.Commit();
            }
            if (items.Count == 0) { Acad.Write("\n면적을 구할 닫힌 객체가 없습니다." + (skipped > 0 ? $" (닫히지 않은 객체 {skipped}개)" : "")); return; }

            // 포함된 특정 레이어 객체 면적 빼기 (완전히 들어 있는 것만)
            int subtracted = 0;
            if (s.Subtract && subs.Count > 0)
                foreach (var it in items)
                {
                    if (it.Ring == null || subLayers.Contains(it.Layer)) continue;
                    foreach (var b in subs)
                    {
                        if (b.Id == it.Id || b.Ring == null) continue;
                        if (b.Ext.MinPoint.X < it.Ext.MinPoint.X || b.Ext.MaxPoint.X > it.Ext.MaxPoint.X || b.Ext.MinPoint.Y < it.Ext.MinPoint.Y || b.Ext.MaxPoint.Y > it.Ext.MaxPoint.Y) continue;
                        if (b.Ring.All(p => AreaGeom.Inside(it.Ring, p))) { it.Area -= b.Area; it.IsRect = false; subtracted++; }
                    }
                }

            // 정렬
            IEnumerable<Item> ordered;
            Func<Item, double> top = x => -Math.Round(x.Ext.MaxPoint.Y / Math.Max(1e-6, s.LabelHeight), 0);
            switch (s.Order)
            {
                case SeatOrder.ByPosition: ordered = items.OrderBy(top).ThenBy(x => x.Ext.MinPoint.X); break;
                case SeatOrder.BySelection: ordered = items.OrderBy(x => x.SelIndex); break;
                case SeatOrder.BySize: ordered = items.OrderBy(x => x.Area); break;
                default:
                    ordered = s.GroupBy == SeatGroupBy.Color ? items.OrderBy(x => x.Color).ThenBy(top).ThenBy(x => x.Ext.MinPoint.X)
                        : items.OrderBy(x => x.Key, StringComparer.CurrentCulture).ThenBy(top).ThenBy(x => x.Ext.MinPoint.X);
                    break;
            }
            var list = ordered.ToList();
            bool byGroup = s.Order == SeatOrder.ByGroup && s.GroupBy != SeatGroupBy.None;

            // 번호
            if (s.Number)
            {
                int n = s.NumStart, gi = -1; string lastKey = null;
                foreach (var it in list)
                {
                    if (s.NumberPerGroup && byGroup && it.Key != lastKey) { gi++; n = s.NumStart; lastKey = it.Key; }
                    string num = n.ToString(new string('0', Math.Max(1, s.NumDigits)), CultureInfo.InvariantCulture);
                    it.No = (s.NumPrefix ?? "") + (s.NumberPerGroup && byGroup ? Letters(gi) : "") + num;
                    n++;
                }
            }

            double scale = s.Scale;
            string A(double drawingArea) => AreaFmt.Area(AreaFmt.ToSqm(drawingArea, scale), s.Unit, s.Decimals, s.Thousands, s.Round, s.UseStep, s.Step, false);
            string L(double len) => double.IsNaN(len) ? "-" : AreaFmt.Num(AreaFmt.Apply(AreaFmt.ToM(len, scale), s.Decimals, s.Round, false, 0), s.Decimals, s.Thousands);
            string D(double len) => AreaFmt.Num(AreaFmt.ToM(len, scale), s.Decimals, s.Thousands);
            bool basisCol = s.RectBasis && list.Any(x => x.IsRect);

            var header = new List<string>();
            if (s.Number) header.Add("번호");
            if (s.GroupBy == SeatGroupBy.Layer) header.Add("레이어");
            else if (s.GroupBy == SeatGroupBy.Color) header.Add("색상");
            if (basisCol) header.Add("산출 근거");
            if (s.ShowLength) header.Add("길이(m)");
            string unitHead = s.Unit == AreaUnitKind.SqmPy ? "㎡(py)" : AreaFmt.UnitText(s.Unit);
            header.Add("면적(" + unitHead + ")");
            var numeric = header.Select(hh => hh.StartsWith("길이") || hh.StartsWith("면적")).ToArray();

            string[] Row(string no, string key, string basis, string len, string area)
            {
                var r = new List<string>();
                if (s.Number) r.Add(no);
                if (s.GroupBy != SeatGroupBy.None) r.Add(key);
                if (basisCol) r.Add(basis);
                if (s.ShowLength) r.Add(len);
                r.Add(area);
                return r.ToArray();
            }

            var rows = new List<string[]>();
            for (int i = 0; i < list.Count; i++)
            {
                var it = list[i];
                rows.Add(Row(it.No, it.Key, it.IsRect && s.RectBasis ? D(it.RectA) + "×" + D(it.RectB) : "", L(it.Length), A(it.Area)));
                bool groupEnd = i == list.Count - 1 || list[i + 1].Key != it.Key;
                if (s.Subtotal && byGroup && groupEnd)
                {
                    var g = list.Where(x => x.Key == it.Key).ToList();
                    rows.Add(Row("소계", it.Key, "", s.ShowLength ? L(g.Where(x => !double.IsNaN(x.Length)).Sum(x => x.Length)) : "", A(g.Sum(x => x.Area))));
                }
            }
            if (s.ShowTotal)
                rows.Add(Row("합계", s.GroupBy != SeatGroupBy.None && !s.Number ? "합계" : "", "", s.ShowLength ? L(list.Where(x => !double.IsNaN(x.Length)).Sum(x => x.Length)) : "", A(list.Sum(x => x.Area))));

            var ins = Acad.GetPoint("표 삽입점(왼쪽 위) 지정: ");
            if (ins == null) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, s.TextStyle);
                Acad.EnsureLayer(tr, s.TextLayer, 7);
                Acad.EnsureLayer(tr, s.TableLayer, 8);
                double h = s.TextHeight > 0 ? s.TextHeight : 2.5, lh = s.LabelHeight > 0 ? s.LabelHeight : 2.5;
                var made = QtyTable.Draw(tr, ins.Value, header.ToArray(), rows, numeric, h, s.WidthFactor, s.TextLayer, s.TableLayer);

                if (s.GroupSummary && s.GroupBy != SeatGroupBy.None)
                {
                    double width = made.Select(id => tr.GetObject(id, OpenMode.ForRead)).OfType<Line>().Max(l => Math.Max(l.StartPoint.X, l.EndPoint.X)) - ins.Value.X;
                    var sumHead = new List<string> { s.GroupBy == SeatGroupBy.Layer ? "레이어" : "색상", "개수" };
                    if (s.ShowLength) sumHead.Add("길이(m)");
                    sumHead.Add("면적(" + unitHead + ")");
                    var sumRows = list.GroupBy(x => x.Key).Select(g =>
                    {
                        var r = new List<string> { g.Key, g.Count().ToString(CultureInfo.InvariantCulture) };
                        if (s.ShowLength) r.Add(L(g.Where(x => !double.IsNaN(x.Length)).Sum(x => x.Length)));
                        r.Add(A(g.Sum(x => x.Area)));
                        return r.ToArray();
                    }).ToList();
                    if (s.ShowTotal)
                    {
                        var r = new List<string> { "합계", list.Count.ToString(CultureInfo.InvariantCulture) };
                        if (s.ShowLength) r.Add(L(list.Where(x => !double.IsNaN(x.Length)).Sum(x => x.Length)));
                        r.Add(A(list.Sum(x => x.Area)));
                        sumRows.Add(r.ToArray());
                    }
                    made.AddRange(QtyTable.Draw(tr, new Point3d(ins.Value.X + width + h * 3, ins.Value.Y, 0), sumHead.ToArray(), sumRows,
                        sumHead.Select(x => x == "개수" || x.StartsWith("길이") || x.StartsWith("면적")).ToArray(), h, s.WidthFactor, s.TextLayer, s.TableLayer));
                }

                // 객체 위 번호·문자
                foreach (var it in list)
                {
                    if (!s.Number && !s.LabelObjects) continue;
                    string layer = s.LabelLayerSame ? it.Layer : s.TextLayer;
                    var c = new Point3d((it.Ext.MinPoint.X + it.Ext.MaxPoint.X) / 2,
                        s.LabelPos == LabelPosKind.Top ? it.Ext.MaxPoint.Y + lh : (it.Ext.MinPoint.Y + it.Ext.MaxPoint.Y) / 2, 0);
                    double y = c.Y;
                    if (s.Number)
                    {
                        string t = s.NumFormat == NumFormat.Paren ? "(" + it.No + ")" : s.NumFormat == NumFormat.Bracket ? "[" + it.No + "]" : it.No;
                        QtyTable.Text(tr, new Point3d(c.X, y, 0), lh, s.WidthFactor, t, layer);
                        if (s.NumFormat == NumFormat.Circle)
                            Acad.Add(tr, new Circle(new Point3d(c.X, y, 0), Vector3d.ZAxis, Math.Max(lh * 0.9, QtyTable.TextWidth(t, lh, s.WidthFactor) / 2 + lh * 0.3)), layer);
                        y -= lh * 1.8;
                    }
                    if (s.LabelObjects)
                    {
                        if (s.GroupBy == SeatGroupBy.Layer) { QtyTable.Text(tr, new Point3d(c.X, y, 0), lh * 0.8, s.WidthFactor, it.Layer, layer); y -= lh * 1.4; }
                        QtyTable.Text(tr, new Point3d(c.X, y, 0), lh * 0.8, s.WidthFactor, "A=" + A(it.Area) + unitHead, layer); y -= lh * 1.4;
                        if (s.ShowLength && !double.IsNaN(it.Length)) QtyTable.Text(tr, new Point3d(c.X, y, 0), lh * 0.8, s.WidthFactor, "L=" + L(it.Length) + "m", layer);
                    }
                }
                if (s.GroupTable) QtyTable.Group(tr, made, "다온CAD 면적표");
                tr.Commit();
            }
            Acad.Write($"\n면적 표: 객체 {list.Count}개, 합계 {A(list.Sum(x => x.Area))}{unitHead}" +
                       (subtracted > 0 ? $", 포함 객체 {subtracted}개 면적 뺌" : "") +
                       (skipped > 0 ? $", 닫히지 않아 제외 {skipped}개" : "") + (locked > 0 ? $", 잠긴 레이어 제외 {locked}개" : "") + ".");
        }

        private static string Letters(int i)
        {
            string r = "";
            i = Math.Max(0, i);
            do { r = (char)('A' + i % 26) + r; i = i / 26 - 1; } while (i >= 0);
            return r;
        }

        // ── DQ002 ─────────────────────────────────────────────────
        [CommandMethod("DAONCAD", "DQ002", CommandFlags.Modal)]
        public void Slat()
        {
            const string code = "DQ002";
            var s = SettingsStore.Load<SlatSettings>(code);
            if (SettingsDialog.Show(code, "건축 슬래브 면적 집계 표", "선택한 슬래브(닫힌 객체)의 단변·장변과 면적을 산출 근거 표로 그립니다.\n직사각형이 아니면 √면적을 단변·장변으로 씁니다. 객체 안의 문자는 기호로 표에 들어갑니다.", s,
                    new[] { new DialogAction("go", "객체 선택") }) == null) return;
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n슬래브 객체(닫힌 폴리선·원·해치) 선택 (안의 기호 문자도 함께 선택 가능): " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE,POLYLINE,CIRCLE,HATCH,REGION,TEXT,MTEXT") }));
            if (sel.Status != PromptStatus.OK) return;
            var ids = sel.Value.GetObjectIds();

            var items = new List<Item>();
            var texts = new List<(Point2d p, string t)>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                for (int i = 0; i < ids.Length; i++)
                {
                    var e = tr.GetObject(ids[i], OpenMode.ForRead) as Entity;
                    if (e is DBText dt) { texts.Add((new Point2d(dt.Position.X, dt.Position.Y), dt.TextString)); continue; }
                    if (e is MText mt) { texts.Add((new Point2d(mt.Location.X, mt.Location.Y), mt.Text)); continue; }
                    if (e == null || !AreaGeom.TryArea(e, out double a)) continue;
                    var ext = AreaGeom.Ext(e);
                    if (ext == null) continue;
                    var it = new Item { Id = ids[i], SelIndex = i, Layer = e.Layer, Area = a, Ext = ext.Value, Ring = AreaGeom.Ring(e) };
                    it.IsRect = AreaGeom.Rect(e, out it.RectA, out it.RectB);
                    items.Add(it);
                }
                tr.Commit();
            }
            if (items.Count == 0) { Acad.Write("\n면적을 구할 닫힌 객체가 없습니다."); return; }
            foreach (var it in items)
                if (it.Ring != null)
                {
                    var inside = texts.Where(t => AreaGeom.Inside(it.Ring, t.p)).Select(t => t.t.Trim()).Where(t => t.Length > 0).ToList();
                    it.Symbol = string.Join(" ", inside);
                }

            double h = s.TextHeight > 0 ? s.TextHeight : 2.5;
            var list = s.Order == SlatOrder.BySelection ? items.OrderBy(x => x.SelIndex).ToList()
                : items.OrderBy(x => -Math.Round(x.Ext.MaxPoint.Y / h, 0)).ThenBy(x => x.Ext.MinPoint.X).ToList();
            string Len(double drawingLen) => AreaFmt.Num(AreaFmt.LenConvert(AreaFmt.ToM(drawingLen, s.Scale), s.LenUnit), s.Decimals, s.Thousands);
            string Ar(double drawingArea) => AreaFmt.Area(AreaFmt.ToSqm(drawingArea, s.Scale), s.Unit, s.Decimals, s.Thousands, RoundKind.Round, false, 0, false);
            string unitHead = s.Unit == AreaUnitKind.SqmPy ? "㎡(py)" : AreaFmt.UnitText(s.Unit);
            string lu = AreaFmt.LenText(s.LenUnit);

            var header = new[] { "번호", "기호", "단변(" + lu + ")", "장변(" + lu + ")", "면적(" + unitHead + ")", "비고" };
            var rows = new List<string[]>();
            int no = 1;
            foreach (var it in list)
            {
                double a = it.IsRect ? it.RectA : Math.Sqrt(it.Area), b = it.IsRect ? it.RectB : Math.Sqrt(it.Area);
                rows.Add(new[] { (no++).ToString(CultureInfo.InvariantCulture), it.Symbol, Len(a), Len(b), Ar(it.Area), it.IsRect ? "" : "√면적" });
            }
            rows.Add(new[] { "합계", "", "", "", Ar(list.Sum(x => x.Area)), list.Count + "개" });

            var ins = Acad.GetPoint("표 삽입점(왼쪽 위) 지정: ");
            if (ins == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, s.TextStyle);
                Acad.EnsureLayer(tr, s.TextLayer, 7);
                Acad.EnsureLayer(tr, s.TableLayer, 8);
                var made = QtyTable.Draw(tr, ins.Value, header, rows, new[] { false, false, true, true, true, false }, h, s.WidthFactor, s.TextLayer, s.TableLayer);
                if (s.LabelObjects)
                    foreach (var it in list)
                    {
                        double a = it.IsRect ? it.RectA : Math.Sqrt(it.Area), b = it.IsRect ? it.RectB : Math.Sqrt(it.Area);
                        var c = new Point3d((it.Ext.MinPoint.X + it.Ext.MaxPoint.X) / 2, (it.Ext.MinPoint.Y + it.Ext.MaxPoint.Y) / 2 - h * 1.5, 0);
                        QtyTable.Text(tr, c, h * 0.8, s.WidthFactor, Len(a) + "×" + Len(b) + "=" + Ar(it.Area) + unitHead, s.TextLayer);
                    }
                if (s.GroupTable) QtyTable.Group(tr, made, "다온CAD 슬래브 면적표");
                tr.Commit();
            }
            Acad.Write($"\n슬래브 면적 표: 객체 {list.Count}개 (직사각형 {list.Count(x => x.IsRect)}개), 합계 {Ar(list.Sum(x => x.Area))}{unitHead}.");
        }

        // ── DQ003 ─────────────────────────────────────────────────
        [CommandMethod("DAONCAD", "DQ003", CommandFlags.Modal)]
        public void Diva()
        {
            const string code = "DQ003";
            var s = SettingsStore.Load<DivaSettings>(code);
            if (SettingsDialog.Show(code, "면적 분할", "닫힌 폴리선을 지정 개수로 등분하거나 지정 면적씩 자릅니다.\n분할선은 지정한 두 점과 나란하고, 두 점을 지정한 쪽에서부터 자르기 시작합니다.", s,
                    new[] { new DialogAction("go", "폴리선 선택") }) == null) return;
            if (s.Mode == DivaMode.Count && s.Count < 2) { Acad.Write("\n개수는 2 이상이어야 합니다."); return; }
            if (s.Mode == DivaMode.Area && s.TargetArea <= 0) { Acad.Write("\n분할 면적은 0보다 커야 합니다."); return; }

            var opt = new PromptEntityOptions("\n분할할 닫힌 폴리선 선택: ");
            opt.SetRejectMessage("\n폴리선만 선택할 수 있습니다 (원은 폴리선으로 바꾼 뒤 사용).");
            opt.AddAllowedClass(typeof(Polyline), true);
            var pr = Acad.Ed.GetEntity(opt);
            if (pr.Status != PromptStatus.OK) return;

            List<Point2d> poly; double elev; string srcLayer;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var pl = (Polyline)tr.GetObject(pr.ObjectId, OpenMode.ForRead);
                if (!AreaGeom.TryArea(pl, out _)) { Acad.Write("\n닫힌 폴리선이 아닙니다."); return; }
                if (!pl.Normal.IsParallelTo(Vector3d.ZAxis)) { Acad.Write("\n평면(XY)에 있는 폴리선만 분할할 수 있습니다."); return; }
                poly = AreaGeom.Ring(pl);
                elev = pl.Elevation; srcLayer = pl.Layer;
                tr.Commit();
            }
            if (poly.Count > 1 && poly[0].GetDistanceTo(poly[poly.Count - 1]) < 1e-9) poly.RemoveAt(poly.Count - 1);
            if (poly.Count < 3) return;

            var p1 = Acad.GetPoint("분할 기준선 시작점 지정 (자르기 시작할 쪽에): ");
            if (p1 == null) return;
            var p2 = Acad.GetPoint("분할 기준선 끝점 지정: ", p1.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem.Inverse()));
            if (p2 == null) return;
            var d = new Vector2d(p2.Value.X - p1.Value.X, p2.Value.Y - p1.Value.Y);
            if (d.Length < 1e-9) { Acad.Write("\n두 점이 같습니다."); return; }
            d = d.GetNormal();
            var n = new Vector2d(-d.Y, d.X);
            double ProjN(Point2d p) => p.X * n.X + p.Y * n.Y;
            double tmin = poly.Min(ProjN), tmax = poly.Max(ProjN);
            double sMid = ((p1.Value.X + p2.Value.X) / 2) * n.X + ((p1.Value.Y + p2.Value.Y) / 2) * n.Y;
            if (Math.Abs(sMid - tmax) < Math.Abs(sMid - tmin)) { n = n.Negate(); double a0 = tmin; tmin = -tmax; tmax = -a0; }

            double total = Math.Abs(SignedArea(poly));
            double unitsPerM = AreaFmt.UnitsPerMeter(s.Scale);
            var targets = new List<double>();
            if (s.Mode == DivaMode.Count) for (int k = 1; k < s.Count; k++) targets.Add(total * k / s.Count);
            else
            {
                double step = s.TargetArea * unitsPerM * unitsPerM;
                if (step >= total) { Acad.Write($"\n분할 면적이 전체 면적({AreaFmt.Num(AreaFmt.ToSqm(total, s.Scale), 2, true)}㎡)보다 크거나 같습니다."); return; }
                for (double acc = step; acc < total - 1e-9 * total; acc += step) targets.Add(acc);
            }

            // 면적 A(t) = poly ∩ {p·n ≤ t} 를 이분법으로 맞춘다
            var cuts = new List<double>();
            foreach (var target in targets)
            {
                double lo = tmin, hi = tmax;
                for (int it = 0; it < 80; it++)
                {
                    double mid = (lo + hi) / 2;
                    if (Math.Abs(SignedArea(Clip(poly, n, mid, true))) < target) lo = mid; else hi = mid;
                }
                cuts.Add((lo + hi) / 2);
            }
            var bounds = new List<double> { tmin - 1 };
            bounds.AddRange(cuts);
            bounds.Add(tmax + 1);
            var pieces = new List<List<Point2d>>();
            for (int i = 0; i + 1 < bounds.Count; i++)
                pieces.Add(Clip(Clip(poly, n, bounds[i + 1], true), n, bounds[i], false));

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, s.TextStyle);
                Acad.EnsureLayer(tr, s.Layer, (short)(s.Color >= 1 && s.Color <= 255 ? s.Color : 1));
                if (s.Output == DivaOutput.Lines)
                {
                    foreach (var t in cuts)
                        foreach (var (a, b) in Chords(poly, n, d, t))
                        {
                            var ln = new Line(new Point3d(a.X, a.Y, elev), new Point3d(b.X, b.Y, elev));
                            Color(ln, s.Color);
                            Acad.Add(tr, ln, s.Layer);
                        }
                }
                else
                {
                    foreach (var pc in pieces)
                    {
                        var clean = Clean(pc);
                        if (clean.Count < 3) continue;
                        var pl = new Polyline();
                        for (int i = 0; i < clean.Count; i++) pl.AddVertexAt(i, clean[i], 0, 0, 0);
                        pl.Closed = true; pl.Elevation = elev;
                        Color(pl, s.Color);
                        Acad.Add(tr, pl, s.Layer);
                    }
                }
                if (s.Label)
                {
                    double th = s.TextHeight > 0 ? s.TextHeight : 2.5;
                    foreach (var pc in pieces)
                    {
                        double a = Math.Abs(SignedArea(pc));
                        if (a < 1e-12) continue;
                        var c = Centroid(pc);
                        string txt = (s.Prefix ?? "") + AreaFmt.Area(AreaFmt.ToSqm(a, s.Scale), s.Unit, s.Decimals, true, RoundKind.Round, false, 0) + (s.Suffix ?? "");
                        QtyTable.Text(tr, new Point3d(c.X, c.Y, elev), th, s.WidthFactor, txt, s.Layer);
                    }
                }
                tr.Commit();
            }
            double lastSqm = AreaFmt.ToSqm(Math.Abs(SignedArea(pieces[pieces.Count - 1])), s.Scale);
            Acad.Write($"\n면적 분할: 전체 {AreaFmt.Num(AreaFmt.ToSqm(total, s.Scale), 2, true)}㎡ → {pieces.Count}개" +
                       (s.Mode == DivaMode.Area ? $" ({AreaFmt.Num(s.TargetArea, 2, true)}㎡ × {pieces.Count - 1}, 나머지 {AreaFmt.Num(lastSqm, 2, true)}㎡)" : "") +
                       (s.Output == DivaOutput.Regions ? ", 폴리선 영역으로 작성 (원본 유지)" : ", 분할선 작성") + ".");
        }

        private static void Color(Entity e, int aci)
        {
            if (aci >= 0 && aci < 256) e.ColorIndex = aci;
        }

        /// <summary>반평면 자르기 (Sutherland–Hodgman). keepBelow면 p·n ≤ t 쪽, 아니면 p·n ≥ t 쪽.</summary>
        private static List<Point2d> Clip(List<Point2d> poly, Vector2d n, double t, bool keepBelow)
        {
            var res = new List<Point2d>();
            if (poly.Count == 0) return res;
            double sgn = keepBelow ? 1 : -1;
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % poly.Count];
                double da = sgn * (a.X * n.X + a.Y * n.Y - t), db = sgn * (b.X * n.X + b.Y * n.Y - t);
                bool ina = da <= 0, inb = db <= 0;
                if (ina) res.Add(a);
                if (ina != inb)
                {
                    double k = da / (da - db);
                    res.Add(new Point2d(a.X + (b.X - a.X) * k, a.Y + (b.Y - a.Y) * k));
                }
            }
            return res;
        }

        /// <summary>선 p·n = t 가 다각형 안을 지나는 구간들</summary>
        private static List<(Point2d a, Point2d b)> Chords(List<Point2d> poly, Vector2d n, Vector2d d, double t)
        {
            var hits = new List<Point2d>();
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % poly.Count];
                double da = a.X * n.X + a.Y * n.Y - t, db = b.X * n.X + b.Y * n.Y - t;
                if ((da < 0 && db >= 0) || (da >= 0 && db < 0))
                {
                    double k = da / (da - db);
                    hits.Add(new Point2d(a.X + (b.X - a.X) * k, a.Y + (b.Y - a.Y) * k));
                }
            }
            var sorted = hits.OrderBy(p => p.X * d.X + p.Y * d.Y).ToList();
            var res = new List<(Point2d, Point2d)>();
            for (int i = 0; i + 1 < sorted.Count; i += 2)
                if (sorted[i].GetDistanceTo(sorted[i + 1]) > 1e-9) res.Add((sorted[i], sorted[i + 1]));
            return res;
        }

        private static List<Point2d> Clean(List<Point2d> pts)
        {
            var r = new List<Point2d>();
            foreach (var p in pts) if (r.Count == 0 || r[r.Count - 1].GetDistanceTo(p) > 1e-9) r.Add(p);
            if (r.Count > 1 && r[0].GetDistanceTo(r[r.Count - 1]) < 1e-9) r.RemoveAt(r.Count - 1);
            return r;
        }

        private static double SignedArea(List<Point2d> p)
        {
            double a = 0;
            for (int i = 0; i < p.Count; i++) { var q = p[i]; var r = p[(i + 1) % p.Count]; a += q.X * r.Y - r.X * q.Y; }
            return a / 2;
        }

        private static Point2d Centroid(List<Point2d> p)
        {
            double a = 0, cx = 0, cy = 0;
            for (int i = 0; i < p.Count; i++)
            {
                var q = p[i]; var r = p[(i + 1) % p.Count];
                double c = q.X * r.Y - r.X * q.Y;
                a += c; cx += (q.X + r.X) * c; cy += (q.Y + r.Y) * c;
            }
            if (Math.Abs(a) < 1e-12) return new Point2d(p.Average(x => x.X), p.Average(x => x.Y));
            return new Point2d(cx / (3 * a), cy / (3 * a));
        }
    }
}

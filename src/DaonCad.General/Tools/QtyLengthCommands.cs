using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tools.QtyLengthCommands))]

namespace DaonCad.General.Tools
{
    // ── 길이 문자 표기 공통 ─────────────────────────────────────────

    public enum LabelAt
    {
        [Label("객체 중간 점")] Mid,
        [Label("사용자 지정 (점마다 클릭)")] User,
        [Label("선 시작점")] Start,
        [Label("선 끝점")] End,
    }

    public enum LabelSide
    {
        [Label("선 위")] Above,
        [Label("선 아래")] Below,
        [Label("선 중심")] Center,
    }

    public enum LabelDir
    {
        [Label("선 방향대로")] Along,
        [Label("수평")] Horizontal,
    }

    public enum HAlignKind
    {
        [Label("왼쪽")] Left,
        [Label("가운데")] Center,
        [Label("오른쪽")] Right,
    }

    public enum LenCond
    {
        [Label("이상 (≥)")] Ge,
        [Label("이하 (≤)")] Le,
        [Label("초과 (>)")] Gt,
        [Label("미만 (<)")] Lt,
        [Label("같음 (=)")] Eq,
    }

    public enum ExtraKind
    {
        [Label("없음")] None,
        [Label("입력 문자")] Text,
        [Label("레이어 이름")] Layer,
    }

    internal static class LenLabel
    {
        public const string CurveTypes = "LINE,LWPOLYLINE,POLYLINE,ARC,CIRCLE,ELLIPSE,SPLINE";

        public static double Len(Curve c)
        {
            try { return c.GetDistanceAtParameter(c.EndParam) - c.GetDistanceAtParameter(c.StartParam); }
            catch { return double.NaN; }
        }

        public static string Fmt(double drawingLen, double scale, int dec, bool th, RoundKind r, bool useStep, double step)
            => AreaFmt.Num(AreaFmt.Apply(AreaFmt.ToM(drawingLen, scale), dec, r, useStep, step), dec, th);

        /// <summary>표기 위치: 점, 진행 방향, 길이, 호 반지름(호 구간이면)</summary>
        public static List<(Point3d p, Vector3d dir, double len, double radius)> Spots(Curve c, bool perSegment, LabelAt at)
        {
            var res = new List<(Point3d, Vector3d, double, double)>();
            if (perSegment && c is Polyline pl)
            {
                int n = pl.Closed ? pl.NumberOfVertices : pl.NumberOfVertices - 1;
                for (int i = 0; i < n; i++)
                {
                    double l = pl.GetDistanceAtParameter(i + 1 == pl.NumberOfVertices ? pl.EndParam : i + 1) - pl.GetDistanceAtParameter(i);
                    if (l < 1e-9) continue;
                    double r = 0;
                    if (Math.Abs(pl.GetBulgeAt(i)) > 1e-9) r = pl.GetArcSegment2dAt(i).Radius;
                    double mid = pl.GetDistanceAtParameter(i) + l / 2;
                    var prm = pl.GetParameterAtDistance(mid);
                    res.Add((pl.GetPointAtParameter(prm), pl.GetFirstDerivative(prm), l, r));
                }
                return res;
            }
            double len = Len(c);
            if (double.IsNaN(len)) return res;
            double param = at == LabelAt.Start ? c.StartParam : at == LabelAt.End ? c.EndParam : c.GetParameterAtDistance(c.GetDistanceAtParameter(c.StartParam) + len / 2);
            double rad = c is Arc a ? a.Radius : 0;
            Vector3d dir;
            try { dir = c.GetFirstDerivative(param); } catch { dir = Vector3d.XAxis; }
            res.Add((c.GetPointAtParameter(param), dir, len, rad));
            return res;
        }

        /// <summary>선 옆 문자. 선 위/아래/중심, 선 방향/수평, 뒤집기, 정렬. 만든 문자 Id.</summary>
        public static ObjectId Put(Transaction tr, Point3d p, Vector3d dir, string text, double h, double wf, double gap,
            LabelSide side, LabelDir dmode, bool flip, HAlignKind align, string layer, Entity colorFrom, bool below = false)
        {
            double ang = dmode == LabelDir.Along && dir.Length > 1e-12 ? Math.Atan2(dir.Y, dir.X) : 0;
            if (dmode == LabelDir.Along)
            {
                while (ang > Math.PI / 2 + 1e-9) ang -= Math.PI;
                while (ang <= -Math.PI / 2 + 1e-9) ang += Math.PI;
            }
            if (flip) ang += Math.PI;
            var nrm = new Vector3d(-Math.Sin(ang), Math.Cos(ang), 0);
            var s = below ? (side == LabelSide.Above ? LabelSide.Below : LabelSide.Above) : side;
            TextVerticalMode vm = TextVerticalMode.TextVerticalMid;
            var pos = p;
            if (s == LabelSide.Above) { pos = p + nrm * gap; vm = TextVerticalMode.TextBottom; }
            else if (s == LabelSide.Below) { pos = p - nrm * gap; vm = TextVerticalMode.TextTop; }
            var hm = align == HAlignKind.Left ? TextHorizontalMode.TextLeft : align == HAlignKind.Right ? TextHorizontalMode.TextRight : TextHorizontalMode.TextCenter;
            var id = Acad.AddText(tr, pos, h, text, layer, ang, hm, vm);
            var t = (DBText)tr.GetObject(id, OpenMode.ForWrite);
            if (wf > 0 && Math.Abs(wf - 1) > 1e-9) t.WidthFactor = wf;
            if (colorFrom != null) t.Color = colorFrom.Color;
            return id;
        }

        public static bool Pass(double v, LenCond op, double target)
        {
            const double e = 1e-9;
            switch (op)
            {
                case LenCond.Ge: return v >= target - e;
                case LenCond.Le: return v <= target + e;
                case LenCond.Gt: return v > target + e;
                case LenCond.Lt: return v < target - e;
                default: return Math.Abs(v - target) <= Math.Max(e, Math.Abs(target) * 1e-9);
            }
        }

        public static ObjectId[] DropLocked(Transaction tr, IEnumerable<ObjectId> ids, out int locked)
        {
            int n = 0;
            var res = ids.Where(id =>
            {
                var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (e == null) return false;
                var lr = (LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForRead);
                if (lr.IsLocked) { n++; return false; }
                return true;
            }).ToArray();
            locked = n;
            return res;
        }

        public static void SetText(Entity e, string s)
        {
            if (e is DBText t) t.TextString = s;
            else if (e is MText m) m.Contents = s;
        }

        public static string GetText(Entity e) => e is DBText t ? t.TextString : e is MText m ? m.Text : null;

        /// <summary>문자 안의 첫 숫자 (천 단위 쉼표 허용)</summary>
        public static double? Number(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            var m = Regex.Match(s, @"-?\d{1,3}(,\d{3})+(\.\d+)?|-?\d+(\.\d+)?");
            if (!m.Success) return null;
            return double.TryParse(m.Value.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : (double?)null;
        }
    }

    // ── 설정 ─────────────────────────────────────────────────────

    public sealed class CurveLengthSettings
    {
        [Setting("산출 축척", "선 길이", Column = 0, Options = AreaFmt.ScaleOptions, Tip = AreaFmt.ScaleTip)] public double Scale { get; set; } = 1000;
        [Setting("소수 자리", "선 길이", Column = 0)] public int Decimals { get; set; } = 2;
        [Setting("천 단위 구분 기호", "선 길이", Column = 0)] public bool Thousands { get; set; } = true;
        [Setting("소수 적용", "선 길이", Column = 0)] public RoundKind Round { get; set; } = RoundKind.Round;
        [Setting("단위값 적용", "선 길이", Column = 0)] public bool UseStep { get; set; } = false;
        [Setting("단위값", "선 길이", Column = 0, EnableIf = "UseStep")] public double Step { get; set; } = 5;
        [Setting("머리말", "선 길이", Column = 0)] public string Prefix { get; set; } = "L=";
        [Setting("꼬리말", "선 길이", Column = 0)] public string Suffix { get; set; } = "";

        [Setting("선과 간격", "문자 표기", Column = 1, EnableIf = "Side=Above|Below")] public double Gap { get; set; } = 0.5;
        [Setting("문자 위치", "문자 표기", Column = 1)] public LabelAt At { get; set; } = LabelAt.Mid;
        [Setting("문자 정렬", "문자 표기", Column = 1)] public HAlignKind Align { get; set; } = HAlignKind.Center;
        [Setting("문자 표기", "문자 표기", Column = 1)] public LabelSide Side { get; set; } = LabelSide.Above;
        [Setting("문자 방향", "문자 표기", Column = 1, EnableIf = "At=Mid|Start|End")] public LabelDir Dir { get; set; } = LabelDir.Along;
        [Setting("방향 뒤집기 (+180°)", "문자 표기", Column = 1)] public bool Flip { get; set; } = false;
        [Setting("아래 추가", "문자 표기", Column = 1, EnableIf = "Side=Above|Below")] public ExtraKind Extra { get; set; } = ExtraKind.None;
        [Setting("추가 문자", "문자 표기", Column = 1, EnableIf = "Extra=Text")] public string ExtraText { get; set; } = "";

        [Setting("글꼴 (문자 스타일)", "문자 설정", Column = 1, Pick = PickKind.TextStyle)] public string TextStyle { get; set; } = "";
        [Setting("높이", "문자 설정", Column = 1, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("폭", "문자 설정", Column = 1)] public double WidthFactor { get; set; } = 1.0;
        [Setting("레이어·색상은 선택 객체와 동일", "문자 설정", Column = 1)] public bool LayerSame { get; set; } = true;
        [Setting("레이어", "문자 설정", Column = 1, EnableIf = "!LayerSame", Pick = PickKind.Layer)] public string Layer { get; set; } = "DC-길이";

        [Setting("잠긴 레이어 객체 제외", "기타 설정", Column = 2)] public bool ExcludeLocked { get; set; } = true;
        [Setting("폴리선은 꺾인 구간마다 길이 표기", "기타 설정", Column = 2)] public bool PerSegment { get; set; } = false;
        [Setting("호·폴리선 호 반지름 쓰기", "기타 설정", Column = 2)] public bool Radius { get; set; } = false;
        [Setting("반지름 머리말", "기타 설정", Column = 2, EnableIf = "Radius")] public string RPrefix { get; set; } = "R=";
        [Setting("반지름 꼬리말", "기타 설정", Column = 2, EnableIf = "Radius")] public string RSuffix { get; set; } = "";
        [Setting("지정 길이 조건 객체에만 표기", "기타 설정", Column = 2)] public bool Cond { get; set; } = false;
        [Setting("지정 길이 (m)", "기타 설정", Column = 2, EnableIf = "Cond")] public double CondLen { get; set; } = 100;
        [Setting("조건", "기타 설정", Column = 2, EnableIf = "Cond")] public LenCond CondOp { get; set; } = LenCond.Ge;
        [Setting("객체 레이어 표기", "기타 설정", Column = 2)] public bool ShowLayer { get; set; } = false;
        [Setting("사이 문자", "기타 설정", Column = 2, EnableIf = "ShowLayer")] public string Sep { get; set; } = " : ";
        [Setting("길이별 레이어 만들기 (객체 이동)", "기타 설정", Column = 2, EnableIf = "!PerSegment")] public bool LayerByLength { get; set; } = false;
        [Setting("만들 레이어 머리말", "기타 설정", Column = 2, EnableIf = "LayerByLength,!PerSegment")] public string LayerPrefix { get; set; } = "L_";
    }

    public sealed class QclSettings
    {
        [Setting("산출 축척", "선 길이", Options = AreaFmt.ScaleOptions, Tip = AreaFmt.ScaleTip)] public double Scale { get; set; } = 1000;
        [Setting("소수 자리", "선 길이")] public int Decimals { get; set; } = 2;
        [Setting("천 단위 구분 기호", "선 길이")] public bool Thousands { get; set; } = true;
        [Setting("소수 적용", "선 길이")] public RoundKind Round { get; set; } = RoundKind.Round;
        [Setting("단위값 적용", "선 길이")] public bool UseStep { get; set; } = false;
        [Setting("단위값", "선 길이", EnableIf = "UseStep")] public double Step { get; set; } = 5;
        [Setting("머리말", "선 길이")] public string Prefix { get; set; } = "L=";
        [Setting("꼬리말", "선 길이")] public string Suffix { get; set; } = "";
        [Setting("잠긴 레이어 객체 제외", "선 길이")] public bool ExcludeLocked { get; set; } = true;
        [Setting("폴리선은 꺾인 구간마다 길이 표기", "선 길이")] public bool PerSegment { get; set; } = false;
        [Setting("객체 레이어 표기", "선 길이")] public bool ShowLayer { get; set; } = false;
        [Setting("사이 문자", "선 길이", EnableIf = "ShowLayer")] public string Sep { get; set; } = " : ";

        [Setting("선과 간격", "문자", Column = 1)] public double Gap { get; set; } = 0.5;
        [Setting("문자 위치", "문자", Column = 1)] public QclAt At { get; set; } = QclAt.Mid;
        [Setting("문자 정렬", "문자", Column = 1)] public HAlignKind Align { get; set; } = HAlignKind.Center;
        [Setting("글꼴 (문자 스타일)", "문자", Column = 1, Pick = PickKind.TextStyle)] public string TextStyle { get; set; } = "";
        [Setting("높이", "문자", Column = 1, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("폭", "문자", Column = 1)] public double WidthFactor { get; set; } = 1.0;
        [Setting("레이어·색상은 객체와 동일", "문자", Column = 1)] public bool LayerSame { get; set; } = true;
        [Setting("레이어", "문자", Column = 1, EnableIf = "!LayerSame", Pick = PickKind.Layer)] public string Layer { get; set; } = "DC-길이";
    }

    public enum QclAt
    {
        [Label("객체 중간 점")] Mid,
        [Label("선 시작점")] Start,
        [Label("선 끝점")] End,
    }

    public sealed class QtlSettings
    {
        [Setting("산출 축척", "선 길이 합", Options = AreaFmt.ScaleOptions, Tip = AreaFmt.ScaleTip)] public double Scale { get; set; } = 1000;
        [Setting("소수 자리", "선 길이 합")] public int Decimals { get; set; } = 2;
        [Setting("천 단위 기호", "선 길이 합")] public bool Thousands { get; set; } = true;
        [Setting("소수 적용", "선 길이 합")] public RoundKind Round { get; set; } = RoundKind.Round;
        [Setting("머리말", "선 길이 합", EnableIf = "!Formula")] public string Prefix { get; set; } = "L=";
        [Setting("꼬리말", "선 길이 합", EnableIf = "!Formula")] public string Suffix { get; set; } = "m";
        [Setting("잠긴 레이어 객체 제외", "선 길이 합")] public bool ExcludeLocked { get; set; } = true;

        [Setting("문자 높이", "결과 문자 쓰기/수정", Column = 1, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("지정 레이어에 쓰기 (해제 = 현재 레이어)", "결과 문자 쓰기/수정", Column = 1)] public bool UseLayer { get; set; } = false;
        [Setting("레이어", "결과 문자 쓰기/수정", Column = 1, EnableIf = "UseLayer", Pick = PickKind.Layer)] public string Layer { get; set; } = "DC-길이합";
        [Setting("수정 시 색상 변경", "결과 문자 쓰기/수정", Column = 1)] public bool ModifyColor { get; set; } = false;
        [Setting("변경 색상 (ACI)", "결과 문자 쓰기/수정", Column = 1, EnableIf = "ModifyColor")] public int Color { get; set; } = 1;
        [Setting("산출식 함께 쓰기 (1.00 + 2.00 = 3.00)", "결과 문자 쓰기/수정", Column = 1)] public bool Formula { get; set; } = false;

        [Setting("객체에 길이 문자 쓰기", "객체에 길이 문자 쓰기", Column = 1)] public bool LabelObjects { get; set; } = false;
        [Setting("문자 높이", "객체에 길이 문자 쓰기", Column = 1, EnableIf = "LabelObjects", Pick = PickKind.TextHeight)] public double LabelHeight { get; set; } = 2.0;
        [Setting("레이어", "객체에 길이 문자 쓰기", Column = 1, EnableIf = "LabelObjects", Pick = PickKind.Layer)] public string LabelLayer { get; set; } = "DC-길이";
        [Setting("선과 간격", "객체에 길이 문자 쓰기", Column = 1, EnableIf = "LabelObjects")] public double Gap { get; set; } = 0.5;
        [Setting("폴리선은 꺾인 구간마다 길이 표기", "객체에 길이 문자 쓰기", Column = 1, EnableIf = "LabelObjects")] public bool PerSegment { get; set; } = false;

        /// <summary>마지막 결과 방식 (문자 수정 모드 유지)</summary>
        public bool ModifyMode { get; set; } = false;
    }

    public sealed class ClttSettings
    {
        [Setting("산출 축척", "설정", Options = AreaFmt.ScaleOptions, Tip = AreaFmt.ScaleTip)] public double Scale { get; set; } = 1000;
        [Setting("소수 자리", "설정")] public int Decimals { get; set; } = 2;
        [Setting("천 단위 기호", "설정")] public bool Thousands { get; set; } = true;
        [Setting("소수 적용", "설정")] public RoundKind Round { get; set; } = RoundKind.Round;
        [Setting("머리말", "설정")] public string Prefix { get; set; } = "";
        [Setting("꼬리말", "설정")] public string Suffix { get; set; } = "";
        [Setting("여러 객체 윈도우 선택 허용 (길이 합산)", "설정")] public bool Multi { get; set; } = false;
    }

    public sealed class CltSettings
    {
        [Setting("레이어별 구분", "필터", Column = 0)] public bool ByLayer { get; set; } = true;
        [Setting("특정 레이어만 (쉼표, 비우면 모두)", "필터", Column = 0, EnableIf = "ByLayer", Pick = PickKind.Layer)] public string Layers { get; set; } = "";
        [Setting("선종류별 구분", "필터", Column = 0)] public bool ByLinetype { get; set; } = false;
        [Setting("특정 선종류만 (쉼표, 비우면 모두)", "필터", Column = 0, EnableIf = "ByLinetype")] public string Linetypes { get; set; } = "";
        [Setting("색상별 구분", "필터", Column = 0)] public bool ByColor { get; set; } = false;
        [Setting("특정 색상만 (번호 쉼표, 비우면 모두)", "필터", Column = 0, EnableIf = "ByColor")] public string Colors { get; set; } = "";

        [Setting("선", "객체 종류", Column = 0)] public bool UseLine { get; set; } = true;
        [Setting("폴리선 (2D·3D)", "객체 종류", Column = 0)] public bool UsePolyline { get; set; } = true;
        [Setting("호", "객체 종류", Column = 0)] public bool UseArc { get; set; } = true;
        [Setting("원", "객체 종류", Column = 0)] public bool UseCircle { get; set; } = true;
        [Setting("타원", "객체 종류", Column = 0)] public bool UseEllipse { get; set; } = true;
        [Setting("스플라인", "객체 종류", Column = 0)] public bool UseSpline { get; set; } = true;
        [Setting("잠긴 레이어 객체 제외", "객체 종류", Column = 0)] public bool ExcludeLocked { get; set; } = true;

        [Setting("산출 축척", "산출 설정", Column = 1, Options = AreaFmt.ScaleOptions, Tip = AreaFmt.ScaleTip)] public double Scale { get; set; } = 1000;
        [Setting("소수 자리", "산출 설정", Column = 1)] public int Decimals { get; set; } = 2;
        [Setting("천 단위 구분 기호", "산출 설정", Column = 1)] public bool Thousands { get; set; } = true;
        [Setting("소수 적용", "산출 설정", Column = 1)] public RoundKind Round { get; set; } = RoundKind.Round;
        [Setting("단위값 적용", "산출 설정", Column = 1)] public bool UseStep { get; set; } = false;
        [Setting("단위값", "산출 설정", Column = 1, EnableIf = "UseStep")] public double Step { get; set; } = 5;

        [Setting("도면에 객체 길이 표기", "도면에 길이 표기", Column = 1)] public bool LabelObjects { get; set; } = false;
        [Setting("폴리선 꺾인 구간마다", "도면에 길이 표기", Column = 1, EnableIf = "LabelObjects")] public bool PerSegment { get; set; } = false;
        [Setting("길이 문자 레이어는 객체와 동일", "도면에 길이 표기", Column = 1, EnableIf = "LabelObjects")] public bool LabelLayerSame { get; set; } = true;
        [Setting("길이 문자 높이", "도면에 길이 표기", Column = 1, EnableIf = "LabelObjects", Pick = PickKind.TextHeight)] public double LabelHeight { get; set; } = 2.0;
        [Setting("선과 문자 간격", "도면에 길이 표기", Column = 1, EnableIf = "LabelObjects")] public double Gap { get; set; } = 0.5;
        [Setting("길이 머리말", "도면에 길이 표기", Column = 1, EnableIf = "LabelObjects")] public string Prefix { get; set; } = "";
        [Setting("길이 꼬리말", "도면에 길이 표기", Column = 1, EnableIf = "LabelObjects")] public string Suffix { get; set; } = "";

        [Setting("표에 종류별 개수", "표 설정", Column = 2)] public bool CountCol { get; set; } = true;
        [Setting("표에 산출 근거 표시", "표 설정", Column = 2)] public bool BasisCol { get; set; } = false;
        [Setting("산출 근거 폭 (문자 높이 배수)", "표 설정", Column = 2, EnableIf = "BasisCol")] public double BasisWidth { get; set; } = 40;
        [Setting("연산자 공백 수", "표 설정", Column = 2, EnableIf = "BasisCol")] public int OpSpaces { get; set; } = 1;
        [Setting("산출 근거 제목", "표 설정", Column = 2, EnableIf = "BasisCol")] public string TitleBasis { get; set; } = "산출 근거";
        [Setting("길이 계 제목", "표 설정", Column = 2)] public string TitleLength { get; set; } = "길이 계(m)";
        [Setting("표 그룹으로 묶기", "표 설정", Column = 2)] public bool GroupTable { get; set; } = false;
        [Setting("문자 글꼴 (문자 스타일)", "표 설정", Column = 2, Pick = PickKind.TextStyle)] public string TextStyle { get; set; } = "";
        [Setting("문자 높이", "표 설정", Column = 2, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("문자 폭", "표 설정", Column = 2)] public double WidthFactor { get; set; } = 1.0;
        [Setting("문자 레이어", "표 설정", Column = 2, Pick = PickKind.Layer)] public string TextLayer { get; set; } = "DC-길이표-문자";
        [Setting("표 레이어", "표 설정", Column = 2, Pick = PickKind.Layer)] public string TableLayer { get; set; } = "DC-길이표";
    }

    public enum HarOrder
    {
        [Label("종류 (이름순 → 위쪽부터)")] Kind,
        [Label("좌표 (위→아래, 왼→오른)")] Position,
        [Label("선택 순서")] Selection,
    }

    public sealed class HarSettings
    {
        [Setting("색상별", "해치 면적 구분", Column = 0)] public bool ByColor { get; set; } = false;
        [Setting("패턴별", "해치 면적 구분", Column = 0, Tip = "켜야 표에 그 패턴으로 미리보기 해치가 그려진다")] public bool ByPattern { get; set; } = true;
        [Setting("레이어별", "해치 면적 구분", Column = 0)] public bool ByLayer { get; set; } = true;

        [Setting("산출 축척", "면적 설정", Column = 0, Options = AreaFmt.ScaleOptions, Tip = AreaFmt.ScaleTip)] public double Scale { get; set; } = 1000;
        [Setting("단위", "면적 설정", Column = 0)] public AreaUnitKind Unit { get; set; } = AreaUnitKind.Sqm;
        [Setting("소수 자리", "면적 설정", Column = 0)] public int Decimals { get; set; } = 2;
        [Setting("천 단위 구분 기호", "면적 설정", Column = 0)] public bool Thousands { get; set; } = true;
        [Setting("소수 적용", "면적 설정", Column = 0)] public RoundKind Round { get; set; } = RoundKind.Round;
        [Setting("단위값 적용", "면적 설정", Column = 0)] public bool UseStep { get; set; } = false;
        [Setting("단위값", "면적 설정", Column = 0, EnableIf = "UseStep")] public double Step { get; set; } = 5;

        [Setting("일련번호 입력 해치 개별 면적 산출", "개별 산출", Column = 1)] public bool Individual { get; set; } = false;
        [Setting("번호 시작", "개별 산출", Column = 1, EnableIf = "Individual")] public int NumStart { get; set; } = 1;
        [Setting("번호 형식", "개별 산출", Column = 1, EnableIf = "Individual")] public NumFormat NumFormat { get; set; } = NumFormat.Plain;
        [Setting("머리말", "개별 산출", Column = 1, EnableIf = "Individual")] public string NumPrefix { get; set; } = "";
        [Setting("정렬", "개별 산출", Column = 1, EnableIf = "Individual", Radio = true)] public HarOrder Order { get; set; } = HarOrder.Kind;
        [Setting("소계 삽입", "개별 산출", Column = 1, EnableIf = "Individual,Order=Kind")] public bool Subtotal { get; set; } = false;
        [Setting("종류별 일련번호 (A1, B1 …)", "개별 산출", Column = 1, EnableIf = "Individual,Order=Kind")] public bool NumberPerKind { get; set; } = false;

        [Setting("구분란에 미리보기 해치 표시", "표 설정", Column = 2)] public bool Preview { get; set; } = true;
        [Setting("SOLID 패턴으로 작성", "표 설정", Column = 2, EnableIf = "Preview")] public bool PreviewSolid { get; set; } = false;
        [Setting("해치 축척 자동 (도면 해치와 같게)", "표 설정", Column = 2, EnableIf = "Preview")] public bool PreviewScaleAuto { get; set; } = true;
        [Setting("해치 축척", "표 설정", Column = 2, EnableIf = "Preview,!PreviewScaleAuto")] public double PreviewScale { get; set; } = 1;
        [Setting("표 그룹으로 묶기", "표 설정", Column = 2)] public bool GroupTable { get; set; } = false;
        [Setting("문자 글꼴 (문자 스타일)", "표 설정", Column = 2, Pick = PickKind.TextStyle)] public string TextStyle { get; set; } = "";
        [Setting("문자 높이", "표 설정", Column = 2, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("문자 폭", "표 설정", Column = 2)] public double WidthFactor { get; set; } = 1.0;
        [Setting("문자 레이어", "표 설정", Column = 2, Pick = PickKind.Layer)] public string TextLayer { get; set; } = "DC-해치면적-문자";
        [Setting("표 레이어", "표 설정", Column = 2, Pick = PickKind.Layer)] public string TableLayer { get; set; } = "DC-해치면적";
    }

    public enum ClipContent
    {
        [Label("면적 길이")] AreaLen,
        [Label("길이 면적")] LenArea,
        [Label("길이")] Len,
        [Label("면적")] Area,
    }

    public sealed class TlaeSettings
    {
        [Setting("산출 축척", "설정", Options = AreaFmt.ScaleOptions, Tip = AreaFmt.ScaleTip)] public double Scale { get; set; } = 1000;
        [Setting("면적 소수 자리", "설정")] public int AreaDecimals { get; set; } = 2;
        [Setting("길이 소수 자리", "설정")] public int LenDecimals { get; set; } = 2;
        [Setting("닫힌 객체만 면적 산출", "설정")] public bool ClosedOnly { get; set; } = true;
        [Setting("산출 후 클립보드에 복사", "설정")] public bool Clipboard { get; set; } = false;
        [Setting("복사 항목", "설정", EnableIf = "Clipboard", Tip = "엑셀에 붙여 넣으면 칸이 나뉜다")] public ClipContent Clip { get; set; } = ClipContent.AreaLen;
    }

    /// <summary>공종별 수량집계 — 길이·면적 조회/표기 (CL·DQ014·DQ010·DQ015·DQ004·DQ005·DQ006)</summary>
    public sealed class QtyLengthCommands
    {
        private static SelectionFilter CurveFilter => new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, LenLabel.CurveTypes) });

        // ── CL 객체 길이 쓰기 ────────────────────────────────────
        [CommandMethod("DAONCAD", "DQ013", CommandFlags.Modal)]
        public void Cl()
        {
            const string code = "DQ013";
            var s = SettingsStore.Load<CurveLengthSettings>(code);
            if (SettingsDialog.Show(code, "객체 길이 쓰기", "선·폴리선·원·호·타원·스플라인의 길이를 객체 옆에 씁니다.", s,
                    new[] { new DialogAction("go", "객체 선택") }) == null) return;
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n길이를 쓸 객체 선택: " }, CurveFilter);
            if (r.Status != PromptStatus.OK) return;
            int done = 0, skipped = 0, locked = 0, moved = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ids = s.ExcludeLocked ? LenLabel.DropLocked(tr, r.Value.GetObjectIds(), out locked) : r.Value.GetObjectIds();
                Acad.UseTextStyle(tr, s.TextStyle);
                if (!s.LayerSame) Acad.EnsureLayer(tr, s.Layer, 7);
                double h = s.TextHeight > 0 ? s.TextHeight : 2.5;
                foreach (var id in ids)
                {
                    var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
                    double len = LenLabel.Len(c);
                    if (double.IsNaN(len)) { skipped++; continue; }
                    if (s.Cond && !LenLabel.Pass(AreaFmt.ToM(len, s.Scale), s.CondOp, s.CondLen)) { skipped++; continue; }
                    string layer = s.LayerSame ? c.Layer : s.Layer;
                    Entity colorFrom = s.LayerSame ? c : null;
                    string Txt(double l) => (s.ShowLayer ? c.Layer + (s.Sep ?? "") : "") + (s.Prefix ?? "") + LenLabel.Fmt(l, s.Scale, s.Decimals, s.Thousands, s.Round, s.UseStep, s.Step) + (s.Suffix ?? "");

                    var spots = LenLabel.Spots(c, s.PerSegment, s.At == LabelAt.User ? LabelAt.Mid : s.At);
                    foreach (var sp in spots)
                    {
                        if (s.At == LabelAt.User)
                        {
                            Acad.Ed.WriteMessage($"\n{Txt(sp.len)} 쓸 위치 지정 (엔터 = 중간점): ");
                            var pp = Acad.GetPoint("문자 위치: ");
                            var at = pp ?? sp.p;
                            LenLabel.Put(tr, at, Vector3d.XAxis, Txt(sp.len), h, s.WidthFactor, 0, LabelSide.Center, LabelDir.Horizontal, false, s.Align, layer, colorFrom);
                        }
                        else
                        {
                            LenLabel.Put(tr, sp.p, sp.dir, Txt(sp.len), h, s.WidthFactor, s.Gap, s.Side, s.Dir, s.Flip, s.Align, layer, colorFrom);
                            string extra = s.Extra == ExtraKind.Text ? s.ExtraText : s.Extra == ExtraKind.Layer ? c.Layer : "";
                            if (!string.IsNullOrEmpty(extra) && s.Side != LabelSide.Center)
                                LenLabel.Put(tr, sp.p, sp.dir, extra, h, s.WidthFactor, s.Gap, s.Side, s.Dir, s.Flip, s.Align, layer, colorFrom, below: true);
                        }
                        if (s.Radius && sp.radius > 0)
                            LenLabel.Put(tr, sp.p, sp.dir, (s.RPrefix ?? "") + LenLabel.Fmt(sp.radius, s.Scale, s.Decimals, s.Thousands, s.Round, false, 0) + (s.RSuffix ?? ""),
                                h * 0.85, s.WidthFactor, s.Gap + h * 1.4, s.Side == LabelSide.Below ? LabelSide.Below : LabelSide.Above, s.Dir, s.Flip, s.Align, layer, colorFrom);
                    }
                    if (s.LayerByLength && !s.PerSegment)
                    {
                        string ln = (s.LayerPrefix ?? "") + LenLabel.Fmt(len, s.Scale, s.Decimals, false, s.Round, s.UseStep, s.Step);
                        Acad.EnsureLayer(tr, ln, 7);
                        c.UpgradeOpen(); c.Layer = ln; moved++;
                    }
                    done++;
                }
                tr.Commit();
            }
            Acad.Write($"\n길이 표기 {done}개" + (moved > 0 ? $", 길이별 레이어로 옮김 {moved}개" : "") +
                       (skipped > 0 ? $", 조건·길이 없음으로 건너뜀 {skipped}개" : "") + (locked > 0 ? $", 잠긴 레이어 제외 {locked}개" : "") + ".");
        }

        // ── DQ014 간편 객체 길이 쓰기 ───────────────────────────────
        [CommandMethod("DAONCAD", "DQ014", CommandFlags.Modal)]
        public void Qcl()
        {
            const string code = "DQ014";
            var s = SettingsStore.Load<QclSettings>(code);
            ObjectId[] ids;
            while (true)
            {
                Acad.Write($"\n<현재 설정: 축척 {s.Scale:0.###}, 소수 {s.Decimals}, 문자 높이 {s.TextHeight:0.###}>");
                var kw = Layer.LayerChangeCommands.SelectWithKeywords("길이를 쓸 객체 선택 또는", new[] { ("S", "설정 변경(S)") }, CurveFilter, out ids);
                if (kw == "S") { if (SettingsDialog.Show(code, "간편 객체 길이 쓰기", "선택한 객체의 길이를 객체 옆에 씁니다.", s, new[] { new DialogAction("go", "확인") }) == null) return; continue; }
                if (ids == null) return;
                break;
            }
            int done = 0, locked = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (s.ExcludeLocked) ids = LenLabel.DropLocked(tr, ids, out locked);
                Acad.UseTextStyle(tr, s.TextStyle);
                if (!s.LayerSame) Acad.EnsureLayer(tr, s.Layer, 7);
                double h = s.TextHeight > 0 ? s.TextHeight : 2.5;
                var at = s.At == QclAt.Start ? LabelAt.Start : s.At == QclAt.End ? LabelAt.End : LabelAt.Mid;
                foreach (var id in ids)
                {
                    var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
                    foreach (var sp in LenLabel.Spots(c, s.PerSegment, at))
                    {
                        string t = (s.ShowLayer ? c.Layer + (s.Sep ?? "") : "") + (s.Prefix ?? "") + LenLabel.Fmt(sp.len, s.Scale, s.Decimals, s.Thousands, s.Round, s.UseStep, s.Step) + (s.Suffix ?? "");
                        LenLabel.Put(tr, sp.p, sp.dir, t, h, s.WidthFactor, s.Gap, LabelSide.Above, LabelDir.Along, false, s.Align, s.LayerSame ? c.Layer : s.Layer, s.LayerSame ? c : null);
                    }
                    done++;
                }
                tr.Commit();
            }
            Acad.Write($"\n길이 표기 {done}개" + (locked > 0 ? $", 잠긴 레이어 제외 {locked}개" : "") + ".");
        }

        // ── DQ010 간편 객체 길이 합산 ───────────────────────────────
        [CommandMethod("DAONCAD", "DQ010", CommandFlags.Modal)]
        public void Qtl()
        {
            const string code = "DQ010";
            var s = SettingsStore.Load<QtlSettings>(code);
            ObjectId[] ids;
            while (true)
            {
                var kw = Layer.LayerChangeCommands.SelectWithKeywords("길이를 합산할 객체 선택 또는", new[] { ("S", "설정 변경(S)") }, CurveFilter, out ids);
                if (kw == "S") { if (SettingsDialog.Show(code, "간편 객체 길이 합산", "선택한 객체들의 길이를 더해 문자로 쓰거나 기존 문자를 고칩니다.", s, new[] { new DialogAction("go", "확인") }) == null) return; s = SettingsStore.Load<QtlSettings>(code); continue; }
                if (ids == null) return;
                break;
            }
            var lens = new List<(ObjectId id, double len)>();
            int locked = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (s.ExcludeLocked) ids = LenLabel.DropLocked(tr, ids, out locked);
                foreach (var id in ids)
                {
                    double l = LenLabel.Len((Curve)tr.GetObject(id, OpenMode.ForRead));
                    if (!double.IsNaN(l)) lens.Add((id, l));
                }
                tr.Commit();
            }
            if (lens.Count == 0) { Acad.Write("\n길이를 구할 객체가 없습니다."); return; }
            string One(double l) => LenLabel.Fmt(l, s.Scale, s.Decimals, s.Thousands, s.Round, false, 0);
            double total = lens.Sum(x => x.len);
            string text = s.Formula ? string.Join(" + ", lens.Select(x => One(x.len))) + " = " + One(total) : (s.Prefix ?? "") + One(total) + (s.Suffix ?? "");
            Acad.Write($"\n객체 {lens.Count}개 길이 합 = {One(total)} m" + (locked > 0 ? $" (잠긴 레이어 제외 {locked}개)" : ""));

            Point3d? pt = null; ObjectId target = ObjectId.Null;
            while (true)
            {
                if (!s.ModifyMode)
                {
                    var o = new PromptPointOptions("\n문자를 쓸 점 지정 또는 [문자 선택(T)]: ", "T") { AllowNone = true };
                    var pr = Acad.Ed.GetPoint(o);
                    if (pr.Status == PromptStatus.Keyword) { s.ModifyMode = true; SettingsStore.Save(code, s); continue; }
                    if (pr.Status != PromptStatus.OK) return;
                    pt = pr.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                }
                else
                {
                    var o = new PromptEntityOptions("\n고칠 문자 선택 또는 [점 지정(P)]: ", "P") { AllowNone = true };
                    o.SetRejectMessage("\n문자(TEXT·MTEXT)만 선택할 수 있습니다.");
                    o.AddAllowedClass(typeof(DBText), true); o.AddAllowedClass(typeof(MText), true);
                    var er = Acad.Ed.GetEntity(o);
                    if (er.Status == PromptStatus.Keyword) { s.ModifyMode = false; SettingsStore.Save(code, s); continue; }
                    if (er.Status != PromptStatus.OK) return;
                    target = er.ObjectId;
                }
                break;
            }
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (pt.HasValue)
                {
                    string layer = s.UseLayer ? s.Layer : (string)Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("CLAYER");
                    if (s.UseLayer) Acad.EnsureLayer(tr, layer, 7);
                    Acad.AddText(tr, pt.Value, s.TextHeight > 0 ? s.TextHeight : 2.5, text, layer);
                }
                else
                {
                    var e = (Entity)tr.GetObject(target, OpenMode.ForWrite);
                    LenLabel.SetText(e, text);
                    if (s.ModifyColor && s.Color >= 0 && s.Color <= 256) e.ColorIndex = s.Color;
                }
                if (s.LabelObjects)
                {
                    Acad.EnsureLayer(tr, s.LabelLayer, 7);
                    foreach (var (id, _) in lens)
                        foreach (var sp in LenLabel.Spots((Curve)tr.GetObject(id, OpenMode.ForRead), s.PerSegment, LabelAt.Mid))
                            LenLabel.Put(tr, sp.p, sp.dir, One(sp.len), s.LabelHeight, 1, s.Gap, LabelSide.Above, LabelDir.Along, false, HAlignKind.Center, s.LabelLayer, null);
                }
                tr.Commit();
            }
            Acad.Write(pt.HasValue ? "\n합계 문자를 썼습니다." : "\n문자 내용을 합계로 고쳤습니다.");
        }

        // ── DQ015 선 길이 문자에 복사 ──────────────────────────────
        [CommandMethod("DAONCAD", "DQ015", CommandFlags.Modal)]
        public void Cltt()
        {
            const string code = "DQ015";
            var s = SettingsStore.Load<ClttSettings>(code);
            int n = 0;
            while (true)
            {
                Acad.Write($"\n<현재 설정: 축척 {s.Scale:0.###}, 소수 {s.Decimals}, 머리말 '{s.Prefix}', 꼬리말 '{s.Suffix}'{(s.Multi ? ", 여러 객체 합산" : "")}>");
                double len = 0; int cnt = 0;
                if (s.Multi)
                {
                    var kw = Layer.LayerChangeCommands.SelectWithKeywords("길이를 산출할 객체 선택 또는", new[] { ("S", "설정 변경(S)") }, CurveFilter, out var ids);
                    if (kw == "S") { if (SettingsDialog.Show(code, "선 길이 문자에 복사", "고른 객체 길이를 고른 문자 내용에 넣습니다.", s, new[] { new DialogAction("go", "확인") }) == null) break; continue; }
                    if (ids == null) break;
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                        foreach (var id in ids) { double l = LenLabel.Len((Curve)tr.GetObject(id, OpenMode.ForRead)); if (!double.IsNaN(l)) { len += l; cnt++; } }
                }
                else
                {
                    var o = new PromptEntityOptions("\n길이를 산출할 선 객체 선택 또는 [설정 변경(S)]: ", "S") { AllowNone = true };
                    o.SetRejectMessage("\n길이를 갖는 객체만 선택할 수 있습니다.");
                    o.AddAllowedClass(typeof(Curve), false);
                    var er = Acad.Ed.GetEntity(o);
                    if (er.Status == PromptStatus.Keyword) { if (SettingsDialog.Show(code, "선 길이 문자에 복사", "고른 객체 길이를 고른 문자 내용에 넣습니다.", s, new[] { new DialogAction("go", "확인") }) == null) break; continue; }
                    if (er.Status != PromptStatus.OK) break;
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction()) len = LenLabel.Len((Curve)tr.GetObject(er.ObjectId, OpenMode.ForRead));
                    cnt = 1;
                }
                if (cnt == 0 || double.IsNaN(len)) { Acad.Write("\n길이를 구할 수 없습니다."); continue; }
                string text = (s.Prefix ?? "") + LenLabel.Fmt(len, s.Scale, s.Decimals, s.Thousands, s.Round, false, 0) + (s.Suffix ?? "");
                var to = new PromptEntityOptions($"\n'{text}'을(를) 넣을 문자 선택: ");
                to.SetRejectMessage("\n문자(TEXT·MTEXT)만 선택할 수 있습니다.");
                to.AddAllowedClass(typeof(DBText), true); to.AddAllowedClass(typeof(MText), true);
                var tr2 = Acad.Ed.GetEntity(to);
                if (tr2.Status != PromptStatus.OK) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    LenLabel.SetText((Entity)tr.GetObject(tr2.ObjectId, OpenMode.ForWrite), text);
                    tr.Commit();
                }
                n++;
            }
            if (n > 0) Acad.Write($"\n문자 {n}개에 길이를 넣었습니다.");
        }

        // ── DQ004 종류별 객체 길이 조회 ─────────────────────────────
        private sealed class LenRow { public string Layer, Ltype, Color; public List<double> Parts = new List<double>(); public int Count; public double Total; }

        [CommandMethod("DAONCAD", "DQ004", CommandFlags.Modal)]
        public void Clt()
        {
            const string code = "DQ004";
            var s = SettingsStore.Load<CltSettings>(code);
            var key = SettingsDialog.Show(code, "종류별 객체 길이 조회", "레이어·선종류·색상별로 객체 길이를 집계해 표로 그립니다.\n구분을 끄면 그 항목은 표에 나오지 않고, 특정 값을 적으면 그 값의 객체만 집계합니다.", s,
                new[] { new DialogAction("go", "객체 선택"), new DialogAction("TXT", "길이 문자로 표 작성") });
            if (key == null) return;

            var rows = new Dictionary<string, LenRow>();
            int locked = 0, filtered = 0;
            var layerSet = Set(s.Layers); var ltSet = Set(s.Linetypes); var colSet = Set(s.Colors);
            if (key == "TXT")
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n집계할 길이 문자 선택: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "TEXT,MTEXT") }));
                if (r.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    foreach (var id in r.Value.GetObjectIds())
                    {
                        var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                        var v = LenLabel.Number(LenLabel.GetText(e));
                        if (v == null) { filtered++; continue; }
                        string lay = s.ByLayer ? e.Layer : "";
                        if (s.ByLayer && layerSet.Count > 0 && !layerSet.Contains(lay)) { filtered++; continue; }
                        if (!rows.TryGetValue(lay, out var row)) rows[lay] = row = new LenRow { Layer = lay, Ltype = "", Color = "" };
                        row.Parts.Add(v.Value); row.Count++; row.Total += v.Value;
                    }
            }
            else
            {
                var types = new List<string>();
                if (s.UseLine) types.Add("LINE");
                if (s.UsePolyline) types.Add("LWPOLYLINE,POLYLINE");
                if (s.UseArc) types.Add("ARC");
                if (s.UseCircle) types.Add("CIRCLE");
                if (s.UseEllipse) types.Add("ELLIPSE");
                if (s.UseSpline) types.Add("SPLINE");
                if (types.Count == 0) { Acad.Write("\n객체 종류를 하나 이상 고르세요."); return; }
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n길이를 집계할 객체 선택: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, string.Join(",", types)) }));
                if (r.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var ids = s.ExcludeLocked ? LenLabel.DropLocked(tr, r.Value.GetObjectIds(), out locked) : r.Value.GetObjectIds();
                    if (s.LabelObjects) Acad.EnsureLayer(tr, s.TextLayer, 7);
                    foreach (var id in ids)
                    {
                        var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
                        string lt = EffLinetype(tr, c), col = "색 " + EffColor(tr, c);
                        if (s.ByLayer && layerSet.Count > 0 && !layerSet.Contains(c.Layer)) { filtered++; continue; }
                        if (s.ByLinetype && ltSet.Count > 0 && !ltSet.Contains(lt)) { filtered++; continue; }
                        if (s.ByColor && colSet.Count > 0 && !colSet.Contains(EffColor(tr, c).ToString(CultureInfo.InvariantCulture))) { filtered++; continue; }
                        double len = LenLabel.Len(c);
                        if (double.IsNaN(len)) continue;
                        string k = (s.ByLayer ? c.Layer : "") + "\u0001" + (s.ByLinetype ? lt : "") + "\u0001" + (s.ByColor ? col : "");
                        if (!rows.TryGetValue(k, out var row)) rows[k] = row = new LenRow { Layer = c.Layer, Ltype = lt, Color = col };
                        var spots = s.PerSegment && c is Polyline ? LenLabel.Spots(c, true, LabelAt.Mid) : null;
                        if (spots != null && spots.Count > 0) foreach (var sp in spots) row.Parts.Add(AreaFmt.ToM(sp.len, s.Scale));
                        else row.Parts.Add(AreaFmt.ToM(len, s.Scale));
                        row.Count++; row.Total += AreaFmt.ToM(len, s.Scale);
                        if (s.LabelObjects)
                            foreach (var sp in LenLabel.Spots(c, s.PerSegment, LabelAt.Mid))
                                LenLabel.Put(tr, sp.p, sp.dir, (s.Prefix ?? "") + LenLabel.Fmt(sp.len, s.Scale, s.Decimals, s.Thousands, s.Round, s.UseStep, s.Step) + (s.Suffix ?? ""),
                                    s.LabelHeight, 1, s.Gap, LabelSide.Above, LabelDir.Along, false, HAlignKind.Center, s.LabelLayerSame ? c.Layer : s.TextLayer, null);
                    }
                    tr.Commit();
                }
            }
            if (rows.Count == 0) { Acad.Write("\n집계할 객체가 없습니다." + (filtered > 0 ? $" (필터로 제외 {filtered}개)" : "")); return; }

            string V(double m) => AreaFmt.Num(AreaFmt.Apply(m, s.Decimals, s.Round, s.UseStep, s.Step), s.Decimals, s.Thousands);
            string op = " ".PadLeft(Math.Max(0, Math.Min(5, s.OpSpaces))) + "+" + " ".PadLeft(Math.Max(0, Math.Min(5, s.OpSpaces)));
            if (s.OpSpaces <= 0) op = "+";
            double h = s.TextHeight > 0 ? s.TextHeight : 2.5;
            var header = new List<string>();
            if (s.ByLayer) header.Add("레이어");
            if (s.ByLinetype && key != "TXT") header.Add("선종류");
            if (s.ByColor && key != "TXT") header.Add("색상");
            if (s.BasisCol) header.Add(string.IsNullOrWhiteSpace(s.TitleBasis) ? "산출 근거" : s.TitleBasis);
            header.Add(string.IsNullOrWhiteSpace(s.TitleLength) ? "길이 계(m)" : s.TitleLength);
            if (s.CountCol) header.Add("개수");
            int basisIdx = s.BasisCol ? header.Count - (s.CountCol ? 3 : 2) : -1;
            var numeric = header.Select((x, i) => i >= header.Count - (s.CountCol ? 2 : 1)).ToArray();
            double maxW = Math.Max(10, s.BasisWidth) * h;

            var table = new List<string[]>();
            foreach (var row in rows.Values.OrderBy(x => x.Layer, StringComparer.CurrentCulture).ThenBy(x => x.Ltype).ThenBy(x => x.Color))
            {
                var cells = new List<string>();
                if (s.ByLayer) cells.Add(row.Layer);
                if (s.ByLinetype && key != "TXT") cells.Add(row.Ltype);
                if (s.ByColor && key != "TXT") cells.Add(row.Color);
                var chunks = new List<string>();
                if (s.BasisCol)
                {
                    string cur = "";
                    foreach (var part in row.Parts.Select(V))
                    {
                        string next = cur.Length == 0 ? part : cur + op + part;
                        if (cur.Length > 0 && QtyTable.TextWidth(next, h, s.WidthFactor) > maxW) { chunks.Add(cur + op.TrimEnd()); cur = part; }
                        else cur = next;
                    }
                    chunks.Add(cur);
                    cells.Add(chunks[0]);
                }
                cells.Add(V(row.Total));
                if (s.CountCol) cells.Add(row.Count.ToString(CultureInfo.InvariantCulture));
                table.Add(cells.ToArray());
                for (int i = 1; i < chunks.Count; i++)
                {
                    var extra = new string[header.Count];
                    extra[basisIdx] = chunks[i];
                    table.Add(extra);
                }
            }
            if (rows.Count > 1 || !(s.ByLayer || s.ByLinetype || s.ByColor))
            {
                var tot = new string[header.Count];
                tot[0] = "합계";
                tot[header.Count - (s.CountCol ? 2 : 1)] = V(rows.Values.Sum(x => x.Total));
                if (s.CountCol) tot[header.Count - 1] = rows.Values.Sum(x => x.Count).ToString(CultureInfo.InvariantCulture);
                table.Add(tot);
            }

            var ins = Acad.GetPoint("표 삽입점(왼쪽 위) 지정: ");
            if (ins == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, s.TextStyle);
                Acad.EnsureLayer(tr, s.TextLayer, 7);
                Acad.EnsureLayer(tr, s.TableLayer, 8);
                var made = QtyTable.Draw(tr, ins.Value, header.ToArray(), table, numeric, h, s.WidthFactor, s.TextLayer, s.TableLayer);
                if (s.GroupTable) QtyTable.Group(tr, made, "다온CAD 길이표");
                tr.Commit();
            }
            Acad.Write($"\n길이 집계: {rows.Count}종, 객체 {rows.Values.Sum(x => x.Count)}개, 합계 {V(rows.Values.Sum(x => x.Total))} m" +
                       (filtered > 0 ? $", 필터 제외 {filtered}개" : "") + (locked > 0 ? $", 잠긴 레이어 제외 {locked}개" : "") + ".");
        }

        private static HashSet<string> Set(string csv) =>
            new HashSet<string>((csv ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);

        private static string EffLinetype(Transaction tr, Entity e)
        {
            if (!string.Equals(e.Linetype, "ByLayer", StringComparison.OrdinalIgnoreCase)) return e.Linetype;
            var lr = (LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForRead);
            return ((LinetypeTableRecord)tr.GetObject(lr.LinetypeObjectId, OpenMode.ForRead)).Name;
        }

        private static int EffColor(Transaction tr, Entity e)
        {
            int c = e.ColorIndex;
            if (c == 256) c = ((LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForRead)).Color.ColorIndex;
            return c;
        }

        // ── DQ005 종류별 해치 면적 조회 ─────────────────────────────
        private sealed class HatchItem
        {
            public ObjectId Id; public int Sel; public string Layer, Pattern; public int Color; public double Area;
            public HatchPatternType PType; public double PScale, PAngle; public Extents3d Ext; public string Key, No = "";
        }

        [CommandMethod("DAONCAD", "DQ005", CommandFlags.Modal)]
        public void Har()
        {
            const string code = "DQ005";
            var s = SettingsStore.Load<HarSettings>(code);
            if (SettingsDialog.Show(code, "종류별 해치 면적 조회", "선택한 해치 면적을 색상·패턴·레이어별로 집계해 표로 그립니다.\n세 가지를 모두 끄면 전체 면적만 집계합니다.", s,
                    new[] { new DialogAction("go", "해치 선택") }) == null) return;
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n집계할 해치 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "HATCH") }));
            if (r.Status != PromptStatus.OK) return;

            var items = new List<HatchItem>();
            int bad = 0;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var ids = r.Value.GetObjectIds();
                for (int i = 0; i < ids.Length; i++)
                {
                    var hh = (Hatch)tr.GetObject(ids[i], OpenMode.ForRead);
                    double a; try { a = hh.Area; } catch { bad++; continue; }
                    var ext = AreaGeom.Ext(hh);
                    if (ext == null) { bad++; continue; }
                    var it = new HatchItem
                    {
                        Id = ids[i], Sel = i, Layer = hh.Layer, Pattern = hh.PatternName, Color = EffColor(tr, hh), Area = a,
                        PType = hh.PatternType, PScale = hh.PatternScale, PAngle = hh.PatternAngle, Ext = ext.Value,
                    };
                    var parts = new List<string>();
                    if (s.ByColor) parts.Add("색 " + it.Color);
                    if (s.ByPattern) parts.Add(it.Pattern);
                    if (s.ByLayer) parts.Add(it.Layer);
                    it.Key = string.Join(" / ", parts);
                    items.Add(it);
                }
            }
            if (items.Count == 0) { Acad.Write("\n면적을 구할 해치가 없습니다."); return; }

            string A(double drawingArea) => AreaFmt.Area(AreaFmt.ToSqm(drawingArea, s.Scale), s.Unit, s.Decimals, s.Thousands, s.Round, s.UseStep, s.Step, false);
            string unitHead = s.Unit == AreaUnitKind.SqmPy ? "㎡(py)" : AreaFmt.UnitText(s.Unit);
            double h = s.TextHeight > 0 ? s.TextHeight : 2.5;
            bool anyKind = s.ByColor || s.ByPattern || s.ByLayer;

            var header = new List<string>();
            if (s.Individual) header.Add("번호");
            if (s.Preview) header.Add("구분");
            if (anyKind) header.Add(string.Join("/", new[] { s.ByColor ? "색상" : null, s.ByPattern ? "패턴" : null, s.ByLayer ? "레이어" : null }.Where(x => x != null)));
            if (!s.Individual) header.Add("개수");
            header.Add("면적(" + unitHead + ")");
            int previewCol = s.Preview ? (s.Individual ? 1 : 0) : -1;

            var table = new List<string[]>();
            var previewFor = new List<HatchItem>();   // 행마다 미리보기에 쓸 해치 (없으면 null)
            string[] Row(string no, string kind, string count, string area)
            {
                var c = new List<string>();
                if (s.Individual) c.Add(no);
                if (s.Preview) c.Add("");
                if (anyKind) c.Add(kind);
                if (!s.Individual) c.Add(count);
                c.Add(area);
                return c.ToArray();
            }
            List<HatchItem> list;
            if (s.Individual)
            {
                Func<HatchItem, double> top = x => -Math.Round(x.Ext.MaxPoint.Y / h, 0);
                list = s.Order == HarOrder.Selection ? items.OrderBy(x => x.Sel).ToList()
                    : s.Order == HarOrder.Position ? items.OrderBy(top).ThenBy(x => x.Ext.MinPoint.X).ToList()
                    : items.OrderBy(x => x.Key, StringComparer.CurrentCulture).ThenBy(top).ThenBy(x => x.Ext.MinPoint.X).ToList();
                bool kindOrder = s.Order == HarOrder.Kind && anyKind;
                int n = s.NumStart, gi = -1; string last = null;
                for (int i = 0; i < list.Count; i++)
                {
                    var it = list[i];
                    if (s.NumberPerKind && kindOrder && it.Key != last) { gi++; n = s.NumStart; last = it.Key; }
                    it.No = (s.NumPrefix ?? "") + (s.NumberPerKind && kindOrder ? ((char)('A' + gi % 26)).ToString() : "") + n++;
                    table.Add(Row(it.No, it.Key, "", A(it.Area))); previewFor.Add(it);
                    if (s.Subtotal && kindOrder && (i == list.Count - 1 || list[i + 1].Key != it.Key))
                    { table.Add(Row("소계", it.Key, "", A(list.Where(x => x.Key == it.Key).Sum(x => x.Area)))); previewFor.Add(null); }
                }
            }
            else
            {
                list = items;
                foreach (var g in items.GroupBy(x => x.Key).OrderBy(g => g.Key, StringComparer.CurrentCulture))
                { table.Add(Row("", g.Key, g.Count().ToString(CultureInfo.InvariantCulture), A(g.Sum(x => x.Area)))); previewFor.Add(g.First()); }
            }
            table.Add(Row("합계", anyKind && !s.Individual && !s.Preview ? "합계" : "", s.Individual ? "" : items.Count.ToString(CultureInfo.InvariantCulture), A(items.Sum(x => x.Area))));
            previewFor.Add(null);
            if (!s.Individual && !s.Preview && anyKind) table[table.Count - 1][0] = "합계";

            var ins = Acad.GetPoint("표 삽입점(왼쪽 위) 지정: ");
            if (ins == null) return;
            int previewFail = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, s.TextStyle);
                Acad.EnsureLayer(tr, s.TextLayer, 7);
                Acad.EnsureLayer(tr, s.TableLayer, 8);
                var minW = new double[header.Count];
                if (previewCol >= 0) minW[previewCol] = h * 5;
                var made = QtyTable.Draw(tr, ins.Value, header.ToArray(), table, header.Select(x => x == "개수" || x.StartsWith("면적")).ToArray(),
                    h, s.WidthFactor, s.TextLayer, s.TableLayer, minW, out var left, out var width, out var rh);
                if (previewCol >= 0)
                    for (int i = 0; i < previewFor.Count; i++)
                    {
                        var it = previewFor[i];
                        if (it == null) continue;
                        double x0 = left[previewCol] + h * 0.4, x1 = left[previewCol] + width[previewCol] - h * 0.4;
                        double y1 = ins.Value.Y - (i + 1) * rh - h * 0.3, y0 = y1 - rh + h * 0.6;
                        made.Add(Swatch(tr, x0, y0, x1, y1, it, s, s.TableLayer, out bool fb));
                        if (fb) previewFail++;
                    }
                if (s.Individual)
                    foreach (var it in list)
                    {
                        var c = new Point3d((it.Ext.MinPoint.X + it.Ext.MaxPoint.X) / 2, (it.Ext.MinPoint.Y + it.Ext.MaxPoint.Y) / 2, 0);
                        string t = s.NumFormat == NumFormat.Paren ? "(" + it.No + ")" : s.NumFormat == NumFormat.Bracket ? "[" + it.No + "]" : it.No;
                        QtyTable.Text(tr, c, h, s.WidthFactor, t, s.TextLayer);
                        if (s.NumFormat == NumFormat.Circle) Acad.Add(tr, new Circle(c, Vector3d.ZAxis, Math.Max(h * 0.9, QtyTable.TextWidth(t, h, s.WidthFactor) / 2 + h * 0.3)), s.TextLayer);
                    }
                if (s.GroupTable) QtyTable.Group(tr, made, "다온CAD 해치면적표");
                tr.Commit();
            }
            Acad.Write($"\n해치 면적: {items.Count}개, 합계 {A(items.Sum(x => x.Area))}{unitHead}" + (bad > 0 ? $", 면적을 구하지 못한 해치 {bad}개" : "") +
                       (previewFail > 0 ? $", 패턴이 없어 SOLID로 그린 미리보기 {previewFail}개" : "") + ".");
        }

        /// <summary>표 칸 안에 미리보기 해치 (패턴이 없으면 SOLID)</summary>
        private static ObjectId Swatch(Transaction tr, double x0, double y0, double x1, double y1, HatchItem it, HarSettings s, string layer, out bool fellBack)
        {
            fellBack = false;
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
            var hatch = new Hatch();
            space.AppendEntity(hatch);
            global::DaonCad.Core.AnnotationFont.Register(tr, hatch, true);
            hatch.Layer = layer;
            hatch.ColorIndex = it.Color >= 1 && it.Color <= 255 ? it.Color : 7;
            bool solid = s.PreviewSolid || !s.ByPattern;
            try
            {
                if (solid) hatch.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
                else
                {
                    hatch.SetHatchPattern(it.PType, it.Pattern);
                    hatch.PatternScale = s.PreviewScaleAuto ? (it.PScale > 0 ? it.PScale : 1) : (s.PreviewScale > 0 ? s.PreviewScale : 1);
                    hatch.PatternAngle = it.PAngle;
                }
            }
            catch { hatch.SetHatchPattern(HatchPatternType.PreDefined, "SOLID"); solid = true; }
            var loop = new Point2dCollection { new Point2d(x0, y0), new Point2d(x1, y0), new Point2d(x1, y1), new Point2d(x0, y1), new Point2d(x0, y0) };
            hatch.AppendLoop(HatchLoopTypes.External, loop, new DoubleCollection(new double[] { 0, 0, 0, 0, 0 }));
            try { hatch.EvaluateHatch(true); } catch { }
            fellBack = solid && !s.PreviewSolid && s.ByPattern;
            return hatch.ObjectId;
        }

        // ── DQ006 객체 길이·면적 합산 조회 ─────────────────────────
        [CommandMethod("DAONCAD", "DQ006", CommandFlags.Modal)]
        public void Tlae()
        {
            const string code = "DQ006";
            var s = SettingsStore.Load<TlaeSettings>(code);
            var seen = new HashSet<ObjectId>();
            double totLen = 0, totArea = 0;
            Acad.Write("\n객체를 고를 때마다 길이·면적을 더해 보여 줍니다. (선·폴리선·호·원·타원·스플라인)");
            while (true)
            {
                var kw = Layer.LayerChangeCommands.SelectWithKeywords("더할 객체 선택 또는", new[] { ("S", "설정(S)"), ("R", "초기화(R)") }, CurveFilter, out var ids);
                if (kw == "S") { SettingsDialog.Show(code, "객체 길이·면적 합산 조회", "고를 때마다 길이·면적을 더해 보여 줍니다.", s, new[] { new DialogAction("go", "확인") }); s = SettingsStore.Load<TlaeSettings>(code); continue; }
                if (kw == "R") { seen.Clear(); totLen = totArea = 0; Acad.Write("\n합계를 0으로 되돌렸습니다."); continue; }
                if (ids == null) break;
                int added = 0;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    foreach (var id in ids)
                    {
                        if (!seen.Add(id)) continue;
                        var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
                        double l = LenLabel.Len(c);
                        if (!double.IsNaN(l)) totLen += l;
                        double a = 0;
                        if (AreaGeom.TryArea(c, out double ca)) a = ca;
                        else if (!s.ClosedOnly) { try { a = Math.Abs(c.Area); } catch { } }
                        totArea += a;
                        added++;
                    }
                double m = AreaFmt.ToM(totLen, s.Scale), sq = AreaFmt.ToSqm(totArea, s.Scale);
                string L = AreaFmt.Num(m, s.LenDecimals, true), Ar = AreaFmt.Num(sq, s.AreaDecimals, true);
                Acad.Write($"\n선택 {seen.Count}개 (+{added}) | 길이 합 {L} m | 면적 합 {Ar} ㎡");
                if (s.Clipboard)
                {
                    string Lr = AreaFmt.Num(m, s.LenDecimals, false), Arr = AreaFmt.Num(sq, s.AreaDecimals, false);
                    string clip = s.Clip == ClipContent.AreaLen ? Arr + "\t" + Lr : s.Clip == ClipContent.LenArea ? Lr + "\t" + Arr : s.Clip == ClipContent.Len ? Lr : Arr;
                    try { System.Windows.Clipboard.SetText(clip); } catch { Acad.Write(" (클립보드 복사 실패)"); }
                }
            }
            if (seen.Count > 0)
                Acad.Write($"\n최종: 객체 {seen.Count}개, 길이 {AreaFmt.Num(AreaFmt.ToM(totLen, s.Scale), s.LenDecimals, true)} m, 면적 {AreaFmt.Num(AreaFmt.ToSqm(totArea, s.Scale), s.AreaDecimals, true)} ㎡");
        }
    }
}

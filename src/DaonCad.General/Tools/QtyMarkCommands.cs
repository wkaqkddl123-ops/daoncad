using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tools.QtyMarkCommands))]

namespace DaonCad.General.Tools
{
    /// <summary>수량 문자에 숨겨 두는 데이터 (표를 다시 그릴 때 사용)</summary>
    internal static class QtyXData
    {
        public const string App = "DAONCAD_QTY";

        public static void Set(Transaction tr, DBObject o, IEnumerable<string> vals)
        {
            var rat = (RegAppTable)tr.GetObject(Acad.Db.RegAppTableId, OpenMode.ForRead);
            if (!rat.Has(App))
            {
                rat.UpgradeOpen();
                var r = new RegAppTableRecord { Name = App };
                rat.Add(r); tr.AddNewlyCreatedDBObject(r, true);
            }
            var list = new List<TypedValue> { new TypedValue((int)DxfCode.ExtendedDataRegAppName, App) };
            foreach (var v in vals) list.Add(new TypedValue((int)DxfCode.ExtendedDataAsciiString, Cut(v ?? "")));
            if (!o.IsWriteEnabled) o.UpgradeOpen();
            o.XData = new ResultBuffer(list.ToArray());
        }

        private static string Cut(string s) => s.Length > 250 ? s.Substring(0, 250) : s;

        public static string[] Get(DBObject o)
        {
            using (var rb = o.GetXDataForApplication(App))
            {
                if (rb == null) return null;
                return rb.AsArray().Skip(1).Select(v => Convert.ToString(v.Value, CultureInfo.InvariantCulture)).ToArray();
            }
        }

        public static double D(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : 0;
        public static string S(double v) => v.ToString("R", CultureInfo.InvariantCulture);
    }

    internal static class QtyNum
    {
        public static string Serial(int n, int digits, string prefix, string suffix) =>
            (prefix ?? "") + n.ToString(CultureInfo.InvariantCulture).PadLeft(Math.Max(1, digits), '0') + (suffix ?? "");

        public static int EffColor(Transaction tr, Entity e)
        {
            int c = e.ColorIndex;
            if (c == 256) c = ((LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForRead)).Color.ColorIndex;
            return c;
        }

        public static Point3d Center(Extents3d e) => new Point3d((e.MinPoint.X + e.MaxPoint.X) / 2, (e.MinPoint.Y + e.MaxPoint.Y) / 2, 0);

        public static string Join(IEnumerable<string> parts, int spaces)
        {
            string sp = new string(' ', Math.Max(0, Math.Min(5, spaces)));
            return string.Join(sp + "+" + sp, parts);
        }

        /// <summary>긴 산출식을 너비에 맞춰 여러 줄로</summary>
        public static List<string> Wrap(List<string> parts, int spaces, double maxW, double h, double wf)
        {
            string sp = new string(' ', Math.Max(0, Math.Min(5, spaces)));
            string op = sp + "+" + sp;
            var res = new List<string>(); string cur = "";
            foreach (var p in parts)
            {
                string next = cur.Length == 0 ? p : cur + op + p;
                if (cur.Length > 0 && QtyTable.TextWidth(next, h, wf) > maxW) { res.Add(cur + op.TrimEnd()); cur = p; }
                else cur = next;
            }
            res.Add(cur);
            return res;
        }
    }

    // ── DQ007 선택 객체에 일련 번호 표기 ─────────────────────────

    public enum SnseGroup
    {
        [Label("구분 없음")] None,
        [Label("객체 색상별 번호")] Color,
        [Label("객체 레이어별 번호")] Layer,
    }

    public enum SnseOrder
    {
        [Label("선택한 순서대로")] Selection,
        [Label("위 → 왼쪽부터")] TopLeft,
        [Label("왼쪽 → 아래부터")] LeftBottom,
        [Label("왼쪽 → 위부터")] LeftTop,
        [Label("아래 → 왼쪽부터")] BottomLeft,
    }

    public enum MarkPos
    {
        [Label("위")] Top,
        [Label("중심")] Center,
        [Label("아래")] Bottom,
    }

    public enum MarkShape
    {
        [Label("없음")] None,
        [Label("원")] Circle,
        [Label("사각형")] Rect,
    }

    public sealed class SnseSettings
    {
        [Setting("선", "객체 종류", Column = 0)] public bool UseLine { get; set; } = true;
        [Setting("폴리선", "객체 종류", Column = 0)] public bool UsePolyline { get; set; } = true;
        [Setting("호·원·타원", "객체 종류", Column = 0)] public bool UseArc { get; set; } = true;
        [Setting("스플라인", "객체 종류", Column = 0)] public bool UseSpline { get; set; } = true;
        [Setting("블록", "객체 종류", Column = 0)] public bool UseBlock { get; set; } = true;
        [Setting("해치", "객체 종류", Column = 0)] public bool UseHatch { get; set; } = true;
        [Setting("문자", "객체 종류", Column = 0)] public bool UseText { get; set; } = false;
        [Setting("점", "객체 종류", Column = 0)] public bool UsePoint { get; set; } = true;
        [Setting("객체 구분", "정렬", Column = 0, Radio = true)] public SnseGroup Group { get; set; } = SnseGroup.None;
        [Setting("객체 정렬", "정렬", Column = 0)] public SnseOrder Order { get; set; } = SnseOrder.TopLeft;

        [Setting("시작 값", "번호", Column = 1)] public int Start { get; set; } = 1;
        [Setting("자리 수 (1 = 채우지 않음)", "번호", Column = 1)] public int Digits { get; set; } = 1;
        [Setting("머리말", "번호", Column = 1)] public string Prefix { get; set; } = "";
        [Setting("꼬리말", "번호", Column = 1)] public string Suffix { get; set; } = "";
        [Setting("글꼴 (문자 스타일)", "번호", Column = 1, Pick = PickKind.TextStyle)] public string TextStyle { get; set; } = "";
        [Setting("높이", "번호", Column = 1, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("폭", "번호", Column = 1)] public double WidthFactor { get; set; } = 1.0;
        [Setting("레이어·색상은 객체와 동일", "번호", Column = 1)] public bool LayerSame { get; set; } = false;
        [Setting("레이어", "번호", Column = 1, EnableIf = "!LayerSame", Pick = PickKind.Layer)] public string Layer { get; set; } = "DC-일련번호";
        [Setting("번호 위치", "번호", Column = 1, Radio = true)] public MarkPos Pos { get; set; } = MarkPos.Top;
        [Setting("도형", "번호", Column = 1, Radio = true)] public MarkShape Shape { get; set; } = MarkShape.Circle;
        [Setting("도형 크기 (문자 높이 배수)", "번호", Column = 1, EnableIf = "Shape=Circle|Rect")] public double ShapeSize { get; set; } = 2.0;
        [Setting("번호 간격 (문자 높이 배수)", "번호", Column = 1)] public double Gap { get; set; } = 0.5;
    }

    // ── DQ011 순번 객체 길이 집계 ────────────────────────────────

    public enum SlsnOrder
    {
        [Label("레이어 이름 순서대로")] Layer,
        [Label("좌표 순서대로 (위→아래, 왼→오른)")] Position,
        [Label("선택한 순서대로")] Selection,
        [Label("하나씩 선택")] OneByOne,
    }

    public sealed class SlsnSettings
    {
        [Setting("순번 순서", "순번 표기", Column = 0, Radio = true)] public SlsnOrder Order { get; set; } = SlsnOrder.Position;
        [Setting("순번 위치", "순번 표기", Column = 0)] public LabelSide Side { get; set; } = LabelSide.Above;
        [Setting("시작 값", "순번 표기", Column = 0)] public int Start { get; set; } = 1;
        [Setting("자리 수 (1 = 채우지 않음)", "순번 표기", Column = 0)] public int Digits { get; set; } = 1;
        [Setting("순번 머리말", "순번 표기", Column = 0)] public string Prefix { get; set; } = "[";
        [Setting("순번 꼬리말", "순번 표기", Column = 0)] public string Suffix { get; set; } = "]";
        [Setting("순번 뒤에 길이 표기", "순번 표기", Column = 0)] public bool WithLength { get; set; } = true;
        [Setting("길이 머리말", "순번 표기", Column = 0, EnableIf = "WithLength")] public string LPrefix { get; set; } = " L=";
        [Setting("길이 꼬리말", "순번 표기", Column = 0, EnableIf = "WithLength")] public string LSuffix { get; set; } = "";
        [Setting("레이어·색상은 객체와 동일", "순번 표기", Column = 0)] public bool LayerSame { get; set; } = false;
        [Setting("레이어", "순번 표기", Column = 0, EnableIf = "!LayerSame", Pick = PickKind.Layer)] public string Layer { get; set; } = "DC-순번";

        [Setting("산출 축척", "선 길이", Column = 1, Options = AreaFmt.ScaleOptions, Tip = AreaFmt.ScaleTip)] public double Scale { get; set; } = 1000;
        [Setting("소수", "선 길이", Column = 1)] public int Decimals { get; set; } = 2;
        [Setting("소수 적용", "선 길이", Column = 1)] public RoundKind Round { get; set; } = RoundKind.Round;
        [Setting("천 단위 구분 기호", "선 길이", Column = 1)] public bool Thousands { get; set; } = true;
        [Setting("폴리선 꺾인 구간마다 순번·길이", "선 길이", Column = 1)] public bool PerSegment { get; set; } = false;

        [Setting("표 문자 레이어는 순번 문자와 동일", "표", Column = 2)] public bool TableTextSame { get; set; } = false;
        [Setting("표 문자 레이어", "표", Column = 2, EnableIf = "!TableTextSame", Pick = PickKind.Layer)] public string TextLayer { get; set; } = "DC-순번표-문자";
        [Setting("표 선 레이어", "표", Column = 2, Pick = PickKind.Layer)] public string TableLayer { get; set; } = "DC-순번표";
        [Setting("레이어 표기", "표", Column = 2)] public bool LayerCol { get; set; } = false;
        [Setting("비고 표기", "표", Column = 2)] public bool RemarkCol { get; set; } = false;
        [Setting("번호 제목", "표", Column = 2)] public string TitleNo { get; set; } = "번호";
        [Setting("레이어 제목", "표", Column = 2, EnableIf = "LayerCol")] public string TitleLayer { get; set; } = "레이어";
        [Setting("길이 제목", "표", Column = 2)] public string TitleLen { get; set; } = "길이(m)";
        [Setting("비고 제목", "표", Column = 2, EnableIf = "RemarkCol")] public string TitleRemark { get; set; } = "비고";
        [Setting("글꼴 (문자 스타일)", "공통", Column = 2, Pick = PickKind.TextStyle)] public string TextStyle { get; set; } = "";
        [Setting("높이", "공통", Column = 2, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("폭", "공통", Column = 2)] public double WidthFactor { get; set; } = 1.0;
        [Setting("엑셀로도 내보내기", "공통", Column = 2)] public bool Excel { get; set; } = false;
        [Setting("엑셀 시트 선택 기능 사용", "공통", Column = 2, EnableIf = "Excel")] public bool ChooseSheet { get; set; } = false;
        [Setting("표 그룹으로 묶기", "공통", Column = 2)] public bool GroupTable { get; set; } = false;
    }

    // ── DQ012 선을 그려 길이 수량 집계 ────────────────────────────

    public sealed class DllSettings
    {
        [Setting("산출 축척", "선 길이", Column = 0, Options = AreaFmt.ScaleOptions, Tip = AreaFmt.ScaleTip)] public double Scale { get; set; } = 1000;
        [Setting("소수 자리", "선 길이", Column = 0)] public int Decimals { get; set; } = 1;
        [Setting("천 단위 구분", "선 길이", Column = 0)] public bool Thousands { get; set; } = true;
        [Setting("소수 적용", "선 길이", Column = 0)] public RoundKind Round { get; set; } = RoundKind.Round;
        [Setting("머리말", "선 길이", Column = 0)] public string Prefix { get; set; } = "";
        [Setting("꼬리말", "선 길이", Column = 0)] public string Suffix { get; set; } = "";

        [Setting("그릴 레이어 (새로 만들거나 기존)", "레이어 및 선 표시", Column = 0, Pick = PickKind.Layer)] public string Layer { get; set; } = "선로-1";
        [Setting("레이어 머리말", "레이어 및 선 표시", Column = 0)] public string LayerPrefix { get; set; } = "";
        [Setting("폴리선 색상 (ACI, 256 = 레이어)", "레이어 및 선 표시", Column = 0)] public int LineColor { get; set; } = 256;
        [Setting("폴리선 두께", "레이어 및 선 표시", Column = 0)] public double LineWidth { get; set; } = 0;

        [Setting("글꼴 (문자 스타일)", "문자 설정", Column = 1, Pick = PickKind.TextStyle)] public string TextStyle { get; set; } = "";
        [Setting("문자 높이", "문자 설정", Column = 1, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("문자 폭", "문자 설정", Column = 1)] public double WidthFactor { get; set; } = 1.0;
        [Setting("선 시작 점에 레이어 이름 표기", "문자 설정", Column = 1)] public bool LayerAtStart { get; set; } = false;
        [Setting("계 문자에 레이어 이름 표기", "문자 설정", Column = 1)] public bool LayerAtTotal { get; set; } = true;

        [Setting("같은 레이어 수량 묶어서 표기", "수량 표", Column = 2)] public bool GroupLayer { get; set; } = true;
        [Setting("산출 근거 열", "수량 표", Column = 2)] public bool BasisCol { get; set; } = true;
        [Setting("산출 근거 폭 (문자 높이 배수)", "수량 표", Column = 2, EnableIf = "BasisCol")] public double BasisWidth { get; set; } = 40;
        [Setting("연산자 공백 수", "수량 표", Column = 2, EnableIf = "BasisCol")] public int OpSpaces { get; set; } = 1;
        [Setting("레이어 제목", "수량 표", Column = 2)] public string TitleLayer { get; set; } = "레이어";
        [Setting("산출 근거 제목", "수량 표", Column = 2, EnableIf = "BasisCol")] public string TitleBasis { get; set; } = "산출 근거";
        [Setting("길이 제목", "수량 표", Column = 2)] public string TitleLen { get; set; } = "길이(m)";
        [Setting("표 문자 레이어", "수량 표", Column = 2, Pick = PickKind.Layer)] public string TextLayer { get; set; } = "DC-선로표-문자";
        [Setting("표 선 레이어", "수량 표", Column = 2, Pick = PickKind.Layer)] public string TableLayer { get; set; } = "DC-선로표";
        [Setting("수량 표 엑셀에도 내보내기", "수량 표", Column = 2)] public bool Excel { get; set; } = false;
        [Setting("엑셀 시트 선택 기능 사용", "수량 표", Column = 2, EnableIf = "Excel")] public bool ChooseSheet { get; set; } = false;
        [Setting("표 그룹으로 묶기", "수량 표", Column = 2)] public bool GroupTable { get; set; } = false;
    }

    // ── DQ009 경계석 길이 산출 ───────────────────────────────────

    public sealed class ClrSettings
    {
        [Setting("축척", "경계석 산출", Column = 0, Options = AreaFmt.ScaleOptions, Tip = AreaFmt.ScaleTip)] public double Scale { get; set; } = 1000;
        [Setting("소수 자리", "경계석 산출", Column = 0)] public int Decimals { get; set; } = 2;
        [Setting("직선부·곡선부 객체 레이어 분리", "경계석 산출", Column = 0)] public bool SplitLayers { get; set; } = false;
        [Setting("직선부 레이어", "경계석 산출", Column = 0, EnableIf = "SplitLayers", Pick = PickKind.Layer)] public string StraightLayer { get; set; } = "경계석-직선";
        [Setting("직선부 색 (ACI)", "경계석 산출", Column = 0, EnableIf = "SplitLayers")] public int StraightColor { get; set; } = 3;
        [Setting("곡선부 레이어", "경계석 산출", Column = 0, EnableIf = "SplitLayers", Pick = PickKind.Layer)] public string CurveLayer { get; set; } = "경계석-곡선";
        [Setting("곡선부 색 (ACI)", "경계석 산출", Column = 0, EnableIf = "SplitLayers")] public int CurveColor { get; set; } = 1;
        [Setting("곡선부 R값별 레이어 분리", "경계석 산출", Column = 0, EnableIf = "SplitLayers")] public bool SplitByR { get; set; } = false;
        [Setting("표 곡선부 R값별 구분", "경계석 산출", Column = 0)] public bool TableByR { get; set; } = true;
        [Setting("R 머리말", "경계석 산출", Column = 0, EnableIf = "TableByR")] public string RPrefix { get; set; } = "R=";
        [Setting("지정 R 이상 직선부 처리", "경계석 산출", Column = 0)] public bool RToStraight { get; set; } = true;
        [Setting("지정 R (m)", "경계석 산출", Column = 0, EnableIf = "RToStraight")] public double RLimit { get; set; } = 12;
        [Setting("객체에 길이 표기", "경계석 산출", Column = 0)] public bool Label { get; set; } = false;
        [Setting("표기 문자 높이", "경계석 산출", Column = 0, EnableIf = "Label", Pick = PickKind.TextHeight)] public double LabelHeight { get; set; } = 1.5;

        [Setting("표 문자 레이어", "표 설정", Column = 1, Pick = PickKind.Layer)] public string TextLayer { get; set; } = "DC-경계석표-문자";
        [Setting("표 선 레이어", "표 설정", Column = 1, Pick = PickKind.Layer)] public string TableLayer { get; set; } = "DC-경계석표";
        [Setting("글꼴 (문자 스타일)", "표 설정", Column = 1, Pick = PickKind.TextStyle)] public string TextStyle { get; set; } = "";
        [Setting("높이", "표 설정", Column = 1, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("폭", "표 설정", Column = 1)] public double WidthFactor { get; set; } = 1.0;
        [Setting("기호 열 (레이어 분리 시 미리보기 선)", "표 항목", Column = 1)] public bool SymbolCol { get; set; } = true;
        [Setting("규격 열", "표 항목", Column = 1)] public bool SpecCol { get; set; } = true;
        [Setting("비고 열", "표 항목", Column = 1)] public bool RemarkCol { get; set; } = true;
        [Setting("기호 제목", "표 항목", Column = 1, EnableIf = "SymbolCol")] public string TitleSymbol { get; set; } = "기호";
        [Setting("구분 제목", "표 항목", Column = 1)] public string TitleKind { get; set; } = "구분";
        [Setting("규격 제목", "표 항목", Column = 1, EnableIf = "SpecCol")] public string TitleSpec { get; set; } = "규격";
        [Setting("단위 제목", "표 항목", Column = 1)] public string TitleUnit { get; set; } = "단위";
        [Setting("수량 제목", "표 항목", Column = 1)] public string TitleQty { get; set; } = "수량";
        [Setting("비고 제목", "표 항목", Column = 1, EnableIf = "RemarkCol")] public string TitleRemark { get; set; } = "비고";
    }

    // ── DQ016 문자 주변 선 길이 산출 ─────────────────────────────

    public sealed class CletSettings
    {
        [Setting("문자 상·하단 ~ 선 검색 거리", "설정", Column = 0)] public double SearchDist { get; set; } = 1.0;
        [Setting("산출 축척", "설정", Column = 0, Options = AreaFmt.ScaleOptions, Tip = AreaFmt.ScaleTip)] public double Scale { get; set; } = 1000;
        [Setting("소수 자리", "설정", Column = 0)] public int Decimals { get; set; } = 2;
        [Setting("증분 번호 표기", "설정", Column = 0)] public bool Number { get; set; } = true;
        [Setting("특정 레이어 선만 검색 (쉼표)", "설정", Column = 0, Pick = PickKind.Layer)] public string Layers { get; set; } = "";
        [Setting("못 찾은 문자에 원 표시", "설정", Column = 0)] public bool MarkMissing { get; set; } = true;
        [Setting("산출된 선 색상 변경", "설정", Column = 0)] public bool Recolor { get; set; } = false;
        [Setting("변경 색 (ACI)", "설정", Column = 0, EnableIf = "Recolor")] public int Color { get; set; } = 6;

        [Setting("산출 내용 도면에 표기", "출력", Column = 1)] public bool Write { get; set; } = true;
        [Setting("표기 문자 높이", "출력", Column = 1, EnableIf = "Write", Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.0;
        [Setting("표기 레이어", "출력", Column = 1, EnableIf = "Write", Pick = PickKind.Layer)] public string Layer { get; set; } = "DC-문자주변길이";
        [Setting("산출 내용 엑셀로 내보내기", "출력", Column = 1)] public bool Excel { get; set; } = false;
        [Setting("엑셀 시트 선택", "출력", Column = 1, EnableIf = "Excel")] public bool ChooseSheet { get; set; } = false;
    }

    // ── DQ019 조경 수목 속성 블록 집계 ───────────────────────────

    public enum TreeSortKind
    {
        [Label("프로그램이 결정 (규격으로 교목·관목·초화류)")] Auto,
        [Label("정렬 순서 태그 값")] Tag,
    }

    public sealed class ClbaSettings : CountTableSettings
    {
        [Setting("블록 이름 (쉼표, [블록 선택]으로 채움)", "블록 설정", Column = 0)] public string BlockNames { get; set; } = "";
        [Setting("수종 태그", "블록 설정", Column = 0)] public string TagName { get; set; } = "";
        [Setting("규격 태그", "블록 설정", Column = 0)] public string TagSpec { get; set; } = "";
        [Setting("수량 태그 (비우면 블록 1개 = 1주)", "블록 설정", Column = 0)] public string TagQty { get; set; } = "";
        [Setting("정렬 순서", "블록 설정", Column = 0, Radio = true)] public TreeSortKind Sort { get; set; } = TreeSortKind.Auto;
        [Setting("정렬 순서 태그", "블록 설정", Column = 0, EnableIf = "Sort=Tag")] public string TagSort { get; set; } = "";
        [Setting("구분별 소계", "블록 설정", Column = 0)] public bool Subtotal { get; set; } = true;
        [Setting("단위", "블록 설정", Column = 0)] public string Unit { get; set; } = "주";
    }

    // ── DQ023 건축 창호 기호 수량 집계 ────────────────────────────

    public sealed class CwnSettings
    {
        [Setting("원 기호", "창호 기호 객체", Column = 0)] public bool UseCircle { get; set; } = true;
        [Setting("사각형·닫힌 폴리선 기호", "창호 기호 객체", Column = 0)] public bool UseRect { get; set; } = false;
        [Setting("블록 기호 (안의 문자·속성)", "창호 기호 객체", Column = 0)] public bool UseBlock { get; set; } = false;
        [Setting("블록 이름 (쉼표)", "창호 기호 객체", Column = 0, EnableIf = "UseBlock")] public string BlockNames { get; set; } = "";
        [Setting("특정 레이어 기호·문자만 집계", "창호 기호 객체", Column = 0)] public bool LayerOnly { get; set; } = false;
        [Setting("기호·문자 레이어 (쉼표)", "창호 기호 객체", Column = 0, EnableIf = "LayerOnly", Pick = PickKind.Layer)] public string Layers { get; set; } = "";

        [Setting("문자 높이", "집계", Column = 1, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 3.0;
        [Setting("집계 문자 레이어", "집계", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "DC-창호집계";
        [Setting("집계와 각 창호 기호를 선으로 연결", "집계", Column = 1)] public bool Connect { get; set; } = false;
        [Setting("기호마다 다른 색 (해제 = 단색)", "집계", Column = 1, EnableIf = "Connect")] public bool EachColor { get; set; } = true;
        [Setting("단색 (ACI)", "집계", Column = 1, EnableIf = "Connect,!EachColor")] public int LineColor { get; set; } = 1;
    }

    // ── DQ008 객체 정보 지시선 ───────────────────────────────────

    public enum HatchInfo
    {
        [Label("패턴, 레이어, 면적")] PatternLayer,
        [Label("레이어, 설명, 면적")] LayerDesc,
    }

    public enum OilPick
    {
        [Label("한 개씩 객체 선택")] One,
        [Label("여러 객체 선택")] Many,
    }

    public enum OilStart
    {
        [Label("사용자 지정")] User,
        [Label("객체 중심")] Center,
    }

    public enum OilEnd
    {
        [Label("사용자 지정")] User,
        [Label("고정 길이")] Fixed,
    }

    public sealed class OilSettings
    {
        [Setting("블록", "대상 객체", Column = 0)] public bool UseBlock { get; set; } = true;
        [Setting("선", "대상 객체", Column = 0)] public bool UseLine { get; set; } = true;
        [Setting("해치", "대상 객체", Column = 0)] public bool UseHatch { get; set; } = true;

        [Setting("레이어", "선 정보", Column = 0)] public bool LineLayer { get; set; } = true;
        [Setting("레이어 설명", "선 정보", Column = 0)] public bool LineDesc { get; set; } = false;
        [Setting("길이", "선 정보", Column = 0)] public bool LineLen { get; set; } = true;
        [Setting("길이 꼬리말 (단위)", "선 정보", Column = 0)] public string LineUnit { get; set; } = "m";
        [Setting("소수 자리", "선 정보", Column = 0)] public int LineDec { get; set; } = 2;
        [Setting("블록 이름", "블록 정보", Column = 0)] public bool BlockName { get; set; } = true;
        [Setting("블록 설명", "블록 정보", Column = 0)] public bool BlockDesc { get; set; } = false;
        [Setting("수량", "블록 정보", Column = 0)] public bool BlockQty { get; set; } = true;
        [Setting("수량 꼬리말 (단위)", "블록 정보", Column = 0)] public string BlockUnit { get; set; } = "EA";
        [Setting("표기 방식", "해치 정보", Column = 0)] public HatchInfo Hatch { get; set; } = HatchInfo.PatternLayer;
        [Setting("면적 꼬리말 (단위)", "해치 정보", Column = 0)] public string HatchUnit { get; set; } = "㎡";
        [Setting("소수 자리", "해치 정보", Column = 0)] public int HatchDec { get; set; } = 2;
        [Setting("길이·면적 산출 축척", "산출", Column = 0, Options = AreaFmt.ScaleOptions, Tip = AreaFmt.ScaleTip)] public double Scale { get; set; } = 1000;
        [Setting("소수 적용", "산출", Column = 0)] public RoundKind Round { get; set; } = RoundKind.Round;
        [Setting("단위값 적용", "산출", Column = 0)] public bool UseStep { get; set; } = false;
        [Setting("단위값", "산출", Column = 0, EnableIf = "UseStep")] public double Step { get; set; } = 5;

        [Setting("객체 선택 방식", "선택·지시선", Column = 1, Radio = true)] public OilPick Pick { get; set; } = OilPick.One;
        [Setting("같은 정보 객체는 묶어서 표시", "선택·지시선", Column = 1, EnableIf = "Pick=Many")] public bool Merge { get; set; } = true;
        [Setting("묶을 때 객체 하나만 지시선", "선택·지시선", Column = 1, EnableIf = "Pick=Many,Merge")] public bool OneLeader { get; set; } = false;
        [Setting("다중 지시선 스타일 (비우면 현재)", "선택·지시선", Column = 1)] public string Style { get; set; } = "";
        [Setting("지시선 전체 축척", "선택·지시선", Column = 1)] public double LeaderScale { get; set; } = 1;
        [Setting("시작 위치", "선택·지시선", Column = 1, EnableIf = "Pick=One")] public OilStart StartAt { get; set; } = OilStart.User;
        [Setting("끝 위치", "선택·지시선", Column = 1)] public OilEnd EndAt { get; set; } = OilEnd.User;
        [Setting("고정 길이 (문자 높이 배수)", "선택·지시선", Column = 1, EnableIf = "EndAt=Fixed")] public double FixedLen { get; set; } = 4;
        [Setting("지시선 각도 (°)", "선택·지시선", Column = 1, EnableIf = "EndAt=Fixed")] public double Angle { get; set; } = 45;

        [Setting("구분 (미리보기)", "표 설정", Column = 2)] public bool ColKind { get; set; } = true;
        [Setting("이름", "표 설정", Column = 2)] public bool ColName { get; set; } = true;
        [Setting("설명", "표 설정", Column = 2)] public bool ColDesc { get; set; } = false;
        [Setting("단위", "표 설정", Column = 2)] public bool ColUnit { get; set; } = true;
        [Setting("수량", "표 설정", Column = 2)] public bool ColQty { get; set; } = true;
        [Setting("같은 정보 수량 묶어서 표시", "표 설정", Column = 2)] public bool TableMerge { get; set; } = true;
        [Setting("글꼴 (문자 스타일)", "표 설정", Column = 2, Pick = PickKind.TextStyle)] public string TextStyle { get; set; } = "";
        [Setting("문자 높이", "표 설정", Column = 2, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("문자 폭", "표 설정", Column = 2)] public double WidthFactor { get; set; } = 1.0;
        [Setting("문자 레이어", "표 설정", Column = 2, Pick = PickKind.Layer)] public string TextLayer { get; set; } = "DC-정보표-문자";
        [Setting("표 레이어", "표 설정", Column = 2, Pick = PickKind.Layer)] public string TableLayer { get; set; } = "DC-정보표";
    }

    /// <summary>공종별 수량집계 — 번호·순번·선로·경계석·문자 주변 선·수목·창호·지시선</summary>
    public sealed class QtyMarkCommands
    {
        private static string CLayer => (string)Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("CLAYER");

        // ═════ DQ007 ═════════════════════════════════════════════
        [CommandMethod("DAONCAD", "DQ007", CommandFlags.Modal)]
        public void Snse()
        {
            const string code = "DQ007";
            var s = SettingsStore.Load<SnseSettings>(code);
            if (SettingsDialog.Show(code, "선택 객체에 일련 번호 표기", "선택한 객체들에 정렬 순서대로 번호를 씁니다.\n블록만 번호를 넣을 때는 블록 번호 표기 명령이 더 편합니다.", s,
                    new[] { new DialogAction("go", "객체 선택") }) == null) return;
            var types = new List<string>();
            if (s.UseLine) types.Add("LINE");
            if (s.UsePolyline) types.Add("LWPOLYLINE,POLYLINE");
            if (s.UseArc) types.Add("ARC,CIRCLE,ELLIPSE");
            if (s.UseSpline) types.Add("SPLINE");
            if (s.UseBlock) types.Add("INSERT");
            if (s.UseHatch) types.Add("HATCH");
            if (s.UseText) types.Add("TEXT,MTEXT");
            if (s.UsePoint) types.Add("POINT");
            if (types.Count == 0) { Acad.Write("\n객체 종류를 하나 이상 고르세요."); return; }
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n번호를 넣을 객체 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, string.Join(",", types)) }));
            if (r.Status != PromptStatus.OK) return;
            double h = s.TextHeight > 0 ? s.TextHeight : 2.5;
            int done = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var items = new List<(Entity e, Point3d at, bool open, string grp, int sel)>();
                var ids = r.Value.GetObjectIds();
                for (int i = 0; i < ids.Length; i++)
                {
                    var e = (Entity)tr.GetObject(ids[i], OpenMode.ForRead);
                    var at = MarkPoint(e, s.Pos, out bool open);
                    if (at == null) continue;
                    string grp = s.Group == SnseGroup.Color ? (e is BlockReference ? e.ColorIndex : QtyNum.EffColor(tr, e)).ToString("D3", CultureInfo.InvariantCulture)
                        : s.Group == SnseGroup.Layer ? e.Layer : "";
                    items.Add((e, at.Value, open, grp, i));
                }
                double tol = h;
                Func<(Entity e, Point3d at, bool open, string grp, int sel), double> k1, k2;
                switch (s.Order)
                {
                    case SnseOrder.TopLeft: k1 = x => -Math.Round(x.at.Y / tol); k2 = x => x.at.X; break;
                    case SnseOrder.LeftBottom: k1 = x => Math.Round(x.at.X / tol); k2 = x => x.at.Y; break;
                    case SnseOrder.LeftTop: k1 = x => Math.Round(x.at.X / tol); k2 = x => -x.at.Y; break;
                    case SnseOrder.BottomLeft: k1 = x => Math.Round(x.at.Y / tol); k2 = x => x.at.X; break;
                    default: k1 = x => x.sel; k2 = x => 0; break;
                }
                Acad.UseTextStyle(tr, s.TextStyle);
                if (!s.LayerSame) Acad.EnsureLayer(tr, s.Layer, 7);
                foreach (var g in items.GroupBy(x => x.grp).OrderBy(g => g.Key, StringComparer.CurrentCulture))
                {
                    int n = s.Start;
                    foreach (var it in g.OrderBy(k1).ThenBy(k2))
                    {
                        string text = QtyNum.Serial(n++, s.Digits, s.Prefix, s.Suffix);
                        string layer = s.LayerSame ? it.e.Layer : s.Layer;
                        double size = s.Shape == MarkShape.None ? h : Math.Max(h, s.ShapeSize * h);
                        double gap = s.Gap * h;
                        Point3d c = it.at;
                        if (s.Pos == MarkPos.Top || (s.Pos == MarkPos.Center && it.open)) c = new Point3d(c.X, c.Y + gap + size / 2, 0);
                        else if (s.Pos == MarkPos.Bottom) c = new Point3d(c.X, c.Y - gap - size / 2, 0);
                        var tid = QtyTable.Text(tr, c, h, s.WidthFactor, text, layer);
                        if (s.LayerSame) ((Entity)tr.GetObject(tid, OpenMode.ForWrite)).Color = it.e.Color;
                        Entity shape = null;
                        if (s.Shape == MarkShape.Circle) shape = new Circle(c, Vector3d.ZAxis, size / 2);
                        else if (s.Shape == MarkShape.Rect)
                        {
                            var pl = new Polyline();
                            pl.AddVertexAt(0, new Point2d(c.X - size / 2, c.Y - size / 2), 0, 0, 0);
                            pl.AddVertexAt(1, new Point2d(c.X + size / 2, c.Y - size / 2), 0, 0, 0);
                            pl.AddVertexAt(2, new Point2d(c.X + size / 2, c.Y + size / 2), 0, 0, 0);
                            pl.AddVertexAt(3, new Point2d(c.X - size / 2, c.Y + size / 2), 0, 0, 0);
                            pl.Closed = true; shape = pl;
                        }
                        if (shape != null)
                        {
                            var sid = Acad.Add(tr, shape, layer);
                            if (s.LayerSame) ((Entity)tr.GetObject(sid, OpenMode.ForWrite)).Color = it.e.Color;
                        }
                        done++;
                    }
                }
                tr.Commit();
            }
            Acad.Write($"\n번호 {done}개를 썼습니다.");
        }

        /// <summary>번호 위치 점. open = 열린 선 종류</summary>
        private static Point3d? MarkPoint(Entity e, MarkPos pos, out bool open)
        {
            open = false;
            if (e is DBPoint pt) return pt.Position;
            var cv = e as Curve;
            bool closed = cv == null || cv.Closed || e is Circle || e is Ellipse && ((Ellipse)e).StartAngle == 0 && Math.Abs(((Ellipse)e).EndAngle - Math.PI * 2) < 1e-9;
            if (cv != null && !closed)
            {
                open = true;
                if (pos == MarkPos.Center)
                {
                    double l = LenLabel.Len(cv);
                    if (double.IsNaN(l)) return null;
                    return cv.GetPointAtDist(l / 2);
                }
                var a = cv.StartPoint; var b = cv.EndPoint;
                bool aHigher = a.Y >= b.Y;
                return pos == MarkPos.Top ? (aHigher ? a : b) : (aHigher ? b : a);
            }
            var ext = AreaGeom.Ext(e);
            if (ext == null) return null;
            var c = QtyNum.Center(ext.Value);
            if (pos == MarkPos.Top) return new Point3d(c.X, ext.Value.MaxPoint.Y, 0);
            if (pos == MarkPos.Bottom) return new Point3d(c.X, ext.Value.MinPoint.Y, 0);
            return c;
        }

        // ═════ DQ011 ═════════════════════════════════════════════
        private const string SlsnTag = "DQ011";

        [CommandMethod("DAONCAD", "DQ011", CommandFlags.Modal)]
        public void Slsn()
        {
            const string code = "DQ011";
            var s = SettingsStore.Load<SlsnSettings>(code);
            var key = SettingsDialog.Show(code, "순번 객체 길이 집계", "① 객체에 순번(+길이) 문자를 쓰고 ② 그 문자들을 골라 순번별 길이 표를 그립니다.\n순번 문자에는 길이·레이어가 숨은 데이터로 들어가므로 문자 내용만 고치면 표에 반영되지 않습니다.", s,
                new[] { new DialogAction("MARK", "① 순번 표기"), new DialogAction("TABLE", "② 집계표 그리기"), new DialogAction("RENUM", "순번 변경") });
            if (key == null) return;
            if (key == "MARK") SlsnMark(s);
            else if (key == "TABLE") SlsnTable(s);
            else SlsnRenumber(s);
        }

        private static void SlsnMark(SlsnSettings s)
        {
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, LenLabel.CurveTypes) });
            double h = s.TextHeight > 0 ? s.TextHeight : 2.5;
            int n = s.Start, done = 0;
            void Write(Transaction tr, Curve c)
            {
                foreach (var sp in LenLabel.Spots(c, s.PerSegment, LabelAt.Mid))
                {
                    double m = AreaFmt.Apply(AreaFmt.ToM(sp.len, s.Scale), s.Decimals, s.Round, false, 0);
                    string serial = QtyNum.Serial(n, s.Digits, "", "");
                    string text = (s.Prefix ?? "") + serial + (s.Suffix ?? "") + (s.WithLength ? (s.LPrefix ?? "") + AreaFmt.Num(m, s.Decimals, s.Thousands) + (s.LSuffix ?? "") : "");
                    var id = LenLabel.Put(tr, sp.p, sp.dir, text, h, s.WidthFactor, h * 0.4, s.Side, LabelDir.Along, false, HAlignKind.Center, s.LayerSame ? c.Layer : s.Layer, s.LayerSame ? c : null);
                    QtyXData.Set(tr, tr.GetObject(id, OpenMode.ForWrite), new[] { SlsnTag, n.ToString(CultureInfo.InvariantCulture), QtyXData.S(m), c.Layer, serial });
                    n++; done++;
                }
            }
            if (s.Order == SlsnOrder.OneByOne)
            {
                while (true)
                {
                    var c = Acad.PickCurve($"순번 {n}을(를) 쓸 객체 선택 (엔터 = 끝): ", true);
                    if (c.IsNull) break;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        Acad.UseTextStyle(tr, s.TextStyle);
                        if (!s.LayerSame) Acad.EnsureLayer(tr, s.Layer, 7);
                        Write(tr, (Curve)tr.GetObject(c, OpenMode.ForRead));
                        tr.Commit();
                    }
                }
            }
            else
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n순번을 쓸 객체 선택: " }, filter);
                if (r.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.UseTextStyle(tr, s.TextStyle);
                    if (!s.LayerSame) Acad.EnsureLayer(tr, s.Layer, 7);
                    var list = r.Value.GetObjectIds().Select((id, i) => (c: (Curve)tr.GetObject(id, OpenMode.ForRead), i)).ToList();
                    Func<Curve, Point3d> mid = c => { var e = AreaGeom.Ext(c); return e == null ? c.StartPoint : QtyNum.Center(e.Value); };
                    IEnumerable<(Curve c, int i)> ord;
                    if (s.Order == SlsnOrder.Selection) ord = list.OrderBy(x => x.i);
                    else if (s.Order == SlsnOrder.Layer) ord = list.OrderBy(x => x.c.Layer, StringComparer.CurrentCulture).ThenBy(x => -Math.Round(mid(x.c).Y / h)).ThenBy(x => mid(x.c).X);
                    else ord = list.OrderBy(x => -Math.Round(mid(x.c).Y / h)).ThenBy(x => mid(x.c).X);
                    foreach (var x in ord.ToList()) Write(tr, x.c);
                    tr.Commit();
                }
            }
            Acad.Write($"\n순번 {done}개를 썼습니다. 표는 [② 집계표 그리기]로 그립니다.");
        }

        private static List<(ObjectId id, string[] d)> PickTagged(string tag, string msg)
        {
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n" + msg },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "TEXT,MTEXT"), new TypedValue((int)DxfCode.ExtendedDataRegAppName, QtyXData.App) }));
            var res = new List<(ObjectId, string[])>();
            if (r.Status != PromptStatus.OK) return res;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                foreach (var id in r.Value.GetObjectIds())
                {
                    var d = QtyXData.Get(tr.GetObject(id, OpenMode.ForRead));
                    if (d != null && d.Length > 0 && d[0] == tag) res.Add((id, d));
                }
            return res;
        }

        private static void SlsnTable(SlsnSettings s)
        {
            var tagged = PickTagged(SlsnTag, "집계할 순번 문자 선택 (전체를 골라도 순번 문자만 잡힙니다): ");
            if (tagged.Count == 0) { Acad.Write("\n순번 문자가 없습니다."); return; }
            var rows = tagged.Select(x => (no: (int)QtyXData.D(x.d[1]), len: QtyXData.D(x.d[2]), layer: x.d.Length > 3 ? x.d[3] : "", serial: x.d.Length > 4 ? x.d[4] : x.d[1], id: x.id))
                .OrderBy(x => x.no).ToList();
            var header = new List<string> { s.TitleNo };
            if (s.LayerCol) header.Add(s.TitleLayer);
            header.Add(s.TitleLen);
            if (s.RemarkCol) header.Add(s.TitleRemark);
            var table = new List<string[]>();
            foreach (var x in rows)
            {
                var r = new List<string> { (s.Prefix ?? "") + x.serial + (s.Suffix ?? "") };
                if (s.LayerCol) r.Add(x.layer);
                r.Add(AreaFmt.Num(x.len, s.Decimals, s.Thousands));
                if (s.RemarkCol) r.Add("");
                table.Add(r.ToArray());
            }
            var tot = new string[header.Count]; tot[0] = "합계"; tot[header.IndexOf(s.TitleLen)] = AreaFmt.Num(rows.Sum(x => x.len), s.Decimals, s.Thousands);
            table.Add(tot);
            if (s.Excel) CountScope.ToExcel(header.ToArray(), table, s.ChooseSheet);
            var ins = Acad.GetPoint("표 삽입점(왼쪽 위) 지정: ");
            if (ins == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                double h = s.TextHeight > 0 ? s.TextHeight : 2.5;
                string textLayer = s.TextLayer;
                if (s.TableTextSame) textLayer = ((Entity)tr.GetObject(rows[0].id, OpenMode.ForRead)).Layer;
                Acad.UseTextStyle(tr, s.TextStyle);
                Acad.EnsureLayer(tr, textLayer, 7);
                Acad.EnsureLayer(tr, s.TableLayer, 8);
                var made = QtyTable.Draw(tr, ins.Value, header.ToArray(), table, header.Select(x => x == s.TitleLen).ToArray(), h, s.WidthFactor, textLayer, s.TableLayer);
                if (s.GroupTable) QtyTable.Group(tr, made, "다온CAD 순번표");
                tr.Commit();
            }
            Acad.Write($"\n순번 {rows.Count}개, 합계 {AreaFmt.Num(rows.Sum(x => x.len), s.Decimals, s.Thousands)} m");
        }

        private static void SlsnRenumber(SlsnSettings s)
        {
            while (true)
            {
                var tagged = PickTagged(SlsnTag, "순번을 바꿀 순번 문자 하나 선택: ");
                if (tagged.Count == 0) return;
                var (id, d) = tagged[0];
                var nv = Acad.GetString($"새 순번 <{d[1]}>: ");
                if (string.IsNullOrWhiteSpace(nv)) return;
                if (!int.TryParse(nv.Trim(), out int no)) { Acad.Write("\n숫자를 입력하세요."); continue; }
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    string oldSerial = d.Length > 4 ? d[4] : d[1];
                    string newSerial = QtyNum.Serial(no, s.Digits, "", "");
                    string txt = LenLabel.GetText(e) ?? "";
                    string pre = (s.Prefix ?? "") + oldSerial + (s.Suffix ?? "");
                    LenLabel.SetText(e, txt.StartsWith(pre) ? (s.Prefix ?? "") + newSerial + (s.Suffix ?? "") + txt.Substring(pre.Length) : txt.Replace(oldSerial, newSerial));
                    var nd = d.ToArray(); nd[1] = no.ToString(CultureInfo.InvariantCulture);
                    if (nd.Length > 4) nd[4] = newSerial;
                    QtyXData.Set(tr, e, nd);
                    tr.Commit();
                }
            }
        }

        // ═════ DQ012 / DQ024 ═══════════════════════════════════════
        private const string DllTag = "DQ012";

        [CommandMethod("DAONCAD", "DQ012", CommandFlags.Modal)]
        public void Dll() => DllRun("DQ012", false);

        /// <summary>순번별: 그린 선마다 번호를 붙이고 표도 선마다 한 줄</summary>
        [CommandMethod("DAONCAD", "DQ024", CommandFlags.Modal)]
        public void Dll2() => DllRun("DQ024", true);

        private static void DllRun(string code, bool serial)
        {
            var s = SettingsStore.Load<DllSettings>(code);
            if (serial) s.GroupLayer = false;
            var key = SettingsDialog.Show(code, serial ? "선을 그려 길이 수량 집계 (순번별)" : "선을 그려 길이 수량 집계",
                "도면 위에 선을 그려 가며 길이를 표기하고, 끝의 '계' 문자를 골라 레이어별 수량표를 그립니다.\n그리는 중 [이전 되돌리기(C)/새 선 시작(N)/위로(U)/아래로(D)] — U·D는 수직 길이를 더합니다.", s,
                new[] { new DialogAction("DRAW", "선 그리기"), new DialogAction("TABLE", "수량표 그리기") });
            if (key == null) return;
            if (key == "DRAW") DllDraw(s, serial);
            else DllTable(s, serial);
        }

        private static void DllDraw(DllSettings s, bool serial)
        {
            string layer = (s.LayerPrefix ?? "") + (string.IsNullOrWhiteSpace(s.Layer) ? "선로" : s.Layer.Trim());
            double h = s.TextHeight > 0 ? s.TextHeight : 2.5;
            int lineNo = 1;
            if (serial)
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    foreach (ObjectId id in (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead))
                    {
                        if (id.ObjectClass.DxfName != "TEXT") continue;
                        var d = QtyXData.Get(tr.GetObject(id, OpenMode.ForRead));
                        if (d != null && d.Length > 2 && d[0] == DllTag) lineNo = Math.Max(lineNo, (int)QtyXData.D(d[2]) + 1);
                    }
            string F(double drawingLen) => (s.Prefix ?? "") + AreaFmt.Num(AreaFmt.Apply(AreaFmt.ToM(drawingLen, s.Scale), s.Decimals, s.Round, false, 0), s.Decimals, s.Thousands) + (s.Suffix ?? "");
            string Fm(double m) => AreaFmt.Num(AreaFmt.Apply(m, s.Decimals, s.Round, false, 0), s.Decimals, s.Thousands);
            using (var tr0 = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr0, layer, 7);
                Acad.UseTextStyle(tr0, s.TextStyle);
                tr0.Commit();
            }
            while (true)
            {
                var p0 = Acad.Ed.GetPoint($"\n[{layer}] 선 시작 점 지정 (엔터 = 끝): ");
                if (p0.Status != PromptStatus.OK) return;
                var ucs = Acad.Ed.CurrentUserCoordinateSystem;
                var pts = new List<Point3d> { p0.Value };
                var parts = new List<(string kind, double m, List<ObjectId> made)>();   // kind: L·U·D
                ObjectId plId = ObjectId.Null, startLabel = ObjectId.Null;
                bool newLine = false;
                if (s.LayerAtStart)
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        startLabel = Acad.AddText(tr, p0.Value.TransformBy(ucs) + new Vector3d(0, h * 0.6, 0), h, layer, layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                        tr.Commit();
                    }
                while (true)
                {
                    var o = new PromptPointOptions("\n다음 점 지정 또는 [이전 되돌리기(C)/새 선 시작(N)/위로(U)/아래로(D)] <끝>: ", "C N U D")
                    { UseBasePoint = true, BasePoint = pts[pts.Count - 1], UseDashedLine = true, AllowNone = true };
                    var r = Acad.Ed.GetPoint(o);
                    if (r.Status == PromptStatus.Keyword)
                    {
                        string kw = r.StringResult;
                        if (kw == "C")
                        {
                            if (parts.Count == 0) continue;
                            var last = parts[parts.Count - 1]; parts.RemoveAt(parts.Count - 1);
                            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                            {
                                foreach (var id in last.made) if (!id.IsErased) tr.GetObject(id, OpenMode.ForWrite).Erase();
                                if (last.kind == "L")
                                {
                                    pts.RemoveAt(pts.Count - 1);
                                    var pl = (Polyline)tr.GetObject(plId, OpenMode.ForWrite);
                                    if (pl.NumberOfVertices > 2) pl.RemoveVertexAt(pl.NumberOfVertices - 1);
                                    else { pl.Erase(); plId = ObjectId.Null; }
                                }
                                tr.Commit();
                            }
                            continue;
                        }
                        if (kw == "N") { newLine = true; break; }
                        var lv = Acad.GetDouble(kw == "U" ? "위로 올라가는 길이 (m): " : "아래로 내려가는 길이 (m): ", 0, false);
                        if (lv == null || lv.Value <= 0) continue;
                        using (var tr = Acad.Db.TransactionManager.StartTransaction())
                        {
                            var at = pts[pts.Count - 1].TransformBy(ucs);
                            var tid = Acad.AddText(tr, at + new Vector3d(h * 0.5, -h * 0.5, 0), h * 0.9, kw + ":" + Fm(lv.Value), layer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextTop);
                            parts.Add((kw, lv.Value, new List<ObjectId> { tid }));
                            tr.Commit();
                        }
                        continue;
                    }
                    if (r.Status == PromptStatus.None) break;
                    if (r.Status != PromptStatus.OK) { newLine = false; break; }
                    var a = pts[pts.Count - 1].TransformBy(ucs); var b = r.Value.TransformBy(ucs);
                    pts.Add(r.Value);
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        if (plId.IsNull)
                        {
                            var pl = new Polyline();
                            pl.AddVertexAt(0, new Point2d(a.X, a.Y), 0, s.LineWidth, s.LineWidth);
                            pl.AddVertexAt(1, new Point2d(b.X, b.Y), 0, s.LineWidth, s.LineWidth);
                            plId = Acad.Add(tr, pl, layer);
                            var plw = (Polyline)tr.GetObject(plId, OpenMode.ForWrite);
                            if (s.LineColor >= 0 && s.LineColor <= 256) plw.ColorIndex = s.LineColor;
                        }
                        else
                        {
                            var pl = (Polyline)tr.GetObject(plId, OpenMode.ForWrite);
                            pl.AddVertexAt(pl.NumberOfVertices, new Point2d(b.X, b.Y), 0, s.LineWidth, s.LineWidth);
                        }
                        double len = a.DistanceTo(b);
                        var tid = LenLabel.Put(tr, a + (b - a) / 2, b - a, F(len), h, s.WidthFactor, h * 0.4, LabelSide.Above, LabelDir.Along, false, HAlignKind.Center, layer, null);
                        parts.Add(("L", AreaFmt.ToM(len, s.Scale), new List<ObjectId> { tid }));
                        tr.Commit();
                    }
                }
                if (parts.Count > 0)
                {
                    double total = parts.Sum(x => x.m);
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        var end = pts[pts.Count - 1].TransformBy(ucs);
                        string label = (serial ? "[" + lineNo + "] " : "") + (s.LayerAtTotal ? layer + " " : "") + "계 " + F(total * AreaFmt.UnitsPerMeter(s.Scale));
                        var tid = Acad.AddText(tr, end + new Vector3d(h * 0.5, h * 0.5, 0), h, label, layer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);
                        var data = new List<string> { DllTag, layer, lineNo.ToString(CultureInfo.InvariantCulture) };
                        data.AddRange(parts.Select(x => (x.kind == "L" ? "" : x.kind + ":") + QtyXData.S(x.m)));
                        QtyXData.Set(tr, tr.GetObject(tid, OpenMode.ForWrite), data);
                        tr.Commit();
                    }
                    Acad.Write($"\n[{layer}] 계 {Fm(total)} m");
                    lineNo++;
                }
                else if (!startLabel.IsNull)
                    using (var tr = Acad.Db.TransactionManager.StartTransaction()) { tr.GetObject(startLabel, OpenMode.ForWrite).Erase(); tr.Commit(); }
                if (!newLine) return;
            }
        }

        private static void DllTable(DllSettings s, bool serial)
        {
            var tagged = PickTagged(DllTag, "'계' 문자 선택 (작업 영역 전체를 골라도 '계' 문자만 잡힙니다): ");
            if (tagged.Count == 0) { Acad.Write("\n'계' 문자가 없습니다."); return; }
            double h = s.TextHeight > 0 ? s.TextHeight : 2.5;
            string Fm(double m) => AreaFmt.Num(AreaFmt.Apply(m, s.Decimals, s.Round, false, 0), s.Decimals, s.Thousands);
            var lines = tagged.Select(x =>
            {
                var parts = x.d.Skip(3).Select(p => { int k = p.IndexOf(':'); return (label: k > 0 ? p.Substring(0, k + 1) : "", m: QtyXData.D(k > 0 ? p.Substring(k + 1) : p)); }).ToList();
                return (layer: x.d[1], no: (int)QtyXData.D(x.d[2]), parts);
            }).ToList();
            var groups = s.GroupLayer
                ? lines.GroupBy(x => x.layer).OrderBy(g => g.Key, StringComparer.CurrentCulture).Select(g => (name: g.Key, parts: g.SelectMany(x => x.parts).ToList())).ToList()
                : lines.OrderBy(x => x.layer, StringComparer.CurrentCulture).ThenBy(x => x.no).Select(x => (name: (serial ? "[" + x.no + "] " : "") + x.layer, parts: x.parts)).ToList();
            var header = new List<string> { s.TitleLayer };
            if (s.BasisCol) header.Add(s.TitleBasis);
            header.Add(s.TitleLen);
            var table = new List<string[]>();
            foreach (var g in groups)
            {
                double tot = g.parts.Sum(p => p.m);
                var chunks = s.BasisCol ? QtyNum.Wrap(g.parts.Select(p => p.label + Fm(p.m)).ToList(), s.OpSpaces, Math.Max(10, s.BasisWidth) * h, h, s.WidthFactor) : new List<string>();
                var r = new List<string> { g.name };
                if (s.BasisCol) r.Add(chunks[0]);
                r.Add(Fm(tot));
                table.Add(r.ToArray());
                for (int i = 1; i < chunks.Count; i++) { var e = new string[header.Count]; e[1] = chunks[i]; table.Add(e); }
            }
            var sum = new string[header.Count]; sum[0] = "합계"; sum[header.Count - 1] = Fm(groups.Sum(g => g.parts.Sum(p => p.m)));
            table.Add(sum);
            if (s.Excel) CountScope.ToExcel(header.ToArray(), table, s.ChooseSheet);
            var ins = Acad.GetPoint("표 삽입점(왼쪽 위) 지정: ");
            if (ins == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, s.TextStyle);
                Acad.EnsureLayer(tr, s.TextLayer, 7);
                Acad.EnsureLayer(tr, s.TableLayer, 8);
                var made = QtyTable.Draw(tr, ins.Value, header.ToArray(), table, header.Select((x, i) => i == header.Count - 1).ToArray(), h, s.WidthFactor, s.TextLayer, s.TableLayer);
                if (s.GroupTable) QtyTable.Group(tr, made, "다온CAD 선로 수량표");
                tr.Commit();
            }
        }

        // ═════ DQ009 ══════════════════════════════════════════════
        [CommandMethod("DAONCAD", "DQ009", CommandFlags.Modal)]
        public void Clr()
        {
            const string code = "DQ009";
            var s = SettingsStore.Load<ClrSettings>(code);
            if (SettingsDialog.Show(code, "경계석 길이 산출", "경계석(선·호·폴리선)을 직선부와 곡선부(반지름별)로 나눠 길이를 산출하고 표를 그립니다.", s,
                    new[] { new DialogAction("go", "객체 선택") }) == null) return;
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n경계석 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,ARC,LWPOLYLINE,CIRCLE") }));
            if (r.Status != PromptStatus.OK) return;
            double straight = 0;
            var curves = new Dictionary<string, double>();     // R 문자 → 길이(m)
            string RKey(double rm) => rm.ToString("0.###", CultureInfo.InvariantCulture);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (s.SplitLayers) { Acad.EnsureLayer(tr, s.StraightLayer, (short)s.StraightColor); Acad.EnsureLayer(tr, s.CurveLayer, (short)s.CurveColor); }
                double lh = s.LabelHeight > 0 ? s.LabelHeight : 1.5;
                foreach (var id in r.Value.GetObjectIds())
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var pieces = new List<Curve>();
                    bool exploded = false;
                    if (e is Polyline pl)
                    {
                        var coll = new DBObjectCollection();
                        pl.Explode(coll);
                        foreach (DBObject o in coll) if (o is Curve c) pieces.Add(c);
                        exploded = true;
                    }
                    else pieces.Add((Curve)e);
                    foreach (var c in pieces)
                    {
                        double len = LenLabel.Len(c);
                        if (double.IsNaN(len) || len < 1e-9) continue;
                        double m = AreaFmt.ToM(len, s.Scale);
                        double rad = c is Arc a ? a.Radius : c is Circle ci ? ci.Radius : 0;
                        double rm = AreaFmt.ToM(rad, s.Scale);
                        bool isCurve = rad > 0 && !(s.RToStraight && rm >= s.RLimit - 1e-9);
                        if (isCurve) { string k = RKey(rm); curves[k] = curves.TryGetValue(k, out double v) ? v + m : m; }
                        else straight += m;
                        string lay = !isCurve ? s.StraightLayer : s.SplitByR ? s.CurveLayer + "-R" + RKey(rm) : s.CurveLayer;
                        if (s.SplitLayers && isCurve && s.SplitByR) Acad.EnsureLayer(tr, lay, (short)s.CurveColor);
                        if (s.Label)
                        {
                            var sp = LenLabel.Spots(c, false, LabelAt.Mid);
                            if (sp.Count > 0)
                                LenLabel.Put(tr, sp[0].p, sp[0].dir, (isCurve ? s.RPrefix + RKey(rm) + " " : "") + "L=" + AreaFmt.Num(m, s.Decimals, true), lh, 1, lh * 0.3,
                                    LabelSide.Above, LabelDir.Along, false, HAlignKind.Center, s.SplitLayers ? lay : e.Layer, null);
                        }
                        if (exploded)
                        {
                            if (s.SplitLayers) Acad.Add(tr, c, lay);
                            else c.Dispose();
                        }
                        else if (s.SplitLayers) { c.UpgradeOpen(); c.Layer = lay; }
                    }
                    if (exploded && s.SplitLayers) { e.UpgradeOpen(); e.Erase(); }
                }
                tr.Commit();
            }
            if (straight <= 0 && curves.Count == 0) { Acad.Write("\n산출할 길이가 없습니다."); return; }
            string N(double v) => AreaFmt.Num(v, s.Decimals, true);
            var header = new List<string>();
            if (s.SymbolCol) header.Add(s.TitleSymbol);
            header.Add(s.TitleKind);
            if (s.SpecCol) header.Add(s.TitleSpec);
            header.Add(s.TitleUnit); header.Add(s.TitleQty);
            if (s.RemarkCol) header.Add(s.TitleRemark);
            var rows = new List<string[]>(); var rowLayer = new List<string>();
            void Row(string kind, string spec, double qty, string lay)
            {
                var x = new List<string>();
                if (s.SymbolCol) x.Add("");
                x.Add(kind);
                if (s.SpecCol) x.Add(spec);
                x.Add("m"); x.Add(N(qty));
                if (s.RemarkCol) x.Add(s.SpecCol ? "" : spec);
                rows.Add(x.ToArray()); rowLayer.Add(lay);
            }
            if (straight > 0) Row("직선부", "", straight, s.StraightLayer);
            if (s.TableByR)
                foreach (var kv in curves.OrderBy(k => QtyXData.D(k.Key))) Row("곡선부", (s.RPrefix ?? "") + kv.Key, kv.Value, s.SplitByR ? s.CurveLayer + "-R" + kv.Key : s.CurveLayer);
            else if (curves.Count > 0) Row("곡선부", "", curves.Values.Sum(), s.CurveLayer);
            Row("계", "", straight + curves.Values.Sum(), null);
            rows[rows.Count - 1][header.IndexOf(s.TitleUnit)] = "m";
            var ins = Acad.GetPoint("표 삽입점(왼쪽 위) 지정: ");
            if (ins == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                double h = s.TextHeight > 0 ? s.TextHeight : 2.5;
                Acad.UseTextStyle(tr, s.TextStyle);
                Acad.EnsureLayer(tr, s.TextLayer, 7);
                Acad.EnsureLayer(tr, s.TableLayer, 8);
                var minW = new double[header.Count];
                if (s.SymbolCol) minW[0] = h * 5;
                QtyTable.Draw(tr, ins.Value, header.ToArray(), rows, header.Select(x => x == s.TitleQty).ToArray(), h, s.WidthFactor, s.TextLayer, s.TableLayer, minW, out var left, out var width, out var rh);
                if (s.SymbolCol && s.SplitLayers)
                    for (int i = 0; i < rows.Count; i++)
                    {
                        if (rowLayer[i] == null) continue;
                        double y = ins.Value.Y - (i + 1.5) * rh;
                        Acad.Add(tr, new Line(new Point3d(left[0] + h * 0.6, y, 0), new Point3d(left[0] + width[0] - h * 0.6, y, 0)), rowLayer[i]);
                    }
                tr.Commit();
            }
            Acad.Write($"\n직선부 {N(straight)} m, 곡선부 {N(curves.Values.Sum())} m ({curves.Count}종 R), 계 {N(straight + curves.Values.Sum())} m");
        }

        // ═════ DQ016 ═════════════════════════════════════════════
        [CommandMethod("DAONCAD", "DQ016", CommandFlags.Modal)]
        public void Clet()
        {
            const string code = "DQ016";
            var s = SettingsStore.Load<CletSettings>(code);
            if (SettingsDialog.Show(code, "문자 주변 선 길이 산출", "문자 위·아래에 문자와 같은 방향으로 그려진 선을 찾아 길이를 산출합니다.\n(예: 보 기호 문자 → 보 길이)", s,
                    new[] { new DialogAction("go", "문자 선택") }) == null) return;
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n문자 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "TEXT,MTEXT") }));
            if (r.Status != PromptStatus.OK) return;
            var layers = new HashSet<string>((s.Layers ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
            var results = new List<(string text, double m, Point3d at, Vector3d dir, Point3d textAt)>();
            int missing = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lines = new List<Curve>();
                foreach (ObjectId id in (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead))
                {
                    string dn = id.ObjectClass.DxfName;
                    if (dn != "LINE" && dn != "LWPOLYLINE") continue;
                    var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
                    if (layers.Count > 0 && !layers.Contains(c.Layer)) continue;
                    lines.Add(c);
                }
                var texts = r.Value.GetObjectIds().Select(id => (Entity)tr.GetObject(id, OpenMode.ForRead)).ToList();
                double tolSort = texts.Select(t => t is DBText dt ? dt.Height : ((MText)t).TextHeight).DefaultIfEmpty(1).Max();
                texts = texts.OrderBy(t => { var e = AreaGeom.Ext(t); return e == null ? 0 : -Math.Round(e.Value.MaxPoint.Y / tolSort); })
                    .ThenBy(t => { var e = AreaGeom.Ext(t); return e == null ? 0 : e.Value.MinPoint.X; }).ToList();
                if (s.Write) Acad.EnsureLayer(tr, s.Layer, 7);
                foreach (var t in texts)
                {
                    double ang = t is DBText d ? d.Rotation : ((MText)t).Rotation;
                    double th = t is DBText d2 ? d2.Height : ((MText)t).ActualHeight;
                    var ext = AreaGeom.Ext(t);
                    if (ext == null) continue;
                    var c = QtyNum.Center(ext.Value);
                    var u = new Vector3d(Math.Cos(ang), Math.Sin(ang), 0);
                    double reach = th / 2 + s.SearchDist;
                    Curve best = null; double bestD = double.MaxValue;
                    foreach (var ln in lines)
                    {
                        var a = ln.StartPoint; var b = ln.EndPoint;
                        if (ln is Polyline pl && pl.NumberOfVertices != 2) { if (!NearPolySeg(pl, c, u, reach, out double pd)) continue; if (pd < bestD) { bestD = pd; best = ln; } continue; }
                        if (!SegNear(a, b, c, u, reach, out double dd)) continue;
                        if (dd < bestD) { bestD = dd; best = ln; }
                    }
                    string content = (LenLabel.GetText(t) ?? "").Trim();
                    if (best == null)
                    {
                        missing++;
                        if (s.MarkMissing) Acad.Add(tr, new Circle(c, Vector3d.ZAxis, Math.Max(th, (ext.Value.MaxPoint.X - ext.Value.MinPoint.X) / 2 + th * 0.5)), s.Layer);
                        continue;
                    }
                    double m = AreaFmt.ToM(LenLabel.Len(best), s.Scale);
                    results.Add((content, m, c, u, c));
                    if (s.Recolor) { best.UpgradeOpen(); best.ColorIndex = s.Color; best.DowngradeOpen(); }
                    if (s.Write)
                    {
                        string label = (s.Number ? results.Count + ". " : "") + content + " L=" + AreaFmt.Num(m, s.Decimals, true);
                        LenLabel.Put(tr, c, u, label, s.TextHeight > 0 ? s.TextHeight : 2, 1, th * 0.6 + s.TextHeight * 0.3, LabelSide.Below, LabelDir.Along, false, HAlignKind.Center, s.Layer, null);
                    }
                }
                tr.Commit();
            }
            Acad.Write($"\n선 길이 산출 {results.Count}개" + (missing > 0 ? $", 못 찾은 문자 {missing}개" + (s.MarkMissing ? "(원 표시)" : "") : "") + $", 합계 {AreaFmt.Num(results.Sum(x => x.m), s.Decimals, true)} m");
            if (s.Excel && results.Count > 0)
            {
                var header = s.Number ? new[] { "번호", "문자", "길이(m)" } : new[] { "문자", "길이(m)" };
                var rows = results.Select((x, i) => s.Number ? new[] { (i + 1).ToString(CultureInfo.InvariantCulture), x.text, AreaFmt.Num(x.m, s.Decimals, false) }
                    : new[] { x.text, AreaFmt.Num(x.m, s.Decimals, false) }).ToList();
                CountScope.ToExcel(header, rows, s.ChooseSheet);
            }
        }

        /// <summary>선분 a-b가 문자 방향 u와 나란하고, 문자 중심 c에서 수직 거리 reach 안이며, c가 선분 범위 안에 투영되는지</summary>
        private static bool SegNear(Point3d a, Point3d b, Point3d c, Vector3d u, double reach, out double dist)
        {
            dist = double.MaxValue;
            var v = b - a; double len = v.Length;
            if (len < 1e-9) return false;
            var dir = v / len;
            if (Math.Abs(dir.X * u.X + dir.Y * u.Y) < Math.Cos(5 * Math.PI / 180)) return false;
            double t = (c - a).DotProduct(dir);
            if (t < -reach || t > len + reach) return false;
            var foot = a + dir * Math.Max(0, Math.Min(len, t));
            dist = new Vector3d(c.X - foot.X, c.Y - foot.Y, 0).Length;
            return Math.Abs((c - a).X * -dir.Y + (c - a).Y * dir.X) <= reach;
        }

        private static bool NearPolySeg(Polyline pl, Point3d c, Vector3d u, double reach, out double best)
        {
            best = double.MaxValue; bool any = false;
            int n = pl.Closed ? pl.NumberOfVertices : pl.NumberOfVertices - 1;
            for (int i = 0; i < n; i++)
            {
                if (pl.GetSegmentType(i) != SegmentType.Line) continue;
                var seg = pl.GetLineSegmentAt(i);
                if (SegNear(seg.StartPoint, seg.EndPoint, c, u, reach, out double d) && d < best) { best = d; any = true; }
            }
            return any;
        }

        // ═════ DQ019 ═════════════════════════════════════════════
        [CommandMethod("DAONCAD", "DQ019", CommandFlags.Modal)]
        public void Clba()
        {
            const string code = "DQ019";
            var s = SettingsStore.Load<ClbaSettings>(code);
            while (true)
            {
                var key = SettingsDialog.Show(code, "조경 수목 속성 블록 집계", "수종·규격·수량 속성이 있는 수목 블록을 집계해 표로 그립니다.\n[블록 선택]으로 블록과 태그를 먼저 정하세요.", s,
                    new[] { new DialogAction("PICK", "블록 선택"), new DialogAction("GO", "집계") });
                if (key == null) return;
                if (key == "PICK") { ClbaPick(s); SettingsStore.Save(code, s); continue; }
                break;
            }
            if (string.IsNullOrWhiteSpace(s.TagName)) { Acad.Write("\n수종 태그를 정하세요."); return; }
            var names = new HashSet<string>((s.BlockNames ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n집계할 수목 블록 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") }));
            if (r.Status != PromptStatus.OK) return;
            var agg = new Dictionary<string, (string kind, string name, string spec, double qty, int order)>();
            var kindOrder = new List<string>();
            int skipped = 0;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                foreach (var id in r.Value.GetObjectIds())
                {
                    var br = (BlockReference)tr.GetObject(id, OpenMode.ForRead);
                    string bn = ((BlockTableRecord)tr.GetObject(br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord, OpenMode.ForRead)).Name;
                    if (names.Count > 0 && !names.Contains(bn)) { skipped++; continue; }
                    var att = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (ObjectId aid in br.AttributeCollection)
                        if (tr.GetObject(aid, OpenMode.ForRead) is AttributeReference ar) att[ar.Tag] = ar.TextString?.Trim() ?? "";
                    if (!att.TryGetValue(s.TagName, out var name) || name.Length == 0) { skipped++; continue; }
                    att.TryGetValue(s.TagSpec ?? "", out var spec);
                    double q = 1;
                    if (!string.IsNullOrWhiteSpace(s.TagQty) && att.TryGetValue(s.TagQty, out var qs)) q = LenLabel.Number(qs) ?? 0;
                    string kind = s.Sort == TreeSortKind.Tag && att.TryGetValue(s.TagSort ?? "", out var ks) && ks.Length > 0 ? ks : TreeKind(spec ?? "");
                    if (!kindOrder.Contains(kind)) kindOrder.Add(kind);
                    string k = kind + "\u0001" + name + "\u0001" + (spec ?? "");
                    agg[k] = agg.TryGetValue(k, out var v) ? (v.kind, v.name, v.spec, v.qty + q, v.order) : (kind, name, spec ?? "", q, agg.Count);
                }
            if (agg.Count == 0) { Acad.Write("\n집계할 수목 블록이 없습니다." + (skipped > 0 ? $" (조건이 맞지 않은 블록 {skipped}개)" : "")); return; }
            var fixedOrder = new[] { "교목", "관목", "초화류", "지피", "기타" };
            int KO(string kd) { int i = Array.IndexOf(fixedOrder, kd); return s.Sort == TreeSortKind.Auto ? (i < 0 ? 99 : i) : kindOrder.IndexOf(kd); }
            string Q(double v) => v.ToString("#,0.##", CultureInfo.InvariantCulture);
            var header = new List<string>();
            if (s.NoCol) header.Add("번호");
            header.AddRange(new[] { "구분", "수종", "규격", "단위", "수량" });
            if (s.RemarkCol) header.Add("비고");
            var rows = new List<string[]>();
            int no = 1;
            foreach (var g in agg.Values.GroupBy(x => x.kind).OrderBy(g => KO(g.Key)).ThenBy(g => g.Key, StringComparer.CurrentCulture))
            {
                bool first = true;
                foreach (var x in g.OrderBy(x => x.name, StringComparer.CurrentCulture).ThenBy(x => x.spec, StringComparer.CurrentCulture))
                {
                    var row = new List<string>();
                    if (s.NoCol) row.Add((no++).ToString(CultureInfo.InvariantCulture));
                    row.AddRange(new[] { first ? g.Key : "", x.name, x.spec, s.Unit, Q(x.qty) });
                    if (s.RemarkCol) row.Add("");
                    rows.Add(row.ToArray()); first = false;
                }
                if (s.Subtotal)
                {
                    var st = new string[header.Count]; st[header.IndexOf("수종")] = g.Key + " 소계"; st[header.IndexOf("수량")] = Q(g.Sum(x => x.qty)); st[header.IndexOf("단위")] = s.Unit;
                    rows.Add(st);
                }
            }
            if (s.Total)
            {
                var t = new string[header.Count]; t[0] = "합계"; t[header.IndexOf("수량")] = Q(agg.Values.Sum(x => x.qty)); t[header.IndexOf("단위")] = s.Unit;
                rows.Add(t);
            }
            Acad.Write($"\n수목 {agg.Count}종, 합계 {Q(agg.Values.Sum(x => x.qty))}{s.Unit}" + (skipped > 0 ? $" (조건이 맞지 않은 블록 {skipped}개 제외)" : ""));
            var how = CountScope.AskOutput();
            if (how == null) return;
            if (how == "C") { CountScope.Report("수목 수량", header.ToArray(), rows); return; }
            if (how == "E") { CountScope.ToExcel(header.ToArray(), rows, s.ChooseSheet); return; }
            var ins = Acad.GetPoint("표 삽입점(왼쪽 위) 지정: ");
            if (ins == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                double h = s.TextHeight > 0 ? s.TextHeight : 2.5;
                Acad.UseTextStyle(tr, s.TextStyle);
                Acad.EnsureLayer(tr, s.TextLayer, 7);
                Acad.EnsureLayer(tr, s.TableLayer, 8);
                if (!string.IsNullOrWhiteSpace(s.Title)) QtyTable.Text(tr, new Point3d(ins.Value.X, ins.Value.Y + h * 0.8, 0), h * 1.3, s.WidthFactor, s.Title, s.TextLayer, TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);
                var made = QtyTable.Draw(tr, ins.Value, header.ToArray(), rows, header.Select(x => x == "수량").ToArray(), h, s.WidthFactor, s.TextLayer, s.TableLayer);
                if (s.GroupTable) QtyTable.Group(tr, made, "다온CAD 수목 수량표");
                tr.Commit();
            }
        }

        /// <summary>규격으로 교목·관목·초화류 추정 (R·B 흉고/근원 = 교목, W만 = 관목, 분·포트·cm = 초화류)</summary>
        private static string TreeKind(string spec)
        {
            string u = spec.ToUpperInvariant();
            if (Regex.IsMatch(u, @"(^|[^A-Z])(R|B)\s*[\d.]")) return "교목";
            if (Regex.IsMatch(u, @"(^|[^A-Z])W\s*[\d.]") || Regex.IsMatch(u, @"(^|[^A-Z])L\s*[\d.]")) return "관목";
            if (u.Contains("분") || u.Contains("POT") || u.Contains("포트") || u.Contains("CM") || u.Contains("P")) return "초화류";
            if (Regex.IsMatch(u, @"(^|[^A-Z])H\s*[\d.]")) return "관목";
            return "기타";
        }

        private static void ClbaPick(ClbaSettings s)
        {
            var o = new PromptEntityOptions("\n수목 수량 속성 블록 하나 선택: ");
            o.SetRejectMessage("\n블록만 선택할 수 있습니다.");
            o.AddAllowedClass(typeof(BlockReference), true);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status != PromptStatus.OK) return;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var br = (BlockReference)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                string bn = ((BlockTableRecord)tr.GetObject(br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord, OpenMode.ForRead)).Name;
                var tags = new List<(string tag, string val)>();
                foreach (ObjectId aid in br.AttributeCollection)
                    if (tr.GetObject(aid, OpenMode.ForRead) is AttributeReference ar) tags.Add((ar.Tag, ar.TextString));
                if (tags.Count == 0) { Acad.Write($"\n블록 [{bn}]에 속성이 없습니다."); return; }
                s.BlockNames = bn;
                Acad.Write($"\n블록 [{bn}] 태그: " + string.Join(", ", tags.Select(t => t.tag + "=" + t.val)));
                string Guess(string[] keys, string cur) => tags.Select(t => t.tag).FirstOrDefault(t => keys.Any(k => t.IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0)) ?? cur;
                s.TagName = Guess(new[] { "수종", "수목", "NAME", "TREE", "명" }, tags[0].tag);
                s.TagSpec = Guess(new[] { "규격", "SPEC", "SIZE" }, tags.Count > 1 ? tags[1].tag : "");
                s.TagQty = Guess(new[] { "수량", "QTY", "EA", "COUNT", "개" }, tags.Count > 2 ? tags[2].tag : "");
                s.TagSort = Guess(new[] { "구분", "정렬", "SORT", "TYPE", "분류" }, s.TagSort);
                Acad.Write($"\n추정 태그 → 수종: {s.TagName}, 규격: {s.TagSpec}, 수량: {s.TagQty}. 설정 창에서 고칠 수 있습니다.");
            }
        }

        // ═════ DQ023 ══════════════════════════════════════════════
        [CommandMethod("DAONCAD", "DQ023", CommandFlags.Modal)]
        public void Cwn()
        {
            const string code = "DQ023";
            var s = SettingsStore.Load<CwnSettings>(code);
            if (SettingsDialog.Show(code, "건축 창호 기호 수량 집계", "창호 기호(원·사각형·블록 안의 번호·기호 문자)를 찾아 기호별 개수를 도면에 씁니다.", s,
                    new[] { new DialogAction("go", "영역 선택") }) == null) return;
            var types = new List<string> { "TEXT", "MTEXT" };
            if (s.UseCircle) types.Add("CIRCLE");
            if (s.UseRect) types.Add("LWPOLYLINE");
            if (s.UseBlock) types.Add("INSERT");
            var flt = new List<TypedValue> { new TypedValue((int)DxfCode.Start, string.Join(",", types)) };
            if (s.LayerOnly && !string.IsNullOrWhiteSpace(s.Layers)) flt.Add(new TypedValue((int)DxfCode.LayerName, s.Layers.Replace(" ", "")));
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n창호 기호가 있는 영역 선택: " }, new SelectionFilter(flt.ToArray()));
            if (r.Status != PromptStatus.OK) return;
            var blockNames = new HashSet<string>((s.BlockNames ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
            var found = new Dictionary<string, List<Point3d>>();
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var texts = new List<(string t, Point3d p)>();
                var shapes = new List<(List<Point2d> ring, Point3d c)>();
                foreach (var id in r.Value.GetObjectIds())
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    if (e is DBText dt) { var ex = AreaGeom.Ext(dt); texts.Add((dt.TextString.Trim(), ex == null ? dt.Position : QtyNum.Center(ex.Value))); }
                    else if (e is MText mt) { var ex = AreaGeom.Ext(mt); texts.Add((mt.Text.Trim(), ex == null ? mt.Location : QtyNum.Center(ex.Value))); }
                    else if (e is Circle ci) shapes.Add((AreaGeom.Ring(ci), ci.Center));
                    else if (e is Polyline pl && pl.Closed && pl.NumberOfVertices >= 3 && pl.NumberOfVertices <= 8) { var ex = AreaGeom.Ext(pl); shapes.Add((AreaGeom.Ring(pl), ex == null ? pl.StartPoint : QtyNum.Center(ex.Value))); }
                    else if (e is BlockReference br)
                    {
                        string bn = ((BlockTableRecord)tr.GetObject(br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord, OpenMode.ForRead)).Name;
                        if (blockNames.Count > 0 && !blockNames.Contains(bn)) continue;
                        var parts = new List<(string t, double y, double x)>();
                        foreach (ObjectId aid in br.AttributeCollection)
                            if (tr.GetObject(aid, OpenMode.ForRead) is AttributeReference ar && !ar.Invisible && ar.TextString.Trim().Length > 0) parts.Add((ar.TextString.Trim(), ar.Position.Y, ar.Position.X));
                        if (parts.Count == 0)
                            foreach (ObjectId iid in (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead))
                                if (tr.GetObject(iid, OpenMode.ForRead) is DBText it && it.TextString.Trim().Length > 0)
                                { var p = it.Position.TransformBy(br.BlockTransform); parts.Add((it.TextString.Trim(), p.Y, p.X)); }
                        if (parts.Count == 0) continue;
                        string key = string.Join("/", parts.OrderByDescending(x => Math.Round(x.y, 3)).ThenBy(x => x.x).Select(x => x.t));
                        if (!found.TryGetValue(key, out var lst)) found[key] = lst = new List<Point3d>();
                        lst.Add(br.Position);
                    }
                }
                foreach (var (ring, c) in shapes)
                {
                    if (ring == null) continue;
                    var inside = texts.Where(t => AreaGeom.Inside(ring, new Point2d(t.p.X, t.p.Y))).ToList();
                    if (inside.Count == 0) continue;
                    string key = string.Join("/", inside.OrderByDescending(x => Math.Round(x.p.Y, 3)).ThenBy(x => x.p.X).Select(x => x.t));
                    if (!found.TryGetValue(key, out var lst)) found[key] = lst = new List<Point3d>();
                    lst.Add(c);
                }
            }
            if (found.Count == 0) { Acad.Write("\n창호 기호를 찾지 못했습니다. 기호 객체 종류·레이어 설정을 확인하세요."); return; }
            // 종류(문자 부분) → 번호 순
            string Kind(string k) => Regex.Replace(k, @"[\d\s/.\-]", "");
            double Num(string k) { var m = Regex.Match(k, @"\d+"); return m.Success ? double.Parse(m.Value, CultureInfo.InvariantCulture) : 0; }
            var list = found.OrderBy(x => Kind(x.Key), StringComparer.Ordinal).ThenBy(x => Num(x.Key)).ThenBy(x => x.Key, StringComparer.Ordinal).ToList();
            Acad.Write($"\n창호 기호 {list.Count}종, 합계 {list.Sum(x => x.Value.Count)}개");
            var at = Acad.GetPoint("집계를 쓸 위치 지정: ");
            if (at == null) { foreach (var kv in list) Acad.Write($"\n- {kv.Key}: {kv.Value.Count}개"); return; }
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                double h = s.TextHeight > 0 ? s.TextHeight : 3;
                Acad.EnsureLayer(tr, s.Layer, 7);
                int i = 0;
                foreach (var kv in list)
                {
                    var p = new Point3d(at.Value.X, at.Value.Y - i * h * 1.8, 0);
                    Acad.AddText(tr, p, h, $"{kv.Key} : {kv.Value.Count}개", s.Layer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                    if (s.Connect)
                    {
                        int col = s.EachColor ? (i % 254) + 1 : Math.Max(1, Math.Min(255, s.LineColor));
                        foreach (var q in kv.Value)
                        {
                            var lid = Acad.Add(tr, new Line(new Point3d(p.X - h * 0.3, p.Y, 0), q), s.Layer);
                            ((Entity)tr.GetObject(lid, OpenMode.ForWrite)).ColorIndex = col;
                        }
                    }
                    i++;
                }
                Acad.AddText(tr, new Point3d(at.Value.X, at.Value.Y - i * h * 1.8, 0), h, $"합계 : {list.Sum(x => x.Value.Count)}개", s.Layer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                tr.Commit();
            }
        }

        // ═════ DQ008 ══════════════════════════════════════════════
        private const string OilTag = "DQ008";

        private sealed class OilInfo { public string Kind, Name, Desc, Unit; public double Qty; public ObjectId Src; public string Pattern; public int Color; }

        [CommandMethod("DAONCAD", "DQ008", CommandFlags.Modal)]
        public void Oil()
        {
            const string code = "DQ008";
            var s = SettingsStore.Load<OilSettings>(code);
            var key = SettingsDialog.Show(code, "객체 정보 지시선 그리기", "블록·선·해치의 이름·설명·수량을 다중 지시선으로 쓰고, 그린 지시선을 골라 수량표를 그립니다.\n지시선 안에 수량 데이터가 들어가므로 문자만 고치면 표에 반영되지 않습니다.", s,
                new[] { new DialogAction("DRAW", "지시선 그리기"), new DialogAction("TABLE", "수량표 그리기") });
            if (key == null) return;
            if (key == "DRAW") OilDraw(s); else OilTable(s);
        }

        private static OilInfo Info(Transaction tr, Entity e, OilSettings s)
        {
            var lr = (LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForRead);
            if (e is BlockReference br && s.UseBlock)
            {
                var btr = (BlockTableRecord)tr.GetObject(br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord, OpenMode.ForRead);
                return new OilInfo { Kind = "B", Name = btr.Name, Desc = btr.Comments ?? "", Unit = s.BlockUnit, Qty = 1, Src = e.ObjectId };
            }
            if (e is Hatch hh && s.UseHatch)
            {
                double a; try { a = hh.Area; } catch { return null; }
                return new OilInfo
                {
                    Kind = "H", Name = s.Hatch == HatchInfo.PatternLayer ? hh.PatternName + " / " + e.Layer : e.Layer, Desc = s.Hatch == HatchInfo.LayerDesc ? lr.Description ?? "" : "",
                    Unit = s.HatchUnit, Qty = AreaFmt.Apply(AreaFmt.ToSqm(a, s.Scale), s.HatchDec, s.Round, s.UseStep, s.Step), Src = e.ObjectId, Pattern = hh.PatternName, Color = QtyNum.EffColor(tr, e)
                };
            }
            if (e is Curve c && s.UseLine && !(e is Hatch))
            {
                double l = LenLabel.Len(c);
                if (double.IsNaN(l)) return null;
                return new OilInfo { Kind = "L", Name = e.Layer, Desc = lr.Description ?? "", Unit = s.LineUnit, Qty = AreaFmt.Apply(AreaFmt.ToM(l, s.Scale), s.LineDec, s.Round, s.UseStep, s.Step), Src = e.ObjectId, Color = QtyNum.EffColor(tr, e) };
            }
            return null;
        }

        private static string OilText(OilInfo i, OilSettings s)
        {
            var parts = new List<string>();
            bool name, desc, qty; int dec;
            if (i.Kind == "B") { name = s.BlockName; desc = s.BlockDesc; qty = s.BlockQty; dec = 0; }
            else if (i.Kind == "L") { name = s.LineLayer; desc = s.LineDesc; qty = s.LineLen; dec = s.LineDec; }
            else { name = true; desc = s.Hatch == HatchInfo.LayerDesc; qty = true; dec = s.HatchDec; }
            if (name) parts.Add(i.Name);
            if (desc && !string.IsNullOrWhiteSpace(i.Desc)) parts.Add(i.Desc);
            if (qty) parts.Add(AreaFmt.Num(i.Qty, dec, true) + (i.Unit ?? ""));
            return string.Join(" ", parts);
        }

        private static string OilKey(OilInfo i) => i.Kind + "\u0001" + i.Name + "\u0001" + i.Desc;

        private static Point3d ObjCenter(Entity e)
        {
            if (e is Curve c && !(c.Closed))
            {
                double l = LenLabel.Len(c);
                if (!double.IsNaN(l)) return c.GetPointAtDist(l / 2);
            }
            var ext = AreaGeom.Ext(e);
            return ext == null ? Point3d.Origin : QtyNum.Center(ext.Value);
        }

        private static void OilDraw(OilSettings s)
        {
            var types = new List<string>();
            if (s.UseBlock) types.Add("INSERT");
            if (s.UseLine) types.Add("LINE,LWPOLYLINE,POLYLINE,ARC,SPLINE,ELLIPSE,CIRCLE");
            if (s.UseHatch) types.Add("HATCH");
            if (types.Count == 0) { Acad.Write("\n대상 객체를 하나 이상 고르세요."); return; }
            var flt = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, string.Join(",", types)) });
            ObjectId style = ObjectId.Null; double styleH = 2.5;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var dict = (DBDictionary)tr.GetObject(Acad.Db.MLeaderStyleDictionaryId, OpenMode.ForRead);
                style = !string.IsNullOrWhiteSpace(s.Style) && dict.Contains(s.Style) ? dict.GetAt(s.Style) : Acad.Db.MLeaderstyle;
                if (!style.IsNull) styleH = ((MLeaderStyle)tr.GetObject(style, OpenMode.ForRead)).TextHeight;
            }
            double sc = s.LeaderScale > 0 ? s.LeaderScale : 1;
            Point3d? End(Point3d start)
            {
                if (s.EndAt == OilEnd.Fixed)
                {
                    double L = styleH * s.FixedLen * sc; double a = s.Angle * Math.PI / 180;
                    return start + new Vector3d(Math.Cos(a) * L, Math.Sin(a) * L, 0);
                }
                var ucs = Acad.Ed.CurrentUserCoordinateSystem;
                return Acad.GetPoint("지시선 끝(문자) 위치 지정: ", start.TransformBy(ucs.Inverse()));
            }
            int made = 0;
            void Put(List<Point3d> starts, Point3d end, OilInfo info)
            {
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var ml = new MLeader();
                    ml.SetDatabaseDefaults();
                    if (!style.IsNull) ml.MLeaderStyle = style;
                    ml.ContentType = ContentType.MTextContent;
                    var mt = new MText(); mt.SetDatabaseDefaults(); mt.Contents = OilText(info, s); mt.Location = end;
                    ml.MText = mt;
                    foreach (var st in starts) { int li = ml.AddLeaderLine(end); ml.AddFirstVertex(li, st); }
                    if (Math.Abs(sc - 1) > 1e-9) ml.Scale = sc;
                    var id = Acad.Add(tr, ml, CLayer);
                    QtyXData.Set(tr, tr.GetObject(id, OpenMode.ForWrite), new[] { OilTag, info.Kind, info.Name, info.Desc, info.Unit, QtyXData.S(info.Qty), info.Pattern ?? "", info.Color.ToString(CultureInfo.InvariantCulture) });
                    tr.Commit();
                }
                made++;
            }
            if (s.Pick == OilPick.One)
            {
                while (true)
                {
                    var o = new PromptEntityOptions("\n지시선을 그릴 객체 선택 (엔터 = 끝): ") { AllowNone = true };
                    var r = Acad.Ed.GetEntity(o);
                    if (r.Status != PromptStatus.OK) break;
                    OilInfo info; Point3d start;
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    {
                        var e = (Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                        info = Info(tr, e, s);
                        start = s.StartAt == OilStart.User ? r.PickedPoint.TransformBy(Acad.Ed.CurrentUserCoordinateSystem) : ObjCenter(e);
                    }
                    if (info == null) { Acad.Write("\n대상 객체(블록·선·해치)가 아닙니다."); continue; }
                    if (s.StartAt == OilStart.User)
                    {
                        var p = Acad.GetPoint("지시선 시작 점 지정 <선택한 점>: ");
                        if (p != null) start = p.Value;
                    }
                    var end = End(start);
                    if (end == null) break;
                    Put(new List<Point3d> { start }, end.Value, info);
                }
            }
            else
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n지시선을 그릴 객체들 선택: " }, flt);
                if (r.Status != PromptStatus.OK) return;
                var infos = new List<(OilInfo info, Point3d c)>();
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    foreach (var id in r.Value.GetObjectIds())
                    {
                        var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                        var info = Info(tr, e, s);
                        if (info != null) infos.Add((info, ObjCenter(e)));
                    }
                if (s.Merge)
                {
                    foreach (var g in infos.GroupBy(x => OilKey(x.info)))
                    {
                        var first = g.First();
                        var merged = new OilInfo { Kind = first.info.Kind, Name = first.info.Name, Desc = first.info.Desc, Unit = first.info.Unit, Pattern = first.info.Pattern, Color = first.info.Color, Qty = g.Sum(x => x.info.Qty) };
                        Acad.Write($"\n{OilText(merged, s)} ({g.Count()}개)");
                        var end = End(first.c);
                        if (end == null) return;
                        Put(s.OneLeader ? new List<Point3d> { first.c } : g.Select(x => x.c).ToList(), end.Value, merged);
                    }
                }
                else
                    foreach (var x in infos)
                    {
                        double L = styleH * Math.Max(1, s.FixedLen) * sc; double a = s.Angle * Math.PI / 180;
                        Put(new List<Point3d> { x.c }, x.c + new Vector3d(Math.Cos(a) * L, Math.Sin(a) * L, 0), x.info);
                    }
            }
            Acad.Write($"\n지시선 {made}개를 그렸습니다. 표는 [수량표 그리기]로 그립니다.");
        }

        private static void OilTable(OilSettings s)
        {
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n이 명령으로 그린 지시선 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "MULTILEADER"), new TypedValue((int)DxfCode.ExtendedDataRegAppName, QtyXData.App) }));
            if (r.Status != PromptStatus.OK) return;
            var infos = new List<OilInfo>();
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                foreach (var id in r.Value.GetObjectIds())
                {
                    var d = QtyXData.Get(tr.GetObject(id, OpenMode.ForRead));
                    if (d == null || d.Length < 6 || d[0] != OilTag) continue;
                    infos.Add(new OilInfo { Kind = d[1], Name = d[2], Desc = d[3], Unit = d[4], Qty = QtyXData.D(d[5]), Pattern = d.Length > 6 ? d[6] : "", Color = d.Length > 7 ? (int)QtyXData.D(d[7]) : 7 });
                }
            if (infos.Count == 0) { Acad.Write("\n수량 데이터가 있는 지시선이 없습니다."); return; }
            string KindName(string k) => k == "B" ? "블록" : k == "L" ? "선" : "해치";
            int Dec(OilInfo i) => i.Kind == "B" ? 0 : i.Kind == "L" ? s.LineDec : s.HatchDec;
            var groups = infos.GroupBy(OilKey).OrderBy(g => "BLH".IndexOf(g.First().Kind)).ThenBy(g => g.First().Name, StringComparer.CurrentCulture).ToList();
            var header = new List<string>();
            if (s.ColKind) header.Add("구분");
            if (s.ColName) header.Add("이름");
            if (s.ColDesc) header.Add("설명");
            if (s.ColUnit) header.Add("단위");
            if (s.ColQty) header.Add("수량");
            if (header.Count == 0) { Acad.Write("\n표 항목을 하나 이상 고르세요."); return; }
            var rows = new List<string[]>(); var rowInfo = new List<OilInfo>();
            string[] Row(OilInfo i, string name, double qty)
            {
                var x = new List<string>();
                if (s.ColKind) x.Add(i == null ? "" : KindName(i.Kind));
                if (s.ColName) x.Add(name);
                if (s.ColDesc) x.Add(i?.Desc ?? "");
                if (s.ColUnit) x.Add(i?.Unit ?? "");
                if (s.ColQty) x.Add(AreaFmt.Num(qty, i == null ? 2 : Dec(i), true));
                return x.ToArray();
            }
            foreach (var g in groups)
            {
                var f = g.First();
                if (s.TableMerge) { rows.Add(Row(f, f.Name, g.Sum(x => x.Qty))); rowInfo.Add(f); }
                else
                {
                    foreach (var x in g) { rows.Add(Row(x, x.Name, x.Qty)); rowInfo.Add(x); }
                    var st = Row(f, f.Name + " 소계", g.Sum(x => x.Qty)); if (s.ColKind) st[0] = "";
                    rows.Add(st); rowInfo.Add(null);
                }
            }
            var ins = Acad.GetPoint("표 삽입점(왼쪽 위) 지정: ");
            if (ins == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                double h = s.TextHeight > 0 ? s.TextHeight : 2.5;
                Acad.UseTextStyle(tr, s.TextStyle);
                Acad.EnsureLayer(tr, s.TextLayer, 7);
                Acad.EnsureLayer(tr, s.TableLayer, 8);
                var minW = new double[header.Count];
                if (s.ColKind) minW[0] = h * 6;
                QtyTable.Draw(tr, ins.Value, header.ToArray(), rows, header.Select(x => x == "수량").ToArray(), h, s.WidthFactor, s.TextLayer, s.TableLayer, minW, out var left, out var width, out var rh);
                if (s.ColKind)
                    for (int i = 0; i < rows.Count; i++)
                    {
                        var info = rowInfo[i];
                        if (info == null) continue;
                        double y = ins.Value.Y - (i + 1.5) * rh;
                        double x1 = left[0] + width[0] - h * 0.4, x0 = x1 - h * 2.2;
                        if (info.Kind == "L")
                        {
                            var lid = Acad.Add(tr, new Line(new Point3d(x0, y, 0), new Point3d(x1, y, 0)), info.Name);
                            ((Entity)tr.GetObject(lid, OpenMode.ForWrite)).ColorIndex = info.Color >= 1 && info.Color <= 255 ? info.Color : 256;
                        }
                        else if (info.Kind == "H")
                        {
                            var hatch = new Hatch();
                            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                            space.AppendEntity(hatch); tr.AddNewlyCreatedDBObject(hatch, true);
                            hatch.Layer = s.TableLayer;
                            hatch.ColorIndex = info.Color >= 1 && info.Color <= 255 ? info.Color : 7;
                            try { hatch.SetHatchPattern(HatchPatternType.PreDefined, string.IsNullOrEmpty(info.Pattern) ? "SOLID" : info.Pattern); }
                            catch { hatch.SetHatchPattern(HatchPatternType.PreDefined, "SOLID"); }
                            var loop = new Point2dCollection { new Point2d(x0, y - rh * 0.3), new Point2d(x1, y - rh * 0.3), new Point2d(x1, y + rh * 0.3), new Point2d(x0, y + rh * 0.3), new Point2d(x0, y - rh * 0.3) };
                            hatch.AppendLoop(HatchLoopTypes.External, loop, new DoubleCollection(new double[] { 0, 0, 0, 0, 0 }));
                            try { hatch.EvaluateHatch(true); } catch { }
                        }
                    }
                tr.Commit();
            }
        }
    }
}

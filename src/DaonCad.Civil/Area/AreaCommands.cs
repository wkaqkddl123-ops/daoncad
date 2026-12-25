using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Section;
using DaonCad.Core;
using Exception = System.Exception;

[assembly: CommandClass(typeof(DaonCad.Civil.Area.AreaCommands))]

namespace DaonCad.Civil.Area
{
    public enum AreaTextLayer
    {
        [Label("지정 레이어")] Specified,
        [Label("현재 레이어")] Current,
    }

    public enum LeaderHead
    {
        [Label("화살표")] Arrow,
        [Label("점")] Dot,
    }

    public class AreaSettings
    {
        [Setting("산출 축척", "면적 설정", Options = "1,100,500,1000", Tip = "1000 = 도면 1이 1m, 1 = 도면 1000이 1m(mm 도면)")]
        public double Scale { get; set; } = 1000;

        [Setting("면적 단위", "면적 설정")]
        public AreaUnit Unit { get; set; } = AreaUnit.M2;

        [Setting("산출 소수 (개별 면적)", "면적 설정", Tip = "부분 면적마다 이 자리로 처리한 뒤 합한다")]
        public int EachDecimals { get; set; } = 2;

        [Setting("결과 소수 (합계·표기)", "면적 설정")]
        public int ResultDecimals { get; set; } = 2;

        [Setting("소수 적용", "면적 설정", Tip = "오사오입 = 지적 방식(끝자리 5는 앞자리를 짝수로 맞춤)")]
        public RoundRule Rounding { get; set; } = RoundRule.Round;

        [Setting("천 단위 구분 기호", "면적 설정")]
        public bool Thousands { get; set; } = true;

        [Setting("문자 높이", "문자", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 3;

        [Setting("머리말", "문자", Column = 1, Tip = "예: A= . ? 는 증분 숫자로 바뀜 (예: [?] - )")]
        public string Prefix { get; set; } = "";

        [Setting("꼬리말", "문자", Column = 1)]
        public string Suffix { get; set; } = "";

        [Setting("단위 기호 붙이기", "문자", Column = 1)]
        public bool WithUnit { get; set; } = true;

        [Setting("머리말 ? 숫자 증분", "문자", Column = 1, Tip = "머리말의 ? 자리에 시작 숫자부터 증가. 다음 실행은 마지막 다음 숫자부터")]
        public bool UseIncrement { get; set; }

        [Setting("시작 숫자", "문자", Column = 1, EnableIf = "UseIncrement")]
        public int IncStart { get; set; } = 1;

        [Setting("증분 값", "문자", Column = 1, EnableIf = "UseIncrement")]
        public int IncStep { get; set; } = 1;

        [Setting("자리 수 (0 채움)", "문자", Column = 1, EnableIf = "UseIncrement")]
        public int IncDigits { get; set; } = 1;

        [Setting("도면에서 추가 머리말 선택", "문자", Column = 1, Tip = "면적을 쓰기 전에 지번 등 도면 문자를 골라 머리말 앞에 붙인다")]
        public bool PickPrefixText { get; set; }

        [Setting("문자 레이어", "문자", Column = 1, Radio = true)]
        public AreaTextLayer LayerMode { get; set; } = AreaTextLayer.Specified;

        [Setting("지정 레이어", "문자", Column = 1, Pick = PickKind.Layer, EnableIf = "LayerMode=Specified")]
        public string Layer { get; set; } = "DC-면적";

        [Setting("지시선으로 쓰기", "문자", Column = 1, Tip = "문자 쓸 때 지시선 시작점·끝점을 지정")]
        public bool Leader { get; set; }

        [Setting("지시선 머리", "문자", Column = 1, EnableIf = "Leader")]
        public LeaderHead Head { get; set; } = LeaderHead.Arrow;

        [Setting("기존 문자 수정 때 색 바꾸기", "문자", Column = 1)]
        public bool ColorOnModify { get; set; } = true;

        [Setting("수정 문자 색 (ACI)", "문자", Column = 1, EnableIf = "ColorOnModify")]
        public int ModifyColor { get; set; } = 6;

        public double Each(double drawingArea) => AreaMath.Apply(AreaMath.ToM2(drawingArea, Scale), EachDecimals, Rounding);
        public string Value(double m2) => AreaMath.Format(AreaMath.Apply(m2, ResultDecimals, Rounding), Unit, ResultDecimals, Thousands, WithUnit);
        public string Text(double m2) => Text(m2, null);
        public string Text(double m2, string extra) => (extra ?? "") + NextPrefix() + Value(m2) + (Suffix ?? "");
        public string Info => $"축척={Scale}, 문자크기={TextHeight}, 소수자리={ResultDecimals}, 면적={AreaMath.Symbol(Unit)}";
        public string TextLayer(Entity e = null) => LayerMode == AreaTextLayer.Current ? (string)Autodesk.AutoCAD.ApplicationServices.Core.Application.GetSystemVariable("CLAYER") : Layer;

        private int _inc = int.MinValue;
        /// <summary>증분 머리말 (호출할 때마다 다음 숫자). 다음 실행 시작 숫자도 갱신</summary>
        public string NextPrefix()
        {
            if (!UseIncrement || (Prefix ?? "").IndexOf('?') < 0) return Prefix ?? "";
            if (_inc == int.MinValue) _inc = IncStart;
            var s = AreaMath.IncPrefix(Prefix, _inc, IncDigits);
            _inc += IncStep == 0 ? 1 : IncStep;
            IncStart = _inc;
            return s;
        }
    }

    public sealed class PointAreaSettings : AreaSettings
    {
        [Setting("면적 산출 때 해치", "해치", Column = 2, Tip = "지정한 부분을 해치로 보여 준다")]
        public bool Hatch { get; set; } = true;

        [Setting("해치 패턴", "해치", Column = 2, EnableIf = "Hatch", Options = "ANSI31,SOLID,ANSI37,DOTS,NET")]
        public string HatchPattern { get; set; } = "ANSI31";

        [Setting("해치 축척 (0 = 문자 높이)", "해치", Column = 2, EnableIf = "Hatch")]
        public double HatchScale { get; set; }

        [Setting("해치 레이어", "해치", Column = 2, EnableIf = "Hatch", Pick = PickKind.Layer)]
        public string HatchLayer { get; set; } = "DC-면적-해치";

        [Setting("산출 후 해치 삭제", "해치", Column = 2, EnableIf = "Hatch")]
        public bool DeleteHatch { get; set; }

        [Setting("산출 후 해치 하나로 묶음", "해치", Column = 2, EnableIf = "Hatch,!DeleteHatch")]
        public bool MergeHatch { get; set; }

        [Setting("산출 경계선 남기기", "해치", Column = 2, Tip = "점 지정으로 찾은 경계를 폴리선으로 남긴다 (해치 레이어)")]
        public bool KeepBoundary { get; set; }

        [Setting("같은 곳 다시 지정하면 합산 안 함", "해치", Column = 2)]
        public bool SkipDuplicate { get; set; } = true;
    }

    public enum AreaTextPos
    {
        [Label("중심")] Center,
        [Label("객체 위")] Top,
    }

    public enum LayerNameMode
    {
        [Label("표기 안 함")] None,
        [Label("한 줄 (레이어 : 면적)")] OneLine,
        [Label("두 줄 (레이어 아래 면적)")] TwoLines,
    }

    public sealed class SelectAreaSettings : AreaSettings
    {
        [Setting("객체마다 면적 표기", "면적 표기", Column = 2, Tip = "해제하면 합산 면적 하나를 표기")]
        public bool Individual { get; set; }

        [Setting("개별 면적 위치", "면적 표기", Column = 2, EnableIf = "Individual", Radio = true)]
        public AreaTextPos Position { get; set; } = AreaTextPos.Center;

        [Setting("레이어 이름 표기", "면적 표기", Column = 2, EnableIf = "Individual,!UseField")]
        public LayerNameMode LayerName { get; set; } = LayerNameMode.None;

        [Setting("길이도 함께 표기", "면적 표기", Column = 2, EnableIf = "Individual")]
        public bool ShowLength { get; set; }

        [Setting("필드로 작성 (객체 바뀌면 자동 갱신)", "면적 표기", Column = 2, EnableIf = "Individual",
            Tip = "REGEN·UPDATEFIELD로 면적이 갱신된다. 소수 적용은 반올림, 증분·추가 머리말·레이어 이름은 쓰지 않음")]
        public bool UseField { get; set; }

        [Setting("문자 레이어 = 선택 객체 레이어", "면적 표기", Column = 2)]
        public bool LayerFromObject { get; set; }

        [Setting("선택한 객체 해치", "해치", Column = 2)]
        public bool Hatch { get; set; }

        [Setting("해치 패턴", "해치", Column = 2, EnableIf = "Hatch", Options = "SOLID,ANSI31,ANSI37,DOTS,NET")]
        public string HatchPattern { get; set; } = "SOLID";

        [Setting("해치 축척", "해치", Column = 2, EnableIf = "Hatch")]
        public double HatchScale { get; set; } = 1;

        [Setting("해치 레이어", "해치", Column = 2, EnableIf = "Hatch,!HatchFromObject", Pick = PickKind.Layer)]
        public string HatchLayer { get; set; } = "DC-면적-해치";

        [Setting("해치 레이어 = 선택 객체 레이어", "해치", Column = 2, EnableIf = "Hatch")]
        public bool HatchFromObject { get; set; }

        [Setting("산출 후 해치 삭제", "해치", Column = 2, EnableIf = "Hatch")]
        public bool DeleteHatch { get; set; } = true;
    }

    public enum CavTarget
    {
        [Label("면적 = 길이 × 높이")] Area,
        [Label("체적 = 면적 × 높이")] Volume,
    }

    public enum HeightUnit
    {
        [Label("m (1m = 1)")] M,
        [Label("mm (1m = 1000)")] Mm,
    }

    public enum AdjustOp
    {
        [Label("없음")] None,
        [Label("×")] Mul,
        [Label("÷")] Div,
        [Label("+")] Add,
        [Label("−")] Sub,
    }

    public enum NumberStyle
    {
        [Label("(1)")] Paren,
        [Label("{1}")] Brace,
        [Label("[1]")] Bracket,
        [Label("1")] Plain,
    }

    public enum CavLayer
    {
        [Label("선택 객체와 같게")] Object,
        [Label("현재 레이어")] Current,
        [Label("지정 레이어")] Specified,
    }

    public sealed class CavSettings
    {
        [Setting("산출 대상", "산출 설정", Radio = true)]
        public CavTarget Target { get; set; } = CavTarget.Area;

        [Setting("높이 입력 단위", "산출 설정", Radio = true)]
        public HeightUnit Unit { get; set; } = HeightUnit.M;

        [Setting("산출 축척", "산출 설정", Options = "1,100,500,1000")]
        public double Scale { get; set; } = 1000;

        [Setting("수량 증감", "산출 설정")]
        public AdjustOp Op { get; set; } = AdjustOp.None;

        [Setting("증감 값", "산출 설정", EnableIf = "Op=Mul|Div|Add|Sub")]
        public double OpValue { get; set; } = 1;

        [Setting("산출한 객체 레이어 변경", "산출 설정")]
        public bool ChangeLayer { get; set; }

        [Setting("바꿀 레이어", "산출 설정", EnableIf = "ChangeLayer", Pick = PickKind.Layer)]
        public string DoneLayer { get; set; } = "DC-산출완료";

        [Setting("산출한 객체 색 변경", "산출 설정")]
        public bool ChangeColor { get; set; }

        [Setting("바꿀 색 (ACI)", "산출 설정", EnableIf = "ChangeColor")]
        public int DoneColor { get; set; } = 6;

        [Setting("산출한 객체 선두께 변경", "산출 설정")]
        public bool ChangeLineWeight { get; set; }

        [Setting("바꿀 선두께 (0.01mm)", "산출 설정", EnableIf = "ChangeLineWeight", Options = "0,13,18,25,30,35,40,50,60,70,80,100")]
        public int DoneLineWeight { get; set; } = 50;

        /// <summary>마지막 입력 높이 (다음 실행 기본값, 설정창에 안 보임)</summary>
        public double LastHeight { get; set; }

        [Setting("소수 자리", "산출 설정")]
        public int Decimals { get; set; } = 3;

        [Setting("천 단위 구분 기호", "산출 설정")]
        public bool Thousands { get; set; }

        [Setting("증분 숫자 표기", "도면 표기 문자", Column = 1)]
        public bool ShowNumber { get; set; } = true;

        [Setting("머리말", "도면 표기 문자", Column = 1, EnableIf = "ShowNumber")]
        public string NumPrefix { get; set; } = "";

        [Setting("꼬리말", "도면 표기 문자", Column = 1, EnableIf = "ShowNumber")]
        public string NumSuffix { get; set; } = "";

        [Setting("시작 숫자", "도면 표기 문자", Column = 1, EnableIf = "ShowNumber")]
        public int NumStart { get; set; } = 1;

        [Setting("증분 값", "도면 표기 문자", Column = 1, EnableIf = "ShowNumber")]
        public int NumStep { get; set; } = 1;

        [Setting("자리 수", "도면 표기 문자", Column = 1, EnableIf = "ShowNumber")]
        public int NumDigits { get; set; } = 1;

        [Setting("숫자 형식", "도면 표기 문자", Column = 1, EnableIf = "ShowNumber")]
        public NumberStyle NumFormat { get; set; } = NumberStyle.Paren;

        [Setting("산출식 표기", "도면 표기 문자", Column = 1)]
        public bool ShowFormula { get; set; } = true;

        [Setting("사각형은 가로×세로", "도면 표기 문자", Column = 1, EnableIf = "Target=Volume,ShowFormula")]
        public bool RectWxH { get; set; } = true;

        [Setting("산출값 표기", "도면 표기 문자", Column = 1)]
        public bool ShowValue { get; set; } = true;

        [Setting("선 방향대로 회전", "도면 표기 문자", Column = 1)]
        public bool Rotate { get; set; } = true;

        [Setting("선과 문자 간격 (문자 높이 배수)", "도면 표기 문자", Column = 1)]
        public double Gap { get; set; } = 0.5;

        [Setting("문자 높이", "도면 표기 문자", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2.5;

        [Setting("문자 레이어", "도면 표기 문자", Column = 1, Radio = true)]
        public CavLayer LayerMode { get; set; } = CavLayer.Specified;

        [Setting("지정 레이어", "도면 표기 문자", Column = 1, EnableIf = "LayerMode=Specified", Pick = PickKind.Layer)]
        public string TextLayer { get; set; } = "DC-산출";

        [Setting("표 구분", "표 설정", Column = 2, Tip = "색상별 = 표기 문자 색으로 묶음 (문자 레이어 '선택 객체와 같게'로 산출했을 때 유용)")]
        public CavTableKind TableKind { get; set; } = CavTableKind.Order;

        [Setting("표 열별 구분 (산출식을 인수 열로)", "표 설정", Column = 2, EnableIf = "TableKind=Order|Color")]
        public bool SplitColumns { get; set; }

        [Setting("제목: 산출 근거", "표 설정", Column = 2)]
        public string TitleBasis { get; set; } = "산출 근거";

        [Setting("제목: 열별 구분 (쉼표)", "표 설정", Column = 2, EnableIf = "SplitColumns")]
        public string TitleFactors { get; set; } = "객체 길이,입력 높이";

        [Setting("제목: 면적 수량", "표 설정", Column = 2)]
        public string TitleArea { get; set; } = "면적(㎡)";

        [Setting("제목: 체적 수량", "표 설정", Column = 2)]
        public string TitleVolume { get; set; } = "체적(㎥)";

        [Setting("표 문자 높이 (0 = 표기 문자 높이)", "표 설정", Column = 2)]
        public double TableTextHeight { get; set; }

        [Setting("표 레이어", "표 설정", Column = 2, Pick = PickKind.Layer)]
        public string TableLayer { get; set; } = "DC-산출-표";
    }

    public sealed class CadastralSettings
    {
        [Setting("산출 축척", "면적", Options = "1,100,500,1000")]
        public double Scale { get; set; } = 1000;

        [Setting("소수 자리", "면적")]
        public int Decimals { get; set; } = 2;

        [Setting("이 면적(㎡) 미만은 목록에서 제외 (0 = 안 함)", "면적")]
        public double MinArea { get; set; }

        [Setting("시작 번호", "면적")]
        public int StartNumber { get; set; } = 1;

        [Setting("번호 순서", "면적")]
        public LotOrder Order { get; set; } = LotOrder.Station;

        [Setting("지적선 레이어 (쉼표)", "검색 레이어", Pick = PickKind.Layer)]
        public string ParcelLayers { get; set; } = "";

        [Setting("지번 문자 레이어 (쉼표)", "검색 레이어", Pick = PickKind.Layer)]
        public string LotLayers { get; set; } = "";

        [Setting("행정 구역 경계 레이어 (없으면 비움)", "검색 레이어", Pick = PickKind.Layer, Tip = "구역마다 닫힌 폴리선. 입력하면 구역별로 번호를 매김")]
        public string ZoneLayers { get; set; } = "";

        [Setting("행정 구역 문자 레이어", "검색 레이어", Pick = PickKind.Layer)]
        public string ZoneTextLayers { get; set; } = "";

        [Setting("지번을 못 찾으면 도면에서 선택", "검색 레이어")]
        public bool AskLot { get; set; } = true;

        [Setting("측점 구분", "선형", Radio = true)]
        public StationKind Kind { get; set; } = StationKind.Sta;

        [Setting("NO 측점 간격 (m)", "선형", EnableIf = "Kind=No")]
        public double NoInterval { get; set; } = 20;

        [Setting("선형 진행 방향 확인", "선형", Tip = "임시 화살표를 보고 반대면 N")]
        public bool ConfirmDirection { get; set; } = true;

        [Setting("번호 머리말", "표기", Column = 1)]
        public string NumberPrefix { get; set; } = "";

        [Setting("번호 문자 높이", "표기", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2;

        [Setting("레이어", "표기", Column = 1, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-용지-면적";

        [Setting("면적 산출선 그리기 (다시 읽기·수정용)", "표기", Column = 1, Tip = "편입 부분 경계를 정보와 함께 남김. [면적 산출선 읽기]로 목록 재작성")]
        public bool CalcLines { get; set; } = true;

        [Setting("면적 산출선 레이어", "표기", Column = 1, Pick = PickKind.Layer, EnableIf = "CalcLines")]
        public string CalcLayer { get; set; } = "DC-용지-산출선";

        [Setting("편입 부분 해치 (지번 찾은 곳만)", "표기", Column = 1)]
        public bool Hatch { get; set; } = true;

        [Setting("지목별 해치 색", "표기", Column = 1, EnableIf = "Hatch", Tip = "끄면 아래 한 색")]
        public bool HatchByJimok { get; set; } = true;

        [Setting("해치 색 (ACI)", "표기", Column = 1, EnableIf = "Hatch,!HatchByJimok")]
        public int HatchColor { get; set; } = 8;

        [Setting("도면에 면적표 그리기", "목록", Column = 2)]
        public bool DrawTable { get; set; } = true;

        [Setting("엑셀로도 내보내기", "목록", Column = 2)]
        public bool ToExcel { get; set; }

        [Setting("엑셀: 지목별 합산으로", "목록", Column = 2, EnableIf = "ToExcel")]
        public bool ExcelByJimok { get; set; }

        [Setting("산출 후 지적 하나씩 확인 (N/P/X)", "목록", Column = 2)]
        public bool ReviewLoop { get; set; }

        [Setting("인출선 그리기", "인출선", Column = 2)]
        public bool DrawLeaders { get; set; }

        [Setting("선형에서 인출 원까지 거리", "인출선", Column = 2, EnableIf = "DrawLeaders")]
        public double LeaderOffset { get; set; } = 60;

        [Setting("인출 원 간격 (선형 방향)", "인출선", Column = 2, EnableIf = "DrawLeaders", Tip = "목록 정렬 선형 간격 — 원이 겹치지 않게 이 간격 이상으로 민다")]
        public double LeaderSpacing { get; set; } = 8;

        [Setting("인출 원 문자 높이", "인출선", Column = 2, EnableIf = "DrawLeaders", Pick = PickKind.TextHeight)]
        public double LeaderTextHeight { get; set; } = 2.5;

        [Setting("인출 원 지름 (문자 높이 배수)", "인출선", Column = 2, EnableIf = "DrawLeaders")]
        public double LeaderCircleMul { get; set; } = 2.2;

        [Setting("인출선 레이어", "인출선", Column = 2, EnableIf = "DrawLeaders", Pick = PickKind.Layer)]
        public string LeaderLayer { get; set; } = "DC-용지-인출선";
    }

    /// <summary>
    /// ARPT 면적 구하기(점 지정) · ARSEL 면적 구하기(객체 선택) · ARHV 높이 입력해 면적·체적 · ARCAD 용지도 면적 산출.
    /// </summary>
    public sealed class AreaCommands
    {
        private static Point3d _o = Point3d.Origin;
        private static Vector3d _x = Vector3d.XAxis, _y = Vector3d.YAxis;

        // ── 공통 ────────────────────────────────────────

        /// <summary>닫힌 곡선·해치·영역의 도면 면적 (열린 폴리선은 닫은 것으로)</summary>
        internal static double? AreaOf(DBObject o)
        {
            try
            {
                switch (o)
                {
                    case Hatch h: return h.Area;
                    case Region r: return r.Area;
                    case Curve c: return Math.Abs(c.Area);
                }
            }
            catch (Exception) { }
            return null;
        }

        /// <summary>'도면에서 추가 머리말 선택' — 지번 등 문자를 골라 그 내용을 돌려준다 (취소 = 빈 문자)</summary>
        private static string PickExtraPrefix(AreaSettings s)
        {
            if (!s.PickPrefixText) return "";
            var o = new PromptEntityOptions("\n머리말로 쓸 문자(지번 등) 선택 <없음>: ") { AllowNone = true };
            o.SetRejectMessage("\n문자를 선택하세요.");
            o.AddAllowedClass(typeof(DBText), true);
            o.AddAllowedClass(typeof(MText), true);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status != PromptStatus.OK) return "";
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var e = tr.GetObject(r.ObjectId, OpenMode.ForRead);
                return e is DBText t ? t.TextString : e is MText m ? m.Text : "";
            }
        }

        /// <summary>점에 문자를 쓰거나(지시선 설정이면 시작점→끝점 지시선 + 문자)</summary>
        private static void PlaceText(Transaction tr, Point3d at, string text, AreaSettings s, string layer, Point3d? leaderFrom)
        {
            if (leaderFrom.HasValue)
            {
                var a = leaderFrom.Value;
                var ld = new Leader();
                ld.SetDatabaseDefaults();
                ld.AppendVertex(a);
                ld.AppendVertex(at);
                ld.DimensionStyle = Acad.Db.Dimstyle;
                ld.HasArrowHead = s.Head == LeaderHead.Arrow;
                Acad.Add(tr, ld, layer);
                if (s.Head == LeaderHead.Dot)
                {
                    double r = Math.Max(0.05, s.TextHeight * 0.2);
                    var c = new Circle(a, Vector3d.ZAxis, r);
                    var cid = Acad.Add(tr, c, layer);
                    var h = new Hatch();
                    Acad.Add(tr, h, layer);
                    h.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
                    h.AppendLoop(HatchLoopTypes.Outermost, new ObjectIdCollection(new[] { cid }));
                    h.EvaluateHatch(true);
                }
                bool right = at.X >= a.X;
                Acad.AddText(tr, new Point3d(at.X + (right ? 1 : -1) * s.TextHeight * 0.3, at.Y, 0), s.TextHeight, text, layer, 0,
                    right ? TextHorizontalMode.TextLeft : TextHorizontalMode.TextRight, TextVerticalMode.TextVerticalMid);
            }
            else Acad.AddText(tr, at, s.TextHeight, text, layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
        }

        /// <summary>합계를 새 문자로 쓰거나 기존 문자 내용을 바꾼다. 지시선 설정이면 항상 새로 쓴다.</summary>
        private static void WriteResult(double m2, AreaSettings s)
        {
            string extra = PickExtraPrefix(s);
            bool pickText = false;
            while (true)
            {
                if (!pickText || s.Leader)
                {
                    string preview = s.Value(m2);
                    var o = new PromptPointOptions(s.Leader ? $"\n면적({preview}) 지시선 시작점 지정: " : $"\n면적({preview})을 삽입할 점 지정 또는 [문자 선택(T)]: ")
                    { AllowNone = true, AppendKeywordsToMessage = false };
                    if (!s.Leader) o.Keywords.Add("T");
                    var r = Acad.Ed.GetPoint(o);
                    if (r.Status == PromptStatus.Keyword) { pickText = true; continue; }
                    if (r.Status != PromptStatus.OK) return;
                    var p = r.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                    Point3d? from = null;
                    if (s.Leader)
                    {
                        var q = Acad.GetPoint("\n지시선 끝점(문자 위치) 지정: ", p);
                        if (q == null) return;
                        from = new Point3d(p.X, p.Y, 0);
                        p = q.Value;
                    }
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        var layer = s.TextLayer();
                        Acad.EnsureLayer(tr, layer, 2);
                        PlaceText(tr, new Point3d(p.X, p.Y, 0), s.Text(m2, extra), s, layer, from);
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
                    return;
                }
                else
                {
                    var o = new PromptEntityOptions("\n수정할 문자 선택 또는 [삽입점 지정(S)]: ") { AllowNone = true, AppendKeywordsToMessage = false };
                    o.Keywords.Add("S");
                    o.SetRejectMessage("\n문자를 선택하세요.");
                    o.AddAllowedClass(typeof(DBText), true);
                    o.AddAllowedClass(typeof(MText), true);
                    var r = Acad.Ed.GetEntity(o);
                    if (r.Status == PromptStatus.Keyword) { pickText = false; continue; }
                    if (r.Status != PromptStatus.OK) return;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        var e = tr.GetObject(r.ObjectId, OpenMode.ForWrite);
                        string text = s.Text(m2, extra);
                        if (e is DBText t) t.TextString = text; else if (e is MText m) m.Contents = text;
                        if (s.ColorOnModify && e is Entity en && s.ModifyColor > 0 && s.ModifyColor < 256) en.ColorIndex = s.ModifyColor;
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
                    return;
                }
            }
        }

        // ── ARPT ────────────────────────────────────────

        [CommandMethod("DAONCAD", "ARPT", CommandFlags.Modal)]
        public void PointArea()
        {
            const string code = "ARPT";
            var s = SettingsStore.Load<PointAreaSettings>(code);
            if (SettingsDialog.Show(code, "면적 구하기 (점 지정)", "닫힌 영역 안을 점으로 지정해 면적을 구하고 합산합니다. 안쪽의 닫힌 영역(섬)은 뺍니다.", s,
                    new[] { new DialogAction("go", "실행") }) == null) return;
            double total = 0;
            int n = 0;
            bool minus = false;
            var seen = new HashSet<ObjectId>();
            var seenLoops = new HashSet<string>();
            var hatches = new List<ObjectId>();
            while (true)
            {
                var o = new PromptPointOptions($"\n({n + 1}) 면적 산출할 점 지정 또는 [객체 선택(E)/{(minus ? "더하기(P)" : "빼기(M)")}/설정 변경(S)] <{s.Info}>: ")
                { AllowNone = true, AppendKeywordsToMessage = false };
                o.Keywords.Add("E"); o.Keywords.Add(minus ? "P" : "M"); o.Keywords.Add("S");
                var r = Acad.Ed.GetPoint(o);
                double part = 0;
                if (r.Status == PromptStatus.Keyword)
                {
                    if (r.StringResult == "M" || r.StringResult == "P") { minus = r.StringResult == "M"; continue; }
                    if (r.StringResult == "S")
                    {
                        SettingsDialog.Show(code, "면적 구하기 (점 지정)", "설정을 바꾸면 다음 지정부터 적용됩니다.", s, new[] { new DialogAction("go", "적용") });
                        continue;
                    }
                    var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n면적 산출할 객체 선택: " });
                    if (sel.Status != PromptStatus.OK) continue;
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                        foreach (var id in sel.Value.GetObjectIds())
                            if (seen.Add(id) && AreaOf(tr.GetObject(id, OpenMode.ForRead)) is double a) part += s.Each(a);
                }
                else if (r.Status == PromptStatus.OK)
                {
                    var p = r.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                    var a = Trace(p, s, seenLoops, hatches, out bool dup);
                    if (dup) { Acad.Write("\n이미 산출한 영역이라 합산하지 않습니다."); continue; }
                    if (a == null) { Acad.Write("\n닫힌 경계를 찾지 못했습니다 (화면 안에 경계가 다 보이게 하거나 SVB·PEDIT로 닫아 주세요)."); continue; }
                    part = s.Each(a.Value);
                }
                else break;
                if (minus) part = -part;
                total += part;
                n++;
                Acad.Write($"\n지정한 부분 면적 : {s.Value(part)}, 면적 합계 : {s.Value(total)}");
            }
            FinishHatches(hatches, s.DeleteHatch, s.MergeHatch, s.HatchLayer);
            if (n == 0) return;
            WriteResult(total, s);
            SettingsStore.Save(code, s);   // 증분 시작 숫자 저장
        }

        /// <summary>산출 중 만든 해치를 지우거나 하나로 묶는다</summary>
        private static void FinishHatches(List<ObjectId> ids, bool delete, bool merge, string layer)
        {
            if (ids.Count == 0 || (!delete && (!merge || ids.Count < 2))) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (!delete)
                {
                    var first = (Hatch)tr.GetObject(ids[0], OpenMode.ForRead);
                    var h = new Hatch();
                    Acad.Add(tr, h, layer);
                    h.SetHatchPattern(first.PatternType, first.PatternName);
                    h.PatternScale = first.PatternScale;
                    h.Associative = false;
                    foreach (var id in ids)
                    {
                        var src = (Hatch)tr.GetObject(id, OpenMode.ForRead);
                        for (int k = 0; k < src.NumberOfLoops; k++) h.AppendLoop(src.GetLoopAt(k));
                    }
                    h.EvaluateHatch(true);
                }
                foreach (var id in ids) if (!id.IsErased) tr.GetObject(id, OpenMode.ForWrite).Erase();
                tr.Commit();
            }
        }

        /// <summary>점을 둘러싼 경계 (섬 제외) 면적. 해치 설정이면 해치도.</summary>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static double? Trace(Point3d p, PointAreaSettings s, HashSet<string> seenLoops, List<ObjectId> hatches, out bool duplicate)
        {
            duplicate = false;
            DBObjectCollection loops;
            try { loops = Acad.Ed.TraceBoundary(p, true); }
            catch (Exception) { return null; }
            if (loops == null || loops.Count == 0) return null;
            var curves = loops.Cast<DBObject>().OfType<Curve>().ToList();
            if (curves.Count == 0) return null;
            var areas = curves.Select(c => Math.Abs(c.Area)).ToList();
            int outer = areas.IndexOf(areas.Max());
            double a = areas[outer] - areas.Where((v, i) => i != outer).Sum();
            if (s.SkipDuplicate)
            {
                string key;
                try
                {
                    var ext = curves[outer].GeometricExtents;
                    key = string.Format(CultureInfo.InvariantCulture, "{0:0.###}|{1:0.###}|{2:0.###}|{3:0.###}|{4:0.###}", a, ext.MinPoint.X, ext.MinPoint.Y, ext.MaxPoint.X, ext.MaxPoint.Y);
                }
                catch (Exception) { key = a.ToString("0.###", CultureInfo.InvariantCulture); }
                if (!seenLoops.Add(key)) { duplicate = true; foreach (var c in curves) c.Dispose(); return null; }
            }
            if (s.Hatch || s.KeepBoundary)
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, s.HatchLayer, 8);
                    var ids = curves.Select(c => Acad.Add(tr, c, s.HatchLayer)).ToList();
                    if (s.Hatch)
                    {
                        var h = new Hatch();
                        var hid = Acad.Add(tr, h, s.HatchLayer);
                        string pat = string.IsNullOrWhiteSpace(s.HatchPattern) ? "ANSI31" : s.HatchPattern.Trim().ToUpperInvariant();
                        try { h.SetHatchPattern(HatchPatternType.PreDefined, pat); }
                        catch (Exception) { h.SetHatchPattern(HatchPatternType.PreDefined, "ANSI31"); }
                        if (pat != "SOLID") h.PatternScale = s.HatchScale > 0 ? s.HatchScale : Math.Max(0.1, s.TextHeight);
                        h.Associative = false;
                        h.AppendLoop(HatchLoopTypes.Outermost, new ObjectIdCollection(new[] { ids[outer] }));
                        for (int i = 0; i < ids.Count; i++) if (i != outer) h.AppendLoop(HatchLoopTypes.Default, new ObjectIdCollection(new[] { ids[i] }));
                        h.EvaluateHatch(true);
                        hatches.Add(hid);
                    }
                    if (!s.KeepBoundary) foreach (var id in ids) tr.GetObject(id, OpenMode.ForWrite).Erase();
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            else foreach (var c in curves) c.Dispose();
            return a;
        }

        // ── ARSEL ───────────────────────────────────────

        [CommandMethod("DAONCAD", "ARSEL", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void SelectArea()
        {
            const string code = "ARSEL";
            var s = SettingsStore.Load<SelectAreaSettings>(code);
            var pre = Acad.Ed.SelectImplied();
            if (SettingsDialog.Show(code, "면적 구하기 (객체 선택)", "선택한 객체 면적을 합산합니다. 같은 객체를 다시 골라도 두 번 더하지 않습니다. 열린 폴리선은 닫은 것으로 계산합니다.", s,
                    new[] { new DialogAction("go", "실행") }) == null) return;
            var all = new List<(ObjectId id, double m2)>();
            var seen = new HashSet<ObjectId>();
            var hatches = new List<ObjectId>();
            double total = 0;
            bool first = true;
            while (true)
            {
                ObjectId[] ids;
                if (first && pre.Status == PromptStatus.OK) ids = pre.Value.GetObjectIds();
                else
                {
                    var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = $"\n면적 산출할 객체 선택 <{s.Info}>: " });
                    if (r.Status != PromptStatus.OK) break;
                    ids = r.Value.GetObjectIds();
                }
                first = false;
                double part = 0; int cnt = 0;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var id in ids)
                    {
                        if (!seen.Add(id)) continue;
                        var obj = tr.GetObject(id, OpenMode.ForRead);
                        if (!(AreaOf(obj) is double a)) continue;
                        var m2 = s.Each(a);
                        all.Add((id, m2)); part += m2; cnt++;
                        if (s.Hatch && obj is Curve c) { var hid = HatchCurve(tr, c, s); if (!hid.IsNull) hatches.Add(hid); }
                    }
                    tr.Commit();
                }
                total += part;
                Acad.Write($"\n[ 선택 객체 수: {cnt}, 선택 객체 면적 : {s.Value(part)}, 총 면적 합계 : {s.Value(total)} ]");
                if (pre.Status == PromptStatus.OK && Acad.IsConsole) break;
            }
            if (s.DeleteHatch) FinishHatches(hatches, true, false, s.HatchLayer);
            if (all.Count == 0) return;
            if (!s.Individual) { WriteResult(total, s); SettingsStore.Save(code, s); return; }

            string extra = s.UseField ? "" : PickExtraPrefix(s);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var (id, m2) in all)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    string layer = s.LayerFromObject ? e.Layer : s.TextLayer();
                    Acad.EnsureLayer(tr, layer, 2);
                    var at = Center(e);
                    if (s.Position == AreaTextPos.Top)
                        try { at = new Point3d(at.X, e.GeometricExtents.MaxPoint.Y + s.TextHeight * 0.8, 0); } catch (Exception) { }
                    string len = "";
                    if (s.ShowLength && e is Curve cv)
                        try { len = "  L=" + Acad.Fmt(AreaMath.ToM(cv.GetDistanceAtParameter(cv.EndParam), s.Scale), s.ResultDecimals) + "m"; } catch (Exception) { }

                    if (s.UseField)
                    {
                        AddAreaField(tr, id, at, s, layer, len);
                        continue;
                    }
                    string text = s.Text(m2, extra) + len;
                    switch (s.LayerName)
                    {
                        case LayerNameMode.OneLine:
                            Acad.AddText(tr, at, s.TextHeight, e.Layer + " : " + text, layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                            break;
                        case LayerNameMode.TwoLines:
                            Acad.AddText(tr, new Point3d(at.X, at.Y + s.TextHeight * 0.2, 0), s.TextHeight, e.Layer, layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                            Acad.AddText(tr, new Point3d(at.X, at.Y - s.TextHeight * 0.2, 0), s.TextHeight, text, layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop);
                            break;
                        default:
                            Acad.AddText(tr, at, s.TextHeight, text, layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                            break;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            SettingsStore.Save(code, s);
            Acad.Write($"\n객체 {all.Count}개 면적 표기" + (s.UseField ? " (필드 — REGEN·UPDATEFIELD로 갱신)" : ""));
        }

        /// <summary>선택한 닫힌 곡선을 해치</summary>
        private static ObjectId HatchCurve(Transaction tr, Curve c, SelectAreaSettings s)
        {
            if (!c.Closed && !(c is Polyline)) return ObjectId.Null;
            try
            {
                string layer = s.HatchFromObject ? c.Layer : s.HatchLayer;
                Acad.EnsureLayer(tr, layer, 8);
                var h = new Hatch();
                var hid = Acad.Add(tr, h, layer);
                string pat = string.IsNullOrWhiteSpace(s.HatchPattern) ? "SOLID" : s.HatchPattern.Trim().ToUpperInvariant();
                try { h.SetHatchPattern(HatchPatternType.PreDefined, pat); } catch (Exception) { h.SetHatchPattern(HatchPatternType.PreDefined, "SOLID"); }
                if (pat != "SOLID") h.PatternScale = s.HatchScale > 0 ? s.HatchScale : 1;
                h.Associative = false;
                h.AppendLoop(HatchLoopTypes.Outermost, new ObjectIdCollection(new[] { c.ObjectId }));
                h.EvaluateHatch(true);
                return hid;
            }
            catch (Exception) { return ObjectId.Null; }
        }

        /// <summary>면적 필드 문자 (객체 Area × 축척²·단위 환산, 반올림)</summary>
        private static void AddAreaField(Transaction tr, ObjectId src, Point3d at, SelectAreaSettings s, string layer, string len)
        {
            var unit = s.Unit == AreaUnit.M2Py ? AreaUnit.M2 : s.Unit;
            double k = AreaMath.Convert(AreaMath.ToM2(1.0, s.Scale), unit);
            string fmt = $"%lu2%pr{Math.Max(0, Math.Min(8, s.ResultDecimals))}{(s.Thousands ? "%th44" : "")}%ct8[{k.ToString("R", CultureInfo.InvariantCulture)}]";
            string code = (s.Prefix ?? "").Replace("?", "") + "%<\\AcObjProp Object(%<\\_ObjId " + src.OldIdPtr.ToInt64().ToString(CultureInfo.InvariantCulture) + ">%).Area \\f \"" + fmt + "\">%"
                + (s.WithUnit ? AreaMath.Symbol(unit) : "") + (s.Suffix ?? "") + len;
            var mt = new MText { Location = at, TextHeight = s.TextHeight, Attachment = AttachmentPoint.MiddleCenter, Contents = "" };
            Acad.Add(tr, mt, layer);
            var f = new Field(code);
            f.Evaluate();
            mt.SetField(f);
            tr.AddNewlyCreatedDBObject(f, true);
        }

        /// <summary>면 객체의 무게중심 (못 구하면 범위 가운데)</summary>
        internal static Point3d Center(Entity e)
        {
            if (e is Curve c && c.Closed)
                try
                {
                    using (var col = new DBObjectCollection { c.Clone() as DBObject })
                    using (var regs = Region.CreateFromCurves(col))
                        if (regs.Count > 0 && regs[0] is Region rg)
                        {
                            var ap = rg.AreaProperties(ref _o, ref _x, ref _y);
                            foreach (DBObject d in regs) d.Dispose();
                            return new Point3d(ap.Centroid.X, ap.Centroid.Y, 0);
                        }
                }
                catch (Exception) { }
            try { var b = e.GeometricExtents; return new Point3d((b.MinPoint.X + b.MaxPoint.X) / 2, (b.MinPoint.Y + b.MaxPoint.Y) / 2, 0); }
            catch (Exception) { return Point3d.Origin; }
        }

        // ── ARHV ────────────────────────────────────────

        [CommandMethod("DAONCAD", "ARHV", CommandFlags.Modal)]
        public void HeightAreaVolume()
        {
            const string code = "ARHV";
            var s = SettingsStore.Load<CavSettings>(code);
            var act = SettingsDialog.Show(code, "높이 입력해 면적, 체적 산출",
                "객체 길이 × 높이 = 면적, 객체 면적 × 높이 = 체적을 구해 번호·산출식·값을 쓰고 표로 만듭니다. 이미 쓴 표기 문자를 골라 표만 만들 수도 있습니다.", s,
                new[] { new DialogAction("go", "객체 선택"), new DialogAction("tbl", "도면 표 (표기 문자 선택)"), new DialogAction("xls", "엑셀 표 (표기 문자 선택)") });
            if (act == null) return;
            if (act == "tbl" || act == "xls") { CavTableFromLabels(s, act == "xls"); return; }

            bool vol = s.Target == CavTarget.Volume;
            var items = new List<(string no, string formula, IList<double> factors, double value, string color)>();
            int num = s.NumStart;
            double sum = 0;
            string F(double v) => v.ToString((s.Thousands ? "#,##0" : "0") + (s.Decimals > 0 ? "." + new string('0', s.Decimals) : ""), CultureInfo.InvariantCulture);
            while (true)
            {
                var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = vol ? "\n체적 산출할 닫힌 객체 선택: " : "\n면적 산출할 선 선택: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, vol ? "LWPOLYLINE,POLYLINE,CIRCLE,ELLIPSE,SPLINE,HATCH,REGION" : "LINE,LWPOLYLINE,POLYLINE,ARC,CIRCLE,ELLIPSE,SPLINE") }));
                if (sel.Status != PromptStatus.OK) break;
                var hv = Acad.GetDouble($"높이 입력 ({(s.Unit == HeightUnit.Mm ? "mm" : "m")}): ", s.LastHeight > 0 ? s.LastHeight : (double?)null, false);
                if (hv == null) break;
                s.LastHeight = hv.Value;
                double h = s.Unit == HeightUnit.Mm ? hv.Value / 1000 : hv.Value;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    if (s.LayerMode == CavLayer.Specified) Acad.EnsureLayer(tr, s.TextLayer, 2);
                    if (s.ChangeLayer) Acad.EnsureLayer(tr, s.DoneLayer, 6);
                    foreach (var id in sel.Value.GetObjectIds())
                    {
                        var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                        double baseV; string formula;
                        var factors = new List<double>();
                        Point3d at; double rot = 0;
                        if (vol)
                        {
                            var a = AreaOf(e);
                            if (a == null) continue;
                            baseV = AreaMath.ToM2(a.Value, s.Scale);
                            formula = F(baseV) + " x " + F(h);
                            factors.Add(Math.Round(baseV, s.Decimals));
                            if (s.RectWxH && e is Polyline pl && Rect(pl, out var w, out var d))
                            {
                                formula = F(AreaMath.ToM(w, s.Scale)) + " x " + F(AreaMath.ToM(d, s.Scale)) + " x " + F(h);
                                factors.Clear(); factors.Add(Math.Round(AreaMath.ToM(w, s.Scale), s.Decimals)); factors.Add(Math.Round(AreaMath.ToM(d, s.Scale), s.Decimals));
                            }
                            at = Center(e);
                        }
                        else
                        {
                            if (!(e is Curve c)) continue;
                            double len = c.GetDistanceAtParameter(c.EndParam);
                            baseV = AreaMath.ToM(len, s.Scale);
                            formula = F(baseV) + " x " + F(h);
                            factors.Add(Math.Round(baseV, s.Decimals));
                            var mid = c.GetPointAtDist(len / 2);
                            var dir = c.GetFirstDerivative(c.GetParameterAtPoint(mid));
                            rot = s.Rotate ? Math.Atan2(dir.Y, dir.X) : 0;
                            if (rot > Math.PI / 2 + 1e-9) rot -= Math.PI; else if (rot < -Math.PI / 2 - 1e-9) rot += Math.PI;
                            var off = new Vector3d(-Math.Sin(rot), Math.Cos(rot), 0) * (s.TextHeight * s.Gap);
                            at = new Point3d(mid.X, mid.Y, 0) + off;
                        }
                        factors.Add(Math.Round(h, s.Decimals));
                        double v = s.Op == AdjustOp.None ? baseV * h : AreaMath.Adjust(baseV * h, "*/+-"[(int)s.Op - 1], s.OpValue);
                        v = Math.Round(v, s.Decimals);
                        sum += v;
                        string no = AreaMath.Number(num, s.NumDigits, (int)s.NumFormat, s.NumPrefix, s.NumSuffix);
                        var label = string.Join(" ", new[] { s.ShowNumber ? no : null, s.ShowFormula ? formula + (s.ShowValue ? " =" : "") : null, s.ShowValue ? F(v) : null }.Where(x => x != null));
                        string layer = s.LayerMode == CavLayer.Object ? e.Layer : s.LayerMode == CavLayer.Current ? null : s.TextLayer;
                        var tid = Acad.AddText(tr, at, s.TextHeight, label, layer, rot, TextHorizontalMode.TextCenter, vol ? TextVerticalMode.TextVerticalMid : TextVerticalMode.TextBottom);
                        if (s.LayerMode == CavLayer.Object) ((Entity)tr.GetObject(tid, OpenMode.ForWrite)).Color = e.Color;
                        if (s.ChangeLayer || s.ChangeColor || s.ChangeLineWeight)
                        {
                            e.UpgradeOpen();
                            if (s.ChangeLayer) e.Layer = s.DoneLayer;
                            if (s.ChangeColor && s.DoneColor > 0 && s.DoneColor < 256) e.ColorIndex = s.DoneColor;
                            if (s.ChangeLineWeight && Enum.IsDefined(typeof(LineWeight), s.DoneLineWeight)) e.LineWeight = (LineWeight)s.DoneLineWeight;
                        }
                        items.Add((no, formula, factors, v, ColorName(tr, (Entity)tr.GetObject(tid, OpenMode.ForRead))));
                        num += s.NumStep;
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Write($"\n누계 {items.Count}개, 합계 {F(sum)}{(vol ? "㎥" : "㎡")}");
            }
            s.NumStart = num;              // 다음 실행은 이어지는 번호부터
            SettingsStore.Save(code, s);
            if (items.Count == 0) return;
            var kw = Acad.AskKeyword("산출표 [도면 표(D)/엑셀(E)/안 함(N)] <D>: ", new[] { "D", "E", "N" }, "D");
            if (kw == "D" || kw == "E") OutputCavTable(s, items, kw == "E");
        }

        /// <summary>이미 도면에 쓴 ARHV 표기 문자를 골라 표를 만든다</summary>
        private static void CavTableFromLabels(CavSettings s, bool excel)
        {
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n산출 표기 문자 선택 (넓게 골라도 문자만): " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "TEXT,MTEXT") }));
            if (sel.Status != PromptStatus.OK) return;
            var items = new List<(string no, string formula, IList<double> factors, double value, string color, double x, double y)>();
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                foreach (var id in sel.Value.GetObjectIds())
                {
                    var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    string text = e is DBText dt ? dt.TextString : e is MText mt ? mt.Text : null;
                    if (!AreaTableMath.ParseCavLabel(text, out var no, out var formula, out var factors, out var value) || value == null) continue;
                    var p = e is DBText d2 ? d2.Position : ((MText)e).Location;
                    items.Add((no, formula, factors, value.Value, ColorName(tr, e), p.X, p.Y));
                }
            if (items.Count == 0) { Acad.Write("\n산출 표기 문자를 찾지 못했습니다 (번호·산출식·값 형식)."); return; }
            // 번호 순 (번호 안 숫자 기준), 번호 없으면 위→아래
            var ordered = items.OrderBy(i => LeadingNumber(i.no) ?? int.MaxValue).ThenByDescending(i => i.y).ThenBy(i => i.x)
                .Select(i => (i.no, i.formula, i.factors, i.value, i.color)).ToList();
            Acad.Write($"\n표기 문자 {ordered.Count}개, 합계 {ordered.Sum(i => i.value).ToString("N" + Math.Max(0, s.Decimals), CultureInfo.InvariantCulture)}");
            OutputCavTable(s, ordered, excel);
        }

        private static int? LeadingNumber(string s)
        {
            var m = System.Text.RegularExpressions.Regex.Match(s ?? "", @"\d+");
            return m.Success && int.TryParse(m.Value, out var n) ? n : (int?)null;
        }

        private static void OutputCavTable(CavSettings s, IList<(string no, string formula, IList<double> factors, double value, string color)> items, bool excel)
        {
            bool split = s.SplitColumns && (s.TableKind == CavTableKind.Order || s.TableKind == CavTableKind.Color);
            var rows = AreaTableMath.CavRows(items, s.TableKind, split, s.Decimals);
            string qty = s.Target == CavTarget.Volume ? s.TitleVolume : s.TitleArea;
            if (s.Op != AdjustOp.None) qty += $" ({LabelAttribute.Of(s.Op)}{s.OpValue.ToString("0.###", CultureInfo.InvariantCulture)})";
            int nf = items.Count == 0 ? 1 : items.Max(i => i.factors?.Count ?? 0);
            var header = AreaTableMath.CavHeader(s.TableKind, split, nf, s.TitleBasis, (s.TitleFactors ?? "").Split(','), qty);
            if (excel) { Tables.ToExcel(header, rows); return; }
            var p = Acad.GetPoint("표 삽입점 지정 (왼쪽 위): ");
            if (p == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Tables.Draw(tr, p.Value, header, rows, s.TableTextHeight > 0 ? s.TableTextHeight : s.TextHeight, s.TableLayer, s.Decimals);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        /// <summary>문자 색 이름 (ByLayer면 레이어 색)</summary>
        private static string ColorName(Transaction tr, Entity e)
        {
            int aci = e.ColorIndex;
            if (aci == 256 || aci == 0)
                try { aci = ((LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForRead)).Color.ColorIndex; } catch (Exception) { }
            switch (aci)
            {
                case 1: return "빨강";
                case 2: return "노랑";
                case 3: return "초록";
                case 4: return "하늘";
                case 5: return "파랑";
                case 6: return "자홍";
                case 7: return "흰색";
                default: return "색 " + aci.ToString(CultureInfo.InvariantCulture);
            }
        }

        /// <summary>닫힌 4점 폴리선이 직사각형이면 가로·세로</summary>
        private static bool Rect(Polyline pl, out double w, out double d)
        {
            w = d = 0;
            int n = pl.NumberOfVertices;
            if (n == 5 && pl.GetPoint2dAt(0).GetDistanceTo(pl.GetPoint2dAt(4)) < 1e-9) n = 4;
            if (n != 4 || !(pl.Closed || n == 4)) return false;
            for (int i = 0; i < 4; i++) if (Math.Abs(pl.GetBulgeAt(i)) > 1e-9) return false;
            var p = Enumerable.Range(0, 4).Select(i => pl.GetPoint2dAt(i)).ToArray();
            var a = p[1] - p[0]; var b = p[2] - p[1];
            if (Math.Abs(a.DotProduct(b)) > 1e-6 * a.Length * b.Length) return false;
            if (Math.Abs(p[0].GetDistanceTo(p[1]) - p[2].GetDistanceTo(p[3])) > 1e-6) return false;
            w = a.Length; d = b.Length;
            return true;
        }

        // ── ARCAD ───────────────────────────────────────

        private const string QcarApp = "DAONCAD_QCAR";

        private sealed class Lot
        {
            public string Key, Zone = "", LotNo = "미상";
            public double Whole, Part, Sta, Off;   // ㎡, m(누가거리), m(+우/-좌)
            public int Pieces = 1, No;
            public bool Full, LotFound;
            public Point3d At;
            public List<List<ObjectId>> Loops = new List<List<ObjectId>>();
            public string Jimok => AreaTableMath.Jimok(LotNo);
            public string Remark => (Pieces > 1 ? "합산 면적" : "") + (Full ? (Pieces > 1 ? ", " : "") + "전체 편입" : "");
        }

        [CommandMethod("DAONCAD", "ARCAD", CommandFlags.Modal)]
        public void Cadastral()
        {
            const string code = "ARCAD";
            var s = SettingsStore.Load<CadastralSettings>(code);
            while (true)
            {
                var act = SettingsDialog.Show(code, "용지도 면적 산출",
                    "편입 용지 경계와 겹치는 지적(닫힌 폴리선)마다 편입 면적을 구해, 행정 구역·선형 측점 순서로 번호를 매기고 면적표·인출선을 만듭니다.", s,
                    new[] { new DialogAction("go", "편입 면적 산출"), new DialogAction("read", "면적 산출선 읽기"), new DialogAction("reg", "산출선 직접 등록"),
                            new DialogAction("rehatch", "산출선에 다시 해치"), new DialogAction("unhatch", "해치 모두 삭제"),
                            new DialogAction("unlead", "인출선 모두 삭제"), new DialogAction("del", "산출선 모두 삭제") });
                if (act == null) return;
                SettingsStore.Save(code, s);
                switch (act)
                {
                    case "go": RunCadastral(s); return;
                    case "read": { var lots = ReadCalcLines(s); if (lots.Count == 0) { Acad.Write("\n면적 산출선이 없습니다."); continue; } Report(s, lots, null, false); return; }
                    case "reg": RegisterCalcLine(s); continue;
                    case "rehatch": { var lots = ReadCalcLines(s); EraseTagged("HATCH"); using (var tr = Acad.Db.TransactionManager.StartTransaction()) { foreach (var l in lots) HatchLot(tr, l, s); tr.Commit(); } Acad.Write($"\n{lots.Count}필지 다시 해치."); continue; }
                    case "unhatch": Acad.Write($"\n해치 {EraseTagged("HATCH")}개 삭제."); continue;
                    case "unlead": Acad.Write($"\n인출선 객체 {EraseTagged("LEADER")}개 삭제."); continue;
                    case "del": Acad.Write($"\n면적 산출선 {EraseTagged("CALC")}개 삭제."); continue;
                }
            }
        }

        private void RunCadastral(CadastralSettings s)
        {
            var aid = Acad.PickCurve("선형 중심선 선택 (없으면 지적을 가로지르는 임의 선): ");
            if (aid.IsNull) return;
            bool reverse = false;
            if (s.ConfirmDirection)
            {
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var al0 = (Curve)tr.GetObject(aid, OpenMode.ForRead);
                    double len = al0.GetDistanceAtParameter(al0.EndParam);
                    var p0 = al0.StartPoint; var p1 = al0.GetPointAtDist(Math.Min(len, Math.Max(len * 0.05, 1)));
                    var dv = (p1 - p0); if (dv.Length > 1e-9) dv = dv.GetNormal() * Math.Max(len * 0.05, 5);
                    var tip = p0 + dv; var side = new Vector3d(-dv.Y, dv.X, 0) * 0.3;
                    Acad.Ed.DrawVector(p0, tip, 1, true);
                    Acad.Ed.DrawVector(tip, tip - dv * 0.3 + side, 1, true);
                    Acad.Ed.DrawVector(tip, tip - dv * 0.3 - side, 1, true);
                }
                var yn = Acad.AskYesNo("\n선형 진행 방향(빨간 화살표)이 맞습니까?", true);
                Acad.Ed.Regen();
                if (yn == null) return;
                reverse = !yn.Value;
            }
            var bid = Acad.PickCurve("편입 용지 경계 (닫힌 폴리선) 선택: ");
            if (bid.IsNull) return;
            var tv = new List<TypedValue> { new TypedValue((int)DxfCode.Start, "LWPOLYLINE,POLYLINE") };
            if (!string.IsNullOrWhiteSpace(s.ParcelLayers)) tv.Add(new TypedValue((int)DxfCode.LayerName, string.Join(",", s.ParcelLayers.Split(',').Select(x => x.Trim()))));
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n지적선(닫힌 폴리선) 선택: " }, new SelectionFilter(tv.ToArray()));
            if (sel.Status != PromptStatus.OK) return;

            var lots = new List<Lot>();
            double boundM2 = 0;
            int noLot = 0, excluded = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var al = (Curve)tr.GetObject(aid, OpenMode.ForRead);
                double alLen = al.GetDistanceAtParameter(al.EndParam);
                var bound = MakeRegion((Curve)tr.GetObject(bid, OpenMode.ForRead));
                if (bound == null) { Acad.Write("\n편입 경계가 닫힌 선이 아닙니다."); return; }
                boundM2 = AreaMath.ToM2(bound.Area, s.Scale);
                var lotTexts = LotTexts(tr, s.LotLayers);
                var zones = Zones(tr, s);
                if (s.CalcLines) { Acad.EnsureLayer(tr, s.CalcLayer, 4); EnsureQcarApp(tr); }
                Acad.EnsureLayer(tr, s.Layer, 2);
                int seq = 0;
                foreach (var id in sel.Value.GetObjectIds())
                {
                    if (id == bid) continue;
                    var pc = (Curve)tr.GetObject(id, OpenMode.ForRead);
                    var reg = MakeRegion(pc);
                    if (reg == null) continue;
                    double whole = reg.Area;
                    var cut = (Region)bound.Clone();
                    reg.BooleanOperation(BooleanOperationType.BoolIntersect, cut);
                    cut.Dispose();
                    if (reg.Area < 1e-6) { reg.Dispose(); continue; }
                    var lot = new Lot
                    {
                        Key = "Q" + DateTime.Now.Ticks.ToString(CultureInfo.InvariantCulture) + "_" + (seq++),
                        Whole = Math.Round(AreaMath.ToM2(whole, s.Scale), s.Decimals),
                        Part = Math.Round(AreaMath.ToM2(reg.Area, s.Scale), s.Decimals),
                    };
                    if (s.MinArea > 0 && lot.Part < s.MinArea) { reg.Dispose(); excluded++; continue; }
                    lot.Full = Math.Abs(reg.Area - whole) <= Math.Max(1e-6, whole * 1e-6);
                    var ap = reg.AreaProperties(ref _o, ref _x, ref _y);
                    lot.At = new Point3d(ap.Centroid.X, ap.Centroid.Y, 0);
                    var cp = al.GetClosestPointTo(lot.At, false);
                    double d = al.GetDistAtPoint(cp);
                    lot.Sta = reverse ? alLen - d : d;
                    var tan = al.GetFirstDerivative(al.GetParameterAtPoint(cp)); if (reverse) tan = -tan;
                    var rel = lot.At - cp;
                    lot.Off = (tan.X * rel.Y - tan.Y * rel.X) > 0 ? -rel.Length : rel.Length;   // 진행 방향 왼쪽 = 음수
                    var poly = Terrain.TerrainSource.Vertices(pc, tr, out _, out _).Select(q => (q.X, q.Y)).ToList();
                    var cand = lotTexts.Where(x => SectionMath.InPolygon(poly, x.x, x.y)).OrderByDescending(x => x.t.Count(char.IsDigit)).Select(x => x.t).ToList();
                    if (cand.Count > 0) { lot.LotNo = cand[0]; lot.LotFound = true; }
                    else if (s.AskLot && !Acad.IsConsole)
                    {
                        try { var ex = pc.GeometricExtents; Acad.ZoomTo(new Extents3d(ex.MinPoint, ex.MaxPoint)); } catch (Exception) { }
                        var pick = PickText($"\n지번을 찾지 못했습니다 (편입 {lot.Part}㎡). 지번 문자 선택 <미상>: ");
                        if (!string.IsNullOrWhiteSpace(pick)) { lot.LotNo = pick.Trim(); lot.LotFound = true; }
                    }
                    if (!lot.LotFound) noLot++;
                    lot.Zone = zones.Where(z => SectionMath.InPolygon(z.poly, lot.At.X, lot.At.Y)).Select(z => z.name).FirstOrDefault() ?? "";

                    // 조각 (용지 경계로 둘 이상 나뉘면 합산)
                    var subs = new DBObjectCollection();
                    reg.Explode(subs);
                    var subRegs = subs.Cast<DBObject>().OfType<Region>().ToList();
                    lot.Pieces = Math.Max(1, subRegs.Count);
                    var loops = subRegs.Count > 0 ? subRegs.Select(r => { var c = new DBObjectCollection(); r.Explode(c); return c.Cast<DBObject>().OfType<Curve>().ToList(); }).ToList()
                        : new List<List<Curve>> { subs.Cast<DBObject>().OfType<Curve>().ToList() };
                    int pi = 0;
                    foreach (var loop in loops)
                    {
                        var ids = new List<ObjectId>();
                        foreach (var c in loop)
                        {
                            var cid = Acad.Add(tr, c, s.CalcLines ? s.CalcLayer : s.Layer);
                            if (s.CalcLines) c.XData = CalcXData(lot, pi);
                            ids.Add(cid);
                        }
                        lot.Loops.Add(ids);
                        pi++;
                    }
                    foreach (DBObject o in subs) if (!o.IsDisposed && o.ObjectId.IsNull) o.Dispose();   // 하위 영역 (도면에 안 넣은 것)
                    reg.Dispose();
                    lots.Add(lot);
                }
                bound.Dispose();
                if (lots.Count == 0) { Acad.Write("\n편입 경계와 겹치는 지적이 없습니다."); return; }
                Number(s, lots);
                foreach (var l in lots)
                {
                    Acad.AddText(tr, l.At, s.TextHeight, NoText(s, l), s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                    if (s.Hatch && l.LotFound) HatchLot(tr, l, s);
                    if (!s.CalcLines) foreach (var lp in l.Loops) foreach (var cid in lp) tr.GetObject(cid, OpenMode.ForWrite).Erase();
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write((noLot > 0 ? $"\n지번을 못 찾은 지적 {noLot}개 = '미상' (해치 안 됨)." : "") + (excluded > 0 ? $"\n{s.MinArea}㎡ 미만 {excluded}개 제외." : ""));
            Report(s, lots, boundM2, true, aid, reverse);
        }

        private static string NoText(CadastralSettings s, Lot l) => (s.NumberPrefix ?? "") + l.No.ToString(CultureInfo.InvariantCulture);

        private static void Number(CadastralSettings s, List<Lot> lots)
        {
            var seq = AreaTableMath.LotSequence(lots.Select(l => (l.Zone, l.Sta, l.Off)).ToList(), s.Order);
            var nos = AreaTableMath.Numbers(lots.Select(l => l.Zone).ToList(), seq, s.StartNumber);
            for (int i = 0; i < lots.Count; i++) lots[i].No = nos[i];
            var ordered = seq.Select(i => lots[i]).ToList();
            lots.Clear(); lots.AddRange(ordered);
        }

        /// <summary>목록 → 합계 비교·면적표·엑셀·인출선·하나씩 확인</summary>
        private static void Report(CadastralSettings s, List<Lot> lots, double? boundM2, bool numbered, ObjectId alignId = default(ObjectId), bool reverse = false)
        {
            if (!numbered) Number(s, lots);
            double sum = lots.Sum(l => l.Part);
            string F(double v) => v.ToString("N" + Math.Max(0, s.Decimals), CultureInfo.InvariantCulture);
            Acad.Write($"\n편입 지적 {lots.Count}필지, 편입 면적 합계 {F(sum)}㎡" + (boundM2.HasValue ? $", 용지 경계 {F(boundM2.Value)}㎡, 차이 {F(boundM2.Value - sum)}㎡" : "")
                + (boundM2.HasValue && Math.Abs(boundM2.Value - sum) > Math.Max(1, boundM2.Value * 0.001) ? " ※ 차이가 큽니다 — 산출 못 한 지적이 있는지 산출선·해치를 확인하세요." : ""));
            bool zones = lots.Any(l => !string.IsNullOrEmpty(l.Zone));
            var header = new List<string> { "번호" };
            if (zones) header.Add("행정 구역");
            header.AddRange(new[] { "지번", "지목", "측점", "지적 면적(㎡)", "편입 면적(㎡)", "잔여 면적(㎡)", "비고" });
            var rows = new List<object[]>();
            foreach (var l in lots)
            {
                var r = new List<object> { NoText(s, l) };
                if (zones) r.Add(l.Zone);
                r.AddRange(new object[] { l.LotNo, l.Jimok, Station.Format(l.Sta, s.Kind, s.NoInterval > 0 ? s.NoInterval : 20, 3, false), l.Whole, l.Part, Math.Round(l.Whole - l.Part, s.Decimals), l.Remark });
                rows.Add(r.ToArray());
            }
            var total = new object[header.Count]; for (int k = 0; k < total.Length; k++) total[k] = "";
            total[0] = "합계"; total[header.IndexOf("편입 면적(㎡)")] = Math.Round(sum, s.Decimals);
            rows.Add(total);

            if (s.DrawLeaders && !alignId.IsNull) DrawLeaders(s, lots, alignId, reverse);
            else if (s.DrawLeaders) Acad.Write("\n인출선은 [편입 면적 산출]로 실행할 때 그립니다 (선형 필요).");

            if (s.DrawTable)
            {
                var p = Acad.GetPoint("면적표 삽입점 지정 (왼쪽 위, 엔터 = 안 그림): ");
                if (p != null)
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        Tables.Draw(tr, p.Value, header, rows, s.TextHeight, s.Layer, s.Decimals);
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
            }
            if (s.ToExcel)
            {
                if (s.ExcelByJimok)
                {
                    var jr = lots.GroupBy(l => l.Jimok == "" ? "(미상)" : l.Jimok).OrderBy(g => g.Key, StringComparer.Ordinal)
                        .Select(g => new object[] { g.Key, g.Count(), Math.Round(g.Sum(l => l.Part), s.Decimals) }).ToList();
                    jr.Add(new object[] { "합계", lots.Count, Math.Round(sum, s.Decimals) });
                    Tables.ToExcel(new[] { "지목", "필지 수", "편입 면적(㎡)" }, jr);
                }
                else Tables.ToExcel(header, rows);
            }
            if (s.ReviewLoop)
                for (int k = 0; k >= 0 && k < lots.Count;)
                {
                    var l = lots[k];
                    double z = Math.Max(10, Math.Sqrt(Math.Max(1, l.Part)) * 3 * 1000 / Math.Max(1, s.Scale));
                    Acad.ZoomTo(new Extents3d(new Point3d(l.At.X - z, l.At.Y - z, 0), new Point3d(l.At.X + z, l.At.Y + z, 0)));
                    Acad.Write($"\n[{k + 1}/{lots.Count}] {NoText(s, l)} {l.Zone} {l.LotNo} 편입 {F(l.Part)}㎡ / 지적 {F(l.Whole)}㎡ {l.Remark}");
                    var kw = Acad.AskKeyword("\n[다음(N)/이전(P)/종료(X)] <N>: ", new[] { "N", "P", "X" }, "N");
                    if (kw == null || kw == "X") break;
                    k += kw == "P" ? (k > 0 ? -1 : 0) : 1;
                }
        }

        private static void DrawLeaders(CadastralSettings s, List<Lot> lots, ObjectId alignId, bool reverse)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var al = (Curve)tr.GetObject(alignId, OpenMode.ForRead);
                double len = al.GetDistanceAtParameter(al.EndParam);
                Acad.EnsureLayer(tr, s.LeaderLayer, 7);
                EnsureQcarApp(tr);
                double th = s.LeaderTextHeight > 0 ? s.LeaderTextHeight : s.TextHeight;
                double rad = th * Math.Max(1.2, s.LeaderCircleMul) / 2;
                foreach (var side in new[] { -1, 1 })
                {
                    var group = lots.Where(l => Math.Sign(l.Off == 0 ? 1 : l.Off) == side).OrderBy(l => l.Sta).ToList();
                    if (group.Count == 0) continue;
                    var spread = AreaTableMath.Spread(group.Select(l => l.Sta).ToList(), Math.Max(s.LeaderSpacing, rad * 2.2));
                    for (int k = 0; k < group.Count; k++)
                    {
                        var l = group[k];
                        double st = Math.Max(0, Math.Min(len, spread[k]));
                        double cd = reverse ? len - st : st;
                        var cp = al.GetPointAtDist(cd);
                        var tan = al.GetFirstDerivative(al.GetParameterAtDistance(cd)); if (reverse) tan = -tan;
                        var t2 = new Vector3d(tan.X, tan.Y, 0); t2 = t2.Length < 1e-12 ? Vector3d.XAxis : t2.GetNormal();
                        var left = new Vector3d(-t2.Y, t2.X, 0);
                        var c = cp + left * (side < 0 ? s.LeaderOffset : -s.LeaderOffset);
                        var dir = c - l.At; double dl = dir.Length;
                        var end = dl > rad ? l.At + dir * ((dl - rad) / dl) : l.At;
                        var ln = new Line(l.At, end); Acad.Add(tr, ln, s.LeaderLayer); ln.XData = TagXData("LEADER", l.Key);
                        var dot = new Circle(l.At, Vector3d.ZAxis, th * 0.15); Acad.Add(tr, dot, s.LeaderLayer); dot.XData = TagXData("LEADER", l.Key);
                        var ci = new Circle(c, Vector3d.ZAxis, rad); Acad.Add(tr, ci, s.LeaderLayer); ci.XData = TagXData("LEADER", l.Key);
                        var tid = Acad.AddText(tr, c, th, NoText(s, l), s.LeaderLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                        ((Entity)tr.GetObject(tid, OpenMode.ForWrite)).XData = TagXData("LEADER", l.Key);
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        private static readonly Dictionary<string, short> JimokColor = new Dictionary<string, short>
        {
            ["전"] = 2, ["답"] = 3, ["대"] = 1, ["임"] = 92, ["도"] = 8, ["구"] = 5, ["천"] = 4, ["잡"] = 6, ["과"] = 30, ["목"] = 50,
            ["장"] = 210, ["창"] = 40, ["학"] = 150, ["주"] = 250, ["유"] = 130, ["제"] = 170, ["철"] = 9, ["공"] = 70, ["종"] = 230, ["묘"] = 240,
        };

        private static void HatchLot(Transaction tr, Lot l, CadastralSettings s)
        {
            short color = (short)Math.Max(1, Math.Min(255, s.HatchColor));
            if (s.HatchByJimok && JimokColor.TryGetValue(l.Jimok, out var jc)) color = jc;
            foreach (var loop in l.Loops)
            {
                var ids = loop.Where(id => !id.IsErased).ToArray();
                if (ids.Length == 0) continue;
                var h = new Hatch { ColorIndex = color };
                Acad.Add(tr, h, s.Layer);
                try
                {
                    h.SetHatchPattern(HatchPatternType.PreDefined, "ANSI37");
                    h.PatternScale = Math.Max(0.1, s.TextHeight);
                    h.Associative = false;
                    h.AppendLoop(HatchLoopTypes.Outermost, new ObjectIdCollection(ids));
                    h.EvaluateHatch(true);
                    EnsureQcarApp(tr);
                    h.XData = TagXData("HATCH", l.Key);
                }
                catch (Exception) { h.Erase(); }
            }
        }

        // ── 산출선 정보 (XData) ─────────────────────────

        private static void EnsureQcarApp(Transaction tr)
        {
            var rat = (RegAppTable)tr.GetObject(Acad.Db.RegAppTableId, OpenMode.ForRead);
            if (rat.Has(QcarApp)) return;
            rat.UpgradeOpen();
            var r = new RegAppTableRecord { Name = QcarApp };
            rat.Add(r); tr.AddNewlyCreatedDBObject(r, true);
        }

        private static ResultBuffer TagXData(string type, string key) => new ResultBuffer(
            new TypedValue((int)DxfCode.ExtendedDataRegAppName, QcarApp),
            new TypedValue((int)DxfCode.ExtendedDataAsciiString, "TYPE=" + type),
            new TypedValue((int)DxfCode.ExtendedDataAsciiString, "KEY=" + key));

        private static ResultBuffer CalcXData(Lot l, int piece)
        {
            string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
            string Cut(string v) => (v ?? "").Length > 200 ? v.Substring(0, 200) : v ?? "";
            return new ResultBuffer(
                new TypedValue((int)DxfCode.ExtendedDataRegAppName, QcarApp),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "TYPE=CALC"),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "KEY=" + l.Key),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "ZONE=" + Cut(l.Zone)),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "LOT=" + Cut(l.LotNo)),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "FOUND=" + (l.LotFound ? "1" : "0")),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "WHOLE=" + N(l.Whole)),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "PART=" + N(l.Part)),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "STA=" + N(l.Sta)),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "OFF=" + N(l.Off)),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "X=" + N(l.At.X)),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "Y=" + N(l.At.Y)),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "PIECES=" + l.Pieces.ToString(CultureInfo.InvariantCulture)),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "FULL=" + (l.Full ? "1" : "0")),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, "PIECE=" + piece.ToString(CultureInfo.InvariantCulture)));
        }

        private static Dictionary<string, string> ReadTag(DBObject o)
        {
            var rb = o.GetXDataForApplication(QcarApp);
            if (rb == null) return null;
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (TypedValue v in rb)
                if (v.TypeCode == (int)DxfCode.ExtendedDataAsciiString && v.Value is string str)
                {
                    int e = str.IndexOf('=');
                    if (e > 0) d[str.Substring(0, e)] = str.Substring(e + 1);
                }
            rb.Dispose();
            return d;
        }

        private static ObjectId[] AllTagged()
        {
            var r = Acad.Ed.SelectAll(new SelectionFilter(new[] { new TypedValue((int)DxfCode.ExtendedDataRegAppName, QcarApp) }));
            return r.Status == PromptStatus.OK ? r.Value.GetObjectIds() : new ObjectId[0];
        }

        private static int EraseTagged(string type)
        {
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in AllTagged())
                {
                    var o = tr.GetObject(id, OpenMode.ForRead);
                    var d = ReadTag(o);
                    if (d == null || !d.TryGetValue("TYPE", out var tp) || tp != type) continue;
                    o.UpgradeOpen(); o.Erase(); n++;
                }
                tr.Commit();
            }
            return n;
        }

        private static List<Lot> ReadCalcLines(CadastralSettings s)
        {
            var map = new Dictionary<string, Lot>();
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                foreach (var id in AllTagged())
                {
                    var d = ReadTag(tr.GetObject(id, OpenMode.ForRead));
                    if (d == null || !d.TryGetValue("TYPE", out var tp) || tp != "CALC" || !d.TryGetValue("KEY", out var key)) continue;
                    double G(string k) => d.TryGetValue(k, out var v) && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : 0;
                    if (!map.TryGetValue(key, out var l))
                    {
                        l = new Lot
                        {
                            Key = key, Zone = d.TryGetValue("ZONE", out var z) ? z : "", LotNo = d.TryGetValue("LOT", out var lo) ? lo : "미상",
                            LotFound = d.TryGetValue("FOUND", out var f) && f == "1", Whole = G("WHOLE"), Part = G("PART"), Sta = G("STA"), Off = G("OFF"),
                            At = new Point3d(G("X"), G("Y"), 0), Pieces = Math.Max(1, (int)G("PIECES")), Full = d.TryGetValue("FULL", out var fu) && fu == "1",
                        };
                        map[key] = l;
                    }
                    int piece = (int)G("PIECE");
                    while (l.Loops.Count <= piece) l.Loops.Add(new List<ObjectId>());
                    l.Loops[piece].Add(id);
                }
            return map.Values.ToList();
        }

        /// <summary>BPOLY 등으로 직접 그린 편입 경계 폴리선에 지번·면적 정보를 등록 (이미 등록된 선이면 수정)</summary>
        private static void RegisterCalcLine(CadastralSettings s)
        {
            var pid = Acad.PickCurve("등록할 편입 경계선 (닫힌 폴리선) 선택: ");
            if (pid.IsNull) return;
            Lot l;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var c = (Curve)tr.GetObject(pid, OpenMode.ForRead);
                var d = ReadTag(c);
                var ext = c.GeometricExtents;
                l = new Lot
                {
                    Key = d != null && d.TryGetValue("KEY", out var k) ? k : "Q" + DateTime.Now.Ticks.ToString(CultureInfo.InvariantCulture),
                    Part = Math.Round(AreaMath.ToM2(AreaOf(c) ?? 0, s.Scale), s.Decimals),
                    At = new Point3d((ext.MinPoint.X + ext.MaxPoint.X) / 2, (ext.MinPoint.Y + ext.MaxPoint.Y) / 2, 0),
                };
                if (d != null)
                {
                    l.Zone = d.TryGetValue("ZONE", out var z) ? z : ""; l.LotNo = d.TryGetValue("LOT", out var lo) ? lo : l.LotNo;
                    l.Whole = d.TryGetValue("WHOLE", out var w) && double.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out var wv) ? wv : 0;
                }
            }
            string Ask(string label, string cur)
            {
                var kw = Acad.AskKeyword($"\n{label} <{cur}> [입력(I)/도면 문자 선택(T)/그대로(Enter)]: ", new[] { "I", "T", "K" }, "K");
                if (kw == "I") return Acad.GetString(label + " 입력: ", allowSpaces: true)?.Trim() ?? cur;
                if (kw == "T") return PickText($"\n{label} 문자 선택: ")?.Trim() ?? cur;
                return cur;
            }
            l.Zone = Ask("행정 구역", l.Zone);
            l.LotNo = Ask("지번 (필수)", l.LotNo);
            if (string.IsNullOrWhiteSpace(l.LotNo) || l.LotNo == "미상") { Acad.Write("\n지번이 없어 등록하지 않았습니다."); return; }
            l.LotFound = true;
            var kw2 = Acad.AskKeyword($"\n지적 전체 면적 <{l.Whole}> [입력(I)/지적 선택(S)/그대로(Enter)]: ", new[] { "I", "S", "K" }, "K");
            if (kw2 == "I") { var v = Acad.GetDouble("지적 전체 면적(㎡): ", l.Whole, false); if (v != null) l.Whole = v.Value; }
            else if (kw2 == "S")
            {
                var wid = Acad.PickCurve("해당 지적(닫힌 폴리선) 선택: ");
                if (!wid.IsNull) using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                        l.Whole = Math.Round(AreaMath.ToM2(AreaOf(tr.GetObject(wid, OpenMode.ForRead)) ?? 0, s.Scale), s.Decimals);
            }
            if (l.Whole <= 0) l.Whole = l.Part;
            l.Full = Math.Abs(l.Whole - l.Part) < Math.Pow(10, -s.Decimals);
            var aid = Acad.PickCurve("측점을 구할 선형 선택 (엔터 = 0): ");
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (!aid.IsNull)
                {
                    var al = (Curve)tr.GetObject(aid, OpenMode.ForRead);
                    var cp = al.GetClosestPointTo(l.At, false);
                    l.Sta = al.GetDistAtPoint(cp);
                    var tan = al.GetFirstDerivative(al.GetParameterAtPoint(cp)); var rel = l.At - cp;
                    l.Off = (tan.X * rel.Y - tan.Y * rel.X) > 0 ? -rel.Length : rel.Length;
                }
                EnsureQcarApp(tr);
                Acad.EnsureLayer(tr, s.CalcLayer, 4);
                var e = (Entity)tr.GetObject(pid, OpenMode.ForWrite);
                e.XData = CalcXData(l, 0);
                e.Layer = s.CalcLayer;
                tr.Commit();
            }
            Acad.Write($"\n등록: {l.Zone} {l.LotNo} 편입 {l.Part}㎡ / 지적 {l.Whole}㎡");
        }

        private static string PickText(string msg)
        {
            var o = new PromptEntityOptions(msg) { AllowNone = true };
            o.SetRejectMessage("\n문자를 선택하세요.");
            o.AddAllowedClass(typeof(DBText), true);
            o.AddAllowedClass(typeof(MText), true);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status != PromptStatus.OK) return null;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var e = tr.GetObject(r.ObjectId, OpenMode.ForRead);
                return e is DBText t ? t.TextString : e is MText m ? m.Text : null;
            }
        }

        /// <summary>행정 구역 경계(닫힌 폴리선)와 그 안의 구역 문자</summary>
        private static List<(List<(double x, double y)> poly, string name)> Zones(Transaction tr, CadastralSettings s)
        {
            var list = new List<(List<(double x, double y)>, string)>();
            if (string.IsNullOrWhiteSpace(s.ZoneLayers)) return list;
            var r = Acad.Ed.SelectAll(new SelectionFilter(new[] {
                new TypedValue((int)DxfCode.Start, "LWPOLYLINE,POLYLINE"),
                new TypedValue((int)DxfCode.LayerName, string.Join(",", s.ZoneLayers.Split(',').Select(x => x.Trim()))) }));
            if (r.Status != PromptStatus.OK) return list;
            var texts = LotTexts(tr, string.IsNullOrWhiteSpace(s.ZoneTextLayers) ? s.ZoneLayers : s.ZoneTextLayers);
            foreach (var id in r.Value.GetObjectIds())
            {
                var poly = Terrain.TerrainSource.Vertices((Entity)tr.GetObject(id, OpenMode.ForRead), tr, out _, out _).Select(q => (q.X, q.Y)).ToList();
                if (poly.Count < 3) continue;
                var name = texts.Where(x => SectionMath.InPolygon(poly, x.x, x.y)).Select(x => x.t).Where(x => x.Length > 0)
                    .OrderBy(x => x.Count(char.IsDigit)).ThenByDescending(x => x.Length).FirstOrDefault() ?? "";
                list.Add((poly, name));
            }
            // 작은 구역 먼저 (안에 든 구역이 우선)
            return list.OrderBy(z => Math.Abs(Shoelace(z.Item1))).ToList();
        }

        private static double Shoelace(IList<(double x, double y)> p)
        {
            double a = 0; for (int i = 0, j = p.Count - 1; i < p.Count; j = i++) a += p[j].x * p[i].y - p[i].x * p[j].y;
            return a / 2;
        }

        private static Region MakeRegion(Curve c)
        {
            try
            {
                var copy = (Curve)c.Clone();
                if (copy is Polyline pl && !pl.Closed) pl.Closed = true;
                using (var col = new DBObjectCollection { copy })
                {
                    var regs = Region.CreateFromCurves(col);
                    copy.Dispose();
                    if (regs.Count == 0) return null;
                    var r = (Region)regs[0];
                    for (int i = 1; i < regs.Count; i++) regs[i].Dispose();
                    return r;
                }
            }
            catch (Exception) { return null; }
        }

        private static List<(double x, double y, string t)> LotTexts(Transaction tr, string layers)
        {
            var set = new HashSet<string>((layers ?? "").Split(',').Select(t => t.Trim()).Where(t => t.Length > 0), StringComparer.OrdinalIgnoreCase);
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
            var list = new List<(double, double, string)>();
            foreach (ObjectId id in space)
            {
                var o = tr.GetObject(id, OpenMode.ForRead);
                if (!(o is DBText || o is MText)) continue;
                var e = (Entity)o;
                if (set.Count > 0 && !set.Contains(e.Layer)) continue;
                Survey.SiteCommands.TextInfo(o, out var ins, out _, out var t);
                var b = e.Bounds;
                list.Add((b.HasValue ? (b.Value.MinPoint.X + b.Value.MaxPoint.X) / 2 : ins.X, b.HasValue ? (b.Value.MinPoint.Y + b.Value.MaxPoint.Y) / 2 : ins.Y, (t ?? "").Trim()));
            }
            return list;
        }
    }
}

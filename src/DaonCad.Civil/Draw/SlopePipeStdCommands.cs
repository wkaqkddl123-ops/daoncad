using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Alignment;
using DaonCad.Civil.Section;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Draw.SlopePipeStdCommands))]

namespace DaonCad.Civil.Draw
{
    public sealed class SlLineSettings
    {
        [Setting("경사 입력 방식", "경사 설정", Order = -30, Radio = true)]
        public SlopeKind Kind { get; set; } = SlopeKind.OneToS;

        [Setting("기본 경사값 (1:S, %, °)", "경사 설정", Order = -25)]
        public double SlopeValue { get; set; } = 1.5;

        [Setting("실행 중 명령행으로 경사 입력 (엔터 = 기본 경사값)", "경사 설정", Order = -24)]
        public bool AskSlope { get; set; } = true;

        [Setting("경사 입력 설정 (별표 * 의미)", "경사 설정", Order = -23, EnableIf = "AskSlope")]
        public SlopeStarMode StarMode { get; set; } = SlopeStarMode.SlopeDefault;

        [Setting("수평 상태 값 입력은 항상 아래 방향", "경사 설정", Order = -21, Tip = "직교 수평으로 방향점을 지정했을 때. 해제 시 + 값은 위, - 값은 아래")]
        public bool HorizontalDown { get; set; }

        [Setting("수평거리 기준 입력 (해제=수직높이)", "경사 설정", Order = -20)]
        public bool ByHorizontal { get; set; } = true;

        [Setting("기본 거리/높이 (m)", "경사 설정", Order = -20)]
        public double DefaultDist { get; set; } = 5.0;

        [Setting("사각(Skew) 단면 각도 (°)", "축척·사각", Order = -15, Tip = "직각 단면은 90, 사각 횡단면은 교각 입력")]
        public double SkewDeg { get; set; } = 90.0;

        [Setting("사면 경사 입력할 때 사각 입력 받기", "축척·사각", Order = -15, Tip = "% 경사에서는 묻지 않음")]
        public bool AskSkew { get; set; }

        [Setting("수평 축척 (H)", "축척·사각", Order = -15, Options = "1000,500,200,100,1")]
        public double HScale { get; set; } = 1000.0;

        [Setting("수직 축척 (V)", "축척·사각", Order = -15, Options = "1000,500,200,100,1")]
        public double VScale { get; set; } = 1000.0;

        [Setting("경사 문자 함께 표기", "표기", Order = -10)]
        public bool WriteLabel { get; set; } = true;

        [Setting("문자 높이", "표기", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.0;

        [Setting("레이어", "표기", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-그리기-경사선";
    }

    public enum SlMarkTarget
    {
        [Label("두 점 지정")] TwoPoints,
        [Label("선·폴리선 선택")] SelectCurves,
        [Label("평면 두 점 + 각 점 EL")] PlanEl,
    }

    public sealed class SlMarkSettings
    {
        [Setting("실행 방식", "실행 설정", Order = -30, Radio = true)]
        public SlMarkTarget Target { get; set; } = SlMarkTarget.TwoPoints;

        [Setting("경사 표기 형식", "경사 설정", Order = -25, Radio = true)]
        public SlopeKind Kind { get; set; } = SlopeKind.OneToS;

        [Setting("소수 자리", "경사 설정", Order = -20)]
        public int Decimals { get; set; } = 1;

        [Setting("머리말 (예: S=)", "경사 설정", Order = -20)]
        public string Prefix { get; set; } = "";

        [Setting("+/- 부호 표기", "경사 설정", Order = -20)]
        public bool ShowSign { get; set; }

        [Setting("+/- 부호 괄호", "경사 설정", Order = -20, EnableIf = "ShowSign")]
        public bool ParenSign { get; set; }

        [Setting("1 : S 사이 공백 없음", "경사 설정", Order = -20)]
        public bool NoSpace { get; set; } = true;

        [Setting("문자 없이 경사만 조회", "실행 설정", Order = -20)]
        public bool QueryOnly { get; set; }

        [Setting("화살표 기호 함께 그리기", "기호 설정", Order = -15)]
        public bool DrawArrow { get; set; } = true;

        [Setting("직각 삼각형 기호 그리기", "기호 설정", Order = -15)]
        public bool DrawTriangle { get; set; }

        [Setting("삼각형 크기 (문자 높이 배수)", "기호 설정", Order = -15, EnableIf = "DrawTriangle")]
        public double TriangleSize { get; set; } = 2.5;

        [Setting("삼각 기호 변에 숫자 표기 (1·S)", "기호 설정", Order = -15, EnableIf = "DrawTriangle")]
        public bool TriangleLegText { get; set; } = true;

        [Setting("삼각 기호 수직 1 기준 (해제 = 수평 1)", "기호 설정", Order = -15, EnableIf = "DrawTriangle")]
        public bool TriangleVerticalOne { get; set; } = true;

        [Setting("삼각 기호 표기 방향 지정 (선 하나일 때)", "기호 설정", Order = -15, EnableIf = "DrawTriangle", Tip = "해제 시 항상 위쪽에 표기")]
        public bool TriangleAskSide { get; set; }

        [Setting("수평 축척 (H)", "축척·문자", Order = -10, Options = "1000,500,200,100,1")]
        public double HScale { get; set; } = 1000.0;

        [Setting("수직 축척 (V)", "축척·문자", Order = -10, Options = "1000,500,200,100,1")]
        public double VScale { get; set; } = 1000.0;

        [Setting("문자 높이", "축척·문자", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.0;

        [Setting("레이어", "축척·문자", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-그리기-경사문자";
    }

    public sealed class CvCornerSettings
    {
        [Setting("가각 1변 길이 A (m)", "가각 제원", Order = -30)]
        public double LengthA { get; set; } = 3.0;

        [Setting("가각 2변 길이 B (m)", "가각 제원", Order = -30, Tip = "대칭 가각이면 A와 동일하게 입력")]
        public double LengthB { get; set; } = 3.0;

        [Setting("모퉁이 사선(현) 길이 기준", "가각 제원", Order = -25, Tip = "체크 시 입력 길이 A를 도로 모퉁이 대각선 길이로 적용")]
        public bool ByChordLength { get; set; } = true;

        [Setting("원호(Arc) 가각으로 작도", "가각 제원", Order = -20)]
        public bool ArcCorner { get; set; }

        [Setting("원본 교차 선 자동 트림", "작도 옵션", Order = -15)]
        public bool TrimOriginal { get; set; } = true;

        [Setting("도면 축척", "작도 옵션", Order = -10, Options = "1000,500,200,100,1")]
        public double Scale { get; set; } = 1000.0;

        [Setting("가각선 레이어", "작도 옵션", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-그리기-가각";

        [Setting("대화상자 없이 명령으로 실행", "작도 옵션", Order = -10, Tip = "체크 시 창 없이 명령행으로만 작도(설정은 저장값 사용)")]
        public bool NoDialog { get; set; }
    }

    public sealed class CvPipeSettings
    {
        [Setting("관 종류", "배수관 규격", Order = -30, Options = "흄관,VR관,파형강관,PE관")]
        public string PipeKind { get; set; } = "흄관";

        [Setting("관경 D (mm)", "배수관 규격", Order = -25, Options = "300,450,600,800,1000,1200,1500")]
        public double DiameterMm { get; set; } = 1000.0;

        [Setting("관 두께 T (m, 0=표준자동)", "배수관 규격", Order = -25)]
        public double WallThickM { get; set; } = 0.0;

        [Setting("관 진행방향 직각 Offset 작도", "작도 설정", Order = -20, Tip = "해제 시 수직 방향 Copy 작도")]
        public bool OffsetPerp { get; set; } = true;

        [Setting("중심선 및 제원 문자 표기", "작도 설정", Order = -20)]
        public bool WriteLabel { get; set; } = true;

        [Setting("도면 축척", "작도 설정", Order = -10, Options = "1000,500,200,100,1")]
        public double Scale { get; set; } = 1000.0;

        [Setting("문자 높이", "작도 설정", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.8;

        [Setting("배수관 레이어", "작도 설정", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-구조물-배수관";

        [Setting("현재 레이어에 작도 (해제 시 배수관 레이어)", "작도 설정", Order = -10)]
        public bool UseCurrentLayer { get; set; }

        [Setting("관 내부선 선종류 (예: A-DASHD01, 비우면 실선)", "작도 설정", Order = -10)]
        public string InnerLineType { get; set; } = "A-DASHD01";

        [Setting("관 내부선 선축척 (0=기본)", "작도 설정", Order = -10)]
        public double InnerLineScale { get; set; } = 0.0;

        [Setting("하천표준도 제원DB로 관 두께 자동", "배수관 규격", Order = -25)]
        public bool UseStdCatalog { get; set; }

        [Setting("표준도 제원 CSV 경로 (관종,관경mm,두께mm)", "배수관 규격", Order = -25)]
        public string StdCatalogPath { get; set; } = "";
    }

    public sealed class StdBoxSettings
    {
        [Setting("암거 련수 (1~4)", "암거 규격", Order = -30, Options = "1,2,3,4")]
        public int Cells { get; set; } = 1;

        [Setting("내공 폭 B (m)", "암거 규격", Order = -25, Options = "1.5,2.0,2.5,3.0,3.5,4.0")]
        public double B { get; set; } = 2.0;

        [Setting("내공 높이 H (m)", "암거 규격", Order = -25, Options = "1.5,2.0,2.5,3.0,3.5,4.0")]
        public double H { get; set; } = 2.0;

        [Setting("표준 암거(B×H) 규격으로 두께 자동", "암거 규격", Order = -25, Tip = "내공 B×H 카탈로그 1련암거 조회. 벽체·바닥 두께 적용(상부슬래브=벽체 근사)")]
        public bool UseStdCulvert { get; set; }

        [Setting("상부슬래브 두께 T1 (m)", "부재 두께", Order = -20)]
        public double TopSlab { get; set; } = 0.30;

        [Setting("하부슬래브 두께 T2 (m)", "부재 두께", Order = -20)]
        public double BotSlab { get; set; } = 0.35;

        [Setting("외벽 두께 T3 (m)", "부재 두께", Order = -20)]
        public double OuterWall { get; set; } = 0.30;

        [Setting("중간벽 두께 T4 (m)", "부재 두께", Order = -20)]
        public double MidWall { get; set; } = 0.25;

        [Setting("헌치 폭·높이 (m)", "부재 두께", Order = -15)]
        public double Haunch { get; set; } = 0.20;

        [Setting("버림 콘크리트 두께 (m)", "기초·표기", Order = -10)]
        public double LeanThick { get; set; } = 0.10;

        [Setting("치수 및 제원 문자 표기", "기초·표기", Order = -10)]
        public bool DrawDim { get; set; } = true;

        [Setting("도면 축척", "기초·표기", Order = -10, Options = "1000,500,200,100,1")]
        public double Scale { get; set; } = 1000.0;

        [Setting("레이어", "기초·표기", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-구조물-암거";
    }

    public sealed class StdWallSettings
    {
        [Setting("옹벽 형식", "옹벽 규격", Order = -30, Radio = true)]
        public WallKind Kind { get; set; } = WallKind.InvertedT;

        [Setting("옹벽 높이 H (m)", "옹벽 규격", Order = -25, Options = "2.0,3.0,4.0,5.0,6.0,7.0")]
        public double H { get; set; } = 4.0;

        [Setting("표준도 제원 자동 적용", "옹벽 규격", Order = -25, Tip = "해제 시 아래 저판폭·두께 직접 입력값 사용")]
        public bool UseStandard { get; set; } = true;

        [Setting("저판 폭 B (m)", "상세 제원", Order = -20, EnableIf = "!UseStandard")]
        public double BaseWidth { get; set; } = 2.60;

        [Setting("저판 두께 (m)", "상세 제원", Order = -20, EnableIf = "!UseStandard")]
        public double BaseThick { get; set; } = 0.50;

        [Setting("앞굽 폭 (m)", "상세 제원", Order = -20, EnableIf = "!UseStandard")]
        public double ToeWidth { get; set; } = 0.72;

        /// <summary>[좌측 단면]/[우측 단면] 버튼으로 정한다 (마지막 값 저장)</summary>
        public bool FacingRight { get; set; }

        [Setting("상단 소단 및 기초(버림) 콘크리트 표기", "작도 옵션", Order = -15)]
        public bool DrawExtras { get; set; } = true;

        [Setting("기초 콘크리트 두께 (m)", "작도 옵션", Order = -14, EnableIf = "DrawExtras")]
        public double LeanThickM { get; set; } = 0.10;

        [Setting("옹벽 상단 소단 길이 (m, 기준 0.7)", "작도 옵션", Order = -14, EnableIf = "DrawExtras")]
        public double BermWidthM { get; set; } = 0.70;

        [Setting("전면 터파기 상단 선 (기본 1m, 저판이 더 두꺼우면 저판 두께)", "작도 옵션", Order = -13)]
        public bool ExcavLine { get; set; }

        [Setting("그린 후 그룹으로 묶기", "작도 옵션", Order = -12)]
        public bool MakeGroup { get; set; }

        [Setting("현재 레이어에 그리기 (해제 = 아래 레이어)", "작도 옵션", Order = -11)]
        public bool CurrentLayer { get; set; }

        [Setting("도면 축척", "작도 옵션", Order = -10, Options = "1000,500,200,100,1")]
        public double Scale { get; set; } = 1000.0;

        [Setting("레이어", "작도 옵션", Order = -10, Pick = PickKind.Layer, EnableIf = "!CurrentLayer")]
        public string Layer { get; set; } = "DC-구조물-옹벽";
    }

    public sealed class StdMhSettings
    {
        [Setting("맨홀 호수 (1~4호)", "맨홀 규격", Order = -30, Options = "1,2,3,4")]
        public int Grade { get; set; } = 1;

        [Setting("맨홀 전체 높이 H (m, 뚜껑 상단~바닥)", "맨홀 규격", Order = -25)]
        public double Height { get; set; } = 2.50;

        [Setting("맨홀 높이 실행 중 입력", "맨홀 규격", Order = -24)]
        public bool AskHeight { get; set; }

        [Setting("높이 조절 콘크리트 높이 (cm, 0=없음)", "맨홀 규격", Order = -23)]
        public double AdjustConcCm { get; set; }

        [Setting("[단면] 실행 때 평면도 함께 작도", "작도 옵션", Order = -20)]
        public bool IncludePlan { get; set; } = true;

        [Setting("버림 콘크리트 표기", "작도 옵션", Order = -20)]
        public bool DrawLean { get; set; } = true;

        [Setting("기초 잡석 그리기 (0.2m)", "작도 옵션", Order = -19)]
        public bool DrawGravel { get; set; }

        [Setting("연속 그리기 (엔터·ESC까지 삽입점 반복)", "작도 옵션", Order = -18)]
        public bool Continuous { get; set; }

        [Setting("그린 후 그룹으로 묶기", "작도 옵션", Order = -17)]
        public bool MakeGroup { get; set; }

        [Setting("수평 축척 (H)", "축척·레이어", Order = -10, Options = "1000,500,200,100,1")]
        public double HScale { get; set; } = 1000.0;

        [Setting("수직 축척 (V)", "축척·레이어", Order = -10, Options = "1000,500,200,100,1")]
        public double VScale { get; set; } = 1000.0;

        [Setting("레이어", "축척·레이어", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-구조물-맨홀";
    }

    public sealed class CvLeanSettings
    {
        [Setting("버림 콘크리트 두께 T (m)", "버림 제원", Order = -25)]
        public double ThickM { get; set; } = 0.10;

        [Setting("좌·우 여유폭 B (m)", "버림 제원", Order = -25)]
        public double MarginM { get; set; } = 0.10;

        [Setting("단면 해치(ANSI31) 채우기", "작도 설정", Order = -15)]
        public bool DrawHatch { get; set; } = true;

        [Setting("도면 축척", "작도 설정", Order = -10, Options = "1000,500,200,100,1")]
        public double Scale { get; set; } = 1000.0;

        [Setting("레이어", "작도 설정", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "CS-CONC-LEAN";
    }

    public enum GridMode
    {
        [Label("영역 지정 (두 모서리)")] Area,
        [Label("객체 선택 (닫힌 폴리선 안, ㄷ자 지원)")] Object,
        [Label("회전된 좌표 (경계 + 기준점 좌표 + 북쪽 방향)")] Rotated,
    }

    public sealed class CvGridSettings
    {
        [Setting("가로(E/X) 격자 간격 (m)", "격자 설정", Order = -30, Options = "10,20,50,100,200,500")]
        public double StepX { get; set; } = 50.0;

        [Setting("세로(N/Y) 격자 간격 (m)", "격자 설정", Order = -30, Options = "10,20,50,100,200,500")]
        public double StepY { get; set; } = 50.0;

        [Setting("Grid 작성 방식", "격자 설정", Order = -32, Radio = true)]
        public GridMode Mode { get; set; } = GridMode.Area;

        [Setting("Grid 선 그리기", "격자 설정", Order = -21)]
        public bool DrawLines { get; set; } = true;

        [Setting("십자(+) 마크만 표시 (해제=전체 실선)", "격자 설정", Order = -20, EnableIf = "DrawLines")]
        public bool CrossOnly { get; set; }

        [Setting("Grid 간격 단위로 좌표 맞춤 (영역 지정)", "격자 설정", Order = -19)]
        public bool SnapToStep { get; set; } = true;

        [Setting("그린 후 맨 뒤로 보내기", "격자 설정", Order = -18)]
        public bool SendToBack { get; set; } = true;

        [Setting("좌표 문자 표기", "문자 표기", Order = -17)]
        public bool DrawText { get; set; } = true;

        [Setting("외곽+내부 교차점에도 표기 (해제 = 외곽만, 영역 지정)", "문자 표기", Order = -16, EnableIf = "DrawText")]
        public bool LabelInside { get; set; }

        [Setting("측량 좌표 표기 (X=북N, Y=동E)", "문자 표기", Order = -15)]
        public bool SurveyXY { get; set; } = true;

        [Setting("천 단위 쉼표(,) 표기", "문자 표기", Order = -15)]
        public bool UseComma { get; set; }

        [Setting("좌표 소수 자리", "문자 표기", Order = -14)]
        public int Decimals { get; set; }

        [Setting("시작 좌표 사용자 지정 (왼쪽 위 첫 눈금 = 아래 값, 영역 지정)", "문자 표기", Order = -13)]
        public bool CustomStart { get; set; }

        [Setting("시작 좌표 (X,Y = 수학 좌표 순서)", "문자 표기", Order = -13, EnableIf = "CustomStart")]
        public string StartXY { get; set; } = "0,0";

        [Setting("문자 높이", "문자 표기", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.5;

        [Setting("격자 레이어", "문자 표기", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-그리기-그리드";
    }

    public sealed class CvBoreSettings
    {
        [Setting("시추공 번호/명칭", "시추공 정보", Order = -30)]
        public string HoleName { get; set; } = "BH-1";

        [Setting("공구 지반고 EL (m)", "시추공 정보", Order = -30)]
        public double GroundEl { get; set; } = 25.0;

        [Setting("지하수위 GL(-m, 0=없음)", "시추공 정보", Order = -25)]
        public double WaterDepth { get; set; } = 2.5;

        [Setting("지층 데이터 (지층명:심도m:N치;...)", "지층 구성", Order = -20, Tip = "예: 매립층:1.5:8/30;풍화토:4.5:22/30;풍화암:8.0:50/15;연암:12.0:50/5")]
        public string StrataSpec { get; set; } = "매립층:1.5:8/30;풍화토:4.5:22/30;풍화암:8.0:50/15;연암:12.0:50/5";

        [Setting("측점 (비우면 생략)", "시추공 정보", Order = -24)]
        public string StationText { get; set; } = "";

        [Setting("삽입점을 기준 EL에 맞춤 (종단 삽입)", "축척·표기", Order = -17)]
        public bool UseRefEl { get; set; }

        [Setting("삽입점의 EL (m)", "축척·표기", Order = -17, EnableIf = "UseRefEl")]
        public double RefEl { get; set; }

        [Setting("해치 비율", "축척·표기", Order = -16, Options = "0.2,0.4,0.6,1.0")]
        public double HatchScale { get; set; } = 0.4;

        [Setting("주상도 기둥 폭 (m)", "축척·표기", Order = -15)]
        public double ColumnWidth { get; set; } = 1.2;

        [Setting("수직 축척 (V)", "축척·표기", Order = -10, Options = "1000,500,200,100,1")]
        public double VScale { get; set; } = 200.0;

        [Setting("수평 축척 (H)", "축척·표기", Order = -10, Options = "1000,500,200,100,1")]
        public double HScale { get; set; } = 1000.0;

        [Setting("문자 높이", "축척·표기", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.8;

        [Setting("레이어", "축척·표기", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-그리기-주상도";
    }

    public sealed class StWallDevSettings
    {
        [Setting("옹벽 구간 데이터 (측점:기초EL:상단EL;...)", "전개도 데이터", Order = -30, Tip = "예: 0:10.0:13.0;20:10.0:14.5;40:11.0:15.0;60:11.0:13.5")]
        public string DataSpec { get; set; } = "0:10.0:13.0;20:10.0:14.5;40:11.0:15.0;60:11.0:13.5";

        [Setting("신축 이음부 끊기", "전개도 설정", Order = -21)]
        public bool JointCut { get; set; } = true;

        [Setting("구간 등분 방식 (해제 = 측점 간격 배수 위치)", "전개도 설정", Order = -21, EnableIf = "JointCut", Tip = "등분 방식: 구간 연장이 기준보다 길면 그 구간을 등분")]
        public bool EqualDivide { get; set; } = true;

        [Setting("이음 연장 소수 자리 맞춤 (-1 = 안 함)", "전개도 설정", Order = -21, EnableIf = "JointCut")]
        public int JointDecimals { get; set; } = -1;

        [Setting("신축이음 최대 간격 (m)", "전개도 설정", Order = -20, EnableIf = "JointCut")]
        public double JointInterval { get; set; } = 20.0;

        [Setting("구간 및 전체 연장 치수 표기", "전개도 표기", Order = -18)]
        public bool LengthDim { get; set; } = true;

        [Setting("구간별 높이 치수 표기", "전개도 표기", Order = -18)]
        public bool HeightDim { get; set; } = true;

        [Setting("신축 이음부 상·하단 EL 표기", "전개도 표기", Order = -17)]
        public bool JointEl { get; set; }

        [Setting("기초 콘크리트 표기", "전개도 표기", Order = -16)]
        public bool FoundConc { get; set; }

        [Setting("기초 콘크리트 높이 (m)", "전개도 표기", Order = -16, EnableIf = "FoundConc")]
        public double FoundConcH { get; set; } = 0.10;

        [Setting("구간 옹벽 높이 0.5m 단위 올림", "전개도 설정", Order = -20)]
        public bool RoundHalfMeter { get; set; }

        [Setting("저판 두께 표시 (m)", "전개도 설정", Order = -20)]
        public double BaseThick { get; set; } = 0.50;

        [Setting("하단 측점·높이 집계표 작도", "축척·표기", Order = -15)]
        public bool DrawTable { get; set; } = true;

        [Setting("수평 축척 (H)", "축척·표기", Order = -10, Options = "1000,500,200,100,1")]
        public double HScale { get; set; } = 1000.0;

        [Setting("수직 축척 (V)", "축척·표기", Order = -10, Options = "1000,500,200,100,1")]
        public double VScale { get; set; } = 200.0;

        [Setting("문자 높이", "축척·표기", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.0;

        [Setting("레이어", "축척·표기", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-구조물-옹벽전개도";
    }

    public sealed class StRevDevSettings
    {
        [Setting("호안 구간 데이터 (측점:하상EL:상단EL:경사N[:곡선R:중심~호안머리];...)", "호안 데이터", Order = -30, Tip = "예: 0:10.0:13.0:1.5;20:10.2:13.5:1.5:150:12;40:10.5:14.0:1.5:150:12  (R + = 호안이 곡선 바깥, − = 안쪽, BC~EC 구간에 같은 값)")]
        public string DataSpec { get; set; } = "0:10.0:13.0:1.5;20:10.2:13.5:1.5;40:10.5:14.0:1.5;60:10.5:13.8:1.5";

        [Setting("기초 콘크리트 깊이 (m)", "호안 설정", Order = -20)]
        public double FdnDepth { get; set; } = 1.0;

        [Setting("하단 호안 수량표 작도", "축척·표기", Order = -15)]
        public bool DrawTable { get; set; } = true;

        [Setting("수평 축척 (H)", "축척·표기", Order = -10, Options = "1000,500,200,100,1")]
        public double HScale { get; set; } = 1000.0;

        [Setting("수직 축척 (V)", "축척·표기", Order = -10, Options = "1000,500,200,100,1")]
        public double VScale { get; set; } = 200.0;

        [Setting("문자 높이", "축척·표기", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.0;

        [Setting("레이어", "축척·표기", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-구조물-호안전개도";
    }

    public sealed class SlAspectSettings
    {
        [Setting("흐름 화살표 길이 (m)", "분석·표기", Order = -25)]
        public double ArrowLength { get; set; } = 2.0;

        [Setting("삼각형 해치 채우기", "분석·표기", Order = -20)]
        public bool FillHatch { get; set; }

        [Setting("8방위 면적·비율 집계표 출력", "분석·표기", Order = -15)]
        public bool DrawTable { get; set; } = true;

        [Setting("평지로 볼 최대 경사 (°)", "분석·표기", Order = -14, Tip = "이 값 이하의 삼각형은 방위 없이 '평지'로 집계합니다. 0 = 사용 안 함")]
        public double FlatDeg { get; set; } = 1.0;

        [Setting("삼각형 경계선 그리기", "분석·표기", Order = -13)]
        public bool DrawEdges { get; set; }

        [Setting("문자 높이", "분석·표기", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.2;

        [Setting("분석 레이어 접두어", "분석·표기", Order = -10, Pick = PickKind.Layer)]
        public string LayerPrefix { get; set; } = "DC-사면방위";
    }

    public sealed class StTempDevSettings
    {
        [Setting("가시설 구간 데이터 (측점:지반EL:굴착EL;...)", "가시설 데이터", Order = -30, Tip = "예: 0:25.0:19.0;20:25.2:18.5;40:24.8:18.5;60:24.5:19.5")]
        public string DataSpec { get; set; } = "0:25.0:19.0;20:25.2:18.5;40:24.8:18.5;60:24.5:19.5";

        [Setting("엄지말뚝(H-Pile) 간격 (m)", "가시설 제원", Order = -25, Options = "1.5,1.8,2.0,2.5")]
        public double PileInterval { get; set; } = 2.0;

        [Setting("버팀보/띠장(Strut/Wale) 수직 간격 (m)", "가시설 제원", Order = -25, Options = "2.0,2.5,3.0")]
        public double StrutInterval { get; set; } = 2.5;

        [Setting("근입 깊이 (m)", "가시설 제원", Order = -20)]
        public double EmbedDepth { get; set; } = 1.5;

        [Setting("하단 측점·굴착심도 표 작도", "축척·표기", Order = -15)]
        public bool DrawTable { get; set; } = true;

        [Setting("수평 축척 (H)", "축척·표기", Order = -10, Options = "1000,500,200,100,1")]
        public double HScale { get; set; } = 1000.0;

        [Setting("수직 축척 (V)", "축척·표기", Order = -10, Options = "1000,500,200,100,1")]
        public double VScale { get; set; } = 200.0;

        [Setting("문자 높이", "축척·표기", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.0;

        [Setting("레이어", "축척·표기", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-구조물-가시설전개도";
    }

    public sealed class StMsWallSettings
    {
        [Setting("보강토옹벽 데이터 (측점:기초EL:상단EL;...)", "보강토 데이터", Order = -30, Tip = "예: 0:12.0:15.2;20:12.0:16.8;40:12.6:17.2;60:13.0:15.8")]
        public string DataSpec { get; set; } = "0:12.0:15.2;20:12.0:16.8;40:12.6:17.2;60:13.0:15.8";

        [Setting("블록 1단 높이 (m)", "보강토 제원", Order = -25, Options = "0.15,0.20,0.25,0.50")]
        public double BlockHeight { get; set; } = 0.20;

        [Setting("최소 근입 깊이 (m)", "보강토 제원", Order = -25)]
        public double EmbedDepth { get; set; } = 0.60;

        [Setting("패널 분할 최대 간격 (m)", "보강토 제원", Order = -20)]
        public double MaxPanelSpan { get; set; } = 10.0;

        [Setting("노출/근입/전체 면적 물량표 작도", "축척·표기", Order = -15)]
        public bool DrawTable { get; set; } = true;

        [Setting("수평 축척 (H)", "축척·표기", Order = -10, Options = "1000,500,200,100,1")]
        public double HScale { get; set; } = 1000.0;

        [Setting("수직 축척 (V)", "축척·표기", Order = -10, Options = "1000,500,200,100,1")]
        public double VScale { get; set; } = 200.0;

        [Setting("문자 높이", "축척·표기", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.0;

        [Setting("레이어", "축척·표기", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-구조물-보강토전개도";
    }

    public sealed class CvPipeNetSettings
    {
        [Setting("맨홀 번호 접두어", "맨홀·관로 설정", Order = -30)]
        public string MhPrefix { get; set; } = "MH-";

        [Setting("대화상자 없이 명령으로 실행", "맨홀·관로 설정", Order = -30, Tip = "체크 시 창 없이 명령행으로만 작도")]
        public bool NoDialog { get; set; }

        [Setting("맨홀 시작 번호", "맨홀·관로 설정", Order = -30)]
        public int StartNo { get; set; } = 1;

        [Setting("맨홀 심볼 반지름 (m)", "맨홀·관로 설정", Order = -25)]
        public double MhRadius { get; set; } = 1.2;

        [Setting("관종 기호", "관로 제원", Order = -20, Options = "THP,PE,HP,VR,PVC,DCIP")]
        public string PipeKind { get; set; } = "THP";

        [Setting("관경 D (mm)", "관로 제원", Order = -20, Options = "200,250,300,400,450,500,600,800,1000")]
        public double DiaMm { get; set; } = 300.0;

        [Setting("기본 경사 i (%)", "관로 제원", Order = -15)]
        public double SlopePct { get; set; } = 1.0;

        [Setting("맨홀·관로 조서 표 작도", "축척·표기", Order = -15)]
        public bool DrawTable { get; set; } = true;

        [Setting("도면 축척", "축척·표기", Order = -10, Options = "1000,500,200,100,1")]
        public double Scale { get; set; } = 1000.0;

        [Setting("문자 높이", "축척·표기", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.0;

        [Setting("레이어", "축척·표기", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-배수-관로평면";
    }

    public sealed class CvDrainSettings
    {
        [Setting("배수설비 번호 접두어", "배수설비 설정", Order = -30)]
        public string Prefix { get; set; } = "DP-";

        [Setting("시작 번호", "배수설비 설정", Order = -30)]
        public int StartNo { get; set; } = 1;

        [Setting("받이 종류", "배수설비 설정", Order = -25, Options = "오수받이,우수받이,집수정")]
        public string TrapType { get; set; } = "오수받이";

        [Setting("연결관 관경 D (mm)", "배수설비 설정", Order = -20, Options = "100,150,200,250,300")]
        public double DiaMm { get; set; } = 150.0;

        [Setting("배수설비 집계표 도면 작도", "축척·표기", Order = -15)]
        public bool DrawTable { get; set; } = true;

        [Setting("도면 축척", "축척·표기", Order = -10, Options = "1000,500,200,100,1")]
        public double Scale { get; set; } = 1000.0;

        [Setting("문자 높이", "축척·표기", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.9;

        [Setting("레이어", "축척·표기", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-배수-배수설비";
    }

    /// <summary>
    /// 토목 › 그리기 일반·구조물·전개도·지형분석 13개 명령:
    /// SLLINE, SLMARK, CVCORNER, CVPIPE, STDBOX, STDWALL, STDMH, CVLEAN, CVGRID, CVBORE, STWALLDEV, STREVDEV, SLASPECT.
    /// </summary>
    public sealed class SlopePipeStdCommands
    {
        // ── 1. SLLINE (경사선 그리기) ─────────────────────────

        private static bool ValidSlLine(SlLineSettings s) =>
            s.DefaultDist > 0 && s.HScale > 0 && s.VScale > 0 && s.TextHeight > 0 &&
            Math.Abs(s.SlopeValue) > 0 && Math.Abs(s.SkewDeg) >= 5 && Math.Abs(s.SkewDeg) <= 175 &&
            !(s.Kind == SlopeKind.Degree && Math.Abs(s.SlopeValue) >= 90) &&
            !double.IsNaN(s.SlopeValue) && !double.IsInfinity(s.SlopeValue) &&
            !double.IsNaN(s.DefaultDist) && !double.IsInfinity(s.DefaultDist) &&
            !double.IsNaN(s.HScale) && !double.IsInfinity(s.HScale) &&
            !double.IsNaN(s.VScale) && !double.IsInfinity(s.VScale) &&
            !double.IsNaN(s.TextHeight) && !double.IsInfinity(s.TextHeight) &&
            !double.IsNaN(s.SkewDeg) && !double.IsInfinity(s.SkewDeg);

        [CommandMethod("DAONCAD", "SLLINE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawSlopeLine()
        {
            const string code = "SLLINE";
            var s = SettingsStore.Load<SlLineSettings>(code);
            if (SettingsDialog.Show(code, "경사선 그리기",
                    "기준점에서 비율(1:S, S:1), 백분율(%), 각도(°) 및 수평거리/수직높이/다음점으로 경사선을 작도합니다.", s,
                    new[] { new DialogAction("go", "경사선 그리기") }) == null) return;
            if (!ValidSlLine(s))
            { Acad.Write("\n경사값, 거리, H/V 축척과 사각(5~175°)을 확인하세요."); return; }

            // ① 시작점 지정 또는 [축척 변경(C)/축척 기본값(D)/설정 변경(S)]
            Point3d? p1 = null;
            while (p1 == null)
            {
                var po = new PromptPointOptions(
                    $"\n경사선 시작점 지정 또는 [축척 변경(C)/축척 기본값(D)/설정 변경(S)] <H={s.HScale:0.###} V={s.VScale:0.###}, {DrawMath.SlopeValueText(s.Kind, s.SlopeValue)}>: ");
                po.Keywords.Add("C", "C", "축척 변경(C)");
                po.Keywords.Add("D", "D", "축척 기본값(D)");
                po.Keywords.Add("S", "S", "설정 변경(S)");
                po.AppendKeywordsToMessage = false;
                var pr = Acad.Ed.GetPoint(po);
                if (pr.Status == PromptStatus.OK) { p1 = pr.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem); break; }
                if (pr.Status != PromptStatus.Keyword) return;
                switch (pr.StringResult)
                {
                    case "C":
                        var h = Acad.GetDouble("수평 축척 (H): ", s.HScale, false);
                        if (h == null) return;
                        var v = Acad.GetDouble("수직 축척 (V): ", s.VScale, false);
                        if (v == null) return;
                        if (!(h.Value > 0) || !(v.Value > 0)) { Acad.Write("\n축척은 0보다 커야 합니다."); break; }
                        s.HScale = h.Value; s.VScale = v.Value;
                        SettingsStore.Save(code, s);
                        break;
                    case "D":
                        s.HScale = 1000; s.VScale = 1000;
                        SettingsStore.Save(code, s);
                        Acad.Write("\n축척을 수평 1000, 수직 1000으로 설정했습니다.");
                        break;
                    case "S":
                        if (SettingsDialog.Show(code, "경사선 그리기 — 설정 변경", "설정을 바꾼 뒤 시작점 지정으로 돌아갑니다.", s,
                                new[] { new DialogAction("go", "적용") }) == null)
                            s = SettingsStore.Load<SlLineSettings>(code);
                        if (!ValidSlLine(s)) { Acad.Write("\n경사값, 거리, H/V 축척과 사각(5~175°)을 확인하세요."); return; }
                        break;
                }
            }

            // ② 다음점 방향 지정
            var direction = Acad.Ed.GetPoint(new PromptPointOptions("\n경사선 방향점 지정 (엔터 = 우측 하향 기본 거리 적용): ")
            { AllowNone = true, UseBasePoint = true, BasePoint = p1.Value });
            if (direction.Status == PromptStatus.Cancel) return;
            Point3d? p2 = direction.Status == PromptStatus.OK
                ? direction.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem) : (Point3d?)null;
            double signX = 1;
            double distM = s.DefaultDist;
            if (p2 != null)
            {
                signX = p2.Value.X >= p1.Value.X ? 1 : -1;
                double uH = 1000.0 / (s.HScale <= 0 ? 1000 : s.HScale);
                double uV = 1000.0 / (s.VScale <= 0 ? 1000 : s.VScale);
                double d = s.ByHorizontal ? Math.Abs(p2.Value.X - p1.Value.X) / uH : Math.Abs(p2.Value.Y - p1.Value.Y) / uV;
                if (d > 1e-4) distM = d;
            }

            // ③ 경사 입력 (별표 * 로 %↔사면 전환, 엔터 = 현재 기본값)
            if (s.AskSlope)
            {
                while (true)
                {
                    var txt = Acad.GetString($"{DrawMath.SlopeInputPrompt(s.StarMode)} <{DrawMath.SlopeValueText(s.Kind, s.SlopeValue)}>: ");
                    if (txt == null) return;
                    if (txt.Trim().Length == 0) break;
                    if (DrawMath.TryParseSlopeInput(txt, s.StarMode, out var k, out var val))
                    {
                        s.Kind = k; s.SlopeValue = val;
                        SettingsStore.Save(code, s);
                        break;
                    }
                    Acad.Write("\n경사를 읽지 못했습니다. 예: 1.5 / 2* / 1:1.5 / 2% (입력 설정에 맞게)");
                }
            }

            // ④ 사각 입력 (사면 경사일 때만)
            if (s.AskSkew && s.Kind != SlopeKind.Percent)
            {
                var sk = Acad.GetDouble("사각 입력 (직각 = 90°): ", s.SkewDeg, false);
                if (sk == null) return;
                if (sk.Value < 5 || sk.Value > 175) { Acad.Write("\n사각은 5~175° 범위로 입력하세요."); return; }
                s.SkewDeg = sk.Value;
                SettingsStore.Save(code, s);
            }

            // 방향점이 아래쪽이면 부호와 무관하게 하향, 위쪽이면 값의 부호대로, 수평이면 설정에 따름.
            int signY = p2 != null ? DrawMath.SlopeSignY(p2.Value.Y - p1.Value.Y, s.SlopeValue, s.HorizontalDown) : -1;
            var (dx, dy) = DrawMath.SlopeDelta(s.Kind, s.SlopeValue, distM, s.ByHorizontal, (int)signX, signY, s.HScale, s.VScale, s.SkewDeg);
            var endPt = new Point3d(p1.Value.X + dx, p1.Value.Y + dy, 0);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 3);
                Acad.AddLine(tr, p1.Value, endPt, s.Layer);

                if (s.WriteLabel)
                {
                    string lbl = DrawMath.FormatSlope(p1.Value.X, p1.Value.Y, endPt.X, endPt.Y, s.Kind, 1, "", false, false, true, s.HScale, s.VScale);
                    var mid = new Point3d((p1.Value.X + endPt.X) * 0.5, (p1.Value.Y + endPt.Y) * 0.5, 0);
                    double ang = AlignDraw.Readable(Math.Atan2(dy, dx));
                    Acad.AddText(tr, mid, s.TextHeight, lbl, s.Layer, ang, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n경사선 작성 완료 (ΔX={dx:F2}, ΔY={dy:F2}).");
        }

        // ── 2. SLMARK (경사 표시) ─────────────────────────────

        [CommandMethod("DAONCAD", "SLMARK", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void MarkSlope()
        {
            const string code = "SLMARK";
            var s = SettingsStore.Load<SlMarkSettings>(code);
            if (SettingsDialog.Show(code, "경사 표시",
                    "두 점(연속) 또는 선·폴리선, 평면 두 점 + 각 점 EL로 경사(1:S, S:1, %, 각도)를 조회하거나 화살표·삼각 기호와 함께 표기합니다.", s,
                    new[] { new DialogAction("go", "경사 표시") }) == null) return;
            if (!(s.HScale > 0) || !(s.VScale > 0) || !(s.TextHeight > 0) ||
                !(s.TriangleSize > 0) || s.Decimals < 0 || s.Decimals > 12 ||
                double.IsNaN(s.HScale) || double.IsInfinity(s.HScale) ||
                double.IsNaN(s.VScale) || double.IsInfinity(s.VScale) ||
                double.IsNaN(s.TextHeight) || double.IsInfinity(s.TextHeight) ||
                double.IsNaN(s.TriangleSize) || double.IsInfinity(s.TriangleSize))
            { Acad.Write("\n축척, 문자·삼각형 크기와 소수 자리(0~12)를 확인하세요."); return; }

            if (s.Target == SlMarkTarget.PlanEl) { RunPlanElSlope(code, s); return; }

            var segments = new List<(Point3d a, Point3d b)>();
            if (s.Target == SlMarkTarget.SelectCurves)
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n경사를 표기할 선·폴리선 선택 (엔터 = 두 점 지정): " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE") }));
                if (r.Status == PromptStatus.Cancel) return;
                if (r.Status == PromptStatus.OK)
                {
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    {
                        foreach (var id in r.Value.GetObjectIds())
                        {
                            if (tr.GetObject(id, OpenMode.ForRead) is Curve c)
                            {
                                var v = AlignDraw.Vertices(c);
                                for (int i = 0; i + 1 < v.Count; i++)
                                    segments.Add((new Point3d(v[i].X, v[i].Y, 0), new Point3d(v[i + 1].X, v[i + 1].Y, 0)));
                            }
                        }
                    }
                }
            }

            int total = 0;
            if (segments.Count > 0)
            {
                // 선 선택: 선이 하나일 때만 삼각 기호 표기 방향 점을 받는다.
                bool? side = null;
                if (s.DrawTriangle && s.TriangleAskSide && !s.QueryOnly && segments.Count == 1)
                    side = AskTriangleSide(segments[0].a, segments[0].b);
                total += WriteSlopeMarks(s, segments, side);
            }
            else
            {
                // 두 점 지정: 엔터·ESC 전까지 연속 표기
                while (true)
                {
                    var p1 = Acad.GetPoint("경사 시작점 지정 (종료 = 엔터): ");
                    if (p1 == null) break;
                    var p2 = Acad.GetPoint("경사 끝점 지정: ", p1.Value);
                    if (p2 == null) break;
                    bool? side = null;
                    if (s.DrawTriangle && s.TriangleAskSide && !s.QueryOnly)
                    {
                        side = AskTriangleSide(p1.Value, p2.Value);
                        if (side == null) break;
                    }
                    total += WriteSlopeMarks(s, new List<(Point3d a, Point3d b)> { (p1.Value, p2.Value) }, side);
                }
            }
            Acad.Write(s.QueryOnly ? $"\n경사 {total}개소 조회 완료." : $"\n경사 표시 {total}개소 작성 완료.");
        }

        /// <summary>삼각 기호 표기 방향 점 → 선 위쪽이면 true. 취소 시 null.</summary>
        private static bool? AskTriangleSide(Point3d a, Point3d b)
        {
            var p = Acad.GetPoint("삼각 기호 표기 방향 점 지정 (선 위/아래): ", new Point3d((a.X + b.X) * 0.5, (a.Y + b.Y) * 0.5, 0));
            if (p == null) return null;
            double dx = b.X - a.X;
            if (Math.Abs(dx) < 1e-9) return true;
            double yOnLine = a.Y + (p.Value.X - a.X) * (b.Y - a.Y) / dx;
            return p.Value.Y >= yOnLine;
        }

        /// <summary>구간마다 경사 문자·화살표·삼각 기호를 표기(또는 조회만)하고 처리한 개수를 돌려준다.</summary>
        private static int WriteSlopeMarks(SlMarkSettings s, List<(Point3d a, Point3d b)> segments, bool? triangleAbove)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (!s.QueryOnly)
                {
                    Acad.UseTextStyle(tr, null);
                    Acad.EnsureLayer(tr, s.Layer, 2);
                }

                int written = 0;
                foreach (var (a, b) in segments)
                {
                    double dx = b.X - a.X, dy = b.Y - a.Y, len = Math.Sqrt(dx * dx + dy * dy);
                    if (len < 1e-6) continue;
                    string txt = DrawMath.FormatSlope(a.X, a.Y, b.X, b.Y, s.Kind, s.Decimals, s.Prefix, s.ShowSign, s.ParenSign, s.NoSpace, s.HScale, s.VScale);
                    if (s.QueryOnly)
                    {
                        Acad.Write("\n경사 " + txt);
                        written++;
                        continue;
                    }
                    double ang = AlignDraw.Readable(Math.Atan2(dy, dx));
                    var mid = new Point3d((a.X + b.X) * 0.5, (a.Y + b.Y) * 0.5, 0);
                    double nx = -dy / len, ny = dx / len;
                    if (ny < 0) { nx = -nx; ny = -ny; }

                    var txtPos = new Point3d(mid.X + nx * s.TextHeight * 0.6, mid.Y + ny * s.TextHeight * 0.6, 0);
                    Acad.AddText(tr, txtPos, s.TextHeight, txt, s.Layer, ang, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);

                    if (s.DrawArrow)
                    {
                        double al = Math.Min(len * 0.45, s.TextHeight * 3.5);
                        double ux = dx / len, uy = dy / len;
                        var pStart = new Point3d(mid.X - ux * al * 0.5 - nx * s.TextHeight * 0.3, mid.Y - uy * al * 0.5 - ny * s.TextHeight * 0.3, 0);
                        var pEnd = new Point3d(mid.X + ux * al * 0.5 - nx * s.TextHeight * 0.3, mid.Y + uy * al * 0.5 - ny * s.TextHeight * 0.3, 0);
                        Acad.AddLine(tr, pStart, pEnd, s.Layer);
                        double ah = s.TextHeight * 0.45;
                        Acad.AddLine(tr, pEnd, new Point3d(pEnd.X - ux * ah + nx * ah * 0.4, pEnd.Y - uy * ah + ny * ah * 0.4, 0), s.Layer);
                        Acad.AddLine(tr, pEnd, new Point3d(pEnd.X - ux * ah - nx * ah * 0.4, pEnd.Y - uy * ah - ny * ah * 0.4, 0), s.Layer);
                    }

                    if (s.DrawTriangle)
                    {
                        var (corner, pH, pV) = DrawMath.SlopeTriangle((a.X, a.Y), (b.X, b.Y), s.TextHeight * s.TriangleSize, triangleAbove ?? true);
                        Acad.AddPolyline(tr, new[]
                        {
                            new Point2d(pH.x, pH.y), new Point2d(corner.x, corner.y), new Point2d(pV.x, pV.y), new Point2d(pH.x, pH.y)
                        }, s.Layer);

                        if (s.TriangleLegText)
                        {
                            var an = DrawMath.AnalyzeSlope(a.X, a.Y, b.X, b.Y, s.HScale, s.VScale);
                            var (hText, vText) = DrawMath.TriangleLegTexts(an.dH, an.dV, s.TriangleVerticalOne, s.Decimals);
                            double th = s.TextHeight * 0.7;
                            // 수직 변 = pH–corner (같은 X), 수평 변 = corner–pV (같은 Y). 숫자는 삼각형 바깥쪽에 쓴다.
                            if (vText.Length > 0)
                            {
                                double outX = Math.Sign(corner.x - pV.x); if (outX == 0) outX = 1;
                                Acad.AddText(tr, new Point3d(corner.x + outX * th * 0.4, (pH.y + corner.y) * 0.5, 0), th, vText, s.Layer, 0,
                                    outX > 0 ? TextHorizontalMode.TextLeft : TextHorizontalMode.TextRight, TextVerticalMode.TextVerticalMid);
                            }
                            if (hText.Length > 0)
                            {
                                double outY = Math.Sign(corner.y - pH.y); if (outY == 0) outY = 1;
                                Acad.AddText(tr, new Point3d((corner.x + pV.x) * 0.5, corner.y + outY * th * 0.3, 0), th, hText, s.Layer, 0,
                                    TextHorizontalMode.TextCenter, outY > 0 ? TextVerticalMode.TextBottom : TextVerticalMode.TextTop);
                            }
                        }
                    }
                    written++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                return written;
            }
        }

        /// <summary>
        /// SLMARK 평면 모드(평면 두 점): 평면 두 점과 각 점 EL로 경사를 조회·표기한다.
        /// 첫 점 단계에서 S = P1·P2를 지나는 선을 선택해 선상 거리로 계산. 엔터·ESC 전까지 연속.
        /// </summary>
        private static void RunPlanElSlope(string code, SlMarkSettings s)
        {
            int written = 0;
            var ucs = Acad.Ed.CurrentUserCoordinateSystem;
            while (true)
            {
                // ① 첫번째 점 지정 또는 [선 선택(S)]
                var o1 = new PromptPointOptions("\n첫번째 점 지정 또는 [선 선택(S)] <종료>: ") { AllowNone = true };
                o1.Keywords.Add("S", "S", "선 선택(S)");
                o1.AppendKeywordsToMessage = false;
                var r1 = Acad.Ed.GetPoint(o1);
                ObjectId guideId = ObjectId.Null;
                if (r1.Status == PromptStatus.Keyword)
                {
                    guideId = Acad.PickCurve("P1·P2를 지나는 선 선택: ");
                    if (guideId.IsNull) break;
                    r1 = Acad.Ed.GetPoint(new PromptPointOptions("\n첫번째 점 지정: ") { AllowNone = true });
                }
                if (r1.Status != PromptStatus.OK) break;
                var p1 = r1.Value.TransformBy(ucs);

                // ② 첫번째 점 EL
                var el1 = AskPointEl("첫번째 점", p1.Z);
                if (el1 == null) break;

                // ③ 두번째 점
                var p2 = Acad.GetPoint("두번째 점 지정: ", p1);
                if (p2 == null) break;

                // ④ 두번째 점 EL
                var el2 = AskPointEl("두번째 점", p2.Value.Z);
                if (el2 == null) break;

                double drawDist;
                if (!guideId.IsNull)
                {
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    {
                        var c = (Curve)tr.GetObject(guideId, OpenMode.ForRead);
                        double d1 = c.GetDistAtPoint(c.GetClosestPointTo(p1, false));
                        double d2 = c.GetDistAtPoint(c.GetClosestPointTo(p2.Value, false));
                        drawDist = Math.Abs(d2 - d1);
                    }
                }
                else
                {
                    double ddx = p2.Value.X - p1.X, ddy = p2.Value.Y - p1.Y;
                    drawDist = Math.Sqrt(ddx * ddx + ddy * ddy);
                }
                double distM = drawDist * (s.HScale <= 0 ? 1000 : s.HScale) / 1000.0;
                if (distM < 1e-6) { Acad.Write("\n두 점의 수평 거리가 0입니다. 다시 지정하세요."); continue; }

                string txt = DrawMath.FormatPlanSlope(distM, el1.Value, el2.Value, s.Kind, s.Decimals, s.Prefix, s.ShowSign, s.ParenSign, s.NoSpace);
                Acad.Write($"\n경사 {txt}  (거리 {distM:F3}m, EL {el1.Value:F3} → {el2.Value:F3})");
                if (s.QueryOnly) { written++; continue; }

                // ⑤ 삽입할 점 지정
                var ins = Acad.GetPoint("경사 문자 삽입점 지정: ");
                if (ins == null) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.UseTextStyle(tr, null);
                    Acad.EnsureLayer(tr, s.Layer, 2);
                    Acad.AddText(tr, ins.Value, s.TextHeight, txt, s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                written++;
            }
            Acad.Write(s.QueryOnly ? $"\n평면 경사 {written}개소 조회 완료." : $"\n평면 경사 {written}개소 표기 완료.");
        }

        /// <summary>점 EL: 엔터 = 점의 Z, EL 문자 선택 = 문자 안 마지막 숫자, E = 직접 입력. 취소 시 null.</summary>
        private static double? AskPointEl(string which, double defZ)
        {
            while (true)
            {
                var o = new PromptEntityOptions($"\n{which} EL 문자 선택 또는 [EL값 입력(E)] <{defZ:0.###}>: ") { AllowNone = true };
                o.SetRejectMessage("\n문자(TEXT·MTEXT)를 선택하세요.");
                o.AddAllowedClass(typeof(DBText), true);
                o.AddAllowedClass(typeof(MText), true);
                o.Keywords.Add("E", "E", "EL값 입력(E)");
                o.AppendKeywordsToMessage = false;
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.None) return defZ;
                if (r.Status == PromptStatus.Keyword) return Acad.GetDouble($"{which} EL 입력: ", defZ);
                if (r.Status != PromptStatus.OK) return null;
                string t = null;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var e = tr.GetObject(r.ObjectId, OpenMode.ForRead);
                    if (e is DBText dt) t = dt.TextString;
                    else if (e is MText mt) t = mt.Text;
                }
                var v = SectionMath.LastNumber(t);
                if (v != null) return v.Value;
                Acad.Write("\n선택한 문자에서 숫자를 읽지 못했습니다. 다시 선택하세요.");
            }
        }

        // ── 3. CVCORNER (가각 그리기) ─────────────────────────

        [CommandMethod("DAONCAD", "CVCORNER", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawCornerCut()
        {
            const string code = "CVCORNER";
            var s = SettingsStore.Load<CvCornerSettings>(code);
            if (!s.NoDialog && SettingsDialog.Show(code, "가각 그리기",
                    "두 교차 도로 경계선 사이에 지정 거리(대칭/비대칭/모퉁이 사선 길이)의 가각선 또는 가각 호를 작도합니다.", s,
                    new[] { new DialogAction("go", "가각 작도") }) == null) return;

            var id1 = Acad.PickCurve("가각을 그릴 첫 번째 선 선택 (엔터 = 교차점 지정): ", allowNone: true);
            var id2 = !id1.IsNull ? Acad.PickCurve("가각을 그릴 두 번째 선 선택: ", allowNone: true) : ObjectId.Null;

            double u = 1000.0 / (s.Scale <= 0 ? 1000 : s.Scale);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 1);
                Curve c1 = null, c2 = null;
                if (!id1.IsNull && !id2.IsNull)
                {
                    c1 = tr.GetObject(id1, OpenMode.ForWrite) as Curve;
                    c2 = tr.GetObject(id2, OpenMode.ForWrite) as Curve;
                }
                else
                {
                    var cp = Acad.GetPoint("가각 교차 모서리 점 지정: ");
                    if (cp == null) return;
                    var lid1 = Acad.AddLine(tr, cp.Value, new Point3d(cp.Value.X + 15 * u, cp.Value.Y, 0), s.Layer);
                    var lid2 = Acad.AddLine(tr, cp.Value, new Point3d(cp.Value.X, cp.Value.Y + 15 * u, 0), s.Layer);
                    c1 = tr.GetObject(lid1, OpenMode.ForWrite) as Curve;
                    c2 = tr.GetObject(lid2, OpenMode.ForWrite) as Curve;
                }
                if (c1 == null || c2 == null) return;

                var v1 = AlignDraw.Vertices(c1);
                var v2 = AlignDraw.Vertices(c2);
                if (v1.Count < 2 || v2.Count < 2) return;

                var res = DrawMath.ComputeCorner(
                    (v1[0].X, v1[0].Y), (v1[v1.Count - 1].X, v1[v1.Count - 1].Y),
                    (v2[0].X, v2[0].Y), (v2[v2.Count - 1].X, v2[v2.Count - 1].Y),
                    s.LengthA * u, s.LengthB * u, s.ByChordLength, s.ArcCorner);

                if (res == null)
                {
                    Acad.Write("\n두 선이 평행하여 교차점을 찾을 수 없습니다.");
                    return;
                }

                var pl = new Polyline();
                pl.AddVertexAt(0, new Point2d(res.CutA.x, res.CutA.y), res.Bulge, 0, 0);
                pl.AddVertexAt(1, new Point2d(res.CutB.x, res.CutB.y), 0, 0, 0);
                Acad.Add(tr, pl, s.Layer);

                if (s.TrimOriginal)
                {
                    TrimCurveEnd(c1, res.Intersection, res.CutA);
                    TrimCurveEnd(c2, res.Intersection, res.CutB);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n가각 작도 완료 (모퉁이 길이={res.ChordLength / u:F2}m).");
            }
        }

        private static void TrimCurveEnd(Curve c, (double x, double y) ip, (double x, double y) cut)
        {
            var ptIp = new Point3d(ip.x, ip.y, 0);
            var ptCut = new Point3d(cut.x, cut.y, 0);
            if (c is Line ln)
            {
                if (ln.StartPoint.DistanceTo(ptIp) <= ln.EndPoint.DistanceTo(ptIp))
                    ln.StartPoint = ptCut;
                else
                    ln.EndPoint = ptCut;
            }
            else if (c is Polyline pl && pl.NumberOfVertices >= 2)
            {
                int last = pl.NumberOfVertices - 1;
                if (pl.GetPoint3dAt(0).DistanceTo(ptIp) <= pl.GetPoint3dAt(last).DistanceTo(ptIp))
                    pl.SetPointAt(0, new Point2d(cut.x, cut.y));
                else
                    pl.SetPointAt(last, new Point2d(cut.x, cut.y));
            }
        }

        // ── 4. CVPIPE (배수관 그리기) ──────────────────────────

        [CommandMethod("DAONCAD", "CVPIPE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawDrainPipe()
        {
            const string code = "CVPIPE";
            var s = SettingsStore.Load<CvPipeSettings>(code);
            if (SettingsDialog.Show(code, "배수관 그리기",
                    "횡단면도 위 시작점과 끝점을 지정하여 관경·두께·경사에 맞는 복선 배수관과 중심선·제원 문자를 작도합니다.", s,
                    new[] { new DialogAction("go", "배수관 작도") }) == null) return;

            var p1 = Acad.GetPoint("횡배수관 시작점(관저) 지정: ");
            if (p1 == null) return;
            var p2 = Acad.GetPoint("횡배수관 끝점(관저) 지정: ", p1.Value);
            if (p2 == null) p2 = new Point3d(p1.Value.X + 10.0 * (1000.0 / Math.Max(1, s.Scale)), p1.Value.Y - 0.2 * (1000.0 / Math.Max(1, s.Scale)), 0);

            if (s.UseStdCatalog)
            {
                if (CvPipeStdCatalog.TryGetWallThickM(s.StdCatalogPath, s.PipeKind, s.DiameterMm, out var stdT))
                    s.WallThickM = stdT;
                else if (DaonCad.Core.Solar.CivilKtomokCatalog.TryGetHumPipeWallThick(s.DiameterMm, out var humT))
                    s.WallThickM = humT;
            }

            var pipe = DrawMath.BuildPipe((p1.Value.X, p1.Value.Y), (p2.Value.X, p2.Value.Y), s.DiameterMm, s.WallThickM, s.OffsetPerp, s.Scale);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                string layer = s.UseCurrentLayer ? CurrentLayer(tr) : s.Layer;
                Acad.EnsureLayer(tr, layer, 4);
                Acad.EnsureLayer(tr, layer + "-중심", 1);

                AddSeg(tr, pipe.OuterBottom, layer);
                ApplyInnerLinetype(tr, AddSeg(tr, pipe.InnerBottom, layer), s.InnerLineType, s.InnerLineScale);
                ApplyInnerLinetype(tr, AddSeg(tr, pipe.InnerTop, layer), s.InnerLineType, s.InnerLineScale);
                AddSeg(tr, pipe.OuterTop, layer);
                AddSeg(tr, (pipe.OuterBottom.a, pipe.OuterTop.a), layer);
                AddSeg(tr, (pipe.OuterBottom.b, pipe.OuterTop.b), layer);
                AddSeg(tr, pipe.CenterLine, layer + "-중심");

                if (s.WriteLabel)
                {
                    var mid = new Point3d((pipe.OuterTop.a.x + pipe.OuterTop.b.x) * 0.5, (pipe.OuterTop.a.y + pipe.OuterTop.b.y) * 0.5, 0);
                    double ang = AlignDraw.Readable(Math.Atan2(p2.Value.Y - p1.Value.Y, p2.Value.X - p1.Value.X));
                    Acad.AddText(tr, mid, s.TextHeight, $"{s.PipeKind} {pipe.Label}", layer, ang, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n배수관 작도 완료: {pipe.Label}");
        }

        private static ObjectId AddSeg(Transaction tr, ((double x, double y) a, (double x, double y) b) seg, string layer) =>
            Acad.AddLine(tr, new Point3d(seg.a.x, seg.a.y, 0), new Point3d(seg.b.x, seg.b.y, 0), layer);

        /// <summary>관 내부선에 선종류(A-DASHD01 등)·선축척 적용. 선종류가 없으면 실선 유지(안전).</summary>
        private static void ApplyInnerLinetype(Transaction tr, ObjectId id, string lt, double scale)
        {
            if (id.IsNull || string.IsNullOrWhiteSpace(lt)) return;
            var ltTable = (LinetypeTable)tr.GetObject(Acad.Db.LinetypeTableId, OpenMode.ForWrite);
            if (!ltTable.Has(lt))
            {
                foreach (var file in new[] { "acadiso.lin", "acad.lin" })
                {
                    try { Acad.Db.LoadLineTypeFile(lt, file); } catch { }
                    if (ltTable.Has(lt)) break;
                }
            }
            if (!ltTable.Has(lt)) return;
            var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
            e.Linetype = lt;
            if (scale > 0) e.LinetypeScale = scale;
        }

        private static string CurrentLayer(Transaction tr)
        {
            var ltr = (LayerTableRecord)tr.GetObject(Acad.Db.Clayer, OpenMode.ForRead);
            return ltr.Name;
        }

        // ── 5. STDBOX (암거 표준도 단면 그리기) ──────────────

        [CommandMethod("DAONCAD", "STDBOX", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawStdBoxCulvert()
        {
            const string code = "STDBOX";
            var s = SettingsStore.Load<StdBoxSettings>(code);
            if (SettingsDialog.Show(code, "암거 표준도 단면 그리기",
                    "1련~4련 암거 내공폭(B×H), 슬래브·벽체 두께, 헌치, 버림콘크리트 및 치수선을 자동 작도합니다.", s,
                    new[] { new DialogAction("go", "암거 단면 작도") }) == null) return;

            var pt = Acad.GetPoint("암거 단면 삽입 기준점(하단 중앙) 지정: ");
            if (pt == null) return;

            if (s.UseStdCulvert && DaonCad.Core.Solar.CivilKtomokCatalog.TryGetCulvertBySize(s.B * 1000.0, s.H * 1000.0, out var cwMm, out var cbMm))
            {
                s.TopSlab = cwMm / 1000.0; s.OuterWall = cwMm / 1000.0; s.BotSlab = cbMm / 1000.0;
            }

            var spec = new DrawMath.BoxCulvertSpec
            {
                Cells = s.Cells, B = s.B, H = s.H,
                TopSlab = s.TopSlab, BotSlab = s.BotSlab,
                OuterWall = s.OuterWall, MidWall = s.MidWall,
                HaunchW = s.Haunch, HaunchH = s.Haunch,
                LeanThick = s.LeanThick, LeanMargin = 0.10,
            };
            var geom = DrawMath.BuildBoxCulvert((pt.Value.X, pt.Value.Y), spec, s.Scale);
            double u = 1000.0 / (s.Scale <= 0 ? 1000 : s.Scale);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 3);
                AddClosedPoly(tr, geom.OuterLoop, s.Layer);
                foreach (var cell in geom.InnerLoops)
                    AddClosedPoly(tr, cell, s.Layer);
                if (geom.LeanLoop.Count >= 3)
                    AddClosedPoly(tr, geom.LeanLoop, s.Layer);

                if (s.DrawDim)
                {
                    double th = 0.25 * u;
                    string title = $"BOX {s.B:F1}×{s.H:F1} ({s.Cells}련, B={geom.TotalWidthM:F2}m, H={geom.TotalHeightM:F2}m)";
                    Acad.AddText(tr, new Point3d(pt.Value.X, pt.Value.Y + (geom.TotalHeightM + 0.3) * u, 0),
                        th, title, s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n암거 표준단면 ({s.B:F1}×{s.H:F1}×{s.Cells}련) 작도 완료.");
        }

        // ── 6. STDWALL (옹벽 표준도 단면 그리기) ─────────────

        [CommandMethod("DAONCAD", "STDWALL", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawStdRetainingWall()
        {
            const string code = "STDWALL";
            var s = SettingsStore.Load<StdWallSettings>(code);
            var act = SettingsDialog.Show(code, "옹벽 표준도 단면 그리기",
                    "역T형·L형·반중력식 옹벽 표준 단면(저판·벽체·기초 콘크리트·상단 소단·전면 터파기 선)을 그립니다. [좌측 단면]/[우측 단면] 버튼으로 방향을 고르고 삽입점을 지정합니다.", s,
                    new[] { new DialogAction("left", "좌측 단면"), new DialogAction("right", "우측 단면") });
            if (act == null) return;
            s.FacingRight = act == "right";
            SettingsStore.Save(code, s);

            var pt = Acad.GetPoint("옹벽 단면 삽입점(앞굽 하단) 지정: ");
            if (pt == null) return;

            var spec = s.UseStandard
                ? DrawMath.DefaultWallSpec(s.Kind, s.H, s.FacingRight)
                : new DrawMath.RetainingWallSpec
                {
                    Kind = s.Kind, H = s.H, BaseWidth = s.BaseWidth, BaseThick = s.BaseThick,
                    ToeWidth = s.ToeWidth, FacingRight = s.FacingRight,
                };
            if (s.DrawExtras) { spec.LeanThick = Math.Max(0, s.LeanThickM); spec.BermWidth = Math.Max(0, s.BermWidthM); }
            else { spec.LeanThick = 0; spec.BermWidth = 0; }

            var (wall, lean, berm) = DrawMath.BuildRetainingWall((pt.Value.X, pt.Value.Y), spec, s.Scale);
            double u = 1000.0 / (s.Scale <= 0 ? 1000 : s.Scale);
            string layer = s.CurrentLayer ? null : s.Layer;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                if (layer != null) Acad.EnsureLayer(tr, layer, 2);
                var ids = new List<ObjectId> { AddClosedPoly(tr, wall, layer) };
                if (lean.Count >= 3) ids.Add(AddClosedPoly(tr, lean, layer));
                if (berm.Count >= 2)
                    ids.Add(Acad.AddPolyline(tr, berm.Select(p => new Point2d(p.x, p.y)).ToList(), layer));

                if (s.ExcavLine)
                {
                    // 전면(앞굽 바깥) 터파기 상단 선: 기본 1m, 저판이 더 두꺼우면 저판 두께
                    int dir = spec.FacingRight ? -1 : 1;
                    double d = Math.Max(1.0, spec.BaseThick);
                    double len = Math.Max(2.0, spec.H * 0.5);
                    ids.Add(Acad.AddLine(tr, new Point3d(pt.Value.X, pt.Value.Y + d * u, 0),
                        new Point3d(pt.Value.X - dir * len * u, pt.Value.Y + d * u, 0), layer));
                }

                ids.Add(Acad.AddText(tr, new Point3d(pt.Value.X, pt.Value.Y + (spec.H + 0.3) * u, 0),
                    0.25 * u, $"옹벽 H={spec.H:F2}m (B={spec.BaseWidth:F2}m)", layer, 0,
                    TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom));
                if (s.MakeGroup) RoadDrawCommands.MakeGroup(tr, ids, "다온CAD 옹벽 단면");
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n옹벽 표준단면 ({(spec.FacingRight ? "우측" : "좌측")}, H={spec.H:F2}m, B={spec.BaseWidth:F2}m) 작도 완료.");
        }

        // ── 7. STDMH (맨홀 표준도 단면/평면 그리기) ──────────

        [CommandMethod("DAONCAD", "STDMH", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawStdManhole()
        {
            const string code = "STDMH";
            var s = SettingsStore.Load<StdMhSettings>(code);
            var act = SettingsDialog.Show(code, "맨홀 표준도 단면/평면 그리기",
                    "맨홀 표준 단면(슬래브·벽체·뚜껑·높이 조절 콘크리트·버림·기초 잡석) 또는 평면을 그립니다. 높이 실행 중 입력·연속 그리기로 종단에 여러 개를 넣을 수 있습니다.", s,
                    new[] { new DialogAction("sec", "단면"), new DialogAction("plan", "평면") });
            if (act == null) return;
            bool planOnly = act == "plan";

            int n = 0;
            while (true)
            {
                double h = s.Height;
                if (s.AskHeight && !planOnly)
                {
                    var hv = Acad.GetDouble($"맨홀 높이 입력 (m) <{s.Height:0.###}>: ", s.Height, false);
                    if (hv == null) break;
                    h = Math.Max(1.2, hv.Value);
                    s.Height = h;
                    SettingsStore.Save(code, s);
                }
                var pt = Acad.GetPoint(planOnly ? "맨홀 평면 중심점 지정: " : "맨홀 삽입점(바닥 중앙) 지정: ");
                if (pt == null) break;
                DrawManholeAt(s, pt.Value, h, planOnly);
                n++;
                if (!s.Continuous) break;
            }
            if (n > 0) Acad.Write($"\n맨홀 {s.Grade}호 표준도 {(planOnly ? "평면" : "단면")} {n}개 작도 완료.");
        }

        private static void DrawManholeAt(StdMhSettings s, Point3d pt, double height, bool planOnly)
        {
            var spec = DrawMath.DefaultManholeSpec(s.Grade, height);
            double adj = Math.Max(0, s.AdjustConcCm) / 100.0;
            spec.NeckHeight += adj;
            if (!s.DrawLean) spec.LeanThick = 0;
            double uH = 1000.0 / (s.HScale <= 0 ? 1000 : s.HScale);
            double uV = 1000.0 / (s.VScale <= 0 ? 1000 : s.VScale);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 4);
                var ids = new List<ObjectId>();

                void Plan(Point3d c)
                {
                    double rIn = spec.InnerDia * 0.5 * uH, rOut = (spec.InnerDia * 0.5 + spec.WallThick) * uH;
                    if (spec.IsCircular)
                    {
                        ids.Add(AlignDraw.Circle(tr, c, rIn, s.Layer));
                        ids.Add(AlignDraw.Circle(tr, c, rOut, s.Layer));
                    }
                    else
                    {
                        foreach (var r in new[] { rIn, rOut })
                            ids.Add(AddClosedPoly(tr, new List<(double x, double y)> { (c.X - r, c.Y - r), (c.X + r, c.Y - r), (c.X + r, c.Y + r), (c.X - r, c.Y + r) }, s.Layer));
                    }
                    ids.Add(AlignDraw.Circle(tr, c, spec.CoverDia * 0.5 * uH, s.Layer));
                }

                if (planOnly)
                {
                    Plan(pt);
                    ids.Add(Acad.AddText(tr, new Point3d(pt.X, pt.Y - ((spec.InnerDia * 0.5 + spec.WallThick) * uH + 0.3 * uH), 0), 0.22 * uH,
                        $"맨홀 {spec.Grade}호 평면 (D={spec.InnerDia:F2}m)", s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop));
                }
                else
                {
                    var (outer, inner, neck, lean) = DrawMath.BuildManholeSection((pt.X, pt.Y), spec, s.HScale, s.VScale);
                    ids.Add(AddClosedPoly(tr, outer, s.Layer));
                    ids.Add(AddClosedPoly(tr, inner, s.Layer));
                    ids.Add(AddClosedPoly(tr, neck, s.Layer));
                    if (adj > 0 && neck.Count >= 2)
                        ids.Add(Acad.AddLine(tr, new Point3d(neck[0].x, neck[0].y + adj * uV, 0), new Point3d(neck[1].x, neck[1].y + adj * uV, 0), s.Layer));
                    if (lean.Count >= 3) ids.Add(AddClosedPoly(tr, lean, s.Layer));

                    if (s.DrawGravel)
                    {
                        double bodyHalf = (spec.InnerDia * 0.5 + spec.WallThick) * uH;
                        double gx0 = pt.X - bodyHalf - 0.2 * uH, gx1 = pt.X + bodyHalf + 0.2 * uH;
                        double gTop = pt.Y - spec.LeanThick * uV, gBot = gTop - 0.2 * uV;
                        var gid = AddClosedPoly(tr, new List<(double x, double y)> { (gx0, gBot), (gx1, gBot), (gx1, gTop), (gx0, gTop) }, s.Layer);
                        ids.Add(gid);
                        TryAddHatch(tr, gid, "GRAVEL", 0.05 * uH, s.Layer);
                    }

                    if (s.IncludePlan)
                        Plan(new Point3d(pt.X, pt.Y + (spec.Height + spec.InnerDia + 1.2) * uV, 0));

                    ids.Add(Acad.AddText(tr, new Point3d(pt.X, pt.Y - (0.4 + (s.DrawGravel ? 0.2 : 0)) * uV, 0), 0.22 * uH,
                        $"맨홀 {spec.Grade}호 (D={spec.InnerDia:F2}m, H={spec.Height:F2}m{(adj > 0 ? $", 조절 {s.AdjustConcCm:0}cm" : "")})", s.Layer, 0,
                        TextHorizontalMode.TextCenter, TextVerticalMode.TextTop));
                }
                if (s.MakeGroup) RoadDrawCommands.MakeGroup(tr, ids, "다온CAD 맨홀");
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── 8. CVLEAN (버림 콘크리트 그리기) ──────────────────

        [CommandMethod("DAONCAD", "CVLEAN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawLeanConcrete()
        {
            const string code = "CVLEAN";
            const string title = "버림 콘크리트 그리기";
            const string desc = "구조물 바닥 두 점(수평·기울기 무관)을 지정하여 두께·여유폭이 반영된 버림 콘크리트 단면과 해치를 그립니다. 첫 점 단계에서 S = 설정 변경.";
            var s = SettingsStore.Load<CvLeanSettings>(code);
            if (SettingsDialog.Show(code, title, desc, s, new[] { new DialogAction("go", "버림 작도") }) == null) return;

            Point3d p1;
            while (true)
            {
                var o = new PromptPointOptions($"\n첫 번째 점 지정 또는 [설정 변경(S)] <두께 {s.ThickM:0.###}m · 여유 {s.MarginM:0.###}m · 축척 {s.Scale:0}>: ") { AllowNone = true };
                o.Keywords.Add("S", "S", "설정 변경(S)");
                o.AppendKeywordsToMessage = false;
                var r = Acad.Ed.GetPoint(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    if (SettingsDialog.Show(code, title, desc, s, new[] { new DialogAction("go", "확인") }) == null)
                        s = SettingsStore.Load<CvLeanSettings>(code);
                    continue;
                }
                if (r.Status != PromptStatus.OK) return;
                p1 = r.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                break;
            }
            var p2 = Acad.GetPoint("두 번째 점 지정: ", p1);
            if (p2 == null) return;

            var loop = DrawMath.LeanConcrete((p1.X, p1.Y), (p2.Value.X, p2.Value.Y), s.ThickM, s.MarginM, s.Scale);
            if (loop.Count < 4) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 8);
                var plId = AddClosedPoly(tr, loop, s.Layer);
                if (s.DrawHatch)
                    TryAddHatch(tr, plId, "ANSI31", 0.5, s.Layer);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\n버림 콘크리트 작도 완료.");
        }

        // ── 9. CVGRID (좌표 GRID 그리기) ──────────────────────

        private static string GridFmt(CvGridSettings s, double v)
        {
            int d = Math.Max(0, Math.Min(6, s.Decimals));
            string frac = d > 0 ? "." + new string('0', d) : "";
            return v.ToString((s.UseComma ? "#,##0" : "0") + frac, CultureInfo.InvariantCulture);
        }

        /// <summary>닫힌 경계 곡선의 점열 (곡선부는 잘게 나눔)</summary>
        private static List<(double x, double y)> BoundaryPoints(Curve c)
        {
            var pts = new List<(double x, double y)>();
            bool straight = c is Polyline pl0 && Enumerable.Range(0, pl0.NumberOfVertices).All(i => Math.Abs(pl0.GetBulgeAt(i)) < 1e-12);
            if (straight)
            {
                var pl = (Polyline)c;
                for (int i = 0; i < pl.NumberOfVertices; i++) { var p = pl.GetPoint2dAt(i); pts.Add((p.X, p.Y)); }
                return pts;
            }
            double len = c.GetDistanceAtParameter(c.EndParam);
            for (int i = 0; i < 360; i++) { var p = c.GetPointAtDist(len * i / 360.0); pts.Add((p.X, p.Y)); }
            return pts;
        }

        [CommandMethod("DAONCAD", "CVGRID", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawCoordinateGrid()
        {
            const string code = "CVGRID";
            var s = SettingsStore.Load<CvGridSettings>(code);
            if (SettingsDialog.Show(code, "GRID 그리기",
                    "영역 지정·객체 선택(닫힌 폴리선, ㄷ자 지원)·회전된 좌표(기준점 좌표 + 북쪽 방향) 방식으로 좌표 모눈 선/십자와 좌표 문자를 그립니다.", s,
                    new[] { new DialogAction("go", "GRID 작도") }) == null) return;

            string xPrefix = s.SurveyXY ? "Y=" : "X=";   // 세로선(동·E 값)
            string yPrefix = s.SurveyXY ? "X=" : "Y=";   // 가로선(북·N 값)
            var ids = new List<ObjectId>();
            int nCols = 0, nRows = 0;

            if (s.Mode == GridMode.Area)
            {
                var p1 = Acad.GetPoint("Grid 한쪽 모서리 점 지정: ");
                if (p1 == null) return;
                var p2 = Acad.GetPoint("Grid 반대쪽 모서리 점 지정: ", p1.Value);
                if (p2 == null) return;
                double x0 = Math.Min(p1.Value.X, p2.Value.X), x1 = Math.Max(p1.Value.X, p2.Value.X);
                double y0 = Math.Min(p1.Value.Y, p2.Value.Y), y1 = Math.Max(p1.Value.Y, p2.Value.Y);

                var xs = DrawMath.GridTicks(x0, x1, s.StepX, s.SnapToStep);
                var ys = s.SnapToStep ? DrawMath.GridTicks(y0, y1, s.StepY, true)
                    : DrawMath.GridTicks(0, y1 - y0, s.StepY, false).Select(d => y1 - d).OrderBy(v => v).ToList();
                if (xs.Count == 0 || ys.Count == 0) return;
                nCols = xs.Count; nRows = ys.Count;

                // 시작 좌표 사용자 지정: 왼쪽 위 첫 눈금 = 입력 값
                double offX = 0, offY = 0;
                if (s.CustomStart)
                {
                    var parts = (s.StartXY ?? "").Split(',');
                    if (parts.Length >= 2 &&
                        double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double sx) &&
                        double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double sy))
                    { offX = sx - xs[0]; offY = sy - ys[ys.Count - 1]; }
                    else Acad.Write("\n시작 좌표를 읽지 못해 실제 좌표로 표기합니다 (예: 100,200).");
                }

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.UseTextStyle(tr, null);
                    Acad.EnsureLayer(tr, s.Layer, 8);
                    ids.Add(AddClosedPoly(tr, new List<(double x, double y)> { (x0, y0), (x1, y0), (x1, y1), (x0, y1) }, s.Layer));

                    if (s.DrawLines)
                    {
                        if (s.CrossOnly)
                        {
                            double cLen = Math.Min(s.StepX, s.StepY) * 0.08;
                            foreach (var x in xs)
                                foreach (var y in ys)
                                {
                                    ids.Add(Acad.AddLine(tr, new Point3d(x - cLen, y, 0), new Point3d(x + cLen, y, 0), s.Layer));
                                    ids.Add(Acad.AddLine(tr, new Point3d(x, y - cLen, 0), new Point3d(x, y + cLen, 0), s.Layer));
                                }
                        }
                        else
                        {
                            foreach (var x in xs) ids.Add(Acad.AddLine(tr, new Point3d(x, y0, 0), new Point3d(x, y1, 0), s.Layer));
                            foreach (var y in ys) ids.Add(Acad.AddLine(tr, new Point3d(x0, y, 0), new Point3d(x1, y, 0), s.Layer));
                        }
                    }

                    if (s.DrawText)
                    {
                        foreach (var x in xs)
                            ids.Add(Acad.AddText(tr, new Point3d(x, y0 - s.TextHeight * 1.4, 0), s.TextHeight,
                                xPrefix + GridFmt(s, x + offX), s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop));
                        foreach (var y in ys)
                            ids.Add(Acad.AddText(tr, new Point3d(x0 - s.TextHeight * 0.6, y, 0), s.TextHeight,
                                yPrefix + GridFmt(s, y + offY), s.Layer, 0, TextHorizontalMode.TextRight, TextVerticalMode.TextVerticalMid));
                        if (s.LabelInside)
                        {
                            double th = s.TextHeight * 0.7;
                            foreach (var x in xs)
                                foreach (var y in ys)
                                {
                                    ids.Add(Acad.AddText(tr, new Point3d(x + th * 0.3, y + th * 0.3, 0), th, yPrefix + GridFmt(s, y + offY), s.Layer, 0));
                                    ids.Add(Acad.AddText(tr, new Point3d(x + th * 0.3, y - th * 0.3, 0), th, xPrefix + GridFmt(s, x + offX), s.Layer, 0,
                                        TextHorizontalMode.TextLeft, TextVerticalMode.TextTop));
                                }
                        }
                    }
                    SendBack(tr, s, ids);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            else
            {
                var cid = Acad.PickCurve("폐합된 폴리선 경계 객체 선택: ");
                if (cid.IsNull) return;
                List<(double x, double y)> poly;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var c = (Curve)tr.GetObject(cid, OpenMode.ForRead);
                    if (!c.Closed && c.StartPoint.DistanceTo(c.EndPoint) > 1e-6) { Acad.Write("\n닫힌 폴리선을 선택하세요."); return; }
                    poly = BoundaryPoints(c);
                }
                if (poly.Count < 3) return;

                // 좌표 틀: 세계점 W → E = E0 + (W-P)·e, N = N0 + (W-P)·n
                var P = Point3d.Origin; double E0 = 0, N0 = 0;
                var nv = Vector3d.YAxis; var ev = Vector3d.XAxis;
                if (s.Mode == GridMode.Rotated)
                {
                    var kp = Acad.GetPoint("좌표를 알고 있는 기준점 지정: ");
                    if (kp == null) return;
                    P = new Point3d(kp.Value.X, kp.Value.Y, 0);
                    var a1 = Acad.GetDouble(s.SurveyXY ? "지정한 점의 X 좌표(북, N) 입력: " : "지정한 점의 X 좌표(동, E) 입력: ");
                    if (a1 == null) return;
                    var a2 = Acad.GetDouble(s.SurveyXY ? "지정한 점의 Y 좌표(동, E) 입력: " : "지정한 점의 Y 좌표(북, N) 입력: ");
                    if (a2 == null) return;
                    if (s.SurveyXY) { N0 = a1.Value; E0 = a2.Value; } else { E0 = a1.Value; N0 = a2.Value; }
                    var np = Acad.GetPoint("기준점에서 북쪽 방향 점 지정 <도면 위쪽>: ", kp.Value);
                    if (np != null)
                    {
                        var v = new Vector3d(np.Value.X - P.X, np.Value.Y - P.Y, 0);
                        if (v.Length > 1e-9) nv = v.GetNormal();
                    }
                    ev = nv.RotateBy(-Math.PI / 2, Vector3d.ZAxis);
                }
                (double E, double N) ToEN(double x, double y) { var w = new Vector3d(x - P.X, y - P.Y, 0); return (E0 + w.DotProduct(ev), N0 + w.DotProduct(nv)); }
                Point3d ToW(double E, double N) => P + ev * (E - E0) + nv * (N - N0);

                var en = poly.Select(p => ToEN(p.x, p.y)).ToList();
                double eMin = en.Min(t => t.E), eMax = en.Max(t => t.E), nMin = en.Min(t => t.N), nMax = en.Max(t => t.N);
                var es = DrawMath.GridTicks(eMin, eMax, s.StepX, true);
                var ns = DrawMath.GridTicks(nMin, nMax, s.StepY, true);
                nCols = es.Count; nRows = ns.Count;
                double rot = AlignDraw.Readable(Math.Atan2(ev.Y, ev.X));

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.UseTextStyle(tr, null);
                    Acad.EnsureLayer(tr, s.Layer, 8);
                    if (s.DrawLines && !s.CrossOnly)
                    {
                        void Clip(Point3d a, Point3d b)
                        {
                            foreach (var (qa, qb) in DrawMath.ClipSegmentToPolygon((a.X, a.Y), (b.X, b.Y), poly))
                                ids.Add(Acad.AddLine(tr, new Point3d(qa.x, qa.y, 0), new Point3d(qb.x, qb.y, 0), s.Layer));
                        }
                        foreach (var e in es) Clip(ToW(e, nMin - s.StepY), ToW(e, nMax + s.StepY));
                        foreach (var n in ns) Clip(ToW(eMin - s.StepX, n), ToW(eMax + s.StepX, n));
                    }
                    double cLen = Math.Min(s.StepX, s.StepY) * 0.08, th = s.TextHeight;
                    foreach (var e in es)
                        foreach (var n in ns)
                        {
                            var w = ToW(e, n);
                            if (!DrawMath.PointInPolygon((w.X, w.Y), poly)) continue;
                            if (s.DrawLines && s.CrossOnly)
                            {
                                ids.Add(Acad.AddLine(tr, w - ev * cLen, w + ev * cLen, s.Layer));
                                ids.Add(Acad.AddLine(tr, w - nv * cLen, w + nv * cLen, s.Layer));
                            }
                            if (s.DrawText)
                            {
                                var off = (ev + nv) * (th * 0.3);
                                ids.Add(Acad.AddText(tr, w + off, th, yPrefix + GridFmt(s, n), s.Layer, rot));
                                ids.Add(Acad.AddText(tr, w + ev * (th * 0.3) - nv * (th * 0.3), th, xPrefix + GridFmt(s, e), s.Layer, rot,
                                    TextHorizontalMode.TextLeft, TextVerticalMode.TextTop));
                            }
                        }
                    SendBack(tr, s, ids);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            Acad.Write($"\n좌표 GRID (세로선 {nCols} × 가로선 {nRows}) 작도 완료.");
        }

        private static void SendBack(Transaction tr, CvGridSettings s, List<ObjectId> ids)
        {
            if (!s.SendToBack || ids.Count == 0) return;
            try
            {
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                var dot = (DrawOrderTable)tr.GetObject(space.DrawOrderTableId, OpenMode.ForWrite);
                dot.MoveToBottom(new ObjectIdCollection(ids.Where(i => !i.IsNull).ToArray()));
            }
            catch (System.Exception) { }
        }

        // ── 10. CVBORE (주상도 그리기) ───────────────────────

        /// <summary>문자 선택 → (내용, Y) 목록. 엔터면 빈 목록, ESC면 null.</summary>
        private static List<(string text, double y)> PickTexts(string msg)
        {
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n" + msg },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "TEXT,MTEXT") }));
            if (r.Status == PromptStatus.Cancel) return null;
            var res = new List<(string text, double y)>();
            if (r.Status != PromptStatus.OK) return res;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                foreach (var id in r.Value.GetObjectIds())
                {
                    var o = tr.GetObject(id, OpenMode.ForRead);
                    if (o is DBText t) res.Add((t.TextString, t.Position.Y));
                    else if (o is MText m) res.Add((m.Text, m.Location.Y));
                }
            return res;
        }

        [CommandMethod("DAONCAD", "CVBORE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawBoreholeLog()
        {
            const string code = "CVBORE";
            var s = SettingsStore.Load<CvBoreSettings>(code);
            if (SettingsDialog.Show(code, "주상도 그리기",
                    "시추공명·지반고·측점·지층별 누가 깊이·N치로 종단면도용 주상도를 그립니다. 삽입점 단계에서 T = 시추주상도 도면 문자(깊이·지층·N치)에서 지층 가져오기.", s,
                    new[] { new DialogAction("go", "주상도 작도") }) == null) return;

            Point3d pt;
            while (true)
            {
                var o = new PromptPointOptions("\n주상도 상단 중심점 지정 또는 [도면 문자에서 지층 가져오기(T)]: ") { AllowNone = true };
                o.Keywords.Add("T", "T", "도면 문자에서 지층 가져오기(T)");
                o.AppendKeywordsToMessage = false;
                var r = Acad.Ed.GetPoint(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    var dep = PickTexts("누가 깊이 문자들 선택 (숫자 문자만 사용): ");
                    if (dep == null || dep.Count == 0) continue;
                    var nam = PickTexts("지층 이름 문자들 선택 (엔터 = 생략): ") ?? new List<(string text, double y)>();
                    var nv = PickTexts("N치 문자들 선택 ('/' 포함 문자, 엔터 = 생략): ") ?? new List<(string text, double y)>();
                    var spec = DrawMath.BoreSpecFromTexts(dep, nam, nv);
                    if (string.IsNullOrEmpty(spec)) { Acad.Write("\n깊이 숫자를 읽지 못했습니다."); continue; }
                    s.StrataSpec = spec;
                    SettingsStore.Save(code, s);
                    Acad.Write($"\n지층 데이터를 가져왔습니다: {spec}");
                    continue;
                }
                if (r.Status != PromptStatus.OK) return;
                pt = r.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                break;
            }

            double uH = 1000.0 / (s.HScale <= 0 ? 1000 : s.HScale);
            double uV = 1000.0 / (s.VScale <= 0 ? 1000 : s.VScale);
            double w = Math.Max(0.4, s.ColumnWidth) * uH;
            double topY = s.UseRefEl ? pt.Y + (s.GroundEl - s.RefEl) * uV : pt.Y;
            var layers = DrawMath.BuildBoreLayers(s.StrataSpec, s.GroundEl, topY, s.VScale);
            if (layers.Count == 0) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 7);

                double xL = pt.X - w * 0.5, xR = pt.X + w * 0.5;
                string head = s.HoleName + (string.IsNullOrWhiteSpace(s.StationText) ? "" : " " + s.StationText.Trim());
                Acad.AddText(tr, new Point3d(pt.X, topY + s.TextHeight * 1.8, 0),
                    s.TextHeight * 1.15, $"{head} (EL.{s.GroundEl:F2})", s.Layer, 0,
                    TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);

                foreach (var box in layers)
                {
                    var loop = new List<(double x, double y)>
                    {
                        (xL, box.BotY), (xR, box.BotY), (xR, box.TopY), (xL, box.TopY)
                    };
                    var plId = AddClosedPoly(tr, loop, s.Layer);
                    TryAddHatch(tr, plId, box.HatchPattern, Math.Max(0.05, s.HatchScale), s.Layer);

                    double midY = (box.TopY + box.BotY) * 0.5;
                    Acad.AddText(tr, new Point3d(xL - s.TextHeight * 0.5, midY, 0), s.TextHeight,
                        $"{box.Name} ({box.Thickness:F1}m)", s.Layer, 0, TextHorizontalMode.TextRight, TextVerticalMode.TextVerticalMid);
                    Acad.AddText(tr, new Point3d(xR + s.TextHeight * 0.5, box.BotY, 0), s.TextHeight * 0.9,
                        $"-{box.BotDepth:F1}m (EL.{box.BotEl:F2}) {box.NValue}", s.Layer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                }

                if (s.WaterDepth > 0)
                {
                    double wy = topY - s.WaterDepth * uV;
                    Acad.AddLine(tr, new Point3d(xL - w * 0.3, wy, 0), new Point3d(xR + w * 0.3, wy, 0), s.Layer);
                    Acad.AddText(tr, new Point3d(xR + w * 0.35, wy, 0), s.TextHeight * 0.85,
                        $"▼ 지하수위 (-{s.WaterDepth:F2}m)", s.Layer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n시추 주상도 '{s.HoleName}' ({layers.Count}개 지층) 작도 완료.");
        }

        // ── 11. STWALLDEV (옹벽 전개도 그리기) ───────────────

        /// <summary>단순 치수: a-b 선 + 양끝 사선 눈금 + 가운데 문자 (문자는 선 위쪽, 읽기 방향)</summary>
        private static void SimpleDim(Transaction tr, Point3d a, Point3d b, string text, double th, string layer)
        {
            var v = b - a;
            if (v.Length < 1e-9) return;
            var u = v.GetNormal();
            var n = u.RotateBy(Math.PI / 2, Vector3d.ZAxis);
            Acad.AddLine(tr, a, b, layer);
            var tick = (u + n).GetNormal() * (th * 0.4);
            Acad.AddLine(tr, a - tick, a + tick, layer);
            Acad.AddLine(tr, b - tick, b + tick, layer);
            double ang = Math.Atan2(u.Y, u.X);
            double rd = AlignDraw.Readable(ang);
            var up = Math.Abs(rd - ang) > 1e-6 ? -n : n;
            var mid = new Point3d((a.X + b.X) * 0.5, (a.Y + b.Y) * 0.5, 0) + up * (th * 0.3);
            Acad.AddText(tr, mid, th, text, layer, rd, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
        }

        [CommandMethod("DAONCAD", "STWALLDEV", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawRetainingWallDev()
        {
            const string code = "STWALLDEV";
            var s = SettingsStore.Load<StWallDevSettings>(code);
            if (SettingsDialog.Show(code, "옹벽 전개도 그리기",
                    "측점별 기초고·상단고로 옹벽 전개도를 그립니다. 신축 이음부 끊기(구간 등분·소수 맞춤), 연장·높이 치수, 이음부 EL, 기초 콘크리트, 0.5m 단위 높이, 측점·높이 표를 지원합니다.", s,
                    new[] { new DialogAction("go", "옹벽 전개도 작도") }) == null) return;

            var pt = Acad.GetPoint("옹벽 전개도 기준점(좌측 하단) 지정: ");
            if (pt == null) return;

            var nodes = ParseWallNodes(s.DataSpec, s.BaseThick);
            if (nodes.Count < 2) { Acad.Write("\n옹벽 구간 데이터가 2개 측점 이상 필요합니다."); return; }
            double span = 0; IEnumerable<double> extra = null;
            if (s.JointCut)
            {
                if (s.EqualDivide) extra = DrawMath.WallJointStations(nodes.Select(x => x.Sta), s.JointInterval, s.JointDecimals);
                else span = s.JointInterval;
            }
            var panels = DrawMath.BuildWallDevelopment(nodes, span, s.RoundHalfMeter, extra);
            if (panels.Count == 0) return;

            double uH = 1000.0 / (s.HScale <= 0 ? 1000 : s.HScale);
            double uV = 1000.0 / (s.VScale <= 0 ? 1000 : s.VScale);
            double baseSta = panels[0].StartSta;
            double baseEl = panels.Min(p => Math.Min(p.StartFoundEl, p.EndFoundEl));
            double th = s.TextHeight;

            Point3d ToPt(double sta, double el) =>
                new Point3d(pt.Value.X + (sta - baseSta) * uH, pt.Value.Y + (el - baseEl) * uV, 0);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 3);
                double conc = s.FoundConc ? Math.Max(0, s.FoundConcH) : 0;

                foreach (var p in panels)
                {
                    var p0 = ToPt(p.StartSta, p.StartFoundEl);
                    var p1 = ToPt(p.EndSta, p.EndFoundEl);
                    var p2 = ToPt(p.EndSta, p.EndTopEl);
                    var p3 = ToPt(p.StartSta, p.StartTopEl);
                    AddClosedPoly(tr, new List<(double x, double y)>
                    {
                        (p0.X, p0.Y), (p1.X, p1.Y), (p2.X, p2.Y), (p3.X, p3.Y)
                    }, s.Layer);

                    if (s.BaseThick > 0)
                    {
                        var b0 = ToPt(p.StartSta, p.StartFoundEl + s.BaseThick);
                        var b1 = ToPt(p.EndSta, p.EndFoundEl + s.BaseThick);
                        Acad.AddLine(tr, b0, b1, s.Layer);
                    }
                    if (conc > 0)
                    {
                        var c0 = ToPt(p.StartSta, p.StartFoundEl - conc);
                        var c1 = ToPt(p.EndSta, p.EndFoundEl - conc);
                        AddClosedPoly(tr, new List<(double x, double y)> { (c0.X, c0.Y), (c1.X, c1.Y), (p1.X, p1.Y), (p0.X, p0.Y) }, s.Layer);
                    }

                    var mid = new Point3d((p0.X + p2.X) * 0.5, (p0.Y + p2.Y) * 0.5, 0);
                    Acad.AddText(tr, mid, th, $"H={p.DesignHeight:F2}m (L={p.Length:F3}m)", s.Layer, 0,
                        TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                }

                // 이음부(구간 경계)마다 EL·높이 치수
                var joints = panels.Select(p => (sta: p.StartSta, f: p.StartFoundEl, t: p.StartTopEl)).ToList();
                var last = panels[panels.Count - 1];
                joints.Add((last.EndSta, last.EndFoundEl, last.EndTopEl));
                foreach (var j in joints)
                {
                    var bot = ToPt(j.sta, j.f); var top = ToPt(j.sta, j.t);
                    if (s.JointEl)
                    {
                        Acad.AddText(tr, top + Vector3d.YAxis * (th * 0.4), th * 0.8, $"EL.{j.t:F3}", s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                        Acad.AddText(tr, bot - Vector3d.YAxis * (th * 0.4 + conc * uV), th * 0.8, $"EL.{j.f:F3}", s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop);
                    }
                    if (s.HeightDim)
                    {
                        var dx = Vector3d.XAxis * (th * 0.6);
                        if (s.BaseThick > 0 && j.t - j.f > s.BaseThick)
                        {
                            var mb = ToPt(j.sta, j.f + s.BaseThick);
                            SimpleDim(tr, bot + dx, mb + dx, s.BaseThick.ToString("0.000", CultureInfo.InvariantCulture), th * 0.7, s.Layer);
                            SimpleDim(tr, mb + dx, top + dx, (j.t - j.f - s.BaseThick).ToString("0.000", CultureInfo.InvariantCulture), th * 0.7, s.Layer);
                        }
                        else SimpleDim(tr, bot + dx, top + dx, (j.t - j.f).ToString("0.000", CultureInfo.InvariantCulture), th * 0.7, s.Layer);
                    }
                }

                double yLow = panels.Min(p => Math.Min(ToPt(p.StartSta, p.StartFoundEl).Y, ToPt(p.EndSta, p.EndFoundEl).Y)) - conc * uV - th * (s.JointEl ? 2.5 : 1.0);
                if (s.LengthDim)
                {
                    double yd = yLow - th * 1.5;
                    foreach (var p in panels)
                        SimpleDim(tr, new Point3d(ToPt(p.StartSta, baseEl).X, yd, 0), new Point3d(ToPt(p.EndSta, baseEl).X, yd, 0),
                            p.Length.ToString("0.000", CultureInfo.InvariantCulture), th * 0.8, s.Layer);
                    double yt = yd - th * 2.0;
                    SimpleDim(tr, new Point3d(ToPt(panels[0].StartSta, baseEl).X, yt, 0), new Point3d(ToPt(last.EndSta, baseEl).X, yt, 0),
                        (last.EndSta - panels[0].StartSta).ToString("0.000", CultureInfo.InvariantCulture), th * 0.8, s.Layer);
                    yLow = yt - th;
                }

                if (s.DrawTable)
                {
                    var rows = panels.Select(p => new object[]
                    {
                        $"{Station.Format(p.StartSta, StationKind.Sta, 20, 0)}~{Station.Format(p.EndSta, StationKind.Sta, 20, 0)}",
                        p.Length, p.StartFoundEl, p.StartTopEl, p.DesignHeight
                    }).ToList();
                    Tables.Draw(tr, new Point3d(pt.Value.X, Math.Min(pt.Value.Y - th * 4.0, yLow - th * 2.0), 0),
                        new[] { "구간", "연장(m)", "기초EL", "상단EL", "벽높이H(m)" }, rows, th, s.Layer, 2);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n옹벽 전개도 ({panels.Count}개 신축이음 구간) 작도 완료.");
        }

        private static List<DrawMath.WallDevNode> ParseWallNodes(string spec, double baseThick)
        {
            var list = new List<DrawMath.WallDevNode>();
            foreach (var raw in (spec ?? "").Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = raw.Split(':').Select(x => x.Trim()).ToArray();
                if (p.Length < 3) continue;
                var sta = Station.Parse(p[0], StationKind.Sta, 20);
                if (sta == null) continue;
                if (!double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double fEl)) continue;
                if (!double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double tEl)) continue;
                list.Add(new DrawMath.WallDevNode { Sta = sta.Value, FoundEl = fEl, TopEl = tEl, BaseThick = baseThick });
            }
            return list;
        }

        // ── 12. STREVDEV (호안 전개도 그리기) ────────────────

        [CommandMethod("DAONCAD", "STREVDEV", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawRevetmentDev()
        {
            const string code = "STREVDEV";
            var s = SettingsStore.Load<StRevDevSettings>(code);
            if (SettingsDialog.Show(code, "호안 전개도 그리기",
                    "측점별 하상고·호안상단고·경사(1:N)와 곡선 구간 반지름·중심~호안머리 거리로 곡선부 보정 연장을 반영한 하천 호안 전개도와 수량표를 그립니다.", s,
                    new[] { new DialogAction("go", "호안 전개도 작도") }) == null) return;

            var pt = Acad.GetPoint("호안 전개도 기준점(좌측 상단) 지정: ");
            if (pt == null) return;

            var nodes = ParseRevetNodes(s.DataSpec, s.FdnDepth).OrderBy(x => x.Sta).ToList();
            var segs = DrawMath.BuildRevetmentDevelopment(nodes);
            if (segs.Count == 0) return;

            double uH = 1000.0 / (s.HScale <= 0 ? 1000 : s.HScale);
            double uV = 1000.0 / (s.VScale <= 0 ? 1000 : s.VScale);

            // 구간별 곡선부 보정 (BC~EC 양 끝 측점 모두 R 이 있을 때 곡선 구간)
            var corr = new List<(DrawMath.RevetSegment g, double lt, double lb, double area)>();
            foreach (var g in segs)
            {
                var a = nodes.FirstOrDefault(x => Math.Abs(x.Sta - g.StartSta) < 1e-6);
                var b = nodes.FirstOrDefault(x => Math.Abs(x.Sta - g.EndSta) < 1e-6);
                double R = 0, d = 0, horiz = 0;
                if (a != null && b != null)
                {
                    if (Math.Abs(a.Radius) > 1e-9 && Math.Abs(b.Radius) > 1e-9) { R = (a.Radius + b.Radius) * 0.5; d = (a.TopOffset + b.TopOffset) * 0.5; }
                    horiz = 0.5 * (Math.Max(0, a.TopEl - a.BedEl) * a.SlopeN + Math.Max(0, b.TopEl - b.BedEl) * b.SlopeN);
                }
                var (lt, lb) = DrawMath.RevetCurveLengths(g.Length, R, d, horiz);
                corr.Add((g, lt, lb, 0.5 * (g.StartSlopeLen + g.EndSlopeLen) * 0.5 * (lt + lb)));
            }

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 4);

                double xt = pt.Value.X, xb = pt.Value.X, yTop = pt.Value.Y;
                foreach (var (seg, lt, lb, area) in corr)
                {
                    double xt1 = xt + lt * uH, xb1 = xb + lb * uH;
                    double yBot0 = yTop - seg.StartSlopeLen * uV;
                    double yBot1 = yTop - seg.EndSlopeLen * uV;

                    AddClosedPoly(tr, new List<(double x, double y)>
                    {
                        (xt, yTop), (xt1, yTop), (xb1, yBot1), (xb, yBot0)
                    }, s.Layer);

                    if (s.FdnDepth > 0)
                    {
                        AddClosedPoly(tr, new List<(double x, double y)>
                        {
                            (xb, yBot0), (xb1, yBot1), (xb1, yBot1 - s.FdnDepth * uV), (xb, yBot0 - s.FdnDepth * uV)
                        }, s.Layer);
                    }

                    Acad.AddText(tr, new Point3d((xt + xt1 + xb + xb1) * 0.25, (yTop + (yBot0 + yBot1) * 0.5) * 0.5, 0),
                        s.TextHeight, $"A={area:F1}㎡", s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                    xt = xt1; xb = xb1;
                }

                if (s.DrawTable)
                {
                    double maxDrop = segs.Max(x => Math.Max(x.StartSlopeLen, x.EndSlopeLen)) + s.FdnDepth;
                    var rows = corr.Select(c => new object[]
                    {
                        $"{Station.Format(c.g.StartSta, StationKind.Sta, 20, 0)}~{Station.Format(c.g.EndSta, StationKind.Sta, 20, 0)}",
                        c.g.Length, c.lt, c.lb, (c.g.StartSlopeLen + c.g.EndSlopeLen) * 0.5, c.area
                    }).ToList();
                    Tables.Draw(tr, new Point3d(pt.Value.X, pt.Value.Y - maxDrop * uV - s.TextHeight * 3.0, 0),
                        new[] { "구간", "중심 연장(m)", "호안머리 연장(m)", "호안기초 연장(m)", "평균사면장(m)", "호안면적(㎡)" }, rows, s.TextHeight, s.Layer, 2);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n호안 전개도 ({segs.Count}구간, 총면적 {corr.Sum(x => x.area):F1}㎡, 곡선부 보정 {corr.Count(c => Math.Abs(c.lt - c.g.Length) > 1e-6)}구간) 작도 완료.");
        }

        private static List<DrawMath.RevetNode> ParseRevetNodes(string spec, double fdnDepth)
        {
            var list = new List<DrawMath.RevetNode>();
            foreach (var raw in (spec ?? "").Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = raw.Split(':').Select(x => x.Trim()).ToArray();
                if (p.Length < 3) continue;
                var sta = Station.Parse(p[0], StationKind.Sta, 20);
                if (sta == null) continue;
                if (!double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double bEl)) continue;
                if (!double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double tEl)) continue;
                double n = p.Length >= 4 && double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double nVal) ? nVal : 1.5;
                double rad = p.Length >= 5 && double.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double rv) ? rv : 0;
                double off = p.Length >= 6 && double.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out double ov) ? ov : 0;
                list.Add(new DrawMath.RevetNode { Sta = sta.Value, BedEl = bEl, TopEl = tEl, SlopeN = n, FdnDepth = fdnDepth, Radius = rad, TopOffset = off });
            }
            return list;
        }

        // ── 13. SLASPECT (: 사면 방향 분석) ───────────────

        [CommandMethod("DAONCAD", "SLASPECT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void AnalyzeSlopeAspect()
        {
            const string code = "SLASPECT";
            var s = SettingsStore.Load<SlAspectSettings>(code);
            if (SettingsDialog.Show(code, "사면 방향 분석",
                    "3DFACE 삼각망 또는 지형 점·선 객체들의 경사 방향(8방위 N~NW)과 경사도를 분석해 색상 화살표 및 방위별 면적 집계표를 작성합니다.", s,
                    new[] { new DialogAction("go", "사면 방향 분석") }) == null) return;

            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n분석할 3DFACE 삼각망 또는 3D 지형 객체 선택: " });
            var triangles = new List<((double x, double y, double z) a, (double x, double y, double z) b, (double x, double y, double z) c)>();

            if (r.Status == PromptStatus.OK)
            {
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var pts = new List<(double x, double y, double z)>();
                    foreach (var id in r.Value.GetObjectIds())
                    {
                        var ent = tr.GetObject(id, OpenMode.ForRead);
                        if (ent is Face f)
                        {
                            var v0 = f.GetVertexAt(0); var v1 = f.GetVertexAt(1); var v2 = f.GetVertexAt(2);
                            triangles.Add(((v0.X, v0.Y, v0.Z), (v1.X, v1.Y, v1.Z), (v2.X, v2.Y, v2.Z)));
                        }
                        else if (ent is DBPoint dp) pts.Add((dp.Position.X, dp.Position.Y, dp.Position.Z));
                        else if (ent is Line ln)
                        {
                            pts.Add((ln.StartPoint.X, ln.StartPoint.Y, ln.StartPoint.Z));
                            pts.Add((ln.EndPoint.X, ln.EndPoint.Y, ln.EndPoint.Z));
                        }
                        else if (ent is Polyline pl)
                        {
                            // 등고선 폴리선: 고도(Elevation)를 Z 로 사용
                            for (int i = 0; i < pl.NumberOfVertices; i++)
                            {
                                var p = pl.GetPoint2dAt(i);
                                pts.Add((p.X, p.Y, pl.Elevation));
                            }
                        }
                        else if (ent is Polyline3d p3)
                        {
                            foreach (ObjectId vid in p3)
                            {
                                var v = (PolylineVertex3d)tr.GetObject(vid, OpenMode.ForRead);
                                pts.Add((v.Position.X, v.Position.Y, v.Position.Z));
                            }
                        }
                    }

                    if (triangles.Count == 0 && pts.Count >= 3)
                    {
                        var tin = Terrain.Tin.Build(pts);
                        for (int t = 0; t < tin.TriangleCount; t++)
                        {
                            int ia = tin.Triangles[3 * t], ib = tin.Triangles[3 * t + 1], ic = tin.Triangles[3 * t + 2];
                            triangles.Add(((tin.X[ia], tin.Y[ia], tin.Z[ia]), (tin.X[ib], tin.Y[ib], tin.Z[ib]), (tin.X[ic], tin.Y[ic], tin.Z[ic])));
                        }
                    }
                }
            }

            if (triangles.Count == 0)
            {
                Acad.Write("\n분석할 3DFACE 또는 고도가 있는 점·선(3점 이상)이 없습니다.");
                return;
            }

            var cells = triangles.Select(t => DrawMath.AnalyzeTriangleAspect(t.a, t.b, t.c)).ToList();
            bool IsFlat(DrawMath.AspectCell c) => c.DirectionIndex < 0 || (s.FlatDeg > 0 && c.SlopeDeg <= s.FlatDeg);
            short[] dirColors = { 1, 30, 2, 3, 4, 5, 6, 40 };

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                for (int d = 0; d < 8; d++)
                    Acad.EnsureLayer(tr, $"{s.LayerPrefix}-{DrawMath.Compass8[d]}", dirColors[d]);
                Acad.EnsureLayer(tr, s.LayerPrefix, 7);
                Acad.EnsureLayer(tr, $"{s.LayerPrefix}-평지", 8);

                for (int k = 0; k < cells.Count; k++)
                {
                    var c = cells[k];
                    var t = triangles[k];
                    string lay = IsFlat(c) ? $"{s.LayerPrefix}-평지" : $"{s.LayerPrefix}-{c.DirectionCode}";
                    if (s.FillHatch || s.DrawEdges)
                    {
                        var tid = AddClosedPoly(tr, new List<(double x, double y)> { (t.a.x, t.a.y), (t.b.x, t.b.y), (t.c.x, t.c.y) }, lay);
                        if (s.FillHatch) TryAddHatch(tr, tid, "SOLID", 1.0, lay);
                        if (!s.DrawEdges && tr.GetObject(tid, OpenMode.ForWrite) is Entity te) te.Erase();
                    }
                    if (IsFlat(c)) continue;
                    double cadRad = (90.0 - c.AzimuthDeg) * Math.PI / 180.0;
                    double al = Math.Max(0.3, s.ArrowLength);
                    var p0 = new Point3d(c.Center.x - Math.Cos(cadRad) * al * 0.5, c.Center.y - Math.Sin(cadRad) * al * 0.5, 0);
                    var p1 = new Point3d(c.Center.x + Math.Cos(cadRad) * al * 0.5, c.Center.y + Math.Sin(cadRad) * al * 0.5, 0);
                    Acad.AddLine(tr, p0, p1, lay);
                }

                if (s.DrawTable)
                {
                    double maxX = triangles.Max(t => Math.Max(t.a.x, Math.Max(t.b.x, t.c.x)));
                    double maxY = triangles.Max(t => Math.Max(t.a.y, Math.Max(t.b.y, t.c.y)));
                    var tp = Acad.GetPoint("방위별 면적 집계표 삽입점 지정 (엔터 = 분석 범위 오른쪽 위): ");
                    var tablePt = tp ?? new Point3d(maxX + s.TextHeight * 4, maxY, 0);
                    double totalArea = Math.Max(1e-6, cells.Sum(x => x.Area2D));
                    var rows = new List<object[]>();
                    for (int d = 0; d < 8; d++)
                    {
                        var sel = cells.Where(x => !IsFlat(x) && x.DirectionIndex == d).ToList();
                        double a2 = sel.Sum(x => x.Area2D);
                        double avgSlope = a2 > 0 ? sel.Sum(x => x.SlopeDeg * x.Area2D) / a2 : 0;
                        rows.Add(new object[] { DrawMath.Compass8Kor[d], a2, a2 / totalArea * 100.0, avgSlope });
                    }
                    var flat = cells.Where(IsFlat).ToList();
                    double fa = flat.Sum(x => x.Area2D);
                    rows.Add(new object[] { "평지", fa, fa / totalArea * 100.0, fa > 0 ? flat.Sum(x => x.SlopeDeg * x.Area2D) / fa : 0 });
                    double allSlope = cells.Sum(x => x.SlopeDeg * x.Area2D) / totalArea;
                    rows.Add(new object[] { "합계", totalArea, 100.0, allSlope });
                    Tables.Draw(tr, tablePt, new[] { "방위", "평면면적(㎡)", "비율(%)", "면적가중 평균경사(°)" }, rows, s.TextHeight, s.LayerPrefix, 2);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n사면 방향 분석 완료: 삼각망 {cells.Count}개 분석.");
        }


        [CommandMethod("DAONCAD", "STTEMPDEV", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawTempShoringDev()
        {
            const string code = "STTEMPDEV";
            var s = SettingsStore.Load<StTempDevSettings>(code);
            if (SettingsDialog.Show(code, "가시설 전개도 그리기",
                    "지반선·굴착바닥선 또는 측점별 제원으로 H-PILE 엄지말뚝(근입장 포함)·토류판·띠장(Wale) 다단 전개도 및 물량 집계표를 작도합니다.", s,
                    new[] { new DialogAction("go", "가시설 전개도 작도") }) == null) return;

            var pt = Acad.GetPoint("가시설 전개도 기준점(좌측 하단) 지정: ");
            if (pt == null) return;

            var nodes = ParseTempDevNodes(s.DataSpec);
            var dev = DrawMath.BuildTempShoringDev(nodes, s.PileInterval, s.StrutInterval, s.EmbedDepth);
            if (dev.Nodes.Count < 2) return;

            double uH = 1000.0 / (s.HScale <= 0 ? 1000 : s.HScale);
            double uV = 1000.0 / (s.VScale <= 0 ? 1000 : s.VScale);
            double baseSta = dev.Nodes[0].Sta;
            double minEl = dev.Nodes.Min(n => n.ExcavEl - s.EmbedDepth);

            Point3d ToPt(double sta, double el) =>
                new Point3d(pt.Value.X + (sta - baseSta) * uH, pt.Value.Y + (el - minEl) * uV, 0);

            double InterpEl(double sta, bool ground)
            {
                if (sta <= dev.Nodes[0].Sta) return ground ? dev.Nodes[0].GroundEl : dev.Nodes[0].ExcavEl;
                for (int i = 0; i + 1 < dev.Nodes.Count; i++)
                {
                    if (sta <= dev.Nodes[i + 1].Sta + 1e-6)
                    {
                        double span = Math.Max(1e-6, dev.Nodes[i + 1].Sta - dev.Nodes[i].Sta);
                        double t = (sta - dev.Nodes[i].Sta) / span;
                        double v0 = ground ? dev.Nodes[i].GroundEl : dev.Nodes[i].ExcavEl;
                        double v1 = ground ? dev.Nodes[i + 1].GroundEl : dev.Nodes[i + 1].ExcavEl;
                        return v0 + (v1 - v0) * t;
                    }
                }
                var last = dev.Nodes[dev.Nodes.Count - 1];
                return ground ? last.GroundEl : last.ExcavEl;
            }

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 3);
                Acad.EnsureLayer(tr, s.Layer + "-H파일", 1);
                Acad.EnsureLayer(tr, s.Layer + "-띠장", 2);

                // 지반선 및 굴착선 폴리라인
                var groundPts = dev.Nodes.Select(p => new Point2d(ToPt(p.Sta, p.GroundEl).X, ToPt(p.Sta, p.GroundEl).Y)).ToList();
                var excavPts = dev.Nodes.Select(p => new Point2d(ToPt(p.Sta, p.ExcavEl).X, ToPt(p.Sta, p.ExcavEl).Y)).ToList();
                if (groundPts.Count >= 2) Acad.AddPolyline(tr, groundPts, s.Layer);
                if (excavPts.Count >= 2) Acad.AddPolyline(tr, excavPts, s.Layer);

                // H-PILE 엄지말뚝 작도
                double halfFlange = 0.12 * uH;
                double totalPileLen = 0;
                for (int i = 0; i < dev.PileStations.Count; i++)
                {
                    double pSta = dev.PileStations[i];
                    double gEl = InterpEl(pSta, true);
                    double eEl = InterpEl(pSta, false);
                    double tipEl = eEl - s.EmbedDepth;
                    totalPileLen += Math.Max(0, gEl - tipEl);

                    var top = ToPt(pSta, gEl);
                    var bot = ToPt(pSta, tipEl);
                    Acad.AddLine(tr, new Point3d(top.X - halfFlange, top.Y, 0), new Point3d(bot.X - halfFlange, bot.Y, 0), s.Layer + "-H파일");
                    Acad.AddLine(tr, new Point3d(top.X + halfFlange, top.Y, 0), new Point3d(bot.X + halfFlange, bot.Y, 0), s.Layer + "-H파일");
                }

                // 띠장(Wale/Strut) 다단 라인
                foreach (var sp in dev.StrutSpans)
                {
                    Acad.AddLine(tr, ToPt(sp.staA, sp.el), ToPt(sp.staB, sp.el), s.Layer + "-띠장");
                }

                if (s.DrawTable)
                {
                    var rows = new List<object[]>
                    {
                        new object[] { "H-PILE 엄지말뚝", $"{dev.PileStations.Count}본 (@{s.PileInterval:F1}m)", "m", Math.Round(totalPileLen, 2) },
                        new object[] { "토류판 (근입포함)", $"최대굴착 H={dev.MaxDepthM:F2}m", "㎡", dev.TotalAreaM2 },
                        new object[] { "띠장 (Wale)", $"수직간격 {s.StrutInterval:F1}m", "구간", dev.StrutSpans.Count },
                    };
                    Tables.Draw(tr, new Point3d(pt.Value.X, pt.Value.Y - s.TextHeight * 4.5, 0),
                        new[] { "공종", "규격/비고", "단위", "수량" }, rows, s.TextHeight, s.Layer, 2);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n가시설 전개도 작도 완료: H-PILE {dev.PileStations.Count}본, 전면적 {dev.TotalAreaM2:F1}㎡.");
        }

        private static List<DrawMath.TempDevNode> ParseTempDevNodes(string spec)
        {
            var list = new List<DrawMath.TempDevNode>();
            foreach (var raw in (spec ?? "").Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = raw.Split(':').Select(x => x.Trim()).ToArray();
                if (p.Length < 3) continue;
                var sta = Station.Parse(p[0], StationKind.Sta, 20);
                if (sta == null) continue;
                if (!double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double gEl)) continue;
                if (!double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double eEl)) continue;
                list.Add(new DrawMath.TempDevNode { Sta = sta.Value, GroundEl = gEl, ExcavEl = eEl });
            }
            return list;
        }

        // ── 15. STMSWALL (보강토옹벽 전개도·물량표 — DU031 derdBlkStu/WallTable 기반) ──

        [CommandMethod("DAONCAD", "STMSWALL", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawMsWallDev()
        {
            const string code = "STMSWALL";
            var s = SettingsStore.Load<StMsWallSettings>(code);
            if (SettingsDialog.Show(code, "보강토옹벽 전개도·물량표",
                    "측점별 기초고·계획고와 블록 단높이로 계단식 기초·상단 마감·노출/근입/전체 면적 물량표를 자동 작도합니다.", s,
                    new[] { new DialogAction("go", "보강토옹벽 작도") }) == null) return;

            var pt = Acad.GetPoint("보강토옹벽 전개도 기준점(좌측 하단) 지정: ");
            if (pt == null) return;

            var rawNodes = ParseWallNodes(s.DataSpec, 0)
                .Select(n => new DrawMath.MseWallNode { Sta = n.Sta, FoundEl = n.FoundEl, TopEl = n.TopEl })
                .ToList();
            var panels = DrawMath.BuildMseWallDev(rawNodes, s.BlockHeight, s.EmbedDepth, s.MaxPanelSpan);
            if (panels.Count == 0) return;

            double uH = 1000.0 / (s.HScale <= 0 ? 1000 : s.HScale);
            double uV = 1000.0 / (s.VScale <= 0 ? 1000 : s.VScale);
            double baseSta = panels[0].StartSta;
            double baseEl = panels.Min(c => c.StepFoundEl);

            Point3d ToPt(double sta, double el) =>
                new Point3d(pt.Value.X + (sta - baseSta) * uH, pt.Value.Y + (el - baseEl) * uV, 0);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 3);
                Acad.EnsureLayer(tr, s.Layer + "-블록줄눈", 8);
                Acad.EnsureLayer(tr, s.Layer + "-근입선", 1);

                foreach (var col in panels)
                {
                    var p0 = ToPt(col.StartSta, col.StepFoundEl);
                    var p1 = ToPt(col.EndSta, col.StepFoundEl);
                    var p2 = ToPt(col.EndSta, col.StepTopEl);
                    var p3 = ToPt(col.StartSta, col.StepTopEl);

                    AddClosedPoly(tr, new List<(double x, double y)>
                    {
                        (p0.X, p0.Y), (p1.X, p1.Y), (p2.X, p2.Y), (p3.X, p3.Y)
                    }, s.Layer);

                    // 근입 깊이 표시선
                    if (col.EmbedDepth > 0)
                    {
                        double embEl = col.StepFoundEl + col.EmbedDepth;
                        Acad.AddLine(tr, ToPt(col.StartSta, embEl), ToPt(col.EndSta, embEl), s.Layer + "-근입선");
                    }

                    // 수평 블록 단 줄눈
                    for (int k = 1; k < col.BlockCourses; k++)
                    {
                        double el = col.StepFoundEl + k * s.BlockHeight;
                        Acad.AddLine(tr, ToPt(col.StartSta, el), ToPt(col.EndSta, el), s.Layer + "-블록줄눈");
                    }

                    var mid = new Point3d((p0.X + p2.X) * 0.5, (p0.Y + p2.Y) * 0.5, 0);
                    Acad.AddText(tr, mid, s.TextHeight * 0.9,
                        $"H={col.TotalHeight:F2}m ({col.BlockCourses}단)\nA={col.TotalArea:F1}㎡", s.Layer, 0,
                        TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                }

                if (s.DrawTable)
                {
                    var rows = panels.Select(c => new object[]
                    {
                        $"{Station.Format(c.StartSta, StationKind.Sta, 20, 0)}~{Station.Format(c.EndSta, StationKind.Sta, 20, 0)}",
                        c.Length, c.TotalHeight, c.BlockCourses, c.ExposedArea, c.EmbedArea, c.TotalArea
                    }).ToList();
                    rows.Add(new object[]
                    {
                        "합계", panels.Sum(x => x.Length), Math.Round(panels.Average(x => x.TotalHeight), 2), "-",
                        panels.Sum(x => x.ExposedArea), panels.Sum(x => x.EmbedArea), panels.Sum(x => x.TotalArea)
                    });
                    Tables.Draw(tr, new Point3d(pt.Value.X, pt.Value.Y - s.TextHeight * 4.5, 0),
                        new[] { "구간", "연장(m)", "높이H(m)", "블록단수", "노출면적(㎡)", "근입면적(㎡)", "전체면적(㎡)" },
                        rows, s.TextHeight, s.Layer, 2);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n보강토옹벽 전개도 작도 완료: {panels.Count}구간, 총면적 {panels.Sum(x => x.TotalArea):F1}㎡.");
        }


        [CommandMethod("DAONCAD", "CVPIPENET", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawPipeNetwork()
        {
            const string code = "CVPIPENET";
            var s = SettingsStore.Load<CvPipeNetSettings>(code);
            if (!s.NoDialog && SettingsDialog.Show(code, "관로 평면·맨홀 일괄 작도",
                    "관로 중심 폴리라인을 따라 굴절점 위치에 맨홀을 자동 배치하고, 구간별 복선 관로·연장 문자·관로 조서를 일괄 작도합니다.", s,
                    new[] { new DialogAction("go", "관로·맨홀 일괄 작도") }) == null) return;

            var sel = Acad.PickCurve("관로 중심 폴리라인 또는 선 선택 (엔터 = 기본 경로 작도): ", allowNone: true);
            var verts = new List<(double x, double y)>();
            if (!sel.IsNull)
            {
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    if (tr.GetObject(sel, OpenMode.ForRead) is Polyline pl)
                    {
                        for (int i = 0; i < pl.NumberOfVertices; i++)
                        {
                            var p = pl.GetPoint2dAt(i);
                            verts.Add((p.X, p.Y));
                        }
                    }
                    else if (tr.GetObject(sel, OpenMode.ForRead) is Line ln)
                    {
                        verts.Add((ln.StartPoint.X, ln.StartPoint.Y));
                        verts.Add((ln.EndPoint.X, ln.EndPoint.Y));
                    }
                }
            }
            else
            {
                var p1 = Acad.GetPoint("관로 시점 지정: ");
                if (p1 == null) return;
                var p2 = Acad.GetPoint("관로 종점 지정: ", p1.Value) ?? new Point3d(p1.Value.X + 60, p1.Value.Y + 15, 0);
                verts.Add((p1.Value.X, p1.Value.Y));
                verts.Add(((p1.Value.X + p2.X) * 0.5, p1.Value.Y));
                verts.Add((p2.X, p2.Y));
            }

            var (manholes, spans) = DrawMath.BuildPipeNetwork(verts, s.MhPrefix, s.StartNo, s.PipeKind, s.DiaMm, s.SlopePct, s.Scale);
            if (manholes.Count < 2) return;

            double u = 1000.0 / (s.Scale <= 0 ? 1000 : s.Scale);
            double rMh = Math.Max(0.4, s.MhRadius) * u;
            double halfPipe = Math.Max(0.15, s.DiaMm / 2000.0) * u;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 4);
                Acad.EnsureLayer(tr, s.Layer + "-맨홀", 2);
                Acad.EnsureLayer(tr, s.Layer + "-문자", 7);

                foreach (var mh in manholes)
                {
                    var cpt = new Point3d(mh.x, mh.y, 0);
                    AlignDraw.Circle(tr, cpt, rMh, s.Layer + "-맨홀");
                    AlignDraw.Circle(tr, cpt, rMh * 0.75, s.Layer + "-맨홀");
                    Acad.AddText(tr, new Point3d(mh.x, mh.y + rMh + s.TextHeight * 0.4, 0), s.TextHeight,
                        mh.name, s.Layer + "-문자", 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                }

                foreach (var run in spans)
                {
                    double dx = run.P2.x - run.P1.x, dy = run.P2.y - run.P1.y;
                    double len = Math.Sqrt(dx * dx + dy * dy);
                    if (len < 1e-6) continue;
                    double ux = dx / len, uy = dy / len;
                    double nx = -uy, ny = ux;

                    double trim = Math.Min(rMh, len * 0.35);
                    var sPt = new Point3d(run.P1.x + ux * trim, run.P1.y + uy * trim, 0);
                    var ePt = new Point3d(run.P2.x - ux * trim, run.P2.y - uy * trim, 0);

                    Acad.AddLine(tr, sPt, ePt, s.Layer);
                    Acad.AddLine(tr, new Point3d(sPt.X + nx * halfPipe, sPt.Y + ny * halfPipe, 0),
                        new Point3d(ePt.X + nx * halfPipe, ePt.Y + ny * halfPipe, 0), s.Layer);
                    Acad.AddLine(tr, new Point3d(sPt.X - nx * halfPipe, sPt.Y - ny * halfPipe, 0),
                        new Point3d(ePt.X - nx * halfPipe, ePt.Y - ny * halfPipe, 0), s.Layer);

                    var mid = new Point3d((sPt.X + ePt.X) * 0.5 + nx * (halfPipe + s.TextHeight * 0.4),
                        (sPt.Y + ePt.Y) * 0.5 + ny * (halfPipe + s.TextHeight * 0.4), 0);
                    double ang = AlignDraw.Readable(Math.Atan2(dy, dx));
                    Acad.AddText(tr, mid, s.TextHeight * 0.9, run.Label, s.Layer + "-문자", ang,
                        TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                }

                if (s.DrawTable)
                {
                    var rows = spans.Select(r => new object[]
                    {
                        $"{r.FromMh} ~ {r.ToMh}", r.PipeKind, $"D{(int)r.DiaMm}", r.LengthM, r.SlopePct
                    }).ToList();
                    rows.Add(new object[] { "합계", s.PipeKind, $"맨홀 {manholes.Count}개소", spans.Sum(x => x.LengthM), s.SlopePct });
                    var p0 = manholes[0];
                    Tables.Draw(tr, new Point3d(p0.x, p0.y - rMh * 4 - s.TextHeight * 4, 0),
                        new[] { "구간(시점~종점)", "관종", "관경", "연장(m)", "경사(%)" }, rows, s.TextHeight, s.Layer, 2);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n관로 평면·맨홀 일괄 작도 완료: 맨홀 {manholes.Count}개소, 관로 {spans.Count}구간(총 {spans.Sum(x => x.LengthM):F2}m).");
        }


        [CommandMethod("DAONCAD", "CVDRAIN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawDrainLaterals()
        {
            const string code = "CVDRAIN";
            var s = SettingsStore.Load<CvDrainSettings>(code);
            if (SettingsDialog.Show(code, "배수설비 연결관·받이 작도 및 집계",
                    "본관 관로와 배수받이(오수·우수·집수정) 연결관 선분을 작도·선택하여 받이 심벌·연장 라벨 및 배수설비 집계표를 일괄 작성합니다.", s,
                    new[] { new DialogAction("go", "배수설비 작도 및 집계") }) == null) return;

            var sel = Acad.PickCurve("연결관 선분 선택 (엔터 = 두 점 지정 작도): ", allowNone: true);
            var segs = new List<((double x, double y) p1, (double x, double y) p2)>();

            if (!sel.IsNull)
            {
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    if (tr.GetObject(sel, OpenMode.ForRead) is Line ln)
                        segs.Add(((ln.StartPoint.X, ln.StartPoint.Y), (ln.EndPoint.X, ln.EndPoint.Y)));
                    else if (tr.GetObject(sel, OpenMode.ForRead) is Polyline pl && pl.NumberOfVertices >= 2)
                    {
                        for (int i = 0; i + 1 < pl.NumberOfVertices; i++)
                        {
                            var a = pl.GetPoint2dAt(i);
                            var b = pl.GetPoint2dAt(i + 1);
                            segs.Add(((a.X, a.Y), (b.X, b.Y)));
                        }
                    }
                }
            }
            else
            {
                var p1 = Acad.GetPoint("배수받이 시작점 지정: ");
                if (p1 == null) return;
                var p2 = Acad.GetPoint("본관 연결점 지정: ", p1.Value) ?? new Point3d(p1.Value.X + 6.0, p1.Value.Y - 4.0, 0);
                segs.Add(((p1.Value.X, p1.Value.Y), (p2.X, p2.Y)));
                segs.Add(((p1.Value.X + 10.0, p1.Value.Y), (p2.X + 10.0, p2.Y)));
            }

            var (items, totalLen) = DrawMath.BuildDrainTrapList(segs, s.Prefix, s.StartNo, s.TrapType, s.DiaMm, s.Scale);
            if (items.Count == 0) return;

            double u = 1000.0 / (s.Scale <= 0 ? 1000 : s.Scale);
            double halfBox = 0.35 * u;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 3);
                Acad.EnsureLayer(tr, s.Layer + "-받이", 2);

                foreach (var it in items)
                {
                    double tx = it.StartPt.x, ty = it.StartPt.y;
                    double jx = it.EndPt.x, jy = it.EndPt.y;

                    AddClosedPoly(tr, new List<(double x, double y)>
                    {
                        (tx - halfBox, ty - halfBox), (tx + halfBox, ty - halfBox),
                        (tx + halfBox, ty + halfBox), (tx - halfBox, ty + halfBox)
                    }, s.Layer + "-받이");
                    Acad.AddLine(tr, new Point3d(tx - halfBox, ty - halfBox, 0), new Point3d(tx + halfBox, ty + halfBox, 0), s.Layer + "-받이");

                    Acad.AddLine(tr, new Point3d(tx, ty, 0), new Point3d(jx, jy, 0), s.Layer);
                    AlignDraw.Circle(tr, new Point3d(jx, jy, 0), halfBox * 0.35, s.Layer);

                    var mid = new Point3d((tx + jx) * 0.5, (ty + jy) * 0.5, 0);
                    double ang = AlignDraw.Readable(Math.Atan2(jy - ty, jx - tx));
                    Acad.AddText(tr, mid, s.TextHeight * 0.9, it.Label, s.Layer, ang,
                        TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                }

                if (s.DrawTable)
                {
                    var rows = items.Select(l => new object[]
                    {
                        l.Id, l.TrapType, $"D{(int)l.DiaMm}", l.LengthM
                    }).ToList();
                    rows.Add(new object[] { "합계", $"{items.Count}개소", $"D{(int)s.DiaMm}", totalLen });
                    var p0 = items[0].StartPt;
                    Tables.Draw(tr, new Point3d(p0.x, p0.y - 8.0 * u, 0),
                        new[] { "설비번호", "받이종류", "관경", "연결관 연장(m)" }, rows, s.TextHeight, s.Layer, 2);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n배수설비 작도 완료: {s.TrapType} {items.Count}개소, 연결관 총연장 {totalLen:F2}m.");
        }

        internal static ObjectId AddClosedPoly(Transaction tr, IList<(double x, double y)> pts, string layer)
        {
            var pl = new Polyline();
            for (int i = 0; i < pts.Count; i++)
                pl.AddVertexAt(i, new Point2d(pts[i].x, pts[i].y), 0, 0, 0);
            pl.Closed = true;
            return Acad.Add(tr, pl, layer);
        }

        internal static void TryAddHatch(Transaction tr, ObjectId loopId, string pattern, double scale, string layer)
        {
            try
            {
                var h = new Hatch();
                Acad.Add(tr, h, layer);
                h.SetDatabaseDefaults();
                h.SetHatchPattern(HatchPatternType.PreDefined, pattern);
                h.PatternScale = Math.Max(0.05, scale);
                h.AppendLoop(HatchLoopTypes.Outermost, new ObjectIdCollection(new[] { loopId }));
                h.EvaluateHatch(true);
            }
            catch
            {
                // 패턴이 없는 환경에서는 외곽선만 유지
            }
        }
    }
}

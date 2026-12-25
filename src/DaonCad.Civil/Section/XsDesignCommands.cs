using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Alignment;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Section.XsDesignCommands))]

namespace DaonCad.Civil.Section
{
    public enum CutBenchMethod
    {
        [Label("시작·끝 점 직접 지정")] TwoPoints,
        [Label("지반선·성토선 교점 자동 인식")] AutoFill,
    }

    public sealed class XsCutSettings
    {
        [Setting("실행 방식", "실행 설정", Order = -30, Radio = true)]
        public CutBenchMethod Method { get; set; } = CutBenchMethod.TwoPoints;

        [Setting("성토선 레이어 (쉼표)", "실행 설정", Order = -30, EnableIf = "Method=AutoFill", Pick = PickKind.Layer)]
        public string FillLayers { get; set; } = "";

        [Setting("횡단 축척 (H)", "치수 설정", Order = -20, Options = "1000,500,200,100")]
        public double Scale { get; set; } = 1000;

        [Setting("층따기 높이 H (m)", "치수 설정", Order = -20)]
        public double Height { get; set; } = 0.5;

        [Setting("배수 경사 (%)", "치수 설정", Order = -20, Tip = "안쪽이 높게 (예: 4 = 4%)")]
        public double DrainPct { get; set; } = 4.0;

        [Setting("마지막 층 최소 높이 (m)", "치수 설정", Order = -20, Tip = "이보다 작으면 앞 층과 합침")]
        public double MinLastHeight { get; set; } = 0.2;

        [Setting("완만한 지반 제외 (1:N 이상)", "치수 설정", Order = -20, Tip = "0이면 모든 경사에 층따기 작성, 4면 1:4보다 완만한 구간 제외")]
        public double ExcludeN { get; set; } = 4.0;

        [Setting("층따기 레이어", "표기", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-횡단-층따기";

        [Setting("층따기 색상", "표기", Order = -10)]
        public int Color { get; set; } = 256;

        [Setting("Hidden 선으로 그리기", "표기", Order = -10, Tip = "해제하면 실선")]
        public bool Hidden { get; set; } = true;

        [Setting("Hidden 선 축척", "표기", Order = -10, EnableIf = "Hidden")]
        public double HiddenScale { get; set; } = 1.0;

        [Setting("일반부 그릴 때 노상, 노체 구분", "일반부", Order = -5, EnableIf = "Method=TwoPoints", Tip = "끝점 지정 후 노상선을 골라 노상·노체에서 층따기를 나눠 그린다")]
        public bool SplitSubgrade { get; set; }

        [Setting("절성경계부 맹암거 적용", "절성경계부", Order = -5)]
        public bool BlindDrain { get; set; } = true;

        [Setting("맹암거 폭 (m)", "절성경계부", Order = -5, EnableIf = "BlindDrain")]
        public double DrainWidth { get; set; } = 0.3;

        [Setting("맹암거 깊이 (m)", "절성경계부", Order = -5, EnableIf = "BlindDrain")]
        public double DrainDepth { get; set; } = 0.4;

        public double U => 1000.0 / (Scale <= 0 ? 1000 : Scale);
    }

    public enum DitchKind
    {
        [Label("V형 측구 (절토부 하단)")] VDitch,
        [Label("산마루 측구 (절토부 상단)")] BermDitch,
        [Label("V형 + 산마루 측구 동시")] Both,
    }

    public enum VDitchMode
    {
        [Label("사면 하단에 맞춰 설치")] SlopeToe,
        [Label("측구 끝을 지반에 맞춰 설치")] FitGround,
        [Label("지정 EL 설치")] FixedEl,
    }

    public enum DitchPlace
    {
        [Label("답구간 (측구 뒤 뚝쌓기)")] Paddy,
        [Label("답외구간")] NonPaddy,
    }

    public sealed class XsDitchSettings
    {
        [Setting("측구 종류", "실행 설정", Order = -30, Radio = true)]
        public DitchKind Kind { get; set; } = DitchKind.VDitch;

        [Setting("횡단 축척 (H)", "실행 설정", Order = -30, Options = "1000,500,200,100")]
        public double Scale { get; set; } = 1000;

        [Setting("설치 방식", "V형 측구", Order = -25, Radio = true, EnableIf = "Kind=VDitch|Both")]
        public VDitchMode VMode { get; set; } = VDitchMode.SlopeToe;

        [Setting("지정 경사(%) 이상만 퇴적 공간 설치", "V형 측구", Order = -25, EnableIf = "VMode=FitGround", Tip = "측구 끝을 지반에 맞출 때 지반이 이 경사보다 완만하면 퇴적 공간 없이 설치 (0 = 항상 설치)")]
        public double VSpaceMinPct { get; set; } = 10;

        [Setting("설치 장소", "V형 측구", Order = -25, Radio = true, EnableIf = "Kind=VDitch|Both")]
        public DitchPlace Place { get; set; } = DitchPlace.NonPaddy;

        [Setting("뚝쌓기 높이 (m)", "V형 측구", Order = -24, EnableIf = "Place=Paddy", Tip = "측구 윗면 기준 뚝 높이")]
        public double DykeHeight { get; set; } = 0.5;

        [Setting("뚝쌓기 윗폭 (m)", "V형 측구", Order = -24, EnableIf = "Place=Paddy")]
        public double DykeTop { get; set; } = 0.5;

        [Setting("뚝쌓기 경사 (1:N)", "V형 측구", Order = -24, EnableIf = "Place=Paddy")]
        public double DykeN { get; set; } = 1.5;

        [Setting("측구 뒤 깎기 경사 (1:N)", "V형 측구", Order = -24, EnableIf = "Kind=VDitch|Both")]
        public double VCutN { get; set; } = 1.0;

        [Setting("측구 뒤 쌓기 경사 (1:N)", "V형 측구", Order = -24, EnableIf = "Kind=VDitch|Both")]
        public double VFillN { get; set; } = 1.5;

        [Setting("퇴적 공간 폭 Ws (m)", "V형 측구", Order = -20, EnableIf = "Kind=VDitch|Both")]
        public double VSpace { get; set; } = 0.5;

        [Setting("윗폭 B (m)", "V형 측구", Order = -20, EnableIf = "Kind=VDitch|Both")]
        public double VWidth { get; set; } = 1.0;

        [Setting("깊이 D (m)", "V형 측구", Order = -20, EnableIf = "Kind=VDitch|Both")]
        public double VDepth { get; set; } = 0.5;

        [Setting("두께 T (m)", "V형 측구", Order = -20, EnableIf = "Kind=VDitch|Both")]
        public double VThick { get; set; } = 0.15;

        [Setting("사면 끝 이격 거리 (m)", "산마루 측구", Order = -15, EnableIf = "Kind=BermDitch|Both", Tip = "법견에서 바깥쪽으로 띄우는 거리")]
        public double BOffset { get; set; } = 0.5;

        [Setting("윗폭 Bt (m)", "산마루 측구", Order = -15, EnableIf = "Kind=BermDitch|Both")]
        public double BTopWidth { get; set; } = 0.9;

        [Setting("바닥폭 Bb (m)", "산마루 측구", Order = -15, EnableIf = "Kind=BermDitch|Both")]
        public double BBottomWidth { get; set; } = 0.3;

        [Setting("깊이 D (m)", "산마루 측구", Order = -15, EnableIf = "Kind=BermDitch|Both")]
        public double BDepth { get; set; } = 0.3;

        [Setting("두께 T (m)", "산마루 측구", Order = -15, EnableIf = "Kind=BermDitch|Both")]
        public double BThick { get; set; } = 0.15;

        [Setting("바깥 연결 깎기 경사 (1:N)", "산마루 측구", Order = -15, EnableIf = "Kind=BermDitch|Both")]
        public double BCutN { get; set; } = 1.0;

        [Setting("바깥 연결 쌓기 경사 (1:N)", "산마루 측구", Order = -15, EnableIf = "Kind=BermDitch|Both")]
        public double BFillN { get; set; } = 1.5;

        [Setting("라운딩 적용 (L = 1.0m 사거리)", "산마루 측구", Order = -14, EnableIf = "Kind=BermDitch|Both", Tip = "산마루 측구 뒤 깎기 사면과 지반이 만나는 곳")]
        public bool BRound { get; set; }

        [Setting("라운딩 길이 L (m)", "산마루 측구", Order = -14, EnableIf = "BRound")]
        public double BRoundL { get; set; } = 1.0;

        [Setting("라운딩 후 계획선 Trim", "산마루 측구", Order = -14, EnableIf = "BRound")]
        public bool BTrim { get; set; } = true;

        [Setting("선(Line)으로 폭파", "산마루 측구", Order = -14, EnableIf = "BRound", Tip = "해제하면 라운딩 선을 폴리선으로")]
        public bool BExplode { get; set; }

        [Setting("토공 산출용 측구 상단 임시선 작성", "표기", Order = -10, Tip = "구조물 레이어를 꺼도 토공 면적을 구할 수 있게 측구 윗면을 잇는 선")]
        public bool TempLine { get; set; }

        [Setting("임시선 레이어", "표기", Order = -10, EnableIf = "TempLine", Pick = PickKind.Layer)]
        public string TempLayer { get; set; } = "DC-횡단-토공임시";

        [Setting("측구 레이어", "표기", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-횡단-측구";

        public double U => 1000.0 / (Scale <= 0 ? 1000 : Scale);
    }

    public enum RoundShape
    {
        [Label("라운딩 분할 (폴리선)")] Polyline,
        [Label("분할 안 함 (호 Arc)")] Arc,
        [Label("라운딩 분할 + 선(Line)으로 폭파")] Lines,
    }

    public enum RoundMethod
    {
        [Label("라운딩 거리 지정 (실행 중 거리 입력 또는 두 점)")] Distance,
        [Label("지반선쪽 수평거리 L (호 + 짧은 직선)")] Horizontal,
        [Label("지반선쪽 사거리 L (호, fillet)")] Slant,
    }

    public sealed class XsRoundSettings
    {
        [Setting("라운딩 방식", "라운딩 설정", Order = -25, Radio = true)]
        public RoundMethod Method { get; set; } = RoundMethod.Slant;

        [Setting("횡단 축척 (H)", "라운딩 설정", Order = -20, Options = "1000,500,200,100")]
        public double Scale { get; set; } = 1000;

        [Setting("라운딩 거리 L (m, 설계 기준 1.0)", "라운딩 설정", Order = -20, Tip = "사면 꼭대기(법견)에서 사면·지반 쪽으로 물러나는 거리. '거리 지정'은 실행 중 기본값")]
        public double TangentLength { get; set; } = 1.0;

        [Setting("작성 객체", "라운딩 설정", Order = -20, Radio = true)]
        public RoundShape Shape { get; set; } = RoundShape.Polyline;

        [Setting("분할 간격 (m)", "라운딩 설정", Order = -20, EnableIf = "Shape=Polyline|Lines")]
        public double Step { get; set; } = 0.1;

        [Setting("라운딩 후 계획선 Trim", "라운딩 설정", Order = -20, Tip = "사면 계획선 끝을 라운딩 시작점으로 자른다")]
        public bool TrimSlope { get; set; } = true;

        [Setting("사면 계획선 레이어 따르기", "표기", Order = -10)]
        public bool FollowSlopeLayer { get; set; } = true;

        [Setting("라운딩 레이어", "표기", Order = -10, Pick = PickKind.Layer, EnableIf = "!FollowSlopeLayer")]
        public string Layer { get; set; } = "DC-횡단-라운딩";

        public double U => 1000.0 / (Scale <= 0 ? 1000 : Scale);
    }

    public enum XsGridScope
    {
        [Label("횡단 하나씩")] Single,
        [Label("횡단 일괄 인식")] Batch,
    }

    public enum XsGridSide
    {
        [Label("왼쪽")] Left,
        [Label("오른쪽")] Right,
        [Label("양쪽 모두")] Both,
        [Label("표기 안 함")] None,
    }

    public enum XsGridArea
    {
        [Label("고정 크기 (중심선에서 좌·우 폭, 상·하 높이)")] Fixed,
        [Label("사각 영역 지정 (두 점)")] Rect,
        [Label("폐합된 폴리선 객체 선택")] Poly,
    }

    public sealed class XsGridSettings : XsScanSettings
    {
        [Setting("실행 방식", "실행 설정", Order = -40, Radio = true)]
        public XsGridScope Scope { get; set; } = XsGridScope.Single;

        [Setting("Grid 범위", "실행 설정", Order = -40, Radio = true, EnableIf = "Scope=Single")]
        public XsGridArea Area2 { get; set; } = XsGridArea.Fixed;

        [Setting("닫힌 폴리선 경계 안만 그리기", "실행 설정", Order = -40, EnableIf = "Scope=Single", Tip = "Grid 범위 '폐합 폴리선'과 같다 (이전 설정 호환)")]
        public bool UseClipPoly { get; set; }

        [Setting("지반선 범위만큼 넓히기", "그리드 범위", Order = -20, Tip = "해제하면 좌·우 폭, 상·하 높이 그대로 고정 크기")]
        public bool FitGround { get; set; } = true;

        [Setting("그린 후 맨 뒤로 보내기", "실행 설정", Order = -40)]
        public bool SendBack { get; set; } = true;

        [Setting("좌측 폭 (m)", "그리드 범위", Order = -20)]
        public double LeftWidth { get; set; } = 20;

        [Setting("우측 폭 (m)", "그리드 범위", Order = -20)]
        public double RightWidth { get; set; } = 20;

        [Setting("하단 여유 높이 (m)", "그리드 범위", Order = -20)]
        public double BottomMargin { get; set; } = 2;

        [Setting("상단 여유 높이 (m)", "그리드 범위", Order = -20)]
        public double TopMargin { get; set; } = 5;

        [Setting("가로 주간격 (m)", "간격·표기", Order = -15)]
        public double MajorX { get; set; } = 5;

        [Setting("가로 보조간격 (m, 0=없음)", "간격·표기", Order = -15)]
        public double MinorX { get; set; } = 1;

        [Setting("세로 주간격 EL (m)", "간격·표기", Order = -15)]
        public double MajorY { get; set; } = 5;

        [Setting("세로 보조간격 EL (m, 0=없음)", "간격·표기", Order = -15)]
        public double MinorY { get; set; } = 1;

        [Setting("가로 거리 수치 표기", "간격·표기", Order = -15)]
        public bool ShowXLabel { get; set; } = true;

        [Setting("세로 EL 수치 위치", "간격·표기", Order = -15)]
        public XsGridSide YLabelSide { get; set; } = XsGridSide.Left;

        [Setting("좌측 거리는 − 표기", "간격·표기", Order = -15)]
        public bool LeftNegative { get; set; } = true;

        [Setting("문자 높이 (축척 1000 기준)", "간격·표기", Order = -15, Pick = PickKind.TextHeight, Tip = "횡단 축척에 맞춰 배수 적용")]
        public double TextHeight { get; set; } = 0.8;

        [Setting("문자 글꼴 (스타일)", "간격·표기", Order = -15, Pick = PickKind.TextStyle)]
        public string TextStyle { get; set; } = "";

        [Setting("문자 폭", "간격·표기", Order = -15)]
        public double TextWidth { get; set; } = 1.0;

        [Setting("주 Grid 선종류", "레이어", Order = -10, Tip = "Continuous = 실선. 예: HIDDEN, DASHED")]
        public string MajorLinetype { get; set; } = "Continuous";

        [Setting("주 Grid 선 축척", "레이어", Order = -10)]
        public double MajorLtScale { get; set; } = 1.0;

        [Setting("보조 Grid 선종류", "레이어", Order = -10)]
        public string MinorLinetype { get; set; } = "Continuous";

        [Setting("보조 Grid 선 축척", "레이어", Order = -10)]
        public double MinorLtScale { get; set; } = 1.0;

        [Setting("주그리드 레이어", "레이어", Order = -10, Pick = PickKind.Layer)]
        public string MajorLayer { get; set; } = "DC-횡단-그리드주";

        [Setting("보조그리드 레이어", "레이어", Order = -10, Pick = PickKind.Layer)]
        public string MinorLayer { get; set; } = "DC-횡단-그리드부";

        [Setting("문자 레이어", "레이어", Order = -10, Pick = PickKind.Layer)]
        public string TextLayer { get; set; } = "DC-횡단-그리드문자";
    }

    public enum XsWidthTarget
    {
        [Label("지반선 좌·우 끝")] Ground,
        [Label("지정 레이어(사면·계획선) 좌·우 끝")] Layer,
    }

    public enum XsMarginMode
    {
        [Label("여유 폭 입력 안 함")] None,
        [Label("측점마다 여유 폭 입력")] PerStation,
        [Label("모두 같은 여유 폭")] Same,
    }

    public sealed class XsWidthSettings : XsPlanSettings
    {
        [Setting("사면 끝 점만 입력", "엑셀에 폭 입력", Order = -45, Tip = "해제하면 한쪽에 여러 점 (엔터까지 반복)")]
        public bool OnlyEnd { get; set; } = true;

        [Setting("입력·표기 방향", "엑셀에 폭 입력", Order = -45, Radio = true)]
        public XsSide Side { get; set; } = XsSide.Both;

        [Setting("거리 산출 소수 자리", "엑셀에 폭 입력", Order = -45)]
        public int WidthDecimals { get; set; } = 2;

        [Setting("여유 폭", "엑셀에 폭 입력", Order = -45, Radio = true, Tip = "여유 폭은 한 단면의 맨 마지막 점에만 더한다")]
        public XsMarginMode MarginMode { get; set; } = XsMarginMode.None;

        [Setting("폭 자료를 CSV 파일에서", "엑셀폭 선형에 그리기", Order = -44, Tip = "해제하면 열린 엑셀에서 범위 선택. 형식: 측점, [좌/우], 거리")]
        public bool FromFile { get; set; }

        [Setting("외곽선만 그리기", "엑셀폭 선형에 그리기", Order = -44, Tip = "해제하면 측점마다 중심에서 경계까지 수직선도")]
        public bool OutlineOnly { get; set; } = true;

        [Setting("측점 사이 분할", "엑셀폭 선형에 그리기", Order = -44)]
        public bool Divide { get; set; }

        [Setting("분할 개수", "엑셀폭 선형에 그리기", Order = -44, EnableIf = "Divide")]
        public int DivideN { get; set; } = 4;

        [Setting("폭 산출 대상", "폭 산출", Order = -40, Radio = true)]
        public XsWidthTarget Target { get; set; } = XsWidthTarget.Ground;

        [Setting("대상 레이어 (쉼표)", "폭 산출", Order = -40, EnableIf = "Target=Layer", Pick = PickKind.Layer)]
        public string TargetLayers { get; set; } = "";

        [Setting("여유 폭 추가 (m)", "폭 산출", Order = -40, Tip = "좌·우 폭에 더할 여유 거리 (예: 용지 여유 0.5m). 엑셀에 폭 입력의 \"모두 같은 여유 폭\" 값으로도 쓴다")]
        public double Margin { get; set; } = 0.0;

        [Setting("횡단면도에 좌·우 폭 표기", "출력", Order = -20)]
        public bool MarkOnXs { get; set; } = true;

        [Setting("평면 선형에 좌·우 경계선 그리기", "출력", Order = -20)]
        public bool DrawOnPlan { get; set; } = true;

        [Setting("도면에 폭 집계표 그리기", "출력", Order = -20)]
        public bool DrawTable { get; set; } = true;

        [Setting("CSV 파일로 내보내기", "출력", Order = -20)]
        public bool ExportCsv { get; set; }

        [Setting("문자 높이", "출력", Order = -20, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.0;

        [Setting("경계선 레이어", "출력", Order = -20, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-횡단-경계";
    }

    public enum XsFbOutput
    {
        [Label("CSV 파일 저장")] Csv,
        [Label("엑셀로 보내기")] Excel,
        [Label("도면 표로 그리기")] Table,
        [Label("도면에 작성 (지반 꺾인 점마다 거리/높이)")] Label,
        [Label("누가거리·지반고·최심 엑셀")] Summary,
    }

    public enum XsFbForm
    {
        [Label("지반 중심 기준 좌, 우 구분")] Split,
        [Label("지반 중심 기준 1열로")] CenterColumn,
        [Label("지반 왼쪽부터 1열로")] LeftColumn,
        [Label("지반 중심 기준 1행으로")] CenterRow,
    }

    public enum XsFbLabel
    {
        [Label("거리/EL")] DistEl,
        [Label("거리")] Dist,
        [Label("EL")] El,
    }

    public sealed class XsFbSettings : XsScanSettings
    {
        [Setting("실행 방식", "실행 설정", Order = -40, Radio = true)]
        public XsGridScope Scope { get; set; } = XsGridScope.Batch;

        [Setting("출력 방식", "실행 설정", Order = -40, Radio = true)]
        public XsFbOutput Output { get; set; } = XsFbOutput.Csv;

        [Setting("거리/높이", "야장 형식", Order = -20, Radio = true, Tip = "절대 거리 = 중심에서 거리, 상대 = 앞 점과의 차. 절대 지반고 = EL, 상대 = 앞 점과의 높이 차")]
        public XsValues Values { get; set; } = XsValues.AbsCenter;

        [Setting("양식", "야장 형식", Order = -20, Radio = true, Tip = "좌·우 구분·중심 기준 1열·왼쪽부터 1열은 '종단, 횡단 그리기(XSD)'로 다시 읽을 수 있다")]
        public XsFbForm Form { get; set; } = XsFbForm.CenterColumn;

        [Setting("횡단 좌측 거리는 음수(-) 표기", "야장 형식", Order = -20)]
        public bool LeftNegative { get; set; }

        [Setting("측점 문자 표기된대로 내보내기", "야장 형식", Order = -20, Tip = "해제하면 측점을 거리로 바꿔 내보냄 (1+020.000 → 1020)")]
        public bool StaAsText { get; set; } = true;

        [Setting("측점 사이 여유 행", "야장 형식", Order = -20)]
        public int GapRows { get; set; }

        [Setting("도면 표기", "도면에 작성", Order = -15, Radio = true, EnableIf = "Output=Label")]
        public XsFbLabel Label { get; set; } = XsFbLabel.DistEl;

        [Setting("머리말 (거리 또는 EL만 표기할 때)", "도면에 작성", Order = -15, EnableIf = "Output=Label")]
        public string Prefix { get; set; } = "";

        [Setting("문자 높이", "도면에 작성", Order = -15, EnableIf = "Output=Label", Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.0;

        [Setting("문자 각도 (도)", "도면에 작성", Order = -15, EnableIf = "Output=Label")]
        public double TextAngle { get; set; } = 90;

        [Setting("글꼴 (문자 스타일)", "도면에 작성", Order = -15, EnableIf = "Output=Label", Pick = PickKind.TextStyle)]
        public string TextStyle { get; set; } = "";

        [Setting("문자 레이어", "도면에 작성", Order = -15, EnableIf = "Output=Label", Pick = PickKind.Layer)]
        public string LabelLayer { get; set; } = "DC-횡단-야장";

        [Setting("거리 소수 자리", "야장 형식", Order = -20)]
        public int DistDecimals { get; set; } = 2;

        [Setting("높이 소수 자리", "야장 형식", Order = -20)]
        public int ZDecimals { get; set; } = 2;
    }

    public enum XsSlopeMode
    {
        [Label("지반 높이로 절·성토 자동 판별")] Auto,
        [Label("깎기(절토) 사면")] Cut,
        [Label("쌓기(성토) 사면")] Fill,
    }

    public sealed class XsSlopeSettings
    {
        [Setting("사면 구분", "실행 설정", Order = -30, Radio = true)]
        public XsSlopeMode Mode { get; set; } = XsSlopeMode.Auto;

        [Setting("횡단 축척 (H)", "실행 설정", Order = -30, Options = "1000,500,200,100")]
        public double Scale { get; set; } = 1000;

        [Setting("소단 높이 기준", "실행 설정", Order = -30, Radio = true, Tip = "절대 사면은 실행 중 도로 중심(계획고) 점을 지정한다")]
        public XsSlopeBase Base { get; set; } = XsSlopeBase.Relative;

        [Setting("절토 단별 경사 1:N (쉼표)", "절토 사면", Order = -20, Tip = "1단,2단,3단... (예: 1.0,1.2,1.5)")]
        public string CutRatios { get; set; } = "1.0,1.2,1.5";

        [Setting("절토 소단 높이 (m, 0=없음)", "절토 사면", Order = -20)]
        public double CutBermH { get; set; } = 5.0;

        [Setting("절토 소단 폭 (m)", "절토 사면", Order = -20)]
        public double CutBermW { get; set; } = 1.0;

        [Setting("절토 소단 경사 (%)", "절토 사면", Order = -20)]
        public double CutBermPct { get; set; } = 4.0;

        [Setting("성토 단별 경사 1:N (쉼표)", "성토 사면", Order = -15, Tip = "1단,2단... (예: 1.5,1.8)")]
        public string FillRatios { get; set; } = "1.5,1.8";

        [Setting("성토 소단 높이 (m, 0=없음)", "성토 사면", Order = -15)]
        public double FillBermH { get; set; } = 5.0;

        [Setting("성토 소단 폭 (m)", "성토 사면", Order = -15)]
        public double FillBermW { get; set; } = 1.5;

        [Setting("성토 소단 경사 (%)", "성토 사면", Order = -15)]
        public double FillBermPct { get; set; } = 4.0;

        [Setting("마지막 단 최소 높이 (m)", "표기", Order = -10)]
        public double MinLastHeight { get; set; } = 1.0;

        [Setting("1:N 경사 문자 표기", "표기", Order = -10)]
        public bool WriteText { get; set; } = true;

        [Setting("문자 높이", "표기", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.8;

        [Setting("사면 레이어", "표기", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-횡단-사면";

        public double U => 1000.0 / (Scale <= 0 ? 1000 : Scale);
    }

    public enum XsSlopeBase
    {
        [Label("상대 사면 (사면 시작점 기준)")] Relative,
        [Label("절대 사면 (도로 중심 계획고 기준)")] Absolute,
    }

    public enum XsDevHeightMode
    {
        [Label("사면 경사 길이(비탈면장)로 전개")] SlopeLength,
        [Label("수직 높이차(직고)로 전개")] Vertical,
    }

    public enum XsDevSide
    {
        [Label("우측 사면")] Right,
        [Label("좌측 사면")] Left,
    }

    public sealed class XsSlopeDevSettings : XsScanSettings
    {
        [Setting("전개 방향", "전개 설정", Order = -40, Radio = true)]
        public XsDevSide Side { get; set; } = XsDevSide.Right;

        [Setting("소단 판단 경사 (%)", "엑셀로 내보내기·그리기", Order = -42, Tip = "사면 선이 이 경사 이하면 소단으로 본다 (깎기 소단 보통 4%)")]
        public double BermPct { get; set; } = 5;

        [Setting("거리 산출 소수 자리", "엑셀로 내보내기·그리기", Order = -42)]
        public int DistDecimals { get; set; } = 3;

        [Setting("사면 자료를 CSV 파일에서", "엑셀로 내보내기·그리기", Order = -42, Tip = "해제하면 열린 엑셀에서 범위 선택. 형식: 측점, 점, 수평거리, EL")]
        public bool FromFile { get; set; }

        [Setting("높이 산출 기준", "전개 설정", Order = -40, Radio = true)]
        public XsDevHeightMode HeightMode { get; set; } = XsDevHeightMode.SlopeLength;

        [Setting("사면선 레이어 (쉼표, 비우면 선택)", "전개 설정", Order = -40, Pick = PickKind.Layer)]
        public string SlopeLayers { get; set; } = "DC-횡단-사면";

        [Setting("전개도 가로 축척 (연장)", "축척·표기", Order = -20, Options = "1000,500,200,100")]
        public double DevHScale { get; set; } = 1000;

        [Setting("전개도 세로 축척 (높이)", "축척·표기", Order = -20, Options = "1000,500,200,100")]
        public double DevVScale { get; set; } = 200;

        [Setting("하단 측점·높이 표 그리기", "축척·표기", Order = -20)]
        public bool DrawTable { get; set; } = true;

        [Setting("문자 높이", "축척·표기", Order = -20, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.5;

        [Setting("전개도 레이어", "축척·표기", Order = -20, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-횡단-전개도";

        public double DevUH => 1000.0 / (DevHScale <= 0 ? 1000 : DevHScale);
        public double DevUV => 1000.0 / (DevVScale <= 0 ? 1000 : DevVScale);
    }

    /// <summary>
    /// 횡단 2차 설계·유틸 명령 8개:
    /// XSCUT(CUT) 층따기, XSDITCH 측구, XSRND 라운딩, XSGRID 그리드,
    /// XSWID 횡단 경계, XSFB 야장 추출, XSSL 사면 그리기, XSSR 사면 전개도.
    /// </summary>
    public sealed class XsDesignCommands
    {
        // ── XSCUT (CUT: 횡단면도 층따기) ──────────────────

        [CommandMethod("DAONCAD", "XSCUT", CommandFlags.Modal)]
        public void BenchCut()
        {
            const string code = "XSCUT";
            var s = SettingsStore.Load<XsCutSettings>(code);
            var mode = SettingsDialog.Show(code, "횡단면도 층따기",
                    "비탈지반 위 성토 구간에 층따기(계단식) 폴리선을 작성합니다. 두 점 지정 또는 성토선 교점 자동 인식을 지원합니다.", s,
                    new[] { new DialogAction("go", "일반부"), new DialogAction("BND", "절성경계부") });
            if (mode == null) return;

            double u = s.U, h = s.Height * u, minH = s.MinLastHeight * u, drain = s.DrainPct / 100.0;
            int total = 0;

            if (s.Method == CutBenchMethod.AutoFill && mode == "go")
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n지반선과 성토선 폴리선들을 선택하세요: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE") }));
                if (r.Status != PromptStatus.OK) return;
                var fillFilter = new HashSet<string>((s.FillLayers ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, s.Layer, 3);
                    var curves = r.Value.GetObjectIds().Select(id => (id, c: tr.GetObject(id, OpenMode.ForRead) as Curve)).Where(x => x.c != null).ToList();
                    var fills = fillFilter.Count > 0 ? curves.Where(x => fillFilter.Contains(x.c.Layer)).ToList() : curves;
                    var grounds = fillFilter.Count > 0 ? curves.Where(x => !fillFilter.Contains(x.c.Layer)).ToList() : curves;
                    foreach (var gr in grounds)
                    {
                        var gpts = XsScan.CurvePts(tr, gr.id);
                        if (gpts == null || gpts.Count < 2) continue;
                        foreach (var fl in fills)
                        {
                            if (fl.id == gr.id) continue;
                            var fpts = XsScan.CurvePts(tr, fl.id);
                            if (fpts == null || fpts.Count < 2) continue;
                            double xa = Math.Max(gpts[0].x, fpts[0].x), xb = Math.Min(gpts[gpts.Count - 1].x, fpts[fpts.Count - 1].x);
                            if (xb - xa <= 1e-3) continue;
                            var ym = XsMath.YAt(gpts, (xa + xb) / 2);
                            var fm = XsMath.YAt(fpts, (xa + xb) / 2);
                            if (ym == null || fm == null || fm.Value <= ym.Value + 1e-3) continue;
                            foreach (var chain in XsMath.Bench(gpts, xa, xb, h, drain, minH, s.ExcludeN))
                            {
                                CutLine(tr, chain, s);
                                total++;
                            }
                        }
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Write($"\n층따기 {total}개 구간 작성 완료.");
                return;
            }

            while (true)
            {
                var gid = Acad.PickCurve("지반선 선택 (끝내려면 엔터): ", allowNone: true);
                if (gid.IsNull) break;
                var p1 = Acad.GetPoint("층따기 시작점 지정: ");
                if (p1 == null) break;
                var p2 = Acad.GetPoint(mode == "BND" ? "층따기 끝점 지정 (노상, 노체 구분점): " : "층따기 끝점 지정: ");
                if (p2 == null) break;
                ObjectId subId = ObjectId.Null, paveId = ObjectId.Null;
                if (mode == "BND") { paveId = Acad.PickCurve("포장 하단 선 선택: "); if (paveId.IsNull) break; }
                else if (s.SplitSubgrade) { subId = Acad.PickCurve("노상선 선택 (엔터 = 나누지 않음): ", allowNone: true); }
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, s.Layer, 3);
                    var gpts = XsScan.CurvePts(tr, gid);
                    if (gpts != null && gpts.Count >= 2)
                    {
                        double xa = p1.Value.X, xb = p2.Value.X;
                        var cuts = new List<double> { xa, xb };
                        if (!subId.IsNull)
                        {
                            var sp = XsScan.CurvePts(tr, subId);
                            var xs = sp == null ? null : XsMath.CrossX(gpts, sp, Math.Min(xa, xb), Math.Max(xa, xb));
                            if (xs.HasValue) cuts.Insert(1, xs.Value);
                        }
                        for (int i = 0; i + 1 < cuts.Count; i++)
                            foreach (var chain in XsMath.Bench(gpts, cuts[i], cuts[i + 1], h, drain, minH, s.ExcludeN))
                            {
                                CutLine(tr, chain, s);
                                total++;
                            }
                        if (mode == "BND")
                        {
                            // 노상·노체 구분점(지반 위)에서 포장 하단 선의 끝(깎기 쪽)까지 선 + 맹암거
                            var pp = XsScan.CurvePts(tr, paveId);
                            var b = (x: xb, y: XsMath.YAt(gpts, xb) ?? p2.Value.Y);
                            int side = xb >= xa ? 1 : -1;
                            if (pp != null && pp.Count >= 2)
                            {
                                var e = side > 0 ? pp.OrderBy(q => q.x).Last() : pp.OrderBy(q => q.x).First();
                                CutLine(tr, new List<(double x, double y)> { b, e }, s);
                                if (s.BlindDrain)
                                {
                                    double w = s.DrainWidth * u, d = s.DrainDepth * u;
                                    double x2 = b.x + side * w, yTop = b.y + (e.y - b.y) * (x2 - b.x) / (Math.Abs(e.x - b.x) < 1e-9 ? 1 : e.x - b.x);
                                    var box = new List<Point2d> { new Point2d(b.x, b.y), new Point2d(b.x, b.y - d), new Point2d(x2, b.y - d), new Point2d(x2, yTop) };
                                    var bid = Acad.AddPolyline(tr, box, s.Layer);
                                    var bp = (Polyline)tr.GetObject(bid, OpenMode.ForWrite);
                                    bp.Closed = true;
                                    if (s.Color != 256) bp.ColorIndex = s.Color;
                                }
                                total++;
                            }
                        }
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            if (total > 0) Acad.Write($"\n층따기 {total}개 구간 작성 완료.");
        }

        /// <summary>EL 숫자 입력, 엔터면 도면 문자에서 숫자 선택</summary>
        private static double? AskEl(string msg)
        {
            var r = Acad.Ed.GetString(new PromptStringOptions("\n" + msg) { AllowSpaces = false });
            if (r.Status != PromptStatus.OK) return null;
            if (double.TryParse(r.StringResult, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)) return v;
            var (id, text, _) = Alignment.AlignDraw.PickText("EL 문자 선택: ");
            if (id.IsNull) return null;
            var n = SectionMath.LastNumber(text);
            if (n == null) Acad.Write("\n숫자가 없습니다.");
            return n;
        }

        /// <summary>층따기 선: 레이어·색상·Hidden 선 축척</summary>
        private static void CutLine(Transaction tr, List<(double x, double y)> pts, XsCutSettings s)
        {
            var id = Acad.AddPolyline(tr, pts.Select(p => new Point2d(p.x, p.y)).ToList(), s.Layer);
            var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
            if (s.Color != 256) e.ColorIndex = s.Color;
            if (s.Hidden)
            {
                ExcelProfileCommand.SetLinetype(tr, e, "HIDDEN");
                e.LinetypeScale = Math.Max(1e-6, s.HiddenScale);
            }
        }

        // ── XSDITCH (V형, 산마루 측구 설치) ───────────

        [CommandMethod("DAONCAD", "XSDITCH", CommandFlags.Modal)]
        public void DrawDitch()
        {
            const string code = "XSDITCH";
            var s = SettingsStore.Load<XsDitchSettings>(code);
            if (SettingsDialog.Show(code, "V형, 산마루 측구 설치",
                    "절토 사면 하단에 V형 측구를, 사면 상단(법견)에 산마루 측구와 지반 연결선을 그립니다.", s,
                    new[] { new DialogAction("go", "측구 설치") }) == null) return;

            double u = s.U;
            int count = 0;
            bool doV = s.Kind == DitchKind.VDitch || s.Kind == DitchKind.Both, doB = s.Kind == DitchKind.BermDitch || s.Kind == DitchKind.Both;
            while (true)
            {
                var sid = Acad.PickCurve("사면 계획선 선택 (끝내려면 엔터): ", allowNone: true);
                if (sid.IsNull) break;
                var gid = Acad.PickCurve("지반선 선택 (엔터 = 지반 없이): ", allowNone: true);
                double? setY = null;
                if (doV && s.VMode == VDitchMode.FixedEl)
                {
                    var bEl = AskEl("기준점 EL 입력 (엔터 = 도면 문자 선택): ");
                    if (bEl == null) break;
                    var bp = Acad.GetPoint("기준점 지정: ");
                    if (bp == null) break;
                    var el = AskEl("측구 설치 EL 입력 (엔터 = 도면 문자 선택): ");
                    if (el == null) break;
                    setY = bp.Value.Y + (el.Value - bEl.Value) * u;
                }

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, s.Layer, 4);
                    if (s.TempLine) Acad.EnsureLayer(tr, s.TempLayer, 8);
                    var spts = XsScan.CurvePts(tr, sid);
                    var gpts = !gid.IsNull ? XsScan.CurvePts(tr, gid) : null;
                    if (gpts != null && gpts.Count < 2) gpts = null;
                    if (spts != null && spts.Count >= 2)
                    {
                        var first = spts[0];
                        var last = spts[spts.Count - 1];
                        bool rightSlope = last.y >= first.y;
                        var toe = rightSlope ? first : last;
                        var top = rightSlope ? last : first;
                        int side = rightSlope ? 1 : -1;
                        void Pl(List<(double x, double y)> pts, string layer = null) => Acad.AddPolyline(tr, pts.Select(p => new Point2d(p.x, p.y)).ToList(), layer ?? s.Layer);

                        if (doV)
                        {
                            // 측구 시작점 (퇴적 공간 안쪽 위). 사면 하단 = 사면 끝, 지반 맞춤·지정 EL = 사면 하단 구간 연장선 위
                            var near = rightSlope ? spts[1] : spts[spts.Count - 2];
                            double ws = s.VSpace * u, b = s.VWidth * u;
                            (double x, double y) o = toe;
                            if (s.VMode == VDitchMode.FixedEl && setY.HasValue)
                                o = XsMath.AtY(toe, (near.x - toe.x, near.y - toe.y), setY.Value) ?? (toe.x, setY.Value);
                            else if (s.VMode == VDitchMode.FitGround && gpts != null)
                            {
                                var g0 = XsMath.YAt(gpts, toe.x - side * (ws + b));
                                double slope = g0.HasValue ? Math.Abs((XsMath.YAt(gpts, toe.x) ?? g0.Value) - g0.Value) / (ws + b) * 100 : 100;
                                if (s.VSpaceMinPct > 0 && slope < s.VSpaceMinPct) ws = 0;
                                var fit = XsMath.FitDitch(toe, near, -side, ws + b, gpts);
                                if (fit.HasValue) o = fit.Value;
                            }
                            var (vTop, vBot, outer) = XsMath.VDitch(o, -side, ws, b, s.VDepth * u, s.VThick * u);
                            Pl(vTop); Pl(vBot);
                            // 사면 끝 ~ 측구 시작 (연장 또는 깎은 구간)
                            if (XsMath.Dist(o, toe) > 1e-6) Pl(new List<(double x, double y)> { toe, o });
                            var back = outer;
                            if (s.Place == DitchPlace.Paddy)
                            {
                                // 답구간 뚝쌓기: 측구 끝에서 높이 h로 올라가 윗폭, 바깥으로 1:N 내려 지반까지
                                double h = s.DykeHeight * u, w = s.DykeTop * u;
                                var a1 = (x: outer.x, y: outer.y + h);
                                var a2 = (x: outer.x - side * w, y: a1.y);
                                var dyke = new List<(double x, double y)> { outer, a1, a2 };
                                if (gpts != null) dyke.AddRange(XsMath.Connect(a2, -side, s.DykeN, s.DykeN, gpts, 50 * u).Skip(1));
                                Pl(dyke);
                            }
                            else if (gpts != null) Pl(XsMath.Connect(back, -side, s.VCutN, s.VFillN, gpts, 50 * u));
                            if (s.TempLine) Pl(new List<(double x, double y)> { vTop[0], vTop[vTop.Count - 1] }, s.TempLayer);
                            count++;
                        }
                        if (doB)
                        {
                            double ox = top.x + side * s.BOffset * u;
                            double oy = gpts != null ? (XsMath.YAt(gpts, ox) ?? top.y) : top.y;
                            var (inner, outerLine, outerPt) = XsMath.BermDitch((ox, oy), side, s.BTopWidth * u, s.BBottomWidth * u, s.BDepth * u, s.BThick * u);
                            Pl(inner); Pl(outerLine);
                            if (s.BOffset > 1e-6)
                                Acad.AddLine(tr, new Point3d(top.x, top.y, 0), new Point3d(ox, oy, 0), s.Layer);
                            if (s.TempLine) Pl(new List<(double x, double y)> { inner[0], inner[inner.Count - 1] }, s.TempLayer);
                            if (gpts != null)
                            {
                                var conn = XsMath.Connect(outerPt, side, s.BCutN, s.BFillN, gpts, 50 * u);
                                var r = s.BRound && conn.Count == 2 && conn[1].y > conn[0].y ? XsMath.CutRounding(conn, gpts, s.BRoundL * u, false) : null;
                                if (r.HasValue)
                                {
                                    var (t1, t2, bulge, _) = r.Value;
                                    var keep = s.BTrim ? new List<(double x, double y)> { conn[0], t1 } : conn;
                                    Pl(keep);
                                    var arc = XsMath.ArcPoints(t1, t2, bulge, 0.1 * u);
                                    if (s.BExplode) for (int k = 0; k + 1 < arc.Count; k++) Acad.AddLine(tr, new Point3d(arc[k].x, arc[k].y, 0), new Point3d(arc[k + 1].x, arc[k + 1].y, 0), s.Layer);
                                    else Pl(arc);
                                }
                                else Pl(conn);
                            }
                            count++;
                        }
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }            if (count > 0) Acad.Write($"\n측구 {count}개 설치 완료.");
        }

        // ── XSRND (횡단 깎기부 라운딩) ────────────────

        [CommandMethod("DAONCAD", "XSRND", CommandFlags.Modal)]
        public void RoundCutTop()
        {
            const string code = "XSRND";
            var s = SettingsStore.Load<XsRoundSettings>(code);
            if (SettingsDialog.Show(code, "횡단 깎기부 라운딩",
                    "절토 사면 꼭대기(법견)와 지반선이 만나는 모서리를 지정한 접선 길이로 라운딩합니다.", s,
                    new[] { new DialogAction("go", "라운딩") }) == null) return;

            double u = s.U;
            int count = 0;
            while (true)
            {
                var sid = Acad.PickCurve("사면 계획선 선택 (끝내려면 엔터): ", allowNone: true);
                if (sid.IsNull) break;
                var gid = Acad.PickCurve("지반선 선택: ");
                if (gid.IsNull) break;
                double L = s.TangentLength;
                if (s.Method == RoundMethod.Distance)
                {
                    var dr = Acad.Ed.GetDistance(new PromptDistanceOptions($"\nRounding 거리 입력 또는 두 점 지정 (m) <{Acad.Fmt(L, 3)}>: ") { AllowNone = true, AllowNegative = false, AllowZero = false });
                    if (dr.Status == PromptStatus.Cancel) break;
                    if (dr.Status == PromptStatus.OK) L = dr.Value / u;   // 두 점 지정은 도면 거리 → m
                }
                double tLen = L * u;

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var sc = (Curve)tr.GetObject(sid, OpenMode.ForWrite);
                    string layer = s.FollowSlopeLayer ? sc.Layer : s.Layer;
                    if (!s.FollowSlopeLayer) Acad.EnsureLayer(tr, s.Layer, 2);
                    var spts = XsScan.CurvePts(tr, sid);
                    var gpts = XsScan.CurvePts(tr, gid);
                    var r = spts != null && gpts != null ? XsMath.CutRounding(spts, gpts, tLen, s.Method == RoundMethod.Horizontal) : null;
                    if (r == null) { Acad.Write("\n라운딩할 수 없습니다 (사면 끝이 지반선과 만나지 않거나 일직선)."); continue; }
                    var (t1, t2, bulge, tail) = r.Value;
                    var pts = XsMath.ArcPoints(t1, t2, bulge, Math.Max(0.02 * u, s.Step * u));
                    if (tail.HasValue) pts.Add(tail.Value);
                    if (s.Shape == RoundShape.Arc)
                    {
                        AddArc(tr, t1, t2, bulge, layer);
                        if (tail.HasValue) Acad.AddLine(tr, new Point3d(t2.x, t2.y, 0), new Point3d(tail.Value.x, tail.Value.y, 0), layer);
                    }
                    else if (s.Shape == RoundShape.Lines)
                        for (int i = 0; i + 1 < pts.Count; i++) Acad.AddLine(tr, new Point3d(pts[i].x, pts[i].y, 0), new Point3d(pts[i + 1].x, pts[i + 1].y, 0), layer);
                    else Acad.AddPolyline(tr, pts.Select(p => new Point2d(p.x, p.y)).ToList(), layer);

                    if (s.TrimSlope)
                    {
                        var top = XsMath.SlopeTop(spts);
                        if (sc is Line ln)
                        {
                            if (ln.StartPoint.DistanceTo(new Point3d(top.x, top.y, 0)) < ln.EndPoint.DistanceTo(new Point3d(top.x, top.y, 0)))
                                ln.StartPoint = new Point3d(t1.x, t1.y, 0);
                            else
                                ln.EndPoint = new Point3d(t1.x, t1.y, 0);
                        }
                        else if (sc is Polyline pl && pl.NumberOfVertices >= 2)
                        {
                            int idx = pl.GetPoint2dAt(0).GetDistanceTo(new Point2d(top.x, top.y)) < pl.GetPoint2dAt(pl.NumberOfVertices - 1).GetDistanceTo(new Point2d(top.x, top.y)) ? 0 : pl.NumberOfVertices - 1;
                            pl.SetPointAt(idx, new Point2d(t1.x, t1.y));
                        }
                    }
                    count++;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            if (count > 0) Acad.Write($"\n라운딩 {count}개소 작성 완료.");
        }

        private static void AddArc(Transaction tr, (double x, double y) t1, (double x, double y) t2, double bulge, string layer)
        {
            var mid = XsMath.ArcPoints(t1, t2, bulge, XsMath.Dist(t1, t2) * 0.3);
            var m = mid[mid.Count / 2];
            var cArc = new CircularArc2d(new Point2d(t1.x, t1.y), new Point2d(m.x, m.y), new Point2d(t2.x, t2.y));
            double a0 = cArc.ReferenceVector.Angle + (cArc.IsClockWise ? -cArc.EndAngle : cArc.StartAngle);
            double a1 = cArc.ReferenceVector.Angle + (cArc.IsClockWise ? -cArc.StartAngle : cArc.EndAngle);
            Acad.Add(tr, new Arc(new Point3d(cArc.Center.X, cArc.Center.Y, 0), cArc.Radius, a0, a1), layer);
        }
        // ── XSGRID (횡단 GRID 그리기) ─────────────────

        [CommandMethod("DAONCAD", "XSGRID", CommandFlags.Modal)]
        public void DrawGrid()
        {
            const string code = "XSGRID";
            var s = SettingsStore.Load<XsGridSettings>(code);
            if (SettingsDialog.Show(code, "횡단 GRID 그리기",
                    "횡단면도에 주·보조 격자(GRID)와 거리·EL 눈금 문자를 작성합니다.", s,
                    new[] { new DialogAction("go", "GRID 작성") }) == null) return;

            List<XsSec> secs;
            List<(double x, double y)> clipPoly = null;
            if (s.Scope == XsGridScope.Batch)
            {
                secs = XsScan.Batch(s, needSta: false, needGh: true);
                if (secs == null || secs.Count == 0) return;
            }
            else
            {
                var sec = XsScan.Single(s, needSta: false, needGh: true, needGround: false);
                if (sec == null) return;
                var area = s.UseClipPoly ? XsGridArea.Poly : s.Area2;
                if (area == XsGridArea.Poly)
                {
                    var pid = Acad.PickCurve("그리드 경계 폐합 폴리선 선택: ");
                    if (pid.IsNull) return;
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                        clipPoly = XsScan.CurvePts(tr, pid);
                }
                else if (area == XsGridArea.Rect)
                {
                    var c1 = Acad.GetPoint("Grid 사각 영역 첫 점 지정: ");
                    if (c1 == null) return;
                    var c2 = Acad.Ed.GetCorner(new PromptCornerOptions("\n대각 구석 점 지정: ", c1.Value));
                    if (c2.Status != PromptStatus.OK) return;
                    double ax = Math.Min(c1.Value.X, c2.Value.X), bx = Math.Max(c1.Value.X, c2.Value.X), ay = Math.Min(c1.Value.Y, c2.Value.Y), by = Math.Max(c1.Value.Y, c2.Value.Y);
                    clipPoly = new List<(double x, double y)> { (ax, ay), (bx, ay), (bx, by), (ax, by) };
                }
                secs = new List<XsSec> { sec };
            }

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, string.IsNullOrWhiteSpace(s.TextStyle) ? null : s.TextStyle);
                var made = new ObjectIdCollection();
                Acad.EnsureLayer(tr, s.MajorLayer, 1);
                Acad.EnsureLayer(tr, s.MinorLayer, 8);
                Acad.EnsureLayer(tr, s.TextLayer, 2);

                foreach (var sec in secs)
                {
                    double gh = sec.Gh ?? 0, th = s.TextHeight * sec.U;
                    double minOff = -Math.Abs(s.LeftWidth), maxOff = Math.Abs(s.RightWidth);
                    double minEl = gh - Math.Abs(s.BottomMargin), maxEl = gh + Math.Abs(s.TopMargin);
                    if (clipPoly != null && clipPoly.Count >= 3)
                    {
                        // 경계(사각·폴리선) 범위가 Grid 범위
                        minOff = sec.Off(clipPoly.Min(p => p.x)); maxOff = sec.Off(clipPoly.Max(p => p.x));
                        minEl = sec.El(clipPoly.Min(p => p.y)); maxEl = sec.El(clipPoly.Max(p => p.y));
                    }
                    else if (s.FitGround && sec.Ground != null && sec.Ground.Count >= 2)
                    {
                        var gm = sec.GroundM();
                        minOff = Math.Min(minOff, gm.Min(p => p.x));
                        maxOff = Math.Max(maxOff, gm.Max(p => p.x));
                        minEl = Math.Min(minEl, Math.Floor(gm.Min(p => p.y)) - s.BottomMargin);
                        maxEl = Math.Max(maxEl, Math.Ceiling(gm.Max(p => p.y)) + s.TopMargin);
                    }
                    double x0 = sec.X(minOff), x1 = sec.X(maxOff);
                    double y0 = sec.Y(minEl), y1 = sec.Y(maxEl);

                    void AddClippedLine((double x, double y) a, (double x, double y) b, string layer)
                    {
                        if (clipPoly != null && clipPoly.Count >= 3)
                        {
                            foreach (var (t0, t1) in XsMath.ClipToPolygon(clipPoly, a, b))
                            {
                                var p0 = XsMath.Lerp(a, b, t0);
                                var p1 = XsMath.Lerp(a, b, t1);
                                GridLine(Acad.AddLine(tr, new Point3d(p0.x, p0.y, 0), new Point3d(p1.x, p1.y, 0), layer), layer);
                            }
                        }
                        else
                        {
                            GridLine(Acad.AddLine(tr, new Point3d(a.x, a.y, 0), new Point3d(b.x, b.y, 0), layer), layer);
                        }
                    }

                    void GridLine(ObjectId id, string layer)
                    {
                        made.Add(id);
                        bool major = layer == s.MajorLayer;
                        string lt = major ? s.MajorLinetype : s.MinorLinetype;
                        var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                        if (!string.IsNullOrWhiteSpace(lt) && !lt.Equals("ByLayer", StringComparison.OrdinalIgnoreCase)) ExcelProfileCommand.SetLinetype(tr, e, lt.Trim());
                        e.LinetypeScale = Math.Max(1e-6, major ? s.MajorLtScale : s.MinorLtScale);
                    }

                    void Label(Point3d at, string text, TextHorizontalMode hm, TextVerticalMode vm)
                    {
                        var id = Acad.AddText(tr, at, th, text, s.TextLayer, 0, hm, vm);
                        if (Math.Abs(s.TextWidth - 1) > 1e-9) ((DBText)tr.GetObject(id, OpenMode.ForWrite)).WidthFactor = s.TextWidth;
                        made.Add(id);
                    }

                    var majXs = XsMath.Ticks(minOff, maxOff, 0, s.MajorX);
                    if (s.MinorX > 0)
                    {
                        foreach (var ox in XsMath.Ticks(minOff, maxOff, 0, s.MinorX))
                            if (!majXs.Any(m => Math.Abs(m - ox) < 1e-6))
                                AddClippedLine((sec.X(ox), y0), (sec.X(ox), y1), s.MinorLayer);
                    }
                    foreach (var ox in majXs)
                    {
                        double x = sec.X(ox);
                        AddClippedLine((x, y0), (x, y1), s.MajorLayer);
                        if (s.ShowXLabel)
                            Label(new Point3d(x, y0 - th * 1.4, 0), Acad.Fmt(s.LeftNegative ? ox : Math.Abs(ox), 1), TextHorizontalMode.TextCenter, TextVerticalMode.TextTop);
                    }

                    double baseEl = Math.Floor(minEl / Math.Max(1, s.MajorY)) * Math.Max(1, s.MajorY);
                    var majYs = XsMath.Ticks(minEl, maxEl, baseEl, s.MajorY);
                    if (s.MinorY > 0)
                    {
                        foreach (var el in XsMath.Ticks(minEl, maxEl, baseEl, s.MinorY))
                            if (!majYs.Any(m => Math.Abs(m - el) < 1e-6))
                                AddClippedLine((x0, sec.Y(el)), (x1, sec.Y(el)), s.MinorLayer);
                    }
                    foreach (var el in majYs)
                    {
                        double y = sec.Y(el);
                        AddClippedLine((x0, y), (x1, y), s.MajorLayer);
                        if (s.YLabelSide == XsGridSide.Left || s.YLabelSide == XsGridSide.Both)
                            Label(new Point3d(x0 - th * 0.5, y, 0), Acad.Fmt(el, 2), TextHorizontalMode.TextRight, TextVerticalMode.TextVerticalMid);
                        if (s.YLabelSide == XsGridSide.Right || s.YLabelSide == XsGridSide.Both)
                            Label(new Point3d(x1 + th * 0.5, y, 0), Acad.Fmt(el, 2), TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                    }
                }
                if (s.SendBack && made.Count > 0)
                {
                    var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                    var dot = (DrawOrderTable)tr.GetObject(space.DrawOrderTableId, OpenMode.ForWrite);
                    dot.MoveToBottom(made);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n횡단 GRID {secs.Count}개소 작성 완료.");
        }

        // ── XSWID (횡단 경계 작성) ────────────────────

        [CommandMethod("DAONCAD", "XSWID", CommandFlags.Modal)]
        public void ExtractWidths()
        {
            const string code = "XSWID";
            var s = SettingsStore.Load<XsWidthSettings>(code);
            var key = SettingsDialog.Show(code, "횡단 경계 작성",
                    "횡단면도의 경계 폭(용지 경계·소단·구조물 위치 등)으로 선형에 경계선을 그립니다. 도면에서 폭을 지정해 엑셀로 내보내고, 엑셀 폭을 선형에 그립니다. 자동 추출은 지반선·레이어 범위로 폭을 한 번에 냅니다.", s,
                    new[] { new DialogAction("IN", "엑셀에 폭 입력"), new DialogAction("DRAW", "엑셀폭 선형에 그리기"), new DialogAction("go", "자동 추출") });
            if (key == null) return;
            if (key == "IN") { WidthInput(s); return; }
            if (key == "DRAW") { WidthDraw(s); return; }

            var secs = XsScan.Batch(s, needSta: true, needGh: false);
            if (secs == null || secs.Count == 0) return;

            var rows = new List<(XsSec sec, double leftW, double rightW)>();
            var layerSet = new HashSet<string>((s.TargetLayers ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);

            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                var targetCurves = new List<(Curve c, Extents3d ext)>();
                if (s.Target == XsWidthTarget.Layer && layerSet.Count > 0)
                {
                    foreach (ObjectId id in space)
                        if (tr.GetObject(id, OpenMode.ForRead) is Curve c && layerSet.Contains(c.Layer))
                            try { targetCurves.Add((c, c.GeometricExtents)); } catch (System.Exception) { }
                }

                foreach (var sec in secs)
                {
                    double minX = sec.Ground.Count > 0 ? sec.Ground.Min(p => p.x) : sec.C.X;
                    double maxX = sec.Ground.Count > 0 ? sec.Ground.Max(p => p.x) : sec.C.X;
                    if (s.Target == XsWidthTarget.Layer && targetCurves.Count > 0 && sec.Ground.Count > 0)
                    {
                        double gx0 = minX, gx1 = maxX;
                        double gy0 = sec.Ground.Min(p => p.y) - 20 * sec.UV, gy1 = sec.Ground.Max(p => p.y) + 20 * sec.UV;
                        double lx = sec.C.X, rx = sec.C.X;
                        foreach (var tc in targetCurves)
                        {
                            if (tc.ext.MaxPoint.X < gx0 || tc.ext.MinPoint.X > gx1 || tc.ext.MaxPoint.Y < gy0 || tc.ext.MinPoint.Y > gy1) continue;
                            lx = Math.Min(lx, tc.ext.MinPoint.X);
                            rx = Math.Max(rx, tc.ext.MaxPoint.X);
                        }
                        if (rx > lx + 1e-3) { minX = lx; maxX = rx; }
                    }
                    double lw = Math.Max(0, (sec.C.X - minX) / sec.U) + s.Margin;
                    double rw = Math.Max(0, (maxX - sec.C.X) / sec.U) + s.Margin;
                    rows.Add((sec, lw, rw));
                }
            }

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 1);
                if (s.MarkOnXs)
                {
                    foreach (var (sec, lw, rw) in rows)
                    {
                        double xl = sec.X(-lw), xr = sec.X(rw), y = sec.C.Y - s.TextHeight * 2.5;
                        Acad.AddLine(tr, new Point3d(xl, y, 0), new Point3d(xr, y, 0), s.Layer);
                        Acad.AddText(tr, new Point3d((xl + sec.C.X) / 2, y + s.TextHeight * 0.3, 0), s.TextHeight,
                            $"L={lw:F2}", s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                        Acad.AddText(tr, new Point3d((sec.C.X + xr) / 2, y + s.TextHeight * 0.3, 0), s.TextHeight,
                            $"R={rw:F2}", s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    }
                }
                if (s.DrawOnPlan)
                {
                    var al = s.PickAlign(tr);
                    if (al != null)
                    {
                        var lPts = new List<Point2d>();
                        var rPts = new List<Point2d>();
                        foreach (var (sec, lw, rw) in rows.Where(r => r.sec.Sta.HasValue).OrderBy(r => r.sec.Sta.Value))
                        {
                            double sta = sec.Sta.Value;
                            var pl = s.Plan(al, sta, -lw);
                            var pr = s.Plan(al, sta, rw);
                            lPts.Add(new Point2d(pl.X, pl.Y));
                            rPts.Add(new Point2d(pr.X, pr.Y));
                        }
                        if (lPts.Count >= 2) Acad.AddPolyline(tr, lPts, s.Layer);
                        if (rPts.Count >= 2) Acad.AddPolyline(tr, rPts, s.Layer);
                    }
                }
                if (s.DrawTable)
                {
                    var tp = Acad.GetPoint("폭 집계표 삽입점 지정 (엔터 = 생략): ");
                    if (tp != null)
                    {
                        var tableRows = rows.Select(r => new object[]
                        {
                            r.sec.StaText ?? Station.Format(r.sec.Sta ?? 0, s.Kind, s.NoInterval),
                            r.leftW,
                            r.rightW,
                            r.leftW + r.rightW,
                        }).ToList();
                        Tables.Draw(tr, tp.Value, new[] { "측점", "좌측폭(m)", "우측폭(m)", "전체폭(m)" }, tableRows, s.TextHeight, s.Layer, 2);
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            if (s.ExportCsv)
            {
                var path = Tables.PickSaveFile("횡단 경계 폭 CSV 저장", "CSV 파일 (*.csv)|*.csv", "횡단경계폭.csv");
                if (!string.IsNullOrEmpty(path))
                {
                    var sb = new StringBuilder("측점,누가거리,좌측폭(m),우측폭(m),전체폭(m)\r\n");
                    foreach (var (sec, lw, rw) in rows)
                        sb.Append(sec.StaText ?? "").Append(',').Append(Acad.Fmt(sec.Sta ?? 0, 2)).Append(',')
                          .Append(Acad.Fmt(lw, 2)).Append(',').Append(Acad.Fmt(rw, 2)).Append(',').Append(Acad.Fmt(lw + rw, 2)).Append("\r\n");
                    File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
                    Acad.Write("\nCSV 저장: " + path);
                }
            }
            Acad.Write($"\n횡단 경계 {rows.Count}개 단면 처리 완료.");
        }

        /// <summary>1. 엑셀에 폭 입력: 측점 → 중심점 → 좌·우 경계점 (→ 여유 폭) 반복</summary>
        private static void WidthInput(XsWidthSettings s)
        {
            var rows = new List<object[]>();
            int dec = Math.Max(0, Math.Min(6, s.WidthDecimals));
            while (true)
            {
                var (sta, _) = XsScan.AskSta(s, "측점");
                if (sta == null) break;
                var c = Acad.GetPoint("횡단 중심점 지정: ");
                if (c == null) break;
                string staText = Station.Format(sta.Value, s.Kind, s.NoInterval);
                bool first = true;
                foreach (var left in new[] { true, false })
                {
                    if (left && s.Side == XsSide.Right || !left && s.Side == XsSide.Left) continue;
                    var ds = new List<double>();
                    while (true)
                    {
                        var p = Acad.GetPoint($"횡단 {(left ? "좌" : "우")}측 경계점 지정" + (s.OnlyEnd ? ": " : " (엔터 = 다음): "));
                        if (p == null) break;
                        ds.Add(Math.Round(Math.Abs(p.Value.X - c.Value.X) / s.U, dec));
                        if (s.OnlyEnd) break;
                    }
                    if (ds.Count == 0) continue;
                    double m = s.MarginMode == XsMarginMode.Same ? s.Margin : 0;
                    if (s.MarginMode == XsMarginMode.PerStation)
                    {
                        var r = Acad.Ed.GetDouble(new PromptDoubleOptions($"\n{(left ? "좌" : "우")}측 여유 폭 입력: ") { AllowNone = true, DefaultValue = 0, UseDefaultValue = true });
                        if (r.Status == PromptStatus.OK) m = r.Value;
                    }
                    ds[ds.Count - 1] = Math.Round(ds[ds.Count - 1] + m, dec);
                    foreach (var d in ds)
                    {
                        rows.Add(new object[] { first ? (object)Math.Round(sta.Value, 3) : "", left ? "좌" : "우", d });
                        first = false;
                    }
                }
                Acad.Write($"\n{staText} 폭 입력 ({rows.Count}행)");
            }
            if (rows.Count == 0) return;
            Tables.ToExcel(new[] { "측점", "구분", "거리" }, rows);
        }

        /// <summary>2. 엑셀폭 선형에 그리기</summary>
        private static void WidthDraw(XsWidthSettings s)
        {
            var raw = Alignment.AlignDraw.ReadRows(s.FromFile, "경계 폭 (측점, [좌/우], 거리)");
            if (raw == null) return;
            var data = XsWidthData.Parse(raw, s.Kind, s.NoInterval, s.Side);
            if (data.Count == 0) { Acad.Write("\n읽은 폭 자료가 없습니다 (측점, [좌/우], 거리)."); return; }
            var draw = s.Divide ? XsWidthData.Divide(data, Math.Max(1, s.DivideN)) : data.OrderBy(d => d.sta).ToList();
            int lines = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var al = s.PickAlign(tr);
                if (al == null) return;
                Acad.EnsureLayer(tr, s.Layer, 1);
                foreach (var left in new[] { true, false })
                {
                    if (left && s.Side == XsSide.Right || !left && s.Side == XsSide.Left) continue;
                    int nMax = draw.Max(d => (left ? d.left : d.right).Count);
                    for (int k = 0; k < nMax; k++)
                    {
                        // k번째 점끼리 잇는다. 점이 없는 측점에서 끊는다.
                        var run = new List<Point2d>();
                        void Flush() { if (run.Count >= 2) { Acad.AddPolyline(tr, run, s.Layer); lines++; } run = new List<Point2d>(); }
                        foreach (var d in draw)
                        {
                            var w = left ? d.left : d.right;
                            if (k >= w.Count) { Flush(); continue; }
                            var p = s.Plan(al, d.sta, left ? -w[k] : w[k]);
                            run.Add(new Point2d(p.X, p.Y));
                        }
                        Flush();
                    }
                    if (!s.OutlineOnly)
                        foreach (var d in data)
                        {
                            var w = left ? d.left : d.right;
                            if (w.Count == 0) continue;
                            Acad.AddLine(tr, s.Plan(al, d.sta, 0), s.Plan(al, d.sta, left ? -w.Max() : w.Max()), s.Layer);
                        }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n경계선 {lines}개, 측점 {data.Count}개" + (s.Divide ? $" (측점 사이 {s.DivideN}분할)" : ""));
        }

        // ── XSFB (횡단면도 야장으로) ──────────────────

        [CommandMethod("DAONCAD", "XSFB", CommandFlags.Modal)]
        public void ExportFieldbook()
        {
            const string code = "XSFB";
            var s = SettingsStore.Load<XsFbSettings>(code);
            if (SettingsDialog.Show(code, "횡단면도 야장으로",
                    "횡단면도 지반선 정점의 거리·높이를 측정하여 야장 형식(CSV, 엑셀, 도면 표)으로 내보냅니다.", s,
                    new[] { new DialogAction("go", "야장 추출") }) == null) return;

            List<XsSec> secs;
            bool needGh = s.Values != XsValues.AbsCenter || s.Form == XsFbForm.LeftColumn || s.Output == XsFbOutput.Summary || s.Output == XsFbOutput.Label && s.Label != XsFbLabel.Dist;
            if (s.Scope == XsGridScope.Batch)
            {
                secs = XsScan.Batch(s, needSta: true, needGh: needGh);
                if (secs == null || secs.Count == 0) return;
            }
            else
            {
                secs = new List<XsSec>();
                while (true)
                {
                    var one = XsScan.Single(s, needSta: true, needGh: needGh);
                    if (one == null) break;
                    secs.Add(one);
                }
                if (secs.Count == 0) return;
            }
            secs = secs.OrderBy(x => x.Sta ?? 0).ToList();
            object StaCell(XsSec sec) => s.StaAsText ? (object)(sec.StaText ?? Station.Format(sec.Sta ?? 0, s.Kind, s.NoInterval)) : Math.Round(sec.Sta ?? 0, 3);

            if (s.Output == XsFbOutput.Label)
            {
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.UseTextStyle(tr, string.IsNullOrWhiteSpace(s.TextStyle) ? null : s.TextStyle);
                    Acad.EnsureLayer(tr, s.LabelLayer, 7);
                    int n = 0;
                    foreach (var sec in secs)
                        foreach (var p in sec.Ground)
                        {
                            double off = sec.Off(p.x);
                            string d = Acad.Fmt(s.LeftNegative ? off : Math.Abs(off), s.DistDecimals), e = Acad.Fmt(sec.El(p.y), s.ZDecimals);
                            string txt = s.Label == XsFbLabel.DistEl ? d + "/" + e : (s.Prefix ?? "") + (s.Label == XsFbLabel.Dist ? d : e);
                            Acad.AddText(tr, new Point3d(p.x, p.y + s.TextHeight * 0.5, 0), s.TextHeight, txt, s.LabelLayer, s.TextAngle * Math.PI / 180,
                                TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                            n++;
                        }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\n횡단 {secs.Count}개, 꺾인 점 {n}개 표기");
                }
                return;
            }
            if (s.Output == XsFbOutput.Summary)
            {
                var sum = secs.Select(sec => new object[] { StaCell(sec), Math.Round(sec.Sta ?? 0, 3), Math.Round(sec.Gh ?? 0, s.ZDecimals),
                    sec.Ground.Count > 0 ? (object)Math.Round(sec.Ground.Min(p => sec.El(p.y)), s.ZDecimals) : "" }).ToList();
                Tables.ToExcel(new[] { "측점", "누가거리", "지반고", "최심" }, sum);
                return;
            }

            var objRows = new List<object[]>();
            foreach (var sec in secs)
            {
                var pts = sec.Ground.Select(p => (sec.Off(p.x), needGh ? sec.El(p.y) : (p.y - sec.C.Y) / sec.UV)).ToList();
                objRows.AddRange(XsData.ToRows(StaCell(sec), pts, (int)s.Form, s.Values, s.LeftNegative, s.DistDecimals, s.ZDecimals));
                for (int k = 0; k < s.GapRows; k++) objRows.Add(new object[0]);
            }
            var head = s.Form == XsFbForm.Split ? new[] { "거리(좌)", "높이(좌)", "측점", "거리(우)", "높이(우)" }
                : s.Form == XsFbForm.CenterRow ? new[] { "측점", "중심 EL", "좌·우 (거리, 높이)…" } : new[] { "측점", "거리", "높이" };

            if (s.Output == XsFbOutput.Csv)
            {
                var path = Tables.PickSaveFile("횡단 야장 CSV 저장", "CSV 파일 (*.csv)|*.csv", "횡단야장.csv");
                if (string.IsNullOrEmpty(path)) return;
                var sb = new StringBuilder(string.Join(",", head)).Append("\r\n");
                foreach (var r in objRows)
                    sb.Append(string.Join(",", r.Select(v => v is double dv ? dv.ToString(CultureInfo.InvariantCulture) : Convert.ToString(v, CultureInfo.InvariantCulture)))).Append("\r\n");
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
                Acad.Write($"\n횡단 {secs.Count}개 야장 저장: {path}");
            }
            else if (s.Output == XsFbOutput.Excel)
                Tables.ToExcel(head, objRows);
            else
            {
                var pt = Acad.GetPoint("야장 표 삽입점 지정: ");
                if (pt == null) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Tables.Draw(tr, pt.Value, head, objRows.Where(r => r.Length > 0).ToList(), 2.5, "DC-횡단-표", s.ZDecimals);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Write($"\n횡단 {secs.Count}개 야장 표 작성 완료.");
            }
        }
        // ── XSSL (횡단 사면 그리기) ───────────────────

        [CommandMethod("DAONCAD", "XSSL", CommandFlags.Modal)]
        public void DrawSlope()
        {
            const string code = "XSSL";
            var s = SettingsStore.Load<XsSlopeSettings>(code);
            var key = SettingsDialog.Show(code, "횡단 사면 그리기",
                    "시공기면 끝점에서 지반선까지 소단을 포함한 다단 절토·성토 사면과 경사 문자를 작도합니다. 좌측·우측 사면 버튼은 한쪽 사면을 엔터까지 반복합니다.", s,
                    new[] { new DialogAction("L", "좌측 사면"), new DialogAction("R", "우측 사면"), new DialogAction("go", "방향 점 지정") });
            if (key == null) return;

            double u = s.U;
            var cutR = ParseRatios(s.CutRatios, 1.0);
            var fillR = ParseRatios(s.FillRatios, 1.5);
            int count = 0;

            var gid = Acad.PickCurve("지반선 선택: ");
            if (gid.IsNull) return;
            List<(double x, double y)> ground;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                ground = XsScan.CurvePts(tr, gid);
            if (ground == null || ground.Count < 2) return;

            while (true)
            {
                Point3d? cp = null;
                if (s.Base == XsSlopeBase.Absolute)
                {
                    cp = Acad.GetPoint("도로 중심(계획고) 점 지정 (끝내려면 엔터): ");
                    if (cp == null) break;
                }
                var sp = Acad.GetPoint("사면 시작점(시공기면 끝) 지정 (끝내려면 엔터): ");
                if (sp == null) break;
                int side;
                if (key == "L") side = -1;
                else if (key == "R") side = 1;
                else
                {
                    var dp = Acad.GetPoint("사면 진행 방향(좌/우 바깥쪽) 점 지정: ");
                    if (dp == null) break;
                    side = dp.Value.X >= sp.Value.X ? 1 : -1;
                }
                double gy = XsMath.YAt(ground, sp.Value.X) ?? sp.Value.Y;
                bool isCut = s.Mode == XsSlopeMode.Cut || (s.Mode == XsSlopeMode.Auto && gy >= sp.Value.Y);
                var ratios = isCut ? cutR : fillR;
                double bermH = (isCut ? s.CutBermH : s.FillBermH) * u;
                double bermW = (isCut ? s.CutBermW : s.FillBermW) * u;
                double bermSlope = (isCut ? s.CutBermPct : s.FillBermPct) / 100.0;

                double firstH = cp.HasValue ? XsMath.AbsFirstHeight(sp.Value.Y, cp.Value.Y, isCut, bermH, s.MinLastHeight * u) : 0;
                var chain = XsMath.SlopeChain((sp.Value.X, sp.Value.Y), side, isCut, ratios,
                    bermH, bermW, bermSlope, s.MinLastHeight * u, ground, 200 * u, firstH);

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.UseTextStyle(tr, null);
                    Acad.EnsureLayer(tr, s.Layer, (short)(isCut ? 1 : 5));
                    Acad.AddPolyline(tr, chain.Select(p => new Point2d(p.x, p.y)).ToList(), s.Layer);
                    if (s.WriteText)
                    {
                        for (int i = 0; i + 1 < chain.Count; i += 2)
                        {
                            var a = chain[i]; var b = chain[i + 1];
                            double dx = Math.Abs(b.x - a.x), dy = Math.Abs(b.y - a.y);
                            if (dy < 1e-4) continue;
                            double n = Math.Round(dx / dy, 1);
                            double ang = Math.Atan2(b.y - a.y, b.x - a.x);
                            if (ang > Math.PI / 2) ang -= Math.PI;
                            else if (ang < -Math.PI / 2) ang += Math.PI;
                            var mid = new Point3d((a.x + b.x) / 2, (a.y + b.y) / 2 + s.TextHeight * 0.4, 0);
                            Acad.AddText(tr, mid, s.TextHeight, $"1:{n:0.#}", s.Layer, ang, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                        }
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                count++;
            }
            if (count > 0) Acad.Write($"\n사면 {count}개소 작성 완료.");
        }

        /// <summary>1. 측점 → 기준 EL → 기준점 → 사면 시작점 → 꺾인 점들 → 엑셀 (측점, 점, 수평거리, EL, 누계 사거리, 누계 직고, 구분)</summary>
        private static void DevExport(XsSlopeDevSettings s)
        {
            var rows = new List<object[]>();
            int dd = Math.Max(0, Math.Min(6, s.DistDecimals));
            while (true)
            {
                var (sta, _) = XsScan.AskSta(s, "측점");
                if (sta == null) break;
                var (el, _) = Alignment.AlignDraw.AskEl("계산 기준 EL값", Alignment.AlignDraw.LastWasInput);
                if (el == null) break;
                var bp = Acad.GetPoint("선택한 EL에 해당하는 기준점 지정: ");
                if (bp == null) break;
                var p0 = Acad.GetPoint("사면 시작점 지정: ");
                if (p0 == null) break;
                var pts = new List<(double dx, double el)> { (0, el.Value + (p0.Value.Y - bp.Value.Y) / s.UV) };
                while (true)
                {
                    var p = Acad.GetPoint("꺾인 점 지정 (마지막은 사면 상단 끝, 엔터 = 완료): ");
                    if (p == null) break;
                    pts.Add((Math.Abs(p.Value.X - p0.Value.X) / s.U, el.Value + (p.Value.Y - bp.Value.Y) / s.UV));
                }
                if (pts.Count < 2) continue;
                var sl = XsMath.Develop(pts, false, s.BermPct); var vt = XsMath.Develop(pts, true, s.BermPct);
                for (int i = 0; i < pts.Count; i++)
                    rows.Add(new object[] { i == 0 ? (object)Math.Round(sta.Value, 3) : "", i, Math.Round(pts[i].dx, dd), Math.Round(pts[i].el, dd),
                        Math.Round(sl.cum[i], dd), Math.Round(vt.cum[i], dd), i == 0 ? "시작" : sl.berm[i - 1] ? "소단" : "사면" });
                Acad.Write($"\n{Station.Format(sta.Value, s.Kind, s.NoInterval)}: 점 {pts.Count}개");
            }
            if (rows.Count > 0) Tables.ToExcel(new[] { "측점", "점", "수평거리", "EL", "사거리 누계", "직고 누계", "구분" }, rows);
        }

        /// <summary>2. 엑셀 정보로 전개도: 가로 = 측점, 세로 = 사면 누계 길이, 꺾인 점끼리 이은 소단선, 하단 측점·계획고 표</summary>
        private static void DevDraw(XsSlopeDevSettings s)
        {
            var raw = Alignment.AlignDraw.ReadRows(s.FromFile, "사면 정보 (측점, 점, 수평거리, EL)");
            if (raw == null) return;
            var data = new List<(double sta, List<(double dx, double el)> pts)>();
            foreach (var r in raw)
            {
                if (r.Length < 4) continue;
                var dx = Alignment.AlignDraw.Num(r[2]); var e = Alignment.AlignDraw.Num(r[3]);
                string st = (r[0] ?? "").Trim();
                if (st.Length > 0)
                {
                    var v = Alignment.AlignDraw.Num(st) ?? Station.Parse(st, s.Kind, s.NoInterval);
                    if (v == null || dx == null || e == null) continue;
                    data.Add((v.Value, new List<(double, double)>()));
                }
                if (data.Count == 0 || dx == null || e == null) continue;
                data[data.Count - 1].pts.Add((dx.Value, e.Value));
            }
            data = data.Where(d => d.pts.Count >= 2).OrderBy(d => d.sta).ToList();
            if (data.Count == 0) { Acad.Write("\n읽은 사면 정보가 없습니다 (측점, 점, 수평거리, EL)."); return; }
            var ins = Acad.GetPoint("전개도 삽입점 지정: ");
            if (ins == null) return;
            bool vert = s.HeightMode == XsDevHeightMode.Vertical;
            double uh = s.DevUH, uv = s.DevUV, th = s.TextHeight, sta0 = data[0].sta;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 3);
                var dev = data.Select(d => (d.sta, d.pts, dv: XsMath.Develop(d.pts, vert, s.BermPct))).ToList();
                double X(double sta) => ins.Value.X + (s.Side == XsDevSide.Left ? -1 : 1) * (sta - sta0) * uh;
                int nMax = dev.Max(d => d.pts.Count);
                for (int k = 0; k < nMax; k++)
                {
                    var line = dev.Where(d => k < d.pts.Count).Select(d => new Point2d(X(d.sta), ins.Value.Y + d.dv.cum[k] * uv)).ToList();
                    if (line.Count >= 2) Acad.AddPolyline(tr, line, s.Layer);
                }
                // 맨 위 (각 단면의 마지막 점)
                var top = dev.Select(d => new Point2d(X(d.sta), ins.Value.Y + d.dv.cum[d.dv.cum.Count - 1] * uv)).ToList();
                if (top.Count >= 2) Acad.AddPolyline(tr, top, s.Layer);
                foreach (var d in dev)
                {
                    double x = X(d.sta), yt = ins.Value.Y + d.dv.cum[d.dv.cum.Count - 1] * uv;
                    Acad.AddLine(tr, new Point3d(x, ins.Value.Y, 0), new Point3d(x, yt, 0), s.Layer);
                    Acad.AddText(tr, new Point3d(x, yt + th * 0.4, 0), th * 0.8, Acad.Fmt(d.dv.cum[d.dv.cum.Count - 1], 2), s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                }
                if (s.DrawTable)
                {
                    double rowH = th * 2.5, headW = th * 10, x0 = Math.Min(X(dev[0].sta), X(dev[dev.Count - 1].sta)), x1 = Math.Max(X(dev[0].sta), X(dev[dev.Count - 1].sta));
                    string[] titles = { "측점", "계획고" };
                    for (int r = 0; r <= 2; r++) Acad.AddLine(tr, new Point3d(x0 - headW, ins.Value.Y - r * rowH, 0), new Point3d(x1, ins.Value.Y - r * rowH, 0), s.Layer);
                    for (int r = 0; r < 2; r++)
                        Acad.AddText(tr, new Point3d(x0 - headW / 2, ins.Value.Y - (r + 0.5) * rowH, 0), th * 0.8, titles[r], s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                    foreach (var d in dev)
                    {
                        double x = X(d.sta);
                        Acad.AddLine(tr, new Point3d(x, ins.Value.Y, 0), new Point3d(x, ins.Value.Y - 2 * rowH, 0), s.Layer);
                        Acad.AddText(tr, new Point3d(x, ins.Value.Y - 0.5 * rowH, 0), th * 0.7, Station.Format(d.sta, s.Kind, s.NoInterval), s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                        Acad.AddText(tr, new Point3d(x, ins.Value.Y - 1.5 * rowH, 0), th * 0.7, Acad.Fmt(d.pts[0].el, 3), s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n사면 전개도 ({data.Count}개 측점) 작성 완료.");
        }

        private static List<double> ParseRatios(string s, double fallback)
        {
            var r = (s ?? "").Split(',').Select(x => double.TryParse(x.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : -1)
                .Where(v => v > 0).ToList();
            if (r.Count == 0) r.Add(fallback);
            return r;
        }

        // ── XSSR (깎기부 사면 전개도 그리기) ──────────

        [CommandMethod("DAONCAD", "XSSR", CommandFlags.Modal)]
        public void DrawSlopeDevelopment()
        {
            const string code = "XSSR";
            var s = SettingsStore.Load<XsSlopeDevSettings>(code);
            var key = SettingsDialog.Show(code, "깎기부 사면 전개도 그리기",
                    "횡단 단면마다 사면 꺾인 점을 지정해 엑셀로 내보내고, 엑셀 정보로 사면 전개도(소단선 포함)를 그립니다. 자동 작성은 사면선 레이어를 읽어 직고·사면장 전개도를 그립니다.", s,
                    new[] { new DialogAction("OUT", "횡단 정보 엑셀로"), new DialogAction("DRAW", "엑셀 정보로 전개도"), new DialogAction("go", "자동 작성") });
            if (key == null) return;
            if (key == "OUT") { DevExport(s); return; }
            if (key == "DRAW") { DevDraw(s); return; }

            var secs = XsScan.Batch(s, needSta: true, needGh: false);
            if (secs == null || secs.Count == 0) return;

            var layerSet = new HashSet<string>((s.SlopeLayers ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
            var devItems = new List<(double sta, string label, double hVal, double vHeight, double sLen)>();

            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                var slopeCurves = new List<(Curve c, Extents3d ext)>();
                foreach (ObjectId id in space)
                    if (tr.GetObject(id, OpenMode.ForRead) is Curve c && (layerSet.Count == 0 || layerSet.Contains(c.Layer)))
                        try { slopeCurves.Add((c, c.GeometricExtents)); } catch (System.Exception) { }

                foreach (var sec in secs.Where(x => x.Sta.HasValue).OrderBy(x => x.Sta.Value))
                {
                    int dir = s.Side == XsDevSide.Right ? 1 : -1;
                    double gx0 = sec.Ground.Count > 0 ? sec.Ground.Min(p => p.x) : sec.C.X - 50 * sec.U;
                    double gx1 = sec.Ground.Count > 0 ? sec.Ground.Max(p => p.x) : sec.C.X + 50 * sec.U;
                    double gy0 = sec.Ground.Count > 0 ? sec.Ground.Min(p => p.y) - 20 * sec.UV : sec.C.Y - 20 * sec.UV;
                    double gy1 = sec.Ground.Count > 0 ? sec.Ground.Max(p => p.y) + 20 * sec.UV : sec.C.Y + 20 * sec.UV;

                    List<(double x, double y)> bestPts = null;
                    foreach (var sc in slopeCurves)
                    {
                        if (sc.ext.MaxPoint.X < gx0 || sc.ext.MinPoint.X > gx1 || sc.ext.MaxPoint.Y < gy0 || sc.ext.MinPoint.Y > gy1) continue;
                        double midX = (sc.ext.MinPoint.X + sc.ext.MaxPoint.X) / 2;
                        if ((midX - sec.C.X) * dir < 0) continue;
                        var pts = XsScan.CurvePts(tr, sc.c.ObjectId);
                        if (pts != null && pts.Count >= 2) { bestPts = pts; break; }
                    }
                    if (bestPts == null && sec.Ground.Count >= 2)
                        bestPts = sec.Ground.Where(p => (p.x - sec.C.X) * dir >= 0).ToList();
                    if (bestPts == null || bestPts.Count < 2) continue;

                    double minY = bestPts.Min(p => p.y), maxY = bestPts.Max(p => p.y);
                    double vH = (maxY - minY) / sec.UV;
                    double sL = 0;
                    for (int i = 0; i + 1 < bestPts.Count; i++)
                    {
                        double dx = (bestPts[i + 1].x - bestPts[i].x) / sec.U;
                        double dy = (bestPts[i + 1].y - bestPts[i].y) / sec.UV;
                        sL += Math.Sqrt(dx * dx + dy * dy);
                    }
                    double hVal = s.HeightMode == XsDevHeightMode.SlopeLength ? sL : vH;
                    devItems.Add((sec.Sta.Value, sec.StaText ?? Station.Format(sec.Sta.Value, s.Kind, s.NoInterval), hVal, vH, sL));
                }
            }

            if (devItems.Count == 0) { Acad.Write("\n전개할 사면 데이터가 없습니다."); return; }
            var ins = Acad.GetPoint("사면 전개도 삽입점 지정: ");
            if (ins == null) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 3);
                double sta0 = devItems[0].sta;
                double uh = s.DevUH, uv = s.DevUV, th = s.TextHeight;
                var topPts = new List<Point2d>();
                var botPts = new List<Point2d>();

                foreach (var item in devItems)
                {
                    double x = ins.Value.X + (item.sta - sta0) * uh;
                    double yTop = ins.Value.Y + item.hVal * uv;
                    botPts.Add(new Point2d(x, ins.Value.Y));
                    topPts.Add(new Point2d(x, yTop));
                    Acad.AddLine(tr, new Point3d(x, ins.Value.Y, 0), new Point3d(x, yTop, 0), s.Layer);
                    Acad.AddText(tr, new Point3d(x, yTop + th * 0.4, 0), th * 0.8, Acad.Fmt(item.hVal, 2),
                        s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                }
                if (botPts.Count >= 2) Acad.AddPolyline(tr, botPts, s.Layer);
                if (topPts.Count >= 2) Acad.AddPolyline(tr, topPts, s.Layer);

                if (s.DrawTable)
                {
                    double xEnd = ins.Value.X + (devItems[devItems.Count - 1].sta - sta0) * uh;
                    double rowH = th * 2.5, headW = th * 10;
                    string[] titles = { "측점", "직고(m)", "사면장(m)" };
                    for (int r = 0; r <= 3; r++)
                        Acad.AddLine(tr, new Point3d(ins.Value.X - headW, ins.Value.Y - r * rowH, 0), new Point3d(xEnd, ins.Value.Y - r * rowH, 0), s.Layer);
                    for (int r = 0; r < 3; r++)
                        Acad.AddText(tr, new Point3d(ins.Value.X - headW / 2, ins.Value.Y - (r + 0.5) * rowH, 0), th * 0.8,
                            titles[r], s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                    foreach (var item in devItems)
                    {
                        double x = ins.Value.X + (item.sta - sta0) * uh;
                        Acad.AddLine(tr, new Point3d(x, ins.Value.Y, 0), new Point3d(x, ins.Value.Y - 3 * rowH, 0), s.Layer);
                        Acad.AddText(tr, new Point3d(x, ins.Value.Y - 0.5 * rowH, 0), th * 0.7, item.label, s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                        Acad.AddText(tr, new Point3d(x, ins.Value.Y - 1.5 * rowH, 0), th * 0.7, Acad.Fmt(item.vHeight, 2), s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                        Acad.AddText(tr, new Point3d(x, ins.Value.Y - 2.5 * rowH, 0), th * 0.7, Acad.Fmt(item.sLen, 2), s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n깎기부 사면 전개도 ({devItems.Count}개 측점) 작성 완료.");
        }
    }
}

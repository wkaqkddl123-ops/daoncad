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

[assembly: CommandClass(typeof(DaonCad.Civil.Alignment.StationCommands))]

namespace DaonCad.Civil.Alignment
{
    public sealed class StationMarkStyle
    {
        public StaFormatSettings Fmt;
        public double TickLength = 2, CircleInterval = 100, TextInterval = 100, Gap = 3, TextHeight = 2, CircleRadius = 0.75, TextWidth = 1;
        public int EndDecimals = 3;
        public StaTextPos Pos = StaTextPos.PerpLeft;
        public string Layer = "DC-선형-측점";
        public bool Circles = true, Texts = true;
        /// <summary>null이면 간격 규칙, 아니면 이 측점들만 문자</summary>
        public Func<double, bool> TextIf;
        public int? Decimals;
        public Func<double, (double x, double y, double angle)> DesignPoint;
        public double? DesignEnd;
    }

    /// <summary>선형에 측점 선·원·문자 표기 (ALSTA, ALHA 공용)</summary>
    public static class StationMarks
    {
        /// <summary>시점·종점 + 간격 배수 측점</summary>
        public static List<double> Interval(Align a, double interval)
        {
            try { return AlignmentData.Regular(a.Start, a.End, interval); }
            catch (ArgumentException ex) { Acad.Write("\n" + ex.Message); return new List<double>(); }
        }

        public static void Draw(Transaction tr, Align a, IEnumerable<double> stations, StationMarkStyle st)
        {
            Acad.EnsureLayer(tr, st.Layer, 7);
            foreach (var s in stations)
            {
                Point3d p;
                Vector3d dir;
                if (st.DesignPoint != null)
                {
                    var q = st.DesignPoint(s);
                    p = new Point3d(q.x, q.y, 0);
                    dir = new Vector3d(Math.Cos(q.angle), Math.Sin(q.angle), 0);
                }
                else { p = a.At(s); dir = a.Dir(s); }
                var left = dir.RotateBy(Math.PI / 2, Vector3d.ZAxis);
                if (st.TickLength > 0) Acad.AddLine(tr, p - left * st.TickLength / 2, p + left * st.TickLength / 2, st.Layer);
                bool isEnd = Math.Abs(s - (st.DesignEnd ?? a.End)) < 1e-6;
                if (st.Circles && st.CircleInterval > 0 && (AlignMath.IsMultiple(s, st.CircleInterval) || isEnd))
                    AlignDraw.Circle(tr, p, st.CircleRadius, st.Layer);
                bool text = st.TextIf != null ? st.TextIf(s) : st.TextInterval > 0 && AlignMath.IsMultiple(s, st.TextInterval) || isEnd;
                if (st.Texts && text)
                {
                    int dec = st.Decimals ?? (isEnd && !AlignMath.IsMultiple(s, 1) ? st.EndDecimals : st.Fmt.Decimals);
                    AlignDraw.StaLabel(tr, p, dir, st.Fmt.Text(s, dec), st.Pos, st.Gap, st.TextHeight, st.Layer, st.TextWidth);
                }
            }
        }
    }

    public enum StaRun
    {
        [Label("선형 측점 간격")] Interval,
        [Label("교차 선")] Crossing,
        [Label("엑셀 측점 목록")] Excel,
    }

    public sealed class StaWriteSettings : StaFormatSettings
    {
        [Setting("측점 표기 간격 (m)", "측점 선 및 원", Order = -10)]
        public double Interval { get; set; } = 20;

        [Setting("측점 선 길이", "측점 선 및 원", Order = -10)]
        public double TickLength { get; set; } = 2;

        [Setting("측점 원 표기", "측점 선 및 원", Order = -10)]
        public bool Circles { get; set; } = true;

        [Setting("측점 원 표기 간격", "측점 선 및 원", Order = -10, EnableIf = "Circles", Tip = "종점은 늘 원")]
        public double CircleInterval { get; set; } = 100;

        [Setting("측점 원 반지름", "측점 선 및 원", Order = -10, EnableIf = "Circles")]
        public double CircleRadius { get; set; } = 0.75;

        [Setting("선택 부분이 시점이 되도록", "측점 선 및 원", Order = -10, Tip = "해제하면 선을 그린 방향대로")]
        public bool PickedSideStart { get; set; } = true;

        [Setting("측점·좌표 엑셀로 내보내기", "측점 선 및 원", Order = -10)]
        public bool Export { get; set; }

        [Setting("교차선 레이어만 (쉼표로)", "측점 선 및 원", Order = -10, Pick = PickKind.Layer)]
        public string CrossLayers { get; set; } = "";

        [Setting("측점 문자", "측점 문자", Column = 1)]
        public bool Texts { get; set; } = true;

        [Setting("문자 위치", "측점 문자", Column = 1, EnableIf = "Texts")]
        public StaTextPos Pos { get; set; } = StaTextPos.PerpLeft;

        [Setting("선형 ~ 문자 간격", "측점 문자", Column = 1, EnableIf = "Texts")]
        public double Gap { get; set; } = 3;

        [Setting("문자 표기 간격 (km 간격)", "측점 문자", Column = 1, EnableIf = "Texts")]
        public double TextInterval { get; set; } = 100;

        [Setting("문자 글꼴 (문자 스타일)", "측점 문자", Column = 1, Pick = PickKind.TextStyle, EnableIf = "Texts")]
        public string TextStyle { get; set; } = "";

        [Setting("문자 높이", "측점 문자", Column = 1, Pick = PickKind.TextHeight, EnableIf = "Texts")]
        public double TextHeight { get; set; } = 2;

        [Setting("문자 폭", "측점 문자", Column = 1, EnableIf = "Texts")]
        public double TextWidth { get; set; } = 1;

        [Setting("종점 소수 자리", "측점 문자", Column = 1, EnableIf = "Texts")]
        public int EndDecimals { get; set; } = 3;

        [Setting("교차 선 측점 소수 자리", "측점 문자", Column = 1, EnableIf = "Texts")]
        public int CrossDecimals { get; set; } = 3;

        [Setting("엑셀 목록: 정체인만 문자", "측점 문자", Column = 1, EnableIf = "Texts")]
        public bool ExcelFullOnly { get; set; } = true;

        [Setting("레이어", "측점 문자", Column = 1, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-선형-측점";
    }

    public enum LeaderRun
    {
        [Label("도면 시점, 종점 지정")] TwoPoints,
        [Label("엑셀 시점, 종점 목록")] Excel,
        [Label("한 점씩 사용자 지정")] OnePoint,
    }

    public enum LengthBy
    {
        [Label("중심 선 사이 연장")] Center,
        [Label("선택한 객체 길이")] Objects,
    }

    public enum RoundMode
    {
        [Label("반올림")] Round,
        [Label("올림")] Up,
        [Label("내림")] Down,
    }

    public sealed class LeaderSettings : StaFormatSettings
    {
        [Setting("실행 방식", "기본 설정", Order = -10, Radio = true)]
        public LeaderRun Mode { get; set; } = LeaderRun.TwoPoints;

        [Setting("도면 축척", "기본 설정", Order = -10, Tip = "1000 = 도면 1이 1m")]
        public double Scale { get; set; } = 1000;

        [Setting("중심선 Offset", "기본 설정", Order = -10, EnableIf = "Mode=TwoPoints", Tip = "인출선 위치에 중심선을 Offset 복사해 두 측점 사이로 자른다")]
        public bool OffsetCenter { get; set; }

        [Setting("CSV 파일로 (엑셀 대신)", "기본 설정", Order = -10, EnableIf = "Mode=Excel")]
        public bool FromFile { get; set; }

        [Setting("엑셀 값 그대로 연장 표기", "기본 설정", Order = -10, EnableIf = "Mode=Excel")]
        public bool LengthAsIs { get; set; } = true;

        [Setting("연장 산출", "기본 설정", Order = -10, EnableIf = "Mode=TwoPoints")]
        public LengthBy LengthMode { get; set; } = LengthBy.Center;

        [Setting("표기 명칭", "기본 설정", Order = -10, EnableIf = "Mode=TwoPoints")]
        public string Name { get; set; } = "V형측구";

        [Setting("연장 소수", "기본 설정", Order = -10)]
        public int LengthDecimals { get; set; } = 2;

        [Setting("연장 머리말", "기본 설정", Order = -10)]
        public string LengthPrefix { get; set; } = "L=";

        [Setting("연장 꼬리말", "기본 설정", Order = -10)]
        public string LengthSuffix { get; set; } = "m";

        [Setting("측점 거리 처리", "측점 문자", Column = 1)]
        public RoundMode Rounding { get; set; } = RoundMode.Round;

        [Setting("처리 소수 자리", "측점 문자", Column = 1)]
        public int RoundDecimals { get; set; } = 2;

        [Setting("측점 문자 표기 기준", "측점 문자", Column = 1, Tip = "선형 중심에서 거리면 문자가 늘 선형에서 같은 거리 선상에 놓인다")]
        public LeaderTextFrom TextFrom { get; set; } = LeaderTextFrom.LeaderEnd;

        [Setting("문자 표기 거리", "측점 문자", Column = 1, Tip = "축척 1000 기준 도면 거리")]
        public double TextDistance { get; set; } = 10;

        [Setting("문자 글꼴 (문자 스타일)", "측점 문자", Column = 1, Pick = PickKind.TextStyle)]
        public string TextStyle { get; set; } = "";

        [Setting("문자 높이", "측점 문자", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2;

        [Setting("문자 폭", "측점 문자", Column = 1)]
        public double TextWidth { get; set; } = 1;

        [Setting("인출선 레이어", "인출", Column = 1, Pick = PickKind.Layer)]
        public string LineLayer { get; set; } = "DC-선형-인출선";

        [Setting("문자 레이어", "인출", Column = 1, Pick = PickKind.Layer)]
        public string TextLayer { get; set; } = "DC-선형-인출문자";

        [Setting("중심 ~ 인출 시작 거리", "인출", Column = 1, Tip = "축척 1000 기준 도면 거리")]
        public double LeaderStart { get; set; } = 3;

        [Setting("중심 ~ 인출 끝 거리", "인출", Column = 1)]
        public double LeaderEnd { get; set; } = 25;

        [Setting("인출선 표기", "인출", Column = 1)]
        public bool DrawLeader { get; set; } = true;

        [Setting("Dot 표기", "인출", Column = 1)]
        public bool Dot { get; set; } = true;

        [Setting("Dot 직경", "인출", Column = 1, EnableIf = "Dot")]
        public double DotSize { get; set; } = 0.8;

        public double K => 1000.0 / (Scale <= 0 ? 1000 : Scale);

        public double Rounded(double sta)
        {
            double f = Math.Pow(10, Math.Max(0, RoundDecimals));
            switch (Rounding)
            {
                case RoundMode.Up: return Math.Ceiling(sta * f - 1e-9) / f;
                case RoundMode.Down: return Math.Floor(sta * f + 1e-9) / f;
                default: return Math.Round(sta * f, MidpointRounding.AwayFromZero) / f;
            }
        }
    }

    public enum LeaderTextFrom
    {
        [Label("인출선 끝에서 거리")] LeaderEnd,
        [Label("선형 중심에서 거리")] Center,
    }

    public enum StaShow
    {
        [Label("측점")] Station,
        [Label("측점을 거리로")] Distance,
        [Label("측점 및 거리 모두")] Both,
    }

    public sealed class StaQuerySettings : StaFormatSettings
    {
        [Setting("선형 축척", "설정", Order = -10, Tip = "1000 = 도면 1이 1m. 1:1200 도면이면 1200")]
        public double Scale { get; set; } = 1000;

        [Setting("표기 값", "설정", Order = -10)]
        public StaShow Show { get; set; } = StaShow.Station;

        [Setting("거리 소수 자리", "설정", Order = -10)]
        public int DistDecimals { get; set; } = 3;

        [Setting("측점 도면 표기", "측점 도면 표기", Column = 1, Tip = "해제하면 명령창에만 (조회 점 지정만)")]
        public bool ToDrawing { get; set; } = true;

        [Setting("문자 위치", "측점 도면 표기", Column = 1)]
        public StaTextPos Pos { get; set; } = StaTextPos.Horizontal;

        [Setting("선형 ~ 문자 간격", "측점 도면 표기", Column = 1)]
        public double Gap { get; set; } = 3;

        [Setting("문자 글꼴 (문자 스타일)", "측점 도면 표기", Column = 1, Pick = PickKind.TextStyle)]
        public string TextStyle { get; set; } = "";

        [Setting("문자 높이", "측점 도면 표기", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2;

        [Setting("문자 폭", "측점 도면 표기", Column = 1)]
        public double TextWidth { get; set; } = 1;

        [Setting("레이어", "측점 도면 표기", Column = 1, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-선형-측점조회";
    }

    public enum OffsetRun
    {
        [Label("설정 측점 간격마다")] Interval,
        [Label("그려진 교차 횡단선 선택")] DrawnLines,
        [Label("엑셀 측점 목록")] Excel,
    }

    public sealed class OffsetQuerySettings : StaFormatSettings
    {
        [Setting("실행 방식", "실행 설정", Order = -10, Radio = true)]
        public OffsetRun Mode { get; set; } = OffsetRun.Interval;

        [Setting("측점 간격 (m)", "실행 설정", Order = -10, EnableIf = "Mode=Interval")]
        public double Interval { get; set; } = 20;

        [Setting("횡단선 레이어만 (쉼표로)", "실행 설정", Order = -10, EnableIf = "Mode=DrawnLines", Pick = PickKind.Layer)]
        public string CrossLayers { get; set; } = "";

        [Setting("CSV 파일로 (엑셀 대신)", "실행 설정", Order = -10, EnableIf = "Mode=Excel")]
        public bool FromFile { get; set; }

        [Setting("대응 측점 조회", "실행 설정", Order = -10, Tip = "다른 선 위 교차점까지 그 선의 거리(대응 측점)도 같이")]
        public bool Corresponding { get; set; }

        [Setting("대응 선형 시작", "대응 측점", Column = 1, EnableIf = "Corresponding", Tip = "숫자 또는 0+000")]
        public string CorrStart { get; set; } = "0";

        [Setting("대응 선형 시작 도면 지정", "대응 측점", Column = 1, EnableIf = "Corresponding")]
        public bool CorrStartByPick { get; set; }

        [Setting("대응 측점 소수", "대응 측점", Column = 1, EnableIf = "Corresponding")]
        public int CorrDecimals { get; set; } = 3;

        [Setting("거리 제외 (0 = 안 함)", "대응 측점", Column = 1, EnableIf = "Corresponding", Tip = "본선에서 이 거리보다 멀면 대응 측점 산출 안 함")]
        public double ExcludeDist { get; set; }

        [Setting("거리 소수", "실행 설정", Order = -10)]
        public int DistDecimals { get; set; } = 3;

        [Setting("도면에 표기", "조회 결과", Column = 1)]
        public bool ToDrawing { get; set; } = true;

        [Setting("엑셀로 (또는 CSV)", "조회 결과", Column = 1)]
        public bool ToExcel { get; set; } = true;

        [Setting("선 표기", "조회 결과", Column = 1, EnableIf = "ToDrawing")]
        public bool DrawLines { get; set; } = true;

        [Setting("측점별 수평 선으로 표기", "조회 결과", Column = 1, EnableIf = "ToDrawing", Tip = "중심과 이격 거리에 정점이 있는 수평 폴리선 (횡단에 붙여넣기 편함)")]
        public bool Horizontal { get; set; }

        [Setting("문자 높이", "조회 결과", Column = 1, Pick = PickKind.TextHeight, EnableIf = "ToDrawing")]
        public double TextHeight { get; set; } = 1.5;

        [Setting("레이어", "조회 결과", Column = 1, Pick = PickKind.Layer, EnableIf = "ToDrawing")]
        public string Layer { get; set; } = "DC-선형-이격";
    }

    public enum CalcOutput
    {
        [Label("기존 문자 수정")] Modify,
        [Label("도면에 쓰기")] Write,
        [Label("명령창에 표기")] CommandLine,
    }

    public sealed class StaDistSettings
    {
        [Setting("측점 구분", "기본 설정", Radio = true)]
        public StationKind Kind { get; set; } = StationKind.Sta;

        [Setting("NO 측점 간격 (m)", "기본 설정", EnableIf = "Kind=No")]
        public double NoInterval { get; set; } = 20;

        [Setting("소수 자리", "기본 설정")]
        public int Decimals { get; set; } = 2;

        [Setting("계산 결과", "기본 설정", Radio = true)]
        public CalcOutput Output { get; set; } = CalcOutput.Write;

        [Setting("천 단위 구분 기호", "기본 설정")]
        public bool Thousands { get; set; } = true;

        [Setting("실행 반복", "기본 설정")]
        public bool Repeat { get; set; } = true;

        [Setting("머리말", "문자", Column = 1)]
        public string Prefix { get; set; } = "L=";

        [Setting("꼬리말", "문자", Column = 1)]
        public string Suffix { get; set; } = "m";

        [Setting("문자 글꼴 (문자 스타일)", "문자", Column = 1, Pick = PickKind.TextStyle, EnableIf = "Output=Write")]
        public string TextStyle { get; set; } = "";

        [Setting("문자 높이", "문자", Column = 1, Pick = PickKind.TextHeight, EnableIf = "Output=Write")]
        public double TextHeight { get; set; } = 2;

        [Setting("레이어", "문자", Column = 1, Pick = PickKind.Layer, EnableIf = "Output=Write")]
        public string Layer { get; set; } = "DC-선형-연장";

        [Setting("문자 폭 비율", "문자", Column = 1, EnableIf = "Output=Write")]
        public double TextWidth { get; set; } = 1;
    }

    public enum NumStaMode
    {
        [Label("거리 문자 → 측점 문자")] ToStation,
        [Label("측점 문자 → 거리 문자")] ToNumber,
    }

    public sealed class NumStaSettings
    {
        [Setting("실행 방식", "설정", Radio = true)]
        public NumStaMode Mode { get; set; } = NumStaMode.ToStation;

        [Setting("원본 아래에 새로 쓰기", "설정", Tip = "원본 문자는 그대로 두고 아래에 바꾼 문자를 쓴다")]
        public bool WriteBelow { get; set; }

        [Setting("측점 구분", "설정", Radio = true)]
        public StationKind Kind { get; set; } = StationKind.No;

        [Setting("NO 측점 간격 (m)", "설정", EnableIf = "Kind=No")]
        public double NoInterval { get; set; } = 20;

        [Setting("소수 자리", "설정")]
        public int Decimals { get; set; } = 0;

        [Setting("머리말", "설정", Tip = "예: NO. / STA.")]
        public string Prefix { get; set; } = "NO.";

        [Setting("꼬리말", "설정")]
        public string Suffix { get; set; } = "";
    }

    public enum InterpSource
    {
        [Label("엑셀(CSV)에 기록된 측점")] List,
        [Label("도면에서 선 선택")] Lines,
    }

    public enum InterpLabel
    {
        [Label("NO 측점")] No,
        [Label("STA 측점")] Sta,
        [Label("누가거리")] Dist,
    }

    public enum InterpDirection
    {
        [Label("실시에서 기본 직교 방향")] DetailNormal,
        [Label("실시 설계 측점 방향 (기본에 수선)")] BaseFoot,
    }

    public sealed class InterpSettings
    {
        [Setting("기본 설계 측점 간격 (NO)", "기본 설계", Tip = "STA 측점이면 1000")]
        public double BaseInterval { get; set; } = 200;

        [Setting("기본 설계 선형 시작", "기본 설계", Tip = "숫자 또는 NO 1+0 / STA 0+000")]
        public string BaseStart { get; set; } = "0";

        [Setting("실제 STA (기본)", "기본 설계", Tip = "NO 표기지만 실제는 STA 측점(1km마다 + 앞 자리 변함)")]
        public bool BaseIsSta { get; set; }

        [Setting("기본 선형 시작 도면 지정", "기본 설계", Tip = "실행 중 측점을 아는 점을 지정하고 그 측점 입력")]
        public bool BaseStartByPick { get; set; }

        [Setting("CSV 파일로 (엑셀 대신)", "기본 설계")]
        public bool FromFile { get; set; }

        [Setting("엑셀 시트 선택", "기본 설계")]
        public bool ChooseSheet { get; set; }

        [Setting("기본과 실시 선형 같음", "실시 설계", Column = 1)]
        public bool SameAlign { get; set; }

        [Setting("방향 반대", "실시 설계", Column = 1, EnableIf = "SameAlign")]
        public bool Reverse { get; set; }

        [Setting("실시 설계 측점 간격 (NO)", "실시 설계", Column = 1)]
        public double DetailInterval { get; set; } = 20;

        [Setting("실시 설계 선형 시작", "실시 설계", Column = 1)]
        public string DetailStart { get; set; } = "0";

        [Setting("실제 STA (실시)", "실시 설계", Column = 1)]
        public bool DetailIsSta { get; set; }

        [Setting("실시 선형 시작 도면 지정", "실시 설계", Column = 1)]
        public bool DetailStartByPick { get; set; }

        [Setting("보간 방향", "실시 설계", Column = 1, EnableIf = "Source=List", Tip = "실시 측점이 기본 설계의 어느 측점인지 판단")]
        public InterpDirection Direction { get; set; } = InterpDirection.DetailNormal;

        [Setting("실시 설계 정체인 자동 삽입", "실시 설계", Column = 1, EnableIf = "Source=List", Tip = "목록에 + 체인만 있어도 사이 정체인을 함께 보간")]
        public bool AddFullChains { get; set; } = true;

        [Setting("검토용 선 그리기", "검토", Column = 1)]
        public bool ReviewLines { get; set; }

        [Setting("검토용 측점 표기", "검토", Column = 1)]
        public bool ReviewText { get; set; }

        [Setting("검토 문자 높이", "검토", Column = 1, Pick = PickKind.TextHeight)]
        public double ReviewHeight { get; set; } = 2;

        [Setting("검토 레이어", "검토", Column = 1, Pick = PickKind.Layer)]
        public string ReviewLayer { get; set; } = "DC-보간-검토";

        [Setting("보간 측점", "실시 설계", Column = 1, Radio = true)]
        public InterpSource Source { get; set; } = InterpSource.List;

        [Setting("특정 레이어 선만 (쉼표로)", "실시 설계", Column = 1, EnableIf = "Source=Lines", Pick = PickKind.Layer)]
        public string Layers { get; set; } = "";

        [Setting("엑셀 표기", "실시 설계", Column = 1)]
        public InterpLabel Label { get; set; } = InterpLabel.No;

        [Setting("소수 자리", "실시 설계", Column = 1)]
        public int Decimals { get; set; } = 3;
    }

    /// <summary>
    /// 측점 명령: ALSTA 선형에 측점 쓰기, ALLDR 측점 인출선, ALGET 측점 조회, ALOFF 이격 거리 조회,
    /// ALSTD 측점 문자 거리 계산, ALSTN 측점 문자 ↔ 숫자, ALHWL 기본 설계 자료로 실시 설계 보간
    /// </summary>
    public sealed class StationCommands
    {
        // ── ALSTA ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "ALSTA", CommandFlags.Modal)]
        public void WriteStations()
        {
            const string code = "ALSTA";
            var s = SettingsStore.Load<StaWriteSettings>(code);
            var key = SettingsDialog.Show(code, "선형에 측점 쓰기", "선택한 선형에 측점 선·원·문자를 표기합니다.", s,
                new[] { new DialogAction("go", "선형 선택"), new DialogAction("X", "교차선"), new DialogAction("XLS", "엑셀 측점") });
            if (key == null) return;
            if (s.Kind == StationKind.No && s.NoInterval <= 0 || s.Interval <= 0)
            { Acad.Write("\n측점 간격은 0보다 커야 합니다."); return; }
            var run = key == "X" ? StaRun.Crossing : key == "XLS" ? StaRun.Excel : StaRun.Interval;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var a = s.StartByPick
                    ? Align.PickConfirm(tr, "선형 선택: ", s, s.PickedSideStart)
                    : Align.Pick(tr, "선형 선택 (시점 쪽): ", s.Start(), s.PickedSideStart);
                if (a == null) return;
                List<double> stations;
                var style = new StationMarkStyle
                {
                    Fmt = s, TickLength = s.TickLength, CircleInterval = s.CircleInterval, TextInterval = s.TextInterval, Gap = s.Gap,
                    TextHeight = s.TextHeight, TextWidth = s.TextWidth, CircleRadius = s.CircleRadius, EndDecimals = s.EndDecimals,
                    Pos = s.Pos, Layer = s.Layer, Circles = s.Circles, Texts = s.Texts,
                };
                if (run == StaRun.Interval) stations = StationMarks.Interval(a, s.Interval);
                else if (run == StaRun.Crossing)
                {
                    var ids = AlignDraw.SelectLines("선형과 교차하는 선들 선택: ", s.CrossLayers);
                    if (ids == null) return;
                    stations = ProfileExtractCommand.Dedupe(ids.Where(i => i != a.Id)
                        .SelectMany(i => a.Crossings((Curve)tr.GetObject(i, OpenMode.ForRead))), 1e-6);
                    style.Circles = s.Circles;
                    style.TextIf = _ => true;
                    style.Decimals = s.CrossDecimals;
                }
                else
                {
                    var rows = AlignDraw.ReadRows(false, "측점 목록 (한 열)");
                    if (rows == null) return;
                    stations = ProfileExtractCommand.Dedupe(rows.Select(r => r.Length > 0 ? Station.Parse(r[0], s.Kind, s.NoInterval) : null)
                        .Where(v => v.HasValue && a.Contains(v.Value)).Select(v => v.Value), 1e-6);
                    style.TextIf = v => !s.ExcelFullOnly || AlignMath.IsMultiple(v, s.Kind == StationKind.No ? s.NoInterval : s.Interval);
                    style.Decimals = null;
                }
                Acad.UseTextStyle(tr, s.TextStyle);
                if (stations.Count == 0) { Acad.Write("\n선형 범위 안에 표기할 측점이 없습니다."); return; }
                StationMarks.Draw(tr, a, stations, style);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n측점 {stations.Count}개 표기 (연장 {a.Length:0.000}m)");
                if (s.Export)
                    Tables.ToExcel(new[] { "측점", "누가거리", "X", "Y" },
                        stations.Select(v => { var p = a.At(v); return new object[] { s.Plain(v), Math.Round(v, 4), Math.Round(p.X, 4), Math.Round(p.Y, 4) }; }).ToList());
            }
        }

        // ── ALLDR ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "ALLDR", CommandFlags.Modal)]
        public void Leaders()
        {
            const string code = "ALLDR";
            var s = SettingsStore.Load<LeaderSettings>(code);
            if (SettingsDialog.Show(code, "측점 인출선 표기", "평면도 구조물 시점·종점에 측점 인출선과 명칭·연장을 표기합니다.", s,
                new[] { new DialogAction("go", "실행") }) == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var a = Align.PickConfirm(tr, "선형 선택: ", s);
                if (a == null) return;
                Acad.EnsureLayer(tr, s.LineLayer, 1);
                Acad.EnsureLayer(tr, s.TextLayer, 7);
                Acad.UseTextStyle(tr, s.TextStyle);
                int n = 0;
                if (s.Mode == LeaderRun.Excel)
                {
                    var rows = AlignDraw.ReadRows(s.FromFile, "시점, 종점, 위치(L/R/A), 문자, 연장");
                    if (rows == null) return;
                    foreach (var r in rows)
                    {
                        if (r.Length < 2) continue;
                        var s1 = Station.Parse(r[0], s.Kind, s.NoInterval); var s2 = Station.Parse(r[1], s.Kind, s.NoInterval);
                        if (s1 == null || s2 == null) continue;
                        string side = r.Length > 2 ? r[2].Trim().ToUpperInvariant() : "A";
                        string name = r.Length > 3 ? r[3].Trim() : "";
                        string len = r.Length > 4 ? LengthText(r[4], s) : LengthText(Math.Abs(s2.Value - s1.Value), s);
                        foreach (int sg in Sides(side))
                        {
                            Leader(tr, a, s1.Value, sg, s, $"{name} 시점", len);
                            Leader(tr, a, s2.Value, sg, s, $"{name} 종점", null);
                            n += 2;
                        }
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\n인출선 {n}개");
                    return;
                }
                while (true)
                {
                    if (s.Mode == LeaderRun.OnePoint)
                    {
                        var (pt, text) = Acad.GetPointOrText("인출선 표기할 점 지정 또는 측점 입력 (끝 = 엔터): ");
                        double? sta = pt.HasValue ? s.Rounded(a.StaOf(pt.Value)) : text != null ? Station.Parse(text, s.Kind, s.NoInterval) : null;
                        if (sta == null) break;
                        var side = AskSide(); if (side == null) break;
                        foreach (int sg in Sides(side)) { Leader(tr, a, sta.Value, sg, s, null, null); n++; }
                        continue;
                    }
                    var p1 = Acad.GetPoint("첫번째 점 지정 (끝 = 엔터): ");
                    if (p1 == null) break;
                    var p2 = Acad.GetPoint("두번째 점 지정: ", p1);
                    if (p2 == null) break;
                    double a1 = s.Rounded(a.StaOf(p1.Value)), a2 = s.Rounded(a.StaOf(p2.Value));
                    if (a2 < a1) { var t = a1; a1 = a2; a2 = t; var tp = p1; p1 = p2; p2 = tp; }
                    double length = a2 - a1;
                    if (s.LengthMode == LengthBy.Objects)
                    {
                        var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n연장을 산출할 객체들 선택: " });
                        if (sel.Status != PromptStatus.OK) break;
                        length = sel.Value.GetObjectIds().Select(i => tr.GetObject(i, OpenMode.ForRead) as Curve).Where(c => c != null)
                            .Sum(c => c.GetDistanceAtParameter(c.EndParam)) / s.K;
                    }
                    var sd = AskSide(); if (sd == null) break;
                    foreach (int sg in Sides(sd))
                    {
                        Leader(tr, a, a1, sg, s, $"{s.Name} 시점", LengthText(length, s));
                        Leader(tr, a, a2, sg, s, $"{s.Name} 종점", null);
                        n += 2;
                    }
                    if (s.OffsetCenter) OffsetPiece(tr, a, a1, a2, a.Offset(p1.Value), s.LineLayer);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n인출선 {n}개");
            }
        }

        private static string AskSide() => Acad.AskKeyword("인출선 표기 방향 [좌(L)/우(R)/모두(A)] <A>: ", new[] { "L", "R", "A" }, "A");
        private static IEnumerable<int> Sides(string k) => k == "L" ? new[] { 1 } : k == "R" ? new[] { -1 } : new[] { 1, -1 };

        private static string LengthText(double v, LeaderSettings s) => s.LengthPrefix + Acad.Fmt(v, s.LengthDecimals) + s.LengthSuffix;
        private static string LengthText(string cell, LeaderSettings s)
        {
            var v = AlignDraw.Num(cell);
            if (v.HasValue) return LengthText(v.Value, s);
            if (s.LengthAsIs) return cell.Trim();
            var n = SectionMath.LastNumber(cell);
            return LengthText(n ?? 0, s);
        }

        /// <summary>측점 sta, 쪽 side(+1 좌, −1 우)에 인출선: 선 위에 측점, 아래에 명칭·연장</summary>
        private static void Leader(Transaction tr, Align a, double sta, int side, LeaderSettings s, string name, string length)
        {
            var p = a.At(sta);
            var n = a.Left(sta) * side;
            var p0 = p + n * s.LeaderStart * s.K;
            var p1 = p + n * s.LeaderEnd * s.K;
            if (s.DrawLeader) Acad.AddLine(tr, p0, p1, s.LineLayer);
            if (s.Dot) AlignDraw.Dot(tr, p0, s.DotSize * s.K, s.LineLayer);
            double ang = AlignDraw.Readable(Math.Atan2(n.Y, n.X));
            var mid = LeaderTextAt(p, p1, n, s.TextFrom, s.TextDistance * s.K);
            var up = new Vector3d(-Math.Sin(ang), Math.Cos(ang), 0) * s.TextHeight * 0.3;
            AlignDraw.Text(tr, mid + up, s.TextHeight, s.Text(sta), s.TextLayer, ang, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom, s.TextWidth);
            var below = string.Join(" ", new[] { name, length }.Where(t => !string.IsNullOrWhiteSpace(t)));
            if (below.Length > 0)
                AlignDraw.Text(tr, mid - up, s.TextHeight, below, s.TextLayer, ang, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop, s.TextWidth);
        }

        public static Point3d LeaderTextAt(Point3d center, Point3d leaderEnd, Vector3d n, LeaderTextFrom from, double dist) =>
            from == LeaderTextFrom.Center ? center + n * dist : leaderEnd - n * dist;

        /// <summary>선형을 offset 만큼 옮긴 복사본을 두 측점 사이로 잘라 넣는다</summary>
        private static void OffsetPiece(Transaction tr, Align a, double s1, double s2, double offset, string layer)
        {
            if (Math.Abs(offset) < 1e-6) return;
            var target = a.At((s1 + s2) / 2) + a.Left((s1 + s2) / 2) * offset;
            Curve best = null; double bd = double.MaxValue;
            foreach (var d in new[] { offset, -offset })
            {
                DBObjectCollection oc;
                try { oc = a.C.GetOffsetCurves(d); } catch (System.Exception) { continue; }
                foreach (Curve c in oc)
                {
                    double dist = (c.GetClosestPointTo(target, false) - target).Length;
                    if (dist < bd) { best?.Dispose(); best = c; bd = dist; } else c.Dispose();
                }
            }
            if (best == null) return;
            Point3d q1 = best.GetClosestPointTo(a.At(s1) + a.Left(s1) * offset, false), q2 = best.GetClosestPointTo(a.At(s2) + a.Left(s2) * offset, false);
            double t1 = best.GetParameterAtPoint(q1), t2 = best.GetParameterAtPoint(q2);
            if (t1 > t2) { var t = t1; t1 = t2; t2 = t; }
            var cuts = new List<double>();
            if (t1 > best.StartParam + 1e-9) cuts.Add(t1);
            if (t2 < best.EndParam - 1e-9) cuts.Add(t2);
            Curve piece = best;
            if (cuts.Count > 0)
            {
                var parts = best.GetSplitCurves(new DoubleCollection(cuts.ToArray()));
                int idx = t1 > best.StartParam + 1e-9 ? 1 : 0;
                piece = idx < parts.Count ? (Curve)parts[idx] : null;
            }
            if (piece != null) Acad.Add(tr, piece, layer);
        }

        // ── ALGET ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "ALGET", CommandFlags.Modal)]
        public void Query()
        {
            const string code = "ALGET";
            var s = SettingsStore.Load<StaQuerySettings>(code);
            var key = SettingsDialog.Show(code, "선형 측점 조회", "선형에서 점·정점·교차선·외측 객체의 측점을 조회합니다.", s,
                new[] { new DialogAction("go", "조회 점 지정"), new DialogAction("V", "폴리선 정점마다"), new DialogAction("X", "교차 선 선택"), new DialogAction("O", "외측 객체 선택") });
            if (key == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var a = Align.PickConfirm(tr, "측점을 조회할 선형 선택: ", s);
                if (a == null) return;
                bool draw = s.ToDrawing || key != "go";
                if (draw) Acad.EnsureLayer(tr, s.Layer, 2);
                Acad.UseTextStyle(tr, s.TextStyle);
                double Real(double raw) => a.Start + (raw - a.Start) * s.Scale / 1000.0;
                int n = 0;
                void Mark(Point3d at, double raw)
                {
                    double sta = Real(raw);
                    string text = s.Show == StaShow.Station ? s.Text(sta) : s.Show == StaShow.Distance ? Acad.Fmt(sta, s.DistDecimals) : $"{s.Text(sta)} ({Acad.Fmt(sta, s.DistDecimals)})";
                    Acad.Write($"\n측점 {s.Plain(sta, Math.Max(3, s.Decimals))} (거리 {Acad.Fmt(sta, s.DistDecimals)})");
                    n++;
                    if (!draw) return;
                    var on = a.At(raw);
                    AlignDraw.StaLabel(tr, s.Pos == StaTextPos.Horizontal ? at : on, a.Dir(raw), text, s.Pos, s.Gap, s.TextHeight, s.Layer, s.TextWidth);
                }
                switch (key)
                {
                    case "go":
                        while (true)
                        {
                            var p = Acad.GetPoint("측점을 조회할 점 지정 (끝 = 엔터): ");
                            if (p == null) break;
                            Mark(p.Value, a.StaOf(p.Value));
                        }
                        break;
                    case "V":
                        foreach (var v in AlignDraw.Vertices(a.C)) { var p = new Point3d(v.X, v.Y, 0); Mark(p, a.StaOf(p)); }
                        break;
                    case "X":
                        var ids = AlignDraw.SelectLines("선형과 교차되는 선들 선택: ", "");
                        if (ids == null) break;
                        foreach (var sta in ids.Where(i => i != a.Id).SelectMany(i => a.Crossings((Curve)tr.GetObject(i, OpenMode.ForRead))))
                            Mark(a.At(sta), sta);
                        break;
                    case "O":
                        var sel = AlignDraw.SelectLines("선형 외측 객체들 선택: ", "", "LINE,LWPOLYLINE,POLYLINE,POINT");
                        if (sel == null) break;
                        foreach (var id in sel.Where(i => i != a.Id))
                        {
                            var o = tr.GetObject(id, OpenMode.ForRead);
                            var pts = o is DBPoint dp ? new List<Point3d> { dp.Position } : AlignDraw.Vertices((Curve)o).Select(v => new Point3d(v.X, v.Y, 0)).ToList();
                            foreach (var p in pts) Mark(p, a.StaOf(p));
                        }
                        break;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n측점 {n}개 조회");
            }
        }

        // ── ALOFF ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "ALOFF", CommandFlags.Modal)]
        public void Offsets()
        {
            const string code = "ALOFF";
            var s = SettingsStore.Load<OffsetQuerySettings>(code);
            if (SettingsDialog.Show(code, "선형 이격 거리 조회", "기준 선형에서 다른 선들까지 측점별 이격 거리(좌 −, 우 +)와 대응 측점을 조회합니다.", s,
                new[] { new DialogAction("go", "실행") }) == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var a = Align.PickConfirm(tr, "기준 선형 중심선 선택: ", s);
                if (a == null) return;
                Align corr = null;
                List<Curve> curves;
                if (s.Corresponding)
                {
                    corr = Align.PickConfirm(tr, "대응 선형 중심선 선택: ", new StaFormatSettings
                        { Kind = s.Kind, NoInterval = s.NoInterval, StartDistance = s.CorrStart, StartByPick = s.CorrStartByPick });
                    if (corr == null) return;
                    curves = new List<Curve> { corr.C };
                }
                else
                {
                    var others = AlignDraw.SelectLines("이격 거리를 잴 선들 선택: ", "");
                    if (others == null) return;
                    curves = others.Where(i => i != a.Id).Select(i => (Curve)tr.GetObject(i, OpenMode.ForRead)).ToList();
                }
                // (측점, 횡단 선분 시작·끝)
                var cuts = new List<(double sta, Point3d from, Point3d to)>();
                double far = Math.Max(1000, a.Length);
                if (s.Mode == OffsetRun.DrawnLines)
                {
                    var ids = AlignDraw.SelectLines("교차 횡단선들 선택: ", s.CrossLayers);
                    if (ids == null) return;
                    foreach (var id in ids)
                    {
                        var x = (Curve)tr.GetObject(id, OpenMode.ForRead);
                        foreach (var sta in a.Crossings(x))
                        {
                            var p = a.At(sta);
                            var dir = (x.EndPoint - x.StartPoint); dir = new Vector3d(dir.X, dir.Y, 0).GetNormal();
                            cuts.Add((sta, p - dir * far, p + dir * far));
                        }
                    }
                }
                else
                {
                    IEnumerable<double> list;
                    if (s.Mode == OffsetRun.Interval) list = StationMarks.Interval(a, s.Interval);
                    else
                    {
                        var rows = AlignDraw.ReadRows(s.FromFile, "측점 목록 (한 열)");
                        if (rows == null) return;
                        list = rows.Select(r => r.Length > 0 ? Station.Parse(r[0], s.Kind, s.NoInterval) : null).Where(v => v.HasValue && a.Contains(v.Value)).Select(v => v.Value);
                    }
                    foreach (var sta in list) { var p = a.At(sta); var n = a.Left(sta); cuts.Add((sta, p - n * far, p + n * far)); }
                }
                if (s.ToDrawing) Acad.EnsureLayer(tr, s.Layer, 4);
                var ordered = cuts.OrderBy(c => c.sta).ToList();
                var hits = new (Point3d hit, double off)?[ordered.Count, curves.Count];
                for (int k = 0; k < ordered.Count; k++)
                {
                    var (sta, from, to) = ordered[k];
                    var p = a.At(sta);
                    var left = a.Left(sta);
                    using (var ray = new Line(from, to))
                        for (int j = 0; j < curves.Count; j++)
                        {
                            var pts = new Point3dCollection();
                            try { ray.IntersectWith(curves[j], Intersect.OnBothOperands, new Plane(), pts, IntPtr.Zero, IntPtr.Zero); } catch (System.Exception) { }
                            if (pts.Count == 0) continue;
                            var hit = pts.Cast<Point3d>().Select(Align.Flat).OrderBy(q => (q - p).Length).First();
                            hits[k, j] = (hit, AlignMath.OffsetSign((hit - p).DotProduct(left)) * (hit - p).Length);
                        }
                }
                var order = AlignMath.OrderLeftFirst(Enumerable.Range(0, curves.Count)
                    .Select(j => Enumerable.Range(0, ordered.Count).Where(k => hits[k, j] != null).Select(k => hits[k, j].Value.off).ToList()).ToList());
                var header = new List<string> { "측점", "누가거리" };
                if (corr != null) header.AddRange(new[] { "좌 (−)", "우 (+)", "대응 측점" });
                else foreach (var j in order) header.Add($"선{j + 1} 이격 (좌−/우+)");
                var rowsOut = new List<object[]>();
                Point3d? hBase = null;
                if (s.ToDrawing && s.DrawLines && s.Horizontal)
                {
                    var hp = Acad.GetPoint("이격 거리 수평 선 삽입점 지정: ");
                    if (hp != null) hBase = hp.Value;
                }
                for (int k = 0; k < ordered.Count; k++)
                {
                    double sta = ordered[k].sta;
                    var p = a.At(sta);
                    var row = new List<object> { s.Plain(sta), Math.Round(sta, 4) };
                    foreach (var j in order)
                    {
                        var h = hits[k, j];
                        if (h == null) { if (corr != null) row.AddRange(new object[] { "", "", "" }); else row.Add(""); continue; }
                        var (hit, off) = h.Value;
                        row.Add(Math.Round(off, s.DistDecimals));
                        if (corr != null)
                        {
                            // 대응 측점: 본선 좌·우 2열 + 대응 측점 (거리 제외 초과면 비움)
                            bool skip = s.ExcludeDist > 0 && Math.Abs(off) > s.ExcludeDist;
                            row.RemoveAt(row.Count - 1);
                            row.Add(off < 0 && !skip ? (object)Math.Round(off, s.DistDecimals) : "");
                            row.Add(off >= 0 && !skip ? (object)Math.Round(off, s.DistDecimals) : "");
                            row.Add(skip ? "" : s.Plain(corr.StaOf(hit), s.CorrDecimals));
                            if (skip) continue;
                        }
                        if (s.ToDrawing)
                        {
                            if (s.DrawLines && hBase == null) Acad.AddLine(tr, p, hit, s.Layer);
                            var mid = p + (hit - p) / 2;
                            double ang = AlignDraw.Readable(Math.Atan2(hit.Y - p.Y, hit.X - p.X));
                            AlignDraw.Text(tr, mid, s.TextHeight, Acad.Fmt(Math.Abs(off), s.DistDecimals), s.Layer, ang, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                        }
                    }
                    if (hBase != null)
                    {
                        // 측점별 수평 선: 중심(0)과 이격 거리마다 정점이 있는 폴리선, 측점 문자는 중심 위
                        var offs = order.Select(j => hits[k, j]).Where(h => h != null).Select(h => h.Value.off).ToList();
                        var xs = AlignMath.HorizontalVertices(offs);
                        var o = hBase.Value + new Vector3d(0, -k * s.TextHeight * 4, 0);
                        AlignDraw.Poly(tr, xs.Select(x => new AVertex(o.X + x, o.Y)).ToList(), s.Layer);
                        AlignDraw.Text(tr, o + new Vector3d(0, s.TextHeight * 0.5, 0), s.TextHeight, s.Text(sta, Math.Max(s.Decimals, 0)), s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                        foreach (var x in xs.Where(x => Math.Abs(x) > 1e-9))
                            AlignDraw.Text(tr, o + new Vector3d(x, -s.TextHeight * 0.3, 0), s.TextHeight * 0.8, Acad.Fmt(Math.Abs(x), s.DistDecimals), s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop);
                    }
                    rowsOut.Add(row.ToArray());
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n측점 {rowsOut.Count}개 × 선 {curves.Count}개 이격 거리 (좌 −, 우 +)");
                foreach (var r in rowsOut.Take(30)) Acad.Write("\n  " + string.Join(", ", r.Select(o => Convert.ToString(o, CultureInfo.InvariantCulture))));
                if (s.ToExcel && rowsOut.Count > 0) Tables.ToExcel(header, rowsOut);
            }
        }


        // ── ALSTD ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "ALSTD", CommandFlags.Modal)]
        public void StationDistance()
        {
            const string code = "ALSTD";
            var s = SettingsStore.Load<StaDistSettings>(code);
            if (SettingsDialog.Show(code, "측점 문자 거리 계산", "측점 문자 두 개를 골라 두 측점 사이 거리를 계산합니다.", s,
                new[] { new DialogAction("go", "실행") }) == null) return;
            do
            {
                var (i1, t1, _) = AlignDraw.PickText("첫번째 측점 문자 선택: ");
                if (i1.IsNull) return;
                var (i2, t2, _) = AlignDraw.PickText("두번째 측점 문자 선택: ");
                if (i2.IsNull) return;
                string text = AlignmentData.Distance(t1, t2, s.Kind, s.NoInterval, s.Decimals, s.Thousands, s.Prefix, s.Suffix);
                if (text == null) { Acad.Write("\n측점 형식과 NO 간격을 확인하세요."); continue; }
                Acad.Write($"\n{t1} ~ {t2}: {text}");
                if (s.Output == CalcOutput.CommandLine) continue;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    if (s.Output == CalcOutput.Modify)
                    {
                        var (id, _, _) = AlignDraw.PickText("내용을 수정할 문자 선택: ");
                        if (id.IsNull) return;
                        var o = tr.GetObject(id, OpenMode.ForWrite);
                        if (o is DBText dt) dt.TextString = text; else if (o is MText mt) mt.Contents = text; else if (o is AttributeReference ar) ar.TextString = text;
                    }
                    else
                    {
                        var p = Acad.GetPoint("문자 삽입 점 지정: ");
                        if (p == null) return;
                        Acad.EnsureLayer(tr, s.Layer, 7);
                        Acad.UseTextStyle(tr, s.TextStyle);
                        AlignDraw.Text(tr, p.Value, s.TextHeight, text, s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid, s.TextWidth);
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            } while (s.Repeat);
        }

        // ── ALSTN ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "ALSTN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void NumberStation()
        {
            const string code = "ALSTN";
            var s = SettingsStore.Load<NumStaSettings>(code);
            if (SettingsDialog.Show(code, "측점 문자 ↔ 숫자 변경", "거리 문자를 측점 문자로, 측점 문자를 거리 문자로 바꿉니다.", s,
                new[] { new DialogAction("go", "실행") }) == null) return;
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n바꿀 문자들 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "TEXT,MTEXT") }));
            if (sel.Status != PromptStatus.OK) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in sel.Value.GetObjectIds())
                {
                    var o = tr.GetObject(id, OpenMode.ForRead);
                    string src = AlignDraw.TextOf(o), dst = ConvertText(src, s);
                    if (dst == null) continue;
                    if (s.WriteBelow)
                    {
                        if (o is DBText t)
                        {
                            var off = new Vector3d(Math.Sin(t.Rotation), -Math.Cos(t.Rotation), 0) * t.Height * 1.6;
                            var c = (DBText)t.Clone();
                            c.TextString = dst;
                            c.TransformBy(Matrix3d.Displacement(off));
                            Acad.Add(tr, c);
                        }
                        else if (o is MText m)
                        {
                            var c = (MText)m.Clone();
                            c.Contents = dst;
                            c.TransformBy(Matrix3d.Displacement(new Vector3d(0, -m.ActualHeight * 1.3, 0)));
                            Acad.Add(tr, c);
                        }
                    }
                    else
                    {
                        o.UpgradeOpen();
                        if (o is DBText t) t.TextString = dst; else if (o is MText m) m.Contents = dst;
                    }
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개 변경");
        }

        public static string ConvertText(string src, NumStaSettings s) =>
            AlignMath.NumSta(src, s.Mode == NumStaMode.ToStation, s.Kind, s.NoInterval, s.Decimals, s.Prefix, s.Suffix);

        // ── ALHWL ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "ALHWL", CommandFlags.Modal)]
        public void Interpolate()
        {
            const string code = "ALHWL";
            var s = SettingsStore.Load<InterpSettings>(code);
            if (SettingsDialog.Show(code, "하천 기본 설계 데이터로 실시 설계 보간",
                "기본 설계 자료(첫 열 측점, 나머지 홍수량·홍수위·하폭 등)를 실시 설계 측점에 끼워 넣고 값을 보간합니다.", s,
                new[] { new DialogAction("go", "실행") }) == null) return;
            if (s.Decimals < 0 || s.Decimals > 12 ||
                !s.BaseIsSta && (!AlignmentData.Finite(s.BaseInterval) || s.BaseInterval <= 0) ||
                (!s.DetailIsSta || s.Label == InterpLabel.No) && (!AlignmentData.Finite(s.DetailInterval) || s.DetailInterval <= 0))
            { Acad.Write("\n측점 간격과 소수 자리(0~12)를 확인하세요."); return; }
            var rows = AlignDraw.ReadRows(s.FromFile, "기본 설계 자료 (측점, 값…)", s.ChooseSheet);
            if (rows == null) return;
            var data = new List<(double sta, double?[] vals)>();
            foreach (var r in rows)
            {
                if (r.Length < 2) continue;
                var sta = Station.Parse(r[0], s.BaseIsSta ? StationKind.Sta : StationKind.No, s.BaseInterval);
                if (sta == null) continue;
                var values = r.Skip(1).Select(AlignDraw.Num).ToArray();
                if (values.Any(v => v.HasValue && !AlignmentData.Finite(v.Value)))
                { Acad.Write($"\n기본 설계 측점 {sta.Value}의 자료를 확인하세요."); return; }
                data.Add((sta.Value, values));
            }
            if (data.Count < 2) { Acad.Write("\n기본 설계 자료를 2행 이상 읽지 못했습니다."); return; }
            if (data.GroupBy(d => d.sta).Any(g => g.Count() > 1))
            { Acad.Write("\n기본 설계 측점이 중복되었습니다. 한 행으로 합치세요."); return; }
            var bk = s.BaseIsSta ? StationKind.Sta : StationKind.No;
            var dk = s.DetailIsSta ? StationKind.Sta : StationKind.No;
            var baseFmt = new StaFormatSettings { Kind = bk, NoInterval = s.BaseInterval, StartDistance = s.BaseStart, StartByPick = s.BaseStartByPick };
            var detFmt = new StaFormatSettings { Kind = dk, NoInterval = s.DetailInterval, StartDistance = s.DetailStart, StartByPick = s.DetailStartByPick };
            var result = new List<(double det, double bas, double?[] vals)>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var baseA = Align.PickConfirm(tr, "기본 설계 선형 중심선 선택: ", baseFmt);
                if (baseA == null) return;
                var detA = s.SameAlign
                    ? Align.ApplyStart(new Align(baseA.C, baseA.Id, detFmt.Start(), baseA.Reversed ^ s.Reverse), detFmt)
                    : Align.PickConfirm(tr, "실시 설계 선형 중심선 선택: ", detFmt);
                if (detA == null) return;
                double detStart = detA.Start, baseStart = baseA.Start;
                var pairs = new List<(double det, double? bas)>();
                double far = Math.Max(1000, Math.Max(baseA.Length, detA.Length));
                if (s.Source == InterpSource.List)
                {
                    var list = AlignDraw.ReadRows(s.FromFile, "실시 설계 측점 목록 (한 열)", s.ChooseSheet);
                    if (list == null) return;
                    var dets = list.Select(r => r.Length > 0 ? Station.Parse(r[0], dk, s.DetailInterval) : null).Where(v => v.HasValue).Select(v => v.Value).ToList();
                    int excluded = dets.RemoveAll(v => !detA.Contains(v));
                    if (excluded > 0) Acad.Write($"\n실시 선형 범위 밖 측점 {excluded}개를 제외했습니다.");
                    if (dets.Count == 0) { Acad.Write("\n선형 범위에 해당하는 실시 측점이 없습니다."); return; }
                    try { if (s.AddFullChains) dets = AlignMath.WithFullChains(dets, dk == StationKind.Sta ? 1000 : s.DetailInterval); }
                    catch (ArgumentException e) { Acad.Write("\n" + e.Message); return; }
                    foreach (var det in ProfileExtractCommand.Dedupe(dets, 1e-6))
                    {
                        if (s.SameAlign) { pairs.Add((det, AlignMath.MapChainage(det, detStart, baseStart, baseA.Length, s.Reverse))); continue; }
                        var p = detA.At(det);
                        if (s.Direction == InterpDirection.BaseFoot) { pairs.Add((det, baseA.StaOf(p))); continue; }
                        // 실시에서 기본 직교: 실시 선형의 수직선이 기본 선형과 만나는 가장 가까운 점
                        var n = detA.Left(det);
                        using (var ray = new Line(p - n * far, p + n * far))
                        {
                            var hits = baseA.Crossings(ray).ToList();
                            pairs.Add((det, hits.Count == 0 ? (double?)null : hits.OrderBy(h => (baseA.At(h) - p).Length).First()));
                        }
                    }
                }
                else
                {
                    // 도면에서 선 선택: 선이 그려진 대로 실시·기본 선형 교차점
                    var ids = AlignDraw.SelectLines("실시 설계 선형 위 보간 위치 선들 선택: ", s.Layers);
                    if (ids == null) return;
                    foreach (var id in ids)
                    {
                        var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
                        foreach (var det in detA.Crossings(c))
                        {
                            if (s.SameAlign) { pairs.Add((det, AlignMath.MapChainage(det, detStart, baseStart, baseA.Length, s.Reverse))); continue; }
                            var hits = baseA.Crossings(c).ToList();
                            var p = detA.At(det);
                            pairs.Add((det, hits.Count == 0 ? (double?)null : hits.OrderBy(h => (baseA.At(h) - p).Length).First()));
                        }
                    }
                }
                if (s.ReviewLines || s.ReviewText) Acad.EnsureLayer(tr, s.ReviewLayer, 6);
                foreach (var (det, bas) in pairs.GroupBy(q => Math.Round(q.det, 6)).Select(g => g.First()).OrderBy(q => q.det))
                {
                    if (bas == null) { Acad.Write($"\n  {detFmt.Plain(det)}: 기본 설계 선형과 만나지 않아 건너뜀"); continue; }
                    result.Add((det, bas.Value, AlignMath.InterpolateRow(data, bas.Value)));
                    var pd = detA.At(det); var pb = baseA.At(bas.Value);
                    if (s.ReviewLines && !s.SameAlign) Acad.AddLine(tr, pd, pb, s.ReviewLayer);
                    if (s.ReviewText)
                    {
                        AlignDraw.Text(tr, pd, s.ReviewHeight, detFmt.Text(det, s.Decimals), s.ReviewLayer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);
                        if (!s.SameAlign) AlignDraw.Text(tr, pb, s.ReviewHeight, baseFmt.Text(bas.Value, s.Decimals), s.ReviewLayer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextTop);
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            int cols = data.Max(d => d.vals.Length);
            var header = new List<string> { "측점", "기본 설계 측점", "구분" };
            header.AddRange(Enumerable.Range(1, cols).Select(i => "값" + i));
            string Lbl(double v) => s.Label == InterpLabel.Dist ? Acad.Fmt(v, s.Decimals)
                : s.Label == InterpLabel.Sta ? AlignMath.StaText(v, StationKind.Sta, 20, s.Decimals) : AlignMath.StaText(v, StationKind.No, s.DetailInterval, 2, "NO.", true, false, true);
            var all = data.Select(d => (sort: d.sta, row: new object[] { AlignMath.StaText(d.sta, bk, s.BaseInterval, 2, s.BaseIsSta ? "STA." : "NO.", true, false, true), Math.Round(d.sta, s.Decimals), "기본" }
                    .Concat(d.vals.Select(v => v.HasValue ? (object)Math.Round(v.Value, s.Decimals) : "")).ToArray()))
                .Concat(result.Select(r => (sort: r.bas, row: new object[] { Lbl(r.det), Math.Round(r.bas, s.Decimals), "실시" }
                    .Concat(r.vals.Select(v => v.HasValue ? (object)Math.Round(v.Value, s.Decimals) : "")).ToArray())))
                .OrderBy(x => x.sort).Select(x => x.row).ToList();
            Acad.Write($"\n실시 설계 측점 {result.Count}개 보간 (기본 {data.Count}행)");
            foreach (var r in result.Take(20)) Acad.Write($"\n  {Lbl(r.det)} → 기본 {r.bas:0.###}: {string.Join(", ", r.vals.Select(v => v.HasValue ? v.Value.ToString("0.###", CultureInfo.InvariantCulture) : "-"))}");
            Tables.ToExcel(header, all);
        }
    }
}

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
using DaonCad.Civil.Terrain;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Section.XsPlanRiverCommands))]

namespace DaonCad.Civil.Section
{
    public enum XsCordSource
    {
        [Label("도면 점·블록·문자 선택")] Entities,
        [Label("좌표 CSV 파일 (이름,X,Y)")] Csv,
        [Label("횡단점 지정 → 평면 좌표 산출")] SectionPoints,
    }

    public sealed class XsCordSettings : XsPlanSettings
    {
        [Setting("좌표 원본", "실행 설정", Order = -40, Radio = true)]
        public XsCordSource Source { get; set; } = XsCordSource.Entities;

        [Setting("평면에도 점과 좌표 표기", "횡단점 좌표", Order = -35, EnableIf = "Source=SectionPoints")]
        public bool OnPlan { get; set; } = true;

        [Setting("점 번호 표기", "횡단점 좌표", Order = -35, EnableIf = "Source=SectionPoints")]
        public bool NumberPoints { get; set; } = true;

        [Setting("EL 계산 및 평면 점 Z 반영", "횡단점 좌표", Order = -35, EnableIf = "Source=SectionPoints")]
        public bool WithEl { get; set; }

        [Setting("좌표·EL 문자 소수 자리", "횡단점 좌표", Order = -35, EnableIf = "Source=SectionPoints")]
        public int CoordDigits { get; set; } = 3;

        [Setting("지시선 끝점 직접 지정", "횡단점 좌표", Order = -35, EnableIf = "Source=SectionPoints")]
        public bool PickLeader { get; set; }

        [Setting("측점 허용 오차 (m)", "실행 설정", Order = -40, Tip = "선형에 투영한 측점과 횡단 측점의 최대 거리 차")]
        public double StaTol { get; set; } = 10.0;

        [Setting("기본 표기 문자", "표기", Order = -20, Tip = "점·원 등 문자가 없는 객체에 표기할 이름")]
        public string DefaultLabel { get; set; } = "지장물";

        [Setting("중심 거리 함께 표기", "표기", Order = -20)]
        public bool ShowOffset { get; set; } = true;

        [Setting("지반선 교점에 원 그리기", "표기", Order = -20)]
        public bool DrawCircle { get; set; } = true;

        [Setting("원 반지름", "표기", Order = -20, EnableIf = "DrawCircle")]
        public double CircleRadius { get; set; } = 0.5;

        [Setting("인출선 높이", "표기", Order = -20)]
        public double LeaderHeight { get; set; } = 3.0;

        [Setting("문자 높이", "표기", Order = -20, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.0;

        [Setting("표기 레이어", "표기", Order = -20, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-횡단-좌표표기";
    }

    public sealed class Xs3pSettings : XsPlanSettings
    {
        [Setting("3D 점(Point) 그리기", "평면 출력", Order = -20)]
        public bool DrawPoints { get; set; } = true;

        [Setting("횡단 정점으로 삼각망 작성", "평면 출력", Order = -20)]
        public bool DrawTin { get; set; }

        [Setting("삼각망 레이어", "평면 출력", Order = -20, EnableIf = "DrawTin", Pick = PickKind.Layer)]
        public string TinLayer { get; set; } = "DC-횡단-삼각망";

        [Setting("3D 폴리선으로 잇기", "평면 출력", Order = -20)]
        public bool Draw3dPoly { get; set; } = true;

        [Setting("EL 문자 표기", "평면 출력", Order = -20)]
        public bool WriteEl { get; set; } = true;

        [Setting("EL 문자 소수 자리 (Z 원값 유지)", "평면 출력", Order = -20, EnableIf = "WriteEl")]
        public int Decimals { get; set; } = 2;

        [Setting("문자 높이", "평면 출력", Order = -20, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.8;

        [Setting("출력 레이어", "평면 출력", Order = -20, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-횡단-3D점";
    }

    public class XsCrossDirectionSettings : XsPlanSettings
    {
        [Setting("선형에 그려 둔 측선 방향 사용", "선형", Order = -28, Tip = "교차 측점이 소수 첫째 자리까지 같은 직선만 사용합니다.")]
        public bool UseCrossLines { get; set; }

        [Setting("측선 레이어 (비우면 전체)", "선형", Order = -28, EnableIf = "UseCrossLines", Pick = PickKind.Layer)]
        public string CrossLayer { get; set; } = "";
    }

    public sealed class XsPasteSettings : XsCrossDirectionSettings
    {
        [Setting("실행 방식", "실행 설정", Order = -40, Radio = true)]
        public XsGridScope Scope { get; set; } = XsGridScope.Batch;

        [Setting("높이 차 없이 측선에 투영 (기존 방식)", "표기", Order = -20)]
        public bool FlatProjection { get; set; }

        [Setting("평면에 측점 문자 표기", "표기", Order = -20)]
        public bool WriteSta { get; set; } = true;

        [Setting("문자 높이", "표기", Order = -20, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.0;

        [Setting("붙여넣기 레이어", "표기", Order = -20, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-횡단-평면붙이기";
    }

    public sealed class XsPoleSettings : XsScanSettings
    {
        [Setting("실행 방식", "실행 설정", Order = -40, Radio = true)]
        public XsGridScope Scope { get; set; } = XsGridScope.Single;

        [Setting("폴대 위치", "폴대 설정", Order = -20)]
        public XsGridSide Side { get; set; } = XsGridSide.Left;

        [Setting("지반 끝 대신 중심 기준으로 이격", "폴대 설정", Order = -20)]
        public bool FromCenter { get; set; }

        [Setting("폭·문자 높이를 축척 1000 기준으로 환산", "폴대 설정", Order = -20)]
        public bool ScaleLabels { get; set; }

        [Setting("폴대 이격 거리 (m)", "폴대 설정", Order = -20)]
        public double MarginX { get; set; } = 2.0;

        [Setting("눈금 간격 EL (m)", "폴대 설정", Order = -20)]
        public double StepEl { get; set; } = 1.0;

        [Setting("시작 EL 내림 단위 (m)", "폴대 설정", Order = -20)]
        public double AlignEl { get; set; } = 1.0;

        [Setting("고정 높이 (m, 0=자동)", "폴대 설정", Order = -20)]
        public double FixedHeight { get; set; } = 0;

        [Setting("폴대 폭 (도면 단위)", "폴대 설정", Order = -20)]
        public double BarWidth { get; set; } = 0.6;

        [Setting("흑백 교차 솔리드 채우기", "폴대 설정", Order = -20)]
        public bool FillSolid { get; set; } = true;

        [Setting("문자 높이", "폴대 설정", Order = -20, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.9;

        [Setting("폴대 레이어", "폴대 설정", Order = -20, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-횡단-레벨폴대";
    }

    public enum XsHwlSource
    {
        [Label("고정 홍수위 값 직접 입력")] Manual,
        [Label("측점별 홍수위 CSV 파일")] Csv,
        [Label("엑셀 범위 (2~4열)")] Excel,
    }

    public enum XsWaterExtra
    {
        [Label("추가 열 없음")] None,
        [Label("홍수량 Q")] Discharge,
        [Label("여유고 (m)")] Height,
    }

    public enum WaterSymbol
    {
        [Label("삼각형")] Triangle,
        [Label("사용자 블록")] Block,
        [Label("기호 없음")] None
    }

    public sealed class XsHwlSettings : XsScanSettings
    {
        [Setting("홍수위 자료", "홍수위 설정", Order = -40, Radio = true)]
        public XsHwlSource Source { get; set; } = XsHwlSource.Manual;

        [Setting("엑셀 시트 선택", "홍수위 설정", Order = -40, EnableIf = "Source=Excel")]
        public bool ChooseSheet { get; set; }

        [Setting("자료 두 번째 열에 추가", "홍수위 설정", Order = -40, Tip = "측점, [홍수량 또는 여유고], HWL, [SWL] 순서")]
        public XsWaterExtra ExtraColumn { get; set; }

        [Setting("자료 마지막 열 SWL 함께 표기", "홍수위 설정", Order = -40)]
        public bool IncludeSwl { get; set; }

        [Setting("빈 값·누락 측점 보간 (자료 안쪽만)", "홍수위 설정", Order = -40)]
        public bool Interpolate { get; set; } = true;

        [Setting("여유고 수평선 그리기", "표기", Order = -20)]
        public bool FreeboardLine { get; set; }

        [Setting("홍수위 H.W.L (EL m)", "홍수위 설정", Order = -40, EnableIf = "Source=Manual")]
        public double FixedHwl { get; set; } = 15.0;

        [Setting("고정 홍수량으로 여유고 표시 (추가 열 없을 때)", "홍수위 설정", Order = -40)]
        public bool ShowFreeboard { get; set; }

        [Setting("계획홍수량 Q (㎥/s)", "홍수위 설정", Order = -40, EnableIf = "ShowFreeboard")]
        public double DischargeQ { get; set; } = 500;

        [Setting("수위선 그리기", "표기", Order = -20)]
        public bool DrawLine { get; set; } = true;

        [Setting("수위 문자·기호 표기", "표기", Order = -20)]
        public bool DrawMark { get; set; } = true;

        [Setting("수위 기호", "표기", Order = -20, EnableIf = "DrawMark")]
        public WaterSymbol Symbol { get; set; }

        [Setting("HWL 블록 이름", "표기", Order = -20, EnableIf = "Symbol=Block")]
        public string HwlBlock { get; set; } = "";

        [Setting("SWL 블록 이름 (공란은 HWL과 동일)", "표기", Order = -20, EnableIf = "Symbol=Block")]
        public string SwlBlock { get; set; } = "";

        [Setting("기호 블록 축척", "표기", Order = -20, EnableIf = "Symbol=Block")]
        public double MarkScale { get; set; } = 1;

        [Setting("지반 중심선 기준 (해제 시 수위선 중점)", "표기", Order = -20, EnableIf = "DrawMark")]
        public bool CenterMark { get; set; }

        [Setting("기호 좌우 이격 (도면 단위, 좌측 음수)", "표기", Order = -20, EnableIf = "DrawMark")]
        public double MarkOffset { get; set; }

        [Setting("기호에서 문자까지 (높이 배수, 0은 상단 중앙)", "표기", Order = -20, EnableIf = "DrawMark")]
        public double LabelFactor { get; set; }

        [Setting("문자 머리말", "표기", Order = -20)]
        public string Prefix { get; set; } = "H.W.L=";

        [Setting("소수 자리", "표기", Order = -20)]
        public int Decimals { get; set; } = 2;

        [Setting("문자 높이", "표기", Order = -20, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.0;

        [Setting("홍수위 레이어", "표기", Order = -20, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-횡단-홍수위";
    }

    public sealed class XsLeveeSettings : XsScanSettings
    {
        [Setting("실행 방식", "실행 설정", Order = -40, Radio = true)]
        public XsGridScope Scope { get; set; } = XsGridScope.Single;

        [Setting("엑셀에서 측점별 제방 제원 읽기", "실행 설정", Order = -40, Tip = "제목 행 포함. 측점, 하상고, 좌우 계획고·하폭·제방폭, 제내지·제외지 경사")]
        public bool ExcelPlan { get; set; }

        [Setting("엑셀 시트 선택", "실행 설정", Order = -40, EnableIf = "ExcelPlan")]
        public bool ChooseSheet { get; set; }

        [Setting("제방 위치", "하상·제방", Order = -20)]
        public XsGridSide Bank { get; set; } = XsGridSide.Both;

        [Setting("좌우 하폭 따로 지정", "하상·제방", Order = -20)]
        public bool SplitWidth { get; set; }

        [Setting("중심에서 좌안까지 (m)", "하상·제방", Order = -20, EnableIf = "SplitWidth")]
        public double LeftWidth { get; set; } = 10;

        [Setting("중심에서 우안까지 (m)", "하상·제방", Order = -20, EnableIf = "SplitWidth")]
        public double RightWidth { get; set; } = 10;

        [Setting("계획 하상고 (EL m)", "하상·제방", Order = -20)]
        public double BedEl { get; set; } = 10.0;

        [Setting("계획 하폭 (m)", "하상·제방", Order = -20)]
        public double BedWidth { get; set; } = 20.0;

        [Setting("좌안 제방고 (EL m)", "좌안 제방", Order = -18)]
        public double LeftCrownEl { get; set; } = 15.0;

        [Setting("좌안 둑마루 폭 (m)", "좌안 제방", Order = -18)]
        public double LeftCrownW { get; set; } = 4.0;

        [Setting("좌안 앞비탈 경사 (1:N)", "좌안 제방", Order = -18)]
        public double LeftFrontN { get; set; } = 2.0;

        [Setting("좌안 뒷비탈 경사 (1:N)", "좌안 제방", Order = -18)]
        public double LeftBackN { get; set; } = 2.0;

        [Setting("우안 제방고 (EL m)", "우안 제방", Order = -15)]
        public double RightCrownEl { get; set; } = 15.0;

        [Setting("우안 둑마루 폭 (m)", "우안 제방", Order = -15)]
        public double RightCrownW { get; set; } = 4.0;

        [Setting("우안 앞비탈 경사 (1:N)", "우안 제방", Order = -15)]
        public double RightFrontN { get; set; } = 2.0;

        [Setting("우안 뒷비탈 경사 (1:N)", "우안 제방", Order = -15)]
        public double RightBackN { get; set; } = 2.0;

        [Setting("둑마루 배수 경사 (%)", "표기", Order = -10)]
        public double CrownSlopePct { get; set; } = 2.0;

        [Setting("계획선 레이어", "표기", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-횡단-하천계획";
    }

    public sealed class XsRiverPlanSettings : XsCrossDirectionSettings
    {
        [Setting("중심 기준 EL 간격 (m, 0=지반선 정점)", "출력", Order = -20)]
        public double ElStep { get; set; }

        [Setting("측점 문자 높이 (0=생략)", "출력", Order = -20)]
        public double StationHeight { get; set; }

        [Setting("평면 선형에 거리/EL 문자 표기", "출력", Order = -20)]
        public bool DrawPlanText { get; set; } = true;

        [Setting("평면 횡단선 그리기", "출력", Order = -20)]
        public bool DrawCrossLine { get; set; } = true;

        [Setting("소수 자리", "출력", Order = -20)]
        public int Decimals { get; set; } = 2;

        [Setting("문자 높이", "출력", Order = -20, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.0;

        [Setting("대횡단 레이어", "출력", Order = -20, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-횡단-대횡단";
    }

    public enum XsSourceOrder
    {
        [Label("위에서 아래, 같은 높이는 왼쪽부터")] Down,
        [Label("아래에서 위, 같은 높이는 왼쪽부터")] Up,
        [Label("왼쪽에서 오른쪽, 같은 열은 위부터")] Right,
        [Label("오른쪽에서 왼쪽, 같은 열은 위부터")] Left
    }

    public sealed class XsArrangeSettings
    {
        [Setting("중심선 기준 자동 묶음", "배치 설정", Order = -20, Tip = "기준 직선과 같은 레이어·길이·방향의 직선을 찾고 창 안의 객체만 묶습니다.")]
        public bool AutoGroup { get; set; }

        [Setting("자동 묶음 원본 순서", "배치 설정", Order = -20, EnableIf = "AutoGroup")]
        public XsSourceOrder SourceOrder { get; set; }

        [Setting("도곽 내 영역 등분 (두 모서리 지정)", "배치 설정", Order = -20)]
        public bool DivideArea { get; set; }

        [Setting("도곽 내 가로 열 수", "배치 설정", Order = -20)]
        public int Cols { get; set; } = 2;

        [Setting("도곽 내 세로 행 수", "배치 설정", Order = -20)]
        public int Rows { get; set; } = 3;

        [Setting("횡단 가로 간격", "배치 설정", Order = -20)]
        public double SpacingX { get; set; } = 80;

        [Setting("횡단 세로 간격", "배치 설정", Order = -20)]
        public double SpacingY { get; set; } = 50;

        [Setting("도곽 간 가로 간격", "배치 설정", Order = -20)]
        public double SheetSpacingX { get; set; } = 220;

        [Setting("한 줄 도곽 수 (0=가로 연속, 1=세로)", "배치 설정", Order = -20)]
        public int SheetsAcross { get; set; }

        [Setting("도곽 간 세로 간격", "배치 설정", Order = -20)]
        public double SheetSpacingY { get; set; } = 180;

        [Setting("짝수 열 상향 이격", "배치 설정", Order = -20)]
        public double Stagger { get; set; }

        [Setting("도곽·범례를 각 도곽 위치에 함께 복사", "배치 설정", Order = -20)]
        public bool CopyFrame { get; set; }

        [Setting("위 → 아래 순서로 배치", "배치 설정", Order = -20)]
        public bool TopDown { get; set; }

        [Setting("원본 유지 (복사 배치)", "배치 설정", Order = -20)]
        public bool CopyMode { get; set; }
    }

    public sealed class XsBoundarySettings : XsPlanSettings
    {
        [Setting("표기 문자", "표기 설정", Order = -20)]
        public string LabelText { get; set; } = "용지경계";

        [Setting("중심 기준 거리 함께 표기", "표기 설정", Order = -20)]
        public bool ShowOffset { get; set; } = true;

        [Setting("횡단 표시선 높이", "표기 설정", Order = -20)]
        public double PoleHeight { get; set; } = 4.0;

        [Setting("교점 원 표시", "표기 설정", Order = -20)]
        public bool DrawCircle { get; set; } = true;

        [Setting("평면 교점에도 원 표시", "표기 설정", Order = -20)]
        public bool MarkOnPlan { get; set; } = true;

        [Setting("좌·우 구분 표기", "표기 설정", Order = -20, Tip = "거리 앞에 좌/우를 붙임 (예: 용지경계 (좌 12.34m))")]
        public bool SidePrefix { get; set; } = true;

        [Setting("경계 위치에 EL 표기", "표기 설정", Order = -20, Tip = "지반선 위 경계 위치의 EL. 횡단 지반고(GH) 인식이 필요")]
        public bool ShowEl { get; set; }

        [Setting("EL 소수 자리", "표기 설정", Order = -20, EnableIf = "ShowEl")]
        public int ElDecimals { get; set; } = 2;

        [Setting("횡단 표기 블록 이름 (비우면 선+문자)", "표기 설정", Order = -19, Tip = "도면에 있는 블록을 경계 위치에 삽입. '블록 가져오기'로 집어 옴")]
        public string SymbolBlock { get; set; } = "";

        [Setting("블록 축척", "표기 설정", Order = -19)]
        public double BlockScale { get; set; } = 1.0;

        [Setting("평면: 중심~경계 선", "평면 표기", Order = -18)]
        public bool PlanLine { get; set; }

        [Setting("평면: 거리 문자", "평면 표기", Order = -18)]
        public bool PlanDistText { get; set; }

        [Setting("평면: EL 문자", "평면 표기", Order = -18, Tip = "횡단 지반고(GH) 인식이 필요")]
        public bool PlanElText { get; set; }

        [Setting("평면 문자 높이", "평면 표기", Order = -18, Pick = PickKind.TextHeight)]
        public double PlanTextHeight { get; set; } = 1.0;

        [Setting("CSV 파일로 내보내기", "표기 설정", Order = -20)]
        public bool ExportCsv { get; set; }

        [Setting("문자 높이", "표기 설정", Order = -20, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.0;

        [Setting("용지경계 레이어", "표기 설정", Order = -20, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-횡단-용지경계";
    }

    /// <summary>
    /// 횡단 2차 평면·하천·배치·용지경계 명령 9개:
    /// XSCORD, XS3P, XSPASTE, XSPOL, XSHWL, XSLV, XSRC, XSARR, XSBND.
    /// </summary>
    public sealed class XsPlanRiverCommands
    {
        // ── XSCORD (평면 좌표를 횡단에 표기) ─────────

        [CommandMethod("DAONCAD", "XSCORD", CommandFlags.Modal)]
        public void ProjectCoordsToXs()
        {
            const string code = "XSCORD";
            var s = SettingsStore.Load<XsCordSettings>(code);
            if (SettingsDialog.Show(code, "평면 좌표와 횡단점 상호 표기",
                    "횡단에서 지정한 점의 평면 좌표를 산출하거나 평면 객체·CSV를 횡단에 투영합니다.", s,
                    new[] { new DialogAction("go", "횡단 표기") }) == null) return;

            if (s.Source == XsCordSource.SectionPoints)
            {
                MarkSectionPoints(s);
                return;
            }
            var secs = XsScan.Batch(s, needSta: true, needGh: false);
            if (secs == null || secs.Count == 0) return;

            var items = new List<(string name, Point3d pt)>();
            if (s.Source == XsCordSource.Csv)
            {
                var path = Acad.PickFile("좌표 CSV 파일 선택 (이름,X,Y)", "CSV 파일 (*.csv;*.txt)|*.csv;*.txt|모든 파일 (*.*)|*.*");
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                foreach (var r in XsData.ReadCsv(path))
                {
                    if (r.Length >= 3 &&
                        double.TryParse(r[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x) &&
                        double.TryParse(r[2].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
                        items.Add((string.IsNullOrWhiteSpace(r[0]) ? s.DefaultLabel : r[0].Trim(), new Point3d(x, y, 0)));
                    else if (r.Length >= 2 &&
                        double.TryParse(r[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var x2) &&
                        double.TryParse(r[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var y2))
                        items.Add((s.DefaultLabel, new Point3d(x2, y2, 0)));
                }
            }
            else
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n횡단에 표기할 평면 객체(점·원·블록·문자) 선택: " });
                if (r.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    foreach (var id in r.Value.GetObjectIds())
                    {
                        var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (e is DBPoint dp) items.Add((s.DefaultLabel, dp.Position));
                        else if (e is Circle cir) items.Add((s.DefaultLabel, cir.Center));
                        else if (e is BlockReference br) items.Add((string.IsNullOrWhiteSpace(br.Name) ? s.DefaultLabel : br.Name, br.Position));
                        else if (e is DBText dt) items.Add((dt.TextString.Trim(), dt.Position));
                        else if (e is MText mt) items.Add((mt.Text.Trim(), mt.Location));
                    }
                }
            }
            if (items.Count == 0) { Acad.Write("\n표기할 평면 좌표가 없습니다."); return; }

            int marked = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var al = s.PickAlign(tr, confirm: !Acad.IsConsole);
                if (al == null) return;
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 2);

                foreach (var (name, pt) in items)
                {
                    double sta = al.StaOf(pt), leftOff = al.Offset(pt);
                    double off = s.Reverse ? leftOff : -leftOff;
                    var sec = secs.Where(x => x.Sta.HasValue).OrderBy(x => Math.Abs(x.Sta.Value - sta)).FirstOrDefault();
                    if (sec == null || Math.Abs(sec.Sta.Value - sta) > s.StaTol) continue;

                    double x = sec.X(off);
                    var hit = XsMath.YAt(sec.Ground, x);
                    if (!hit.HasValue) { Acad.Write($"\n{name}: 지반선 범위 밖이라 제외했습니다."); continue; }
                    double y = hit.Value;
                    if (s.DrawCircle)
                        AlignDraw.Circle(tr, new Point3d(x, y, 0), Math.Max(0.1, s.CircleRadius), s.Layer);
                    double topY = y + s.LeaderHeight;
                    Acad.AddLine(tr, new Point3d(x, y, 0), new Point3d(x, topY, 0), s.Layer);
                    string label = s.ShowOffset ? $"{name} ({off:+0.00;-0.00;0.00})" : name;
                    Acad.AddText(tr, new Point3d(x, topY + s.TextHeight * 0.3, 0), s.TextHeight, label,
                        s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    marked++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n평면 좌표 {marked}개를 횡단면도에 표기했습니다.");
        }

        // ── XS3P (횡단 지반선을 선형에 3D 점 표기) ───

        private static void MarkSectionPoints(XsCordSettings s)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var al = s.PickAlign(tr, confirm: !Acad.IsConsole);
                if (al == null) return;
                int count = 0;
                bool finish = false;
                int digits = Math.Max(0, Math.Min(10, s.CoordDigits));
                while (!finish)
                {
                    var sec = XsScan.Single(s, needSta: true, needGh: s.WithEl, needGround: false);
                    if (sec == null) break;
                    double sta = sec.Sta.Value;
                    if (!al.Contains(sta)) { Acad.Write("\n선형 범위 밖의 측점입니다."); continue; }
                    int number = 0;
                    while (true)
                    {
                        var input = Acad.Ed.GetPoint(new PromptPointOptions("\n횡단점 지정 (엔터=다음 단면, Esc=완료): ") { AllowNone = true });
                        if (input.Status != PromptStatus.OK) { finish = input.Status != PromptStatus.None; break; }
                        var p = input.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                        var tip = s.PickLeader ? Acad.GetPoint("지시선 끝점 지정: ", p) : p + Vector3d.YAxis * s.LeaderHeight;
                        if (!tip.HasValue) { finish = true; break; }
                        if (count == 0) { Acad.UseTextStyle(tr, null); Acad.EnsureLayer(tr, s.Layer, 2); }
                        var xy = s.Plan(al, sta, sec.Off(p.X));
                        double z = s.WithEl ? sec.El(p.Y) : 0;
                        number++;
                        string label = (s.NumberPoints ? number + "  " : "") + $"X={Acad.Fmt(xy.X, digits)}  Y={Acad.Fmt(xy.Y, digits)}"
                            + (s.WithEl ? "  EL=" + Acad.Fmt(z, digits) : "");
                        if (s.DrawCircle) AlignDraw.Circle(tr, p, Math.Max(0.1, s.CircleRadius), s.Layer);
                        if (tip.Value.DistanceTo(p) > 1e-8) Acad.AddLine(tr, p, tip.Value, s.Layer);
                        Acad.AddText(tr, tip.Value + Vector3d.YAxis * (s.TextHeight * 0.3), s.TextHeight, label, s.Layer, 0);
                        if (s.OnPlan)
                        {
                            Acad.Add(tr, new DBPoint(new Point3d(xy.X, xy.Y, z)), s.Layer);
                            Acad.AddText(tr, xy + Vector3d.YAxis * (s.TextHeight * 0.3), s.TextHeight, label, s.Layer, 0);
                        }
                        count++;
                    }
                }
                if (count > 0) global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n횡단점 좌표 {count}개 표기 완료.");
            }
        }

        [CommandMethod("DAONCAD", "XS3P", CommandFlags.Modal)]
        public void GroundTo3dPoints()
        {
            const string code = "XS3P";
            var s = SettingsStore.Load<Xs3pSettings>(code);
            if (SettingsDialog.Show(code, "횡단 지반선 3D 점·삼각망 표기",
                    "횡단면도 지반선 정점의 거리와 EL을 읽어 평면 선형 좌·우 위치에 3D 점·3D 폴리선·EL 문자로 배치합니다.", s,
                    new[] { new DialogAction("go", "3D 점 표기") }) == null) return;

            if (!s.DrawTin && !s.DrawPoints && !s.Draw3dPoly && !s.WriteEl)
            { Acad.Write("\n평면 출력 항목을 하나 이상 선택하세요."); return; }
            var secs = XsScan.Batch(s, needSta: true, needGh: true);
            if (secs == null || secs.Count == 0) return;
            var vertices = new List<(double x, double y, double z)>();
            var edges = new List<(int a, int b)>();
            int totalPts = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var al = s.PickAlign(tr, confirm: !Acad.IsConsole);
                if (al == null) return;
                int outside = secs.RemoveAll(sec => !sec.Sta.HasValue || !al.Contains(sec.Sta.Value));
                if (outside > 0) Acad.Write($"\n선형 범위 밖 {outside}개 단면 제외.");
                if (secs.Count == 0) return;
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 3);

                foreach (var sec in secs.Where(x => x.Sta.HasValue && x.Gh.HasValue))
                {
                    double sta = sec.Sta.Value;
                    var p3ds = new Point3dCollection();
                    foreach (var (off, el) in sec.GroundM())
                    {
                        var p2 = s.Plan(al, sta, off);
                        var p3 = new Point3d(p2.X, p2.Y, el);
                        if (s.DrawTin)
                        {
                            if (p3ds.Count != 0) edges.Add((vertices.Count - 1, vertices.Count));
                            vertices.Add((p3.X, p3.Y, p3.Z));
                        }
                        p3ds.Add(p3);
                        if (s.DrawPoints)
                            Acad.Add(tr, new DBPoint(p3), s.Layer);
                        if (s.WriteEl)
                            Acad.AddText(tr, new Point3d(p2.X, p2.Y, 0), s.TextHeight, Acad.Fmt(el, s.Decimals), s.Layer, 0);
                        totalPts++;
                    }
                    if (s.Draw3dPoly && p3ds.Count >= 2)
                        Acad.Add(tr, new Polyline3d(Poly3dType.SimplePoly, p3ds, false), s.Layer);
                }
                if (s.DrawTin)
                {
                    var tin = Tin.Build(vertices, edges);
                    if (tin.TriangleCount == 0)
                        Acad.Write("\n삼각망을 만들 수 없습니다. 서로 다른 측점의 횡단을 선택하세요.");
                    else if (tin.FailedConstraints > 0)
                        Acad.Write($"\n횡단선 {tin.FailedConstraints}구간이 교차해 삼각망 생성을 생략했습니다.");
                    else
                    {
                        var faces = TinCommands.DrawFaces(tr, tin, s.TinLayer, 256);
                        Acad.Write($"\n삼각망 {faces.Count}면 작성, 중복 XY {tin.Duplicates}점 병합.");
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n횡단 {secs.Count}개 단면, 3D 정점 {totalPts}개 표기 완료.");
        }

        // ── XSPASTE (횡단 지반선을 선형에 붙여넣기) ──

        private static Dictionary<double, (Point3d center, Vector3d right)> CrossAxes(
            Transaction tr, XsCrossDirectionSettings s, Align al, List<XsSec> secs)
        {
            var axes = new Dictionary<double, (Point3d center, Vector3d right)>();
            var ambiguous = new HashSet<double>();
            if (s.UseCrossLines)
            {
                var selected = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n횡단 측선(직선) 선택: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE") }));
                if (selected.Status != PromptStatus.OK) return null;
                foreach (var id in selected.Value.GetObjectIds())
                {
                    var line = (Line)tr.GetObject(id, OpenMode.ForRead);
                    if (!string.IsNullOrWhiteSpace(s.CrossLayer) &&
                        !string.Equals(line.Layer, s.CrossLayer.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                    var d = line.EndPoint - line.StartPoint;
                    foreach (var sta in al.Crossings(line))
                    {
                        var forward = al.Dir(sta);
                        var v = XsMath.CrossDirection(d.X, d.Y, forward.X, forward.Y, s.Reverse);
                        if (!v.HasValue) continue;
                        double key = XsMath.CrossStationKey(sta);
                        if (axes.ContainsKey(key)) ambiguous.Add(key);
                        else axes[key] = (al.At(sta), new Vector3d(v.Value.x, v.Value.y, 0));
                    }
                }
                foreach (double key in ambiguous) axes.Remove(key);
            }
            var result = new Dictionary<double, (Point3d center, Vector3d right)>();
            foreach (var sec in secs)
            {
                double sta = sec.Sta.Value;
                if (!s.UseCrossLines)
                    result[sta] = (al.At(sta), al.Left(sta) * (s.Reverse ? 1 : -1));
                else if (axes.TryGetValue(XsMath.CrossStationKey(sta), out var axis)) result[sta] = axis;
                else Acad.Write($"\n측점 {sta}: 일치하는 측선이 없거나 중복되어 제외합니다.");
            }
            secs.RemoveAll(sec => !result.ContainsKey(sec.Sta.Value));
            return secs.Count == 0 ? null : result;
        }

        [CommandMethod("DAONCAD", "XSPASTE", CommandFlags.Modal)]
        public void PasteToAlignment()
        {
            const string code = "XSPASTE";
            var s = SettingsStore.Load<XsPasteSettings>(code);
            if (SettingsDialog.Show(code, "횡단 지반선을 선형에 붙여넣기",
                    "횡단면도 지반선을 평면 선형의 해당 측점에서 직각 또는 선택한 측선 방향으로 붙입니다.", s,
                    new[] { new DialogAction("go", "붙여넣기") }) == null) return;

            List<XsSec> secs;
            if (s.Scope == XsGridScope.Batch)
            {
                secs = XsScan.Batch(s, needSta: true, needGh: false);
                if (secs == null || secs.Count == 0) return;
            }
            else
            {
                var sec = XsScan.Single(s, needSta: true, needGh: false);
                if (sec == null) return;
                secs = new List<XsSec> { sec };
            }

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var al = s.PickAlign(tr, confirm: !Acad.IsConsole);
                if (al == null) return;
                int outside = secs.RemoveAll(sec => !sec.Sta.HasValue || !al.Contains(sec.Sta.Value));
                if (outside > 0) Acad.Write($"\n선형 범위 밖 {outside}개 단면 제외.");
                if (secs.Count == 0) return;
                var axes = CrossAxes(tr, s, al, secs);
                if (axes == null) return;
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 4);

                foreach (var sec in secs.Where(x => x.Sta.HasValue))
                {
                    double sta = sec.Sta.Value;
                    var axis = axes[sta];
                    var up = new Vector3d(-axis.right.Y, axis.right.X, 0);
                    Point3d At(double off) => axis.center + axis.right * off;
                    var pts = sec.Ground.Select(p =>
                    {
                        var delta = XsMath.ProfileOffset(p.x - sec.C.X, p.y - sec.C.Y, sec.U, sec.UV, s.FlatProjection);
                        var pl = At(delta.offset) + up * delta.rise;
                        return new Point2d(pl.X, pl.Y);
                    }).ToList();
                    if (pts.Count >= 2)
                        Acad.AddPolyline(tr, pts, s.Layer);
                    if (s.WriteSta)
                    {
                        var c = axis.center;
                        Acad.AddText(tr, c, s.TextHeight, sec.StaText ?? Station.Format(sta, s.Kind, s.NoInterval), s.Layer, 0);
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n횡단 {secs.Count}개를 선형에 붙여넣었습니다.");
        }

        // ── XSPOL (하천 횡단 레벨 표시) ──────────────

        [CommandMethod("DAONCAD", "XSPOL", CommandFlags.Modal)]
        public void DrawElevationPole()
        {
            const string code = "XSPOL";
            var s = SettingsStore.Load<XsPoleSettings>(code);
            if (SettingsDialog.Show(code, "하천 횡단 레벨 폴대 표시",
                    "하천·도로 횡단면도 좌·우에 눈금 폴대(표척)와 EL 수치를 작도합니다.", s,
                    new[] { new DialogAction("go", "레벨 표시") }) == null) return;

            if (s.Side == XsGridSide.None || s.StepEl <= 0 || s.BarWidth <= 0 || s.TextHeight <= 0)
            { Acad.Write("\n폴대 위치와 눈금 간격·폭·문자 높이를 확인하세요."); return; }
            if (s.Scope == XsGridScope.Batch)
            {
                var secs = XsScan.Batch(s, needSta: false, needGh: true);
                if (secs != null && secs.Count != 0) DrawPoles(s, secs);
                return;
            }
            do
            {
                var sec = XsScan.Single(s, needSta: false, needGh: true);
                if (sec == null) return;
                DrawPoles(s, new List<XsSec> { sec });
            } while (!Acad.IsConsole);
        }

        private static void DrawPoles(XsPoleSettings s, List<XsSec> secs)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 7);

                foreach (var sec in secs)
                {
                    var gm = sec.GroundM();
                    double minEl = gm.Count > 0 ? gm.Min(p => p.y) : (sec.Gh ?? 0) - 2;
                    double maxEl = gm.Count > 0 ? gm.Max(p => p.y) : (sec.Gh ?? 0) + 5;
                    var levels = XsMath.PoleLevels(minEl, maxEl, s.StepEl, s.AlignEl, s.FixedHeight);
                    if (levels.Count < 2)
                    { Acad.Write("\n폴대 눈금 수가 범위를 벗어났습니다. 눈금 간격을 확인하세요."); continue; }

                    double minX = sec.Ground.Count > 0 ? sec.Ground.Min(p => p.x) : sec.C.X - 20 * sec.U;
                    double maxX = sec.Ground.Count > 0 ? sec.Ground.Max(p => p.x) : sec.C.X + 20 * sec.U;

                    double factor = s.ScaleLabels ? sec.U : 1.0;
                    double labelHeight = s.TextHeight * factor;
                    if (s.FromCenter) minX = maxX = sec.C.X;
                    void DrawOnePole(double xBase, bool isLeft)
                    {
                        double w = s.BarWidth * factor;
                        double xa = isLeft ? xBase - w : xBase;
                        double xb = isLeft ? xBase : xBase + w;
                        for (int i = 0; i + 1 < levels.Count; i++)
                        {
                            double ya = sec.Y(levels[i]), yb = sec.Y(levels[i + 1]);
                            Acad.AddPolyline(tr, new List<Point2d>
                            {
                                new Point2d(xa, ya), new Point2d(xb, ya),
                                new Point2d(xb, yb), new Point2d(xa, yb), new Point2d(xa, ya),
                            }, s.Layer);
                            if (s.FillSolid && i % 2 == 0)
                            {
                                var sol = new Solid(new Point3d(xa, ya, 0), new Point3d(xb, ya, 0), new Point3d(xa, yb, 0), new Point3d(xb, yb, 0));
                                Acad.Add(tr, sol, s.Layer);
                            }
                        }
                        for (int i = 0; i < levels.Count; i++)
                        {
                            double y = sec.Y(levels[i]);
                            double tx = isLeft ? xa - labelHeight * 0.4 : xb + labelHeight * 0.4;
                            Acad.AddText(tr, new Point3d(tx, y, 0), labelHeight, Acad.Fmt(levels[i], 2),
                                s.Layer, 0, isLeft ? TextHorizontalMode.TextRight : TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                        }
                    }

                    if (s.Side == XsGridSide.Left || s.Side == XsGridSide.Both)
                        DrawOnePole(minX - s.MarginX * sec.U, true);
                    if (s.Side == XsGridSide.Right || s.Side == XsGridSide.Both)
                        DrawOnePole(maxX + s.MarginX * sec.U, false);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n하천 횡단 레벨 폴대 {secs.Count}개소 작성 완료.");
        }

        // ── XSHWL (하천 횡단 홍수위 표시 일괄 삽입) ──

        [CommandMethod("DAONCAD", "XSHWL", CommandFlags.Modal)]
        public void InsertHwl()
        {
            const string code = "XSHWL";
            var s = SettingsStore.Load<XsHwlSettings>(code);
            if (SettingsDialog.Show(code, "하천 횡단 홍수위·SWL 일괄 표기",
                    "하천 횡단면도에 측점별 계획홍수위(H.W.L) 수위선과 삼각 수위표·여유고를 일괄 기입합니다.", s,
                    new[] { new DialogAction("go", "홍수위 삽입") }) == null) return;

            if (s.DrawMark && (!(s.TextHeight > 0) || !XsMath.Finite(s.TextHeight) ||
                !XsMath.Finite(s.MarkOffset) || !XsMath.Finite(s.LabelFactor) || s.Decimals < 0 || s.Decimals > 12))
            { Acad.Write("\n수위 문자 높이와 이격, 소수 자리(0~12)를 확인하세요."); return; }
            ObjectId hBlock = ObjectId.Null, swBlock = ObjectId.Null;
            if (s.DrawMark && s.Symbol == WaterSymbol.Block)
            {
                if (!(s.MarkScale > 0) || !XsMath.Finite(s.MarkScale))
                { Acad.Write("\n블록 축척은 양수여야 합니다."); return; }
                using (var tx = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var table = (BlockTable)tx.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                    ObjectId Resolve(string name)
                    {
                            if (string.IsNullOrWhiteSpace(name) || !table.Has(name.Trim())) return ObjectId.Null;
                            var def = (BlockTableRecord)tx.GetObject(table[name.Trim()], OpenMode.ForRead);
                            return def.IsLayout || def.IsAnonymous || def.IsFromExternalReference || def.IsDependent ? ObjectId.Null : def.ObjectId;
                    }
                    hBlock = Resolve(s.HwlBlock);
                    swBlock = s.Source == XsHwlSource.Manual || !s.IncludeSwl || string.IsNullOrWhiteSpace(s.SwlBlock)
                            ? hBlock : Resolve(s.SwlBlock);
                    if (hBlock.IsNull || swBlock.IsNull)
                    { Acad.Write("\n현재 도면의 일반 블록 이름을 확인하세요. 외부참조는 사용할 수 없습니다."); return; }
                }
            }
            XsMath.WaterTable data = null;
            bool extra = s.Source != XsHwlSource.Manual && s.ExtraColumn != XsWaterExtra.None;
            if (!s.DrawLine && !s.DrawMark && !(s.FreeboardLine && (extra || s.ShowFreeboard)))
            { Acad.Write("\n수위선, 수위 표기, 여유고선 중 하나를 선택하세요."); return; }
            if (s.Source == XsHwlSource.Manual && !XsMath.Finite(s.FixedHwl) ||
                !extra && s.ShowFreeboard && (!XsMath.Finite(s.DischargeQ) || s.DischargeQ < 0))
            { Acad.Write("\n고정 수위와 홍수량을 확인하세요."); return; }
            if (s.Source != XsHwlSource.Manual)
            {
                string layout = "측점, " + (extra ? (s.ExtraColumn == XsWaterExtra.Discharge ? "홍수량, " : "여유고, ") : "")
                    + "HWL" + (s.IncludeSwl ? ", SWL" : "");
                IEnumerable<string[]> rows;
                if (s.Source == XsHwlSource.Csv)
                {
                    var path = Acad.PickFile("수위 자료 선택 (" + layout + ")", "CSV 파일 (*.csv;*.txt)|*.csv;*.txt|모든 파일 (*.*)|*.*");
                    if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                    rows = XsData.ReadCsv(path);
                }
                else
                {
                    var app = ExcelLink.GetExcel(false);
                    if (app == null) return;
                    if (s.ChooseSheet && !ExcelLink.ChooseSheet(app)) return;
                    var range = ExcelLink.PickRange(app, layout + " 순서로 범위를 선택하세요.", true);
                    if (range == null) return;
                    object[,] v = ExcelLink.Values(range);
                    rows = Enumerable.Range(0, v.GetLength(0)).Select(i => Enumerable.Range(0, v.GetLength(1))
                        .Select(j => Convert.ToString(v[i, j], CultureInfo.InvariantCulture)).ToArray());
                }
                data = XsMath.WaterTable.Read(rows, s.Kind, s.NoInterval, extra, s.IncludeSwl, out string error,
                    s.ExtraColumn == XsWaterExtra.Height);
                if (data == null) { Acad.Write("\n" + error + " 열 순서: " + layout); return; }
            }
            var secs = XsScan.Batch(s, needSta: s.Source != XsHwlSource.Manual, needGh: true);
            if (secs == null || secs.Count == 0) return;

            int drawn = 0, skipped = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 5);

                foreach (var sec in secs)
                {
                    double? level = s.FixedHwl, swl = null, additional = null;
                    if (data != null)
                    {
                        (level, swl, additional) = data.Lookup(sec.Sta.Value, s.Interpolate);
                        if (!level.HasValue || (extra && !additional.HasValue) || (s.IncludeSwl && !swl.HasValue))
                        {
                            skipped++;
                            Acad.Write($"\n측점 {sec.Sta}: 수위 자료 누락 또는 범위 밖, 건너뜀.");
                            continue;
                        }
                    }
                    double? fb = null;
                    if (extra) fb = s.ExtraColumn == XsWaterExtra.Height ? additional.Value : XsMath.Freeboard(additional.Value);
                    else if (s.ShowFreeboard) fb = XsMath.Freeboard(s.DischargeQ);
                    if (fb.HasValue && s.FreeboardLine && sec.Ground.Count >= 2)
                    {
                        double yf = sec.Y(level.Value + fb.Value);
                        Acad.AddLine(tr, new Point3d(sec.Ground.Min(p => p.x), yf, 0), new Point3d(sec.Ground.Max(p => p.x), yf, 0), s.Layer);
                    }
                    DrawWater(level.Value, s.Prefix, fb, hBlock);
                    if (swl.HasValue) DrawWater(swl.Value, "S.W.L=", null, swBlock);
                    drawn++;
                    void DrawWater(double hwl, string prefix, double? margin, ObjectId block)
                    {
                        double y = sec.Y(hwl);
                        double xl = sec.Ground.Count > 0 ? sec.Ground.Min(p => p.x) : sec.C.X - 10 * sec.U;
                        double xr = sec.Ground.Count > 0 ? sec.Ground.Max(p => p.x) : sec.C.X + 10 * sec.U;

                        // 지반선과 만나는 양 끝 교점 찾기
                        if (sec.Ground.Count >= 2)
                        {
                            var hits = new List<double>();
                            for (int i = 0; i + 1 < sec.Ground.Count; i++)
                            {
                                if (SectionMath.Intersect(xl - 10, y, xr + 10, y, sec.Ground[i].x, sec.Ground[i].y, sec.Ground[i + 1].x, sec.Ground[i + 1].y, out _, out var u)
                                    && u >= -1e-6 && u <= 1 + 1e-6)
                                    hits.Add(sec.Ground[i].x + u * (sec.Ground[i + 1].x - sec.Ground[i].x));
                            }
                            if (hits.Count >= 2 && hits.Max() - hits.Min() > 1e-9) { xl = hits.Min(); xr = hits.Max(); }
                        }

                        if (s.DrawLine)
                            Acad.AddLine(tr, new Point3d(xl, y, 0), new Point3d(xr, y, 0), s.Layer);

                        if (s.DrawMark)
                        {
                            double h = s.TextHeight;
                            var (mx, tx) = XsMath.WaterPositions(xl, xr, sec.C.X, s.CenterMark, s.MarkOffset, h, s.LabelFactor);
                            if (s.Symbol == WaterSymbol.Block)
                                CrossCommands.InsertTable(tr, block, new Point3d(mx, y, 0), s.MarkScale,
                                    new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["EL"] = Acad.Fmt(hwl, s.Decimals) }, s.Layer);
                            else if (s.Symbol == WaterSymbol.Triangle)
                                Acad.AddPolyline(tr, new List<Point2d>
                            {
                                new Point2d(mx, y),
                                new Point2d(mx - h * 0.6, y + h),
                                new Point2d(mx + h * 0.6, y + h),
                                new Point2d(mx, y),
                            }, s.Layer);
                            string txt = $"{prefix}{Acad.Fmt(hwl, s.Decimals)}" + (margin.HasValue ? $" (여유고 {margin.Value:0.###}m)" : "");
                            Acad.AddText(tr, new Point3d(tx, y + h * (s.LabelFactor == 0 && s.Symbol != WaterSymbol.None ? 1.3 : 0.3), 0), h, txt, s.Layer, 0,
                                s.LabelFactor == 0 ? TextHorizontalMode.TextCenter : s.LabelFactor > 0 ? TextHorizontalMode.TextLeft : TextHorizontalMode.TextRight,
                                TextVerticalMode.TextBottom);
                        }
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n수위 표기 {drawn}개소, 자료 누락·범위 밖 {skipped}개소.");
        }

        // ── XSLV (하천 지반선에 일괄 계획선 그리기) ──

        [CommandMethod("DAONCAD", "XSLV", CommandFlags.Modal)]
        public void DrawRiverLevee()
        {
            const string code = "XSLV";
            var s = SettingsStore.Load<XsLeveeSettings>(code);
            if (SettingsDialog.Show(code, "하천 측점별 제방 계획선 그리기",
                    "하천 횡단면도에 계획 하상폭·좌우 제방 앞비탈·둑마루·뒷비탈 계획선을 작도합니다.", s,
                    new[] { new DialogAction("go", "계획선 그리기") }) == null) return;

            bool left = s.Bank == XsGridSide.Left || s.Bank == XsGridSide.Both;
            bool right = s.Bank == XsGridSide.Right || s.Bank == XsGridSide.Both;
            if (!left && !right) { Acad.Write("\n제방 위치를 선택하세요."); return; }
            Dictionary<double, (XsMath.LeveeSide left, XsMath.LeveeSide right)> plans = null;
            if (s.ExcelPlan)
            {
                var app = ExcelLink.GetExcel(false);
                if (app == null || (s.ChooseSheet && !ExcelLink.ChooseSheet(app))) return;
                var range = ExcelLink.PickRange(app, "측점별 제방 제원 범위 선택 (열 제목 포함)", true);
                if (range == null) return;
                object[,] values = ExcelLink.Values(range);
                plans = XsMath.ReadBanks(values, s.Kind, s.NoInterval, left, right, out var error);
                if (plans == null) { Acad.Write("\n" + error); return; }
            }
            List<XsSec> secs;
            if (s.Scope == XsGridScope.Batch)
            {
                secs = XsScan.Batch(s, needSta: s.ExcelPlan, needGh: true);
                if (secs == null || secs.Count == 0) return;
            }
            else
            {
                var sec = XsScan.Single(s, needSta: s.ExcelPlan, needGh: true);
                if (sec == null) return;
                secs = new List<XsSec> { sec };
            }

            int drawn = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 1);
                foreach (var sec in secs)
                {
                    var gm = sec.GroundM();
                    var leftSide = new XsMath.LeveeSide
                    {
                        Side = -1, Bed = s.BedEl, Crown = s.LeftCrownEl, BedHalf = s.SplitWidth ? s.LeftWidth : s.BedWidth / 2,
                        CrownWidth = s.LeftCrownW, FrontN = s.LeftFrontN, BackN = s.LeftBackN, CrownSlopePct = s.CrownSlopePct,
                    };
                    var rightSide = new XsMath.LeveeSide
                    {
                        Side = 1, Bed = s.BedEl, Crown = s.RightCrownEl, BedHalf = s.SplitWidth ? s.RightWidth : s.BedWidth / 2,
                        CrownWidth = s.RightCrownW, FrontN = s.RightFrontN, BackN = s.RightBackN, CrownSlopePct = s.CrownSlopePct,
                    };
                    if (plans != null)
                    {
                        if (!sec.Sta.HasValue || !plans.TryGetValue(Math.Round(sec.Sta.Value, 6), out var plan))
                        { Acad.Write($"\n측점 {sec.Sta} 제원 없음, 건너뜀."); continue; }
                        leftSide = plan.left;
                        rightSide = plan.right;
                    }
                    var lPts = left ? XsMath.Levee(leftSide, gm) : new List<(double x, double y)>();
                    var rPts = right ? XsMath.Levee(rightSide, gm) : new List<(double x, double y)>();
                    if ((left && lPts.Count == 0) || (right && rPts.Count == 0))
                    {
                        string miss = (left && lPts.Count == 0 ? "좌안 " : "") + (right && rPts.Count == 0 ? "우안 " : "");
                        Acad.Write($"\n중심 ({sec.C.X:F2}, {sec.C.Y:F2}) {miss}뒷비탈과 지반선이 만나지 않아 단면을 건너뜁니다.");
                        continue;
                    }
                    lPts.Reverse();
                    var full = lPts.Concat(rPts).Select(p => new Point2d(sec.X(p.x), sec.Y(p.y))).ToList();
                    if (full.Count >= 2)
                    {
                        Acad.AddPolyline(tr, full, s.Layer);
                        drawn++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n하천 계획선 {drawn}개소 작성, {secs.Count - drawn}개소 제외.");
        }

        // ── XSRC (하천 평면 대횡단 그리기) ───────────

        [CommandMethod("DAONCAD", "XSRC", CommandFlags.Modal)]
        public void DrawRiverPlanCross()
        {
            const string code = "XSRC";
            var s = SettingsStore.Load<XsRiverPlanSettings>(code);
            if (SettingsDialog.Show(code, "하천 평면 대횡단 간격 표기",
                    "횡단면도 지반선을 읽어 평면 선형 위에 횡단선과 거리/EL 수치를 표기합니다.", s,
                    new[] { new DialogAction("go", "대횡단 표기") }) == null) return;

            var secs = XsScan.Batch(s, needSta: true, needGh: true);
            if (secs == null || secs.Count == 0) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var al = s.PickAlign(tr, confirm: !Acad.IsConsole);
                if (al == null) return;
                int outside = secs.RemoveAll(sec => !sec.Sta.HasValue || !al.Contains(sec.Sta.Value));
                if (outside > 0) Acad.Write($"\n선형 범위 밖 {outside}개 단면 제외.");
                if (secs.Count == 0) return;
                var axes = CrossAxes(tr, s, al, secs);
                if (axes == null) return;
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 3);

                foreach (var sec in secs.Where(x => x.Sta.HasValue && x.Gh.HasValue))
                {
                    double sta = sec.Sta.Value;
                    var axis = axes[sta];
                    var up = new Vector3d(-axis.right.Y, axis.right.X, 0);
                    Point3d At(double off) => axis.center + axis.right * off;
                    var gm = sec.GroundM();
                    if (gm.Count < 2) continue;
                    if (s.DrawCrossLine && !s.UseCrossLines)
                    {
                        var p0 = At(gm.First().x);
                        var p1 = At(gm.Last().x);
                        Acad.AddLine(tr, p0, p1, s.Layer);
                    }
                    if (s.StationHeight > 0)
                        Acad.AddText(tr, At(gm.First().x) + up * s.StationHeight,
                            s.StationHeight, sec.StaText ?? Station.Format(sta, s.Kind, s.NoInterval), s.Layer, 0);
                    if (s.DrawPlanText)
                    {
                        var samples = XsMath.SampleGround(gm, s.ElStep);
                        if (samples.Count == 0) Acad.Write($"\n측점 {sta}: EL 간격과 지반 범위를 확인하세요 (최대 10,000개).");
                        foreach (var (off, el) in samples)
                        {
                            var pt = At(off);
                            Acad.AddText(tr, pt, s.TextHeight, $"{Acad.Fmt(off, s.Decimals)}/{Acad.Fmt(el, s.Decimals)}", s.Layer, 0);
                        }
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n하천 평면 대횡단 {secs.Count}개소 표기 완료.");
        }

        private static bool CollectGroups(XsSourceOrder order, List<(ObjectId[] ids, Point3d basePt)> groups)
        {
            var opts = new PromptEntityOptions("\n첫 횡단의 기준 중심선 선택: ");
            opts.SetRejectMessage("\n직선(LINE)을 선택하세요.");
            opts.AddAllowedClass(typeof(Line), true);
            var reference = Acad.Ed.GetEntity(opts);
            if (reference.Status != PromptStatus.OK) return false;
            var a = Acad.GetPoint("기준 횡단 전체를 포함할 창의 첫 모서리: ");
            if (!a.HasValue) return false;
            var b = Acad.GetPoint("반대 모서리: ", a.Value);
            if (!b.HasValue) return false;
            var selection = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n기준 횡단을 포함하여 묶을 모든 횡단 객체 선택: " });
            if (selection.Status != PromptStatus.OK) return false;
            var ids = selection.Value.GetObjectIds();
            if (!ids.Contains(reference.ObjectId))
            { Acad.Write("\n기준 중심선도 선택해야 합니다."); return false; }
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                Point3d Mid(Line l) => l.StartPoint + (l.EndPoint - l.StartPoint) * 0.5;
                var sample = (Line)tr.GetObject(reference.ObjectId, OpenMode.ForRead);
                if (sample.Length < 1e-6) return false;
                var origin = Mid(sample);
                var window = (Math.Min(a.Value.X, b.Value.X) - origin.X, Math.Min(a.Value.Y, b.Value.Y) - origin.Y,
                              Math.Max(a.Value.X, b.Value.X) - origin.X, Math.Max(a.Value.Y, b.Value.Y) - origin.Y);
                var centers = new List<(ObjectId id, Point3d p)>();
                var boxes = new List<(ObjectId id, Extents3d box)>();
                foreach (var id in ids)
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    if (ent is Line l && l.LayerId == sample.LayerId && Math.Abs(l.Length - sample.Length) <= sample.Length * 0.01 &&
                        (l.EndPoint - l.StartPoint).IsParallelTo(sample.EndPoint - sample.StartPoint))
                        centers.Add((id, Mid(l)));
                    try { boxes.Add((id, ent.GeometricExtents)); }
                    catch (Autodesk.AutoCAD.Runtime.Exception) { /* 범위 없는 객체 제외 */ }
                }
                var sorted = (order == XsSourceOrder.Right || order == XsSourceOrder.Left
                    ? centers.OrderBy(c => order == XsSourceOrder.Right ? c.p.X : -c.p.X).ThenByDescending(c => c.p.Y)
                    : centers.OrderBy(c => order == XsSourceOrder.Up ? c.p.Y : -c.p.Y).ThenBy(c => c.p.X)).ToList();
                var points = sorted.Select(c => (c.p.X, c.p.Y)).ToList();
                var buckets = sorted.Select(c => new List<ObjectId>()).ToArray();
                foreach (var entry in boxes)
                {
                    var lo = entry.box.MinPoint;
                    var hi = entry.box.MaxPoint;
                    int index = XsMath.WindowOwner(points, window, (lo.X, lo.Y, hi.X, hi.Y));
                    if (index == -2)
                    { Acad.Write("\n둘 이상의 횡단에 포함되는 객체가 있습니다. 기준 창이나 중심선 레이어를 확인하세요."); return false; }
                    if (index >= 0) buckets[index].Add(entry.id);
                }
                for (int i = 0; i < sorted.Count; i++)
                {
                    if (buckets[i].Count < 2 || !buckets[i].Contains(sorted[i].id))
                    { Acad.Write("\n중심선과 횡단 객체를 함께 포함하도록 창을 지정하세요."); return false; }
                    groups.Add((buckets[i].ToArray(), sorted[i].p));
                }
                Acad.Write($"\n자동 묶음 {groups.Count}개, 범위 밖 또는 경계에 걸쳐 제외한 객체 {ids.Length - buckets.Sum(x => x.Count)}개.");
                return groups.Count > 0;
            }
        }

        // ── XSARR (도곽에 횡단 배치) ─────────────────

        [CommandMethod("DAONCAD", "XSARR", CommandFlags.Modal)]
        public void ArrangeInFrames()
        {
            const string code = "XSARR";
            var s = SettingsStore.Load<XsArrangeSettings>(code);
            if (SettingsDialog.Show(code, "도곽에 횡단 배치",
                    "선택한 횡단면도 객체 묶음을 지정한 열·행 간격으로 도곽 안에 정렬 배치합니다.", s,
                    new[] { new DialogAction("go", "횡단 배치") }) == null) return;

            var groups = new List<(ObjectId[] ids, Point3d basePt)>();
            if (s.AutoGroup && !CollectGroups(s.SourceOrder, groups)) return;
            while (!s.AutoGroup)
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = $"\n배치할 {groups.Count + 1}번째 횡단 객체들 선택 (끝내려면 엔터): " });
                if (r.Status == PromptStatus.Cancel) return;
                if (r.Status != PromptStatus.OK) break;
                var bp = Acad.GetPoint("이 횡단의 기준점(중심점) 지정: ");
                if (bp == null) return;
                groups.Add((r.Value.GetObjectIds(), bp.Value));
            }
            if (groups.Count == 0) return;

            if (s.Cols <= 0 || s.Rows <= 0 || s.SheetsAcross < 0 || (s.SheetsAcross > 0 && s.SheetSpacingY <= 0))
            { Acad.Write("\n배치 행·열 수와 도곽 간격을 확인하세요."); return; }
            if (!s.CopyMode && groups.SelectMany(g => g.ids).GroupBy(id => id).Any(g => g.Count() > 1))
            { Acad.Write("\n여러 횡단에 같은 객체가 포함되어 있습니다. 이동할 객체를 다시 선택하세요."); return; }
            ObjectId[] frame = null;
            Point3d frameOrigin = Point3d.Origin;
            if (s.CopyFrame)
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n함께 복사할 도곽 블록·범례 등 선택: " });
                if (r.Status != PromptStatus.OK) return;
                frame = r.Value.GetObjectIds();
                if (groups.SelectMany(g => g.ids).Intersect(frame).Any())
                { Acad.Write("\n도곽과 횡단 객체를 분리해 선택하세요."); return; }
            }
            double dx = s.SpacingX, dy = s.SpacingY, firstX = 0, firstY = 0;
            Point3d? targetOrigin;
            if (s.DivideArea)
            {
                var a = Acad.GetPoint("도곽 안의 횡단 배치 영역 첫 모서리: ");
                if (!a.HasValue) return;
                var b = Acad.GetPoint("반대 모서리: ", a.Value);
                if (!b.HasValue) return;
                double w = Math.Abs(a.Value.X - b.Value.X), h = Math.Abs(a.Value.Y - b.Value.Y);
                double stagger = s.Cols > 1 ? s.Stagger : 0;
                if (w <= 1e-8 || h <= Math.Abs(stagger) + 1e-8)
                { Acad.Write("\n영역 폭·높이와 짝수 열 이격을 확인하세요."); return; }
                (dx, dy, firstY) = XsMath.DivideFrame(w, h, s.Cols, s.Rows, s.TopDown, stagger);
                firstX = dx;
                frameOrigin = new Point3d(Math.Min(a.Value.X, b.Value.X), Math.Min(a.Value.Y, b.Value.Y), 0);
                targetOrigin = s.CopyFrame ? Acad.GetPoint("복사할 첫 도곽의 배치 영역 왼쪽 아래 위치: ") : frameOrigin;
            }
            else
            {
                if (s.CopyFrame)
                {
                    var pt = Acad.GetPoint("원본 도곽 안의 첫 횡단 기준 위치 지정: ");
                    if (!pt.HasValue) return;
                    frameOrigin = pt.Value;
                }
                targetOrigin = Acad.GetPoint("도곽 내 첫 번째 횡단 배치 위치 지정: ");
            }
            if (!targetOrigin.HasValue) return;

            long perSheet = (long)s.Cols * s.Rows;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                void CopyGroup(ObjectId[] ids, Matrix3d displacement)
                {
                    using (var map = new IdMapping())
                    using (var originals = new ObjectIdCollection(ids))
                    {
                        Acad.Db.DeepCloneObjects(originals, space.ObjectId, map, false);
                        foreach (IdPair pair in map)
                            if (pair.IsPrimary && pair.IsCloned && tr.GetObject(pair.Value, OpenMode.ForWrite) is Entity copy)
                                copy.TransformBy(displacement);
                    }
                }
                for (int i = 0; i < groups.Count; i++)
                {
                    var xy = XsMath.FrameOffset(i, s.Cols, s.Rows, dx, dy, s.TopDown, s.Stagger,
                        s.SheetSpacingX, s.SheetSpacingY, s.SheetsAcross);
                    double tx = targetOrigin.Value.X + xy.x;
                    double ty = targetOrigin.Value.Y + xy.y;
                    if (frame != null && i % perSheet == 0)
                    {
                        var shift = Matrix3d.Displacement(new Point3d(tx, ty, frameOrigin.Z) - frameOrigin);
                        CopyGroup(frame, shift);
                    }
                    var disp = Matrix3d.Displacement(new Point3d(tx + firstX, ty + firstY, groups[i].basePt.Z) - groups[i].basePt);
                    if (s.CopyMode) CopyGroup(groups[i].ids, disp);
                    else
                        foreach (var id in groups[i].ids)
                            if (tr.GetObject(id, OpenMode.ForWrite) is Entity ent) ent.TransformBy(disp);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n횡단 {groups.Count}개를 배치했습니다.");
        }

        // ── XSBND (선형 용지 경계 횡단에 표기) ───────

        [CommandMethod("DAONCAD", "XSBND", CommandFlags.Modal)]
        public void MarkSiteBoundaryOnXs()
        {
            const string code = "XSBND";
            var s = SettingsStore.Load<XsBoundarySettings>(code);
            while (true)
            {
                var act = SettingsDialog.Show(code, "선형 용지 경계 횡단에 표기",
                    "평면 용지·지적·구역 경계선과 선형 횡단선의 교차 거리를 구해 각 횡단면도에 경계 기호·문자·EL을 표기하고, 평면에도 중심~경계 선·거리를 표기합니다.", s,
                    new[] { new DialogAction("go", "용지경계 표기"), new DialogAction("blk", "블록 가져오기") });
                if (act == null) return;
                if (act != "blk") break;
                var pe = Acad.Ed.GetEntity("\n횡단 표기에 쓸 블록 선택: ");
                if (pe.Status == PromptStatus.OK)
                    using (var tr0 = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                        if (tr0.GetObject(pe.ObjectId, OpenMode.ForRead) is BlockReference b0)
                        {
                            var btr0 = (BlockTableRecord)tr0.GetObject(b0.DynamicBlockTableRecord, OpenMode.ForRead);
                            s.SymbolBlock = btr0.Name; s.BlockScale = Math.Abs(b0.ScaleFactors.X);
                        }
                        else Acad.Write("\n블록이 아닙니다.");
            }

            bool needGh = s.ShowEl || s.PlanElText;
            var secs = XsScan.Batch(s, needSta: true, needGh: needGh);
            if (secs == null || secs.Count == 0) return;

            var br = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n평면 용지·지적 경계선 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE,ARC,SPLINE") }));
            if (br.Status != PromptStatus.OK) return;

            var csvRows = new List<(string sta, string side, double off, double? el)>();
            int count = 0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var al = s.PickAlign(tr);
                if (al == null) return;
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 1);

                ObjectId blkId = ObjectId.Null;
                if (!string.IsNullOrWhiteSpace(s.SymbolBlock))
                {
                    var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                    if (bt.Has(s.SymbolBlock)) blkId = bt[s.SymbolBlock];
                    else Acad.Write($"\n블록 '{s.SymbolBlock}'이(가) 도면에 없어 선+문자로 표기합니다.");
                }

                var bSegs = new List<((double x, double y) a, (double x, double y) b)>();
                foreach (var id in br.Value.GetObjectIds())
                {
                    if (id == al.Id) continue;
                    var c = tr.GetObject(id, OpenMode.ForRead) as Curve;
                    if (c == null) continue;
                    var path = TerrainSegs.Path(c, tr);
                    for (int i = 0; i + 1 < path.Count; i++) bSegs.Add((path[i], path[i + 1]));
                }

                int noGh = 0;
                foreach (var sec in secs.Where(x => x.Sta.HasValue))
                {
                    double sta = sec.Sta.Value;
                    double minOff = sec.Ground.Count > 0 ? sec.Off(sec.Ground.Min(p => p.x)) - 5 : -50;
                    double maxOff = sec.Ground.Count > 0 ? sec.Off(sec.Ground.Max(p => p.x)) + 5 : 50;
                    var pL = s.Plan(al, sta, minOff);
                    var pR = s.Plan(al, sta, maxOff);
                    var pC = s.Plan(al, sta, 0);
                    if (needGh && !sec.Gh.HasValue) noGh++;

                    foreach (var seg in bSegs)
                    {
                        if (!SectionMath.Intersect(pL.X, pL.Y, pR.X, pR.Y, seg.a.x, seg.a.y, seg.b.x, seg.b.y, out var t, out var u)
                            || t < 0 || t > 1 || u < 0 || u > 1) continue;

                        double off = minOff + t * (maxOff - minOff);
                        double x = sec.X(off);
                        double y = XsMath.YAt(sec.Ground, x) ?? sec.C.Y;
                        double? el = sec.Gh.HasValue ? sec.El(y) : (double?)null;
                        string side = off < 0 ? "좌" : "우";
                        string dist = (s.SidePrefix ? side + " " : "") + $"{Math.Abs(off):F2}m";

                        if (s.DrawCircle)
                            AlignDraw.Circle(tr, new Point3d(x, y, 0), 0.5, s.Layer);
                        if (!blkId.IsNull)
                        {
                            var bref = new BlockReference(new Point3d(x, y, 0), blkId) { ScaleFactors = new Scale3d(s.BlockScale > 0 ? s.BlockScale : 1.0) };
                            Acad.Add(tr, bref, s.Layer);
                        }
                        else
                        {
                            Acad.AddLine(tr, new Point3d(x, y, 0), new Point3d(x, y + s.PoleHeight, 0), s.Layer);
                            string txt = s.ShowOffset ? $"{s.LabelText} ({dist})" : s.LabelText;
                            Acad.AddText(tr, new Point3d(x, y + s.PoleHeight + s.TextHeight * 0.3, 0), s.TextHeight, txt,
                                s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                        }
                        if (s.ShowEl && el.HasValue)
                            Acad.AddText(tr, new Point3d(x + s.TextHeight * 0.5, y - s.TextHeight * 0.5, 0), s.TextHeight * 0.8,
                                "EL." + el.Value.ToString("F" + Math.Max(0, Math.Min(4, s.ElDecimals))), s.Layer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextTop);

                        var hitPt = new Point3d(pL.X + t * (pR.X - pL.X), pL.Y + t * (pR.Y - pL.Y), 0);
                        if (s.MarkOnPlan) AlignDraw.Circle(tr, hitPt, 0.5, s.Layer);
                        if (s.PlanLine) Acad.AddLine(tr, new Point3d(pC.X, pC.Y, 0), hitPt, s.Layer);
                        if (s.PlanDistText || (s.PlanElText && el.HasValue))
                        {
                            double ang = Math.Atan2(hitPt.Y - pC.Y, hitPt.X - pC.X);
                            if (ang > Math.PI / 2 || ang < -Math.PI / 2) ang += Math.PI;   // 거꾸로 읽히지 않게
                            var mid = new Point3d((pC.X + hitPt.X) / 2, (pC.Y + hitPt.Y) / 2, 0);
                            var parts = new List<string>();
                            if (s.PlanDistText) parts.Add(dist);
                            if (s.PlanElText && el.HasValue) parts.Add("EL." + el.Value.ToString("F" + Math.Max(0, Math.Min(4, s.ElDecimals))));
                            Acad.AddText(tr, mid, s.PlanTextHeight > 0 ? s.PlanTextHeight : s.TextHeight, string.Join("  ", parts), s.Layer, ang,
                                TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                        }
                        csvRows.Add((sec.StaText ?? Station.Format(sta, s.Kind, s.NoInterval), side, off, el));
                        count++;
                    }
                }
                if (noGh > 0) Acad.Write($"\n지반고(GH)를 읽지 못한 횡단 {noGh}개는 EL을 표기하지 않았습니다.");
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            if (s.ExportCsv && csvRows.Count > 0)
            {
                var path = Tables.PickSaveFile("용지경계 거리 CSV 저장", "CSV 파일 (*.csv)|*.csv", "용지경계거리.csv");
                if (!string.IsNullOrEmpty(path))
                {
                    var sb = new StringBuilder("측점,구분,중심거리(m),경계EL\r\n");
                    foreach (var (sta, side, off, el) in csvRows)
                        sb.Append(sta).Append(',').Append(side).Append(',').Append(Acad.Fmt(off, 2)).Append(',')
                          .Append(el.HasValue ? Acad.Fmt(el.Value, Math.Max(0, Math.Min(4, s.ElDecimals))) : "").Append("\r\n");
                    File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
                }
            }
            Acad.Write($"\n용지 경계 {count}개소를 횡단에 표기했습니다.");
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Alignment;
using DaonCad.Civil.Draw;
using DaonCad.Civil.Section;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Rebar.RebarCommands))]

namespace DaonCad.Civil.Rebar
{
    // ── 설정 모델 (8개 구조·철근 명령어) ─────────────────────────

    public enum RebarStandard
    {
        [Label("KS 이형봉강")] KS,
        [Label("European Size")] European,
    }

    public enum RbFirstTable
    {
        [Label("연강(D) 표 먼저")] Mild,
        [Label("고강(H) 표 먼저")] High,
    }

    public enum RbCheckList
    {
        [Label("구조도/상세도 다른 것만 표기")] DiffOnly,
        [Label("구조도/상세도 모든 비교 목록")] All,
    }

    public enum RbAvgOrder
    {
        [Label("오름차순 (짧은 길이부터)")] Asc,
        [Label("내림차순 (긴 길이부터)")] Desc,
    }

    public enum RbDetailSource
    {
        [Label("설정 창의 명세 문자열")] Setting,
        [Label("엑셀에서 복사한 표 (클립보드)")] Clipboard,
        [Label("CSV 파일")] Csv,
    }

    public sealed class RbTableSettings
    {
        [Setting("철근 구분 문자 (강종=도면기호, 쉼표 구분)", "철근 등록", Order = -40, Tip = "예: SD300=D, SD400=H, SD500=S, SD600=U — 도면 상세의 기호로 철근을 찾고 재료표에 강종을 표기합니다")]
        public string SymbolMap { get; set; } = "SD300=D, SD400=H, SD500=S, SD600=U";

        [Setting("적용 규격", "철근 등록", Order = -39, Radio = true)]
        public RebarStandard Standard { get; set; } = RebarStandard.KS;

        [Setting("길이 적용 (소수 셋째 자리)", "철근 등록", Order = -38)]
        public RebarMath.LengthRoundMode LengthRound { get; set; } = RebarMath.LengthRoundMode.AsIs;

        [Setting("철근 할증률 (%)", "수량 산출", Order = -30)]
        public double AllowancePct { get; set; } = 3.0;

        [Setting("비고에 철근 할증 표기", "수량 산출", Order = -29)]
        public RebarMath.AllowanceRemarkMode AllowanceRemark { get; set; } = RebarMath.AllowanceRemarkMode.Percent;

        [Setting("길이 소수 자리", "수량 산출", Order = -28)]
        public int LengthDigits { get; set; } = 3;

        [Setting("중량 소수 자리", "수량 산출", Order = -27)]
        public int WeightDigits { get; set; } = 3;

        [Setting("철근 강도별 재료표 구분 (H·D 따로)", "표 설정", Order = -20)]
        public bool SplitByGrade { get; set; } = true;

        [Setting("직경별 철근 집계표 작성", "표 설정", Order = -19)]
        public bool IncludeSummary { get; set; } = true;

        [Setting("표 문자 높이", "표 설정", Order = -18, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.25;

        [Setting("검색 제외 원 지름 — 미만 (0 = 제한 없음)", "인식", Order = -15)]
        public double MinCircleDia { get; set; }

        [Setting("검색 제외 원 지름 — 초과 (0 = 제한 없음)", "인식", Order = -14)]
        public double MaxCircleDia { get; set; }

        [Setting("제원 검색 범위 높이 (원 지름 배수)", "인식", Order = -13, Tip = "원 끝 ~ 원에 붙은 가로선 끝 범위에서 이 높이 안의 문자를 제원으로 읽습니다")]
        public double SearchHeight { get; set; } = 1.5;

        [Setting("직접 입력 명세 (도면 선택 없이 엔터일 때, 기호:규격:길이m:수량:비고)", "직접 입력", Order = -10)]
        public string DefaultSpec { get; set; } = "A1:H16:3.45:24;A2:H19:4.80:18;B1:H13:1.85:40";

        [Setting("CSV 저장 경로 (빈칸=생략)", "출력", Order = -5)]
        public string CsvPath { get; set; } = "";

        [Setting("재료표 레이어", "출력", Order = -4, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-철근-재료표";
    }

    public sealed class RbTableSimpleSettings
    {
        [Setting("철근 구분 문자 (강종=도면기호)", "철근 등록", Order = -40)]
        public string SymbolMap { get; set; } = "SD300=D, SD400=H, SD500=S, SD600=U";

        [Setting("적용 규격", "철근 등록", Order = -39, Radio = true)]
        public RebarStandard Standard { get; set; } = RebarStandard.KS;

        [Setting("길이 올림 (소수 셋째 자리)", "철근 등록", Order = -38)]
        public RebarMath.LengthRoundMode LengthRound { get; set; } = RebarMath.LengthRoundMode.AsIs;

        [Setting("할증률 (%)", "수량 산출", Order = -30)]
        public double AllowancePct { get; set; } = 3.0;

        [Setting("표 우선 (연강·고강 혼용 시)", "표 설정", Order = -20, Radio = true)]
        public RbFirstTable First { get; set; } = RbFirstTable.Mild;

        [Setting("표 상단 문자 (예: (SD400), (m 당), 빈칸 = 강종)", "표 설정", Order = -19)]
        public string TableCaption { get; set; } = "";

        [Setting("철근 제원 고정 사용 (아래 제원 열 항상 표기)", "표 설정", Order = -18)]
        public bool FixedDims { get; set; }

        [Setting("고정 제원 목록", "표 설정", Order = -17, EnableIf = "FixedDims")]
        public string FixedDimList { get; set; } = "a,b,c,d,e";

        [Setting("표 문자 높이", "표 설정", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.25;

        [Setting("검색 제외 원 지름 — 미만 (0 = 제한 없음)", "인식", Order = -8)]
        public double MinCircleDia { get; set; }

        [Setting("검색 제외 원 지름 — 초과 (0 = 제한 없음)", "인식", Order = -7)]
        public double MaxCircleDia { get; set; }

        [Setting("제원 검색 범위 높이 (원 지름 배수)", "인식", Order = -6)]
        public double SearchHeight { get; set; } = 1.5;

        [Setting("직접 입력 명세 (기호:규격:길이m:수량)", "직접 입력", Order = -5)]
        public string DefaultSpec { get; set; } = "A1:H16:3.45:24;A2:H19:4.80:18;B1:H13:1.85:40";

        [Setting("간소화 재료표 레이어", "출력", Order = -4, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-철근-재료표";
    }

    public sealed class RbDetailSettings
    {
        [Setting("데이터 가져오기", "데이터", Order = -40, Radio = true, Tip = "엑셀에서 제목 포함 범위를 복사(Ctrl+C)한 뒤 실행하면 클립보드 표를 읽습니다")]
        public RbDetailSource Source { get; set; } = RbDetailSource.Setting;

        [Setting("CSV 파일 경로", "데이터", Order = -39, EnableIf = "Source=Csv")]
        public string CsvPath { get; set; } = "";

        [Setting("상세도 명세 (번호,규격,수량,형상1~8,a,b,c,d,r)", "데이터", Order = -30, EnableIf = "Source=Setting",
            Tip = "표(클립보드·CSV) 제목: 형상, 번호, 규격, 수량, a, b, c, d, e, x1~x4, r, j, 이음수, 수식 — 순서 자유, 길이는 mm")]
        public string DetailSpec { get; set; } = "A1,H16,24,1,2400,0,0,0,0;A2,H19,18,2,3200,450,0,0,60;B1,H13,40,3,1800,350,350,0,50;C1,H22,12,4,600,450,2200,0,60;D1,H13,30,5,500,800,120,0,40";

        [Setting("사용자 정의 절곡 공식 (형상 8, 예: a+2b+j)", "데이터", Order = -25)]
        public string CustomFormula { get; set; } = "";

        [Setting("도면 축척비 (mm→도면단위, 0.001=m단위)", "작도 옵션", Order = -20)]
        public double DrawScale { get; set; } = 0.001;

        [Setting("철근 간 세로 간격 (도면단위)", "작도 옵션", Order = -15)]
        public double RowSpacing { get; set; } = 1.2;

        [Setting("치수·마킹 문자 높이", "작도 옵션", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.22;

        [Setting("마킹 원 반지름", "작도 옵션", Order = -10)]
        public double CircleRadius { get; set; } = 0.30;

        [Setting("상세도 레이어", "출력", Order = -5, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-철근-상세도";
    }

    public sealed class RbCheckSettings
    {
        [Setting("목록에 표기할 내용", "검사", Order = -30, Radio = true)]
        public RbCheckList ListMode { get; set; } = RbCheckList.DiffOnly;

        [Setting("철근 구분 기호 (쉼표 구분)", "검사", Order = -29)]
        public string Symbols { get; set; } = "D,H,S,U";

        [Setting("검색 제외 원 지름 — 미만 (0 = 제한 없음)", "검사", Order = -28)]
        public double MinCircleDia { get; set; }

        [Setting("검색 제외 원 지름 — 초과 (0 = 제한 없음)", "검사", Order = -27)]
        public double MaxCircleDia { get; set; }

        [Setting("제원 검색 범위 높이 (원 지름 배수)", "검사", Order = -26)]
        public double SearchHeight { get; set; } = 1.5;

        [Setting("직경이 다른 철근끼리 선 연결", "오류 처리", Order = -20)]
        public bool LinkMismatch { get; set; } = true;

        [Setting("오류 표시 원 반지름 (0 = 철근 원 크기)", "오류 처리", Order = -15)]
        public double ErrorCircleRadius { get; set; }

        [Setting("결과표 문자 높이", "오류 처리", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.25;

        [Setting("목록 CSV 저장 경로 (빈칸 = 생략)", "출력", Order = -6)]
        public string CsvPath { get; set; } = "";

        [Setting("검사오류 레이어", "출력", Order = -5, Pick = PickKind.Layer)]
        public string ErrorLayer { get; set; } = "DC-철근-검사오류";

        [Setting("구조도 철근 목록 — 직접 입력 (선택 없을 때)", "직접 입력", Order = -3)]
        public string StructSpec { get; set; } = "";

        [Setting("상세도 철근 목록 — 직접 입력 (선택 없을 때)", "직접 입력", Order = -2)]
        public string DetailSpec { get; set; } = "";
    }

    public sealed class RbMarkSettings
    {
        [Setting("철근 마킹 번호 (예: A1, B1, S1)", "마킹 정보", Order = -30)]
        public string MarkCode { get; set; } = "A1";

        [Setting("철근 직경 규격", "마킹 정보", Order = -25, Options = "H10,H13,H16,H19,H22,H25,H29,H32,D10,D13,D16,D19,D22,D25")]
        public string RebarSpec { get; set; } = "H16";

        [Setting("배근 간격 CTC (mm, 0=생략)", "마킹 정보", Order = -20)]
        public int SpacingMm { get; set; } = 200;

        [Setting("실행 중 철근 번호·직경 입력", "마킹 정보", Order = -19)]
        public bool AskDuringRun { get; set; } = true;

        [Setting("작도 후 마킹 번호 자동 증가", "마킹 정보", Order = -18)]
        public bool AutoIncrement { get; set; } = true;

        [Setting("마킹 문자 높이 (원 크기 기준)", "기호 스타일", Order = -15, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.25;

        [Setting("마킹 원 반지름 (0 = 문자 높이 × 1.4)", "기호 스타일", Order = -14)]
        public double CircleRadius { get; set; }

        [Setting("교차점 Tick 을 인출선 방향대로 회전 (해제 = 45°)", "기호 스타일", Order = -13)]
        public bool TickFollowLeader { get; set; } = true;

        [Setting("철근 선 특정 레이어만 선택", "선택 제한", Order = -10)]
        public bool LayerFilterOn { get; set; } = true;

        [Setting("철근 선 레이어 (쉼표 구분, 와일드카드 *)", "선택 제한", Order = -9, EnableIf = "LayerFilterOn")]
        public string LayerFilter { get; set; } = "*-RBAR*";

        [Setting("점 철근 특정 블록만 선택", "선택 제한", Order = -8)]
        public bool BlockFilterOn { get; set; }

        [Setting("점 철근 블록 이름 (쉼표 구분, 와일드카드 *)", "선택 제한", Order = -7, EnableIf = "BlockFilterOn")]
        public string BlockFilter { get; set; } = "*";

        [Setting("실행 중 직교 모드 적용", "동작", Order = -6)]
        public bool Ortho { get; set; }

        [Setting("다음부터 설정 창 없이 명령으로 실행 (실행 중 S = 설정)", "동작", Order = -5)]
        public bool NoDialog { get; set; }

        [Setting("인출선 레이어 (빈칸 = 현재 레이어)", "출력", Order = -4, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-철근-마킹";
    }

    public sealed class RbAvgSettings
    {
        [Setting("축척 (1 = 1m가 도면 1,000 / 1000 = 1m가 도면 1)", "산출", Order = -30, Options = "1,1000")]
        public double Scale { get; set; } = 1;

        [Setting("소수 자리", "산출", Order = -29)]
        public int Decimals { get; set; } = 3;

        [Setting("산출식 차순", "산출", Order = -28, Radio = true)]
        public RbAvgOrder Order { get; set; } = RbAvgOrder.Asc;

        [Setting("선택 객체에 길이 쓰기", "표기", Order = -20)]
        public bool WriteOnObjects { get; set; }

        [Setting("문자 높이", "표기", Order = -19, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.25;

        [Setting("결과에 산출식 함께 표기", "표기", Order = -18)]
        public bool WriteFormula { get; set; } = true;

        [Setting("평균철근 레이어", "출력", Order = -5, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-철근-평균";

        // ── 직접 계산 (선택 없이 엔터): 가변 구간 최소·최대 길이 + 간격 ──
        [Setting("최소 철근 길이 Lmin (mm)", "직접 계산 (선택 없을 때)", Order = 10)]
        public double MinLength { get; set; } = 1200;

        [Setting("최대 철근 길이 Lmax (mm)", "직접 계산 (선택 없을 때)", Order = 11)]
        public double MaxLength { get; set; } = 3400;

        [Setting("배근 구간 폭 B (mm)", "직접 계산 (선택 없을 때)", Order = 12)]
        public double SpanLength { get; set; } = 4000;

        [Setting("배근 간격 CTC (mm)", "직접 계산 (선택 없을 때)", Order = 13)]
        public double Spacing { get; set; } = 200;
    }

    public sealed class RbLenSettings
    {
        [Setting("길이 계산 제외 문자 (쉼표 구분)", "계산", Order = -30, Tip = "각도 등 길이와 무관한 제원. 예: x1,x2,x3,x4,r")]
        public string ExcludeKeys { get; set; } = "x1,x2,x3,x4,r";

        [Setting("이음장으로 인식할 문자", "계산", Order = -29, Tip = "j=480, 550x2 처럼 쉼표+띄어쓰기로 여러 개")]
        public string LapKeys { get; set; } = "j";

        [Setting("제원 검색 범위 높이 (원 지름 배수)", "계산", Order = -28)]
        public double SearchHeight { get; set; } = 1.5;

        [Setting("철근 구분 기호 (쉼표 구분)", "계산", Order = -27)]
        public string Symbols { get; set; } = "D,H,S,U";

        [Setting("소수 둘째 자리에서 반올림 (셋째 자리 0)", "표기", Order = -20)]
        public bool RoundSecond { get; set; }

        [Setting("천단위 콤마(,) 표기", "표기", Order = -19)]
        public bool UseComma { get; set; } = true;

        [Setting("길이 계산된 문자 색상 변경", "표기", Order = -18)]
        public bool ChangeColor { get; set; } = true;

        [Setting("변경 색상 (ACI)", "표기", Order = -17, EnableIf = "ChangeColor")]
        public short ColorAci { get; set; } = 1;

        [Setting("결과 문자 접두사", "표기", Order = -16)]
        public string Prefix { get; set; } = "L=";

        [Setting("새 결과 문자 높이 (L= 없을 때)", "표기", Order = -15, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.25;

        [Setting("결과 문자 레이어 (새로 쓸 때)", "표기", Order = -14, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-철근-상세도";

        // 직접 계산 (선택 없이 엔터)
        [Setting("치수 문자 목록 (쉼표 구분)", "직접 계산 (선택 없을 때)", Order = 10)]
        public string SegmentTexts { get; set; } = "450, 2200, 450";

        [Setting("철근 공칭직경 d (mm)", "직접 계산 (선택 없을 때)", Order = 11)]
        public double DiameterMm { get; set; } = 16;

        [Setting("90° 절곡 개소 수 (개소당 2d 공제)", "직접 계산 (선택 없을 때)", Order = 12)]
        public int Bend90Count { get; set; } = 2;

        [Setting("180° 갈고리 개소 수 (개소당 4d 가산)", "직접 계산 (선택 없을 때)", Order = 13)]
        public int Hook180Count { get; set; } = 0;
    }

    public sealed class RbCirTxtSettings
    {
        [Setting("검색 제외 원 지름 — 미만 (0 = 제한 없음)", "인식", Order = -30)]
        public double MinCircleDia { get; set; }

        [Setting("검색 제외 원 지름 — 초과 (0 = 제한 없음)", "인식", Order = -29)]
        public double MaxCircleDia { get; set; }

        [Setting("원 지름 대비 문자 채움 비율 (0.5~0.95)", "맞춤 기준", Order = -20)]
        public double FillRatio { get; set; } = 0.80;

        [Setting("원보다 폭 작은 문자는 폭 1로 설정", "맞춤 기준", Order = -19)]
        public bool ResetSmallToOne { get; set; } = true;

        [Setting("문자를 원 중심으로 이동", "맞춤 기준", Order = -18)]
        public bool CenterAlign { get; set; } = true;

        [Setting("속성 블록 안 원·문자도 조정", "블록", Order = -10)]
        public bool IncludeBlocks { get; set; } = true;

        [Setting("조정할 속성 태그 (쉼표 구분, 빈칸 = 원 안의 모든 속성)", "블록", Order = -9, EnableIf = "IncludeBlocks")]
        public string AttributeTags { get; set; } = "";
    }

    // ── 명령 핸들러 (구조 8개) ─────────────────────────────────

    public class RebarCommands
    {
        private static bool s_dupWarnOff;   // '프로그램 종료 전까지 다시 표시하지 않음'

        private static RebarDrawingReader.ReadOptions ReadOpt(double minD, double maxD, double h, string[] symbols, bool bothSides = false) =>
            new RebarDrawingReader.ReadOptions { MinDia = minD, MaxDia = maxD, SearchHeight = h <= 0 ? 1.5 : h, Symbols = symbols, BothSides = bothSides };

        private static ObjectId[] SelectIds(string msg)
        {
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n" + msg });
            return r.Status == PromptStatus.OK ? r.Value.GetObjectIds() : null;
        }

        /// <summary>도면 철근 상세를 읽어 재료표 항목으로. 선택 없으면 null.</summary>
        private static List<RebarMath.RebarEntry> ReadEntries(string msg, string symbolMap, RebarMath.LengthRoundMode round,
            double minD, double maxD, double h, out int unrecognized)
        {
            unrecognized = 0;
            var ids = SelectIds(msg);
            if (ids == null) return null;
            var map = RebarMath.ParseSymbolMap(symbolMap);
            List<RebarDrawingReader.RebarItem> items;
            List<Point3d> bad;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                items = RebarDrawingReader.Read(tr, ids, ReadOpt(minD, maxD, h, map.Keys.ToArray()), out bad);
                RebarDrawingReader.MarkUnrecognized(tr, bad);
                tr.Commit();
            }
            unrecognized = bad.Count;
            if (bad.Count > 0) Acad.Write($"\n제원을 인식하지 못한 철근 {bad.Count}개를 '철근-인식안됨' 레이어 광선으로 표시했습니다.");

            var ok = items.Where(i => i.Info.HasSpec).ToList();
            var dups = ok.GroupBy(i => i.Mark, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            if (dups.Count > 0 && !s_dupWarnOff)
            {
                var k = Acad.AskKeyword($"중복 철근 {dups.Count}건 ({string.Join(", ", dups.Take(8))}). 계속 작성할까요? [예(Y)/아니오(N)/이번 실행 동안 묻지 않음(A)] <N>: ",
                    new[] { "Y", "N", "A" }, "N");
                if (k == null || k == "N") return new List<RebarMath.RebarEntry>();
                if (k == "A") s_dupWarnOff = true;
            }

            return ok.Select(i => new RebarMath.RebarEntry
            {
                Mark = i.Mark,
                Spec = i.Info.Symbol + i.Info.DiaMm.ToString(CultureInfo.InvariantCulture),
                Category = map.TryGetValue(i.Info.Symbol, out var g) ? g : i.Info.Symbol,
                LengthM = RebarMath.ApplyLengthRound(i.Info.LengthMm / 1000.0, round),
                Count = i.Info.Count,
                Sets = 1,
                Remark = i.Info.Count <= 0 ? "수량 없음" : "",
            }).ToList();
        }

        private static List<RebarMath.RebarEntry> ManualEntries(string spec, string symbolMap)
        {
            var map = RebarMath.ParseSymbolMap(symbolMap);
            var list = RebarMath.ParseEntrySpecString(spec);
            foreach (var e in list)
            {
                var (p, _, _) = RebarMath.ParseSpec(e.Spec);
                string sym = p == "HD" ? "H" : p;
                e.Category = map.TryGetValue(sym, out var g) ? g : (string.IsNullOrWhiteSpace(e.Category) || e.Category == "일반" ? sym : e.Category);
            }
            return list;
        }

        // ── 1. RBTABLE (RET: 철근 재료표 작성) ──────────────────────

        [CommandMethod("DAONCAD", "RBTABLE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawRebarTable()
        {
            const string code = "RBTABLE";
            var s = SettingsStore.Load<RbTableSettings>(code);
            if (SettingsDialog.Show(code, "철근 재료표 작성",
                    "철근 상세도(원 안 철근 번호 + 원 끝~가로선 끝의 규격·L=·N= 문자, 블록 속성 포함)를 선택해 강종별 재료표와 직경별 집계표를 작성합니다. 인식 안 된 철근은 '철근-인식안됨' 광선으로 표시합니다.", s,
                    new[] { new DialogAction("go", "객체 선택 → 재료표 작성") }) == null) return;

            var items = ReadEntries("철근 상세 선택 (원·블록과 아래 가로선 함께, 엔터 = 직접 입력 명세): ",
                s.SymbolMap, s.LengthRound, s.MinCircleDia, s.MaxCircleDia, s.SearchHeight, out _);
            if (items == null)
            {
                if (Acad.AskYesNo("도면을 선택하지 않았습니다. 설정 창의 직접 입력 명세로 작성할까요?", false) != true) return;
                items = ManualEntries(s.DefaultSpec, s.SymbolMap);
            }
            if (items.Count == 0) { Acad.Write("\n재료표로 만들 철근이 없습니다."); return; }

            var pt = Acad.GetPoint("철근 재료표 삽입점(좌측 상단) 지정: ");
            if (pt == null) return;

            bool euro = s.Standard == RebarStandard.European;
            var groups = s.SplitByGrade
                ? items.GroupBy(e => e.Category).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase).Select(g => (grade: g.Key, list: g.ToList())).ToList()
                : new List<(string grade, List<RebarMath.RebarEntry> list)> { (string.Join("·", items.Select(e => e.Category).Distinct()), items) };

            string lf = "F" + Math.Max(0, s.LengthDigits), wf = "F" + Math.Max(0, s.WeightDigits);
            var csv = new StringBuilder("강종,번호,규격,1본길이(m),수량,총길이(m),단위중량(kg/m),총중량(kg),비고\n");
            double y = pt.Value.Y, h = s.TextHeight, grossAll = 0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 7);
                foreach (var (grade, list) in groups)
                {
                    var sched = RebarMath.BuildSchedule(list, s.AllowancePct, s.LengthDigits, s.WeightDigits, euro);
                    grossAll += sched.TotalGrossTon;
                    Acad.AddText(tr, new Point3d(pt.Value.X, y + h * 0.6, 0), h * 1.3, $"철근 재료표 ({grade})", s.Layer, 0,
                        TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);

                    var rows = sched.Rows.OrderBy(r => r.Mark, MarkComparer.Instance).Select(r => new object[]
                    {
                        r.Mark, r.Spec, r.UnitLengthM.ToString(lf, CultureInfo.InvariantCulture), r.TotalCount,
                        r.TotalLengthM.ToString(lf, CultureInfo.InvariantCulture), r.UnitWeightKgM.ToString("F3", CultureInfo.InvariantCulture),
                        r.TotalWeightKg.ToString(wf, CultureInfo.InvariantCulture), r.Remark
                    }).ToList();
                    foreach (var r in sched.Rows)
                        csv.AppendLine(string.Join(",", grade, r.Mark, r.Spec, r.UnitLengthM.ToString(CultureInfo.InvariantCulture), r.TotalCount,
                            r.TotalLengthM.ToString(CultureInfo.InvariantCulture), r.UnitWeightKgM.ToString(CultureInfo.InvariantCulture),
                            r.TotalWeightKg.ToString(CultureInfo.InvariantCulture), r.Remark));

                    foreach (var sm in sched.SummaryByDiameter)
                    {
                        string rem = RebarMath.AllowanceRemark(s.AllowanceRemark, s.AllowancePct, sm.GrossWeightTon);
                        string sub = s.AllowanceRemark == RebarMath.AllowanceRemarkMode.None
                            ? sm.NetWeightTon.ToString("F3", CultureInfo.InvariantCulture) + " ton"
                            : (s.AllowanceRemark == RebarMath.AllowanceRemarkMode.Subtotal ? rem : sm.GrossWeightTon.ToString("F3", CultureInfo.InvariantCulture) + " ton");
                        rows.Add(new object[] { "소계", sm.Spec, "-", "-", sm.TotalLengthM.ToString(lf, CultureInfo.InvariantCulture), "-",
                            sm.NetWeightKg.ToString(wf, CultureInfo.InvariantCulture),
                            s.AllowanceRemark == RebarMath.AllowanceRemarkMode.Subtotal ? sub : (rem.Length > 0 ? $"{rem} {sub}" : sub) });
                    }
                    rows.Add(new object[] { "합계", $"{sched.Rows.Count}종", "-", sched.Rows.Sum(x => x.TotalCount),
                        sched.Rows.Sum(x => x.TotalLengthM).ToString(lf, CultureInfo.InvariantCulture), "-",
                        sched.TotalNetKg.ToString(wf, CultureInfo.InvariantCulture),
                        s.AllowanceRemark == RebarMath.AllowanceRemarkMode.None ? $"{sched.TotalNetTon:F3} ton" : $"할증 포함 {sched.TotalGrossTon:F3} ton" });

                    Tables.Draw(tr, new Point3d(pt.Value.X, y, 0),
                        new[] { "번호", "규격", "1본길이(m)", "수량", "총길이(m)", "단위중량(kg/m)", "총중량(kg)", "비고" },
                        rows, h, s.Layer, s.WeightDigits);
                    y -= (rows.Count + 1) * h * 2.2 + h * 4;

                    if (s.IncludeSummary && sched.SummaryByDiameter.Count > 0)
                    {
                        Acad.AddText(tr, new Point3d(pt.Value.X, y + h * 0.6, 0), h * 1.1, $"직경별 철근 집계표 ({grade})", s.Layer, 0,
                            TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);
                        var sumRows = sched.SummaryByDiameter.Select(sm => new object[]
                        {
                            sm.Spec, sm.TotalLengthM.ToString(lf, CultureInfo.InvariantCulture), sm.UnitWeightKgM.ToString("F3", CultureInfo.InvariantCulture),
                            sm.NetWeightTon.ToString("F3", CultureInfo.InvariantCulture), sm.GrossWeightTon.ToString("F3", CultureInfo.InvariantCulture)
                        }).ToList();
                        sumRows.Add(new object[] { "계", "-", "-", sched.TotalNetTon.ToString("F3", CultureInfo.InvariantCulture), sched.TotalGrossTon.ToString("F3", CultureInfo.InvariantCulture) });
                        Tables.Draw(tr, new Point3d(pt.Value.X, y, 0),
                            new[] { "직경", "총길이(m)", "단위중량(kg/m)", "순중량(ton)", $"할증 {s.AllowancePct:0.##}% (ton)" }, sumRows, h, s.Layer, 3);
                        y -= (sumRows.Count + 1) * h * 2.2 + h * 4;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            if (!string.IsNullOrWhiteSpace(s.CsvPath))
            {
                try { File.WriteAllText(s.CsvPath, csv.ToString(), new UTF8Encoding(true)); Acad.Write("\nCSV 저장: " + s.CsvPath); }
                catch (System.Exception ex) { Acad.Write("\nCSV 저장 실패: " + ex.Message); }
            }
            Acad.Write($"\n철근 재료표 작성 완료: {items.Count}종, 표 {groups.Count}개, 할증 포함 {grossAll:F3} ton.");
        }

        /// <summary>철근 번호 정렬: A1, A2, A10, B1 ...</summary>
        private sealed class MarkComparer : IComparer<string>
        {
            public static readonly MarkComparer Instance = new MarkComparer();
            public int Compare(string a, string b)
            {
                var ma = System.Text.RegularExpressions.Regex.Match(a ?? "", @"^(\D*)(\d*)(.*)$");
                var mb = System.Text.RegularExpressions.Regex.Match(b ?? "", @"^(\D*)(\d*)(.*)$");
                int c = string.Compare(ma.Groups[1].Value, mb.Groups[1].Value, StringComparison.OrdinalIgnoreCase);
                if (c != 0) return c;
                int.TryParse(ma.Groups[2].Value, out int na); int.TryParse(mb.Groups[2].Value, out int nb);
                c = na.CompareTo(nb);
                return c != 0 ? c : string.Compare(ma.Groups[3].Value, mb.Groups[3].Value, StringComparison.OrdinalIgnoreCase);
            }
        }

        // ── 2. RBTABLES (간소화 철근 재료표 작성) ────────────

        [CommandMethod("DAONCAD", "RBTABLES", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawSimpleRebarTable()
        {
            const string code = "RBTABLES";
            var s = SettingsStore.Load<RbTableSimpleSettings>(code);
            if (SettingsDialog.Show(code, "간소화 철근 재료표 작성",
                    "철근 상세도를 모두 선택한 뒤 표 삽입점을 지정하면 번호·직경·길이·수량·제원(a, b, c …)이 들어간 간소화 재료표를 강종별(연강/고강 순서 선택)로 작성합니다.", s,
                    new[] { new DialogAction("go", "객체 선택 → 간소화 재료표") }) == null) return;

            var ids = SelectIds("간소화 재료표를 만들 철근 상세도 모두 선택 (엔터 = 직접 입력 명세): ");
            var map = RebarMath.ParseSymbolMap(s.SymbolMap);
            var rowsSrc = new List<(string grade, string sym, string mark, int dia, double lenM, int n, Dictionary<string, string> dims)>();
            if (ids != null)
            {
                List<RebarDrawingReader.RebarItem> items; List<Point3d> bad;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    items = RebarDrawingReader.Read(tr, ids, ReadOpt(s.MinCircleDia, s.MaxCircleDia, s.SearchHeight, map.Keys.ToArray()), out bad);
                    RebarDrawingReader.MarkUnrecognized(tr, bad);
                    tr.Commit();
                }
                if (bad.Count > 0) Acad.Write($"\n제원을 인식하지 못한 철근 {bad.Count}개를 '철근-인식안됨' 광선으로 표시했습니다.");
                foreach (var i in items.Where(x => x.Info.HasSpec))
                    rowsSrc.Add((map.TryGetValue(i.Info.Symbol, out var g) ? g : i.Info.Symbol, i.Info.Symbol, i.Mark, i.Info.DiaMm,
                        RebarMath.ApplyLengthRound(i.Info.LengthMm / 1000.0, s.LengthRound), i.Info.Count, new Dictionary<string, string>(i.Info.Dims)));
            }
            else
            {
                if (Acad.AskYesNo("도면을 선택하지 않았습니다. 직접 입력 명세로 작성할까요?", false) != true) return;
                foreach (var e in ManualEntries(s.DefaultSpec, s.SymbolMap))
                {
                    var (p, dia, _) = RebarMath.ParseSpec(e.Spec);
                    rowsSrc.Add((e.Category, p, e.Mark, dia, e.LengthM, e.Count, new Dictionary<string, string>()));
                }
            }
            if (rowsSrc.Count == 0) { Acad.Write("\n재료표로 만들 철근이 없습니다."); return; }

            var pt = Acad.GetPoint("간소화 철근 재료표 삽입점(좌측 상단) 지정: ");
            if (pt == null) return;

            var dimKeys = s.FixedDims
                ? s.FixedDimList.Split(',').Select(x => x.Trim().ToLowerInvariant()).Where(x => x.Length > 0)
                    .Union(rowsSrc.SelectMany(r => r.dims.Keys.Select(k => k.ToLowerInvariant()))).ToList()
                : rowsSrc.SelectMany(r => r.dims.Keys.Select(k => k.ToLowerInvariant())).Distinct().ToList();
            dimKeys = dimKeys.OrderBy(k => k.Length).ThenBy(k => k, StringComparer.Ordinal).ToList();

            // 연강(D) / 고강(H) 표 우선 순서
            var grades = rowsSrc.GroupBy(r => r.grade).Select(g => (grade: g.Key, sym: g.First().sym, list: g.ToList())).ToList();
            grades = (s.First == RbFirstTable.Mild
                    ? grades.OrderBy(g => g.sym.Equals("D", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    : grades.OrderBy(g => g.sym.Equals("H", StringComparison.OrdinalIgnoreCase) ? 0 : 1))
                .ThenBy(g => g.grade).ToList();

            double h = s.TextHeight, y = pt.Value.Y, totalTon = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 7);
                foreach (var (grade, _, list) in grades)
                {
                    string cap = string.IsNullOrWhiteSpace(s.TableCaption) ? $"({grade})" : s.TableCaption.Trim();
                    Acad.AddText(tr, new Point3d(pt.Value.X, y + h * 0.6, 0), h * 1.3, $"철근재료표 {cap}", s.Layer, 0,
                        TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);
                    var header = new List<string> { "번호", "직경", "길이(m)", "수량", "총길이(m)" };
                    header.AddRange(dimKeys.Select(k => k.ToUpperInvariant()));
                    var rows = new List<object[]>();
                    double tonSum = 0;
                    foreach (var r in list.OrderBy(x => x.mark, MarkComparer.Instance))
                    {
                        double tot = r.lenM * Math.Max(0, r.n);
                        double uw = s.Standard == RebarStandard.European ? RebarMath.UnitWeightEuro(r.dia) : RebarMath.UnitWeight(r.dia);
                        tonSum += tot * uw / 1000.0;
                        var row = new List<object> { r.mark, r.sym + r.dia, r.lenM.ToString("F3", CultureInfo.InvariantCulture), r.n, tot.ToString("F3", CultureInfo.InvariantCulture) };
                        row.AddRange(dimKeys.Select(k => (object)(r.dims.TryGetValue(k, out var v) ? v : "")));
                        rows.Add(row.ToArray());
                    }
                    double gross = tonSum * (1 + Math.Max(0, s.AllowancePct) / 100.0);
                    totalTon += gross;
                    var last = new List<object> { "계", "", "", "", $"{tonSum:F3}t (할증 {gross:F3}t)" };
                    last.AddRange(dimKeys.Select(_ => (object)""));
                    rows.Add(last.ToArray());
                    Tables.Draw(tr, new Point3d(pt.Value.X, y, 0), header, rows, h, s.Layer, 3);
                    y -= (rows.Count + 1) * h * 2.2 + h * 4;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n간소화 철근 재료표 작성 완료: {rowsSrc.Count}종, 표 {grades.Count}개, 할증 포함 {totalTon:F3} ton.");
        }

        // ── 3. RBDETAIL (엑셀 값으로 철근 상세도 그리기) ──

        private sealed class DetailRow
        {
            public string Mark, Spec, Formula;
            public int Count = 1, Shape = 1, LapCount = 1;
            public Dictionary<string, double> V = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, string> Raw = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public double Get(string k) => V.TryGetValue(k, out var v) ? v : 0;
        }

        [CommandMethod("DAONCAD", "RBDETAIL", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawRebarDetail()
        {
            const string code = "RBDETAIL";
            var s = SettingsStore.Load<RbDetailSettings>(code);
            if (SettingsDialog.Show(code, "엑셀 값으로 철근 상세도 그리기",
                    "엑셀 표(제목: 형상, 번호, 규격, 수량, a~e, x1~x4, r, j, 이음수, 수식)를 복사해 오거나 CSV·설정 문자열로 철근 상세도를 그립니다. 제원만 넣으면 길이를 자동 계산하고, '수식' 열이 있으면 수식으로 계산합니다. 그린 상세는 재료표 작성(RBTABLE)으로 바로 읽힙니다.", s,
                    new[] { new DialogAction("go", "철근 상세도 작도") }) == null) return;

            List<DetailRow> rows;
            try { rows = LoadDetailRows(s); }
            catch (System.Exception ex) { Acad.Write("\n데이터를 읽지 못했습니다: " + ex.Message); return; }
            if (rows.Count == 0) { Acad.Write("\n그릴 철근 데이터가 없습니다. (제목 행: 형상, 번호, 규격, 수량, a, b … 확인)"); return; }

            var pt = Acad.GetPoint("철근 상세도 작도 기준점(좌측 상단) 지정: ");
            if (pt == null) return;

            // 수식 사용 상세는 맨 뒤에, 수식끼리 정렬
            rows = rows.Where(r => string.IsNullOrWhiteSpace(r.Formula))
                .Concat(rows.Where(r => !string.IsNullOrWhiteSpace(r.Formula)).OrderBy(r => r.Formula, StringComparer.Ordinal)).ToList();

            int drawn = 0;
            double rr = s.CircleRadius, th = s.TextHeight;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 1);
                Acad.EnsureLayer(tr, s.Layer + "-문자", 7);
                Acad.EnsureLayer(tr, s.Layer + "-마킹", 2);

                double curY = pt.Value.Y;
                double drawW = Math.Max(2.5, s.RowSpacing * 3.0);
                foreach (var item in rows)
                {
                    double j = item.Get("j") * Math.Max(1, item.LapCount);
                    double lenMm;
                    RebarMath.RebarDetailGeom geom;
                    if (!string.IsNullOrWhiteSpace(item.Formula))
                    {
                        var vars = new Dictionary<string, double>(item.V, StringComparer.OrdinalIgnoreCase) { ["j"] = j };
                        lenMm = RebarMath.EvalFormula(item.Formula, vars) ?? 0;
                        geom = null; // 수식 상세는 형상 없이 제원만
                    }
                    else
                    {
                        var shapeCode = (RebarShapeCode)Math.Max(0, Math.Min(7, item.Shape - 1));
                        geom = RebarMath.BuildDetailShape(shapeCode, item.Get("a"), item.Get("b"), item.Get("c"), item.Get("d"), item.Get("e"), j, s.CustomFormula, drawW);
                        lenMm = geom.TotalLengthMm;
                    }

                    // 마킹 원 + 번호 (RBTABLE 인식 형식: 원 → 가로선 → 규격·L=·N= 문자)
                    var cc = new Point3d(pt.Value.X + rr, curY, 0);
                    AlignDraw.Circle(tr, cc, rr, s.Layer + "-마킹");
                    var markId = Acad.AddText(tr, cc, th * 1.05, item.Mark, s.Layer + "-마킹", 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                    if (tr.GetObject(markId, OpenMode.ForWrite) is DBText mdt)
                        mdt.WidthFactor = RebarMath.CalcCircleFitWidthFactor(rr, item.Mark.Length * th * 1.05 * 0.72);
                    double lineEnd = cc.X + rr + drawW + rr * 4;
                    Acad.AddLine(tr, new Point3d(cc.X + rr, curY, 0), new Point3d(lineEnd, curY, 0), s.Layer + "-마킹");
                    string spec = $"{item.Spec}  L={lenMm:#,##0}  N={item.Count}";
                    Acad.AddText(tr, new Point3d(cc.X + rr * 1.6, curY + th * 0.25, 0), th, spec, s.Layer + "-문자", 0,
                        TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);
                    var dimTxt = string.Join("  ", item.Raw.Where(kv => kv.Key.Length <= 2 && !kv.Key.Equals("j", StringComparison.OrdinalIgnoreCase)
                            && !string.IsNullOrWhiteSpace(kv.Value) && kv.Value != "0")
                        .Select(kv => $"{kv.Key.ToLowerInvariant()}={kv.Value}"));
                    if (j > 0) dimTxt += (dimTxt.Length > 0 ? "  " : "") + (item.LapCount > 1 ? $"j={item.Get("j"):0}x{item.LapCount}" : $"j={item.Get("j"):0}");
                    if (dimTxt.Length > 0)
                        Acad.AddText(tr, new Point3d(cc.X + rr * 1.6, curY - th * 0.25, 0), th * 0.85, dimTxt, s.Layer + "-문자", 0,
                            TextHorizontalMode.TextLeft, TextVerticalMode.TextTop);

                    double minY = curY - th * 1.5;
                    if (geom != null && geom.BarPolyline.Count >= 2)
                    {
                        double ox = cc.X + rr * 2, oy = curY - th * 2.2 - geom.BarPolyline.Max(p => p.y);
                        var polyPts = geom.BarPolyline.Select(p => new Point2d(ox + p.x, oy + p.y)).ToList();
                        Acad.AddPolyline(tr, polyPts, s.Layer);
                        foreach (var lbl in geom.SegmentLabels)
                            Acad.AddText(tr, new Point3d(ox + lbl.pos.x, oy + lbl.pos.y, 0), th * 0.8, lbl.text, s.Layer + "-문자", 0,
                                TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                        minY = Math.Min(minY, polyPts.Min(p => p.Y) - th);
                    }
                    else if (!string.IsNullOrWhiteSpace(item.Formula))
                    {
                        Acad.AddText(tr, new Point3d(cc.X + rr * 1.6, curY - th * 1.6, 0), th * 0.8, $"(수식) L = {item.Formula}", s.Layer + "-문자", 0,
                            TextHorizontalMode.TextLeft, TextVerticalMode.TextTop);
                        minY -= th;
                    }
                    curY = minY - s.RowSpacing * 0.8;
                    drawn++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n철근 상세도 {drawn}건 작도 완료. (재료표: RBTABLE 로 선택)");
        }

        private static List<DetailRow> LoadDetailRows(RbDetailSettings s)
        {
            if (s.Source == RbDetailSource.Setting) return ParseSettingRows(s.DetailSpec);
            string text;
            char sep;
            if (s.Source == RbDetailSource.Clipboard)
            {
                text = System.Windows.Clipboard.ContainsText() ? System.Windows.Clipboard.GetText() : "";
                sep = '\t';
                if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException("클립보드에 표가 없습니다. 엑셀에서 제목 포함 범위를 복사(Ctrl+C)하세요.");
            }
            else
            {
                if (!File.Exists(s.CsvPath)) throw new FileNotFoundException("CSV 파일이 없습니다: " + s.CsvPath);
                byte[] b = File.ReadAllBytes(s.CsvPath);
                try { text = new UTF8Encoding(false, true).GetString(b); }
                catch (DecoderFallbackException)
                {
#if NET
                    Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
                    text = Encoding.GetEncoding(949).GetString(b);
                }
                sep = ',';
            }
            return ParseTable(text, sep);
        }

        private static List<DetailRow> ParseSettingRows(string rawSpec)
        {
            var list = new List<DetailRow>();
            foreach (var row in (rawSpec ?? "").Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = row.Split(',').Select(x => x.Trim()).ToArray();
                if (p.Length < 5) continue;
                var d = new DetailRow { Mark = p[0], Spec = p[1] };
                int.TryParse(p[2], out d.Count); d.Count = Math.Max(1, d.Count);
                int.TryParse(p[3], out d.Shape); d.Shape = Math.Max(1, d.Shape);
                string[] keys = { "a", "b", "c", "d", "r" };
                for (int i = 0; i < keys.Length && 4 + i < p.Length; i++)
                    if (double.TryParse(p[4 + i], NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                    { d.V[keys[i]] = v; if (keys[i] != "r") d.Raw[keys[i]] = p[4 + i]; }
                list.Add(d);
            }
            return list;
        }

        private static List<DetailRow> ParseTable(string text, char sep)
        {
            var lines = text.Replace("\r\n", "\n").Split('\n').Where(l => l.Trim().Length > 0).ToList();
            var list = new List<DetailRow>();
            if (lines.Count < 2) return list;
            var head = lines[0].Split(sep).Select(x => x.Trim().Trim('"')).ToArray();
            int Col(params string[] names)
            {
                for (int i = 0; i < head.Length; i++)
                    foreach (var n in names)
                        if (head[i].Equals(n, StringComparison.OrdinalIgnoreCase)) return i;
                return -1;
            }
            int cShape = Col("형상", "심볼", "심볼블록", "shape"), cMark = Col("번호", "철근번호", "mark"), cSpec = Col("규격", "직경", "spec"),
                cCnt = Col("수량", "개수", "n"), cLapN = Col("이음수", "이음개수"), cForm = Col("수식", "formula");
            int cLap = Col("이음(j)", "j");
            if (cMark < 0 || cSpec < 0) return list;
            string[] dimKeys = { "a", "b", "c", "d", "e", "x1", "x2", "x3", "x4", "r" };
            for (int li = 1; li < lines.Count; li++)
            {
                var p = lines[li].Split(sep).Select(x => x.Trim().Trim('"')).ToArray();
                string Cell(int c) => c >= 0 && c < p.Length ? p[c] : "";
                if (string.IsNullOrWhiteSpace(Cell(cMark))) continue;
                var d = new DetailRow { Mark = Cell(cMark), Spec = Cell(cSpec), Formula = Cell(cForm) };
                if (int.TryParse(Cell(cCnt), out int n)) d.Count = Math.Max(1, n);
                if (int.TryParse(Cell(cShape), out int sh)) d.Shape = Math.Max(1, sh);
                if (int.TryParse(Cell(cLapN), out int ln)) d.LapCount = Math.Max(1, ln);
                foreach (var k in dimKeys)
                {
                    int c = Col(k);
                    string v = Cell(c);
                    if (v.Length == 0) continue;
                    d.Raw[k] = v;
                    d.V[k] = AvgRange(v);
                }
                string lap = Cell(cLap);
                if (lap.Length > 0) d.V["j"] = AvgRange(lap);
                list.Add(d);
            }
            return list;
        }

        private static double AvgRange(string v)
        {
            var parts = v.Replace(",", "").Split('~');
            var nums = parts.Select(x => double.TryParse(x.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : double.NaN).Where(d => !double.IsNaN(d)).ToList();
            return nums.Count == 0 ? 0 : nums.Average();
        }

        // ── 4. RBCHECK (구조도/상세도 철근 목록 비교 검사) ─────

        [CommandMethod("DAONCAD", "RBCHECK", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void CheckRebarDiscrepancy()
        {
            const string code = "RBCHECK";
            var s = SettingsStore.Load<RbCheckSettings>(code);
            if (SettingsDialog.Show(code, "구조도/상세도 철근 목록 비교 검사",
                    "구조도와 철근 상세도를 범위로 선택해 철근 번호·직경을 비교합니다. 직경 다름·누락·상세도에만 있음·상세도 중복을 목록으로 작성하고, 직경 다른 철근끼리 선을 잇거나 상세도 직경을 구조도에 맞출 수 있습니다.", s,
                    new[] { new DialogAction("go", "구조도 선택 → 상세도 선택") }) == null) return;

            var syms = RebarDrawingReader.SymbolsOf(s.Symbols);
            var opt = ReadOpt(s.MinCircleDia, s.MaxCircleDia, s.SearchHeight, syms, true);
            var sIds = SelectIds("① 구조도 범위 선택 (엔터 = 직접 입력 목록): ");
            List<RebarDrawingReader.RebarItem> sItems = null, dItems = null;
            if (sIds != null)
            {
                var dIds = SelectIds("② 철근 상세도 범위 선택: ");
                if (dIds == null) return;
                List<Point3d> bad1, bad2;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    sItems = RebarDrawingReader.Read(tr, sIds, opt, out bad1);
                    opt.BothSides = false;
                    dItems = RebarDrawingReader.Read(tr, dIds, opt, out bad2);
                    RebarDrawingReader.MarkUnrecognized(tr, bad1.Concat(bad2));
                    tr.Commit();
                }
                if (bad1.Count + bad2.Count > 0) Acad.Write($"\n직경을 인식하지 못한 철근 {bad1.Count + bad2.Count}개를 '철근-인식안됨' 광선으로 표시했습니다.");
            }

            List<(string mark, string spec)> sList, dList;
            if (sItems != null)
            {
                sList = sItems.Where(i => i.Info.HasSpec).Select(i => (i.Mark, i.Info.Symbol + i.Info.DiaMm)).ToList();
                dList = dItems.Where(i => i.Info.HasSpec).Select(i => (i.Mark, i.Info.Symbol + i.Info.DiaMm)).ToList();
            }
            else
            {
                if (string.IsNullOrWhiteSpace(s.StructSpec) || string.IsNullOrWhiteSpace(s.DetailSpec)) { Acad.Write("\n비교할 도면을 선택하거나 설정 창에 직접 입력 목록을 넣으세요."); return; }
                sList = RebarMath.ParseEntrySpecString(s.StructSpec).Select(e => (e.Mark, e.Spec)).ToList();
                dList = RebarMath.ParseEntrySpecString(s.DetailSpec).Select(e => (e.Mark, e.Spec)).ToList();
            }

            var issues = RebarMath.CompareStructAndDetail(sList, dList);
            string KindKo(RebarCheckIssueKind k) => k == RebarCheckIssueKind.SpecMismatch ? "직경 다름" : k == RebarCheckIssueKind.MissingInDetail ? "상세도 누락"
                : k == RebarCheckIssueKind.MissingInStruct ? "상세도에만 있음" : "상세도 중복";

            var rows = new List<object[]>();
            if (s.ListMode == RbCheckList.All)
            {
                var issueByMark = issues.GroupBy(i => i.Mark, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => string.Join(", ", g.Select(x => KindKo(x.Kind))), StringComparer.OrdinalIgnoreCase);
                foreach (var m in sList.Select(x => x.mark).Concat(dList.Select(x => x.mark)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, MarkComparer.Instance))
                {
                    string sv = sList.Where(x => x.mark.Equals(m, StringComparison.OrdinalIgnoreCase)).Select(x => x.spec).FirstOrDefault() ?? "-";
                    string dv = string.Join("/", dList.Where(x => x.mark.Equals(m, StringComparison.OrdinalIgnoreCase)).Select(x => x.spec));
                    rows.Add(new object[] { m, sv, dv.Length == 0 ? "-" : dv, issueByMark.TryGetValue(m, out var k) ? k : "일치" });
                }
            }
            else
                rows = issues.OrderBy(i => i.Mark, MarkComparer.Instance).Select(d => new object[] { d.Mark, d.StructSpec ?? "-", d.DetailSpec ?? "-", KindKo(d.Kind) }).ToList();
            if (rows.Count == 0) rows.Add(new object[] { "전체", "-", "-", "구조도와 상세도 철근 목록이 모두 일치" });

            var pt = Acad.GetPoint("검사 목록 삽입점 지정: ");
            if (pt == null) return;

            Point3d? Pos(List<RebarDrawingReader.RebarItem> list, string mark) =>
                list?.FirstOrDefault(i => i.Mark.Equals(mark, StringComparison.OrdinalIgnoreCase))?.Center;
            double CircleR(List<RebarDrawingReader.RebarItem> list, string mark) =>
                s.ErrorCircleRadius > 0 ? s.ErrorCircleRadius : (list?.FirstOrDefault(i => i.Mark.Equals(mark, StringComparison.OrdinalIgnoreCase))?.Radius ?? s.TextHeight) * 1.6;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.ErrorLayer, 1);
                Acad.EnsureLayer(tr, "DC-철근-검사표", 7);
                foreach (var d in issues)
                {
                    var sp = Pos(sItems, d.Mark);
                    var dp = Pos(dItems, d.Mark);
                    if (sp != null) AlignDraw.Circle(tr, sp.Value, CircleR(sItems, d.Mark), s.ErrorLayer);
                    if (dp != null) AlignDraw.Circle(tr, dp.Value, CircleR(dItems, d.Mark), s.ErrorLayer);
                    if (s.LinkMismatch && d.Kind == RebarCheckIssueKind.SpecMismatch && sp != null && dp != null)
                        Acad.AddLine(tr, sp.Value, dp.Value, s.ErrorLayer);
                }
                Tables.Draw(tr, pt.Value, new[] { "철근 번호", "구조도 직경", "상세도 직경", "비고" }, rows, s.TextHeight, "DC-철근-검사표", 0);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            if (!string.IsNullOrWhiteSpace(s.CsvPath))
            {
                try
                {
                    var sb = new StringBuilder("철근 번호,구조도 직경,상세도 직경,비고\n");
                    foreach (var r in rows) sb.AppendLine(string.Join(",", r.Select(x => Convert.ToString(x, CultureInfo.InvariantCulture))));
                    File.WriteAllText(s.CsvPath, sb.ToString(), new UTF8Encoding(true));
                    Acad.Write("\n검사 목록 CSV 저장: " + s.CsvPath);
                }
                catch (System.Exception ex) { Acad.Write("\nCSV 저장 실패: " + ex.Message); }
            }
            Acad.Write($"\n철근 목록 비교 검사 완료: 오류 {issues.Count}건 (구조도 {sList.Count}, 상세도 {dList.Count}).");
            if (sItems == null || issues.Count == 0) return;

            // 오류 목록 선 연결: 한쪽만 있는 항목은 종류별로 지정 점까지 선
            var oneSided = issues.Where(i => i.Kind != RebarCheckIssueKind.SpecMismatch).GroupBy(i => i.Kind).ToList();
            if (oneSided.Count > 0 && Acad.AskYesNo("누락·상세도에만 있음·중복 항목을 지정 점으로 선 연결할까요?", false) == true)
            {
                foreach (var g in oneSided)
                {
                    var target = Acad.GetPoint($"'{KindKo(g.Key)}' {g.Count()}건을 모을 점 지정 (엔터 = 건너뜀): ");
                    if (target == null) continue;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        foreach (var d in g)
                        {
                            var p = Pos(g.Key == RebarCheckIssueKind.MissingInDetail ? sItems : dItems, d.Mark);
                            if (p != null) Acad.AddLine(tr, p.Value, target.Value, s.ErrorLayer);
                        }
                        tr.Commit();
                    }
                }
            }

            // 상세도 직경을 구조도에 맞춤
            var mism = issues.Where(i => i.Kind == RebarCheckIssueKind.SpecMismatch).ToList();
            if (mism.Count > 0 && Acad.AskYesNo($"직경 다름 {mism.Count}건 — 상세도 직경을 구조도에 맞춰 수정할까요?", false) == true)
            {
                int fixedN = 0, skipped = 0;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var d in mism)
                    {
                        var (_, sDia, _) = RebarMath.ParseSpec(d.StructSpec);
                        foreach (var di in dItems.Where(i => i.Mark.Equals(d.Mark, StringComparison.OrdinalIgnoreCase) && i.Info.HasSpec))
                        {
                            var src = di.SpecTexts.FirstOrDefault(t => !t.Id.IsNull && RebarMath.ParseDetailTexts(new[] { t.Text }, syms).DiaMm == di.Info.DiaMm);
                            if (src == null) { skipped++; continue; }
                            var o = tr.GetObject(src.Id, OpenMode.ForWrite);
                            string oldT = o is MText m0 ? m0.Contents : (o as DBText)?.TextString;
                            string newT = RebarMath.ReplaceDiameter(oldT, di.Info.Symbol, di.Info.DiaMm, sDia);
                            if (newT == oldT) { skipped++; continue; }
                            if (o is MText m) m.Contents = newT; else if (o is DBText t) t.TextString = newT;
                            fixedN++;
                        }
                    }
                    tr.Commit();
                }
                Acad.Write($"\n상세도 직경 {fixedN}곳 수정{(skipped > 0 ? $", {skipped}곳은 블록 고정 문자 등으로 수정 못 함" : "")}. 도면을 확인하세요.");
            }
        }

        // ── 5. RBMARK (철근 마킹) ──────────────────────────────

        [CommandMethod("DAONCAD", "RBMARK", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawRebarMark()
        {
            const string code = "RBMARK";
            var s = SettingsStore.Load<RbMarkSettings>(code);
            const string title = "철근 마킹";
            const string desc = "철근선 선택 마킹(두 점 사이 걸리는 철근선에 Tick + 인출선 + 마킹), 점철근 마킹(블록 점철근 → 인출선), 마킹만 삽입, 교차점·지정점 Tick 을 반복 작도합니다. 실행 중 S = 설정.";
            if (!s.NoDialog && SettingsDialog.Show(code, title, desc, s, new[] { new DialogAction("go", "철근 마킹 시작") }) == null) return;

            object oldOrtho = null;
            if (s.Ortho) { oldOrtho = Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("ORTHOMODE"); Autodesk.AutoCAD.ApplicationServices.Application.SetSystemVariable("ORTHOMODE", 1); }
            bool skip = false;
            int done = 0;
            try
            {
                while (true)
                {
                    var o = new PromptPointOptions($"\n철근 선택 시작 점 또는 [점철근(P)/마킹만(M)/교차점Tick(T)/지정점Tick(K)/{(skip ? "모두 선택(A)" : "건너뛰어 선택(J)")}/설정(S)] <현재: {(skip ? "건너뛰어" : "모두")} · {s.MarkCode} {s.RebarSpec}>: ") { AllowNone = true };
                    foreach (var k in new[] { "P", "M", "T", "K", skip ? "A" : "J", "S" }) o.Keywords.Add(k);
                    o.AppendKeywordsToMessage = false;
                    var r = Acad.Ed.GetPoint(o);
                    if (r.Status == PromptStatus.Keyword)
                    {
                        switch (r.StringResult)
                        {
                            case "S":
                                if (SettingsDialog.Show(code, title, desc, s, new[] { new DialogAction("go", "확인") }) == null) s = SettingsStore.Load<RbMarkSettings>(code);
                                break;
                            case "A": skip = false; break;
                            case "J": skip = true; break;
                            case "P": if (MarkPointRebars(s)) { done++; AfterMark(code, s); } break;
                            case "M": if (MarkOnly(s)) { done++; AfterMark(code, s); } break;
                            case "T": TickCrossings(s); break;
                            case "K": TickPoints(s); break;
                        }
                        continue;
                    }
                    if (r.Status != PromptStatus.OK) break;
                    var p1 = r.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                    var p2 = Acad.GetPoint("철근 선택 끝 점 지정: ", p1);
                    if (p2 == null) break;
                    var hits = FenceHits(s, p1, p2.Value);
                    if (skip) hits = hits.Where((_, i) => i % 2 == 0).ToList();
                    if (hits.Count == 0) { Acad.Write("\n두 점 사이에 걸리는 철근 선이 없습니다 (레이어 제한 확인)."); continue; }
                    var dirPt = Acad.GetPoint("마킹 방향점 지정: ", hits[hits.Count - 1]);
                    if (dirPt == null) break;
                    if (!AskMarkInfo(s)) break;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        string layer = PrepLayer(tr, s);
                        var leader = hits[hits.Count - 1] - hits[0];
                        double ang = leader.Length > 1e-9 ? Math.Atan2(leader.Y, leader.X) : 0;
                        foreach (var h in hits) AddTick(tr, s, h, ang, layer);
                        var pl = new List<Point2d> { new Point2d(hits[0].X, hits[0].Y) };
                        if (hits.Count > 1) pl.Add(new Point2d(hits[hits.Count - 1].X, hits[hits.Count - 1].Y));
                        pl.Add(new Point2d(dirPt.Value.X, dirPt.Value.Y));
                        Acad.AddPolyline(tr, pl, layer);
                        var from = hits.Count > 1 ? hits[hits.Count - 1] : hits[0];
                        DrawMarkSymbol(tr, s, dirPt.Value, dirPt.Value - from, layer, hits.Count);
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
                    done++;
                    AfterMark(code, s);
                }
            }
            finally
            {
                if (oldOrtho != null) Autodesk.AutoCAD.ApplicationServices.Application.SetSystemVariable("ORTHOMODE", oldOrtho);
            }
            if (done > 0) Acad.Write($"\n철근 마킹 {done}건 작도 완료.");
        }

        private static void AfterMark(string code, RbMarkSettings s)
        {
            if (s.AutoIncrement) s.MarkCode = IncrementMarkCode(s.MarkCode);
            SettingsStore.Save(code, s);
        }

        private static bool AskMarkInfo(RbMarkSettings s)
        {
            if (!s.AskDuringRun) return true;
            var m = Acad.GetString($"철근 번호 입력 <{s.MarkCode}>: ");
            if (m == null) return false;
            if (m.Trim().Length > 0) s.MarkCode = m.Trim().ToUpperInvariant();
            var d = Acad.GetString($"철근 직경 입력 (예: H16@200) <{s.RebarSpec}{(s.SpacingMm > 0 ? "@" + s.SpacingMm : "")}>: ");
            if (d == null) return false;
            if (d.Trim().Length > 0)
            {
                var parts = d.Trim().ToUpperInvariant().Split('@');
                s.RebarSpec = parts[0].Trim();
                s.SpacingMm = parts.Length > 1 && int.TryParse(parts[1].Trim(), out int sp) ? sp : 0;
            }
            return true;
        }

        private static string PrepLayer(Transaction tr, RbMarkSettings s)
        {
            Acad.UseTextStyle(tr, null);
            if (string.IsNullOrWhiteSpace(s.Layer)) return null;
            Acad.EnsureLayer(tr, s.Layer, 2);
            return s.Layer;
        }

        private static double MarkR(RbMarkSettings s) => s.CircleRadius > 0 ? s.CircleRadius : s.TextHeight * 1.4;

        /// <summary>인출선 끝(end)에 원 + 번호 + 규격 문자. dir = 인출선 진행 방향.</summary>
        private static void DrawMarkSymbol(Transaction tr, RbMarkSettings s, Point3d end, Vector3d dir, string layer, int count)
        {
            double r = MarkR(s);
            double sx = dir.X >= 0 ? 1 : -1;
            bool vertical = Math.Abs(dir.Y) > Math.Abs(dir.X) * 2;
            var center = vertical ? end + new Vector3d(0, Math.Sign(dir.Y == 0 ? 1 : dir.Y) * r, 0) : end + new Vector3d(sx * r, 0, 0);
            AlignDraw.Circle(tr, center, r, layer);
            var id = Acad.AddText(tr, center, s.TextHeight, s.MarkCode, layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
            if (tr.GetObject(id, OpenMode.ForWrite) is DBText dt)
                dt.WidthFactor = RebarMath.CalcCircleFitWidthFactor(r, (s.MarkCode ?? "").Length * s.TextHeight * 0.72);
            string spec = s.RebarSpec + (s.SpacingMm > 0 ? "@" + s.SpacingMm : "");
            var tp = center + new Vector3d(sx * (r + s.TextHeight * 0.4), 0, 0);
            Acad.AddText(tr, tp, s.TextHeight, spec, layer, 0, sx > 0 ? TextHorizontalMode.TextLeft : TextHorizontalMode.TextRight, TextVerticalMode.TextVerticalMid);
        }

        private static void AddTick(Transaction tr, RbMarkSettings s, Point3d p, double leaderAng, string layer)
        {
            double len = s.TextHeight * 0.6;
            double a = s.TickFollowLeader ? leaderAng + Math.PI / 4 : Math.PI / 4;
            var v = new Vector3d(Math.Cos(a), Math.Sin(a), 0) * (len * 0.5);
            Acad.AddLine(tr, p - v, p + v, layer);
        }

        /// <summary>p1→p2 선분과 교차하는 철근 선(레이어 제한) 교점, p1 에서 가까운 순</summary>
        private static List<Point3d> FenceHits(RbMarkSettings s, Point3d p1, Point3d p2)
        {
            var hits = new List<Point3d>();
            var fence = new Point3dCollection { p1, p2 };
            var sel = Acad.Ed.SelectFence(fence);
            if (sel.Status != PromptStatus.OK) return hits;
            var pats = (s.LayerFilter ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            using (var seg = new Line(p1, p2))
            {
                foreach (var id in sel.Value.GetObjectIds())
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is Curve c)) continue;
                    if (s.LayerFilterOn && pats.Count > 0 && !pats.Any(pt => WildMatch(c.Layer, pt))) continue;
                    var pts = new Point3dCollection();
                    c.IntersectWith(seg, Intersect.OnBothOperands, pts, IntPtr.Zero, IntPtr.Zero);
                    foreach (Point3d q in pts) hits.Add(new Point3d(q.X, q.Y, 0));
                }
            }
            return hits.GroupBy(h => (Math.Round(h.X, 6), Math.Round(h.Y, 6))).Select(g => g.First()).OrderBy(h => h.DistanceTo(p1)).ToList();
        }

        /// <summary>와일드카드(*, ?) 이름 비교 (대소문자 무시)</summary>
        private static bool WildMatch(string name, string pattern) =>
            System.Text.RegularExpressions.Regex.IsMatch(name ?? "",
                "^" + System.Text.RegularExpressions.Regex.Escape(pattern ?? "").Replace("\\*", ".*").Replace("\\?", ".") + "$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        private static bool MarkPointRebars(RbMarkSettings s)
        {
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n점 철근(블록) 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") }));
            if (r.Status != PromptStatus.OK) return false;
            var pats = (s.BlockFilter ?? "*").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            var pts = new List<Point3d>();
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                foreach (var id in r.Value.GetObjectIds())
                {
                    var br = (BlockReference)tr.GetObject(id, OpenMode.ForRead);
                    string name = br.IsDynamicBlock ? ((BlockTableRecord)tr.GetObject(br.DynamicBlockTableRecord, OpenMode.ForRead)).Name : br.Name;
                    if (s.BlockFilterOn && !pats.Any(p => WildMatch(name, p))) continue;
                    pts.Add(new Point3d(br.Position.X, br.Position.Y, 0));
                }
            if (pts.Count == 0) { Acad.Write("\n설정한 이름의 점 철근 블록이 없습니다."); return false; }
            var a = Acad.GetPoint("인출선 모음점 지정: ");
            if (a == null) return false;
            var b = Acad.GetPoint("마킹 방향점 지정: ", a.Value);
            if (b == null) return false;
            if (!AskMarkInfo(s)) return false;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                string layer = PrepLayer(tr, s);
                foreach (var p in pts) Acad.AddLine(tr, p, a.Value, layer);
                Acad.AddLine(tr, a.Value, b.Value, layer);
                DrawMarkSymbol(tr, s, b.Value, b.Value - a.Value, layer, pts.Count);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            return true;
        }

        private static bool MarkOnly(RbMarkSettings s)
        {
            var p1 = Acad.GetPoint("철근 지시점 지정: ");
            if (p1 == null) return false;
            var p2 = Acad.GetPoint("마킹 위치 지정 (엔터 = 지시점에 마킹만): ", p1.Value);
            if (!AskMarkInfo(s)) return false;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                string layer = PrepLayer(tr, s);
                if (p2 != null && p2.Value.DistanceTo(p1.Value) > 1e-9)
                {
                    Acad.AddLine(tr, p1.Value, p2.Value, layer);
                    DrawMarkSymbol(tr, s, p2.Value, p2.Value - p1.Value, layer, 1);
                }
                else DrawMarkSymbol(tr, s, p1.Value - new Vector3d(MarkR(s), 0, 0), Vector3d.XAxis, layer, 1);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            return true;
        }

        private static void TickCrossings(RbMarkSettings s)
        {
            var p1 = Acad.GetPoint("인출선(또는 교차 확인선) 시작 점: ");
            if (p1 == null) return;
            var p2 = Acad.GetPoint("끝 점: ", p1.Value);
            if (p2 == null) return;
            var hits = FenceHits(s, p1.Value, p2.Value);
            var v = p2.Value - p1.Value;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                string layer = PrepLayer(tr, s);
                foreach (var h in hits) AddTick(tr, s, h, Math.Atan2(v.Y, v.X), layer);
                tr.Commit();
            }
            Acad.Write($"\n교차점 Tick {hits.Count}개 삽입.");
        }

        private static void TickPoints(RbMarkSettings s)
        {
            int n = 0;
            while (true)
            {
                var p = Acad.GetPoint("Tick 넣을 점 지정 (엔터 = 끝): ");
                if (p == null) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    AddTick(tr, s, p.Value, 0, PrepLayer(tr, s));
                    tr.Commit();
                }
                n++;
            }
            if (n > 0) Acad.Write($"\n지정점 Tick {n}개 삽입.");
        }

        private static string IncrementMarkCode(string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return "A1";
            var m = System.Text.RegularExpressions.Regex.Match(code.Trim(), @"^([A-Za-z가-힣\-]+)(\d+)$");
            if (!m.Success) return code + "1";
            int n = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) + 1;
            return m.Groups[1].Value + n.ToString(CultureInfo.InvariantCulture);
        }

        // ── 6. RBAVG (철근 평균 길이 산출) ────────────────────

        [CommandMethod("DAONCAD", "RBAVG", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void CalcAverageRebarLength()
        {
            const string code = "RBAVG";
            var s = SettingsStore.Load<RbAvgSettings>(code);
            if (SettingsDialog.Show(code, "철근 평균 길이 산출",
                    "선택한 철근 객체(선·폴리선·호 등)의 평균·최소·최대 길이와 산출식을 계산하고, 객체마다 길이를 쓸 수 있습니다. 선택 없이 엔터면 최소·최대 길이와 간격으로 가변 철근을 직접 계산합니다.", s,
                    new[] { new DialogAction("go", "객체 선택 → 평균 길이") }) == null) return;

            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n길이를 산출할 철근 객체 선택 (엔터 = 직접 계산): " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE,ARC,SPLINE") }));
            bool asc = s.Order == RbAvgOrder.Asc;
            var lens = new List<double>();
            var objs = new List<(ObjectId id, double len)>();
            double scale;
            if (r.Status == PromptStatus.OK)
            {
                scale = s.Scale <= 0 ? 1 : s.Scale;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    foreach (var id in r.Value.GetObjectIds())
                        if (tr.GetObject(id, OpenMode.ForRead) is Curve c)
                        {
                            double l = c.GetDistanceAtParameter(c.EndParam);
                            if (l > 1e-9) { lens.Add(l); objs.Add((id, l)); }
                        }
            }
            else
            {
                scale = 1; // 직접 계산 값은 mm
                int nBars = Math.Max(2, (int)Math.Floor(Math.Max(1.0, s.SpanLength) / Math.Max(1.0, s.Spacing)) + 1);
                for (int i = 0; i < nBars; i++) lens.Add(s.MinLength + (s.MaxLength - s.MinLength) * i / (nBars - 1));
            }
            if (lens.Count == 0) { Acad.Write("\n길이를 산출할 객체가 없습니다."); return; }

            var avg = RebarMath.ComputeAverageLengths(lens, scale, asc, Math.Max(0, s.Decimals));
            string f = "F" + Math.Max(0, s.Decimals);
            string label = $"평균 L={avg.AvgM.ToString(f, CultureInfo.InvariantCulture)}m (최소 {avg.MinM.ToString(f, CultureInfo.InvariantCulture)} ~ 최대 {avg.MaxM.ToString(f, CultureInfo.InvariantCulture)}, N={avg.Count})";
            Acad.Write($"\n{label}\n산출식: {avg.FormulaText}");

            var pt = Acad.GetPoint("결과 표기 위치 지정 (엔터 = 명령창 결과만): ");
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 3);
                if (pt != null)
                {
                    Acad.AddText(tr, pt.Value, s.TextHeight, label, s.Layer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);
                    if (s.WriteFormula)
                    {
                        var mt = new MText { Location = pt.Value - new Vector3d(0, s.TextHeight * 0.6, 0), TextHeight = s.TextHeight * 0.85,
                            Width = Math.Max(s.TextHeight * 60, 1), Contents = "산출식: " + avg.FormulaText, Attachment = AttachmentPoint.TopLeft };
                        Acad.Add(tr, mt, s.Layer);
                    }
                }
                if (s.WriteOnObjects)
                {
                    double u = 1000.0 / scale;
                    foreach (var (id, len) in objs)
                    {
                        var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
                        var mid = c.GetPointAtDist(len * 0.5);
                        var d1 = c.GetFirstDerivative(c.GetParameterAtDistance(len * 0.5));
                        double ang = AlignDraw.Readable(Math.Atan2(d1.Y, d1.X));
                        Acad.AddText(tr, mid, s.TextHeight, (len / u).ToString(f, CultureInfo.InvariantCulture), s.Layer, ang,
                            TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── 7. RBLEN (철근 상세도 길이 계산) ───────────────────

        [CommandMethod("DAONCAD", "RBLEN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void CalcRebarDetailLength()
        {
            const string code = "RBLEN";
            var s = SettingsStore.Load<RbLenSettings>(code);
            const string title = "철근 상세도 길이 계산";
            const string desc = "가공 형상이 같은 철근 상세들을 선택하면 제원(a, b, c …)을 읽고 제원별 개수를 물어 1본 길이를 계산합니다. L= 문자가 있으면 값을 고치고, 없으면 새로 씁니다. 이음장은 j=480, 550x2 형식. 선택 없이 엔터면 치수 문자 합산.";
            if (SettingsDialog.Show(code, title, desc, s, new[] { new DialogAction("go", "상세 선택 → 길이 계산") }) == null) return;

            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n길이를 계산할 철근 상세 선택 (같은 형상만, 엔터 = 직접 계산): " });
            if (r.Status != PromptStatus.OK) { ManualLength(s); return; }

            var syms = RebarDrawingReader.SymbolsOf(s.Symbols);
            List<RebarDrawingReader.RebarItem> items; List<Point3d> bad;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                items = RebarDrawingReader.Read(tr, r.Value.GetObjectIds(), ReadOpt(0, 0, s.SearchHeight, syms), out bad);
                tr.Commit();
            }
            items = items.Where(i => i.Info.Dims.Count > 0).ToList();
            if (items.Count == 0) { Acad.Write("\n제원(a=, b= …)을 찾지 못했습니다. 원·문자를 함께 선택했는지, 제원 검색 범위를 확인하세요."); return; }

            var excl = new HashSet<string>(s.ExcludeKeys.Split(',').Select(x => x.Trim()), StringComparer.OrdinalIgnoreCase);
            var laps = new HashSet<string>(s.LapKeys.Split(',').Select(x => x.Trim()), StringComparer.OrdinalIgnoreCase);
            var keys = items.SelectMany(i => i.Info.Dims.Keys).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(k => !excl.Contains(k) && !laps.Contains(k)).OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var k in keys)
            {
                var v = Acad.GetDouble($"{k} 길이 개수 입력 <1>: ", 1, false);
                if (v == null) return;
                counts[k] = (int)Math.Round(v.Value);
            }

            int written = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                foreach (var it in items)
                {
                    var (mm, formula) = RebarMath.DetailLengthFromDims(it.Info.Dims, counts, s.ExcludeKeys, s.LapKeys);
                    if (s.RoundSecond) mm = Math.Round(mm / 10.0, 0, MidpointRounding.AwayFromZero) * 10.0;
                    string val = s.UseComma ? mm.ToString("#,##0", CultureInfo.InvariantCulture) : mm.ToString("0", CultureInfo.InvariantCulture);
                    string lText = (s.Prefix ?? "L=") + val;
                    var lt = it.SpecTexts.FirstOrDefault(t => !t.Id.IsNull && System.Text.RegularExpressions.Regex.IsMatch(t.Text, @"\bL\s*=", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
                    Entity changed;
                    if (lt != null)
                    {
                        var o = tr.GetObject(lt.Id, OpenMode.ForWrite);
                        string Repl(string src) => System.Text.RegularExpressions.Regex.Replace(src, @"\bL\s*=\s*[\d,\.]+(?:\s*~\s*[\d,\.]+)?", lText,
                            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                        if (o is MText m) m.Contents = Repl(m.Contents);
                        else if (o is DBText t) t.TextString = Repl(t.TextString);
                        changed = o as Entity;
                    }
                    else
                    {
                        Acad.EnsureLayer(tr, s.Layer, 2);
                        var p = new Point3d(it.Center.X + it.Radius * 1.6, it.Center.Y + it.Radius * 0.3, 0);
                        var id = Acad.AddText(tr, p, s.TextHeight, lText, s.Layer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);
                        changed = tr.GetObject(id, OpenMode.ForWrite) as Entity;
                    }
                    if (s.ChangeColor && changed != null) changed.ColorIndex = s.ColorAci;
                    Acad.Write($"\n {it.Mark}: {formula} → {lText}");
                    written++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n철근 상세 {written}개 길이 계산 완료.");
        }

        private static void ManualLength(RbLenSettings s)
        {
            var texts = (s.SegmentTexts ?? "").Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            var (totalMm, _, _) = RebarMath.CalculateDetailTextsLength(texts, s.ExcludeKeys, s.LapKeys);
            double total = Math.Max(0, totalMm - s.Bend90Count * 2.0 * s.DiameterMm + s.Hook180Count * 4.0 * s.DiameterMm);
            if (s.RoundSecond) total = Math.Round(total / 10.0, 0, MidpointRounding.AwayFromZero) * 10.0;
            string outText = s.Prefix + (s.UseComma ? total.ToString("#,##0", CultureInfo.InvariantCulture) : total.ToString("0", CultureInfo.InvariantCulture));
            var pt = Acad.GetPoint($"{outText} 표기 위치 지정 (엔터 = 명령창 결과만): ");
            if (pt != null)
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.UseTextStyle(tr, null);
                    Acad.EnsureLayer(tr, s.Layer, 2);
                    Acad.AddText(tr, pt.Value, s.TextHeight, outText, s.Layer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            Acad.Write($"\n철근 길이 직접 계산: {outText}");
        }

        // ── 8. RBCIRTXT (원 안의 문자폭 맞춤) ─────────────────

        [CommandMethod("DAONCAD", "RBCIRTXT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void FitTextInCircle()
        {
            const string code = "RBCIRTXT";
            var s = SettingsStore.Load<RbCirTxtSettings>(code);
            if (SettingsDialog.Show(code, "원 안의 문자폭 맞춤",
                    "철근 상세 원(또는 철근 상세 블록 안 원) 안의 문자가 원 지름보다 작도록 폭비율을 조정합니다. 검색 제외 원 지름으로 다른 원은 건너뛰고, 블록 속성 문자도 조정합니다.", s,
                    new[] { new DialogAction("go", "원·블록 선택 → 문자폭 맞춤") }) == null) return;

            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n철근 상세 원(문자 포함) 또는 철근 상세 블록 선택: " });
            if (r.Status != PromptStatus.OK) return;
            var tags = new HashSet<string>((s.AttributeTags ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);

            int fitted = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var circles = new List<(Point3d c, double r)>();
                var texts = new List<DBText>();   // DBText 와 AttributeReference
                foreach (var id in r.Value.GetObjectIds())
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead);
                    if (ent is Circle c) circles.Add((c.Center, c.Radius));
                    else if (ent is DBText t && !(t is AttributeDefinition)) texts.Add(t);
                    else if (ent is BlockReference br && s.IncludeBlocks)
                    {
                        var parts = new DBObjectCollection();
                        try { br.Explode(parts); } catch { }
                        foreach (DBObject o in parts)
                        {
                            if (o is Circle bc) circles.Add((bc.Center, bc.Radius));
                            o.Dispose();
                        }
                        foreach (ObjectId aid in br.AttributeCollection)
                            if (tr.GetObject(aid, OpenMode.ForRead) is AttributeReference ar && (tags.Count == 0 || tags.Contains(ar.Tag)))
                                texts.Add(ar);
                    }
                }
                circles = circles.Where(c => (s.MinCircleDia <= 0 || c.r * 2 >= s.MinCircleDia) && (s.MaxCircleDia <= 0 || c.r * 2 <= s.MaxCircleDia)).ToList();

                foreach (var t in texts)
                {
                    if (string.IsNullOrWhiteSpace(t.TextString)) continue;
                    var tc = TextMid(t);
                    var hit = circles.Where(c => c.c.DistanceTo(tc) <= c.r * 1.05).OrderBy(c => c.c.DistanceTo(tc)).ToList();
                    if (hit.Count == 0) continue;
                    var (cc, cr) = hit[0];
                    var w = (DBText)tr.GetObject(t.ObjectId, OpenMode.ForWrite);
                    double at1 = TextWidthAt1(w);
                    double wf = RebarMath.CalcCircleFitWidthFactor(cr, at1, s.FillRatio, s.ResetSmallToOne, w.WidthFactor);
                    if (Math.Abs(wf - w.WidthFactor) > 1e-6) w.WidthFactor = wf;
                    if (s.CenterAlign)
                    {
                        w.HorizontalMode = TextHorizontalMode.TextCenter;
                        w.VerticalMode = TextVerticalMode.TextVerticalMid;
                        w.AlignmentPoint = cc;
                        if (w is AttributeReference ar2) ar2.AdjustAlignment(Acad.Db);
                    }
                    fitted++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n원 안의 문자폭 맞춤 완료: {fitted}개 문자 조정.");
        }

        private static Point3d TextMid(DBText t)
        {
            try
            {
                var ex = t.GeometricExtents;
                return new Point3d((ex.MinPoint.X + ex.MaxPoint.X) * 0.5, (ex.MinPoint.Y + ex.MaxPoint.Y) * 0.5, 0);
            }
            catch { return t.Position; }
        }

        /// <summary>폭비율 1일 때 문자 가로 길이 (회전 없으면 실제 외곽, 회전 있으면 글자 수 추정)</summary>
        private static double TextWidthAt1(DBText t)
        {
            double wf = t.WidthFactor <= 0 ? 1 : t.WidthFactor;
            if (Math.Abs(Math.Sin(t.Rotation)) < 1e-3)
                try
                {
                    var ex = t.GeometricExtents;
                    double w = ex.MaxPoint.X - ex.MinPoint.X;
                    if (w > 1e-9) return w / wf;
                }
                catch { }
            return Math.Max(0.1, (t.TextString ?? "").Length * t.Height * 0.72);
        }
    }
}

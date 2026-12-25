using DaonCad.Core;

namespace DaonCad.Civil.Survey
{
    public enum CoordSource
    {
        [Label("엑셀 화면")] Excel,
        [Label("텍스트 파일 (CSV·TXT)")] File,
    }

    public enum LineKind
    {
        [Label("폴리선")] Polyline,
        [Label("3D 폴리선")] Polyline3d,
    }

    public enum ConnectField
    {
        [Label("문자")] Text,
        [Label("문자2")] Text2,
    }

    public enum TextAlign
    {
        [Label("왼쪽")] Left,
        [Label("가운데")] Center,
        [Label("오른쪽")] Right,
    }

    public enum VertexKind
    {
        [Label("점 (Point)")] Point,
        [Label("원")] Circle,
        [Label("블록")] Block,
    }

    /// <summary>
    /// SVI 좌표 불러오기 설정.
    /// 왼쪽 칸: 가져올 위치, 가져올 대상, 점 줄이기, 범위 / 오른쪽 칸: 표기 항목 + 탭(연결선, 문자, 문자2, Z값, 정점, 심볼)
    /// </summary>
    public sealed class CoordImportSettings : PointFilterSettings
    {
        private const string HasText = "Layout=NXY|NXYZ|NXYZT|Auto|NCodeXYZ";
        private const string HasZ = "Layout=XYZ|NXYZ|NXYZT|Auto|NCodeXYZ";

        // ── 왼쪽: 가져올 위치 ────────────────────────────────
        [Setting("가져올 위치", "좌표 가져올 위치", Order = -20, Radio = true)]
        public CoordSource Source { get; set; } = CoordSource.File;

        [Setting("엑셀 셀 지정 후 엑셀 최소화", "좌표 가져올 위치", Order = -20, EnableIf = "Source=Excel",
            Tip = "셀 선택 후 캐드로 자동 전환되지 않을 때. 듀얼 모니터면 해제해도 된다.")]
        public bool MinimizeExcel { get; set; } = true;

        [Setting("좌표 구분", "좌표 가져올 위치", Order = -20, EnableIf = "Source=File")]
        public Delimiter Delimiter { get; set; } = Delimiter.Auto;

        [Setting("구분 문자 (사용자 지정)", "좌표 가져올 위치", Order = -20, EnableIf = "Source=File,Delimiter=Custom")]
        public string CustomDelimiter { get; set; } = "/";

        // ── 왼쪽: 가져올 대상 ────────────────────────────────
        [Setting("열 구성", "가져올 대상", Order = -10, Radio = true)]
        public ColumnLayout Layout { get; set; } = ColumnLayout.Auto;

        [Setting("X, Y 좌표 바꿔서 가져오기 (토목 좌표 X=북)", "가져올 대상", Order = -10)]
        public bool SwapXY { get; set; }

        [Setting("문자를 현재 뷰에 맞춰 회전", "가져올 대상", Order = -10)]
        public bool RotateTextToView { get; set; }

        [Setting("코드별 심볼 블록 넣기 사용 (마지막 열에 코드)", "가져올 대상", Order = -10)]
        public bool UseSymbols { get; set; }

        // ── 오른쪽: 표기 항목 ───────────────────────────────
        [Setting("연결선", "확장 표기할 항목", Column = 1)]
        public bool DrawLine { get; set; }

        [Setting("문자", "확장 표기할 항목", Column = 1, EnableIf = HasText)]
        public bool DrawText { get; set; } = true;

        [Setting("문자2", "확장 표기할 항목", Column = 1, EnableIf = "Layout=NXYZT|Auto")]
        public bool DrawText2 { get; set; }

        [Setting("Z값 문자", "확장 표기할 항목", Column = 1, EnableIf = HasZ)]
        public bool DrawZ { get; set; } = true;

        [Setting("정점 (점·원·블록)", "확장 표기할 항목", Column = 1)]
        public bool DrawVertex { get; set; } = true;

        [Setting("문자 글꼴 (문자 스타일)", "확장 표기할 항목", Column = 1, Pick = PickKind.TextStyle, Tip = "비우면 현재 문자 스타일")]
        public string TextStyle { get; set; } = "";

        [Setting("가져온 뒤 그 범위로 화면 맞추기", "확장 표기할 항목", Column = 1)]
        public bool ZoomAfter { get; set; } = true;

        // ── 탭: 연결선 ──────────────────────────────────────
        [Setting("레이어", "연결선", Column = 1, Tab = "연결선", EnableIf = "DrawLine")]
        public string LineLayer { get; set; } = "DC-측량-연결선";

        [Setting("색상 (ACI, 256=ByLayer)", "연결선", Column = 1, Tab = "연결선", EnableIf = "DrawLine")]
        public int LineColor { get; set; } = 256;

        [Setting("선 종류", "연결선", Column = 1, Tab = "연결선", Radio = true, EnableIf = "DrawLine",
            Tip = "Z값이 있을 때 종·횡단 추출하려면 3D 폴리선")]
        public LineKind LineKind { get; set; } = LineKind.Polyline3d;

        [Setting("두 점씩 각각 연결선 그리기", "연결선", Column = 1, Tab = "연결선", EnableIf = "DrawLine,!ConnectByCode")]
        public bool PairLines { get; set; }

        [Setting("문자(현황 코드)별로 연결선 그리기", "연결선", Column = 1, Tab = "연결선", EnableIf = "DrawLine," + HasText,
            Tip = "같은 코드끼리 순서대로 잇는다. 코드가 빈 점은 잇지 않는다.")]
        public bool ConnectByCode { get; set; }

        [Setting("연결할 코드 열", "연결선", Column = 1, Tab = "연결선", EnableIf = "DrawLine,ConnectByCode,Layout=NXYZT|Auto")]
        public ConnectField ConnectField { get; set; } = ConnectField.Text;

        [Setting("한 점에 두 선 연결 구분 문자", "연결선", Column = 1, Tab = "연결선", EnableIf = "DrawLine,ConnectByCode", Tip = "예: aa+bb")]
        public string CodeSeparator { get; set; } = "+";

        [Setting("지정 거리 이내만 연결", "연결선", Column = 1, Tab = "연결선", EnableIf = "DrawLine,ConnectByCode")]
        public bool UseMaxDistance { get; set; }

        [Setting("연결 최대 거리 (m)", "연결선", Column = 1, Tab = "연결선", EnableIf = "DrawLine,ConnectByCode,UseMaxDistance")]
        public double MaxDistance { get; set; } = 50;

        [Setting("연결선 닫기·자르기 코드 사용", "연결선", Column = 1, Tab = "연결선", EnableIf = "DrawLine,ConnectByCode")]
        public bool UseCloseTrim { get; set; }

        [Setting("닫기 코드", "연결선", Column = 1, Tab = "연결선", EnableIf = "DrawLine,ConnectByCode,UseCloseTrim")]
        public string CloseCode { get; set; } = "CL";

        [Setting("자르기 코드", "연결선", Column = 1, Tab = "연결선", EnableIf = "DrawLine,ConnectByCode,UseCloseTrim")]
        public string TrimCode { get; set; } = "TR";

        // ── 탭: 문자 ────────────────────────────────────────
        [Setting("레이어", "문자", Column = 1, Tab = "문자", EnableIf = "DrawText")]
        public string TextLayer { get; set; } = "DC-측량-문자";

        [Setting("색상 (ACI, 256=ByLayer)", "문자", Column = 1, Tab = "문자", EnableIf = "DrawText")]
        public int TextColor { get; set; } = 256;

        [Setting("높이", "문자", Column = 1, Tab = "문자", EnableIf = "DrawText")]
        public double TextHeight { get; set; } = 0.5;

        [Setting("정렬", "문자", Column = 1, Tab = "문자", EnableIf = "DrawText")]
        public TextAlign TextAlign { get; set; } = TextAlign.Left;

        [Setting("X Offset", "문자", Column = 1, Tab = "문자", EnableIf = "DrawText")]
        public double TextOffsetX { get; set; } = 0.3;

        [Setting("Y Offset", "문자", Column = 1, Tab = "문자", EnableIf = "DrawText")]
        public double TextOffsetY { get; set; } = 0.3;

        [Setting("Z값 있는 경우 Z값 넣기", "문자", Column = 1, Tab = "문자", EnableIf = "DrawText")]
        public bool TextAtZ { get; set; }

        // ── 탭: 문자2 ───────────────────────────────────────
        [Setting("레이어", "문자2", Column = 1, Tab = "문자2", EnableIf = "DrawText2")]
        public string Text2Layer { get; set; } = "DC-측량-문자2";

        [Setting("색상 (ACI, 256=ByLayer)", "문자2", Column = 1, Tab = "문자2", EnableIf = "DrawText2")]
        public int Text2Color { get; set; } = 256;

        [Setting("높이", "문자2", Column = 1, Tab = "문자2", EnableIf = "DrawText2")]
        public double Text2Height { get; set; } = 0.5;

        [Setting("정렬", "문자2", Column = 1, Tab = "문자2", EnableIf = "DrawText2")]
        public TextAlign Text2Align { get; set; } = TextAlign.Right;

        [Setting("X Offset", "문자2", Column = 1, Tab = "문자2", EnableIf = "DrawText2")]
        public double Text2OffsetX { get; set; } = -0.3;

        [Setting("Y Offset", "문자2", Column = 1, Tab = "문자2", EnableIf = "DrawText2")]
        public double Text2OffsetY { get; set; } = 0.3;

        [Setting("Z값 있는 경우 Z값 넣기", "문자2", Column = 1, Tab = "문자2", EnableIf = "DrawText2")]
        public bool Text2AtZ { get; set; }

        // ── 탭: Z값 ─────────────────────────────────────────
        [Setting("레이어", "Z값", Column = 1, Tab = "Z값", EnableIf = "DrawZ")]
        public string ZLayer { get; set; } = "DC-측량-표고";

        [Setting("색상 (ACI, 256=ByLayer)", "Z값", Column = 1, Tab = "Z값", EnableIf = "DrawZ")]
        public int ZColor { get; set; } = 256;

        [Setting("높이", "Z값", Column = 1, Tab = "Z값", EnableIf = "DrawZ")]
        public double ZHeight { get; set; } = 0.5;

        [Setting("정렬", "Z값", Column = 1, Tab = "Z값", EnableIf = "DrawZ")]
        public TextAlign ZAlign { get; set; } = TextAlign.Left;

        [Setting("소수 자리", "Z값", Column = 1, Tab = "Z값", EnableIf = "DrawZ")]
        public int ZDecimals { get; set; } = 2;

        [Setting("머리말", "Z값", Column = 1, Tab = "Z값", EnableIf = "DrawZ", Tip = "예: EL=")]
        public string ZPrefix { get; set; } = "";

        [Setting("X Offset", "Z값", Column = 1, Tab = "Z값", EnableIf = "DrawZ")]
        public double ZOffsetX { get; set; } = 0.3;

        [Setting("Y Offset", "Z값", Column = 1, Tab = "Z값", EnableIf = "DrawZ")]
        public double ZOffsetY { get; set; } = -0.8;

        [Setting("Z값 있는 경우 Z값 넣기", "Z값", Column = 1, Tab = "Z값", EnableIf = "DrawZ")]
        public bool ZTextAtZ { get; set; }

        // ── 탭: 정점 ────────────────────────────────────────
        [Setting("삽입할 객체", "정점", Column = 1, Tab = "정점", Radio = true, EnableIf = "DrawVertex")]
        public VertexKind VertexKind { get; set; } = VertexKind.Point;

        [Setting("레이어", "정점", Column = 1, Tab = "정점", EnableIf = "DrawVertex")]
        public string VertexLayer { get; set; } = "DC-측량-점";

        [Setting("색상 (ACI, 256=ByLayer)", "정점", Column = 1, Tab = "정점", EnableIf = "DrawVertex")]
        public int VertexColor { get; set; } = 256;

        [Setting("원 반지름", "정점", Column = 1, Tab = "정점", EnableIf = "DrawVertex,VertexKind=Circle")]
        public double CircleRadius { get; set; } = 0.2;

        [Setting("블록 이름", "정점", Column = 1, Tab = "정점", EnableIf = "DrawVertex,VertexKind=Block", Tip = "현재 도면에 있는 블록")]
        public string VertexBlock { get; set; } = "";

        [Setting("블록 축척", "정점", Column = 1, Tab = "정점", EnableIf = "DrawVertex,VertexKind=Block")]
        public double VertexBlockScale { get; set; } = 1;

        [Setting("점 모양 보이게 설정 (PDMODE)", "정점", Column = 1, Tab = "정점", EnableIf = "DrawVertex,VertexKind=Point")]
        public bool PointStyle { get; set; } = true;

        [Setting("Z값 있는 경우 Z값 넣기", "정점", Column = 1, Tab = "정점", EnableIf = "DrawVertex")]
        public bool VertexAtZ { get; set; } = true;

        // ── 탭: 심볼 ────────────────────────────────────────
        [Setting("심볼 블록이 각각 개별 파일로 있음", "심볼", Column = 1, Tab = "심볼", EnableIf = "UseSymbols",
            Tip = "체크: 폴더 안 '블록이름.dwg' 파일들 / 해제: 블록이 모여 있는 도면 하나")]
        public bool SymbolsAreFiles { get; set; }

        [Setting("블록 경로 (폴더 또는 dwg)", "심볼", Column = 1, Tab = "심볼", EnableIf = "UseSymbols")]
        public string SymbolPath { get; set; } = "";

        [Setting("코드=블록 목록", "심볼", Column = 1, Tab = "심볼", EnableIf = "UseSymbols", Tip = "예: t=C0236241; mh=맨홀;  [엑셀에서 심볼 목록 등록] 버튼으로 엑셀의 코드·블록 이름 두 열을 가져올 수 있다. 코드와 블록 이름이 같으면 비워도 됨")]
        public string SymbolMap { get; set; } = "";

        [Setting("한 점 여러 심볼 구분 문자", "심볼", Column = 1, Tab = "심볼", EnableIf = "UseSymbols")]
        public string SymbolSeparator { get; set; } = "+";

        [Setting("레이어", "심볼", Column = 1, Tab = "심볼", EnableIf = "UseSymbols,!SymbolUseBlockLayer")]
        public string SymbolLayer { get; set; } = "DC-측량-심볼";

        [Setting("축척", "심볼", Column = 1, Tab = "심볼", EnableIf = "UseSymbols")]
        public double SymbolScale { get; set; } = 1;

        [Setting("블록 도면 안 블록의 레이어로 삽입", "심볼", Column = 1, Tab = "심볼", EnableIf = "UseSymbols,!SymbolsAreFiles")]
        public bool SymbolUseBlockLayer { get; set; }

        [Setting("심볼 좌표는 연결선 그리지 않음", "심볼", Column = 1, Tab = "심볼", EnableIf = "UseSymbols,DrawLine")]
        public bool SymbolNoConnect { get; set; } = true;
    }
}

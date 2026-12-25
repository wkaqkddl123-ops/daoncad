using System.Collections.Generic;

namespace DaonCad.UI
{
    /// <summary>
    /// 리본 그룹 그림 아이콘 (다온CAD가 직접 그린 선 그림, 24×24 좌표의 WPF 경로 문법).
    /// 그룹 이름 → 그림. 없으면 IconFactory가 예전처럼 글자 아이콘을 그린다.
    /// </summary>
    public static class RibbonGlyphs
    {
        private static readonly Dictionary<string, string> Paths = new Dictionary<string, string>
        {
            ["import"] = "M12 3 V14 M7 9 L12 14 L17 9 M4 16 V20 H20 V16",
            ["tin"] = "M3 19 L9 6 L15 19 Z M9 6 L21 9 L15 19 M3 19 H15",
            ["map"] = "M3 6 L9 4 L15 6 L21 4 V18 L15 20 L9 18 L3 20 Z M9 4 V18 M15 6 V20",
            ["profile"] = "M3 20 H21 M3 4 V20 M3 16 L8 10 L13 13 L21 6",
            ["cross"] = "M3 18 H21 M5 18 L9 10 H15 L19 18 M12 6 V10",
            ["earth"] = "M3 19 L9 9 L13 13 L16 10 L21 19 Z M7 19 L10 15 M11 19 L13 16",
            ["route"] = "M4 20 C4 10 20 14 20 4 M5 12 L8 13 M16 11 L19 12",
            ["slope"] = "M3 19 H8 L16 7 H21 M10 16 H13 M12 13 H15",
            ["el"] = "M4 18 H20 M8 11 L12 17 L16 11 Z M12 4 V8",
            ["pencil"] = "M4 20 L5 15 L16 4 L20 8 L9 19 Z M14 6 L18 10",
            ["bridge"] = "M2 10 H22 M5 10 V19 M19 10 V19 M2 19 H22 M5 10 Q12 3 19 10",
            ["parcel"] = "M4 6 L18 4 L20 18 L6 20 Z M10 10 H14 V14 H10 Z",
            ["dots"] = "M5 11 H7 V13 H5 Z M11 11 H13 V13 H11 Z M17 11 H19 V13 H17 Z",
            ["linetype"] = "M3 8 H8 M11 8 H16 M19 8 H21 M3 16 H21",
            ["pin"] = "M12 21 L7 13.5 A6 6 0 1 1 17 13.5 Z M10 9 A2 2 0 1 0 14 9 A2 2 0 1 0 10 9",
            ["frame"] = "M3 4 H21 V20 H3 Z M3 15 H21 M13 15 V20",
            ["layers"] = "M12 4 L21 9 L12 14 L3 9 Z M3 13 L12 18 L21 13",
            ["layers3"] = "M12 3 L21 7.5 L12 12 L3 7.5 Z M3 12 L12 16.5 L21 12 M3 16.5 L12 21 L21 16.5",
            ["viewport"] = "M3 4 H21 V20 H3 Z M7 8 H17 V16 H7 Z",
            ["table"] = "M3 4 H21 V20 H3 Z M3 9 H21 M3 14.5 H21 M9 4 V20 M15 4 V20",
            ["calc"] = "M5 3 H19 V21 H5 Z M8 6 H16 V9 H8 Z M8 13 H10 M14 13 H16 M8 17 H10 M14 17 H16",
            ["write"] = "M4 5 H20 M12 5 V20 M8 20 H16",
            ["copy"] = "M8 8 H20 V20 H8 Z M4 16 V4 H16",
            ["incdec"] = "M7 4 V20 M3 8 L7 4 L11 8 M17 4 V20 M13 16 L17 20 L21 16",
            ["align"] = "M4 5 H20 M4 10 H14 M4 15 H20 M4 20 H12",
            ["find"] = "M4 10 A6 6 0 1 0 16 10 A6 6 0 1 0 4 10 M14.5 14.5 L20 20",
            ["style"] = "M5 20 L11 4 H13 L19 20 M8 14 H16",
            ["tag"] = "M3 12 L11 4 H20 V13 L12 21 Z M15 8 H16 V9 H15 Z",
            ["edit"] = "M4 21 H20 M6 17 L15 8 L18 11 L9 20 H6 Z M13 10 L16 13",
            ["convert"] = "M4 8 H18 M14 4 L18 8 L14 12 M20 16 H6 M10 12 L6 16 L10 20",
            ["dim"] = "M3 7 V17 M21 7 V17 M3 12 H21 M3 12 L6 10 M3 12 L6 14 M21 12 L18 10 M21 12 L18 14",
            ["dimedit"] = "M3 4 V10 M21 4 V10 M3 7 H21 M7 21 L8 17 L16 9 L19 12 L11 20 Z",
            ["dimstyle"] = "M3 15 V21 M21 15 V21 M3 18 H21 M7 4 H17 V11 H7 Z M7 7.5 H17",
            ["dimtext"] = "M3 17 H21 M3 14 V20 M21 14 V20 M8 4 H16 M12 4 V11",
            ["block"] = "M12 3 L20 7.5 V16.5 L12 21 L4 16.5 V7.5 Z M4 7.5 L12 12 L20 7.5 M12 12 V21",
            ["blockfind"] = "M10 3 L16 6 V12 L10 15 L4 12 V6 Z M15 15 L20 20 M4 6 L10 9 L16 6",
            ["explode"] = "M12 3 V8 M12 16 V21 M3 12 H8 M16 12 H21 M6 6 L9 9 M18 6 L15 9 M6 18 L9 15 M18 18 L15 15",
            ["swap"] = "M3 4 H10 V11 H3 Z M14 13 H21 V20 H14 Z M14 7 H19 L17 5 M10 17 H5 L7 19",
            ["blockedit"] = "M10 3 L16 6 V12 L10 15 L4 12 V6 Z M13 21 L14 17 L20 11 L22 13 L16 19 Z",
            ["boundary"] = "M3 3 H21 V21 H3 Z M8 8 H16 V16 H8 Z",
            ["link"] = "M10 14 L14 10 M8 12 L5 15 L9 19 L12 16 M16 12 L19 9 L15 5 L12 8",
            ["break"] = "M3 12 H9 M15 12 H21 M9 7 V17 M15 7 V17",
            ["alignobj"] = "M4 3 V21 M8 6 H18 V10 H8 Z M8 14 H14 V18 H8 Z",
            ["rotate"] = "M19 12 A7 7 0 1 1 16 6.3 M16 2 V6.5 H20.5",
            ["line"] = "M4 20 L20 4 M3 19 H5 V21 H3 Z M19 3 H21 V5 H19 Z",
            ["shape"] = "M3 3 H12 V12 H3 Z M14 17 A4 4 0 1 0 22 17 A4 4 0 1 0 14 17",
            ["send"] = "M3 11 L21 4 L14 21 L11 13 Z M11 13 L21 4",
            ["scale"] = "M4 14 H10 V20 H4 Z M4 10 V4 H20 V20 H14 M12 12 L18 6 M14 6 H18 V10",
            ["eye"] = "M2 12 C6 5 18 5 22 12 C18 19 6 19 2 12 Z M9 12 A3 3 0 1 0 15 12 A3 3 0 1 0 9 12",
            ["eyeoff"] = "M2 12 C6 5 18 5 22 12 C18 19 6 19 2 12 Z M4 4 L20 20",
            ["palette"] = "M12 3 A9 9 0 1 0 12 21 C14 21 14 18 16 17 C19 16 21 15 21 12 A9 9 0 0 0 12 3 Z M7 11 H9 M11 7 H13 M15 10 H17",
            ["offset"] = "M3 18 C7 9 17 9 21 18 M3 12 C7 3 17 3 21 12",
            ["doc"] = "M6 3 H14 L19 8 V21 H6 Z M14 3 V8 H19 M9 13 H16 M9 17 H14",
            ["group"] = "M3 3 H10 V10 H3 Z M14 3 H21 V10 H14 Z M3 14 H10 V21 H3 Z M14 14 H21 V21 H14 Z",
            ["hatch"] = "M3 3 H21 V21 H3 Z M3 9 L9 3 M3 15 L15 3 M3 21 L21 3 M9 21 L21 9 M15 21 L21 15",
            ["info"] = "M4 12 A8 8 0 1 0 20 12 A8 8 0 1 0 4 12 M12 11 V17 M12 7 V8.5",
            ["vertex"] = "M4 18 L10 8 L20 14 M3 17 H5 V19 H3 Z M9 7 H11 V9 H9 Z M19 13 H21 V15 H19 Z",
            ["area"] = "M4 6 L18 4 L20 18 L6 20 Z M8 15 L15 8 M11 17 L18 10",
            ["sum"] = "M18 4 H6 L12 12 L6 20 H18",
            ["brush"] = "M20 4 L11 13 M9 13 C5 13 6 18 3 20 C8 20 12 19 11 15 Z",
            ["divide"] = "M3 12 H21 M3 8 V16 M9 10 V14 M15 10 V14 M21 8 V16",
            ["printer"] = "M6 9 V3 H18 V9 M4 9 H20 V17 H4 Z M7 14 H17 V21 H7 Z",
            ["pointer"] = "M5 3 L19 12 L12 13 L9 20 Z",
            ["trash"] = "M4 6 H20 M9 6 V3 H15 V6 M6 6 L7 21 H17 L18 6 M10 10 V17 M14 10 V17",
            ["wrench"] = "M4 20 L12 12 M13 4 A5 5 0 0 0 20 11 L17 8 L16 5 Z",
            ["gear"] = "M8 12 A4 4 0 1 0 16 12 A4 4 0 1 0 8 12 M12 2 V5 M12 19 V22 M2 12 H5 M19 12 H22 M5 5 L7 7 M17 17 L19 19 M19 5 L17 7 M7 17 L5 19",
            ["paletteui"] = "M3 4 H21 V20 H3 Z M15 4 V20 M17 8 H19 M17 12 H19 M17 16 H19",
            ["star"] = "M12 3 L14.6 9 L21 9.3 L16 13.4 L17.8 20 L12 16.3 L6.2 20 L8 13.4 L3 9.3 L9.4 9 Z",
            ["clock"] = "M3 12 A9 9 0 1 0 21 12 A9 9 0 1 0 3 12 M12 7 V12 L16 14",
            ["solar"] = "M4 5 H20 L22 15 H2 Z M8.5 5 L7.5 15 M15.5 5 L16.5 15 M3 10 H21 M12 15 V20 M8 20 H16",
            ["bolt"] = "M13 2 L5 13 H11 L10 22 L19 10 H13 Z",
            ["globe"] = "M3 12 A9 9 0 1 0 21 12 A9 9 0 1 0 3 12 M3 12 H21 M12 3 C8 8 8 16 12 21 C16 16 16 8 12 3",
            ["spark"] = "M12 3 L14 10 L21 12 L14 14 L12 21 L10 14 L3 12 L10 10 Z",
            // 명령 아이콘용 대상
            ["xref"] = "M4 3 H14 V13 H4 Z M10 11 H20 V21 H10 Z",
            ["image"] = "M3 5 H21 V19 H3 Z M3 16 L9 10 L14 15 L17 12 L21 16 M15 8 H17 V10 H15 Z",
            ["leader"] = "M4 20 L12 11 H21 M4 20 L5 15.5 M4 20 L8.5 19",
            ["rebar"] = "M3 8 H21 M3 16 H21 M7 5 V11 M12 5 V11 M17 5 V11 M7 13 V19 M12 13 V19 M17 13 V19",
            ["river"] = "M3 8 C6 5 9 11 12 8 C15 5 18 11 21 8 M3 15 C6 12 9 18 12 15 C15 12 18 18 21 15",
            ["wall"] = "M3 20 H21 M7 20 V4 H10 L14 20 M14 20 L19 16",
            ["flag"] = "M6 21 V3 M6 4 H17 L14.5 7.5 L17 11 H6",
            ["circle"] = "M4 12 A8 8 0 1 0 20 12 A8 8 0 1 0 4 12 M11 12 H13",
            ["point"] = "M12 3 V9 M12 15 V21 M3 12 H9 M15 12 H21 M10.5 12 A1.5 1.5 0 1 0 13.5 12 A1.5 1.5 0 1 0 10.5 12",
            ["polyline"] = "M3 18 L8 8 L14 14 L21 5 M2 17 H4 V19 H2 Z M7 7 H9 V9 H7 Z M13 13 H15 V15 H13 Z M20 4 H22 V6 H20 Z",
            ["spline"] = "M3 17 C7 3 11 21 15 9 C17 4 20 6 21 8",
            // 동작 배지
            ["x"] = "M6 6 L18 18 M18 6 L6 18",
            ["plus"] = "M12 5 V19 M5 12 H19",
            ["move"] = "M12 3 V21 M3 12 H21 M9 6 L12 3 L15 6 M9 18 L12 21 L15 18 M6 9 L3 12 L6 15 M18 9 L21 12 L18 15",
            ["lock"] = "M6 11 H18 V21 H6 Z M8.5 11 V7.5 A3.5 3.5 0 0 1 15.5 7.5 V11",
            ["unlock"] = "M6 11 H18 V21 H6 Z M8.5 11 V7.5 A3.5 3.5 0 0 1 15.2 6",
            ["snow"] = "M12 3 V21 M4.2 7.5 L19.8 16.5 M4.2 16.5 L19.8 7.5 M9.5 4.5 L12 7 L14.5 4.5 M9.5 19.5 L12 17 L14.5 19.5",
            ["scissors"] = "M3.5 7 A2.5 2.5 0 1 0 8.5 7 A2.5 2.5 0 1 0 3.5 7 M3.5 17 A2.5 2.5 0 1 0 8.5 17 A2.5 2.5 0 1 0 3.5 17 M8 8.5 L20 17 M8 15.5 L20 7",
            ["ruler"] = "M3 16 L16 3 L21 8 L8 21 Z M7 12 L9 14 M10 9 L12 11 M13 6 L15 8",
            ["save"] = "M4 4 H17 L20 7 V20 H4 Z M8 4 V9 H15 V4 M8 20 V14 H16 V20",
            ["undo"] = "M8 5 L4 9 L8 13 M4 9 H15 A5 5 0 0 1 15 19 H9",
            ["out"] = "M14 4 H20 V10 M20 4 L11 13 M17 14 V20 H4 V7 H10",
            ["in"] = "M20 4 L11 13 M11 7 V13 H17 M17 15 V20 H4 V7 H9",
            ["mirror"] = "M12 3 V21 M10 6 L4 18 H10 Z M14 6 L20 18 H14 Z",
            ["array"] = "M4 4 H8 V8 H4 Z M10 4 H14 V8 H10 Z M16 4 H20 V8 H16 Z M4 11 H8 V15 H4 Z M10 11 H14 V15 H10 Z M16 11 H20 V15 H16 Z",
            ["fillet"] = "M4 3 V11 A9 9 0 0 0 13 20 H21",
            ["hash"] = "M9 4 L7 20 M17 4 L15 20 M4 9 H20 M3 15 H19",
            ["minus"] = "M5 12 H19",
            ["times"] = "M7 7 L17 17 M17 7 L7 17",
            ["divide"] = "M5 12 H19 M11 5.5 H13 V7.5 H11 Z M11 16.5 H13 V18.5 H11 Z",
            ["mask"] = "M3 6 H21 V18 H3 Z M3 10 L7 6 M3 15 L12 6 M3 18 H3 M8 18 L20 6 M14 18 L21 11",
            ["box"] = "M3 7 H21 V17 H3 Z M7 10 H17 M12 10 V15",
            ["outline"] = "M4 20 L10 4 H14 L20 20 H16 L14.5 16 H9.5 L8 20 Z M10.5 12.5 H13.5 L12 8 Z",
            ["shadow"] = "M4 20 L10 4 H13 L19 20 M7 14 H16 M8 21 L14 5 M17 21 L14 13",
            ["clipboard"] = "M9 3 H15 V6 H9 Z M7 4.5 H5 V21 H19 V4.5 H17 M8 11 H16 M8 15 H14",
            ["case"] = "M2 18 L6.5 6 L11 18 M3.5 14 H9.5 M14 11 A3 3 0 1 1 20 11 V18 M20 15 A3 3 0 1 1 14 15 A3 3 0 1 1 20 15",
            ["hexagon"] = "M7 4 H17 L22 12 L17 20 H7 L2 12 Z",
            ["affix"] = "M3 6 V18 M3 6 H6 M3 18 H6 M21 6 V18 M21 6 H18 M21 18 H18 M9 12 H15",
            ["list"] ="M9 6 H20 M9 12 H20 M9 18 H20 M4 5 H6 V7 H4 Z M4 11 H6 V13 H4 Z M4 17 H6 V19 H4 Z",
        };

        /// <summary>그룹 이름 → 그림 이름</summary>
        private static readonly Dictionary<string, string> Groups = new Dictionary<string, string>
        {
            // 지형·측량
            ["수치지형·GIS 유입"] = "import", ["지형·등고선"] = "tin", ["현황측량·3D 정면화"] = "map", ["지형 단면 추출"] = "profile", ["지형 토공·절성토"] = "earth", ["좌표계·기준점 표기"] = "pin",
            // 토목·인프라
            ["스마트 선형·측점"] = "route", ["종단선형·계획고"] = "profile", ["횡단지형·토적표"] = "cross", ["절·성토 비탈면"] = "slope", ["표고·계획고 연산"] = "el", ["지하관망·부대시설"] = "pencil", ["구조물·철근제원"] = "bridge", ["편입용지·지적경계"] = "parcel", ["토목 부대엔지니어링"] = "dots", ["인프라 특수선종"] = "linetype",
            // 스마트 도면화
            ["자동 도곽·배치"] = "frame", ["스마트 도면층"] = "layers", ["도면층 필터·정리"] = "layers3", ["다중 뷰포트"] = "viewport",
            // 스마트 텍스트
            ["수치 자동연산"] = "calc", ["텍스트 생성·배치"] = "write", ["텍스트 복사·치환"] = "copy", ["넘버링·자동증감"] = "incdec", ["문자 정밀정렬"] = "align", ["일괄 검색·치환"] = "find", ["글꼴 스타일 관리"] = "style", ["문자 속성변환"] = "tag", ["텍스트 특성변경"] = "edit", ["MText·문자 변환"] = "convert", ["문자 특수도구"] = "dots",
            // 치수·주석
            ["원클릭 치수작도"] = "dim", ["치수 간격·정렬"] = "dimedit", ["치수값 편집·기호"] = "dimtext", ["치수 표준스타일"] = "dimstyle",
            // 심볼·블록
            ["심볼 블록 생성"] = "block", ["블록 탐색·목록"] = "blockfind", ["스마트 분해·정리"] = "explode", ["블록 일괄교체"] = "swap", ["속성블록 변환"] = "convert", ["블록 인스턴스 편집"] = "blockedit",
            // 정밀 기하가공
            ["경계 가공·트림"] = "boundary", ["선단 결합·연결"] = "link", ["절단·분할"] = "break", ["기하 정렬·배열"] = "alignobj", ["각도 회전·대칭"] = "rotate", ["정밀 형상수정"] = "edit", ["선형 객체 제어"] = "line", ["요소 속성 제어"] = "shape", ["화면 앞뒤 순서"] = "send", ["정밀 스케일 최적화"] = "scale", ["화면 뷰·원근제어"] = "eye", ["도면 색상·시각화"] = "palette", ["기하 도형 작도"] = "pencil", ["특수 곡선·심볼 작도"] = "brush", ["요소 등분·분할"] = "divide",
            // 고급 객체편집
            ["객체 가시성·격리"] = "eyeoff", ["스마트 옵셋·증분"] = "offset", ["외부참조·연계"] = "doc", ["스마트 그룹화"] = "group", ["폐합 해치패턴"] = "hatch", ["선종류 축척·관리"] = "linetype", ["형상 변환·생성"] = "convert", ["객체 특성 조회"] = "find", ["폴리선 정점가공"] = "vertex",
            // 수량산출·엑셀
            ["Excel 양방향 연동"] = "table", ["폐합면적 산출"] = "area", ["공종별 수량집계"] = "sum",
            // 도면 감사·유틸리티
            ["기하 계측·조회"] = "info", ["일괄 플롯·인쇄"] = "printer", ["스마트 객체필터"] = "pointer", ["도면 정밀감사·최적화"] = "trash", ["설계 보조도구"] = "wrench", ["다온 환경설정"] = "gear",
            // 다온PV
            ["설계 초안"] = "solar", ["배열·도면변환"] = "convert", ["구조물"] = "bridge", ["전기"] = "bolt", ["좌표·지도"] = "pin",
            ["GeoEngine"] = "globe", ["다온어스·AI"] = "spark", ["결과·공유"] = "send", ["설정·관리"] = "gear",
            // 하위 호환 매핑
            ["자료 가져오기"] = "import", ["삼각망·등고선"] = "tin", ["현황도 정리"] = "map", ["종단·횡단"] = "profile", ["토공·면적"] = "earth",
            ["종단"] = "profile", ["횡단"] = "cross", ["선형"] = "route", ["사면"] = "slope", ["EL"] = "el", ["그리기"] = "pencil",
            ["구조"] = "bridge", ["용지"] = "parcel", ["기타"] = "dots", ["선종류"] = "linetype",
            ["좌표"] = "pin", ["도곽"] = "frame", ["레이어"] = "layers", ["레이어 관리"] = "layers3", ["뷰포트"] = "viewport", ["엑셀"] = "table",
            ["문자 연산"] = "calc", ["작성"] = "write", ["복사/수정"] = "copy", ["증감"] = "incdec", ["정렬"] = "align",
            ["찾기/바꾸기"] = "find", ["스타일"] = "style", ["속성"] = "tag", ["변경"] = "edit", ["변환"] = "convert",
            ["치수 스타일"] = "dimstyle", ["치수 수정/변경"] = "dimedit", ["치수 문자"] = "dimtext", ["치수 작성"] = "dim",
            ["블록 일반/찾기"] = "blockfind", ["블록 작성/복사"] = "block", ["블록 폭파"] = "explode", ["블록 교체/이름"] = "swap",
            ["블록 변경/변환"] = "convert", ["블록 수정"] = "blockedit",
            ["경계"] = "boundary", ["연결"] = "link", ["끊기"] = "break", ["회전"] = "rotate", ["수정"] = "edit", ["선"] = "line",
            ["객체"] = "shape", ["보내기"] = "send", ["축척"] = "scale", ["뷰"] = "eye", ["색상"] = "palette",
            ["숨기기"] = "eyeoff", ["Offset"] = "offset", ["참조"] = "doc", ["그룹"] = "group", ["해치"] = "hatch",
            ["면적"] = "area", ["산출/집계"] = "sum", ["조회"] = "info", ["그리기 I"] = "pencil", ["그리기 II"] = "brush",
            ["등분·수정"] = "divide", ["계산·플롯·일괄"] = "printer", ["선택"] = "pointer", ["퍼지·삭제"] = "trash", ["유틸"] = "wrench", ["설정"] = "gear",
        };

        /// <summary>그룹(분류 안 정렬은 수정 탭이면 "alignobj")의 그림 경로. 없으면 null.</summary>
        public static string For(string group, string category = null)
        {
            if (group == null) return null;
            if (group == "정렬" && category == "수정") return Paths["alignobj"];
            return Groups.TryGetValue(group, out var k) ? Paths[k] : null;
        }

        public static string Named(string name) => Paths.TryGetValue(name, out var p) ? p : null;
    }
}

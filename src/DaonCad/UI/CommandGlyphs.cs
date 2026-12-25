using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DaonCad.Core;

namespace DaonCad.UI
{
    /// <summary>
    /// 명령 아이콘 해석: 명령 이름에서 "무엇을"(대상 — 큰 그림)과 "어떻게"(동작 — 오른쪽 아래 배지)를 찾는다.
    /// 예: "레이어 잠금" = 레이어 + 자물쇠, "문자 내용 복사" = 문자 + 복사, "치수 엑셀로" = 치수 + 내보내기.
    /// 대상을 못 찾으면 하위 그룹 그림. 그림은 RibbonGlyphs 경로 이름.
    /// </summary>
    public static class CommandGlyphs
    {
        // 대상: 앞에 있을수록 먼저 (구체적인 것 먼저)
        private static readonly (string glyph, string pattern)[] Subjects =
        {
            ("xref", "외부참조|XREF"),
            ("image", "이미지|사진|GeoTIFF|정사"),
            ("viewport", "뷰포트"),
            ("frame", "도곽"),
            ("leader", "지시선"),
            ("dim", "치수"),
            ("hatch", "해치"),
            ("layers", "레이어"),
            ("tag", "속성"),
            ("block", "블록"),
            ("table", "엑셀|테이블|(^|\\s)표(\\s|$|를|로|에|의|안)|목록표|조서"),
            ("rebar", "철근"),
            ("river", "하천|우수|오수|관로|배수"),
            ("wall", "옹벽|(^|\\s)벽"),
            ("tin", "등고선|삼각망|지형|지표면|점군|LAS"),
            ("profile", "종단"),
            ("cross", "횡단|단면"),
            ("route", "선형|원곡선|접선|IP"),
            ("slope", "사면|경사|법면"),
            ("flag", "측점"),
            ("el", "(^|\\s)EL|계획고|Z값|높이"),
            ("pin", "좌표|XY|기준점"),
            ("write", "문자|텍스트|글자|MTEXT|DTEXT"),
            ("solar", "모듈|태양광|어레이|기둥|거더|펄린|브레이싱"),
            ("bolt", "전기|결선|스트링"),
            ("globe", "지도|KML|KMZ|구글|좌표계|경위도|GeoEngine|어스|지적"),
            ("area", "면적"),
            ("sum", "수량|집계|산출|재료표|합계"),
            ("printer", "플롯|인쇄|출력"),
            ("polyline", "폴리선|정점|PLINE"),
            ("spline", "스플라인"),
            ("circle", "(^|\\s)(원|호|타원|도넛)(\\s|$|을|를|으로|과|의|에|이)"),
            ("point", "(^|\\s)점(\\s|$|을|를|에|으로|의|들)|포인트"),
            ("linetype", "선종류|라인타입|LTYPE"),
            ("line", "(^|\\s)(선|직선|라인|XLine)(\\s|$|을|를|에|으로|의|들|만)"),
            ("group", "그룹"),
            ("palette", "색상|색"),
            ("doc", "도면|파일|DWG"),
            ("shape", "객체"),
        };

        // 동작 배지: 앞에 있을수록 먼저
        private static readonly (string glyph, string pattern)[] Actions =
        {
            ("unlock", "잠금 해제|잠금해제"),
            ("x", "삭제|지우기|퍼지|PURGE|제거"),
            ("undo", "복원|되돌리기|이전"),
            ("save", "저장|백업"),
            ("lock", "잠금|잠그기"),
            ("snow", "동결"),
            ("eyeoff", "끄기|숨기기|꺼진|숨김"),
            ("eye", "켜기|보이기|보기|해동|표시"),
            ("out", "내보내기|엑셀로|파일로|추출|CSV로|저장하기"),
            ("in", "가져오기|불러오기|읽기|열기"),
            ("mirror", "대칭|미러"),
            ("array", "배열"),
            ("explode", "폭파|분해"),
            ("fillet", "Fillet|모깎기|라운드"),
            ("offset", "Offset|간격 띄우기"),
            ("scissors", "자르기|끊기|분할|나누기|트림|TRIM"),
            ("link", "결합|합치기|병합|연결|잇기|붙이기"),
            ("copy", "복사|붙여넣기"),
            ("move", "이동|옮기기"),
            ("rotate", "회전"),
            ("scale", "축척|크기"),
            ("align", "정렬|맞춤|맞춰|맞추기|가운데|중심으로"),
            ("ruler", "길이|거리|간격|측정"),
            ("find", "찾기|조회|검사|확인|비교|검토"),
            ("pointer", "선택"),
            ("convert", "변환|교체|바꾸기|치환"),
            ("hash", "번호|증분|증가|증감|순번|숫자|일련"),
            ("edit", "변경|수정|편집|조정|고치기"),
            ("list", "목록|리스트"),
            ("gear", "설정|옵션"),
            ("plus", "쓰기|표기|작성|만들기|그리기|삽입|추가|생성|넣기|배치"),
        };

        private static readonly Regex[] SubjectRx = Subjects.Select(s => new Regex(s.pattern, RegexOptions.IgnoreCase)).ToArray();
        private static readonly Regex[] ActionRx = Actions.Select(a => new Regex(a.pattern, RegexOptions.IgnoreCase)).ToArray();

        /// <summary>명령 이름 해석 → (대상 그림 이름, 동작 배지 이름 또는 null). 대상이 없으면 null.</summary>
        public static (string subject, string badge) Interpret(string name)
        {
            name = name ?? "";
            int dot = name.IndexOf(". ");
            if (dot > 0 && dot <= 2) name = name.Substring(dot + 2);
            string subject = null, badge = null;
            int si = -1;
            for (int i = 0; i < Subjects.Length; i++)
                if (SubjectRx[i].IsMatch(name)) { subject = Subjects[i].glyph; si = i; break; }
            for (int i = 0; i < Actions.Length; i++)
                if (ActionRx[i].IsMatch(name)) { badge = Actions[i].glyph; break; }
            // 대상과 같은 그림이면 배지 생략 (면적 계산 → 면적)
            if (badge == subject) badge = null;
            return (subject, badge);
        }

        /// <summary>명령 아이콘 경로: 대상(없으면 하위 그룹 그림) + 배지</summary>
        public static (string subjectPath, string badgePath) For(CommandInfo cmd)
        {
            var (main, badge) = Pick(cmd);
            var sp = main != null ? RibbonGlyphs.Named(main) : RibbonGlyphs.For(cmd.Panel, cmd.Tab);
            if (sp == null) sp = RibbonGlyphs.Named("dots");
            return (sp, badge != null ? RibbonGlyphs.Named(badge) : null);
        }

        /// <summary>
        /// 큰 그림·배지 이름 정하기. 그룹 안 명령 대부분이 같은 대상(문자 탭의 '문자' 등)이면 그 대상은 배지로 내리고
        /// 동작(복사·회전·정렬 …)을 큰 그림으로 — 같은 그룹 아이콘끼리 구분되게.
        /// </summary>
        public static (string main, string badge) Pick(CommandInfo cmd)
        {
            if (Overrides.TryGetValue(Clean(cmd.Name), out var o)) return o;
            var (s, b) = Interpret(cmd.Name);
            if (s != null && b != null && s == Dominant(cmd)) return (b, s);
            return (s, b);
        }

        /// <summary>하위 그룹에서 가장 흔한 대상 (명령 60% 이상일 때만)</summary>
        private static string Dominant(CommandInfo cmd)
        {
            var key = cmd.Tab + "|" + cmd.Panel;
            if (DominantCache.TryGetValue(key, out var d)) return d;
            var list = CommandCatalog.All.Where(c => c.Tab == cmd.Tab && c.Panel == cmd.Panel).Select(c => Interpret(c.Name).subject).ToList();
            var top = list.Where(x => x != null).GroupBy(x => x).OrderByDescending(g => g.Count()).FirstOrDefault();
            d = top != null && top.Count() >= list.Count * 0.6 ? top.Key : null;
            DominantCache[key] = d;
            return d;
        }

        private static readonly Dictionary<string, string> DominantCache = new Dictionary<string, string>();

        private static string Clean(string name)
        {
            name = name ?? "";
            int dot = name.IndexOf(". ");
            return dot > 0 && dot <= 2 ? name.Substring(dot + 2) : name;
        }

        /// <summary>규칙으로 안 되는 명령은 직접 정한다 (큰 그림, 배지)</summary>
        private static readonly Dictionary<string, (string, string)> Overrides = new Dictionary<string, (string, string)>
        {
            ["문자 더하기"] = ("plus", "write"), ["문자 빼기"] = ("minus", "write"), ["문자 곱하기"] = ("times", "write"), ["문자 나누기"] = ("divide", "write"),
            ["수식 문자 계산"] = ("calc", "write"), ["행, 열별 사칙연산"] = ("calc", "table"), ["㎡ → 평 변환"] = ("area", "convert"), ["평 → ㎡ 변환"] = ("area", "convert"),
            ["문자 마스크"] = ("mask", "write"), ["문자 박스 그리기"] = ("box", "write"), ["문자 외곽선 추출"] = ("outline", null), ["문자 그림자 생성"] = ("shadow", null),
            ["곡선따라 문자 쓰기"] = ("spline", "write"), ["문자 내용 클립보드에 복사"] = ("clipboard", "copy"), ["클립보드 문자 내용 붙여넣기"] = ("clipboard", "in"),
            ["대소문자 변환"] = ("case", "convert"), ["천단위 표기"] = ("hash", "write"), ["다각형 문자 쓰기"] = ("hexagon", "hash"),
            ["문자 목록 순서대로 쓰기"] = ("list", "write"),
            ["도면설정"] = ("gear", null), ["메인 패널"] = ("paletteui", null), ["문자 머리말/꼬리말"] = ("affix", null), ["최소, 최대, 평균 값 찾기"] = ("sum", "find"),
        };
    }
}

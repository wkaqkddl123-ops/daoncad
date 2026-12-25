using System;
using System.Collections.Generic;
using System.Linq;
using DaonCad.Core;

namespace DaonCad.UI
{
    /// <summary>리본 한 칸: 하위 그룹(또는 다온PV 명령) 하나</summary>
    public sealed class RibbonSlot
    {
        public string Group;
        public string Label;          // 큰 버튼은 두 줄 ("자료\n가져오기")
        public bool Large;
        public string Glyph;          // 그림 경로 (없으면 글자 아이콘)
        public List<CommandInfo> Cmds;
    }

    /// <summary>
    /// 리본 배치 규칙 (실제 리본과 미리보기가 같이 쓴다):
    /// 여유 공간에 맞춰 기본 메뉴들을 시원한 대형 버튼으로 배치하고, 나머지는 3단 배치한다.
    /// </summary>
    public static class RibbonLayout
    {
        /// <summary>
        /// 구현은 유지하지만 현재 리본·네비게이터에서 숨기는 명령.
        /// 기능을 폐기하지 않고, 인계/빠진메뉴_목록.md에 이유와 복귀 기준을 기록한다.
        /// </summary>
        public static bool IsMenuVisible(CommandInfo command) =>
            command != null && !string.Equals(command.Code, "COMAP", StringComparison.OrdinalIgnoreCase);

        // 타사식 명령 나열 대신 다온CAD 업무 언어로 표시한다. 명령 코드와 기존 분류는 호환 유지.
        private static readonly Dictionary<string, string> DaonNames = new Dictionary<string, string>
        {
            ["수정/변경"]="치수 다듬기", ["치수 수정/변경"]="치수 다듬기",
            ["치수 스타일"]="치수 꾸미기", ["치수 문자"]="치수 문자 손질",
            ["복사/수정"]="문자 다듬기", ["블록 변경/변환"]="블록 바꾸기",
            ["블록 수정"]="블록 손질", ["경계"]="영역 정돈", ["연결"]="선 이어가기",
            ["끊기"]="선 나누기", ["회전"]="방향 돌리기", ["수정"]="형상 다듬기",
            ["선"]="선 흐름", ["등분·수정"]="간격 나누기", ["계산·플롯·일괄"]="산출·출력",
            ["선택"]="대상 고르기", ["퍼지·삭제"]="도면 비우기", ["유틸"]="작업 보조", ["설정"]="작업 환경",
            ["GeoEngine"]="좌표 엔진", ["다온어스·AI"]="지형 연결", ["결과·공유"]="결과 내보내기", ["설정·관리"]="작업 환경",
            ["자료 가져오기"]="현장자료 불러오기", ["삼각망·등고선"]="지형망 만들기", ["현황도 정리"]="현황 정돈",
            ["토공·면적"]="토공 산출",
            ["선형"]="기준선 설계", ["사면"]="비탈 설계", ["EL"]="높이 관리", ["그리기"]="시설 작도",
            ["스마트 선형·측점"]="측점", ["종단선형·계획고"]="종단", ["횡단지형·토적표"]="횡단",
            ["절·성토 비탈면"]="절성토·비탈", ["표고·계획고 연산"]="높이 계산", ["지하관망·부대시설"]="관망·부대 설계",
            ["구조물·철근제원"]="구조 제원", ["편입용지·지적경계"]="토지 경계", ["토목 부대엔지니어링"]="현장 보조",
            ["인프라 특수선종"]="시설 선종"
        };
        private static readonly Dictionary<string, int> LargeCount = new Dictionary<string, int>
        {
            ["지형·측량"] = 6,
            ["토목·인프라"] = 10,
            ["스마트 도면화"] = 4,
            ["스마트 텍스트"] = 11,
            ["치수·주석"] = 4,
            ["심볼·블록"] = 6,
            ["정밀 기하가공"] = 15,
            ["고급 객체편집"] = 9,
            ["수량산출·엑셀"] = 3,
            ["도면 감사·유틸리티"] = 6,
            ["측량"] = 5, ["토목"] = 10, ["도면"] = 6, ["문자"] = 10, ["치수·블록"] = 8,
            ["수정"] = 12, ["편집"] = 9, ["도구"] = 11,
        };

        private static readonly HashSet<string> AlwaysLarge = new HashSet<string>
        {
            "종단",
            "종단선형·계획고",
        };

        /// <summary>분류 칸 배치: 큰 버튼들(원래 순서) 다음에 작은 버튼들. 토목 패널은 종단이 횡단 바로 앞에 온다.</summary>
        public static List<RibbonSlot> Plan(string category)
        {
            // 카탈로그 등록 순서를 그대로 노출하지 않는다. 다온CAD는 작업 흐름(준비→작성→편집→검토→출력→정리)으로 정렬한다.
            var groups = CommandCatalog.All.Where(c => c.Tab == category && IsMenuVisible(c))
                .GroupBy(c => c.Panel)
                .OrderBy(g => WorkflowRank(g.Key))
                .ThenBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => g.OrderBy(c => CommandRank(g.Key, c.Code, c.Name)).ThenBy(c => c.Name, StringComparer.Ordinal).ToList())
                .ToList();
            int k = LargeCount.TryGetValue(category, out var n) ? n : groups.Count <= 8 ? groups.Count : 6;
            var big = new HashSet<string>(groups
                .OrderByDescending(g => AlwaysLarge.Contains(g[0].Panel) ? int.MaxValue : g.Count)
                .Take(k)
                .Select(g => g[0].Panel));
            var slots = groups.Select(g => new RibbonSlot
            {
                Group = g[0].Panel,
                Large = big.Contains(g[0].Panel),
                Label = big.Contains(g[0].Panel) ? TwoLines(Pretty(g[0].Panel)) : Pretty(g[0].Panel),
                Glyph = RibbonGlyphs.For(g[0].Panel, category),
                Cmds = g,
            }).ToList();
            var largeSlots = slots.Where(s => s.Large).ToList();
            var smallSlots = slots.Where(s => !s.Large).ToList();
            if (category == "토목" || category == "토목·인프라")
            {
                var pfv = largeSlots.FirstOrDefault(s => s.Group == "종단" || s.Group == "종단선형·계획고");
                var xs = largeSlots.FirstOrDefault(s => s.Group == "횡단" || s.Group == "횡단지형·토적표");
                if (pfv != null && xs != null)
                {
                    largeSlots.Remove(pfv);
                    largeSlots.Remove(xs);
                    // 토목 작업의 시작점은 항상 종단·횡단이다. 다른 패널 수와 무관하게 맨 앞을 고정한다.
                    largeSlots.Insert(0, pfv);
                    largeSlots.Insert(1, xs);
                }
            }
            return largeSlots.Concat(smallSlots).ToList();
        }

        private static int WorkflowRank(string name)
        {
            name = name ?? "";
            if (Has(name, "설정", "스타일", "기준", "환경", "좌표계", "레이어")) return 10;
            if (Has(name, "가져오기", "입력", "불러오기", "자료")) return 20;
            if (Has(name, "생성", "작성", "작도", "그리기", "삽입", "배치")) return 30;
            if (Has(name, "편집", "수정", "변경", "조정", "다듬기", "정렬", "변환", "연결", "나누기", "합치기")) return 40;
            if (Has(name, "조회", "분석", "검사", "검토", "탐색")) return 50;
            if (Has(name, "수량", "산출", "표", "보고")) return 60;
            if (Has(name, "내보내기", "출력", "공유", "인쇄")) return 70;
            if (Has(name, "삭제", "정리", "복구", "감사")) return 80;
            return 45;
        }

        private static int CommandRank(string panel, string code, string name)
        {
            // 좌표계 작업은 현장 자료 유입 → 순번 산출 → 일반 내보내기 → 표기 → 경계 추출 순으로 고정한다.
            if (string.Equals(panel, "좌표계·기준점 표기", StringComparison.Ordinal))
            {
                switch ((code ?? "").ToUpperInvariant())
                {
                    case "SVI": return 10;
                    case "CORN": return 20;
                    case "COEX": return 30;
                    case "COXY": return 40;
                    case "COTB": return 50;
                    case "COMAP": return 60;
                }
            }
            // 치수 다듬기 패널은 유사 제품의 배열을 따르지 않고 다온CAD의 사용 빈도·작업 순서로 고정한다.
            switch ((code ?? "").ToUpperInvariant())
            {
                case "DMSCALE": return 10;
                case "DMARROW": return 20;
                case "DMTEXTP": return 30;
                case "DMLINE": return 40;
                case "DMEXT": return 50;
                case "DMEXTL": return 60;
                case "DMSPACE": return 70;
                case "DMPOINT": return 80;
                case "DMEQ": return 90;
                case "DMDIV": return 100;
                case "DMJOIN": return 110;
                case "DMLDALN": return 120;
                case "DMLDEXT": return 130;
                case "DMTOLD": return 140;
                case "DMROT": return 150;
            }
            return WorkflowRank(name);
        }

        private static bool Has(string value, params string[] needles) => needles.Any(value.Contains);

        /// <summary>다온PV 칸의 큰 버튼 수: 4개 이하면 모두, 많으면 앞 3개</summary>
        public static int SolarLarge(int count) => count <= 4 ? count : 3;

        /// <summary>리본에 쓸 짧은 이름: 부연설명·긴 괄호·번호 접두사를 정리하여 간결하게 표시</summary>
        public static string Short(string name)
        {
            name = name ?? "";
            if (name.StartsWith("태양광 2D설계초안")) return "2D 설계 빠른메뉴";
            int dot = name.IndexOf(". ");
            if (dot > 0 && dot <= 2) name = name.Substring(dot + 2);
            name = System.Text.RegularExpressions.Regex.Replace(name, @"\s*\((개발|수정|검토|개선)\s*중\)", "");
            // 대시(—) 이하의 긴 부연 설명 정리
            int dash = name.IndexOf("—");
            if (dash > 0) name = name.Substring(0, dash).Trim();
            // 괄호 안의 긴 설명(4자 이상) 정리
            name = System.Text.RegularExpressions.Regex.Replace(name, @"\s*\([^)]*\)", m => m.Value.Length > 6 ? "" : m.Value);
            return name.Trim();
        }

        /// <summary>화면 이름: "복사/수정" → "복사·수정"</summary>
        public static string Pretty(string s)
        {
            s = s ?? "";
            return DaonNames.TryGetValue(s, out var name) ? name : s.Replace("/", "·");
        }

        /// <summary>
        /// 큰 버튼 이름을 두 줄로: 5자 이하 짧은 이름은 1줄 유지, 6자 이상만 중간 분할
        /// </summary>
        public static string TwoLines(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            // 5자 이하는 1줄로 유지하여 횡/종 공간 낭비 방지
            if (s.Length <= 5) return s;
            int best = -1;
            double mid = s.Length / 2.0;
            for (int i = 1; i < s.Length - 1; i++)
                if ((s[i] == ' ' || s[i] == '·') && (best < 0 || Math.Abs(i - mid) < Math.Abs(best - mid))) best = i;
            return best < 0 ? s : s.Substring(0, best).TrimEnd() + "\n" + s.Substring(best + 1).TrimStart();
        }
    }
}

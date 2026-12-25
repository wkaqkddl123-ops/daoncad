using System;
using System.Collections.Generic;
using System.Linq;

namespace DaonCad.Civil.Survey
{
    /// <summary>지적도 소유구분별 스타일 분류 및 토지조서 생성 엔진</summary>
    public static class CadastralOwnerClassifier
    {
        public enum OwnerType
        {
            National,   // 국유지 (기획재정부, 국토교통부, 산림청 등)
            Public,     // 공유지 (시유지, 도유지, 군유지)
            Private,    // 사유지 (개인)
            Corporate,  // 법인 (회사, 공공기관)
            Clan,       // 종중
            Unknown     // 미상/미분류
        }

        public sealed class OwnerStyle
        {
            public string LayerName { get; set; }
            public short ColorIndex { get; set; }
            public string HatchPattern { get; set; }
            public int TransparencyPercent { get; set; }
        }

        public static (OwnerType Type, string TypeName) ClassifyOwner(string ownerName)
        {
            if (string.IsNullOrWhiteSpace(ownerName)) return (OwnerType.Unknown, "미상");
            string s = ownerName.Trim();

            // 1. 국토부 지적전산 소유구분코드(1~2자리 숫자) 판별
            if (s == "01" || s == "1") return (OwnerType.National, "국유지");
            if (s == "02" || s == "2" || s == "03" || s == "3") return (OwnerType.Public, "공유지");
            if (s == "04" || s == "4") return (OwnerType.Corporate, "법인");
            if (s == "05" || s == "5") return (OwnerType.Clan, "종중");
            if (s == "06" || s == "6" || s == "07" || s == "7") return (OwnerType.Corporate, "단체(법인)");
            if (s == "08" || s == "8" || s == "09" || s == "9" || s == "00") return (OwnerType.Private, "사유지");

            // 2. 소유자 기관명/문자열 패턴 판별 — 개인 이름에 흔한 글자(국·시·도·군)만으로 판정하지 않는다
            if (s.Contains("종중") || s.Contains("문중") || s.Contains("종친"))
                return (OwnerType.Clan, "종중");
            string[] national = { "대한민국", "국유", "(국)", "국토교통부", "국토부", "산림청", "기획재정부", "농림축산식품부", "농림부", "환경부", "국방부", "조달청", "해양수산부", "행정안전부", "국가" };
            if (national.Any(k => s.Contains(k)))
                return (OwnerType.National, "국유지");
            string[] corporate = { "주식회사", "(주)", "㈜", "유한회사", "(유)", "공사", "공단", "조합", "재단", "법인", "협회", "회사", "교회", "사찰", "학교" };
            if (corporate.Any(k => s.Contains(k)))
                return (OwnerType.Corporate, "법인");
            if (IsPublicBody(s))
                return (OwnerType.Public, "공유지");

            return (OwnerType.Private, "사유지");
        }

        private static readonly string[] Sido = { "서울", "부산", "대구", "인천", "광주", "대전", "울산", "세종", "경기", "강원", "충청", "충북", "충남", "전라", "전북", "전남", "경상", "경북", "경남", "제주" };

        /// <summary>
        /// 지자체 소유자 판정: "공유·시유·도유·군유·구유", "특별시·광역시·특별자치", "~시청·군청·구청",
        /// 시·도 이름 + 도/시, 4자 이상 "~시/군/구", 3자 "~시/군" (3자 "~구"·"~도"는 개인 이름과 겹쳐 제외).
        /// </summary>
        public static bool IsPublicBody(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s.Replace(" ", "");
            if (new[] { "공유", "시유", "도유", "군유", "구유", "특별시", "광역시", "특별자치", "시청", "군청", "구청", "도청" }.Any(k => s.Contains(k))) return true;
            if (Sido.Any(k => s.StartsWith(k)) && (s.EndsWith("도") || s.EndsWith("시"))) return true;
            if (s.Length >= 4 && (s.EndsWith("시") || s.EndsWith("군") || s.EndsWith("구"))) return true;
            if (s.Length == 3 && (s.EndsWith("시") || s.EndsWith("군"))) return true;
            return false;
        }

        public static OwnerStyle GetStyle(OwnerType type)
        {
            switch (type)
            {
                case OwnerType.National:
                    return new OwnerStyle { LayerName = "DC-지적-국유지", ColorIndex = 1, HatchPattern = "ANSI31", TransparencyPercent = 50 }; // 빨강
                case OwnerType.Public:
                    return new OwnerStyle { LayerName = "DC-지적-공유지", ColorIndex = 4, HatchPattern = "ANSI31", TransparencyPercent = 50 }; // 청록
                case OwnerType.Corporate:
                    return new OwnerStyle { LayerName = "DC-지적-법인", ColorIndex = 3, HatchPattern = "ANSI31", TransparencyPercent = 50 };   // 초록
                case OwnerType.Clan:
                    return new OwnerStyle { LayerName = "DC-지적-종중", ColorIndex = 6, HatchPattern = "ANSI31", TransparencyPercent = 50 };   // 자홍
                case OwnerType.Private:
                    return new OwnerStyle { LayerName = "DC-지적-사유지", ColorIndex = 7, HatchPattern = "SOLID", TransparencyPercent = 80 };  // 흰색/연회색
                default:
                    return new OwnerStyle { LayerName = "DC-지적-미분류", ColorIndex = 8, HatchPattern = "DOTS", TransparencyPercent = 30 };   // 짙은회색
            }
        }
    }
}

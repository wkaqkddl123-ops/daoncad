using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace DaonCad.General.Tx
{
    /// <summary>
    /// 글꼴 스타일 상태 및 진단 정보
    /// </summary>
    public struct StyleFontDiagnostic
    {
        public string StyleName;
        public string PrimaryFont;
        public string BigFont;
        public bool IsMissing;
        public string RecommendedPrimary;
        public string RecommendedBigFont;

        public StyleFontDiagnostic(string styleName, string primaryFont, string bigFont, bool isMissing,
                                   string recPrimary, string recBigFont)
        {
            StyleName = styleName ?? "";
            PrimaryFont = primaryFont ?? "";
            BigFont = bigFont ?? "";
            IsMissing = isMissing;
            RecommendedPrimary = recPrimary ?? "";
            RecommendedBigFont = recBigFont ?? "";
        }
    }

    /// <summary>
    /// 깨진 폰트 및 누락 SHX/TTF 자동 진단 및 복구 계산 엔진 (순수 C#)
    /// </summary>
    public static class FontFixEngine
    {
        private static readonly Regex FontCodePattern = new Regex(@"\\[Ff][^;]*;", RegexOptions.Compiled);

        /// <summary>
        /// MText 내부의 글꼴 강제 오버라이드 코드(\F...;)를 제거하여 현재 스타일 글꼴을 따르도록 정제합니다.
        /// </summary>
        public static string StripFontOverrides(string mtextContent)
        {
            if (string.IsNullOrEmpty(mtextContent)) return mtextContent;
            return FontCodePattern.Replace(mtextContent, "");
        }

        /// <summary>
        /// 주어진 폰트명이 현재 시스템에 설치되어 있는지 여부를 판정합니다.
        /// </summary>
        public static bool IsFontAvailable(string fontName, ISet<string> installedFontNames)
        {
            if (string.IsNullOrWhiteSpace(fontName)) return true;
            if (installedFontNames == null || installedFontNames.Count == 0) return true;

            string stem = Path.GetFileNameWithoutExtension(fontName).Trim();
            string fullName = Path.GetFileName(fontName).Trim();

            return installedFontNames.Contains(fontName) ||
                   installedFontNames.Contains(fullName) ||
                   installedFontNames.Contains(stem);
        }

        /// <summary>
        /// 스타일 폰트의 누락 여부를 진단하고 최적의 안전 대체 폰트를 결정합니다.
        /// </summary>
        public static StyleFontDiagnostic DiagnoseAndResolve(
            string styleName,
            string primaryFont,
            string bigFont,
            ISet<string> installedFonts,
            string defaultTtf = "맑은 고딕",
            string defaultShx = "txt.shx",
            string defaultBigShx = "whgtxt.shx")
        {
            bool primMissing = !string.IsNullOrEmpty(primaryFont) && !IsFontAvailable(primaryFont, installedFonts);
            bool bigMissing = !string.IsNullOrEmpty(bigFont) && !IsFontAvailable(bigFont, installedFonts);

            bool isMissing = primMissing || bigMissing;

            string recPrim = primaryFont;
            string recBig = bigFont;

            if (isMissing)
            {
                // 원본이 SHX 기반인 경우
                if ((primaryFont ?? "").EndsWith(".shx", StringComparison.OrdinalIgnoreCase))
                {
                    recPrim = string.IsNullOrEmpty(primaryFont) ? defaultShx : (primMissing ? defaultShx : primaryFont);
                    recBig = string.IsNullOrEmpty(bigFont) ? defaultBigShx : (bigMissing ? defaultBigShx : bigFont);
                }
                else
                {
                    // TTF 기반이거나 일반 폰트인 경우 표준 맑은 고딕 또는 굴림으로 대체
                    recPrim = defaultTtf;
                    recBig = "";
                }
            }

            return new StyleFontDiagnostic(styleName, primaryFont, bigFont, isMissing, recPrim, recBig);
        }
    }
}

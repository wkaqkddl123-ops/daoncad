using System.Text.RegularExpressions;

namespace DaonCad.Core
{
    /// <summary>CAD 실행 환경 없이 검증할 수 있는 문자 서식 처리.</summary>
    public static class AnnotationText
    {
        private static readonly Regex InlineFont = new Regex(@"(?<!\\)\\[Ff][^;]*;", RegexOptions.Compiled);
        public static string RemoveFontOverrides(string text) => InlineFont.Replace(text ?? "", "");
    }
}

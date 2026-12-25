using DaonCad.Core;

namespace DaonCad.Civil.Survey
{
    public enum CadLabel
    {
        [Label("지번 (소유구분)")] JibunOwner,
        [Label("지번만")] Jibun,
        [Label("쓰지 않음")] None,
    }

    public enum CadSelSource
    {
        [Label("필지 안 문자(소유자명)로 판정")] InsideText,
        [Label("모두 한 종류로 지정")] Fixed,
    }

    public enum CadFixedType
    {
        [Label("국유지")] National,
        [Label("공유지")] Public,
        [Label("사유지")] Private,
        [Label("법인")] Corporate,
        [Label("종중")] Clan,
        [Label("미분류")] Unknown,
    }

    /// <summary>CADASTRALOWNERSTYLE·CADASTRALLEGEND 설정.</summary>
    public sealed class CadastralOwnerSettings
    {
        [Setting("문자 높이", "표기", Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2.0;

        [Setting("필지 표기 (SHP)", "표기", Radio = true)]
        public CadLabel Label { get; set; } = CadLabel.JibunOwner;

        [Setting("소유구분 해치", "표기", Tip = "구분별 무늬·색·투명도로 채움 (레이어 DC-지적-해치)")]
        public bool Hatch { get; set; }

        [Setting("해치 축척", "표기", EnableIf = "Hatch")]
        public double HatchScale { get; set; } = 1.0;

        [Setting("분류 방법", "도면 객체 분류", Radio = true)]
        public CadSelSource Source { get; set; } = CadSelSource.InsideText;

        [Setting("소유자 문자 레이어 (쉼표, 비우면 전체)", "도면 객체 분류", EnableIf = "Source=InsideText", Pick = PickKind.Layer)]
        public string TextLayers { get; set; } = "";

        [Setting("지정할 종류", "도면 객체 분류", Radio = true, EnableIf = "Source=Fixed")]
        public CadFixedType Fixed { get; set; } = CadFixedType.Private;

        [Setting("집계표 삽입", "결과")]
        public bool Table { get; set; } = true;

        [Setting("토지조서 CSV 저장 (SHP)", "결과")]
        public bool Csv { get; set; } = true;
    }
}

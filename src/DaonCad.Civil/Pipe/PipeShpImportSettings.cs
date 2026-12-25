using DaonCad.Core;

namespace DaonCad.Civil.Pipe
{
    /// <summary>PIPESHPIMPORT 설정.</summary>
    public sealed class PipeShpImportSettings
    {
        [Setting("관로 레이어", "레이어", Pick = PickKind.Layer)]
        public string PipeLayer { get; set; } = "DC-관망-3D";

        [Setting("맨홀 레이어", "레이어", Pick = PickKind.Layer)]
        public string ManholeLayer { get; set; } = "DC-관망-맨홀";

        [Setting("라벨 레이어", "레이어", Pick = PickKind.Layer)]
        public string LabelLayer { get; set; } = "DC-관망-라벨";

        [Setting("3D (관저·지반고 Z 사용)", "도형", Tip = "해제하면 Z = 0 평면에 그림")]
        public bool Use3d { get; set; } = true;

        [Setting("맨홀 지름 없을 때 (mm)", "도형")]
        public double DefaultManholeMm { get; set; } = 900;

        [Setting("관로 라벨", "라벨", Column = 1)]
        public bool PipeLabel { get; set; } = true;

        [Setting("맨홀 라벨", "라벨", Column = 1)]
        public bool ManholeLabel { get; set; } = true;

        [Setting("문자 높이", "라벨", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.5;

        [Setting("관로 라벨을 관 방향으로", "라벨", Column = 1)]
        public bool AlongPipe { get; set; } = true;

        [Setting("미연결 끝·고립 맨홀 표시", "연결 검사", Column = 1)]
        public bool MarkOpen { get; set; } = true;

        [Setting("표시 레이어", "연결 검사", Column = 1, EnableIf = "MarkOpen", Pick = PickKind.Layer)]
        public string OpenLayer { get; set; } = "DC-관망-미연결";

        [Setting("표시 원 반지름", "연결 검사", Column = 1, EnableIf = "MarkOpen")]
        public double MarkRadius { get; set; } = 2.0;
    }
}

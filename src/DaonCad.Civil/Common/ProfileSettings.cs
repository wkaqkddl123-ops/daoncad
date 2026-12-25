using DaonCad.Core;

namespace DaonCad.Civil
{
    /// <summary>종단 명령들이 같이 쓰는 기본 설정 (측점 구분, 시작 거리, 축척, 소수 자리)</summary>
    public class ProfileBaseSettings
    {
        public const string HScales = "500,600,1000,1200,2000,3000,5000";
        public const string VScales = "100,166.6666667,200,250,300,400,500,1000";

        [Setting("측점 구분", "설정", Radio = true)]
        public StationKind Kind { get; set; } = StationKind.Sta;

        [Setting("시작 거리", "설정", Tip = "종단 시작 측점. 숫자 또는 0+000 형식 (분리 구간 등 0이 아닐 때)")]
        public string StartDistance { get; set; } = "0";

        [Setting("측점 간격", "설정", EnableIf = "Kind=No", Tip = "NO 측점일 때 번호 하나의 거리")]
        public double NoInterval { get; set; } = 20;

        [Setting("H 축척", "설정", Options = HScales)]
        public double HScale { get; set; } = 1000;

        [Setting("V 축척", "설정", Options = VScales, Tip = "166.6666667 = EL 10m가 도면 60일 때 (10/60×1000)")]
        public double VScale { get; set; } = 200;

        [Setting("소수 자리", "설정")]
        public int Decimals { get; set; } = 3;

        public double StartDist() => Station.Parse(StartDistance, Kind, NoInterval) ?? 0;

        public string Sta(double dist, bool prefix = true) => Station.Format(dist, Kind, NoInterval, 3, prefix);

        public double? ParseSta(string text) => Station.Parse(text, Kind, NoInterval);

        public ProfileFrame NewFrame(double originX) =>
            new ProfileFrame(HScale, VScale) { OriginX = originX, OriginSta = StartDist() };
    }

    /// <summary>찾은 값 표기 방향 (평면 선형)</summary>
    public enum MarkTextDir
    {
        [Label("선형 진행 방향")] Along,
        [Label("선형에 수직")] Perpendicular,
    }
}

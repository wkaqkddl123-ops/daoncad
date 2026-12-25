using DaonCad.Core;

namespace DaonCad.Civil
{
    /// <summary>
    /// 종단면도의 도면 좌표 ↔ (누가거리, EL) 변환.
    /// 축척 1000이면 도면 1 = 1m. V=166.6666667은 EL 10m가 도면 60이 되는 축척 (10/60×1000).
    /// </summary>
    public sealed class ProfileFrame
    {
        public double HScale { get; }
        public double VScale { get; }

        /// <summary>OriginSta 누가거리가 놓인 도면 X</summary>
        public double OriginX { get; set; }
        public double OriginSta { get; set; }

        /// <summary>RefEl 높이가 놓인 도면 Y</summary>
        public double RefY { get; set; }
        public double RefEl { get; set; }

        public ProfileFrame(double hScale, double vScale)
        {
            HScale = hScale;
            VScale = vScale;
        }

        public double X(double sta) => OriginX + (sta - OriginSta) * 1000.0 / HScale;
        public double Sta(double x) => OriginSta + (x - OriginX) * HScale / 1000.0;
        public double Y(double el) => RefY + (el - RefEl) * 1000.0 / VScale;
        public double El(double y) => RefEl + (y - RefY) * VScale / 1000.0;

        /// <summary>도면 길이 → 실제 길이</summary>
        public double RealDx(double dx) => dx * HScale / 1000.0;
        public double RealDy(double dy) => dy * VScale / 1000.0;

        /// <summary>
        /// "EL 계산 기준점 지정" → "지정한 점의 EL 값 문자 선택 또는 [값 입력(E)]". 취소하면 false.
        /// </summary>
        public bool AskElReference()
        {
            var p = Acad.GetPoint("EL 계산 기준점 지정 (축척 막대 값 위치, 세로선 하단 등): ");
            if (p == null) return false;
            var el = Acad.GetNumberFromTextOrInput("지정한 점의 EL 값 문자 선택");
            if (el == null) return false;
            RefY = p.Value.Y;
            RefEl = el.Value;
            return true;
        }
    }
}

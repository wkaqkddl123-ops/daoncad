using System;
using System.Collections.Generic;
using System.Globalization;

namespace DaonCad.Civil.Pipe
{
    /// <summary>
    /// 표준 곡관(엘보) 규격 종류
    /// </summary>
    public enum PipeElbowType
    {
        None = 0,
        Elbow11_25 = 11, // 11.25도
        Elbow22_5 = 22,  // 22.5도
        Elbow45 = 45,    // 45도
        Elbow90 = 90,    // 90도
        Custom = 999     // 기타 특수 곡관
    }

    /// <summary>
    /// 산출된 곡관 굴곡점 정보
    /// </summary>
    public sealed class PipeBendPoint
    {
        public int VertexIndex { get; set; }
        public Pt2 Position { get; set; }
        public double DeflectionAngleDeg { get; set; }
        public PipeElbowType ElbowType { get; set; }
        public string LabelText { get; set; } = "";
    }

    /// <summary>
    /// 맨홀 라벨 정보
    /// </summary>
    public sealed class ManholeLabelInfo
    {
        public string ManholeId { get; set; } = "";
        public Pt2 Position { get; set; }
        public double GroundElev { get; set; }
        public double InvertElev { get; set; }
        public double Depth => Math.Max(0.0, GroundElev - InvertElev);
        public string FormattedText => $"{ManholeId}\nGL: {GroundElev:F2}\nIL: {InvertElev:F2}\nH: {Depth:F2}";
    }

    /// <summary>
    /// 관로 구간 라벨 정보
    /// </summary>
    public sealed class PipeSpanLabelInfo
    {
        public Pt2 StartPoint { get; set; }
        public Pt2 EndPoint { get; set; }
        public Pt2 MidPoint => new Pt2((StartPoint.X + EndPoint.X) * 0.5, (StartPoint.Y + EndPoint.Y) * 0.5);
        public double DiameterMm { get; set; }
        public double Length { get; set; }
        public double SlopePercent { get; set; }
        public string PipeMaterial { get; set; } = "DCIP";
        public string FormattedText => $"D={DiameterMm:F0} L={Length:F1}m S={SlopePercent:F2}%";
    }

    /// <summary>
    /// 평면도 맨홀 및 곡관(엘보) 자동 라벨링 연산 엔진
    /// </summary>
    public static class PipeLabelEngine
    {
        /// <summary>
        /// 폴리선 정점들의 꺾임각을 자동 계산하여 표준 곡관(엘보) 목록 산출
        /// </summary>
        public static List<PipeBendPoint> DetectElbowBends(IReadOnlyList<Pt2> points, double toleranceDeg = 4.0)
        {
            var bends = new List<PipeBendPoint>();
            if (points == null || points.Count < 3) return bends;

            for (int i = 1; i < points.Count - 1; i++)
            {
                var v1 = (points[i] - points[i - 1]).GetNormal();
                var v2 = (points[i + 1] - points[i]).GetNormal();

                if (v1.Length < 1e-4 || v2.Length < 1e-4) continue;

                double dot = Math.Max(-1.0, Math.Min(1.0, v1.DotProduct(v2)));
                double angleRad = Math.Acos(dot);
                double angleDeg = angleRad * (180.0 / Math.PI);

                if (angleDeg < 2.5) continue;

                var elbowType = MatchStandardElbow(angleDeg, toleranceDeg);
                string text = FormatElbowLabel(elbowType, angleDeg);

                bends.Add(new PipeBendPoint
                {
                    VertexIndex = i,
                    Position = points[i],
                    DeflectionAngleDeg = Math.Round(angleDeg, 2),
                    ElbowType = elbowType,
                    LabelText = text
                });
            }

            return bends;
        }

        /// <summary>
        /// 꺾임각에 가장 근접한 표준 곡관 규격 매칭
        /// </summary>
        public static PipeElbowType MatchStandardElbow(double angleDeg, double toleranceDeg)
        {
            if (Math.Abs(angleDeg - 11.25) <= toleranceDeg) return PipeElbowType.Elbow11_25;
            if (Math.Abs(angleDeg - 22.5) <= toleranceDeg) return PipeElbowType.Elbow22_5;
            if (Math.Abs(angleDeg - 45.0) <= toleranceDeg) return PipeElbowType.Elbow45;
            if (Math.Abs(angleDeg - 90.0) <= toleranceDeg) return PipeElbowType.Elbow90;
            return PipeElbowType.Custom;
        }

        /// <summary>
        /// 곡관 라벨 텍스트 서식화
        /// </summary>
        public static string FormatElbowLabel(PipeElbowType elbowType, double angleDeg)
        {
            switch (elbowType)
            {
                case PipeElbowType.Elbow11_25: return "11.25° 곡관";
                case PipeElbowType.Elbow22_5: return "22.5° 곡관";
                case PipeElbowType.Elbow45: return "45° 곡관";
                case PipeElbowType.Elbow90: return "90° 곡관";
                default: return $"{angleDeg:F1}° 이형곡관";
            }
        }

        /// <summary>
        /// 맨홀 위치별 지시선 텍스트 위치 오프셋 계산 (도면 겹침 방지)
        /// </summary>
        public static Pt2 CalculateLeaderTarget(Pt2 manholePos, int manholeIndex, double leaderDist = 3.5)
        {
            int quadrant = manholeIndex % 4;
            double angleRad = (quadrant * 90.0 + 45.0) * (Math.PI / 180.0);
            return new Pt2(
                manholePos.X + Math.Cos(angleRad) * leaderDist,
                manholePos.Y + Math.Sin(angleRad) * leaderDist);
        }
    }
}

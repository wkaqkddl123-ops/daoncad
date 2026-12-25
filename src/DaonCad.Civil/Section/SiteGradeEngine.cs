using System;
using System.Collections.Generic;
using System.Linq;
using DaonCad.Civil.Pipe;

namespace DaonCad.Civil.Section
{
    /// <summary>
    /// 단지 계획고 유형
    /// </summary>
    public enum SiteGradeKind
    {
        Flat,       // 수평면 계획고
        Sloped,     // 경사면 계획고 (기준점 + X/Y 구배)
        MultiLevel  // 다단 계단식 계획고
    }

    /// <summary>
    /// 단지 다단설계 파라미터
    /// </summary>
    public sealed class SiteGradeParams
    {
        public SiteGradeKind Kind { get; set; } = SiteGradeKind.Flat;
        public double BaseElev { get; set; } = 50.0;             // 기준 계획고 (수평면 또는 기준점 EL)
        public Pt2 BasePoint { get; set; } = new Pt2(0, 0);       // 경사면 기준점
        public double SlopeXPercent { get; set; } = 0.0;          // X방향 종구배 (%)
        public double SlopeYPercent { get; set; } = 0.0;          // Y방향 횡구배 (%)
        public double NaturalGroundElev { get; set; } = 45.0;     // 평균 자연지반고

        public double CutSlope { get; set; } = 1.0;               // 절토 구배 (1:1.0)
        public double FillSlope { get; set; } = 1.5;              // 성토 구배 (1:1.5)
        public double BermHeight { get; set; } = 5.0;             // 소단 기준 높이 (m)
        public double BermWidth { get; set; } = 1.0;              // 소단 폭 (m)
        public double HatchInterval { get; set; } = 5.0;          // 사면 빗금 주표시 간격 (m)
    }

    /// <summary>
    /// 단지 다단설계 산출 결과
    /// </summary>
    public sealed class SiteGradeResult
    {
        public double SiteArea { get; set; }
        public double CutVolume { get; set; }
        public double FillVolume { get; set; }
        public double NetVolume => FillVolume - CutVolume;

        public List<Pt2> DaylightPolygon { get; set; } = new List<Pt2>();
        public List<List<Pt2>> BermPolygons { get; set; } = new List<List<Pt2>>();
        public List<(Pt2 Start, Pt2 End)> SlopeHatches { get; set; } = new List<(Pt2, Pt2)>();

        public int CutSectionCount { get; set; }
        public int FillSectionCount { get; set; }

        public string SummaryText =>
            $"부지면적: {SiteArea:F1}㎡ | 절토: {CutVolume:F1}㎥ | 성토: {FillVolume:F1}㎥ | 순토공: {NetVolume:F1}㎥";
    }

    /// <summary>
    /// 단지 다단설계 원스톱 연산 엔진 (CivilPro 5-01~5-11 벤치마킹)
    /// </summary>
    public static class SiteGradeEngine
    {
        /// <summary>
        /// 부지 임의 좌표 (X, Y)에서의 계획고 산출
        /// </summary>
        public static double GetGradeElev(Pt2 pt, SiteGradeParams p)
        {
            if (p.Kind == SiteGradeKind.Flat)
            {
                return p.BaseElev;
            }
            if (p.Kind == SiteGradeKind.Sloped)
            {
                double dx = pt.X - p.BasePoint.X;
                double dy = pt.Y - p.BasePoint.Y;
                return p.BaseElev + (dx * (p.SlopeXPercent / 100.0)) + (dy * (p.SlopeYPercent / 100.0));
            }
            return p.BaseElev;
        }

        /// <summary>
        /// 단지 경계선 기준 법면, 소단, 토공량 일체형 전개 연산
        /// </summary>
        public static SiteGradeResult Calculate(IReadOnlyList<Pt2> siteBoundary, SiteGradeParams p)
        {
            var res = new SiteGradeResult();
            if (siteBoundary == null || siteBoundary.Count < 3) return res;

            res.SiteArea = PipeOccupyEngine.CalculatePolygonArea(siteBoundary);

            // 1. 각 정점별 계획고 및 원지반고 비교
            var daylightPts = new List<Pt2>();
            var berm1Pts = new List<Pt2>();
            double totalCutH = 0.0;
            double totalFillH = 0.0;

            for (int i = 0; i < siteBoundary.Count; i++)
            {
                var cur = siteBoundary[i];
                var prev = siteBoundary[(i - 1 + siteBoundary.Count) % siteBoundary.Count];
                var next = siteBoundary[(i + 1) % siteBoundary.Count];

                var d1 = (cur - prev).GetNormal();
                var d2 = (next - cur).GetNormal();
                var dir = (d1 + d2).GetNormal();
                if (dir.Length < 1e-4) dir = d1;

                // 외측 법선 벡터 (시계방향 부지 기준 바깥쪽 90도 회전)
                // 만약 반시계라면 (dir.Y, -dir.X), 시계라면 (-dir.Y, dir.X)
                var outNormal = new Pt2(dir.Y, -dir.X);

                double gradeZ = GetGradeElev(cur, p);
                double diffZ = gradeZ - p.NaturalGroundElev; // (+) 성토, (-) 절토

                double slopeRatio = diffZ >= 0 ? p.FillSlope : p.CutSlope;
                double absH = Math.Abs(diffZ);

                if (diffZ < 0) { totalCutH += absH; res.CutSectionCount++; }
                else { totalFillH += absH; res.FillSectionCount++; }

                // 소단 단수 계산
                int bermCount = (p.BermHeight > 0.5) ? (int)(absH / p.BermHeight) : 0;
                double totalOffset = (absH * slopeRatio) + (bermCount * p.BermWidth);

                // 원지반 교차점 (Daylight point)
                var dlPt = cur + outNormal * totalOffset;
                daylightPts.Add(dlPt);

                // 1단 소단점 (소단이 발생하는 경우)
                if (bermCount > 0)
                {
                    double bermOffset = (p.BermHeight * slopeRatio);
                    berm1Pts.Add(cur + outNormal * bermOffset);
                }
            }

            res.DaylightPolygon = daylightPts;
            if (berm1Pts.Count == siteBoundary.Count)
            {
                res.BermPolygons.Add(berm1Pts);
            }

            // 2. 사면 해칭(주표시/보조표시) 선분 생성
            for (int i = 0; i < siteBoundary.Count; i++)
            {
                var p1 = siteBoundary[i];
                var p2 = siteBoundary[(i + 1) % siteBoundary.Count];
                var dl1 = daylightPts[i];
                var dl2 = daylightPts[(i + 1) % siteBoundary.Count];

                double segLen = p1.DistanceTo(p2);
                int steps = Math.Max(1, (int)(segLen / Math.Max(1.0, p.HatchInterval)));

                for (int s = 0; s <= steps; s++)
                {
                    double t = (double)s / steps;
                    var ptTop = new Pt2(p1.X + (p2.X - p1.X) * t, p1.Y + (p2.Y - p1.Y) * t);
                    var ptBottom = new Pt2(dl1.X + (dl2.X - dl1.X) * t, dl1.Y + (dl2.Y - dl1.Y) * t);

                    // 빗금 방향 (상단에서 하단으로)
                    res.SlopeHatches.Add((ptTop, ptBottom));
                }
            }

            // 3. 토공 체적 근사 계산 (단면적평균법 / 각주공식)
            int n = siteBoundary.Count;
            double avgCutH = res.CutSectionCount > 0 ? (totalCutH / n) : 0.0;
            double avgFillH = res.FillSectionCount > 0 ? (totalFillH / n) : 0.0;

            // 부지 면적 비율 배분
            double cutAreaRatio = (double)res.CutSectionCount / n;
            double fillAreaRatio = (double)res.FillSectionCount / n;

            res.CutVolume = Math.Round(res.SiteArea * cutAreaRatio * avgCutH, 1);
            res.FillVolume = Math.Round(res.SiteArea * fillAreaRatio * avgFillH, 1);

            return res;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace DaonCad.Civil.Pipe
{
    /// <summary>검토 결과 판정 수준</summary>
    public enum ReviewSeverity
    {
        Ok,
        Warning,  // 노랑
        Error     // 빨강
    }

    /// <summary>개별 검토 위반 사항</summary>
    public sealed class ReviewFinding
    {
        public string Code { get; set; }        // REVERSE_SLOPE, DIA_REDUCE, INVERT_MISMATCH, MIN_COVER, MIN_SLOPE, MAX_VELOCITY
        public ReviewSeverity Severity { get; set; }
        public string Message { get; set; }
    }

    /// <summary>관망 엔지니어링 검토 엔진. 기준값(최소 토피·구배·유속, 최대 유속)은 명령 설정에서 바꿀 수 있다.</summary>
    public static class PipeNetReviewEngine
    {
        public static double MinCoverStd = 1.0;   // 도로/단지 표준 최소 토피고 (m)
        public static double MinSlopeStd = 0.2;   // 자연유하 최소 구배 (%)
        public static double MinVelocityStd = 0.8;// 하수도 기준 최소 침전방지 유속 (m/s)
        public static double MaxVelocityStd = 3.0;// 최대 마모방지 유속 (m/s)

        public static List<ReviewFinding> ReviewPipe(PipeRecord pipe, double planLength, PipeRecord upstreamPipe = null, PipeRecord downstreamPipe = null)
        {
            var findings = new List<ReviewFinding>();
            if (pipe == null) return findings;

            double slope = PipeNetImport.SlopePct(pipe.StartInvert, pipe.EndInvert, planLength);

            // 1. 역구배 검출 (시점보다 종점이 높아 역류 위험)
            if (slope < 0)
            {
                findings.Add(new ReviewFinding
                {
                    Code = "REVERSE_SLOPE",
                    Severity = ReviewSeverity.Error,
                    Message = $"역구배 발생 (구배: {slope:F3}%, 시점IL: {pipe.StartInvert:F2}m < 종점IL: {pipe.EndInvert:F2}m)"
                });
            }
            else if (slope < MinSlopeStd && planLength > 1.0)
            {
                findings.Add(new ReviewFinding
                {
                    Code = "MIN_SLOPE",
                    Severity = ReviewSeverity.Warning,
                    Message = $"최소 기준구배 미달 (구배: {slope:F3}% < {MinSlopeStd:F1}%)"
                });
            }

            // 2. 하류 관경 감소 검출
            if (downstreamPipe != null && pipe.DiameterMm.HasValue && downstreamPipe.DiameterMm.HasValue)
            {
                if (downstreamPipe.DiameterMm.Value < pipe.DiameterMm.Value)
                {
                    findings.Add(new ReviewFinding
                    {
                        Code = "DIA_REDUCE",
                        Severity = ReviewSeverity.Warning,
                        Message = $"하류 관경 감소 (현재: D{pipe.DiameterMm.Value:0}mm -> 하류 {downstreamPipe.PipeId}: D{downstreamPipe.DiameterMm.Value:0}mm)"
                    });
                }
            }

            // 3. 맨홀 연결 표고 불일치 검출 (하류 관로의 시작 관저고가 현재 관로의 끝 관저고보다 높아서 역단차 발생)
            if (downstreamPipe != null)
            {
                if (downstreamPipe.StartInvert > pipe.EndInvert + 0.005)
                {
                    findings.Add(new ReviewFinding
                    {
                        Code = "INVERT_MISMATCH",
                        Severity = ReviewSeverity.Error,
                        Message = $"맨홀 내 관저고 역단차 (현재끝: {pipe.EndInvert:F2}m < 하류시작: {downstreamPipe.StartInvert:F2}m)"
                    });
                }
            }

            // 4. 최소 토피고 판정 (1.0m 미만)
            if (pipe.CoverStart.HasValue && pipe.CoverStart.Value < MinCoverStd)
            {
                findings.Add(new ReviewFinding
                {
                    Code = "MIN_COVER",
                    Severity = ReviewSeverity.Warning,
                    Message = $"시점부 최소 토피고 미달 (토피: {pipe.CoverStart.Value:F2}m < {MinCoverStd:F1}m)"
                });
            }
            if (pipe.CoverEnd.HasValue && pipe.CoverEnd.Value < MinCoverStd)
            {
                findings.Add(new ReviewFinding
                {
                    Code = "MIN_COVER",
                    Severity = ReviewSeverity.Warning,
                    Message = $"종점부 최소 토피고 미달 (토피: {pipe.CoverEnd.Value:F2}m < {MinCoverStd:F1}m)"
                });
            }

            // 5. 유속 검토
            if (pipe.Velocity.HasValue)
            {
                if (pipe.Velocity.Value < MinVelocityStd)
                {
                    findings.Add(new ReviewFinding
                    {
                        Code = "MIN_VELOCITY",
                        Severity = ReviewSeverity.Warning,
                        Message = $"최소 침전방지 유속 미달 (유속: {pipe.Velocity.Value:F2}m/s < {MinVelocityStd:F1}m/s)"
                    });
                }
                else if (pipe.Velocity.Value > MaxVelocityStd)
                {
                    findings.Add(new ReviewFinding
                    {
                        Code = "MAX_VELOCITY",
                        Severity = ReviewSeverity.Warning,
                        Message = $"최대 마모허용 유속 초과 (유속: {pipe.Velocity.Value:F2}m/s > {MaxVelocityStd:F1}m/s)"
                    });
                }
            }

            return findings;
        }

        /// <summary>수정 이력 로그 CSV 기록</summary>
        public static string ExportAuditLog(IEnumerable<(string PipeId, string Property, string OldVal, string NewVal, string UserTime)> history)
        {
            var sb = new StringBuilder();
            sb.AppendLine("일시,관로ID,변경속성,기존값,변경값");
            foreach (var h in history)
            {
                sb.AppendLine($"{h.UserTime},{h.PipeId},{h.Property},{h.OldVal},{h.NewVal}");
            }
            return sb.ToString();
        }
    }
}

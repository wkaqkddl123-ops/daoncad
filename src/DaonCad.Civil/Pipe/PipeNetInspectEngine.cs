using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace DaonCad.Civil.Pipe
{
    /// <summary>
    /// 관망 도면 객체와 Excel/수리계산 데이터 간 상호 검토 및 이상 구간 검출 엔진
    /// </summary>
    public static class PipeNetInspectEngine
    {
        public sealed class PipeInspectItem
        {
            public string Handle { get; set; } = "";
            public string PipeId { get; set; } = "";
            public string FromMh { get; set; } = "";
            public string ToMh { get; set; } = "";
            public (double X, double Y, double Z) StartPt { get; set; }
            public (double X, double Y, double Z) EndPt { get; set; }
            public double PlanLength { get; set; }
            public double StartInvert { get; set; }
            public double EndInvert { get; set; }
            public double? DiameterMm { get; set; }
            public string Material { get; set; } = "";
            public double SlopePercent { get; set; }
            public double? GroundStart { get; set; }
            public double? GroundEnd { get; set; }
            public double? Velocity { get; set; }
            public ReviewSeverity Severity { get; set; } = ReviewSeverity.Ok;
            public List<ReviewFinding> Findings { get; set; } = new List<ReviewFinding>();

            // 엑셀 대조 필드
            public bool ExistsInExcel { get; set; } = true;
            public string ExcelDiffMessage { get; set; } = "";
        }

        public sealed class PipeExcelData
        {
            public string PipeId { get; set; } = "";
            public double? DiameterMm { get; set; }
            public double? SlopePercent { get; set; }
            public double? FlowRate { get; set; }
            public double? Velocity { get; set; }
            public double? StartInvert { get; set; }
            public double? EndInvert { get; set; }
        }

        public sealed class InspectSummary
        {
            public int TotalPipes { get; set; }
            public int OkCount { get; set; }
            public int WarningCount { get; set; }
            public int ErrorCount { get; set; }
            public List<PipeInspectItem> DefectItems => Items.Where(x => x.Severity != ReviewSeverity.Ok).ToList();
            public List<PipeInspectItem> Items { get; set; } = new List<PipeInspectItem>();
            /// <summary>엑셀(수리계산)에는 있는데 도면에 없는 관로 ID</summary>
            public List<string> ExcelOnlyIds { get; set; } = new List<string>();
        }

        /// <summary>
        /// 도면 관로 목록을 공간 좌표(위상 연결) 기반으로 분석하고 4대 스마트 엔지니어링 검토 수행
        /// </summary>
        public static InspectSummary InspectPipes(List<PipeInspectItem> pipes) => InspectPipes(pipes, 0.05);

        /// <summary>tol: 끝점-시점 공간 연결 허용오차 (맨홀 ID가 있으면 ID로 먼저 연결)</summary>
        public static InspectSummary InspectPipes(List<PipeInspectItem> pipes, double tol)
        {
            var summary = new InspectSummary { TotalPipes = pipes.Count, Items = pipes };
            tol = Math.Max(1e-6, tol);

            for (int i = 0; i < pipes.Count; i++)
            {
                var cur = pipes[i];

                // 하류 관로 찾기: 종점맨홀 == 하류 시점맨홀, 없으면 현재 끝점 == 하류 시작점
                PipeInspectItem down = null;
                if (!string.IsNullOrWhiteSpace(cur.ToMh))
                    down = pipes.FirstOrDefault(o => !ReferenceEquals(o, cur) && string.Equals(o.FromMh, cur.ToMh, StringComparison.OrdinalIgnoreCase));
                for (int j = 0; j < pipes.Count && down == null; j++)
                {
                    if (i == j) continue;
                    var other = pipes[j];
                    double dist = Math.Sqrt(Math.Pow(cur.EndPt.X - other.StartPt.X, 2) + Math.Pow(cur.EndPt.Y - other.StartPt.Y, 2));
                    if (dist <= tol)
                    {
                        down = other;
                        break;
                    }
                }

                var record = new PipeRecord
                {
                    PipeId = cur.PipeId,
                    StartInvert = cur.StartInvert,
                    EndInvert = cur.EndInvert,
                    DiameterMm = cur.DiameterMm,
                    Material = cur.Material,
                    GroundStart = cur.GroundStart,
                    GroundEnd = cur.GroundEnd,
                    Velocity = cur.Velocity
                };

                PipeRecord downRecord = null;
                if (down != null)
                {
                    downRecord = new PipeRecord
                    {
                        PipeId = down.PipeId,
                        StartInvert = down.StartInvert,
                        EndInvert = down.EndInvert,
                        DiameterMm = down.DiameterMm
                    };
                }

                var findings = PipeNetReviewEngine.ReviewPipe(record, cur.PlanLength, downstreamPipe: downRecord);
                cur.Findings = findings;

                if (findings.Any(f => f.Severity == ReviewSeverity.Error))
                {
                    cur.Severity = ReviewSeverity.Error;
                    summary.ErrorCount++;
                }
                else if (findings.Any(f => f.Severity == ReviewSeverity.Warning))
                {
                    cur.Severity = ReviewSeverity.Warning;
                    summary.WarningCount++;
                }
                else
                {
                    cur.Severity = ReviewSeverity.Ok;
                    summary.OkCount++;
                }
            }

            return summary;
        }

        /// <summary>
        /// 도면 관로 검토 결과와 외부 Excel/수리계산 데이터 간 상호 대조
        /// </summary>
        public static void CompareWithExcel(InspectSummary summary, List<PipeExcelData> excelList)
        {
            var excelMap = new Dictionary<string, PipeExcelData>(StringComparer.OrdinalIgnoreCase);
            foreach (var ex in excelList)
            {
                if (!string.IsNullOrWhiteSpace(ex.PipeId))
                    excelMap[ex.PipeId] = ex;
            }

            foreach (var item in summary.Items)
            {
                if (string.IsNullOrWhiteSpace(item.PipeId) || !excelMap.TryGetValue(item.PipeId, out var exData))
                {
                    item.ExistsInExcel = false;
                    item.ExcelDiffMessage = "Excel 수리계산 데이터에 해당 관로 ID 없음";
                    if (item.Severity == ReviewSeverity.Ok)
                    {
                        item.Severity = ReviewSeverity.Warning;
                        summary.OkCount--;
                        summary.WarningCount++;
                    }
                    continue;
                }

                var diffs = new List<string>();
                if (exData.DiameterMm.HasValue && item.DiameterMm.HasValue)
                {
                    if (Math.Abs(exData.DiameterMm.Value - item.DiameterMm.Value) > 1.0)
                        diffs.Add($"관경 불일치(도면: D{item.DiameterMm.Value:0} vs 엑셀: D{exData.DiameterMm.Value:0})");
                }

                if (exData.StartInvert.HasValue)
                {
                    if (Math.Abs(exData.StartInvert.Value - item.StartInvert) > 0.05)
                        diffs.Add($"시점IL 차이(도면: {item.StartInvert:F2} vs 엑셀: {exData.StartInvert.Value:F2})");
                }

                if (exData.EndInvert.HasValue)
                {
                    if (Math.Abs(exData.EndInvert.Value - item.EndInvert) > 0.05)
                        diffs.Add($"종점IL 차이(도면: {item.EndInvert:F2} vs 엑셀: {exData.EndInvert.Value:F2})");
                }

                if (exData.SlopePercent.HasValue && item.PlanLength > 1.0)
                {
                    // 엑셀 구배가 ‰ 로 적힌 경우(값이 10배 이상) 보정하지 않고 그대로 비교 — 0.05%p 넘게 다르면 표시
                    if (Math.Abs(exData.SlopePercent.Value - item.SlopePercent) > 0.05)
                        diffs.Add($"구배 차이(도면: {item.SlopePercent:F3}% vs 엑셀: {exData.SlopePercent.Value:F3}%)");
                }

                if (exData.Velocity.HasValue)
                {
                    double v = exData.Velocity.Value;
                    if (v < PipeNetReviewEngine.MinVelocityStd || v > PipeNetReviewEngine.MaxVelocityStd)
                    {
                        item.Findings.Add(new ReviewFinding
                        {
                            Code = v < PipeNetReviewEngine.MinVelocityStd ? "MIN_VELOCITY" : "MAX_VELOCITY",
                            Severity = ReviewSeverity.Warning,
                            Message = $"수리계산 유속 {v:F2}m/s 허용범위({PipeNetReviewEngine.MinVelocityStd:F1}~{PipeNetReviewEngine.MaxVelocityStd:F1}) 벗어남"
                        });
                        if (item.Severity == ReviewSeverity.Ok) { item.Severity = ReviewSeverity.Warning; summary.OkCount--; summary.WarningCount++; }
                    }
                }

                if (diffs.Count > 0)
                {
                    item.ExcelDiffMessage = string.Join("; ", diffs);
                    item.Findings.Add(new ReviewFinding
                    {
                        Code = "EXCEL_MISMATCH",
                        Severity = ReviewSeverity.Warning,
                        Message = item.ExcelDiffMessage
                    });
                    if (item.Severity == ReviewSeverity.Ok)
                    {
                        item.Severity = ReviewSeverity.Warning;
                        summary.OkCount--;
                        summary.WarningCount++;
                    }
                }
            }
            var drawingIds = new HashSet<string>(summary.Items.Select(x => x.PipeId ?? ""), StringComparer.OrdinalIgnoreCase);
            summary.ExcelOnlyIds = excelMap.Keys.Where(k => !drawingIds.Contains(k)).OrderBy(k => k).ToList();
        }

        /// <summary>
        /// 검토 보고서 CSV 문자열 생성
        /// </summary>
        public static string ExportToCsv(InspectSummary summary)
        {
            var sb = new StringBuilder();
            sb.AppendLine("[관망 3D 및 수리계산 스마트 검토 보고서]");
            sb.AppendLine($"총 관로 수,{summary.TotalPipes}");
            sb.AppendLine($"정상(OK),{summary.OkCount}");
            sb.AppendLine($"경고(주의),{summary.WarningCount}");
            sb.AppendLine($"오류(결함),{summary.ErrorCount}");
            sb.AppendLine();

            sb.AppendLine("연번,관로ID,상태,연장(m),관경(mm),구배(%),시점IL(m),종점IL(m),결함/경고사유,Excel대조결과");
            int idx = 1;
            foreach (var p in summary.Items)
            {
                string status = p.Severity == ReviewSeverity.Error ? "오류(결함)" : (p.Severity == ReviewSeverity.Warning ? "경고" : "정상");
                string msg = string.Join(" | ", p.Findings.Select(f => f.Message));
                sb.AppendLine($"{idx++},{p.PipeId},{status},{p.PlanLength:F2},{p.DiameterMm?.ToString("F0") ?? "-"},{p.SlopePercent:F3},{p.StartInvert:F2},{p.EndInvert:F2},\"{msg}\",\"{p.ExcelDiffMessage}\"");
            }

            if (summary.ExcelOnlyIds.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("엑셀에만 있는 관로(도면 누락)," + summary.ExcelOnlyIds.Count);
                foreach (var id in summary.ExcelOnlyIds) sb.AppendLine("," + id);
            }

            return sb.ToString();
        }
    }
}

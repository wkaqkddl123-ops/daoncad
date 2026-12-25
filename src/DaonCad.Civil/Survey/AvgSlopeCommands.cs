using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.Civil.Terrain;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.AvgSlopeCommands))]

namespace DaonCad.Civil.Survey
{
    /// <summary>산정부·산자락하단부·최고저점 도면 마커 세부옵션 (AVGSLPREPORT).</summary>
    public sealed class SummitFootMarkupOptions
    {
        public bool DrawMaxPoint = true;   // 최고점(산정부) 마커
        public bool DrawMinPoint = true;   // 최저점(산자락하단부) 마커
        public bool DrawElev50 = true;     // 표고50% 고도선
        public double TextHeight = 2.0;    // 마커·라벨 문자 높이
    }

    public sealed class AvgSlopeReportSettings
    {
        [Setting("사업(지구)명", "조사서", Tip = "CSV·xlsx 조사서 제목에 들어감")]
        public string SiteName { get; set; } = "사업지구";

        [Setting("도면에 분석표", "출력")]
        public bool DrawTable { get; set; } = true;

        [Setting("조사서 CSV 저장", "출력")]
        public bool SaveCsv { get; set; }

        [Setting("조사서 xlsx 저장", "출력")]
        public bool SaveXlsx { get; set; } = true;

        [Setting("표준양식 xlsx 저장", "출력")]
        public bool SaveForm { get; set; }

        [Setting("최고점(산정부) 마커", "도면 마커", Column = 1)]
        public bool MarkMax { get; set; } = true;

        [Setting("최저점(산자락하단부) 마커", "도면 마커", Column = 1)]
        public bool MarkMin { get; set; } = true;

        [Setting("표고 50% 고도선 (삼각망 많으면 오래 걸림)", "도면 마커", Column = 1)]
        public bool MarkElev50 { get; set; }

        [Setting("마커·라벨 문자 높이", "도면 마커", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2.0;
    }

    /// <summary>평균 경사도·표고 분석 및 인허가 표준 보고서 (AVGSLP, AVGSLPREPORT)</summary>
    public sealed class AvgSlopeCommands
    {
        [CommandMethod("DAONCAD", "AVGSLP", CommandFlags.Modal)]
        public void Run()
        {
            var t = AnalyzeSelection();
            if (t.result == null) return;
            var result = t.result;
            var sf = t.sf;

            Acad.Write("\n[평균 경사도·표고 분석 결과]");
            Acad.Write($"\n  가중평균 경사도 : {result.WeightedAvgSlopeDeg:F2}° ({result.WeightedAvgSlopePercent:F2}%)");
            Acad.Write($"\n  최소/최대 경사도 : {result.MinSlopeDeg:F2}° / {result.MaxSlopeDeg:F2}°");
            Acad.Write($"\n  표고 범위 (EL)   : {result.MinElevation:F2}m ~ {result.MaxElevation:F2}m (표고차: {result.ElevationDifference:F2}m)");
            Acad.Write($"\n  가중평균 표고    : {result.AvgElevation:F2}m");
            Acad.Write($"\n  25° 이상 급경사지: {result.Over25DegAreaM2:F1}㎡ ({result.Over25DegRatioPercent:F1}%) -> {(result.IsPermitFeasible ? "인허가 적합" : "재검토 요망")}");
            Acad.Write($"\n  평균경사도 25° 충족: {result.AvgSlopeWithinLimit} | 100㎡·25°이상 40% 충족: {result.Over25AreaWithinLimit}");
            Acad.Write($"\n  종합 판정        : {Verdict(result)}");
            if (sf != null) Acad.Write($"\n  {sf}\n  " + AvgSlopeEngine.SummitFootDisclaimer);
            Acad.Write($"\n  총 분석 면적     : {result.TotalAreaM2:N1}㎡ ({result.TotalAreaPyeong:N1}평)");
        }

        [CommandMethod("DAONCAD", "AVGSLPREPORT", CommandFlags.Modal)]
        public void AvgSlopeReport()
        {
            const string code = "AVGSLPREPORT";
            var o = SettingsStore.Load<AvgSlopeReportSettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "평균경사도 조사서",
                "삼각망으로 평균경사도·표고를 분석해 조사서(표·CSV·xlsx·표준양식)와 산정부·산자락하단부 마커를 만듭니다.", o,
                new[] { new DialogAction("go", "실행") }) == null) return;
            SettingsStore.Save(code, o);
            string site = string.IsNullOrWhiteSpace(o.SiteName) ? "사업지구" : o.SiteName.Trim();
            var t = AnalyzeSelection();
            if (t.result == null) return;
            var result = t.result;
            var sf = t.sf;
            var tin = t.tin;

            Acad.Write("\n========================================================");
            Acad.Write("\n[산지관리법 규격 평균경사도 및 표고분석 조사서]");
            Acad.Write($"\n총 대상면적: {result.TotalAreaM2:F2}㎡ ({result.TotalAreaPyeong:F2}평)");
            Acad.Write($"\n가중평균경사도: {result.WeightedAvgSlopeDeg:F2}° ({result.WeightedAvgSlopePercent:F2}%)");
            Acad.Write($"\n25° 이상 급경사지: {result.Over25DegAreaM2:F2}㎡ ({result.Over25DegRatioPercent:F1}%) -> {(result.IsPermitFeasible ? "적합 (40% 이하)" : "초과 (재검토)")}");
            Acad.Write($"\n평균경사도 25° 충족 {result.AvgSlopeWithinLimit} | 100㎡·25°이상 40% 충족 {result.Over25AreaWithinLimit}");
            Acad.Write($"\n종합 판정: {Verdict(result)}");
            if (sf != null) Acad.Write($"\n{sf}\n" + AvgSlopeEngine.SummitFootDisclaimer);
            Acad.Write("\n--------------------------------------------------------");
            Acad.Write("\n[경사도 등급별 세부 면적 현황]");
            foreach (var g in result.Grades)
            {
                Acad.Write($"\n  {g.Name,-14}: {g.AreaM2,10:F2}㎡ ({g.RatioPercent,5:F1}%) | {g.TriangleCount}개 삼각망");
            }
            Acad.Write("\n========================================================");

            // 도면 내 집계표(CAD Table) 작도 옵션
            var ppr = o.DrawTable ? Acad.Ed.GetPoint(new PromptPointOptions("\n분석표를 삽입할 기준점 지정 (Enter = 건너뜀): ") { AllowNone = true }) : null;
            if (ppr != null && ppr.Status == PromptStatus.OK)
            {
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, "DC-토목-표", 7);
                    var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);

                    var tbl = new Table();
                    tbl.SetSize(result.Grades.Count + 4, 4);
                    tbl.Position = ppr.Value;
                    tbl.Layer = "DC-토목-표";

                    // 제목행
                    tbl.Cells[0, 0].TextString = "평균경사도 분석표 (산지관리법 규격)";
                    tbl.MergeCells(CellRange.Create(tbl, 0, 0, 0, 3));

                    // 헤더행
                    tbl.Cells[1, 0].TextString = "경사도 구분";
                    tbl.Cells[1, 1].TextString = "면적(㎡)";
                    tbl.Cells[1, 2].TextString = "면적(평)";
                    tbl.Cells[1, 3].TextString = "구성비(%)";

                    // 데이터행
                    for (int i = 0; i < result.Grades.Count; i++)
                    {
                        var g = result.Grades[i];
                        int r = i + 2;
                        tbl.Cells[r, 0].TextString = g.Name;
                        tbl.Cells[r, 1].TextString = g.AreaM2.ToString("F2");
                        tbl.Cells[r, 2].TextString = g.AreaPyeong.ToString("F2");
                        tbl.Cells[r, 3].TextString = g.RatioPercent.ToString("F1") + "%";
                    }

                    // 합계행
                    int sumRow = result.Grades.Count + 2;
                    tbl.Cells[sumRow, 0].TextString = "합계";
                    tbl.Cells[sumRow, 1].TextString = result.TotalAreaM2.ToString("F2");
                    tbl.Cells[sumRow, 2].TextString = result.TotalAreaPyeong.ToString("F2");
                    tbl.Cells[sumRow, 3].TextString = "100.0%";

                    // 가중평균행
                    int avgRow = result.Grades.Count + 3;
                    tbl.Cells[avgRow, 0].TextString = "가중평균경사도";
                    tbl.Cells[avgRow, 1].TextString = $"{result.WeightedAvgSlopeDeg:F2}° ({result.WeightedAvgSlopePercent:F2}%)";
                    tbl.MergeCells(CellRange.Create(tbl, avgRow, 1, avgRow, 3));

                    tbl.GenerateLayout();
                    btr.AppendEntity(tbl);
                    global::DaonCad.Core.AnnotationFont.Register(tr, tbl, true);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write("\n도면에 평균경사도 분석표 작도 완료.");
                }
            }

            if (o.SaveCsv)
            {
                string csvPath = DaonCad.Civil.Section.Tables.PickSaveFile("평균경사도 조사서 CSV 저장", "CSV 파일 (*.csv)|*.csv", "평균경사도조사서.csv");
                if (!string.IsNullOrWhiteSpace(csvPath))
                {
                    File.WriteAllText(csvPath, AvgSlopeEngine.ExportToCsv(result, site, sf), new UTF8Encoding(true));
                    Acad.Write($"\n조사서 CSV 저장: {csvPath}");
                }
            }
            if (o.SaveXlsx)
            {
                string xlsxPath = DaonCad.Civil.Section.Tables.PickSaveFile("평균경사도 조사서(.xlsx) 저장", "Excel 파일 (*.xlsx)|*.xlsx", "평균경사도조사서.xlsx");
                if (!string.IsNullOrWhiteSpace(xlsxPath))
                    Acad.Write(AvgSlopeEngine.ExportToXlsx(xlsxPath, result, site, sf) ? $"\n조사서 .xlsx 저장: {xlsxPath}" : "\n.xlsx 저장에 실패했습니다 (파일이 열려 있는지 확인).");
            }
            if (o.SaveForm)
            {
                string formPath = DaonCad.Civil.Section.Tables.PickSaveFile("평균경사도 조사서 표준양식(.xlsx) 저장", "Excel 파일 (*.xlsx)|*.xlsx", "평균경사도조사서_표준양식.xlsx");
                if (!string.IsNullOrWhiteSpace(formPath))
                    Acad.Write(AvgSlopeEngine.ExportToXlsxStandardForm(formPath, result, site, sf) ? $"\n표준양식 .xlsx 저장: {formPath}" : "\n표준양식 .xlsx 저장에 실패했습니다.");
            }
            if (sf != null && (o.MarkMax || o.MarkMin || o.MarkElev50))
            {
                var mo = new SummitFootMarkupOptions { DrawMaxPoint = o.MarkMax, DrawMinPoint = o.MarkMin, DrawElev50 = o.MarkElev50, TextHeight = o.TextHeight > 0 ? o.TextHeight : 2.0 };
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    DrawSummitFootMarkup(tr, tin, sf, mo);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
        }

        private static void DrawMarkerSymbol(BlockTableRecord btr, Transaction tr, Point3d p, double th, bool up)
        {
            // ▲(상향)/▼(하향) 삼각 심볼을 문자높이 비례로 작도
            double s = th * 1.1;
            var pts = new Point3dCollection();
            if (up) { pts.Add(new Point3d(p.X, p.Y + s, p.Z)); pts.Add(new Point3d(p.X - s * 0.6, p.Y - s * 0.6, p.Z)); pts.Add(new Point3d(p.X + s * 0.6, p.Y - s * 0.6, p.Z)); }
            else { pts.Add(new Point3d(p.X, p.Y - s, p.Z)); pts.Add(new Point3d(p.X - s * 0.6, p.Y + s * 0.6, p.Z)); pts.Add(new Point3d(p.X + s * 0.6, p.Y + s * 0.6, p.Z)); }
            var pl = new Polyline3d(Poly3dType.SimplePoly, pts, true) { Layer = "DC-산정부" };
            btr.AppendEntity(pl); global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
        }

        private static void DrawMarkerLabel(BlockTableRecord btr, Transaction tr, Point3d p, string label, double th, int row)
        {
            var t = new DBText
            {
                TextString = label,
                Position = new Point3d(p.X + th, p.Y - (row * th * 1.5), p.Z),
                Height = th,
                Layer = "DC-산정부"
            };
            btr.AppendEntity(t); global::DaonCad.Core.AnnotationFont.Register(tr, t, true);
        }

        /// <summary>산정부·산자락하단부·최고저점 마커와 표고50% 고도선(TIN 등고선)을 옵션에 따라 도면에 작도한다.</summary>
        private static void DrawSummitFootMarkup(Transaction tr, Tin tin, AvgSlopeEngine.SummitFootResult sf, SummitFootMarkupOptions o)
        {
            Acad.EnsureLayer(tr, "DC-표고50%", 8);
            Acad.EnsureLayer(tr, "DC-산정부", 2);
            var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
            double th = o.TextHeight;
            int row = 0;
            var outMsg = new System.Text.StringBuilder("\n도면에");

            // 최고점(산정부) = 사면 최고 봉우리
            if (o.DrawMaxPoint)
            {
                var p = new Point3d(sf.SummitX, sf.SummitY, sf.SummitElevation);
                DrawMarkerSymbol(btr, tr, p, th, true);   // ▲
                var dot = new DBPoint(p) { Layer = "DC-산정부" };
                Acad.Add(tr, dot);
                DrawMarkerLabel(btr, tr, p, $"최고점(산정부) EL {sf.SummitElevation:F2}m", th, row++);
                outMsg.Append(" 최고점");
            }
            // 최저점(산자락하단부) = 사면 최저 골 (임상도 부재 → 삼각망 최저 근사)
            if (o.DrawMinPoint)
            {
                var p = new Point3d(sf.FootX, sf.FootY, sf.FootElevation);
                DrawMarkerSymbol(btr, tr, p, th, false);  // ▼
                var dot = new DBPoint(p) { Layer = "DC-산정부" };
                Acad.Add(tr, dot);
                DrawMarkerLabel(btr, tr, p, $"최저점(산자락하단부) EL {sf.FootElevation:F2}m (근사)", th, row++);
                outMsg.Append(" 최저점");
            }
            // 표고50% 고도선 (산자락하단부 기준 산정부 높이의 50%)
            if (o.DrawElev50)
            {
                var contours = DaonCad.Civil.Terrain.ContourBuilder.Build(tin, new[] { sf.Elevation50PctLine });
                foreach (var cl in contours)
                {
                    var pl = new Polyline3d(Poly3dType.SimplePoly,
                        MakePoint3dCollection(cl.Points, cl.Level), false)
                    { Layer = "DC-표고50%" };
                    Acad.Add(tr, pl);
                }
                outMsg.Append($" 표고50% 고도선(EL {sf.Elevation50PctLine:F2}m)");
            }
            Acad.Write(outMsg.Append(" 마커를 그렸습니다.").ToString());
        }

        private static Point3dCollection MakePoint3dCollection(IReadOnlyList<(double x, double y)> pts, double z)
        {
            var col = new Point3dCollection();
            foreach (var p in pts) col.Add(new Point3d(p.x, p.y, z));
            return col;
        }

        private static string Verdict(AvgSlopeEngine.AvgSlopeReportResult r)
        {
            if (r.IsFullyFeasible) return "기준 충족 (평균경사도 25°·100㎡/40% 모두 충족)";
            if (r.IsReliefEligible) return "완화 심의 검토 대상 (평균 25~27.5°, 면적 40~50% — 위원회 심의)";
            return "기준 미충족 (재검토 요망)";
        }

        private static (AvgSlopeEngine.AvgSlopeReportResult result, AvgSlopeEngine.SummitFootResult sf, Tin tin) AnalyzeSelection()
        {
            ObjectId[] ids;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                ids = TerrainSource.SelectFaces("지표면 삼각망(3D면) 선택: ");
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            if (ids == null) return (null, null, null);

            Tin tin;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                tin = TerrainSource.FromFaces(tr, ids);

            if (tin.TriangleCount == 0)
            {
                Acad.Write("\n삼각망이 없습니다.");
                return (null, null, null);
            }

            var list = new List<AvgSlopeEngine.TriangleMeshInput>();
            for (int t = 0; t < tin.TriangleCount; t++)
            {
                int a = tin.Triangles[3 * t], b = tin.Triangles[3 * t + 1], c = tin.Triangles[3 * t + 2];
                double xa = tin.X[a] + tin.OriginX, ya = tin.Y[a] + tin.OriginY, za = tin.Z[a];
                double xb = tin.X[b] + tin.OriginX, yb = tin.Y[b] + tin.OriginY, zb = tin.Z[b];
                double xc = tin.X[c] + tin.OriginX, yc = tin.Y[c] + tin.OriginY, zc = tin.Z[c];

                list.Add(new AvgSlopeEngine.TriangleMeshInput
                {
                    P1 = (xa, ya, za),
                    P2 = (xb, yb, zb),
                    P3 = (xc, yc, zc)
                });
            }

            return (AvgSlopeEngine.Analyze(list), AvgSlopeEngine.AnalyzeSummitAndFoot(list), tin);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Terrain.TerrainAnalysisCommands))]

namespace DaonCad.Civil.Terrain
{
    public sealed class ZoneSlopeSettings
    {
        [Setting("조례 지역 (비우면 전국 25°/40%)", "기준", Tip = "예: 강원, 영주, 김포, 인구감소")]
        public string Region { get; set; } = "";

        [Setting("구역 이름 문자 레이어 (비우면 전체)", "구역", Pick = PickKind.Layer, Tip = "구역 안 문자를 구역 이름으로. 없으면 '구역 1, 2…'")]
        public string NameLayers { get; set; } = "";

        [Setting("구역 안 문자를 이름으로", "구역")]
        public bool NameFromText { get; set; } = true;

        [Setting("표 문자 높이", "출력", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2.5;

        [Setting("xlsx 파일 저장", "출력", Column = 1)]
        public bool SaveXlsx { get; set; }

        [Setting("엑셀로 내보내기", "출력", Column = 1)]
        public bool ToExcel { get; set; }
    }

    // ── 4. 산지 태양광 경사도 분석 설정 ──────────────────────────

    public sealed class SlopeAnalysisSettings
    {
        [Setting("분석 격자 크기 (m)", "설정", Tip = "산지관리법 표준: 10m")]
        public double GridSize { get; set; } = 10.0;

        [Setting("경사 등급 경계각 (도 °, 쉼표 구분)", "설정", Tip = "기본: 10, 15, 20, 25 (5개 구간)")]
        public string GradeLimits { get; set; } = "10, 15, 20, 25";

        [Setting("격자별 색상 면 작도", "도면 표기")]
        public bool DrawHatch { get; set; } = true;

        [Setting("경사도 통계표 도면 삽입", "도면 표기")]
        public bool DrawTable { get; set; } = true;

        [Setting("표 문자 높이 (m)", "도면 표기")]
        public double TextHeight { get; set; } = 2.5;

        [Setting("같은 레이어의 지난 결과 지우기", "도면 표기", Tip = "다시 실행할 때 겹쳐 그려지지 않게")]
        public bool ClearPrevious { get; set; } = true;

        [Setting("통계를 엑셀로도", "도면 표기")]
        public bool ToExcel { get; set; }

        [Setting("레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-산지경사분석";
    }

    // ── 4c. ELVMAP 표고분석도 설정 ──────────────────────────────────────

    public sealed class ElevationMapSettings
    {
        [Setting("분석 격자 크기 (m)", "설정", Tip = "산지관리법 표준: 10m")]
        public double GridSize { get; set; } = 10.0;

        [Setting("표고 밴드 수", "설정", Tip = "표고 최소~최대를 등간격 분할")]
        public int BandCount { get; set; } = 10;

        [Setting("표고 구간 (쉼표 구분 m, 비우면 등간격)", "설정", Tip = "예: 50,60,70,80 → ~50/50~60/60~70/70~80/>80")]
        public string ElevationLimits { get; set; } = "";

        [Setting("격자별 색상 면 작도", "도면 표기")]
        public bool DrawHatch { get; set; } = true;

        [Setting("범례·통계표 도면 삽입", "도면 표기")]
        public bool DrawTable { get; set; } = true;

        [Setting("표 문자 높이 (m)", "도면 표기")]
        public double TextHeight { get; set; } = 2.5;

        [Setting("같은 레이어의 지난 결과 지우기", "도면 표기", Tip = "다시 실행할 때 겹쳐 그려지지 않게")]
        public bool ClearPrevious { get; set; } = true;

        [Setting("통계를 엑셀로도", "도면 표기")]
        public bool ToExcel { get; set; }

        [Setting("레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-표고분석";
    }

    // ── 4d. ROCKEXP 암노출도 분석 설정 ───────────────────────────────────

    public sealed class RockExposureSettings
    {
        [Setting("경사 등급 경계각 (도, 쉼표 구분)", "설정", Tip = "토사/풍화암/연암 한계각 (기본 20, 35, 50)")]
        public string GradeLimits { get; set; } = "20, 35, 50";

        [Setting("암종 색상 면 작도 (3D 채색)", "도면 표기")]
        public bool DrawHatch { get; set; } = true;

        [Setting("암노출도 통계표 도면 삽입", "도면 표기")]
        public bool DrawTable { get; set; } = true;

        [Setting("표 문자 높이 (m)", "도면 표기")]
        public double TextHeight { get; set; } = 2.5;

        [Setting("레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-암노출";
    }

    // ── 5. 3D 지표면 슬라이스 단면 추출 설정 ─────────────────────

    public sealed class SurfSectionSettings
    {
        [Setting("수평 축척 1 : N", "축척")]
        public double ScaleH { get; set; } = 1000.0;

        [Setting("수직 축척 1 : N", "축척", Tip = "보통 수평축척의 5~10배 확대")]
        public double ScaleV { get; set; } = 100.0;

        [Setting("단면 보간 샘플 간격 (m)", "설정")]
        public double SampleInterval { get; set; } = 1.0;

        [Setting("문자 높이 (m)", "설정")]
        public double TextHeight { get; set; } = 2.0;

        [Setting("CSV 파일로도 저장", "출력")]
        public bool ExportCsv { get; set; } = false;

        [Setting("레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-지형단면";
    }

    // ── 6. 부지 격망법 절성토량 토적표 설정 ───────────────────────

    public sealed class BlockEarthworkSettings
    {
        [Setting("계획 방식", "계획고 설정", Radio = true)]
        public Terrain3DMath.EarthworkMode Mode { get; set; } = Terrain3DMath.EarthworkMode.Flat;

        [Setting("평탄 계획고 (m)", "계획고 설정", EnableIf = "Mode=Flat")]
        public double PlanElevation { get; set; } = 100.0;

        [Setting("경사율 (%)", "계획고 설정", EnableIf = "Mode=Slope")]
        public double SlopePercent { get; set; } = 2.0;

        [Setting("경사 방향각 (도 °, 0=동, 90=북)", "계획고 설정", EnableIf = "Mode=Slope")]
        public double SlopeDirectionDeg { get; set; } = 0.0;

        [Setting("격자 크기 (m)", "토공 격자", Tip = "정밀 토공: 5m, 개략 토공: 10m")]
        public double GridSize { get; set; } = 5.0;

        [Setting("격자 및 절성토고 도면 표기", "도면 표기")]
        public bool DrawGridText { get; set; } = true;

        [Setting("토적표 도면 작성", "도면 표기")]
        public bool DrawTable { get; set; } = true;

        [Setting("토량환산계수 C (절토 → 성토 다짐)", "토량 환산", Tip = "성토 소요 절토량 = 성토량 ÷ C. 토사 0.85~0.95, 암 1.1~1.4. 1 = 환산 안 함")]
        public double FactorC { get; set; } = 0.9;

        [Setting("격자별 토적 CSV 저장", "토량 환산", Tip = "격자 중심 X·Y, 지반고, 계획고, 절·성토고, 절·성토량을 CSV 로 저장합니다")]
        public bool SaveCsv { get; set; }

        [Setting("문자 높이 (m)", "도면 표기")]
        public double TextHeight { get; set; } = 1.8;

        [Setting("레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-부지토공";
    }

    /// <summary>
    /// 산지 태양광 및 지형 분석 명령어:
    /// 4. : 산지 태양광 인허가용 경사도 & 사면 분석
    /// 5. : 3D 지표면 실시간 슬라이스 단면 / 종·횡단 추출
    /// 6. : 부지/단지/블록 단위 계획고 접합 및 토공량 절성토 분석
    /// </summary>
    public sealed class TerrainAnalysisCommands
    {
        // ── 4. : 산지 태양광 경사도 분석 ──────────────────────────

        [CommandMethod("DAONCAD", "SLOPEGRID", CommandFlags.Modal)]
        public void SlopeAnalysis()
        {
            const string code = "SLOPEGRID";
            var s = SettingsStore.Load<SlopeAnalysisSettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "산지 태양광 경사도 분석 (산지관리법 규격)",
                "산지관리법 표준 10m 격자로 부지 내 경사각을 분석하고, 5구간 법정 등급 채색도 및 면적 통계표를 작성합니다.",
                s, new[] { new DialogAction("go", "실행") }) == null) return;

            // 1. 지형 객체 선택
            var surfIds = TerrainSource.Select(new ObjectTypeSettings { UsePolyline3d = true, UsePoint = true, UseFace = true }, false, "", "지형 객체(TIN/3DFace/점군) 선택: ");
            if (surfIds == null || surfIds.Length == 0) return;

            // 2. 사업 부지 외곽선 선택 (닫힌 폴리선)
            var optPoly = new PromptEntityOptions("\n사업 부지 외곽 경계선(닫힌 폴리선) 선택: ");
            optPoly.SetRejectMessage("\n닫힌 폴리선을 선택하세요.");
            optPoly.AddAllowedClass(typeof(Polyline), exactMatch: false);
            var resPoly = Acad.Ed.GetEntity(optPoly);
            if (resPoly.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var tin = Terrain3DCommands.LoadOrBuildTin(tr, surfIds);
                if (tin == null || tin.PointCount < 3) { Acad.Write("\n유효한 3D 지형 점이 부족합니다."); return; }

                var pl = (Entity)tr.GetObject(resPoly.ObjectId, OpenMode.ForRead);
                var boundary = ExtractPolylineVertices(pl);
                if (boundary.Count < 3) { Acad.Write("\n경계선 정점이 3개 이상이어야 합니다."); return; }

                // 경계값 파싱
                double[] limits = new[] { 10.0, 15.0, 20.0, 25.0 };
                try
                {
                    var parts = (s.GradeLimits ?? "").Split(',').Select(p => double.Parse(p.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                    if (parts.Length == 4) limits = parts.OrderBy(x => x).ToArray();
                    else Acad.Write($"\n경계각은 4개(5구간)여야 합니다 — 입력 {parts.Length}개, 기본 10,15,20,25 사용.");
                }
                catch (System.Exception) { Acad.Write("\n경계각을 읽지 못해 기본 10,15,20,25 사용."); }

                var anal = Terrain3DMath.AnalyzeSlopes(tin, boundary, s.GridSize, limits);
                if (anal.Cells.Count == 0) { Acad.Write("\n부지 경계 내에 분석할 수 있는 지형 데이터가 없습니다."); return; }

                Acad.EnsureLayer(tr, s.Layer, 7);
                if (s.ClearPrevious) Acad.Write($"\n지난 결과 {ClearLayer(tr, s.Layer)}개 지움.");

                // 격자 채색 작도
                if (s.DrawHatch)
                {
                    double half = s.GridSize / 2.0;
                    foreach (var cell in anal.Cells)
                    {
                        var face = new Face(
                            new Point3d(cell.X - half, cell.Y - half, 0),
                            new Point3d(cell.X + half, cell.Y - half, 0),
                            new Point3d(cell.X + half, cell.Y + half, 0),
                            new Point3d(cell.X - half, cell.Y + half, 0),
                            true, true, true, true)
                        {
                            Layer = s.Layer,
                            Color = Color.FromColorIndex(ColorMethod.ByAci, (short)cell.AciColor)
                        };
                        Acad.Add(tr, face);
                    }
                }

                // 통계표 도면 삽입
                if (s.DrawTable)
                {
                    var optPt = new PromptPointOptions("\n경사도 통계표를 놓을 위치 클릭 (Enter=건너뜀): ") { AllowNone = true };
                    var resPt = Acad.Ed.GetPoint(optPt);
                    if (resPt.Status == PromptStatus.OK)
                    {
                        DrawSlopeTable(tr, resPt.Value, anal, s.Layer, s.TextHeight);
                    }
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n[산지 경사도 분석 완료]");
                Acad.Write($"\n  부지 총 면적: {anal.TotalArea:N1}㎡ (격자 {anal.Cells.Count}개)");
                Acad.Write($"\n  평균 경사도: {anal.AverageSlopeDeg:F2}° (최저 {anal.MinSlopeDeg:F1}° ~ 최고 {anal.MaxSlopeDeg:F1}°)");
                foreach (var st in anal.Stats)
                    Acad.Write($"\n  {st.Label,-12}: {st.Area:N1}㎡ ({st.Ratio:F1}%) - 격자 {st.Count}개");
                if (s.ToExcel)
                {
                    var rows = anal.Stats.Select(st => new object[] { st.Label, Math.Round(st.Area, 1), Math.Round(st.Ratio, 1), st.Count }).ToList();
                    rows.Add(new object[] { $"합계 (평균 {anal.AverageSlopeDeg:F2}°)", Math.Round(anal.TotalArea, 1), 100.0, anal.Cells.Count });
                    DaonCad.Civil.Section.Tables.ToExcel(new[] { "경사 등급", "면적(㎡)", "비율(%)", "격자수" }, rows);
                }
            }
        }

        private static void DrawSlopeTable(Transaction tr, Point3d ins, Terrain3DMath.SlopeAnalysisResult anal, string layer, double th)
        {
            double rowH = th * 2.2;
            double col1 = th * 7.0, col2 = th * 6.0, col3 = th * 5.0, col4 = th * 4.0;
            double totalW = col1 + col2 + col3 + col4;

            // 표 헤더
            var cur = ins;
            DrawText(tr, "산지 경사도 분석 통계표", cur + new Vector3d(totalW / 2, th * 0.5, 0), th * 1.3, layer, 7, TextHorizontalMode.TextCenter);
            cur -= new Vector3d(0, rowH, 0);

            // 열 제목
            DrawBox(tr, cur, totalW, rowH, layer, 7);
            DrawText(tr, "경사 등급", cur + new Vector3d(col1 / 2, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextCenter);
            DrawText(tr, "면적 (㎡)", cur + new Vector3d(col1 + col2 / 2, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextCenter);
            DrawText(tr, "비율 (%)", cur + new Vector3d(col1 + col2 + col3 / 2, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextCenter);
            DrawText(tr, "격자수", cur + new Vector3d(col1 + col2 + col3 + col4 / 2, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextCenter);
            cur -= new Vector3d(0, rowH, 0);

            // 각 등급 행
            foreach (var st in anal.Stats)
            {
                DrawBox(tr, cur, totalW, rowH, layer, st.AciColor);
                DrawText(tr, st.Label, cur + new Vector3d(th * 0.5, -rowH / 2, 0), th, layer, st.AciColor, TextHorizontalMode.TextLeft);
                DrawText(tr, $"{st.Area:N1}", cur + new Vector3d(col1 + col2 - th * 0.5, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextRight);
                DrawText(tr, $"{st.Ratio:F1}%", cur + new Vector3d(col1 + col2 + col3 - th * 0.5, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextRight);
                DrawText(tr, $"{st.Count}", cur + new Vector3d(totalW - th * 0.5, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextRight);
                cur -= new Vector3d(0, rowH, 0);
            }

            // 합계 및 평균 경사도 행
            DrawBox(tr, cur, totalW, rowH, layer, 7);
            DrawText(tr, "합계 / 평균", cur + new Vector3d(th * 0.5, -rowH / 2, 0), th, layer, 2, TextHorizontalMode.TextLeft);
            DrawText(tr, $"{anal.TotalArea:N1}", cur + new Vector3d(col1 + col2 - th * 0.5, -rowH / 2, 0), th, layer, 2, TextHorizontalMode.TextRight);
            DrawText(tr, $"{anal.AverageSlopeDeg:F2}°", cur + new Vector3d(col1 + col2 + col3 - th * 0.5, -rowH / 2, 0), th, layer, 2, TextHorizontalMode.TextRight);
            DrawText(tr, $"{anal.Cells.Count}", cur + new Vector3d(totalW - th * 0.5, -rowH / 2, 0), th, layer, 2, TextHorizontalMode.TextRight);
        }

        // ── 4c. ELVMAP 표고분석도 ──────────────────────────────────────────

        [CommandMethod("DAONCAD", "ELVMAP", CommandFlags.Modal)]
        public void ElevationMap()
        {
            const string code = "ELVMAP";
            var s = SettingsStore.Load<ElevationMapSettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "표고분석도 (표고 등간격 색상)",
                "부지 내 표고를 등간격 밴드로 색상화해 표고분석도와 범례·통계표를 작성합니다.", s,
                new[] { new DialogAction("go", "실행") }) == null) return;

            var surfIds = TerrainSource.Select(new ObjectTypeSettings { UsePolyline3d = true, UsePoint = true, UseFace = true }, false, "", "지형 객체(TIN/3DFace/점군) 선택: ");
            if (surfIds == null || surfIds.Length == 0) return;

            var optPoly = new PromptEntityOptions("\n사업 부지 외곽 경계선(닫힌 폴리선) 선택: ");
            optPoly.SetRejectMessage("\n닫힌 폴리선을 선택하세요.");
            optPoly.AddAllowedClass(typeof(Polyline), exactMatch: false);
            var resPoly = Acad.Ed.GetEntity(optPoly);
            if (resPoly.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var tin = Terrain3DCommands.LoadOrBuildTin(tr, surfIds);
                if (tin == null || tin.PointCount < 3) { Acad.Write("\n유효한 3D 지형 점이 부족합니다."); return; }

                var pl = (Entity)tr.GetObject(resPoly.ObjectId, OpenMode.ForRead);
                var boundary = ExtractPolylineVertices(pl);
                if (boundary.Count < 3) { Acad.Write("\n경계선 정점이 3개 이상이어야 합니다."); return; }

                IReadOnlyList<double> customLimits = null;
                if (!string.IsNullOrWhiteSpace(s.ElevationLimits))
                {
                    try
                    {
                        var arr = s.ElevationLimits.Split(',').Select(p => double.Parse(p.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                        if (arr.Length >= 1) customLimits = arr;
                    }
                    catch (System.Exception) { }
                }
                var anal = Terrain3DMath.AnalyzeElevation(tin, boundary, s.GridSize, s.BandCount, customLimits);
                if (anal.Cells.Count == 0) { Acad.Write("\n부지 경계 내에 분석할 수 있는 지형 데이터가 없습니다."); return; }

                Acad.EnsureLayer(tr, s.Layer, 7);
                if (s.ClearPrevious) Acad.Write($"\n지난 결과 {ClearLayer(tr, s.Layer)}개 지움.");

                if (s.DrawHatch)
                {
                    double half = s.GridSize / 2.0;
                    foreach (var cell in anal.Cells)
                    {
                        var face = new Face(
                            new Point3d(cell.X - half, cell.Y - half, 0),
                            new Point3d(cell.X + half, cell.Y - half, 0),
                            new Point3d(cell.X + half, cell.Y + half, 0),
                            new Point3d(cell.X - half, cell.Y + half, 0),
                            true, true, true, true)
                        { Layer = s.Layer, Color = Color.FromColorIndex(ColorMethod.ByAci, cell.AciColor) };
                        Acad.Add(tr, face);
                    }
                }

                if (s.DrawTable)
                {
                    var optPt = new PromptPointOptions("\n표고분석 범례·통계표를 놓을 위치 클릭 (Enter=건너뜀): ") { AllowNone = true };
                    var resPt = Acad.Ed.GetPoint(optPt);
                    if (resPt.Status == PromptStatus.OK)
                        DrawElevationTable(tr, resPt.Value, anal, s.Layer, s.TextHeight);
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n[표고분석도 완료]");
                Acad.Write($"\n  표고 범위: {anal.MinElevation:F2}m ~ {anal.MaxElevation:F2}m (평균 {anal.AvgElevation:F2}m)");
                Acad.Write($"\n  대상 면적: {anal.TotalArea:N1}㎡ (격자 {anal.Cells.Count}개, 밴드 {anal.BandCount}개)");
                if (s.ToExcel)
                {
                    var rows = anal.Stats.Select(st => new object[] { st.Label, Math.Round(st.Area, 1), Math.Round(st.Ratio, 1), st.Count }).ToList();
                    rows.Add(new object[] { $"합계 (평균 {anal.AvgElevation:F2}m)", Math.Round(anal.TotalArea, 1), 100.0, anal.Cells.Count });
                    DaonCad.Civil.Section.Tables.ToExcel(new[] { "표고 구간", "면적(㎡)", "비율(%)", "격자수" }, rows);
                }
            }
        }

        private static void DrawElevationTable(Transaction tr, Point3d ins, Terrain3DMath.ElevationAnalysisResult anal, string layer, double th)
        {
            double rowH = th * 2.2;
            double col1 = th * 9.0, col2 = th * 6.0, col3 = th * 5.0, col4 = th * 4.0;
            double totalW = col1 + col2 + col3 + col4;
            var cur = ins;
            DrawText(tr, "표고분석 범례 (등간격 밴드)", cur + new Vector3d(totalW / 2, th * 0.5, 0), th * 1.3, layer, 7, TextHorizontalMode.TextCenter);
            cur -= new Vector3d(0, rowH, 0);
            DrawBox(tr, cur, totalW, rowH, layer, 7);
            DrawText(tr, "표고 구간 (EL)", cur + new Vector3d(col1 / 2, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextCenter);
            DrawText(tr, "면적 (㎡)", cur + new Vector3d(col1 + col2 / 2, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextCenter);
            DrawText(tr, "비율 (%)", cur + new Vector3d(col1 + col2 + col3 / 2, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextCenter);
            DrawText(tr, "격자수", cur + new Vector3d(col1 + col2 + col3 + col4 / 2, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextCenter);
            cur -= new Vector3d(0, rowH, 0);
            foreach (var st in anal.Stats)
            {
                DrawBox(tr, cur, totalW, rowH, layer, st.AciColor);
                DrawText(tr, st.Label, cur + new Vector3d(th * 0.5, -rowH / 2, 0), th, layer, st.AciColor, TextHorizontalMode.TextLeft);
                DrawText(tr, $"{st.Area:N1}", cur + new Vector3d(col1 + col2 - th * 0.5, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextRight);
                DrawText(tr, $"{st.Ratio:F1}%", cur + new Vector3d(col1 + col2 + col3 - th * 0.5, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextRight);
                DrawText(tr, $"{st.Count}", cur + new Vector3d(totalW - th * 0.5, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextRight);
                cur -= new Vector3d(0, rowH, 0);
            }
            DrawBox(tr, cur, totalW, rowH, layer, 7);
            DrawText(tr, $"합계 / 평균 {anal.AvgElevation:F2}m", cur + new Vector3d(th * 0.5, -rowH / 2, 0), th, layer, 2, TextHorizontalMode.TextLeft);
            DrawText(tr, $"{anal.TotalArea:N1}", cur + new Vector3d(col1 + col2 - th * 0.5, -rowH / 2, 0), th, layer, 2, TextHorizontalMode.TextRight);
            DrawText(tr, "100.0%", cur + new Vector3d(col1 + col2 + col3 - th * 0.5, -rowH / 2, 0), th, layer, 2, TextHorizontalMode.TextRight);
            DrawText(tr, $"{anal.Cells.Count}", cur + new Vector3d(totalW - th * 0.5, -rowH / 2, 0), th, layer, 2, TextHorizontalMode.TextRight);
        }

        // ── 4d. ROCKEXP 암노출도 분석 ──────────────────────────────────────

        [CommandMethod("DAONCAD", "ROCKEXP", CommandFlags.Modal)]
        public void RockExposure()
        {
            const string code = "ROCKEXP";
            var s = SettingsStore.Load<RockExposureSettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "암노출도 분석",
                "사면을 경사 기반 암종(토사/풍화암/연암/경암)으로 분류해 3D 면적과 노출도표를 작성합니다.", s,
                new[] { new DialogAction("go", "실행") }) == null) return;

            var surfIds = TerrainSource.Select(new ObjectTypeSettings { UsePolyline3d = true, UsePoint = true, UseFace = true }, false, "", "지형 객체(TIN/3DFace/점군) 선택: ");
            if (surfIds == null || surfIds.Length == 0) return;

            double[] limits = new[] { 20.0, 35.0, 50.0 };
            try
            {
                var parts = (s.GradeLimits ?? "").Split(',').Select(p => double.Parse(p.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                if (parts.Length >= 3) limits = parts.Take(3).ToArray();
            }
            catch (System.Exception) { }

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var tin = Terrain3DCommands.LoadOrBuildTin(tr, surfIds);
                if (tin == null || tin.PointCount < 3) { Acad.Write("\n유효한 3D 지형 점이 부족합니다."); return; }

                var list = new System.Collections.Generic.List<DaonCad.Civil.Survey.AvgSlopeEngine.TriangleMeshInput>();
                for (int t = 0; t < tin.TriangleCount; t++)
                {
                    int ia = tin.Triangles[3 * t], ib = tin.Triangles[3 * t + 1], ic = tin.Triangles[3 * t + 2];
                    double xa = tin.X[ia] + tin.OriginX, ya = tin.Y[ia] + tin.OriginY, za = tin.Z[ia];
                    double xb = tin.X[ib] + tin.OriginX, yb = tin.Y[ib] + tin.OriginY, zb = tin.Z[ib];
                    double xc = tin.X[ic] + tin.OriginX, yc = tin.Y[ic] + tin.OriginY, zc = tin.Z[ic];
                    list.Add(new DaonCad.Civil.Survey.AvgSlopeEngine.TriangleMeshInput { P1 = (xa, ya, za), P2 = (xb, yb, zb), P3 = (xc, yc, zc) });
                }

                // 시추 심도 보정 배선(#3): 시추 CSV(ROCKLINE/BORTIN 호환) 선택 시
                // 얕은 암반(연암상단)이 확인되면 저경사에서도 풍화암으로 노출 상향.
                System.Collections.Generic.List<double> depthToRockM = null;
                bool applyBoring = System.IO.File.Exists(System.Environment.GetEnvironmentVariable("DAON_ROCKEXP_CSV"));
                if (!applyBoring && !Acad.IsConsole)
                    applyBoring = Acad.AskYesNo("\n시추 CSV(암반심도)로 암노출 보정을 적용하시겠습니까?", false) == true;
                if (applyBoring)
                {
                    string csvPath = System.Environment.GetEnvironmentVariable("DAON_ROCKEXP_CSV");
                    if (string.IsNullOrWhiteSpace(csvPath))
                    {
                        var psPath = new PromptStringOptions("\n시추 CSV 경로 (열: 시추명,X,Y,지반고,토사,풍화암,연암,경암): ") { AllowSpaces = true };
                        csvPath = Acad.Ed.GetString(psPath).Status == PromptStatus.OK ? Acad.Ed.GetString(psPath).StringResult : "";
                    }
                    if (!string.IsNullOrWhiteSpace(csvPath) && System.IO.File.Exists(csvPath))
                    {
                        try
                        {
                            var holes = BoringMeshBuilder.ParseCsv(csvPath);
                            if (holes.Count > 0)
                            {
                                double rockThr = 3.0;
                                depthToRockM = list.Select(t =>
                                {
                                    double cx = (t.P1.X + t.P2.X + t.P3.X) / 3.0, cy = (t.P1.Y + t.P2.Y + t.P3.Y) / 3.0;
                                    double best = double.MaxValue, d = rockThr + 1;
                                    foreach (var h in holes)
                                    {
                                        double dd = Math.Sqrt((h.X - cx) * (h.X - cx) + (h.Y - cy) * (h.Y - cy));
                                        if (dd < best) { best = dd; d = h.SoilDepth + h.WeatheredDepth; } // 연암 상단 심도
                                    }
                                    return d;
                                }).ToList();
                                Acad.Write($"\n[시추 보정] {holes.Count}공 연암상단 심도 반영");
                            }
                        }
                        catch (System.Exception ex) { Acad.Write("\n시추 CSV 해석 실패: " + ex.Message); }
                    }
                }

                var res = DaonCad.Civil.Survey.AvgSlopeEngine.AnalyzeRockExposure(list, limits, depthToRockM);
                if (res.Cells.Count == 0) { Acad.Write("\n분석할 삼각망이 없습니다."); return; }

                Acad.EnsureLayer(tr, s.Layer, 7);

                if (s.DrawHatch)
                {
                    foreach (var cc in res.Cells)
                    {
                        var f = new Face(
                            new Point3d(cc.Tri.a.x, cc.Tri.a.y, cc.Tri.a.z),
                            new Point3d(cc.Tri.b.x, cc.Tri.b.y, cc.Tri.b.z),
                            new Point3d(cc.Tri.c.x, cc.Tri.c.y, cc.Tri.c.z),
                            new Point3d(cc.Tri.c.x, cc.Tri.c.y, cc.Tri.c.z),
                            true, true, true, true)
                        { Layer = s.Layer, Color = Color.FromColorIndex(ColorMethod.ByAci, cc.AciColor) };
                        Acad.Add(tr, f);
                    }
                }

                if (s.DrawTable)
                {
                    var optPt = new PromptPointOptions("\n암노출도 통계표를 놓을 위치 클릭 (Enter=건너뜀): ") { AllowNone = true };
                    var resPt = Acad.Ed.GetPoint(optPt);
                    if (resPt.Status == PromptStatus.OK)
                        DrawRockExposureTable(tr, resPt.Value, res, s.Layer, s.TextHeight);
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n[암노출도 분석 완료]");
                Acad.Write($"\n  총 3D 면적: {res.TotalArea3D:N1}㎡ (삼각면 {res.Cells.Count}개)");
                foreach (var g in res.Grades)
                    Acad.Write($"\n  {g.Name,-6}: 3D {g.Area3D:N1}㎡ ({g.Ratio:F1}%) | 평균경사 {g.AvgSlopeDeg:F1}° | {g.Count}면");
            }
        }

        private static void DrawRockExposureTable(Transaction tr, Point3d ins, DaonCad.Civil.Survey.AvgSlopeEngine.RockExposureResult res, string layer, double th)
        {
            double rowH = th * 2.2;
            double col1 = th * 7.0, col2 = th * 6.0, col3 = th * 5.0, col4 = th * 5.0, col5 = th * 4.0;
            double totalW = col1 + col2 + col3 + col4 + col5;
            var cur = ins;
            DrawText(tr, "암노출도 분석표 (경사 기반)", cur + new Vector3d(totalW / 2, th * 0.5, 0), th * 1.3, layer, 7, TextHorizontalMode.TextCenter);
            cur -= new Vector3d(0, rowH, 0);
            DrawBox(tr, cur, totalW, rowH, layer, 7);
            DrawText(tr, "암종", cur + new Vector3d(col1 / 2, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextCenter);
            DrawText(tr, "3D면적(㎡)", cur + new Vector3d(col1 + col2 / 2, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextCenter);
            DrawText(tr, "비율(%)", cur + new Vector3d(col1 + col2 + col3 / 2, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextCenter);
            DrawText(tr, "평균경사(°)", cur + new Vector3d(col1 + col2 + col3 + col4 / 2, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextCenter);
            DrawText(tr, "면수", cur + new Vector3d(totalW - col5 / 2, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextCenter);
            cur -= new Vector3d(0, rowH, 0);
            foreach (var g in res.Grades)
            {
                DrawBox(tr, cur, totalW, rowH, layer, g.AciColor);
                DrawText(tr, g.Name, cur + new Vector3d(th * 0.5, -rowH / 2, 0), th, layer, g.AciColor, TextHorizontalMode.TextLeft);
                DrawText(tr, $"{g.Area3D:N1}", cur + new Vector3d(col1 + col2 - th * 0.5, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextRight);
                DrawText(tr, $"{g.Ratio:F1}%", cur + new Vector3d(col1 + col2 + col3 - th * 0.5, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextRight);
                DrawText(tr, $"{g.AvgSlopeDeg:F1}", cur + new Vector3d(col1 + col2 + col3 + col4 - th * 0.5, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextRight);
                DrawText(tr, $"{g.Count}", cur + new Vector3d(totalW - th * 0.5, -rowH / 2, 0), th, layer, 7, TextHorizontalMode.TextRight);
                cur -= new Vector3d(0, rowH, 0);
            }
            DrawBox(tr, cur, totalW, rowH, layer, 7);
            DrawText(tr, "합계", cur + new Vector3d(th * 0.5, -rowH / 2, 0), th, layer, 2, TextHorizontalMode.TextLeft);
            DrawText(tr, $"{res.TotalArea3D:N1}", cur + new Vector3d(col1 + col2 - th * 0.5, -rowH / 2, 0), th, layer, 2, TextHorizontalMode.TextRight);
            DrawText(tr, "100.0%", cur + new Vector3d(col1 + col2 + col3 - th * 0.5, -rowH / 2, 0), th, layer, 2, TextHorizontalMode.TextRight);
            DrawText(tr, "-", cur + new Vector3d(col1 + col2 + col3 + col4 - th * 0.5, -rowH / 2, 0), th, layer, 2, TextHorizontalMode.TextRight);
            DrawText(tr, $"{res.Cells.Count}", cur + new Vector3d(totalW - th * 0.5, -rowH / 2, 0), th, layer, 2, TextHorizontalMode.TextRight);
        }

        // ── 4e. ZONEDSLP 지구단위계획(구역별) 평균경사도 분석 ───────────────

        [CommandMethod("DAONCAD", "ZONEDSLP", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "ZONESLOPE", CommandFlags.Modal)]
        public void ZoneSlope()
        {
            const string code = "ZONEDSLP";
            var zs = SettingsStore.Load<ZoneSlopeSettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "구역별 평균경사도 (지구단위계획)",
                "여러 구역(닫힌 폴리선)마다 가중평균 경사도와 25° 이상 비율을 구해 조례 기준으로 판정합니다.", zs,
                new[] { new DialogAction("go", "실행") }) == null) return;
            SettingsStore.Save(code, zs);
            var surfIds = TerrainSource.Select(new ObjectTypeSettings { UsePolyline3d = true, UsePoint = true, UseFace = true }, false, "", "지형 객체(TIN/3DFace/점군) 선택: ");
            if (surfIds == null || surfIds.Length == 0) return;

            var sel = Acad.Ed.GetSelection(
                new PromptSelectionOptions { MessageForAdding = "\n지구단위계획 구역(닫힌 폴리선) 다중 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE") }));
            if (sel.Status != PromptStatus.OK || sel.Value.GetObjectIds().Length == 0) return;

            // 시·도 조례별 완화 기준(2025.1.7 시행령 개정 반영) 선택 — 빈 입력 시 전국 기본 25°/40%
            var rule = DaonCad.Civil.Survey.AvgSlopeEngine.SlopeReliefCatalog.Find(zs.Region ?? "");
            Acad.Write($"\n[적용 기준] {rule.Label}");

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var tin = Terrain3DCommands.LoadOrBuildTin(tr, surfIds);
                if (tin == null || tin.PointCount < 3) { Acad.Write("\n유효한 3D 지형 점이 부족합니다."); return; }

                // 전체 틴 삼각형을 TriangleMeshInput으로 변환해 둔다.
                var all = new System.Collections.Generic.List<DaonCad.Civil.Survey.AvgSlopeEngine.TriangleMeshInput>();
                for (int t = 0; t < tin.TriangleCount; t++)
                {
                    int ia = tin.Triangles[3 * t], ib = tin.Triangles[3 * t + 1], ic = tin.Triangles[3 * t + 2];
                    double xa = tin.X[ia] + tin.OriginX, ya = tin.Y[ia] + tin.OriginY, za = tin.Z[ia];
                    double xb = tin.X[ib] + tin.OriginX, yb = tin.Y[ib] + tin.OriginY, zb = tin.Z[ib];
                    double xc = tin.X[ic] + tin.OriginX, yc = tin.Y[ic] + tin.OriginY, zc = tin.Z[ic];
                    all.Add(new DaonCad.Civil.Survey.AvgSlopeEngine.TriangleMeshInput
                    { P1 = (xa, ya, za), P2 = (xb, yb, zb), P3 = (xc, yc, zc) });
                }
                var zones = new System.Collections.Generic.List<(string name, System.Collections.Generic.IList<DaonCad.Civil.Survey.AvgSlopeEngine.TriangleMeshInput> tris)>();
                var nameTexts = zs.NameFromText ? ZoneTexts(tr, zs.NameLayers) : new List<(double x, double y, string t)>();
                int zn = 0;
                foreach (var id in sel.Value.GetObjectIds())
                {
                    var pl = tr.GetObject(id, OpenMode.ForRead) as Polyline;
                    if (pl == null || !pl.Closed) continue;
                    var boundary = ExtractPolylineVertices(pl);
                    if (boundary.Count < 3) continue;

                    var subset = new System.Collections.Generic.List<DaonCad.Civil.Survey.AvgSlopeEngine.TriangleMeshInput>();
                    foreach (var t in all)
                    {
                        double cx = (t.P1.X + t.P2.X + t.P3.X) / 3.0, cy = (t.P1.Y + t.P2.Y + t.P3.Y) / 3.0;
                        if (PointInPolygon(cx, cy, boundary)) subset.Add(t);
                    }
                    zn++;
                    var nm = nameTexts.Where(x => PointInPolygon(x.x, x.y, boundary)).Select(x => x.t).FirstOrDefault();
                    var zoneName = string.IsNullOrWhiteSpace(nm) ? $"구역 {zn}" : nm.Trim();
                    if (zones.Any(z => z.name == zoneName)) zoneName += $" ({zn})";
                    zones.Add((zoneName, subset));
                }

                var res = DaonCad.Civil.Survey.AvgSlopeEngine.AnalyzeZones(zones);
                if (res.Count == 0) { Acad.Write("\n분석할 구역이 없습니다."); return; }

                // 구역별 요약 + 표 작도 + xlsx 저장
                var rows = new List<object[]>();
                var header = new[] { "구역", "면적(㎡)", "가중평균경사(°)", "25°이상(%)", "종합판정" };
                foreach (var z in res)
                {
                    var r = z.Result;
                    string verdict = DaonCad.Civil.Survey.AvgSlopeEngine.EvaluateAgainst(r, rule);
                    rows.Add(new object[] { z.Name, Math.Round(r.TotalAreaM2, 1), Math.Round(r.WeightedAvgSlopeDeg, 2), Math.Round(r.Over25DegRatioPercent, 1), verdict });
                }

                Acad.EnsureLayer(tr, "DC-토목-표", 7);
                var optPt = new PromptPointOptions("\n지구단위계획 경사분석표를 놓을 위치 클릭 (Enter=건너뜀): ") { AllowNone = true };
                var resPt = Acad.Ed.GetPoint(optPt);
                if (resPt.Status == PromptStatus.OK)
                    DrawZoneTable(tr, resPt.Value, res, header, rule, zs.TextHeight > 0 ? zs.TextHeight : 2.5);
                global::DaonCad.Core.AnnotationFont.Commit(tr);

                Acad.Write($"\n[지구단위계획 경사분석 완료] 구역 {res.Count}개");
                foreach (var z in res)
                    Acad.Write($"\n  {z.Name}: 면적 {z.Result.TotalAreaM2:N1}㎡, 평균경사 {z.Result.WeightedAvgSlopeDeg:F2}°, {DaonCad.Civil.Survey.AvgSlopeEngine.EvaluateAgainst(z.Result, rule)}");

                if (zs.ToExcel) DaonCad.Civil.Section.Tables.ToExcel(header, rows);
                if (zs.SaveXlsx)
                {
                    string xp = DaonCad.Civil.Section.Tables.PickSaveFile("지구단위계획 경사분석(.xlsx) 저장", "Excel 파일 (*.xlsx)|*.xlsx", "지구단위계획경사분석.xlsx");
                    if (!string.IsNullOrWhiteSpace(xp))
                        Acad.Write(DaonCad.Civil.Section.Tables.ToXlsx(xp, header, rows, "지구단위계획 경사분석표") ? $"\n.xlsx 저장 완료: {xp}" : "\n.xlsx 저장 실패.");
                }
            }
        }

        private static void DrawZoneTable(Transaction tr, Point3d ins, System.Collections.Generic.List<DaonCad.Civil.Survey.AvgSlopeEngine.ZoneSlopeResult> res, string[] header,
            DaonCad.Core.SlopeReliefRule rule, double th)
        {
            double rowH = th * 2.2;
            double[] colW = { th * 9, th * 8, th * 9, th * 7, th * 8 };
            double totalW = colW[0] + colW[1] + colW[2] + colW[3] + colW[4];
            var cur = ins;
            DrawText(tr, "지구단위계획 경사분석표", cur + new Vector3d(totalW / 2, th * 0.5, 0), th * 1.3, "DC-토목-표", 7, TextHorizontalMode.TextCenter);
            cur -= new Vector3d(0, rowH, 0);
            DrawBox(tr, cur, totalW, rowH, "DC-토목-표", 7);
            double acc = 0;
            for (int c = 0; c < header.Length; c++)
            {
                DrawText(tr, header[c], cur + new Vector3d(acc + colW[c] / 2, -rowH / 2, 0), th, "DC-토목-표", 7, TextHorizontalMode.TextCenter);
                acc += colW[c];
            }
            cur -= new Vector3d(0, rowH, 0);
            foreach (var z in res)
            {
                var r = z.Result;
                string verdict = DaonCad.Civil.Survey.AvgSlopeEngine.EvaluateAgainst(r, rule);
                var vals = new[] { z.Name, r.TotalAreaM2.ToString("N1"), r.WeightedAvgSlopeDeg.ToString("F2"), r.Over25DegRatioPercent.ToString("F1") + "%", verdict };
                DrawBox(tr, cur, totalW, rowH, "DC-토목-표", 7);
                acc = 0;
                for (int c = 0; c < vals.Length; c++)
                {
                    DrawText(tr, vals[c], cur + new Vector3d(acc + colW[c] / 2, -rowH / 2, 0), th, "DC-토목-표", 7, TextHorizontalMode.TextCenter);
                    acc += colW[c];
                }
                cur -= new Vector3d(0, rowH, 0);
            }
        }

        // ── 5. : 3D 지표면 실시간 슬라이스 단면 추출 ──────────────────

        [CommandMethod("DAONCAD", "SURFSLICE", CommandFlags.Modal)]
        public void SurfaceSection()
        {
            const string code = "SURFSLICE";
            var s = SettingsStore.Load<SurfSectionSettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "3D 지표면 실시간 슬라이스 단면 추출",
                "선·폴리선을 따라 3D 지형면을 칼로 자르듯 슬라이스하여 종단/횡단 지반선 및 표고를 도면에 즉시 작도합니다.",
                s, new[] { new DialogAction("go", "실행") }) == null) return;
            if (!(s.ScaleH > 0) || !(s.ScaleV > 0) || !(s.SampleInterval > 0) || !(s.TextHeight > 0) ||
                double.IsNaN(s.ScaleH) || double.IsNaN(s.ScaleV) || double.IsNaN(s.SampleInterval) || double.IsNaN(s.TextHeight) ||
                double.IsInfinity(s.ScaleH) || double.IsInfinity(s.ScaleV) || double.IsInfinity(s.SampleInterval) || double.IsInfinity(s.TextHeight))
            { Acad.Write("\n축척, 샘플 간격과 문자 높이는 유한한 양수여야 합니다."); return; }

            // 1. 지형 객체 선택
            var surfIds = TerrainSource.Select(new ObjectTypeSettings { UsePolyline3d = true, UsePoint = true, UseFace = true }, false, "", "지형 객체(TIN/3DFace/점군) 선택: ");
            if (surfIds == null || surfIds.Length == 0) return;

            // 2. 절단선 선택 (Line / Polyline)
            var optLine = new PromptEntityOptions("\n단면을 추출할 절단선(Line/Polyline) 선택: ");
            optLine.SetRejectMessage("\n선 또는 폴리선을 선택하세요.");
            optLine.AddAllowedClass(typeof(Curve), exactMatch: false);
            var resLine = Acad.Ed.GetEntity(optLine);
            if (resLine.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var tin = Terrain3DCommands.LoadOrBuildTin(tr, surfIds);
                if (tin == null || tin.PointCount < 3) { Acad.Write("\n유효한 3D 지형 점이 부족합니다."); return; }

                var curEnt = (Entity)tr.GetObject(resLine.ObjectId, OpenMode.ForRead);
                if (!(curEnt is Line || curEnt is Polyline))
                { Acad.Write("\n절단선은 직선 또는 경량 폴리선이어야 합니다."); return; }
                List<(double x, double y)> path;
                try { path = SlicePath((Curve)curEnt, s.SampleInterval); }
                catch (ArgumentException e) { Acad.Write("\n" + e.Message); return; }
                if (path.Count < 2) { Acad.Write("\n절단선 정점이 부족합니다."); return; }

                Terrain3DMath.SectionSliceResult sec;
                try { sec = Terrain3DMath.SliceSurface(tin, path, s.SampleInterval); }
                catch (ArgumentException e) { Acad.Write("\n" + e.Message); return; }
                if (!sec.Runs.Any(run => run.Count >= 2))
                { Acad.Write("\n지표면과 교차하는 연속 단면 점이 부족합니다."); return; }

                // 3. 단면도 도면 삽입점
                var optPt = new PromptPointOptions("\n단면도를 작성할 기준 삽입점 클릭: ");
                var resPt = Acad.Ed.GetPoint(optPt);
                if (resPt.Status != PromptStatus.OK) return;

                Acad.EnsureLayer(tr, s.Layer, 7);
                DrawProfileDiagram(tr, resPt.Value, sec, s);

                // CSV 저장 옵션
                if (s.ExportCsv)
                {
                    string pathCsv = DaonCad.Civil.Section.Tables.PickSaveFile("단면 표고 데이터 저장", "CSV 파일 (*.csv)|*.csv", "단면추출.csv");
                    if (!string.IsNullOrWhiteSpace(pathCsv))
                    {
                        var rows = new List<object[]>();
                        foreach (var p in sec.Points)
                            rows.Add(new[] { DaonCad.Civil.Station.Format(p.Station, DaonCad.Civil.StationKind.Sta, 20, 2, true), p.Station.ToString("F3"), p.Elevation.ToString("F3"), p.X.ToString("F3"), p.Y.ToString("F3") });
                        DaonCad.Civil.Section.Tables.ToCsv(pathCsv, new[] { "측점(STA)", "누가거리(m)", "지반고(m)", "X", "Y" }, rows);
                        Acad.Write($"\n단면 데이터 CSV 저장 완료: {pathCsv}");
                    }
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n[단면 추출 완료] 총 연장 {sec.TotalLength:N1}m, 표고 {sec.MinElev:F2}m ~ {sec.MaxElev:F2}m (단면 점 {sec.Points.Count}개)");
            }
        }

        private static List<(double x, double y)> SlicePath(Curve curve, double sampleStep)
        {
            if (curve is Line line)
                return new List<(double x, double y)>
                {
                    (line.StartPoint.X, line.StartPoint.Y), (line.EndPoint.X, line.EndPoint.Y)
                };
            // 호 구간도 실제 곡선을 따라가도록 거리 기준으로 점을 만든다.
            double length = curve.GetDistanceAtParameter(curve.EndParam);
            double stride = Math.Max(0.2, sampleStep * 0.5);
            if (length / stride > 200000)
                throw new ArgumentException("절단선의 샘플이 20만 개를 넘습니다.");
            int count = Math.Max(1, (int)Math.Ceiling(length / stride));
            var result = new List<(double x, double y)>(count + 1);
            for (int j = 0; j <= count; j++)
            {
                var pt = curve.GetPointAtDist(length * j / count);
                result.Add((pt.X, pt.Y));
            }
            return result;
        }

        private static void DrawProfileDiagram(Transaction tr, Point3d ins, Terrain3DMath.SectionSliceResult sec, SurfSectionSettings s)
        {
            double scaleH = Math.Max(1.0, s.ScaleH);
            double scaleV = Math.Max(1.0, s.ScaleV);
            double vRatio = scaleH / scaleV; // 수직 과장비 (예: 1000/100 = 10배)
            double th = s.TextHeight;

            Point3d Pt(double sta, double el) =>
                ins + new Vector3d(sta * (1000.0 / scaleH), (el - sec.DatumElev) * (1000.0 / scaleV), 0);

            // 1. 기준선 (Datum Line)
            double totalDrawLen = sec.TotalLength * (1000.0 / scaleH);
            var datumLine = new Line(ins, ins + new Vector3d(totalDrawLen, 0, 0)) { Layer = s.Layer, Color = Color.FromColorIndex(ColorMethod.ByAci, 8) };
            Acad.Add(tr, datumLine);
            DrawText(tr, $"DL. {sec.DatumElev:F1}m (H=1:{scaleH:0}, V=1:{scaleV:0})", ins + new Vector3d(0, -th * 1.5, 0), th, s.Layer, 7, TextHorizontalMode.TextLeft);

            // 2. 지반선 (GL Polyline)
            foreach (var run in sec.Runs.Where(part => part.Count >= 2))
            {
                var plGL = new Polyline(run.Count) { Layer = s.Layer, Color = Color.FromColorIndex(ColorMethod.ByAci, 3) };
                for (int i = 0; i < run.Count; i++)
                {
                    var pt = Pt(run[i].Station, run[i].Elevation);
                    plGL.AddVertexAt(i, new Point2d(pt.X, pt.Y), 0, 0, 0);
                }
                Acad.Add(tr, plGL);
            }

            // 3. 주요 측점 지반고 표기
            int skip = Math.Max(1, sec.Points.Count / 30);
            for (int i = 0; i < sec.Points.Count; i += skip)
            {
                var p = sec.Points[i];
                var topPt = Pt(p.Station, p.Elevation);
                var botPt = Pt(p.Station, sec.DatumElev);

                var leader = new Line(botPt, topPt) { Layer = s.Layer, Color = Color.FromColorIndex(ColorMethod.ByAci, 8) };
                Acad.Add(tr, leader);

                DrawText(tr, $"{p.Elevation:F2}", topPt + new Vector3d(0, th * 0.5, 0), th * 0.9, s.Layer, 2, TextHorizontalMode.TextCenter);
                DrawText(tr, $"{p.Station:0.#}", botPt + new Vector3d(0, -th * 3.5, 0), th * 0.8, s.Layer, 7, TextHorizontalMode.TextCenter);
            }
        }

        // ── 6. : 부지 격망법 절성토량 토적표 ───────────────────────

        [CommandMethod("DAONCAD", "BLKVOL", CommandFlags.Modal)]
        public void BlockEarthwork()
        {
            const string code = "BLKVOL";
            var s = SettingsStore.Load<BlockEarthworkSettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "부지/블록 격망법 절성토 토적표",
                "부지 외곽선과 계획고를 기준으로 격자망(Prism)을 생성하여 절토량·성토량 및 종합 토적표를 자동 산출합니다.",
                s, new[] { new DialogAction("go", "실행") }) == null) return;

            // 1. 원지반 3D 지형 객체 선택
            var surfIds = TerrainSource.Select(new ObjectTypeSettings { UsePolyline3d = true, UsePoint = true, UseFace = true }, false, "", "원지반 지형 객체(TIN/3DFace/점군) 선택: ");
            if (surfIds == null || surfIds.Length == 0) return;

            // 2. 부지 외곽선 선택 (닫힌 폴리선)
            var optPoly = new PromptEntityOptions("\n부지 외곽 경계선(닫힌 폴리선) 선택: ");
            optPoly.SetRejectMessage("\n닫힌 폴리선을 선택하세요.");
            optPoly.AddAllowedClass(typeof(Polyline), exactMatch: false);
            var resPoly = Acad.Ed.GetEntity(optPoly);
            if (resPoly.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var tin = Terrain3DCommands.LoadOrBuildTin(tr, surfIds);
                if (tin == null || tin.PointCount < 3) { Acad.Write("\n유효한 3D 지형 점이 부족합니다."); return; }

                var pl = (Entity)tr.GetObject(resPoly.ObjectId, OpenMode.ForRead);
                var boundary = ExtractPolylineVertices(pl);
                if (boundary.Count < 3) { Acad.Write("\n경계선 정점이 3개 이상이어야 합니다."); return; }

                var plan = new Terrain3DMath.EarthworkPlan
                {
                    Mode = s.Mode,
                    BaseElevation = s.PlanElevation,
                    SlopePercent = s.SlopePercent,
                    SlopeDirectionRad = s.SlopeDirectionDeg * (Math.PI / 180.0),
                    BaseX = boundary.Average(p => p.x),
                    BaseY = boundary.Average(p => p.y)
                };

                var ew = Terrain3DMath.CalculateBlockEarthwork(tin, boundary, plan, s.GridSize);
                if (ew.Cells.Count == 0) { Acad.Write("\n부지 내부 격자 지반고를 산출하지 못했습니다."); return; }

                Acad.EnsureLayer(tr, s.Layer, 7);

                // 격자별 텍스트 표기
                if (s.DrawGridText)
                {
                    double th = s.TextHeight;
                    double half = s.GridSize / 2.0;

                    foreach (var c in ew.Cells)
                    {
                        DrawBox(tr, new Point3d(c.X - half, c.Y + half, 0), c.Size, c.Size, s.Layer, 8);

                        // GH / FH / 절성토고
                        DrawText(tr, $"G:{c.GH:F2}", new Point3d(c.X, c.Y + th * 0.8, 0), th * 0.8, s.Layer, 7, TextHorizontalMode.TextCenter);
                        DrawText(tr, $"F:{c.FH:F2}", new Point3d(c.X, c.Y - th * 0.2, 0), th * 0.8, s.Layer, 4, TextHorizontalMode.TextCenter);

                        if (c.CutHeight > 0.001)
                            DrawText(tr, $"+{c.CutHeight:F2}", new Point3d(c.X, c.Y - th * 1.2, 0), th * 0.9, s.Layer, 1, TextHorizontalMode.TextCenter); // Red Cut
                        else if (c.FillHeight > 0.001)
                            DrawText(tr, $"-{c.FillHeight:F2}", new Point3d(c.X, c.Y - th * 1.2, 0), th * 0.9, s.Layer, 5, TextHorizontalMode.TextCenter); // Blue Fill
                    }
                }

                // 토적표 도면 작성
                if (s.DrawTable)
                {
                    var optPt = new PromptPointOptions("\n토적표(토공량 산출표)를 놓을 위치 클릭: ");
                    var resPt = Acad.Ed.GetPoint(optPt);
                    if (resPt.Status == PromptStatus.OK)
                    {
                        DrawEarthworkTable(tr, resPt.Value, ew, s.Layer, s.TextHeight);
                    }
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n[부지 토공량 산출 완료]");
                Acad.Write($"\n  부지 면적: {ew.TotalArea:N1}㎡ (평균 GH: {ew.AverageGH:F2}m, 평균 FH: {ew.AverageFH:F2}m)");
                Acad.Write($"\n  총 절토량(Cut): {ew.TotalCutVolume:N1}㎥ (절토면적: {ew.TotalCutArea:N1}㎡)");
                Acad.Write($"\n  총 성토량(Fill): {ew.TotalFillVolume:N1}㎥ (성토면적: {ew.TotalFillArea:N1}㎡)");
                Acad.Write($"\n  순 토공량: {(ew.NetVolume >= 0 ? "+" : "")}{ew.NetVolume:N1}㎥ ({(ew.NetVolume >= 0 ? "절토 우세" : "성토 우세")})");
                double fc = s.FactorC > 0 ? s.FactorC : 1.0;
                if (Math.Abs(fc - 1.0) > 1e-9)
                {
                    double need = ew.TotalFillVolume / fc;
                    double bal = ew.TotalCutVolume - need;
                    Acad.Write($"\n  토량환산(C={fc:0.###}): 성토 소요 절토량 {need:N1}㎥ → 유용 후 {(bal >= 0 ? "잔토(사토)" : "부족토(순성토)")} {Math.Abs(bal):N1}㎥");
                }

                if (s.SaveCsv) SaveEarthworkCsv(ew, fc);
            }
        }

        private static void SaveEarthworkCsv(Terrain3DMath.EarthworkResult ew, double factorC)
        {
            string path;
            if (Acad.IsConsole) path = Acad.GetString("격자 토적 CSV 저장 경로 (엔터 = 취소): ", true)?.Trim('"');
            else
            {
                var dlg = new Microsoft.Win32.SaveFileDialog { Title = "다온CAD - 격자 토적 CSV 저장", Filter = "CSV (*.csv)|*.csv", FileName = "격자토적.csv", OverwritePrompt = true };
                path = dlg.ShowDialog() == true ? dlg.FileName : null;
            }
            if (string.IsNullOrWhiteSpace(path)) return;
            var ic = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("번호,X,Y,격자(m),지반고GH,계획고FH,절토고,성토고,절토량(㎥),성토량(㎥)");
            int i = 0;
            foreach (var c in ew.Cells)
                sb.AppendLine(string.Join(",", (++i).ToString(ic), c.X.ToString("0.###", ic), c.Y.ToString("0.###", ic), c.Size.ToString("0.###", ic),
                    c.GH.ToString("0.###", ic), c.FH.ToString("0.###", ic), c.CutHeight.ToString("0.###", ic), c.FillHeight.ToString("0.###", ic),
                    c.CutVolume.ToString("0.###", ic), c.FillVolume.ToString("0.###", ic)));
            sb.AppendLine($"합계,,,,,,,,{ew.TotalCutVolume.ToString("0.###", ic)},{ew.TotalFillVolume.ToString("0.###", ic)}");
            sb.AppendLine($"토량환산계수C,{factorC.ToString("0.###", ic)},성토 소요 절토량,{(ew.TotalFillVolume / factorC).ToString("0.###", ic)}");
            try
            {
                System.IO.File.WriteAllText(path, sb.ToString(), new System.Text.UTF8Encoding(true));
                Acad.Write("\n격자 토적 CSV 저장: " + path);
            }
            catch (System.Exception ex) { Acad.Write("\nCSV 저장 실패: " + ex.Message); }
        }

        private static void DrawEarthworkTable(Transaction tr, Point3d ins, Terrain3DMath.EarthworkResult ew, string layer, double th)
        {
            double rowH = th * 2.3;
            double col1 = th * 8.0, col2 = th * 9.0;
            double totalW = col1 + col2;
            var cur = ins;

            // 표 헤더
            DrawText(tr, "부지 토공량 집계표 (토적표)", cur + new Vector3d(totalW / 2, th * 0.5, 0), th * 1.3, layer, 7, TextHorizontalMode.TextCenter);
            cur -= new Vector3d(0, rowH, 0);

            var rows = new (string title, string val, int col)[]
            {
                ("부지 총 면적", $"{ew.TotalArea:N1} ㎡", 7),
                ("평균 지반고 (GH)", $"{ew.AverageGH:F3} m", 7),
                ("평균 계획고 (FH)", $"{ew.AverageFH:F3} m", 4),
                ("총 절토량 (Cut)", $"{ew.TotalCutVolume:N1} ㎥", 1),
                ("총 성토량 (Fill)", $"{ew.TotalFillVolume:N1} ㎥", 5),
                ("순 토공량 (Net)", $"{(ew.NetVolume >= 0 ? "+" : "")}{ew.NetVolume:N1} ㎥", 2)
            };

            foreach (var r in rows)
            {
                DrawBox(tr, cur, totalW, rowH, layer, 8);
                DrawText(tr, r.title, cur + new Vector3d(th * 0.5, -rowH / 2, 0), th, layer, r.col, TextHorizontalMode.TextLeft);
                DrawText(tr, r.val, cur + new Vector3d(totalW - th * 0.5, -rowH / 2, 0), th, layer, r.col, TextHorizontalMode.TextRight);
                cur -= new Vector3d(0, rowH, 0);
            }
        }

        // ── 공통 CAD 그리기 유틸 ──────────────────────────────────────────

        /// <summary>레이어의 기존 객체를 지운다 (다시 실행 시 겹침 방지). 잠긴 레이어는 건너뜀.</summary>
        private static int ClearLayer(Transaction tr, string layer)
        {
            var r = Acad.Ed.SelectAll(new SelectionFilter(new[] { new TypedValue((int)DxfCode.LayerName, layer) }));
            if (r.Status != PromptStatus.OK) return 0;
            int n = 0;
            foreach (var id in r.Value.GetObjectIds())
                try { tr.GetObject(id, OpenMode.ForWrite).Erase(); n++; } catch (System.Exception) { }
            return n;
        }

        private static List<(double x, double y, string t)> ZoneTexts(Transaction tr, string layers)
        {
            var tv = new List<TypedValue> { new TypedValue((int)DxfCode.Start, "TEXT,MTEXT") };
            if (!string.IsNullOrWhiteSpace(layers)) tv.Add(new TypedValue((int)DxfCode.LayerName, string.Join(",", layers.Split(',').Select(x => x.Trim()))));
            var r = Acad.Ed.SelectAll(new SelectionFilter(tv.ToArray()));
            var list = new List<(double, double, string)>();
            if (r.Status != PromptStatus.OK) return list;
            foreach (var id in r.Value.GetObjectIds())
            {
                var e = tr.GetObject(id, OpenMode.ForRead);
                if (e is DBText d) list.Add((d.Position.X, d.Position.Y, d.TextString));
                else if (e is MText m) list.Add((m.Location.X, m.Location.Y, m.Text));
            }
            return list;
        }

        private static void DrawText(Transaction tr, string text, Point3d pos, double h, string layer, int colorAci, TextHorizontalMode hm)
        {
            var t = new DBText
            {
                TextString = text,
                Position = pos,
                Height = h,
                Layer = layer,
                Color = Color.FromColorIndex(ColorMethod.ByAci, (short)colorAci),
                HorizontalMode = hm,
                VerticalMode = TextVerticalMode.TextVerticalMid
            };
            t.AlignmentPoint = pos;
            Acad.Add(tr, t);
        }

        private static void DrawBox(Transaction tr, Point3d lt, double w, double h, string layer, int colorAci)
        {
            var pts = new Point2dCollection
            {
                new Point2d(lt.X, lt.Y),
                new Point2d(lt.X + w, lt.Y),
                new Point2d(lt.X + w, lt.Y - h),
                new Point2d(lt.X, lt.Y - h)
            };
            var pl = new Polyline(4) { Closed = true, Layer = layer, Color = Color.FromColorIndex(ColorMethod.ByAci, (short)colorAci) };
            for (int i = 0; i < 4; i++) pl.AddVertexAt(i, pts[i], 0, 0, 0);
            Acad.Add(tr, pl);
        }

        private static List<(double x, double y)> ExtractPolylineVertices(Entity ent)
        {
            var pts = new List<(double x, double y)>();
            if (ent is Polyline pl)
            {
                for (int i = 0; i < pl.NumberOfVertices; i++)
                    pts.Add((pl.GetPoint2dAt(i).X, pl.GetPoint2dAt(i).Y));
            }
            return pts;
        }

        private static bool PointInPolygon(double px, double py, List<(double x, double y)> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                bool yi = poly[i].y > py, yj = poly[j].y > py;
                if (yi != yj)
                {
                    double xcross = (poly[j].x - poly[i].x) * (py - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x;
                    if (px < xcross) inside = !inside;
                }
            }
            return inside;
        }
    }
}

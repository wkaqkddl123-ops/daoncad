using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Pipe;
using DaonCad.Civil.Section;
using DaonCad.Civil.Survey;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Draw.PipeNetAdvCommands))]

namespace DaonCad.Civil.Draw
{
    public enum ReviewMarkMode
    {
        [Label("관로 색 바꾸기 (오류 빨강·경고 노랑)")] ChangeColor,
        [Label("표시 레이어에 원·코드 표시 (원본 유지)")] Overlay,
    }

    /// <summary>PIPENETREVIEW·NETINSPECT·PIPENETEXCELVIEW 공통 설정 (명령별로 따로 저장)</summary>
    public sealed class PipeNetReviewSettings
    {
        [Setting("최소 토피 (m)", "검토 기준", Order = 1, Tip = "관 상단 기준. 지반고 속성이 있을 때만 검토")] public double MinCover { get; set; } = 1.0;
        [Setting("최소 구배 (%)", "검토 기준", Order = 2)] public double MinSlopePct { get; set; } = 0.2;
        [Setting("최소 유속 (m/s)", "검토 기준", Order = 3, Tip = "우수 0.8 / 오수 0.6")] public double MinVelocity { get; set; } = 0.8;
        [Setting("최대 유속 (m/s)", "검토 기준", Order = 4)] public double MaxVelocity { get; set; } = 3.0;
        [Setting("연결 허용오차 (m)", "검토 기준", Order = 5, Tip = "맨홀 ID가 없을 때 끝점-시점 거리로 하류 관로를 찾는다")] public double ConnectTolerance { get; set; } = 0.05;
        [Setting("속성 없는 관로 관경 가정 (mm, 0=미상)", "검토 기준", Order = 6, Tip = "0 이면 관경 감소 검토에서 제외 (이전 버전은 300 가정)")] public double DefaultDiameter { get; set; } = 0;
        [Setting("관로 속성(XData) 있는 객체만", "검토 기준", Order = 7, Tip = "관망 3D 가져오기로 만든 관로만 검토")] public bool OnlyAttributed { get; set; }

        [Setting("결과 표시", "표시", Order = 10, Radio = true)] public ReviewMarkMode Mark { get; set; } = ReviewMarkMode.ChangeColor;
        [Setting("표시 레이어", "표시", Order = 11, Pick = PickKind.Layer, EnableIf = "Mark=Overlay")] public string MarkLayer { get; set; } = "DC-관망검토";
        [Setting("표시 원 크기", "표시", Order = 12, EnableIf = "Mark=Overlay")] public double MarkSize { get; set; } = 1.0;
        [Setting("보고서 CSV 저장", "표시", Order = 13)] public bool SaveReport { get; set; } = true;
    }

    /// <summary>
    /// 잔여 6대 핵심 기능 및 4대 보완 과제 통합 AutoCAD 명령 클래스
    /// </summary>
    public sealed class PipeNetAdvCommands
    {
        // -------------------------------------------------------------
        // [2] 관망 상호 검토 및 이상구간 순회 (PIPENETREVIEW, NETINSPECT, PIPENETEXCELVIEW)
        // -------------------------------------------------------------
        [CommandMethod("DAONCAD", "PIPENETREVIEW", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void PipeNetReview()
        {
            var s = LoadReviewSettings("PIPENETREVIEW", "관망 3D 검토", "도면 관로(속성/Z)로 역구배·최소구배·하류 관경 감소·관저고 역단차·최소 토피·유속을 검토하고 결과를 표시합니다.");
            if (s != null) InspectPipelineInternal(s, false);
        }

        [CommandMethod("DAONCAD", "NETINSPECT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void NetInspect()
        {
            var s = LoadReviewSettings("NETINSPECT", "관망 이상구간 순회", "관망을 검토한 뒤 결함·경고 관로를 하나씩 확대해 보여 줍니다.");
            if (s != null) InspectPipelineInternal(s, true);
        }

        [CommandMethod("DAONCAD", "PIPENETEXCELVIEW", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void PipeNetExcelView()
        {
            var s = LoadReviewSettings("PIPENETEXCELVIEW", "관망 수리계산표 대조", "수리계산 엑셀/CSV(관로ID·관경·구배·유량·유속·관저고 열)를 도면 관로와 대조합니다. 열 이름은 한글·영문 별칭을 자동 인식합니다.");
            if (s == null) return;
            var file = Acad.PickFile("관망 수리계산 Excel/CSV 파일 선택", "수리계산표 (*.xlsx;*.csv;*.txt;*.tsv)|*.xlsx;*.csv;*.txt;*.tsv|모든 파일 (*.*)|*.*");
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return;

            List<PipeNetInspectEngine.PipeExcelData> excelData;
            try { excelData = ReadExcelData(PipeNetImport.ReadTable(file)); }
            catch (System.Exception ex) { Acad.Write($"\n[오류] Excel/CSV 파일 읽기 실패: {ex.Message}"); return; }
            if (excelData.Count == 0) { Acad.Write("\n수리계산 행을 찾지 못했습니다. 첫 행에 관로ID 열 머리글이 있어야 합니다."); return; }

            Acad.Write($"\n수리계산 데이터 {excelData.Count}개 행 로드 완료. 도면 관로와 대조를 시작합니다.");
            InspectPipelineInternal(s, true, excelData);
        }

        /// <summary>표 → 수리계산 행. 머리글 별칭(PIPE_ID/관로ID, DIAMETER_MM/관경, SLOPE/구배, FLOW/유량, VELOCITY/유속, 시점·종점 관저고)을 인식하고,
        /// 머리글을 못 찾으면 이전 고정 순서(ID, 관경, 구배, 유량, 유속)로 읽는다.</summary>
        internal static List<PipeNetInspectEngine.PipeExcelData> ReadExcelData(IList<string[]> rows)
        {
            var list = new List<PipeNetInspectEngine.PipeExcelData>();
            if (rows == null || rows.Count == 0) return list;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            double? Num(string[] r, int c)
            {
                if (c < 0 || c >= r.Length || string.IsNullOrWhiteSpace(r[c])) return null;
                var t = r[c].Trim().Replace(",", "").TrimEnd('%');
                return double.TryParse(t, System.Globalization.NumberStyles.Float, inv, out var v) ? v : (double?)null;
            }
            int hdr = -1; Dictionary<string, int> map = null;
            for (int i = 0; i < Math.Min(rows.Count, 10) && hdr < 0; i++)
            {
                var m = PipeNetImport.MapHeader(rows[i]);
                if (m.ContainsKey("PIPE_ID")) { hdr = i; map = m; }
            }
            int C(string key, int fallback) => map == null ? fallback : (map.TryGetValue(key, out var c) ? c : -1);
            int cId = C("PIPE_ID", 0), cDia = C("DIAMETER_MM", 1), cSlope = C("SLOPE_PCT", 2), cQ = C("FLOW", 3), cV = C("VELOCITY", 4),
                cSi = C("START_INVERT", -1), cEi = C("END_INVERT", -1);
            for (int i = (hdr >= 0 ? hdr + 1 : 1); i < rows.Count; i++)
            {
                var r = rows[i];
                if (r == null || r.Length == 0 || cId >= r.Length) continue;
                var id = r[cId]?.Trim();
                if (string.IsNullOrEmpty(id) || id.StartsWith("#")) continue;
                list.Add(new PipeNetInspectEngine.PipeExcelData
                {
                    PipeId = id, DiameterMm = Num(r, cDia), SlopePercent = Num(r, cSlope), FlowRate = Num(r, cQ), Velocity = Num(r, cV),
                    StartInvert = Num(r, cSi), EndInvert = Num(r, cEi)
                });
            }
            return list;
        }

        private static PipeNetReviewSettings LoadReviewSettings(string code, string title, string desc)
        {
            var s = SettingsStore.Load<PipeNetReviewSettings>(code);
            if (SettingsDialog.Show(code, title, desc, s, new[] { new DialogAction("go", "관로 선택") }) == null) return null;
            PipeNetReviewEngine.MinCoverStd = s.MinCover;
            PipeNetReviewEngine.MinSlopeStd = s.MinSlopePct;
            PipeNetReviewEngine.MinVelocityStd = s.MinVelocity;
            PipeNetReviewEngine.MaxVelocityStd = s.MaxVelocity;
            return s;
        }

        private static void InspectPipelineInternal(PipeNetReviewSettings s, bool autoInspectLoop, List<PipeNetInspectEngine.PipeExcelData> excelData = null)
        {
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE,POLYLINE3D") });
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n검토할 관망 객체 선택 (Enter = 도면 전체): " }, filter);
            ObjectId[] ids;
            if (sel.Status == PromptStatus.OK) ids = sel.Value.GetObjectIds();
            else if (sel.Status == PromptStatus.Error || sel.Status == PromptStatus.None)
            {
                var all = Acad.Ed.SelectAll(filter);
                if (all.Status != PromptStatus.OK) { Acad.Write("\n도면에 관로 객체가 없습니다."); return; }
                ids = all.Value.GetObjectIds();
            }
            else return;

            var items = new List<PipeNetInspectEngine.PipeInspectItem>();
            var idMap = new Dictionary<string, ObjectId>();
            int noData = 0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead) as Curve;
                    if (ent == null) continue;
                    if (ent.Layer == s.MarkLayer) continue;

                    var p = ReadPipeRecord(ent);
                    if (p == null && s.OnlyAttributed) continue;
                    var pStart = ent.StartPoint;
                    var pEnd = ent.EndPoint;
                    double planLen = Math.Sqrt(Math.Pow(pEnd.X - pStart.X, 2) + Math.Pow(pEnd.Y - pStart.Y, 2));
                    if (planLen < 0.01) continue;   // 맨홀 연직선 등
                    if (p == null) noData++;

                    string pipeId = p?.PipeId ?? ent.Handle.ToString();
                    double startInv = p?.StartInvert ?? pStart.Z;
                    double endInv = p?.EndInvert ?? pEnd.Z;
                    double? dia = p?.DiameterMm ?? (s.DefaultDiameter > 0 ? s.DefaultDiameter : (double?)null);
                    double slope = PipeNetImport.SlopePct(startInv, endInv, planLen);

                    string handleStr = ent.Handle.ToString();
                    items.Add(new PipeNetInspectEngine.PipeInspectItem
                    {
                        Handle = handleStr,
                        PipeId = pipeId,
                        FromMh = p?.StartMh ?? "",
                        ToMh = p?.EndMh ?? "",
                        StartPt = (pStart.X, pStart.Y, startInv),
                        EndPt = (pEnd.X, pEnd.Y, endInv),
                        PlanLength = planLen,
                        StartInvert = startInv,
                        EndInvert = endInv,
                        DiameterMm = dia,
                        Material = p?.Material ?? "",
                        SlopePercent = slope,
                        GroundStart = p?.GroundStart,
                        GroundEnd = p?.GroundEnd,
                        Velocity = p?.Velocity
                    });
                    idMap[handleStr] = id;
                }
                tr.Commit();
            }

            if (items.Count == 0)
            {
                Acad.Write("\n유효한 관로 객체를 찾을 수 없습니다.");
                return;
            }
            if (noData > 0) Acad.Write($"\n관로 속성(관망 3D 가져오기 XData)이 없는 객체 {noData}개는 선의 Z를 관저고로 보고 검토합니다" + (s.DefaultDiameter > 0 ? $" (관경 D{s.DefaultDiameter:0} 가정)." : " (관경 미상 → 관경 검토 제외)."));

            // 1. 관망 위상 및 엔지니어링 검토
            var summary = PipeNetInspectEngine.InspectPipes(items, s.ConnectTolerance);

            // 2. 외부 수리계산 데이터 대조
            if (excelData != null && excelData.Count > 0)
                PipeNetInspectEngine.CompareWithExcel(summary, excelData);

            // 3. 도면 표시: 색 변경(오류=빨강 1, 경고=노랑 2) 또는 별도 레이어 표시
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (s.Mark == ReviewMarkMode.Overlay) Acad.EnsureLayer(tr, s.MarkLayer, 1);
                foreach (var item in summary.Items)
                {
                    if (item.Severity == ReviewSeverity.Ok || !idMap.TryGetValue(item.Handle, out var id)) continue;
                    short color = (short)(item.Severity == ReviewSeverity.Error ? 1 : 2);
                    if (s.Mark == ReviewMarkMode.ChangeColor)
                    {
                        if (tr.GetObject(id, OpenMode.ForWrite) is Entity ent) ent.ColorIndex = color;
                    }
                    else
                    {
                        var mid = new Point3d((item.StartPt.X + item.EndPt.X) / 2, (item.StartPt.Y + item.EndPt.Y) / 2, 0);
                        double r = Math.Max(s.MarkSize, 0.1);
                        var c = new Circle(mid, Vector3d.ZAxis, r) { ColorIndex = color };
                        Acad.Add(tr, c, s.MarkLayer);
                        var codes = string.Join(",", item.Findings.Select(f => f.Code).Distinct());
                        var t = new DBText { Position = new Point3d(mid.X + r * 1.2, mid.Y, 0), Height = r * 0.8, TextString = item.PipeId + " " + codes, ColorIndex = color };
                        Acad.Add(tr, t, s.MarkLayer);
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            Acad.Write("\n========================================================");
            Acad.Write($"\n[관망 3D 및 수리계산 검토 완료] 기준: 최소토피 {PipeNetReviewEngine.MinCoverStd:0.0#}m, 최소구배 {PipeNetReviewEngine.MinSlopeStd:0.0##}%, 유속 {PipeNetReviewEngine.MinVelocityStd:0.0#}~{PipeNetReviewEngine.MaxVelocityStd:0.0#}m/s");
            Acad.Write($"\n  총 관로: {summary.TotalPipes}개 | 정상(OK): {summary.OkCount}개 | 경고: {summary.WarningCount}개 | 오류(결함): {summary.ErrorCount}개");
            if (summary.ExcelOnlyIds.Count > 0)
                Acad.Write($"\n  수리계산표에만 있고 도면에 없는 관로 {summary.ExcelOnlyIds.Count}개: " + string.Join(", ", summary.ExcelOnlyIds.Take(20)) + (summary.ExcelOnlyIds.Count > 20 ? " …" : ""));
            Acad.Write("\n========================================================");

            // 4. 결함 관로 순회 검토 모드
            var defectList = summary.DefectItems;
            if (defectList.Count > 0 && autoInspectLoop)
            {
                Acad.Write($"\n총 {defectList.Count}개의 결함/경고 관로가 발견되었습니다. 순회 검토를 시작합니다.");
                for (int i = 0; i < defectList.Count; i++)
                {
                    var d = defectList[i];
                    if (idMap.TryGetValue(d.Handle, out var id)) ZoomToEntity(id);

                    string msg = string.Join(" | ", d.Findings.Select(f => f.Message));
                    if (!string.IsNullOrEmpty(d.ExcelDiffMessage) && !msg.Contains(d.ExcelDiffMessage)) msg += $" [수리계산표: {d.ExcelDiffMessage}]";

                    Acad.Write($"\n[{i + 1}/{defectList.Count}] 관로 {d.PipeId} ({(d.DiameterMm.HasValue ? "D" + d.DiameterMm.Value.ToString("F0") : "관경 미상")}, L={d.PlanLength:F1}m, S={d.SlopePercent:F3}%): {msg}");

                    if (i < defectList.Count - 1)
                    {
                        var kw = Acad.AskKeyword("\n[다음(N)/이전(P)/종료(X)] <N>: ", new[] { "N", "P", "X" }, "N");
                        if (kw == null || kw == "X") break;
                        if (kw == "P") i = Math.Max(-1, i - 2);
                    }
                }
            }

            // 5. 검토 보고서 CSV 저장
            if ((defectList.Count > 0 || summary.ExcelOnlyIds.Count > 0) && s.SaveReport)
            {
                string outPath = Tables.PickSaveFile("관망 검토 보고서(.csv) 저장", "CSV 파일 (*.csv)|*.csv", $"관망검토보고서_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
                if (!string.IsNullOrWhiteSpace(outPath))
                {
                    File.WriteAllText(outPath, PipeNetInspectEngine.ExportToCsv(summary), new UTF8Encoding(true));
                    Acad.Write($"\n검토 보고서 CSV 저장 완료: {outPath}");
                }
            }
        }

        private static void ZoomToEntity(ObjectId id)
        {
            try
            {
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (ent != null)
                    {
                        var ext = ent.GeometricExtents;
                        var view = new ViewTableRecord
                        {
                            CenterPoint = new Point2d((ext.MinPoint.X + ext.MaxPoint.X) * 0.5, (ext.MinPoint.Y + ext.MaxPoint.Y) * 0.5),
                            Height = Math.Max(ext.MaxPoint.Y - ext.MinPoint.Y, 10.0) * 2.5,
                            Width = Math.Max(ext.MaxPoint.X - ext.MinPoint.X, 10.0) * 2.5
                        };
                        Acad.Ed.SetCurrentView(view);
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            catch { }
        }

        // -------------------------------------------------------------
        // [3] 종단 테이블 스킨 치환 및 작도 (PROFILESKIN)
        // -------------------------------------------------------------
        [CommandMethod("DAONCAD", "PROFILESKIN", CommandFlags.Modal)]
        public void ProfileSkin()
        {
            var kw = Acad.AskKeyword("\n적용할 종단 스킨 선택 [도로토목(D)/하수관로(P)/파일열기(F)/스킨내보내기(E)] <D>: ", new[] { "D", "P", "F", "E" }, "D");
            if (kw == null) return;
            ProfileTableSkin skin;
            if (kw == "P") skin = ProfileTableSkin.CreatePipeDrainSkin();
            else if (kw == "F")
            {
                var file = Acad.PickFile("종단 스킨 JSON 파일 선택", "JSON 파일 (*.json)|*.json|모든 파일 (*.*)|*.*");
                if (string.IsNullOrEmpty(file) || !File.Exists(file)) return;
                try { skin = ProfileTableSkin.FromJson(File.ReadAllText(file)); }
                catch (System.Exception ex) when (ex is FormatException || ex is IOException || ex is UnauthorizedAccessException)
                { Acad.Write("\n서식 읽기 실패: " + ex.Message); return; }
            }
            else if (kw == "E")
            {
                var defaultSkin = ProfileTableSkin.CreateDefaultCivilSkin();
                string savePath = Tables.PickSaveFile("종단 서식 저장", "JSON (*.json)|*.json", defaultSkin.SkinName + ".json");
                if (string.IsNullOrWhiteSpace(savePath)) return;
                try { File.WriteAllText(savePath, defaultSkin.ToJson(), Encoding.UTF8); }
                catch (System.Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                { Acad.Write("\n서식 저장 실패: " + ex.Message); return; }
                Acad.Write($"\n표준 종단 스킨 서식이 저장되었습니다: {savePath}");
                return;
            }
            else
            {
                skin = ProfileTableSkin.CreateDefaultCivilSkin();
            }

            Acad.Write($"\n종단 테이블 스킨 [{skin.SkinName}] 로드 완료. ({skin.Bands.Count}개 밴드 구성)");

            var ppr = Acad.Ed.GetPoint(new PromptPointOptions("\n종단 테이블 헤더를 작도할 기준점(좌하단) 지정 (Enter = 설정만 완료): ") { AllowNone = true });
            if (ppr.Status == PromptStatus.OK)
            {
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, "DC-종단-표", 7);
                    Acad.EnsureLayer(tr, "DC-종단-문자", 2);
                    var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);

                    var tbl = new Table();
                    tbl.SetSize(skin.Bands.Count + 1, 2);
                    tbl.Position = ppr.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                    tbl.Layer = "DC-종단-표";
                    tbl.Columns[0].Width = skin.HeaderWidth;
                    tbl.Columns[1].Width = skin.ColumnWidth * 5.0; // 기본 샘플 5구간

                    // 타이틀 행
                    tbl.Cells[0, 0].TextString = $"종단 테이블 [{skin.SkinName}]";
                    tbl.MergeCells(CellRange.Create(tbl, 0, 0, 0, 1));

                    // 각 밴드 행
                    for (int i = 0; i < skin.Bands.Count; i++)
                    {
                        var b = skin.Bands[i];
                        int row = i + 1;
                        tbl.Rows[row].Height = b.RowHeight;
                        tbl.Cells[row, 0].TextHeight = b.TextHeight * skin.TextScale;
                        tbl.Cells[row, 1].TextHeight = b.TextHeight * skin.TextScale;
                        tbl.Cells[row, 0].TextString = b.Title;
                        tbl.Cells[row, 1].TextString = "-"; // 데이터 영역 자리 표시
                    }

                    tbl.GenerateLayout();
                    btr.AppendEntity(tbl);
                    global::DaonCad.Core.AnnotationFont.Register(tr, tbl, true);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\n도면에 [{skin.SkinName}] 종단 밴드 테이블 작도 완료.");
                }
            }
        }

        // -------------------------------------------------------------
        // [4] SHP 관망 전용 가져오기 (PIPESHPIMPORT)
        // -------------------------------------------------------------
        [CommandMethod("DAONCAD", "PIPESHPIMPORT", CommandFlags.Modal)]
        public void PipeShpImport()
        {
            const string code = "PIPESHPIMPORT";
            var s = SettingsStore.Load<PipeShpImportSettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "SHP 관망 가져오기",
                    "관로·맨홀 SHP(DBF 속성 포함)를 관저고·지반고로 3D 관망으로 그리고, 미연결 관로·고립 맨홀을 찾아 표시합니다.",
                    s, new[] { new DialogAction("go", "SHP 선택") }) == null) return;
            if (s.TextHeight <= 0) s.TextHeight = 1.5;

            var file = Acad.PickFile("국토부 표준 관망 SHP 파일 선택", "Shapefile (*.shp)|*.shp|모든 파일 (*.*)|*.*");
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return;
            string dbfFile = Path.ChangeExtension(file, ".dbf");
            if (!File.Exists(dbfFile)) { Acad.Write($"\n[오류] 속성 파일(.dbf)을 찾을 수 없습니다: {Path.GetFileName(dbfFile)}"); return; }

            PipeShpEngine.PipeImportResult result;
            try
            {
                using (var shpStream = File.OpenRead(file))
                using (var dbfStream = File.OpenRead(dbfFile))
                    result = PipeShpEngine.ParseShapefile(shpStream, dbfStream);
            }
            catch (System.Exception ex) { Acad.Write($"\n[오류] SHP 파일 읽기 실패: {ex.Message}"); return; }
            if (result.Pipes.Count == 0 && result.Manholes.Count == 0) { Acad.Write("\n관로·맨홀이 없습니다."); return; }

            var conn = PipeShpEngine.AnalyzeConnectivity(result);
            double Zv(double z) => s.Use3d ? z : 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.PipeLayer, 1);
                Acad.EnsureLayer(tr, s.ManholeLayer, 2);
                if (s.PipeLabel || s.ManholeLabel) Acad.EnsureLayer(tr, s.LabelLayer, 7);
                if (s.MarkOpen && conn.UnconnectedPipeCount + conn.IsolatedManholeCount > 0) Acad.EnsureLayer(tr, s.OpenLayer, 6);

                foreach (var p in result.Pipes)
                {
                    var a = new Point3d(p.StartPt.X, p.StartPt.Y, Zv(p.StartPt.Z));
                    var b = new Point3d(p.EndPt.X, p.EndPt.Y, Zv(p.EndPt.Z));
                    if (a.DistanceTo(b) < 1e-9) continue;
                    var line = new Line(a, b) { LineWeight = LineWeight.LineWeight050 };
                    Acad.Add(tr, line, s.PipeLayer);
                    if (s.PipeLabel)
                    {
                        double ang = 0;
                        if (s.AlongPipe)
                        {
                            ang = Math.Atan2(b.Y - a.Y, b.X - a.X);
                            if (ang > Math.PI / 2) ang -= Math.PI; else if (ang <= -Math.PI / 2) ang += Math.PI;   // 거꾸로 읽히지 않게
                        }
                        var mid = new Point3d((a.X + b.X) / 2 - Math.Sin(ang) * s.TextHeight * 0.8, (a.Y + b.Y) / 2 + Math.Cos(ang) * s.TextHeight * 0.8, (a.Z + b.Z) / 2);
                        Acad.AddText(tr, mid, s.TextHeight, $"{p.PipeId} D{p.DiameterMm:F0} {p.Material} L={p.Length:F1}m S={p.SlopePercent:F2}%",
                            s.LabelLayer, ang, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    }
                    if (s.MarkOpen && conn.PipeOpenEnds.TryGetValue(p.PipeId ?? "", out var ends))
                    {
                        if (ends.Contains("From")) Acad.Add(tr, new Circle(a, Vector3d.ZAxis, s.MarkRadius), s.OpenLayer);
                        if (ends.Contains("To")) Acad.Add(tr, new Circle(b, Vector3d.ZAxis, s.MarkRadius), s.OpenLayer);
                    }
                }

                var isolated = new HashSet<string>(conn.IsolatedManholeIds, StringComparer.OrdinalIgnoreCase);
                foreach (var mh in result.Manholes)
                {
                    double dmm = mh.DiameterMm > 0 ? mh.DiameterMm : (s.DefaultManholeMm > 0 ? s.DefaultManholeMm : 900);
                    var c = new Point3d(mh.Position.X, mh.Position.Y, Zv(mh.InvertEl));
                    Acad.Add(tr, new Circle(c, Vector3d.ZAxis, dmm / 2000.0), s.ManholeLayer);
                    if (s.ManholeLabel)
                        Acad.AddText(tr, new Point3d(c.X + dmm / 2000.0 + s.TextHeight * 0.3, c.Y, Zv(mh.GroundEl)), s.TextHeight * 0.8,
                            $"{mh.MhId} GL={mh.GroundEl:F2} IL={mh.InvertEl:F2}", s.LabelLayer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                    if (s.MarkOpen && isolated.Contains(mh.MhId ?? ""))
                        Acad.Add(tr, new Circle(c, Vector3d.ZAxis, Math.Max(s.MarkRadius, dmm / 2000.0 * 1.5)), s.OpenLayer);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            Acad.Write($"\n[관망 SHP 가져오기 완료] 관로: {result.Pipes.Count}개 (총 연장: {result.Summary.TotalLengthM:F1}m), 맨홀: {result.Manholes.Count}개");
            Acad.Write($"\n[연결성 검사] 미연결 관로(개방 끝): {conn.UnconnectedPipeCount}개, 고립 맨홀: {conn.IsolatedManholeCount}개");
            const int max = 20;
            foreach (var pid in conn.UnconnectedPipeIds.Take(max))
                Acad.Write($"\n  - 미연결 관로 {pid} (개방 끝: {conn.PipeOpenEnds[pid]})");
            foreach (var mid in conn.IsolatedManholeIds.Take(max))
                Acad.Write($"\n  - 고립 맨홀 {mid}");
            if (conn.UnconnectedPipeCount > max || conn.IsolatedManholeCount > max)
                Acad.Write($"\n  … 목록은 {max}개까지만 표시" + (s.MarkOpen ? $" — 전체는 도면의 '{s.OpenLayer}' 레이어 원으로 확인" : ""));
            if (conn.UnconnectedPipeCount + conn.IsolatedManholeCount == 0)
                Acad.Write(" — 모두 정상 연결");
            foreach (var kv in result.Summary.LengthByDiameter)
            {
                Acad.Write($"\n  - {kv.Key}: {kv.Value:F1}m");
            }
        }

        // -------------------------------------------------------------
        // [5] 지적 소유구분 자동 스타일 (CADASTRALOWNERSTYLE)
        // -------------------------------------------------------------
        private static readonly (CadastralOwnerClassifier.OwnerType Type, string Name)[] OwnerTypes =
        {
            (CadastralOwnerClassifier.OwnerType.National, "국유지"), (CadastralOwnerClassifier.OwnerType.Public, "공유지"),
            (CadastralOwnerClassifier.OwnerType.Private, "사유지"), (CadastralOwnerClassifier.OwnerType.Corporate, "법인"),
            (CadastralOwnerClassifier.OwnerType.Clan, "종중"), (CadastralOwnerClassifier.OwnerType.Unknown, "미분류"),
        };
        private const string CadHatchLayer = "DC-지적-해치";
        private const string CadJibunLayer = "DC-지적-지번";

        [CommandMethod("DAONCAD", "CADASTRALOWNERSTYLE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void CadastralOwnerStyle()
        {
            const string code = "CADASTRALOWNERSTYLE";
            var s = SettingsStore.Load<CadastralOwnerSettings>(code);
            var key = SettingsDialog.Show(code, "지적 소유구분 스타일",
                "연속지적도 SHP를 소유구분별 레이어로 불러오거나, 도면의 필지 폴리선을 필지 안 소유자 문자로 분류합니다.",
                s, new[] { new DialogAction("F", "SHP 불러오기"), new DialogAction("S", "도면 필지 분류") },
                "국유지(빨강) · 공유지(청록) · 사유지(흰색) · 법인(초록) · 종중(자홍) · 미분류(회색)\n분류 기준: 소유구분코드 01~09 또는 소유자명(대한민국·국토교통부 → 국유, ○○시·○○군 → 공유, 주식회사·조합 → 법인, 종중·문중 → 종중, 개인 이름 → 사유)");
            if (key == null) return;
            SettingsStore.Save(code, s);
            if (s.TextHeight <= 0) s.TextHeight = 2.0;
            if (key == "S") { ClassifyDrawingParcels(s); return; }

            var file = Acad.PickFile("연속지적도 SHP 파일 선택", "Shapefile (*.shp)|*.shp|모든 파일 (*.*)|*.*");
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return;
            string dbfFile = Path.ChangeExtension(file, ".dbf");
            if (!File.Exists(dbfFile)) { Acad.Write($"\n[오류] 속성 파일(.dbf)을 찾을 수 없습니다: {Path.GetFileName(dbfFile)}"); return; }

            CadastralOwnerEngine.CadastralAnalysisResult result;
            try
            {
                using (var shpStream = File.OpenRead(file))
                using (var dbfStream = File.OpenRead(dbfFile))
                    result = CadastralOwnerEngine.ParseShapefile(shpStream, dbfStream);
            }
            catch (System.Exception ex) { Acad.Write($"\n[오류] 지적도 SHP 읽기 실패: {ex.Message}"); return; }
            if (result.Parcels.Count == 0) { Acad.Write("\n필지가 없습니다."); return; }

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                EnsureOwnerLayers(tr);
                if (s.Label != CadLabel.None) Acad.EnsureLayer(tr, CadJibunLayer, 2);
                foreach (var p in result.Parcels)
                {
                    var style = CadastralOwnerClassifier.GetStyle(p.OwnerType);
                    foreach (var part in p.Polygons)
                    {
                        if (part.Count < 3) continue;
                        var pts = part.Select(q => new Point2d(q.X, q.Y)).ToList();
                        if (pts[0].GetDistanceTo(pts[pts.Count - 1]) < 1e-9) pts.RemoveAt(pts.Count - 1);
                        if (pts.Count < 3) continue;
                        var pline = new Polyline(pts.Count);
                        for (int i = 0; i < pts.Count; i++) pline.AddVertexAt(i, pts[i], 0, 0, 0);
                        pline.Closed = true;
                        var plId = Acad.Add(tr, pline, style.LayerName);
                        if (s.Hatch) HatchParcel(tr, plId, style, s.HatchScale);
                        if (s.Label != CadLabel.None && !string.IsNullOrWhiteSpace(p.Jibun))
                        {
                            string text = s.Label == CadLabel.Jibun ? p.Jibun : $"{p.Jibun} ({p.OwnerTypeName})";
                            Acad.AddText(tr, LabelPoint(pts), s.TextHeight, text, CadJibunLayer, 0,
                                TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                        }
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            Acad.Write($"\n[지적도 소유구분 분류 완료] 총 {result.TotalParcels}필지, 총 면적: {result.TotalAreaM2:F1}㎡ ({result.TotalAreaPyeong:F1}평)");
            foreach (var sm in result.Summaries)
                Acad.Write($"\n  - {sm.TypeName} ({sm.LayerName}): {sm.ParcelCount}필지, {sm.TotalAreaM2:F1}㎡ ({sm.AreaRatioPercent:F1}%)");

            if (s.Table)
            {
                var ppr = Acad.Ed.GetPoint(new PromptPointOptions("\n소유구분 총괄 집계표를 삽입할 기준점 지정 (Enter = 건너뜀): ") { AllowNone = true });
                if (ppr.Status == PromptStatus.OK)
                    DrawCadastralTable(ppr.Value, result.Summaries, result.TotalParcels, result.TotalAreaM2, result.TotalAreaPyeong, s.TextHeight);
            }
            if (s.Csv)
            {
                string csv = Tables.PickSaveFile("소유구분별 토지조서 CSV 저장", "CSV (*.csv)|*.csv",
                    Path.GetFileNameWithoutExtension(file) + "_소유구분_토지조서.csv");
                if (!string.IsNullOrEmpty(csv))
                {
                    // BOM 포함 UTF-8 — 엑셀에서 한글이 깨지지 않음
                    File.WriteAllText(csv, CadastralOwnerEngine.ExportToCsv(result), new UTF8Encoding(true));
                    Acad.Write($"\n토지조서 CSV 저장: {csv}");
                }
            }
        }

        private static void EnsureOwnerLayers(Transaction tr)
        {
            foreach (var t in OwnerTypes)
            {
                var st = CadastralOwnerClassifier.GetStyle(t.Type);
                Acad.EnsureLayer(tr, st.LayerName, st.ColorIndex);
            }
        }

        /// <summary>문자 놓을 점: 면적 중심이 필지 안이면 그것, 아니면 가로 중앙선 위 가장 긴 안쪽 구간의 가운데.</summary>
        private static Point3d LabelPoint(IList<Point2d> pts)
        {
            var poly = pts.Select(p => (x: p.X, y: p.Y)).ToList();
            double a = 0, cx = 0, cy = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i]; var q = pts[(i + 1) % pts.Count];
                double c = p.X * q.Y - q.X * p.Y;
                a += c; cx += (p.X + q.X) * c; cy += (p.Y + q.Y) * c;
            }
            if (Math.Abs(a) > 1e-12)
            {
                cx /= 3 * a; cy /= 3 * a;
                if (SectionMath.InPolygon(poly, cx, cy)) return new Point3d(cx, cy, 0);
            }
            double ymid = (pts.Min(p => p.Y) + pts.Max(p => p.Y)) / 2;
            var xs = new List<double>();
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i]; var q = pts[(i + 1) % pts.Count];
                if ((p.Y > ymid) != (q.Y > ymid)) xs.Add(p.X + (ymid - p.Y) / (q.Y - p.Y) * (q.X - p.X));
            }
            xs.Sort();
            double bx = pts.Average(p => p.X), best = -1;
            for (int i = 0; i + 1 < xs.Count; i += 2)
                if (xs[i + 1] - xs[i] > best) { best = xs[i + 1] - xs[i]; bx = (xs[i] + xs[i + 1]) / 2; }
            return new Point3d(bx, ymid, 0);
        }

        private static void HatchParcel(Transaction tr, ObjectId plId, CadastralOwnerClassifier.OwnerStyle st, double scale)
        {
            try
            {
                Acad.EnsureLayer(tr, CadHatchLayer, 8);
                var h = new Hatch();
                Acad.Add(tr, h, CadHatchLayer);
                h.SetHatchPattern(HatchPatternType.PreDefined, st.HatchPattern);
                if (st.HatchPattern != "SOLID") h.PatternScale = scale > 0 ? scale : 1.0;
                h.ColorIndex = st.ColorIndex;
                h.Transparency = new Autodesk.AutoCAD.Colors.Transparency((byte)Math.Round(255 * (100 - Math.Max(0, Math.Min(90, st.TransparencyPercent))) / 100.0));
                h.AppendLoop(HatchLoopTypes.Outermost, new ObjectIdCollection(new[] { plId }));
                h.EvaluateHatch(true);
            }
            catch (System.Exception) { }
        }

        private static CadastralOwnerClassifier.OwnerType ToOwnerType(CadFixedType t)
        {
            switch (t)
            {
                case CadFixedType.National: return CadastralOwnerClassifier.OwnerType.National;
                case CadFixedType.Public: return CadastralOwnerClassifier.OwnerType.Public;
                case CadFixedType.Corporate: return CadastralOwnerClassifier.OwnerType.Corporate;
                case CadFixedType.Clan: return CadastralOwnerClassifier.OwnerType.Clan;
                case CadFixedType.Unknown: return CadastralOwnerClassifier.OwnerType.Unknown;
                default: return CadastralOwnerClassifier.OwnerType.Private;
            }
        }

        private static readonly HashSet<string> Jimok28 = new HashSet<string>
        {
            "전", "답", "과", "목", "임", "광", "염", "대", "장", "학", "차", "주", "창", "도", "철", "제", "천", "구", "유", "양", "수", "공", "체", "원", "종", "사", "묘", "잡",
            "과수원", "목장용지", "임야", "광천지", "염전", "대지", "공장용지", "학교용지", "주차장", "주유소용지", "창고용지", "도로", "철도용지",
            "제방", "하천", "구거", "유지", "양어장", "수도용지", "공원", "체육용지", "유원지", "종교용지", "사적지", "묘지", "잡종지",
        };

        /// <summary>
        /// 필지 안 문자들로 소유구분 판정. 소유 기관·단체 낱말이 있는 문자가 우선이고,
        /// 그 다음 사람 이름 모양(한글 2~5자, "외 N인" 허용)이면 사유지, 둘 다 없으면 미분류.
        /// 지번·면적처럼 숫자가 든 문자와 지목은 판정에서 뺀다.
        /// </summary>
        internal static (CadastralOwnerClassifier.OwnerType Type, string Owner) JudgeOwner(IEnumerable<string> texts)
        {
            string person = null;
            var order = new[] { CadastralOwnerClassifier.OwnerType.National, CadastralOwnerClassifier.OwnerType.Public,
                CadastralOwnerClassifier.OwnerType.Corporate, CadastralOwnerClassifier.OwnerType.Clan };
            (CadastralOwnerClassifier.OwnerType Type, string Owner)? found = null;
            foreach (var raw in texts)
            {
                string t = (raw ?? "").Trim();
                if (t.Length == 0) continue;
                string bare = System.Text.RegularExpressions.Regex.Replace(t, @"\s*외\s*\d+\s*(인|명)$", "");
                if (Jimok28.Contains(bare)) continue;
                if (bare.Any(char.IsDigit)) continue;
                var (type, _) = CadastralOwnerClassifier.ClassifyOwner(bare);
                if (type != CadastralOwnerClassifier.OwnerType.Private && type != CadastralOwnerClassifier.OwnerType.Unknown)
                {
                    if (found == null || Array.IndexOf(order, type) < Array.IndexOf(order, found.Value.Type)) found = (type, t);
                }
                else if (person == null && System.Text.RegularExpressions.Regex.IsMatch(bare, @"^[가-힣]{2,5}$")) person = t;
            }
            if (found != null) return found.Value;
            if (person != null) return (CadastralOwnerClassifier.OwnerType.Private, person);
            return (CadastralOwnerClassifier.OwnerType.Unknown, "");
        }

        private static List<Point2d> CurvePoints(Curve c)
        {
            var list = new List<Point2d>();
            if (c is Polyline pl) { for (int i = 0; i < pl.NumberOfVertices; i++) list.Add(pl.GetPoint2dAt(i)); return list; }
            try
            {
                int n = (int)Math.Round(c.EndParam);
                for (int i = 0; i < n; i++) { var p = c.GetPointAtParameter(i); list.Add(new Point2d(p.X, p.Y)); }
            }
            catch (System.Exception) { }
            return list;
        }

        private static void ClassifyDrawingParcels(CadastralOwnerSettings s)
        {
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n분류할 필지(닫힌 폴리선) 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE,POLYLINE") }));
            if (sel.Status != PromptStatus.OK) return;

            var layerSet = new HashSet<string>((s.TextLayers ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
            var counts = new Dictionary<CadastralOwnerClassifier.OwnerType, (int n, double a)>();
            int open = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                EnsureOwnerLayers(tr);
                var texts = new List<(double x, double y, string s)>();
                if (s.Source == CadSelSource.InsideText)
                {
                    var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                    foreach (ObjectId id in space)
                    {
                        string dxf = id.ObjectClass.DxfName;
                        if (dxf != "TEXT" && dxf != "MTEXT") continue;
                        var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                        if (layerSet.Count > 0 && !layerSet.Contains(e.Layer)) continue;
                        if (e is DBText dt) { var p = dt.HorizontalMode == TextHorizontalMode.TextLeft && dt.VerticalMode == TextVerticalMode.TextBase ? dt.Position : dt.AlignmentPoint; texts.Add((p.X, p.Y, dt.TextString)); }
                        else if (e is MText mt) foreach (var line in mt.Text.Split('\n')) texts.Add((mt.Location.X, mt.Location.Y, line));
                    }
                }
                var fixedType = ToOwnerType(s.Fixed);
                foreach (var id in sel.Value.GetObjectIds())
                {
                    var c = tr.GetObject(id, OpenMode.ForWrite) as Curve;
                    if (c == null) continue;
                    if (!c.Closed) { open++; continue; }
                    var type = fixedType;
                    if (s.Source == CadSelSource.InsideText)
                    {
                        var pts = CurvePoints(c);
                        var poly = pts.Select(p => (x: p.X, y: p.Y)).ToList();
                        var ex = c.GeometricExtents;
                        var inside = texts.Where(t => t.x >= ex.MinPoint.X && t.x <= ex.MaxPoint.X && t.y >= ex.MinPoint.Y && t.y <= ex.MaxPoint.Y
                                                      && poly.Count >= 3 && SectionMath.InPolygon(poly, t.x, t.y)).Select(t => t.s);
                        type = JudgeOwner(inside).Type;
                    }
                    var st = CadastralOwnerClassifier.GetStyle(type);
                    c.Layer = st.LayerName;
                    c.ColorIndex = 256;   // 레이어 색
                    if (s.Hatch) HatchParcel(tr, id, st, s.HatchScale);
                    double area = Math.Abs(c.Area);
                    counts[type] = counts.TryGetValue(type, out var v) ? (v.n + 1, v.a + area) : (1, area);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            int total = counts.Values.Sum(v => v.n);
            double totalA = counts.Values.Sum(v => v.a);
            Acad.Write($"\n필지 {total}개 소유구분 분류 완료" + (open > 0 ? $" (닫히지 않은 폴리선 {open}개 제외)" : "") + ":");
            var sums = new List<CadastralOwnerEngine.OwnerTypeSummary>();
            foreach (var t in OwnerTypes)
            {
                if (!counts.TryGetValue(t.Type, out var v)) continue;
                var st = CadastralOwnerClassifier.GetStyle(t.Type);
                Acad.Write($"\n  - {t.Name}: {v.n}필지, {v.a:F1}㎡");
                sums.Add(new CadastralOwnerEngine.OwnerTypeSummary { Type = t.Type, TypeName = t.Name, LayerName = st.LayerName, ColorIndex = st.ColorIndex,
                    ParcelCount = v.n, TotalAreaM2 = v.a, AreaRatioPercent = totalA > 0 ? v.a / totalA * 100 : 0 });
            }
            if (counts.ContainsKey(CadastralOwnerClassifier.OwnerType.Unknown))
                Acad.Write("\n  (미분류 = 필지 안에서 소유자 문자를 찾지 못함. 문자 레이어 설정을 확인하거나 '한 종류로 지정'으로 다시 분류하세요.)");
            if (s.Table && sums.Count > 0)
            {
                var ppr = Acad.Ed.GetPoint(new PromptPointOptions("\n소유구분 집계표를 삽입할 기준점 지정 (Enter = 건너뜀): ") { AllowNone = true });
                if (ppr.Status == PromptStatus.OK) DrawCadastralTable(ppr.Value, sums, total, totalA, totalA * 0.3025, s.TextHeight);
            }
        }

        // -------------------------------------------------------------
        // [5-1] 지적 소유구분 범례표 작도 (CADASTRALLEGEND)
        // -------------------------------------------------------------
        [CommandMethod("DAONCAD", "CADASTRALLEGEND", CommandFlags.Modal)]
        public void CadastralLegend()
        {
            var s = SettingsStore.Load<CadastralOwnerSettings>("CADASTRALOWNERSTYLE");
            var summaries = new List<CadastralOwnerEngine.OwnerTypeSummary>();
            double totalArea = 0.0;
            int totalCount = 0;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                // 현재 공간의 닫힌 필지 폴리선만 (다른 배치·열린 선은 면적이 의미 없음)
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                var acc = new Dictionary<string, (int n, double a)>(StringComparer.OrdinalIgnoreCase);
                foreach (ObjectId id in space)
                {
                    string dxf = id.ObjectClass.DxfName;
                    if (dxf != "LWPOLYLINE" && dxf != "POLYLINE") continue;
                    var c = tr.GetObject(id, OpenMode.ForRead) as Curve;
                    if (c == null || !c.Closed || !c.Layer.StartsWith("DC-지적-")) continue;
                    acc[c.Layer] = acc.TryGetValue(c.Layer, out var v) ? (v.n + 1, v.a + Math.Abs(c.Area)) : (1, Math.Abs(c.Area));
                }
                foreach (var t in OwnerTypes)
                {
                    var st = CadastralOwnerClassifier.GetStyle(t.Type);
                    if (!acc.TryGetValue(st.LayerName, out var v)) continue;
                    summaries.Add(new CadastralOwnerEngine.OwnerTypeSummary { Type = t.Type, TypeName = t.Name, ParcelCount = v.n, TotalAreaM2 = v.a, ColorIndex = st.ColorIndex, LayerName = st.LayerName });
                    totalArea += v.a; totalCount += v.n;
                }
            }
            if (summaries.Count == 0) { Acad.Write("\n현재 공간에 지적 소유구분 레이어(DC-지적-*)의 닫힌 필지가 없습니다."); return; }
            foreach (var sm in summaries) sm.AreaRatioPercent = totalArea > 0 ? sm.TotalAreaM2 / totalArea * 100.0 : 0.0;

            var ppr = Acad.Ed.GetPoint(new PromptPointOptions("\n소유구분 범례표를 삽입할 기준점 지정: "));
            if (ppr.Status != PromptStatus.OK) return;
            DrawCadastralTable(ppr.Value, summaries, totalCount, totalArea, totalArea * 0.3025, s.TextHeight > 0 ? s.TextHeight : 2.0);
            Acad.Write($"\n총 {totalCount}필지 ({totalArea:F1}㎡) 소유구분 범례표 작도 완료.");
        }

        private static void DrawCadastralTable(Point3d pos, List<CadastralOwnerEngine.OwnerTypeSummary> summaries, int totalCount, double totalAreaM2, double totalAreaPyeong, double h)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, "DC-지적-표", 7);
                var tbl = new Table();
                tbl.SetSize(summaries.Count + 3, 6);
                tbl.Position = pos;
                tbl.TableStyle = Acad.Db.Tablestyle;

                tbl.Cells[0, 0].TextString = "지적도 소유구분별 총괄 집계표";
                tbl.MergeCells(CellRange.Create(tbl, 0, 0, 0, 5));
                string[] head = { "색", "소유 구분", "레이어", "필지수", "면적 (㎡)", "구성비 (%)" };
                for (int c = 0; c < head.Length; c++) tbl.Cells[1, c].TextString = head[c];
                for (int i = 0; i < summaries.Count; i++)
                {
                    var sm = summaries[i];
                    int r = i + 2;
                    tbl.Cells[r, 0].BackgroundColor = Autodesk.AutoCAD.Colors.Color.FromColorIndex(Autodesk.AutoCAD.Colors.ColorMethod.ByAci, sm.ColorIndex);
                    tbl.Cells[r, 1].TextString = sm.TypeName;
                    tbl.Cells[r, 2].TextString = sm.LayerName;
                    tbl.Cells[r, 3].TextString = sm.ParcelCount.ToString();
                    tbl.Cells[r, 4].TextString = sm.TotalAreaM2.ToString("#,##0.00");
                    tbl.Cells[r, 5].TextString = sm.AreaRatioPercent.ToString("F1");
                }
                int sumRow = summaries.Count + 2;
                tbl.Cells[sumRow, 1].TextString = "합계";
                tbl.Cells[sumRow, 2].TextString = $"{totalAreaPyeong:#,##0.0}평";
                tbl.Cells[sumRow, 3].TextString = totalCount.ToString();
                tbl.Cells[sumRow, 4].TextString = totalAreaM2.ToString("#,##0.00");
                tbl.Cells[sumRow, 5].TextString = "100.0";

                double[] widths = { 3, 6, 9, 5, 9, 6 };
                for (int c = 0; c < widths.Length; c++) tbl.Columns[c].Width = widths[c] * h;
                for (int r = 0; r < tbl.Rows.Count; r++)
                {
                    tbl.Rows[r].Height = h * 2.0;
                    for (int c = 0; c < widths.Length; c++)
                    {
                        tbl.Cells[r, c].TextHeight = r == 0 ? h * 1.3 : h;
                        tbl.Cells[r, c].Alignment = c >= 3 && r >= 2 ? CellAlignment.MiddleRight : CellAlignment.MiddleCenter;
                    }
                }
                tbl.GenerateLayout();
                Acad.Add(tr, tbl, "DC-지적-표");
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // -------------------------------------------------------------
        // [6] 타일 지도 (TILEMAP) — 타일맵 명령 모음 창
        // -------------------------------------------------------------
        [CommandMethod("DAONCAD", "TILEMAP", CommandFlags.Modal)]
        public void TileMap()
        {
            const string code = "TILEMAPFETCH";
            var s = SettingsStore.Load<TileMapFetchSettings>(code);
            var key = SettingsDialog.Show(code, "타일 지도",
                "도면 영역에 웹 지도(Esri 위성·OSM·브이월드·사용자 서비스)를 지리참조 이미지로 깔고, 표시·밝기·흑백·출력·삭제를 관리합니다.",
                s, new[]
                {
                    new DialogAction("go", "지도 불러오기"),
                    new DialogAction("PREV", "선택 객체 미리보기"),
                    new DialogAction("CRS", "도면 좌표계"),
                    new DialogAction("SRV", "사용자 서비스"),
                    new DialogAction("BRI", "밝기·대비"),
                    new DialogAction("BW", "흑백/원색"),
                    new DialogAction("BG", "켜기/끄기"),
                    new DialogAction("IMG", "이미지 출력"),
                    new DialogAction("DEL", "삭제"),
                }, TileMapFetchCommands.Status(s));
            if (key == null) return;
            SettingsStore.Save(code, s);
            var img = new TileMapImageCommands();
            switch (key)
            {
                case "go": TileMapFetchCommands.Run(s); break;
                case "PREV": new TileMapPreviewCommands().Preview(); break;
                case "CRS": img.TileMapCrs(); break;
                case "SRV": new MapServiceCommands().Run(); break;
                case "BRI": img.TileMapBrightness(); break;
                case "BW": img.TileMapGrayScale(); break;
                case "BG": img.TileMapBackground(); break;
                case "IMG": img.TileMapImage(); break;
                case "DEL": img.TileMapDelete(); break;
            }
        }

        // -------------------------------------------------------------
        // [7] 관로 영구/일시 점용구간 산출기 (PIPEOCCUPY)
        // -------------------------------------------------------------
        [CommandMethod("DAONCAD", "PIPEOCCUPY", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void PipeOccupy()
        {
            var peo = new PromptEntityOptions("\n점용구간을 산출할 관로 중심선(폴리선) 선택: ");
            peo.SetRejectMessage("\n폴리선만 선택할 수 있습니다.");
            peo.AddAllowedClass(typeof(Polyline), exactMatch: true);

            var res = Acad.Ed.GetEntity(peo);
            if (res.Status != PromptStatus.OK) return;

            double permW = Acad.GetDouble("\n영구점용(굴착) 폭(m) 입력 <1.5>: ", 1.5, false) ?? 1.5;
            double tempW = Acad.GetDouble("\n일시점용(작업) 폭(m) 입력 <3.0>: ", 3.0, false) ?? 3.0;

            var pipePts = new List<Pt2>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var pline = tr.GetObject(res.ObjectId, OpenMode.ForRead) as Polyline;
                if (pline != null)
                {
                    for (int i = 0; i < pline.NumberOfVertices; i++)
                    {
                        var pt = pline.GetPoint2dAt(i);
                        pipePts.Add(new Pt2(pt.X, pt.Y));
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            if (pipePts.Count < 2)
            {
                Acad.Write("\n[오류] 선택한 폴리선 정점이 2개 이상이어야 합니다.");
                return;
            }

            // 지적도 객체 선택 (Enter 시 도면의 모든 닫힌 폴리선 자동 검색)
            var pso = new PromptSelectionOptions { MessageForAdding = "\n교차 분석할 지적도 폴리곤 선택 (Enter = 도면 전체 검색): " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE,POLYLINE") });
            var sel = Acad.Ed.GetSelection(pso, filter);

            var parcels = new List<CadastralInput>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                ObjectId[] parcelIds;
                if (sel.Status == PromptStatus.OK) parcelIds = sel.Value.GetObjectIds();
                else
                {
                    var all = Acad.Ed.SelectAll(filter);
                    parcelIds = all.Status == PromptStatus.OK ? all.Value.GetObjectIds() : new ObjectId[0];
                }

                int parcelIdx = 1;
                foreach (var id in parcelIds)
                {
                    if (id == res.ObjectId) continue;
                    var poly = tr.GetObject(id, OpenMode.ForRead) as Polyline;
                    if (poly == null || !poly.Closed || poly.NumberOfVertices < 3) continue;

                    var pts = new List<Pt2>();
                    for (int i = 0; i < poly.NumberOfVertices; i++)
                    {
                        var pt = poly.GetPoint2dAt(i);
                        pts.Add(new Pt2(pt.X, pt.Y));
                    }

                    string layer = poly.Layer ?? "";
                    string owner = "사유지";
                    if (layer.Contains("국유")) owner = "국유지";
                    else if (layer.Contains("공유") || layer.Contains("시유") || layer.Contains("도유")) owner = "공유지";

                    parcels.Add(new CadastralInput
                    {
                        ParcelNumber = $"산 {100 + parcelIdx}",
                        LandCategory = owner == "국유지" ? "도" : "전",
                        OwnerType = owner,
                        DeclaredArea = poly.Area,
                        Boundary = pts
                    });
                    parcelIdx++;
                }

                // 점용 분석 계산
                var result = PipeOccupyEngine.AnalyzeOccupy(pipePts, permW, tempW, parcels);

                // 버퍼 폴리라인 작도
                Acad.EnsureLayer(tr, "DC-관망-영구점용", 1); // 빨강
                Acad.EnsureLayer(tr, "DC-관망-일시점용", 4); // 시안

                var btr = tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite) as BlockTableRecord;
                if (btr != null)
                {
                    if (result.PermBufferPolygon.Count > 2)
                    {
                        var plPerm = new Polyline();
                        for (int i = 0; i < result.PermBufferPolygon.Count; i++)
                        {
                            var pt = result.PermBufferPolygon[i];
                            plPerm.AddVertexAt(i, new Point2d(pt.X, pt.Y), 0, 0, 0);
                        }
                        plPerm.Closed = true;
                        plPerm.Layer = "DC-관망-영구점용";
                        btr.AppendEntity(plPerm);
                        global::DaonCad.Core.AnnotationFont.Register(tr, plPerm, true);
                    }
                    if (result.TempBufferPolygon.Count > 2)
                    {
                        var plTemp = new Polyline();
                        for (int i = 0; i < result.TempBufferPolygon.Count; i++)
                        {
                            var pt = result.TempBufferPolygon[i];
                            plTemp.AddVertexAt(i, new Point2d(pt.X, pt.Y), 0, 0, 0);
                        }
                        plTemp.Closed = true;
                        plTemp.Layer = "DC-관망-일시점용";
                        btr.AppendEntity(plTemp);
                        global::DaonCad.Core.AnnotationFont.Register(tr, plTemp, true);
                    }
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);

                // 콘솔 요약 및 CSV 내보내기
                Acad.Write($"\n[점용구간 산출 완료] 편입 필지: {result.Parcels.Count}개");
                Acad.Write($"\n - 총 영구점용 면적: {result.TotalPermArea:F2} ㎡ (국·공유지: {result.StateLandPermArea:F2} ㎡, 사유지: {result.PrivateLandPermArea:F2} ㎡)");
                Acad.Write($"\n - 총 일시점용 면적: {result.TotalTempArea:F2} ㎡");

                // CSV 자동 저장 (내문서 또는 임시폴더)
                string csvDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DaonCAD");
                if (!Directory.Exists(csvDir)) Directory.CreateDirectory(csvDir);
                string csvPath = Path.Combine(csvDir, $"관로_점용조서_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
                File.WriteAllText(csvPath, PipeOccupyEngine.GenerateCsvReport(result), System.Text.Encoding.GetEncoding(949));
                Acad.Write($"\n - 점용조서 엑셀(CSV) 저장 완료: {csvPath}");
            }
        }

        // -------------------------------------------------------------
        // [8] 평면도 맨홀 및 곡관(엘보) 자동 라벨링 (PIPELABEL)
        // -------------------------------------------------------------
        [CommandMethod("DAONCAD", "PIPELABEL", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void PipeLabel()
        {
            var peo = new PromptEntityOptions("\n곡관 및 제원을 라벨링할 관로(폴리선) 선택: ");
            peo.SetRejectMessage("\n폴리선만 선택할 수 있습니다.");
            peo.AddAllowedClass(typeof(Polyline), exactMatch: true);

            var res = Acad.Ed.GetEntity(peo);
            if (res.Status != PromptStatus.OK) return;

            var pts = new List<Pt2>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var pline = tr.GetObject(res.ObjectId, OpenMode.ForRead) as Polyline;
                if (pline != null)
                {
                    for (int i = 0; i < pline.NumberOfVertices; i++)
                    {
                        var pt = pline.GetPoint2dAt(i);
                        pts.Add(new Pt2(pt.X, pt.Y));
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            if (pts.Count < 2) return;

            var bends = PipeLabelEngine.DetectElbowBends(pts);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, "DC-관망-곡관라벨", 2); // 노랑
                Acad.EnsureLayer(tr, "DC-관망-관경라벨", 3); // 녹색

                var btr = tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite) as BlockTableRecord;
                if (btr != null)
                {
                    // 곡관(엘보) 라벨 작도
                    foreach (var bend in bends)
                    {
                        var text = new DBText
                        {
                            Position = new Point3d(bend.Position.X + 0.8, bend.Position.Y + 0.8, 0),
                            Height = 1.8,
                            TextString = bend.LabelText,
                            Layer = "DC-관망-곡관라벨"
                        };
                        btr.AppendEntity(text);
                        global::DaonCad.Core.AnnotationFont.Register(tr, text, true);

                        // 마커 원 작도
                        var circ = new Circle(new Point3d(bend.Position.X, bend.Position.Y, 0), Vector3d.ZAxis, 0.5)
                        {
                            Layer = "DC-관망-곡관라벨"
                        };
                        btr.AppendEntity(circ);
                        global::DaonCad.Core.AnnotationFont.Register(tr, circ, true);
                    }

                    // 관로 구간별 제원 라벨 작도
                    for (int i = 0; i < pts.Count - 1; i++)
                    {
                        var p1 = pts[i];
                        var p2 = pts[i + 1];
                        double len = p1.DistanceTo(p2);
                        var mid = new Pt2((p1.X + p2.X) * 0.5, (p1.Y + p2.Y) * 0.5);

                        var span = new PipeSpanLabelInfo
                        {
                            StartPoint = p1,
                            EndPoint = p2,
                            DiameterMm = 300,
                            Length = len,
                            SlopePercent = 0.5
                        };

                        var spanText = new DBText
                        {
                            Position = new Point3d(mid.X + 0.5, mid.Y + 0.5, 0),
                            Height = 1.5,
                            TextString = span.FormattedText,
                            Layer = "DC-관망-관경라벨"
                        };
                        btr.AppendEntity(spanText);
                        global::DaonCad.Core.AnnotationFont.Register(tr, spanText, true);
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            Acad.Write($"\n[라벨링 완료] 곡관(엘보): {bends.Count}개소 식별 표기, 관로 구간: {pts.Count - 1}개 라벨 표기 완료.");
        }

        private static PipeRecord ReadPipeRecord(Entity ent)
        {
            using (var rb = ent.GetXDataForApplication(PipeNetImport.XDataApp))
            {
                if (rb == null) return null;
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                double? Num(string v) => double.TryParse(v, System.Globalization.NumberStyles.Float, inv, out var d) ? d : (double?)null;
                var p = new PipeRecord { PipeId = ent.Handle.ToString(), StartInvert = 0, EndInvert = 0 };
                bool any = false;
                foreach (var tv in rb)
                {
                    if (tv.TypeCode != (int)DxfCode.ExtendedDataAsciiString || !(tv.Value is string s)) continue;
                    int eq = s.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = s.Substring(0, eq).Trim().ToUpperInvariant();
                    string v = s.Substring(eq + 1).Trim();
                    switch (k)
                    {
                        case "TYPE": if (!v.Equals("PIPE", StringComparison.OrdinalIgnoreCase)) return null; break;
                        case "PIPE_ID": p.PipeId = v; any = true; break;
                        case "START_MH": p.StartMh = v; break;
                        case "END_MH": p.EndMh = v; break;
                        case "START_INVERT": p.StartInvert = Num(v) ?? 0; break;
                        case "END_INVERT": p.EndInvert = Num(v) ?? 0; break;
                        case "DIAMETER_MM": p.DiameterMm = Num(v); break;
                        case "MATERIAL": p.Material = v; break;
                        case "FLOW": p.Flow = Num(v); break;
                        case "VELOCITY": p.Velocity = Num(v); break;
                        case "GROUND_START": p.GroundStart = Num(v); break;
                        case "GROUND_END": p.GroundEnd = Num(v); break;
                    }
                }
                return any ? p : null;
            }
        }
    }
}

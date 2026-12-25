using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Section.RockLineCommands))]

namespace DaonCad.Civil.Section
{
    /// <summary>
    /// 시추공(Boring Hole) 지층 데이터
    /// </summary>
    public sealed class BoringHoleData
    {
        public string Name { get; set; } = "BH-1";
        public double OffsetX { get; set; }        // 횡단 중심선 기준 오프셋 (좌: 음수, 우: 양수) 또는 X좌표
        public double GroundEl { get; set; }       // 지반고 (EL m)
        public double SoilDepth { get; set; }      // 토사층 두께 (m)
        public double WeatheredDepth { get; set; } // 풍화암 두께 (m)
        public double SoftRockDepth { get; set; }  // 연암 두께 (m)
        public double HardRockDepth { get; set; }  // 경암 두께 (m)
        public double GwlDepth { get; set; }       // 지하수위: 지반 아래 깊이(m, 양수). <=0 이면 없음
        public double Station { get; set; } = double.NaN;  // 측점(m). NaN 이면 없음
        public double NValue { get; set; } = double.NaN;   // 대표 N치. NaN 이면 없음

        public double WeatheredTopEl => GroundEl - SoilDepth;
        public double SoftRockTopEl => WeatheredTopEl - WeatheredDepth;
        public double HardRockTopEl => SoftRockTopEl - SoftRockDepth;

        /// <summary>지하수위 EL (없으면 null).</summary>
        public double? GwlEl => RockStrataMath.GwlEl(GroundEl, GwlDepth);

        /// <summary>
        /// CSV 1행 파싱. 열 순서: 시추명, 오프셋, 지반고, 토사, 풍화암, 연암[, 경암][, 측점][, 지하수위심도][, N치].
        /// 열이 6개 미만이면 null.
        /// </summary>
        public static BoringHoleData ParseLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith("#")) return null;
            // 위치 기반 열이므로 빈 셀도 보존(옵션 열 왕복). 각 셀은 trim.
            var raw = line.Split(',', ';', '\t');
            var parts = new string[raw.Length];
            for (int i = 0; i < raw.Length; i++) parts[i] = raw[i].Trim();
            if (parts.Length < 6) return null;

            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var any = System.Globalization.NumberStyles.Any;
            if (!double.TryParse(parts[1], any, ci, out var ox) ||
                !double.TryParse(parts[2], any, ci, out var el) ||
                !double.TryParse(parts[3], any, ci, out var soil) ||
                !double.TryParse(parts[4], any, ci, out var wr) ||
                !double.TryParse(parts[5], any, ci, out var sr))
                return null;

            var h = new BoringHoleData
            {
                Name = parts[0].Trim(),
                OffsetX = ox,
                GroundEl = el,
                SoilDepth = soil,
                WeatheredDepth = wr,
                SoftRockDepth = sr,
                HardRockDepth = 10.0
            };
            if (parts.Length > 6 && double.TryParse(parts[6], any, ci, out var hr)) h.HardRockDepth = hr;
            if (parts.Length > 7 && double.TryParse(parts[7], any, ci, out var st)) h.Station = st;
            if (parts.Length > 8 && double.TryParse(parts[8], any, ci, out var gw)) h.GwlDepth = gw;
            if (parts.Length > 9 && double.TryParse(parts[9], any, ci, out var nv)) h.NValue = nv;
            return h;
        }

        /// <summary>CSV 1행 출력(ParseLine과 왕복 가능).</summary>
        public string ToCsvLine()
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            string st = double.IsNaN(Station) ? "" : Station.ToString("0.###", ci);
            string nv = double.IsNaN(NValue) ? "" : NValue.ToString("0.###", ci);
            return string.Format(ci, "{0},{1:0.###},{2:0.###},{3:0.###},{4:0.###},{5:0.###},{6:0.###},{7},{8},{9}",
                Name, OffsetX, GroundEl, SoilDepth, WeatheredDepth, SoftRockDepth, HardRockDepth, st,
                GwlDepth.ToString("0.###", ci), nv);
        }
    }

    /// <summary>
    /// 시추주상도 및 암선 전개 설정
    /// </summary>
    public sealed class RockLineSettings
    {
        [Setting("지층선 보간 방식", "암선 작도", Radio = true)]
        public InterpolationKind Interpolation { get; set; } = InterpolationKind.Linear;

        [Setting("풍화암 레이어", "레이어", Pick = PickKind.Layer)]
        public string WeatheredLayer { get; set; } = "DC-암선-풍화암";

        [Setting("연암 레이어", "레이어", Pick = PickKind.Layer)]
        public string SoftRockLayer { get; set; } = "DC-암선-연암";

        [Setting("경암 레이어", "레이어", Pick = PickKind.Layer)]
        public string HardRockLayer { get; set; } = "DC-암선-경암";

        [Setting("시추공 주상도 기호 표시", "표기")]
        public bool DrawBoringColumn { get; set; } = true;

        [Setting("지층 면적표 작성", "표기")]
        public bool DrawAreaTable { get; set; } = true;

        [Setting("문자 크기", "표기", Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2.5;

        [Setting("도면 축척 분모 (1:N)", "표기")]
        public double Scale { get; set; } = 100.0;
    }

    public enum InterpolationKind
    {
        [Label("직선 보간 (Linear)")] Linear,
        [Label("곡선 보간 (Spline/Smooth)")] Spline,
    }

    /// <summary>
    /// 암선 작도 및 암반 절취량 산출 커맨드
    /// 다스(DU031)의 debpins, debtmake, deRockLine 기능 연동
    /// </summary>
    public static class RockLineCommands
    {
        public static readonly RockLineSettings Settings = new RockLineSettings();

        [CommandMethod("DAONCAD", "ROCKLINE", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "DN_ROCKLINE", CommandFlags.Modal)]
        public static void RunRockLine()
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            var db = doc.Database;

            ed.WriteMessage("\n[다온CAD] 암반선(Rock Line) 자동 전개 및 암반 절취량 산출\n");

            var pko = new PromptKeywordOptions("\n입력 방식을 선택하세요 [직접입력(M)/CSV가져오기(C)/단면클릭(P)/설정(S)]: ");
            pko.Keywords.Add("M", "M", "직접입력(M)");
            pko.Keywords.Add("C", "C", "CSV가져오기(C)");
            pko.Keywords.Add("P", "P", "단면클릭(P)");
            pko.Keywords.Add("S", "S", "설정(S)");
            pko.Keywords.Default = "P";

            var pkr = ed.GetKeywords(pko);
            if (pkr.Status == PromptStatus.Cancel) return;

            if (pkr.StringResult == "S")
            {
                ed.WriteMessage("\n현재 설정: 풍화암({0}), 연암({1}), 경암({2}), 주상도표시({3})\n",
                    Settings.WeatheredLayer, Settings.SoftRockLayer, Settings.HardRockLayer, Settings.DrawBoringColumn);
                return;
            }

            var holes = new List<BoringHoleData>();

            if (pkr.StringResult == "C")
            {
                // CSV 파일 입력
                var pso = new PromptStringOptions("\n시추 데이터 CSV 파일 경로를 입력하세요: ") { AllowSpaces = true };
                var psr = ed.GetString(pso);
                if (psr.Status != PromptStatus.OK || string.IsNullOrWhiteSpace(psr.StringResult)) return;

                if (!File.Exists(psr.StringResult))
                {
                    ed.WriteMessage("\n파일을 찾을 수 없습니다: {0}\n", psr.StringResult);
                    return;
                }

                holes = LoadBoringHolesFromCsv(psr.StringResult);
                ed.WriteMessage("\n시추공 {0}개 데이터를 로드했습니다.\n", holes.Count);
            }
            else if (pkr.StringResult == "P")
            {
                // 횡단면 상에서 시추 위치 및 심도 클릭 입력
                holes = PickBoringHolesInteractive(ed);
            }
            else
            {
                // 기본 데모/직접 입력 샘플
                holes = GetSampleBoringHoles();
            }

            if (holes.Count == 0)
            {
                ed.WriteMessage("\n입력된 시추공 데이터가 없습니다.\n");
                return;
            }

            // 기준점 (횡단면 원점/중심선 교점) 지정
            var ppo = new PromptPointOptions("\n횡단면 기준점(중심선 지반고 또는 원점)을 지정하세요: ");
            var ppr = ed.GetPoint(ppo);
            if (ppr.Status != PromptStatus.OK) return;
            var basePt = ppr.Value;

            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var btr = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);

                EnsureRockLayers(db, tr);

                // 1. 시추 주상도 기호 작도
                if (Settings.DrawBoringColumn)
                {
                    DrawBoringColumns(btr, tr, holes, basePt, Settings);
                }

                // 2. 지층별 암선(풍화암, 연암, 경암) 폴리라인 작도
                //    지층선 보간 설정(직선/곡선)을 실제 적용한다. 기준 EL은 holes[0].GroundEl.
                double refEl = holes[0].GroundEl;
                bool spline = Settings.Interpolation == InterpolationKind.Spline;
                double step = SplineStep(holes);

                void DrawStratum(Func<BoringHoleData, double> topSel, string layer, short aci)
                {
                    var src = holes.Select(h => (off: h.OffsetX, el: topSel(h))).ToList();
                    var line = spline ? RockStrataMath.CatmullRom(src, step) : src;
                    var p3 = line.Select(q => new Point3d(basePt.X + q.off, basePt.Y + (q.el - refEl), 0)).ToList();
                    DrawLayerLine(btr, tr, p3, layer, Color.FromColorIndex(ColorMethod.ByAci, aci));
                }

                DrawStratum(h => h.WeatheredTopEl, Settings.WeatheredLayer, 3); // Green
                DrawStratum(h => h.SoftRockTopEl, Settings.SoftRockLayer, 5);   // Blue
                DrawStratum(h => h.HardRockTopEl, Settings.HardRockLayer, 1);   // Red

                // 2b. 지하수위선(지반 아래 양수 심도가 입력된 공들) + ▽ 기호
                var gwl = holes.Where(h => h.GwlEl.HasValue)
                               .Select(h => (off: h.OffsetX, el: h.GwlEl.Value)).ToList();
                if (gwl.Count >= 1)
                {
                    if (gwl.Count >= 2)
                    {
                        var line = spline ? RockStrataMath.CatmullRom(gwl, step) : gwl;
                        var p3 = line.Select(q => new Point3d(basePt.X + q.off, basePt.Y + (q.el - refEl), 0)).ToList();
                        DrawLayerLine(btr, tr, p3, "DC-암선-지하수위", Color.FromColorIndex(ColorMethod.ByAci, 4)); // Cyan
                    }
                    foreach (var g in gwl)
                    {
                        var mark = new DBText
                        {
                            Position = new Point3d(basePt.X + g.off, basePt.Y + (g.el - refEl) + Settings.TextHeight * 0.3, 0),
                            TextString = "▽",
                            Height = Settings.TextHeight,
                            HorizontalMode = TextHorizontalMode.TextCenter,
                            AlignmentPoint = new Point3d(basePt.X + g.off, basePt.Y + (g.el - refEl) + Settings.TextHeight * 0.3, 0),
                            Layer = "DC-암선-지하수위",
                            Color = Color.FromColorIndex(ColorMethod.ByAci, 4)
                        };
                        btr.AppendEntity(mark);
                        global::DaonCad.Core.AnnotationFont.Register(tr, mark, true);
                    }
                }

                // 2c. 측점·N치 표기(값이 있는 공만)
                DrawBoringLabels(btr, tr, holes, basePt, refEl, Settings);

                // 3. 지층 요약 면적표 표기
                if (Settings.DrawAreaTable)
                {
                    DrawSummaryTable(btr, tr, holes, basePt, Settings);
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            ed.WriteMessage("\n[다온CAD] 암반선 작도가 성공적으로 완료되었습니다.\n");

            // 시추 데이터 CSV 내보내기(일괄 추출). 콘솔에서는 건너뛴다.
            if (holes.Count > 0 && !global::DaonCad.Core.Acad.IsConsole)
            {
                var pko2 = new PromptKeywordOptions("\n시추 데이터를 CSV로 내보낼까요? [예(Y)/아니오(N)] <N>: ");
                pko2.Keywords.Add("Y", "Y", "예(Y)");
                pko2.Keywords.Add("N", "N", "아니오(N)");
                pko2.Keywords.Default = "N";
                if (ed.GetKeywords(pko2).StringResult == "Y")
                {
                    var pso = new PromptStringOptions("\n저장할 CSV 파일 경로: ") { AllowSpaces = true };
                    var psr = ed.GetString(pso);
                    if (psr.Status == PromptStatus.OK && !string.IsNullOrWhiteSpace(psr.StringResult))
                        ExportBoringCsv(psr.StringResult, holes, ed);
                }
            }
        }

        /// <summary>시추 데이터를 ParseLine과 왕복 가능한 CSV로 저장한다.</summary>
        public static void ExportBoringCsv(string path, List<BoringHoleData> holes, Editor ed)
        {
            try
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("# 시추명,오프셋,지반고,토사,풍화암,연암,경암,측점,지하수위심도,N치");
                foreach (var h in holes) sb.AppendLine(h.ToCsvLine());
                File.WriteAllText(path, sb.ToString(), new System.Text.UTF8Encoding(false));
                ed?.WriteMessage("\n시추 데이터 {0}공을 저장했습니다: {1}\n", holes.Count, path);
            }
            catch (System.Exception ex)
            {
                ed?.WriteMessage("\nCSV 저장 실패: {0}\n", ex.Message);
            }
        }

        /// <summary>곡선 보간 샘플 간격(m). 인접 공 최소 간격의 1/8, 최소 0.25m.</summary>
        private static double SplineStep(List<BoringHoleData> holes)
        {
            double minGap = double.MaxValue;
            for (int i = 1; i < holes.Count; i++)
                minGap = Math.Min(minGap, Math.Abs(holes[i].OffsetX - holes[i - 1].OffsetX));
            if (double.IsInfinity(minGap) || minGap <= 0) return 1.0;
            return Math.Max(0.25, minGap / 8.0);
        }

        /// <summary>측점·N치가 입력된 공에 라벨을 표기한다.</summary>
        private static void DrawBoringLabels(BlockTableRecord btr, Transaction tr, List<BoringHoleData> holes, Point3d basePt, double refEl, RockLineSettings s)
        {
            var ci = CultureInfo.InvariantCulture;
            foreach (var h in holes)
            {
                double cx = basePt.X + h.OffsetX;
                double topY = basePt.Y + (h.GroundEl - refEl);
                var lines = new List<string>();
                if (!double.IsNaN(h.Station)) lines.Add("STA " + h.Station.ToString("0.0", ci));
                if (!double.IsNaN(h.NValue)) lines.Add("N=" + h.NValue.ToString("0.#", ci));
                for (int i = 0; i < lines.Count; i++)
                {
                    var txt = new DBText
                    {
                        Position = new Point3d(cx, topY + 1.0 + s.TextHeight * 1.6 * (i + 1), 0),
                        TextString = lines[i],
                        Height = s.TextHeight * 0.9,
                        HorizontalMode = TextHorizontalMode.TextCenter,
                        AlignmentPoint = new Point3d(cx, topY + 1.0 + s.TextHeight * 1.6 * (i + 1), 0),
                        Layer = "DC-암선-기호"
                    };
                    btr.AppendEntity(txt);
                    global::DaonCad.Core.AnnotationFont.Register(tr, txt, true);
                }
            }
        }

        private static List<BoringHoleData> GetSampleBoringHoles()
        {
            return new List<BoringHoleData>
            {
                new BoringHoleData { Name = "BH-1", OffsetX = -20.0, GroundEl = 50.0, SoilDepth = 2.0, WeatheredDepth = 3.5, SoftRockDepth = 4.0, HardRockDepth = 10.0, GwlDepth = 2.5, Station = 0.0, NValue = 15 },
                new BoringHoleData { Name = "BH-2", OffsetX =   0.0, GroundEl = 52.5, SoilDepth = 1.5, WeatheredDepth = 2.5, SoftRockDepth = 3.5, HardRockDepth = 12.0, GwlDepth = 3.0, Station = 20.0, NValue = 22 },
                new BoringHoleData { Name = "BH-3", OffsetX =  20.0, GroundEl = 49.0, SoilDepth = 2.5, WeatheredDepth = 4.0, SoftRockDepth = 5.0, HardRockDepth =  8.0, GwlDepth = 2.0, Station = 40.0, NValue = 18 },
            };
        }

        private static List<BoringHoleData> PickBoringHolesInteractive(Editor ed)
        {
            var list = new List<BoringHoleData>();
            int idx = 1;

            while (true)
            {
                var ppo = new PromptPointOptions(string.Format("\n[BH-{0}] 시추공 위치를 클릭하세요 (종료는 Enter): ", idx))
                {
                    AllowNone = true
                };
                var ppr = ed.GetPoint(ppo);
                if (ppr.Status != PromptStatus.OK) break;

                var pt = ppr.Value;

                var pdo1 = new PromptDoubleOptions("\n  토사층(Soil) 두께 (m) <1.5>: ") { DefaultValue = 1.5, AllowNegative = false };
                var pdr1 = ed.GetDouble(pdo1);
                if (pdr1.Status != PromptStatus.OK) break;

                var pdo2 = new PromptDoubleOptions("\n  풍화암(WR) 두께 (m) <3.0>: ") { DefaultValue = 3.0, AllowNegative = false };
                var pdr2 = ed.GetDouble(pdo2);
                if (pdr2.Status != PromptStatus.OK) break;

                var pdo3 = new PromptDoubleOptions("\n  연암(SR) 두께 (m) <4.0>: ") { DefaultValue = 4.0, AllowNegative = false };
                var pdr3 = ed.GetDouble(pdo3);
                if (pdr3.Status != PromptStatus.OK) break;

                list.Add(new BoringHoleData
                {
                    Name = "BH-" + idx,
                    OffsetX = pt.X,
                    GroundEl = pt.Y,
                    SoilDepth = pdr1.Value,
                    WeatheredDepth = pdr2.Value,
                    SoftRockDepth = pdr3.Value,
                    HardRockDepth = 10.0
                });

                idx++;
            }

            // X좌표 순 정렬
            return list.OrderBy(h => h.OffsetX).ToList();
        }

        private static List<BoringHoleData> LoadBoringHolesFromCsv(string path)
        {
            var list = new List<BoringHoleData>();
            foreach (var line in File.ReadAllLines(path))
            {
                var h = BoringHoleData.ParseLine(line);
                if (h != null) list.Add(h);
            }
            return list.OrderBy(h => h.OffsetX).ToList();
        }

        private static void EnsureRockLayers(Database db, Transaction tr)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForWrite);

            var layers = new[]
            {
                new { Name = Settings.WeatheredLayer, ColorIndex = (short)3 }, // Green
                new { Name = Settings.SoftRockLayer, ColorIndex = (short)5 },      // Blue
                new { Name = Settings.HardRockLayer, ColorIndex = (short)1 },      // Red
                new { Name = "DC-암선-기호", ColorIndex = (short)7 },              // White
                new { Name = "DC-암선-지하수위", ColorIndex = (short)4 },          // Cyan
            };

            foreach (var item in layers)
            {
                if (!lt.Has(item.Name))
                {
                    var ltr = new LayerTableRecord
                    {
                        Name = item.Name,
                        Color = Color.FromColorIndex(ColorMethod.ByAci, item.ColorIndex)
                    };
                    lt.Add(ltr);
                    global::DaonCad.Core.AnnotationFont.Register(tr, ltr, true);
                }
            }
        }

        private static void DrawLayerLine(BlockTableRecord btr, Transaction tr, List<Point3d> pts, string layer, Color color)
        {
            if (pts.Count < 2) return;

            var pl = new Polyline();
            for (int i = 0; i < pts.Count; i++)
            {
                pl.AddVertexAt(i, new Point2d(pts[i].X, pts[i].Y), 0, 0, 0);
            }
            pl.Layer = layer;
            pl.Color = color;

            btr.AppendEntity(pl);
            global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
        }

        private static void DrawBoringColumns(BlockTableRecord btr, Transaction tr, List<BoringHoleData> holes, Point3d basePt, RockLineSettings settings)
        {
            double colWidth = 1.5;
            foreach (var h in holes)
            {
                double cx = basePt.X + h.OffsetX;
                double topY = basePt.Y + (h.GroundEl - holes[0].GroundEl);
                double wrY = topY - h.SoilDepth;
                double srY = wrY - h.WeatheredDepth;
                double hrY = srY - h.SoftRockDepth;

                // 기둥 테두리
                DrawRect(btr, tr, cx - colWidth / 2, hrY, colWidth, topY - hrY, "DC-암선-기호", Color.FromColorIndex(ColorMethod.ByAci, 7));

                // 주상도 명칭
                var txt = new DBText
                {
                    Position = new Point3d(cx, topY + 1.0, 0),
                    TextString = h.Name,
                    Height = settings.TextHeight,
                    HorizontalMode = TextHorizontalMode.TextCenter,
                    AlignmentPoint = new Point3d(cx, topY + 1.0, 0),
                    Layer = "DC-암선-기호"
                };
                btr.AppendEntity(txt);
                global::DaonCad.Core.AnnotationFont.Register(tr, txt, true);
            }
        }

        private static void DrawRect(BlockTableRecord btr, Transaction tr, double x, double y, double w, double h, string layer, Color color)
        {
            var pl = new Polyline();
            pl.AddVertexAt(0, new Point2d(x, y), 0, 0, 0);
            pl.AddVertexAt(1, new Point2d(x + w, y), 0, 0, 0);
            pl.AddVertexAt(2, new Point2d(x + w, y + h), 0, 0, 0);
            pl.AddVertexAt(3, new Point2d(x, y + h), 0, 0, 0);
            pl.Closed = true;
            pl.Layer = layer;
            pl.Color = color;

            btr.AppendEntity(pl);
            global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
        }

        private static void DrawSummaryTable(BlockTableRecord btr, Transaction tr, List<BoringHoleData> holes, Point3d basePt, RockLineSettings settings)
        {
            double tx = basePt.X + holes.Max(h => h.OffsetX) + 10.0;
            double ty = basePt.Y;

            var title = new DBText
            {
                Position = new Point3d(tx, ty + 6.0, 0),
                TextString = "■ 지층별 평균 두께 요약",
                Height = settings.TextHeight * 1.2,
                Layer = "DC-암선-기호",
                Color = Color.FromColorIndex(ColorMethod.ByAci, 2) // Yellow
            };
            btr.AppendEntity(title);
            global::DaonCad.Core.AnnotationFont.Register(tr, title, true);

            double avgSoil = holes.Average(h => h.SoilDepth);
            double avgWR = holes.Average(h => h.WeatheredDepth);
            double avgSR = holes.Average(h => h.SoftRockDepth);

            string[] items =
            {
                string.Format("• 토사층(Soil): 평균 {0:0.00} m", avgSoil),
                string.Format("• 풍화암(WR): 평균 {0:0.00} m", avgWR),
                string.Format("• 연암(SR): 평균 {0:0.00} m", avgSR),
                string.Format("• 시추공 수: {0} 개소", holes.Count)
            };

            for (int i = 0; i < items.Length; i++)
            {
                var row = new DBText
                {
                    Position = new Point3d(tx, ty + 3.0 - (i * settings.TextHeight * 1.6), 0),
                    TextString = items[i],
                    Height = settings.TextHeight,
                    Layer = "DC-암선-기호"
                };
                btr.AppendEntity(row);
                global::DaonCad.Core.AnnotationFont.Register(tr, row, true);
            }
        }
    }
}

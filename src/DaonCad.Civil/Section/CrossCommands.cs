using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Section.CrossCommands))]

namespace DaonCad.Civil.Section
{
    public enum CrossMode
    {
        [Label("하나의 횡단면")] Single,
        [Label("여러 횡단면 (그려진 횡단선 선택)")] Drawn,
        [Label("여러 횡단면 (측점 간격마다)")] Interval,
        [Label("엑셀 측점 목록")] Excel,
    }

    public sealed class CrossExtractSettings : XsDrawSettings, ITerrainCut
    {
        [Setting("실행 방식", "실행 설정", Order = -40, Radio = true)]
        public CrossMode Mode { get; set; } = CrossMode.Drawn;

        [Setting("횡단 작성 후 측점 입력", "실행 설정", Order = -40, EnableIf = "Mode=Single")]
        public bool AskStation { get; set; } = true;

        [Setting("횡단선 레이어만 (쉼표로)", "실행 설정", Order = -40, EnableIf = "Mode=Drawn", Pick = PickKind.Layer)]
        public string CrossLayers { get; set; } = "";

        [Setting("엑셀 목록에 정체인 자동 삽입", "실행 설정", Order = -40, EnableIf = "Mode=Excel")]
        public bool AddFullChains { get; set; }

        [Setting("측점 구분", "여러 횡단면", Order = -30, Radio = true)]
        public StationKind Kind { get; set; } = StationKind.Sta;

        [Setting("측점 간격 (m)", "여러 횡단면", Order = -30)]
        public double Interval { get; set; } = 20;

        [Setting("선형 시작 거리", "여러 횡단면", Order = -30)]
        public string StartDistance { get; set; } = "0";

        [Setting("편측 추출 거리 (m)", "여러 횡단면", Order = -30, EnableIf = "Mode=Interval|Excel")]
        public double HalfWidth { get; set; } = 30;

        [Setting("배치 세로 간격", "여러 횡단면", Order = -30)]
        public double SpacingY { get; set; } = 40;

        [Setting("좌, 우 반대로 추출", "여러 횡단면", Order = -30, Tip = "하천처럼 진행 방향과 좌우가 반대일 때")]
        public bool Reverse { get; set; }

        [Setting("위 → 아래로 삽입", "여러 횡단면", Order = -30)]
        public bool TopDown { get; set; }

        [Setting("측점을 거리로 표기", "여러 횡단면", Order = -30)]
        public bool StationAsDistance { get; set; }

        // ── 지형 (ITerrainCut) ───────────────────────────
        [Setting("지형 객체", "지형", Order = -20, Radio = true)]
        public TerrainScope Scope { get; set; } = TerrainScope.All;

        [Setting("특정 레이어 지형만", "지형", Order = -20)]
        public bool LayerFilter { get; set; }

        [Setting("레이어 (쉼표로 여러 개)", "지형", Order = -20, EnableIf = "LayerFilter", Pick = PickKind.Layer)]
        public string Layers { get; set; } = "";

        [Setting("Z값 0 지반 제외", "지형", Order = -20)]
        public bool ExcludeZero { get; set; } = true;

        [Setting("Z값 0 미만 지반 제외", "지형", Order = -20)]
        public bool ExcludeNegative { get; set; } = true;

        [Setting("교차점까지만 추출", "지형", Order = -20, Tip = "해제하면 마지막 교차점 ~ 횡단선 끝은 같은 높이")]
        public bool OnlyCrossings { get; set; }

        [Setting("지정 차이 이하 정점 제거", "지형", Order = -20)]
        public bool Thin { get; set; }

        [Setting("거리 차이 (m)", "지형", Order = -20, EnableIf = "Thin")]
        public double ThinDist { get; set; } = 0.2;

        [Setting("높이 차이 (m)", "지형", Order = -20, EnableIf = "Thin")]
        public double ThinDz { get; set; } = 0.02;

        [Setting("이전 점과 같은 높이 정점 제거", "지형", Order = -20)]
        public bool DropSameZ { get; set; }

        // ── 평면 표기 ───────────────────────────────────
        [Setting("교차점에 EL·점 표기", "평면", Order = -10)]
        public bool MarkPlan { get; set; }

        [Setting("선택한 횡단선 색 변경", "평면", Order = -10, EnableIf = "Mode=Single|Drawn")]
        public bool ColorLines { get; set; }

        [Setting("색 (ACI)", "평면", Order = -10, EnableIf = "ColorLines")]
        public int LineColor { get; set; } = 6;

        [Setting("선택한 횡단선을 3D 폴리선으로", "평면", Order = -10, EnableIf = "Mode=Single|Drawn")]
        public bool To3d { get; set; }

        [Setting("횡단 자료 CSV로 내보내기", "평면", Order = -10, Tip = "XSD(종단, 횡단 그리기)가 읽는 측점·거리·EL 파일")]
        public bool ExportCsv { get; set; }

        public double Start() => Station.Parse(StartDistance, Kind, Interval) ?? 0;
        public string Label(double sta) => StationAsDistance ? Acad.Fmt(sta, 3) : Station.Format(sta, Kind, Interval, 3, true);
    }

    public sealed class PolyCrossSettings : XsDrawSettings
    {
        [Setting("폴리선에서 횡단 중심점 지정", "실행 설정", Tip = "해제하면 고른 쪽 끝이 중심")]
        public bool PickCenter { get; set; } = true;

        [Setting("횡단 작성 후 측점 입력", "실행 설정")]
        public bool AskStation { get; set; } = true;
    }

    public enum XsSource
    {
        [Label("CSV·TXT 파일")] File,
        [Label("엑셀 범위")] Excel,
    }

    public enum XsPlanMark
    {
        [Label("표시 안 함")] None,
        [Label("화살표 ↓")] Arrow,
        [Label("점 (Point)")] Point,
        [Label("수평선")] HLine,
        [Label("도면에서 표준 단면 선택")] Standard,
    }

    public enum XsTablePlace
    {
        [Label("자동 (중심 아래)")] Auto,
        [Label("사용자 (중심 기준 X, Y)")] User,
    }

    public sealed class XsDataSettings : XsDrawSettings
    {
        [Setting("자료 위치", "횡단 자료", Radio = true)]
        public XsSource Source { get; set; } = XsSource.File;

        [Setting("측점 구분", "횡단 자료", Radio = true)]
        public StationKind Kind { get; set; } = StationKind.Sta;

        [Setting("측점 간격 (NO)", "횡단 자료", EnableIf = "Kind=No")]
        public double NoInterval { get; set; } = 20;

        [Setting("횡단 형식", "횡단 자료", Radio = true)]
        public XsFormat Format { get; set; } = XsFormat.CenterColumn;

        [Setting("거리/높이", "횡단 자료", Radio = true)]
        public XsValues Values { get; set; } = XsValues.AbsAbs;

        [Setting("종단 자료·계획 가져오기", "종단 자료·계획",
            Tip = "실행 중 누가거리(측점), 지반고, 계획고(VIP EL), 종단곡선 길이 표를 읽는다 (PFX와 같은 양식). 끄면 종단 지반고는 횡단 중심 높이")]
        public bool UseProfile { get; set; }

        [Setting("횡단 자료 없는 측점 임의 거리 (좌우, 0 = 안 그림)", "종단 자료·계획", EnableIf = "UseProfile",
            Tip = "종단 자료에만 있는 측점은 지반고 높이의 수평 지반선으로 그린다 (계획고·지반고 위치만 표시할 때)")]
        public double FlatWidth { get; set; }

        [Setting("종단 제외 측점", "종단 자료·계획", Tip = "쉼표로 구분 (예: 0+005, 0+013). 종단 세로선·표에 넣지 않는다")]
        public string SkipProfile { get; set; } = "";

        [Setting("횡단 제외 측점", "종단 자료·계획", Tip = "쉼표로 구분. 횡단을 그리지 않는다")]
        public string SkipCross { get; set; } = "";

        [Setting("계획고 표시", "횡단 계획고", Column = 1, Radio = true)]
        public XsPlanMark PlanMark { get; set; } = XsPlanMark.Arrow;

        [Setting("계획고 표시 크기", "횡단 계획고", Column = 1, EnableIf = "PlanMark=Arrow|HLine")]
        public double PlanMarkSize { get; set; } = 3;

        [Setting("계획고 레이어", "횡단 계획고", Column = 1, Pick = PickKind.Layer)]
        public string PlanLayer { get; set; } = "DC-횡단-계획";

        [Setting("한 열에 모든 횡단 배치", "배치")]
        public bool OneColumn { get; set; } = true;

        [Setting("한 열 단면 수", "배치", EnableIf = "!OneColumn")]
        public int PerColumn { get; set; } = 5;

        [Setting("배치 X 간격", "배치", EnableIf = "!OneColumn")]
        public double SpacingX { get; set; } = 120;

        [Setting("배치 Y 간격", "배치")]
        public double SpacingY { get; set; } = 40;

        [Setting("토적표 블록 이름 (속성: 측점·지반고·계획고·절성고·절토고·성토고·절토·성토)", "배치", Tip = "도면에 있는 속성 블록 (삽입점 = 표 맨 위 중심). 절토·성토 면적은 표준 단면 계획선을 고르면 계산. 비우면 넣지 않음")]
        public string TableBlock { get; set; } = "";

        [Setting("토적표 축척", "배치")]
        public double TableScale { get; set; } = 1;

        [Setting("토적표 위치", "배치", Radio = true)]
        public XsTablePlace TablePlace { get; set; } = XsTablePlace.Auto;

        [Setting("토적표 위치 X (중심 기준)", "배치", EnableIf = "TablePlace=User")]
        public double TableX { get; set; }

        [Setting("토적표 위치 Y (중심 기준)", "배치", EnableIf = "TablePlace=User")]
        public double TableY { get; set; } = 15;
    }
    /// <summary>
    /// XST 지형도에서 횡단 추출 — 횡단선(하나·여러 개)이나 선형 측점 간격·엑셀 측점마다 지형과의 교차점으로 횡단을 그린다.
    /// XS3 3D폴리선을 횡단으로 — 3D폴리선 정점 거리·Z로 횡단.
    /// XSD 종단, 횡단 그리기 — 측점·거리·EL 자료(CSV·엑셀)로 횡단들과 중심 지반고 종단을 그린다.
    /// </summary>
    public sealed class CrossCommands
    {
        // ── XST ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "XST", CommandFlags.Modal)]
        public void Extract()
        {
            const string code = "XST";
            var s = SettingsStore.Load<CrossExtractSettings>(code);
            if (SettingsDialog.Show(code, "지형도에서 횡단 추출",
                    "횡단선과 Z 값이 있는 지형(선·3D폴리선·삼각망 3D면)의 교차점으로 횡단을 그립니다. 교차점이 적으면 먼저 SVT로 삼각망을 그리세요.", s,
                    new[] { new DialogAction("go", "횡단 추출") }) == null) return;
            var msg = ExtractRun(s);
            if (msg != null) Acad.Write("\n" + msg);
        }

        /// <summary>뽑을 횡단선 하나 (평면 경로, 중심 거리, 측점, 원래 선)</summary>
        private sealed class CutLine
        {
            public List<(double x, double y)> Path;
            public double Center;
            public double Station;
            public ObjectId Source;
        }

        private static string ExtractRun(CrossExtractSettings s)
        {
            var lines = new List<CutLine>();
            var exclude = new HashSet<ObjectId>();
            double start = s.Start();

            if (s.Mode == CrossMode.Single)
            {
                var o = new PromptEntityOptions("\n횡단의 좌측이 될 부분 선택: ");
                o.SetRejectMessage("\n선이나 폴리선을 선택하세요.");
                o.AddAllowedClass(typeof(Curve), false);
                var r = Acad.Ed.GetEntity(o);
                if (r.Status != PromptStatus.OK) return null;
                var cp = Acad.GetPoint("횡단 중심점 지정: ");
                if (cp == null) return null;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var c = (Curve)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                    var path = TerrainSegs.Path(c, tr);
                    var pick = r.PickedPoint.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                    if (Dist2(path[path.Count - 1], pick) < Dist2(path[0], pick)) path.Reverse();
                    lines.Add(new CutLine { Path = path, Center = Along(path, cp.Value.X, cp.Value.Y), Source = r.ObjectId });
                }
                exclude.Add(r.ObjectId);
            }
            else
            {
                var aid = Acad.PickCurve("선형 중심선 선택: ");
                if (aid.IsNull) return null;
                exclude.Add(aid);
                bool rev;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var ok = TerrainSegs.ConfirmDirection((Curve)tr.GetObject(aid, OpenMode.ForRead));
                    if (ok == null) return null;
                    rev = ok == false;
                }
                Acad.Ed.Regen();
                List<double> excelSta = null;
                ObjectId[] crossIds = null;
                if (s.Mode == CrossMode.Drawn)
                {
                    crossIds = ProfileExtractCommand.SelectCrossLines(s.CrossLayers);
                    if (crossIds == null) return null;
                    foreach (var id in crossIds) exclude.Add(id);
                }
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var al = (Curve)tr.GetObject(aid, OpenMode.ForRead);
                    var apath = TerrainSegs.Path(al, tr);
                    if (rev) apath.Reverse();
                    var ach = SectionMath.Chainage(apath);
                    double len = ach[ach.Length - 1];
                    if (s.Mode == CrossMode.Excel)
                    {
                        excelSta = ProfileExtractCommand.ExcelStations(s.Kind, s.Interval, s.AddFullChains, start, start + len);
                        if (excelSta == null) return null;
                    }
                    if (s.Mode == CrossMode.Drawn)
                    {
                        foreach (var id in crossIds)
                        {
                            var x = (Curve)tr.GetObject(id, OpenMode.ForRead);
                            var hit = AlignmentHit(apath, ach, TerrainSegs.Path(x, tr));
                            if (hit == null) continue;
                            var path = TerrainSegs.Path(x, tr);
                            var (d, tx, ty, px, py) = hit.Value;
                            // 경로 시작이 진행 방향 왼쪽이 되게
                            if (tx * (path[0].y - py) - ty * (path[0].x - px) < 0) path.Reverse();
                            lines.Add(new CutLine { Path = path, Center = Along(path, px, py), Station = start + d, Source = id });
                        }
                        if (lines.Count == 0) return "선형과 만나는 횡단선이 없습니다.";
                    }
                    else
                    {
                        var stations = s.Mode == CrossMode.Excel ? excelSta
                            : CurveTools.IntervalStations(start, start + len, s.Interval, includeEnds: true);
                        foreach (var sta in ProfileExtractCommand.Dedupe(stations.Where(v => v >= start - 1e-6 && v <= start + len + 1e-6), 1e-4))
                        {
                            double d = sta - start;
                            var p = TerrainSegs.PointAt(apath, ach, d);
                            var q = TerrainSegs.PointAt(apath, ach, Math.Min(len, d + 0.01));
                            var q0 = TerrainSegs.PointAt(apath, ach, Math.Max(0, d - 0.01));
                            double tx = q.x - q0.x, ty = q.y - q0.y, tl = Math.Sqrt(tx * tx + ty * ty);
                            if (tl < 1e-12) continue;
                            double nx = -ty / tl * s.HalfWidth, ny = tx / tl * s.HalfWidth; // 왼쪽
                            lines.Add(new CutLine { Path = new List<(double, double)> { (p.x + nx, p.y + ny), (p.x - nx, p.y - ny) }, Center = s.HalfWidth, Station = sta });
                        }
                    }
                }
            }

            // 지형 교차
            var sections = new List<CrossSection>();
            var planMarks = new List<(double x, double y, double z)>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var terr = TerrainSegs.Gather(tr, s, exclude);
                if (terr == null) return null;
                var segs = TerrainSegs.Collect(tr, terr);
                var tris = TerrainSegs.Triangles(tr, terr);
                foreach (var ln in lines)
                {
                    var ch = SectionMath.Chainage(ln.Path);
                    var cut = SectionMath.Cut(ln.Path, segs, s.ExcludeZero, s.ExcludeNegative);
                    if (cut.Count == 0) continue;
                    cut = TerrainSegs.PinEndsOnFaces(cut, ln.Path, ch[ch.Length - 1], tris, s.ExcludeZero, s.ExcludeNegative);
                    foreach (var c in cut) { var p = TerrainSegs.PointAt(ln.Path, ch, c.d); planMarks.Add((p.x, p.y, c.z)); }
                    var g = s.OnlyCrossings ? cut : SectionMath.FillEnds(cut, 0, ch[ch.Length - 1], EndMode.Flat);
                    g = SectionMath.Round(s.Clean(g), s.DistDecimals, s.ZDecimals);
                    var xs = new CrossSection
                    {
                        Station = ln.Station,
                        Points = g.Select(p => (Math.Round(p.d - ln.Center, s.DistDecimals), p.z)).ToList(),
                    };
                    if (s.Reverse) xs.Points = xs.Points.Select(p => (-p.off, p.z)).Reverse().ToList();
                    sections.Add(xs);

                    if (ln.Source.IsValid && (s.ColorLines || s.To3d))
                    {
                        var ent = (Entity)tr.GetObject(ln.Source, OpenMode.ForWrite);
                        if (s.To3d) ReplaceWith3d(tr, ent, ln.Path, ch, cut);
                        else ent.Color = Color.FromColorIndex(ColorMethod.ByAci, (short)Math.Max(1, Math.Min(255, s.LineColor)));
                    }
                }
                if (s.MarkPlan)
                {
                    Acad.EnsureLayer(tr, s.TextLayer, 2);
                    foreach (var m in planMarks)
                    {
                        Acad.Add(tr, new DBPoint(new Point3d(m.x, m.y, m.z)), s.TextLayer);
                        Acad.AddText(tr, new Point3d(m.x, m.y, 0), s.TextHeight * 0.6, Acad.Fmt(m.z, Math.Min(3, s.ZDecimals)), s.TextLayer, 0);
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            if (sections.Count == 0) return "횡단선과 만나는 지형(Z 값이 있는 선·3D면)이 없습니다.";

            if (s.Mode == CrossMode.Single && s.AskStation)
            {
                var t = Acad.GetString("횡단에 표기할 측점 입력 (엔터 = 없음): ");
                if (!string.IsNullOrWhiteSpace(t)) sections[0].Label = t.Trim();
            }
            else if (s.Mode != CrossMode.Single)
                foreach (var xs in sections) xs.Label = s.Label(xs.Station);

            var ins = Acad.GetPoint("횡단 삽입점 지정 (첫 횡단 중심): ");
            if (ins == null) return null;
            DrawStack(sections.OrderBy(x => x.Station).ToList(), ins.Value, s, s.SpacingY, s.TopDown);

            if (s.ExportCsv)
            {
                var path = Tables.PickSaveFile("횡단 자료 저장", "CSV 파일 (*.csv)|*.csv", "횡단자료.csv");
                if (!string.IsNullOrEmpty(path)) { XsDraw.WriteCsv(path, sections); Acad.Write("\n횡단 자료 저장: " + path); }
            }
            return $"횡단 {sections.Count}개 작성" + (lines.Count > sections.Count ? $" (지형과 만나지 않은 횡단선 {lines.Count - sections.Count}개 건너뜀)" : "");
        }

        /// <summary>횡단을 세로로 쌓아 그린다</summary>
        private static void DrawStack(List<CrossSection> list, Point3d ins, XsDrawSettings s, double spacing, bool topDown)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                for (int i = 0; i < list.Count; i++)
                    XsDraw.Draw(tr, new Point3d(ins.X, ins.Y + (topDown ? -1 : 1) * i * spacing, 0), list[i], s);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        /// <summary>선형과 횡단선이 처음 만나는 점: (선형 거리, 선형 접선, 교점)</summary>
        private static (double d, double tx, double ty, double px, double py)? AlignmentHit(List<(double x, double y)> apath, double[] ach, List<(double x, double y)> cross)
        {
            for (int i = 0; i + 1 < apath.Count; i++)
                for (int j = 0; j + 1 < cross.Count; j++)
                    if (SectionMath.Intersect(apath[i].x, apath[i].y, apath[i + 1].x, apath[i + 1].y, cross[j].x, cross[j].y, cross[j + 1].x, cross[j + 1].y, out var t, out _))
                    {
                        double tx = apath[i + 1].x - apath[i].x, ty = apath[i + 1].y - apath[i].y;
                        return (ach[i] + t * (ach[i + 1] - ach[i]), tx, ty, apath[i].x + t * tx, apath[i].y + t * ty);
                    }
            return null;
        }

        /// <summary>경로 위 가장 가까운 점까지의 거리</summary>
        private static double Along(List<(double x, double y)> path, double px, double py)
        {
            var ch = SectionMath.Chainage(path);
            double best = double.MaxValue, at = 0;
            for (int i = 0; i + 1 < path.Count; i++)
            {
                double dx = path[i + 1].x - path[i].x, dy = path[i + 1].y - path[i].y, l2 = dx * dx + dy * dy;
                double t = l2 < 1e-18 ? 0 : Math.Max(0, Math.Min(1, ((px - path[i].x) * dx + (py - path[i].y) * dy) / l2));
                double d = Math.Pow(path[i].x + t * dx - px, 2) + Math.Pow(path[i].y + t * dy - py, 2);
                if (d < best) { best = d; at = ch[i] + t * (ch[i + 1] - ch[i]); }
            }
            return at;
        }

        private static double Dist2((double x, double y) a, Point3d b) => Math.Pow(a.x - b.X, 2) + Math.Pow(a.y - b.Y, 2);

        /// <summary>횡단선을 지형 교차점이 들어간 3D 폴리선으로 바꾼다 (Z 소수 3자리)</summary>
        private static void ReplaceWith3d(Transaction tr, Entity ent, List<(double x, double y)> path, double[] ch, List<(double d, double z)> cut)
        {
            var g = SectionMath.FillEnds(cut, 0, ch[ch.Length - 1], EndMode.Flat);
            var ds = g.Select(p => p.d).Concat(ch).OrderBy(d => d).ToList();
            var pts = new Point3dCollection();
            double last = double.MinValue;
            foreach (var d in ds)
            {
                if (d - last < 1e-6) continue;
                last = d;
                var p = TerrainSegs.PointAt(path, ch, d);
                pts.Add(new Point3d(p.x, p.y, Math.Round(SectionMath.ZAt(g, d) ?? 0, 3)));
            }
            var pl = new Polyline3d(Poly3dType.SimplePoly, pts, false);
            pl.SetPropertiesFrom(ent);
            Acad.Add(tr, pl);
            ent.Erase();
        }

        // ── XS3 ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "XS3", CommandFlags.Modal)]
        public void PolyToCross()
        {
            const string code = "XS3";
            var s = SettingsStore.Load<PolyCrossSettings>(code);
            if (SettingsDialog.Show(code, "3D폴리선을 횡단으로",
                    "3D 폴리선 정점 사이 거리를 가로, Z 값을 높이로 하는 횡단을 그립니다 (GPS·광파기 측량선 → 횡단).", s,
                    new[] { new DialogAction("go", "실행") }) == null) return;
            int n = 0;
            while (true)
            {
                var o = new PromptEntityOptions("\n3D 폴리선에서 횡단의 좌측이 될 부분 선택 (끝내려면 엔터): ") { AllowNone = true };
                o.SetRejectMessage("\n3D 폴리선이나 선을 선택하세요.");
                o.AddAllowedClass(typeof(Polyline3d), true);
                o.AddAllowedClass(typeof(Line), true);
                o.AddAllowedClass(typeof(Polyline), true);
                var r = Acad.Ed.GetEntity(o);
                if (r.Status != PromptStatus.OK) break;
                List<Point3d> v;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    v = Terrain.TerrainSource.Vertices((Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead), tr, out _, out _);
                if (v.Count < 2) continue;
                var pick = r.PickedPoint.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                if (v[v.Count - 1].DistanceTo(new Point3d(pick.X, pick.Y, v[v.Count - 1].Z)) < v[0].DistanceTo(new Point3d(pick.X, pick.Y, v[0].Z))) v.Reverse();
                var path = v.Select(p => (p.X, p.Y)).ToList();
                var ch = SectionMath.Chainage(path);
                double center = 0;
                if (s.PickCenter)
                {
                    var cp = Acad.GetPoint("횡단 중심이 될 점 지정: ");
                    if (cp == null) break;
                    center = Along(path, cp.Value.X, cp.Value.Y);
                }
                var xs = new CrossSection
                {
                    Points = SectionMath.Round(v.Select((p, i) => (ch[i] - center, p.Z)), s.DistDecimals, s.ZDecimals).ToList(),
                };
                var ins = Acad.GetPoint("횡단 삽입점 지정: ");
                if (ins == null) break;
                if (s.AskStation)
                {
                    var t = Acad.GetString("횡단에 표기할 측점 입력 (엔터 = 없음): ");
                    if (!string.IsNullOrWhiteSpace(t)) xs.Label = t.Trim();
                }
                DrawStack(new List<CrossSection> { xs }, ins.Value, s, 0, false);
                n++;
            }
            Acad.Write($"\n횡단 {n}개 작성");
        }

        // ── XSD ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "XSD", CommandFlags.Modal)]
        public void DrawData()
        {
            const string code = "XSD";
            var s = SettingsStore.Load<XsDataSettings>(code);
            var key = SettingsDialog.Show(code, "종단, 횡단 그리기",
                "횡단 자료(좌·우 구분 / 중심 기준 1열 / 왼쪽부터 1열)와 종단 자료·계획(누가거리, 지반고, 계획고, 종단곡선 길이)으로 횡단·종단을 그립니다. 종단 축척·표 양식은 PFX 설정을 따릅니다.", s,
                new[] { new DialogAction("XS", "횡단 그리기"), new DialogAction("PF", "종단 그리기"), new DialogAction("EW", "토적표 (절·성토량)"), new DialogAction("PLAN", "계획고 엑셀 내보내기") });
            if (key == null) return;

            // 횡단 자료 (계획고 내보내기에는 없어도 된다)
            var list = new List<CrossSection>();
            if (key != "PLAN" || !s.UseProfile)
            {
                var what = s.Format == XsFormat.CenterSplit ? "횡단 자료 (거리(좌), 높이(좌), 측점, 거리(우), 높이(우))" : "횡단 자료 (측점, 거리, 높이)";
                var rows = Alignment.AlignDraw.ReadRows(s.Source == XsSource.File, what);
                if (rows == null) return;
                list = XsData.FromTable(rows, s.Format, s.Values, s.Kind, s.NoInterval).Where(x => x.Points.Count >= 2).ToList();
            }

            // 종단 자료·계획
            List<(double sta, double z)> ground = null;
            var vips = new List<Vip>();
            if (s.UseProfile)
            {
                var prow = Alignment.AlignDraw.ReadRows(s.Source == XsSource.File, "종단 자료·계획 (누가거리, 지반고, 계획고, 종단곡선 길이)");
                if (prow == null) return;
                var pr = ExcelProfileCommand.Parse(prow, s.Kind, s.NoInterval);
                ground = pr.ground; vips = pr.vips;
                if (s.FlatWidth > 0)
                    foreach (var g in ground.Where(g => !list.Any(x => Math.Abs(x.Station - g.sta) < 1e-6)).ToList())
                        list.Add(new CrossSection { Station = g.sta, Points = { (-s.FlatWidth, g.z), (0, g.z), (s.FlatWidth, g.z) } });
            }
            if (ground == null || ground.Count < 2)
                ground = list.Where(x => x.CenterZ.HasValue).Select(x => (x.Station, x.CenterZ.Value)).OrderBy(g => g.Item1).ToList();
            VerticalProfile vp = null;
            if (vips.Count >= 2)
            {
                try { vp = new VerticalProfile(vips); }
                catch (ArgumentException ex) { Acad.Write("\n" + ex.Message); }
            }
            double? PlanAt(double sta) => vp != null && sta >= vp.StartSta - 1e-6 && sta <= vp.EndSta + 1e-6 ? vp.Elevation(sta) : (double?)null;
            string Sta(double d) => Station.Format(d, s.Kind, s.NoInterval, 3, true);

            if (key == "PLAN")
            {
                if (vp == null) { Acad.Write("\n계획고를 계산하려면 '종단 자료·계획 가져오기'에 계획고(VIP)가 2개 이상 있어야 합니다."); return; }
                var stas = ground.Select(g => g.sta).Concat(list.Select(x => x.Station)).Distinct().OrderBy(x => x).ToList();
                var gl = ground.Select(g => (g.sta, g.z)).ToList();
                var outRows = new List<object[]>();
                foreach (var st in stas)
                {
                    var gz = SectionMath.ZAt(gl, st); var pz = PlanAt(st);
                    outRows.Add(new object[] { Sta(st), Math.Round(st, 3), gz.HasValue ? (object)Math.Round(gz.Value, 3) : "", pz.HasValue ? (object)Math.Round(pz.Value, 3) : "",
                        gz.HasValue && pz.HasValue ? (object)Math.Round(pz.Value - gz.Value, 3) : "" });
                }
                Tables.ToExcel(new[] { "측점", "누가거리", "지반고", "계획고", "절성고(+성토)" }, outRows);
                return;
            }

            if (key == "PF")
            {
                var skip = XsData.StationList(s.SkipProfile, s.Kind, s.NoInterval);
                var g2 = ground.Where(g => !skip.Any(k => Math.Abs(k - g.sta) < 1e-6)).ToList();
                if (g2.Count < 2) { Acad.Write("\n지반고가 있는 측점이 2개 이상 필요합니다 (횡단 중심 또는 종단 자료)."); return; }
                var ps = SettingsStore.Load<ExcelProfileSettings>("PFX");
                ps.Kind = s.Kind; ps.Interval = s.NoInterval;
                ExcelProfileCommand.DrawRoad(g2, vips, ps);
                return;
            }

            var skipX = XsData.StationList(s.SkipCross, s.Kind, s.NoInterval);
            list = list.Where(x => !skipX.Any(k => Math.Abs(k - x.Station) < 1e-6)).OrderBy(x => x.Station).ToList();
            if (list.Count == 0) { Acad.Write("\n읽은 횡단 자료가 없습니다 (횡단 형식·거리/높이 설정 확인)."); return; }
            foreach (var xs in list) xs.Label = Sta(xs.Station);

            // 표준 단면 (계획고 위치에 복사) · 절·성토 계산용 계획선 (기준점 기준 상대 좌표)
            ObjectId[] std = null; Point3d stdBase = Point3d.Origin;
            List<(double x, double z)> planLine = null;
            if (key == "EW" && vp == null) { Acad.Write("\n토적표는 '종단 자료·계획 가져오기'의 계획고(VIP)가 2개 이상 있어야 합니다."); return; }
            if ((s.PlanMark == XsPlanMark.Standard || key == "EW") && vp != null)
            {
                if (key != "EW")
                {
                    var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n표준 단면 객체 선택: " });
                    if (sel.Status != PromptStatus.OK) return;
                    std = sel.Value.GetObjectIds();
                }
                var pid = Acad.PickCurve(key == "EW" ? "표준 단면의 계획선 선택 (절·성토 면적, 엔터 = 절성고만): " : "표준 단면의 계획선 선택 (토적표 절·성토 면적, 엔터 = 안 함): ", allowNone: true);
                var bp = Acad.GetPoint("표준 단면의 계획고 기준점 지정: ");
                if (bp == null) return;
                stdBase = bp.Value;
                if (!pid.IsNull)
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                        planLine = XsScan.CurvePts(tr, pid)?.Select(p => (p.x - stdBase.X, p.y - stdBase.Y)).ToList();
            }
            (double cut, double fill)? Areas(CrossSection xs, double? pz) => planLine != null && pz.HasValue
                ? XsData.CutFill(xs.Points.Select(p => (p.off, p.z)).ToList(), planLine.Select(p => (p.x, pz.Value + p.z)).ToList()) : ((double, double)?)null;

            if (key == "EW")
            {
                var rows = list.Select(xs =>
                {
                    double zc = xs.CenterZ ?? xs.Points.OrderBy(p => Math.Abs(p.off)).First().z;
                    var pz = PlanAt(xs.Station); var a = Areas(xs, pz);
                    return (xs, zc, pz, a);
                }).Where(r => r.pz.HasValue).ToList();
                var vol = XsData.Volumes(rows.Select(r => (r.xs.Station, r.a?.cut ?? 0, r.a?.fill ?? 0)).ToList());
                var outRows = new List<object[]>();
                for (int i = 0; i < rows.Count; i++)
                {
                    var r = rows[i]; var v = vol[i];
                    double cf = r.pz.Value - r.zc;
                    object A(double x) => planLine == null ? (object)"" : Math.Round(x, 3);
                    outRows.Add(new object[] { r.xs.Label, Math.Round(r.xs.Station, 3), Math.Round(v.dist, 3), Math.Round(r.zc, 3), Math.Round(r.pz.Value, 3),
                        Math.Round(cf, 3), cf >= 0 ? "성토" : "절토", A(r.a?.cut ?? 0), A(r.a?.fill ?? 0), A(v.cutVol), A(v.fillVol), A(v.cutSum), A(v.fillSum) });
                }
                Tables.ToExcel(new[] { "측점", "누가거리", "거리", "지반고", "계획고", "절성고(+성토)", "구분", "절토 면적", "성토 면적", "절토량", "성토량", "절토 누계", "성토 누계" }, outRows);
                if (planLine != null && vol.Count > 0) Acad.Write($"\n토적표: 절토 {Acad.Fmt(vol[vol.Count - 1].cutSum, 3)}㎥, 성토 {Acad.Fmt(vol[vol.Count - 1].fillSum, 3)}㎥ (양단면 평균법)");
                return;
            }

            var ins = Acad.GetPoint("횡단 삽입점 지정 (첫 횡단 중심): ");
            if (ins == null) return;
            int nPlan = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.PlanLayer, 1);
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                bool table = !string.IsNullOrWhiteSpace(s.TableBlock) && bt.Has(s.TableBlock.Trim());
                if (!string.IsNullOrWhiteSpace(s.TableBlock) && !table) Acad.Write($"\n토적표 블록 '{s.TableBlock}'이(가) 도면에 없어 넣지 않습니다.");
                int per = s.OneColumn ? int.MaxValue : Math.Max(1, s.PerColumn);
                for (int i = 0; i < list.Count; i++)
                {
                    var xs = list[i];
                    var at = new Point3d(ins.Value.X + (i / per) * s.SpacingX, ins.Value.Y - (i % per) * s.SpacingY, 0);
                    var (minY, _) = XsDraw.Draw(tr, at, xs, s);
                    double zc = xs.CenterZ ?? xs.Points.OrderBy(p => Math.Abs(p.off)).First().z;
                    var pz = PlanAt(xs.Station);
                    var area = Areas(xs, pz);
                    double low = minY;
                    if (pz.HasValue)
                    {
                        var pp = new Point3d(at.X, at.Y + pz.Value - zc, 0);
                        low = Math.Min(low, pp.Y - (s.PlanMark == XsPlanMark.Arrow ? 0 : s.PlanMarkSize * 0.2));
                        DrawPlanMark(tr, pp, s, std, stdBase);
                        nPlan++;
                    }
                    if (table)
                    {
                        var tp = s.TablePlace == XsTablePlace.User ? new Point3d(at.X + s.TableX, at.Y + s.TableY, 0)
                            : new Point3d(at.X, low - s.TextHeight * 2, 0);
                        InsertTable(tr, bt[s.TableBlock.Trim()], tp, s.TableScale, new Dictionary<string, string>
                        {
                            ["측점"] = xs.Label, ["지반고"] = s.GroundText(zc), ["계획고"] = pz.HasValue ? Acad.Fmt(pz.Value, Math.Min(s.ZDecimals, 3)) : "",
                            ["절성고"] = pz.HasValue ? (pz.Value >= zc ? "+" : "") + Acad.Fmt(pz.Value - zc, Math.Min(s.ZDecimals, 3)) : "",
                            ["성토고"] = pz.HasValue && pz.Value >= zc ? Acad.Fmt(pz.Value - zc, Math.Min(s.ZDecimals, 3)) : "",
                            ["절토고"] = pz.HasValue && pz.Value < zc ? Acad.Fmt(zc - pz.Value, Math.Min(s.ZDecimals, 3)) : "",
                            ["절토"] = area.HasValue ? Acad.Fmt(area.Value.cut, 3) : "", ["성토"] = area.HasValue ? Acad.Fmt(area.Value.fill, 3) : "",
                        });
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n횡단 {list.Count}개 작성" + (vp != null ? $", 계획고 표시 {nPlan}개" : ""));
        }

        /// <summary>횡단 계획고 표시: 화살표·점·수평선·표준 단면 복사</summary>
        private static void DrawPlanMark(Transaction tr, Point3d p, XsDataSettings s, ObjectId[] std, Point3d stdBase)
        {
            double a = Math.Max(0.01, s.PlanMarkSize);
            switch (s.PlanMark)
            {
                case XsPlanMark.Arrow:
                    Acad.AddLine(tr, p, new Point3d(p.X, p.Y + a, 0), s.PlanLayer);
                    Acad.AddLine(tr, p, new Point3d(p.X - a * 0.15, p.Y + a * 0.35, 0), s.PlanLayer);
                    Acad.AddLine(tr, p, new Point3d(p.X + a * 0.15, p.Y + a * 0.35, 0), s.PlanLayer);
                    break;
                case XsPlanMark.Point:
                    var pt = new DBPoint(p) { Layer = s.PlanLayer };
                    Acad.Add(tr, pt);
                    break;
                case XsPlanMark.HLine:
                    Acad.AddLine(tr, new Point3d(p.X - a, p.Y, 0), new Point3d(p.X + a, p.Y, 0), s.PlanLayer);
                    break;
                case XsPlanMark.Standard:
                    if (std == null) break;
                    var m = Matrix3d.Displacement(stdBase.GetVectorTo(p));
                    foreach (var id in std)
                    {
                        var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                        var c = (Entity)e.Clone();
                        c.TransformBy(m);
                        Acad.Add(tr, c);
                    }
                    break;
            }
        }
        /// <summary>속성 블록 넣기 (태그 이름이 같은 속성에 값)</summary>
        internal static void InsertTable(Transaction tr, ObjectId btrId, Point3d at, double scale, Dictionary<string, string> values, string layer = null)
        {
            var br = new BlockReference(at, btrId) { ScaleFactors = new Scale3d(scale) };
            Acad.Add(tr, br, layer);
            var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
            foreach (ObjectId id in btr)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is AttributeDefinition ad) || ad.Constant) continue;
                var ar = new AttributeReference();
                ar.SetAttributeFromBlock(ad, br.BlockTransform);
                if (values.TryGetValue(ad.Tag, out var v)) ar.TextString = v;
                br.AttributeCollection.AppendAttribute(ar);
                global::DaonCad.Core.AnnotationFont.Register(tr, ar, true);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Alignment;
using DaonCad.Civil.Section;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.ExcelProfileCommand))]

namespace DaonCad.Civil
{
    public enum ProfileType
    {
        [Label("도로 종단")] Road,
        [Label("하천 종단")] River,
    }

    public sealed class ExcelProfileSettings
    {
        [Setting("종단 종류", "기본 설정", Order = -20, Radio = true, Tip = "하천은 제목 포함 양식(제목 2행 + 레이어·색상·선종류 3행)")]
        public ProfileType Type { get; set; } = ProfileType.Road;

        [Setting("지시선 측점 표기", "하천 지시선·범례", Column = 1, EnableIf = "Type=River")]
        public bool LeaderSta { get; set; } = true;

        [Setting("지시선 문자 기울기 (세로로)", "하천 지시선·범례", Column = 1, EnableIf = "Type=River", Tip = "해제하면 똑바로(수평)")]
        public bool LeaderTilt { get; set; }

        [Setting("지시선 겹치면 위로", "하천 지시선·범례", Column = 1, EnableIf = "Type=River")]
        public bool LeaderLift { get; set; } = true;

        [Setting("지시선 지반선까지", "하천 지시선·범례", Column = 1, EnableIf = "Type=River")]
        public bool LeaderToGround { get; set; }

        [Setting("범례 표기", "하천 지시선·범례", Column = 1, EnableIf = "Type=River")]
        public bool Legend { get; set; } = true;

        [Setting("선종류 축척", "하천 지시선·범례", Column = 1, EnableIf = "Type=River")]
        public double LtScale { get; set; } = 1;

        [Setting("CSV 파일로 (엑셀 대신)", "기본 설정", Tip = "열: 누가거리(또는 측점), 지반고, 계획고, 종단곡선 길이")]
        public bool FromFile { get; set; }

        [Setting("측점 표기", "기본 설정", Radio = true)]
        public StationKind Kind { get; set; } = StationKind.Sta;

        [Setting("종단 측점 간격 (m)", "기본 설정", Tip = "정체인 간격, NO 측점 번호 간격")]
        public double Interval { get; set; } = 20;

        [Setting("H 축척", "기본 설정", Options = ProfileBaseSettings.HScales)]
        public double HScale { get; set; } = 1000;

        [Setting("V 축척", "기본 설정", Options = ProfileBaseSettings.VScales, Tip = "166.6666667 = EL 10m가 도면 60일 때")]
        public double VScale { get; set; } = 200;

        [Setting("종단 계산 간격 (m)", "기본 설정", Tip = "종곡선을 몇 m마다 계산해 계획선을 그릴지")]
        public double CalcInterval { get; set; } = 1;

        [Setting("계획선 선 두께", "기본 설정")]
        public double PlanWidth { get; set; }

        [Setting("+ 측점 종단 값 표기", "기타 설정", Column = 1, Tip = "해제하면 정체인만 세로선·값")]
        public bool PlusChains { get; set; } = true;

        [Setting("IP 선 그리기", "기타 설정", Column = 1)]
        public bool DrawIp { get; set; } = true;

        [Setting("경사·VIP 표기", "기타 설정", Column = 1)]
        public bool ShowGrade { get; set; } = true;

        [Setting("종단 최하단 높이 지정", "기타 설정", Column = 1)]
        public bool FixDatum { get; set; }

        [Setting("최하단 높이", "기타 설정", Column = 1, EnableIf = "FixDatum")]
        public double DatumEl { get; set; }

        [Setting("축척 막대 그리기", "기타 설정", Column = 1)]
        public bool ScaleBar { get; set; } = true;

        [Setting("축척 막대 EL 간격", "기타 설정", Column = 1, Options = "1,2,5,10", EnableIf = "ScaleBar")]
        public double BarInterval { get; set; } = 1;

        [Setting("축척 막대 폭", "기타 설정", Column = 1, Options = "1,2,3,5", EnableIf = "ScaleBar")]
        public double BarWidth { get; set; } = 2;

        [Setting("표 문자 높이", "표 양식", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2.5;

        [Setting("표 제목 문자 높이", "표 양식", Column = 1, Pick = PickKind.TextHeight)]
        public double TitleHeight { get; set; } = 3;

        [Setting("표 소수 자리", "표 양식", Column = 1)]
        public int Decimals { get; set; } = 2;

        [Setting("절성고 칸", "표 양식", Column = 1)]
        public bool CutFillRow { get; set; } = true;

        [Setting("구간 거리 칸", "표 양식", Column = 1)]
        public bool SpanRow { get; set; }

        [Setting("표준 레이어 사용", "표 양식", Column = 1, Tip = "해제하면 색상 번호 이름의 레이어")]
        public bool StandardLayers { get; set; } = true;

        [Setting("지정 m 종단 분리", "기타 설정", Column = 1, Tip = "입력 거리마다 종단을 나눠 아래로 차례로 그린다 (분리하면 IP 선은 안 그림)")]
        public bool Split { get; set; }

        [Setting("분리 거리 (m)", "기타 설정", Column = 1, EnableIf = "Split")]
        public double SplitLength { get; set; } = 500;

        [Setting("겹치는 문자 이동", "기타 설정", Column = 1, Tip = "측점 간격이 좁아 표 문자가 겹치면 옆으로 옮긴다")]
        public bool AvoidOverlap { get; set; } = true;

        [Setting("표 항목 (위 → 아래, 쉼표)", "표 양식", Column = 1,
            Tip = "계획고·지반고·절성고·거리·누가거리·측점 중 원하는 것만 순서대로. '빈칸'은 빈 칸 추가. 항목=제목 으로 도면 표기 제목 변경 (예: 계획고=FH)")]
        public string TableItems { get; set; } = "계획고,지반고,절성고,누가거리,측점";

        [Setting("평면 선형 칸 (선형 표기)", "표 양식", Column = 1,
            Tip = "실행 중 평면 선형 데이터(IP명, BC, EC, R, A 또는 ALHA 제원 내보내기 표)를 가져와 종단 표에 선형을 그린다. 하천은 제목에 '곡선'·'선형'이 있는 칸")]
        public bool AlignRow { get; set; }

        public string Sta(double d) => Station.Format(d, Kind, Interval, 3, true);
    }

    /// <summary>
    /// PFX 엑셀 값으로 종단 그리기 — 누가거리·지반고(필수)·계획고·종단곡선 길이로 지반선·계획선(종곡선)·IP선·종단 표를 그린다.
    /// 지반고 없이 계획고만 있는 행은 선형 계산(VIP)에만 쓴다.
    /// </summary>
    public sealed class ExcelProfileCommand
    {
        private const string Code = "PFX";

        /// <summary>표 행 → (지반선, VIP 목록). 첫 열은 누가거리 또는 측점 문자.</summary>
        public static (List<(double sta, double z)> ground, List<Vip> vips) Parse(IEnumerable<string[]> rows, StationKind kind, double interval)
        {
            var ground = new List<(double, double)>();
            var vips = new List<Vip>();
            foreach (var r in rows)
            {
                if (r.Length < 2) continue;
                var sta = Station.Parse(r[0], kind, interval);
                if (sta == null) continue;
                var gz = AlignDraw.Num(r[1]);
                if (gz.HasValue) ground.Add((sta.Value, gz.Value));
                var pz = r.Length > 2 ? AlignDraw.Num(r[2]) : null;
                if (pz.HasValue)
                {
                    double l = r.Length > 3 ? AlignDraw.Num(r[3]) ?? 0 : 0;
                    vips.Add(new Vip(sta.Value, pz.Value, l / 2, l / 2));
                }
            }
            return (ground.OrderBy(g => g.Item1).ToList(), vips.OrderBy(v => v.Sta).ToList());
        }

        /// <summary>표 항목 문자열 → (키, 제목). 알 수 없는 이름은 무시, "빈칸"은 빈 칸.</summary>
        public static List<(string key, string title)> TableRows(string spec, bool hasPlan)
        {
            var map = new Dictionary<string, (string key, string title)>
            {
                ["계획고"] = ("plan", "계 획 고"), ["지반고"] = ("ground", "지 반 고"), ["절성고"] = ("cf", "절 성 고"),
                ["거리"] = ("span", "거    리"), ["누가거리"] = ("dist", "누가 거리"), ["측점"] = ("sta", "측    점"), ["빈칸"] = ("blank", ""),
                ["평면선형"] = ("align", "평 면 선 형"), ["선형"] = ("align", "평 면 선 형"),
            };
            var list = new List<(string, string)>();
            foreach (var raw in (spec ?? "").Split(new[] { ',', '/', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = raw.Split('=');
                var name = parts[0].Trim().Replace(" ", "");
                if (!map.TryGetValue(name, out var d)) continue;
                if (!hasPlan && (d.key == "plan" || d.key == "cf")) continue;
                list.Add((d.key, parts.Length > 1 ? parts[1].Trim() : d.title));
            }
            if (list.Count == 0) list.Add(("sta", "측    점"));
            return list;
        }

        /// <summary>겹치는 문자 이동: 왼쪽부터 최소 간격 gap이 되게 밀어낸다</summary>
        public static double[] Spread(IList<double> xs, double gap)
        {
            var r = xs.ToArray();
            for (int i = 1; i < r.Length; i++) if (r[i] - r[i - 1] < gap) r[i] = r[i - 1] + gap;
            return r;
        }

        /// <summary>지정 m 종단 분리 구간: [시작, 끝]을 len마다</summary>
        public static List<(double a, double b)> Segments(double start, double end, double len)
        {
            var list = new List<(double, double)>();
            if (len <= 0) { list.Add((start, end)); return list; }
            for (double a = start; a < end - 1e-6; a += len) list.Add((a, Math.Min(end, a + len)));
            return list;
        }

        [CommandMethod("DAONCAD", Code, CommandFlags.Modal)]
        public void Run()
        {
            var s = SettingsStore.Load<ExcelProfileSettings>(Code);
            var key = SettingsDialog.Show(Code, "엑셀 값으로 종단 그리기",
                "도로: 누가거리·지반고·계획고·종단곡선 길이(제목 제외). 하천: 제목 2행 + 레이어·색상·선종류 3행 + 누가거리별 EL·지시선(제목 포함).", s,
                new[] { new DialogAction("go", "그리기"), new DialogAction("SAMPLE", "하천 샘플 양식 작성") });
            if (key == null) return;
            if (key == "SAMPLE") { WriteRiverSample(s); return; }
            if (s.Type == ProfileType.River) { RunRiver(s); return; }
            var rows = AlignDraw.ReadRows(s.FromFile, "종단 자료 (누가거리, 지반고, 계획고, 종단곡선 길이)");
            if (rows == null) return;
            var (ground, vips) = Parse(rows, s.Kind, s.Interval);
            if (ground.Count < 2) { Acad.Write("\n지반고가 있는 행이 2개 이상 필요합니다 (누가거리, 지반고)."); return; }
            DrawRoad(ground, vips, s);
        }

        /// <summary>도로 종단 그리기 — 삽입점을 묻고 지반선·계획선·표를 그린다 (XSD 종단 그리기도 같이 쓴다)</summary>
        internal static void DrawRoad(List<(double sta, double z)> ground, List<Vip> vips, ExcelProfileSettings s)
        {
            VerticalProfile vp = null;
            if (vips.Count >= 2)
            {
                try { vp = new VerticalProfile(vips); }
                catch (ArgumentException ex) { Acad.Write("\n" + ex.Message); }
            }
            else if (vips.Count == 1) Acad.Write("\n계획고가 하나뿐이라 계획선은 그리지 않습니다.");

            var ins = Acad.GetPoint("종단 삽입점 지정 (종단 표 왼쪽 위): ");
            if (ins == null) return;
            ProfileLayers.Standard = s.StandardLayers;
            double start = Math.Min(ground[0].sta, vp?.StartSta ?? double.MaxValue);
            double end = Math.Max(ground[ground.Count - 1].sta, vp?.EndSta ?? double.MinValue);
            var segs = Segments(start, end, s.Split ? s.SplitLength : 0);
            var rowDefs = TableRows(s.TableItems, vp != null);
            // 기존 칸 체크(절성고 칸·구간 거리 칸)도 그대로 따른다
            if (!s.CutFillRow) rowDefs.RemoveAll(r => r.key == "cf");
            if (s.SpanRow && !rowDefs.Any(r => r.key == "span"))
            {
                int di = rowDefs.FindIndex(r => r.key == "dist");
                rowDefs.Insert(di < 0 ? rowDefs.Count : di, ("span", "거    리"));
            }
            List<PlanCurve> planCurves = null;
            if (s.AlignRow)
            {
                planCurves = ReadPlan(s);
                if (planCurves == null) return;
                if (!rowDefs.Any(r => r.key == "align")) rowDefs.Add(("align", "평 면 선 형"));
            }
            else rowDefs.RemoveAll(r => r.key == "align");
            double h = s.TextHeight, bar = Math.Max(0.1, s.BarInterval);
            var plan = vp?.Sample(Math.Max(0.01, s.CalcInterval));
            int nMarks = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                ProfileLayers.EnsureAll(tr);
                double cursor = ins.Value.Y;
                foreach (var (sa, sb) in segs)
                {
                    // 이 구간 지반선 (끝은 보간)
                    var gl = ground.Select(g => (g.sta, g.z)).ToList();
                    var gseg = ground.Where(g => g.sta > sa + 1e-6 && g.sta < sb - 1e-6).ToList();
                    var za = SectionMath.ZAt(gl, sa); var zb = SectionMath.ZAt(gl, sb);
                    if (za.HasValue) gseg.Insert(0, (sa, za.Value));
                    if (zb.HasValue) gseg.Add((sb, zb.Value));
                    var pseg = plan?.Where(p => p.sta >= sa - 1e-6 && p.sta <= sb + 1e-6).ToList();
                    double minEl = Math.Min(gseg.Count > 0 ? gseg.Min(g => g.z) : double.MaxValue, pseg != null && pseg.Count > 0 ? pseg.Min(p => p.el) : double.MaxValue);
                    double maxEl = Math.Max(gseg.Count > 0 ? gseg.Max(g => g.z) : double.MinValue, pseg != null && pseg.Count > 0 ? pseg.Max(p => p.el) : double.MinValue);
                    if (minEl == double.MaxValue) continue;
                    double refEl = s.FixDatum ? s.DatumEl : ProfileDraw.AutoDatum(minEl, bar);
                    double topEl = Math.Ceiling(maxEl / bar) * bar + bar;
                    double above = (topEl - refEl) * 1000.0 / s.VScale;
                    double y0 = segs.Count == 1 ? ins.Value.Y : cursor - above;
                    var org = new Point3d(ins.Value.X, y0, 0);
                    var f = new ProfileFrame(s.HScale, s.VScale) { OriginX = org.X, OriginSta = sa, RefY = org.Y, RefEl = refEl };

                    if (gseg.Count >= 2) Acad.AddPolyline(tr, gseg.Select(g => new Point2d(f.X(g.sta), f.Y(g.z))).ToList(), ProfileLayers.Ground);
                    if (vp != null && pseg != null && pseg.Count >= 2)
                    {
                        // 지반 측점에서도 계획선이 꺾이지 않게 계산점에 지반 측점을 더한다
                        var pts = pseg.Select(p => p.sta).Concat(gseg.Select(g => g.sta).Where(x => x > vp.StartSta && x < vp.EndSta))
                            .Distinct().OrderBy(x => x).Select(x => new Point2d(f.X(x), f.Y(vp.Elevation(x)))).ToList();
                        Acad.AddPolyline(tr, pts, ProfileLayers.Plan, s.PlanWidth);
                        if (s.DrawIp && segs.Count == 1) Acad.AddPolyline(tr, vips.Select(v => new Point2d(f.X(v.Sta), f.Y(v.El))).ToList(), ProfileLayers.Ip);
                        if (s.ShowGrade)
                        {
                            for (int i = 0; i + 1 < vp.Vips.Count; i++)
                            {
                                var a = vp.Vips[i]; var b = vp.Vips[i + 1];
                                double ga = a.Sta + a.L2, gb = b.Sta - b.L1;
                                if (gb <= ga) { ga = a.Sta; gb = b.Sta; }
                                ga = Math.Max(ga, sa); gb = Math.Min(gb, sb);
                                if (gb - ga < 1e-6) continue;
                                ProfileDraw.GradeText(tr, new Point3d(f.X(ga), f.Y(vp.Elevation(ga)), 0), new Point3d(f.X(gb), f.Y(vp.Elevation(gb)), 0),
                                    ProfileDraw.GradeLabel(vp.Grade(i), 3) + $"  L={Acad.Fmt(b.Sta - a.Sta, 2)}", h, ProfileLayers.Text);
                            }
                            for (int k = 1; k + 1 < vp.Vips.Count; k++)
                            {
                                var v = vp.Vips[k];
                                if (v.Sta < sa + (sa > start ? 1e-6 : -1e-6) || v.Sta > sb + 1e-6) continue; // 경계 VIP는 앞 구간에만
                                var p = new Point3d(f.X(v.Sta), f.Y(Math.Max(v.El, vp.Elevation(v.Sta))), 0);
                                ProfileDraw.Marker(tr, p, h * 14, "VIP " + s.Sta(v.Sta), $"EL={Acad.Fmt(v.El, 3)}" + (v.Length > 0 ? $" L={Acad.Fmt(v.Length, 1)} K={Acad.Fmt(vp.K(k), 1)}" : ""), h, ProfileLayers.Mark);
                            }
                        }
                    }

                    // 세로선·표
                    var marks = gseg.Select(g => g.sta).Where(x => s.PlusChains || AlignMath.IsMultiple(x, s.Interval)
                        || Math.Abs(x - sa) < 1e-6 || Math.Abs(x - sb) < 1e-6).ToList();
                    var heights = rowDefs.Select(r => (r.title, ProfileDraw.RowHeight(r.key == "sta" ? 12 : r.key == "dist" ? 9 : r.key == "blank" ? 4 : 8, h))).ToList();
                    var tops = ProfileDraw.Table(tr, org.X - s.TitleHeight * 7, org.X, f.X(sb), org.Y, heights, s.TitleHeight);
                    var tx = s.AvoidOverlap ? Spread(marks.Select(f.X).ToList(), h * 1.3) : marks.Select(f.X).ToArray();
                    double prev = double.NaN;
                    for (int mi = 0; mi < marks.Count; mi++)
                    {
                        double m = marks[mi], x = f.X(m);
                        var z = SectionMath.ZAt(gl, m);
                        double? pz = vp != null && m >= vp.StartSta - 1e-6 && m <= vp.EndSta + 1e-6 ? vp.Elevation(m) : (double?)null;
                        double top = Math.Max(z ?? f.RefEl, pz ?? f.RefEl);
                        Acad.AddLine(tr, new Point3d(x, f.Y(top), 0), new Point3d(x, org.Y, 0), ProfileLayers.Grid);
                        for (int i = 0; i < rowDefs.Count; i++)
                        {
                            string t = null;
                            switch (rowDefs[i].key)
                            {
                                case "plan": if (pz.HasValue) t = Acad.Fmt(pz.Value, s.Decimals); break;
                                case "ground": if (z.HasValue) t = Acad.Fmt(z.Value, s.Decimals); break;
                                case "cf": if (pz.HasValue && z.HasValue) t = ProfileDraw.CutFillLabel(pz.Value, z.Value, s.Decimals); break;
                                case "span": if (!double.IsNaN(prev)) t = Acad.Fmt(m - prev, 2); break;
                                case "dist": t = Acad.Fmt(m, 2); break;
                                case "sta": t = s.Sta(m); break;
                            }
                            if (t != null) ProfileDraw.RowText(tr, tx[mi], tops[i], t, h);
                        }
                        prev = m;
                    }
                    for (int i = 0; i < rowDefs.Count; i++)
                        if (rowDefs[i].key == "align" && planCurves != null) DrawPlanRow(tr, f, tops[i], heights[i].Item2, sa, sb, planCurves, h, s);
                    nMarks += marks.Count;
                    if (s.ScaleBar)
                        ProfileDraw.ScaleBar(tr, f, org.X - s.TitleHeight * 7 - h, f.RefEl, topEl, bar, s.BarWidth * 1000.0 / s.HScale, h);
                    cursor = org.Y - heights.Sum(x => x.Item2) - h * 10;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n종단 작성: 지반 {ground.Count}점, VIP {vips.Count}개, 세로선 {nMarks}개" + (segs.Count > 1 ? $", {segs.Count}개로 분리" : ""));
        }

        private static void WriteRiverSample(ExcelProfileSettings s)
        {
            var rows = RiverProfileData.Sample;
            if (s.FromFile || Acad.IsConsole)
            {
                var path = Acad.GetString("하천 종단 샘플 CSV 저장 경로: ");
                if (string.IsNullOrWhiteSpace(path)) return;
                System.IO.File.WriteAllLines(path.Trim().Trim('"'), rows.Select(r => string.Join(",", r)), new System.Text.UTF8Encoding(true));
                Acad.Write("\n샘플 양식 저장: " + path);
                return;
            }
            Tables.ToExcel(rows[0], rows.Skip(1).Select(r => r.Cast<object>().ToArray()).ToList());
        }

        private static void RunRiver(ExcelProfileSettings s)
        {
            var rows = AlignDraw.ReadRows(s.FromFile, "하천 종단 자료 (제목 포함: 누가거리 제목 ~ 지시선 문자)");
            if (rows == null) return;
            RiverProfileData d;
            try { d = RiverProfileData.Parse(rows); }
            catch (ArgumentException ex) { Acad.Write("\n" + ex.Message); return; }
            var ins = Acad.GetPoint("종단 삽입점 지정 (종단 표 왼쪽 위): ");
            if (ins == null) return;
            double h = s.TextHeight, bar = Math.Max(0.1, s.BarInterval);
            var lineCols = d.Cols.Where(c => c.Kind == RiverColKind.Line || c.Kind == RiverColKind.Grade).ToList();
            var tableCols = d.Cols.Where(c => c.Kind != RiverColKind.Leader).ToList();
            var segs = Segments(d.Sta.First(), d.Sta.Last(), s.Split ? s.SplitLength : 0);
            List<PlanCurve> planCurves = null;
            if (s.AlignRow && d.Cols.Any(c => c.Kind == RiverColKind.Align))
            {
                planCurves = ReadPlan(s);
                if (planCurves == null) return;
            }
            ProfileLayers.Standard = s.StandardLayers;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                ProfileLayers.EnsureAll(tr);
                foreach (var c in d.Cols.Where(c => c.Layer.Length > 0)) Acad.EnsureLayer(tr, c.Layer, c.Color);
                double cursor = ins.Value.Y;
                foreach (var (sa, sb) in segs)
                {
                    bool In(double x) => x >= sa - 1e-6 && x <= sb + 1e-6;
                    var els = lineCols.SelectMany(c => c.Vals.Where((v, i) => v.HasValue && In(d.Sta[i])).Select(v => v.Value)).ToList();
                    if (els.Count == 0) continue;
                    double refEl = s.FixDatum ? s.DatumEl : ProfileDraw.AutoDatum(els.Min(), bar);
                    double topEl = Math.Ceiling(els.Max() / bar) * bar + bar;
                    double above = (topEl - refEl) * 1000.0 / s.VScale;
                    var org = new Point3d(ins.Value.X, segs.Count == 1 ? ins.Value.Y : cursor - above, 0);
                    var f = new ProfileFrame(s.HScale, s.VScale) { OriginX = org.X, OriginSta = sa, RefY = org.Y, RefEl = refEl };

                    // 선: 열마다 레이어·색상·선종류, '계획' 제목은 계획선 두께
                    foreach (var c in lineCols)
                        foreach (var piece in d.Pieces(c))
                        {
                            var pts = piece.Where(p => In(p.sta)).Select(p => new Point2d(f.X(p.sta), f.Y(p.el))).ToList();
                            if (pts.Count < 2) continue;
                            var id = Acad.AddPolyline(tr, pts, c.Layer.Length > 0 ? c.Layer : ProfileLayers.Ground, c.IsPlan ? s.PlanWidth : 0);
                            var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                            if (c.Linetype.Length > 0) SetLinetype(tr, e, c.Linetype);
                            e.LinetypeScale = s.LtScale > 0 ? s.LtScale : 1;
                        }

                    // 표: 열 순서대로 (지시선 제외)
                    var marks = d.Marks().Where(i => In(d.Sta[i])).ToList();
                    var heights = tableCols.Select(c => (c.Title, ProfileDraw.RowHeight(c.Kind == RiverColKind.Sta ? 12 : c.Kind == RiverColKind.Dist ? 9 : 8, h))).ToList();
                    var tops = ProfileDraw.Table(tr, org.X - s.TitleHeight * 7, org.X, f.X(sb), org.Y, heights, s.TitleHeight);
                    var tx = s.AvoidOverlap ? Spread(marks.Select(i => f.X(d.Sta[i])).ToList(), h * 1.3) : marks.Select(i => f.X(d.Sta[i])).ToArray();
                    for (int mi = 0; mi < marks.Count; mi++)
                    {
                        int i = marks[mi]; double x = f.X(d.Sta[i]);
                        double top = lineCols.Select(c => d.ValueAt(c, i)).Where(v => v.HasValue).Select(v => v.Value).DefaultIfEmpty(refEl).Max();
                        Acad.AddLine(tr, new Point3d(x, f.Y(top), 0), new Point3d(x, org.Y, 0), ProfileLayers.Grid);
                        for (int r = 0; r < tableCols.Count; r++)
                        {
                            var c = tableCols[r]; string t = null;
                            switch (c.Kind)
                            {
                                case RiverColKind.Dist: t = Acad.Fmt(d.Sta[i], 2); break;
                                case RiverColKind.Span: if (mi > 0) t = Acad.Fmt(d.Sta[i] - d.Sta[marks[mi - 1]], 2); break;
                                case RiverColKind.Sta: t = s.Sta(d.Sta[i]); break;
                                case RiverColKind.Line: var v = d.ValueAt(c, i); if (v.HasValue) t = Acad.Fmt(v.Value, s.Decimals); break;
                            }
                            if (t != null) ProfileDraw.RowText(tr, tx[mi], tops[r], t, h);
                        }
                    }
                    for (int r = 0; r < tableCols.Count; r++)
                        if (tableCols[r].Kind == RiverColKind.Align && planCurves != null) DrawPlanRow(tr, f, tops[r], heights[r].Item2, sa, sb, planCurves, h, s);
                    // 경사 칸: 값이 있는 점 사이마다 1/n (설정 '경사·VIP 표기'가 꺼지면 빈 칸)
                    if (s.ShowGrade)
                        for (int r = 0; r < tableCols.Count; r++)
                        {
                            if (tableCols[r].Kind != RiverColKind.Grade) continue;
                            foreach (var piece in d.Pieces(tableCols[r]))
                                for (int k = 0; k + 1 < piece.Count; k++)
                                {
                                    double a0 = Math.Max(piece[k].sta, sa), b0 = Math.Min(piece[k + 1].sta, sb);
                                    if (b0 - a0 < 1e-6) continue;
                                    double xm = f.X((a0 + b0) / 2), rh = heights[r].Item2;
                                    AlignDraw.Text(tr, new Point3d(xm, tops[r] - rh / 2, 0), h, RiverProfileData.GradeText(piece[k + 1].sta - piece[k].sta, piece[k + 1].el - piece[k].el),
                                        ProfileLayers.Text, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                                }
                        }

                    // 지시선
                    var lead = d.Cols.FirstOrDefault(c => c.Kind == RiverColKind.Leader);
                    string llayer = lead != null && lead.Layer.Length > 0 ? lead.Layer : ProfileLayers.Mark;
                    double baseY = f.Y(topEl) + h * 2;
                    var levels = new List<double>();
                    for (int i = 0; i < d.Sta.Count; i++)
                    {
                        if (d.Leaders[i].Length == 0 || !In(d.Sta[i])) continue;
                        double x = f.X(d.Sta[i]);
                        var texts = d.Leaders[i].ToList();
                        if (s.LeaderSta) texts.Add(s.Sta(d.Sta[i]));
                        double w = texts.Max(t => t.Length) * h * 0.9;
                        int lv = 0;
                        if (s.LeaderLift && !s.LeaderTilt)
                        {
                            while (lv < levels.Count && x - w / 2 < levels[lv] + h) lv++;
                            if (lv == levels.Count) levels.Add(double.MinValue);
                            levels[lv] = x + w / 2;
                        }
                        double yTop = baseY + lv * (texts.Count + 1) * h * 1.6;
                        var g = d.ValueAt(d.Cols[d.Ground], i);
                        double yBot = s.LeaderToGround && g.HasValue ? f.Y(g.Value) : baseY - h;
                        Acad.AddLine(tr, new Point3d(x, yBot, 0), new Point3d(x, yTop, 0), llayer);
                        for (int k = 0; k < texts.Count; k++)
                        {
                            if (s.LeaderTilt)
                                AlignDraw.Text(tr, new Point3d(x - h * 0.3 - k * h * 1.5, yTop, 0), h, texts[k], llayer, Math.PI / 2, TextHorizontalMode.TextRight, TextVerticalMode.TextBottom);
                            else
                                AlignDraw.Text(tr, new Point3d(x, yTop + h * 0.5 + (texts.Count - 1 - k) * h * 1.6, 0), h, texts[k], llayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                        }
                    }

                    if (s.ScaleBar)
                        ProfileDraw.ScaleBar(tr, f, org.X - s.TitleHeight * 7 - h, f.RefEl, topEl, bar, s.BarWidth * 1000.0 / s.HScale, h);
                    // 범례: 오른쪽 위에 선 견본 + 제목
                    if (s.Legend)
                    {
                        double lx = f.X(sb) + h * 4, ly = f.Y(topEl);
                        for (int k = 0; k < lineCols.Count; k++)
                        {
                            var c = lineCols[k]; double y = ly - k * h * 2;
                            var id = Acad.AddPolyline(tr, new List<Point2d> { new Point2d(lx, y), new Point2d(lx + h * 10, y) }, c.Layer.Length > 0 ? c.Layer : ProfileLayers.Ground);
                            var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                            if (c.Linetype.Length > 0) SetLinetype(tr, e, c.Linetype);
                            e.LinetypeScale = s.LtScale > 0 ? s.LtScale : 1;
                            AlignDraw.Text(tr, new Point3d(lx + h * 11, y, 0), h, c.Title, ProfileLayers.Text, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                        }
                    }
                    cursor = org.Y - heights.Sum(x => x.Item2) - h * 10;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            if (planCurves == null && d.Cols.Any(c => c.Kind == RiverColKind.Align)) Acad.Write("\n선형(곡선) 칸: 설정 '평면 선형 칸 (선형 표기)'을 켜면 평면 선형 데이터를 가져와 그립니다.");
            Acad.Write($"\n하천 종단 작성: 누가거리 {d.Sta.Count}행, 선 {lineCols.Count}개, 표 {tableCols.Count}칸, 지시선 {d.Leaders.Count(x => x.Length > 0)}개" + (segs.Count > 1 ? $", {segs.Count}개로 분리" : ""));
        }

        private static List<PlanCurve> ReadPlan(ExcelProfileSettings s)
        {
            var rows = AlignDraw.ReadRows(s.FromFile, "평면 선형 데이터 (제목 제외: IP명, BC, EC, R, A 또는 ALHA 제원 내보내기 표)");
            if (rows == null) return null;
            var list = PlanCurveData.Parse(rows, t => Station.Parse(t, s.Kind, s.Interval));
            if (list.Count == 0) Acad.Write("\n평면 선형 곡선을 읽지 못했습니다 (IP명, BC, EC, R, A).");
            return list;
        }

        /// <summary>종단 표 평면 선형 칸: 직선은 가운데, 우곡선 위·좌곡선 아래, 완화곡선은 경사. IP·R·A와 BC·EC 측점 문자.</summary>
        private static void DrawPlanRow(Transaction tr, ProfileFrame f, double top, double rowH, double sa, double sb, IList<PlanCurve> curves, double h, ExcelProfileSettings s)
        {
            double mid = top - rowH / 2, amp = rowH * 0.22;
            var pl = PlanCurveData.Polyline(curves, sa, sb);
            Acad.AddPolyline(tr, pl.Select(q => new Point2d(f.X(q.sta), mid + q.lvl * amp)).ToList(), ProfileLayers.Mark);
            foreach (var c in curves)
            {
                if (c.St < sa || c.Ts > sb) continue;
                double xm = f.X(Math.Max(sa, Math.Min(sb, (c.Sc + c.Cs) / 2)));
                string spec = $"{c.Name} R={Acad.Fmt(Math.Abs(c.R), 2)}" + (c.A1 > 0 || c.A2 > 0 ? (Math.Abs(c.A1 - c.A2) < 1e-9 ? $" A={Acad.Fmt(c.A1, 1)}" : $" A1={Acad.Fmt(c.A1, 1)} A2={Acad.Fmt(c.A2, 1)}") : "");
                // 곡선이 올라가면 문자는 아래, 내려가면 위 (가운데 띠 안)
                double ty = mid - Math.Sign(c.R) * h * 0.2;
                AlignDraw.Text(tr, new Point3d(xm, ty, 0), h, spec, ProfileLayers.Text, 0, TextHorizontalMode.TextCenter,
                    c.R > 0 ? TextVerticalMode.TextTop : TextVerticalMode.TextBottom);
                foreach (var (name, st) in new[] { (c.A1 > 0 ? "TS" : "BC", c.Ts), (c.A2 > 0 ? "ST" : "EC", c.St) })
                {
                    if (st < sa - 1e-6 || st > sb + 1e-6) continue;
                    AlignDraw.Text(tr, new Point3d(f.X(st) - h * 0.2, top - rowH + h * 0.3, 0), h * 0.8, $"{name} {s.Sta(st)}", ProfileLayers.Text, Math.PI / 2,
                        TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);
                }
            }
        }
        internal static void SetLinetype(Transaction tr, Entity e, string name)
        {
            var lt = (LinetypeTable)tr.GetObject(Acad.Db.LinetypeTableId, OpenMode.ForRead);
            if (!lt.Has(name))
                try { Acad.Db.LoadLineTypeFile(name, "acad.lin"); } catch (System.Exception) { }
            if (lt.Has(name)) e.Linetype = name;
        }    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.VerticalCurveCommand))]

namespace DaonCad.Civil
{
    public enum CurveMode
    {
        [Label("단일 곡선")] Single,
        [Label("연속 곡선")] Continuous,
    }

    public sealed class VerticalCurveSettings
    {
        private const string Cont = "Mode=Continuous";

        // ── 왼쪽: 실행 방식 / 기본 설정 ─────────────────────
        [Setting("실행 방식", "실행 방식", Order = -10, Radio = true)]
        public CurveMode Mode { get; set; } = CurveMode.Single;

        [Setting("비대칭 종단 곡선 길이 적용", "실행 방식", Order = -10, Tip = "VIP 앞뒤 곡선 길이가 다른 종단 선형 (해외 프로젝트 등)")]
        public bool Asymmetric { get; set; }

        [Setting("H 축척", "기본 설정", Options = ProfileBaseSettings.HScales)]
        public double HScale { get; set; } = 1200;

        [Setting("V 축척", "기본 설정", Options = ProfileBaseSettings.VScales, Tip = "166.6666667 = EL 10m가 도면 60일 때")]
        public double VScale { get; set; } = 200;

        [Setting("곡선 길이 (m)", "기본 설정", EnableIf = "Mode=Single,!Asymmetric", Tip = "연속 곡선은 실행 중에 IP마다 입력")]
        public double CurveLength { get; set; } = 80;

        [Setting("곡선 길이 L1 (VIP 앞)", "기본 설정", EnableIf = "Mode=Single,Asymmetric")]
        public double L1 { get; set; } = 40;

        [Setting("곡선 길이 L2 (VIP 뒤)", "기본 설정", EnableIf = "Mode=Single,Asymmetric")]
        public double L2 { get; set; } = 40;

        [Setting("계산 간격 (m)", "기본 설정", Tip = "종곡선을 몇 m마다 계산해 그릴지")]
        public double CalcInterval { get; set; } = 1;

        [Setting("경사 문자 표시", "기본 설정")]
        public bool ShowGrade { get; set; } = true;

        [Setting("문자 높이", "기본 설정", Pick = PickKind.TextHeight, EnableIf = "ShowGrade")]
        public double TextHeight { get; set; } = 3;

        [Setting("소수 자리", "기본 설정", EnableIf = "ShowGrade")]
        public int GradeDecimals { get; set; } = 3;

        [Setting("표준 레이어 사용", "기본 설정", Tip = "해제하면 색상 번호 이름의 레이어(1, 3, …)로 그린다")]
        public bool StandardLayers { get; set; } = true;

        // ── 오른쪽: 연속 종곡선 설정 ─────────────────────────
        [Setting("표기", "연속 종곡선 설정", Column = 1, Radio = true, EnableIf = Cont)]
        public StationKind Kind { get; set; } = StationKind.Sta;

        [Setting("측점 간격 (m)", "연속 종곡선 설정", Column = 1, EnableIf = Cont, Tip = "세로선, 값 표기 간격 (NO 측점 번호 간격)")]
        public double StationInterval { get; set; } = 20;

        [Setting("시작 측점", "연속 종곡선 설정", Column = 1, EnableIf = Cont, Tip = "지반선 시작점의 측점. 숫자 또는 0+000")]
        public string StartStation { get; set; } = "0";

        [Setting("문자 높이", "연속 종곡선 설정", Column = 1, Pick = PickKind.TextHeight, EnableIf = Cont)]
        public double TableTextHeight { get; set; } = 2.5;

        [Setting("표 소수자리", "연속 종곡선 설정", Column = 1, EnableIf = Cont)]
        public int TableDecimals { get; set; } = 2;

        [Setting("K값 표시", "연속 종곡선 설정", Column = 1, EnableIf = Cont)]
        public bool ShowK { get; set; } = true;

        [Setting("표에 종단선형 표시", "연속 종곡선 설정", Column = 1, EnableIf = Cont)]
        public bool TableAlignment { get; set; } = true;

        [Setting("최하단 높이 지정", "연속 종곡선 설정", Column = 1, EnableIf = Cont)]
        public bool FixDatum { get; set; }

        [Setting("최하단 높이", "연속 종곡선 설정", Column = 1, EnableIf = Cont + ",FixDatum")]
        public double DatumEl { get; set; }

        [Setting("축척 막대 간격 (m)", "연속 종곡선 설정", Column = 1, Options = "1,2,5,10", EnableIf = Cont)]
        public double BarInterval { get; set; } = 1;

        [Setting("축척 막대 폭 (m)", "연속 종곡선 설정", Column = 1, Options = "1,2,3,5", EnableIf = Cont)]
        public double BarWidth { get; set; } = 1;

        // ── 오른쪽: + 측점 ───────────────────────────────────
        [Setting("측점", "+ 측점", Column = 1, EnableIf = Cont)]
        public bool PlusStation { get; set; } = true;

        [Setting("지반고", "+ 측점", Column = 1, EnableIf = Cont)]
        public bool PlusGround { get; set; } = true;

        [Setting("계획고", "+ 측점", Column = 1, EnableIf = Cont)]
        public bool PlusPlan { get; set; } = true;

        [Setting("절성고", "+ 측점", Column = 1, EnableIf = Cont)]
        public bool PlusCutFill { get; set; } = true;

        [Setting("누가 거리", "+ 측점", Column = 1, EnableIf = Cont)]
        public bool PlusCumulative { get; set; }

        [Setting("점간 거리", "+ 측점", Column = 1, EnableIf = Cont)]
        public bool PlusSpan { get; set; }

        public double StartDist() => Station.Parse(StartStation, Kind, StationInterval) ?? 0;

        public string StaText(double d) => Station.Format(d, Kind, StationInterval, 3, prefix: Kind == StationKind.No);

        public (double l1, double l2) SingleLengths() => Asymmetric ? (L1, L2) : (CurveLength / 2, CurveLength / 2);
    }

    /// <summary>
    /// PFV 종단선형 계산 — 창을 띄워 둔 채 여러 기능을 실행한다.
    ///  · 단일 곡선: IP 하나의 종곡선을 그리고, 길이를 바꿔 "지우고 다시" 그릴 수 있다.
    ///  · 연속 곡선: 지반선만으로 검토용 종단면도(표, 세로선, 지반고/계획고/측점/절성고, 연속 종단선형)를 만든다.
    /// </summary>
    public sealed class VerticalCurveCommand
    {
        private const string Code = "PFV";

        // 마지막 단일 곡선 (지우고 다시 그리기용)
        private static Point3d _a, _vip, _b;
        private static readonly List<ObjectId> _lastIds = new List<ObjectId>();

        [CommandMethod("DAONCAD", Code, CommandFlags.Modal)]
        public void Run()
        {
            var s = SettingsStore.Load<VerticalCurveSettings>(Code);
            string info = null;
            try { Loop(s, ref info); }
            finally { ProfileLayers.Standard = true; }
        }

        private static void Loop(VerticalCurveSettings s, ref string info)
        {
            while (true)
            {
                const string single = "Mode=Single", cont = "Mode=Continuous";
                var actions = new List<DialogAction>
                {
                    new DialogAction("SINGLE", "종단선형 계산") { EnableIf = single },
                    new DialogAction("REDO", "지우고 다시") { Enabled = _lastIds.Count > 0, EnableIf = single },
                    new DialogAction("GROUND", "지반고 표기") { EnableIf = cont },
                    new DialogAction("PLAN", "계획고 표기") { EnableIf = cont },
                    new DialogAction("STA", "측점 표기") { EnableIf = cont },
                    new DialogAction("CUM", "누가거리 표기") { EnableIf = cont },
                    new DialogAction("SPAN", "점간거리 표기") { EnableIf = cont },
                    new DialogAction("ALIGN", "연속 종단 선형") { EnableIf = cont },
                    new DialogAction("CUTFILL", "절성고 표기") { EnableIf = cont },
                    new DialogAction("PLUSPT", "+측점 점 지정 계산") { EnableIf = cont },
                    new DialogAction("PLUSLN", "+측점 선 선택 계산") { EnableIf = cont },
                };
                var key = SettingsDialog.Show(Code, "종단선형 계산", "단일 곡선: IP 하나의 종곡선 / 연속 곡선: 지반선으로 검토용 종단면도 작성", s, actions, info);
                if (key == null) break;

                try
                {
                    ProfileLayers.Standard = s.StandardLayers;
                    info = Execute(key, s);
                }
                catch (Autodesk.AutoCAD.Runtime.Exception ex)
                {
                    info = "오류: " + ex.Message;
                    Acad.Write("\n" + info);
                }
            }
        }

        private static string Execute(string key, VerticalCurveSettings s)
        {
            switch (key)
            {
                case "SINGLE": return PickSingle(s);
                case "REDO": return DrawSingle(s);
                case "GROUND": return ValueRow(s, ground: true);
                case "PLAN": return ValueRow(s, ground: false);
                case "STA":
                case "CUM":
                case "SPAN": return LabelRow(s, key);
                case "ALIGN": return ContinuousAlignment(s);
                case "CUTFILL": return CutFillRow(s);
                case "PLUSPT": return PlusStations(s, byLines: false);
                case "PLUSLN": return PlusStations(s, byLines: true);
            }
            return null;
        }

        // ── 단일 곡선 ─────────────────────────────────────────

        private static string PickSingle(VerticalCurveSettings s)
        {
            var a = Acad.GetPoint("시점 쪽 IP 선 위의 아무 점 지정: ");
            if (a == null) return null;
            var vip = Acad.GetPoint("VIP 점 지정: ", a);
            if (vip == null) return null;
            var b = Acad.GetPoint("종점 쪽 IP 선 위의 아무 점 지정: ", vip);
            if (b == null) return null;
            _a = a.Value; _vip = vip.Value; _b = b.Value;
            _lastIds.Clear();
            return DrawSingle(s);
        }

        private static string DrawSingle(VerticalCurveSettings s)
        {
            if (_a.X >= _vip.X || _b.X <= _vip.X)
                return "시점 → VIP → 종점이 왼쪽에서 오른쪽 순서여야 합니다.";

            var (l1, l2) = s.SingleLengths();
            double kx = s.HScale / 1000, ky = s.VScale / 1000;
            var vp = new VerticalProfile(new[]
            {
                new Vip((_a.X - _vip.X) * kx, (_a.Y - _vip.Y) * ky),
                new Vip(0, 0, l1, l2),
                new Vip((_b.X - _vip.X) * kx, (_b.Y - _vip.Y) * ky),
            });
            Point3d ToDwg(double sta, double el) => new Point3d(_vip.X + sta / kx, _vip.Y + el / ky, 0);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in _lastIds)
                    if (!id.IsErased) tr.GetObject(id, OpenMode.ForWrite).Erase();
                _lastIds.Clear();

                ProfileLayers.EnsureAll(tr);
                var pts = vp.Sample(s.CalcInterval)
                    .Where(p => p.sta >= vp.Bvc(1) - 1e-9 && p.sta <= vp.Evc(1) + 1e-9)
                    .Select(p => ToDwg(p.sta, p.el)).Select(p => new Point2d(p.X, p.Y)).ToList();
                if (pts.Count >= 2) _lastIds.Add(Acad.AddPolyline(tr, pts, ProfileLayers.Plan));

                if (s.ShowGrade)
                {
                    var bvc = ToDwg(vp.Bvc(1), vp.Elevation(vp.Bvc(1)));
                    var evc = ToDwg(vp.Evc(1), vp.Elevation(vp.Evc(1)));
                    AddGrade(tr, _a, l1 > 0 ? bvc : _vip, vp.Grade(0), s);
                    AddGrade(tr, l2 > 0 ? evc : _vip, _b, vp.Grade(1), s);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            double g1 = vp.Grade(0) * 100, g2 = vp.Grade(1) * 100;
            var sb = new StringBuilder();
            sb.AppendLine($"g1 = {g1:+0.000;-0.000}%   g2 = {g2:+0.000;-0.000}%   Δg = {Math.Abs(g2 - g1):0.000}%");
            sb.AppendLine($"L = {l1 + l2:0.000}" + (s.Asymmetric ? $"  (L1 = {l1:0.000}, L2 = {l2:0.000})" : ""));
            sb.AppendLine($"K = {FormatK(vp.K(1))}   ({(g2 > g1 ? "오목" : "볼록")} 곡선)");
            sb.Append($"VIP ~ 곡선 수직거리 e = {Math.Abs(vp.MiddleOrdinate(1)):0.000} m");
            Acad.Write("\n" + sb.ToString().Replace(Environment.NewLine, "\n"));
            return sb.ToString();

            void AddGrade(Transaction tr, Point3d p, Point3d q, double g, VerticalCurveSettings st)
            {
                if (p.DistanceTo(q) < 1e-6) return;
                _lastIds.Add(ProfileDraw.GradeText(tr, p, q, ProfileDraw.GradeLabel(g, st.GradeDecimals), st.TextHeight, ProfileLayers.Text));
            }
        }

        private static string FormatK(double k) => double.IsInfinity(k) ? "∞" : k.ToString("0.00");

        // ── 연속 곡선: 값 표기 ───────────────────────────────

        private static ProfileFrame GroundFrame(VerticalCurveSettings s, Curve line) =>
            new ProfileFrame(s.HScale, s.VScale) { OriginX = CurveTools.MinX(line), OriginSta = s.StartDist() };

        private static List<double> StationsOn(VerticalCurveSettings s, ProfileFrame f, Curve line) =>
            CurveTools.IntervalStations(f.Sta(CurveTools.MinX(line)), f.Sta(CurveTools.MaxX(line)), s.StationInterval, includeEnds: true);

        /// <summary>지반고/계획고 표기 (필요하면 종단 표와 세로선도 그린다)</summary>
        private static string ValueRow(VerticalCurveSettings s, bool ground)
        {
            var id = Acad.PickCurve(ground ? "지반선 선택: " : "계획선 선택: ");
            if (id.IsNull) return null;
            var drawTable = Acad.AskYesNo("종단 테이블을 그리겠습니까?", false);
            if (drawTable == null) return null;
            var drawGrid = Acad.AskYesNo("종단 세로선을 그리겠습니까?", false);
            if (drawGrid == null) return null;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var line = (Curve)tr.GetObject(id, OpenMode.ForRead);
                var f = GroundFrame(s, line);
                if (!f.AskElReference()) return null;
                ProfileLayers.EnsureAll(tr);

                var values = new List<(double x, double y, double el)>();
                foreach (var sta in StationsOn(s, f, line))
                {
                    var y = CurveTools.YAtX(line, f.X(sta));
                    if (y.HasValue) values.Add((f.X(sta), y.Value, f.El(y.Value)));
                }
                if (values.Count == 0) return "표기할 측점이 없습니다.";

                double h = s.TableTextHeight;
                double datumEl = s.FixDatum ? s.DatumEl : ProfileDraw.AutoDatum(values.Min(v => v.el), s.BarInterval);
                double datumY = f.Y(datumEl);

                if (drawGrid == true)
                    foreach (var v in values)
                        Acad.AddLine(tr, new Point3d(v.x, v.y, 0), new Point3d(v.x, datumY, 0), ProfileLayers.Grid);

                if (drawTable == true)
                {
                    // 위(종단면 바로 아래)부터: 종단선형 → 절성고 → 계획고 → 지반고 → 측점(맨 아래)
                    var rows = new List<(string, double)>();
                    if (s.TableAlignment) rows.Add(("종단선형", h * 6));
                    rows.Add(("절 성 고", ProfileDraw.RowHeight(7, h)));
                    rows.Add(("계 획 고", ProfileDraw.RowHeight(8, h)));
                    rows.Add(("지 반 고", ProfileDraw.RowHeight(8, h)));
                    rows.Add(("측    점", ProfileDraw.RowHeight(10, h)));
                    double x0 = CurveTools.MinX(line), x1 = CurveTools.MaxX(line), titleW = h * 9;
                    ProfileDraw.Table(tr, x0 - titleW, x0, x1, datumY, rows, h);
                    double topEl = Math.Ceiling(values.Max(v => v.el) / s.BarInterval) * s.BarInterval + s.BarInterval;
                    ProfileDraw.ScaleBar(tr, f, x0 - titleW - h, datumEl, topEl, s.BarInterval, s.BarWidth, h);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);

                Acad.Db.TransactionManager.QueueForGraphicsFlush();
                var row = Acad.GetPoint((ground ? "지반고" : "계획고") + "를 표기할 표 칸의 윗선 지정: ");
                if (row == null) return null;
                using (var tr2 = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var v in values)
                        ProfileDraw.RowText(tr2, v.x, row.Value.Y, Acad.Fmt(v.el, s.TableDecimals), h);
                    global::DaonCad.Core.AnnotationFont.Commit(tr2);
                }
                return $"{(ground ? "지반고" : "계획고")} {values.Count}개 표기 (최하단 EL {Acad.Fmt(datumEl, 2)})";
            }
        }

        /// <summary>측점 / 누가거리 / 점간거리 표기</summary>
        private static string LabelRow(VerticalCurveSettings s, string what)
        {
            var id = Acad.PickCurve("지반선 선택: ");
            if (id.IsNull) return null;
            string name = what == "STA" ? "측점" : what == "CUM" ? "누가거리" : "점간거리";
            var row = Acad.GetPoint(name + "를 표기할 표 칸의 윗선 지정: ");
            if (row == null) return null;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var line = (Curve)tr.GetObject(id, OpenMode.ForRead);
                var f = GroundFrame(s, line);
                var stations = StationsOn(s, f, line);
                double h = s.TableTextHeight, top = row.Value.Y;
                for (int i = 0; i < stations.Count; i++)
                {
                    double sta = stations[i], x = f.X(sta);
                    if (what == "STA") ProfileDraw.RowText(tr, x, top, s.StaText(sta), h);
                    else if (what == "CUM") ProfileDraw.RowText(tr, x, top, Acad.Fmt(sta, s.TableDecimals), h);
                    else if (i > 0)
                        Acad.AddText(tr, new Point3d((x + f.X(stations[i - 1])) / 2, top - h * 1.2, 0), h,
                            Acad.Fmt(sta - stations[i - 1], s.TableDecimals), ProfileLayers.Text, 0,
                            TextHorizontalMode.TextCenter, TextVerticalMode.TextTop);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                return $"{name} {stations.Count}개 표기";
            }
        }

        /// <summary>절성고 표기 (계획고 − 지반고, 성토 +, 절토 −)</summary>
        private static string CutFillRow(VerticalCurveSettings s)
        {
            var gid = Acad.PickCurve("지반선 선택: ");
            if (gid.IsNull) return null;
            var pid = Acad.PickCurve("계획선 선택: ");
            if (pid.IsNull) return null;
            var row = Acad.GetPoint("절성고를 표기할 표 칸의 윗선 지정: ");
            if (row == null) return null;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var g = (Curve)tr.GetObject(gid, OpenMode.ForRead);
                var p = (Curve)tr.GetObject(pid, OpenMode.ForRead);
                var f = GroundFrame(s, g);
                int n = 0;
                foreach (var sta in StationsOn(s, f, g))
                {
                    double x = f.X(sta);
                    var yg = CurveTools.YAtX(g, x);
                    var yp = CurveTools.YAtX(p, x);
                    if (yg == null || yp == null) continue;
                    ProfileDraw.RowText(tr, x, row.Value.Y, ProfileDraw.CutFillLabel(f.RealDy(yp.Value), f.RealDy(yg.Value), s.TableDecimals), s.TableTextHeight);
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                return $"절성고 {n}개 표기 (성토 +, 절토 −)";
            }
        }

        // ── 연속 곡선: 종단 선형 ─────────────────────────────

        private static string ContinuousAlignment(VerticalCurveSettings s)
        {
            var p0 = Acad.GetPoint("종단 세로선의 최하단 점 지정: ");
            if (p0 == null) return null;
            var el0 = Acad.GetDouble("지정한 점의 EL 값 입력: ");
            if (el0 == null) return null;
            var row = Acad.GetPoint("종단 선형을 표기할 표 칸의 윗선 지정 (없으면 엔터): ");

            var ips = new List<(Point3d p, double l1, double l2)>();
            Point3d? last = null;
            while (true)
            {
                var ip = Acad.GetPoint(ips.Count == 0 ? "첫 번째 IP 선택: " : "다음 IP 선택 (끝내려면 엔터): ", last);
                if (ip == null) break;
                double l1 = 0, l2 = 0;
                if (ips.Count > 0)
                {
                    var txt = Acad.GetString($"종단 곡선 길이 입력{(s.Asymmetric ? " (L1,L2)" : "")} <0>: ");
                    if (txt == null) break;
                    if (txt.Trim().Length > 0 && !VerticalProfile.TryParseLength(txt, s.Asymmetric, out l1, out l2))
                    {
                        Acad.Write("\n숫자로 입력하세요. 이 IP는 곡선 길이 0으로 처리합니다.");
                        l1 = l2 = 0;
                    }
                }
                ips.Add((ip.Value, l1, l2));
                last = ip;
            }
            if (ips.Count < 2) return "IP를 두 개 이상 선택해야 합니다.";
            if (ips.Zip(ips.Skip(1), (a, b) => b.p.X <= a.p.X).Any(x => x))
                return "IP는 왼쪽에서 오른쪽 순서로 선택해야 합니다.";

            var f = new ProfileFrame(s.HScale, s.VScale) { OriginX = ips[0].p.X, OriginSta = s.StartDist(), RefY = p0.Value.Y, RefEl = el0.Value };
            var vp = new VerticalProfile(ips.Select(i => new Vip(f.Sta(i.p.X), f.El(i.p.Y), i.l1, i.l2)));

            var warn = new StringBuilder();
            for (int k = 0; k < vp.Vips.Count - 1; k++)
                if (vp.Evc(k) > vp.Bvc(k + 1) + 1e-6)
                    warn.AppendLine($"{(k == 0 ? "BP" : "VIP" + k)}와 VIP{k + 1} 사이 직선보다 종곡선이 깁니다 (곡선 겹침).");

            double h = s.TextHeight;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                ProfileLayers.EnsureAll(tr);
                var pts = vp.Sample(s.CalcInterval).Select(p => new Point2d(f.X(p.sta), f.Y(p.el))).ToList();
                Acad.AddPolyline(tr, pts, ProfileLayers.Plan);

                for (int i = 0; i < vp.Vips.Count - 1; i++)
                {
                    double from = i == 0 ? vp.StartSta : vp.Evc(i), to = i + 1 == vp.Vips.Count - 1 ? vp.EndSta : vp.Bvc(i + 1);
                    if (s.ShowGrade && to - from > 1e-6)
                        ProfileDraw.GradeText(tr, new Point3d(f.X(from), f.Y(vp.Elevation(from)), 0), new Point3d(f.X(to), f.Y(vp.Elevation(to)), 0),
                            ProfileDraw.GradeLabel(vp.Grade(i), s.GradeDecimals), h, ProfileLayers.Text);
                }

                for (int k = 1; k < vp.Vips.Count - 1; k++)
                {
                    var v = vp.Vips[k];
                    if (!s.ShowK || v.Length <= 0) continue;
                    Acad.AddText(tr, new Point3d(f.X(v.Sta), f.Y(v.El) + h * 2, 0), h, $"L={Acad.Fmt(v.Length, 3)}  K={FormatK(vp.K(k))}",
                        ProfileLayers.Text, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                }

                if (row != null && s.TableAlignment)
                {
                    double top = row.Value.Y, th = s.TableTextHeight;
                    for (int i = 0; i < vp.Vips.Count - 1; i++)
                    {
                        var a = vp.Vips[i];
                        var b = vp.Vips[i + 1];
                        Acad.AddText(tr, new Point3d((f.X(a.Sta) + f.X(b.Sta)) / 2, top - th * 1.2, 0), th,
                            $"{ProfileDraw.GradeLabel(vp.Grade(i), s.GradeDecimals)}  L={Acad.Fmt(b.Sta - a.Sta, 3)}",
                            ProfileLayers.Text, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop);
                    }
                    foreach (var v in vp.Vips)
                    {
                        double x = f.X(v.Sta);
                        Acad.Add(tr, new Circle(new Point3d(x, top - th * 1.2, 0), Vector3d.ZAxis, th * 0.9), ProfileLayers.Text);
                        ProfileDraw.RowText(tr, x - th * 0.7, top - th * 2.4, s.StaText(v.Sta), th);
                        ProfileDraw.RowText(tr, x + th * 0.7, top - th * 2.4, "EL=" + Acad.Fmt(v.El, 3), th);
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            var sb = new StringBuilder();
            for (int k = 0; k < vp.Vips.Count; k++)
            {
                var v = vp.Vips[k];
                sb.Append($"{(k == 0 ? "BP " : k == vp.Vips.Count - 1 ? "EP " : "VIP" + k)} {s.StaText(v.Sta)}  EL={Acad.Fmt(v.El, 3)}");
                if (v.Length > 0) sb.Append($"  L={Acad.Fmt(v.Length, 3)}  K={FormatK(vp.K(k))}");
                sb.AppendLine();
            }
            sb.Append(warn);
            Acad.Write("\n" + sb.ToString().Replace(Environment.NewLine, "\n"));
            return sb.ToString().TrimEnd();
        }

        // ── 연속 곡선: + 측점 ────────────────────────────────

        private static string PlusStations(VerticalCurveSettings s, bool byLines)
        {
            bool anyStation = s.PlusStation || s.PlusCumulative || s.PlusSpan;
            bool needGround = anyStation || s.PlusGround || s.PlusCutFill;
            bool needPlan = s.PlusPlan || s.PlusCutFill;
            if (!(anyStation || s.PlusGround || s.PlusPlan || s.PlusCutFill)) return "+ 측점 표기 항목을 하나 이상 체크하세요.";

            ObjectId gid = ObjectId.Null, pid = ObjectId.Null;
            if (needGround && (gid = Acad.PickCurve("지반선 선택: ")).IsNull) return null;
            if (needPlan && (pid = Acad.PickCurve("계획선 선택: ")).IsNull) return null;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var g = gid.IsNull ? null : (Curve)tr.GetObject(gid, OpenMode.ForRead);
                var p = pid.IsNull ? null : (Curve)tr.GetObject(pid, OpenMode.ForRead);
                var f = GroundFrame(s, g ?? p);
                if ((s.PlusGround || s.PlusPlan) && !f.AskElReference()) return null;

                var xs = new List<double>();
                if (!byLines)
                {
                    while (true)
                    {
                        var pt = Acad.GetPoint("+ 체인 점 지정 (끝내려면 엔터): ");
                        if (pt == null) break;
                        xs.Add(pt.Value.X);
                    }
                }
                else
                {
                    var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n+ 체인 세로선 선택: " },
                        new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE") }));
                    if (sel.Status == PromptStatus.OK)
                        foreach (var sid in sel.Value.GetObjectIds())
                        {
                            var c = (Curve)tr.GetObject(sid, OpenMode.ForRead);
                            xs.Add((c.StartPoint.X + c.EndPoint.X) / 2);
                        }
                }
                if (xs.Count == 0) return null;
                xs.Sort();

                double h = s.TableTextHeight;
                void WriteRow(string label, Func<double, string> text)
                {
                    var row = Acad.GetPoint(label + "를 표기할 위치(표 칸의 윗선) 지정: ");
                    if (row == null) return;
                    foreach (var x in xs)
                    {
                        var t = text(x);
                        if (t != null) ProfileDraw.RowText(tr, x, row.Value.Y, t, h);
                    }
                    Acad.Db.TransactionManager.QueueForGraphicsFlush();
                }
                string ElOn(Curve c, double x) { var y = c == null ? null : CurveTools.YAtX(c, x); return y.HasValue ? Acad.Fmt(f.El(y.Value), s.TableDecimals) : null; }

                if (s.PlusStation) WriteRow("측점", x => s.StaText(f.Sta(x)));
                if (s.PlusCumulative) WriteRow("누가 거리", x => Acad.Fmt(f.Sta(x), s.TableDecimals));
                if (s.PlusSpan)
                {
                    // 점간 거리: 바로 앞 측점(정체인 또는 앞 + 측점)까지 거리, 두 점 가운데에 가로로
                    var row = Acad.GetPoint("점간 거리를 표기할 위치(표 칸의 윗선) 지정: ");
                    if (row != null)
                    {
                        double prevX = double.NaN;
                        foreach (var x in xs)
                        {
                            double sta = f.Sta(x);
                            double chain = Math.Floor(sta / s.StationInterval + 1e-9) * s.StationInterval;
                            double from = double.IsNaN(prevX) ? chain : Math.Max(chain, f.Sta(prevX));
                            if (sta - from > 1e-6)
                                Acad.AddText(tr, new Point3d((f.X(from) + x) / 2, row.Value.Y - h * 1.2, 0), h,
                                    Acad.Fmt(sta - from, s.TableDecimals), ProfileLayers.Text, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop);
                            prevX = x;
                        }
                    }
                }
                if (s.PlusGround) WriteRow("지반고", x => ElOn(g, x));
                if (s.PlusPlan) WriteRow("계획고", x => ElOn(p, x));
                if (s.PlusCutFill) WriteRow("절성고", x =>
                {
                    var yg = CurveTools.YAtX(g, x);
                    var yp = CurveTools.YAtX(p, x);
                    return yg.HasValue && yp.HasValue ? ProfileDraw.CutFillLabel(f.RealDy(yp.Value), f.RealDy(yg.Value), s.TableDecimals) : null;
                });
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                return $"+ 측점 {xs.Count}개 표기";
            }
        }
    }
}

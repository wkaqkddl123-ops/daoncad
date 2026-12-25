using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Section;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Alignment.AlignDrawCommands))]

namespace DaonCad.Civil.Alignment
{
    public static class AlignLayers
    {
        public static string Suffix { get; set; } = "";
        private static string N(string s) => s + Suffix;
        public static string Center => N("DC-선형-중심선");
        public static string Sta => N("DC-선형-측점");
        public static string Ip => N("DC-선형-IP");
        public static string Spec => N("DC-선형-제원");
        public static string Table => N("DC-선형-표");

        public static void Ensure(Transaction tr)
        {
            Acad.EnsureLayer(tr, Center, 1);
            Acad.EnsureLayer(tr, Sta, 7);
            Acad.EnsureLayer(tr, Ip, 3);
            Acad.EnsureLayer(tr, Spec, 2);
            Acad.EnsureLayer(tr, Table, 7);
        }
    }

    public enum ClothoidMode
    {
        [Label("단위 선형 (IP에 R·A1·A2)")] Unit,
        [Label("단위 클로소이드 (R·A)")] Single,
        [Label("A값 찾기: 기본형 (직선 + 원)")] FindBasic,
        [Label("A값 찾기: 1:N:1 기본형")] Ratio,
        [Label("A값 찾기: 난형 (작은 원 ⊂ 큰 원)")] Egg,
        [Label("A값 찾기: S형 (반대 방향 두 원)")] SShape,
        [Label("A값 찾기: 이중 난형 (같은 방향 두 원)")] CShape,
    }

    public enum TwoAMode
    {
        [Label("A값 같음")] Equal,
        [Label("A값 다름: L값 같음")] LEqual,
        [Label("A값 직접 입력")] Direct,
    }

    public sealed class ClothoidSettings
    {
        [Setting("그리기 방식", "실행 방식", Radio = true)]
        public ClothoidMode Mode { get; set; } = ClothoidMode.Unit;

        [Setting("원곡선 반지름 R", "제원", EnableIf = "Mode=Unit|Single|Ratio")]
        public double R { get; set; } = 150;

        [Setting("A1 (0 = 없음)", "제원", EnableIf = "Mode=Unit", Tip = "A1·A2 모두 0이면 원곡선")]
        public double A1 { get; set; } = 80;

        [Setting("A2 (0 = 없음)", "제원", EnableIf = "Mode=Unit")]
        public double A2 { get; set; } = 80;

        [Setting("A", "제원", EnableIf = "Mode=Single")]
        public double A { get; set; } = 80;

        [Setting("원곡선 길이 비율 N", "제원", EnableIf = "Mode=Ratio", Tip = "2 → 완화곡선:원곡선:완화곡선 = 1:2:1")]
        public double N { get; set; } = 1;

        [Setting("A값 정수 맞춤 단위 (0 = 안 함)", "A값 찾기", Column = 1, Options = "0,1,5,10", EnableIf = "Mode=FindBasic|Egg|SShape|CShape",
            Tip = "맞추면 원을 직선에서 멀리/가까이 옮긴다")]
        public double RoundStep { get; set; }

        [Setting("A값 방식", "두 원 (S형·이중 난형)", Column = 1, Radio = true, EnableIf = "Mode=SShape|CShape")]
        public TwoAMode AMode { get; set; } = TwoAMode.Equal;

        [Setting("A1 직접 입력", "두 원 (S형·이중 난형)", Column = 1, EnableIf = "Mode=SShape|CShape")]
        public double DirectA1 { get; set; } = 100;

        [Setting("A2 직접 입력", "두 원 (S형·이중 난형)", Column = 1, EnableIf = "Mode=SShape|CShape")]
        public double DirectA2 { get; set; } = 100;

        [Setting("두 원 위치 고정 (S형 직접 입력)", "두 원 (S형·이중 난형)", Column = 1, EnableIf = "Mode=SShape", Tip = "원을 옮기지 않고 두 클로소이드 사이에 짧은 직선")]
        public bool FixCircles { get; set; }

        [Setting("이동 객체: 큰 원 (해제 = 작은 원)", "두 원 (S형·이중 난형)", Column = 1, EnableIf = "Mode=Egg|SShape|CShape", Tip = "정수 맞춤·직접 입력 때 옮길 원")]
        public bool MoveBig { get; set; }

        [Setting("선형 제원 쓰기", "그리기", Column = 1, Tip = "A, R 등 제원을 선형에 표기")]
        public bool WriteSpecs { get; set; } = true;

        [Setting("선형 계산 간격 (m)", "그리기", Column = 1)]
        public double Step { get; set; } = 1;

        [Setting("레이어", "그리기", Column = 1, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-선형-중심선";
    }

    public enum IpSource
    {
        [Label("IP 폴리선 선택")] Polyline,
        [Label("BP·IP·EP 점 지정")] Points,
        [Label("CSV·엑셀 (이름, X, Y, R, A1, A2)")] Table,
    }

    public sealed class HzAlignSettings : StaFormatSettings
    {
        [Setting("IP 입력", "제원 입력", Order = -10, Radio = true)]
        public IpSource Source { get; set; } = IpSource.Polyline;

        [Setting("CSV 파일로 (엑셀 대신)", "제원 입력", Order = -10, EnableIf = "Source=Table")]
        public bool FromFile { get; set; }

        [Setting("엑셀 시트 선택", "제원 입력")]
        public bool ChooseSheet { get; set; }

        [Setting("IP 좌표 원래 정밀도 유지", "제원 입력", Order = -10)]
        public bool FullPrecision { get; set; } = true;

        [Setting("IP 좌표 소수 자리", "제원 입력", Order = -10)]
        public int CoordDigits { get; set; } = 6;

        [Setting("IP 표 형식", "IP", Column = 1)]
        public IpTableFormat TableFormat { get; set; } = IpTableFormat.Standard;

        [Setting("제원 문자 높이 (0=측점 높이)", "IP", Column = 1)]
        public double SpecHeight { get; set; }

        [Setting("제원 문자 폭 비율", "IP", Column = 1)]
        public double SpecWidth { get; set; } = 1;

        [Setting("R 문자 높이 (0=제원 높이)", "IP", Column = 1)]
        public double RadiusHeight { get; set; }

        [Setting("R 소수 자리", "IP", Column = 1)]
        public int RadiusDigits { get; set; } = 3;

        [Setting("레이어 꼬리말", "제원 입력", Order = -10, Tip = "선형 여러 개를 레이어로 나눌 때 (예: -A)")]
        public string LayerSuffix { get; set; } = "";

        [Setting("선형 계산 간격 (m)", "측점", Tip = "클로소이드를 몇 m마다 꺾어 그릴지 (1m 정도)")]
        public double Step { get; set; } = 1;

        [Setting("측점 간격 (m)", "측점", Tip = "측점 선 간격 (NO 측점이면 NO 간격과 같게)")]
        public double Interval { get; set; } = 20;

        [Setting("종점 소수 자리", "측점")]
        public int EndDecimals { get; set; } = 3;

        [Setting("중심선", "도면 표기", Column = 1)]
        public bool DrawCenter { get; set; } = true;

        [Setting("측점", "도면 표기", Column = 1)]
        public bool DrawStations { get; set; } = true;

        [Setting("IP 선", "도면 표기", Column = 1)]
        public bool DrawIpLine { get; set; } = true;

        [Setting("IP 원·이름", "도면 표기", Column = 1)]
        public bool DrawIpMark { get; set; } = true;

        [Setting("BC·EC 제원", "도면 표기", Column = 1)]
        public bool DrawSpecs { get; set; } = true;

        [Setting("IP 제원 표", "도면 표기", Column = 1)]
        public bool DrawTable { get; set; }

        [Setting("측점 원 표기 간격", "측점 표기", Column = 1)]
        public double CircleInterval { get; set; } = 100;

        [Setting("측점 문자 표기 간격", "측점 표기", Column = 1)]
        public double TextInterval { get; set; } = 100;

        [Setting("선형과 문자 간격", "측점 표기", Column = 1)]
        public double Gap { get; set; } = 3;

        [Setting("측점 선 길이", "측점 표기", Column = 1)]
        public double TickLength { get; set; } = 2;

        [Setting("측점 원 반지름", "측점 표기", Column = 1)]
        public double CircleRadius { get; set; } = 0.75;

        [Setting("문자 높이", "측점 표기", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2;

        [Setting("문자 글꼴 (문자 스타일)", "측점 표기", Column = 1, Pick = PickKind.TextStyle)]
        public string TextStyle { get; set; } = "";

        [Setting("IP 작은 원 반지름", "IP", Column = 1)]
        public double IpSmall { get; set; } = 1;

        [Setting("IP 큰 원 반지름", "IP", Column = 1)]
        public double IpBig { get; set; } = 2.5;

        [Setting("IP 큰 원 선 두께", "IP", Column = 1)]
        public double IpWidth { get; set; } = 0.3;

        [Setting("제원 중심에서 거리", "IP", Column = 1)]
        public double SpecGap { get; set; } = 3;

        [Setting("제원 소수 자리", "IP", Column = 1)]
        public int SpecDecimals { get; set; } = 3;
    }

    public enum IpTableFormat
    {
        [Label("표준 (건설사업정보화 CALS)")] Standard,
        [Label("항목별 행 형식 (IP가 열)")] Rp,
    }

    public enum TangentMode
    {
        [Label("접선 그리기")] Tangent,
        [Label("수직선 그리기")] Perpendicular,
        [Label("접하는 원 그리기")] Circle,
    }

    public sealed class TangentSettings
    {
        [Setting("그리기", "설정", Radio = true)]
        public TangentMode Mode { get; set; } = TangentMode.Tangent;

        [Setting("레이어 (비우면 현재 레이어)", "설정", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "";

        [Setting("지정한 점에서 객체 끊기", "설정")]
        public bool Break { get; set; }

        public double LastLength { get; set; } = 10;
        public double LastRadius { get; set; } = 10;
    }

    /// <summary>
    /// 선형 그리기: ALCLO 클로소이드, ALHA 평면 선형, ALIP 원곡선 선형 IP, ALTAN 접선·수직선·접원, ALRAD 원곡선 반지름 찾기
    /// </summary>
    public sealed class AlignDrawCommands
    {
        private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;
        private static (double, double) P(Point3d p) => (p.X, p.Y);
        private static string D(double rad) => (rad * 180 / Math.PI).ToString("0.0000", Ci) + "°";

        // ── ALCLO ────────────────────────────────────────────

        [CommandMethod("DAONCAD", "ALCLO", CommandFlags.Modal)]
        public void Clothoid()
        {
            const string code = "ALCLO";
            var s = SettingsStore.Load<ClothoidSettings>(code);
            if (SettingsDialog.Show(code, "클로소이드 그리기",
                "IP에 R·A1·A2로 선형을 그리거나, 직선과 원 사이 클로소이드 A 값을 찾습니다. 그린 뒤 R(다시 그리기)로 제원만 바꿔 다시 그릴 수 있습니다.", s,
                new[] { new DialogAction("go", "그리기") }) == null) return;

            switch (s.Mode)
            {
                case ClothoidMode.Unit:
                case ClothoidMode.Ratio: UnitCurve(s, code); break;
                case ClothoidMode.Single: SingleClothoid(s); break;
                case ClothoidMode.FindBasic: FindBasic(s); break;
                case ClothoidMode.Egg: TwoCircles(s, 0); break;
                case ClothoidMode.SShape: TwoCircles(s, 1); break;
                case ClothoidMode.CShape: TwoCircles(s, 2); break;
            }
        }

        private static void UnitCurve(ClothoidSettings s, string code)
        {
            var a = Acad.GetPoint("시작 점 지정 (시점 쪽 IP선 위 아무 점): ");
            if (a == null) return;
            var ip = Acad.GetPoint("IP 점 지정: ", a);
            if (ip == null) return;
            var b = Acad.GetPoint("끝 점 지정 (종점 쪽 IP선 위 아무 점): ", ip);
            if (b == null) return;
            ObjectId last = ObjectId.Null;
            while (true)
            {
                double a1 = s.A1, a2 = s.A2;
                if (s.Mode == ClothoidMode.Ratio)
                {
                    var probe = AlignMath.Curve(P(a.Value), new IpSpec(ip.Value.X, ip.Value.Y, s.R), P(b.Value));
                    a1 = a2 = AlignMath.AForRatio(probe.I, s.R, s.N);
                }
                IpCurve c;
                try { c = AlignMath.Curve(P(a.Value), new IpSpec(ip.Value.X, ip.Value.Y, s.R, a1, a2), P(b.Value), s.Step); }
                catch (ArgumentException ex) { Acad.Write("\n" + ex.Message); return; }
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    if (!last.IsNull) tr.GetObject(last, OpenMode.ForWrite).Erase();
                    Acad.EnsureLayer(tr, s.Layer, 1);
                    last = AlignDraw.Poly(tr, c.Points, s.Layer);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                double sum = c.Length;
                Acad.Write($"\n교각 I={D(c.I)}, A1={a1:0.###} (L={c.L1:0.000}), R={s.R:0.###} (L={c.Lc:0.000}), A2={a2:0.###} (L={c.L2:0.000})" +
                           (sum > 0 ? $", 비율 {c.L1 / sum * 100:0.0}:{c.Lc / sum * 100:0.0}:{c.L2 / sum * 100:0.0}%" : "") + $", T1={c.T1:0.000}, T2={c.T2:0.000}");
                var k = Acad.AskKeyword("[다시 그리기(R)] <끝>: ", new[] { "R" }, null);
                if (k != "R") break;
                var r = Acad.GetDouble($"R <{s.R}>: ", s.R, false); if (r == null) break; s.R = r.Value;
                if (s.Mode == ClothoidMode.Ratio)
                {
                    var n = Acad.GetDouble($"원곡선 비율 N <{s.N}>: ", s.N, false); if (n == null) break; s.N = n.Value;
                }
                else
                {
                    var v1 = Acad.GetDouble($"A1 <{s.A1}>: ", s.A1, false); if (v1 == null) break; s.A1 = v1.Value;
                    var v2 = Acad.GetDouble($"A2 <{s.A2}>: ", s.A2, false); if (v2 == null) break; s.A2 = v2.Value;
                }
                SettingsStore.Save(code, s);
            }
        }

        private static void SingleClothoid(ClothoidSettings s)
        {
            var bt = Acad.GetPoint("BTC (클로소이드 시작) 점 지정: ");
            if (bt == null) return;
            var dirPt = Acad.GetPoint("접선 방향 점 지정 (IP 쪽): ", bt);
            if (dirPt == null) return;
            var sidePt = Acad.GetPoint("곡선이 휘는 쪽 점 지정: ", bt);
            if (sidePt == null) return;
            var u = (dirPt.Value - bt.Value); u = new Vector3d(u.X, u.Y, 0).GetNormal();
            var w = sidePt.Value - bt.Value;
            int side = u.X * w.Y - u.Y * w.X >= 0 ? 1 : -1;
            var n = u.RotateBy(Math.PI / 2 * side, Vector3d.ZAxis);
            double l = s.A * s.A / s.R;
            int k = Math.Max(2, (int)Math.Ceiling(l / Math.Max(0.01, s.Step)));
            var pts = Enumerable.Range(0, k + 1).Select(j => AlignMath.Clothoid(s.A, l * j / k))
                .Select(q => bt.Value + u * q.x + n * q.y).Select(p => new AVertex(p.X, p.Y)).ToList();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 1);
                AlignDraw.Poly(tr, pts, s.Layer);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n클로소이드 A={s.A}, R={s.R}, L={l:0.000}m, 접선각 τ={D(l / (2 * s.R))}");
        }

        private static void FindBasic(ClothoidSettings s)
        {
            var lr = Acad.Ed.GetEntity(new PromptEntityOptions("\n직선 선택 (들어오는 쪽을 선택): "));
            if (lr.Status != PromptStatus.OK) return;
            var co = new PromptEntityOptions("\n원(원곡선) 선택: ");
            co.SetRejectMessage("\n원이나 호를 선택하세요.");
            co.AddAllowedClass(typeof(Circle), true);
            co.AddAllowedClass(typeof(Arc), true);
            var cr = Acad.Ed.GetEntity(co);
            if (cr.Status != PromptStatus.OK) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var line = tr.GetObject(lr.ObjectId, OpenMode.ForRead) as Curve;
                if (line == null) { Acad.Write("\n직선을 선택하세요."); return; }
                var circ = tr.GetObject(cr.ObjectId, OpenMode.ForRead) as Curve;
                Point3d center = circ is Circle ci ? ci.Center : ((Arc)circ).Center;
                double r = circ is Circle ci2 ? ci2.Radius : ((Arc)circ).Radius;
                center = Align.Flat(center);
                var foot = Align.Flat(line.GetClosestPointTo(center, Vector3d.ZAxis, true));
                var pick = Align.Flat(line.GetClosestPointTo(lr.PickedPoint.TransformBy(Acad.Ed.CurrentUserCoordinateSystem), Vector3d.ZAxis, true));
                var uvec = foot - pick;
                if (uvec.Length < 1e-9) uvec = line.GetFirstDerivative(line.GetParameterAtPoint(line.GetClosestPointTo(foot, false)));
                var u = new Vector3d(uvec.X, uvec.Y, 0).GetNormal();
                double dist = (center - foot).Length;
                var a = AlignMath.FindA(r, dist);
                if (a == null) { Acad.Write($"\n원이 직선에 닿거나 너무 멀어 A 값을 찾지 못했습니다 (원 중심~직선 {dist:0.000}, R={r:0.###})."); return; }
                double av = a.Value;
                Acad.Write($"\n찾은 A = {av:0.0000} (R={r:0.###}, 이정량 ΔR={dist - r:0.0000})");
                if (s.RoundStep > 0)
                {
                    double ar = AlignMath.RoundTo(av, s.RoundStep);
                    double nd = r + AlignMath.Shift(ar, r).dR;
                    var nvec = (center - foot).GetNormal();
                    var moved = foot + nvec * nd;
                    var ent = (Entity)tr.GetObject(cr.ObjectId, OpenMode.ForWrite);
                    ent.TransformBy(Matrix3d.Displacement(moved - center));
                    Acad.Write($"\nA를 {ar:0.###}로 맞춰 원을 {(nd - dist):+0.0000;-0.0000}m 옮겼습니다.");
                    center = moved; av = ar; dist = nd;
                }
                var nside = (center - foot).GetNormal();
                double l = av * av / r;
                var (_, xm) = AlignMath.Shift(av, r);
                var ts = foot - u * xm;
                int k = Math.Max(2, (int)Math.Ceiling(l / Math.Max(0.01, s.Step)));
                var pts = Enumerable.Range(0, k + 1).Select(j => AlignMath.Clothoid(av, l * j / k))
                    .Select(q => ts + u * q.x + nside * q.y).Select(p => new AVertex(p.X, p.Y)).ToList();
                Acad.EnsureLayer(tr, s.Layer, 1);
                AlignDraw.Poly(tr, pts, s.Layer);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n클로소이드 A={av:0.####}, L={l:0.000}m 그림 (TS=({ts.X:0.000},{ts.Y:0.000}))");
            }
        }

        private static (ObjectId id, Point3d c, double r, Point3d pick)? PickCircle(string msg)
        {
            var o = new PromptEntityOptions("\n" + msg);
            o.SetRejectMessage("\n원이나 호를 선택하세요.");
            o.AddAllowedClass(typeof(Circle), true);
            o.AddAllowedClass(typeof(Arc), true);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status != PromptStatus.OK) return null;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var e = tr.GetObject(r.ObjectId, OpenMode.ForRead);
                var pick = Align.Flat(r.PickedPoint.TransformBy(Acad.Ed.CurrentUserCoordinateSystem));
                return e is Circle c ? (r.ObjectId, Align.Flat(c.Center), c.Radius, pick) : (r.ObjectId, Align.Flat(((Arc)e).Center), ((Arc)e).Radius, pick);
            }
        }

        /// <summary>난형·S형·이중 난형: 두 원 선택 → A 찾기(같음/L 같음/직접) → 정수 맞춤·이동 → 선택 방향대로 그리기</summary>
        private static void TwoCircles(ClothoidSettings s, int kind)
        {
            string[] names = { "난형", "S형", "이중 난형" };
            var p1 = PickCircle(kind == 0 ? "작은 원 선택 (선형 시작 쪽을 선택): " : "첫 번째 원 선택 (선형 시작 쪽을 선택): ");
            if (p1 == null) return;
            var p2 = PickCircle(kind == 0 ? "큰 원 선택: " : "두 번째 원 선택: ");
            if (p2 == null) return;
            double r1 = p1.Value.r, r2 = p2.Value.r;
            var w1 = p1.Value.c; var w2 = p2.Value.c;
            double d = (w2 - w1).Length;
            bool sameA = kind == 0 || s.AMode != TwoAMode.LEqual;
            double a1, a2, gap = 0;
            if (kind != 0 && s.AMode == TwoAMode.Direct)
            {
                var hint = AlignMath.SolveTwoCircleA(kind, r1, r2, d, true);
                if (hint != null) Acad.Write($"\n두 원에 맞는 A (같음) ≈ {hint.Value:0.###}");
                a1 = s.DirectA1; a2 = s.DirectA2;
                if (kind == 1 && s.FixCircles)
                {
                    var g = AlignMath.SolveGap(kind, r1, r2, a1, a2, d);
                    if (g == null) { Acad.Write("\n두 원 위치를 고정한 채로는 이 A값으로 연결할 수 없습니다 (A를 줄이세요)."); return; }
                    gap = g.Value;
                }
            }
            else
            {
                var a = AlignMath.SolveTwoCircleA(kind, r1, r2, d, sameA);
                if (a == null) { Acad.Write($"\n{names[kind]} A값을 찾지 못했습니다 (두 원 배치를 확인하세요: 중심 거리 {d:0.000}, R1={r1:0.###}, R2={r2:0.###})."); return; }
                a1 = a.Value; a2 = sameA ? a1 : a1 * Math.Sqrt(r2 / r1);
                Acad.Write($"\n찾은 A1 = {a1:0.0000}" + (kind == 0 ? "" : $", A2 = {a2:0.0000}"));
                if (s.RoundStep > 0)
                {
                    a1 = AlignMath.RoundTo(a1, s.RoundStep);
                    a2 = sameA ? a1 : AlignMath.RoundTo(a2, s.RoundStep);
                }
            }
            var cl = AlignMath.TwoCircle(kind, r1, r2, a1, a2, gap, s.Step);
            double dl = cl.CenterDistance;
            // 원 이동 (정수 맞춤·직접 입력): 고정 원 중심에서 중심선 방향으로 dl
            bool move = Math.Abs(dl - d) > 1e-6;
            bool moveSecond = s.MoveBig ? r2 >= r1 : r2 < r1;
            if (move)
            {
                var u = (w2 - w1).GetNormal();
                if (moveSecond) w2 = w1 + u * dl; else w1 = w2 - u * dl;
            }
            // 국부 → 도면: 거울 두 경우 중 첫 원 선택 점에 시작이 가까운 쪽 (선택 방향대로)
            Point3d best0 = Point3d.Origin; Matrix3d bestM = Matrix3d.Identity; double bestD = double.MaxValue;
            foreach (int mir in new[] { 1, -1 })
            {
                var c1 = new Point3d(cl.C1.x, mir * cl.C1.y, 0); var c2 = new Point3d(cl.C2.x, mir * cl.C2.y, 0);
                double rot = Math.Atan2(w2.Y - w1.Y, w2.X - w1.X) - Math.Atan2(c2.Y - c1.Y, c2.X - c1.X);
                var M = Matrix3d.Displacement(w1 - Point3d.Origin) * Matrix3d.Rotation(rot, Vector3d.ZAxis, Point3d.Origin)
                        * Matrix3d.Displacement(Point3d.Origin - c1) * Matrix3d.Scaling(1, Point3d.Origin);
                Point3d T((double x, double y) q) => new Point3d(q.x, mir * q.y, 0).TransformBy(M);
                double sc = (T(cl.Points[0]) - p1.Value.pick).Length + (T(cl.Points[cl.Points.Count - 1]) - p2.Value.pick).Length;
                if (sc < bestD) { bestD = sc; bestM = M; best0 = new Point3d(mir, 0, 0); }
            }
            int m = (int)best0.X;
            Point3d W((double x, double y) q) => new Point3d(q.x, m * q.y, 0).TransformBy(bestM);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (move)
                {
                    var hit = moveSecond ? p2.Value : p1.Value;
                    var target = moveSecond ? w2 : w1;
                    ((Entity)tr.GetObject(hit.id, OpenMode.ForWrite)).TransformBy(Matrix3d.Displacement(target - hit.c));
                    Acad.Write($"\n{(moveSecond ? "두 번째" : "첫 번째")} 원을 {(dl - d):+0.0000;-0.0000}m 옮겼습니다.");
                }
                Acad.EnsureLayer(tr, s.Layer, 1);
                AlignDraw.Poly(tr, cl.Points.Select(q => { var p = W(q); return new AVertex(p.X, p.Y); }).ToList(), s.Layer);
                if (kind != 0)
                {
                    Acad.EnsureLayer(tr, AlignLayers.Ip, 2);
                    var ipl = new[] { cl.Points[0], cl.Ip1, cl.Ip2, cl.Points[cl.Points.Count - 1] }.Select(q => { var p = W(q); return new AVertex(p.X, p.Y); }).ToList();
                    var pid = AlignDraw.Poly(tr, ipl, AlignLayers.Ip);
                    ((Entity)tr.GetObject(pid, OpenMode.ForWrite)).ColorIndex = 2; // 노란색 IP선
                }
                if (s.WriteSpecs)
                {
                    Acad.EnsureLayer(tr, AlignLayers.Spec, 2);
                    int n = cl.Points.Count;
                    var t1 = W(cl.Points[n / 4]); var t2 = W(cl.Points[n * 3 / 4]);
                    if (kind == 0) AlignDraw.Text(tr, W(cl.Points[n / 2]), 2, $"A={a1:0.###}", AlignLayers.Spec, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    else
                    {
                        AlignDraw.Text(tr, t1, 2, $"A1={a1:0.###}", AlignLayers.Spec, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                        AlignDraw.Text(tr, t2, 2, $"A2={a2:0.###}", AlignLayers.Spec, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    }
                    AlignDraw.Text(tr, w1, 2, $"R={r1:0.###}", AlignLayers.Spec, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                    AlignDraw.Text(tr, w2, 2, $"R={r2:0.###}", AlignLayers.Spec, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n{names[kind]}: A1={a1:0.###} (L={cl.L1:0.000})" + (kind == 0 ? "" : $", A2={a2:0.###} (L={cl.L2:0.000})") + (gap > 0 ? $", 사이 직선 {gap:0.000}m" : ""));
        }

        // ── ALHA ────────────────────────────────────────────

        [CommandMethod("DAONCAD", "ALHA", CommandFlags.Modal)]
        public void Horizontal()
        {
            const string code = "ALHA";
            var s = SettingsStore.Load<HzAlignSettings>(code);
            var key = SettingsDialog.Show(code, "평면 선형 그리기",
                "IP 좌표와 곡선 제원(R, A1, A2)으로 평면 선형을 그리고 측점·IP·BC/EC를 표기합니다. 제원표를 엑셀로 내보내거나 RTF 계산서로 저장합니다.", s,
                new[] { new DialogAction("go", "선형 그리기"), new DialogAction("XLS", "제원 내보내기"), new DialogAction("RTF", "계산서 저장") });
            if (key == null) return;
            if (s.Step <= 0 || s.Interval <= 0 || s.Kind == StationKind.No && s.NoInterval <= 0 ||
                s.SpecDecimals < 0 || s.SpecDecimals > 12 || s.RadiusDigits < 0 || s.RadiusDigits > 12 ||
                s.CoordDigits < 0 || s.CoordDigits > 12)
            { Acad.Write("\n간격은 양수, 소수 자리는 0~12로 입력하세요."); return; }
            List<IpSpec> ips;
            try { ips = ReadIps(s); }
            catch (ArgumentException ex) { Acad.Write("\n" + ex.Message); return; }
            if (ips == null || ips.Count < 2) return;
            if (!s.FullPrecision)
                foreach (var ip in ips) { ip.X = Math.Round(ip.X, s.CoordDigits); ip.Y = Math.Round(ip.Y, s.CoordDigits); }
            HzAlignment al;
            try { al = AlignMath.Build(ips, s.Step); }
            catch (ArgumentException ex) { Acad.Write("\n" + ex.Message); return; }
            foreach (var w in al.Warnings) Acad.Write("\n주의: " + w);
            double start = s.Start();
            if (al.Warnings.Count > 0)
            { Acad.Write("\n접선이 겹치므로 제원을 수정한 뒤 다시 실행하세요."); return; }
            if (key == "RTF")
            {
                var file = Tables.PickSaveFile("평면 선형 계산서", "RTF 문서 (*.rtf)|*.rtf", "평면선형계산서.rtf");
                if (string.IsNullOrWhiteSpace(file)) return;
                try
                {
                    System.IO.File.WriteAllText(file, AlignmentData.Report(al, ips, start, s.SpecDecimals), System.Text.Encoding.ASCII);
                    Acad.Write("\n계산서 저장: " + file);
                }
                catch (System.Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
                { Acad.Write("\n계산서 저장 실패: " + ex.Message); }
                return;
            }
            if (key == "XLS")
            {
                var (h, rows) = SpecRows(al, ips, s, start);
                Tables.ToExcel(h, rows);
                return;
            }
            List<double> stations = null;
            if (s.DrawStations)
            {
                try { stations = AlignmentData.Regular(start, start + al.Length, s.Interval); }
                catch (ArgumentException ex) { Acad.Write("\n" + ex.Message); return; }
            }
            AlignLayers.Suffix = s.LayerSuffix ?? "";
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                AlignLayers.Ensure(tr);
                Acad.UseTextStyle(tr, s.TextStyle);
                var cid = AlignDraw.Poly(tr, al.Vertices, AlignLayers.Center);
                var c = (Curve)tr.GetObject(cid, OpenMode.ForRead);
                var a = new Align(c, cid, start, false);
                if (s.DrawStations)
                    StationMarks.Draw(tr, a, stations, new StationMarkStyle
                    {
                        DesignEnd = start + al.Length, DesignPoint = sta => AlignmentData.At(al, ips, sta - start),
                        Fmt = s, TickLength = s.TickLength, CircleInterval = s.CircleInterval, TextInterval = s.TextInterval,
                        Gap = s.Gap, TextHeight = s.TextHeight, CircleRadius = s.CircleRadius, EndDecimals = s.EndDecimals,
                        Pos = StaTextPos.PerpLeft, Layer = AlignLayers.Sta,
                    });
                if (s.DrawIpLine) AlignDraw.Poly(tr, ips.Select(p => new AVertex(p.X, p.Y)).ToList(), AlignLayers.Ip);
                IpMarks(tr, al, ips, s.DrawIpMark, s.DrawSpecs, s.IpSmall, s.IpBig, s.IpWidth, s.TextHeight, s.SpecGap, s.SpecDecimals, s, start,
                    s.RadiusHeight, s.RadiusDigits, true, s.SpecHeight, s.SpecWidth);
                if (!s.DrawCenter) tr.GetObject(cid, OpenMode.ForWrite).Erase();
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n평면 선형: IP {ips.Count - 2}개, 연장 {al.Length:0.000}m (종점 {s.Text(start + al.Length, s.EndDecimals)})");
            if (s.DrawTable)
                DrawMipTable(al, new IpFindSettings { TableFormat = s.TableFormat, TableHeight = s.TextHeight,
                    TableDecimals = s.SpecDecimals, RDecimals = s.RadiusDigits, SkipRZero = false });
        }

        private static List<IpSpec> ReadIps(HzAlignSettings s)
        {
            var ips = new List<IpSpec>();
            if (s.Source == IpSource.Table)
            {
                var rows = AlignDraw.ReadRows(s.FromFile, "IP 제원 (이름, X, Y, R, A1, A2)", s.ChooseSheet);
                if (rows == null) return null;
                return AlignmentData.ReadIps(rows);
            }
            if (s.Source == IpSource.Polyline)
            {
                var (id, reverse) = ProfileExtractCommand.PickAlignment("IP 폴리선 선택 (시점 쪽): ");
                if (id.IsNull) return null;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
                    var vertices = AlignDraw.Vertices(c);
                    if (reverse) vertices.Reverse();
                    ips.AddRange(vertices.Select(v => new IpSpec(v.X, v.Y)));
                }
            }
            else
            {
                var p = Acad.GetPoint("BP 지정: ");
                if (p == null) return null;
                ips.Add(new IpSpec(p.Value.X, p.Value.Y));
                while (true)
                {
                    var q = Acad.GetPoint($"IP{ips.Count} 또는 EP 지정 (끝 = 엔터): ", p);
                    if (q == null) break;
                    ips.Add(new IpSpec(q.Value.X, q.Value.Y));
                    p = q;
                }
            }
            if (ips.Count < 2) return null;
            ips[0].Name = "BP"; ips[ips.Count - 1].Name = "EP";
            double r0 = 150, a1 = 0, a2 = 0;
            for (int i = 1; i + 1 < ips.Count; i++)
            {
                ips[i].Name = "IP" + i;
                var r = Acad.GetDouble($"IP{i} R (0 = 꺾임) <{r0}>: ", r0, false);
                if (r == null) return null;
                r0 = r.Value;
                var t = Acad.GetString($"IP{i} A1,A2 (엔터 = {a1},{a2}): ");
                if (t == null) return null;
                if (t.Trim().Length > 0)
                {
                    var parts = t.Split(new[] { ',', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries).Select(AlignDraw.Num).ToList();
                    if (parts.Count < 1 || parts.Count > 2 || parts.Any(q => !q.HasValue || !AlignmentData.Finite(q.Value) || q.Value < 0))
                        throw new ArgumentException($"IP{i}: A1, A2에 0 이상의 숫자를 입력하세요.");
                    a1 = parts[0].Value;
                    a2 = parts.Count > 1 ? parts[1] ?? a1 : a1;
                }
                ips[i].R = r0; ips[i].A1 = a1; ips[i].A2 = a2;
            }
            return ips;
        }

        internal static (string[] header, List<object[]> rows) SpecRows(HzAlignment al, IList<IpSpec> ips, StaFormatSettings f, double start)
        {
            var h = new[] { "IP", "X", "Y", "교각 I", "R", "A1", "A2", "T1", "T2", "CL", "E", "BC(TS)", "SC", "CS", "EC(ST)" };
            var rows = new List<object[]> { new object[] { ips[0].Name ?? "BP", ips[0].X, ips[0].Y, "", "", "", "", "", "", "", "", f.Plain(start), "", "", "" } };
            foreach (var c in al.Curves)
                rows.Add(new object[] { c.Ip.Name, c.Ip.X, c.Ip.Y, D(c.I), c.Ip.R, c.Ip.A1, c.Ip.A2, Math.Round(c.T1, 4), Math.Round(c.T2, 4),
                    Math.Round(c.Length, 4), Math.Round(c.External, 4), f.Plain(start + c.StaTs), c.L1 > 0 ? f.Plain(start + c.StaSc) : "",
                    c.L2 > 0 ? f.Plain(start + c.StaCs) : "", f.Plain(start + c.StaSt) });
            var e = ips[ips.Count - 1];
            rows.Add(new object[] { e.Name ?? "EP", e.X, e.Y, "", "", "", "", "", "", "", "", f.Plain(start + al.Length), "", "", "" });
            return (h, rows);
        }

        /// <summary>IP 원·이름, BC/SC/CS/EC 제원 선과 문자, R 문자</summary>
        internal static void IpMarks(Transaction tr, HzAlignment al, IList<IpSpec> ips, bool marks, bool specs, double rSmall, double rBig, double width,
            double h, double gap, int dec, StaFormatSettings f, double start, double rh = 0, int rdec = 3, bool skipR0 = true, double specHeight = 0, double specWidth = 1)
        {
            if (marks)
                foreach (var ip in ips)
                {
                    var c = new Point3d(ip.X, ip.Y, 0);
                    if (ip.Name == "BP" || ip.Name == "EP") { AlignDraw.Circle(tr, c, rSmall, AlignLayers.Ip); }
                    else { AlignDraw.Circle(tr, c, rSmall, AlignLayers.Ip); AlignDraw.WideCircle(tr, c, rBig, width, AlignLayers.Ip); }
                    AlignDraw.Text(tr, c + new Vector3d(rBig + h * 0.3, rBig * 0.3, 0), h, ip.Name ?? "", AlignLayers.Ip, 0,
                        TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);
                }
            if (!specs) return;
            if (specHeight > 0) h = specHeight;
            foreach (var c in al.Curves)
            {
                if (c.Ip.R <= 0)
                {
                    if (!skipR0)
                        AlignDraw.Text(tr, new Point3d(c.Ip.X, c.Ip.Y - gap, 0), rh > 0 ? rh : h, "R=" + Acad.Fmt(0, rdec),
                            AlignLayers.Spec, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop, specWidth);
                    continue;
                }
                var pts = c.L1 > 0 || c.L2 > 0
                    ? new[] { ("TS", c.Ts, c.StaTs), ("SC", c.Sc, c.StaSc), ("CS", c.Cs, c.StaCs), ("ST", c.St, c.StaSt) }
                    : new[] { ("BC", c.Ts, c.StaTs), ("EC", c.St, c.StaSt) };
                foreach (var (name, p, sta) in pts.GroupBy(q => q.Item3).Select(g => g.First()))
                {
                    var pp = new Point3d(p.x, p.y, 0);
                    var dir = Dir(al.Vertices, pp);
                    var left = dir.RotateBy(Math.PI / 2, Vector3d.ZAxis) * c.Side;
                    // 곡선 바깥쪽으로 선과 문자
                    Acad.AddLine(tr, pp, pp - left * gap, AlignLayers.Spec);
                    AlignDraw.StaLabel(tr, pp, dir * c.Side, $"{name} {f.Text(start + sta, dec)}", StaTextPos.PerpRight, gap + h * 0.3, h, AlignLayers.Spec, specWidth);
                }
                var mid = Mid(c);
                AlignDraw.Text(tr, new Point3d(mid.x, mid.y, 0), rh > 0 ? rh : h, "R=" + Acad.Fmt(c.Ip.R, rdec) + (c.Ip.A1 > 0 || c.Ip.A2 > 0 ? $" A1={c.Ip.A1:0.###} A2={c.Ip.A2:0.###}" : ""),
                    AlignLayers.Spec, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom, specWidth);
            }
        }

        private static (double x, double y) Mid(IpCurve c)
        {
            // 원곡선 가운데: 중심에서 IP 방향으로 R
            double dx = c.Ip.X - c.Center.x, dy = c.Ip.Y - c.Center.y, l = Math.Sqrt(dx * dx + dy * dy);
            if (l < 1e-9) return (c.Ip.X, c.Ip.Y);
            return (c.Center.x + dx / l * c.Ip.R, c.Center.y + dy / l * c.Ip.R);
        }

        /// <summary>정점 목록 위 점의 진행 방향 (가장 가까운 정점 다음 방향)</summary>
        private static Vector3d Dir(IList<AVertex> v, Point3d p)
        {
            int best = 0; double bd = double.MaxValue;
            for (int i = 0; i < v.Count; i++)
            {
                double d = Math.Pow(v[i].X - p.X, 2) + Math.Pow(v[i].Y - p.Y, 2);
                if (d < bd) { bd = d; best = i; }
            }
            int j = Math.Min(best, v.Count - 2);
            var a = new Vector3d(v[j + 1].X - v[j].X, v[j + 1].Y - v[j].Y, 0);
            if (Math.Abs(v[j].Bulge) > 1e-12 && best == j)
                a = a.RotateBy(-2 * Math.Atan(v[j].Bulge), Vector3d.ZAxis); // 호 시작 접선
            return a.Length < 1e-12 ? Vector3d.XAxis : a.GetNormal();
        }

        internal static void DrawIpTable(HzAlignment al, IList<IpSpec> ips, double h, int dec)
        {
            var ins = Acad.GetPoint("IP 제원 표 삽입점 지정 (왼쪽 위, 엔터 = 안 그림): ");
            if (ins == null) return;
            var header = new[] { "IP", "X", "Y", "교각", "R", "A1", "A2", "T1", "T2", "CL" };
            var rows = al.Curves.Select(c => new object[] { c.Ip.Name, Math.Round(c.Ip.X, dec), Math.Round(c.Ip.Y, dec), D(c.I), c.Ip.R, c.Ip.A1, c.Ip.A2,
                Math.Round(c.T1, dec), Math.Round(c.T2, dec), Math.Round(c.Length, dec) }).ToList();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Tables.Draw(tr, ins.Value, header, rows, h, AlignLayers.Table, dec);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── ALIP ────────────────────────────────────────────

        public sealed class IpFindSettings : StaFormatSettings
        {
            [Setting("좌표 소수 자리", "IP", Order = -10)]
            public int CoordDecimals { get; set; } = 6;

            [Setting("IP 간격 2m 미만 허용", "IP", Order = -10, Tip = "도로가 아닌 선형에서 짧게 꺾인 부분도 IP로")]
            public bool AllowShort { get; set; }

            [Setting("IP 분리 각도 (°)", "IP", Order = -10, Tip = "이 각도 이상 원곡선은 IP 두 개로 (160~170 권장)")]
            public double SplitDeg { get; set; } = 160;

            [Setting("IP 선", "도면 표기", Column = 1)]
            public bool DrawIpLine { get; set; } = true;

            [Setting("IP 원·이름", "도면 표기", Column = 1)]
            public bool DrawIpMark { get; set; } = true;

            [Setting("BC·EC 제원", "도면 표기", Column = 1)]
            public bool DrawSpecs { get; set; } = true;

            [Setting("작은 원 반지름", "도면 표기", Column = 1)]
            public double IpSmall { get; set; } = 1;

            [Setting("큰 원 반지름", "도면 표기", Column = 1)]
            public double IpBig { get; set; } = 2.5;

            [Setting("큰 원 선 두께", "도면 표기", Column = 1)]
            public double IpWidth { get; set; } = 0.3;

            [Setting("문자 높이", "도면 표기", Column = 1, Pick = PickKind.TextHeight)]
            public double TextHeight { get; set; } = 2;

            [Setting("제원 중심에서 거리", "도면 표기", Column = 1)]
            public double SpecGap { get; set; } = 3;

            [Setting("제원·표 소수 자리", "도면 표기", Column = 1)]
            public int SpecDecimals { get; set; } = 3;

            [Setting("소수 자리 제한 없음", "IP", Order = -10, Tip = "소수 12자리 정도까지 IP 좌표 산출")]
            public bool NoCoordLimit { get; set; }

            [Setting("R 값 문자 높이 (0 = 문자 높이)", "R 값", Column = 1, Pick = PickKind.TextHeight)]
            public double RHeight { get; set; }

            [Setting("R 값 소수 자리", "R 값", Column = 1)]
            public int RDecimals { get; set; } = 3;

            [Setting("R = 0 제외", "R 값", Column = 1, Tip = "R 없는 IP에서 R=0.00 문자를 쓰지 않음")]
            public bool SkipRZero { get; set; } = true;

            [Setting("IP 표 형식", "IP 표", Column = 1, Radio = true)]
            public IpTableFormat TableFormat { get; set; } = IpTableFormat.Standard;

            [Setting("표 문자 높이", "IP 표", Column = 1, Pick = PickKind.TextHeight)]
            public double TableHeight { get; set; } = 2.5;

            [Setting("표 소수 자리", "IP 표", Column = 1)]
            public int TableDecimals { get; set; } = 3;

            [Setting("교각 도분초 형식", "IP 표", Column = 1, Radio = true)]
            public DmsStyle Dms { get; set; } = DmsStyle.Symbol;

            [Setting("좌표에 천 단위 구분 기호", "IP 표", Column = 1)]
            public bool Thousands { get; set; }
        }

        [CommandMethod("DAONCAD", "ALIP", CommandFlags.Modal)]
        public void FindIp()
        {
            const string code = "ALIP";
            var s = SettingsStore.Load<IpFindSettings>(code);
            var key = SettingsDialog.Show(code, "원곡선 선형 IP 그리기",
                "직선+원곡선 폴리선 선형에서 IP 좌표와 R을 찾아 IP선·제원을 그리거나 표·엑셀로 냅니다 (클로소이드 선형은 안 됨).", s,
                new[] { new DialogAction("go", "IP 그리기"), new DialogAction("TBL", "IP 표"), new DialogAction("XLS", "엑셀로") });
            if (key == null) return;
            List<IpSpec> ips;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var a = Align.Pick(tr, "원곡선 선형 선택 (시점 쪽): ", 0);
                if (a == null) return;
                var v = AlignDraw.Vertices(a.C);
                if (a.Reversed) v = AlignDraw.Reverse(v);
                ips = AlignMath.FindIps(v, s.SplitDeg, s.AllowShort ? 0 : 2);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            if (!s.NoCoordLimit && s.CoordDecimals >= 0) foreach (var ip in ips) { ip.X = Math.Round(ip.X, s.CoordDecimals); ip.Y = Math.Round(ip.Y, s.CoordDecimals); }
            if (ips.Count < 3) { Acad.Write("\n원곡선(호)이나 꺾인 점이 없어 IP가 없습니다."); }
            HzAlignment al;
            try { al = AlignMath.Build(ips); }
            catch (ArgumentException ex) { Acad.Write("\n" + ex.Message); return; }
            double start = s.Start();
            Acad.Write($"\nIP {ips.Count - 2}개 찾음 (연장 {al.Length:0.000}m)");
            foreach (var c in al.Curves) Acad.Write($"\n  {c.Ip.Name}: X={c.Ip.X.ToString("0.######", Ci)}, Y={c.Ip.Y.ToString("0.######", Ci)}, R={c.Ip.R:0.###}, I={D(c.I)}");
            if (key == "XLS")
            {
                var (h, rows) = SpecRows(al, ips, s, start);
                for (int i = 1; i + 1 < rows.Count; i++) rows[i][3] = AlignMath.Dms(al.Curves[i - 1].I, s.Dms);
                Tables.ToExcel(h, rows);
                return;
            }
            if (key == "TBL") { DrawMipTable(al, s); return; }
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                AlignLayers.Suffix = "";
                AlignLayers.Ensure(tr);
                if (s.DrawIpLine) AlignDraw.Poly(tr, ips.Select(p => new AVertex(p.X, p.Y)).ToList(), AlignLayers.Ip);
                IpMarks(tr, al, ips, s.DrawIpMark, s.DrawSpecs, s.IpSmall, s.IpBig, s.IpWidth, s.TextHeight, s.SpecGap, s.SpecDecimals, s, start,
                    s.RHeight > 0 ? s.RHeight : s.TextHeight, s.RDecimals, s.SkipRZero);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        /// <summary>IP 제원 표: 표준(IP마다 한 행) / RP(항목마다 한 행, IP가 열)</summary>
        private static void DrawMipTable(HzAlignment al, IpFindSettings s)
        {
            var ins = Acad.GetPoint("IP 제원 표 삽입점 지정 (왼쪽 위, 엔터 = 안 그림): ");
            if (ins == null) return;
            int dec = s.TableDecimals;
            string N(double v) => s.Thousands ? v.ToString("#,0." + new string('0', Math.Max(0, dec)), Ci) : Acad.Fmt(v, dec);
            string R(double v) => s.SkipRZero && v <= 0 ? "" : Acad.Fmt(v, s.RDecimals);
            var items = new (string name, Func<IpCurve, string> val)[]
            {
                ("X", c => N(c.Ip.X)), ("Y", c => N(c.Ip.Y)), ("교각", c => AlignMath.Dms(c.I, s.Dms)), ("R", c => R(c.Ip.R)),
                ("A1", c => c.Ip.A1 > 0 ? Acad.Fmt(c.Ip.A1, dec) : ""), ("A2", c => c.Ip.A2 > 0 ? Acad.Fmt(c.Ip.A2, dec) : ""),
                ("T1", c => Acad.Fmt(c.T1, dec)), ("T2", c => Acad.Fmt(c.T2, dec)), ("CL", c => Acad.Fmt(c.Length, dec)), ("E", c => Acad.Fmt(c.External, dec)),
            };
            IList<string> header; List<object[]> rows;
            if (s.TableFormat == IpTableFormat.Standard)
            {
                header = new[] { "IP" }.Concat(items.Select(x => x.name)).ToList();
                rows = al.Curves.Select(c => new object[] { c.Ip.Name }.Concat(items.Select(x => (object)x.val(c))).ToArray()).ToList();
            }
            else
            {
                header = new[] { "구분" }.Concat(al.Curves.Select(c => c.Ip.Name)).ToList();
                rows = items.Select(x => new object[] { x.name }.Concat(al.Curves.Select(c => (object)x.val(c))).ToArray()).ToList();
            }
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Tables.Draw(tr, ins.Value, header, rows, s.TableHeight, AlignLayers.Table, dec);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── ALTAN ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "ALTAN", CommandFlags.Modal)]
        public void Tangent()
        {
            const string code = "ALTAN";
            var s = SettingsStore.Load<TangentSettings>(code);
            if (SettingsDialog.Show(code, "객체에 접선, 접원 그리기", "선택한 선형 객체의 한 점에 접선·수직선·접하는 원을 그립니다.", s,
                new[] { new DialogAction("go", "그리기") }) == null) return;
            var id = Acad.PickCurve("객체 선택: ");
            if (id.IsNull) return;
            var p = Acad.GetPoint("객체 위 점 지정: ");
            if (p == null) return;
            bool circle = s.Mode == TangentMode.Circle;
            var len = Acad.GetDouble(circle ? $"반지름 <{s.LastRadius}>: " : $"길이 <{s.LastLength}>: ", circle ? s.LastRadius : s.LastLength, false);
            if (len == null) return;
            if (circle) s.LastRadius = len.Value; else s.LastLength = len.Value;
            SettingsStore.Save(code, s);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
                var q = c.GetClosestPointTo(p.Value, Vector3d.ZAxis, false);
                var t = c.GetFirstDerivative(c.GetParameterAtPoint(q));
                t = new Vector3d(t.X, t.Y, 0).GetNormal();
                var n = t.RotateBy(Math.PI / 2, Vector3d.ZAxis);
                if (!string.IsNullOrWhiteSpace(s.Layer)) Acad.EnsureLayer(tr, s.Layer, 7);
                string layer = string.IsNullOrWhiteSpace(s.Layer) ? null : s.Layer;
                Entity MakeIt(bool flip)
                {
                    double k = flip ? -1 : 1;
                    switch (s.Mode)
                    {
                        case TangentMode.Tangent: return new Line(q, q + t * len.Value * k);
                        case TangentMode.Perpendicular: return new Line(q, q + n * len.Value * k);
                        default: return new Circle(q + n * len.Value * k, Vector3d.ZAxis, len.Value);
                    }
                }
                var eid = Acad.Add(tr, MakeIt(false), layer);
                tr.TransactionManager.QueueForGraphicsFlush();
                var flipAns = Acad.AskYesNo("방향을 반대로 하시겠습니까?", false);
                if (flipAns == true)
                {
                    tr.GetObject(eid, OpenMode.ForWrite).Erase();
                    Acad.Add(tr, MakeIt(true), layer);
                }
                if (s.Break) BreakAt(tr, c, q);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        /// <summary>곡선을 점에서 둘로 끊는다 (원래 객체는 지움)</summary>
        internal static void BreakAt(Transaction tr, Curve c, Point3d q)
        {
            double prm = c.GetParameterAtPoint(c.GetClosestPointTo(q, false));
            if (prm <= c.StartParam + 1e-9 || prm >= c.EndParam - 1e-9) return;
            var parts = c.GetSplitCurves(new DoubleCollection(new[] { prm }));
            foreach (Entity e in parts)
            {
                e.SetPropertiesFrom(c);
                Acad.Add(tr, e);
            }
            c.UpgradeOpen();
            c.Erase();
        }

        // ── ALRAD ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "ALRAD", CommandFlags.Modal)]
        public void FindRadius()
        {
            var a = Acad.GetPoint("시작 점 지정 (시점 쪽 IP선 위 아무 점): ");
            if (a == null) return;
            var ip = Acad.GetPoint("IP 점 지정: ", a);
            if (ip == null) return;
            var b = Acad.GetPoint("끝 점 지정 (종점 쪽 IP선 위 아무 점): ", ip);
            if (b == null) return;
            var p = Acad.GetPoint("중심선이 지나갈 점 지정: ");
            if (p == null) return;
            var r = AlignMath.RadiusThrough(P(a.Value), P(ip.Value), P(b.Value), P(p.Value));
            if (r == null) { Acad.Write("\n지정한 점을 지나는 원곡선을 찾지 못했습니다 (IP 안쪽 점을 지정하세요)."); return; }
            Acad.Write($"\nR = {r.Value.r:0.00000}, CL = {r.Value.cl:0.00000}");
            var draw = Acad.AskYesNo("원곡선 그리기?", false);
            if (draw != true) return;
            var curve = AlignMath.Curve(P(a.Value), new IpSpec(ip.Value.X, ip.Value.Y, r.Value.r), P(b.Value));
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, AlignLayers.Center, 1);
                AlignDraw.Poly(tr, curve.Points, AlignLayers.Center);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }
    }
}

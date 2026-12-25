using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Co;
using DaonCad.General.Tx;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(DaonCad.General.Dm.DmMake2Commands))]

namespace DaonCad.General.Dm
{
    public enum AutoPlace { [Label("자동 (위·아래·왼쪽·오른쪽)")] Auto, [Label("방향·위치 사용자 지정")] Custom }

    public sealed class DmAutoSettings : DmDrawSettings
    {
        [Setting("표기 방식", "방식", Column = 1, Radio = true)] public AutoPlace Place { get; set; } = AutoPlace.Auto;
        [Setting("방향점 첫 점을 치수 원점으로 (해제 = 객체 끝)", "방식", Column = 1, EnableIf = "Place=Custom")] public bool FirstAsOrigin { get; set; }
        [Setting("위", "방향", Column = 1)] public bool Top { get; set; } = true;
        [Setting("아래", "방향", Column = 1)] public bool Bottom { get; set; }
        [Setting("왼쪽", "방향", Column = 1)] public bool Left { get; set; }
        [Setting("오른쪽", "방향", Column = 1)] public bool Right { get; set; } = true;
        [Setting("전체 치수 없음", "방향", Column = 1)] public bool NoTotal { get; set; }
        [Setting("닫힌 폴리선마다 따로", "방향", Column = 1)] public bool PerObject { get; set; }
        [Setting("수평·수직 판단 오차", "방향", Column = 1)] public double Tol { get; set; } = 0.001;
        [Setting("같은 간격은 등분 표기 (4@250=1000)", "등분", Column = 1)] public bool Equal { get; set; }
        [Setting("등분 기호", "등분", Column = 1)] public string Mark { get; set; } = "@";
        [Setting("천 단위 쉼표", "등분", Column = 1)] public bool Thousands { get; set; }
        [Setting("단어 사이 공백", "등분", Column = 1)] public int Spaces { get; set; }
        [Setting("전체 길이 표기 (4@250=1000, 해제 = 4@250)", "등분", Column = 1)] public bool EqTotal { get; set; } = true;
        [Setting("작은 치수는 등분 문자 위·아래 분리", "등분", Column = 1)] public bool EqSplit { get; set; }
    }

    public enum ObjSide { [Label("기본 (위·왼쪽)")] Auto, [Label("진행 방향 왼쪽")] Left, [Label("진행 방향 오른쪽")] Right }

    public enum RadiusKind { [Label("안 함")] None, [Label("반지름")] Radius, [Label("지름")] Diameter }

    public sealed class DmObjSettings : DmDrawSettings
    {
        [Setting("치수 표시 쪽", "표시", Column = 1)] public ObjSide Side { get; set; } = ObjSide.Auto;
        [Setting("호 치수 길이 기호 없음", "표시", Column = 1)] public bool NoArcSymbol { get; set; }
        [Setting("원·호에 반지름·지름 치수 더하기", "추가 치수", Column = 1)] public RadiusKind Radius { get; set; } = RadiusKind.None;
        [Setting("대상: 원", "추가 치수", Column = 1)] public bool RadiusCircle { get; set; } = true;
        [Setting("대상: 호·폴리선 호", "추가 치수", Column = 1)] public bool RadiusArc { get; set; } = true;
        [Setting("문자 바깥쪽에 (해제 = 안쪽)", "추가 치수", Column = 1)] public bool RadiusTextOut { get; set; }
    }

    public enum ArcValue { [Label("호 길이")] Length, [Label("반지름")] Radius, [Label("각도")] Angle, [Label("없음")] None }

    public sealed class DmArcSettings
    {
        [Setting("치수선 위", "표기")] public ArcValue Above { get; set; } = ArcValue.Length;
        [Setting("치수선 아래", "표기")] public ArcValue Below { get; set; } = ArcValue.Radius;
        [Setting("소수 자리 (음수 = 10·100 단위)", "표기")] public int Decimals { get; set; }
        [Setting("자리 처리", "표기")] public RoundMode Round { get; set; } = RoundMode.Round;
        [Setting("길이 머리말", "표기")] public string PrefixL { get; set; } = "L=";
        [Setting("반지름 머리말", "표기")] public string PrefixR { get; set; } = "R=";
        [Setting("레이어 (비우면 현재)", "기타", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("보조선 그리기", "기타", Column = 1)] public bool ExtLines { get; set; } = true;
    }

    public enum PlineMode { [Label("폴리선 전체")] Whole, [Label("두 점 사이 부분")] Two, [Label("여러 점 지정 부분")] Multi }

    public sealed class DmPlineSettings : DmDrawSettings
    {
        [Setting("실행 방식", "폴리선 치수", Column = 1, Radio = true)] public PlineMode Mode { get; set; } = PlineMode.Whole;
        [Setting("여러 점일 때 전체 치수도", "폴리선 치수", Column = 1)] public bool Total { get; set; } = true;
        [Setting("부분·전체 간격 (문자 높이 ×)", "폴리선 치수", Column = 1)] public double TotalMul { get; set; } = 2;
        [Setting("만든 객체 그룹", "폴리선 치수", Column = 1)] public bool Group { get; set; } = true;
        [Setting("실행 중 직교 끄기", "폴리선 치수", Column = 1)] public bool NoOrtho { get; set; }
    }

    public sealed class DmAboveSettings
    {
        [Setting("위 문자", "문자")] public string Above { get; set; } = "";
        [Setting("아래 문자 (치수선 아래)", "문자")] public string Below { get; set; } = "";
        [Setting("머리말", "문자")] public string Prefix { get; set; } = "";
        [Setting("꼬리말", "문자")] public string Suffix { get; set; } = "";
        [Setting("치수 값 대신 (비우면 치수 값)", "문자")] public string Replace { get; set; } = "";
    }

    public sealed class DmEqualSettings
    {
        [Setting("나눠지지 않으면 올림해서 표기 (아니면 안 함)", "등분")] public bool RoundUp { get; set; } = true;
        [Setting("등분 기호", "등분")] public string Mark { get; set; } = "@";
        [Setting("전체 길이 표기 (=1000)", "등분")] public bool Total { get; set; } = true;
        [Setting("작은 치수는 위·아래로 나눔", "등분")] public bool Split { get; set; } = true;
        [Setting("단어 사이 공백", "등분")] public int Spaces { get; set; }
        [Setting("천 단위 쉼표", "기타", Column = 1)] public bool Thousands { get; set; }
        [Setting("일반 문자도 고치기", "기타", Column = 1)] public bool Texts { get; set; }
        [Setting("마지막 간격", "기타", Column = 1)] public double Last { get; set; } = 250;
    }

    public enum GridBase { [Label("치수")] Dim, [Label("선")] Line }

    public sealed class DmGridSettings
    {
        [Setting("기준 객체", "객체", Radio = true)] public GridBase Base { get; set; } = GridBase.Line;
        [Setting("이 레이어 선만 (쉼표, * 가능)", "객체", Pick = PickKind.Layer)] public string Layers { get; set; } = "";
        [Setting("가로 번호 오른쪽에서 왼쪽으로", "객체")] public bool RightToLeft { get; set; }
        [Setting("세로 번호 아래에서 위로", "객체")] public bool BottomUp { get; set; }
        [Setting("번호 시작 (숫자 또는 영문)", "번호")] public string Start { get; set; } = "1";
        [Setting("머리말", "번호")] public string Prefix { get; set; } = "";
        [Setting("문자 높이", "번호", Pick = PickKind.TextHeight)] public double Height { get; set; } = 3.5;
        [Setting("문자 스타일", "번호", Pick = PickKind.TextStyle)] public string Style { get; set; } = "";
        [Setting("원 지름 (문자 높이 ×)", "도형", Column = 1)] public double D { get; set; } = 2.2;
        [Setting("원점에서 간격 (문자 높이 ×)", "도형", Column = 1)] public double H { get; set; } = 1;
        [Setting("선 길이 (문자 높이 ×)", "도형", Column = 1)] public double L { get; set; } = 3;
        [Setting("레이어", "도형", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "";
    }

    public enum LeaderArrow { [Label("화살표")] Arrow, [Label("점")] Dot, [Label("없음")] None }

    public sealed class DmLeaderSettings
    {
        [Setting("문자 1 쓰기", "내용")] public bool Use1 { get; set; } = true;
        [Setting("문자 1", "내용")] public string Text1 { get; set; } = "";
        [Setting("문자 2 쓰기", "내용")] public bool Use2 { get; set; }
        [Setting("문자 2", "내용")] public string Text2 { get; set; } = "";
        [Setting("문자 3 쓰기", "내용")] public bool Use3 { get; set; }
        [Setting("문자 3", "내용")] public string Text3 { get; set; } = "";
        [Setting("문자 높이", "문자", Pick = PickKind.TextHeight)] public double Height { get; set; } = 2.5;
        [Setting("문자 폭", "문자")] public double Width { get; set; } = 1;
        [Setting("문자 스타일", "문자", Pick = PickKind.TextStyle)] public string Style { get; set; } = "";
        [Setting("문자를 연결선 위에 (아니면 옆에)", "문자")] public bool Above { get; set; } = true;
        [Setting("화살표", "지시선", Column = 1)] public LeaderArrow Arrow { get; set; } = LeaderArrow.Arrow;
        [Setting("화살표 크기", "지시선", Column = 1)] public double ArrowSize { get; set; } = 2.5;
        [Setting("지시선 각도 고정", "지시선", Column = 1)] public bool FixAngle { get; set; }
        [Setting("고정 각도 (도)", "지시선", Column = 1)] public double Angle { get; set; } = 45;
        [Setting("옆 표기 연결선 길이 (문자 높이 ×)", "지시선", Column = 1)] public double Land { get; set; } = 1.5;
        [Setting("문자와 선 간격 (문자 높이 ×)", "지시선", Column = 1)] public double Gap { get; set; } = 0.4;
        [Setting("레이어", "지시선", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("전체 축척", "기타", Column = 1)] public double Scale { get; set; } = 1;
        [Setting("그룹으로 묶기", "기타", Column = 1)] public bool Group { get; set; } = true;
    }

    public enum AutoScaleMode { [Label("도곽 자동 인식")] Auto, [Label("도곽 직접 선택")] Pick }

    public sealed class DmAutoScaleSettings
    {
        [Setting("처리 방식", "방식", Radio = true)] public AutoScaleMode Mode { get; set; } = AutoScaleMode.Auto;
        [Setting("도곽 블록 이름 (쉼표, * 가능)", "방식")] public string Frames { get; set; } = "";
        [Setting("도곽 축척 대비 비율", "방식")] public double Ratio { get; set; } = 1;
        [Setting("치수", "조정할 객체", Column = 1)] public bool Dims { get; set; } = true;
        [Setting("지시선·다중 지시선", "조정할 객체", Column = 1)] public bool Leaders { get; set; } = true;
        [Setting("선·폴리선·원·호·타원 선종류 축척", "조정할 객체", Column = 1)] public bool Lines { get; set; } = true;
    }

    /// <summary>
    /// 치수 › 작성 2: 자동 삽입(DMAUTO), 선·폴리선·호 치수(DMOBJ), 호 치수(DMARC), 폴리선 치수(DMPLINE), 등각 치수(DMISO), 위·아래 문자(DMABOVE),
    /// 등분 간격 표기(DMEQTXT), 여러 줄 폭(DMMLW), 행·열 번호(DMGRID), 간편 지시선(DMLEADER), 도곽 인식 자동 축척(DMAUTOSC)
    /// </summary>
    public sealed class DmMake2Commands
    {
        private static Point3d Ucs(Point3d p) => p.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);

        // ── DMAUTO 자동 삽입 ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "DMAUTO", CommandFlags.Modal)]
        public void Auto()
        {
            if (SettingsDialog.Show("DMAUTO", "치수 자동 삽입", "선·폴리선의 정점에 위·아래·왼쪽·오른쪽 치수와 전체 치수를 자동으로 그립니다. 같은 간격은 4@250=1000으로 묶을 수 있습니다.",
                    SettingsStore.Load<DmAutoSettings>("DMAUTO"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<DmAutoSettings>("DMAUTO");
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n치수를 넣을 선·폴리선 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE") }));
            if (r.Status != PromptStatus.OK) return;
            int n = 0;
            if (s.Place == AutoPlace.Custom)
            {
                var a = Acad.GetPoint("치수 방향 시작점");
                if (a == null) return;
                var b = Acad.GetPoint("치수 방향 끝점");
                if (b == null) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var d = new DmDraw(tr, s);
                    var pts = DmInput.Points(tr, r.Value.GetObjectIds());
                    if (pts.Count >= 2) n = CustomLine(d, s, pts, a.Value, b.Value);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Write($"\n치수 {n}개를 그렸습니다.");
                return;
            }
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var d = new DmDraw(tr, s);
                var ids = r.Value.GetObjectIds();
                var groups = s.PerObject ? ids.Select(id => new[] { id }).ToList() : new List<ObjectId[]> { ids };
                foreach (var g in groups)
                {
                    var pts = DmInput.Points(tr, g);
                    if (pts.Count < 2) continue;
                    n += AutoSide(d, s, pts, true, true) + AutoSide(d, s, pts, true, false) + AutoSide(d, s, pts, false, true) + AutoSide(d, s, pts, false, false);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n치수 {n}개를 그렸습니다.");
        }

        /// <summary>한 방향 치수 줄 (horizontal = 위·아래, high = 위 또는 오른쪽)</summary>
        private static int AutoSide(DmDraw d, DmAutoSettings s, List<Point3d> pts, bool horizontal, bool high)
        {
            bool on = horizontal ? (high ? s.Top : s.Bottom) : (high ? s.Right : s.Left);
            if (!on) return 0;
            double tol = Math.Max(s.Tol, 1e-9);
            Func<Point3d, double> key = p => horizontal ? p.X : p.Y, across = p => horizontal ? p.Y : p.X;
            var keys = DmMath.Distinct(pts.Select(key), tol);
            if (keys.Count < 2) return 0;
            Point3d Origin(double k)
            {
                var c = pts.Where(p => Math.Abs(key(p) - k) <= tol);
                return high ? c.OrderByDescending(across).First() : c.OrderBy(across).First();
            }
            double edge = high ? pts.Max(across) : pts.Min(across), sg = high ? 1 : -1;
            Point3d Line(double off) => horizontal ? new Point3d(0, edge + sg * off, 0) : new Point3d(edge + sg * off, 0, 0);
            double rot = horizontal ? 0 : Math.PI / 2;
            int n = 0;
            var lens = Enumerable.Range(0, keys.Count - 1).Select(i => keys[i + 1] - keys[i]).ToList();
            var runs = s.Equal ? DmMath.Runs(lens, tol) : lens.Select((l, i) => (i, 1, l)).ToList();
            foreach (var (start, count, len) in runs)
            {
                string text = count > 1 ? DmMath.EqualText(len * count, len, s.Mark, s.EqTotal, false, s.Thousands, s.Spaces, s.EqTotal && s.EqSplit) : "";
                d.Rot(rot, Origin(keys[start]), Origin(keys[start + count]), Line(d.Gap1), text);
                n++;
            }
            if (!s.NoTotal && keys.Count > 2)
            {
                d.Rot(rot, Origin(keys.First()), Origin(keys.Last()), Line(d.Gap1 + d.Gap2));
                n++;
            }
            return n;
        }

        /// <summary>방향·위치 사용자 지정: 방향선(a→b) 방향으로 점들을 투영해 한 줄 치수 (+ 전체)</summary>
        private static int CustomLine(DmDraw d, DmAutoSettings s, List<Point3d> pts, Point3d a, Point3d b)
        {
            var dv = b - a;
            if (dv.Length < 1e-9) return 0;
            var u = dv.GetNormal();
            var nv = new Vector3d(-u.Y, u.X, 0);
            double tol = Math.Max(s.Tol, 1e-9);
            Func<Point3d, double> key = p => (p - a).DotProduct(u), across = p => (p - a).DotProduct(nv);
            var keys = DmMath.Distinct(pts.Select(key), tol);
            if (keys.Count < 2) return 0;
            double sg = pts.Average(across) > 0 ? -1 : 1;   // 객체 반대쪽(바깥)으로 쌓기
            Point3d Origin(double k)
            {
                if (s.FirstAsOrigin) return a + u * k;
                var c = pts.Where(p => Math.Abs(key(p) - k) <= tol);
                return sg > 0 ? c.OrderByDescending(across).First() : c.OrderBy(across).First();
            }
            double first = s.FirstAsOrigin ? d.Gap1 : 0;
            Point3d Line(double off) => a + nv * (sg * off);
            double rot = Math.Atan2(u.Y, u.X);
            int n = 0;
            var lens = Enumerable.Range(0, keys.Count - 1).Select(i => keys[i + 1] - keys[i]).ToList();
            var runs = s.Equal ? DmMath.Runs(lens, tol) : lens.Select((l, i) => (i, 1, l)).ToList();
            foreach (var (start, count, len) in runs)
            {
                string text = count > 1 ? DmMath.EqualText(len * count, len, s.Mark, s.EqTotal, false, s.Thousands, s.Spaces, s.EqTotal && s.EqSplit) : "";
                d.Rot(rot, Origin(keys[start]), Origin(keys[start + count]), Line(first), text);
                n++;
            }
            if (!s.NoTotal && keys.Count > 2)
            {
                d.Rot(rot, Origin(keys.First()), Origin(keys.Last()), Line(first + d.Gap2));
                n++;
            }
            return n;
        }

        // ── DMOBJ 선·폴리선·호 치수 ───────────────────────────────────

        [CommandMethod("DAONCAD", "DMOBJ", CommandFlags.Modal)]
        public void ObjectDims()
        {
            if (SettingsDialog.Show("DMOBJ", "선·폴리선·호 치수 삽입", "선·폴리선(정점마다)·호에 정렬·호 길이 치수를 넣습니다. 원·호에 반지름·지름 치수를 더할 수 있습니다.",
                    SettingsStore.Load<DmObjSettings>("DMOBJ"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<DmObjSettings>("DMOBJ");
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n치수를 넣을 선·폴리선·호·원 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,ARC,CIRCLE") }));
            if (r.Status != PromptStatus.OK) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var d = new DmDraw(tr, s);
                double off = d.Gap1;
                void Seg(Point3d a, Point3d b)
                {
                    var u = (b - a).GetNormal();
                    var nn = new Vector3d(-u.Y, u.X, 0);
                    if (s.Side == ObjSide.Right) nn = -nn;
                    else if (s.Side == ObjSide.Auto && (nn.Y < -1e-9 || (Math.Abs(nn.Y) <= 1e-9 && nn.X > 0))) nn = -nn;
                    d.Ali(a, b, a + (b - a) / 2 + nn * off); n++;
                }
                void ArcSeg(Point3d c, double rad, Point3d a, Point3d b, Point3d mid)
                {
                    var radial = (mid - c).GetNormal();
                    var ad = d.Add(new ArcDimension(c, a, b, mid + radial * off, "", d.Style));
                    if (s.NoArcSymbol) ad.ArcSymbolType = 2;
                    n++;
                    if (s.RadiusArc) Radius(c, rad, mid);
                }
                void Radius(Point3d c, double rad, Point3d at)
                {
                    if (s.Radius == RadiusKind.None) return;
                    var dir = (at - c).GetNormal();
                    var tp = s.RadiusTextOut ? at + dir * off : c + dir * (rad * 0.5);
                    if (s.Radius == RadiusKind.Radius) { var rd = d.Add(new RadialDimension(c, at, 0, "", d.Style)); rd.TextPosition = tp; n++; }
                    else { var dd = d.Add(new DiametricDimension(at, c + (c - at), 0, "", d.Style)); dd.TextPosition = tp; n++; }
                }
                foreach (var id in r.Value.GetObjectIds())
                    switch (tr.GetObject(id, OpenMode.ForRead))
                    {
                        case Line l: Seg(l.StartPoint, l.EndPoint); break;
                        case Arc a: ArcSeg(a.Center, a.Radius, a.StartPoint, a.EndPoint, a.GetPointAtDist(a.Length / 2)); break;
                        case Circle c: if (s.RadiusCircle) Radius(c.Center, c.Radius, c.Center + new Vector3d(c.Radius, 0, 0) * 1); break;
                        case Polyline pl:
                            int segs = pl.Closed ? pl.NumberOfVertices : pl.NumberOfVertices - 1;
                            for (int i = 0; i < segs; i++)
                            {
                                var st = pl.GetSegmentType(i);
                                if (st == SegmentType.Line) { var ls = pl.GetLineSegmentAt(i); Seg(ls.StartPoint, ls.EndPoint); }
                                else if (st == SegmentType.Arc)
                                {
                                    var ca = pl.GetArcSegmentAt(i);
                                    ArcSeg(ca.Center, ca.Radius, ca.StartPoint, ca.EndPoint, pl.GetPointAtParameter(i + 0.5));
                                }
                            }
                            break;
                    }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n치수 {n}개를 그렸습니다.");
        }

        // ── DMARC 호 치수 ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "DMARC", CommandFlags.Modal)]
        public void ArcDim()
        {
            while (true)
            {
                var o = new PromptEntityOptions("\n호 또는 폴리선 호 부분 선택 [설정 변경(S)] <끝>: ") { AllowNone = true, AppendKeywordsToMessage = false };
                o.Keywords.Add("S");
                o.SetRejectMessage("\n호나 폴리선을 선택하세요.");
                o.AddAllowedClass(typeof(Arc), true);
                o.AddAllowedClass(typeof(Polyline), true);
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    SettingsDialog.Show("DMARC", "호 치수 그리기", "보조선을 방사형으로 그리고 치수선 위·아래에 호 길이·반지름(·각도)을 씁니다 (값은 문자 재지정).",
                        SettingsStore.Load<DmArcSettings>("DMARC"), new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (r.Status != PromptStatus.OK) return;
                var s = SettingsStore.Load<DmArcSettings>("DMARC");
                Point3d c, a, b; double rad, sweep;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var e = tr.GetObject(r.ObjectId, OpenMode.ForRead);
                    if (e is Arc arc) { c = arc.Center; a = arc.StartPoint; b = arc.EndPoint; rad = arc.Radius; sweep = arc.TotalAngle; }
                    else
                    {
                        var pl = (Polyline)e;
                        var pp = pl.GetClosestPointTo(Ucs(r.PickedPoint), false);
                        int i = Math.Min((int)Math.Floor(pl.GetParameterAtPoint(pp)), pl.NumberOfVertices - (pl.Closed ? 1 : 2));
                        if (pl.GetSegmentType(i) != SegmentType.Arc) { Acad.Write("\n호 부분이 아닙니다."); continue; }
                        var ca = pl.GetArcSegmentAt(i);
                        c = new Point3d(ca.Center.X, ca.Center.Y, pl.Elevation); a = ca.StartPoint; b = ca.EndPoint; rad = ca.Radius;
                        sweep = Math.Abs(ca.EndAngle - ca.StartAngle);
                    }
                }
                var p = Acad.GetPoint("치수선 위치");
                if (p == null) return;
                string Value(ArcValue v)
                {
                    switch (v)
                    {
                        case ArcValue.Length: return (s.PrefixL ?? "") + TxMath.Format(rad * sweep, s.Decimals, s.Round);
                        case ArcValue.Radius: return (s.PrefixR ?? "") + TxMath.Format(rad, s.Decimals, s.Round);
                        case ArcValue.Angle: return TxMath.Format(sweep * 180 / Math.PI, Math.Max(s.Decimals, 0), s.Round) + "%%d";
                        default: return "";
                    }
                }
                var up = Value(s.Above); var down = Value(s.Below);
                var text = (up.Length == 0 ? " " : up) + (down.Length > 0 ? "\\X" + down : "");
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var dim = new Point3AngularDimension(c, a, b, p.Value, text, Acad.Db.Dimstyle);
                    dim.SetDatabaseDefaults(Acad.Db);
                    if (!string.IsNullOrWhiteSpace(s.Layer)) { Layer.LayerDb.Ensure(tr, Acad.Db, s.Layer.Trim(), 7); dim.Layer = s.Layer.Trim(); }
                    var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                    space.AppendEntity(dim);
                    global::DaonCad.Core.AnnotationFont.Register(tr, dim, true);
                    if (!s.ExtLines) { dim.Dimse1 = true; dim.Dimse2 = true; }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
        }

        // ── DMPLINE 폴리선 치수 (선·문자로) ─────────────────────────────

        [CommandMethod("DAONCAD", "DMPLINE", CommandFlags.Modal)]
        public void PolylineDim()
        {
            ObjectId pid; Polyline src;
            while (true)
            {
                var o = new PromptEntityOptions("\n폴리선 선택 [설정 변경(S)]: ") { AppendKeywordsToMessage = false };
                o.Keywords.Add("S");
                o.SetRejectMessage("\n폴리선을 선택하세요.");
                o.AddAllowedClass(typeof(Polyline), true);
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    SettingsDialog.Show("DMPLINE", "폴리선 치수 그리기", "폴리선(또는 일부)을 띄운 선 + 보조선 + 화살표 + 길이 글자로 치수처럼 그립니다 (치수 객체 아님).",
                        SettingsStore.Load<DmPlineSettings>("DMPLINE"), new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (r.Status != PromptStatus.OK) return;
                pid = r.ObjectId;
                break;
            }
            var s = SettingsStore.Load<DmPlineSettings>("DMPLINE");
            var marks = new List<Point3d>();
            object ortho = null;
            if (s.NoOrtho) { ortho = Autodesk.AutoCAD.ApplicationServices.Core.Application.GetSystemVariable("ORTHOMODE"); Autodesk.AutoCAD.ApplicationServices.Core.Application.SetSystemVariable("ORTHOMODE", 0); }
            Point3d? lp;
            try
            {
            if (s.Mode != PlineMode.Whole)
                while (true)
                {
                    var r = Acad.Ed.GetPoint(new PromptPointOptions(marks.Count == 0 ? "\n치수 첫 번째 점: " : "\n치수 다음 점 <끝>: ") { AllowNone = marks.Count >= 2 });
                    if (r.Status != PromptStatus.OK) break;
                    marks.Add(Ucs(r.Value));
                    if (s.Mode == PlineMode.Two && marks.Count == 2) break;
                }
            if (s.Mode != PlineMode.Whole && marks.Count < 2) return;
            lp = Acad.GetPoint("치수선 위치");
            }
            finally { if (ortho != null) Autodesk.AutoCAD.ApplicationServices.Core.Application.SetSystemVariable("ORTHOMODE", ortho); }
            if (lp == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                src = (Polyline)tr.GetObject(pid, OpenMode.ForRead);
                var d = new DmDraw(tr, s);
                var pieces = new List<Curve>();
                if (s.Mode == PlineMode.Whole) pieces.Add((Curve)src.Clone());
                else
                {
                    var prm = marks.Select(m => src.GetParameterAtPoint(src.GetClosestPointTo(m, false))).OrderBy(x => x).ToList();
                    pieces.AddRange(Between(src, prm));
                }
                var cd = new CoordDraw(tr);
                double h = d.TextH, asz = d.StyleRec.Dimasz * (d.StyleRec.Dimscale > 0 ? d.StyleRec.Dimscale : 1);
                double dist = pieces.Count > 0 ? lp.Value.DistanceTo(pieces[0].GetClosestPointTo(lp.Value, false)) : 0;
                foreach (var pc in pieces) DrawPiece(tr, cd, pc, lp.Value, dist, h, asz, d.StyleRec.Dimdec, s.Layer);
                if (s.Mode == PlineMode.Multi && s.Total && pieces.Count > 1)
                {
                    var prm = marks.Select(m => src.GetParameterAtPoint(src.GetClosestPointTo(m, false))).OrderBy(x => x).ToList();
                    foreach (var whole in Between(src, new List<double> { prm.First(), prm.Last() }))
                    {
                        DrawPiece(tr, cd, whole, lp.Value, dist + s.TotalMul * h, h, asz, d.StyleRec.Dimdec, s.Layer);
                        whole.Dispose();
                    }
                }
                foreach (var pc in pieces) pc.Dispose();
                if (s.Group) TxDraw.Group(tr, cd.Made, "다온CAD 폴리선 치수");
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n폴리선 치수 {pieces.Count}개를 그렸습니다.");
            }
        }

        /// <summary>정렬한 매개변수들 사이 조각들 (처음 ~ 끝 매개변수 안쪽 조각만)</summary>
        private static List<Curve> Between(Curve src, List<double> prm)
        {
            var res = new List<Curve>();
            foreach (Curve c in src.GetSplitCurves(new DoubleCollection(prm.ToArray())))
            {
                double mid = src.GetParameterAtPoint(src.GetClosestPointTo(c.GetPointAtDist(c.GetDistanceAtParameter(c.EndParam) / 2), false));
                if (mid > prm.First() + 1e-9 && mid < prm.Last() - 1e-9) res.Add(c); else c.Dispose();
            }
            return res;
        }

        private static void DrawPiece(Transaction tr, CoordDraw cd, Curve piece, Point3d side, double dist, double h, double asz, int dec, string layer)
        {
            Curve off = null;
            foreach (var sign in new[] { 1.0, -1.0 })
            {
                DBObjectCollection oc;
                try { oc = piece.GetOffsetCurves(sign * dist); } catch (Autodesk.AutoCAD.Runtime.Exception) { continue; }
                if (oc.Count == 0) continue;
                var c = (Curve)oc[0];
                if (off == null || c.GetClosestPointTo(side, false).DistanceTo(side) < off.GetClosestPointTo(side, false).DistanceTo(side)) { off?.Dispose(); off = c; }
                else c.Dispose();
            }
            if (off == null) return;
            cd.Add(off, layer);
            var ext = h * 0.3;
            void Ext(Point3d a, Point3d b) { var v = b - a; if (v.Length > 1e-9) cd.Line(a, b + v.GetNormal() * ext, layer); }
            Ext(piece.StartPoint, off.StartPoint);
            Ext(piece.EndPoint, off.EndPoint);
            double len = piece.GetDistanceAtParameter(piece.EndParam);
            var t0 = off.GetFirstDerivative(off.StartParam).GetNormal();
            var t1 = off.GetFirstDerivative(off.EndParam).GetNormal();
            cd.Arrow(off.StartPoint, t0, asz, layer);
            cd.Arrow(off.EndPoint, -t1, asz, layer);
            double olen = off.GetDistanceAtParameter(off.EndParam);
            var mp = off.GetPointAtDist(olen / 2);
            var tm = off.GetFirstDerivative(off.GetParameterAtPoint(mp)).GetNormal();
            double ang = TxGeom.Readable(Math.Atan2(tm.Y, tm.X));
            var pieceMid = piece.GetPointAtDist(len / 2);
            var outward = (mp - pieceMid).Length > 1e-9 ? (mp - pieceMid).GetNormal() : new Vector3d(-Math.Sin(ang), Math.Cos(ang), 0);
            var up = new Vector3d(-Math.Sin(ang), Math.Cos(ang), 0);
            var vm = up.DotProduct(outward) >= 0 ? TextVerticalMode.TextBottom : TextVerticalMode.TextTop;
            cd.Text(TxMath.Format(len, dec), mp + outward * (h * 0.4), h, 1, null, layer, TextHorizontalMode.TextCenter, vm, ang);
        }

        // ── DMISO 등각 치수 ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "DMISO", CommandFlags.Modal)]
        public void Iso()
        {
            int n = 0;
            while (true)
            {
                var p1 = Acad.GetPoint("치수 첫 번째 원점 <끝>");
                if (p1 == null) break;
                var p2 = Acad.GetPoint("치수 두 번째 원점", p1);
                if (p2 == null) break;
                var lp = Acad.GetPoint("치수선 위치 (보조선 방향으로)", p2);
                if (lp == null) break;
                var dir = p2.Value - p1.Value;
                if (dir.Length < 1e-9) continue;
                var v = lp.Value - p2.Value;
                // 등각 축 30°·90°·150° 중 치수 방향과 다른 것 가운데 지정 방향에 가장 가까운 축
                var axes = new[] { 30.0, 90.0, 150.0 }.Select(a => new Vector3d(Math.Cos(a * Math.PI / 180), Math.Sin(a * Math.PI / 180), 0))
                    .Where(a => Math.Abs(a.CrossProduct(dir.GetNormal()).Z) > 0.2).ToList();
                var axis = axes.OrderByDescending(a => Math.Abs(a.DotProduct(v))).First();
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var d = new DmDraw(tr, null);
                    // 보조선 기울기는 치수를 넣기 전에 정한다
                    var rd = d.Rot(Math.Atan2(dir.Y, dir.X), p1.Value, p2.Value, lp.Value);
                    // 보조선 기울기는 치수선 방향에서 잰 각도로 넣는다 (90° = 수직 = 기울기 없음)
                    rd.Oblique = Math.Atan2(axis.Y, axis.X) - Math.Atan2(dir.Y, dir.X);
                    rd.RecomputeDimensionBlock(true);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                n++;
            }
            Acad.Write($"\n등각 치수 {n}개를 그렸습니다.");
        }

        // ── DMABOVE 치수 위·아래 문자 ─────────────────────────────────

        [CommandMethod("DAONCAD", "DMABOVE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void AboveBelow()
        {
            var im = Acad.Ed.SelectImplied();
            var k = SettingsDialog.Show("DMABOVE", "치수 위·아래 문자 표기", "치수 위·아래·머리말·꼬리말에 문자를 넣거나 치수 값을 다른 문자로 바꿉니다.",
                SettingsStore.Load<DmAboveSettings>("DMABOVE"), new[] { new DialogAction("run", "적용"), new DialogAction("restore", "치수 값 복원") });
            if (k == null) return;
            var s = SettingsStore.Load<DmAboveSettings>("DMABOVE");
            ObjectId[] ids;
            if (im.Status == PromptStatus.OK) ids = im.Value.GetObjectIds();
            else
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n치수 선택: " }, DmCore.Dims);
                if (r.Status != PromptStatus.OK) return;
                ids = r.Value.GetObjectIds();
            }
            var main = (s.Prefix ?? "") + (string.IsNullOrEmpty(s.Replace) ? "<>" : s.Replace) + (s.Suffix ?? "");
            var upper = string.IsNullOrEmpty(s.Above) ? main : s.Above + "\\P" + main;
            var text = string.IsNullOrEmpty(s.Below) ? upper : upper + "\\X" + s.Below;
            if (text == "<>") text = "";
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids) ((Dimension)tr.GetObject(id, OpenMode.ForWrite)).DimensionText = k == "restore" ? "" : text;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n치수 {ids.Length}개 문자를 바꿨습니다.");
        }

        // ── DMEQTXT 등분 간격 표기 ───────────────────────────────────

        [CommandMethod("DAONCAD", "DMEQTXT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void EqualText()
        {
            var s = SettingsStore.Load<DmEqualSettings>("DMEQTXT");
            ObjectId[] ids;
            while (true)
            {
                var kw = DmCore.Pick("등분 간격을 표기할 치수 선택", out ids, true,
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, s.Texts ? "DIMENSION,TEXT,MTEXT" : "DIMENSION") }));
                if (kw == "S")
                {
                    SettingsDialog.Show("DMEQTXT", "치수 문자 등분 간격 표기", "치수 값을 간격으로 나눠 4@250=1000 형식으로 씁니다. 작은 치수는 위·아래로 나눕니다.", s, new[] { new DialogAction("ok", "확인") });
                    s = SettingsStore.Load<DmEqualSettings>("DMEQTXT");
                    continue;
                }
                if (ids == null) return;
                break;
            }
            var step = Acad.GetDouble("등분 간격", s.Last, false);
            if (step == null || step <= 0) return;
            s.Last = step.Value; SettingsStore.Save("DMEQTXT", s);
            int n = 0, skip = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    if (e is Dimension d)
                    {
                        var ov = d.DimensionText;
                        double len = !string.IsNullOrEmpty(ov) && !ov.Contains("<>") && double.TryParse(ov.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : d.Measurement;
                        var t = DmMath.EqualText(len, step.Value, s.Mark, s.Total, s.RoundUp, s.Thousands, s.Spaces);
                        if (t == null) { skip++; continue; }
                        d.DimensionText = t;
                        var l = Lin.Of(d);
                        if (s.Split && s.Total && l != null && DmCore.TextWidth(d) > l.Length)
                            d.DimensionText = DmMath.EqualText(len, step.Value, s.Mark, true, s.RoundUp, s.Thousands, s.Spaces, true);
                        n++;
                    }
                    else
                    {
                        var val = TxMath.Value(TxCore.Get(e) ?? "", new NumRule());
                        var t = val == null ? null : DmMath.EqualText(val.Value, step.Value, s.Mark, s.Total, s.RoundUp, s.Thousands, s.Spaces);
                        if (t == null) { skip++; continue; }
                        TxCore.Set(e, t);
                        n++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n{n}개를 등분 표기했습니다." + (skip > 0 ? $" 나눠지지 않는 {skip}개는 그대로입니다." : ""));
        }

        // ── DMMLW 여러 줄 폭 치수 ────────────────────────────────────

        [CommandMethod("DAONCAD", "DMMLW", CommandFlags.Modal)]
        public void MlineWidth()
        {
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n폭 치수를 넣을 여러 줄(MLINE) 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "MLINE") }));
            if (r.Status != PromptStatus.OK) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var d = new DmDraw(tr, null);
                foreach (var id in r.Value.GetObjectIds())
                {
                    var ml = (Mline)tr.GetObject(id, OpenMode.ForRead);
                    var st = (MlineStyle)tr.GetObject(ml.Style, OpenMode.ForRead);
                    if (st.Elements.Count == 0) continue;
                    var offs = Enumerable.Range(0, st.Elements.Count).Select(i => st.Elements[i].Offset * ml.Scale).ToList();
                    double hi = offs.Max(), lo = offs.Min();
                    double shift = ml.Justification == MlineJustification.Top ? -hi : ml.Justification == MlineJustification.Bottom ? -lo : 0;
                    int segs = ml.NumberOfVertices - 1 + (ml.IsClosed ? 1 : 0);
                    for (int i = 0; i < segs; i++)
                    {
                        var a = ml.VertexAt(i); var b = ml.VertexAt((i + 1) % ml.NumberOfVertices);
                        var u = b - a;
                        if (u.Length < 1e-9) continue;
                        var nn = new Vector3d(-u.Y, u.X, 0).GetNormal();
                        var mid = a + u / 2;
                        var pa = mid + nn * (hi + shift); var pb = mid + nn * (lo + shift);
                        d.Ali(pa, pb, pa);
                        n++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n폭 치수 {n}개를 그렸습니다.");
        }

        // ── DMGRID 행·열 번호 ───────────────────────────────────────

        [CommandMethod("DAONCAD", "DMGRID", CommandFlags.Modal)]
        public void GridNumbers()
        {
            if (SettingsDialog.Show("DMGRID", "행·열 번호 넣기", "고른 수평(또는 수직) 선·치수의 위치마다 원 안에 행·열 번호(숫자·영문 증분)를 그립니다.",
                    SettingsStore.Load<DmGridSettings>("DMGRID"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<DmGridSettings>("DMGRID");
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n수평 또는 수직 기준 선·치수만 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, s.Base == GridBase.Dim ? "DIMENSION" : "LINE,LWPOLYLINE") }));
            if (r.Status != PromptStatus.OK) return;
            var o = Acad.GetPoint("번호 원점");
            if (o == null) return;
            var dp = Acad.GetPoint("그릴 방향 점", o);
            if (dp == null) return;
            var xs = new List<double>(); var ys = new List<double>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in r.Value.GetObjectIds())
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    if (s.Base == GridBase.Line && !TxEdit.NameLike(e.Layer, s.Layers)) continue;
                    if (e is Curve c && !(e is Polyline pl0 && pl0.NumberOfVertices > 2))
                    {
                        var v = c.EndPoint - c.StartPoint;
                        if (Math.Abs(v.X) < Math.Abs(v.Y)) xs.Add((c.StartPoint.X + c.EndPoint.X) / 2); else ys.Add((c.StartPoint.Y + c.EndPoint.Y) / 2);
                    }
                    else if (e is Dimension d && Lin.Of(d) is Lin l)
                    {
                        bool horizontal = Math.Abs(l.U.X) >= Math.Abs(l.U.Y);
                        foreach (var p in new[] { l.X1, l.X2 }) if (horizontal) xs.Add(p.X); else ys.Add(p.Y);
                    }
                }
            }
            double h = s.Height;
            bool columns = xs.Count >= ys.Count;
            var keys = DmMath.Distinct(columns ? xs : ys, h * 1e-4);
            if (columns ? s.RightToLeft : !s.BottomUp) keys.Reverse();
            if (keys.Count == 0) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var cd = new CoordDraw(tr);
                double sign = columns ? (dp.Value.Y >= o.Value.Y ? 1 : -1) : (dp.Value.X >= o.Value.X ? 1 : -1);
                for (int i = 0; i < keys.Count; i++)
                {
                    double k = keys[i];
                    Point3d P(double along) => columns ? new Point3d(k, o.Value.Y + sign * along, 0) : new Point3d(o.Value.X + sign * along, k, 0);
                    cd.Line(P(s.H * h), P((s.H + s.L) * h), s.Layer);
                    var c = P((s.H + s.L) * h + s.D * h / 2);
                    cd.Add(new Circle(c, Vector3d.ZAxis, s.D * h / 2), s.Layer);
                    cd.Text((s.Prefix ?? "") + DmMath.NextLabel(s.Start, i), c, h, 1, s.Style, s.Layer);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n번호 {keys.Count}개를 그렸습니다.");
        }

        // ── DMLEADER 간편 지시선 ─────────────────────────────────────

        [CommandMethod("DAONCAD", "DMLEADER", CommandFlags.Modal)]
        public void EasyLeader()
        {
            if (SettingsDialog.Show("DMLEADER", "간편 지시선 그리기", "입력해 둔 내용(최대 3줄)으로 선·문자 지시선을 반복해 그립니다. 방향점 쪽으로 연결선과 문자가 놓입니다.",
                    SettingsStore.Load<DmLeaderSettings>("DMLEADER"), new[] { new DialogAction("run", "그리기") }) == null) return;
            var s = SettingsStore.Load<DmLeaderSettings>("DMLEADER");
            var lines = new[] { (s.Use1, s.Text1), (s.Use2, s.Text2), (s.Use3, s.Text3) }.Where(x => x.Item1 && !string.IsNullOrEmpty(x.Item2)).Select(x => x.Item2).ToList();
            if (lines.Count == 0) { Acad.Write("\n쓸 문자를 하나 이상 넣어야 합니다."); return; }
            double k = s.Scale > 0 ? s.Scale : 1, h = s.Height * k;
            int n = 0;
            while (true)
            {
                var p0 = Acad.GetPoint("지시선 시작점 <끝>");
                if (p0 == null) break;
                var p1 = Acad.GetPoint("지시선 다음 점", p0);
                if (p1 == null) break;
                var pt1 = p1.Value;
                if (s.FixAngle)
                {
                    var dir = new Vector3d(Math.Cos(s.Angle * Math.PI / 180), Math.Sin(s.Angle * Math.PI / 180), 0);
                    if ((pt1 - p0.Value).DotProduct(dir) < 0) dir = -dir;
                    pt1 = p0.Value + dir * Math.Abs((pt1 - p0.Value).DotProduct(dir));
                }
                var dp = Acad.GetPoint("문자 방향점", pt1);
                if (dp == null) break;
                double side = dp.Value.X >= pt1.X ? 1 : -1;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var cd = new CoordDraw(tr);
                    cd.Line(p0.Value, pt1, s.Layer);
                    var texts = lines.Select(t => cd.Text(t, Point3d.Origin, h, s.Width, s.Style, s.Layer, TextHorizontalMode.TextLeft, TextVerticalMode.TextBase)).ToList();
                    double w = texts.Max(t => TxCore.Width(t));
                    double gap = s.Gap * h;
                    if (s.Above)
                    {
                        var end = pt1 + new Vector3d(side * (w + gap * 2), 0, 0);
                        cd.Line(pt1, end, s.Layer);
                        double x0 = side > 0 ? pt1.X + gap : end.X + gap;
                        for (int i = 0; i < texts.Count; i++)
                            Place(texts[texts.Count - 1 - i], new Point3d(x0, pt1.Y + gap + i * h * 1.6, 0));
                    }
                    else
                    {
                        var end = pt1 + new Vector3d(side * s.Land * h, 0, 0);
                        cd.Line(pt1, end, s.Layer);
                        double top = (texts.Count - 1) * h * 1.6 / 2;
                        for (int i = 0; i < texts.Count; i++)
                        {
                            double x = side > 0 ? end.X + gap : end.X - gap - TxCore.Width(texts[i]);
                            Place(texts[i], new Point3d(x, end.Y + top - i * h * 1.6 - h / 2, 0));
                        }
                    }
                    if (s.Arrow == LeaderArrow.Arrow) cd.Arrow(p0.Value, pt1 - p0.Value, s.ArrowSize * k, s.Layer);
                    else if (s.Arrow == LeaderArrow.Dot) cd.Add(TxWriteCommands.Dot(p0.Value, s.ArrowSize * k), s.Layer);
                    if (s.Group) TxDraw.Group(tr, cd.Made, "다온CAD 지시선");
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                n++;
            }
            Acad.Write($"\n지시선 {n}개를 그렸습니다.");
        }

        private static void Place(DBText t, Point3d at)
        {
            t.HorizontalMode = TextHorizontalMode.TextLeft;
            t.VerticalMode = TextVerticalMode.TextBase;
            t.Position = at;
            t.AdjustAlignment(t.Database);
        }

        // ── DMAUTOSC 도곽 인식 자동 축척 ───────────────────────────────

        [CommandMethod("DAONCAD", "DMAUTOSC", CommandFlags.Modal)]
        public void AutoScale()
        {
            string k;
            if (!Acad.IsConsole)
            {
                var s0 = SettingsStore.Load<DmAutoScaleSettings>("DMAUTOSC");
                var on = AutoScaler.On(Acad.Db);
                var act = SettingsDialog.Show("DMAUTOSC", "도곽 인식 자동 치수 축척",
                    "켜 두면 새로 그리는 치수·지시선은 들어 있는 도곽 축척으로, 선은 선종류 축척을 맞춥니다. 도곽 블록 이름을 넣으세요.",
                    s0, on ? new[] { new DialogAction("O", "설정 적용 켜기"), new DialogAction("F", "끄기") }
                           : new[] { new DialogAction("O", "켜기") });
                if (act == null) return;
                k = act;
            }
            else
            {
                var kAsk = Acad.AskKeyword($"도곽 인식 자동 치수 축척 [켜기(O)/끄기(F)/설정(S)] <{(AutoScaler.On(Acad.Db) ? "끄기" : "켜기")}>: ",
                    new[] { "O", "F", "S" }, AutoScaler.On(Acad.Db) ? "F" : "O");
                if (kAsk == null) return;
                if (kAsk == "S")
                {
                    SettingsDialog.Show("DMAUTOSC", "도곽 인식 자동 치수 축척", "켜 두면 새로 그리는 치수·지시선은 들어 있는 도곽 축척으로, 선은 선종류 축척을 맞춥니다. 도곽 블록 이름을 넣으세요.",
                        SettingsStore.Load<DmAutoScaleSettings>("DMAUTOSC"), new[] { new DialogAction("ok", "확인") });
                    return;
                }
                k = kAsk;
            }
            if (k == "F") { AutoScaler.Stop(Acad.Db); Acad.Write("\n자동 치수 축척을 껐습니다."); return; }
            var s = SettingsStore.Load<DmAutoScaleSettings>("DMAUTOSC");
            double? fixedScale = null;
            if (s.Mode == AutoScaleMode.Pick)
            {
                var o = new PromptEntityOptions("\n축척을 가져올 도곽(블록) 선택: ");
                o.SetRejectMessage("\n블록을 선택하세요.");
                o.AddAllowedClass(typeof(BlockReference), false);
                var r = Acad.Ed.GetEntity(o);
                if (r.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    fixedScale = Math.Abs(((BlockReference)tr.GetObject(r.ObjectId, OpenMode.ForRead)).ScaleFactors.X) * (s.Ratio > 0 ? s.Ratio : 1);
            }
            else if (TxGeom.SplitList(s.Frames).Count == 0) { Acad.Write("\n도곽 블록 이름을 설정(S)에서 넣어야 합니다."); return; }
            AutoScaler.Start(Acad.Doc, s, fixedScale);
            Acad.Write(fixedScale != null ? $"\n자동 축척 켬: 모든 새 객체 축척 {fixedScale:0.###}" : $"\n자동 축척 켬: 도곽 '{s.Frames}' 안의 새 객체");
        }
    }

    /// <summary>도면에 새로 생기는 치수·지시선·선의 축척을 도곽에 맞춘다 (명령이 끝날 때 처리)</summary>
    internal static class AutoScaler
    {
        private sealed class State
        {
            public DmAutoScaleSettings S; public double? Fixed; public readonly List<ObjectId> Pending = new List<ObjectId>();
            public ObjectEventHandler Added; public Autodesk.AutoCAD.ApplicationServices.CommandEventHandler Ended;
        }

        private static readonly Dictionary<Database, State> States = new Dictionary<Database, State>();

        public static bool On(Database db) => States.ContainsKey(db);

        public static void Start(Autodesk.AutoCAD.ApplicationServices.Document doc, DmAutoScaleSettings s, double? fixedScale)
        {
            Stop(doc.Database);
            var st = new State { S = s, Fixed = fixedScale };
            st.Added = (o, e) => { if (e.DBObject is Entity) st.Pending.Add(e.DBObject.ObjectId); };
            st.Ended = (o, e) => Process(doc, st);
            doc.Database.ObjectAppended += st.Added;
            doc.CommandEnded += st.Ended;
            States[doc.Database] = st;
        }

        public static void Stop(Database db)
        {
            if (!States.TryGetValue(db, out var st)) return;
            db.ObjectAppended -= st.Added;
            var doc = AcApp.DocumentManager.Cast<Autodesk.AutoCAD.ApplicationServices.Document>().FirstOrDefault(d => d.Database == db);
            if (doc != null) doc.CommandEnded -= st.Ended;
            States.Remove(db);
        }

        private static void Process(Autodesk.AutoCAD.ApplicationServices.Document doc, State st)
        {
            if (st.Pending.Count == 0) return;
            var ids = st.Pending.ToList();
            st.Pending.Clear();
            try
            {
                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    var frames = new Dictionary<ObjectId, List<(Extents3d x, double scale)>>();
                    foreach (var id in ids)
                    {
                        if (id.IsErased || !id.IsValid) continue;
                        var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        if (e == null) continue;
                        bool dim = e is Dimension, ld = e is Leader || e is MLeader, line = e is Line || e is Polyline || e is Polyline2d || e is Polyline3d || e is Arc || e is Circle || e is Ellipse || e is Mline;
                        if (!(dim && st.S.Dims || ld && st.S.Leaders || line && st.S.Lines)) continue;
                        double? scale = st.Fixed;
                        if (scale == null)
                        {
                            if (!frames.TryGetValue(e.OwnerId, out var list)) frames[e.OwnerId] = list = Frames(tr, e.OwnerId, st.S);
                            Point3d c;
                            try { var x = e.GeometricExtents; c = x.MinPoint + (x.MaxPoint - x.MinPoint) / 2; } catch (Autodesk.AutoCAD.Runtime.Exception) { continue; }
                            var hit = list.Where(f => c.X >= f.x.MinPoint.X && c.X <= f.x.MaxPoint.X && c.Y >= f.x.MinPoint.Y && c.Y <= f.x.MaxPoint.Y)
                                .OrderBy(f => (f.x.MaxPoint.X - f.x.MinPoint.X) * (f.x.MaxPoint.Y - f.x.MinPoint.Y)).Select(f => (double?)f.scale).FirstOrDefault();
                            scale = hit;
                        }
                        if (scale == null || scale <= 0) continue;
                        e.UpgradeOpen();
                        switch (e)
                        {
                            case Dimension d: d.Dimscale = scale.Value; break;
                            case Leader l: l.Dimscale = scale.Value; break;
                            case MLeader m: m.Scale = scale.Value; break;
                            default: e.LinetypeScale = scale.Value; break;
                        }
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            catch (System.Exception ex) { doc.Editor.WriteMessage($"\n[다온CAD] 자동 축척 처리 실패: {ex.Message}"); }
        }

        private static List<(Extents3d x, double scale)> Frames(Transaction tr, ObjectId spaceId, DmAutoScaleSettings s)
        {
            var res = new List<(Extents3d, double)>();
            var sp = (BlockTableRecord)tr.GetObject(spaceId, OpenMode.ForRead);
            foreach (ObjectId id in sp)
            {
                if (id.ObjectClass.DxfName != "INSERT") continue;
                var br = (BlockReference)tr.GetObject(id, OpenMode.ForRead);
                var name = br.IsDynamicBlock ? ((BlockTableRecord)tr.GetObject(br.DynamicBlockTableRecord, OpenMode.ForRead)).Name : br.Name;
                if (!TxEdit.NameLike(name, s.Frames)) continue;
                try { res.Add((br.GeometricExtents, Math.Abs(br.ScaleFactors.X) * (s.Ratio > 0 ? s.Ratio : 1))); } catch (Autodesk.AutoCAD.Runtime.Exception) { }
            }
            return res;
        }
    }
}

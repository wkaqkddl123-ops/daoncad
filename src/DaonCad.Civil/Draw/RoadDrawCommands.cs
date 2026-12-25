using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Alignment;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Draw.RoadDrawCommands))]

namespace DaonCad.Civil.Draw
{
    public enum CrossDirKind
    {
        [Label("직각")] Right,
        [Label("사각 (실행 중 사각 기준점 지정)")] Skew,
    }

    public sealed class RdCrossSettings
    {
        [Setting("그리기 방향", "횡단보도 규격", Order = -32, Radio = true)]
        public CrossDirKind Direction { get; set; } = CrossDirKind.Right;

        [Setting("횡단보도 폭 W (m)", "횡단보도 규격", Order = -30, Options = "3.0,4.0,5.0,6.0,8.0")]
        public double Width { get; set; } = 4.0;

        [Setting("줄무늬 도색 폭 (m)", "횡단보도 규격", Order = -25)]
        public double StripeWidth { get; set; } = 0.45;

        [Setting("줄무늬 빈칸 간격 (m)", "횡단보도 규격", Order = -25)]
        public double GapWidth { get; set; } = 0.45;

        [Setting("양방향 구분 폭 (m, 폭이 이 값 이상이면 2등분 · 0=안 함)", "횡단보도 규격", Order = -24, Options = "6.0,0")]
        public double TwoWayMinWidth { get; set; } = 6.0;

        [Setting("양방향 사이 간격 (m, 0 또는 0.45~0.5)", "횡단보도 규격", Order = -24, Options = "0,0.45,0.5")]
        public double TwoWayGap { get; set; } = 0.5;

        [Setting("솔리드 해치 채우기 (해제 = 경계 선만)", "작도 옵션", Order = -15)]
        public bool FillSolid { get; set; } = true;

        [Setting("보행자 유도 화살표", "작도 옵션", Order = -15)]
        public bool HighPlateau { get; set; }

        [Setting("일방향도 시·종점 화살표", "작도 옵션", Order = -14, EnableIf = "HighPlateau")]
        public bool OneWayArrow { get; set; }

        [Setting("선택한 길어깨 선들까지 노면표시 연장/축소", "작도 옵션", Order = -14)]
        public bool ExtendToLines { get; set; }

        [Setting("횡단보도 그룹으로 묶기", "작도 옵션", Order = -13)]
        public bool MakeGroup { get; set; }

        [Setting("도면 축척", "작도 옵션", Order = -10, Options = "1000,500,200,100,1")]
        public double Scale { get; set; } = 1000.0;

        [Setting("레이어", "작도 옵션", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-도로-횡단보도";

        [Setting("자전거 횡단도 폭 (m, 0=없음)", "자전거 횡단도", Order = -5)]
        public double BikeWidth { get; set; }

        [Setting("이 폭 이상이면 2등분 중앙 점선 (m)", "자전거 횡단도", Order = -4)]
        public double BikeSplitWidth { get; set; } = 3.0;

        [Setting("횡단보도와 자전거 횡단도 구분선", "자전거 횡단도", Order = -4)]
        public bool BikeDivider { get; set; } = true;
    }

    public enum HumpKind
    {
        [Label("일반 과속방지턱")] General,
        [Label("어린이 보호구역 (30km 표지 포함, 도로 왼쪽 점부터)")] School30,
    }

    public sealed class RdHumpSettings
    {
        [Setting("형상", "방지턱 규격", Order = -32, Radio = true)]
        public HumpKind Kind { get; set; } = HumpKind.General;

        [Setting("방지턱 설치 길이 L (m)", "방지턱 규격", Order = -30, Options = "3.6,2.0,1.5")]
        public double Length { get; set; } = 3.6;

        [Setting("빗금 도색 폭 (m)", "방지턱 규격", Order = -25)]
        public double BandWidth { get; set; } = 0.50;

        [Setting("솔리드 해치 채우기 (해제 = 경계 선만)", "작도 옵션", Order = -15)]
        public bool FillSolid { get; set; } = true;

        [Setting("도색 색상 (ACI, 2 = 황색)", "작도 옵션", Order = -14, Options = "2,30,7,3,1")]
        public int PaintAci { get; set; } = 2;

        [Setting("백색 도색 부분도 해치", "작도 옵션", Order = -14, EnableIf = "FillSolid")]
        public bool WhiteHatch { get; set; }

        [Setting("그룹으로 묶기", "작도 옵션", Order = -13)]
        public bool MakeGroup { get; set; }

        [Setting("도면 축척", "작도 옵션", Order = -10, Options = "1000,500,200,100,1")]
        public double Scale { get; set; } = 1000.0;

        [Setting("레이어", "작도 옵션", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-도로-과속방지턱";
    }

    public sealed class RdChevronSettings
    {
        [Setting("두 차선 선택해 중심·폭 자동 계산 (해제 = 시·종점 노즈 폭 사용)", "갈매기 제원", Order = -32)]
        public bool UseLanes { get; set; } = true;

        [Setting("시점 노즈 폭 (m)", "갈매기 제원", Order = -30)]
        public double StartWidth { get; set; } = 0.75;

        [Setting("종점 노즈 폭 (m)", "갈매기 제원", Order = -30)]
        public double EndWidth { get; set; } = 3.50;

        [Setting("도색 사이 간격 (m, 선 간격 1.00 + 도색 폭 0.45)", "갈매기 제원", Order = -25)]
        public double Spacing { get; set; } = 1.45;

        [Setting("선 두께 (m, 0=두께 없음)", "갈매기 제원", Order = -20)]
        public double LineWidth { get; set; } = 0.45;

        [Setting("도면 축척", "작도 옵션", Order = -10, Options = "1000,500,200,100,1")]
        public double Scale { get; set; } = 1000.0;

        [Setting("레이어", "작도 옵션", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-도로-갈매기표시";
    }

    public sealed class RdTaperSettings
    {
        [Setting("배치 방향 (+1=좌측, -1=우측)", "테이퍼 제원", Order = -30, Options = "1,-1")]
        public int Side { get; set; } = -1;

        [Setting("시점 이격 폭 W1 (m)", "테이퍼 제원", Order = -25)]
        public double StartOffset { get; set; } = 3.25;

        [Setting("종점 이격 폭 W2 (m)", "테이퍼 제원", Order = -25)]
        public double EndOffset { get; set; } = 6.50;

        [Setting("테이퍼 완화 연장 L (m)", "테이퍼 제원", Order = -20)]
        public double TaperLength { get; set; } = 60.0;

        [Setting("좌회전 대기차로 연장 Ls (m, 0=없음)", "테이퍼 제원", Order = -20)]
        public double PocketLength { get; set; } = 30.0;

        [Setting("추가 차로 폭 (m, 0=없음 · 변화 구간 바깥에 선 하나 더)", "테이퍼 제원", Order = -18)]
        public double ExtraLaneWidth { get; set; }

        [Setting("선형 진행 방향 확인 [예/아니오]", "작도 옵션", Order = -16)]
        public bool ConfirmDirection { get; set; } = true;

        [Setting("S자(3차곡선) 완화 보간 적용", "작도 옵션", Order = -15)]
        public bool SmoothS { get; set; } = true;

        [Setting("계산 분할 간격 (m)", "작도 옵션", Order = -10)]
        public double Step { get; set; } = 1.0;

        [Setting("레이어", "작도 옵션", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-도로-테이퍼";
    }

    public enum GuideColorKind
    {
        [Label("분홍 (다차로/분기점 기본)")] Pink,
        [Label("연두 (녹색 유도선)")] LightGreen,
        [Label("하늘/청색 (버스·지하차도)")] CyanBlue,
        [Label("노랑")] Yellow,
        [Label("주황")] Orange,
    }

    public enum GuideRunMode
    {
        [Label("선택한 선 전체")] Whole,
        [Label("선택한 선의 지정 구간만")] Segment,
        [Label("지정한 점에 갈매기 하나만")] SingleChevron,
    }

    public enum GuideMarkKind
    {
        [Label("표시 없음 (실선)")] None,
        [Label("표시 간격마다 갈매기")] Interval,
        [Label("표시 없이 점선")] Dashed,
    }

    public sealed class RdColorSettings
    {
        [Setting("실행 방식", "유도선 설정", Order = -32, Radio = true)]
        public GuideRunMode RunMode { get; set; } = GuideRunMode.Whole;

        [Setting("유도선 색상", "유도선 설정", Order = -30, Radio = true)]
        public GuideColorKind ColorKind { get; set; } = GuideColorKind.Pink;

        [Setting("유도선 폭 (m)", "유도선 설정", Order = -25, Options = "0.45,0.50,1.00,1.50")]
        public double WidthM { get; set; } = 0.50;

        [Setting("갈매기·점선", "갈매기", Order = -22, Radio = true)]
        public GuideMarkKind MarkKind { get; set; } = GuideMarkKind.None;

        [Setting("갈매기 표시 간격 (m)", "갈매기", Order = -21, Options = "5,10,15,20,30")]
        public double ChevronInterval { get; set; } = 10.0;

        [Setting("갈매기 폭 (m, 기준 0.4)", "갈매기", Order = -21)]
        public double ChevronWidth { get; set; } = 0.40;

        [Setting("첫 갈매기 시작 위치 (m, 0 = 표시 간격)", "갈매기", Order = -21)]
        public double ChevronStart { get; set; }

        [Setting("점선 도색 길이 (m)", "갈매기", Order = -20)]
        public double DashPaint { get; set; } = 3.0;

        [Setting("점선 빈 길이 (m)", "갈매기", Order = -20)]
        public double DashGap { get; set; } = 3.0;

        [Setting("선 방향 반대로 (끝점 쪽을 시작으로)", "작도 옵션", Order = -16)]
        public bool ReverseDir { get; set; }

        [Setting("갈매기 표시 그룹으로 묶기", "작도 옵션", Order = -16)]
        public bool GroupChevrons { get; set; }

        [Setting("원본 선 삭제", "작도 옵션", Order = -15)]
        public bool DeleteOriginal { get; set; }

        [Setting("도면 축척", "작도 옵션", Order = -10, Options = "1000,500,200,100,1")]
        public double Scale { get; set; } = 1000.0;

        [Setting("레이어", "작도 옵션", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-도로-유도선";
    }

    public enum InletPlaceMode
    {
        [Label("선형 전체 (시점부터 배치 간격)")] Whole,
        [Label("지정 간격 (구간 시·종점 지정, 반복)")] FixedInterval,
        [Label("배치 간격 실행 중 입력 (구간마다)")] RuntimeInterval,
        [Label("사용자 지정 측점에 배치")] UserPoints,
    }

    public enum InletSide
    {
        [Label("좌·우 양쪽")] Both,
        [Label("좌측만")] Left,
        [Label("우측만")] Right,
    }

    public sealed class RdInletSettings
    {
        [Setting("배치 방식", "배치 설정", Order = -32, Radio = true)]
        public InletPlaceMode Mode { get; set; } = InletPlaceMode.Whole;

        [Setting("배치 위치", "배치 설정", Order = -31, Radio = true)]
        public InletSide Side { get; set; } = InletSide.Both;

        [Setting("배치 간격 (m)", "배치 설정", Order = -30, Options = "20,25,30,40,50")]
        public double Interval { get; set; } = 30.0;

        [Setting("중심선 이격거리 (m)", "배치 설정", Order = -25)]
        public double Offset { get; set; } = 4.0;

        [Setting("길어깨 레이어 (쉼표 구분 · 비우면 중심선 이격거리로 배치)", "배치 설정", Order = -24, Pick = PickKind.Layer)]
        public string ShoulderLayers { get; set; } = "";

        [Setting("사용자 지정 블록 이름 (비우면 표준 심볼 · 기준점 = 아래)", "심볼 제원", Order = -16)]
        public string BlockName { get; set; } = "";

        [Setting("집수정 가로 길이 (m)", "심볼 제원", Order = -15)]
        public double BoxLength { get; set; } = 1.0;

        [Setting("집수정 세로 폭 (m)", "심볼 제원", Order = -15)]
        public double BoxWidth { get; set; } = 0.8;

        [Setting("집수정 명칭 문자 표기", "심볼 제원", Order = -12)]
        public bool WriteLabel { get; set; } = true;

        [Setting("명칭 문자", "심볼 제원", Order = -12, EnableIf = "WriteLabel")]
        public string LabelText { get; set; } = "C.P";

        [Setting("명칭 이격거리 (m)", "심볼 제원", Order = -12, EnableIf = "WriteLabel")]
        public double LabelGap { get; set; } = 0.4;

        [Setting("도면 축척", "심볼 제원", Order = -10, Options = "1000,500,200,100,1")]
        public double Scale { get; set; } = 1000.0;

        [Setting("레이어", "심볼 제원", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-배수-집수정";
    }

    public enum LaneTextDir
    {
        [Label("차선 진행 방향")] Along,
        [Label("차선에 수직")] Perpendicular,
    }

    public sealed class RdWidthSettings
    {
        [Setting("소수 자리", "표기 설정", Order = -30)]
        public int Decimals { get; set; } = 2;

        [Setting("단위 꼬리말 (예: m)", "표기 설정", Order = -25)]
        public string Suffix { get; set; } = "";

        [Setting("차로 폭 문자 방향", "표기 설정", Order = -24, Radio = true)]
        public LaneTextDir TextDir { get; set; } = LaneTextDir.Along;

        [Setting("양방향 화살표 치수선 함께 작도", "표기 설정", Order = -20)]
        public bool DrawArrowLine { get; set; } = true;

        [Setting("이상 폭 제외", "제외·선택", Order = -18)]
        public bool ExcludeAtLeast { get; set; }

        [Setting("제외할 폭 (m 이상)", "제외·선택", Order = -18, EnableIf = "ExcludeAtLeast")]
        public double ExcludeAtLeastM { get; set; } = 5.0;

        [Setting("이하 폭 제외", "제외·선택", Order = -17)]
        public bool ExcludeAtMost { get; set; }

        [Setting("제외할 폭 (m 이하)", "제외·선택", Order = -17, EnableIf = "ExcludeAtMost")]
        public double ExcludeAtMostM { get; set; } = 0.5;

        [Setting("특정 레이어 차선만 선택", "제외·선택", Order = -16)]
        public bool LayerFilter { get; set; }

        [Setting("차선 레이어 (쉼표 구분)", "제외·선택", Order = -16, EnableIf = "LayerFilter", Pick = PickKind.Layer)]
        public string LaneLayers { get; set; } = "";

        [Setting("표기 후 문자 90도씩 회전 (R)", "실행", Order = -14)]
        public bool RotateAfter { get; set; }

        [Setting("실행 반복 (엔터·ESC까지)", "실행", Order = -14)]
        public bool Repeat { get; set; } = true;

        [Setting("도면 축척", "표기 설정", Order = -10, Options = "1000,500,200,100,1")]
        public double Scale { get; set; } = 1000.0;

        [Setting("문자 높이", "표기 설정", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.0;

        [Setting("레이어", "표기 설정", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-도로-차로폭";
    }

    /// <summary>
    /// 토목 › 그리기 도로·노면표시·배수집수정 7개 명령:
    /// RDCROSS, RDHUMP, RDCHEVRON, RDTAPER, RDCOLOR, RDINLET, RDWIDTH.
    /// (AnnotationFont.Commit 이 트랜잭션 커밋까지 한다.)
    /// </summary>
    public sealed class RoadDrawCommands
    {
        // ── 공통 도우미 ─────────────────────────────────────────

        private static (double x, double y) XY(Point3d p) => (p.X, p.Y);
        private static Point3d Flat(Point3d p) => new Point3d(p.X, p.Y, 0);

        /// <summary>닫힌 폴리선 + (선택) 솔리드 해치. 만든 객체 id를 ids에 모은다.</summary>
        private static void AddPatch(Transaction tr, IList<(double x, double y)> pts, string layer, bool fill, short? aci, List<ObjectId> ids)
        {
            if (pts == null || pts.Count < 3) return;
            var id = SlopePipeStdCommands.AddClosedPoly(tr, pts, layer);
            ids.Add(id);
            if (aci.HasValue) ((Entity)tr.GetObject(id, OpenMode.ForWrite)).Color = Color.FromColorIndex(ColorMethod.ByAci, aci.Value);
            if (fill) { var h = AddSolidHatch(tr, id, layer, aci); if (!h.IsNull) ids.Add(h); }
        }

        private static ObjectId AddSolidHatch(Transaction tr, ObjectId loopId, string layer, short? aci)
        {
            try
            {
                var h = new Hatch();
                var id = Acad.Add(tr, h, layer);
                h.SetDatabaseDefaults();
                h.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
                h.AppendLoop(HatchLoopTypes.Outermost, new ObjectIdCollection(new[] { loopId }));
                h.EvaluateHatch(true);
                if (aci.HasValue) h.Color = Color.FromColorIndex(ColorMethod.ByAci, aci.Value);
                return id;
            }
            catch (System.Exception) { return ObjectId.Null; }
        }

        /// <summary>이름 없는 그룹으로 묶기</summary>
        internal static void MakeGroup(Transaction tr, IEnumerable<ObjectId> ids, string description)
        {
            var list = ids.Where(i => !i.IsNull).Distinct().ToArray();
            if (list.Length < 2) return;
            var gd = (DBDictionary)tr.GetObject(Acad.Db.GroupDictionaryId, OpenMode.ForWrite);
            var g = new Group(description, true);
            gd.SetAt("*", g);
            global::DaonCad.Core.AnnotationFont.Register(tr, g, true);
            g.Append(new ObjectIdCollection(list));
        }

        /// <summary>축 p0+u·s 위 점에서 곡선의 가장 가까운 점을 되풀이 투영 — 축과 곡선 교점의 근사 축 거리 s</summary>
        private static double AxisHit(Curve c, Point3d p0, Vector3d u, double sInit)
        {
            double s = sInit;
            for (int i = 0; i < 6; i++)
            {
                var q = p0 + u * s;
                var cp = c.GetClosestPointTo(new Point3d(q.X, q.Y, c.StartPoint.Z), false);
                s = new Vector3d(cp.X - p0.X, cp.Y - p0.Y, 0).DotProduct(u);
            }
            return s;
        }

        private static double DistTo(Curve c, Point3d p)
        {
            var q = new Point3d(p.X, p.Y, c.StartPoint.Z);
            return c.GetClosestPointTo(q, false).DistanceTo(q);
        }

        private static List<ObjectId> SelectCurves(string msg, string layers = null)
        {
            var tv = new List<TypedValue> { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE,ARC") };
            if (!string.IsNullOrWhiteSpace(layers)) tv.Add(new TypedValue((int)DxfCode.LayerName, layers.Replace(" ", "")));
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n" + msg }, new SelectionFilter(tv.ToArray()));
            return r.Status == PromptStatus.OK ? r.Value.GetObjectIds().ToList() : null;
        }

        /// <summary>줄무늬가 놓이는 방향 단위벡터 (DrawMath.CrosswalkStripesRange 와 같은 규칙)</summary>
        private static Vector3d AcrossUnit(Vector3d u, (double x, double y)? across)
        {
            var n = u.RotateBy(Math.PI / 2, Vector3d.ZAxis);
            if (!across.HasValue) return n;
            var v = new Vector3d(across.Value.x, across.Value.y, 0);
            if (v.Length < 1e-9) return n;
            v = v.GetNormal();
            if (Math.Abs(v.X * u.Y - v.Y * u.X) <= 0.05) return n;
            return v.DotProduct(n) < 0 ? -v : v;
        }

        // ── 1. RDCROSS (횡단보도 그리기) ──────────────────────

        [CommandMethod("DAONCAD", "RDCROSS", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawCrosswalk()
        {
            const string code = "RDCROSS";
            var s = SettingsStore.Load<RdCrossSettings>(code);
            if (SettingsDialog.Show(code, "횡단보도 그리기",
                    "두 점(직각) 또는 두 점 + 사각 기준점으로 횡단보도를 그립니다. 폭이 양방향 구분 폭 이상이면 2등분하고, 유도 화살표·길어깨 연장·자전거 횡단도·그룹을 지원합니다.", s,
                    new[] { new DialogAction("go", "횡단보도 작도") }) == null) return;

            var p1 = Acad.GetPoint("횡단보도 시작점 지정: ");
            if (p1 == null) return;
            var p2 = Acad.GetPoint("횡단보도 끝점 지정: ", p1.Value);
            if (p2 == null) return;
            var a = Flat(p1.Value); var b = Flat(p2.Value);
            if (a.DistanceTo(b) < 1e-6) return;

            // 사각 기준 방향
            (double x, double y)? across = null;
            if (s.Direction == CrossDirKind.Skew)
            {
                var o = new PromptPointOptions("\n횡단보도 진행 방향 우측 사각 기준점 지정 또는 [참조 두 점 지정(P)] <직각>: ")
                { AllowNone = true, BasePoint = p2.Value, UseBasePoint = true };
                o.Keywords.Add("P", "P", "참조 두 점 지정(P)");
                o.AppendKeywordsToMessage = false;
                var r = Acad.Ed.GetPoint(o);
                if (r.Status == PromptStatus.Cancel) return;
                if (r.Status == PromptStatus.OK)
                {
                    var q = r.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                    across = (q.X - b.X, q.Y - b.Y);
                }
                else if (r.Status == PromptStatus.Keyword)
                {
                    var r1 = Acad.GetPoint("사각 참조 첫 점 지정: ");
                    var r2 = r1 == null ? null : Acad.GetPoint("사각 참조 둘째 점 지정: ", r1.Value);
                    if (r1 != null && r2 != null) across = (r2.Value.X - r1.Value.X, r2.Value.Y - r1.Value.Y);
                }
            }

            // 길어깨 선까지 연장/축소
            if (s.ExtendToLines)
            {
                var ids = SelectCurves("횡단보도 시작·끝에 붙은 길어깨 선들 선택 (엔터 = 연장 안 함): ");
                if (ids != null && ids.Count > 0)
                {
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    {
                        var u0 = (b - a).GetNormal();
                        double span = a.DistanceTo(b);
                        var curves = ids.Select(id => tr.GetObject(id, OpenMode.ForRead) as Curve).Where(c => c != null).ToList();
                        if (curves.Count > 0)
                        {
                            var ca = curves.OrderBy(c => DistTo(c, a)).First();
                            var others = curves.Where(c => !ReferenceEquals(c, ca)).ToList();
                            var cb = others.Count > 0 ? others.OrderBy(c => DistTo(c, b)).First() : null;
                            double sa = DistTo(ca, a) <= DistTo(ca, b) ? AxisHit(ca, a, u0, 0) : 0;
                            double sb = cb != null ? AxisHit(cb, a, u0, span) : (DistTo(ca, b) < DistTo(ca, a) ? AxisHit(ca, a, u0, span) : span);
                            if (sb - sa > 1e-6) { var a2 = a + u0 * sa; b = a + u0 * sb; a = a2; }
                        }
                    }
                }
            }

            double unit = 1000.0 / (s.Scale <= 0 ? 1000 : s.Scale);
            var uv = (b - a).GetNormal();
            var nv = AcrossUnit(uv, across);
            double spanM = a.DistanceTo(b) / unit;
            var bands = DrawMath.CrosswalkBands(s.Width, s.TwoWayMinWidth, s.TwoWayGap);
            bool twoWay = bands.Count == 2;

            var all = new List<ObjectId>();
            int stripeCount = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 7);
                for (int k = 0; k < bands.Count; k++)
                {
                    var (from, to) = bands[k];
                    double bandW = to - from, mid = (from + to) * 0.5;
                    double arrowL = Math.Max(0.6, Math.Min(1.5, spanM * 0.15)), arrowW = Math.Max(0.3, Math.Min(1.0, bandW * 0.6));
                    bool arrowStart = false, arrowEnd = false;
                    if (s.HighPlateau)
                    {
                        // 양방향: 보행자 우측통행 — 아래쪽 절반은 시점, 위쪽 절반은 종점에 화살표
                        if (twoWay) { arrowStart = k == 0; arrowEnd = k == 1; }
                        else if (s.OneWayArrow) { arrowStart = true; arrowEnd = true; }
                    }
                    double padS = arrowStart ? arrowL + 0.3 : 0, padE = arrowEnd ? arrowL + 0.3 : 0;
                    var stripes = DrawMath.CrosswalkStripesRange(XY(a), XY(b), from, to, padS, padE, s.StripeWidth, s.GapWidth, s.Scale, across);
                    foreach (var st in stripes) AddPatch(tr, st, s.Layer, s.FillSolid, null, all);
                    stripeCount += stripes.Count;

                    if (arrowStart)
                    {
                        var t = a + uv * (0.15 * unit) + nv * (mid * unit);
                        AddPatch(tr, DrawMath.PedestrianArrow(XY(t), (uv.X, uv.Y), arrowL, arrowW, s.Scale), s.Layer, s.FillSolid, null, all);
                    }
                    if (arrowEnd)
                    {
                        var t = b - uv * (0.15 * unit) + nv * (mid * unit);
                        AddPatch(tr, DrawMath.PedestrianArrow(XY(t), (-uv.X, -uv.Y), arrowL, arrowW, s.Scale), s.Layer, s.FillSolid, null, all);
                    }
                }

                if (s.BikeWidth > 0)
                {
                    var dp = Acad.GetPoint("자전거 횡단도 설치 방향 점 지정 (엔터 = 생략): ");
                    if (dp != null)
                    {
                        double side = new Vector3d(dp.Value.X - a.X, dp.Value.Y - a.Y, 0).DotProduct(nv) >= 0 ? 1 : -1;
                        double e0 = s.Width * 0.5, e1 = e0 + s.BikeWidth, sq = 0.5;
                        // 양 가장자리 사각 표시 (0.5 × 0.5)
                        foreach (var (f, t) in new[] { (e0, e0 + sq), (e1 - sq, e1) })
                        {
                            double lo = side > 0 ? f : -t, hi = side > 0 ? t : -f;
                            foreach (var st in DrawMath.CrosswalkStripesRange(XY(a), XY(b), lo, hi, 0, 0, sq, sq, s.Scale, across))
                                AddPatch(tr, st, s.Layer, s.FillSolid, null, all);
                        }
                        if (s.BikeDivider)
                            all.Add(Acad.AddLine(tr, a + nv * (side * e0 * unit), b + nv * (side * e0 * unit), s.Layer));
                        if (s.BikeSplitWidth > 0 && s.BikeWidth >= s.BikeSplitWidth - 1e-9)
                        {
                            double cOff = side * (e0 + e1) * 0.5 * unit;
                            foreach (var (d0, d1) in DrawMath.DashSegments(a.DistanceTo(b), 0.5 * unit, 0.5 * unit))
                                all.Add(Acad.AddLine(tr, a + uv * d0 + nv * cOff, a + uv * d1 + nv * cOff, s.Layer));
                        }
                    }
                }

                if (s.MakeGroup) MakeGroup(tr, all, "다온CAD 횡단보도");
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n횡단보도 ({(twoWay ? "양방향 " : "")}{stripeCount}개 줄무늬) 작도 완료.");
        }

        // ── 2. RDHUMP (과속 방지턱 그리기) ────────────────────

        [CommandMethod("DAONCAD", "RDHUMP", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawSpeedHump()
        {
            const string code = "RDHUMP";
            var s = SettingsStore.Load<RdHumpSettings>(code);
            if (SettingsDialog.Show(code, "과속 방지턱 그리기",
                    "도로 양측 두 점을 지정해 과속방지턱(설치 길이 3.6m 기준) 외곽과 도색을 그립니다. 어린이 보호구역은 30km 표지(2.0×2.8)를 함께 그립니다.", s,
                    new[] { new DialogAction("go", "방지턱 작도") }) == null) return;

            var p1 = Acad.GetPoint("과속방지턱 도로 왼쪽 점 지정: ");
            if (p1 == null) return;
            var p2 = Acad.GetPoint("과속방지턱 도로 오른쪽 점 지정: ", p1.Value);
            if (p2 == null) return;

            var (outer, bands) = DrawMath.SpeedHump(XY(p1.Value), XY(p2.Value), s.Length, s.BandWidth, s.Scale);
            if (outer.Count < 4) return;
            short paint = (short)Math.Max(1, Math.Min(255, s.PaintAci));
            double unit = 1000.0 / (s.Scale <= 0 ? 1000 : s.Scale);
            bool white = s.FillSolid && s.WhiteHatch;

            var all = new List<ObjectId>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 2);
                AddPatch(tr, outer, s.Layer, white, white ? (short?)7 : null, all);
                foreach (var bd in bands) AddPatch(tr, bd, s.Layer, s.FillSolid, paint, all);

                if (s.Kind == HumpKind.School30)
                {
                    Acad.UseTextStyle(tr, null);
                    foreach (var (box, c, rot) in DrawMath.SchoolZoneMarks(XY(p1.Value), XY(p2.Value), s.Length, s.Scale))
                    {
                        AddPatch(tr, box, s.Layer, s.FillSolid, 1, all);
                        var tid = Acad.AddText(tr, new Point3d(c.x, c.y, 0), 1.2 * unit, "30", s.Layer, rot, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                        ((Entity)tr.GetObject(tid, OpenMode.ForWrite)).Color = Color.FromColorIndex(ColorMethod.ByAci, 7);
                        all.Add(tid);
                    }
                }

                if (s.MakeGroup) MakeGroup(tr, all, "다온CAD 과속방지턱");
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n과속방지턱 ({bands.Count}개 도색{(s.Kind == HumpKind.School30 ? " + 30km 표지 2개" : "")}) 작도 완료.");
        }

        // ── 3. RDCHEVRON (갈매기 노면표시 그리기) ─────────────

        [CommandMethod("DAONCAD", "RDCHEVRON", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawChevronMarking()
        {
            const string code = "RDCHEVRON";
            var s = SettingsStore.Load<RdChevronSettings>(code);
            if (SettingsDialog.Show(code, "갈매기 노면표시 그리기",
                    "노즈부 두 차선을 선택하고 시작·끝 점을 지정하면 두 차선의 중심과 폭에 맞춰 갈매기 노면표시를 그립니다 (차선 선택 생략 시 시·종점 노즈 폭 사용).", s,
                    new[] { new DialogAction("go", "갈매기표시 작도") }) == null) return;

            ObjectId c1 = ObjectId.Null, c2 = ObjectId.Null;
            if (s.UseLanes)
            {
                c1 = Acad.PickCurve("첫번째 차선 선택 (엔터 = 노즈 폭 방식): ", allowNone: true);
                if (!c1.IsNull)
                {
                    c2 = Acad.PickCurve("두번째 차선 선택: ");
                    if (c2.IsNull) return;
                }
            }

            var p1 = Acad.GetPoint("갈매기 노면표시가 그려질 시작 점 지정: ");
            if (p1 == null) return;
            var p2 = Acad.GetPoint("갈매기 노면표시가 그려질 끝 점(노즈포인트) 지정: ", p1.Value);
            if (p2 == null) return;

            double unit = 1000.0 / (s.Scale <= 0 ? 1000 : s.Scale);
            double lw = Math.Max(0, s.LineWidth * unit);
            int cnt = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 7);
                if (c1.IsNull)
                {
                    foreach (var ch in DrawMath.ChevronLines(XY(p1.Value), XY(p2.Value), s.StartWidth, s.EndWidth, s.Spacing, s.Scale))
                    {
                        Acad.AddPolyline(tr, ch.Select(p => new Point2d(p.x, p.y)).ToList(), s.Layer, lw);
                        cnt++;
                    }
                }
                else
                {
                    var l1 = (Curve)tr.GetObject(c1, OpenMode.ForRead);
                    var l2 = (Curve)tr.GetObject(c2, OpenMode.ForRead);
                    var a = Flat(p1.Value); var b = Flat(p2.Value);
                    double len = a.DistanceTo(b);
                    if (len > 1e-6)
                    {
                        var u = (b - a).GetNormal();
                        double step = Math.Max(0.2, s.Spacing) * unit;
                        Point3d On(Curve c, Point3d p) => Flat(c.GetClosestPointTo(new Point3d(p.X, p.Y, c.StartPoint.Z), false));
                        for (double d = 0; d <= len + 1e-6; d += step)
                        {
                            var q = a + u * Math.Min(d, len);
                            var q1 = On(l1, q); var q2 = On(l2, q);
                            double half = q1.DistanceTo(q2) * 0.5;
                            if (half < 0.05 * unit) continue;
                            var apex = new Point3d((q1.X + q2.X) * 0.5, (q1.Y + q2.Y) * 0.5, 0);
                            double back = half * 0.8;
                            var e1 = On(l1, q1 - u * back); var e2 = On(l2, q2 - u * back);
                            Acad.AddPolyline(tr, new List<Point2d> { new Point2d(e1.X, e1.Y), new Point2d(apex.X, apex.Y), new Point2d(e2.X, e2.Y) }, s.Layer, lw);
                            cnt++;
                        }
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n갈매기 노면표시 {cnt}개소 작도 완료. (노즈부와 겹친 부분 트림·연장 도색은 직접 정리)");
        }

        // ── 4. RDTAPER (도로 테이퍼 그리기) ───────────────────

        [CommandMethod("DAONCAD", "RDTAPER", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawRoadTaper()
        {
            const string code = "RDTAPER";
            var s = SettingsStore.Load<RdTaperSettings>(code);
            if (SettingsDialog.Show(code, "도로 테이퍼 그리기",
                    "선형 중심선에 변화 구간(테이퍼)과 좌회전 대기차로를 지정 변화 비율로 그립니다. 곡선 구간도 선형을 따라 자연스럽게 그려지며 추가 차로 선을 함께 그릴 수 있습니다.", s,
                    new[] { new DialogAction("go", "테이퍼 작도") }) == null) return;

            var cid = Acad.PickCurve("선형 중심선 선택 (엔터 = 시점 지정, 직선): ", allowNone: true);
            bool reversed = false;
            if (!cid.IsNull && s.ConfirmDirection)
            {
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var c0 = (Curve)tr.GetObject(cid, OpenMode.ForRead);
                    try
                    {
                        var al0 = new Align(c0, cid, 0, false);
                        var p = al0.At(0); var d = al0.Dir(0);
                        double len = Math.Max(1, al0.Length * 0.05);
                        var tip = p + d * len;
                        Acad.Ed.DrawVector(p, tip, 1, true);
                        Acad.Ed.DrawVector(tip, tip + d.RotateBy(Math.PI * 5 / 6, Vector3d.ZAxis) * len * 0.3, 1, true);
                        Acad.Ed.DrawVector(tip, tip + d.RotateBy(-Math.PI * 5 / 6, Vector3d.ZAxis) * len * 0.3, 1, true);
                    }
                    catch (System.Exception) { }
                }
                var ok = Acad.AskYesNo("선형 진행 방향이 맞습니까?", true);
                if (ok == null) return;
                reversed = ok == false;
            }
            var startPt = Acad.GetPoint("선형 중심선의 테이퍼 시작 점 지정: ");
            if (cid.IsNull && startPt == null) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 3);
                Curve c;
                if (!cid.IsNull)
                {
                    c = tr.GetObject(cid, OpenMode.ForRead) as Curve;
                }
                else
                {
                    var p0 = startPt ?? new Point3d(0, 0, 0);
                    cid = Acad.AddLine(tr, p0, new Point3d(p0.X + Math.Max(60.0, s.TaperLength + s.PocketLength + 10.0), p0.Y, 0), s.Layer);
                    c = tr.GetObject(cid, OpenMode.ForRead) as Curve;
                }
                if (c == null) return;
                var al = new Align(c, cid, 0, reversed);

                double s0 = startPt != null ? al.StaOf(startPt.Value) : 0;
                double s1 = Math.Min(al.End, s0 + Math.Max(1.0, s.TaperLength));
                double s2 = Math.Min(al.End, s1 + Math.Max(0.0, s.PocketLength));
                double step = Math.Max(0.2, s.Step);
                int side = s.Side >= 0 ? 1 : -1;

                var main = new List<Point2d>();
                var extra = new List<Point2d>();
                void Put(double st, double off)
                {
                    var p = al.At(st) + al.Left(st) * (side * off);
                    main.Add(new Point2d(p.X, p.Y));
                    if (s.ExtraLaneWidth > 0)
                    {
                        var q = al.At(st) + al.Left(st) * (side * (off + s.ExtraLaneWidth));
                        extra.Add(new Point2d(q.X, q.Y));
                    }
                }
                for (double sta = s0; sta <= s1 + 1e-6; sta += step)
                {
                    double st = Math.Min(s1, sta);
                    double t = (s1 - s0) > 1e-6 ? (st - s0) / (s1 - s0) : 1.0;
                    Put(st, DrawMath.TaperOffset(t, s.StartOffset, s.EndOffset, s.SmoothS));
                }
                if (s2 > s1 + 1e-4)
                    for (double sta = s1 + step; sta <= s2 + 1e-6; sta += step)
                        Put(Math.Min(s2, sta), s.EndOffset);

                if (main.Count >= 2) Acad.AddPolyline(tr, main, s.Layer);
                if (extra.Count >= 2) Acad.AddPolyline(tr, extra, s.Layer);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n도로 테이퍼 작도 완료 (정점 {main.Count}개{(extra.Count >= 2 ? ", 추가 차로 선 포함" : "")}).");
            }
        }

        // ── 5. RDCOLOR (노면 색깔 유도선 그리기) ──────────────

        private static short GuideAci(GuideColorKind k) =>
            k == GuideColorKind.Pink ? (short)211
            : k == GuideColorKind.LightGreen ? (short)92
            : k == GuideColorKind.CyanBlue ? (short)140
            : k == GuideColorKind.Orange ? (short)30 : (short)2;

        /// <summary>곡선의 거리 d1→d2 구간 점열 (폴리선 정점 포함, 그 외는 step 간격). d1 &gt; d2 면 거꾸로.</summary>
        private static List<Point3d> SubCurve(Curve c, double d1, double d2, double step)
        {
            double lo = Math.Min(d1, d2), hi = Math.Max(d1, d2);
            var ds = new List<double> { lo, hi };
            for (double d = lo + step; d < hi - 1e-9; d += step) ds.Add(d);
            if (c is Polyline pl)
                for (int i = 0; i < pl.NumberOfVertices; i++)
                {
                    double d = pl.GetDistanceAtParameter(i);
                    if (d > lo + 1e-9 && d < hi - 1e-9) ds.Add(d);
                }
            var pts = ds.Distinct().OrderBy(d => d).Select(d => Flat(c.GetPointAtDist(d))).ToList();
            if (d1 > d2) pts.Reverse();
            return pts;
        }

        private static (Point3d p, Vector3d dir) PointDirAt(IList<Point3d> pts, double dist)
        {
            double acc = 0;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                double l = pts[i].DistanceTo(pts[i + 1]);
                if (acc + l >= dist - 1e-9 || i + 2 == pts.Count)
                {
                    var v = l > 1e-12 ? (pts[i + 1] - pts[i]) / l : Vector3d.XAxis;
                    return (pts[i] + v * Math.Max(0, Math.Min(l, dist - acc)), v);
                }
                acc += l;
            }
            return (pts.Count > 0 ? pts[0] : Point3d.Origin, Vector3d.XAxis);
        }

        private static double PathLength(IList<Point3d> pts)
        {
            double t = 0;
            for (int i = 0; i + 1 < pts.Count; i++) t += pts[i].DistanceTo(pts[i + 1]);
            return t;
        }

        private static List<Point2d> PathPart(IList<Point3d> pts, double a, double b)
        {
            var res = new List<Point2d>();
            var pa = PointDirAt(pts, a).p;
            res.Add(new Point2d(pa.X, pa.Y));
            double acc = 0;
            for (int i = 0; i + 1 < pts.Count; i++)
            {
                acc += pts[i].DistanceTo(pts[i + 1]);
                if (acc > a + 1e-9 && acc < b - 1e-9) res.Add(new Point2d(pts[i + 1].X, pts[i + 1].Y));
            }
            var pb = PointDirAt(pts, b).p;
            res.Add(new Point2d(pb.X, pb.Y));
            return res;
        }

        /// <summary>점열 하나를 설정대로 유도선(실선/점선) + 갈매기로 그린다</summary>
        private static int DrawGuidePath(Transaction tr, RdColorSettings s, IList<Point3d> pts, short aci, double unit, List<ObjectId> chevrons)
        {
            if (pts.Count < 2) return 0;
            double w = Math.Max(0.05, s.WidthM) * unit;
            double len = PathLength(pts);
            void Paint(List<Point2d> v)
            {
                if (v.Count < 2) return;
                var id = Acad.AddPolyline(tr, v, s.Layer, w);
                ((Entity)tr.GetObject(id, OpenMode.ForWrite)).Color = Color.FromColorIndex(ColorMethod.ByAci, aci);
            }
            if (s.MarkKind == GuideMarkKind.Dashed)
                foreach (var (a, b) in DrawMath.DashSegments(len, Math.Max(0.1, s.DashPaint) * unit, Math.Max(0, s.DashGap) * unit))
                    Paint(PathPart(pts, a, b));
            else
                Paint(pts.Select(p => new Point2d(p.X, p.Y)).ToList());

            if (s.MarkKind == GuideMarkKind.Interval)
            {
                double step = Math.Max(1.0, s.ChevronInterval) * unit;
                double first = s.ChevronStart > 0 ? s.ChevronStart * unit : step;
                for (double d = first; d < len - 1e-6; d += step)
                    chevrons.Add(AddGuideChevron(tr, s, pts, d, w, unit));
            }
            return 1;
        }

        private static ObjectId AddGuideChevron(Transaction tr, RdColorSettings s, IList<Point3d> pts, double d, double w, double unit)
        {
            var (p, dir) = PointDirAt(pts, d);
            var ch = DrawMath.GuideChevron(XY(p), (dir.X, dir.Y), w);
            if (ch.Count < 3) return ObjectId.Null;
            var id = Acad.AddPolyline(tr, ch.Select(q => new Point2d(q.x, q.y)).ToList(), s.Layer, Math.Max(0.05, s.ChevronWidth) * unit);
            ((Entity)tr.GetObject(id, OpenMode.ForWrite)).Color = Color.FromColorIndex(ColorMethod.ByAci, 7);
            return id;
        }

        [CommandMethod("DAONCAD", "RDCOLOR", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DrawColorGuideLine()
        {
            const string code = "RDCOLOR";
            var s = SettingsStore.Load<RdColorSettings>(code);
            if (SettingsDialog.Show(code, "노면 색깔 유도선 그리기",
                    "선택한 선을 지정 색상·폭의 노면 색깔 유도선으로 변환합니다. 선 전체·지정 구간·갈매기 하나 방식과 표시 간격마다 갈매기 또는 점선을 지원합니다.", s,
                    new[] { new DialogAction("go", "유도선 그리기") }) == null) return;

            double unit = 1000.0 / (s.Scale <= 0 ? 1000 : s.Scale);
            short aci = GuideAci(s.ColorKind);
            double sampleStep = 0.5 * unit;
            int cnt = 0;
            var chevrons = new List<ObjectId>();

            if (s.RunMode == GuideRunMode.Whole)
            {
                var ids = SelectCurves("노면 유도선으로 변환할 선 선택 (엔터 = 두 점 지정): ");
                Point3d? q1 = null, q2 = null;
                if (ids == null)
                {
                    q1 = Acad.GetPoint("유도선 시작점 지정: ");
                    q2 = q1 == null ? null : Acad.GetPoint("유도선 끝점 지정: ", q1.Value);
                    if (q1 == null || q2 == null) return;
                }
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, s.Layer, aci);
                    if (ids != null)
                    {
                        foreach (var id in ids)
                        {
                            var c = tr.GetObject(id, OpenMode.ForWrite) as Curve;
                            if (c == null) continue;
                            if (s.MarkKind == GuideMarkKind.None && !s.ReverseDir)
                            {
                                var v = AlignDraw.Vertices(c);
                                if (v.Count < 2) continue;
                                var plId = AlignDraw.Poly(tr, v, s.Layer, Math.Max(0.05, s.WidthM) * unit);
                                ((Entity)tr.GetObject(plId, OpenMode.ForWrite)).Color = Color.FromColorIndex(ColorMethod.ByAci, aci);
                                cnt++;
                            }
                            else
                            {
                                double L = c.GetDistanceAtParameter(c.EndParam);
                                var pts = s.ReverseDir ? SubCurve(c, L, 0, sampleStep) : SubCurve(c, 0, L, sampleStep);
                                cnt += DrawGuidePath(tr, s, pts, aci, unit, chevrons);
                            }
                            if (s.DeleteOriginal) c.Erase();
                        }
                    }
                    else
                    {
                        cnt += DrawGuidePath(tr, s, new List<Point3d> { Flat(q1.Value), Flat(q2.Value) }, aci, unit, chevrons);
                    }
                    if (s.GroupChevrons) MakeGroup(tr, chevrons, "다온CAD 유도선 갈매기");
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            else
            {
                bool seg = s.RunMode == GuideRunMode.Segment;
                while (true)
                {
                    var cid = Acad.PickCurve(seg ? "유도선을 그릴 선 선택 (엔터 = 끝): " : "갈매기를 그릴 선 선택 (엔터 = 끝): ", allowNone: true);
                    if (cid.IsNull) break;
                    var q1 = Acad.GetPoint(seg ? "구간 시작점 지정: " : "갈매기 위치 점 지정: ");
                    if (q1 == null) break;
                    var q2 = Acad.GetPoint(seg ? "구간 끝점 지정: " : "진행 방향 점 지정 <선 방향>: ", q1.Value);
                    if (seg && q2 == null) break;

                    var local = new List<ObjectId>();
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        Acad.EnsureLayer(tr, s.Layer, aci);
                        var c = (Curve)tr.GetObject(cid, OpenMode.ForRead);
                        double D(Point3d p) => c.GetDistAtPoint(c.GetClosestPointTo(new Point3d(p.X, p.Y, c.StartPoint.Z), false));
                        double d1 = D(q1.Value);
                        if (seg)
                        {
                            cnt += DrawGuidePath(tr, s, SubCurve(c, d1, D(q2.Value), sampleStep), aci, unit, local);
                        }
                        else
                        {
                            double L = c.GetDistanceAtParameter(c.EndParam);
                            double ahead = Math.Min(L, d1 + unit), behind = Math.Max(0, d1 - unit);
                            bool rev = s.ReverseDir;
                            if (q2 != null)
                            {
                                var t = Flat(c.GetPointAtDist(ahead)) - Flat(c.GetPointAtDist(behind));
                                rev = new Vector3d(q2.Value.X - q1.Value.X, q2.Value.Y - q1.Value.Y, 0).DotProduct(t) < 0;
                            }
                            var pts = rev ? SubCurve(c, ahead, behind, sampleStep) : SubCurve(c, behind, ahead, sampleStep);
                            double along = PathLength(pts) * (rev ? (ahead - d1) : (d1 - behind)) / Math.Max(1e-9, ahead - behind);
                            var id = AddGuideChevron(tr, s, pts, along, Math.Max(0.05, s.WidthM) * unit, unit);
                            if (!id.IsNull) { local.Add(id); cnt++; }
                        }
                        if (s.GroupChevrons) MakeGroup(tr, local, "다온CAD 유도선 갈매기");
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
                    chevrons.AddRange(local);
                }
            }
            Acad.Write($"\n노면 색깔 유도선 {cnt}개 작도 완료{(chevrons.Count > 0 ? $" (갈매기 {chevrons.Count}개)" : "")}.");
        }

        // ── 6. RDINLET (평면 길어깨 집수정 배치) ──────────────

        [CommandMethod("DAONCAD", "RDINLET", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ArrangeCatchBasins()
        {
            const string code = "RDINLET";
            var s = SettingsStore.Load<RdInletSettings>(code);
            if (SettingsDialog.Show(code, "평면 길어깨 집수정 배치",
                    "평면선형의 지정 구간 좌·우 길어깨에 집수정 심볼(또는 사용자 블록)을 간격마다 배치합니다. 길어깨 레이어를 주면 길어깨 선을 찾아 방향에 맞춰 회전합니다.", s,
                    new[] { new DialogAction("go", "집수정 배치") }) == null) return;

            var cid = Acad.PickCurve("평면 선형 선택 (엔터 = 시점 지정, 직선): ", allowNone: true);
            if (cid.IsNull)
            {
                var p0 = Acad.GetPoint("집수정 배치 시점 지정: ");
                if (p0 == null) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, s.Layer, 4);
                    cid = Acad.AddLine(tr, p0.Value, new Point3d(p0.Value.X + Math.Max(40.0, s.Interval * 3.0), p0.Value.Y, 0), s.Layer);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }

            int total = 0;
            if (s.Mode == InletPlaceMode.Whole)
            {
                var (st0, st1) = StaRange(cid);
                total += PlaceInlets(s, cid, DrawMath.StationsBetween(st0, st1, Math.Max(1.0, s.Interval)));
            }
            else if (s.Mode == InletPlaceMode.UserPoints)
            {
                while (true)
                {
                    var p = Acad.GetPoint("집수정을 배치할 선형 위 점 지정 (엔터 = 끝): ");
                    if (p == null) break;
                    total += PlaceInlets(s, cid, new List<double> { StaOfPoint(cid, p.Value) });
                }
            }
            else
            {
                while (true)
                {
                    var pa = Acad.GetPoint("배치 시작점 지정 (엔터 = 끝): ");
                    if (pa == null) break;
                    var pb = Acad.GetPoint("배치 끝점 지정: ", pa.Value);
                    if (pb == null) break;
                    double step = s.Interval;
                    if (s.Mode == InletPlaceMode.RuntimeInterval)
                    {
                        var v = Acad.GetDouble($"배치 간격 입력 (m) <{s.Interval}>: ", s.Interval, false);
                        if (v == null) break;
                        step = Math.Max(1.0, v.Value);
                        s.Interval = step;
                        SettingsStore.Save(code, s);
                    }
                    total += PlaceInlets(s, cid, DrawMath.StationsBetween(StaOfPoint(cid, pa.Value), StaOfPoint(cid, pb.Value), Math.Max(1.0, step)));
                }
            }
            Acad.Write($"\n길어깨 집수정 {total}개소 배치 완료.");
        }

        private static (double start, double end) StaRange(ObjectId cid)
        {
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var al = new Align((Curve)tr.GetObject(cid, OpenMode.ForRead), cid, 0, false);
                return (al.Start, al.End);
            }
        }

        private static double StaOfPoint(ObjectId cid, Point3d p)
        {
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                return new Align((Curve)tr.GetObject(cid, OpenMode.ForRead), cid, 0, false).StaOf(p);
        }

        private static int PlaceInlets(RdInletSettings s, ObjectId cid, List<double> stations)
        {
            if (stations == null || stations.Count == 0) return 0;
            int count = 0;
            double unit = 1000.0 / (s.Scale <= 0 ? 1000 : s.Scale);
            int[] sides = s.Side == InletSide.Both ? new[] { 1, -1 } : s.Side == InletSide.Left ? new[] { 1 } : new[] { -1 };
            var layerSet = new HashSet<string>((s.ShoulderLayers ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()), StringComparer.OrdinalIgnoreCase);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 4);
                var c = (Curve)tr.GetObject(cid, OpenMode.ForRead);
                var al = new Align(c, cid, 0, false);

                var shoulders = new List<Curve>();
                if (layerSet.Count > 0)
                {
                    var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                    foreach (ObjectId id in space)
                    {
                        if (id == cid) continue;
                        if (tr.GetObject(id, OpenMode.ForRead) is Curve sc && layerSet.Contains(sc.Layer)) shoulders.Add(sc);
                    }
                    if (shoulders.Count == 0) Acad.Write("\n길어깨 레이어 객체를 찾지 못해 중심선 이격거리로 배치합니다.");
                }

                ObjectId blockId = ObjectId.Null;
                if (!string.IsNullOrWhiteSpace(s.BlockName))
                {
                    var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                    if (bt.Has(s.BlockName)) blockId = bt[s.BlockName];
                    else Acad.Write($"\n블록 '{s.BlockName}'이(가) 없어 표준 심볼로 배치합니다.");
                }

                foreach (double sta in stations)
                {
                    if (!al.Contains(sta)) continue;
                    double st = Math.Max(al.Start, Math.Min(al.End, sta));
                    var at = al.At(st); var dir = al.Dir(st); var left = al.Left(st);
                    foreach (int side in sides)
                    {
                        var center = at + left * (side * s.Offset * unit);
                        var d = dir;
                        if (shoulders.Count > 0)
                        {
                            Point3d? best = null; Curve bestC = null; double bestErr = double.MaxValue;
                            foreach (var sc in shoulders)
                            {
                                var q = Flat(sc.GetClosestPointTo(new Point3d(center.X, center.Y, sc.StartPoint.Z), false));
                                var v = q - at;
                                if (v.DotProduct(left) * side <= 0) continue;
                                double err = Math.Abs(v.DotProduct(dir)) + q.DistanceTo(center) * 0.1;
                                if (err < bestErr) { bestErr = err; best = q; bestC = sc; }
                            }
                            if (best != null)
                            {
                                center = best.Value;
                                try
                                {
                                    var cp = bestC.GetClosestPointTo(new Point3d(center.X, center.Y, bestC.StartPoint.Z), false);
                                    var t = bestC.GetFirstDerivative(bestC.GetParameterAtPoint(cp));
                                    var t2 = new Vector3d(t.X, t.Y, 0);
                                    if (t2.Length > 1e-12) { t2 = t2.GetNormal(); d = t2.DotProduct(dir) < 0 ? -t2 : t2; }
                                }
                                catch (System.Exception) { }
                            }
                        }
                        double ang = Math.Atan2(d.Y, d.X);
                        var outward = d.RotateBy(Math.PI / 2, Vector3d.ZAxis) * side;

                        if (!blockId.IsNull)
                        {
                            // 사용자 블록: 기준점이 아래 → 블록 위쪽이 도로 바깥을 향하게
                            var br = new BlockReference(center, blockId) { Rotation = ang + (side > 0 ? 0 : Math.PI) };
                            Acad.Add(tr, br, s.Layer);
                        }
                        else
                        {
                            var (box, diag) = DrawMath.CatchBasinSymbol(XY(center), ang, s.BoxLength, s.BoxWidth, s.Scale);
                            SlopePipeStdCommands.AddClosedPoly(tr, box, s.Layer);
                            Acad.AddLine(tr, new Point3d(diag.a.x, diag.a.y, 0), new Point3d(diag.b.x, diag.b.y, 0), s.Layer);
                        }
                        if (s.WriteLabel && !string.IsNullOrWhiteSpace(s.LabelText))
                        {
                            var lblPos = center + outward * ((s.BoxWidth * 0.5 + Math.Max(0, s.LabelGap) + 0.4) * unit);
                            Acad.AddText(tr, lblPos, 0.8 * unit, s.LabelText, s.Layer, AlignDraw.Readable(ang),
                                TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                        }
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            return count;
        }

        // ── 7. RDWIDTH (평면 차로폭 쓰기) ────────────────────

        [CommandMethod("DAONCAD", "RDWIDTH", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void WriteLaneWidth()
        {
            const string code = "RDWIDTH";
            var s = SettingsStore.Load<RdWidthSettings>(code);
            if (SettingsDialog.Show(code, "평면 차로폭 쓰기",
                    "차로 폭을 표기할 차선들을 선택하고 위치점을 지정하면 이웃 차선 사이 폭을 모두 표기합니다 (엔터 = 두 점 사이 폭). 이상·이하 폭 제외, 특정 레이어 차선만 선택, 반복, 표기 후 90도 회전을 지원합니다.", s,
                    new[] { new DialogAction("go", "차로폭 표기") }) == null) return;

            double unit = 1000.0 / (s.Scale <= 0 ? 1000 : s.Scale);
            bool first = true;
            while (true)
            {
                var ids = SelectCurves(first ? "차로 폭을 표기할 차선들 선택 (엔터 = 두 점 지정): " : "차로 폭을 표기할 차선들 선택 (엔터 = 끝): ",
                    s.LayerFilter ? s.LaneLayers : null);
                if (ids == null || ids.Count < 2)
                {
                    if (!first) break;
                    var two = WriteTwoPointWidth(s, unit);
                    RotateLoop(s, two);
                    return;
                }
                first = false;

                var p = Acad.GetPoint("차로 폭 위치점 지정: ");
                if (p == null) break;
                RotateLoop(s, WriteLaneWidths(s, ids, Flat(p.Value), unit));
                if (!s.Repeat) break;
            }
        }

        private static List<ObjectId> WriteTwoPointWidth(RdWidthSettings s, double unit)
        {
            var p1 = Acad.GetPoint("차로폭 측정 첫 번째 점 지정: ");
            if (p1 == null) return null;
            var p2 = Acad.GetPoint("차로폭 측정 두 번째 점 지정: ", p1.Value);
            if (p2 == null) return null;
            var a = Flat(p1.Value); var b = Flat(p2.Value);
            double distDraw = a.DistanceTo(b);
            string txt = Acad.Fmt(distDraw / unit, s.Decimals) + (s.Suffix ?? "");
            var res = new List<ObjectId>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 2);
                if (s.DrawArrowLine && distDraw > 1e-6) Acad.AddLine(tr, a, b, s.Layer);
                var mid = new Point3d((a.X + b.X) * 0.5, (a.Y + b.Y) * 0.5, 0);
                double ang = Math.Atan2(b.Y - a.Y, b.X - a.X);
                if (s.TextDir == LaneTextDir.Along) ang += Math.PI / 2;   // 측정선(차선 직각)에 수직 = 차선 진행 방향
                res.Add(Acad.AddText(tr, mid, s.TextHeight, txt, s.Layer, AlignDraw.Readable(ang), TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom));
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n차로폭 '{txt}' 표기 완료.");
            return res;
        }

        private static List<ObjectId> WriteLaneWidths(RdWidthSettings s, List<ObjectId> ids, Point3d p, double unit)
        {
            var res = new List<ObjectId>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 2);
                var feet = new List<(Point3d q, Curve c)>();
                foreach (var id in ids)
                    if (tr.GetObject(id, OpenMode.ForRead) is Curve c)
                        feet.Add((Flat(c.GetClosestPointTo(new Point3d(p.X, p.Y, c.StartPoint.Z), false)), c));
                if (feet.Count < 2) return res;

                var near = feet.OrderBy(f => f.q.DistanceTo(p)).First();
                Vector3d dir;
                try
                {
                    var cp = near.c.GetClosestPointTo(new Point3d(near.q.X, near.q.Y, near.c.StartPoint.Z), false);
                    var t = near.c.GetFirstDerivative(near.c.GetParameterAtPoint(cp));
                    dir = new Vector3d(t.X, t.Y, 0);
                    dir = dir.Length > 1e-12 ? dir.GetNormal() : Vector3d.XAxis;
                }
                catch (System.Exception) { dir = Vector3d.XAxis; }
                var n = dir.RotateBy(Math.PI / 2, Vector3d.ZAxis);

                var widths = DrawMath.LaneWidths(feet.Select(f => (f.q - p).DotProduct(n)), s.Scale,
                    s.ExcludeAtLeast ? s.ExcludeAtLeastM : (double?)null, s.ExcludeAtMost ? s.ExcludeAtMostM : (double?)null);
                double ang = s.TextDir == LaneTextDir.Along ? Math.Atan2(dir.Y, dir.X) : Math.Atan2(n.Y, n.X);
                foreach (var (from, to, wM) in widths)
                {
                    if (s.DrawArrowLine) Acad.AddLine(tr, p + n * from, p + n * to, s.Layer);
                    var mid = p + n * ((from + to) * 0.5);
                    string txt = Acad.Fmt(wM, s.Decimals) + (s.Suffix ?? "");
                    res.Add(Acad.AddText(tr, mid, s.TextHeight, txt, s.Layer, AlignDraw.Readable(ang), TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom));
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n차로폭 {widths.Count}개 표기 완료.");
            }
            return res;
        }

        /// <summary>표기한 문자들을 R 누를 때마다 90도씩 회전 (엔터 = 완료)</summary>
        private static void RotateLoop(RdWidthSettings s, List<ObjectId> texts)
        {
            if (!s.RotateAfter || texts == null || texts.Count == 0) return;
            while (true)
            {
                var k = Acad.AskKeyword("문자 회전 [회전(R)] <완료>: ", new[] { "R" }, null);
                if (k != "R") return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var id in texts)
                    {
                        if (!(tr.GetObject(id, OpenMode.ForWrite) is DBText t)) continue;
                        t.Rotation += Math.PI / 2;
                        t.AdjustAlignment(Acad.Db);
                    }
                    tr.Commit();
                }
            }
        }
    }
}

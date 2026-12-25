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

[assembly: CommandClass(typeof(DaonCad.Civil.Alignment.ElCommands))]

namespace DaonCad.Civil.Alignment
{
    public enum ElTextAt
    {
        [Label("지정한 점 위")] Above,
        [Label("지정한 점 아래")] Below,
    }

    /// <summary>EL 명령 공통 설정 (축척·문자·소수·머리말)</summary>
    public class ElBaseSettings
    {
        [Setting("축척", "설정", Tip = "1000 = 도면 1이 1m (m 도면), 1 = mm 도면")]
        public double Scale { get; set; } = 1000;

        [Setting("레이어", "설정", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-EL";

        [Setting("문자 높이 (축척 1000 기준)", "설정", Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.3;

        [Setting("DimScale 적용", "설정", Tip = "체크하면 DIMSCALE × DIMTXT를 문자 높이로")]
        public bool DimScale { get; set; }

        [Setting("소수 자리", "설정")]
        public int Decimals { get; set; } = 3;

        [Setting("머리말", "설정", Tip = "예: EL= → EL=0.000")]
        public string Prefix { get; set; } = "EL=";

        [Setting("꼬리말", "설정")]
        public string Suffix { get; set; } = "";

        [Setting("시작할 때마다 축척 입력 묻기", "설정")]
        public bool AskScale { get; set; }

        [Setting("실행 중 이전 입력/선택 상태 유지", "설정", Tip = "EL을 직접 입력하면 다음에도 입력 상태로")]
        public bool KeepMode { get; set; } = true;

        public bool LastInput { get; set; }
        public double LastBase { get; set; }

        public double H => AlignDraw.ScaledHeight(TextHeight, Scale, DimScale);
        public string El(double v) => Prefix + Acad.Fmt(v, Decimals) + Suffix;
    }

    public sealed class RelElSettings : ElBaseSettings
    {
        [Setting("표기 위치", "표기", Column = 1)]
        public ElTextAt At { get; set; } = ElTextAt.Above;

        [Setting("수평 거리 함께 표기", "표기", Column = 1)]
        public bool ShowDistance { get; set; }

        [Setting("거리 머리말", "표기", Column = 1, EnableIf = "ShowDistance")]
        public string DistPrefix { get; set; } = "L=";

        public bool PolyMode { get; set; }
    }

    public enum DitchForm
    {
        [Label("형식-1 위 지시선")] Up,
        [Label("형식-2 아래 지시선")] Down,
        [Label("형식-3 ▽ 표시")] Triangle,
        [Label("형식-4 왼쪽 위 지시선")] UpLeft,
        [Label("형식-5 ▽ 표시 + 아래 선 (제방고·지반고)")] Level,
    }

    public sealed class DitchElSettings : ElBaseSettings
    {
        [Setting("표기 방식", "표기", Column = 1, Radio = true)]
        public DitchForm Form { get; set; } = DitchForm.Up;

        [Setting("선 레이어", "표기", Column = 1, Pick = PickKind.Layer)]
        public string LineLayer { get; set; } = "DC-EL-지시선";

        [Setting("문자 폭", "표기", Column = 1)]
        public double TextWidth { get; set; } = 1;

        [Setting("지시선 길이 (문자 높이 배수)", "표기", Column = 1)]
        public double LeaderFactor { get; set; } = 4;

        public bool PolyMode { get; set; }
    }

    public enum FoundMark
    {
        [Label("지시선 (화살표)")] Arrow,
        [Label("가로선")] HLine,
    }

    public sealed class FindElSettings : ElBaseSettings
    {
        [Setting("찾은 EL 표시", "표시", Column = 1, Radio = true)]
        public FoundMark Mark { get; set; } = FoundMark.Arrow;

        [Setting("지시선 세로 길이 / 가로선 길이 (축척 1000 기준)", "표시", Column = 1)]
        public double MarkLength { get; set; } = 2;

        public bool TargetSelect { get; set; }
    }

    public sealed class CopyElSettings
    {
        [Setting("축척", "설정", Tip = "1000 = m 도면, 1 = mm 도면")]
        public double Scale { get; set; } = 1000;

        [Setting("선택한 객체들 중 증감할 문자 하나만 고르기", "EL 증감 문자", Tip = "해제하면 숫자 있는 모든 문자")]
        public bool PickOne { get; set; }

        [Setting("특정 문자 포함된 문자만 (비우면 모두)", "EL 증감 문자", EnableIf = "!PickOne", Tip = "예: EL")]
        public string Contains { get; set; } = "";

        [Setting("속성 블록 속성 값 증감", "EL 증감 문자")]
        public bool Attributes { get; set; } = true;

        [Setting("소수 자리 자동 (원래 문자대로)", "소수 자리", Column = 1)]
        public bool AutoDecimals { get; set; } = true;

        [Setting("고정 소수 자리", "소수 자리", Column = 1, EnableIf = "!AutoDecimals")]
        public int Decimals { get; set; } = 3;

        [Setting("값이 0일 때 ± 기호", "소수 자리", Column = 1)]
        public bool ZeroPm { get; set; } = true;
    }

    public enum PfMark
    {
        [Label("지시선")] Leader,
        [Label("수직선")] Vertical,
    }

    public sealed class ProfileElSettings
    {
        [Setting("측점 구분", "설정", Radio = true)]
        public StationKind Kind { get; set; } = StationKind.Sta;

        [Setting("시작 거리", "설정", Tip = "숫자 또는 0+000")]
        public string StartDistance { get; set; } = "0";

        [Setting("NO 측점 간격", "설정", EnableIf = "Kind=No")]
        public double NoInterval { get; set; } = 20;

        [Setting("H 축척", "설정", Options = ProfileBaseSettings.HScales)]
        public double HScale { get; set; } = 1000;

        [Setting("V 축척", "설정", Options = ProfileBaseSettings.VScales)]
        public double VScale { get; set; } = 200;

        [Setting("소수 자리", "설정")]
        public int Decimals { get; set; } = 3;

        [Setting("머리말", "설정")]
        public string Prefix { get; set; } = "EL=";

        [Setting("CSV 파일로 (엑셀 대신)", "설정")]
        public bool FromFile { get; set; }

        [Setting("엑셀 시트 선택", "설정")]
        public bool ChooseSheet { get; set; }

        [Setting("레이어", "표기", Column = 1, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-종단-EL찾기";

        [Setting("문자 글꼴 (문자 스타일)", "표기", Column = 1, Pick = PickKind.TextStyle)]
        public string TextStyle { get; set; } = "";

        [Setting("문자 높이", "표기", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2;

        [Setting("선 길이", "표기", Column = 1, Tip = "측점도 쓰면 문자 높이 10배 이상")]
        public double LineLength { get; set; } = 25;

        [Setting("표기 종류", "표기", Column = 1)]
        public PfMark Mark { get; set; } = PfMark.Leader;

        [Setting("표기 위치", "표기", Column = 1)]
        public ElTextAt At { get; set; } = ElTextAt.Below;

        [Setting("측점도 표기", "표기", Column = 1)]
        public bool ShowStation { get; set; } = true;

        [Setting("엑셀 표기1·표기2도", "표기", Column = 1, Tip = "자료: 누가거리(측점), 찾을 EL, 표기1, 표기2")]
        public bool ShowExtra { get; set; } = true;
    }

    public enum AutoEl
    {
        [Label("점 지정")] None,
        [Label("두 점 사이 정수 EL만")] Integers,
        [Label("시작점에서 지정 거리마다")] Interval,
    }

    public sealed class BetweenElSettings
    {
        [Setting("축척", "설정")]
        public double Scale { get; set; } = 1000;

        [Setting("EL 표시 문자", "설정")]
        public string Prefix { get; set; } = "EL=";

        [Setting("EL 소수 자리", "설정")]
        public int Decimals { get; set; } = 3;

        [Setting("문자 높이", "설정", Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.5;

        [Setting("거리 표기", "설정")]
        public bool ShowDistance { get; set; }

        [Setting("거리 머리말", "설정", EnableIf = "ShowDistance")]
        public string DistPrefix { get; set; } = "L=";

        [Setting("3D 거리 (해제 = 2D)", "설정", EnableIf = "ShowDistance")]
        public bool Dist3d { get; set; }

        [Setting("문자 레이어", "설정", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-EL";

        [Setting("지시선 그리기", "기타", Column = 1)]
        public bool Leader { get; set; }

        [Setting("연속으로 EL 산출", "기타", Column = 1)]
        public bool Continuous { get; set; } = true;

        [Setting("EL 위치에 점(Point) 생성", "기타", Column = 1)]
        public bool MakePoint { get; set; }

        [Setting("생성된 점 Z에 EL 값", "기타", Column = 1, EnableIf = "MakePoint")]
        public bool PointZ { get; set; } = true;

        [Setting("점 레이어", "기타", Column = 1, Pick = PickKind.Layer, EnableIf = "MakePoint")]
        public string PointLayer { get; set; } = "DC-EL-점";

        [Setting("EL 표기 점 지정 없이", "기타", Column = 1, Radio = true)]
        public AutoEl Auto { get; set; } = AutoEl.None;

        [Setting("지정 거리 (m) / 정수 EL 간격", "기타", Column = 1, EnableIf = "Auto=Interval|Integers")]
        public double AutoStep { get; set; } = 1;
    }

    public enum SlopeRun
    {
        [Label("선택 선 상의 EL")] OnLine,
        [Label("두 점 선상의 EL")] TwoPoints,
    }

    public sealed class SlopeElSettings
    {
        [Setting("실행 방식", "기본 설정", Radio = true)]
        public SlopeRun Mode { get; set; } = SlopeRun.OnLine;

        [Setting("경사 입력: % (해제 = 1:N)", "기본 설정", Tip = "해제해도 2* 처럼 *를 붙이면 %")]
        public bool Percent { get; set; }

        [Setting("평면 축척", "기본 설정")]
        public double Scale { get; set; } = 1000;

        [Setting("문자 높이", "기본 설정", Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.3;

        [Setting("소수 자리", "기본 설정")]
        public int Decimals { get; set; } = 2;

        [Setting("머리말", "기본 설정")]
        public string Prefix { get; set; } = "EL=";

        [Setting("여러 점 산출", "기본 설정")]
        public bool Multiple { get; set; } = true;

        [Setting("레이어", "기본 설정", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-EL";

        public bool LastInput { get; set; }
        public string LastSlope { get; set; } = "100";
    }

    public enum VertexOut
    {
        [Label("3D 폴리선 생성")] Poly,
        [Label("3D 폴리선 생성, EL 표기")] PolyText,
        [Label("생성 없음, EL만 표기")] Text,
    }

    public sealed class VertexElSettings
    {
        [Setting("실행 설정", "실행 설정", Radio = true)]
        public VertexOut Output { get; set; } = VertexOut.PolyText;

        [Setting("선택한 원본 폴리선 삭제", "실행 설정", EnableIf = "Output=Poly|PolyText")]
        public bool DeleteOriginal { get; set; }

        [Setting("EL 소수", "실행 설정")]
        public int Decimals { get; set; } = 3;

        [Setting("축척", "실행 설정")]
        public double Scale { get; set; } = 1000;

        [Setting("3D 폴리선 레이어", "레이어", Column = 1, Pick = PickKind.Layer)]
        public string PolyLayer { get; set; } = "DC-계획-3D경계";

        [Setting("EL 문자 높이", "레이어", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.5;

        [Setting("EL 문자 레이어", "레이어", Column = 1, Pick = PickKind.Layer)]
        public string TextLayer { get; set; } = "DC-계획-EL";
    }

    /// <summary>
    /// EL 명령: ELREL 상대 EL, ELDITCH 측구 EL, ELFIND EL 표시, ELCOPY 단면 EL 문자 복사 증감, ELPF 종단 여러 EL 찾아 표기,
    /// ELBTW 두 점 사이 EL, ELSLP 경사 입력해 평면 EL, ELVTX 경계 정점 계획고
    /// </summary>
    public sealed class ElCommands
    {
        private static Point3d F(Point3d p) => Align.Flat(p);

        /// <summary>기준 EL 묻기 (C 축척, S 설정). 결과 false면 취소.</summary>
        private static bool AskBase<T>(string code, string title, T s, ref double el) where T : ElBaseSettings
        {
            if (!Acad.IsConsole && SettingsDialog.Show(code, title, "EL 문자 설정", s, new[] { new DialogAction("go", "실행") }) == null) return false;
            Acad.Write($"\n<현재 설정 : 기준 EL = {s.LastBase.ToString("0.###", CultureInfo.InvariantCulture)}, 축척 = {s.Scale.ToString("0.###", CultureInfo.InvariantCulture)}>");
            if (s.AskScale)
            {
                var sc = Acad.GetDouble($"축척 <{s.Scale}>: ", s.Scale, false);
                if (sc == null) return false;
                s.Scale = sc.Value;
            }
            while (true)
            {
                var (v, kw) = AlignDraw.AskEl("기준점 EL값", s.KeepMode && s.LastInput, "축척 변경(C)", "설정 변경(S)");
                if (kw == "C")
                {
                    var sc = Acad.GetDouble($"축척 <{s.Scale}>: ", s.Scale, false);
                    if (sc != null) { s.Scale = sc.Value; SettingsStore.Save(code, s); }
                    continue;
                }
                if (kw == "S")
                {
                    if (SettingsDialog.Show(code, title, "EL 문자 설정", s, new[] { new DialogAction("go", "확인") }) == null) return false;
                    continue;
                }
                if (v == null) return false;
                el = v.Value;
                s.LastBase = el;
                s.LastInput = AlignDraw.LastWasInput;
                SettingsStore.Save(code, s);
                return true;
            }
        }

        // ── ELREL ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "ELREL", CommandFlags.Modal)]
        public void Relative()
        {
            const string code = "ELREL";
            var s = SettingsStore.Load<RelElSettings>(code);
            double baseEl = 0;
            if (!AskBase(code, "상대 EL 구하기", s, ref baseEl)) return;
            var bp = Acad.GetPoint("기준점 지정: ");
            if (bp == null) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 2);
                double h = s.H;
                void Label(Point3d p)
                {
                    double el = ElMath.Rel(baseEl, bp.Value.Y, p.Y, s.Scale);
                    bool above = s.At == ElTextAt.Above;
                    var at = F(p) + new Vector3d(0, above ? h * 0.4 : -h * 0.4, 0);
                    Acad.AddText(tr, at, h, s.El(el), s.Layer, 0, TextHorizontalMode.TextCenter, above ? TextVerticalMode.TextBottom : TextVerticalMode.TextTop);
                    if (s.ShowDistance)
                    {
                        double dx = Math.Abs(p.X - bp.Value.X) * s.Scale / 1000.0;
                        var at2 = at + new Vector3d(0, above ? -h * 1.8 : -h * 1.6, 0);
                        if (above) at2 = F(p) + new Vector3d(0, -h * 0.4, 0);
                        Acad.AddText(tr, at2, h, s.DistPrefix + Acad.Fmt(dx, s.Decimals), s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop);
                    }
                    n++;
                }
                while (true)
                {
                    if (s.PolyMode)
                    {
                        var o = new PromptEntityOptions("\n정점에 EL 표기할 폴리선 선택 또는 [EL 표기점 지정(S)]: ") { AllowNone = true };
                        o.Keywords.Add("S"); o.AppendKeywordsToMessage = false;
                        var r = Acad.Ed.GetEntity(o);
                        if (r.Status == PromptStatus.Keyword) { s.PolyMode = false; continue; }
                        if (r.Status != PromptStatus.OK) break;
                        if (tr.GetObject(r.ObjectId, OpenMode.ForRead) is Curve c) foreach (var v in AlignDraw.Vertices(c)) Label(new Point3d(v.X, v.Y, 0));
                        continue;
                    }
                    var po = new PromptPointOptions("\nEL 표기점 지정 또는 [폴리선 선택(E)]: ") { AllowNone = true };
                    po.Keywords.Add("E"); po.AppendKeywordsToMessage = false;
                    var pr = Acad.Ed.GetPoint(po);
                    if (pr.Status == PromptStatus.Keyword) { s.PolyMode = true; continue; }
                    if (pr.Status != PromptStatus.OK) break;
                    Label(pr.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem));
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            SettingsStore.Save(code, s);
            Acad.Write($"\nEL {n}개 표기");
        }

        // ── ELDITCH ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "ELDITCH", CommandFlags.Modal)]
        public void Ditch()
        {
            const string code = "ELDITCH";
            var s = SettingsStore.Load<DitchElSettings>(code);
            double baseEl = 0;
            if (!AskBase(code, "측구 EL 구하기", s, ref baseEl)) return;
            var bp = Acad.GetPoint("기준점 지정: ");
            if (bp == null) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 2);
                Acad.EnsureLayer(tr, s.LineLayer, 1);
                void Label(Point3d p0)
                {
                    var p = F(p0);
                    double el = ElMath.Rel(baseEl, bp.Value.Y, p.Y, s.Scale);
                    DrawDitch(tr, p, s.El(el), s);
                    n++;
                }
                while (true)
                {
                    if (s.PolyMode)
                    {
                        var o = new PromptEntityOptions("\n정점에 EL 표기할 폴리선 선택 또는 [EL 표기점 지정(S)]: ") { AllowNone = true };
                        o.Keywords.Add("S"); o.AppendKeywordsToMessage = false;
                        var r = Acad.Ed.GetEntity(o);
                        if (r.Status == PromptStatus.Keyword) { s.PolyMode = false; continue; }
                        if (r.Status != PromptStatus.OK) break;
                        if (tr.GetObject(r.ObjectId, OpenMode.ForRead) is Curve c) foreach (var v in AlignDraw.Vertices(c)) Label(new Point3d(v.X, v.Y, 0));
                        continue;
                    }
                    var po = new PromptPointOptions("\nEL 표기점 지정 또는 [폴리선 선택(E)]: ") { AllowNone = true };
                    po.Keywords.Add("E"); po.AppendKeywordsToMessage = false;
                    var pr = Acad.Ed.GetPoint(po);
                    if (pr.Status == PromptStatus.Keyword) { s.PolyMode = true; continue; }
                    if (pr.Status != PromptStatus.OK) break;
                    Label(pr.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem));
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            SettingsStore.Save(code, s);
            Acad.Write($"\nEL {n}개 표기");
        }

        private static void DrawDitch(Transaction tr, Point3d p, string text, DitchElSettings s)
        {
            double h = s.H, len = h * Math.Max(1, s.LeaderFactor), w = text.Length * h * 0.75 * Math.Max(0.3, s.TextWidth) + h;
            var up = Vector3d.YAxis; var right = Vector3d.XAxis;
            void T(Point3d at, TextHorizontalMode hm) =>
                AlignDraw.Text(tr, at, h, text, s.Layer, 0, hm, TextVerticalMode.TextBottom, s.TextWidth);
            switch (s.Form)
            {
                case DitchForm.Up:
                case DitchForm.Down:
                {
                    var k = s.Form == DitchForm.Up ? 1 : -1;
                    var knee = p + up * len * k + right * len * 0.5;
                    Acad.AddLine(tr, p, knee, s.LineLayer);
                    Acad.AddLine(tr, knee, knee + right * w, s.LineLayer);
                    T(knee + right * (w / 2) + up * h * 0.3, TextHorizontalMode.TextCenter);
                    break;
                }
                case DitchForm.UpLeft:
                {
                    var knee = p + up * len - right * len * 0.5;
                    Acad.AddLine(tr, p, knee, s.LineLayer);
                    Acad.AddLine(tr, knee, knee - right * w, s.LineLayer);
                    T(knee - right * (w / 2) + up * h * 0.3, TextHorizontalMode.TextCenter);
                    break;
                }
                default:
                {
                    double t = h * 0.8;
                    var tri = new[] { new Point2d(p.X, p.Y), new Point2d(p.X - t / 2, p.Y + t * 0.87), new Point2d(p.X + t / 2, p.Y + t * 0.87), new Point2d(p.X, p.Y) };
                    Acad.AddPolyline(tr, tri, s.LineLayer);
                    var y = p.Y + t * 0.87;
                    Acad.AddLine(tr, new Point3d(p.X - w / 2, y, 0), new Point3d(p.X + w / 2, y, 0), s.LineLayer);
                    if (s.Form == DitchForm.Level) Acad.AddLine(tr, new Point3d(p.X - w / 2, p.Y, 0), new Point3d(p.X + w / 2, p.Y, 0), s.LineLayer);
                    T(new Point3d(p.X, y + h * 0.3, 0), TextHorizontalMode.TextCenter);
                    break;
                }
            }
        }

        // ── ELFIND ──────────────────────────────────────────

        [CommandMethod("DAONCAD", "ELFIND", CommandFlags.Modal)]
        public void Find()
        {
            const string code = "ELFIND";
            var s = SettingsStore.Load<FindElSettings>(code);
            double baseEl = 0;
            if (!AskBase(code, "EL 표시", s, ref baseEl)) return;
            var bp = Acad.GetPoint("기준점 지정: ");
            if (bp == null) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 2);
                double h = s.H, len = s.MarkLength * 1000.0 / s.Scale;
                double x = bp.Value.X;
                while (true)
                {
                    double? target;
                    if (s.TargetSelect && s.KeepMode)
                    {
                        var (v, kw) = AlignDraw.AskEl("표시할 EL값", false);
                        target = v;
                    }
                    else
                    {
                        var o = new PromptDoubleOptions("\n표시할 EL값 입력 또는 [EL값 선택(E)]: ") { AllowNone = true };
                        o.Keywords.Add("E"); o.AppendKeywordsToMessage = false;
                        var r = Acad.Ed.GetDouble(o);
                        if (r.Status == PromptStatus.Keyword)
                        {
                            var (id, text, _) = AlignDraw.PickText("찾을 EL 값 문자 선택: ");
                            target = id.IsNull ? null : SectionMath.LastNumber(text);
                            if (s.KeepMode) s.TargetSelect = true;
                        }
                        else target = r.Status == PromptStatus.OK ? r.Value : (double?)null;
                    }
                    if (target == null) break;
                    var xp = Acad.GetPoint($"표시 위치 지정 <기준점 X>: ");
                    if (xp != null) x = xp.Value.X;
                    double y = ElMath.YOf(baseEl, bp.Value.Y, target.Value, s.Scale);
                    var p = new Point3d(x, y, 0);
                    if (s.Mark == FoundMark.Arrow)
                    {
                        var top = p + new Vector3d(0, len, 0);
                        Acad.AddLine(tr, top, p, s.Layer);
                        double a = h * 0.6;
                        var head = new Solid(p, new Point3d(p.X - a / 3, p.Y + a, 0), new Point3d(p.X + a / 3, p.Y + a, 0));
                        Acad.Add(tr, head, s.Layer);
                        Acad.AddText(tr, top + new Vector3d(h * 0.3, 0, 0), h, s.El(target.Value), s.Layer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextTop);
                    }
                    else
                    {
                        Acad.AddLine(tr, p - new Vector3d(len / 2, 0, 0), p + new Vector3d(len / 2, 0, 0), s.Layer);
                        Acad.AddText(tr, p + new Vector3d(0, h * 0.3, 0), h, s.El(target.Value), s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    }
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            SettingsStore.Save(code, s);
            Acad.Write($"\nEL {n}개 표시");
        }

        // ── ELCOPY ──────────────────────────────────────────

        [CommandMethod("DAONCAD", "ELCOPY", CommandFlags.Modal)]
        public void CopyEl()
        {
            const string code = "ELCOPY";
            var s = SettingsStore.Load<CopyElSettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "단면 EL 값 문자 복사 증감", "미리 그려 놓은 EL 표기 모양을 복사해 높이만큼 EL 숫자를 바꿉니다.", s, new[] { new DialogAction("go", "실행") }) == null) return;
            ObjectId[] ids;
            while (true)
            {
                Acad.Write($"\n<현재 설정 : 축척 = {s.Scale.ToString("0.###", CultureInfo.InvariantCulture)}, 소수자리 = {(s.AutoDecimals ? "자동" : s.Decimals.ToString())}>");
                var o = new PromptSelectionOptions { MessageForAdding = "\n숫자 있는 문자가 포함된 객체 선택 또는 [축척 변경(E)/설정 변경(S)]: " };
                o.Keywords.Add("E"); o.Keywords.Add("S");
                string kw = null;
                o.KeywordInput += (_, e) => kw = e.Input;
                var r = Acad.Ed.GetSelection(o);
                if (kw == "E") { var sc = Acad.GetDouble($"축척 <{s.Scale}>: ", s.Scale, false); if (sc != null) { s.Scale = sc.Value; SettingsStore.Save(code, s); } continue; }
                if (kw == "S") { if (SettingsDialog.Show(code, "단면 EL 값 문자 복사 증감", "미리 그려 놓은 EL 표기 모양을 복사해 높이만큼 EL 숫자를 바꿉니다.", s, new[] { new DialogAction("go", "확인") }) == null) return; continue; }
                if (r.Status != PromptStatus.OK) return;
                ids = r.Value.GetObjectIds();
                break;
            }
            ObjectId only = ObjectId.Null;
            if (s.PickOne)
            {
                var (id, _, _) = AlignDraw.PickText("증감할 문자 선택: ");
                if (id.IsNull) return;
                only = id;
            }
            var bp = Acad.GetPoint("기준점 지정: ");
            if (bp == null) return;
            int n = 0;
            while (true)
            {
                var tp = Acad.GetPoint("EL 표기점 지정 (끝 = 엔터): ", bp);
                if (tp == null) break;
                double delta = (tp.Value.Y - bp.Value.Y) * s.Scale / 1000.0;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var map = new IdMapping();
                    Acad.Db.DeepCloneObjects(new ObjectIdCollection(ids), Acad.Db.CurrentSpaceId, map, false);
                    var move = Matrix3d.Displacement(tp.Value - bp.Value);
                    foreach (IdPair pair in map)
                    {
                        if (!pair.IsCloned || !pair.IsPrimary) continue;
                        if (!(tr.GetObject(pair.Value, OpenMode.ForWrite) is Entity e)) continue;
                        e.TransformBy(move);
                        bool target = only.IsNull || pair.Key == only;
                        if (e is BlockReference br)
                        {
                            if (!s.Attributes) continue;
                            foreach (ObjectId aid in br.AttributeCollection)
                            {
                                var at = (AttributeReference)tr.GetObject(aid, OpenMode.ForWrite);
                                var t = Shift(at.TextString, delta, s);
                                if (t != null) at.TextString = t;
                            }
                            continue;
                        }
                        if (!target) continue;
                        if (e is DBText dt) { var t = Shift(dt.TextString, delta, s); if (t != null) dt.TextString = t; }
                        else if (e is MText mt) { var t = Shift(mt.Contents, delta, s); if (t != null) mt.Contents = t; }
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                n++;
            }
            Acad.Write($"\n{n}곳에 복사");
        }

        private static string Shift(string text, double delta, CopyElSettings s)
        {
            if (!string.IsNullOrEmpty(s.Contains) && !s.PickOne && (text ?? "").IndexOf(s.Contains, StringComparison.OrdinalIgnoreCase) < 0) return null;
            return ElMath.ShiftText(text, delta, s.AutoDecimals ? (int?)null : s.Decimals, s.ZeroPm);
        }

        // ── ELPF ────────────────────────────────────────────

        [CommandMethod("DAONCAD", "ELPF", CommandFlags.Modal)]
        public void ProfileEls()
        {
            const string code = "ELPF";
            var s = SettingsStore.Load<ProfileElSettings>(code);
            if (SettingsDialog.Show(code, "종단 여러 EL 찾아 표기", "엑셀(CSV)의 누가거리(측점)·찾을 EL·표기1·표기2로 종단에 지장물 등의 EL 위치를 표기합니다.", s,
                new[] { new DialogAction("go", "실행") }) == null) return;
            var origin = Station.Parse(s.StartDistance, s.Kind, s.NoInterval);
            if (!origin.HasValue || !(s.HScale > 0) || !(s.VScale > 0) || !(s.TextHeight > 0) ||
                s.Decimals < 0 || s.Decimals > 12 || s.Kind == StationKind.No && !(s.NoInterval > 0))
            { Acad.Write("\n시작 측점, 축척, 문자 높이와 소수 자리(0~12)를 확인하세요."); return; }
            var sp = Acad.GetPoint("종단 시작점 지정: ");
            if (sp == null) return;
            var el0 = Acad.GetNumberFromTextOrInput("종단 시작점의 EL 값 문자 선택");
            if (el0 == null) return;
            var rows = AlignDraw.ReadRows(s.FromFile, "누가거리(측점), 찾을 EL, 표기1, 표기2", s.ChooseSheet);
            if (rows == null) return;
            double start = origin.Value;
            var f = new ProfileFrame(s.HScale, s.VScale) { OriginX = sp.Value.X, OriginSta = start, RefY = sp.Value.Y, RefEl = el0.Value };
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 6);
                Acad.UseTextStyle(tr, s.TextStyle);
                double h = s.TextHeight;
                foreach (var r in rows)
                {
                    if (r.Length < 2) continue;
                    var sta = Station.Parse(r[0], s.Kind, s.NoInterval);
                    var el = AlignDraw.Num(r[1]);
                    if (sta == null || el == null || !AlignmentData.Finite(el.Value)) continue;
                    var p = new Point3d(f.X(sta.Value), f.Y(el.Value), 0);
                    int k = s.At == ElTextAt.Below ? -1 : 1;
                    var end = p + new Vector3d(0, s.LineLength * k, 0);
                    Acad.AddLine(tr, p, end, s.Layer);
                    string elText = s.Prefix + Acad.Fmt(el.Value, s.Decimals);
                    string staText = Station.Format(sta.Value, s.Kind, s.NoInterval, 3, true);
                    if (s.Mark == PfMark.Leader)
                    {
                        // 선 따라 세로 문자: 왼쪽 EL, 오른쪽 측점
                        double y0 = Math.Min(p.Y, end.Y) + s.LineLength * 0.08;
                        Acad.AddText(tr, new Point3d(p.X - h * 0.4, y0, 0), h, elText, s.Layer, Math.PI / 2);
                        if (s.ShowStation) Acad.AddText(tr, new Point3d(p.X + h * 1.4, y0, 0), h, staText, s.Layer, Math.PI / 2);
                    }
                    else
                    {
                        Acad.AddText(tr, end + new Vector3d(0, h * 0.4 * k, 0), h, s.ShowStation ? $"{elText} ({staText})" : elText, s.Layer, 0,
                            TextHorizontalMode.TextCenter, k > 0 ? TextVerticalMode.TextBottom : TextVerticalMode.TextTop);
                    }
                    if (s.ShowExtra)
                    {
                        var far = s.Mark == PfMark.Leader ? end : end + new Vector3d(0, h * 1.8 * k, 0);
                        if (r.Length > 2 && r[2].Trim().Length > 0)
                            Acad.AddText(tr, far + new Vector3d(0, h * 0.4 * k, 0), h, r[2].Trim(), s.Layer, 0, TextHorizontalMode.TextCenter, k > 0 ? TextVerticalMode.TextBottom : TextVerticalMode.TextTop);
                        if (r.Length > 3 && r[3].Trim().Length > 0)
                            Acad.AddText(tr, far + new Vector3d(0, h * 2.0 * k, 0), h, r[3].Trim(), s.Layer, 0, TextHorizontalMode.TextCenter, k > 0 ? TextVerticalMode.TextBottom : TextVerticalMode.TextTop);
                    }
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\nEL {n}개 표기");
        }

        // ── ELBTW ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "ELBTW", CommandFlags.Modal)]
        public void Between()
        {
            const string code = "ELBTW";
            var s = SettingsStore.Load<BetweenElSettings>(code);
            var key = SettingsDialog.Show(code, "두 점사이 EL 구하기", "두 점(Z)·폴리선·3D 폴리선·두 문자 사이의 EL을 산출하거나 폴리선 정점 Z를 보간합니다.", s,
                new[] { new DialogAction("go", "두 점 지정"), new DialogAction("PL", "폴리선 선택"), new DialogAction("P3", "3D 폴리선"), new DialogAction("TX", "두 문자 선택"), new DialogAction("VI", "폴리선 정점 보간") });
            if (key == null) return;
            if (key == "VI") { VertexInterp(s); return; }
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 2);
                if (s.MakePoint) Acad.EnsureLayer(tr, s.PointLayer, 2);
                int n = 0;
                void Label(Point3d p, double el, double dist)
                {
                    double h = s.TextHeight;
                    var at = F(p);
                    if (s.Leader)
                    {
                        var knee = at + new Vector3d(h * 2, h * 2, 0);
                        double w = (s.Prefix.Length + 6) * h * 0.75;
                        Acad.AddLine(tr, at, knee, s.Layer);
                        Acad.AddLine(tr, knee, knee + new Vector3d(w, 0, 0), s.Layer);
                        at = knee + new Vector3d(w / 2, 0, 0);
                    }
                    Acad.AddText(tr, at + new Vector3d(0, h * 0.3, 0), h, s.Prefix + Acad.Fmt(el, s.Decimals), s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    if (s.ShowDistance)
                        Acad.AddText(tr, at - new Vector3d(0, h * 0.3, 0), h, s.DistPrefix + Acad.Fmt(dist, s.Decimals), s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop);
                    if (s.MakePoint) Acad.Add(tr, new DBPoint(new Point3d(p.X, p.Y, s.PointZ ? el : 0)), s.PointLayer);
                    n++;
                }
                double k = s.Scale / 1000.0;

                if (key == "P3")
                {
                    var o = new PromptEntityOptions("\n3D 폴리선 선택: ");
                    o.SetRejectMessage("\n3D 폴리선을 선택하세요."); o.AddAllowedClass(typeof(Polyline3d), true);
                    var r = Acad.Ed.GetEntity(o);
                    if (r.Status != PromptStatus.OK) return;
                    var c = (Polyline3d)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                    do
                    {
                        var p = Acad.GetPoint("EL 산출 점 지정 (끝 = 엔터): ");
                        if (p == null) break;
                        var q = c.GetClosestPointTo(new Point3d(p.Value.X, p.Value.Y, c.StartPoint.Z), Vector3d.ZAxis, false);
                        double d3 = c.GetDistAtPoint(q);
                        Label(q, q.Z, (s.Dist3d ? d3 : PlanDist(c, q)) * k);
                    } while (s.Continuous);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\nEL {n}개");
                    return;
                }

                // 두 점(또는 두 문자, 폴리선 위 두 점)과 각 EL
                Curve path = null;
                Point3d a, b; double za, zb;
                if (key == "PL")
                {
                    var id = Acad.PickCurve("폴리선 선택: ");
                    if (id.IsNull) return;
                    path = (Curve)tr.GetObject(id, OpenMode.ForRead);
                }
                if (key == "TX")
                {
                    var t1 = PickElText("첫번째 EL 문자 선택: ", tr); if (t1 == null) return;
                    var t2 = PickElText("두번째 EL 문자 선택: ", tr); if (t2 == null) return;
                    (a, za) = t1.Value; (b, zb) = t2.Value;
                }
                else
                {
                    var p1 = Acad.GetPoint("EL 계산 시작점 지정: "); if (p1 == null) return;
                    var e1 = Acad.GetDouble($"시작점 EL <{p1.Value.Z.ToString("0.###", CultureInfo.InvariantCulture)}>: ", p1.Value.Z); if (e1 == null) return;
                    var p2 = Acad.GetPoint("EL 계산 끝점 지정: ", p1); if (p2 == null) return;
                    var e2 = Acad.GetDouble($"끝점 EL <{p2.Value.Z.ToString("0.###", CultureInfo.InvariantCulture)}>: ", p2.Value.Z); if (e2 == null) return;
                    a = p1.Value; b = p2.Value; za = e1.Value; zb = e2.Value;
                }
                Func<Point3d, (Point3d at, double t, double dist)> where;
                if (path != null)
                {
                    double da = path.GetDistAtPoint(path.GetClosestPointTo(a, false)), db = path.GetDistAtPoint(path.GetClosestPointTo(b, false));
                    where = p =>
                    {
                        var q = path.GetClosestPointTo(p, false);
                        double d = path.GetDistAtPoint(q);
                        return (q, Math.Abs(db - da) < 1e-12 ? 0 : (d - da) / (db - da), Math.Abs(d - da));
                    };
                }
                else
                {
                    where = p =>
                    {
                        double t = ElMath.T((a.X, a.Y), (b.X, b.Y), (p.X, p.Y));
                        double plan = Math.Sqrt(Math.Pow(p.X - a.X, 2) + Math.Pow(p.Y - a.Y, 2));
                        return (p, t, plan);
                    };
                }
                double El(double t) => za + (zb - za) * t;
                double Dist(double plan, double el) => (s.Dist3d ? Math.Sqrt(Math.Pow(plan * k, 2) + Math.Pow(el - za, 2)) : plan * k);
                if (s.Auto != AutoEl.None)
                {
                    var pts = new List<(Point3d at, double el, double dist)>();
                    double total = path != null ? Math.Abs(where(b).dist) : Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));
                    Point3d At(double t) => path != null
                        ? path.GetPointAtDist(Math.Max(0, Math.Min(path.GetDistanceAtParameter(path.EndParam), path.GetDistAtPoint(path.GetClosestPointTo(a, false)) + t * (path.GetDistAtPoint(path.GetClosestPointTo(b, false)) - path.GetDistAtPoint(path.GetClosestPointTo(a, false))))))
                        : a + (b - a) * t;
                    if (s.Auto == AutoEl.Integers)
                        foreach (var (el, t) in ElMath.IntegerEls(za, zb, s.AutoStep <= 0 ? 1 : s.AutoStep)) pts.Add((At(t), el, t * total));
                    else
                    {
                        double step = s.AutoStep / k;
                        for (double d = 0; d <= total + 1e-9 && step > 0; d += step) { double t = total < 1e-12 ? 0 : d / total; pts.Add((At(t), El(t), d)); }
                    }
                    foreach (var (at, el, d) in pts) Label(at, el, Dist(d, el));
                }
                else
                    do
                    {
                        var p = Acad.GetPoint("EL 산출 점 지정 (끝 = 엔터): ");
                        if (p == null) break;
                        var w = where(p.Value);
                        Label(w.at, El(w.t), Dist(w.dist, El(w.t)));
                    } while (s.Continuous);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\nEL {n}개");
            }
        }

        private static (Point3d, double)? PickElText(string msg, Transaction tr)
        {
            var (id, text, _) = AlignDraw.PickText(msg);
            if (id.IsNull) return null;
            var v = SectionMath.LastNumber(text);
            if (v == null) { Acad.Write("\n숫자가 없습니다."); return null; }
            var o = tr.GetObject(id, OpenMode.ForRead);
            Point3d p = o is DBText t ? (t.HorizontalMode == TextHorizontalMode.TextLeft && t.VerticalMode == TextVerticalMode.TextBase ? t.Position : t.AlignmentPoint)
                : o is MText m ? m.Location : Point3d.Origin;
            return (F(p), v.Value);
        }

        /// <summary>3D 폴리선 시작부터 q까지 평면 거리</summary>
        private static double PlanDist(Curve c, Point3d q)
        {
            double target = c.GetDistAtPoint(q), acc = 0, len = c.GetDistanceAtParameter(c.EndParam);
            int n = Math.Max(1, (int)Math.Ceiling(len / 0.5));
            var prev = c.StartPoint;
            for (int i = 1; i <= n; i++)
            {
                double d = Math.Min(target, len * i / n);
                var p = c.GetPointAtDist(d);
                acc += Math.Sqrt(Math.Pow(p.X - prev.X, 2) + Math.Pow(p.Y - prev.Y, 2));
                prev = p;
                if (d >= target) break;
            }
            return acc;
        }

        /// <summary>폴리선 정점 Z 보간: 알고 있는 두 정점 EL로 거리 비례 → 3D 폴리선</summary>
        private static void VertexInterp(BetweenElSettings s)
        {
            var id = Acad.PickCurve("정점 Z를 보간할 폴리선 선택: ");
            if (id.IsNull) return;
            var p1 = Acad.GetPoint("EL 아는 첫 정점 지정: "); if (p1 == null) return;
            var e1 = Acad.GetDouble("첫 정점 EL: "); if (e1 == null) return;
            var p2 = Acad.GetPoint("EL 아는 둘째 정점 지정: "); if (p2 == null) return;
            var e2 = Acad.GetDouble("둘째 정점 EL: "); if (e2 == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
                var verts = AlignDraw.Vertices(c).Select(v => new Point3d(v.X, v.Y, 0)).ToList();
                bool closed = c.Closed && verts.Count > 2;
                if (closed) verts.RemoveAt(verts.Count - 1);
                var ds = verts.Select(v => c.GetDistAtPoint(c.GetClosestPointTo(v, false))).ToList();
                double d1 = c.GetDistAtPoint(c.GetClosestPointTo(F(p1.Value), Vector3d.ZAxis, false)), d2 = c.GetDistAtPoint(c.GetClosestPointTo(F(p2.Value), Vector3d.ZAxis, false));
                if (Math.Abs(d2 - d1) < 1e-9) { Acad.Write("\n두 점이 같습니다."); return; }
                var pl = new Polyline3d();
                Acad.Add(tr, pl, c.Layer);
                for (int i = 0; i < verts.Count; i++)
                {
                    double z = e1.Value + (e2.Value - e1.Value) * (ds[i] - d1) / (d2 - d1);
                    var v = new PolylineVertex3d(new Point3d(verts[i].X, verts[i].Y, z));
                    pl.AppendVertex(v);
                    global::DaonCad.Core.AnnotationFont.Register(tr, v, true);
                }
                pl.Closed = closed;
                c.UpgradeOpen();
                c.Erase();
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n정점 {verts.Count}개 Z 보간 → 3D 폴리선");
            }
        }

        // ── ELSLP ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "ELSLP", CommandFlags.Modal)]
        public void Slope()
        {
            const string code = "ELSLP";
            var s = SettingsStore.Load<SlopeElSettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "경사 입력해 평면 EL 구하기", "기준 EL과 경사(1:N 또는 %)로 선 위·두 점 선상의 EL을 구합니다.", s, new[] { new DialogAction("go", "실행") }) == null) return;
            Acad.Write($"\n<현재 설정 : 평면축척 = {s.Scale.ToString("0.###", CultureInfo.InvariantCulture)}, 문자높이 = {s.TextHeight.ToString("0.###", CultureInfo.InvariantCulture)}, 소수자리 = {s.Decimals}>");
            Curve line = null;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (s.Mode == SlopeRun.OnLine)
                    while (true)
                    {
                        var o = new PromptEntityOptions("\n기준 선 선택 (없으면 엔터 = 두 점 선상) 또는 [설정 변경(S)]: ") { AllowNone = true };
                        o.Keywords.Add("S"); o.AppendKeywordsToMessage = false;
                        var r = Acad.Ed.GetEntity(o);
                        if (r.Status == PromptStatus.Keyword)
                        {
                            if (SettingsDialog.Show(code, "경사 입력해 평면 EL 구하기", "기준 EL과 경사(1:N 또는 %)로 선 위·두 점 선상의 EL을 구합니다.", s, new[] { new DialogAction("go", "확인") }) == null) return;
                            continue;
                        }
                        if (r.Status == PromptStatus.OK) line = tr.GetObject(r.ObjectId, OpenMode.ForRead) as Curve;
                        else if (r.Status != PromptStatus.None) return;
                        break;
                    }
                var (bel, _) = AlignDraw.AskEl("기준점 EL 값", s.LastInput);
                if (bel == null) return;
                s.LastInput = AlignDraw.LastWasInput;
                var st = Acad.GetString($"경사 입력 ({(s.Percent ? "%" : "1:N, % 입력시 * 사용 - 예:2*")}) <{s.LastSlope}>: ");
                if (st == null) return;
                if (st.Trim().Length == 0) st = s.LastSlope;
                var g = ElMath.ParseSlope(st, s.Percent);
                if (g == null) { Acad.Write("\n경사를 읽지 못했습니다."); return; }
                s.LastSlope = st;
                SettingsStore.Save(code, s);
                var bp = Acad.GetPoint("기준점 지정: ");
                if (bp == null) return;
                Acad.EnsureLayer(tr, s.Layer, 2);
                double k = s.Scale / 1000.0, h = s.TextHeight, db = 0;
                if (line != null) db = line.GetDistAtPoint(line.GetClosestPointTo(F(bp.Value), Vector3d.ZAxis, false));
                int n = 0;
                do
                {
                    var p = Acad.GetPoint("EL 산출점 지정 (끝 = 엔터): ", bp);
                    if (p == null) break;
                    double d; Point3d at;
                    if (line != null)
                    {
                        var q = line.GetClosestPointTo(F(p.Value), Vector3d.ZAxis, true);
                        var onLine = line.GetClosestPointTo(q, false);
                        double don = line.GetDistAtPoint(onLine);
                        d = don - db;
                        // 선 끝 너머(연장)는 끝 직선을 이어서
                        double ext = (onLine - q).Length;
                        if (ext > 1e-6) d += don >= line.GetDistanceAtParameter(line.EndParam) - 1e-9 ? ext : -ext;
                        at = q;
                    }
                    else { d = (F(p.Value) - F(bp.Value)).Length; at = F(p.Value); }
                    double el = bel.Value + d * k * g.Value;
                    Acad.AddText(tr, at + new Vector3d(0, h * 0.4, 0), h, s.Prefix + Acad.Fmt(el, s.Decimals), s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    n++;
                } while (s.Multiple);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\nEL {n}개 (경사 {g.Value * 100:0.###}%)");
            }
        }

        // ── ELVTX ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "ELVTX", CommandFlags.Modal)]
        public void Vertices()
        {
            const string code = "ELVTX";
            var s = SettingsStore.Load<VertexElSettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "경계 각 정점에 계획고 설정", "기준 EL과 횡·종 방향 % 경사로 경계 정점 EL을 구해 3D 폴리선·EL 문자를 만듭니다.", s, new[] { new DialogAction("go", "실행") }) == null) return;
            ObjectId bid;
            while (true)
            {
                var o = new PromptEntityOptions("\n경계 폴리선 선택 또는 [설정 변경(S)]: ");
                o.Keywords.Add("S"); o.AppendKeywordsToMessage = false;
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    if (SettingsDialog.Show(code, "경계 각 정점에 계획고 설정", "기준 EL과 횡·종 방향 % 경사로 경계 정점 EL을 구해 3D 폴리선·EL 문자를 만듭니다.", s, new[] { new DialogAction("go", "확인") }) == null) return;
                    continue;
                }
                if (r.Status != PromptStatus.OK) return;
                bid = r.ObjectId;
                break;
            }
            var (bel, _) = AlignDraw.AskEl("기준점 EL 값", false);
            if (bel == null) return;
            var bp = Acad.GetPoint("기준점 지정: ");
            if (bp == null) return;
            Vector3d u;
            var po = new PromptPointOptions("\n기준점에서 횡 방향 계획 아무 점이나 지정 또는 [두 점 방향 지정(T)]: ") { BasePoint = bp.Value, UseBasePoint = true };
            po.Keywords.Add("T"); po.AppendKeywordsToMessage = false;
            var pr = Acad.Ed.GetPoint(po);
            if (pr.Status == PromptStatus.Keyword)
            {
                var a = Acad.GetPoint("방향 첫 점: "); if (a == null) return;
                var b = Acad.GetPoint("방향 둘째 점: ", a); if (b == null) return;
                u = F(b.Value) - F(a.Value);
            }
            else if (pr.Status == PromptStatus.OK) u = F(pr.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem)) - F(bp.Value);
            else return;
            if (u.Length < 1e-9) return;
            u = u.GetNormal();
            var gx = Acad.GetDouble("횡 방향 % 입력: "); if (gx == null) return;
            Acad.Write($"\n종 방향 = 횡 방향을 왼쪽으로 90° 돌린 방향 ({Math.Atan2(u.X, -u.Y) * 180 / Math.PI:0.#}°)");
            var gy = Acad.GetDouble("종 방향 % 입력: "); if (gy == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var c = (Curve)tr.GetObject(bid, OpenMode.ForRead);
                var verts = AlignDraw.Vertices(c);
                bool closed = c.Closed && verts.Count > 1;
                if (closed) verts.RemoveAt(verts.Count - 1);
                var pts = verts.Select(v => new Point3d(v.X, v.Y, ElMath.Plane(bel.Value, (bp.Value.X, bp.Value.Y), (u.X, u.Y), gx.Value / 100, gy.Value / 100, (v.X, v.Y), s.Scale))).ToList();
                if (s.Output != VertexOut.Text)
                {
                    Acad.EnsureLayer(tr, s.PolyLayer, 3);
                    var pl = new Polyline3d();
                    Acad.Add(tr, pl, s.PolyLayer);
                    foreach (var p in pts) { var v = new PolylineVertex3d(p); pl.AppendVertex(v); global::DaonCad.Core.AnnotationFont.Register(tr, v, true); }
                    pl.Closed = closed;
                    if (s.DeleteOriginal) { c.UpgradeOpen(); c.Erase(); }
                }
                if (s.Output != VertexOut.Poly)
                {
                    Acad.EnsureLayer(tr, s.TextLayer, 2);
                    foreach (var p in pts)
                        Acad.AddText(tr, new Point3d(p.X, p.Y + s.TextHeight * 0.4, 0), s.TextHeight, Acad.Fmt(p.Z, s.Decimals), s.TextLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n정점 {pts.Count}개 EL: " + string.Join(", ", pts.Take(10).Select(p => Acad.Fmt(p.Z, s.Decimals))));
            }
        }
    }
}
using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Civil.Alignment;
using DaonCad.Core;

namespace DaonCad.Civil.Section
{
    public enum XsTextArea
    {
        [Label("한 영역 안 문자 인식")] One,
        [Label("측점·지반고 영역 따로")] Two,
    }

    /// <summary>횡단 일괄 인식 설정 (측점 구분·축척·측점/지반고 문자 위치)</summary>
    public class XsScanSettings
    {
        [Setting("측점 구분", "횡단", Order = -30, Radio = true)]
        public StationKind Kind { get; set; } = StationKind.Sta;

        [Setting("NO 측점 간격 (m)", "횡단", Order = -30, EnableIf = "Kind=No")]
        public double NoInterval { get; set; } = 20;

        [Setting("횡단 축척 (H)", "횡단", Order = -30, Options = "1000,500,200,100", Tip = "축척 1000 = 1m가 도면 1, 축척 100 = 1m가 도면 10")]
        public double Scale { get; set; } = 1000;

        [Setting("수직 축척 다름", "횡단", Order = -30, Tip = "하천 대횡단처럼 H·V 축척이 다를 때")]
        public bool DiffV { get; set; }

        [Setting("수직 축척 (V)", "횡단", Order = -30, EnableIf = "DiffV")]
        public double VScale { get; set; } = 500;

        [Setting("일괄 처리 측점·지반고 위치", "일괄 인식", Order = -25, Radio = true)]
        public XsTextArea Area { get; set; } = XsTextArea.One;

        [Setting("측점 인식 문자 (쉼표)", "일괄 인식", Order = -25, EnableIf = "Area=One", Tip = "이 문자가 들어간 것을 측점으로. 표기 없이 0+020이면 +")]
        public string StaKeys { get; set; } = "STA,NO,+";

        [Setting("지반고 인식 문자 (쉼표)", "일괄 인식", Order = -25, Tip = "비우면 숫자로만 된 문자를 지반고로. 계획고(FH)와 겹치지 않는 문자로")]
        public string GhKeys { get; set; } = "GH";

        public double U => 1000.0 / (Scale <= 0 ? 1000 : Scale);
        public double UV => DiffV ? 1000.0 / (VScale <= 0 ? 1000 : VScale) : U;
    }

    /// <summary>도면 횡단 하나 (중심점 = 지반 중심선과 지반선 교점)</summary>
    public sealed class XsSec
    {
        public ObjectId CenterId, GroundId;
        public Point3d C;
        public double? Sta, Gh;
        public string StaText;
        /// <summary>지반선 정점 (도면, x 오름차순)</summary>
        public List<(double x, double y)> Ground = new List<(double, double)>();
        public double U = 1, UV = 1;
        public Extents3d? CenterExt;

        public double Off(double x) => (x - C.X) / U;
        public double El(double y) => (Gh ?? 0) + (y - C.Y) / UV;
        public double X(double off) => C.X + off * U;
        public double Y(double el) => C.Y + (el - (Gh ?? 0)) * UV;

        /// <summary>지반선 (중심 기준 거리, EL)</summary>
        public List<(double x, double y)> GroundM() => Ground.Select(p => (Off(p.x), El(p.y))).ToList();

        public CrossSection ToSection() => new CrossSection
        {
            Station = Sta ?? 0,
            Label = StaText,
            Points = Ground.Select(p => (Off(p.x), El(p.y))).ToList(),
        };
    }

    /// <summary>도면 문자 하나 (위치·범위)</summary>
    internal sealed class XsText
    {
        public string Text;
        public double MinX, MinY, MaxX, MaxY;
        public ObjectId Id;
        public bool Hits(double x0, double y0, double x1, double y1) => MaxX >= x0 && MinX <= x1 && MaxY >= y0 && MinY <= y1;
    }

    /// <summary>
    /// 횡단 일괄 인식: 지반선(레이어) → 지반 중심선(레이어·길이) → 측점·지반고 영역 → 중심선들 선택.
    /// 단면 하나씩: 측점 문자/입력 → EL 문자/입력 → 지반선 → 기준점.
    /// </summary>
    public static class XsScan
    {
        public static List<(double x, double y)> CurvePts(Transaction tr, ObjectId id)
        {
            var c = tr.GetObject(id, OpenMode.ForRead) as Curve;
            if (c == null) return null;
            var v = AlignDraw.Vertices(c).Select(p => (p.X, p.Y)).ToList();
            if (c is Arc || v.Count < 2)
            {
                double len = c.GetDistanceAtParameter(c.EndParam);
                v = Enumerable.Range(0, 33).Select(i => c.GetPointAtDist(len * i / 32)).Select(p => (p.X, p.Y)).ToList();
            }
            if (v.Count > 1 && v[v.Count - 1].Item1 < v[0].Item1) v.Reverse();
            return v;
        }

        internal static List<XsText> Texts(Transaction tr)
        {
            var list = new List<XsText>();
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
            void Add(Entity e, string t)
            {
                if (string.IsNullOrWhiteSpace(t)) return;
                try
                {
                    var ext = e.GeometricExtents;
                    list.Add(new XsText { Text = t, MinX = ext.MinPoint.X, MinY = ext.MinPoint.Y, MaxX = ext.MaxPoint.X, MaxY = ext.MaxPoint.Y, Id = e.ObjectId });
                }
                catch (Exception) { }
            }
            foreach (ObjectId id in space)
            {
                var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (e is DBText t) Add(t, t.TextString);
                else if (e is MText m) Add(m, m.Text);
                else if (e is BlockReference br)
                {
                    foreach (ObjectId aid in br.AttributeCollection)
                        if (!aid.IsErased && tr.GetObject(aid, OpenMode.ForRead) is AttributeReference a && !a.Invisible) Add(a, a.TextString);
                    // 토적표 블록 안 문자
                    try
                    {
                        var btr = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                        if (btr.IsFromExternalReference || btr.IsLayout) continue;
                        foreach (ObjectId sid in btr)
                        {
                            var se = tr.GetObject(sid, OpenMode.ForRead) as Entity;
                            if (!(se is DBText) && !(se is MText)) continue;
                            using (var copy = (Entity)se.GetTransformedCopy(br.BlockTransform))
                                Add(copy, se is DBText st ? st.TextString : ((MText)se).Text);
                        }
                    }
                    catch (Exception) { }
                }
            }
            return list;
        }

        private static ObjectId PickEnt(string msg, bool allowNone = false)
        {
            var o = new PromptEntityOptions("\n" + msg) { AllowNone = allowNone };
            o.SetRejectMessage("\n선이나 폴리선을 선택하세요.");
            o.AddAllowedClass(typeof(Curve), false);
            var r = Acad.Ed.GetEntity(o);
            return r.Status == PromptStatus.OK ? r.ObjectId : ObjectId.Null;
        }

        private static (double x0, double y0, double x1, double y1)? Box(string msg)
        {
            var a = Acad.GetPoint(msg + " 첫 번째 모서리 점: ");
            if (a == null) return null;
            var r = Acad.Ed.GetCorner(new PromptCornerOptions("\n두 번째 모서리 점: ", a.Value));
            if (r.Status != PromptStatus.OK) return null;
            var b = r.Value;
            return (Math.Min(a.Value.X, b.X), Math.Min(a.Value.Y, b.Y), Math.Max(a.Value.X, b.X), Math.Max(a.Value.Y, b.Y));
        }

        /// <summary>중심선과 지반선 교점 (없으면 중심선 아래 끝)</summary>
        private static Point3d? Center(Curve center, Curve ground)
        {
            var pts = new Point3dCollection();
            try { center.IntersectWith(ground, Intersect.OnBothOperands, new Plane(), pts, IntPtr.Zero, IntPtr.Zero); } catch (Exception) { }
            if (pts.Count > 0) return pts.Cast<Point3d>().OrderByDescending(p => p.Y).First();
            return null;
        }

        /// <summary>
        /// 일괄 인식. needSta·needGh = 측점·지반고 문자 찾기, staOnlyRegion = 측점 영역만 묻기.
        /// 측점·지반고를 못 찾은 단면은 직접 고르거나 입력 (건너뛰기 가능). 취소면 null.
        /// </summary>
        public static List<XsSec> Batch(XsScanSettings s, bool needSta, bool needGh, Func<XsSec, string> extraPerTemplate = null)
        {
            var gid = PickEnt("검색할 지반선 선택 (이 레이어 지반선만): ");
            if (gid.IsNull) return null;
            var cid = PickEnt("검색할 지반 중심선 선택 (같은 레이어·길이 선만): ");
            if (cid.IsNull) return null;
            string gLayer, cLayer; double cLen; Point3d c0;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var g = (Curve)tr.GetObject(gid, OpenMode.ForRead);
                var c = (Curve)tr.GetObject(cid, OpenMode.ForRead);
                gLayer = g.Layer; cLayer = c.Layer; cLen = c.GetDistanceAtParameter(c.EndParam);
                var p = Center(c, g);
                if (p == null) { Acad.Write("\n지반 중심선이 지반선과 만나지 않습니다."); return null; }
                c0 = p.Value;
            }
            (double x0, double y0, double x1, double y1)? staBox = null, ghBox = null;
            if (needSta || needGh)
            {
                if (s.Area == XsTextArea.One)
                {
                    var b = Box(needSta && needGh ? "검색할 측점·지반고가 모두 걸리는 위치" : needSta ? "검색할 측점 위치" : "검색할 지반고 위치");
                    if (b == null) return null;
                    staBox = ghBox = b;
                }
                else
                {
                    if (needSta) { staBox = Box("검색할 측점 위치"); if (staBox == null) return null; }
                    if (needGh) { ghBox = Box("검색할 지반고 위치"); if (ghBox == null) return null; }
                }
            }
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n처리할 횡단의 지반 중심선들 모두 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE"), new TypedValue((int)DxfCode.LayerName, cLayer) }));
            if (r.Status != PromptStatus.OK) return null;

            var list = new List<XsSec>();
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var texts = (needSta || needGh) ? Texts(tr) : new List<XsText>();
                var grounds = new List<(ObjectId id, Curve c, Extents3d ext)>();
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                foreach (ObjectId id in space)
                    if (tr.GetObject(id, OpenMode.ForRead) is Curve gc && gc.Layer == gLayer && !(gc is Circle) && id != cid || id == gid)
                        try { var gc2 = (Curve)tr.GetObject(id, OpenMode.ForRead); grounds.Add((id, gc2, gc2.GeometricExtents)); } catch (Exception) { }
                foreach (var id in r.Value.GetObjectIds())
                {
                    var c = tr.GetObject(id, OpenMode.ForRead) as Curve;
                    if (c == null) continue;
                    double len = c.GetDistanceAtParameter(c.EndParam);
                    if (Math.Abs(len - cLen) > Math.Max(1e-3, cLen * 0.01)) continue;
                    Extents3d ce;
                    try { ce = c.GeometricExtents; } catch (Exception) { continue; }
                    Point3d? cp = null; ObjectId g = ObjectId.Null;
                    foreach (var gr in grounds)
                    {
                        if (gr.id == id) continue;
                        if (gr.ext.MaxPoint.X < ce.MinPoint.X - 1e-6 || gr.ext.MinPoint.X > ce.MaxPoint.X + 1e-6 ||
                            gr.ext.MaxPoint.Y < ce.MinPoint.Y - 1e-6 || gr.ext.MinPoint.Y > ce.MaxPoint.Y + 1e-6) continue;
                        var p = Center(c, gr.c);
                        if (p != null) { cp = p; g = gr.id; break; }
                    }
                    if (cp == null) continue;
                    var sec = new XsSec { CenterId = id, GroundId = g, C = cp.Value, U = s.U, UV = s.UV, CenterExt = ce, Ground = CurvePts(tr, g) };
                    double dx = cp.Value.X - c0.X, dy = cp.Value.Y - c0.Y;
                    if (needSta && staBox != null)
                    {
                        var b = staBox.Value;
                        foreach (var t in texts.Where(t => t.Hits(b.x0 + dx, b.y0 + dy, b.x1 + dx, b.y1 + dy)).OrderBy(t => -t.MaxY))
                        {
                            if (XsMath.HasKey(t.Text, s.Area == XsTextArea.One ? s.StaKeys : "") == false) continue;
                            if (s.Area == XsTextArea.One && XsMath.HasKey(t.Text, s.GhKeys) == true && XsMath.HasKey(t.Text, s.StaKeys) == null) continue;
                            var v = XsMath.StaFromText(t.Text, s.Kind, s.NoInterval);
                            if (v == null) continue;
                            if (s.Area == XsTextArea.One && XsMath.HasKey(t.Text, s.StaKeys) == null && !t.Text.Contains("+")) continue;
                            sec.Sta = v; sec.StaText = t.Text.Trim(); break;
                        }
                    }
                    if (needGh && ghBox != null)
                    {
                        var b = ghBox.Value;
                        foreach (var t in texts.Where(t => t.Hits(b.x0 + dx, b.y0 + dy, b.x1 + dx, b.y1 + dy)).OrderBy(t => -t.MaxY))
                        {
                            var key = XsMath.HasKey(t.Text, s.GhKeys);
                            if (key == false || key == null && !XsMath.IsNumber(t.Text)) continue;
                            var v = SectionMath.LastNumber(t.Text);
                            if (v == null) continue;
                            sec.Gh = v; break;
                        }
                    }
                    list.Add(sec);
                }
            }
            if (list.Count == 0) { Acad.Write("\n지반선과 만나는 지반 중심선이 없습니다 (중심선 길이·레이어가 같은지 확인)."); return null; }

            // 못 찾은 측점·지반고는 직접
            var keep = new List<XsSec>();
            foreach (var sec in list)
            {
                if (needSta && sec.Sta == null || needGh && sec.Gh == null)
                {
                    if (sec.CenterExt.HasValue) ZoomNear(sec);
                    if (needSta && sec.Sta == null)
                    {
                        var (v, t) = AskSta(s, $"({sec.C.X:F1}, {sec.C.Y:F1}) 단면 측점을 찾지 못했습니다. 측점", true);
                        if (t == "S") continue;
                        if (v == null) return null;
                        sec.Sta = v; sec.StaText = s.Kind == StationKind.Sta ? Station.Format(v.Value, s.Kind, s.NoInterval) : Station.Format(v.Value, s.Kind, s.NoInterval, 2, true);
                    }
                    if (needGh && sec.Gh == null)
                    {
                        var (el, kw) = AlignDraw.AskEl($"({sec.C.X:F1}, {sec.C.Y:F1}) 단면 지반고를 찾지 못했습니다. 지반 중심 EL", false, "건너뛰기(S)");
                        if (kw == "S") continue;
                        if (el == null) return null;
                        sec.Gh = el;
                    }
                }
                keep.Add(sec);
            }
            if (needSta) keep = keep.OrderBy(x => x.Sta).ToList();
            Acad.Write($"\n횡단 {keep.Count}개를 인식했습니다.");
            return keep;
        }

        private static void ZoomNear(XsSec sec)
        {
            if (Acad.IsConsole) return;
            try
            {
                var e = sec.CenterExt.Value;
                double h = Math.Max(e.MaxPoint.Y - e.MinPoint.Y, 1) * 2;
                Acad.ZoomTo(new Extents3d(new Point3d(sec.C.X - h, sec.C.Y - h, 0), new Point3d(sec.C.X + h, sec.C.Y + h, 0)));
            }
            catch (Exception) { }
        }

        /// <summary>"측점 문자 선택 또는 [측점 입력(E)/건너뛰기(S)]" → (누가거리, 키워드)</summary>
        public static (double? sta, string keyword) AskSta(XsScanSettings s, string msg, bool allowSkip = false)
        {
            bool input = false;
            while (true)
            {
                if (input)
                {
                    var str = Acad.GetString($"{msg} 입력 (숫자 또는 0+000, 엔터 = 문자 선택): ");
                    if (str == null) return (null, null);
                    if (str.Length == 0) { input = false; continue; }
                    var v = XsMath.StaFromText(str, s.Kind, s.NoInterval);
                    if (v != null) return (v, null);
                    Acad.Write("\n측점 형식이 아닙니다.");
                    continue;
                }
                var keys = allowSkip ? new[] { "E", "S" } : new[] { "E" };
                var (id, text, kw) = AlignDraw.PickText($"{msg} 문자 선택 또는 [측점 입력(E){(allowSkip ? "/건너뛰기(S)" : "")}]: ", keys);
                if (kw == "E") { input = true; continue; }
                if (kw != null) return (null, kw);
                if (id.IsNull) return (null, null);
                var sv = XsMath.StaFromText(text, s.Kind, s.NoInterval);
                if (sv != null) return (sv, null);
                Acad.Write("\n측점을 읽지 못했습니다: " + text);
            }
        }

        /// <summary>단면 하나: 측점 → EL → 지반선 → 기준점. 취소면 null.</summary>
        public static XsSec Single(XsScanSettings s, bool needSta, bool needGh, bool needGround = true, string pointMsg = null)
        {
            var sec = new XsSec { U = s.U, UV = s.UV };
            if (needSta)
            {
                var (v, _) = AskSta(s, "측점");
                if (v == null) return null;
                sec.Sta = v; sec.StaText = Station.Format(v.Value, s.Kind, s.NoInterval);
            }
            if (needGh)
            {
                var (el, _) = AlignDraw.AskEl("기준 EL 값", AlignDraw.LastWasInput);
                if (el == null) return null;
                sec.Gh = el;
            }
            if (needGround)
            {
                var gid = PickEnt("지반선 선택: ");
                if (gid.IsNull) return null;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction()) sec.Ground = CurvePts(tr, gid);
                sec.GroundId = gid;
            }
            var p = Acad.GetPoint(pointMsg ?? (needGh ? "기준 EL 위치 (지반 중심점) 지정: " : "지반 중심점 지정: "));
            if (p == null) return null;
            sec.C = p.Value;
            return sec;
        }
    }

    /// <summary>횡단 + 선형 명령 설정 (선형 시작·좌우 반대)</summary>
    public class XsPlanSettings : XsScanSettings
    {
        [Setting("선형 시작 거리", "선형", Order = -28, Tip = "첫 측점 체인 값. 숫자 또는 0+000")]
        public string StartDistance { get; set; } = "0";

        [Setting("선형 시작을 도면에서 지정", "선형", Order = -28, Tip = "측점을 아는 점을 찍고 그 측점을 입력")]
        public bool PickStart { get; set; }

        [Setting("선형 진행 방향과 횡단 좌·우 반대", "선형", Order = -28, Tip = "하천 등 횡단 좌우가 선형과 반대일 때")]
        public bool Reverse { get; set; }

        /// <summary>선형 고르기 (+ 시작 지정). 취소면 null.</summary>
        public Align PickAlign(Transaction tr) => PickAlign(tr, false);

        public Align PickAlign(Transaction tr, bool confirm)
        {
            if (confirm)
                return Align.PickConfirm(tr, "선형 중심선 선택 (시점 쪽): ", new StaFormatSettings
                { Kind = Kind, NoInterval = NoInterval, StartDistance = StartDistance, StartByPick = PickStart });
            double start = Station.Parse(StartDistance, Kind, NoInterval) ?? 0;
            var a = Align.Pick(tr, "선형 중심선 선택 (시점 쪽): ", start);
            if (a == null) return null;
            if (PickStart)
            {
                var p = Acad.GetPoint("측점을 알고 있는 선형 위 점 지정: ");
                if (p == null) return null;
                var str = Acad.GetString("그 점의 측점 (숫자 또는 0+000): ");
                var known = XsMath.StaFromText(str, Kind, NoInterval);
                if (known == null) { Acad.Write("\n측점 형식이 아닙니다."); return null; }
                double here = a.StaOf(p.Value) - a.Start;
                a = new Align(a.C, a.Id, known.Value - here, a.Reversed);
            }
            return a;
        }

        /// <summary>횡단 거리(+오른쪽) → 평면 점</summary>
        public Point3d Plan(Align a, double sta, double off)
        {
            var c = a.At(sta);
            var right = -a.Left(sta);
            return c + right * (Reverse ? -off : off);
        }
    }
}

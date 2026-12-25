using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Dm.DmMakeCommands))]

namespace DaonCad.General.Dm
{
    public sealed class DmContSettings
    {
        [Setting("기호 포함된 문자 재지정 값 유지 (L=<> 등)", "연속 치수")] public bool KeepOverride { get; set; } = true;
        [Setting("마지막 객체가 치수면 자동으로 기준 치수", "연속 치수")] public bool AutoLast { get; set; } = true;
    }

    public sealed class DmTotalSettings
    {
        [Setting("문자 재지정이 있으면 재지정 값으로 전체 값", "전체 치수")] public bool UseOverrides { get; set; }
    }

    public sealed class DmBetwSettings : DmDrawSettings
    {
        [Setting("블록 삽입점", "점 가져올 객체", Column = 1)] public bool Blocks { get; set; } = true;
        [Setting("점", "점 가져올 객체", Column = 1)] public bool Points { get; set; } = true;
        [Setting("원 중심", "점 가져올 객체", Column = 1)] public bool Circles { get; set; } = true;
        [Setting("선·폴리선 끝점", "점 가져올 객체", Column = 1)] public bool Lines { get; set; } = true;
        [Setting("객체 없이 점만 지정", "점 가져올 객체", Column = 1)] public bool PointsOnly { get; set; }
        [Setting("객체 고른 뒤 점 더 지정", "기타", Column = 1)] public bool ExtraPoints { get; set; }
        [Setting("작성 후 보조선 시작점 지정", "기타", Column = 1)] public bool ExtStart { get; set; }
        [Setting("같은 점으로 볼 소수 자리", "기타", Column = 1)] public int Decimals { get; set; } = 3;
    }

    public enum DmKind { [Label("수평")] H, [Label("수직")] V, [Label("정렬")] A }

    public enum DmBaseMode { [Label("새로 작성 (보조선 길이 고정)")] NewFixed, [Label("새로 작성 (보조선 자유)")] NewFree, [Label("도면의 기준 치수 선택")] Pick }

    public sealed class DmBaseSettings : DmDrawSettings
    {
        [Setting("기준 치수", "기준선", Column = 1, Radio = true)] public DmBaseMode Mode { get; set; } = DmBaseMode.NewFixed;
        [Setting("새로 그릴 치수", "기준선", Column = 1)] public DmKind Kind { get; set; } = DmKind.H;
        [Setting("치수 사이 간격 (문자 높이 ×)", "기준선", Column = 1)] public double GapMul { get; set; } = 2;
        [Setting("보조선 길이 (문자 높이 ×)", "기준선", Column = 1)] public double ExtMul { get; set; } = 3;
        [Setting("추가 치수 보조선은 기준 치수대로 (아니면 각각 고정)", "기준선", Column = 1)] public bool SameAsBase { get; set; } = true;
    }

    public enum DmMultiPos { [Label("첫 치수 위치대로")] First, [Label("수평·수직은 가장 높은(먼) 점에 맞춤")] Highest, [Label("치수선 위치 직접 지정")] Pick }

    public sealed class DmMultiSettings : DmDrawSettings
    {
        [Setting("치수 방식", "다중 치수", Column = 1)] public DmKind Kind { get; set; } = DmKind.H;
        [Setting("위치", "다중 치수", Column = 1, Radio = true)] public DmMultiPos Pos { get; set; } = DmMultiPos.First;
    }

    public enum HvPos
    {
        [Label("1 수평 동적, 시작점 쪽 수직")] Dyn1 = 1, [Label("2 수평 동적, 대각점 쪽 수직")] Dyn2, [Label("3 수평 위, 수직 왼쪽")] TopLeft,
        [Label("4 수평 위, 수직 오른쪽")] TopRight, [Label("5 수평 아래, 수직 왼쪽")] BottomLeft, [Label("6 수평 아래, 수직 오른쪽")] BottomRight,
    }

    public sealed class DmHvSettings : DmDrawSettings
    {
        [Setting("위치", "수평·수직", Column = 1)] public HvPos Pos { get; set; } = HvPos.Dyn1;
    }

    /// <summary>
    /// 치수 › 작성 1: 연속(DMCONT), 전체(DMTOTAL), 아래 부분(DMPART), 객체 사이(DMBETW)·정렬(DMBETWA), 기준선 누적(DMBASE), 다중(DMMULTI), 두 점 수평·수직(DMHV)
    /// </summary>
    public sealed class DmMakeCommands
    {
        private static ObjectId PickLinear(string prompt, out Point3d picked, out string kw, params string[] keywords)
        {
            picked = Point3d.Origin; kw = null;
            var o = new PromptEntityOptions("\n" + prompt + ": ") { AppendKeywordsToMessage = false };
            foreach (var k in keywords) o.Keywords.Add(k);
            o.SetRejectMessage("\n치수를 선택하세요.");
            o.AddAllowedClass(typeof(RotatedDimension), true);
            o.AddAllowedClass(typeof(AlignedDimension), true);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status == PromptStatus.Keyword) { kw = r.StringResult; return ObjectId.Null; }
            if (r.Status != PromptStatus.OK) return ObjectId.Null;
            picked = r.PickedPoint.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
            return r.ObjectId;
        }

        private static Point3d Ucs(Point3d p) => p.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);

        /// <summary>기준 치수를 복제해 보조선 원점·치수선만 바꾼 새 치수</summary>
        private static Dimension Like(Transaction tr, Lin b, Point3d x1, Point3d x2, Point3d line, string text)
        {
            var c = DmCore.Copy(tr, b.D);
            var l = Lin.Of(c);
            l.X1 = x1; l.X2 = x2; l.L = line;
            l.Apply();
            c.DimensionText = text ?? "";
            if (!c.UsingDefaultTextPosition) c.UsingDefaultTextPosition = true;
            return c;
        }

        // ── DMCONT 연속 치수 ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "DMCONT", CommandFlags.Modal)]
        public void Continue()
        {
            ObjectId bid; Point3d picked;
            var cs = SettingsStore.Load<DmContSettings>("DMCONT");
            bool tryLast = cs.AutoLast;
            while (true)
            {
                if (tryLast)
                {
                    tryLast = false;
                    var last = LastLinear();
                    if (!last.id.IsNull) { bid = last.id; picked = last.at; Acad.Write("\n마지막 치수에 이어 그립니다 (다른 치수는 E)."); break; }
                }
                bid = PickLinear("이어 그릴 치수 선택 (이어 갈 쪽 가까이) [설정 변경(S)]", out picked, out var kw, "S");
                if (kw == "S") { ShowKeep(); continue; }
                if (bid.IsNull) return;
                break;
            }
            Point3d prev; double lvl;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var b = Lin.Of((Dimension)tr.GetObject(bid, OpenMode.ForRead));
                bool first = Math.Abs(b.Along(picked) - b.Along(b.X1)) < Math.Abs(b.Along(picked) - b.Along(b.X2));
                prev = first ? b.X1 : b.X2;
                lvl = b.Level(prev);
            }
            var keep = cs.KeepOverride;
            int n = 0;
            while (true)
            {
                var o = new PromptPointOptions("\n치수 점 지정 또는 [새 시작점(N)/다른 치수 선택(E)/설정 변경(S)] <끝>: ") { AllowNone = true, AppendKeywordsToMessage = false, BasePoint = prev, UseBasePoint = true };
                o.Keywords.Add("N"); o.Keywords.Add("E"); o.Keywords.Add("S");
                var r = Acad.Ed.GetPoint(o);
                if (r.Status == PromptStatus.Keyword && r.StringResult == "S")
                {
                    ShowKeep();
                    Acad.Write("\n바꾼 설정은 다른 치수 선택(E) 때 적용됩니다.");
                    continue;
                }
                if (r.Status == PromptStatus.Keyword && r.StringResult == "E")
                {
                    keep = SettingsStore.Load<DmContSettings>("DMCONT").KeepOverride;
                    var nb = PickLinear("이어 그릴 치수 선택", out var pk, out _);
                    if (nb.IsNull) break;
                    bid = nb;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        var b = Lin.Of((Dimension)tr.GetObject(bid, OpenMode.ForRead));
                        bool first = Math.Abs(b.Along(pk) - b.Along(b.X1)) < Math.Abs(b.Along(pk) - b.Along(b.X2));
                        prev = first ? b.X1 : b.X2;
                        lvl = b.Level(prev);
                    }
                    continue;
                }
                if (r.Status == PromptStatus.Keyword)
                {
                    var np = Acad.GetPoint("새 시작점");
                    if (np == null) break;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        var b = Lin.Of((Dimension)tr.GetObject(bid, OpenMode.ForRead));
                        prev = np.Value + b.N * (lvl - b.Level(np.Value));
                    }
                    continue;
                }
                if (r.Status != PromptStatus.OK) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var b = Lin.Of((Dimension)tr.GetObject(bid, OpenMode.ForRead));
                    var p = Ucs(r.Value);
                    var x = p + b.N * (lvl - b.Level(p));
                    Like(tr, b, prev, x, b.L, DmMath.KeepOverride(b.D.DimensionText, keep));
                    prev = x;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                n++;
            }
            Acad.Write($"\n연속 치수 {n}개를 그렸습니다.");
        }

        private static void ShowKeep() =>
            SettingsDialog.Show("DMCONT", "연속 치수", "고른 치수와 같은 보조선 길이로 이어 그립니다. 체크하면 'L=<>' 같은 머리말 재지정을 새 치수에도 남깁니다.", SettingsStore.Load<DmContSettings>("DMCONT"), new[] { new DialogAction("ok", "확인") });

        /// <summary>마지막으로 만든 객체가 회전·정렬 치수면 그 치수 (이어 갈 쪽은 두 번째 보조선)</summary>
        private static (ObjectId id, Point3d at) LastLinear()
        {
            var r = Acad.Ed.SelectLast();
            if (r.Status != PromptStatus.OK || r.Value.Count != 1) return (ObjectId.Null, Point3d.Origin);
            var id = r.Value.GetObjectIds()[0];
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var e = tr.GetObject(id, OpenMode.ForRead);
                if (!(e is RotatedDimension) && !(e is AlignedDimension)) return (ObjectId.Null, Point3d.Origin);
                return (id, Lin.Of((Dimension)e).X2);
            }
        }

        private static void ShowSpace() =>
            SettingsDialog.Show("DMSPACE", "간격 설정 (자동·고정값비율)", "자동(A) = 문자 높이 × 배수 또는 치수 스타일 기준선 간격, 고정값비율(F) = 고정 간격 × 실행 중 입력 비율.",
                SettingsStore.Load<DmSpaceSettings>("DMSPACE"), new[] { new DialogAction("ok", "확인") });

        // ── DMTOTAL 전체 치수 ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "DMTOTAL", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Total()
        {
            ObjectId[] ids;
            while (true)
            {
                var kw = DmCore.Pick("전체 치수를 그릴 치수들 선택", out ids);
                if (kw == "S")
                {
                    var act = SettingsDialog.Show("DMTOTAL", "치수들의 전체 치수", "고른 치수들 전체 길이 치수를 바깥쪽에 그립니다. 간격 자동·고정값비율은 [간격 설정]에서 바꿉니다.",
                        SettingsStore.Load<DmTotalSettings>("DMTOTAL"), new[] { new DialogAction("ok", "확인"), new DialogAction("gap", "간격 설정") });
                    if (act == "gap") ShowSpace();
                    continue;
                }
                if (ids == null) return;
                break;
            }
            var s = SettingsStore.Load<DmTotalSettings>("DMTOTAL");
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lins = DmCore.Linears(tr, ids);
                if (lins.Count == 0) return;
                var b = lins[0];
                var group = lins.Where(l => l.Parallel(b)).ToList();
                var gap = DmInput.Gap(b.D, "전체 치수 간격");
                if (gap == null) return;
                var pts = group.SelectMany(l => new[] { l.X1, l.X2 }).OrderBy(b.Along).ToList();
                double side = b.Level(b.X1) < 0 ? 1 : -1;   // 원점 반대쪽(바깥)
                double outer = group.Max(l => side * b.Level(l.L));
                var line = b.L + b.N * (side * (outer + gap.Value));
                double? sum = s.UseOverrides ? DmMath.SumOverrides(group.Select(l => l.D.DimensionText)) : null;
                Like(tr, b, pts.First(), pts.Last(), line, sum?.ToString("0.########", CultureInfo.InvariantCulture) ?? "");
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\n전체 치수를 그렸습니다.");
        }

        // ── DMPART 치수 아래 부분 치수 ─────────────────────────────────

        [CommandMethod("DAONCAD", "DMPART", CommandFlags.Modal)]
        public void Partial()
        {
            ObjectId bid;
            while (true)
            {
                bid = PickLinear("부분 치수를 그릴 기준 치수 선택 [설정 변경(S)]", out _, out var kw, "S");
                if (kw == "S") { ShowSpace(); continue; }
                if (bid.IsNull) return;
                break;
            }
            double? gap;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                gap = DmInput.Gap((Dimension)tr.GetObject(bid, OpenMode.ForRead), "부분 치수 간격");
            if (gap == null) return;
            var pts = new List<Point3d>();
            while (true)
            {
                var o = new PromptPointOptions("\n부분 치수 점 지정 또는 [선 선택(E)/블록 선택(B)] <끝>: ") { AllowNone = true, AppendKeywordsToMessage = false };
                o.Keywords.Add("E"); o.Keywords.Add("B");
                var r = Acad.Ed.GetPoint(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    var sr = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n점을 가져올 객체 선택: " },
                        new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, r.StringResult == "E" ? "LINE,LWPOLYLINE" : "INSERT") }));
                    if (sr.Status == PromptStatus.OK)
                        using (var tr = Acad.Db.TransactionManager.StartTransaction()) pts.AddRange(DmInput.Points(tr, sr.Value.GetObjectIds()));
                    break;
                }
                if (r.Status != PromptStatus.OK) break;
                pts.Add(Ucs(r.Value));
            }
            if (pts.Count == 0) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var b = Lin.Of((Dimension)tr.GetObject(bid, OpenMode.ForRead));
                double lvl = b.Level(b.X1);
                double side = lvl < 0 ? -1 : 1;   // 원점 쪽 (치수 아래)
                var line = b.L + b.N * (side * gap.Value);
                double a0 = Math.Min(b.Along(b.X1), b.Along(b.X2)), a1 = Math.Max(b.Along(b.X1), b.Along(b.X2));
                var chain = new List<Point3d> { b.X1, b.X2 };
                chain.AddRange(pts.Where(p => b.Along(p) > a0 + 1e-9 && b.Along(p) < a1 - 1e-9).Select(p => p + b.N * (lvl - b.Level(p))));
                var ordered = chain.OrderBy(b.Along).ToList();
                for (int i = 0; i + 1 < ordered.Count; i++)
                {
                    if (Math.Abs(b.Along(ordered[i + 1]) - b.Along(ordered[i])) < 1e-9) continue;
                    Like(tr, b, ordered[i], ordered[i + 1], line, "");
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n부분 치수 {n}개를 그렸습니다.");
        }

        // ── DMBETW 객체 사이 치수 ─────────────────────────────────────

        private static List<Point3d> GatherPoints(DmBetwSettings s, string what)
        {
            var pts = new List<Point3d>();
            if (!s.PointsOnly)
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = $"\n{what} 객체 선택: " });
                if (r.Status != PromptStatus.OK) return null;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    pts.AddRange(DmInput.Points(tr, r.Value.GetObjectIds(), s.Blocks, s.Points, s.Circles, s.Lines));
            }
            if (s.PointsOnly || s.ExtraPoints)
                while (true)
                {
                    var p = Acad.Ed.GetPoint(new PromptPointOptions("\n치수 점 지정 <끝>: ") { AllowNone = true });
                    if (p.Status != PromptStatus.OK) break;
                    pts.Add(Ucs(p.Value));
                }
            return pts;
        }

        [CommandMethod("DAONCAD", "DMBETW", CommandFlags.Modal)]
        public void Between()
        {
            if (SettingsDialog.Show("DMBETW", "객체 사이 치수", "고른 객체(블록 삽입점·점·원 중심·선 끝점)의 점 사이에 수평 또는 수직 치수를 이어 그립니다. 치수선 위치로 방향을 정합니다.",
                    SettingsStore.Load<DmBetwSettings>("DMBETW"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<DmBetwSettings>("DMBETW");
            var pts = GatherPoints(s, "치수를 그릴");
            if (pts == null || pts.Count < 2) { Acad.Write("\n점이 2개 이상 있어야 합니다."); return; }
            var lp = Acad.GetPoint("치수선 위치");
            if (lp == null) return;
            double minY = pts.Min(p => p.Y), maxY = pts.Max(p => p.Y);
            bool horizontal = lp.Value.Y > maxY || lp.Value.Y < minY;
            double tol = Math.Pow(10, -Math.Max(0, s.Decimals));
            var keys = DmMath.Distinct(pts.Select(p => horizontal ? p.X : p.Y), tol);
            var made = new List<ObjectId>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var d = new DmDraw(tr, s);
                Point3d PointAt(double k) => pts.Where(p => Math.Abs((horizontal ? p.X : p.Y) - k) <= tol)
                    .OrderBy(p => Math.Abs((horizontal ? p.Y : p.X) - (horizontal ? lp.Value.Y : lp.Value.X))).First();
                for (int i = 0; i + 1 < keys.Count; i++)
                    d.Rot(horizontal ? 0 : Math.PI / 2, PointAt(keys[i]), PointAt(keys[i + 1]), lp.Value);
                made = d.Made;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            if (s.ExtStart && made.Count > 0)
            {
                var ep = Acad.GetPoint("보조선 시작점 위치");
                if (ep != null)
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        foreach (var l in DmCore.Linears(tr, made))
                        {
                            l.X1 += l.N * (ep.Value - l.X1).DotProduct(l.N);
                            l.X2 += l.N * (ep.Value - l.X2).DotProduct(l.N);
                            l.Apply();
                        }
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
            }
            Acad.Write($"\n치수 {made.Count}개를 그렸습니다.");
        }

        [CommandMethod("DAONCAD", "DMBETWA", CommandFlags.Modal)]
        public void BetweenAligned()
        {
            if (SettingsDialog.Show("DMBETWA", "객체 사이 정렬 치수", "고른 객체의 점들을 이어 가며 점과 점 사이에 정렬 치수를 그립니다.",
                    SettingsStore.Load<DmBetwSettings>("DMBETWA"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<DmBetwSettings>("DMBETWA");
            var raw = GatherPoints(s, "정렬 치수를 그릴");
            if (raw == null || raw.Count < 2) return;
            double tol = Math.Pow(10, -Math.Max(0, s.Decimals));
            var pts = new List<Point3d>();
            foreach (var p in raw) if (!pts.Any(q => q.DistanceTo(p) <= tol)) pts.Add(p);
            bool byX = pts.Max(p => p.X) - pts.Min(p => p.X) >= pts.Max(p => p.Y) - pts.Min(p => p.Y);
            pts = pts.OrderBy(p => byX ? p.X : p.Y).ToList();
            var sp = Acad.GetPoint("치수 놓을 쪽 지정");
            if (sp == null) return;
            var lp = Acad.GetPoint("치수선 위치");
            if (lp == null) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var d = new DmDraw(tr, s);
                var u0 = (pts[1] - pts[0]).GetNormal();
                var n0 = new Vector3d(-u0.Y, u0.X, 0);
                double sign = (sp.Value - pts[0]).DotProduct(n0) >= 0 ? 1 : -1;
                double dist = Math.Abs((lp.Value - pts[0]).DotProduct(n0));
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    var u = (pts[i + 1] - pts[i]).GetNormal();
                    var nn = new Vector3d(-u.Y, u.X, 0);
                    if (nn.DotProduct(n0) < 0) nn = -nn;
                    var mid = pts[i] + (pts[i + 1] - pts[i]) / 2;
                    d.Ali(pts[i], pts[i + 1], mid + nn * (sign * dist));
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n정렬 치수 {n}개를 그렸습니다.");
        }

        // ── DMBASE 기준선 누적 치수 ───────────────────────────────────

        [CommandMethod("DAONCAD", "DMBASE", CommandFlags.Modal)]
        public void Baseline()
        {
            if (SettingsDialog.Show("DMBASE", "기준선 누적 치수", "기준 치수의 첫 보조선에서 점마다 누적 치수를 간격을 두고 그립니다. 보조선 길이를 같게 맞출 수 있습니다.",
                    SettingsStore.Load<DmBaseSettings>("DMBASE"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<DmBaseSettings>("DMBASE");
            ObjectId bid;
            if (s.Mode == DmBaseMode.Pick)
            {
                bid = PickLinear("기준 치수 선택", out _, out _);
                if (bid.IsNull) return;
            }
            else
            {
                var p1 = Acad.GetPoint("첫 번째 원점");
                if (p1 == null) return;
                var p2 = Acad.GetPoint("두 번째 원점", p1);
                if (p2 == null) return;
                var p3 = Acad.GetPoint("치수선 위치", p2);
                if (p3 == null) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var d = new DmDraw(tr, s);
                    Dimension dim = s.Kind == DmKind.A ? (Dimension)d.Ali(p1.Value, p2.Value, p3.Value) : d.Rot(s.Kind == DmKind.H ? 0 : Math.PI / 2, p1.Value, p2.Value, p3.Value);
                    if (s.Mode == DmBaseMode.NewFixed)
                    {
                        var l = Lin.Of(dim);
                        double ext = s.ExtMul * d.TextH;
                        double sg = l.Level(l.X1) < 0 ? -1 : 1;
                        l.X1 += l.N * (sg * ext - l.Level(l.X1));
                        l.X2 += l.N * (sg * ext - l.Level(l.X2));
                        l.Apply();
                    }
                    bid = dim.ObjectId;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            int k = 0;
            while (true)
            {
                var r = Acad.Ed.GetPoint(new PromptPointOptions("\n다음 치수 점 <끝>: ") { AllowNone = true });
                if (r.Status != PromptStatus.OK) break;
                k++;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var b = Lin.Of((Dimension)tr.GetObject(bid, OpenMode.ForRead));
                    var d = new DmDraw(tr, s);
                    double h = Math.Max(DmCore.TextHeight(b.D), d.TextH);
                    double side = b.Level(b.X1) < 0 ? 1 : -1;
                    var line = b.L + b.N * (side * k * s.GapMul * h);
                    var p = Ucs(r.Value);
                    // 보조선 원점 높이: 기준 치수와 같게, 또는 새 치수선에서 고정 길이
                    double lvl = s.SameAsBase ? b.Level(b.X2) : b.Level(line) - side * s.ExtMul * h;
                    var x2 = p + b.N * (lvl - b.Level(p));
                    Like(tr, b, b.X1, x2, line, "");
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            Acad.Write($"\n누적 치수 {k}개를 그렸습니다.");
        }

        // ── DMMULTI 다중 치수 ────────────────────────────────────────

        [CommandMethod("DAONCAD", "DMMULTI", CommandFlags.Modal)]
        public void Multi()
        {
            if (SettingsDialog.Show("DMMULTI", "다중 치수", "치수 점만 이어 지정하면 같은 줄에 치수를 계속 그립니다. 두 번째 점에서 [반전(R)/수평(H)/수직(V)/정렬(A)].",
                    SettingsStore.Load<DmMultiSettings>("DMMULTI"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<DmMultiSettings>("DMMULTI");
            var p1 = Acad.GetPoint("첫 치수 점");
            if (p1 == null) return;
            var kind = s.Kind;
            bool reverse = false;
            Point3d p2;
            while (true)
            {
                var o = new PromptPointOptions("\n치수 점 지정 또는 [치수 반전(R)/수평(H)/수직(V)/정렬(A)]: ") { AppendKeywordsToMessage = false, BasePoint = p1.Value, UseBasePoint = true };
                foreach (var k in new[] { "R", "H", "V", "A" }) o.Keywords.Add(k);
                var r = Acad.Ed.GetPoint(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    if (r.StringResult == "R") reverse = !reverse; else kind = r.StringResult == "H" ? DmKind.H : r.StringResult == "V" ? DmKind.V : DmKind.A;
                    continue;
                }
                if (r.Status != PromptStatus.OK) return;
                p2 = Ucs(r.Value);
                break;
            }
            var pts = new List<Point3d> { p1.Value, p2 };
            Point3d? fixedLine = null;
            if (s.Pos == DmMultiPos.Pick) { fixedLine = Acad.GetPoint("치수선 위치"); if (fixedLine == null) return; }
            while (true)
            {
                var r = Acad.Ed.GetPoint(new PromptPointOptions("\n다음 치수 점 <끝>: ") { AllowNone = true, BasePoint = pts[pts.Count - 1], UseBasePoint = true });
                if (r.Status != PromptStatus.OK) break;
                pts.Add(Ucs(r.Value));
            }
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var d = new DmDraw(tr, s);
                double g = d.Gap1, sg = reverse ? -1 : 1;
                Point3d line;
                if (fixedLine != null) line = fixedLine.Value;
                else if (kind == DmKind.H)
                {
                    var src = s.Pos == DmMultiPos.Highest ? pts : pts.Take(2).ToList();
                    line = new Point3d(0, reverse ? src.Min(p => p.Y) - g : src.Max(p => p.Y) + g, 0);
                }
                else if (kind == DmKind.V)
                {
                    var src = s.Pos == DmMultiPos.Highest ? pts : pts.Take(2).ToList();
                    line = new Point3d(reverse ? src.Min(p => p.X) - g : src.Max(p => p.X) + g, 0, 0);
                }
                else
                {
                    var u = (pts[1] - pts[0]).GetNormal();
                    line = pts[0] + new Vector3d(-u.Y, u.X, 0) * (sg * g);
                }
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    if (kind == DmKind.A)
                    {
                        var u = (pts[1] - pts[0]).GetNormal();
                        var nn = new Vector3d(-u.Y, u.X, 0);
                        double off = (line - pts[0]).DotProduct(nn);
                        d.Ali(pts[i], pts[i + 1], pts[i] + nn * off);
                    }
                    else d.Rot(kind == DmKind.H ? 0 : Math.PI / 2, pts[i], pts[i + 1], line);
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n치수 {n}개를 그렸습니다.");
        }

        // ── DMHV 두 점 수평·수직 ─────────────────────────────────────

        [CommandMethod("DAONCAD", "DMHV", CommandFlags.Modal)]
        public void HorizontalVertical()
        {
            var s = SettingsStore.Load<DmHvSettings>("DMHV");
            int n = 0;
            while (true)
            {
                var o = new PromptPointOptions("\n치수 첫 번째 점 지정 [설정 변경(S)] <끝>: ") { AllowNone = true, AppendKeywordsToMessage = false };
                o.Keywords.Add("S");
                var r = Acad.Ed.GetPoint(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    SettingsDialog.Show("DMHV", "두 점 수평·수직 치수", "대각 두 점 사이에 수평·수직 치수를 함께 그립니다.", s, new[] { new DialogAction("ok", "확인") });
                    s = SettingsStore.Load<DmHvSettings>("DMHV");
                    continue;
                }
                if (r.Status != PromptStatus.OK) break;
                var p1 = Ucs(r.Value);
                Point3d p2;
                while (true)
                {
                    var o2 = new PromptPointOptions("\n두 번째 점 지정 또는 [시작점 수직(1)/대각점 수직(2)/위·왼쪽(3)/위·오른쪽(4)/아래·왼쪽(5)/아래·오른쪽(6)]: ")
                        { AppendKeywordsToMessage = false, BasePoint = r.Value, UseBasePoint = true };
                    foreach (var k in new[] { "1", "2", "3", "4", "5", "6" }) o2.Keywords.Add(k);
                    var r2 = Acad.Ed.GetPoint(o2);
                    if (r2.Status == PromptStatus.Keyword) { s.Pos = (HvPos)int.Parse(r2.StringResult); SettingsStore.Save("DMHV", s); continue; }
                    if (r2.Status != PromptStatus.OK) { Acad.Write($"\n치수 {n}개를 그렸습니다."); return; }
                    p2 = Ucs(r2.Value);
                    break;
                }
                var (top, left) = DmMath.HvSides((int)s.Pos, p1.X, p1.Y, p2.X, p2.Y);
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var d = new DmDraw(tr, s);
                    double g = d.Gap1;
                    d.Rot(0, p1, p2, new Point3d(0, top ? Math.Max(p1.Y, p2.Y) + g : Math.Min(p1.Y, p2.Y) - g, 0));
                    d.Rot(Math.PI / 2, p1, p2, new Point3d(left ? Math.Min(p1.X, p2.X) - g : Math.Max(p1.X, p2.X) + g, 0, 0));
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                n += 2;
            }
            Acad.Write($"\n치수 {n}개를 그렸습니다.");
        }
    }
}

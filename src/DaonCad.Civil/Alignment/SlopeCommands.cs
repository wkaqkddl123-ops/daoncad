using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(DaonCad.Civil.Alignment.SlopeCommands))]

namespace DaonCad.Civil.Alignment
{
    public enum SlopeKind
    {
        [Label("쌓기부")] Fill,
        [Label("깎기부")] Cut,
    }

    public class SlopeLayerSettings
    {
        [Setting("표준 레이어·색상 사용", "레이어 및 색상", Column = 1, Tip = "해제하면 아래 레이어·색상")]
        public bool StandardLayer { get; set; } = true;

        [Setting("사용자 레이어", "레이어 및 색상", Column = 1, Pick = PickKind.Layer, EnableIf = "!StandardLayer")]
        public string Layer { get; set; } = "사면";

        [Setting("사용자 색상 번호", "레이어 및 색상", Column = 1, EnableIf = "!StandardLayer")]
        public int Color { get; set; } = 3;
    }

    public sealed class PlanSlopeSettings : SlopeLayerSettings
    {
        [Setting("주 표시 간격 (m)", "설정")]
        public double MainInterval { get; set; } = 10;

        [Setting("보조 표시 개수", "설정", Tip = "주 표시 사이 개수 (간격 아님). 10m / 2m 이면 4")]
        public int SubCount { get; set; } = 4;

        [Setting("사면 모양", "설정", Radio = true)]
        public SlopeKind Kind { get; set; } = SlopeKind.Fill;

        [Setting("종료 지점 무조건 사면 선", "설정")]
        public bool ForceEnd { get; set; } = true;

        [Setting("사면 끝이 한 점인 경우", "사면 끝이 한 점", Tip = "터널·구조물 모서리: 한 점에서 끝 선으로 부채꼴")]
        public bool PointEnd { get; set; }

        [Setting("시작 점과 끝 점 사이 등분 (해제 = 간격·개수로)", "사면 끝이 한 점", EnableIf = "PointEnd")]
        public bool Divide { get; set; } = true;

        [Setting("주 등분 개수", "사면 끝이 한 점", EnableIf = "PointEnd,Divide")]
        public int DivideCount { get; set; } = 2;
    }

    public sealed class FrontSlopeSettings : SlopeLayerSettings
    {
        [Setting("주 표시 개수", "설정")]
        public int MainCount { get; set; } = 2;

        [Setting("보조 표시 개수", "설정")]
        public int SubCount { get; set; } = 2;

        [Setting("시작 점, 끝 점 사면 선 그리기", "설정")]
        public bool Ends { get; set; } = true;
    }

    public enum NatShape
    {
        [Label("① 긴 선 + 짧은 선")] Lines,
        [Label("② 쐐기 (외곽선)")] Wedge,
        [Label("③ 쐐기 (채움)")] Solid,
    }

    public enum NatSize
    {
        [Label("제한 없음 (사면 폭에 따라)")] None,
        [Label("심볼 크기 고정")] Fixed,
        [Label("사면 최대 폭에 따라 제한")] Max,
    }

    public sealed class NaturalSlopeSettings : SlopeLayerSettings
    {
        [Setting("사면 모양", "사면 모양", Radio = true)]
        public NatShape Shape { get; set; } = NatShape.Wedge;

        [Setting("하단 점 지정할 때 근처점 스냅", "설정")]
        public bool NearSnap { get; set; } = true;

        [Setting("상단 선에 수직으로 (해제 = 지정점 방향대로)", "설정")]
        public bool Perpendicular { get; set; } = true;

        [Setting("크기 제한", "설정")]
        public NatSize Limit { get; set; } = NatSize.None;

        [Setting("고정 크기 / 최대 폭", "설정", EnableIf = "Limit=Fixed|Max")]
        public double Size { get; set; } = 3;

        [Setting("크기 추가", "설정", EnableIf = "Limit=Max")]
        public double AddSize { get; set; }

        [Setting("지정 거리마다 자동 그리기", "설정")]
        public bool Auto { get; set; }

        [Setting("자동 간격", "설정", EnableIf = "Auto")]
        public double Interval { get; set; } = 5;

        [Setting("블록으로 표기 (해제 = 선·도형)", "블록 표기", Tip = "도면에 정의된 블록 이름으로 삽입 (없으면 선·도형으로 그림)")]
        public bool AsBlock { get; set; }

        [Setting("블록 이름", "블록 표기", EnableIf = "AsBlock")]
        public string BlockName { get; set; } = "";
    }

    /// <summary>사면: SLPLAN 계획 사면, SLFRONT 앞성토 사면, SLNAT 자연 사면</summary>
    public sealed class SlopeCommands
    {
        private static string Layer(Transaction tr, SlopeLayerSettings s, string std, short stdColor)
        {
            string name = s.StandardLayer ? std : s.Layer;
            Acad.EnsureLayer(tr, name, s.StandardLayer ? stdColor : (short)Math.Max(1, Math.Min(255, s.Color)));
            return name;
        }

        private static ObjectId PickCurve(string msg, bool allowNone = false) => Acad.PickCurve(msg, allowNone);

        /// <summary>점 p에서 방향 dir 직선(양쪽)과 곡선의 교점 중 p에서 가장 가까운 것 (dir 쪽 우선 forwardOnly)</summary>
        private static Point3d? Hit(Curve c, Point3d p, Vector3d dir, bool forwardOnly, double far)
        {
            using (var ln = new Line(forwardOnly ? p : p - dir * far, p + dir * far))
            {
                var pts = new Point3dCollection();
                try { ln.IntersectWith(c, Intersect.OnBothOperands, new Plane(), pts, IntPtr.Zero, IntPtr.Zero); } catch (System.Exception) { }
                var list = pts.Cast<Point3d>().Select(Align.Flat).Where(q => !forwardOnly || (q - p).DotProduct(dir) > 1e-7).ToList();
                if (list.Count == 0) return null;
                return list.OrderBy(q => (q - p).Length).First();
            }
        }

        /// <summary>사슬 [A0, A1, …]의 구간마다 사면 선: 주 표시 전체, 보조 절반 (쌓기는 안쪽 시작, 깎기는 바깥쪽 시작)</summary>
        private static int DrawChain(Transaction tr, IList<Point3d> chain, bool main, SlopeKind kind, string layer)
        {
            int n = 0;
            for (int i = 0; i + 1 < chain.Count; i++)
            {
                Point3d a = chain[i], b = chain[i + 1];
                if ((b - a).Length < 1e-9) continue;
                if (main) Acad.AddLine(tr, a, b, layer);
                else if (kind == SlopeKind.Fill) Acad.AddLine(tr, a, a + (b - a) * 0.5, layer);
                else Acad.AddLine(tr, b, b + (a - b) * 0.5, layer);
                n++;
            }
            return n;
        }

        private static List<ObjectId> PickBerms()
        {
            var list = new List<ObjectId>();
            while (true)
            {
                var id = PickCurve("소단 선 순서대로 선택 (모두 선택하면 엔터, 소단이 없으면 엔터): ", true);
                if (id.IsNull) break;
                list.Add(id);
            }
            return list;
        }

        // ── SLPLAN ──────────────────────────────────────────

        [CommandMethod("DAONCAD", "SLPLAN", CommandFlags.Modal)]
        public void Plan()
        {
            const string code = "SLPLAN";
            var s = SettingsStore.Load<PlanSlopeSettings>(code);
            var key = SettingsDialog.Show(code, "계획 사면 그리기",
                "평면도 깎기·쌓기 계획 사면 표시를 그립니다. 그리기 = 중심선 → 사면 시작 선 → 소단 선들 → 사면 끝 선, 두 선으로만 = 기준 선 + 하단 선.", s,
                new[] { new DialogAction("go", "그리기"), new DialogAction("TWO", "두 선으로만 그리기") });
            if (key == null) return;
            string std = s.Kind == SlopeKind.Fill ? "DC-사면-쌓기" : "DC-사면-깎기";
            short col = s.Kind == SlopeKind.Fill ? (short)3 : (short)1;
            if (s.PointEnd) { Radial(code, s.Kind, s, std, col, s.Divide ? s.DivideCount : -1, s.SubCount, true, s.MainInterval); return; }

            ObjectId cid, startId, endId; List<ObjectId> berms = new List<ObjectId>();
            if (key == "TWO")
            {
                cid = PickCurve("사면 기준 선 (상단) 선택: ");
                if (cid.IsNull) return;
                startId = cid;
                endId = PickCurve("사면 하단 선 선택: ");
                if (endId.IsNull) return;
            }
            else
            {
                cid = PickCurve("선형 중심선 선택: ");
                if (cid.IsNull) return;
                startId = PickCurve("사면 시작 선 선택 (중심선과 같으면 같은 선): ");
                if (startId.IsNull) return;
                berms = PickBerms();
                endId = PickCurve("사면 끝 선 선택: ");
                if (endId.IsNull) return;
            }
            // 중심선에서 사면 표기 구간(시작·종료 측점) 지정 — 엔터 시 중심선 전체
            Point3d? rngA = null, rngB = null;
            rngA = Acad.GetPoint("사면 표기 시작점 지정 (중심선 전체 = 엔터): ");
            if (rngA != null) rngB = Acad.GetPoint("사면 표기 종료점 지정: ");
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var center = (Curve)tr.GetObject(cid, OpenMode.ForRead);
                var start = (Curve)tr.GetObject(startId, OpenMode.ForRead);
                var end = (Curve)tr.GetObject(endId, OpenMode.ForRead);
                var bcs = berms.Select(b => (Curve)tr.GetObject(b, OpenMode.ForRead)).ToList();
                string layer = Layer(tr, s, std, col);
                double len = center.GetDistanceAtParameter(center.EndParam), far = Math.Max(1000, len);
                double d0 = 0, d1 = len;
                if (rngA != null && rngB != null)
                {
                    d0 = center.GetDistAtPoint(center.GetClosestPointTo(Align.Flat(rngA.Value), false));
                    d1 = center.GetDistAtPoint(center.GetClosestPointTo(Align.Flat(rngB.Value), false));
                    if (d0 > d1) { var tmp = d0; d0 = d1; d1 = tmp; }
                }
                foreach (var (d, main) in SlopeMath.Marks(len, s.MainInterval, s.SubCount, s.ForceEnd))
                {
                    if (d < d0 - 1e-6 || d > d1 + 1e-6) continue;
                    var p = Align.Flat(center.GetPointAtDist(Math.Min(d, len)));
                    var t = center.GetFirstDerivative(center.GetParameterAtPoint(center.GetPointAtDist(Math.Min(d, len))));
                    var nrm = new Vector3d(-t.Y, t.X, 0);
                    if (nrm.Length < 1e-12) continue;
                    nrm = nrm.GetNormal();
                    Point3d? a = startId == cid ? p : Hit(start, p, nrm, false, far);
                    if (a == null) continue;
                    // 바깥 방향: 중심 → 시작 선 (같은 선이면 끝 선 쪽)
                    var outDir = (a.Value - p).Length > 1e-7 ? (a.Value - p).GetNormal() : nrm;
                    if ((a.Value - p).Length <= 1e-7)
                    {
                        var e0 = Hit(end, p, nrm, false, far);
                        if (e0 == null) continue;
                        outDir = (e0.Value - p).DotProduct(nrm) >= 0 ? nrm : -nrm;
                    }
                    var chain = new List<Point3d> { a.Value };
                    bool ok = true;
                    foreach (var c in bcs.Concat(new[] { end }))
                    {
                        var h = Hit(c, chain[chain.Count - 1], outDir, true, far);
                        if (h == null) { if (c == end) ok = false; continue; }
                        chain.Add(h.Value);
                    }
                    if (!ok && key == "TWO")
                    {
                        var q = Align.Flat(end.GetClosestPointTo(a.Value, false));
                        chain = new List<Point3d> { a.Value, q };
                        ok = true;
                    }
                    if (!ok || chain.Count < 2) continue;
                    n += DrawChain(tr, chain, main, s.Kind, layer);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n사면 선 {n}개");
        }

        /// <summary>한 점에서 끝 선으로 부채꼴 사면 (앞성토·사면 끝이 한 점). mainCount < 0이면 간격(interval)·보조 개수로.</summary>
        private static void Radial(string code, SlopeKind kind, SlopeLayerSettings s, string std, short col, int mainCount, int sub, bool ends, double interval)
        {
            var sp = Acad.GetPoint("사면 시작점 지정 (최상단 한 점): ");
            if (sp == null) return;
            var berms = PickBerms();
            var endId = PickCurve("사면 끝 선 선택: ");
            if (endId.IsNull) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var end = (Curve)tr.GetObject(endId, OpenMode.ForRead);
                var bcs = berms.Select(b => (Curve)tr.GetObject(b, OpenMode.ForRead)).ToList();
                string layer = Layer(tr, s, std, col);
                double len = end.GetDistanceAtParameter(end.EndParam);
                var marks = mainCount >= 0
                    ? SlopeMath.Divide(mainCount, sub, ends).Select(m => (d: m.t * len, m.main)).ToList()
                    : SlopeMath.Marks(len, interval, sub, true).Select(m => (m.d, m.main)).ToList();
                var p = Align.Flat(sp.Value);
                foreach (var (d, main) in marks)
                {
                    var q = Align.Flat(end.GetPointAtDist(Math.Min(len, d)));
                    var dir = q - p;
                    if (dir.Length < 1e-9) continue;
                    dir = dir.GetNormal();
                    var chain = new List<Point3d> { p };
                    foreach (var c in bcs)
                    {
                        var h = Hit(c, chain[chain.Count - 1], dir, true, (q - p).Length);
                        if (h != null && (h.Value - p).Length < (q - p).Length) chain.Add(h.Value);
                    }
                    chain.Add(q);
                    n += DrawChain(tr, chain, main, kind, layer);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n사면 선 {n}개");
        }

        // ── SLFRONT ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "SLFRONT", CommandFlags.Modal)]
        public void Front()
        {
            const string code = "SLFRONT";
            var s = SettingsStore.Load<FrontSlopeSettings>(code);
            if (SettingsDialog.Show(code, "앞성토 사면 그리기",
                "교량·통로암거 앞성토 사면: 시작점 → 소단 선들 → 사면 끝 선(호). 끝 선 길이를 주·보조 개수로 등분합니다 (호는 다른 선과 끊어져 있어야 함).", s,
                new[] { new DialogAction("go", "그리기") }) == null) return;
            Radial(code, SlopeKind.Fill, s, "DC-사면-쌓기", 3, s.MainCount, s.SubCount, s.Ends, 0);
        }

        // ── SLNAT ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "SLNAT", CommandFlags.Modal)]
        public void Natural()
        {
            const string code = "SLNAT";
            var s = SettingsStore.Load<NaturalSlopeSettings>(code);
            if (SettingsDialog.Show(code, "자연 사면 그리기", "현황 자연 사면 심볼을 하단 점·상단 점 또는 상단 선·하단 선 간격마다 그립니다.", s,
                new[] { new DialogAction("go", "그리기") }) == null) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                string layer = Layer(tr, s, "DC-현황-자연사면", 3);
                if (s.Auto)
                {
                    var topId = PickCurve("사면 상단 선 선택: ");
                    if (topId.IsNull) return;
                    var botId = PickCurve("사면 하단 선 선택: ");
                    if (botId.IsNull) return;
                    var top = (Curve)tr.GetObject(topId, OpenMode.ForRead);
                    var bot = (Curve)tr.GetObject(botId, OpenMode.ForRead);
                    double len = top.GetDistanceAtParameter(top.EndParam), step = Math.Max(0.01, s.Interval);
                    for (double d = step / 2; d < len; d += step)
                    {
                        var t = Align.Flat(top.GetPointAtDist(d));
                        var b = Align.Flat(bot.GetClosestPointTo(t, false));
                        n += Symbol(tr, t, b, s, layer);
                    }
                }
                else
                {
                    object osOld = AcApp.GetSystemVariable("OSMODE");
                    try
                    {
                        while (true)
                        {
                            if (s.NearSnap) AcApp.SetSystemVariable("OSMODE", 512);
                            var b = Acad.GetPoint("사면 하단 점 지정 (끝 = 엔터): ");
                            if (b == null) break;
                            if (s.Perpendicular) AcApp.SetSystemVariable("OSMODE", 128);
                            else if (!s.NearSnap) AcApp.SetSystemVariable("OSMODE", osOld);
                            var t = Acad.GetPoint("사면 상단 점 지정: ", b);
                            if (t == null) break;
                            n += Symbol(tr, Align.Flat(t.Value), Align.Flat(b.Value), s, layer);
                        }
                    }
                    finally { AcApp.SetSystemVariable("OSMODE", osOld); }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n자연 사면 심볼 {n}개");
        }

        /// <summary>상단 t → 하단 b 심볼. 폭 = 기본 길이의 0.35배, 고정·최대 폭 제한.</summary>
        private static int Symbol(Transaction tr, Point3d t, Point3d b, NaturalSlopeSettings s, string layer)
        {
            var v = b - t;
            double l = v.Length;
            if (l < 1e-9) return 0;
            var u = v / l;
            var n = u.RotateBy(Math.PI / 2, Vector3d.ZAxis);
            double w = s.Limit == NatSize.Fixed ? s.Size : s.Limit == NatSize.Max ? Math.Min(l, s.Size) * 0.35 + s.AddSize : l * 0.35;
            if (s.AsBlock && !string.IsNullOrWhiteSpace(s.BlockName))
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                if (bt.Has(s.BlockName))
                {
                    var br = new BlockReference(t, bt[s.BlockName]) { ScaleFactors = new Scale3d(Math.Max(1e-3, w)), Rotation = Math.Atan2(u.Y, u.X) };
                    Acad.Add(tr, br, layer);
                    return 1;
                }
                // 블록이 없으면 아래 선·도형으로 폴백
            }
            switch (s.Shape)
            {
                case NatShape.Lines:
                    Acad.AddLine(tr, t, b, layer);
                    Acad.AddLine(tr, t + n * w / 2, t + n * w / 2 + u * l * 0.5, layer);
                    break;
                case NatShape.Wedge:
                    Acad.AddPolyline(tr, new[] { t - n * w / 2, t + n * w / 2, b, t - n * w / 2 }.Select(p => new Point2d(p.X, p.Y)).ToList(), layer);
                    break;
                default:
                    Acad.Add(tr, new Solid(t - n * w / 2, t + n * w / 2, b), layer);
                    break;
            }
            return 1;
        }
    }
}

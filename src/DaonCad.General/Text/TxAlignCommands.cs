using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Xl;

[assembly: CommandClass(typeof(DaonCad.General.Tx.TxAlignCommands))]

namespace DaonCad.General.Tx
{
    public enum TxJust
    {
        [Label("왼쪽")] Left,
        [Label("가운데")] Center,
        [Label("오른쪽")] Right,
    }

    /// <summary>
    /// 문자 › 정렬: 문자 정렬(TXALIGN), 표 문자 정렬(TXTBL), 정렬점 변경(TXJUST), 사각 두 점 가운데(TXCEN), 객체 가운데(TXCENE),
    /// 내용 오름·내림차순(TXSORT), 폭 맞춤(TXFIT), 블록 삽입점으로(TXTOBLK)
    /// </summary>
    public sealed class TxAlignCommands
    {
        private static ObjectId[] Pick(string prompt)
        {
            var implied = Acad.Ed.SelectImplied();
            if (implied.Status == PromptStatus.OK) return implied.Value.GetObjectIds();
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n" + prompt + ": " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, TxCore.TextTypes) }));
            return r.Status == PromptStatus.OK ? r.Value.GetObjectIds() : null;
        }

        /// <summary>정렬점을 바꾸되 보이는 위치는 그대로 (단일행 문자)</summary>
        internal static void Justify(DBText d, TextHorizontalMode hm, TextVerticalMode? vm = null)
        {
            Extents3d before;
            try { before = d.GeometricExtents; } catch (System.Exception) { return; }
            if (!d.IsWriteEnabled) d.UpgradeOpen();
            var keepAt = TxCore.Anchor(d);
            d.HorizontalMode = hm;
            if (vm.HasValue) d.VerticalMode = vm.Value;
            if (d.HorizontalMode != TextHorizontalMode.TextLeft || d.VerticalMode != TextVerticalMode.TextBase) d.AlignmentPoint = keepAt;
            else d.Position = keepAt;
            d.AdjustAlignment(d.Database);
            try
            {
                var after = d.GeometricExtents;
                d.TransformBy(Matrix3d.Displacement(before.MinPoint - after.MinPoint));
            }
            catch (System.Exception) { }
        }

        // ── TXALIGN 문자 정렬 ────────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXALIGN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Arrange()
        {
            var ids = Pick("정렬할 문자 선택");
            if (ids == null) return;
            var k = Acad.AskKeyword("정렬 [세로줄 맞춤(V)/가로줄 맞춤(H)/간격 같게(S)] <세로줄 맞춤>: ", new[] { "V", "H", "S" }, "V");
            if (k == null) return;
            var toUcs = Acad.Ed.CurrentUserCoordinateSystem.Inverse();
            var fromUcs = Acad.Ed.CurrentUserCoordinateSystem;
            if (k == "S")
            {
                var dir = Acad.AskKeyword("간격 방향 [위아래(V)/좌우(H)] <위아래>: ", new[] { "V", "H" }, "V");
                if (dir == null) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var list = ids.Select(i => (Entity)tr.GetObject(i, OpenMode.ForWrite)).Where(e => TxCore.IsText(e)).Select(e => (e, p: TxCore.Anchor(e).TransformBy(toUcs))).ToList();
                    if (list.Count < 3) { Acad.Write("\n세 개 이상 고르세요."); return; }
                    list = dir == "V" ? list.OrderByDescending(x => x.p.Y).ToList() : list.OrderBy(x => x.p.X).ToList();
                    var a = list[0].p; var b = list[list.Count - 1].p;
                    for (int i = 1; i < list.Count - 1; i++)
                    {
                        double f = (double)i / (list.Count - 1);
                        var want = dir == "V" ? new Point3d(list[i].p.X, a.Y + (b.Y - a.Y) * f, 0) : new Point3d(a.X + (b.X - a.X) * f, list[i].p.Y, 0);
                        list[i].e.TransformBy(Matrix3d.Displacement(want.TransformBy(fromUcs) - list[i].p.TransformBy(fromUcs)));
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Write("\n간격을 같게 맞췄습니다.");
                return;
            }
            var j = k == "V" ? Acad.AskKeyword("세로줄 기준 [왼쪽(L)/가운데(C)/오른쪽(R)] <왼쪽>: ", new[] { "L", "C", "R" }, "L") : "C";
            if (j == null) return;
            var p = Acad.Ed.GetPoint(new PromptPointOptions("\n정렬 기준점 (엔터: 첫 문자): ") { AllowNone = true });
            if (p.Status != PromptStatus.OK && p.Status != PromptStatus.None) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ents = ids.Select(i => (Entity)tr.GetObject(i, OpenMode.ForWrite)).Where(TxCore.IsText).ToList();
                if (k == "V")
                {
                    var hm = j == "L" ? TextHorizontalMode.TextLeft : j == "C" ? TextHorizontalMode.TextCenter : TextHorizontalMode.TextRight;
                    foreach (var e in ents.OfType<DBText>()) Justify(e, hm);
                }
                var basePt = p.Status == PromptStatus.OK ? p.Value : TxCore.Anchor(ents[0]).TransformBy(toUcs);
                foreach (var e in ents)
                {
                    var at = TxCore.Anchor(e).TransformBy(toUcs);
                    var want = k == "V" ? new Point3d(basePt.X, at.Y, 0) : new Point3d(at.X, basePt.Y, 0);
                    e.TransformBy(Matrix3d.Displacement(want.TransformBy(fromUcs) - at.TransformBy(fromUcs)));
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n문자 {ents.Count}개를 정렬했습니다.");
            }
        }

        // ── TXTBL 표 문자 정렬 ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXTBL", CommandFlags.Modal)]
        public void TableAlign()
        {
            var j = Acad.AskKeyword("표 안 문자 정렬 [왼쪽(L)/가운데(C)/오른쪽(R)/가운데·숫자 오른쪽(N)] <가운데>: ", new[] { "L", "C", "R", "N" }, "C");
            if (j == null) return;
            var a = Acad.GetPoint("표 영역 한쪽 모서리");
            if (a == null) return;
            var b = Acad.Ed.GetCorner("\n반대쪽 모서리: ", a.Value);
            if (b.Status != PromptStatus.OK) return;
            var sel = Acad.Ed.SelectCrossingWindow(a.Value, b.Value);
            if (sel.Status != PromptStatus.OK) return;
            var pad = Acad.GetDouble("선~문자 간격 (문자 높이 ×)", 0.5, false);
            if (pad == null) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ids = sel.Value.GetObjectIds();
                var segs = Xl.CadToExcelCommands.Segments(tr, ids, false);
                var hs = new List<double>(); var vs = new List<double>();
                foreach (var (x1, y1, x2, y2) in segs)
                {
                    if (Math.Abs(y1 - y2) < 1e-6) hs.Add(y1); else if (Math.Abs(x1 - x2) < 1e-6) vs.Add(x1);
                }
                var xs = XlRecognize.Cluster(vs, 0.01);
                var ys = XlRecognize.Cluster(hs, 0.01);
                if (xs.Count < 2 || ys.Count < 2) { Acad.Write("\n표 선을 찾지 못했습니다."); return; }
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForWrite) is DBText d)) continue;
                    var c = TxCore.Center(d);
                    int ci = Enumerable.Range(0, xs.Count - 1).FirstOrDefault(i => c.X >= xs[i] && c.X <= xs[i + 1]);
                    int ri = Enumerable.Range(0, ys.Count - 1).FirstOrDefault(i => c.Y >= ys[i] && c.Y <= ys[i + 1]);
                    if (!(c.X >= xs[ci] && c.X <= xs[ci + 1] && c.Y >= ys[ri] && c.Y <= ys[ri + 1])) continue;
                    // 병합 칸: 왼쪽·오른쪽으로 세로선이 없는 칸까지 넓힌다
                    double left = xs[ci], right = xs[ci + 1], mid = (ys[ri] + ys[ri + 1]) / 2;
                    bool HasV(double x) => segs.Any(sg => Math.Abs(sg.x1 - sg.x2) < 1e-6 && Math.Abs(sg.x1 - x) < 0.01 && Math.Min(sg.y1, sg.y2) <= mid && Math.Max(sg.y1, sg.y2) >= mid);
                    for (int i = ci; i > 0 && !HasV(left); i--) left = xs[i - 1];
                    for (int i = ci + 1; i < xs.Count - 1 && !HasV(right); i++) right = xs[i + 1];
                    var mode = j == "N" ? (XlText.Number(d.TextString) != null ? "R" : "C") : j;
                    var hm = mode == "L" ? TextHorizontalMode.TextLeft : mode == "R" ? TextHorizontalMode.TextRight : TextHorizontalMode.TextCenter;
                    double x = mode == "L" ? left + d.Height * pad.Value : mode == "R" ? right - d.Height * pad.Value : (left + right) / 2;
                    d.HorizontalMode = hm;
                    d.VerticalMode = TextVerticalMode.TextVerticalMid;
                    d.AlignmentPoint = new Point3d(x, mid, d.Position.Z);
                    d.AdjustAlignment(Acad.Db);
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n표 문자 {n}개를 정렬했습니다.");
        }

        // ── TXJUST 정렬점 변경 (위치 그대로) ───────────────────────────────

        [CommandMethod("DAONCAD", "TXJUST", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void JustifyCmd()
        {
            var ids = Pick("정렬점을 바꿀 문자 선택");
            if (ids == null) return;
            var k = Acad.AskKeyword("정렬점 [왼쪽(L)/가운데(C)/오른쪽(R)/왼쪽 위(TL)/가운데 위(TC)/오른쪽 위(TR)/왼쪽 중간(ML)/중간(MC)/오른쪽 중간(MR)/왼쪽 아래(BL)/가운데 아래(BC)/오른쪽 아래(BR)] <중간>: ",
                new[] { "L", "C", "R", "TL", "TC", "TR", "ML", "MC", "MR", "BL", "BC", "BR" }, "MC");
            if (k == null) return;
            var hm = k.EndsWith("L") ? TextHorizontalMode.TextLeft : k.EndsWith("R") ? TextHorizontalMode.TextRight : TextHorizontalMode.TextCenter;
            TextVerticalMode vm = k.Length == 1 ? TextVerticalMode.TextBase : k[0] == 'T' ? TextVerticalMode.TextTop : k[0] == 'M' ? TextVerticalMode.TextVerticalMid : TextVerticalMode.TextBottom;
            var am = k.Length == 1 ? (k == "L" ? AttachmentPoint.BaseLeft : k == "C" ? AttachmentPoint.BaseCenter : AttachmentPoint.BaseRight)
                : (AttachmentPoint)Enum.Parse(typeof(AttachmentPoint), (k[0] == 'T' ? "Top" : k[0] == 'M' ? "Middle" : "Bottom") + (k[1] == 'L' ? "Left" : k[1] == 'C' ? "Center" : "Right"));
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    if (e is DBText d) { Justify(d, hm, vm); n++; }
                    else if (e is MText m)
                    {
                        var before = m.GeometricExtents;
                        m.Attachment = am;
                        var after = m.GeometricExtents;
                        m.TransformBy(Matrix3d.Displacement(before.MinPoint - after.MinPoint));
                        n++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개 정렬점을 바꿨습니다 (위치는 그대로).");
        }

        // ── TXCEN 사각 두 점 / 객체 가운데로 ───────────────────────────────

        [CommandMethod("DAONCAD", "TXCEN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void CenterRect()
        {
            var ids = Pick("가운데로 옮길 문자 선택");
            if (ids == null) return;
            var o = new PromptPointOptions("\n사각형 한쪽 모서리 [객체 선택(O)]: ") { AppendKeywordsToMessage = false };
            o.Keywords.Add("O");
            var r = Acad.Ed.GetPoint(o);
            Point3d center;
            var u = Acad.Ed.CurrentUserCoordinateSystem;
            if (r.Status == PromptStatus.Keyword)
            {
                var e = Acad.Ed.GetEntity("\n가운데를 쓸 객체 선택: ");
                if (e.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction()) center = TxCore.Center((Entity)tr.GetObject(e.ObjectId, OpenMode.ForRead));
            }
            else if (r.Status == PromptStatus.OK)
            {
                var b = Acad.Ed.GetCorner("\n반대쪽 모서리: ", r.Value);
                if (b.Status != PromptStatus.OK) return;
                center = new Point3d((r.Value.X + b.Value.X) / 2, (r.Value.Y + b.Value.Y) / 2, 0).TransformBy(u);
            }
            else return;
            MoveCenter(ids, center);
        }

        private static void MoveCenter(IEnumerable<ObjectId> ids, Point3d center)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ents = ids.Select(i => (Entity)tr.GetObject(i, OpenMode.ForWrite)).Where(TxCore.IsText).ToList();
                if (ents.Count == 0) return;
                var box = new Extents3d();
                foreach (var e in ents) try { box.AddExtents(e.GeometricExtents); } catch (System.Exception) { }
                var c = new Point3d((box.MinPoint.X + box.MaxPoint.X) / 2, (box.MinPoint.Y + box.MaxPoint.Y) / 2, 0);
                var m = Matrix3d.Displacement(center - c);
                foreach (var e in ents) e.TransformBy(m);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        [CommandMethod("DAONCAD", "TXCENE", CommandFlags.Modal)]
        public void CenterInEntities()
        {
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n안의 문자를 가운데로 옮길 닫힌 객체들 (원·폴리선·블록) 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "CIRCLE,LWPOLYLINE,ELLIPSE,INSERT") }));
            if (r.Status != PromptStatus.OK) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var texts = ((BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead)).Cast<ObjectId>()
                    .Select(i => tr.GetObject(i, OpenMode.ForRead) as Entity).Where(e => e != null && TxCore.IsText(e)).ToList();
                foreach (var id in r.Value.GetObjectIds())
                {
                    var o = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    Extents3d x;
                    try { x = o.GeometricExtents; } catch (System.Exception) { continue; }
                    var c = o is Circle ci ? ci.Center : new Point3d((x.MinPoint.X + x.MaxPoint.X) / 2, (x.MinPoint.Y + x.MaxPoint.Y) / 2, 0);
                    var inside = texts.Where(t => { var p = TxCore.Center(t); return p.X >= x.MinPoint.X && p.X <= x.MaxPoint.X && p.Y >= x.MinPoint.Y && p.Y <= x.MaxPoint.Y; }).ToList();
                    if (inside.Count == 0) continue;
                    var box = new Extents3d();
                    foreach (var t in inside) try { box.AddExtents(t.GeometricExtents); } catch (System.Exception) { }
                    var tc = new Point3d((box.MinPoint.X + box.MaxPoint.X) / 2, (box.MinPoint.Y + box.MaxPoint.Y) / 2, 0);
                    foreach (var t in inside) { t.UpgradeOpen(); t.TransformBy(Matrix3d.Displacement(c - tc)); n++; }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개를 객체 가운데로 옮겼습니다.");
        }

        // ── TXSORT 내용 오름·내림차순 ─────────────────────────────────────

        [CommandMethod("DAONCAD", "TXSORT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void SortContents()
        {
            var ids = Pick("내용을 정렬할 문자들 선택 (자리는 위 → 아래 순서)");
            if (ids == null) return;
            var k = Acad.AskKeyword("정렬 [오름차순(A)/내림차순(D)] <오름차순>: ", new[] { "A", "D" }, "A");
            if (k == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var order = TxCore.Ordered(tr, ids, XlTextOrder.RowsTop).Select(i => (Entity)tr.GetObject(i, OpenMode.ForWrite)).ToList();
                var values = order.Select(TxCore.Get).ToList();
                values = k == "A" ? values.OrderBy(v => v, Layer.LayerNaming.NaturalComparer.Instance).ToList() : values.OrderByDescending(v => v, Layer.LayerNaming.NaturalComparer.Instance).ToList();
                for (int i = 0; i < order.Count; i++) TxCore.Set(order[i], values[i]);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n문자 {order.Count}개 내용을 {(k == "A" ? "오름" : "내림")}차순으로 다시 놓았습니다.");
            }
        }

        // ── TXFIT 폭 맞춤 ───────────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXFIT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void FitWidth()
        {
            var ids = Pick("폭을 맞출 문자 선택");
            if (ids == null) return;
            var k = Acad.AskKeyword("맞출 길이 [두 점(P)/기준 문자(T)/가장 긴 문자(L)] <가장 긴 문자>: ", new[] { "P", "T", "L" }, "L");
            if (k == null) return;
            double target;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var texts = ids.Select(i => tr.GetObject(i, OpenMode.ForRead)).OfType<DBText>().ToList();
                if (k == "P")
                {
                    var d = Acad.Ed.GetDistance(new PromptDistanceOptions("\n맞출 길이 (두 점): "));
                    if (d.Status != PromptStatus.OK) return;
                    target = d.Value;
                }
                else if (k == "T")
                {
                    var r = TxCore.PickOne("기준 문자 선택");
                    if (r.IsNull) return;
                    target = TxCore.Width((Entity)tr.GetObject(r, OpenMode.ForRead));
                }
                else target = texts.Max(t => TxCore.Width(t));
                int n = 0;
                foreach (var t in texts)
                {
                    double w = TxCore.Width(t);
                    if (w <= 0) continue;
                    t.UpgradeOpen();
                    var anchor = t.Position;
                    t.WidthFactor = Math.Max(0.01, t.WidthFactor * target / w);
                    t.AdjustAlignment(Acad.Db);
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n문자 {n}개 폭을 {Acad.Fmt(target, 3)}로 맞췄습니다.");
            }
        }

        // ── TXTOBLK 문자를 블록 삽입점으로 ─────────────────────────────────

        [CommandMethod("DAONCAD", "TXTOBLK", CommandFlags.Modal)]
        public void ToBlockInsert()
        {
            var ids = Pick("옮길 문자 선택");
            if (ids == null) return;
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n기준 블록들 선택: " }, new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") }));
            if (r.Status != PromptStatus.OK) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var blocks = r.Value.GetObjectIds().Select(i => ((BlockReference)tr.GetObject(i, OpenMode.ForRead)).Position).ToList();
                var used = new HashSet<int>();
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    var a = TxCore.Anchor(e);
                    // 가장 가까운 (아직 안 쓴) 블록 — 블록이 문자보다 적으면 겹쳐도 가까운 것
                    int bi = Enumerable.Range(0, blocks.Count).Where(i => !used.Contains(i) || used.Count >= blocks.Count).OrderBy(i => blocks[i].DistanceTo(a)).DefaultIfEmpty(-1).First();
                    if (bi < 0) continue;
                    used.Add(bi);
                    e.TransformBy(Matrix3d.Displacement(blocks[bi] - a));
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개를 블록 삽입점으로 옮겼습니다.");
        }
    }
}

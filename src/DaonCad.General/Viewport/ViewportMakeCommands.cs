using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Layer;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcViewport = Autodesk.AutoCAD.DatabaseServices.Viewport;

[assembly: CommandClass(typeof(DaonCad.General.Vp.ViewportMakeCommands))]

namespace DaonCad.General.Vp
{
    public enum BoundaryPick
    {
        [Label("하나씩 선택")] One,
        [Label("여러 개 선택")] Many,
        [Label("특정 레이어 경계 모두")] ByLayer,
    }

    public enum VpLayerFreeze
    {
        [Label("안 함")] None,
        [Label("지정 레이어 VP 동결")] Freeze,
        [Label("지정 레이어 VP 동결 해제")] Thaw,
        [Label("지정 레이어만 보이기")] Only,
    }

    public enum LayoutTarget
    {
        [Label("현재(마지막) 배치")] Current,
        [Label("이름을 적은 배치 (없으면 새로)")] Named,
        [Label("경계마다 새 배치 (이름(1), 이름(2)…)")] EachNew,
    }

    public sealed class VpMakeSettings
    {
        [Setting("경계 선택", "경계", Radio = true)] public BoundaryPick Pick { get; set; } = BoundaryPick.One;
        [Setting("경계 레이어 (쉼표로 여러 개)", "경계", Pick = PickKind.Layer, Tip = "'특정 레이어 경계 모두'일 때 씁니다.")] public string BoundaryLayers { get; set; } = "";
        [Setting("두 점을 수평으로 돌리기", "경계", Tip = "하나씩 선택일 때 경계를 고른 뒤 두 점을 지정하면 그 방향이 배치에서 수평이 되게 뷰를 돌립니다.")] public bool Rotate { get; set; }
        [Setting("정렬 순서", "경계")] public VpSortOrder Sort { get; set; } = VpSortOrder.TopLeft;
        [Setting("정렬 오차", "경계")] public double SortTol { get; set; } = 1;

        [Setting("축척 (예: 1, 0.5, 1/100)", "뷰포트", Column = 1, Tip = "모형 길이에 곱할 비율. 1/1000 도면을 1:1 배치에 넣으면 1/1000.")] public string Scale { get; set; } = "1";
        [Setting("뷰포트 레이어 (비우면 경계와 같게)", "뷰포트", Column = 1, Pick = PickKind.Layer)] public string VpLayer { get; set; } = "";
        [Setting("뷰포트 안에 UCS 아이콘 보이기", "뷰포트", Column = 1)] public bool UcsIcon { get; set; }
        [Setting("만든 뒤 모형 경계 지우기", "뷰포트", Column = 1)] public bool DeleteBoundary { get; set; }
        [Setting("레이어 VP 동결", "뷰포트", Column = 1)] public VpLayerFreeze Freeze { get; set; } = VpLayerFreeze.None;
        [Setting("VP 동결할 레이어 (쉼표·와일드카드, 비우면 실행 중 목록)", "뷰포트", Column = 1)] public string FreezeLayers { get; set; } = "";

        [Setting("실행 중 고른 도곽도 배치에 넣기", "도곽", Column = 1)] public bool Frame { get; set; }
        [Setting("도곽을 배치 원점(0,0)으로", "도곽", Column = 1)] public bool FrameToOrigin { get; set; } = true;
        [Setting("모형 도곽 지우기", "도곽", Column = 1)] public bool DeleteFrame { get; set; }

        [Setting("넣을 배치", "배치", Radio = true)] public LayoutTarget Target { get; set; } = LayoutTarget.Current;
        [Setting("배치 이름", "배치")] public string LayoutName { get; set; } = "평면";
    }

    public sealed class VpCutSettings
    {
        [Setting("자른 뷰포트를 각각 새 배치에", "배치")] public bool EachNew { get; set; }
        [Setting("배치 이름", "배치")] public string LayoutName { get; set; } = "평면";
        [Setting("정렬 순서", "배치")] public VpSortOrder Sort { get; set; } = VpSortOrder.TopLeft;
        [Setting("정렬 오차", "배치")] public double SortTol { get; set; } = 1;
        [Setting("실행 중 고른 도곽도 새 배치마다 넣기", "도곽", Column = 1)] public bool Frame { get; set; }
        [Setting("뷰포트 레이어 바꾸기", "뷰포트", Column = 1)] public bool ChangeLayer { get; set; }
        [Setting("뷰포트 레이어", "뷰포트", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "G-WORK-VPRT";
    }

    /// <summary>도면 › 뷰포트: 모형 경계로 뷰포트 만들기(VPMAKE), 다중 뷰포트 자르기(VPCUT)</summary>
    public sealed class ViewportMakeCommands
    {
        // ── VPMAKE ───────────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "VPMAKE", CommandFlags.Modal)]
        public void MakeFromModel()
        {
            if (!Acad.IsConsole && SettingsDialog.Show("VPMAKE", "모형 경계로 뷰포트 만들기", "모형의 닫힌 경계(폴리선·원·타원·닫힌 스플라인)대로 배치에 뷰포트를 만듭니다. 열린 폴리선은 닫아서 씁니다.", SettingsStore.Load<VpMakeSettings>("VPMAKE"), new[] { new DialogAction("ok", "실행") }) == null) return;
            string startLayout = LayoutManager.Current.CurrentLayout;
            if (!Acad.Db.TileMode) AcApp.SetSystemVariable("TILEMODE", 1);

            VpMakeSettings s;
            List<ObjectId> bounds;
            while (true)
            {
                s = SettingsStore.Load<VpMakeSettings>("VPMAKE");
                var kw = PickBoundaries(s, out bounds);
                if (kw == "S") { ShowMakeSettings(); continue; }
                if (bounds == null || bounds.Count == 0) return;
                break;
            }
            var scale = VpMath.ParseScale(s.Scale);
            if (scale == null) { Acad.Write($"\n축척 '{s.Scale}'을(를) 읽을 수 없습니다. 설정에서 고쳐 주세요."); return; }

            double twist = 0;
            if (s.Rotate && bounds.Count == 1)
            {
                var p1 = Acad.Ed.GetPoint(new PromptPointOptions("\n수평으로 놓을 시작 점 (엔터: 회전 안 함): ") { AllowNone = true });
                if (p1.Status == PromptStatus.OK)
                {
                    var p2 = Acad.GetPoint("수평으로 놓을 끝 점", p1.Value);
                    if (p2 == null) return;
                    var u = Acad.Ed.CurrentUserCoordinateSystem;
                    var a = p1.Value.TransformBy(u); var b = p2.Value.TransformBy(u);
                    twist = -VpMath.LevelAngle(a.X, a.Y, b.X, b.Y);
                }
                else if (p1.Status != PromptStatus.None) return;
            }

            ObjectId[] frame = null;
            if (s.Frame)
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n배치에 넣을 도곽 객체 선택 (엔터: 없음): " });
                if (r.Status == PromptStatus.OK) frame = r.Value.GetObjectIds();
            }

            List<string> freezeNames = null;
            if (s.Freeze != VpLayerFreeze.None)
            {
                if (string.IsNullOrWhiteSpace(s.FreezeLayers)) freezeNames = LayerInput.ChooseLayers("VP 동결 처리할 레이어");
                else
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                        freezeNames = LayerAccess.Names(LayerAccess.Read(tr, Acad.Db), s.FreezeLayers).ToList();
            }

            // 정렬, 배치 나누기
            List<(ObjectId id, Extents3d ext)> items;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                items = bounds.Select(id => (id, ((Entity)tr.GetObject(id, OpenMode.ForRead)).GeometricExtents)).ToList();
            var order = VpMath.Sort(items.Select(i => (i.ext.MinPoint.X, i.ext.MaxPoint.Y)).ToList(), s.Sort, s.SortTol);
            items = order.Select(i => items[i]).ToList();

            var groups = new List<(string layout, bool create, List<(ObjectId id, Extents3d ext)> list)>();
            List<string> existing;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                existing = VpCore.Layouts(tr, Acad.Db).Select(l => l.name).ToList();
            switch (s.Target)
            {
                case LayoutTarget.EachNew:
                    var names = VpMath.NumberedNames(string.IsNullOrWhiteSpace(s.LayoutName) ? "평면" : s.LayoutName.Trim(), items.Count, existing);
                    for (int i = 0; i < items.Count; i++) groups.Add((names[i], true, new List<(ObjectId, Extents3d)> { items[i] }));
                    break;
                case LayoutTarget.Named:
                    groups.Add((string.IsNullOrWhiteSpace(s.LayoutName) ? "평면" : s.LayoutName.Trim(), true, items));
                    break;
                default:
                    var cur = startLayout != "Model" ? startLayout : existing.FirstOrDefault();
                    groups.Add((cur ?? "평면", cur == null, items));
                    break;
            }

            var first = items[0].ext;
            var firstCenter = Center(first);
            int made = 0;
            foreach (var g in groups)
            {
                VpCore.ActivateLayout(g.layout, g.create);
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var lo = (Autodesk.AutoCAD.DatabaseServices.Layout)tr.GetObject(LayoutManager.Current.GetLayoutId(g.layout), OpenMode.ForRead);
                    var space = (BlockTableRecord)tr.GetObject(lo.BlockTableRecordId, OpenMode.ForWrite);

                    // 모형 → 배치 배치 변환: 묶음 가운데를 배치 가운데로 (도곽이 있으면 도곽 왼쪽 아래를 원점으로)
                    var gExt = new Extents3d();
                    foreach (var it in g.list) gExt.AddExtents(it.ext);
                    var mc = Center(gExt);
                    var lim = lo.Limits;
                    var pc = new Point3d((lim.MinPoint.X + lim.MaxPoint.X) / 2, (lim.MinPoint.Y + lim.MaxPoint.Y) / 2, 0);
                    var m = Matrix3d.Displacement(pc - Point3d.Origin) * Matrix3d.Scaling(scale.Value, Point3d.Origin)
                            * Matrix3d.Rotation(twist, Vector3d.ZAxis, Point3d.Origin) * Matrix3d.Displacement(Point3d.Origin - mc);
                    // 도곽은 첫 경계 기준 위치를 유지한 채 이 묶음으로 따라온다
                    var frameShift = Matrix3d.Displacement(mc - firstCenter);
                    if (frame != null && s.FrameToOrigin)
                    {
                        var fe = new Extents3d();
                        foreach (var fid in frame)
                        {
                            var e = VpCore.Extents((Entity)tr.GetObject(fid, OpenMode.ForRead));
                            if (e == null) continue;
                            var t = e.Value; t.TransformBy(m * frameShift); fe.AddExtents(t);
                        }
                        m = Matrix3d.Displacement(Point3d.Origin - new Point3d(fe.MinPoint.X, fe.MinPoint.Y, 0)) * m;
                    }

                    foreach (var it in g.list)
                    {
                        var src = (Entity)tr.GetObject(it.id, OpenMode.ForRead);
                        var curve = VpCore.BoundaryCopy(src);
                        curve.TransformBy(m);
                        curve.SetDatabaseDefaults(Acad.Db);
                        bool rect = VpCore.IsAxisRect(curve);
                        var vp = VpCore.AddViewport(tr, space, curve, rect);
                        VpCore.SetView(vp, vp.CenterPoint.TransformBy(m.Inverse()), scale.Value, twist);
                        var vpLayer = string.IsNullOrWhiteSpace(s.VpLayer) ? src.Layer : s.VpLayer.Trim();
                        LayerDb.Ensure(tr, Acad.Db, vpLayer, 7);
                        vp.Layer = vpLayer;
                        if (!rect) ((Entity)tr.GetObject(vp.NonRectClipEntityId, OpenMode.ForWrite)).Layer = vpLayer;
                        vp.UcsIconVisible = s.UcsIcon;
                        if (freezeNames != null && freezeNames.Count > 0) ApplyFreeze(tr, vp, freezeNames, s.Freeze);
                        made++;
                    }
                    if (frame != null) ViewportCopyCommands.CloneTo(tr, frame, space.ObjectId, m * frameShift);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }

            if (s.DeleteBoundary || (frame != null && s.DeleteFrame))
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    if (s.DeleteBoundary) foreach (var it in items) tr.GetObject(it.id, OpenMode.ForWrite).Erase();
                    if (frame != null && s.DeleteFrame) foreach (var f in frame) tr.GetObject(f, OpenMode.ForWrite).Erase();
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            Acad.Ed.Regen();
            Acad.Write($"\n뷰포트 {made}개를 만들었습니다: 배치 {string.Join(", ", groups.Select(g => g.layout).Distinct())}");
        }

        private static Point3d Center(Extents3d e) =>
            new Point3d((e.MinPoint.X + e.MaxPoint.X) / 2, (e.MinPoint.Y + e.MaxPoint.Y) / 2, 0);

        private static void ShowMakeSettings() =>
            SettingsDialog.Show("VPMAKE", "모형 경계로 뷰포트 만들기",
                "모형의 닫힌 경계(폴리선·원·타원·닫힌 스플라인)대로 배치에 뷰포트를 만듭니다. 열린 폴리선은 닫아서 씁니다.",
                SettingsStore.Load<VpMakeSettings>("VPMAKE"), new[] { new DialogAction("ok", "확인") });

        private static string PickBoundaries(VpMakeSettings s, out List<ObjectId> ids)
        {
            ids = null;
            var filter = BoundaryFilter();
            if (s.Pick == BoundaryPick.ByLayer)
            {
                var layers = (s.BoundaryLayers ?? "").Trim();
                if (layers.Length == 0)
                {
                    var t = Acad.GetString("경계 레이어 (쉼표로 여러 개) [설정 변경(S)]: ", true)?.Trim();
                    if (string.IsNullOrEmpty(t)) return null;
                    if (t.Equals("S", StringComparison.OrdinalIgnoreCase)) return "S";
                    layers = t;
                }
                var all = Acad.Ed.SelectAll(new SelectionFilter(filter.GetFilter().Concat(new[] { new TypedValue(8, layers), new TypedValue(410, "Model") }).ToArray()));
                if (all.Status != PromptStatus.OK) { Acad.Write($"\n레이어 '{layers}'에 경계가 없습니다."); return null; }
                ids = Closed(all.Value.GetObjectIds());
                Acad.Write($"\n경계 {ids.Count}개");
                return null;
            }
            if (s.Pick == BoundaryPick.Many)
            {
                var kw = LayerChangeCommands.SelectWithKeywords("뷰포트로 만들 닫힌 경계들 선택", new[] { ("S", "설정 변경(S)") }, filter, out var picked);
                if (kw != null) return kw;
                if (picked != null) ids = Closed(picked);
                return null;
            }
            var o = new PromptEntityOptions("\n뷰포트로 만들 닫힌 경계 선택 [설정 변경(S)]: ") { AppendKeywordsToMessage = false };
            o.Keywords.Add("S");
            o.SetRejectMessage("\n폴리선·원·타원·스플라인을 고르세요.");
            o.AddAllowedClass(typeof(Polyline), true);
            o.AddAllowedClass(typeof(Circle), true);
            o.AddAllowedClass(typeof(Ellipse), true);
            o.AddAllowedClass(typeof(Spline), true);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status == PromptStatus.Keyword) return "S";
            if (r.Status == PromptStatus.OK) ids = Closed(new[] { r.ObjectId });
            return null;
        }

        private static SelectionFilter BoundaryFilter() =>
            new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE,CIRCLE,ELLIPSE,SPLINE") });

        private static List<ObjectId> Closed(IEnumerable<ObjectId> ids)
        {
            var res = new List<ObjectId>();
            int skipped = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                foreach (var id in ids)
                    if (VpCore.IsBoundary((Entity)tr.GetObject(id, OpenMode.ForRead))) res.Add(id); else skipped++;
            if (skipped > 0) Acad.Write($"\n닫히지 않은 타원·스플라인 {skipped}개는 뺐습니다.");
            return res;
        }

        private static void ApplyFreeze(Transaction tr, AcViewport vp, List<string> names, VpLayerFreeze mode)
        {
            var lt = (LayerTable)tr.GetObject(vp.Database.LayerTableId, OpenMode.ForRead);
            var picked = names.Where(lt.Has).Select(n => lt[n]).ToList();
            if (picked.Count == 0) return;
            if (mode == VpLayerFreeze.Freeze) vp.FreezeLayersInViewport(picked.GetEnumerator());
            else if (mode == VpLayerFreeze.Thaw) vp.ThawLayersInViewport(picked.GetEnumerator());
            else
            {
                var set = new HashSet<ObjectId>(picked);
                var others = lt.Cast<ObjectId>().Where(i => !set.Contains(i)).ToList();
                if (others.Count > 0) vp.FreezeLayersInViewport(others.GetEnumerator());
                vp.ThawLayersInViewport(picked.GetEnumerator());
            }
        }

        // ── VPCUT 다중 뷰포트 자르기 ──────────────────────────────────────────

        [CommandMethod("DAONCAD", "VPCUT", CommandFlags.Modal)]
        public void CutViewport()
        {
            if (!VpCore.RequirePaper()) return;
            if (!Acad.IsConsole && SettingsDialog.Show("VPCUT", "다중 뷰포트 자르기", "뷰포트 하나를 닫힌 객체들 모양으로 잘라 여러 뷰포트로 만듭니다. VP 레이어 상태는 그대로 옮깁니다.", SettingsStore.Load<VpCutSettings>("VPCUT"), new[] { new DialogAction("ok", "실행") }) == null) return;
            ObjectId vpId;
            while (true)
            {
                var o = new PromptEntityOptions("\n자를 뷰포트 선택 [설정 변경(S)]: ") { AppendKeywordsToMessage = false };
                o.Keywords.Add("S");
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    SettingsDialog.Show("VPCUT", "다중 뷰포트 자르기", "뷰포트 하나를 닫힌 객체들 모양으로 잘라 여러 뷰포트로 만듭니다. VP 레이어 상태는 그대로 옮깁니다.",
                        SettingsStore.Load<VpCutSettings>("VPCUT"), new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (r.Status != PromptStatus.OK) return;
                vpId = VpCore.ViewportOf(r.ObjectId);
                if (!vpId.IsNull) break;
                Acad.Write("\n뷰포트가 아닙니다.");
            }
            var s = SettingsStore.Load<VpCutSettings>("VPCUT");
            var cr = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n자를 모양(닫힌 객체)들 선택: " }, BoundaryFilter());
            if (cr.Status != PromptStatus.OK) return;
            var cuts = Closed(cr.Value.GetObjectIds());
            if (cuts.Count == 0) return;
            ObjectId[] frame = null;
            if (s.EachNew && s.Frame)
            {
                var fr = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n새 배치마다 넣을 도곽 선택 (엔터: 없음): " });
                if (fr.Status == PromptStatus.OK) frame = fr.Value.GetObjectIds();
            }

            List<(ObjectId id, Extents3d ext)> items;
            string srcLayout = LayoutManager.Current.CurrentLayout;
            List<string> existing;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                items = cuts.Select(id => (id, ((Entity)tr.GetObject(id, OpenMode.ForRead)).GeometricExtents)).ToList();
                existing = VpCore.Layouts(tr, Acad.Db).Select(l => l.name).ToList();
            }
            items = VpMath.Sort(items.Select(i => (i.ext.MinPoint.X, i.ext.MaxPoint.Y)).ToList(), s.Sort, s.SortTol).Select(i => items[i]).ToList();
            var names = s.EachNew ? VpMath.NumberedNames(string.IsNullOrWhiteSpace(s.LayoutName) ? "평면" : s.LayoutName.Trim(), items.Count, existing) : null;

            int made = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (s.EachNew) VpCore.ActivateLayout(names[i], true);
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var src = (AcViewport)tr.GetObject(vpId, OpenMode.ForRead);
                    var target = s.EachNew ? VpCore.CurrentLayoutBtr(tr, Acad.Db) : src.OwnerId;
                    var map = new IdMapping();
                    var toClone = new ObjectIdCollection(new[] { vpId });
                    if (s.EachNew) toClone.Add(items[i].id);
                    Acad.Db.DeepCloneObjects(toClone, target, map, false);
                    var vp = (AcViewport)tr.GetObject(map[vpId].Value, OpenMode.ForWrite);
                    var clipId = s.EachNew ? map[items[i].id].Value : items[i].id;
                    var clip = (Curve)tr.GetObject(clipId, OpenMode.ForWrite);
                    if (clip is Polyline pl && !pl.Closed) pl.Closed = true;

                    var ext = clip.GeometricExtents;
                    var c = Center(ext);
                    var vc = vp.ViewCenter;
                    double sc = vp.CustomScale;
                    var oldC = src.CenterPoint;
                    vp.NonRectClipOn = false;
                    vp.CenterPoint = c;
                    vp.Width = ext.MaxPoint.X - ext.MinPoint.X;
                    vp.Height = ext.MaxPoint.Y - ext.MinPoint.Y;
                    vp.ViewCenter = new Point2d(vc.X + (c.X - oldC.X) / sc, vc.Y + (c.Y - oldC.Y) / sc);
                    vp.CustomScale = sc;
                    if (VpCore.IsAxisRect(clip)) clip.Erase();
                    else { vp.NonRectClipEntityId = clipId; vp.NonRectClipOn = true; clip.LayerId = vp.LayerId; }
                    if (s.ChangeLayer && !string.IsNullOrWhiteSpace(s.Layer))
                    {
                        LayerDb.Ensure(tr, Acad.Db, s.Layer.Trim(), 7);
                        vp.Layer = s.Layer.Trim();
                        if (!clip.IsErased) clip.Layer = vp.Layer;
                    }
                    try { vp.On = true; } catch (Autodesk.AutoCAD.Runtime.Exception) { }
                    CopyOverrides(tr, Acad.Db, vpId, vp.ObjectId);
                    if (frame != null) ViewportCopyCommands.CloneTo(tr, frame, target, Matrix3d.Identity);
                    made++;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var src = (AcViewport)tr.GetObject(vpId, OpenMode.ForWrite);
                if (!src.NonRectClipEntityId.IsNull && !src.NonRectClipEntityId.IsErased && !cuts.Contains(src.NonRectClipEntityId))
                    tr.GetObject(src.NonRectClipEntityId, OpenMode.ForWrite).Erase();
                src.Erase();
                if (s.EachNew) foreach (var it in items) if (!it.id.IsErased) tr.GetObject(it.id, OpenMode.ForWrite).Erase();
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Ed.Regen();
            Acad.Write($"\n뷰포트를 {made}개로 잘랐습니다." + (s.EachNew ? $" 새 배치: {string.Join(", ", names)}" : ""));
        }

        /// <summary>뷰포트별 레이어 재지정(색상·선종류 등)을 다른 뷰포트로 복사 (복제로는 옮겨지지 않음)</summary>
        internal static void CopyOverrides(Transaction tr, Database db, ObjectId from, ObjectId to)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            foreach (ObjectId lid in lt)
            {
                var rec = (LayerTableRecord)tr.GetObject(lid, OpenMode.ForRead);
                if (!rec.HasViewportOverrides(from)) continue;
                rec.UpgradeOpen();
                var a = rec.GetViewportOverrides(from);
                var b = rec.GetViewportOverrides(to);
                if (a.IsColorOverridden) b.Color = a.Color;
                if (a.IsLinetypeOverridden) b.LinetypeObjectId = a.LinetypeObjectId;
                if (a.IsLineWeightOverridden) b.LineWeight = a.LineWeight;
                if (a.IsTransparencyOverridden) b.Transparency = a.Transparency;
                if (a.IsPlotStyleOverridden) b.PlotStyleName = a.PlotStyleName;
            }
        }
    }
}

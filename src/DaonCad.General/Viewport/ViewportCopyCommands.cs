using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.DatabaseServices.Filters;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Layer;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcViewport = Autodesk.AutoCAD.DatabaseServices.Viewport;

[assembly: CommandClass(typeof(DaonCad.General.Vp.ViewportCopyCommands))]

namespace DaonCad.General.Vp
{
    public sealed class VpCopyAllSettings
    {
        [Setting("뷰포트 경계로 자르기", "복사", Tip = "모형 객체를 블록 하나로 묶어 뷰포트 경계로 XCLIP 합니다. 끄면 경계에 걸리는 객체도 통째로 복사합니다.")]
        public bool Clip { get; set; } = true;
        [Setting("VP 동결·동결된 레이어 객체 제외", "복사")] public bool SkipFrozen { get; set; } = true;
        [Setting("뷰포트 경계선도 복사", "복사")] public bool Border { get; set; }
    }

    public sealed class VpScaleSettings
    {
        [Setting("치수·선종류도 같은 비율로", "배치 객체",
            Tip = "켜면 치수 문자·화살표 크기와 선종류 간격도 함께 커지거나 작아집니다.")]
        public bool KeepRatio { get; set; }
        [Setting("치수 값 유지", "배치 객체", Tip = "치수 크기만 바꾸고 치수 값(길이)은 그대로 둡니다.")]
        public bool KeepDimValue { get; set; } = true;
    }

    public sealed class VpCoordSettings
    {
        [Setting("문자 높이 (배치)", "문자")] public double Height { get; set; } = 2.5;
        [Setting("소수 자리", "문자")] public int Decimals { get; set; } = 3;
        [Setting("측량 좌표 (X=북, Y=동)", "문자", Tip = "끄면 캐드 좌표 그대로 X=동, Y=북으로 씁니다.")] public bool Survey { get; set; } = true;
        [Setting("레이어", "문자", Pick = PickKind.Layer)] public string Layer { get; set; } = "G-ANNO-TEXT";
        [Setting("모서리 표시 (십자)", "문자")] public bool Mark { get; set; } = true;
    }

    /// <summary>도면 › 뷰포트: 모형↔배치 복사(VPBND·VPTOM·VPTOP·VPTOPA), 뷰 이동(VPPAN), 축척 변경(VPSC), 좌표 표기(VPXY)</summary>
    public sealed class ViewportCopyCommands
    {
        // ── VPBND 뷰포트 경계를 모형으로 ─────────────────────────────────────

        [CommandMethod("DAONCAD", "VPBND", CommandFlags.Modal)]
        public void BoundaryToModel()
        {
            if (!VpCore.RequirePaper()) return;
            var ids = VpCore.PickViewports("경계를 모형으로 복사할 뷰포트 선택");
            if (ids == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(Acad.Db), OpenMode.ForWrite);
                foreach (var id in ids)
                {
                    var vp = (AcViewport)tr.GetObject(id, OpenMode.ForRead);
                    var pl = VpCore.ToPolyline(VpCore.PaperBoundary(tr, vp));
                    pl.TransformBy(VpCore.PaperToModel(vp));
                    pl.SetDatabaseDefaults(Acad.Db);
                    ms.AppendEntity(pl);
                    global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n뷰포트 {ids.Count}개의 경계를 모형에 그렸습니다. (현재 레이어)");
        }

        // ── VPTOM 배치 객체를 모형으로 ───────────────────────────────────────

        [CommandMethod("DAONCAD", "VPTOM", CommandFlags.Modal)]
        public void PaperToModel()
        {
            if (!VpCore.RequirePaper()) return;
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n모형으로 복사할 배치의 객체 선택: " });
            if (r.Status != PromptStatus.OK) return;
            var vpId = TargetViewport(r.Value.GetObjectIds());
            if (vpId.IsNull) return;
            int n;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var vp = (AcViewport)tr.GetObject(vpId, OpenMode.ForRead);
                var ids = r.Value.GetObjectIds().Where(id => id.ObjectClass.DxfName != "VIEWPORT").ToArray();
                n = CloneTo(tr, ids, SymbolUtilityServices.GetBlockModelSpaceId(Acad.Db), VpCore.PaperToModel(vp)).Count;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n객체 {n}개를 모형의 같은 위치에 복사했습니다.");
        }

        /// <summary>복사 기준 뷰포트: 배치에 하나뿐이면 그것, 아니면 고른다.</summary>
        private static ObjectId TargetViewport(ObjectId[] picked)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var all = VpCore.AllViewports(tr, VpCore.CurrentLayoutBtr(tr, Acad.Db));
                if (all.Count == 0) { Acad.Write("\n이 배치에 뷰포트가 없습니다."); return ObjectId.Null; }
                if (all.Count == 1) return all[0];
            }
            return VpCore.PickViewport("기준 뷰포트 선택 (이 뷰포트의 축척·위치로 계산)");
        }

        // ── VPTOP 모형 객체를 배치로 ────────────────────────────────────────

        [CommandMethod("DAONCAD", "VPTOP", CommandFlags.Modal)]
        public void ModelToPaper()
        {
            var vpId = ViewportCommands.EnterViewport();
            if (vpId.IsNull) return;
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n배치로 복사할 모형 객체 선택: " });
            if (r.Status != PromptStatus.OK) return;
            int n;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var vp = (AcViewport)tr.GetObject(vpId, OpenMode.ForRead);
                n = CloneTo(tr, r.Value.GetObjectIds(), vp.OwnerId, VpCore.ModelToPaper(vp)).Count;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Ed.SwitchToPaperSpace();
            Acad.Write($"\n객체 {n}개를 배치(종이 공간)의 같은 위치에 복사했습니다.");
        }

        // ── VPTOPA 뷰포트의 모든 모형 객체를 배치로 ─────────────────────────

        [CommandMethod("DAONCAD", "VPTOPA", CommandFlags.Modal)]
        public void AllModelToPaper()
        {
            if (!VpCore.RequirePaper()) return;
            if (!Acad.IsConsole && SettingsDialog.Show("VPTOPA", "뷰포트 모형 객체 배치로 복사", "뷰포트에 보이는 모형 객체를 배치에 같은 모양으로 복사합니다.", SettingsStore.Load<VpCopyAllSettings>("VPTOPA"), new[] { new DialogAction("ok", "실행") }) == null) return;
            List<ObjectId> ids;
            while (true)
            {
                var kw = LayerChangeCommands.SelectWithKeywords("모형 객체를 배치로 복사할 뷰포트 선택", new[] { ("S", "설정 변경(S)") }, VpCore.ViewportFilter(), out var picked);
                if (kw == "S")
                {
                    SettingsDialog.Show("VPTOPA", "뷰포트 모형 객체 배치로 복사", "뷰포트에 보이는 모형 객체를 배치에 같은 모양으로 복사합니다.",
                        SettingsStore.Load<VpCopyAllSettings>("VPTOPA"), new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (picked == null) return;
                ids = picked.ToList();
                break;
            }
            var s = SettingsStore.Load<VpCopyAllSettings>("VPTOPA");
            int n = 0, vps = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var vp = (AcViewport)tr.GetObject(id, OpenMode.ForRead);
                    if (vp.Number == 1) continue;
                    n += CopyModel(tr, Acad.Db, vp, vp.OwnerId, s.Clip, s.SkipFrozen, s.Border).Count;
                    vps++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n뷰포트 {vps}개에서 모형 객체 {n}개를 배치로 복사했습니다." + (s.Clip ? " (뷰포트마다 블록 하나, 경계로 자름)" : ""));
        }

        /// <summary>객체들을 다른 공간으로 복사하고 변환. 새 객체 id들.</summary>
        internal static List<ObjectId> CloneTo(Transaction tr, ObjectId[] ids, ObjectId owner, Matrix3d xf)
        {
            var res = new List<ObjectId>();
            if (ids.Length == 0) return res;
            var db = owner.Database;
            var map = new IdMapping();
            db.DeepCloneObjects(new ObjectIdCollection(ids), owner, map, false);
            foreach (IdPair p in map)
            {
                if (!p.IsPrimary || !p.IsCloned) continue;
                if (!(tr.GetObject(p.Value, OpenMode.ForWrite) is Entity e)) continue;
                e.TransformBy(xf);
                res.Add(p.Value);
            }
            return res;
        }

        /// <summary>
        /// 뷰포트에 보이는 모형 객체를 종이 공간(owner)에 복사. clip이면 블록 하나로 묶어 뷰포트 경계로 XCLIP.
        /// VPEXP(배치→모형 도면)도 쓴다. 넘겨받은 db만 쓴다 (닫힌 도면 처리용).
        /// </summary>
        internal static List<ObjectId> CopyModel(Transaction tr, Database db, AcViewport vp, ObjectId owner, bool clip, bool skipFrozen, bool border)
        {
            var res = new List<ObjectId>();
            var m2p = VpCore.ModelToPaper(vp);
            var paperPoly = VpCore.PaperBoundary(tr, vp);
            var modelPoly = paperPoly.Select(p => p.TransformBy(m2p.Inverse())).ToList();
            var region = VpCore.ExtentsOf(modelPoly);

            var frozen = new HashSet<ObjectId>(skipFrozen ? vp.GetFrozenLayers().Cast<ObjectId>() : Enumerable.Empty<ObjectId>());
            var ids = new ObjectIdCollection();
            var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(db), OpenMode.ForRead);
            foreach (ObjectId id in ms)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is Entity e)) continue;
                if (frozen.Contains(e.LayerId)) continue;
                if (skipFrozen && ((LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForRead)).IsFrozen) continue;
                var ext = VpCore.Extents(e);
                if (ext == null || !VpCore.Overlaps(ext.Value, region)) continue;
                ids.Add(id);
            }

            var space = (BlockTableRecord)tr.GetObject(owner, OpenMode.ForWrite);
            if (ids.Count > 0)
            {
                if (clip)
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForWrite);
                    var name = VpMath.Unique("DAON_VP_" + vp.Handle, bt.Has);
                    var def = new BlockTableRecord { Name = name, Origin = Point3d.Origin };
                    var defId = bt.Add(def);
                    global::DaonCad.Core.AnnotationFont.Register(tr, def, true);
                    db.DeepCloneObjects(ids, defId, new IdMapping(), false);
                    var br = new BlockReference(Point3d.Origin, defId) { BlockTransform = m2p, Layer = "0" };
                    space.AppendEntity(br);
                    global::DaonCad.Core.AnnotationFont.Register(tr, br, true);
                    // XCLIP: 경계 점은 블록 정의 좌표(= 모형 좌표)
                    var pts = new Point2dCollection(modelPoly.Select(p => new Point2d(p.X, p.Y)).ToArray());
                    var sf = new SpatialFilter { Definition = new SpatialFilterDefinition(pts, Vector3d.ZAxis, 0, 0, 0, true) };
                    br.CreateExtensionDictionary();
                    var xd = (DBDictionary)tr.GetObject(br.ExtensionDictionary, OpenMode.ForWrite);
                    var fd = new DBDictionary();
                    xd.SetAt("ACAD_FILTER", fd);
                    global::DaonCad.Core.AnnotationFont.Register(tr, fd, true);
                    fd.SetAt("SPATIAL", sf);
                    global::DaonCad.Core.AnnotationFont.Register(tr, sf, true);
                    res.Add(br.ObjectId);
                }
                else res.AddRange(CloneTo(tr, ids.Cast<ObjectId>().ToArray(), owner, m2p));
            }
            if (border)
            {
                var pl = VpCore.ToPolyline(paperPoly);
                pl.SetDatabaseDefaults(db);
                pl.LayerId = vp.LayerId;
                space.AppendEntity(pl);
                global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                res.Add(pl.ObjectId);
            }
            return res;
        }

        // ── VPPAN 뷰포트 뷰 이동 ────────────────────────────────────────────

        [CommandMethod("DAONCAD", "VPPAN", CommandFlags.Modal)]
        public void PanView()
        {
            var vpId = ViewportCommands.EnterViewport();
            if (vpId.IsNull) return;
            Point3d a, b;
            var o = new PromptEntityOptions("\n뷰 이동 기준 선 선택 (시작점 = 지금 위치, 끝점 = 옮길 위치) [두 점(P)]: ") { AppendKeywordsToMessage = false };
            o.Keywords.Add("P");
            var r = Acad.Ed.GetEntity(o);
            if (r.Status == PromptStatus.Keyword)
            {
                var p1 = Acad.GetPoint("지금 위치 점");
                if (p1 == null) return;
                var p2 = Acad.GetPoint("옮길 위치 점", p1);
                if (p2 == null) return;
                a = p1.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                b = p2.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
            }
            else if (r.Status == PromptStatus.OK)
            {
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    if (!(tr.GetObject(r.ObjectId, OpenMode.ForRead) is Curve c)) { Acad.Write("\n선이나 폴리선을 고르세요."); return; }
                    a = c.StartPoint; b = c.EndPoint;
                }
            }
            else return;

            Acad.Ed.SwitchToPaperSpace();
            var ids = VpCore.PickViewports("뷰를 이동할 뷰포트들 선택");
            if (ids == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var vp = (AcViewport)tr.GetObject(id, OpenMode.ForWrite);
                    // 모형 이동량을 뷰 좌표로
                    var d = (b - a).TransformBy(Matrix3d.Rotation(vp.TwistAngle, vp.ViewDirection, Point3d.Origin) * Matrix3d.WorldToPlane(vp.ViewDirection));
                    vp.ViewCenter = new Point2d(vp.ViewCenter.X + d.X, vp.ViewCenter.Y + d.Y);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Ed.Regen();
            Acad.Write($"\n뷰포트 {ids.Count}개의 뷰를 {Acad.Fmt((b - a).Length, 3)}만큼 옮겼습니다.");
        }

        // ── VPSC 뷰포트 축척 변경 ──────────────────────────────────────────

        private static double _lastScale = 2;

        [CommandMethod("DAONCAD", "VPSC", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ScaleViewports()
        {
            if (!VpCore.RequirePaper()) return;
            if (!Acad.IsConsole && SettingsDialog.Show("VPSC", "뷰포트 축척 변경", "뷰포트와 함께 고른 배치 객체의 치수·선종류 처리를 정합니다.", SettingsStore.Load<VpScaleSettings>("VPSC"), new[] { new DialogAction("ok", "실행") }) == null) return;
            ObjectId[] ids;
            var implied = Acad.Ed.SelectImplied();
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else
            {
                while (true)
                {
                    var kw = LayerChangeCommands.SelectWithKeywords("축척 변경할 뷰포트 및 객체들 선택", new[] { ("S", "설정 변경(S)") }, null, out ids);
                    if (kw == "S")
                    {
                        SettingsDialog.Show("VPSC", "뷰포트 축척 변경", "뷰포트와 함께 고른 배치 객체의 치수·선종류 처리를 정합니다.",
                            SettingsStore.Load<VpScaleSettings>("VPSC"), new[] { new DialogAction("ok", "확인") });
                        continue;
                    }
                    break;
                }
            }
            if (ids == null) return;
            if (!ids.Any(i => i.ObjectClass.DxfName == "VIEWPORT")) { Acad.Write("\n고른 객체에 뷰포트가 없습니다."); return; }
            var basePt = Acad.GetPoint("기준점");
            if (basePt == null) return;
            var f = AskFactor(basePt.Value);
            if (f == null) return;
            _lastScale = f.Value;

            var s = SettingsStore.Load<VpScaleSettings>("VPSC");
            var b = basePt.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
            var m = Matrix3d.Scaling(f.Value, b);
            int vps = 0, others = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    if (e is AcViewport vp)
                    {
                        if (vp.Number == 1) continue;
                        double sc = vp.CustomScale;
                        bool locked = vp.Locked;
                        vp.Locked = false;
                        vp.TransformBy(m);
                        vp.CustomScale = sc * f.Value;
                        vp.Locked = locked;
                        vps++;
                        continue;
                    }
                    e.TransformBy(m);
                    if (s.KeepRatio)
                    {
                        e.LinetypeScale *= f.Value;
                        if (e is Dimension dim)
                        {
                            dim.Dimscale = (dim.Dimscale == 0 ? 1 : dim.Dimscale) * f.Value;
                            if (s.KeepDimValue) dim.Dimlfac /= f.Value;
                        }
                    }
                    else if (e is Dimension dim && s.KeepDimValue) dim.Dimlfac /= f.Value;
                    others++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Ed.Regen();
            Acad.Write($"\n뷰포트 {vps}개와 객체 {others}개를 {Acad.Fmt(f.Value, 4)}배로 바꿨습니다. (뷰포트 안 축척도 함께)");
        }

        private static double? AskFactor(Point3d basePt)
        {
            var o = new PromptDoubleOptions($"\n축척 비율 [참조(R)] <{Acad.Fmt(_lastScale, 4)}>: ")
            {
                AllowNegative = false, AllowZero = false, AllowNone = true, AppendKeywordsToMessage = false,
            };
            o.Keywords.Add("R");
            var r = Acad.Ed.GetDouble(o);
            if (r.Status == PromptStatus.None) return _lastScale;
            if (r.Status == PromptStatus.OK) return r.Value;
            if (r.Status != PromptStatus.Keyword) return null;
            var refLen = Length("참조 길이 입력 또는 첫 번째 점");
            if (refLen == null || refLen <= 0) return null;
            var newLen = Length("새 길이 입력 또는 첫 번째 점");
            if (newLen == null || newLen <= 0) return null;
            return newLen / refLen;
        }

        private static double? Length(string msg)
        {
            var o = new PromptDistanceOptions("\n" + msg + ": ") { AllowNegative = false, AllowZero = false };
            var r = Acad.Ed.GetDistance(o);
            return r.Status == PromptStatus.OK ? r.Value : (double?)null;
        }


        [CommandMethod("DAONCAD", "VPXY", CommandFlags.Modal)]
        public void CornerCoordinates()
        {
            if (!VpCore.RequirePaper()) return;
            if (!Acad.IsConsole && SettingsDialog.Show("VPXY", "뷰포트 모서리 좌표 표기", "뷰포트 네 모서리에 그 위치의 모형 좌표를 배치 문자로 씁니다.", SettingsStore.Load<VpCoordSettings>("VPXY"), new[] { new DialogAction("ok", "실행") }) == null) return;
            List<ObjectId> ids;
            while (true)
            {
                var kw = LayerChangeCommands.SelectWithKeywords("모서리 좌표를 쓸 뷰포트 선택", new[] { ("S", "설정 변경(S)") }, VpCore.ViewportFilter(), out var picked);
                if (kw == "S")
                {
                    SettingsDialog.Show("VPXY", "뷰포트 모서리 좌표 표기", "뷰포트 네 모서리에 그 위치의 모형 좌표를 배치 문자로 씁니다.",
                        SettingsStore.Load<VpCoordSettings>("VPXY"), new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (picked == null) return;
                ids = picked.ToList();
                break;
            }
            var s = SettingsStore.Load<VpCoordSettings>("VPXY");
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var layer = string.IsNullOrWhiteSpace(s.Layer) ? null : s.Layer.Trim();
                if (layer != null) LayerDb.Ensure(tr, Acad.Db, layer, 7);
                foreach (var id in ids)
                {
                    var vp = (AcViewport)tr.GetObject(id, OpenMode.ForRead);
                    if (vp.Number == 1) continue;
                    var space = (BlockTableRecord)tr.GetObject(vp.OwnerId, OpenMode.ForWrite);
                    var p2m = VpCore.PaperToModel(vp);
                    var ext = VpCore.ExtentsOf(VpCore.PaperBoundary(tr, vp));
                    double h = s.Height, gap = h * 0.6;
                    var corners = new[]
                    {
                        (new Point3d(ext.MinPoint.X, ext.MinPoint.Y, 0), TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom, 1, 1),
                        (new Point3d(ext.MaxPoint.X, ext.MinPoint.Y, 0), TextHorizontalMode.TextRight, TextVerticalMode.TextBottom, -1, 1),
                        (new Point3d(ext.MaxPoint.X, ext.MaxPoint.Y, 0), TextHorizontalMode.TextRight, TextVerticalMode.TextTop, -1, -1),
                        (new Point3d(ext.MinPoint.X, ext.MaxPoint.Y, 0), TextHorizontalMode.TextLeft, TextVerticalMode.TextTop, 1, -1),
                    };
                    foreach (var (p, hm, vm, sx, sy) in corners)
                    {
                        var m = p.TransformBy(p2m);
                        var t = new DBText
                        {
                            TextString = VpMath.CoordText(m.X, m.Y, s.Decimals, s.Survey),
                            Height = h, HorizontalMode = hm, VerticalMode = vm,
                        };
                        t.SetDatabaseDefaults(Acad.Db);
                        t.AlignmentPoint = new Point3d(p.X + sx * gap, p.Y + sy * gap, 0);
                        t.Position = t.AlignmentPoint;
                        if (layer != null) t.Layer = layer;
                        space.AppendEntity(t);
                        global::DaonCad.Core.AnnotationFont.Register(tr, t, true);
                        t.AdjustAlignment(Acad.Db);
                        if (s.Mark)
                        {
                            foreach (var (dx, dy) in new[] { (h, 0.0), (0.0, h) })
                            {
                                var l = new Line(new Point3d(p.X - dx, p.Y - dy, 0), new Point3d(p.X + dx, p.Y + dy, 0));
                                l.SetDatabaseDefaults(Acad.Db);
                                if (layer != null) l.Layer = layer;
                                space.AppendEntity(l);
                                global::DaonCad.Core.AnnotationFont.Register(tr, l, true);
                            }
                        }
                    }
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n뷰포트 {n}개 모서리에 모형 좌표를 썼습니다.");
        }
    }
}

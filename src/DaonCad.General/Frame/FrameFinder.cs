using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Core;
using DaonCad.General.Vp;
using DaonCad.General.Xl;

namespace DaonCad.General.Fr
{
    /// <summary>도면에서 찾은 도곽 하나</summary>
    internal sealed class FrameHit
    {
        public FrameDef Def;
        public ObjectId Id;              // 도곽 블록 또는 기준 문자
        public ObjectId Space;
        public string SpaceName = "";
        public Matrix3d M;               // 도곽 기준 좌표 → 도면(WCS)
        public Point3d Insert;
        public double Scale = 1;         // 블록 X 축척 또는 문자 높이 / 기준 높이
        public Point3d[] Corners;        // 영역 네 모서리 (LB, RB, RT, LT, WCS)
        public Extents3d Box;

        public Point3d ToWorld(double x, double y) => new Point3d(x, y, 0).TransformBy(M);
        public Point3d ToLocal(Point3d p) => p.TransformBy(M.Inverse());
    }

    /// <summary>도면 안 문자 하나 (영역 검색용)</summary>
    internal sealed class FrameText
    {
        public ObjectId Id;
        public Point3d Center;
        public double Height;
        public string Text = "";
        public bool IsAttribute;
        public string Tag = "";
        public ObjectId Owner;
    }

    /// <summary>등록 도곽 찾기·항목 읽기/쓰기 (닫힌 도면에도 씀 — 넘겨받은 db만 사용)</summary>
    internal static class FrameFinder
    {
        public static string EffectiveName(Transaction tr, BlockReference br)
        {
            var id = br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord;
            return ((BlockTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name;
        }

        public static string TextOf(Entity e) => e is DBText d ? d.TextString : e is MText m ? m.Text : null;

        /// <summary>문자 기준 변환: 삽입점·각도·(높이/기준 높이) 축척</summary>
        public static Matrix3d TextMatrix(Entity e, double refHeight)
        {
            Point3d p; double rot, h;
            if (e is DBText d) { p = d.Position; rot = d.Rotation; h = d.Height; }
            else { var m = (MText)e; p = m.Location; rot = m.Rotation; h = m.TextHeight; }
            return Matrix3d.Displacement(p - Point3d.Origin) * Matrix3d.Rotation(rot, Vector3d.ZAxis, Point3d.Origin)
                   * Matrix3d.Scaling(h / Math.Max(1e-12, refHeight), Point3d.Origin);
        }

        /// <summary>이 객체가 등록 도곽(defs 중 하나)이면 그 도곽</summary>
        public static FrameHit Match(Transaction tr, Entity e, IEnumerable<FrameDef> defs)
        {
            foreach (var d in defs)
            {
                if (!d.Enabled) continue;
                if (d.Kind == "B" && e is BlockReference br && string.Equals(EffectiveName(tr, br), d.Name, StringComparison.OrdinalIgnoreCase))
                    return Hit(tr, d, br, br.BlockTransform, br.Position, Math.Abs(br.ScaleFactors.X));
                if (d.Kind == "T" && (e is DBText || e is MText) && string.Equals(TextOf(e)?.Trim(), d.Name, StringComparison.Ordinal))
                {
                    var m = TextMatrix(e, d.RefHeight);
                    double h = e is DBText t ? t.Height : ((MText)e).TextHeight;
                    return Hit(tr, d, e, m, e is DBText t2 ? t2.Position : ((MText)e).Location, h / Math.Max(1e-12, d.RefHeight));
                }
            }
            return null;
        }

        private static FrameHit Hit(Transaction tr, FrameDef d, Entity e, Matrix3d m, Point3d ins, double scale)
        {
            var h = new FrameHit { Def = d, Id = e.ObjectId, Space = e.OwnerId, M = m, Insert = ins, Scale = scale };
            if (d.HasArea)
                h.Corners = new[] { h.ToWorld(Math.Min(d.X1, d.X2), Math.Min(d.Y1, d.Y2)), h.ToWorld(Math.Max(d.X1, d.X2), Math.Min(d.Y1, d.Y2)),
                                    h.ToWorld(Math.Max(d.X1, d.X2), Math.Max(d.Y1, d.Y2)), h.ToWorld(Math.Min(d.X1, d.X2), Math.Max(d.Y1, d.Y2)) };
            else
            {
                Extents3d x;
                try { x = e.GeometricExtents; } catch (System.Exception) { x = new Extents3d(ins, ins); }
                h.Corners = new[] { x.MinPoint, new Point3d(x.MaxPoint.X, x.MinPoint.Y, 0), x.MaxPoint, new Point3d(x.MinPoint.X, x.MaxPoint.Y, 0) };
            }
            h.Box = VpCore.ExtentsOf(h.Corners);
            return h;
        }

        /// <summary>공간들에서 등록 도곽 모두 찾기 (정렬 전)</summary>
        public static List<FrameHit> Find(Transaction tr, Database db, IList<FrameDef> defs, XlSpace space, string layoutName)
        {
            var res = new List<FrameHit>();
            foreach (var (name, btrId) in Spaces(tr, db, space, layoutName))
                foreach (ObjectId id in (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead))
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is Entity e)) continue;
                    var h = Match(tr, e, defs);
                    if (h == null) continue;
                    h.SpaceName = name;
                    res.Add(h);
                }
            return res;
        }

        public static List<FrameHit> Sort(List<FrameHit> hits, VpSortOrder order, FrameBasis basis, double tol)
        {
            var keys = hits.Select(h => FrameMath.Basis(h.Corners.Select(c => (c.X, c.Y)).ToArray(), (h.Insert.X, h.Insert.Y), basis)).ToList();
            // 공간마다 따로 정렬 (모형 먼저, 배치는 탭 순서)
            var res = new List<FrameHit>();
            foreach (var g in hits.Select((h, i) => (h, i)).GroupBy(x => x.h.Space))
            {
                var list = g.ToList();
                var idx = VpMath.Sort(list.Select(x => keys[x.i]).ToList(), order, tol);
                res.AddRange(idx.Select(i => list[i].h));
            }
            return res;
        }

        public static List<(string name, ObjectId btr)> Spaces(Transaction tr, Database db, XlSpace mode, string layoutName)
        {
            var res = new List<(string, ObjectId)>();
            var dict = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
            var los = new List<Layout>();
            foreach (DBDictionaryEntry de in dict) los.Add((Layout)tr.GetObject(de.Value, OpenMode.ForRead));
            foreach (var lo in los.OrderBy(l => l.TabOrder))
            {
                bool take = mode == XlSpace.All
                    || mode == XlSpace.Model && lo.ModelType
                    || mode == XlSpace.Layouts && !lo.ModelType
                    || mode == XlSpace.Named && string.Equals(lo.LayoutName, layoutName?.Trim(), StringComparison.OrdinalIgnoreCase)
                    || mode == XlSpace.Current && (db.TileMode ? lo.ModelType : !lo.ModelType && lo.TabSelected);
                if (take) res.Add((lo.ModelType ? "Model" : lo.LayoutName, lo.BlockTableRecordId));
            }
            if (mode == XlSpace.Current && res.Count == 0) res.Add(("Model", SymbolUtilityServices.GetBlockModelSpaceId(db)));
            return res;
        }

        /// <summary>공간 안 문자 모두 (속성 블록의 속성 포함)</summary>
        public static List<FrameText> Texts(Transaction tr, ObjectId space)
        {
            var res = new List<FrameText>();
            foreach (ObjectId id in (BlockTableRecord)tr.GetObject(space, OpenMode.ForRead))
            {
                var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (e is DBText || e is MText) res.Add(new FrameText { Id = id, Center = Center(e), Height = e is DBText d ? d.Height : ((MText)e).TextHeight, Text = TextOf(e) });
                else if (e is BlockReference br)
                    foreach (ObjectId aid in br.AttributeCollection)
                        if (tr.GetObject(aid, OpenMode.ForRead) is AttributeReference ar && !ar.Invisible)
                            res.Add(new FrameText { Id = aid, Center = Center(ar), Height = ar.Height, Text = ar.TextString, IsAttribute = true, Tag = ar.Tag, Owner = id });
            }
            return res;
        }

        public static Point3d Center(Entity e)
        {
            try
            {
                var x = e.GeometricExtents;
                return new Point3d((x.MinPoint.X + x.MaxPoint.X) / 2, (x.MinPoint.Y + x.MaxPoint.Y) / 2, 0);
            }
            catch (System.Exception)
            {
                return e is DBText d ? d.Position : e is MText m ? m.Location : Point3d.Origin;
            }
        }

        /// <summary>항목 영역 안 문자 (W는 일반 문자만, B는 속성 중 태그가 맞는 것)</summary>
        public static List<FrameText> InArea(FrameHit h, FrameItem it, List<FrameText> texts) =>
            texts.Where(t => it.Kind == "B" ? t.IsAttribute && string.Equals(t.Tag, it.Tag, StringComparison.OrdinalIgnoreCase) && t.Owner != h.Id
                                            : !t.IsAttribute)
                 .Where(t => { var p = h.ToLocal(t.Center); return it.Inside(p.X, p.Y); }).ToList();

        /// <summary>항목 값 읽기 (머리말·꼬리말 붙이기 전)</summary>
        public static string Read(Transaction tr, FrameHit h, FrameItem it, List<FrameText> texts)
        {
            if (it.Kind == "A")
            {
                if (!(tr.GetObject(h.Id, OpenMode.ForRead) is BlockReference br)) return "";
                foreach (ObjectId aid in br.AttributeCollection)
                {
                    var ar = (AttributeReference)tr.GetObject(aid, OpenMode.ForRead);
                    if (string.Equals(ar.Tag, it.Tag, StringComparison.OrdinalIgnoreCase)) return ar.TextString;
                }
                return "";
            }
            var inside = InArea(h, it, texts);
            return FrameMath.Join(inside.Select(t => { var p = h.ToLocal(t.Center); return (p.X, p.Y, t.Height, t.Text); }), it.TopDown, it.Joiner, false);
        }

        /// <summary>
        /// 항목 값 쓰기. A = 도곽 속성, B = 영역 안 속성. W = 영역 안 문자: 하나면 그 문자, 여러 개고 값이 여러 줄이면 줄마다,
        /// 없으면 newText(위치·높이를 정해 만들어 줌)가 있을 때 새로 쓴다. 바뀌었으면 true.
        /// </summary>
        public static bool Write(Transaction tr, FrameHit h, FrameItem it, List<FrameText> texts, string value, Func<Point3d, DBText> newText = null)
        {
            if (it.Kind == "A")
            {
                if (!(tr.GetObject(h.Id, OpenMode.ForRead) is BlockReference br)) return false;
                foreach (ObjectId aid in br.AttributeCollection)
                {
                    var ar = (AttributeReference)tr.GetObject(aid, OpenMode.ForRead);
                    if (!string.Equals(ar.Tag, it.Tag, StringComparison.OrdinalIgnoreCase) || ar.TextString == value) continue;
                    ar.UpgradeOpen(); ar.TextString = value; ar.AdjustAlignment(br.Database);
                    return true;
                }
                return false;
            }
            var inside = InArea(h, it, texts);
            if (inside.Count == 0)
            {
                if (newText == null || string.IsNullOrEmpty(value) || it.Kind == "B") return false;
                var c = h.ToWorld((it.X1 + it.X2) / 2, (it.Y1 + it.Y2) / 2);
                var t = newText(c);
                t.TextString = value.Replace("\n", " ");
                var space = (BlockTableRecord)tr.GetObject(h.Space, OpenMode.ForWrite);
                space.AppendEntity(t);
                global::DaonCad.Core.AnnotationFont.Register(tr, t, true);
                t.AdjustAlignment(space.Database);
                return true;
            }
            var lines = value.Replace("\r", "").Split('\n');
            var ordered = inside.Select(t => (t, p: h.ToLocal(t.Center))).ToList();
            double tol = inside.Average(t => t.Height) * 0.5;
            var order = XlText.Sort(ordered.Select(o => (o.p.X, o.p.Y, o.t.Text)).ToList(), it.TopDown ? XlTextOrder.RowsTop : XlTextOrder.LeftRight, tol);
            bool changed = false;
            for (int k = 0; k < order.Count; k++)
            {
                var ft = ordered[order[k]].t;
                string v = lines.Length == order.Count ? lines[k] : k == 0 ? (lines.Length == 1 ? value : string.Join(" ", lines)) : "";
                if (ft.Text == v) continue;
                var e = (Entity)tr.GetObject(ft.Id, OpenMode.ForWrite);
                switch (e)
                {
                    case AttributeReference ar: ar.TextString = v; ar.AdjustAlignment(e.Database); break;
                    case DBText d: d.TextString = v; d.AdjustAlignment(e.Database); break;
                    case MText m: m.Contents = v.Replace("\n", "\\P"); break;
                }
                changed = true;
            }
            return changed;
        }

        /// <summary>도곽 영역에 걸치는(또는 안에 있는) 객체들. inside면 완전히 안에 든 것만.</summary>
        public static List<ObjectId> InFrame(Transaction tr, FrameHit h, bool inside, ObjectId? except = null)
        {
            var res = new List<ObjectId>();
            var inv = h.M.Inverse();
            var d = h.Def;
            double x1, y1, x2, y2;
            if (d.HasArea) { x1 = Math.Min(d.X1, d.X2); y1 = Math.Min(d.Y1, d.Y2); x2 = Math.Max(d.X1, d.X2); y2 = Math.Max(d.Y1, d.Y2); }
            else
            {
                var b = h.Box; var lo = b.MinPoint.TransformBy(inv); var hi = b.MaxPoint.TransformBy(inv);
                x1 = Math.Min(lo.X, hi.X); y1 = Math.Min(lo.Y, hi.Y); x2 = Math.Max(lo.X, hi.X); y2 = Math.Max(lo.Y, hi.Y);
            }
            foreach (ObjectId id in (BlockTableRecord)tr.GetObject(h.Space, OpenMode.ForRead))
            {
                if (except.HasValue && id == except.Value) continue;
                if (!(tr.GetObject(id, OpenMode.ForRead) is Entity e) || e is Viewport vp && vp.Number == 1) continue;
                Extents3d x;
                try { x = e.GeometricExtents; } catch (System.Exception) { continue; }
                // 도곽 기준 좌표로 바꾼 범위
                var pts = new[] { x.MinPoint, x.MaxPoint, new Point3d(x.MinPoint.X, x.MaxPoint.Y, 0), new Point3d(x.MaxPoint.X, x.MinPoint.Y, 0) }.Select(p => p.TransformBy(inv)).ToList();
                double a1 = pts.Min(p => p.X), b1 = pts.Min(p => p.Y), a2 = pts.Max(p => p.X), b2 = pts.Max(p => p.Y);
                bool hit = inside ? a1 >= x1 - 1e-6 && a2 <= x2 + 1e-6 && b1 >= y1 - 1e-6 && b2 <= y2 + 1e-6
                                  : a1 <= x2 && a2 >= x1 && b1 <= y2 && b2 >= y1;
                if (hit) res.Add(id);
            }
            return res;
        }
    }

    /// <summary>도곽 등록 대화 (명령행). 모든 도곽 명령의 [등록(R)]이 부른다.</summary>
    internal static class FrameRegistry
    {
        /// <summary>등록 관리: [추가(A)/목록(L)/항목 추가(I)/켜기·끄기(T)/지우기(D)]</summary>
        public static void Manage()
        {
            while (true)
            {
                var defs = FrameStore.Load();
                var k = Acad.AskKeyword($"도곽 등록 (등록 {defs.Count}개) [추가(A)/목록(L)/항목 추가(I)/사용 켜기·끄기(T)/지우기(D)/끝(X)] <{(defs.Count == 0 ? "추가" : "끝")}>: ",
                    new[] { "A", "L", "I", "T", "D", "X" }, defs.Count == 0 ? "A" : "X");
                if (k == null || k == "X") return;
                if (k == "A") { Add(defs); continue; }
                if (k == "L") { List(defs); continue; }
                if (defs.Count == 0) { Acad.Write("\n등록된 도곽이 없습니다."); continue; }
                int i = defs.Count == 1 ? 0 : ListPicker.ChooseOne("도곽", defs.Select(d => d.Label).ToList(), defs.Select(d => $"항목 {d.Items.Count}개").ToList());
                if (i < 0) continue;
                if (k == "D") { defs.RemoveAt(i); FrameStore.Save(defs); Acad.Write("\n지웠습니다."); }
                else if (k == "T") { defs[i].Enabled = !defs[i].Enabled; FrameStore.Save(defs); Acad.Write(defs[i].Enabled ? "\n사용합니다." : "\n이 도곽은 찾지 않습니다."); }
                else
                {
                    var pick = Acad.Ed.GetEntity("\n이 도곽이 있는 곳의 도곽(또는 기준 문자) 선택: ");
                    if (pick.Status != PromptStatus.OK) continue;
                    FrameHit h;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                        h = FrameFinder.Match(tr, (Entity)tr.GetObject(pick.ObjectId, OpenMode.ForRead), new[] { defs[i] });
                    if (h == null) { Acad.Write("\n이 도곽이 아닙니다."); continue; }
                    AddItems(defs[i], h);
                    FrameStore.Save(defs);
                }
            }
        }

        public static void List(List<FrameDef> defs)
        {
            if (defs.Count == 0) { Acad.Write("\n등록된 도곽이 없습니다."); return; }
            foreach (var d in defs)
            {
                Acad.Write($"\n[{d.Label}] 영역 {(d.HasArea ? "지정" : "블록 크기")}{(d.HasOrigin ? ", 원점 지정" : "")}");
                foreach (var it in d.Items)
                    Acad.Write($"\n   {it.Title}: " + (it.Kind == "A" ? $"도곽 속성 {it.Tag}" : it.Kind == "B" ? $"영역 속성 블록 {it.Tag}" : "위치 문자"));
            }
        }

        /// <summary>도곽 하나 등록 (블록·외부참조 또는 특정 문자) → 영역 → 항목</summary>
        public static FrameDef Add(List<FrameDef> defs, bool askArea = true)
        {
            var r = Acad.Ed.GetEntity("\n등록할 도곽 블록(외부참조) 또는 도곽마다 하나씩 있는 특정 문자 선택: ");
            if (r.Status != PromptStatus.OK) return null;
            var d = new FrameDef();
            Matrix3d m;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var e = (Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                if (e is BlockReference br) { d.Kind = "B"; d.Name = FrameFinder.EffectiveName(tr, br); m = br.BlockTransform; }
                else if (e is DBText || e is MText)
                {
                    d.Kind = "T"; d.Name = FrameFinder.TextOf(e).Trim();
                    d.RefHeight = e is DBText t ? t.Height : ((MText)e).TextHeight;
                    m = FrameFinder.TextMatrix(e, d.RefHeight);
                }
                else { Acad.Write("\n블록이나 문자를 고르세요."); return null; }
            }
            var old = defs.FindIndex(x => x.Kind == d.Kind && string.Equals(x.Name, d.Name, StringComparison.OrdinalIgnoreCase));
            if (old >= 0) { Acad.Write($"\n'{d.Name}'은(는) 이미 등록되어 있어 다시 등록합니다."); defs.RemoveAt(old); }
            if (askArea || d.Kind == "T")
            {
                var a = Acad.Ed.GetPoint(new PromptPointOptions($"\n도곽 바깥 영역 한쪽 모서리 {(d.Kind == "B" ? "(엔터: 블록 크기 그대로)" : "")}: ") { AllowNone = d.Kind == "B" });
                if (a.Status == PromptStatus.OK)
                {
                    var b = Acad.Ed.GetCorner("\n반대쪽 모서리: ", a.Value);
                    if (b.Status != PromptStatus.OK) return null;
                    var (x1, y1) = Local(a.Value, m); var (x2, y2) = Local(b.Value, m);
                    d.X1 = Math.Min(x1, x2); d.Y1 = Math.Min(y1, y2); d.X2 = Math.Max(x1, x2); d.Y2 = Math.Max(y1, y2);
                    d.HasArea = true;
                }
                else if (a.Status != PromptStatus.None) return null;
            }
            defs.Add(d);
            var hit = new FrameHit { Def = d, M = m, Id = r.ObjectId };
            AddItems(d, hit);
            FrameStore.Save(defs);
            Acad.Write($"\n도곽 '{d.Name}'을(를) 등록했습니다 (항목 {d.Items.Count}개).");
            return d;
        }

        private static (double x, double y) Local(Point3d ucsPoint, Matrix3d m)
        {
            var p = ucsPoint.TransformBy(Acad.Ed.CurrentUserCoordinateSystem).TransformBy(m.Inverse());
            return (p.X, p.Y);
        }

        /// <summary>항목 추가: 위치 문자(W) / 도곽 속성(A) / 영역 속성 블록(B) / 원점(O)</summary>
        public static void AddItems(FrameDef d, FrameHit h)
        {
            List<string> tags = new List<string>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                if (tr.GetObject(h.Id, OpenMode.ForRead) is BlockReference br)
                    tags = br.AttributeCollection.Cast<ObjectId>().Select(a => ((AttributeReference)tr.GetObject(a, OpenMode.ForRead)).Tag).ToList();
            while (true)
            {
                var k = Acad.AskKeyword("항목 추가 [위치 문자(W)/도곽 속성(A)/영역 속성 블록(B)/원점(O)/끝(X)] <끝>: ", new[] { "W", "A", "B", "O", "X" }, "X");
                if (k == null || k == "X") return;
                if (k == "O")
                {
                    var p = Acad.GetPoint("도곽을 옮기거나 나눌 때 원점(0,0)이 될 점");
                    if (p == null) continue;
                    var (ox, oy) = Local(p.Value, h.M);
                    d.OX = ox; d.OY = oy; d.HasOrigin = true;
                    continue;
                }
                var it = new FrameItem { Kind = k };
                if (k == "A")
                {
                    if (tags.Count == 0) { Acad.Write("\n속성이 없는 도곽입니다."); continue; }
                    var i = ListPicker.ChooseOne("도곽 속성 태그", tags);
                    if (i < 0) continue;
                    it.Tag = tags[i];
                }
                else
                {
                    if (k == "B")
                    {
                        var br = Acad.Ed.GetEntity("\n도곽 안 속성 블록 선택: ");
                        if (br.Status != PromptStatus.OK) continue;
                        List<string> bt;
                        using (var tr = Acad.Db.TransactionManager.StartTransaction())
                            bt = tr.GetObject(br.ObjectId, OpenMode.ForRead) is BlockReference b2
                                ? b2.AttributeCollection.Cast<ObjectId>().Select(a => ((AttributeReference)tr.GetObject(a, OpenMode.ForRead)).Tag).ToList()
                                : new List<string>();
                        if (bt.Count == 0) { Acad.Write("\n속성 블록이 아닙니다."); continue; }
                        var j = ListPicker.ChooseOne("속성 태그", bt);
                        if (j < 0) continue;
                        it.Tag = bt[j];
                    }
                    var a = Acad.GetPoint("영역 한쪽 모서리");
                    if (a == null) continue;
                    var c = Acad.Ed.GetCorner("\n반대쪽 모서리: ", a.Value);
                    if (c.Status != PromptStatus.OK) continue;
                    var (x1, y1) = Local(a.Value, h.M); var (x2, y2) = Local(c.Value, h.M);
                    it.X1 = Math.Min(x1, x2); it.Y1 = Math.Min(y1, y2); it.X2 = Math.Max(x1, x2); it.Y2 = Math.Max(y1, y2);
                }
                var def = k == "A" ? it.Tag : $"항목{d.Items.Count + 1}";
                var title = Acad.GetString($"항목 제목 (예: 도면번호, 도면명, 축척) <{def}>: ", true)?.Trim();
                it.Title = string.IsNullOrEmpty(title) ? def : title;
                d.Items.Add(it);
            }
        }

        /// <summary>등록이 없으면 바로 등록으로 안내</summary>
        public static List<FrameDef> LoadOrRegister()
        {
            var defs = FrameStore.Load();
            if (defs.Count > 0) return defs;
            Acad.Write("\n등록된 도곽이 없습니다. 먼저 도곽을 등록합니다.");
            Add(defs);
            return FrameStore.Load();
        }
    }
}

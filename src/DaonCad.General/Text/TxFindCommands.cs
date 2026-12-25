using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Co;

[assembly: CommandClass(typeof(DaonCad.General.Tx.TxFindCommands))]

namespace DaonCad.General.Tx
{
    public enum FindMode { [Label("찾기")] Find, [Label("바꾸기")] Replace }

    public enum FoundDo { [Label("처리 없음")] None, [Label("찾은 문자 원으로 표시")] Circle, [Label("찾은 문자 삭제")] Delete }

    public sealed class TxFindSettings : TxTargets
    {
        [Setting("동작", "찾기·바꾸기", Radio = true)] public FindMode Mode { get; set; } = FindMode.Find;
        [Setting("찾을 내용", "찾기·바꾸기")] public string Find { get; set; } = "";
        [Setting("바꿀 내용", "찾기·바꾸기")] public string Replace { get; set; } = "";
        [Setting("찾기·바꾸기 목록 파일 (한 줄 = 찾을,바꿀)", "찾기·바꾸기", Tip = "TXT·CSV. 쉼표 대신 탭도 됩니다.")] public string PairFile { get; set; } = "";
        [Setting("검색 위치", "찾기·바꾸기")] public FindScope Scope { get; set; } = FindScope.All;
        [Setting("전체 내용이 같은 것만", "조건")] public bool Whole { get; set; }
        [Setting("대소문자 구분", "조건")] public bool MatchCase { get; set; }
        [Setting("쉼표로 여러 내용 찾기", "조건")] public bool Multi { get; set; }
        [Setting("와일드카드 (* 아무 글자, # 숫자)", "조건")] public bool Wildcard { get; set; }
        [Setting("띄어쓰기 무시", "조건")] public bool IgnoreSpace { get; set; }
        [Setting("찾은 뒤", "찾은 문자", Column = 1)] public FoundDo After { get; set; } = FoundDo.None;
        [Setting("표시 레이어", "찾은 문자", Column = 1, Pick = PickKind.Layer)] public string MarkLayer { get; set; } = "DC-찾기표시";
        [Setting("표시 원 지름 (문자 높이 ×)", "찾은 문자", Column = 1)] public double MarkScale { get; set; } = 3;
        [Setting("찾은 문자 선택 (현재 공간)", "찾은 문자", Column = 1)] public bool SelectFound { get; set; } = true;
        [Setting("첫 문자 확대", "찾은 문자", Column = 1)] public bool Zoom { get; set; }
        [Setting("여러 도면", "찾은 문자", Column = 1)] public bool MultiDrawing { get; set; }
    }

    public sealed class TxMarkSettings : TxTargets
    {
        [Setting("찾을 내용", "찾기")] public string Find { get; set; } = "";
        [Setting("쉼표로 여러 내용", "찾기")] public bool Multi { get; set; }
        [Setting("내용별로 연결선 따로", "찾기")] public bool Separate { get; set; } = true;
        [Setting("전체 내용이 같은 것만", "찾기")] public bool Whole { get; set; } = true;
        [Setting("대소문자 구분", "찾기")] public bool MatchCase { get; set; }
        [Setting("띄어쓰기 무시", "찾기")] public bool IgnoreSpace { get; set; }
        [Setting("와일드카드 (* #)", "찾기")] public bool Wildcard { get; set; }
        [Setting("이 레이어만 (쉼표, * 가능)", "찾기", Pick = PickKind.Layer)] public string Layers { get; set; } = "";
        [Setting("선택한 객체 중에서 (아니면 현재 공간 전체)", "찾기")] public bool FromSelection { get; set; }
        [Setting("연결선 레이어", "연결선")] public string LineLayer { get; set; } = "DC-찾기선";
        [Setting("연결선 색 (ACI)", "연결선")] public int Color { get; set; } = 1;
        [Setting("문자 가운데에 연결 (아니면 삽입점)", "연결선")] public bool ToCenter { get; set; } = true;
        [Setting("내용·개수 쓰기", "연결선")] public bool Label { get; set; } = true;
        [Setting("쓰는 문자 높이", "연결선", Pick = PickKind.TextHeight)] public double Height { get; set; } = 2.5;
    }

    public sealed class TxDupSettings : TxTargets
    {
        [Setting("대소문자 구분", "검사")] public bool MatchCase { get; set; }
        [Setting("띄어쓰기 무시", "검사")] public bool IgnoreSpace { get; set; } = true;
        [Setting("이 레이어만 (쉼표, * 가능)", "검사", Pick = PickKind.Layer)] public string Layers { get; set; } = "";
        [Setting("이 내용 포함만 (쉼표)", "검사")] public string Contains { get; set; } = "";
        [Setting("속성 값은 블록마다 하나로 이어서", "검사")] public bool JoinAttrs { get; set; }
        [Setting("1개뿐인 내용도 보이기", "검사")] public bool Singles { get; set; }
        [Setting("선택한 객체 중에서 (아니면 현재 공간 전체)", "검사")] public bool FromSelection { get; set; }
        [Setting("연결선 레이어", "연결선")] public string LineLayer { get; set; } = "DC-찾기선";
        [Setting("연결선 색 (ACI)", "연결선")] public int Color { get; set; } = 3;
        [Setting("문자 가운데에 연결 (아니면 삽입점)", "연결선")] public bool ToCenter { get; set; } = true;
        [Setting("쓰는 문자 높이", "연결선", Pick = PickKind.TextHeight)] public double Height { get; set; } = 2.5;
    }

    public enum MaxMode
    {
        [Label("최소 값")] Min, [Label("최대 값")] Max, [Label("평균 값")] Avg, [Label("최소·최대·평균 모두")] All,
        [Label("최소 ~ 최대 사이")] Range, [Label("지정 값 이상·이하")] Threshold,
    }

    public sealed class TxMaxSettings
    {
        [Setting("찾을 값", "찾기", Radio = true)] public MaxMode Mode { get; set; } = MaxMode.All;
        [Setting("사이: 최소", "범위")] public double Lo { get; set; }
        [Setting("최소 조건 (>= 또는 >)", "범위")] public string LoOp { get; set; } = ">=";
        [Setting("사이: 최대", "범위")] public double Hi { get; set; } = 100;
        [Setting("최대 조건 (<= 또는 <)", "범위")] public string HiOp { get; set; } = "<=";
        [Setting("지정 값", "범위")] public double Value { get; set; }
        [Setting("지정 값 조건 (>= > <= <)", "범위")] public string Op { get; set; } = ">=";
        [Setting("찾은 문자 확대 (최소·최대)", "찾은 뒤", Column = 1)] public bool Zoom { get; set; }
        [Setting("찾은 문자 색 바꾸기", "찾은 뒤", Column = 1)] public bool Recolor { get; set; }
        [Setting("바꿀 색 (ACI)", "찾은 뒤", Column = 1)] public int Color { get; set; } = 1;
        [Setting("평균 소수 자리", "찾은 뒤", Column = 1)] public int Decimals { get; set; } = 2;
        [Setting("결과를 도면에 쓰기", "찾은 뒤", Column = 1)] public bool Write { get; set; }
        [Setting("최소·최대·평균 구분 글자", "찾은 뒤", Column = 1)] public string Sep { get; set; } = " / ";
    }

    /// <summary>문자 II › 찾기/바꾸기: 찾기·바꾸기(TXFIND), 같은 내용 선으로 표시(TXMARK), 같은 내용 개수(TXDUP), 최소·최대·평균(TXMAX)</summary>
    public sealed class TxFindCommands
    {
        // ── TXFIND ─────────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXFIND", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void FindReplace()
        {
            var implied = Acad.Ed.SelectImplied();
            if (SettingsDialog.Show("TXFIND", "문자 찾기·바꾸기",
                    "도면(모형·배치·블록 안·속성·치수·지시선)에서 문자를 찾거나 바꿉니다. 와일드카드 * #, 바꿀 자리 {*}, 맨 뒤 (?!제외)를 쓸 수 있습니다.",
                    SettingsStore.Load<TxFindSettings>("TXFIND"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<TxFindSettings>("TXFIND");
            var o = new FindOptions { Whole = s.Whole, MatchCase = s.MatchCase, Wildcard = s.Wildcard, IgnoreSpace = s.IgnoreSpace, Multi = s.Multi };
            var pairs = Pairs(s, o);
            if (pairs.Count == 0) { Acad.Write("\n찾을 내용을 넣어야 합니다."); return; }

            if (s.MultiDrawing)
            {
                var files = DrawingBatch.PickDrawings();
                if (files == null || files.Count == 0) return;
                int total = 0;
                DrawingBatch.Run(files, (db, tr) =>
                {
                    var hits = TxScan.Collect(db, tr, s.Scope == FindScope.Selection ? FindScope.All : s.Scope, s);
                    int n = Apply(db, tr, hits, pairs, s, out _);
                    total += n;
                    return $"{n}개";
                }, s.Mode == FindMode.Replace);
                Acad.Write($"\n모두 {total}개 {(s.Mode == FindMode.Replace ? "바꿨" : "찾았")}습니다.");
                return;
            }

            ObjectId[] sel = null;
            if (s.Scope == FindScope.Selection)
            {
                if (implied.Status == PromptStatus.OK) sel = implied.Value.GetObjectIds();
                else
                {
                    var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n찾을 객체 선택: " });
                    if (r.Status != PromptStatus.OK) return;
                    sel = r.Value.GetObjectIds();
                }
            }
            List<TxHit> found;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var hits = TxScan.Collect(Acad.Db, tr, s.Scope, s, sel);
                Apply(Acad.Db, tr, hits, pairs, s, out found);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n{found.Count}개 {(s.Mode == FindMode.Replace ? "바꿨" : "찾았")}습니다.");
            if (found.Count == 0) return;
            if (s.Zoom) ZoomTo(found[0].Id);
            if (s.SelectFound && s.After != FoundDo.Delete)
            {
                var ids = found.Where(h => h.SpaceId == Acad.Db.CurrentSpaceId && !h.InBlockDef && h.OwnerRef.IsNull).Select(h => h.Id).ToArray();
                if (ids.Length > 0) Acad.Ed.SetImpliedSelection(ids);
            }
        }

        /// <summary>찾을·바꿀 짝 (입력 칸 + 목록 파일)</summary>
        private static List<(FindPattern p, string repl)> Pairs(TxFindSettings s, FindOptions o)
        {
            var res = TxEdit.BuildAll(s.Find, o).Select(p => (p, s.Replace ?? "")).ToList();
            if (!string.IsNullOrWhiteSpace(s.PairFile) && File.Exists(s.PairFile.Trim().Trim('"')))
            {
                var lines = File.ReadAllLines(s.PairFile.Trim().Trim('"'), Xl.XlIo.DetectEncoding(s.PairFile.Trim().Trim('"')));
                foreach (var line in lines)
                {
                    var parts = line.Split(new[] { '\t', ',' }, 2);
                    if (parts.Length == 0 || string.IsNullOrEmpty(parts[0])) continue;
                    var p = TxEdit.Build(parts[0], new FindOptions { Whole = o.Whole, MatchCase = o.MatchCase, Wildcard = o.Wildcard, IgnoreSpace = o.IgnoreSpace });
                    if (p != null) res.Add((p, parts.Length > 1 ? parts[1] : ""));
                }
            }
            return res;
        }

        /// <summary>찾기·바꾸기 실행. 찾은(바꾼) 개수.</summary>
        private static int Apply(Database db, Transaction tr, List<TxHit> hits, List<(FindPattern p, string repl)> pairs, TxFindSettings s, out List<TxHit> found)
        {
            found = new List<TxHit>();
            var changes = new List<(TxHit h, string v)>();
            foreach (var h in hits)
            {
                string cur = h.Text;
                bool hit = false;
                foreach (var (p, repl) in pairs)
                {
                    if (!p.Rx.IsMatch(cur)) continue;
                    hit = true;
                    if (s.Mode == FindMode.Replace) cur = TxEdit.Replace(cur, p, repl) ?? cur;
                }
                if (!hit) continue;
                found.Add(h);
                if (s.Mode == FindMode.Replace && cur != h.Text) changes.Add((h, cur));
            }
            int shown = 0;
            foreach (var h in found)
            {
                if (shown++ >= 30) { Acad.Write($"\n  … 외 {found.Count - 30}개"); break; }
                var ch = changes.FirstOrDefault(c => c.h == h);
                Acad.Write($"\n  [{h.Space}] {Short(h.Text)}" + (ch.h != null ? $" → {Short(ch.v)}" : ""));
            }
            var touch = found.Select(h => h.Id).ToList();
            var foundList = found;
            TxScan.Unlocked(db, tr, touch, () =>
            {
                foreach (var (h, v) in changes) TxScan.SetText(tr, h.Id, v);
                foreach (var h in foundList)
                {
                    var e = (Entity)tr.GetObject(h.Id, OpenMode.ForRead);
                    if (s.After == FoundDo.Delete && (e is DBText || e is MText) && !(e is AttributeReference) && !h.InBlockDef) { e.UpgradeOpen(); e.Erase(); }
                    else if (s.After == FoundDo.Circle && !h.InBlockDef)
                    {
                        var sp = (BlockTableRecord)tr.GetObject(h.SpaceId, OpenMode.ForWrite);
                        var c = new Circle(TxCore.Center(e), Vector3d.ZAxis, TxCore.Height(e) * Math.Max(0.5, s.MarkScale) / 2);
                        c.SetDatabaseDefaults(db);
                        if (!string.IsNullOrWhiteSpace(s.MarkLayer)) { Layer.LayerDb.Ensure(tr, db, s.MarkLayer.Trim(), 1); c.Layer = s.MarkLayer.Trim(); }
                        sp.AppendEntity(c);
                        global::DaonCad.Core.AnnotationFont.Register(tr, c, true);
                    }
                }
            });
            return s.Mode == FindMode.Replace ? changes.Count : found.Count;
        }

        internal static string Short(string s)
        {
            s = (s ?? "").Replace("\r", " ").Replace("\n", " ");
            return s.Length > 40 ? s.Substring(0, 40) + "…" : s;
        }

        private static void ZoomTo(ObjectId id)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                if (e.OwnerId != Acad.Db.CurrentSpaceId) return;
                try
                {
                    var x = e.GeometricExtents;
                    double h = TxCore.Height(e) * 8;
                    Acad.ZoomTo(new Extents3d(x.MinPoint - new Vector3d(h, h, 0), x.MaxPoint + new Vector3d(h, h, 0)));
                }
                catch (Autodesk.AutoCAD.Runtime.Exception) { }
            }
        }

        // ── TXMARK 같은 내용 찾아 선으로 ────────────────────────────────

        [CommandMethod("DAONCAD", "TXMARK", CommandFlags.Modal)]
        public void MarkSame()
        {
            if (SettingsDialog.Show("TXMARK", "같은 문자 찾아 선으로 표시", "찾을 내용과 같은 문자를 현재 공간에서 찾아, 지정한 점에서 각 문자까지 선을 긋고 개수를 씁니다.",
                    SettingsStore.Load<TxMarkSettings>("TXMARK"), new[] { new DialogAction("run", "찾기") }) == null) return;
            var s = SettingsStore.Load<TxMarkSettings>("TXMARK");
            var o = new FindOptions { Whole = s.Whole, MatchCase = s.MatchCase, Wildcard = s.Wildcard, IgnoreSpace = s.IgnoreSpace };
            var terms = TxEdit.Terms(s.Find, s.Multi);
            if (terms.Count == 0) { Acad.Write("\n찾을 내용을 넣어야 합니다."); return; }
            var hits = CurrentHits(s, s.FromSelection, s.Layers);
            if (hits == null) return;
            var groups = s.Separate
                ? terms.Select(t => (label: t, list: hits.Where(h => TxEdit.Build(t, o).Rx.IsMatch(h.Text)).ToList())).ToList()
                : new List<(string, List<TxHit>)> { (string.Join(",", terms), hits.Where(h => terms.Any(t => TxEdit.Build(t, o).Rx.IsMatch(h.Text))).ToList()) };
            foreach (var (label, list) in groups)
            {
                Acad.Write($"\n'{label}' {list.Count}개");
                if (list.Count == 0) continue;
                var p = Acad.GetPoint($"'{label}' 연결선 모을 점");
                if (p == null) return;
                DrawLinks(list, p.Value, $"{label} : {list.Count}개", s.LineLayer, s.Color, s.ToCenter, s.Label, s.Height);
            }
        }

        /// <summary>현재 공간(또는 선택) 문자 중 레이어 조건에 맞는 것. 취소하면 null.</summary>
        private static List<TxHit> CurrentHits(TxTargets t, bool fromSelection, string layers)
        {
            ObjectId[] sel = null;
            if (fromSelection)
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n찾을 범위 선택: " });
                if (r.Status != PromptStatus.OK) return null;
                sel = r.Value.GetObjectIds();
            }
            var tt = new TxTargets { Text = t.Text, MText = t.MText, Attr = t.Attr, Dim = t.Dim, Leader = t.Leader, InBlocks = false, SkipOff = t.SkipOff, SkipLocked = t.SkipLocked };
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var hits = TxScan.Collect(Acad.Db, tr, fromSelection ? FindScope.Selection : FindScope.Current, tt, sel);
                return hits.Where(h => TxEdit.NameLike(((Entity)tr.GetObject(h.Id, OpenMode.ForRead)).Layer, layers)).ToList();
            }
        }

        /// <summary>점에서 각 문자까지 선 + 내용·개수 글자</summary>
        private static void DrawLinks(IEnumerable<TxHit> list, Point3d at, string label, string layer, int color, bool center, bool writeLabel, double h)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var cd = new CoordDraw(tr);
                foreach (var hit in list)
                {
                    var e = (Entity)tr.GetObject(hit.Id, OpenMode.ForRead);
                    var to = center ? TxCore.Center(e) : (e is DBText d ? d.Position : TxCore.Anchor(e));
                    cd.Line(at, to, layer).ColorIndex = color;
                }
                if (writeLabel) cd.Text(label, at + new Vector3d(h * 0.5, h * 0.5, 0), h, 1, null, layer, TextHorizontalMode.TextLeft, TextVerticalMode.TextBase).ColorIndex = color;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── TXDUP 같은 내용 개수 ───────────────────────────────────────

        [CommandMethod("DAONCAD", "TXDUP", CommandFlags.Modal)]
        public void Duplicates()
        {
            if (SettingsDialog.Show("TXDUP", "같은 문자 개수 검색", "내용이 같은 문자끼리 묶어 개수를 세고, 고른 내용은 위치를 선으로 잇습니다. 목록을 표로 그릴 수 있습니다.",
                    SettingsStore.Load<TxDupSettings>("TXDUP"), new[] { new DialogAction("run", "검색") }) == null) return;
            var s = SettingsStore.Load<TxDupSettings>("TXDUP");
            var hits = CurrentHits(s, s.FromSelection, s.Layers);
            if (hits == null) return;
            if (s.JoinAttrs)
                hits = hits.Where(h => h.OwnerRef.IsNull)
                    .Concat(hits.Where(h => !h.OwnerRef.IsNull).GroupBy(h => h.OwnerRef).Select(g => new TxHit { Id = g.Key, SpaceId = g.First().SpaceId, Space = g.First().Space, Text = string.Concat(g.Select(x => x.Text)) }))
                    .ToList();
            var contains = TxGeom.SplitList(s.Contains);
            if (contains.Count > 0) hits = hits.Where(h => contains.Any(c => h.Text.IndexOf(c, s.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) >= 0)).ToList();
            var groups = hits.GroupBy(h => TxEdit.Key(h.Text, s.MatchCase, s.IgnoreSpace))
                .Where(g => s.Singles || g.Count() > 1)
                .OrderBy(g => g.First().Text, StringComparer.CurrentCulture).ToList();
            if (groups.Count == 0) { Acad.Write("\n같은 내용 문자가 없습니다."); return; }
            var names = groups.Select(g => $"{Short(g.First().Text)}  ({g.Count()}개)").ToList();
            for (int i = 0; i < names.Count && i < 50; i++) Acad.Write($"\n  {i + 1}. {names[i]}");
            Acad.Write($"\n내용 {groups.Count}가지, 문자 {groups.Sum(g => g.Count())}개");
            var pick = ListPicker.Choose("연결선 그릴 내용 고르기", names, true);
            foreach (var i in pick ?? new List<int>())
            {
                var p = Acad.GetPoint($"'{Short(groups[i].First().Text)}' 연결선 모을 점");
                if (p == null) break;
                DrawLinks(groups[i], p.Value, $"{groups[i].First().Text} : {groups[i].Count()}개", s.LineLayer, s.Color, s.ToCenter, true, s.Height);
            }
            var tp = Acad.GetPoint("목록 표 그릴 점 <안 그림>");
            if (tp != null) DrawTable(tp.Value, groups.Select(g => (g.First().Text, g.Count())).ToList(), s.Height, s.LineLayer);
        }

        /// <summary>내용·개수 2칸 표 (왼쪽 위 = at)</summary>
        private static void DrawTable(Point3d at, List<(string text, int n)> rows, double h, string layer)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var cd = new CoordDraw(tr);
                double rh = h * 2, w1 = Math.Max(h * 8, rows.Max(r => Xl.XlIo.Width(r.text)) * h * 0.9 + h * 2), w2 = h * 6;
                var all = new List<(string, string)> { ("내용", "개수") };
                all.AddRange(rows.Select(r => (r.text, r.n.ToString())));
                for (int i = 0; i <= all.Count; i++) cd.Line(at + new Vector3d(0, -i * rh, 0), at + new Vector3d(w1 + w2, -i * rh, 0), layer);
                foreach (var x in new[] { 0, w1, w1 + w2 }) cd.Line(at + new Vector3d(x, 0, 0), at + new Vector3d(x, -all.Count * rh, 0), layer);
                for (int i = 0; i < all.Count; i++)
                {
                    double y = -(i + 0.5) * rh;
                    cd.Text(all[i].Item1, at + new Vector3d(h * 0.8, y, 0), h, 1, null, layer, TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                    cd.Text(all[i].Item2, at + new Vector3d(w1 + w2 / 2, y, 0), h, 1, null, layer);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── TXMAX 최소·최대·평균 ───────────────────────────────────────

        [CommandMethod("DAONCAD", "TXMAX", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void MinMax()
        {
            var implied = Acad.Ed.SelectImplied();
            ObjectId[] ids;
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else
                while (true)
                {
                    var kw = TxCore.Select("값을 찾을 문자 선택", true, out ids);
                    if (kw == "S") { ShowMax(); continue; }
                    if (ids == null) return;
                    break;
                }
            var s = SettingsStore.Load<TxMaxSettings>("TXMAX");
            var vals = new List<(ObjectId id, double v)>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                foreach (var id in ids)
                {
                    var v = TxMath.Value(TxCore.Get((Entity)tr.GetObject(id, OpenMode.ForRead)) ?? "", new NumRule());
                    if (v != null) vals.Add((id, v.Value));
                }
            var st = TxEdit.Stats(vals.Select(x => x.v));
            if (st == null) { Acad.Write("\n숫자가 있는 문자가 없습니다."); return; }
            var (min, max, avg) = st.Value;
            List<ObjectId> found;
            string result = null;
            switch (s.Mode)
            {
                case MaxMode.Min: found = vals.Where(x => x.v == min).Select(x => x.id).ToList(); result = Fmt(min); break;
                case MaxMode.Max: found = vals.Where(x => x.v == max).Select(x => x.id).ToList(); result = Fmt(max); break;
                case MaxMode.Avg: found = new List<ObjectId>(); result = TxMath.Format(avg, s.Decimals); break;
                case MaxMode.All:
                    found = vals.Where(x => x.v == min || x.v == max).Select(x => x.id).ToList();
                    result = Fmt(min) + s.Sep + Fmt(max) + s.Sep + TxMath.Format(avg, s.Decimals);
                    break;
                case MaxMode.Range: found = vals.Where(x => TxEdit.Compare(x.v, s.LoOp, s.Lo) && TxEdit.Compare(x.v, s.HiOp, s.Hi)).Select(x => x.id).ToList(); break;
                default: found = vals.Where(x => TxEdit.Compare(x.v, s.Op, s.Value)).Select(x => x.id).ToList(); break;
            }
            Acad.Write($"\n숫자 문자 {vals.Count}개: 최소 {Fmt(min)}, 최대 {Fmt(max)}, 평균 {TxMath.Format(avg, s.Decimals)}");
            if (s.Mode == MaxMode.Range || s.Mode == MaxMode.Threshold) Acad.Write($"\n조건에 맞는 문자 {found.Count}개");
            if (s.Recolor && found.Count > 0)
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    TxScan.Unlocked(Acad.Db, tr, found, () => { foreach (var id in found) ((Entity)tr.GetObject(id, OpenMode.ForWrite)).ColorIndex = s.Color; });
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            if (s.Zoom && found.Count > 0 && (s.Mode == MaxMode.Min || s.Mode == MaxMode.Max)) ZoomTo(found[0]);
            if (s.Write && result != null)
            {
                var p = Acad.GetPoint("결과 쓸 점 <안 씀>");
                if (p != null)
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        var first = (Entity)tr.GetObject(vals[0].id, OpenMode.ForRead);
                        TxCore.CopyLike(tr, first, result, p.Value);
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
            }
            if (found.Count > 0) Acad.Ed.SetImpliedSelection(found.ToArray());
        }

        private static string Fmt(double v) => v.ToString("0.########", System.Globalization.CultureInfo.InvariantCulture);

        private static void ShowMax() =>
            SettingsDialog.Show("TXMAX", "최소·최대·평균 값 찾기", "선택한 문자의 숫자(글자가 섞여도 됨)에서 최소·최대·평균 또는 범위에 드는 문자를 찾아 선택합니다.",
                SettingsStore.Load<TxMaxSettings>("TXMAX"), new[] { new DialogAction("ok", "확인") });
    }
}

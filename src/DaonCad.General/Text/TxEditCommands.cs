using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Xl;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(DaonCad.General.Tx.TxEditCommands))]

namespace DaonCad.General.Tx
{
    public sealed class TxCopySettings
    {
        [Setting("특성도 복사 (높이·스타일·레이어·색·폭)", "복사")] public bool Props { get; set; }
        [Setting("치수는 재지정 값만", "복사")] public bool DimOverride { get; set; } = true;
    }

    public sealed class TxRotateSettings
    {
        [Setting("거꾸로 읽히지 않게 (90°~270°는 뒤집기)", "회전")] public bool Readable { get; set; } = true;
        [Setting("선에서 찾을 거리 (문자 높이 ×)", "회전")] public double Near { get; set; } = 3;
        [Setting("선 쪽으로 붙이기 (선과 간격, 문자 높이 ×, 0 = 안 함)", "회전")] public double Gap { get; set; }
    }

    /// <summary>
    /// 문자 › 복사/수정: 내용 복사(TXCOPY·TXCOPY1), 속성에 복사(TXATT), 클립보드(TXCLIP·TXPASTE), 대응 복사(TXMAP), 서로 바꾸기(TXSWAP),
    /// 블록 안 문자(TXBLK), 연속 수정(TXSEQED), 두 점에 맞춰 회전(TXROT2), 각도 회전(TXROT), 선에 맞춰 회전(TXROTL), 선에 정렬 복사(TXCPL), 밑줄 길이(TXULEN)
    /// </summary>
    public sealed class TxEditCommands
    {
        // ── 내용 복사 ──────────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXCOPY", CommandFlags.Modal)]
        public void CopyContent()
        {
            ObjectId src;
            while (true)
            {
                var o = new PromptEntityOptions("\n원본 문자 선택 [설정 변경(S)]: ") { AppendKeywordsToMessage = false };
                o.Keywords.Add("S");
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword) { ShowCopy(); continue; }
                if (r.Status != PromptStatus.OK) return;
                src = r.ObjectId;
                break;
            }
            var s = SettingsStore.Load<TxCopySettings>("TXCOPY");
            int n = 0;
            while (true)
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n내용을 받을 문자들 선택 (엔터: 끝): " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, TxCore.TextTypes + ",DIMENSION,MULTILEADER") }));
                if (r.Status != PromptStatus.OK) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var se = (Entity)tr.GetObject(src, OpenMode.ForRead);
                    foreach (var id in r.Value.GetObjectIds()) if (id != src && CopyTo(tr, se, (Entity)tr.GetObject(id, OpenMode.ForWrite), s)) n++;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            Acad.Write($"\n문자 {n}개에 복사했습니다.");
        }

        private static void ShowCopy() =>
            SettingsDialog.Show("TXCOPY", "문자 내용 복사", "원본 문자의 내용(선택하면 특성도)을 다른 문자들에 복사합니다. TXCOPY1도 이 설정을 씁니다.",
                SettingsStore.Load<TxCopySettings>("TXCOPY"), new[] { new DialogAction("ok", "확인") });

        private static bool CopyTo(Transaction tr, Entity src, Entity dst, TxCopySettings s)
        {
            var v = src is Dimension d && s.DimOverride ? d.DimensionText : TxCore.Get(src);
            if (v == null) return false;
            bool changed = TxCore.Set(dst, v);
            if (s.Props && src is DBText a && dst is DBText b)
            {
                b.Height = a.Height; b.TextStyleId = a.TextStyleId; b.WidthFactor = a.WidthFactor; b.Oblique = a.Oblique;
                b.LayerId = a.LayerId; b.Color = a.Color; b.AdjustAlignment(dst.Database);
                changed = true;
            }
            else if (s.Props) { dst.LayerId = src.LayerId; dst.Color = src.Color; changed = true; }
            return changed;
        }

        [CommandMethod("DAONCAD", "TXCOPY1", CommandFlags.Modal)]
        public void CopyOneByOne()
        {
            var s = SettingsStore.Load<TxCopySettings>("TXCOPY");
            int n = 0;
            while (true)
            {
                var a = TxCore.PickOne("원본 문자 선택 (엔터: 끝)", true);
                if (a.IsNull) break;
                var b = TxCore.PickOne("받을 문자 선택");
                if (b.IsNull) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    if (CopyTo(tr, (Entity)tr.GetObject(a, OpenMode.ForRead), (Entity)tr.GetObject(b, OpenMode.ForWrite), s)) n++;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            Acad.Write($"\n{n}곳에 복사했습니다.");
        }

        // ── TXATT 문자 → 속성 값 ──────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXATT", CommandFlags.Modal)]
        public void ToAttribute()
        {
            int n = 0;
            while (true)
            {
                var a = TxCore.PickOne("복사할 문자 선택 (엔터: 끝)", true);
                if (a.IsNull) break;
                var r = Acad.Ed.GetNestedEntity(new PromptNestedEntityOptions("\n받을 속성 선택 (블록 안 속성 글자): "));
                if (r.Status != PromptStatus.OK) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var o = tr.GetObject(r.ObjectId, OpenMode.ForRead);
                    if (!(o is AttributeReference ar)) { Acad.Write("\n속성이 아닙니다."); continue; }
                    if (TxCore.Set(ar, TxCore.Get((Entity)tr.GetObject(a, OpenMode.ForRead)))) n++;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            Acad.Write($"\n속성 {n}개에 복사했습니다.");
        }

        // ── 클립보드 ──────────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXCLIP", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ToClipboard()
        {
            var implied = Acad.Ed.SelectImplied();
            ObjectId[] ids;
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else if (TxCore.Select("클립보드에 복사할 문자 선택 (위 → 아래 순서)", true, out ids) != null || ids == null) return;
            List<string> lines;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                lines = TxCore.Ordered(tr, ids, XlTextOrder.RowsTop).Select(id => TxCore.Get((Entity)tr.GetObject(id, OpenMode.ForRead))).ToList();
            var text = string.Join("\r\n", lines);
            TxCore.ToClipboard(text);
            Acad.Write($"\n문자 {lines.Count}개를 클립보드에 복사했습니다." + (Acad.IsConsole ? $" (콘솔: {string.Join(" | ", lines.Take(5))})" : ""));
        }

        [CommandMethod("DAONCAD", "TXPASTE", CommandFlags.Modal)]
        public void Paste()
        {
            var clip = TxCore.FromClipboard();
            if (Acad.IsConsole && clip == null) clip = Acad.GetString("붙여 넣을 글자 (콘솔: 줄은 | 로 구분): ", true)?.Replace("|", "\n");
            if (string.IsNullOrEmpty(clip)) { Acad.Write("\n클립보드에 글자가 없습니다."); return; }
            var lines = clip.Replace("\r", "").Split('\n').Select(l => l.TrimEnd('\t')).Where(l => l.Length > 0).ToList();
            int i = 0;
            while (i < lines.Count)
            {
                var o = new PromptEntityOptions($"\n'{lines[i]}' 넣을 문자 선택 [새로 쓰기(T)] <끝>: ") { AllowNone = true, AppendKeywordsToMessage = false };
                o.Keywords.Add("T");
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    var p = Acad.GetPoint("문자 쓸 점");
                    if (p == null) break;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        TxCore.NewText(tr, lines[i], p.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem), Convert.ToDouble(AcApp.GetSystemVariable("TEXTSIZE")), 0, null, Acad.Db.Textstyle);
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
                    i++;
                    continue;
                }
                if (r.Status != PromptStatus.OK) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var e = (Entity)tr.GetObject(r.ObjectId, OpenMode.ForWrite);
                    if (TxCore.Get(e) == null) { Acad.Write("\n문자가 아닙니다."); continue; }
                    TxCore.Set(e, lines[i]);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                i++;
            }
            Acad.Write($"\n{i}줄을 넣었습니다.");
        }

        // ── TXMAP 대응 복사·바꾸기 ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXMAP", CommandFlags.Modal)]
        public void MapCopy()
        {
            var k = Acad.AskKeyword("문자 대응 [복사(C)/서로 바꾸기(W)] <복사>: ", new[] { "C", "W" }, "C");
            if (k == null) return;
            var ord = Acad.AskKeyword("짝 맞출 순서 [위→아래(R)/왼쪽→오른쪽(L)] <위→아래>: ", new[] { "R", "L" }, "R");
            if (ord == null) return;
            var order = ord == "R" ? XlTextOrder.RowsTop : XlTextOrder.ColsTop;
            var ra = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n원본 문자들 선택: " }, new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, TxCore.TextTypes) }));
            if (ra.Status != PromptStatus.OK) return;
            var rb = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n받을(바꿀) 문자들 선택: " }, new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, TxCore.TextTypes) }));
            if (rb.Status != PromptStatus.OK) return;
            int n;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var a = TxCore.Ordered(tr, ra.Value.GetObjectIds(), order);
                var b = TxCore.Ordered(tr, rb.Value.GetObjectIds().Where(i => !a.Contains(i)), order);
                n = Math.Min(a.Count, b.Count);
                for (int i = 0; i < n; i++)
                {
                    var ea = (Entity)tr.GetObject(a[i], OpenMode.ForWrite);
                    var eb = (Entity)tr.GetObject(b[i], OpenMode.ForWrite);
                    var va = TxCore.Get(ea); var vb = TxCore.Get(eb);
                    TxCore.Set(eb, va);
                    if (k == "W") TxCore.Set(ea, vb);
                }
                if (a.Count != b.Count) Acad.Write($"\n원본 {a.Count}개, 받을 문자 {b.Count}개 — 적은 쪽 {n}개까지만.");
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n{n}쌍을 {(k == "W" ? "서로 바꿨습니다" : "복사했습니다")}.");
        }

        // ── TXSWAP 두 문자 내용 서로 바꾸기 ─────────────────────────────────

        [CommandMethod("DAONCAD", "TXSWAP", CommandFlags.Modal)]
        public void Swap()
        {
            var a = TxCore.PickOne("첫 번째 문자 선택");
            if (a.IsNull) return;
            var b = TxCore.PickOne("두 번째 문자 선택");
            if (b.IsNull || a == b) return;
            bool props = Acad.AskYesNo("특성(높이·스타일·레이어·색)도 서로 바꿀까요?", false) == true;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ea = (Entity)tr.GetObject(a, OpenMode.ForWrite);
                var eb = (Entity)tr.GetObject(b, OpenMode.ForWrite);
                var va = TxCore.Get(ea); var vb = TxCore.Get(eb);
                TxCore.Set(ea, vb); TxCore.Set(eb, va);
                if (props && ea is DBText x && eb is DBText y)
                {
                    (x.Height, y.Height) = (y.Height, x.Height);
                    (x.TextStyleId, y.TextStyleId) = (y.TextStyleId, x.TextStyleId);
                    (x.WidthFactor, y.WidthFactor) = (y.WidthFactor, x.WidthFactor);
                    var lx = x.LayerId; x.LayerId = y.LayerId; y.LayerId = lx;
                    var cx = x.Color; x.Color = y.Color; y.Color = cx;
                    x.AdjustAlignment(Acad.Db); y.AdjustAlignment(Acad.Db);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\n두 문자 내용을 바꿨습니다.");
        }

        // ── TXBLK 블록 안 문자 수정 ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXBLK", CommandFlags.Modal)]
        public void EditInBlock()
        {
            while (true)
            {
                var r = Acad.Ed.GetNestedEntity(new PromptNestedEntityOptions("\n고칠 블록 안 문자 선택 (엔터: 끝): ") { AllowNone = true });
                if (r.Status != PromptStatus.OK) return;
                string cur;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    cur = TxCore.Get((Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead));
                if (cur == null) { Acad.Write("\n문자가 아닙니다."); continue; }
                var v = Acad.Ed.GetString(new PromptStringOptions($"\n새 내용 <{cur}>: ") { AllowSpaces = true, DefaultValue = cur, UseDefaultValue = true });
                if (v.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var e = (Entity)tr.GetObject(r.ObjectId, OpenMode.ForWrite, false, true);
                    TxCore.Set(e, v.StringResult);
                    // 같은 블록을 쓰는 참조를 다시 그린다
                    foreach (var c in r.GetContainers())
                        if (tr.GetObject(c, OpenMode.ForRead) is BlockReference br) { br.UpgradeOpen(); br.RecordGraphicsModified(true); }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Ed.Regen();
                Acad.Write("\n블록 정의 안 문자를 고쳤습니다 (같은 블록 모두 바뀜).");
            }
        }

        // ── TXSEQED 연속 수정 ─────────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXSEQED", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void SequenceEdit()
        {
            var implied = Acad.Ed.SelectImplied();
            ObjectId[] ids;
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else if (TxCore.Select("차례로 고칠 문자들 선택 (위 → 아래)", true, out ids) != null || ids == null) return;
            List<ObjectId> order;
            using (var tr = Acad.Db.TransactionManager.StartTransaction()) order = TxCore.Ordered(tr, ids, XlTextOrder.RowsTop);
            int n = 0;
            for (int i = 0; i < order.Count; i++)
            {
                string cur;
                using (var tr = Acad.Db.TransactionManager.StartTransaction()) cur = TxCore.Get((Entity)tr.GetObject(order[i], OpenMode.ForRead));
                Acad.Ed.SetImpliedSelection(new[] { order[i] });
                var v = Acad.Ed.GetString(new PromptStringOptions($"\n{i + 1}/{order.Count} 새 내용 (엔터: 그대로, ESC: 끝) <{cur}>: ") { AllowSpaces = true, DefaultValue = cur, UseDefaultValue = true });
                if (v.Status != PromptStatus.OK) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    if (TxCore.Set((Entity)tr.GetObject(order[i], OpenMode.ForRead), v.StringResult)) n++;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            Acad.Ed.SetImpliedSelection(new ObjectId[0]);
            Acad.Write($"\n문자 {n}개를 고쳤습니다.");
        }

        // ── 회전 ────────────────────────────────────────────────────────

        internal static double Readable(double a)
        {
            a %= Math.PI * 2;
            if (a < 0) a += Math.PI * 2;
            if (a > Math.PI / 2 + 1e-9 && a <= Math.PI * 1.5 + 1e-9) a -= Math.PI;
            if (a < 0) a += Math.PI * 2;
            return a;
        }

        private static void SetRotation(Entity e, double a)
        {
            if (!e.IsWriteEnabled) e.UpgradeOpen();
            var c = TxCore.Anchor(e);
            double cur = TxCore.Rotation(e);
            e.TransformBy(Matrix3d.Rotation(a - cur, Vector3d.ZAxis, c));
        }

        [CommandMethod("DAONCAD", "TXROT2", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void RotateToPoints()
        {
            var implied = Acad.Ed.SelectImplied();
            ObjectId[] ids;
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else if (TxCore.Select("돌릴 문자 선택", false, out ids) != null || ids == null) return;
            var a = Acad.GetPoint("방향 첫 점 (선·객체 위)");
            if (a == null) return;
            var b = Acad.Ed.GetPoint(new PromptPointOptions("\n방향 둘째 점: ") { BasePoint = a.Value, UseBasePoint = true });
            if (b.Status != PromptStatus.OK) return;
            var u = Acad.Ed.CurrentUserCoordinateSystem;
            var d = b.Value.TransformBy(u) - a.Value.TransformBy(u);
            double ang = Math.Atan2(d.Y, d.X);
            var s = SettingsStore.Load<TxRotateSettings>("TXROT");
            if (s.Readable) ang = Readable(ang);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids) SetRotation((Entity)tr.GetObject(id, OpenMode.ForRead), ang);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {ids.Length}개를 {Acad.Fmt(ang * 180 / Math.PI, 2)}°로 돌렸습니다.");
        }

        [CommandMethod("DAONCAD", "TXROT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void RotateAngle()
        {
            var implied = Acad.Ed.SelectImplied();
            ObjectId[] ids;
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else if (TxCore.Select("돌릴 문자 선택", false, out ids) != null || ids == null) return;
            var k = Acad.AskKeyword("회전 [각도 더하기(A)/이 각도로 맞추기(T)/180° 뒤집기(F)/객체에서 각도 가져오기(G)] <180° 뒤집기>: ", new[] { "A", "T", "F", "G" }, "F");
            if (k == null) return;
            double val = Math.PI;
            if (k == "A" || k == "T")
            {
                var d = Acad.GetDouble(k == "A" ? "더할 각도 (도)" : "맞출 각도 (도)", k == "A" ? 90 : 0);
                if (d == null) return;
                val = d.Value * Math.PI / 180;
            }
            else if (k == "G")
            {
                var r = Acad.Ed.GetEntity("\n각도를 가져올 선·문자 선택: ");
                if (r.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var e = (Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                    if (e is Curve c)
                    {
                        var p = c.GetClosestPointTo(r.PickedPoint.TransformBy(Acad.Ed.CurrentUserCoordinateSystem), false);
                        var t = c.GetFirstDerivative(p);
                        val = Math.Atan2(t.Y, t.X);
                    }
                    else val = TxCore.Rotation(e);
                }
                val = Readable(val);
                k = "T";
            }
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    double cur = TxCore.Rotation(e);
                    SetRotation(e, k == "T" ? val : cur + val);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {ids.Length}개를 돌렸습니다.");
        }

        /// <summary>문자 가까이(문자 높이 × Near) 있는 선에 맞춰 회전 (거꾸로 안 되게), 선택하면 선 쪽으로 붙임</summary>
        [CommandMethod("DAONCAD", "TXROTL", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void RotateToLines()
        {
            var k = Acad.AskKeyword("선에 맞춰 회전 [주변 선에 맞춰 여러 문자(N)/지정 선에 맞춰 여러 문자(L)/하나씩(O)/설정(S)] <주변 선>: ", new[] { "N", "L", "O", "S" }, "N");
            while (k == "S")
            {
                SettingsDialog.Show("TXROT", "선에 맞춰 문자 회전", "문자를 가까운 선(지정 선)의 방향으로 돌립니다. 거꾸로 읽히지 않게 뒤집고, 원하면 선과 간격을 맞춰 붙입니다.",
                    SettingsStore.Load<TxRotateSettings>("TXROT"), new[] { new DialogAction("ok", "확인") });
                k = Acad.AskKeyword("선에 맞춰 회전 [주변 선(N)/지정 선(L)/하나씩(O)/설정(S)] <주변 선>: ", new[] { "N", "L", "O", "S" }, "N");
            }
            if (k == null) return;
            var s = SettingsStore.Load<TxRotateSettings>("TXROT");
            int n = 0;
            if (k == "O")
            {
                while (true)
                {
                    var t = TxCore.PickOne("돌릴 문자 (엔터: 끝)", true);
                    if (t.IsNull) break;
                    var l = Acad.Ed.GetEntity("\n맞출 선 선택: ");
                    if (l.Status != PromptStatus.OK) break;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        if (tr.GetObject(l.ObjectId, OpenMode.ForRead) is Curve c && Align(tr, (Entity)tr.GetObject(t, OpenMode.ForRead), c, s)) n++;
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
                }
                Acad.Write($"\n문자 {n}개를 돌렸습니다.");
                return;
            }
            if (TxCore.Select("돌릴 문자들 선택", false, out var ids) != null || ids == null) return;
            Curve fixedLine = null;
            ObjectId lineId = ObjectId.Null;
            if (k == "L")
            {
                var l = Acad.Ed.GetEntity("\n맞출 선 선택: ");
                if (l.Status != PromptStatus.OK) return;
                lineId = l.ObjectId;
            }
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (!lineId.IsNull) fixedLine = tr.GetObject(lineId, OpenMode.ForRead) as Curve;
                var curves = fixedLine != null ? null
                    : ((BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead)).Cast<ObjectId>()
                        .Select(i => tr.GetObject(i, OpenMode.ForRead) as Curve).Where(c => c != null && !(c is Circle) && !(c is Ellipse)).ToList();
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var p = TxCore.Center(e);
                    Curve best = fixedLine;
                    if (best == null)
                    {
                        double lim = TxCore.Height(e) * Math.Max(0.5, s.Near), bd = double.MaxValue;
                        foreach (var c in curves)
                        {
                            try { var q = c.GetClosestPointTo(p, false); double dd = q.DistanceTo(p); if (dd < bd && dd <= lim) { bd = dd; best = c; } } catch (System.Exception) { }
                        }
                    }
                    if (best != null && Align(tr, e, best, s)) n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개를 선에 맞춰 돌렸습니다.");
        }

        private static bool Align(Transaction tr, Entity e, Curve c, TxRotateSettings s)
        {
            var p = TxCore.Center(e);
            Point3d q;
            Vector3d t;
            try { q = c.GetClosestPointTo(p, false); t = c.GetFirstDerivative(q); } catch (System.Exception) { return false; }
            double ang = Math.Atan2(t.Y, t.X);
            if (s.Readable) ang = Readable(ang);
            SetRotation(e, ang);
            if (s.Gap > 0)
            {
                // 문자 가운데가 선 법선 방향으로 (간격 + 높이/2) 떨어지게
                var nrm = new Vector3d(-Math.Sin(ang), Math.Cos(ang), 0);
                var c2 = TxCore.Center(e);
                double side = (c2 - q).DotProduct(nrm) >= 0 ? 1 : -1;
                var target = q + nrm * side * (TxCore.Height(e) * (s.Gap + 0.5));
                e.TransformBy(Matrix3d.Displacement(target - c2));
            }
            return true;
        }

        // ── TXCPL 문자를 선에 정렬 복사 ────────────────────────────────────

        [CommandMethod("DAONCAD", "TXCPL", CommandFlags.Modal)]
        public void CopyToLine()
        {
            var id = TxCore.PickOne("복사할 문자 선택");
            if (id.IsNull) return;
            var s = SettingsStore.Load<TxRotateSettings>("TXROT");
            int n = 0;
            while (true)
            {
                var r = Acad.Ed.GetEntity(new PromptEntityOptions("\n복사할 선 위 점 (선 선택, 엔터: 끝): ") { AllowNone = true });
                if (r.Status != PromptStatus.OK) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    if (!(tr.GetObject(r.ObjectId, OpenMode.ForRead) is Curve c)) { Acad.Write("\n선이 아닙니다."); continue; }
                    var src = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var p = c.GetClosestPointTo(r.PickedPoint.TransformBy(Acad.Ed.CurrentUserCoordinateSystem), false);
                    var copy = TxCore.CopyLike(tr, src, TxCore.Get(src), p);
                    var t = c.GetFirstDerivative(p);
                    double ang = Math.Atan2(t.Y, t.X);
                    if (s.Readable) ang = Readable(ang);
                    SetRotation(copy, ang);
                    var nrm = new Vector3d(-Math.Sin(ang), Math.Cos(ang), 0);
                    double gap = TxCore.Height(copy) * (s.Gap > 0 ? s.Gap : 0.3);
                    copy.TransformBy(Matrix3d.Displacement(p + nrm * (gap + TxCore.Height(copy) / 2) - TxCore.Center(copy)));
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    n++;
                }
            }
            Acad.Write($"\n문자 {n}개를 선에 맞춰 복사했습니다.");
        }

        // ── TXULEN 문자 밑줄 길이 맞추기 ────────────────────────────────────

        [CommandMethod("DAONCAD", "TXULEN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void UnderlineLength()
        {
            var implied = Acad.Ed.SelectImplied();
            ObjectId[] ids;
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else if (TxCore.Select("밑줄 길이를 맞출 문자 선택", false, out ids) != null || ids == null) return;
            var m = Acad.GetDouble("문자 양 끝 여유 (문자 높이 ×)", 0.3, false);
            if (m == null) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lines = ((BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead)).Cast<ObjectId>()
                    .Select(i => tr.GetObject(i, OpenMode.ForRead) as Line).Where(l => l != null).ToList();
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    double rot = TxCore.Rotation(e), h = TxCore.Height(e);
                    var dir = new Vector3d(Math.Cos(rot), Math.Sin(rot), 0);
                    var nrm = new Vector3d(-dir.Y, dir.X, 0);
                    var c = TxCore.Center(e);
                    // 문자 아래 (문자 높이 1.5배 안) 나란한 선
                    var under = lines.Where(l =>
                    {
                        var v = (l.EndPoint - l.StartPoint).GetNormal();
                        if (Math.Abs(Math.Abs(v.DotProduct(dir)) - 1) > 1e-3) return false;
                        double off = (l.StartPoint - c).DotProduct(nrm);
                        return off < 0 && off > -h * 1.5;
                    }).OrderByDescending(l => (l.StartPoint - c).DotProduct(nrm)).FirstOrDefault();
                    if (under == null) continue;
                    double half = TxCore.Width(e) / 2 + h * m.Value;
                    double off2 = (under.StartPoint - c).DotProduct(nrm);
                    var mid = c + nrm * off2;
                    under.UpgradeOpen();
                    bool fwd = (under.EndPoint - under.StartPoint).DotProduct(dir) >= 0;
                    under.StartPoint = mid - dir * half * (fwd ? 1 : -1);
                    under.EndPoint = mid + dir * half * (fwd ? 1 : -1);
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n밑줄 {n}개 길이를 맞췄습니다.");
        }
    }
}

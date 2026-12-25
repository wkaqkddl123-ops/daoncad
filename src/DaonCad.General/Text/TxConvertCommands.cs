using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Xl;

[assembly: CommandClass(typeof(DaonCad.General.Tx.TxConvertCommands))]

namespace DaonCad.General.Tx
{
    public sealed class TxCaseSettings
    {
        [Setting("바꾸기", "대소문자", Radio = true)] public CaseMode Mode { get; set; } = CaseMode.Upper;
        [Setting("블록 안 문자도", "블록", Column = 1)] public bool InBlocks { get; set; }
        [Setting("블록 속성 값도", "블록", Column = 1)] public bool Attrs { get; set; }
        [Setting("이 태그만 (쉼표, * 가능, 비우면 모두)", "블록", Column = 1)] public string Tags { get; set; } = "";
    }

    public enum ToMTextMode { [Label("하나의 여러 줄 문자로")] One, [Label("문자마다 각각")] Each }

    public sealed class TxToMTextSettings
    {
        [Setting("변환", "변환", Radio = true)] public ToMTextMode Mode { get; set; } = ToMTextMode.One;
        [Setting("문자마다 줄 넘김 (하나로 합칠 때)", "하나로")] public bool LineBreak { get; set; } = true;
        [Setting("정렬 순서", "하나로")] public XlTextOrder Order { get; set; } = XlTextOrder.RowsTop;
        [Setting("고른 순서대로 (정렬 안 함)", "하나로")] public bool Picked { get; set; }
        [Setting("줄 간격 정하기", "하나로")] public bool SetSpacing { get; set; }
        [Setting("줄 간격 배수 (1 = 기본)", "하나로")] public double Spacing { get; set; } = 1;
        [Setting("새 위치에 따로 쓰기 (원본 그대로)", "하나로")] public bool NewPlace { get; set; }
        [Setting("반복 실행", "하나로")] public bool Repeat { get; set; }
        [Setting("원래 서식(높이·폭·기울기·색) 유지", "공통", Column = 1)] public bool KeepFormat { get; set; } = true;
    }

    public sealed class TxToDTextSettings
    {
        [Setting("현재 공간의 모든 여러 줄 문자 (아니면 선택)", "대상")] public bool All { get; set; }
        [Setting("블록 안 여러 줄 문자도", "대상")] public bool InBlocks { get; set; }
    }

    /// <summary>문자 II › 변환: 대소문자(TXCASE), 단일행 → 여러 줄(TXTOMT), 여러 줄 → 단일행(TXTODT), 필드 → 일반 문자(TXFLD)</summary>
    public sealed class TxConvertCommands
    {
        // ── TXCASE ─────────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXCASE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Case()
        {
            var implied = Acad.Ed.SelectImplied();
            if (SettingsDialog.Show("TXCASE", "대소문자 변환", "영문을 모두 대문자·소문자·단어 첫 글자만 대문자·대소문자 서로 바꾸기로 바꿉니다. 블록 안 문자·속성도 됩니다.",
                    SettingsStore.Load<TxCaseSettings>("TXCASE"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<TxCaseSettings>("TXCASE");
            ObjectId[] ids;
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n바꿀 문자 선택: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, TxCore.TextTypes + ",MULTILEADER" + (s.InBlocks || s.Attrs ? ",INSERT" : "")) }));
                if (r.Status != PromptStatus.OK) return;
                ids = r.Value.GetObjectIds();
            }
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var hits = TxScan.Collect(Acad.Db, tr, FindScope.Selection, new TxTargets { Attr = s.Attrs, InBlocks = s.InBlocks, SkipOff = false }, ids);
                foreach (var h in hits)
                {
                    if (!h.OwnerRef.IsNull && !TxEdit.NameLike(((AttributeReference)tr.GetObject(h.Id, OpenMode.ForRead)).Tag, s.Tags)) continue;
                    var v = TxEdit.Case(h.Text, s.Mode);
                    if (v != h.Text && TxScan.SetText(tr, h.Id, v)) n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개를 바꿨습니다.");
        }

        // ── TXTOMT 단일행 → 여러 줄 ─────────────────────────────────────

        [CommandMethod("DAONCAD", "TXTOMT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ToMText()
        {
            var implied = Acad.Ed.SelectImplied();
            if (SettingsDialog.Show("TXTOMT", "Text를 MText로 변환", "단일행 문자들을 하나의 여러 줄 문자(줄 넘김·순서·줄 간격) 또는 문자마다 여러 줄 문자로 바꿉니다.",
                    SettingsStore.Load<TxToMTextSettings>("TXTOMT"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<TxToMTextSettings>("TXTOMT");
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "TEXT") });
            bool first = true;
            while (true)
            {
                ObjectId[] ids;
                if (first && implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
                else
                {
                    var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n바꿀 단일행 문자 선택: " }, filter);
                    if (r.Status != PromptStatus.OK) return;
                    ids = r.Value.GetObjectIds();
                }
                first = false;
                if (s.Mode == ToMTextMode.Each) { Each(ids, s); return; }
                Point3d? at = null;
                if (s.NewPlace) { at = Acad.GetPoint("여러 줄 문자 놓을 점 (왼쪽 위)"); if (at == null) return; }
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var order = s.Picked ? ids.ToList() : TxCore.Ordered(tr, ids, s.Order);
                    var texts = order.Select(id => (DBText)tr.GetObject(id, OpenMode.ForRead)).ToList();
                    if (texts.Count == 0) return;
                    var f = texts[0];
                    var box = TxDraw.Box(f);
                    var m = new MText();
                    m.SetDatabaseDefaults(Acad.Db);
                    m.SetPropertiesFrom(f);
                    m.TextStyleId = f.TextStyleId;
                    m.TextHeight = f.Height;
                    m.Rotation = f.Rotation;
                    m.Attachment = AttachmentPoint.TopLeft;
                    m.Location = at ?? (box?.At(-box.Value.Hw, box.Value.Hh) ?? f.Position);
                    m.Contents = string.Join(s.LineBreak ? "\\P" : " ", texts.Select(t => Piece(t, f, s.KeepFormat)));
                    if (s.SetSpacing && s.Spacing > 0) { m.LineSpacingStyle = LineSpacingStyle.Exactly; m.LineSpacingFactor = Math.Max(0.25, Math.Min(4, s.Spacing)); }
                    var space = (BlockTableRecord)tr.GetObject(f.OwnerId, OpenMode.ForWrite);
                    space.AppendEntity(m);
                    global::DaonCad.Core.AnnotationFont.Register(tr, m, true);
                    if (!s.NewPlace) foreach (var t in texts) { t.UpgradeOpen(); t.Erase(); }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Write($"\n문자 {ids.Length}개를 여러 줄 문자 하나로 바꿨습니다.");
                if (!s.Repeat) return;
            }
        }

        /// <summary>여러 줄 문자 안 한 조각: 서식 유지면 기준 문자와 다른 높이·폭·기울기·색을 코드로</summary>
        private static string Piece(DBText t, DBText basis, bool keep)
        {
            var body = TxCore.Escape(t.TextString);
            if (!keep) return body;
            var ci = CultureInfo.InvariantCulture;
            var code = "";
            if (Math.Abs(t.Height - basis.Height) > 1e-9) code += "\\H" + t.Height.ToString("0.####", ci) + ";";
            if (Math.Abs(t.WidthFactor - 1) > 1e-9) code += "\\W" + t.WidthFactor.ToString("0.###", ci) + ";";
            if (Math.Abs(t.Oblique) > 1e-9) code += "\\Q" + (t.Oblique * 180 / Math.PI).ToString("0.##", ci) + ";";
            if (t.ColorIndex >= 1 && t.ColorIndex <= 255 && t.ColorIndex != basis.ColorIndex) code += "\\C" + t.ColorIndex + ";";
            return code.Length == 0 ? body : "{" + code + body + "}";
        }

        private static void Each(ObjectId[] ids, TxToMTextSettings s)
        {
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var t = (DBText)tr.GetObject(id, OpenMode.ForWrite);
                    var m = new MText();
                    m.SetDatabaseDefaults(Acad.Db);
                    m.SetPropertiesFrom(t);
                    m.TextStyleId = t.TextStyleId;
                    m.TextHeight = t.Height;
                    m.Rotation = t.Rotation;
                    m.Attachment = Attach(t.HorizontalMode, t.VerticalMode);
                    m.Location = t.HorizontalMode == TextHorizontalMode.TextLeft && t.VerticalMode == TextVerticalMode.TextBase ? t.Position : t.AlignmentPoint;
                    m.Contents = Piece(t, t, s.KeepFormat);
                    var space = (BlockTableRecord)tr.GetObject(t.OwnerId, OpenMode.ForWrite);
                    space.AppendEntity(m);
                    global::DaonCad.Core.AnnotationFont.Register(tr, m, true);
                    t.Erase();
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개를 여러 줄 문자로 바꿨습니다.");
        }

        internal static AttachmentPoint Attach(TextHorizontalMode h, TextVerticalMode v)
        {
            int col = h == TextHorizontalMode.TextRight ? 2 : h == TextHorizontalMode.TextCenter || h == TextHorizontalMode.TextMid ? 1 : 0;
            int row = h == TextHorizontalMode.TextMid ? 1 : v == TextVerticalMode.TextTop ? 0 : v == TextVerticalMode.TextVerticalMid ? 1 : 2;
            var all = new[]
            {
                AttachmentPoint.TopLeft, AttachmentPoint.TopCenter, AttachmentPoint.TopRight,
                AttachmentPoint.MiddleLeft, AttachmentPoint.MiddleCenter, AttachmentPoint.MiddleRight,
                AttachmentPoint.BottomLeft, AttachmentPoint.BottomCenter, AttachmentPoint.BottomRight,
            };
            return all[row * 3 + col];
        }

        // ── TXTODT 여러 줄 → 단일행 ─────────────────────────────────────

        [CommandMethod("DAONCAD", "TXTODT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ToDText()
        {
            var implied = Acad.Ed.SelectImplied();
            if (SettingsDialog.Show("TXTODT", "MText를 Text로 변환", "여러 줄 문자를 줄마다 단일행 문자로 폭파합니다. 글꼴 강제 지정·섞인 서식은 따라가지 않습니다.",
                    SettingsStore.Load<TxToDTextSettings>("TXTODT"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<TxToDTextSettings>("TXTODT");
            var ids = new List<ObjectId>();
            if (implied.Status == PromptStatus.OK && !s.All) ids.AddRange(implied.Value.GetObjectIds());
            else if (!s.All)
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n바꿀 여러 줄 문자 선택: " }, new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "MTEXT") }));
                if (r.Status != PromptStatus.OK) return;
                ids.AddRange(r.Value.GetObjectIds());
            }
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var spaces = new List<ObjectId>();
                if (s.All) spaces.Add(Acad.Db.CurrentSpaceId);
                if (s.InBlocks)
                {
                    var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                    foreach (ObjectId bid in bt)
                    {
                        var b = (BlockTableRecord)tr.GetObject(bid, OpenMode.ForRead);
                        if (!b.IsLayout && !b.IsFromExternalReference && !b.IsDependent && !b.IsAnonymous) spaces.Add(bid);
                    }
                }
                foreach (var sp in spaces)
                    foreach (ObjectId id in (BlockTableRecord)tr.GetObject(sp, OpenMode.ForRead))
                        if (id.ObjectClass.DxfName == "MTEXT") ids.Add(id);
                foreach (var id in ids.Distinct())
                {
                    var m = tr.GetObject(id, OpenMode.ForRead) as MText;
                    if (m == null) continue;
                    var parts = new DBObjectCollection();
                    try { m.Explode(parts); } catch (Autodesk.AutoCAD.Runtime.Exception) { continue; }
                    var space = (BlockTableRecord)tr.GetObject(m.OwnerId, OpenMode.ForWrite);
                    foreach (DBObject o in parts)
                    {
                        if (!(o is Entity e)) { o.Dispose(); continue; }
                        space.AppendEntity(e);
                        global::DaonCad.Core.AnnotationFont.Register(tr, e, true);
                    }
                    m.UpgradeOpen();
                    m.Erase();
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n여러 줄 문자 {n}개를 단일행 문자로 바꿨습니다.");
        }

        // ── TXFLD 필드 → 일반 문자 ──────────────────────────────────────

        [CommandMethod("DAONCAD", "TXFLD", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void FieldsToText()
        {
            var implied = Acad.Ed.SelectImplied();
            ObjectId[] ids;
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else
            {
                var kw = Layer.LayerChangeCommands.SelectWithKeywords("필드 문자·표 선택", new[] { ("S", "여러 도면(S)") },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, TxCore.TextTypes + ",ACAD_TABLE") }), out ids);
                if (kw == "S")
                {
                    var files = DrawingBatch.PickDrawings();
                    if (files == null || files.Count == 0) return;
                    DrawingBatch.Run(files, (db, tr) => $"필드 {ConvertAll(db, tr)}개", true);
                    return;
                }
                if (ids == null) return;
            }
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids) n += Convert(tr, (DBObject)tr.GetObject(id, OpenMode.ForRead));
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n필드 {n}개를 일반 문자로 바꿨습니다.");
        }

        private static int ConvertAll(Database db, Transaction tr)
        {
            int n = 0;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId bid in bt)
            {
                var b = (BlockTableRecord)tr.GetObject(bid, OpenMode.ForRead);
                if (b.IsFromExternalReference || b.IsDependent) continue;
                foreach (ObjectId id in b)
                {
                    var o = tr.GetObject(id, OpenMode.ForRead);
                    n += Convert(tr, o);
                    if (o is BlockReference br)
                        foreach (ObjectId aid in br.AttributeCollection) n += Convert(tr, (aid.IsErased ? null : tr.GetObject(aid, OpenMode.ForRead)));
                }
            }
            return n;
        }

        /// <summary>필드를 지우고 보이던 내용 그대로 남긴다. 바꾼 필드 수.</summary>
        internal static int Convert(Transaction tr, DBObject o)
        {
            if (o == null) return 0;
            if (o is Table tb)
            {
                if (!tb.HasFields) return 0;
                tb.UpgradeOpen();
                int k = 0;
                for (int r = 0; r < tb.Rows.Count; r++)
                    for (int c = 0; c < tb.Columns.Count; c++)
                    {
                        var cell = tb.Cells[r, c];
                        var v = cell.TextString;
                        cell.TextString = v;
                        k++;
                    }
                return k > 0 ? 1 : 0;
            }
            if (!o.HasFields) return 0;
            o.UpgradeOpen();
            switch (o)
            {
                case MText m:
                    var contents = m.Contents;
                    m.RemoveField();
                    m.Contents = contents;
                    return 1;
                case DBText d:
                    var text = d.TextString;
                    d.RemoveField();
                    d.TextString = text;
                    return 1;
            }
            return 0;
        }
    }
}

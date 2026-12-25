using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tx.TxAttrCommands))]

namespace DaonCad.General.Tx
{
    public enum AttrOut
    {
        [Label("속성 값 그대로 블록 폭파")] Explode,
        [Label("폭파 없이 속성 값을 문자로 복사")] Extract,
        [Label("속성 정의 → 일반 문자")] DefToText,
    }

    public sealed class TxAttrOutSettings
    {
        [Setting("방식", "방식", Radio = true)] public AttrOut Mode { get; set; } = AttrOut.Explode;
    }

    public enum AttrJust { [Label("원래 정렬점 그대로")] Keep, [Label("가운데 중간")] MiddleCenter, [Label("왼쪽 아래")] BottomLeft, [Label("왼쪽 중간")] MiddleLeft, [Label("오른쪽 중간")] MiddleRight }

    public sealed class TxToAttrSettings
    {
        [Setting("정렬점", "속성 정의")] public AttrJust Just { get; set; } = AttrJust.Keep;
        [Setting("사전 설정 (넣을 때 묻지 않고 기본값)", "속성 정의")] public bool Preset { get; set; }
    }

    public enum NumOp { [Label("+ / −")] Add, [Label("× / ÷")] Mul }

    public sealed class TxAttrModSettings
    {
        [Setting("이 블록만 (이름, * 가능, 비우면 모두)", "대상")] public string Blocks { get; set; } = "";
        [Setting("이 태그만 (쉼표, * 가능, 비우면 모두)", "대상")] public string Tags { get; set; } = "";
        [Setting("여러 도면 (도면의 모든 속성 블록)", "대상")] public bool MultiDrawing { get; set; }
        [Setting("높이 바꾸기", "특성")] public bool ChHeight { get; set; }
        [Setting("높이", "특성", Pick = PickKind.TextHeight)] public double Height { get; set; } = 2.5;
        [Setting("폭 비율 바꾸기", "특성")] public bool ChWidth { get; set; }
        [Setting("폭 비율", "특성")] public double Width { get; set; } = 1;
        [Setting("기울기 바꾸기", "특성")] public bool ChOblique { get; set; }
        [Setting("기울기 (도)", "특성")] public double Oblique { get; set; }
        [Setting("회전 바꾸기", "특성")] public bool ChRotation { get; set; }
        [Setting("회전 (도)", "특성")] public double Rotation { get; set; }
        [Setting("레이어 바꾸기", "특성", Column = 1)] public bool ChLayer { get; set; }
        [Setting("레이어", "특성", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("색 바꾸기", "특성", Column = 1)] public bool ChColor { get; set; }
        [Setting("색 (256 = 도면층별)", "특성", Column = 1)] public int Color { get; set; } = 256;
        [Setting("스타일 바꾸기", "특성", Column = 1)] public bool ChStyle { get; set; }
        [Setting("문자 스타일", "특성", Column = 1, Pick = PickKind.TextStyle)] public string Style { get; set; } = "";
        [Setting("값 바꾸기", "특성", Column = 1)] public bool ChValue { get; set; }
        [Setting("값", "특성", Column = 1)] public string Value { get; set; } = "";
        [Setting("숫자 증감", "숫자", Column = 1)] public bool UseNumber { get; set; }
        [Setting("계산", "숫자", Column = 1)] public NumOp Op { get; set; } = NumOp.Add;
        [Setting("증감 숫자 (−, ÷는 음수·역수 대신 −값)", "숫자", Column = 1)] public double Num { get; set; } = 1;
        [Setting("소수 자리 (-1 = 원래대로)", "숫자", Column = 1)] public int Decimals { get; set; } = -1;
        [Setting("천 단위 쉼표", "숫자", Column = 1)] public bool Thousands { get; set; }
    }

    public sealed class TxAttrSyncSettings
    {
        [Setting("동기화할 블록 이름 (비우면 도면에서 고름)", "블록")] public string Block { get; set; } = "";
    }

    /// <summary>
    /// 문자 II › 속성: 속성 값 복사(TXATCP), 속성 폭파·추출·정의 변환(TXATEX), 문자를 속성 정의로(TXTOAT), 속성 특성 일괄(TXATMOD), 여러 도면 ATTSYNC(TXATSYNC)
    /// </summary>
    public sealed class TxAttrCommands
    {
        private static readonly SelectionFilter Inserts = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") });

        // ── TXATCP 속성 값 복사 (태그 기준) ────────────────────────────────

        [CommandMethod("DAONCAD", "TXATCP", CommandFlags.Modal)]
        public void CopyAttrs()
        {
            var o = new PromptEntityOptions("\n원본 속성 블록 선택: ");
            o.SetRejectMessage("\n블록을 선택하세요.");
            o.AddAllowedClass(typeof(BlockReference), false);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status != PromptStatus.OK) return;
            Dictionary<string, string> values;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                values = Values(tr, (BlockReference)tr.GetObject(r.ObjectId, OpenMode.ForRead));
            if (values.Count == 0) { Acad.Write("\n속성이 없는 블록입니다."); return; }
            Acad.Write($"\n태그 {values.Count}개: {string.Join(", ", values.Keys.Take(8))}");
            int n = 0;
            while (true)
            {
                var sr = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n값을 받을 속성 블록 선택 (엔터: 끝): " }, Inserts);
                if (sr.Status != PromptStatus.OK) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var id in sr.Value.GetObjectIds())
                    {
                        if (id == r.ObjectId) continue;
                        var br = (BlockReference)tr.GetObject(id, OpenMode.ForRead);
                        foreach (ObjectId aid in br.AttributeCollection)
                            if ((aid.IsErased ? null : tr.GetObject(aid, OpenMode.ForRead)) is AttributeReference ar && values.TryGetValue(ar.Tag.ToUpperInvariant(), out var v) && TxScan.SetText(tr, aid, v)) n++;
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            Acad.Write($"\n속성 값 {n}개를 복사했습니다.");
        }

        internal static Dictionary<string, string> Values(Transaction tr, BlockReference br)
        {
            var d = new Dictionary<string, string>();
            foreach (ObjectId aid in br.AttributeCollection)
                if (!aid.IsErased && tr.GetObject(aid, OpenMode.ForRead) is AttributeReference ar)
                    d[ar.Tag.ToUpperInvariant()] = ar.IsMTextAttribute ? ar.MTextAttribute.Text : ar.TextString;
            return d;
        }

        // ── TXATEX 속성 폭파·추출·정의 변환 ─────────────────────────────────

        [CommandMethod("DAONCAD", "TXATEX", CommandFlags.Modal)]
        public void AttrToText()
        {
            if (SettingsDialog.Show("TXATEX", "속성 문자 폭파·추출·변환", "속성 블록을 속성 값 그대로 폭파하거나, 폭파 없이 속성 값을 일반 문자로 복사하거나, 속성 정의를 일반 문자로 바꿉니다.",
                    SettingsStore.Load<TxAttrOutSettings>("TXATEX"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<TxAttrOutSettings>("TXATEX");
            bool defs = s.Mode == AttrOut.DefToText;
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = defs ? "\n속성 정의 문자 선택: " : "\n속성 블록 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, defs ? "ATTDEF" : "INSERT") }));
            if (r.Status != PromptStatus.OK) return;
            int n = 0, fail = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in r.Value.GetObjectIds())
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var space = (BlockTableRecord)tr.GetObject(e.OwnerId, OpenMode.ForWrite);
                    if (e is AttributeDefinition ad)
                    {
                        Append(tr, space, Plain(ad, string.IsNullOrEmpty(ad.Tag) ? ad.TextString : ad.Tag));
                        ad.UpgradeOpen(); ad.Erase(); n++;
                        continue;
                    }
                    var br = (BlockReference)e;
                    var texts = new List<Entity>();
                    foreach (ObjectId aid in br.AttributeCollection)
                        if ((aid.IsErased ? null : tr.GetObject(aid, OpenMode.ForRead)) is AttributeReference ar && !ar.Invisible)
                            texts.Add(ar.IsMTextAttribute ? (Entity)ar.MTextAttribute.Clone() : Plain(ar, ar.TextString));
                    if (s.Mode == AttrOut.Explode)
                    {
                        var parts = new DBObjectCollection();
                        try { br.Explode(parts); }
                        catch (Autodesk.AutoCAD.Runtime.Exception) { fail++; foreach (var t in texts) t.Dispose(); continue; }
                        foreach (DBObject o in parts)
                        {
                            if (o is AttributeDefinition) { o.Dispose(); continue; }
                            Append(tr, space, (Entity)o);
                        }
                        br.UpgradeOpen(); br.Erase();
                    }
                    foreach (var t in texts) Append(tr, space, t);
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n{n}개 처리했습니다." + (fail > 0 ? $" 폭파할 수 없는 블록 {fail}개는 건너뛰었습니다." : ""));
        }

        /// <summary>속성(참조·정의)과 같은 모양의 단일행 문자</summary>
        internal static DBText Plain(DBText a, string text)
        {
            var t = new DBText();
            t.SetPropertiesFrom(a);
            t.Normal = a.Normal;
            t.TextStyleId = a.TextStyleId;
            t.Height = a.Height;
            t.WidthFactor = a.WidthFactor;
            t.Oblique = a.Oblique;
            t.Rotation = a.Rotation;
            t.IsMirroredInX = a.IsMirroredInX;
            t.IsMirroredInY = a.IsMirroredInY;
            t.TextString = text ?? "";
            t.HorizontalMode = a.HorizontalMode;
            t.VerticalMode = a.VerticalMode;
            t.Position = a.Position;
            if (a.HorizontalMode != TextHorizontalMode.TextLeft || a.VerticalMode != TextVerticalMode.TextBase) t.AlignmentPoint = a.AlignmentPoint;
            return t;
        }

        private static void Append(Transaction tr, BlockTableRecord space, Entity e)
        {
            space.AppendEntity(e);
            global::DaonCad.Core.AnnotationFont.Register(tr, e, true);
            if (e is DBText d) d.AdjustAlignment(space.Database);
        }

        // ── TXTOAT 문자 → 속성 정의 ───────────────────────────────────────

        [CommandMethod("DAONCAD", "TXTOAT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void TextToAttr()
        {
            ObjectId[] ids;
            var implied = Acad.Ed.SelectImplied();
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else
                while (true)
                {
                    var kw = TxCore.Select("속성 정의로 바꿀 문자 선택", false, out ids);
                    if (kw == "S")
                    {
                        SettingsDialog.Show("TXTOAT", "속성 문자로 변경", "문자를 속성 정의로 바꿉니다. 태그 = 내용(공백 빼고 대문자), 프롬프트·기본값 = 내용.",
                            SettingsStore.Load<TxToAttrSettings>("TXTOAT"), new[] { new DialogAction("ok", "확인") });
                        continue;
                    }
                    if (ids == null) return;
                    break;
                }
            var s = SettingsStore.Load<TxToAttrSettings>("TXTOAT");
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var text = TxCore.Get(e);
                    if (text == null || e is AttributeDefinition) continue;
                    var space = (BlockTableRecord)tr.GetObject(e.OwnerId, OpenMode.ForWrite);
                    var ad = new AttributeDefinition();
                    if (e is DBText d)
                    {
                        var p = Plain(d, text);
                        ad.SetPropertiesFrom(d);
                        ad.Normal = p.Normal; ad.TextStyleId = p.TextStyleId; ad.Height = p.Height; ad.WidthFactor = p.WidthFactor; ad.Oblique = p.Oblique;
                        ad.Rotation = p.Rotation; ad.HorizontalMode = p.HorizontalMode; ad.VerticalMode = p.VerticalMode; ad.Position = p.Position;
                        if (p.HorizontalMode != TextHorizontalMode.TextLeft || p.VerticalMode != TextVerticalMode.TextBase) ad.AlignmentPoint = d.AlignmentPoint;
                        p.Dispose();
                    }
                    else if (e is MText m)
                    {
                        ad.SetPropertiesFrom(m);
                        ad.Position = m.Location;
                        ad.Height = m.TextHeight;
                        ad.TextStyleId = m.TextStyleId;
                        ad.IsMTextAttributeDefinition = true;
                        ad.MTextAttributeDefinition = (MText)m.Clone();
                    }
                    else continue;
                    ad.Tag = TxEdit.Tag(text);
                    ad.Prompt = text.Replace("\r", " ").Replace("\n", " ");
                    ad.TextString = text;
                    ad.Preset = s.Preset;
                    space.AppendEntity(ad);
                    global::DaonCad.Core.AnnotationFont.Register(tr, ad, true);
                    if (ad.IsMTextAttributeDefinition) ad.UpdateMTextAttributeDefinition();
                    else
                    {
                        ad.AdjustAlignment(Acad.Db);
                        switch (s.Just)
                        {
                            case AttrJust.MiddleCenter: TxAlignCommands.Justify(ad, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid); break;
                            case AttrJust.BottomLeft: TxAlignCommands.Justify(ad, TextHorizontalMode.TextLeft, TextVerticalMode.TextBase); break;
                            case AttrJust.MiddleLeft: TxAlignCommands.Justify(ad, TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid); break;
                            case AttrJust.MiddleRight: TxAlignCommands.Justify(ad, TextHorizontalMode.TextRight, TextVerticalMode.TextVerticalMid); break;
                        }
                    }
                    e.UpgradeOpen();
                    e.Erase();
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개를 속성 정의로 바꿨습니다.");
        }

        // ── TXATMOD 속성 특성 일괄 ───────────────────────────────────────

        [CommandMethod("DAONCAD", "TXATMOD", CommandFlags.Modal)]
        public void ModifyAttrs()
        {
            if (SettingsDialog.Show("TXATMOD", "속성 문자 특성 변경", "속성 블록 안 속성 문자의 높이·폭·기울기·회전·레이어·색·스타일·값을 한 번에 바꾸거나 숫자를 증감합니다. 블록·태그 이름으로 거를 수 있습니다.",
                    SettingsStore.Load<TxAttrModSettings>("TXATMOD"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<TxAttrModSettings>("TXATMOD");
            if (s.ChValue && s.UseNumber) { Acad.Write("\n값 바꾸기와 숫자 증감은 함께 쓸 수 없습니다."); return; }
            if (s.MultiDrawing)
            {
                var files = DrawingBatch.PickDrawings();
                if (files == null || files.Count == 0) return;
                DrawingBatch.Run(files, (db, tr) => $"속성 {ModifyDb(db, tr, AllRefs(db, tr), s)}개", true);
                return;
            }
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n속성 블록 선택: " }, Inserts);
            if (r.Status != PromptStatus.OK) return;
            using (Acad.Doc.LockDocument())
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int n = ModifyDb(Acad.Db, tr, r.Value.GetObjectIds(), s);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n속성 {n}개를 바꿨습니다.");
            }
        }

        private static IEnumerable<ObjectId> AllRefs(Database db, Transaction tr)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId sid in bt)
            {
                var sp = (BlockTableRecord)tr.GetObject(sid, OpenMode.ForRead);
                if (!sp.IsLayout) continue;
                foreach (ObjectId id in sp)
                    if (id.ObjectClass.DxfName == "INSERT") yield return id;
            }
        }

        private static int ModifyDb(Database db, Transaction tr, IEnumerable<ObjectId> refs, TxAttrModSettings s)
        {
            ObjectId style = ObjectId.Null;
            if (s.ChStyle)
            {
                var st = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
                if (st.Has((s.Style ?? "").Trim())) style = st[s.Style.Trim()];
            }
            if (s.ChLayer && !string.IsNullOrWhiteSpace(s.Layer)) Layer.LayerDb.Ensure(tr, db, s.Layer.Trim(), 7);
            int n = 0;
            foreach (var id in refs.ToList())
            {
                var br = (BlockReference)tr.GetObject(id, OpenMode.ForRead);
                var name = br.IsDynamicBlock ? ((BlockTableRecord)tr.GetObject(br.DynamicBlockTableRecord, OpenMode.ForRead)).Name : br.Name;
                if (!TxEdit.NameLike(name, s.Blocks)) continue;
                foreach (ObjectId aid in br.AttributeCollection)
                {
                    if (!((aid.IsErased ? null : tr.GetObject(aid, OpenMode.ForRead)) is AttributeReference ar) || !TxEdit.NameLike(ar.Tag, s.Tags)) continue;
                    ar.UpgradeOpen();
                    if (s.ChHeight && s.Height > 0) ar.Height = s.Height;
                    if (s.ChWidth && s.Width > 0) ar.WidthFactor = s.Width;
                    if (s.ChOblique && Math.Abs(s.Oblique) < 85) ar.Oblique = s.Oblique * Math.PI / 180;
                    if (s.ChRotation) ar.Rotation = s.Rotation * Math.PI / 180;
                    if (s.ChLayer && !string.IsNullOrWhiteSpace(s.Layer)) ar.Layer = s.Layer.Trim();
                    if (s.ChColor) ar.Color = TxDraw.Aci(s.Color);
                    if (s.ChStyle && !style.IsNull) ar.TextStyleId = style;
                    if (s.ChValue) ar.TextString = s.Value ?? "";
                    if (s.UseNumber)
                    {
                        var v = TxMath.Apply(ar.TextString, new NumRule(), x => s.Op == NumOp.Add ? x + s.Num : x * s.Num, s.Decimals, RoundMode.Round);
                        ar.TextString = s.Thousands ? TxMath.Thousands(v, true) : v;
                    }
                    if (!ar.IsMTextAttribute) ar.AdjustAlignment(db);
                    n++;
                }
            }
            return n;
        }

        // ── TXATSYNC 여러 도면 ATTSYNC ───────────────────────────────────

        [CommandMethod("DAONCAD", "TXATSYNC", CommandFlags.Session)]
        public void Sync()
        {
            var s = SettingsStore.Load<TxAttrSyncSettings>("TXATSYNC");
            var name = (s.Block ?? "").Trim();
            if (name.Length == 0)
            {
                var o = new PromptEntityOptions("\n동기화할 속성 블록 선택: ");
                o.SetRejectMessage("\n블록을 선택하세요.");
                o.AddAllowedClass(typeof(BlockReference), false);
                var r = Acad.Ed.GetEntity(o);
                if (r.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var br = (BlockReference)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                    name = br.IsDynamicBlock ? ((BlockTableRecord)tr.GetObject(br.DynamicBlockTableRecord, OpenMode.ForRead)).Name : br.Name;
                }
            }
            Acad.Write($"\n블록 '{name}'");
            var files = DrawingBatch.AskTargets("ATTSYNC를 적용할");
            if (files == null) return;
            if (files.Count == 0)
            {
                using (Acad.Doc.LockDocument())
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.Write("\n" + SyncDb(Acad.Db, tr, name));
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                return;
            }
            DrawingBatch.Run(files, (db, tr) => SyncDb(db, tr, name), true);
        }

        /// <summary>블록 정의의 속성 정의대로 모든 참조의 속성을 다시 만든다 (값은 태그로 유지)</summary>
        internal static string SyncDb(Database db, Transaction tr, string name)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            if (!bt.Has(name)) return $"'{name}' 블록이 없습니다.";
            var defId = bt[name];
            var def = (BlockTableRecord)tr.GetObject(defId, OpenMode.ForRead);
            var refIds = new List<ObjectId>();
            foreach (ObjectId id in def.GetBlockReferenceIds(true, false)) refIds.Add(id);
            foreach (ObjectId anon in def.GetAnonymousBlockIds())
                foreach (ObjectId id in ((BlockTableRecord)tr.GetObject(anon, OpenMode.ForRead)).GetBlockReferenceIds(true, false)) refIds.Add(id);
            int n = 0;
            foreach (var id in refIds.Distinct())
            {
                var br = (BlockReference)tr.GetObject(id, OpenMode.ForWrite);
                var src = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
                // 같은 태그는 그 자리에서 정의대로 다시 맞추고(값 유지), 정의에 없는 것은 지우고, 없던 것은 더한다
                var existing = new Dictionary<string, AttributeReference>(StringComparer.OrdinalIgnoreCase);
                foreach (ObjectId aid in br.AttributeCollection)
                    if (!aid.IsErased && tr.GetObject(aid, OpenMode.ForWrite) is AttributeReference ar0) existing[ar0.Tag] = ar0;
                var defs = src.Cast<ObjectId>().Select(eid => tr.GetObject(eid, OpenMode.ForRead) as AttributeDefinition).Where(ad => ad != null && !ad.Constant).ToList();
                foreach (var ad in defs)
                {
                    if (existing.TryGetValue(ad.Tag, out var ar))
                    {
                        var v = ar.IsMTextAttribute ? ar.MTextAttribute.Contents : ar.TextString;
                        ar.SetAttributeFromBlock(ad, br.BlockTransform);
                        if (ar.IsMTextAttribute) { var mt = ar.MTextAttribute; mt.Contents = v; ar.MTextAttribute = mt; ar.UpdateMTextAttribute(); }
                        else { ar.TextString = v; ar.AdjustAlignment(db); }
                        existing.Remove(ad.Tag);
                        continue;
                    }
                    var nar = new AttributeReference();
                    nar.SetAttributeFromBlock(ad, br.BlockTransform);
                    nar.TextString = ad.TextString;
                    br.AttributeCollection.AppendAttribute(nar);
                    global::DaonCad.Core.AnnotationFont.Register(tr, nar, true);
                    if (!nar.IsMTextAttribute) nar.AdjustAlignment(db);
                }
                foreach (var left in existing.Values) left.Erase();
                n++;
            }
            return $"'{name}' 참조 {n}개 동기화";
        }
    }
}

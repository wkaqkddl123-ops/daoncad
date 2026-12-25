using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.GraphicsInterface;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tx.TxStyleCommands))]

namespace DaonCad.General.Tx
{
    public enum PurgeAfter { [Label("안 함")] None, [Label("문자 스타일만")] Styles, [Label("도면 전체")] All }

    public sealed class TxStyleMergeSettings
    {
        [Setting("도면의 모든 스타일 (아니면 아래 이름만)", "합칠 스타일")] public bool AllStyles { get; set; } = true;
        [Setting("합칠 스타일 이름 (쉼표, * 가능, 비우면 목록에서 고름)", "합칠 스타일")] public string Names { get; set; } = "";
        [Setting("이 스타일로", "합칠 스타일", Pick = PickKind.TextStyle)] public string Into { get; set; } = "Standard";
        [Setting("여러 줄 문자 안 글꼴 지정(\\F) 지우기", "설정", Column = 1)] public bool StripFonts { get; set; } = true;
        [Setting("합친 뒤 소거(Purge)", "설정", Column = 1)] public PurgeAfter Purge { get; set; } = PurgeAfter.Styles;
        [Setting("열린 도면도 처리 후 저장 (여러 도면)", "설정", Column = 1)] public bool SaveOpen { get; set; }
    }

    public enum FontFix { [Label("글꼴이 없는 스타일만")] Missing, [Label("모든 스타일")] All }

    public sealed class TxFontSettings
    {
        [Setting("바꿀 스타일", "실행 방식", Radio = true)] public FontFix Mode { get; set; } = FontFix.Missing;
        [Setting("글꼴 (트루타입 이름 또는 .shx 파일)", "글꼴")] public string Font { get; set; } = "맑은 고딕";
        [Setting("큰 글꼴 (.shx일 때, 예: whgtxt.shx)", "글꼴")] public string BigFont { get; set; } = "";
        [Setting("여러 도면", "대상")] public bool MultiDrawing { get; set; }
    }

    public sealed class TxStyleCurSettings
    {
        [Setting("고른 문자 높이를 도면 기본 문자 높이로", "설정")] public bool SetHeight { get; set; } = true;
    }

    /// <summary>문자 II › 스타일: 스타일 병합(TXSTMRG), 여러 도면 스타일 변경(TXSTCHG), 없는 글꼴 고치기(TXFONT), 현재 스타일로(TXSTCUR)</summary>
    public sealed class TxStyleCommands
    {
        private static readonly Regex FontCode = new Regex(@"\\[Ff][^;]*;", RegexOptions.Compiled);

        // ── TXSTMRG 현재 도면 스타일 병합 ─────────────────────────────────

        [CommandMethod("DAONCAD", "TXSTMRG", CommandFlags.Modal)]
        public void Merge()
        {
            if (SettingsDialog.Show("TXSTMRG", "문자 스타일 병합", "현재 도면의 여러 문자 스타일을 하나로 합칩니다. 블록 안 문자·속성·치수·지시선 스타일도 바뀝니다.",
                    SettingsStore.Load<TxStyleMergeSettings>("TXSTMRG"), new[] { new DialogAction("run", "병합") }) == null) return;
            var s = SettingsStore.Load<TxStyleMergeSettings>("TXSTMRG");
            List<string> names = null;
            if (!s.AllStyles && TxGeom.SplitList(s.Names).Count == 0)
            {
                var all = StyleNames(Acad.Db);
                var pick = ListPicker.Choose("합칠 문자 스타일 고르기", all, true);
                if (pick == null || pick.Count == 0) return;
                names = pick.Select(i => all[i]).ToList();
            }
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var msg = Run(Acad.Db, tr, s, names, null);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n" + msg);
            }
        }

        // ── TXSTCHG 여러 도면 스타일 변경 ────────────────────────────────

        [CommandMethod("DAONCAD", "TXSTCHG", CommandFlags.Session)]
        public void Change()
        {
            if (SettingsDialog.Show("TXSTCHG", "문자 스타일 변경 (여러 도면)", "여러 도면의 문자 스타일을 지정 스타일로 바꿉니다. 대상 도면에 그 스타일이 없으면 현재 도면 스타일 설정으로 만듭니다.",
                    SettingsStore.Load<TxStyleMergeSettings>("TXSTCHG"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<TxStyleMergeSettings>("TXSTCHG");
            var proto = Proto(Acad.Db, s.Into);
            var files = DrawingBatch.AskTargets("문자 스타일을 바꿀");
            if (files == null) return;
            if (files.Count == 0)
            {
                using (Acad.Doc.LockDocument())
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.Write("\n" + Run(Acad.Db, tr, s, null, proto));
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                return;
            }
            int n = DrawingBatch.Run(files, (db, tr) => Run(db, tr, s, null, proto), true);
            Acad.Write($"\n도면 {n}개를 처리했습니다.");
        }

        /// <summary>스타일 설정 견본 (대상 도면에 없으면 이대로 만든다)</summary>
        private sealed class StyleProto
        {
            public string Name, FileName, BigFont; public FontDescriptor Font; public double Size, XScale, Oblique;
        }

        private static StyleProto Proto(Database db, string name)
        {
            using (var tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var st = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
                if (string.IsNullOrWhiteSpace(name) || !st.Has(name.Trim())) return null;
                var r = (TextStyleTableRecord)tr.GetObject(st[name.Trim()], OpenMode.ForRead);
                return new StyleProto { Name = r.Name, FileName = r.FileName, BigFont = r.BigFontFileName, Font = r.Font, Size = r.TextSize, XScale = r.XScale, Oblique = r.ObliquingAngle };
            }
        }

        private static List<string> StyleNames(Database db)
        {
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var st = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
                return st.Cast<ObjectId>().Select(id => (TextStyleTableRecord)tr.GetObject(id, OpenMode.ForRead))
                    .Where(r => !r.IsShapeFile && !string.IsNullOrEmpty(r.Name)).Select(r => r.Name).ToList();
            }
        }

        /// <summary>스타일 합치기 한 도면 분. 결과 한 줄.</summary>
        private static string Run(Database db, Transaction tr, TxStyleMergeSettings s, List<string> picked, StyleProto proto)
        {
            var st = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
            var into = (s.Into ?? "").Trim();
            if (!st.Has(into))
            {
                if (proto == null) return $"'{into}' 스타일이 없습니다.";
                st.UpgradeOpen();
                var r = new TextStyleTableRecord { Name = into, FileName = proto.FileName ?? "", BigFontFileName = proto.BigFont ?? "", TextSize = proto.Size, XScale = proto.XScale, ObliquingAngle = proto.Oblique };
                r.Font = proto.Font;
                st.Add(r);
                global::DaonCad.Core.AnnotationFont.Register(tr, r, true);
            }
            var intoId = st[into];
            var from = new HashSet<ObjectId>();
            foreach (ObjectId id in st)
            {
                var r = (TextStyleTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (id == intoId || r.IsShapeFile || r.IsDependent) continue;
                bool take = picked != null ? picked.Contains(r.Name, StringComparer.OrdinalIgnoreCase)
                    : s.AllStyles || TxEdit.NameLike(r.Name, s.Names) && TxGeom.SplitList(s.Names).Count > 0;
                if (take) from.Add(id);
            }
            int n = Retarget(db, tr, from, intoId, s.StripFonts);
            int purged = s.Purge == PurgeAfter.None ? 0 : s.Purge == PurgeAfter.Styles ? PurgeIds(db, tr, from) : PurgeAll(db, tr);
            return $"스타일 {from.Count}개 → '{into}', 객체 {n}개 바꿈" + (purged > 0 ? $", 소거 {purged}개" : "");
        }

        /// <summary>from 스타일을 쓰는 모든 객체(블록 안·속성·치수·지시선·치수 스타일·지시선 스타일)를 into로</summary>
        internal static int Retarget(Database db, Transaction tr, HashSet<ObjectId> from, ObjectId into, bool stripFonts)
        {
            int n = 0;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId bid in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(bid, OpenMode.ForRead);
                if (btr.IsFromExternalReference || btr.IsDependent) continue;
                foreach (ObjectId id in btr)
                {
                    var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (e == null) continue;
                    switch (e)
                    {
                        case DBText d when from.Contains(d.TextStyleId): d.UpgradeOpen(); d.TextStyleId = into; n++; break;
                        case MText m:
                            bool ch = from.Contains(m.TextStyleId) || stripFonts && FontCode.IsMatch(m.Contents);
                            if (!ch) break;
                            m.UpgradeOpen();
                            if (from.Contains(m.TextStyleId)) m.TextStyleId = into;
                            if (stripFonts) m.Contents = FontCode.Replace(m.Contents, "");
                            n++;
                            break;
                        case Dimension dim when from.Contains(dim.TextStyleId): dim.UpgradeOpen(); dim.TextStyleId = into; n++; break;
                        case MLeader ml when from.Contains(ml.TextStyleId): ml.UpgradeOpen(); ml.TextStyleId = into; n++; break;
                    }
                    if (e is BlockReference br)
                        foreach (ObjectId aid in br.AttributeCollection)
                            if ((aid.IsErased ? null : tr.GetObject(aid, OpenMode.ForRead)) is AttributeReference ar && from.Contains(ar.TextStyleId)) { ar.UpgradeOpen(); ar.TextStyleId = into; n++; }
                }
            }
            var dst = (DimStyleTable)tr.GetObject(db.DimStyleTableId, OpenMode.ForRead);
            foreach (ObjectId id in dst)
            {
                var r = (DimStyleTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (from.Contains(r.Dimtxsty)) { r.UpgradeOpen(); r.Dimtxsty = into; }
            }
            var mls = (DBDictionary)tr.GetObject(db.MLeaderStyleDictionaryId, OpenMode.ForRead);
            foreach (DBDictionaryEntry de in mls)
                if (tr.GetObject(de.Value, OpenMode.ForRead) is MLeaderStyle ms && from.Contains(ms.TextStyleId)) { ms.UpgradeOpen(); ms.TextStyleId = into; }
            if (from.Contains(db.Textstyle)) db.Textstyle = into;
            return n;
        }

        private static int PurgeIds(Database db, Transaction tr, IEnumerable<ObjectId> ids)
        {
            var c = new ObjectIdCollection(ids.ToArray());
            db.Purge(c);
            int n = 0;
            foreach (ObjectId id in c)
            {
                var o = tr.GetObject(id, OpenMode.ForWrite);
                if (o is TextStyleTableRecord r && r.Name.Equals("Standard", StringComparison.OrdinalIgnoreCase)) continue;
                try { o.Erase(); n++; } catch (Autodesk.AutoCAD.Runtime.Exception) { }
            }
            return n;
        }

        /// <summary>도면 전체 소거 (블록·레이어·선종류·문자·치수 스타일, 세 번 반복)</summary>
        internal static int PurgeAll(Database db, Transaction tr)
        {
            int total = 0;
            for (int pass = 0; pass < 3; pass++)
            {
                var ids = new List<ObjectId>();
                foreach (var tableId in new[] { db.BlockTableId, db.LayerTableId, db.LinetypeTableId, db.TextStyleTableId, db.DimStyleTableId })
                {
                    var t = (SymbolTable)tr.GetObject(tableId, OpenMode.ForRead);
                    foreach (ObjectId id in t)
                    {
                        if (tableId == db.BlockTableId && ((BlockTableRecord)tr.GetObject(id, OpenMode.ForRead)).IsLayout) continue;
                        ids.Add(id);
                    }
                }
                int n = PurgeIds(db, tr, ids);
                total += n;
                if (n == 0) break;
            }
            return total;
        }

        // ── TXFONT 없는 글꼴 고치기 ───────────────────────────────────────

        [CommandMethod("DAONCAD", "TXFONT", CommandFlags.Session)]
        public void FixFonts()
        {
            if (SettingsDialog.Show("TXFONT", "없는 글꼴 일괄 수정", "글꼴이 없어 ?로 보이는 스타일(또는 모든 스타일)의 글꼴을 지정 글꼴로 바꿉니다. 한자·특수 문자 도면은 그 언어가 나오는 글꼴을 고르세요.",
                    SettingsStore.Load<TxFontSettings>("TXFONT"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<TxFontSettings>("TXFONT");
            if (string.IsNullOrWhiteSpace(s.Font)) { Acad.Write("\n글꼴을 넣어야 합니다."); return; }
            var installed = Installed();
            if (s.MultiDrawing)
            {
                var files = DrawingBatch.PickDrawings();
                if (files == null || files.Count == 0) return;
                DrawingBatch.Run(files, (db, tr) => FixDb(db, tr, s, installed), true);
                return;
            }
            using (Acad.Doc.LockDocument())
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.Write("\n" + FixDb(Acad.Db, tr, s, installed));
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Ed.Regen();
        }

        private static HashSet<string> Installed()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var fc = new System.Drawing.Text.InstalledFontCollection())
                    foreach (var f in fc.Families) set.Add(f.Name);
            }
            catch (System.Exception) { }
            return set;
        }

        private static string FixDb(Database db, Transaction tr, TxFontSettings s, HashSet<string> installed)
        {
            var st = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
            bool shx = s.Font.Trim().EndsWith(".shx", StringComparison.OrdinalIgnoreCase);
            var fixedNames = new List<string>();
            foreach (ObjectId id in st)
            {
                var r = (TextStyleTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (r.IsShapeFile || r.IsDependent || string.IsNullOrEmpty(r.Name)) continue;
                if (s.Mode == FontFix.Missing && !Missing(db, r, installed)) continue;
                r.UpgradeOpen();
                if (shx)
                {
                    r.Font = new FontDescriptor("", false, false, 0, 0);
                    r.FileName = s.Font.Trim();
                    r.BigFontFileName = (s.BigFont ?? "").Trim();
                }
                else
                {
                    r.FileName = "";
                    r.BigFontFileName = "";
                    r.Font = new FontDescriptor(s.Font.Trim(), false, false, 0, 0);
                }
                fixedNames.Add(r.Name);
            }
            return fixedNames.Count == 0 ? "바꿀 스타일이 없습니다." : $"스타일 {fixedNames.Count}개 글꼴 변경: {string.Join(", ", fixedNames.Take(10))}";
        }

        /// <summary>글꼴이 없어 ?로 보이는 스타일인지 (트루타입은 설치 목록, SHX는 AutoCAD 찾기 경로)</summary>
        private static bool Missing(Database db, TextStyleTableRecord r, HashSet<string> installed)
        {
            if (!string.IsNullOrWhiteSpace(r.Font.TypeFace)) return installed.Count > 0 && !installed.Contains(r.Font.TypeFace.TrimStart('@'));
            bool Found(string f, FindFileHint hint)
            {
                if (string.IsNullOrWhiteSpace(f)) return true;
                try { return !string.IsNullOrEmpty(HostApplicationServices.Current.FindFile(f, db, hint)); }
                catch (Autodesk.AutoCAD.Runtime.Exception) { return false; }
            }
            var main = r.FileName ?? "";
            var hintMain = main.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || main.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase) ? FindFileHint.TrueTypeFontFile : FindFileHint.CompiledShapeFile;
            return !Found(main, hintMain) || !Found(r.BigFontFileName, FindFileHint.CompiledShapeFile);
        }

        // ── TXSTCUR 현재 문자 스타일로 ───────────────────────────────────

        [CommandMethod("DAONCAD", "TXSTCUR", CommandFlags.Modal)]
        public void SetCurrent()
        {
            while (true)
            {
                var o = new PromptEntityOptions("\n현재 문자 스타일로 할 문자 선택 [설정 변경(S)]: ") { AppendKeywordsToMessage = false };
                o.Keywords.Add("S");
                var r = Acad.Ed.GetEntity(o);
                var s = SettingsStore.Load<TxStyleCurSettings>("TXSTCUR");
                if (r.Status == PromptStatus.Keyword)
                {
                    var yn = Acad.AskYesNo("고른 문자 높이를 도면 기본 문자 높이로", s.SetHeight);
                    if (yn != null) { s.SetHeight = yn.Value; SettingsStore.Save("TXSTCUR", s); }
                    continue;
                }
                if (r.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var e = (Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                    ObjectId style = e is DBText d ? d.TextStyleId : e is MText m ? m.TextStyleId : e is Dimension dim ? dim.TextStyleId : e is MLeader ml ? ml.TextStyleId : ObjectId.Null;
                    if (style.IsNull) { Acad.Write("\n문자가 아닙니다."); continue; }
                    Acad.Db.Textstyle = style;
                    if (s.SetHeight && (e is DBText || e is MText)) Acad.Db.Textsize = TxCore.Height(e);
                    var name = ((TextStyleTableRecord)tr.GetObject(style, OpenMode.ForRead)).Name;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\n현재 문자 스타일: {name}" + (s.SetHeight ? $", 기본 높이 {Acad.Db.Textsize:0.###}" : ""));
                }
                return;
            }
        }
    }
}

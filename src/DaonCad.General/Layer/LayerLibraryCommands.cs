using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(DaonCad.General.Layer.LayerLibraryCommands))]

namespace DaonCad.General.Layer
{
    public sealed class LibrarySettings
    {
        [Setting("잠긴 레이어 객체 제외", "대상")]
        public bool SkipLocked { get; set; } = true;

        [Setting("블록 내부 객체도 적용", "대상",
            Tip = "블록 정의 안의 객체 레이어도 바꿉니다. 같은 블록을 쓰는 도면 전체가 함께 바뀝니다.")]
        public bool BlockInner { get; set; }

        [Setting("객체를 고르지 않아도 레이어 만들기", "실행", Tip = "끄면 객체를 하나 이상 골랐을 때만 레이어를 만듭니다.")]
        public bool CreateWithoutPick { get; set; }

        [Setting("적용한 레이어를 현재 레이어로", "실행")]
        public bool SetCurrent { get; set; }

        [Setting("도면 레이어 특성을 목록대로 바꾸기", "실행",
            Tip = "레이어가 이미 도면에 있고 색상 등이 목록과 다르면 목록대로 고칩니다. 끄면 도면 레이어 특성을 그대로 둡니다.")]
        public bool UpdateExisting { get; set; }

        [Setting("목록 한 번 누르면 바로 실행", "실행", Tip = "끄면 두 번 눌러야 실행합니다. 여러 개 골라 만들 때는 끄는 것이 편합니다.")]
        public bool SingleClick { get; set; }

        [Setting("색상", "특성 처리", Column = 1, Radio = true)]
        public PropMode Color { get; set; } = PropMode.Keep;

        [Setting("선종류", "특성 처리", Column = 1, Radio = true)]
        public PropMode Linetype { get; set; } = PropMode.Keep;

        [Setting("선가중치", "특성 처리", Column = 1, Radio = true)]
        public PropMode LineWeight { get; set; } = PropMode.Keep;

        [Setting("투명도", "특성 처리", Column = 1, Radio = true)]
        public PropMode Transparency { get; set; } = PropMode.Keep;

        internal LayerDb.MoveOptions Options() => new LayerDb.MoveOptions
        {
            SkipLocked = SkipLocked, BlockInner = BlockInner,
            Color = Color, Linetype = Linetype, LineWeight = LineWeight, Transparency = Transparency,
        };
    }

    /// <summary>
    /// LYSTD 표준 레이어 / LYFAV 즐겨찾기 레이어.
    /// 화면이 있으면 창을 띄워 둔 채 쓰고, 콘솔이나 CMDDIA=0이면 명령행으로 묻는다 (스크립트용).
    /// </summary>
    public sealed class LayerLibraryCommands
    {
        private static LayerLibraryWindow _std, _fav;
        private static StdLayer _pending;
        private static string _pendingCode;

        private static bool LineMode => Acad.IsConsole || Convert.ToInt32(AcApp.GetSystemVariable("CMDDIA")) == 0;

        [CommandMethod("DAONCAD", "LYSTD", CommandFlags.Modal)]
        public void Standard()
        {
            if (LineMode) { StandardLine(); return; }
            ShowWindow(false);
        }

        [CommandMethod("DAONCAD", "LYFAV", CommandFlags.Modal)]
        public void Favorite()
        {
            if (LineMode) { FavoriteLine(); return; }
            ShowWindow(true);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ShowWindow(bool fav)
        {
            var open = fav ? _fav : _std;
            if (open != null) { open.Win.Activate(); return; }
            var w = LayerLibraryWindow.Create(fav, new AcadHost(), LayerLibrary.Catalogs(), LayerLibrary.Favorites());
            w.Win.Closed += (s, e) => { if (fav) _fav = null; else _std = null; };
            if (fav) _fav = w; else _std = w;
            AcApp.ShowModelessWindow(w.Win);
        }

        /// <summary>창에서 고른 레이어를 객체에 적용 (창이 명령으로 넘겨 부른다)</summary>
        [CommandMethod("DAONCAD", "DAONLYAPPLY", CommandFlags.Modal | CommandFlags.UsePickSet | CommandFlags.NoHistory)]
        public void ApplyPending()
        {
            var l = _pending;
            var code = _pendingCode ?? "LYSTD";
            _pending = null;
            if (l == null) return;
            ApplyTo(l, code);
        }

        // ── 적용 ────────────────────────────────────────────────────────────

        /// <summary>객체를 골라 레이어를 바꾼다. 레이어가 없으면 목록 특성으로 만든다.</summary>
        internal static void ApplyTo(StdLayer l, string code)
        {
            ObjectId[] ids;
            var implied = Acad.Ed.SelectImplied();
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else
            {
                while (true)
                {
                    var kw = LayerChangeCommands.SelectWithKeywords($"'{l.Name}' 레이어로 바꿀 객체 선택", new[] { ("S", "설정 변경(S)") }, null, out ids);
                    if (kw == "S") { ShowSettings(code); continue; }
                    break;
                }
            }
            var s = SettingsStore.Load<LibrarySettings>(code);
            if ((ids == null || ids.Length == 0) && !s.CreateWithoutPick) { Acad.Write("\n고른 객체가 없습니다."); return; }

            int n = 0;
            bool made;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var id = Ensure(tr, Acad.Db, l, s.UpdateExisting, out made);
                if (ids != null && ids.Length > 0) n = LayerDb.MoveToLayer(tr, Acad.Db, ids, id, s.Options());
                if (s.SetCurrent) Acad.Db.Clayer = id;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n객체 {n}개를 '{l.Name}'(으)로 바꿨습니다." + (made ? " (레이어를 새로 만들었습니다)" : "") + (s.SetCurrent ? " 현재 레이어로 설정했습니다." : ""));
        }

        internal static void ShowSettings(string code) =>
            SettingsDialog.Show(code, code == "LYFAV" ? "즐겨찾기 레이어" : "표준 레이어",
                "레이어를 적용할 때 레이어 만들기·현재 레이어·특성 처리를 정합니다.",
                SettingsStore.Load<LibrarySettings>(code), new[] { new DialogAction("ok", "확인") });

        /// <summary>목록 특성으로 레이어를 만들거나(없으면) 맞춘다(update).</summary>
        internal static ObjectId Ensure(Transaction tr, Database db, StdLayer l, bool update, out bool created)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            created = !lt.Has(l.Name);
            LayerTableRecord rec;
            if (created)
            {
                rec = new LayerTableRecord { Name = l.Name };
                lt.UpgradeOpen();
                lt.Add(rec);
                global::DaonCad.Core.AnnotationFont.Register(tr, rec, true);
            }
            else
            {
                if (!update) return lt[l.Name];
                rec = (LayerTableRecord)tr.GetObject(lt[l.Name], OpenMode.ForWrite);
                if (rec.IsDependent) return rec.ObjectId;
            }
            var c = LayerInput.ParseColor(l.Color);
            if (c != null) rec.Color = c;
            rec.LinetypeObjectId = LayerInput.Linetype(tr, db, l.Linetype);
            var w = LayerNaming.ParseLineWeight(l.LineWeight);
            if (w.HasValue) rec.LineWeight = (LineWeight)w.Value;
            if (l.Name != "0" && l.Name != "Defpoints") rec.IsPlottable = l.Plot;
            if (l.Desc.Length > 0 || update) rec.Description = l.Desc;
            return rec.ObjectId;
        }

        internal static int Create(Database db, IEnumerable<StdLayer> layers, bool update)
        {
            int made = 0;
            using (var tr = db.TransactionManager.StartTransaction())
            {
                foreach (var l in layers)
                {
                    Ensure(tr, db, l, update, out bool c);
                    if (c) made++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            return made;
        }

        /// <summary>도면 레이어를 목록 형식으로 (색상·선종류·선가중치·플롯·설명)</summary>
        internal static StdLayer FromRecord(Transaction tr, LayerTableRecord r) => new StdLayer
        {
            Name = r.Name,
            Color = LayerInput.ColorText(r.Color),
            Linetype = LayerInput.LinetypeName(tr, r.LinetypeObjectId),
            LineWeight = (int)r.LineWeight < 0 ? "" : ((int)r.LineWeight / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture),
            Plot = r.IsPlottable,
            Desc = r.Description ?? "",
        };

        internal static List<StdLayer> PickLayers()
        {
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n레이어를 가져올 객체 선택: " });
            if (r.Status != PromptStatus.OK) return null;
            var res = new List<StdLayer>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var id in r.Value.GetObjectIds())
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    if (!seen.Add(e.Layer)) continue;
                    res.Add(FromRecord(tr, (LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForRead)));
                }
            }
            return res;
        }

        /// <summary>on / off / only(목록 레이어만 켜기) / current</summary>
        internal static void SetState(Database db, IList<StdLayer> layers, string op)
        {
            var names = new HashSet<string>(layers.Select(l => l.Name), StringComparer.OrdinalIgnoreCase);
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                if (op == "current")
                {
                    var l = layers.First();
                    db.Clayer = Ensure(tr, db, l, false, out _);
                    var rec = (LayerTableRecord)tr.GetObject(db.Clayer, OpenMode.ForWrite);
                    rec.IsOff = false;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    return;
                }
                if (op == "only" && !names.Any(lt.Has)) return;
                foreach (ObjectId id in lt)
                {
                    var rec = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    bool inList = names.Contains(rec.Name);
                    bool? on = op == "on" ? (inList ? true : (bool?)null)
                             : op == "off" ? (inList ? false : (bool?)null)
                             : inList;
                    if (on == null || rec.IsOff == !on.Value) continue;
                    if (!on.Value && id == db.Clayer) continue;   // 현재 레이어는 끄지 않음
                    rec.UpgradeOpen();
                    rec.IsOff = !on.Value;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── 명령행 (콘솔·스크립트) ────────────────────────────────────────

        private static (StdLayer layer, StdCatalog from) Lookup(string text)
        {
            var cats = LayerLibrary.Catalogs();
            foreach (var c in cats) { var l = c.Get(text); if (l != null) return (l, c); }
            var hits = cats.SelectMany(c => c.Find(text).Select(l => (l, c))).ToList();
            if (hits.Count == 1) return hits[0];
            if (hits.Count == 0) Acad.Write($"\n'{text}'에 맞는 표준 레이어가 없습니다.");
            else
            {
                Acad.Write($"\n맞는 레이어가 {hits.Count}개입니다. 이름을 정확히 적어 주세요:");
                foreach (var (l, c) in hits.Take(20)) Acad.Write($"\n  {l.Name,-16} {l.Desc}");
                if (hits.Count > 20) Acad.Write("\n  …");
            }
            return (null, null);
        }

        private static void StandardLine()
        {
            var k = Acad.AskKeyword("표준 레이어 [찾기(F)/적용(A)/만들기(M)/분야 만들기(G)/가져오기(I)/즐겨찾기 추가(V)/설정(S)] <적용>: ",
                new[] { "F", "A", "M", "G", "I", "V", "S" }, "A");
            if (k == null) return;
            switch (k)
            {
                case "F":
                {
                    var t = Acad.GetString("찾을 글자 (레이어 이름·설명): ", true);
                    if (string.IsNullOrWhiteSpace(t)) return;
                    var hits = LayerLibrary.Catalogs().SelectMany(c => c.Find(t).Select(l => (l, c))).ToList();
                    Acad.Write($"\n찾은 레이어 {hits.Count}개");
                    foreach (var (l, c) in hits.Take(40)) Acad.Write($"\n  {l.Name,-16} {l.Field}›{l.Group}  {l.Desc}  [{c.Title}]");
                    break;
                }
                case "A":
                {
                    var t = Acad.GetString("적용할 레이어 이름 또는 찾을 글자: ", true);
                    if (string.IsNullOrWhiteSpace(t)) return;
                    var (l, _) = Lookup(t.Trim());
                    if (l != null) ApplyTo(l, "LYSTD");
                    break;
                }
                case "M":
                {
                    var t = Acad.GetString("만들 레이어 이름 (쉼표로 여러 개, 와일드카드 가능): ", true);
                    if (string.IsNullOrWhiteSpace(t)) return;
                    var all = LayerLibrary.Catalogs().SelectMany(c => c.Layers).ToList();
                    var pick = all.Where(l => LayerRules.NameMatches(l.Name, t)).GroupBy(l => l.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
                    var s = SettingsStore.Load<LibrarySettings>("LYSTD");
                    int n = Create(Acad.Db, pick, s.UpdateExisting);
                    Acad.Write($"\n표준 레이어 {pick.Count}개 중 {n}개를 새로 만들었습니다.");
                    break;
                }
                case "G":
                {
                    var t = Acad.GetString("분야 또는 공종 이름 (예: 토목, 배수(우수)): ", true)?.Trim();
                    if (string.IsNullOrEmpty(t)) return;
                    var cat = LayerLibrary.Catalogs().FirstOrDefault(c => c.Layers.Any(l => Eq(l.Field, t) || Eq(l.Group, t)));
                    if (cat == null) { Acad.Write($"\n'{t}' 분야·공종이 없습니다."); return; }
                    var pick = cat.Layers.Where(l => Eq(l.Field, t) || Eq(l.Group, t)).ToList();
                    int n = Create(Acad.Db, pick, SettingsStore.Load<LibrarySettings>("LYSTD").UpdateExisting);
                    Acad.Write($"\n'{t}' 레이어 {pick.Count}개 중 {n}개를 새로 만들었습니다. [{cat.Title}]");
                    break;
                }
                case "I": ImportLine(); break;
                case "V":
                {
                    var t = Acad.GetString("즐겨찾기에 넣을 레이어 이름: ", true);
                    if (string.IsNullOrWhiteSpace(t)) return;
                    var (l, _) = Lookup(t.Trim());
                    if (l == null) return;
                    var cat = Acad.GetString("분류 이름 <기본>: ", true)?.Trim();
                    var fav = LayerLibrary.Favorites();
                    Favorites.Add(fav, string.IsNullOrEmpty(cat) ? "기본" : cat, l);
                    fav.Save();
                    Acad.Write($"\n'{l.Name}'을(를) 즐겨찾기에 넣었습니다.");
                    break;
                }
                case "S": ShowSettings("LYSTD"); break;
            }
        }

        private static bool Eq(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        /// <summary>표준 목록 가져오기: 화면이 있으면 엑셀 범위, 아니면 TSV·CSV 파일 경로</summary>
        private static void ImportLine()
        {
            List<string[]> rows = null;
            string title = null;
            if (!Acad.IsConsole && Acad.AskKeyword("가져올 곳 [엑셀(E)/파일(F)] <엑셀>: ", new[] { "E", "F" }, "E") == "E")
                rows = LayerInput.ExcelRows("표준 레이어 목록 범위 (머리글 줄 포함)");
            else
            {
                var f = Acad.PickFile("표준 레이어 목록 파일", "레이어 목록 (*.tsv;*.csv;*.txt)|*.tsv;*.csv;*.txt");
                if (f == null) return;
                rows = LayerNaming.SplitLines(System.IO.File.ReadAllText(f, System.Text.Encoding.UTF8)).ToList();
                title = System.IO.Path.GetFileNameWithoutExtension(f);
            }
            if (rows == null || rows.Count == 0) return;
            var name = Acad.GetString($"목록 이름 <{title ?? "가져온 목록"}>: ", true)?.Trim();
            if (string.IsNullOrEmpty(name)) name = title ?? "가져온 목록";
            var cat = StdCatalog.FromRows(rows, name, out int bad);
            if (cat.Layers.Count == 0) { Acad.Write("\n가져올 레이어가 없습니다."); return; }
            cat.Save(LayerLibrary.ImportPath(name));
            Acad.Write($"\n'{name}' 레이어 {cat.Layers.Count}개를 가져왔습니다." + (bad > 0 ? $" (이름이 잘못된 {bad}줄 제외)" : "") + $"\n저장: {cat.Path}");
        }

        private static void FavoriteLine()
        {
            var fav = LayerLibrary.Favorites();
            var k = Acad.AskKeyword("즐겨찾기 레이어 [적용(A)/목록(L)/추가(D)/도면에서 추가(O)/삭제(R)/분류 만들기(M)/분류 켜기(N)/분류 끄기(F)/분류만 켜기(I)/설정(S)] <적용>: ",
                new[] { "A", "L", "D", "O", "R", "M", "N", "F", "I", "S" }, "A");
            if (k == null) return;
            List<StdLayer> InCategory()
            {
                var c = Acad.GetString("분류 이름: ", true)?.Trim();
                if (string.IsNullOrEmpty(c)) return null;
                var list = fav.Layers.Where(l => Eq(l.Group, c)).ToList();
                if (list.Count == 0) Acad.Write($"\n'{c}' 분류가 없습니다.");
                return list.Count > 0 ? list : null;
            }
            switch (k)
            {
                case "A":
                {
                    var t = Acad.GetString("적용할 레이어 이름: ", true)?.Trim();
                    if (string.IsNullOrEmpty(t)) return;
                    var l = fav.Get(t);
                    if (l == null) { Acad.Write($"\n즐겨찾기에 '{t}'이(가) 없습니다."); return; }
                    ApplyTo(l, "LYFAV");
                    break;
                }
                case "L":
                    foreach (var c in Favorites.Categories(fav))
                    {
                        Acad.Write($"\n[{c}]");
                        foreach (var l in fav.Layers.Where(x => Eq(x.Group, c))) Acad.Write($"\n  {l.Name,-16} 색 {l.Color}  {l.Linetype}  {l.Desc}");
                    }
                    break;
                case "D":
                {
                    var c = Acad.GetString("분류 이름 <기본>: ", true)?.Trim();
                    var n = Acad.GetString("레이어 이름: ", true)?.Trim();
                    if (string.IsNullOrEmpty(n) || !LayerNaming.IsValid(n)) { Acad.Write("\n레이어 이름이 비었거나 쓸 수 없는 글자가 있습니다."); return; }
                    var color = Acad.GetString("색상 번호 또는 R,G,B <7>: ", true)?.Trim();
                    var lt = Acad.GetString("선종류 <Continuous>: ", true)?.Trim();
                    var desc = Acad.GetString("설명: ", true)?.Trim() ?? "";
                    var l = new StdLayer
                    {
                        Name = n,
                        Color = !string.IsNullOrEmpty(color) && LayerNaming.ParseColor(color, out _, out _, out _, out _) ? color : "7",
                        Linetype = string.IsNullOrEmpty(lt) ? "Continuous" : lt,
                        Desc = desc,
                    };
                    Favorites.Add(fav, string.IsNullOrEmpty(c) ? "기본" : c, l);
                    fav.Save();
                    Acad.Write($"\n'{n}'을(를) 즐겨찾기에 넣었습니다.");
                    break;
                }
                case "O":
                {
                    var got = PickLayers();
                    if (got == null || got.Count == 0) return;
                    var c = Acad.GetString("넣을 분류 이름 <기본>: ", true)?.Trim();
                    foreach (var l in got) Favorites.Add(fav, string.IsNullOrEmpty(c) ? "기본" : c, l);
                    fav.Save();
                    Acad.Write($"\n레이어 {got.Count}개를 즐겨찾기에 넣었습니다: {string.Join(", ", got.Select(l => l.Name))}");
                    break;
                }
                case "R":
                {
                    var t = Acad.GetString("뺄 레이어 이름: ", true)?.Trim();
                    if (string.IsNullOrEmpty(t)) return;
                    int n = fav.Layers.RemoveAll(l => Eq(l.Name, t));
                    fav.Save();
                    Acad.Write(n > 0 ? $"\n'{t}'을(를) 즐겨찾기에서 뺐습니다." : $"\n즐겨찾기에 '{t}'이(가) 없습니다.");
                    break;
                }
                case "M":
                {
                    var list = InCategory();
                    if (list == null) return;
                    int n = Create(Acad.Db, list, SettingsStore.Load<LibrarySettings>("LYFAV").UpdateExisting);
                    Acad.Write($"\n레이어 {list.Count}개 중 {n}개를 새로 만들었습니다.");
                    break;
                }
                case "N":
                case "F":
                case "I":
                {
                    var list = InCategory();
                    if (list == null) return;
                    SetState(Acad.Db, list, k == "N" ? "on" : k == "F" ? "off" : "only");
                    Acad.Write(k == "N" ? "\n분류 레이어를 켰습니다." : k == "F" ? "\n분류 레이어를 껐습니다. (현재 레이어는 제외)" : "\n분류 레이어만 켰습니다.");
                    break;
                }
                case "S": ShowSettings("LYFAV"); break;
            }
        }

        // ── LYSCV 표준 레이어 변환 ──────────────────────────────────────────

        /// <summary>
        /// LYSCV 표준 레이어 변환 — 변환표(첫 줄 = 기준 이름, 줄마다 같은 뜻의 레이어)로
        /// 도면 레이어 이름을 한 기준에서 다른 기준으로 바꾼다. 바꿀 이름이 이미 있으면 합친다.
        /// </summary>
        [CommandMethod("DAONCAD", "LYSCV", CommandFlags.Modal)]
        public void ConvertStd()
        {
            List<string[]> table;
            if (!Acad.IsConsole && Acad.AskKeyword("변환표 [엑셀(E)/파일(F)] <엑셀>: ", new[] { "E", "F" }, "E") == "E")
                table = LayerInput.ExcelRows("변환표 범위 (첫 줄 = 기준 이름)");
            else
            {
                var f = Acad.PickFile("변환표 파일", "변환표 (*.tsv;*.csv;*.txt)|*.tsv;*.csv;*.txt");
                if (f == null) return;
                table = LayerNaming.SplitLines(System.IO.File.ReadAllText(f, System.Text.Encoding.UTF8)).ToList();
            }
            if (table == null || table.Count < 2 || table[0].Length < 2) { Acad.Write("\n변환표는 첫 줄에 기준 이름이 두 개 이상, 그 아래 레이어 이름이 있어야 합니다."); return; }

            var heads = table[0].Select((h, i) => string.IsNullOrWhiteSpace(h) ? $"열{i + 1}" : h.Trim()).ToList();
            int from = PickColumn("바꿀 도면의 기준", heads, 0);
            if (from < 0) return;
            int to = PickColumn("바꿀 기준", heads, from == 0 ? 1 : 0);
            if (to < 0 || to == from) return;

            List<string> layers;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                layers = LayerAccess.Read(tr, Acad.Db).Where(l => !l.IsXref).Select(l => l.Name).ToList();
            var plan = StdConvert.Plan(table, from, to, layers);
            if (plan.Count == 0) { Acad.Write($"\n도면에 '{heads[from]}' 기준 레이어가 없습니다."); return; }

            var chosen = ListPicker.Choose($"{heads[from]} → {heads[to]} 변환할 레이어", plan.Select(p => p.from).ToList(), true,
                plan.Select(p => "→ " + p.to + (layers.Contains(p.to, StringComparer.OrdinalIgnoreCase) ? " (합침)" : "")).ToList(),
                Enumerable.Range(0, plan.Count).ToList());
            if (chosen == null || chosen.Count == 0) return;

            int renamed = 0, merged = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var i in chosen)
                    if (LayerDb.Rename(tr, Acad.Db, plan[i].from, plan[i].to, out bool m)) { if (m) merged++; else renamed++; }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n레이어 {renamed}개 이름을 바꾸고 {merged}개를 합쳤습니다. ({heads[from]} → {heads[to]})");
        }

        private static int PickColumn(string title, List<string> heads, int def)
        {
            if (Acad.IsConsole)
            {
                var t = Acad.GetString($"{title} ({string.Join(" / ", heads.Select((h, i) => $"{i + 1}={h}"))}) <{def + 1}>: ", true)?.Trim();
                if (string.IsNullOrEmpty(t)) return def;
                if (int.TryParse(t, out int n) && n >= 1 && n <= heads.Count) return n - 1;
                int j = heads.FindIndex(h => Eq(h, t));
                return j;
            }
            return ListPicker.ChooseOne(title, heads);
        }

        // ── 창에서 쓰는 도면 작업 ──────────────────────────────────────────

        private sealed class AcadHost : ILayerLibraryHost
        {
            private static Autodesk.AutoCAD.ApplicationServices.Document Doc => AcApp.DocumentManager.MdiActiveDocument;

            public HashSet<string> DrawingLayers()
            {
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (Doc == null) return set;
                using (var tr = Doc.Database.TransactionManager.StartTransaction())
                    foreach (var l in LayerAccess.Read(tr, Doc.Database)) set.Add(l.Name);
                return set;
            }

            public void Apply(StdLayer layer, string code)
            {
                if (Doc == null) return;
                _pending = layer;
                _pendingCode = code;
                Doc.SendStringToExecute("_DAONLYAPPLY ", true, false, false);
            }

            public int Create(IList<StdLayer> layers, bool update)
            {
                if (Doc == null) return 0;
                int n;
                using (Doc.LockDocument()) n = LayerLibraryCommands.Create(Doc.Database, layers, update);
                Doc.Editor.WriteMessage(update ? $"\n레이어 {layers.Count}개를 목록대로 맞췄습니다.\n" : $"\n레이어 {n}개를 만들었습니다.\n");
                return n;
            }

            public void SetState(IList<StdLayer> layers, string op)
            {
                if (Doc == null || layers.Count == 0) return;
                using (Doc.LockDocument()) LayerLibraryCommands.SetState(Doc.Database, layers, op);
                Doc.Editor.Regen();
            }

            public List<StdLayer> FromDrawing()
            {
                if (Doc == null) return null;
                Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView();
                return PickLayers();
            }

            public string ChooseColor(string current)
            {
                var c = LayerInput.AskColor(LayerInput.ParseColor(current));
                return c == null ? null : LayerInput.ColorText(c);
            }

            public IList<string> Linetypes()
            {
                var list = new List<string>();
                if (Doc != null)
                    using (var tr = Doc.Database.TransactionManager.StartTransaction())
                    {
                        var lt = (LinetypeTable)tr.GetObject(Doc.Database.LinetypeTableId, OpenMode.ForRead);
                        foreach (ObjectId id in lt)
                        {
                            var n = ((LinetypeTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name;
                            if (!n.Equals("ByLayer", StringComparison.OrdinalIgnoreCase) && !n.Equals("ByBlock", StringComparison.OrdinalIgnoreCase)) list.Add(n);
                        }
                    }
                foreach (var n in new[] { "Continuous", "CENTER", "DASHED", "HIDDEN", "PHANTOM", "DOT", "DASHDOT", "BORDER", "DIVIDE" })
                    if (!list.Contains(n, StringComparer.OrdinalIgnoreCase)) list.Add(n);
                return list;
            }

            public void ShowSettings(string code) => LayerLibraryCommands.ShowSettings(code);

            public bool SingleClick(string code) => SettingsStore.Load<LibrarySettings>(code).SingleClick;

            public List<string[]> ExcelRows() => LayerInput.ExcelRows("표준 레이어 목록 범위 (머리글 줄 포함)");

            public string PickFile() => Acad.PickFile("표준 레이어 목록 파일", "레이어 목록 (*.tsv;*.csv;*.txt)|*.tsv;*.csv;*.txt");

            public string SaveFile(string name)
            {
                var d = new System.Windows.Forms.SaveFileDialog { Title = "표준 레이어 목록 내보내기", Filter = "TSV (*.tsv)|*.tsv", FileName = name + ".tsv" };
                return d.ShowDialog() == System.Windows.Forms.DialogResult.OK ? d.FileName : null;
            }

            public void OpenFolder(string path) => System.Diagnostics.Process.Start("explorer.exe", "\"" + path + "\"");

            public void Message(string text) => Doc?.Editor.WriteMessage("\n" + text);
        }
    }
}

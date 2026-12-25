using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Vp;

[assembly: CommandClass(typeof(DaonCad.General.Xl.ExcelBlockCommands))]

namespace DaonCad.General.Xl
{
    public enum XlSpace
    {
        [Label("열었을 때 보이는 공간")] Current,
        [Label("모형")] Model,
        [Label("모든 배치")] Layouts,
        [Label("모형 + 모든 배치")] All,
        [Label("특정 배치 (이름)")] Named,
    }

    public sealed class XlAttSettings
    {
        [Setting("블록 이름 (쉼표·와일드카드 *, * = 속성 있는 모든 블록)", "블록")] public string Names { get; set; } = "*";
        [Setting("도면에서 고른 블록만 (현재 도면)", "블록")] public bool PickOnly { get; set; }
        [Setting("잠긴 레이어 블록도", "블록")] public bool Locked { get; set; } = true;
        [Setting("정렬 순서", "블록")] public VpSortOrder Sort { get; set; } = VpSortOrder.TopLeft;
        [Setting("찾을 공간", "블록")] public XlSpace Space { get; set; } = XlSpace.All;
        [Setting("배치 이름 (특정 배치일 때)", "블록")] public string LayoutName { get; set; } = "";
        [Setting("숨긴 태그도", "태그", Column = 1)] public bool Hidden { get; set; }
        [Setting("이 태그만 (쉼표, 비우면 모두)", "태그", Column = 1)] public string Tags { get; set; } = "";
        [Setting("레이어 열 추가", "추가 항목", Column = 1)] public bool LayerCol { get; set; }
        [Setting("삽입점 X·Y 열 추가", "추가 항목", Column = 1)] public bool XY { get; set; }
        [Setting("블록 이름마다 시트 나누기 (엑셀)", "추가 항목", Column = 1)] public bool SheetPerBlock { get; set; }
        [Setting("엑셀에서 미리 고른 칸·범위 사용", "엑셀", Column = 1)] public bool UseSelection { get; set; }
    }

    /// <summary>XLFRM: 도곽 찾기는 도곽 등록(FRREG) 공통 설정, 영역 문자 합치는 방법은 등록 항목마다</summary>
    public sealed class XlFrameSettings : Fr.FrameSearchSettings
    {
        [Setting("엑셀에서 미리 고른 칸에 쓰기", "엑셀", Column = 1)] public bool UseSelection { get; set; }
    }

    public enum TableUtil
    {
        [Label("문자 서식 지우기 (글꼴·색 코드)")] Strip,
        [Label("모든 행 높이")] RowHeight,
        [Label("모든 셀 문자 높이")] TextHeight,
        [Label("모든 셀 문자 폭")] WidthFactor,
    }

    /// <summary>도면 › 엑셀: 속성 블록 값(XLATT), 도곽 여러 부분 문자(XLFRM), 테이블 유틸(XLTU)</summary>
    public sealed class ExcelBlockCommands
    {
        private static readonly string[] Fixed = { "경로", "공간", "핸들", "블록", "레이어", "X", "Y" };

        // ── 공간·블록 찾기 (닫힌 도면에도 씀) ─────────────────────────────────

        private static List<(string name, ObjectId btr)> Spaces(Transaction tr, Database db, XlSpace mode, string layoutName)
        {
            var res = new List<(string, ObjectId)>();
            var dict = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
            var los = new List<Autodesk.AutoCAD.DatabaseServices.Layout>();
            foreach (DBDictionaryEntry de in dict) los.Add((Autodesk.AutoCAD.DatabaseServices.Layout)tr.GetObject(de.Value, OpenMode.ForRead));
            los = los.OrderBy(l => l.TabOrder).ToList();
            foreach (var lo in los)
            {
                bool take = mode == XlSpace.All
                    || mode == XlSpace.Model && lo.ModelType
                    || mode == XlSpace.Layouts && !lo.ModelType
                    || mode == XlSpace.Named && string.Equals(lo.LayoutName, layoutName?.Trim(), StringComparison.OrdinalIgnoreCase)
                    || mode == XlSpace.Current && (db.TileMode ? lo.ModelType : lo.BlockTableRecordId == db.CurrentSpaceId || !lo.ModelType && lo.TabSelected);
                if (take) res.Add((lo.ModelType ? "Model" : lo.LayoutName, lo.BlockTableRecordId));
            }
            if (mode == XlSpace.Current && res.Count == 0) res.Add(("Model", SymbolUtilityServices.GetBlockModelSpaceId(db)));
            return res;
        }

        private static string BlockName(Transaction tr, BlockReference br)
        {
            var id = br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord;
            return ((BlockTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name;
        }

        private static bool NameOk(string name, string patterns) =>
            (patterns ?? "*").Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).Any(p =>
                System.Text.RegularExpressions.Regex.IsMatch(name, "^" + System.Text.RegularExpressions.Regex.Escape(p).Replace(@"\*", ".*").Replace(@"\?", ".") + "$",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase));

        // ── XLATT 속성 블록 값 ↔ 엑셀 ────────────────────────────────────────

        /// <summary>설정 저장 이름 (도곽 명령 FRATT도 같은 흐름을 쓴다)</summary>
        internal static string AttCode = "XLATT";

        [CommandMethod("DAONCAD", "XLATT", CommandFlags.Session)]
        public void Attributes()
        {
            AttCode = "XLATT";
            RunAttributes();
        }

        internal void RunAttributes()
        {
            string k;
            if (!Acad.IsConsole)
            {
                k = SettingsDialog.Show(AttCode, AttCode == "XLATT" ? "속성 블록 값 엑셀 내보내기" : "속성 도곽 내용 일괄 수정",
                    "속성 블록의 값을 엑셀로 내보내고, 엑셀에서 고친 값을 다시 도면에 넣습니다. 경로·공간·핸들·블록 열은 고치지 마세요.",
                    SettingsStore.Load<XlAttSettings>(AttCode),
                    new[] { new DialogAction("E", "엑셀로 내보내기"), new DialogAction("I", "엑셀에서 가져와 고치기") });
                if (k == null) return;
            }
            else
            {
                while (true)
                {
                    k = Acad.AskKeyword("속성 블록 값 [엑셀로 내보내기(E)/엑셀에서 가져와 고치기(I)/설정(S)] <내보내기>: ", new[] { "E", "I", "S" }, "E");
                    if (k == null) return;
                    if (k != "S") break;
                    SettingsDialog.Show(AttCode, AttCode == "XLATT" ? "속성 블록 값 엑셀 내보내기" : "속성 도곽 내용 일괄 수정",
                        "속성 블록의 값을 엑셀로 내보내고, 엑셀에서 고친 값을 다시 도면에 넣습니다. 경로·공간·핸들·블록 열은 고치지 마세요.",
                        SettingsStore.Load<XlAttSettings>(AttCode), new[] { new DialogAction("ok", "확인") });
                }
            }
            if (k == "E") Export(); else Import();
        }

        private void Export()
        {
            var s = SettingsStore.Load<XlAttSettings>(AttCode);
            HashSet<ObjectId> only = null;
            List<string> files;
            if (s.PickOnly)
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n내보낼 속성 블록 선택: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") }));
                if (r.Status != PromptStatus.OK) return;
                only = new HashSet<ObjectId>(r.Value.GetObjectIds());
                files = new List<string> { Acad.Doc.Name };
            }
            else
            {
                files = DrawingBatch.AskTargets("속성 블록을 내보낼");
                if (files == null) return;
                if (files.Count == 0) files.Add(Acad.Doc.Name);
            }
            var tagsOnly = new HashSet<string>((s.Tags ?? "").Split(',').Select(x => x.Trim().ToUpperInvariant()).Where(x => x.Length > 0));
            var rows = new List<Dictionary<string, string>>();
            var tagOrder = new List<string>();
            DrawingBatch.Run(files, (db, tr) =>
            {
                var locked = s.Locked ? null : Layer.LayerDb.Locked(tr, db);
                int n = 0;
                foreach (var (space, btrId) in Spaces(tr, db, s.Space, s.LayoutName))
                {
                    var found = new List<(BlockReference br, Dictionary<string, string> row)>();
                    foreach (ObjectId id in (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead))
                    {
                        if (only != null && !only.Contains(id)) continue;
                        if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br) || br.AttributeCollection.Count == 0) continue;
                        if (locked != null && locked.Contains(br.Layer)) continue;
                        var name = BlockName(tr, br);
                        if (!NameOk(name, s.Names)) continue;
                        var row = new Dictionary<string, string>
                        {
                            ["경로"] = XlIo.DrawingPath(db),
                            ["공간"] = space, ["핸들"] = br.Handle.ToString(), ["블록"] = name,
                        };
                        if (s.LayerCol) row["레이어"] = br.Layer;
                        if (s.XY)
                        {
                            row["X"] = br.Position.X.ToString("0.###", CultureInfo.InvariantCulture);
                            row["Y"] = br.Position.Y.ToString("0.###", CultureInfo.InvariantCulture);
                        }
                        foreach (ObjectId aid in br.AttributeCollection)
                        {
                            var ar = (AttributeReference)tr.GetObject(aid, OpenMode.ForRead);
                            if (ar.Invisible && !s.Hidden) continue;
                            var tag = ar.Tag.ToUpperInvariant();
                            if (tagsOnly.Count > 0 && !tagsOnly.Contains(tag)) continue;
                            row[tag] = ar.IsMTextAttribute ? ar.MTextAttribute.Text : ar.TextString;
                            if (!tagOrder.Contains(tag)) tagOrder.Add(tag);
                        }
                        found.Add((br, row));
                    }
                    var order = VpMath.Sort(found.Select(f => (f.br.Position.X, f.br.Position.Y)).ToList(), s.Sort, 1e-6);
                    rows.AddRange(order.Select(i => found[i].row));
                    n += found.Count;
                }
                return $"속성 블록 {n}개";
            }, false);
            if (rows.Count == 0) { Acad.Write("\n내보낼 속성 블록이 없습니다."); return; }

            var head = Fixed.Where(f => f != "레이어" || s.LayerCol).Where(f => (f != "X" && f != "Y") || s.XY).ToList();
            List<string[]> Table(IEnumerable<Dictionary<string, string>> rs)
            {
                var tags = tagOrder.Where(t => rs.Any(r => r.ContainsKey(t))).ToList();
                var cols = head.Concat(tags).ToList();
                var list = new List<string[]> { cols.ToArray() };
                list.AddRange(rs.Select(r => cols.Select(c => r.TryGetValue(c, out var v) ? v : "").ToArray()));
                return list;
            }

            var k = XlIo.AskSource("내보낼 곳");
            if (k == null) return;
            if (k == "F")
            {
                var path = XlIo.AskSavePath("속성 값 저장", "속성.csv");
                if (path == null) return;
                XlIo.WriteCsv(path, Table(rows));
                Acad.Write($"\n속성 블록 {rows.Count}개를 저장했습니다: {path}");
                return;
            }
            var app = ExcelLink.GetExcel(true);
            if (app == null) return;
            var groups = s.SheetPerBlock ? rows.GroupBy(r => r["블록"]).Select(g => (g.Key, g.ToList())).ToList() : new List<(string, List<Dictionary<string, string>>)> { ("", rows) };
            dynamic wb = app.ActiveWorkbook ?? app.Workbooks.Add();
            bool first = true;
            foreach (var (name, rs) in groups)
            {
                dynamic ws;
                if (first && s.UseSelection) ws = app.ActiveSheet;
                else { ws = wb.Worksheets.Add(); if (name.Length > 0) try { ws.Name = name.Length > 31 ? name.Substring(0, 31) : name; } catch (System.Exception) { } }
                first = false;
                var data = Table(rs);
                var arr = new object[data.Count, data[0].Length];
                for (int i = 0; i < data.Count; i++) for (int j = 0; j < data[i].Length; j++) arr[i, j] = data[i][j];
                dynamic start = ws.Cells[1, 1];
                ExcelLink.Write(start, arr);
                // 고치면 안 되는 머리글·고정 열 표시
                ws.Range(ws.Cells[1, 1], ws.Cells[1, data[0].Length]).Interior.Color = 0x99FFFF;
                ws.Range(ws.Cells[2, 1], ws.Cells[data.Count, head.Count]).Interior.Color = 0xCCFFFF;
                ws.Columns.AutoFit();
            }
            ExcelLink.BackToCad();
            Acad.Write($"\n속성 블록 {rows.Count}개를 엑셀로 내보냈습니다. 노란 칸(머리글·경로·핸들 등)은 고치지 마세요.");
        }

        private void Import()
        {
            var s = SettingsStore.Load<XlAttSettings>(AttCode);
            List<string[]> data;
            var k = XlIo.AskSource("고친 속성 값");
            if (k == null) return;
            if (k == "F")
            {
                var f = Acad.PickFile("속성 값 파일", "표 파일 (*.csv;*.tsv;*.txt)|*.csv;*.tsv;*.txt");
                if (f == null) return;
                data = XlText.ParseCsv(File.ReadAllText(f, XlIo.DetectEncoding(f)));
            }
            else
            {
                var app = ExcelLink.GetExcel(false);
                if (app == null) return;
                dynamic rng;
                if (s.UseSelection) rng = app.ActiveSheet.UsedRange;
                else
                {
                    if (!ExcelLink.ChooseSheet(app)) return;
                    rng = app.ActiveSheet.UsedRange;
                }
                object[,] v = ExcelLink.Values(rng);
                data = new List<string[]>();
                for (int i = 0; i < v.GetLength(0); i++) data.Add(Enumerable.Range(0, v.GetLength(1)).Select(j => XlIo.CellString(v[i, j])).ToArray());
            }
            if (data.Count < 2) { Acad.Write("\n값이 없습니다."); return; }
            var head = data[0].Select(h => (h ?? "").Trim()).ToList();
            int pc = head.IndexOf("경로"), hc = head.IndexOf("핸들");
            if (pc < 0 || hc < 0) { Acad.Write("\n머리글에 '경로'·'핸들' 열이 없습니다. XLATT로 내보낸 표를 쓰세요."); return; }
            var tagCols = Enumerable.Range(0, head.Count).Where(i => head[i].Length > 0 && !Fixed.Contains(head[i])).ToList();
            var byFile = data.Skip(1).Where(r => r.Length > Math.Max(pc, hc) && r[pc].Trim().Length > 0)
                .GroupBy(r => r[pc].Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
            var missing = byFile.Keys.Where(f => !File.Exists(f) && !string.Equals(f, Acad.Doc.Name, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var m in missing) { Acad.Write($"\n  도면 없음: {m}"); byFile.Remove(m); }
            int changedTotal = 0;
            DrawingBatch.Run(byFile.Keys.ToList(), (db, tr) =>
            {
                if (!byFile.TryGetValue(XlIo.DrawingPath(db), out var rows)) return "표에 이 도면 줄이 없음";
                int changed = 0, lost = 0;
                foreach (var row in rows)
                {
                    ObjectId id;
                    try { id = db.GetObjectId(false, new Handle(Convert.ToInt64(row[hc].Trim(), 16)), 0); }
                    catch (System.Exception) { lost++; continue; }
                    if (id.IsNull || id.IsErased || !(tr.GetObject(id, OpenMode.ForRead) is BlockReference br)) { lost++; continue; }
                    foreach (ObjectId aid in br.AttributeCollection)
                    {
                        var ar = (AttributeReference)tr.GetObject(aid, OpenMode.ForRead);
                        int col = tagCols.FirstOrDefault(i => string.Equals(head[i], ar.Tag, StringComparison.OrdinalIgnoreCase));
                        if (!tagCols.Contains(col) || col >= row.Length) continue;
                        var v = row[col] ?? "";
                        var cur = ar.IsMTextAttribute ? ar.MTextAttribute.Text : ar.TextString;
                        if (cur == v) continue;
                        ar.UpgradeOpen();
                        if (ar.IsMTextAttribute) { var mt = ar.MTextAttribute; mt.Contents = v.Replace("\n", "\\P"); ar.MTextAttribute = mt; ar.UpdateMTextAttribute(); }
                        else { ar.TextString = v; ar.AdjustAlignment(db); }
                        changed++;
                    }
                }
                changedTotal += changed;
                return $"속성 {changed}개 고침" + (lost > 0 ? $", 블록 못 찾음 {lost}" : "");
            }, true);
            Acad.Write($"\n속성 값 {changedTotal}개를 도면에 넣었습니다. (닫힌 도면은 저장·.bak, 열린 도면은 직접 저장)");
        }

        // ── XLFRM 도곽 여러 부분 문자 → 엑셀 (도곽 등록 FRREG 공용) ───────────────

        [CommandMethod("DAONCAD", "XLFRM", CommandFlags.Session)]
        public void FrameTexts()
        {
            MigrateOldFrames();
            var k = Fr.FrameCommands.Menu<XlFrameSettings>("XLFRM", "도곽 여러 부분 문자 엑셀로",
                "등록한 도곽(FRREG)마다 항목(위치 문자·도곽 속성·속성 블록 값)을 모아 도곽 한 줄씩 엑셀·CSV로 내보냅니다.",
                "도곽 여러 부분 문자 [내보내기(E)/등록(R)/설정(S)] <내보내기>: ", new[] { "E" }, "E");
            if (k == null) return;
            var defs = Fr.FrameRegistry.LoadOrRegister();
            if (defs.Count == 0) return;
            var s = SettingsStore.Load<XlFrameSettings>("XLFRM");
            var files = DrawingBatch.AskTargets("도곽 문자를 내보낼");
            if (files == null) return;
            if (files.Count == 0) files.Add(Acad.Doc.Name);
            var titles = Fr.FrameStore.Titles(defs);
            var rows = new List<string[]> { new[] { "도면", "공간", "도곽", "번호" }.Concat(titles).ToArray() };
            DrawingBatch.Run(files, (db, tr) =>
            {
                var hits = s.Find(tr, db, defs);
                var texts = new Dictionary<ObjectId, List<Fr.FrameText>>();
                int no = 0;
                foreach (var h in hits)
                {
                    if (!texts.TryGetValue(h.Space, out var tl)) texts[h.Space] = tl = Fr.FrameFinder.Texts(tr, h.Space);
                    var row = new List<string> { Path.GetFileNameWithoutExtension(XlIo.DrawingPath(db)), h.SpaceName, h.Def.Name, (++no).ToString() };
                    foreach (var t in titles)
                    {
                        var it = h.Def.Item(t);
                        row.Add(it == null ? "" : Fr.FrameMath.Decorate(it, Fr.FrameFinder.Read(tr, h, it, tl)));
                    }
                    rows.Add(row.ToArray());
                }
                return $"도곽 {hits.Count}개";
            }, false);
            if (rows.Count == 1) { Acad.Write("\n등록한 도곽을 찾지 못했습니다."); return; }
            Fr.FrameCommands.WriteTable(rows, "도곽문자.csv", s.UseSelection, 0);
        }

        /// <summary>
        /// 0.6.0의 XLFRM 전용 등록(excel\frames.tsv: 블록·종류·제목·태그·영역)을 도곽 등록으로 옮긴다.
        /// 이미 등록된 도곽은 없는 항목만 더한다. 원본 파일은 지우지 않고 이름을 바꿔 남긴다.
        /// </summary>
        private static void MigrateOldFrames()
        {
            var env = Environment.GetEnvironmentVariable("DAONCAD_SETTINGS_DIR");
            var old = string.IsNullOrEmpty(env) ? Path.Combine(UserPrefs.Folder, "excel", "frames.tsv")
                                                : Path.Combine(Path.GetDirectoryName(env.TrimEnd('\\', '/')) ?? env, "excel", "frames.tsv");
            if (!File.Exists(old)) return;
            var defs = Fr.FrameStore.Load();
            int added = 0;
            foreach (var r in XlText.ParseCsv(File.ReadAllText(old, Encoding.UTF8)).Skip(1))
            {
                if (r.Length < 8 || r[0].Trim().Length == 0) continue;
                double D(string v) => double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : 0;
                var d = defs.FirstOrDefault(x => x.Kind == "B" && string.Equals(x.Name, r[0], StringComparison.OrdinalIgnoreCase));
                if (d == null) defs.Add(d = new Fr.FrameDef { Kind = "B", Name = r[0] });
                if (d.Item(r[2]) != null) continue;
                d.Items.Add(new Fr.FrameItem { Title = r[2], Kind = r[1] == "A" ? "A" : "W", Tag = r[3], X1 = D(r[4]), Y1 = D(r[5]), X2 = D(r[6]), Y2 = D(r[7]), Joiner = " " });
                added++;
            }
            Fr.FrameStore.Save(defs);
            var moved = old + ".옮김";
            if (File.Exists(moved)) File.Delete(moved);
            File.Move(old, moved);
            Acad.Write($"\n예전 XLFRM 등록 항목 {added}개를 도곽 등록(FRREG)으로 옮겼습니다. (원본: {Path.GetFileName(moved)})");
        }

        // ── XLTU 캐드 테이블 유틸 ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "XLTU", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void TableUtility()
        {
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n테이블 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "ACAD_TABLE") }));
            if (r.Status != PromptStatus.OK) return;
            var k = Acad.AskKeyword("테이블 유틸 [서식 지우기(F)/행 높이(R)/문자 높이(H)/문자 폭(W)] <서식 지우기>: ", new[] { "F", "R", "H", "W" }, "F");
            if (k == null) return;
            double v = 0;
            bool fit = false;
            if (k != "F")
            {
                var d = Acad.GetDouble(k == "R" ? "모든 행 높이" : k == "H" ? "모든 셀 문자 높이" : "문자 폭 비율", k == "W" ? 0.8 : (double?)null, false);
                if (d == null || d <= 0) return;
                v = d.Value;
                if (k == "W") fit = Acad.AskYesNo("셀보다 긴 문자는 폭을 더 줄여 한 줄로 맞출까요?", true) == true;
            }
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in r.Value.GetObjectIds())
                {
                    var tb = (Table)tr.GetObject(id, OpenMode.ForWrite);
                    if (k == "R") { for (int i = 0; i < tb.Rows.Count; i++) tb.Rows[i].Height = v; n++; continue; }
                    for (int i = 0; i < tb.Rows.Count; i++)
                        for (int c = 0; c < tb.Columns.Count; c++)
                        {
                            var cell = tb.Cells[i, c];
                            if (cell.IsMerged == true && (cell.GetMergeRange().TopRow != i || cell.GetMergeRange().LeftColumn != c)) continue;
                            var plain = XlText.StripMText(cell.TextString ?? "");
                            if (k == "F") { if (plain != cell.TextString) cell.TextString = plain.Replace("\n", "\\P"); }
                            else if (k == "H") cell.TextHeight = v;
                            else
                            {
                                double w = v;
                                if (fit && plain.Length > 0)
                                {
                                    var m = cell.IsMerged == true ? cell.GetMergeRange() : null;
                                    double colW = m == null ? tb.Columns[c].Width : Enumerable.Range(m.LeftColumn, m.RightColumn - m.LeftColumn + 1).Sum(j => tb.Columns[j].Width);
                                    double est = XlIo.Width(plain) * (cell.TextHeight ?? 2.5) * 0.5;   // 한글 1, 영숫자 0.5 높이 폭으로 어림
                                    double avail = colW - (cell.TextHeight ?? 2.5) * 1.5;
                                    if (est * w > avail && est > 0) w = Math.Max(0.3, avail / est);
                                }
                                cell.TextString = $"{{\\W{w.ToString("0.###", CultureInfo.InvariantCulture)};{plain.Replace("\n", "\\P")}}}";
                            }
                        }
                    tb.GenerateLayout();
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n테이블 {n}개를 고쳤습니다.");
        }
    }
}

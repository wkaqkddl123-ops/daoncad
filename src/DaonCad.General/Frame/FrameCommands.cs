using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Vp;
using DaonCad.General.Xl;

[assembly: CommandClass(typeof(DaonCad.General.Fr.FrameCommands))]

namespace DaonCad.General.Fr
{
    /// <summary>도곽 찾기 공통 설정</summary>
    public abstract class FrameSearchSettings
    {
        [Setting("찾을 공간", "도곽 찾기")] public XlSpace Space { get; set; } = XlSpace.Current;
        [Setting("배치 이름 (특정 배치일 때)", "도곽 찾기")] public string LayoutName { get; set; } = "";
        [Setting("도곽 순서", "도곽 찾기")] public VpSortOrder Order { get; set; } = VpSortOrder.TopLeft;
        [Setting("정렬 기준점", "도곽 찾기")] public FrameBasis Basis { get; set; } = FrameBasis.LeftBottom;
        [Setting("정렬 오차 (이 차이 안은 같은 줄)", "도곽 찾기")] public double Tol { get; set; } = 1;

        internal List<FrameHit> Find(Transaction tr, Database db, List<FrameDef> defs) =>
            FrameFinder.Sort(FrameFinder.Find(tr, db, defs, Space, LayoutName), Order, Basis, Tol);
    }

    public sealed class FrameTextSettings : FrameSearchSettings
    {
        [Setting("영역에 문자가 없으면 새로 쓰기", "가져오기", Column = 1)] public bool CreateMissing { get; set; } = true;
        [Setting("새 문자 높이 (도곽 기준, 0 = 영역 높이의 절반)", "가져오기", Column = 1)] public double Height { get; set; }
        [Setting("새 문자 레이어", "가져오기", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "G-SHET-TTLB";
        [Setting("새 문자 스타일", "가져오기", Column = 1, Pick = PickKind.TextStyle)] public string Style { get; set; } = "";
        [Setting("엑셀에서 미리 고른 칸·시트 사용", "엑셀", Column = 1)] public bool UseSelection { get; set; }
    }

    public enum FrameEraseKind
    {
        [Label("모든 객체")] All,
        [Label("문자만 (TEXT·MTEXT)")] Texts,
        [Label("선·폴리선만")] Lines,
        [Label("블록만")] Blocks,
        [Label("해치만")] Hatches,
    }

    public sealed class FrameEraseSettings : FrameSearchSettings
    {
        [Setting("지울 객체 종류", "지울 객체", Column = 1, Radio = true)] public FrameEraseKind Kind { get; set; } = FrameEraseKind.Texts;
        [Setting("레이어만 (쉼표, 비우면 모두)", "특성 조건", Column = 1, Pick = PickKind.Layer)] public string Layers { get; set; } = "";
        [Setting("색 번호 (0 = 모두)", "특성 조건", Column = 1)] public int Color { get; set; }
        [Setting("이 글자가 든 문자만 (쉼표)", "특성 조건", Column = 1)] public string Contains { get; set; } = "";
        [Setting("블록 이름만 (쉼표·와일드카드)", "특성 조건", Column = 1)] public string Blocks { get; set; } = "";
        [Setting("영역에 완전히 든 것만 (끄면 걸친 것도)", "특성 조건", Column = 1)] public bool InsideOnly { get; set; } = true;
    }

    public enum FrameNumberMode
    {
        [Label("머리말 + 증가 번호")] Prefix,
        [Label("엑셀·파일 목록")] List,
        [Label("사용자 글자 (?에 번호)")] Custom,
    }

    public enum FrameAlign
    {
        [Label("왼쪽")] Left,
        [Label("가운데")] Center,
        [Label("오른쪽")] Right,
    }

    public sealed class FrameNumberSettings : FrameSearchSettings
    {
        [Setting("번호 넣을 항목 (비우면 안 함)", "번호", Column = 1)] public string NumberItem { get; set; } = "도면번호";
        [Setting("번호 방식", "번호", Column = 1, Radio = true)] public FrameNumberMode Mode { get; set; } = FrameNumberMode.Prefix;
        [Setting("머리말", "번호", Column = 1)] public string Prefix { get; set; } = "";
        [Setting("시작 번호", "번호", Column = 1)] public int Start { get; set; } = 1;
        [Setting("증분", "번호", Column = 1)] public int Step { get; set; } = 1;
        [Setting("자리 수", "번호", Column = 1)] public int Digits { get; set; } = 3;
        [Setting("사용자 글자 (예: 평면도(?))", "번호", Column = 1)] public string Custom { get; set; } = "";
        [Setting("파일 이름 넣을 항목 (비우면 안 함)", "파일 이름", Column = 1)] public string FileItem { get; set; } = "";
        [Setting("전체 경로로", "파일 이름", Column = 1)] public bool FullPath { get; set; }
        [Setting("확장자 포함", "파일 이름", Column = 1)] public bool Ext { get; set; }
        [Setting("축척 넣을 항목 (비우면 안 함)", "축척", Column = 1)] public string ScaleItem { get; set; } = "";
        [Setting("도곽 축척에 곱할 배수", "축척", Column = 1)] public double ScaleMult { get; set; } = 1;
        [Setting("축척 머리말 (예: S=1:)", "축척", Column = 1)] public string ScalePrefix { get; set; } = "S=1:";
        [Setting("천 단위 쉼표", "축척", Column = 1)] public bool Thousands { get; set; }
        [Setting("문자 높이 (도곽 기준)", "문자")] public double Height { get; set; } = 3;
        [Setting("문자 폭", "문자")] public double Width { get; set; } = 1;
        [Setting("문자 각도 (도)", "문자")] public double Angle { get; set; }
        [Setting("정렬", "문자")] public FrameAlign Align { get; set; } = FrameAlign.Center;
        [Setting("문자 스타일", "문자", Pick = PickKind.TextStyle)] public string Style { get; set; } = "";
        [Setting("레이어", "문자", Pick = PickKind.Layer)] public string Layer { get; set; } = "G-SHET-TTLB";
        [Setting("영역 안 기존 문자 지우기", "문자")] public bool Replace { get; set; } = true;
    }

    public enum FrameFileCol
    {
        [Label("넣지 않음")] None,
        [Label("파일 이름만")] Name,
        [Label("전체 경로")] Full,
    }

    public sealed class FrameListSettings : FrameSearchSettings
    {
        [Setting("목록 항목 (쉼표, 비우면 등록 항목 모두)", "목록", Column = 1)] public string Items { get; set; } = "";
        [Setting("도면 번호 항목 (번호순 정렬용, 비우면 도곽 순서)", "목록", Column = 1)] public string SortItem { get; set; } = "";
        [Setting("파일 이름 열", "목록", Column = 1)] public FrameFileCol File { get; set; } = FrameFileCol.None;
        [Setting("도곽 블록 축척 열 (배수, 0 = 없음)", "목록", Column = 1)] public double ScaleMult { get; set; }
        [Setting("일련 번호 열", "목록", Column = 1)] public bool Serial { get; set; } = true;
        [Setting("표 나눌 행 수 (0 = 안 나눔)", "도면 표", Column = 1)] public int Split { get; set; }
        [Setting("문자 높이", "도면 표", Column = 1, Pick = PickKind.TextHeight)] public double Height { get; set; } = 3;
        [Setting("칸 높이 (문자 높이 ×)", "도면 표", Column = 1)] public double RowH { get; set; } = 2.2;
        [Setting("문자 스타일", "도면 표", Column = 1, Pick = PickKind.TextStyle)] public string Style { get; set; } = "";
        [Setting("문자 레이어", "도면 표", Column = 1, Pick = PickKind.Layer)] public string TextLayer { get; set; } = "G-ANNO-TEXT";
        [Setting("선 레이어", "도면 표", Column = 1, Pick = PickKind.Layer)] public string LineLayer { get; set; } = "G-SHET-TABL";
        [Setting("표 제목", "도면 표", Column = 1)] public string Title { get; set; } = "도 면 목 록 표";
        [Setting("엑셀에서 미리 고른 칸에 쓰기", "엑셀", Column = 1)] public bool UseSelection { get; set; }
    }

    public sealed class FrameNameSettings : FrameSearchSettings
    {
        [Setting("이름 만들 항목 (쉼표, 순서대로)", "이름", Column = 1)] public string Items { get; set; } = "도면번호,도면명";
        [Setting("항목 사이 글자", "이름", Column = 1)] public string Joiner { get; set; } = " ";
    }

    /// <summary>
    /// 도면 › 도곽 (1): 도곽 등록(FRREG), 도곽 문자 일괄 수정(FRTXT), 속성 도곽(FRATT), 도곽 범위 객체 삭제(FRDEL),
    /// 도면 번호 쓰기(FRNUM), 도면 목록표(FRLIST), 도면 제목으로 파일 이름(FRNAME)
    /// </summary>
    public sealed class FrameCommands
    {
        [CommandMethod("DAONCAD", "FRREG", CommandFlags.Modal)]
        public void Register() => FrameRegistry.Manage();

        /// <summary>명령 첫 질문: [실행/등록(R)/설정(S)] 반복. 실행 키워드를 돌려준다(취소 null).</summary>
        internal static string Menu<T>(string code, string title, string desc, string prompt, string[] keys, string def) where T : new()
        {
            if (!Acad.IsConsole)
            {
                while (true)
                {
                    var actions = keys.Select(k => new DialogAction(k, k == "E" ? "내보내기" : k == "I" ? "가져오기" : k == "D" ? "도면에 표" : k == "P" ? "고른 도곽만" : k == "F" ? "찾기·선택" : "실행"))
                        .Concat(new[] { new DialogAction("R", "도곽 등록") }).ToArray();
                    var k = SettingsDialog.Show(code, title, desc, SettingsStore.Load<T>(code), actions);
                    if (k == null) return null;
                    if (k == "R") { FrameRegistry.Manage(); continue; }
                    return k;
                }
            }
            while (true)
            {
                var all = keys.Concat(new[] { "R", "S" }).ToArray();
                var k = Acad.AskKeyword(prompt, all, def);
                if (k == null) return null;
                if (k == "R") { FrameRegistry.Manage(); continue; }
                if (k == "S") { SettingsDialog.Show(code, title, desc, SettingsStore.Load<T>(code), new[] { new DialogAction("ok", "확인") }); continue; }
                return k;
            }
        }

        // ── FRTXT 도곽 특정 위치 문자 일괄 수정 (엑셀·CSV) ─────────────────────

        private static readonly string[] Fixed = { "번호", "경로", "공간", "도곽", "핸들" };

        [CommandMethod("DAONCAD", "FRTXT", CommandFlags.Session)]
        public void EditTexts()
        {
            var k = Menu<FrameTextSettings>("FRTXT", "도곽 특정 위치 문자 일괄 수정",
                "등록한 도곽마다 위치 문자·속성 값을 엑셀(CSV)로 내보내고, 고친 값을 다시 도면에 넣습니다. 번호·경로·공간·도곽·핸들 열은 고치지 마세요.",
                "도곽 문자 [내보내기(E)/고친 값 가져오기(I)/등록(R)/설정(S)] <내보내기>: ", new[] { "E", "I" }, "E");
            if (k == null) return;
            var defs = FrameRegistry.LoadOrRegister();
            if (defs.Count == 0) return;
            var s = SettingsStore.Load<FrameTextSettings>("FRTXT");
            if (k == "E") ExportTexts(defs, s); else ImportTexts(defs, s);
        }

        private static void ExportTexts(List<FrameDef> defs, FrameTextSettings s)
        {
            var files = DrawingBatch.AskTargets("도곽 문자를 내보낼");
            if (files == null) return;
            if (files.Count == 0) files.Add(Acad.Doc.Name);
            var titles = FrameStore.Titles(defs);
            var rows = new List<string[]> { Fixed.Concat(titles).ToArray() };
            int no = 0;
            DrawingBatch.Run(files, (db, tr) =>
            {
                var hits = s.Find(tr, db, defs);
                var texts = new Dictionary<ObjectId, List<FrameText>>();
                foreach (var h in hits)
                {
                    if (!texts.TryGetValue(h.Space, out var list)) texts[h.Space] = list = FrameFinder.Texts(tr, h.Space);
                    var row = new List<string> { (++no).ToString(), XlIo.DrawingPath(db), h.SpaceName, h.Def.Name, h.Id.Handle.ToString() };
                    foreach (var t in titles)
                    {
                        var it = h.Def.Item(t);
                        row.Add(it == null ? "" : FrameFinder.Read(tr, h, it, list));
                    }
                    rows.Add(row.ToArray());
                }
                return $"도곽 {hits.Count}개";
            }, false);
            if (rows.Count == 1) { Acad.Write("\n등록한 도곽을 찾지 못했습니다."); return; }
            WriteTable(rows, "도곽문자.csv", s.UseSelection, Fixed.Length);
        }

        /// <summary>표를 엑셀 새 시트(고정 열 노란색) 또는 CSV로</summary>
        internal static void WriteTable(List<string[]> rows, string fileName, bool useSelection, int fixedCols)
        {
            var k = XlIo.AskSource("내보낼 곳");
            if (k == null) return;
            if (k == "F")
            {
                var path = XlIo.AskSavePath("저장", fileName);
                if (path == null) return;
                XlIo.WriteCsv(path, rows);
                Acad.Write($"\n{rows.Count - 1}줄을 저장했습니다: {path}");
                return;
            }
            dynamic start = XlIo.PickStart("첫 칸을 고르세요", useSelection, false);
            if (start == null) return;
            int cols = rows.Max(r => r.Length);
            var arr = new object[rows.Count, cols];
            for (int i = 0; i < rows.Count; i++) for (int j = 0; j < rows[i].Length; j++) arr[i, j] = rows[i][j];
            dynamic ws = start.Worksheet;
            start.Resize(rows.Count, cols).NumberFormat = "@";
            ExcelLink.Write(start, arr);
            if (fixedCols > 0)
            {
                try
                {
                    start.Resize(1, cols).Interior.Color = 0x99FFFF;
                    start.Offset(1, 0).Resize(rows.Count - 1, fixedCols).Interior.Color = 0xCCFFFF;
                    start.Resize(rows.Count, cols).Columns.AutoFit();
                }
                catch (System.Exception) { }
            }
            ExcelLink.BackToCad();
            Acad.Write($"\n엑셀에 {rows.Count - 1}줄을 썼습니다. 노란 칸은 고치지 마세요.");
        }

        /// <summary>엑셀 사용 범위(시트 고르기) 또는 CSV·TSV 파일 → 줄들</summary>
        internal static List<string[]> ReadTable(string what, bool useSelection)
        {
            var k = XlIo.AskSource(what);
            if (k == null) return null;
            if (k == "F")
            {
                var f = Acad.PickFile(what + " 파일", "표 파일 (*.csv;*.tsv;*.txt)|*.csv;*.tsv;*.txt");
                if (f == null) return null;
                return XlText.ParseCsv(File.ReadAllText(f, XlIo.DetectEncoding(f)));
            }
            var app = ExcelLink.GetExcel(false);
            if (app == null) return null;
            if (!useSelection && !ExcelLink.ChooseSheet(app)) return null;
            object[,] v = ExcelLink.Values(app.ActiveSheet.UsedRange);
            var rows = new List<string[]>();
            for (int i = 0; i < v.GetLength(0); i++) rows.Add(Enumerable.Range(0, v.GetLength(1)).Select(j => XlIo.CellString(v[i, j])).ToArray());
            return rows;
        }

        private static void ImportTexts(List<FrameDef> defs, FrameTextSettings s)
        {
            var data = ReadTable("고친 도곽 문자", s.UseSelection);
            if (data == null || data.Count < 2) return;
            var head = data[0].Select(h => (h ?? "").Trim()).ToList();
            int pc = head.IndexOf("경로"), hc = head.IndexOf("핸들");
            if (pc < 0 || hc < 0) { Acad.Write("\n머리글에 '경로'·'핸들' 열이 없습니다. FRTXT로 내보낸 표를 쓰세요."); return; }
            var cols = Enumerable.Range(0, head.Count).Where(i => head[i].Length > 0 && !Fixed.Contains(head[i])).ToList();
            var byFile = data.Skip(1).Where(r => r.Length > Math.Max(pc, hc) && r[pc].Trim().Length > 0)
                .GroupBy(r => r[pc].Trim(), StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
            foreach (var m in byFile.Keys.Where(f => !File.Exists(f) && !string.Equals(f, Acad.Doc.Name, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                Acad.Write($"\n  도면 없음: {m}");
                byFile.Remove(m);
            }
            int total = 0;
            DrawingBatch.Run(byFile.Keys.ToList(), (db, tr) =>
            {
                if (!byFile.TryGetValue(XlIo.DrawingPath(db), out var rows)) return "표에 이 도면 줄이 없음";
                int changed = 0, lost = 0;
                var texts = new Dictionary<ObjectId, List<FrameText>>();
                foreach (var row in rows)
                {
                    ObjectId id;
                    try { id = db.GetObjectId(false, new Handle(Convert.ToInt64(row[hc].Trim(), 16)), 0); }
                    catch (System.Exception) { lost++; continue; }
                    if (id.IsNull || id.IsErased || !(tr.GetObject(id, OpenMode.ForRead) is Entity e)) { lost++; continue; }
                    var h = FrameFinder.Match(tr, e, defs);
                    if (h == null) { lost++; continue; }
                    if (!texts.TryGetValue(h.Space, out var list)) texts[h.Space] = list = FrameFinder.Texts(tr, h.Space);
                    foreach (var c in cols)
                    {
                        var it = h.Def.Item(head[c]);
                        if (it == null || c >= row.Length) continue;
                        if (FrameFinder.Write(tr, h, it, list, row[c] ?? "", s.CreateMissing ? (Func<Point3d, DBText>)(p => NewText(tr, db, h, it, p, s)) : null)) changed++;
                    }
                }
                total += changed;
                return $"{changed}곳 고침" + (lost > 0 ? $", 도곽 못 찾음 {lost}" : "");
            }, true);
            Acad.Write($"\n도곽 문자 {total}곳을 고쳤습니다. (닫힌 도면은 저장·.bak, 열린 도면은 직접 저장)");
        }

        private static DBText NewText(Transaction tr, Database db, FrameHit h, FrameItem it, Point3d at, FrameTextSettings s)
        {
            double hh = (s.Height > 0 ? s.Height : Math.Abs(it.Y2 - it.Y1) * 0.5) * h.Scale;
            var t = new DBText { Height = Math.Max(1e-6, hh), HorizontalMode = TextHorizontalMode.TextCenter, VerticalMode = TextVerticalMode.TextVerticalMid };
            t.SetDatabaseDefaults(db);
            if (!string.IsNullOrWhiteSpace(s.Layer)) { Layer.LayerDb.Ensure(tr, db, s.Layer.Trim(), 7); t.Layer = s.Layer.Trim(); }
            var st = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
            if (!string.IsNullOrWhiteSpace(s.Style) && st.Has(s.Style.Trim())) t.TextStyleId = st[s.Style.Trim()];
            t.Rotation = Math.Atan2(h.M.CoordinateSystem3d.Xaxis.Y, h.M.CoordinateSystem3d.Xaxis.X);
            t.Position = at; t.AlignmentPoint = at;
            return t;
        }

        // ── FRATT 속성 도곽 내용 일괄 수정 (XLATT와 같은 흐름, 이름은 등록 도곽) ──────

        [CommandMethod("DAONCAD", "FRATT", CommandFlags.Session)]
        public void AttributeFrames()
        {
            var path = Path.Combine(SettingsStore.Folder, "FRATT.ini");
            if (!File.Exists(path))
            {
                var names = FrameStore.Load().Where(d => d.Kind == "B").Select(d => d.Name).ToList();
                var s = new XlAttSettings { Names = names.Count > 0 ? string.Join(",", names) : "*", Sort = VpSortOrder.TopLeft };
                SettingsStore.Save("FRATT", s);
            }
            ExcelBlockCommands.AttCode = "FRATT";
            try { new ExcelBlockCommands().RunAttributes(); }
            finally { ExcelBlockCommands.AttCode = "XLATT"; }
        }

        // ── FRDEL 도곽 내 특정 범위 객체 삭제 ────────────────────────────────

        [CommandMethod("DAONCAD", "FRDEL", CommandFlags.Session)]
        public void EraseInFrames()
        {
            var k = Menu<FrameEraseSettings>("FRDEL", "도곽 내 특정 범위 객체 삭제",
                "등록한 도곽 항목 영역(위치 문자 영역) 안의 객체를 조건대로 지웁니다. 닫힌 도면은 되돌릴 수 없으니 먼저 [찾기만(F)]으로 확인하세요.",
                "도곽 범위 객체 [지우기(E)/찾아서 선택만(F)/등록(R)/설정(S)] <찾아서 선택만>: ", new[] { "E", "F" }, "F");
            if (k == null) return;
            var defs = FrameRegistry.LoadOrRegister();
            var areas = defs.SelectMany(d => d.Items.Where(i => i.Kind == "W").Select(i => (d, i))).ToList();
            if (areas.Count == 0) { Acad.Write("\n등록 도곽에 위치 영역 항목이 없습니다. [등록(R)]에서 항목을 추가하세요."); return; }
            var chosen = ListPicker.Choose("지울 범위", areas.Select(a => $"{a.d.Name} › {a.i.Title}").ToList(), true);
            if (chosen == null || chosen.Count == 0) return;
            var pick = chosen.Select(i => areas[i]).ToList();
            var s = SettingsStore.Load<FrameEraseSettings>("FRDEL");
            if (k == "F")
            {
                var found = new List<ObjectId>();
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    foreach (var h in s.Find(tr, Acad.Db, defs))
                        found.AddRange(Targets(tr, h, pick, s));
                Acad.Ed.SetImpliedSelection(found.ToArray());
                Acad.Write($"\n조건에 맞는 객체 {found.Count}개를 선택했습니다. (지우지 않음)");
                return;
            }
            var files = DrawingBatch.AskTargets("범위 객체를 지울");
            if (files == null) return;
            if (files.Count == 0) files.Add(Acad.Doc.Name);
            int total = 0;
            DrawingBatch.Run(files, (db, tr) =>
            {
                int n = 0;
                foreach (var h in s.Find(tr, db, defs))
                    foreach (var id in Targets(tr, h, pick, s).Distinct())
                    {
                        tr.GetObject(id, OpenMode.ForWrite, false, true).Erase();
                        n++;
                    }
                total += n;
                return $"객체 {n}개 지움";
            }, true);
            Acad.Write($"\n객체 {total}개를 지웠습니다.");
        }

        private static IEnumerable<ObjectId> Targets(Transaction tr, FrameHit h, List<(FrameDef d, FrameItem i)> pick, FrameEraseSettings s)
        {
            var layers = new HashSet<string>((s.Layers ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
            var inv = h.M.Inverse();
            foreach (var (d, it) in pick.Where(p => p.d == h.Def))
                foreach (ObjectId id in (BlockTableRecord)tr.GetObject(h.Space, OpenMode.ForRead))
                {
                    if (id == h.Id || !(tr.GetObject(id, OpenMode.ForRead) is Entity e)) continue;
                    if (!KindOk(e, s.Kind)) continue;
                    if (layers.Count > 0 && !layers.Contains(e.Layer)) continue;
                    if (s.Color > 0 && e.ColorIndex != s.Color) continue;
                    if (!string.IsNullOrWhiteSpace(s.Contains) && !XlText.ContainsAny(FrameFinder.TextOf(e) ?? "", s.Contains)) continue;
                    if (!string.IsNullOrWhiteSpace(s.Blocks) && !(e is BlockReference br && Like(FrameFinder.EffectiveName(tr, br), s.Blocks))) continue;
                    Extents3d x;
                    try { x = e.GeometricExtents; } catch (System.Exception) { continue; }
                    var pts = new[] { x.MinPoint, x.MaxPoint, new Point3d(x.MinPoint.X, x.MaxPoint.Y, 0), new Point3d(x.MaxPoint.X, x.MinPoint.Y, 0) }.Select(p => p.TransformBy(inv)).ToList();
                    bool ok = s.InsideOnly ? pts.All(p => it.Inside(p.X, p.Y))
                        : pts.Max(p => p.X) >= Math.Min(it.X1, it.X2) && pts.Min(p => p.X) <= Math.Max(it.X1, it.X2) && pts.Max(p => p.Y) >= Math.Min(it.Y1, it.Y2) && pts.Min(p => p.Y) <= Math.Max(it.Y1, it.Y2);
                    if (ok) yield return id;
                }
        }

        private static bool KindOk(Entity e, FrameEraseKind k)
        {
            switch (k)
            {
                case FrameEraseKind.Texts: return e is DBText || e is MText;
                case FrameEraseKind.Lines: return e is Line || e is Polyline || e is Polyline2d || e is Arc;
                case FrameEraseKind.Blocks: return e is BlockReference;
                case FrameEraseKind.Hatches: return e is Hatch;
                default: return true;
            }
        }

        internal static bool Like(string name, string patterns) =>
            (patterns ?? "").Split(',').Select(p => p.Trim()).Where(p => p.Length > 0).Any(p =>
                System.Text.RegularExpressions.Regex.IsMatch(name, "^" + System.Text.RegularExpressions.Regex.Escape(p).Replace(@"\*", ".*").Replace(@"\?", ".") + "$",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase));

        // ── FRNUM 도면 번호 쓰기 ────────────────────────────────────────────

        [CommandMethod("DAONCAD", "FRNUM", CommandFlags.Modal)]
        public void Numbers()
        {
            var k = Menu<FrameNumberSettings>("FRNUM", "도면 번호 쓰기",
                "등록한 도곽 항목(위치 영역 가운데 또는 도곽 속성)에 도면 번호·파일 이름·축척을 순서대로 씁니다. 문자 높이는 도곽 기준(도곽 축척을 곱함)입니다.",
                "도면 번호 쓰기 [모든 도곽(A)/고른 도곽만(P)/등록(R)/설정(S)] <모든 도곽>: ", new[] { "A", "P" }, "A");
            if (k == null) return;
            var defs = FrameRegistry.LoadOrRegister();
            if (defs.Count == 0) return;
            var s = SettingsStore.Load<FrameNumberSettings>("FRNUM");
            List<string> list = null;
            if (!string.IsNullOrWhiteSpace(s.NumberItem) && s.Mode == FrameNumberMode.List)
            {
                var src = XlIo.Read("도면 번호 목록", false, false, false);
                if (src == null) return;
                list = new List<string>();
                for (int c = 0; c < src.Table.Cols; c++) for (int r = 0; r < src.Table.Rows; r++) if (src.Table.Cells[r, c].Text.Trim().Length > 0) list.Add(src.Table.Cells[r, c].Text.Trim());
                if (list.Count == 0) { Acad.Write("\n목록이 비었습니다."); return; }
            }
            HashSet<ObjectId> only = null;
            if (k == "P")
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n번호를 쓸 도곽 선택: " });
                if (r.Status != PromptStatus.OK) return;
                only = new HashSet<ObjectId>(r.Value.GetObjectIds());
            }
            int done = 0, skipped = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var hits = s.Find(tr, Acad.Db, defs).Where(h => only == null || only.Contains(h.Id)).ToList();
                var texts = new Dictionary<ObjectId, List<FrameText>>();
                for (int i = 0; i < hits.Count; i++)
                {
                    var h = hits[i];
                    if (!texts.TryGetValue(h.Space, out var tl)) texts[h.Space] = tl = FrameFinder.Texts(tr, h.Space);
                    bool any = false;
                    if (!string.IsNullOrWhiteSpace(s.NumberItem))
                    {
                        string v = s.Mode == FrameNumberMode.List ? (i < list.Count ? list[i] : null)
                            : FrameMath.Number(s.Prefix, s.Start, s.Step, i, s.Digits, s.Mode == FrameNumberMode.Custom ? s.Custom : null);
                        if (v != null) any |= Put(tr, h, s.NumberItem, v, s, tl);
                    }
                    if (!string.IsNullOrWhiteSpace(s.FileItem))
                    {
                        var path = Acad.Doc.Name;
                        var v = s.FullPath ? (s.Ext ? path : Path.Combine(Path.GetDirectoryName(path) ?? "", Path.GetFileNameWithoutExtension(path)))
                                           : (s.Ext ? Path.GetFileName(path) : Path.GetFileNameWithoutExtension(path));
                        any |= Put(tr, h, s.FileItem, v, s, tl);
                    }
                    if (!string.IsNullOrWhiteSpace(s.ScaleItem))
                        any |= Put(tr, h, s.ScaleItem, FrameMath.Scale(h.Scale, s.ScaleMult, s.ScalePrefix, s.Thousands), s, tl);
                    if (any) done++; else skipped++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n도곽 {done}개에 번호를 썼습니다." + (skipped > 0 ? $" (항목이 없는 도곽 {skipped}개)" : "")
                       + (list != null && list.Count < done + skipped ? $" 목록이 {list.Count}개뿐이라 나머지는 비웠습니다." : ""));
        }

        /// <summary>항목에 값 쓰기: 속성이면 속성 값, 위치면 (기존 문자 지우고) 영역 가운데에 새 문자</summary>
        private static bool Put(Transaction tr, FrameHit h, string title, string value, FrameNumberSettings s, List<FrameText> texts)
        {
            var it = h.Def.Item(title);
            if (it == null) return false;
            if (it.Kind != "W") return FrameFinder.Write(tr, h, it, texts, value) || true;
            if (s.Replace)
                foreach (var t in FrameFinder.InArea(h, it, texts).ToList())
                {
                    tr.GetObject(t.Id, OpenMode.ForWrite, false, true).Erase();
                    texts.Remove(t);
                }
            var db = h.Space.Database;
            double x = s.Align == FrameAlign.Left ? Math.Min(it.X1, it.X2) + s.Height * 0.3 : s.Align == FrameAlign.Right ? Math.Max(it.X1, it.X2) - s.Height * 0.3 : (it.X1 + it.X2) / 2;
            var at = h.ToWorld(x, (it.Y1 + it.Y2) / 2);
            var d = new DBText
            {
                TextString = value, Height = Math.Max(1e-6, s.Height * h.Scale), WidthFactor = s.Width > 0 ? s.Width : 1,
                HorizontalMode = s.Align == FrameAlign.Left ? TextHorizontalMode.TextLeft : s.Align == FrameAlign.Right ? TextHorizontalMode.TextRight : TextHorizontalMode.TextCenter,
                VerticalMode = TextVerticalMode.TextVerticalMid,
            };
            d.SetDatabaseDefaults(db);
            if (!string.IsNullOrWhiteSpace(s.Layer)) { Layer.LayerDb.Ensure(tr, db, s.Layer.Trim(), 7); d.Layer = s.Layer.Trim(); }
            var st = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
            if (!string.IsNullOrWhiteSpace(s.Style) && st.Has(s.Style.Trim())) d.TextStyleId = st[s.Style.Trim()];
            d.Rotation = Math.Atan2(h.M.CoordinateSystem3d.Xaxis.Y, h.M.CoordinateSystem3d.Xaxis.X) + s.Angle * Math.PI / 180;
            d.Position = at; d.AlignmentPoint = at;
            var space = (BlockTableRecord)tr.GetObject(h.Space, OpenMode.ForWrite);
            space.AppendEntity(d);
            global::DaonCad.Core.AnnotationFont.Register(tr, d, true);
            d.AdjustAlignment(db);
            return true;
        }

        // ── FRINC 도곽 내 속성 번호 증가 ─────────────────────────────────────

        [CommandMethod("DAONCAD", "FRINC", CommandFlags.Modal)]
        public void IncrementItems()
        {
            var k = Menu<FrameNumberSettings>("FRINC", "도곽 내 속성 번호 증가",
                "등록한 도곽 항목(속성·위치 문자)의 값에서 마지막 숫자를 지정한 만큼 올리거나 내립니다. 0 채운 자리 수는 그대로 둡니다.",
                "도곽 번호 증가 [모든 도곽(A)/고른 도곽만(P)/등록(R)/설정(S)] <모든 도곽>: ", new[] { "A", "P" }, "A");
            if (k == null) return;
            var defs = FrameRegistry.LoadOrRegister();
            var titles = FrameStore.Titles(defs);
            if (titles.Count == 0) { Acad.Write("\n등록 도곽에 항목이 없습니다."); return; }
            var ti = ListPicker.ChooseOne("번호를 바꿀 항목", titles);
            if (ti < 0) return;
            var by = Acad.Ed.GetInteger(new PromptIntegerOptions("\n더할 값 (빼려면 음수)") { AllowNone = true, DefaultValue = 1, UseDefaultValue = true });
            if (by.Status != PromptStatus.OK) return;
            HashSet<ObjectId> only = null;
            if (k == "P")
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n번호를 바꿀 도곽 선택: " });
                if (r.Status != PromptStatus.OK) return;
                only = new HashSet<ObjectId>(r.Value.GetObjectIds());
            }
            var s = SettingsStore.Load<FrameNumberSettings>("FRINC");
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var texts = new Dictionary<ObjectId, List<FrameText>>();
                foreach (var h in s.Find(tr, Acad.Db, defs).Where(h => only == null || only.Contains(h.Id)))
                {
                    var it = h.Def.Item(titles[ti]);
                    if (it == null) continue;
                    if (!texts.TryGetValue(h.Space, out var tl)) texts[h.Space] = tl = FrameFinder.Texts(tr, h.Space);
                    var cur = FrameFinder.Read(tr, h, it, tl);
                    var nv = FrameMath.Increment(cur, by.Value);
                    if (nv != cur && FrameFinder.Write(tr, h, it, tl, nv)) n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n도곽 {n}개의 '{titles[ti]}' 번호를 {(by.Value >= 0 ? "+" : "")}{by.Value} 했습니다.");
        }

        // ── FRLIST 도면 목록표 ─────────────────────────────────────────────

        [CommandMethod("DAONCAD", "FRLIST", CommandFlags.Session)]
        public void DrawingList()
        {
            var k = Menu<FrameListSettings>("FRLIST", "도면 목록표",
                "여러 도면의 도곽에서 등록 항목(도면번호·도면명 등)을 읽어 목록표를 엑셀·CSV나 도면 표로 만듭니다.",
                "도면 목록표 [엑셀·파일로(E)/도면에 표(D)/등록(R)/설정(S)] <엑셀·파일로>: ", new[] { "E", "D" }, "E");
            if (k == null) return;
            var defs = FrameRegistry.LoadOrRegister();
            if (defs.Count == 0) return;
            var s = SettingsStore.Load<FrameListSettings>("FRLIST");
            var titles = string.IsNullOrWhiteSpace(s.Items) ? FrameStore.Titles(defs)
                : s.Items.Split(',').Select(t => t.Trim()).Where(t => t.Length > 0).ToList();
            var files = DrawingBatch.AskTargets("목록을 만들");
            if (files == null) return;
            if (files.Count == 0) files.Add(Acad.Doc.Name);
            var data = new List<(Dictionary<string, string> vals, string file, double scale)>();
            DrawingBatch.Run(files, (db, tr) =>
            {
                var hits = s.Find(tr, db, defs);
                var texts = new Dictionary<ObjectId, List<FrameText>>();
                foreach (var h in hits)
                {
                    if (!texts.TryGetValue(h.Space, out var tl)) texts[h.Space] = tl = FrameFinder.Texts(tr, h.Space);
                    var vals = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var it in h.Def.Items) vals[it.Title] = FrameMath.Decorate(it, FrameFinder.Read(tr, h, it, tl));
                    data.Add((vals, XlIo.DrawingPath(db), h.Scale));
                }
                return $"도곽 {hits.Count}개";
            }, false);
            if (data.Count == 0) { Acad.Write("\n등록한 도곽을 찾지 못했습니다."); return; }
            if (!string.IsNullOrWhiteSpace(s.SortItem))
                data = data.OrderBy(d => d.vals.TryGetValue(s.SortItem.Trim(), out var v) ? v : "", Layer.LayerNaming.NaturalComparer.Instance).ToList();

            var head = new List<string>();
            if (s.Serial) head.Add("순번");
            head.AddRange(titles);
            if (s.ScaleMult > 0) head.Add("축척");
            if (s.File != FrameFileCol.None) head.Add("파일");
            var rows = new List<string[]> { head.ToArray() };
            int n = 0;
            foreach (var (vals, file, scale) in data)
            {
                var r = new List<string>();
                if (s.Serial) r.Add((++n).ToString());
                r.AddRange(titles.Select(t => vals.TryGetValue(t, out var v) ? v : ""));
                if (s.ScaleMult > 0) r.Add(FrameMath.Scale(scale, s.ScaleMult, "1:", false));
                if (s.File != FrameFileCol.None) r.Add(s.File == FrameFileCol.Full ? file : Path.GetFileName(file));
                rows.Add(r.ToArray());
            }
            if (k == "E") { WriteTable(rows, "도면목록.csv", s.UseSelection, 0); return; }
            DrawListTable(rows, s);
        }

        private static void DrawListTable(List<string[]> rows, FrameListSettings s)
        {
            var at = Acad.GetPoint("목록표 삽입점 (왼쪽 위)");
            if (at == null) return;
            var ip = at.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
            double h = s.Height;
            var head = rows[0];
            var body = rows.Skip(1).ToList();
            var widths = Enumerable.Range(0, head.Length).Select(c => Math.Max(4, rows.Max(r => c < r.Length ? XlIo.Width(r[c]) : 0) * 0.75 + 2) * h).ToList();
            double x0 = ip.X;
            int tables = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var d = new Co.CoordDraw(tr);
                foreach (var chunk in Co.CoordMath.Chunks(body, s.Split))
                {
                    bool title = !string.IsNullOrWhiteSpace(s.Title);
                    int top = title ? 2 : 1;
                    var t = new XlTable(chunk.Count + top, head.Length);
                    for (int c = 0; c < head.Length; c++) t.ColW[c] = widths[c];
                    for (int r = 0; r < t.Rows; r++) t.RowH[r] = h * s.RowH;
                    if (title) { t.Cells[0, 0].Text = s.Title; t.Merges.Add((0, 0, 0, head.Length - 1)); }
                    for (int c = 0; c < head.Length; c++) t.Cells[top - 1, c].Text = head[c];
                    for (int r = 0; r < chunk.Count; r++) for (int c = 0; c < chunk[r].Length; c++) t.Cells[r + top, c].Text = chunk[r][c];
                    t.AllBorders(true);
                    var xs = t.Xs(x0); var ys = t.Ys(ip.Y);
                    foreach (var (ax, ay, bx, by) in t.Segments(xs, ys)) d.Line(new Point3d(ax, ay, 0), new Point3d(bx, by, 0), s.LineLayer);
                    for (int r = 0; r < t.Rows; r++)
                        for (int c = 0; c < t.Cols; c++)
                        {
                            if (!t.IsOwner(r, c) || t.Cells[r, c].Text.Length == 0) continue;
                            var m = t.MergeAt(r, c);
                            d.Text(t.Cells[r, c].Text, new Point3d((xs[m.c1] + xs[m.c2 + 1]) / 2, (ys[m.r1] + ys[m.r2 + 1]) / 2, 0), h * (title && r == 0 ? 1.3 : 1), 1, s.Style, s.TextLayer);
                        }
                    x0 += t.Width + h * 4;
                    tables++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n도면 {body.Count}개 목록표를 {tables}개로 그렸습니다.");
        }

        // ── FRNAME 도면 제목으로 파일 이름 수정 ──────────────────────────────

        [CommandMethod("DAONCAD", "FRNAME", CommandFlags.Session)]
        public void RenameFiles()
        {
            var k = Menu<FrameNameSettings>("FRNAME", "도면 제목으로 파일 이름 수정",
                "도면마다 첫 도곽의 항목(예: 도면번호 + 도면명)으로 새 파일 이름을 만들어 미리 보고, 고른 도면의 파일 이름을 바꿉니다. 열려 있는 도면은 바꿀 수 없습니다.",
                "파일 이름 수정 [도면 고르기(F)/등록(R)/설정(S)] <도면 고르기>: ", new[] { "F" }, "F");
            if (k == null) return;
            var defs = FrameRegistry.LoadOrRegister();
            if (defs.Count == 0) return;
            var s = SettingsStore.Load<FrameNameSettings>("FRNAME");
            var titles = (s.Items ?? "").Split(',').Select(t => t.Trim()).Where(t => t.Length > 0).ToList();
            var files = DrawingBatch.PickDrawings();
            if (files == null || files.Count == 0) return;
            var plan = new List<(string from, string to)>();
            DrawingBatch.Run(files, (db, tr) =>
            {
                var h = s.Find(tr, db, defs).FirstOrDefault();
                if (h == null) return "도곽 없음";
                var tl = FrameFinder.Texts(tr, h.Space);
                var parts = titles.Select(t => h.Def.Item(t)).Where(it => it != null).Select(it => FrameMath.Decorate(it, FrameFinder.Read(tr, h, it, tl))).Where(v => v.Length > 0).ToList();
                if (parts.Count == 0) return "항목 값 없음";
                var name = FrameMath.SafeName(string.Join(s.Joiner ?? " ", parts));
                plan.Add((XlIo.DrawingPath(db), name));
                return "→ " + name;
            }, false);
            if (plan.Count == 0) return;
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = plan.Select(p => (p.from, to: Path.Combine(Path.GetDirectoryName(p.from) ?? "", p.to + ".dwg"))).ToList();
            var chosen = ListPicker.Choose("이름을 바꿀 도면", list.Select(p => Path.GetFileName(p.from)).ToList(), true,
                list.Select(p => "→ " + Path.GetFileName(p.to)).ToList(), Enumerable.Range(0, list.Count).ToList());
            if (chosen == null || chosen.Count == 0) return;
            var open = new HashSet<string>(Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.Cast<Autodesk.AutoCAD.ApplicationServices.Document>()
                .Select(d => Path.GetFullPath(d.Name)), StringComparer.OrdinalIgnoreCase);
            int ok = 0;
            foreach (var i in chosen)
            {
                var (from, to) = list[i];
                if (string.Equals(Path.GetFullPath(from), Path.GetFullPath(to), StringComparison.OrdinalIgnoreCase)) continue;
                if (open.Contains(Path.GetFullPath(from))) { Acad.Write($"\n  열려 있어 건너뜀: {Path.GetFileName(from)}"); continue; }
                var dir = Path.GetDirectoryName(to) ?? "";
                var baseName = Path.GetFileNameWithoutExtension(to);
                var target = to;
                for (int n = 2; File.Exists(target); n++) target = Path.Combine(dir, $"{baseName}({n}).dwg");
                try { File.Move(from, target); ok++; Acad.Write($"\n  {Path.GetFileName(from)} → {Path.GetFileName(target)}"); }
                catch (System.Exception ex) { Acad.Write($"\n  실패 {Path.GetFileName(from)}: {ex.Message}"); }
            }
            Acad.Write($"\n파일 {ok}개의 이름을 바꿨습니다.");
        }
    }
}

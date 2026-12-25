using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Layer;

[assembly: CommandClass(typeof(DaonCad.General.Xl.CadToExcelCommands))]

namespace DaonCad.General.Xl
{
    public enum XlOutAlign
    {
        [Label("도면 문자 위치대로")] Drawing,
        [Label("가운데")] Center,
        [Label("왼쪽")] Left,
        [Label("오른쪽")] Right,
        [Label("가운데, 숫자만 오른쪽")] NumbersRight,
    }

    public sealed class XlOutSettings
    {
        [Setting("문자 가로 정렬", "엑셀 표")] public XlOutAlign Align { get; set; } = XlOutAlign.Drawing;
        [Setting("블록·외부참조 안의 선·문자도 인식", "엑셀 표", Tip = "표가 블록일 때 켭니다. 큰 블록·외부참조가 범위에 있으면 느리거나 엉뚱한 칸이 생깁니다.")] public bool Blocks { get; set; }
        [Setting("행 높이·열 너비 자동 맞춤", "엑셀 표")] public bool AutoFit { get; set; } = true;
        [Setting("도면 문자 색 엑셀에 적용", "엑셀 표")] public bool Colors { get; set; }
        [Setting("병합·서식 없이 빠르게", "엑셀 표", Tip = "칸마다 서식을 넣지 않아 큰 표도 빠릅니다.")] public bool Fast { get; set; }
        [Setting("엑셀 시트 선택", "엑셀", Column = 1)] public bool ChooseSheet { get; set; }
        [Setting("엑셀에서 미리 고른 칸에 쓰기", "엑셀", Column = 1, Tip = "켜면 칸을 묻지 않고 엑셀의 지금 칸부터 씁니다.")] public bool UseSelection { get; set; }
        [Setting("도면 ↔ 엑셀 업데이트 연결", "엑셀", Column = 1)] public bool Link { get; set; } = true;
        [Setting("표 선 그리기", "테두리", Column = 1)] public bool Borders { get; set; } = true;
        [Setting("항상 바깥 테두리", "테두리", Column = 1)] public bool Outline { get; set; } = true;
        [Setting("셀 병합하지 않음", "테두리", Column = 1)] public bool NoMerge { get; set; }
        [Setting("같은 선으로 볼 오차 (0 = 자동)", "테두리", Column = 1)] public double Tol { get; set; }
    }

    public enum XlMultiMode
    {
        [Label("모두 같은 위치 (지금 영역 지정)")] SameWindow,
        [Label("모든 테이블 객체")] AllTables,
    }

    public sealed class XlMultiSettings
    {
        [Setting("표 찾는 방법", "대상", Radio = true)] public XlMultiMode Mode { get; set; } = XlMultiMode.SameWindow;
        [Setting("표 선 레이어만 (쉼표, 비우면 모두)", "대상", Pick = PickKind.Layer, Tip = "넓게 지정한 영역 안에서 이 레이어 선으로 된 표만 가져옵니다.")] public string Layers { get; set; } = "";
        [Setting("모형 대신 모든 배치에서 찾기", "대상")] public bool Layouts { get; set; }
        [Setting("블록·외부참조 안의 선·문자도 인식", "대상")] public bool Blocks { get; set; }
        [Setting("표 위에 도면 이름 쓰기", "엑셀", Column = 1)] public bool Title { get; set; } = true;
        [Setting("표 사이 빈 줄", "엑셀", Column = 1)] public int Gap { get; set; } = 1;
        [Setting("엑셀에서 미리 고른 칸에 쓰기", "엑셀", Column = 1)] public bool UseSelection { get; set; }
    }

    public enum XlWriteDir
    {
        [Label("위 → 아래 (그룹은 오른쪽으로)")] Down,
        [Label("좌 → 우 (그룹은 아래로)")] Right,
    }

    public enum XlAfter
    {
        [Label("변경 없음")] None,
        [Label("레이어 변경")] Layer,
        [Label("색상 변경")] Color,
    }

    public sealed class XlTextSettings
    {
        [Setting("문자 정렬 방식", "정렬")] public XlTextOrder Order { get; set; } = XlTextOrder.RowsTop;
        [Setting("같은 줄로 볼 오차 (문자 높이 ×)", "정렬")] public double RowTol { get; set; } = 0.5;
        [Setting("정렬점 기준 (끄면 삽입점)", "정렬")] public bool ByAlignment { get; set; }
        [Setting("엑셀 입력 방향", "엑셀", Radio = true)] public XlWriteDir Dir { get; set; } = XlWriteDir.Down;
        [Setting("그룹 자동 입력 (첫 그룹만 칸 고르기)", "엑셀")] public bool AutoGroup { get; set; } = true;
        [Setting("엑셀에서 미리 고른 칸에 쓰기", "엑셀")] public bool UseSelection { get; set; }
        [Setting("도면 ↔ 엑셀 업데이트 연결", "엑셀")] public bool Link { get; set; }
        [Setting("내보낸 문자 처리", "내보낸 뒤", Column = 1)] public XlAfter After { get; set; } = XlAfter.None;
        [Setting("레이어 (없으면 만듦)", "내보낸 뒤", Column = 1, Pick = PickKind.Layer)] public string AfterLayer { get; set; } = "XL_EXPORTED";
        [Setting("색상 번호", "내보낸 뒤", Column = 1)] public int AfterColor { get; set; } = 6;
        [Setting("이 글자가 든 문자만 (쉼표)", "거르기", Column = 1)] public string Contains { get; set; } = "";
        [Setting("숫자 문자만", "거르기", Column = 1)] public bool NumbersOnly { get; set; }
        [Setting("숫자 조건", "거르기", Column = 1)] public XlNumberCond Cond { get; set; } = XlNumberCond.Any;
        [Setting("숫자 값 1", "거르기", Column = 1)] public double A { get; set; }
        [Setting("숫자 값 2 (이상 ~ 이하)", "거르기", Column = 1)] public double B { get; set; }
        [Setting("치수·다중 지시선 문자도", "거르기", Column = 1)] public bool Dims { get; set; }
        [Setting("블록 속성 값도 (태그, 비우면 모두)", "거르기", Column = 1)] public bool Attributes { get; set; }
        [Setting("속성 태그 (쉼표)", "거르기", Column = 1)] public string Tags { get; set; } = "";
        [Setting("닫힌 경계에 걸친 문자 빼기", "거르기", Column = 1)] public bool InsideOnly { get; set; } = true;
    }

    /// <summary>도면 › 엑셀: 캐드 표 → 엑셀(XLOUT), 테이블 → 엑셀(XLTOUT), 여러 도면 표(XLMOUT), 문자 → 엑셀(XLTXT), 엑셀 값 → 문자(XLFILL)</summary>
    public sealed class CadToExcelCommands
    {
        // ── 도면에서 선·문자 모으기 ──────────────────────────────────────────

        /// <summary>선분 (선·폴리선 직선 구간, 블록 안은 펼쳐서). to = 좌표 변환(UCS 등).</summary>
        internal static List<(double x1, double y1, double x2, double y2)> Segments(Transaction tr, IEnumerable<ObjectId> ids, bool blocks, Matrix3d? to = null, Func<Entity, bool> keep = null)
        {
            var res = new List<(double, double, double, double)>();
            foreach (var id in ids) Walk((Entity)tr.GetObject(id, OpenMode.ForRead), blocks, 0, e => AddSegments(e, res, to, keep), null);
            return res;
        }

        private static void AddSegments(Entity e, List<(double, double, double, double)> res, Matrix3d? to, Func<Entity, bool> keep)
        {
            if (keep != null && !keep(e)) return;
            void Add(Point3d a, Point3d b)
            {
                if (to.HasValue) { a = a.TransformBy(to.Value); b = b.TransformBy(to.Value); }
                res.Add((a.X, a.Y, b.X, b.Y));
            }
            switch (e)
            {
                case Line l: Add(l.StartPoint, l.EndPoint); break;
                case Polyline pl:
                    for (int i = 0; i < pl.NumberOfVertices - (pl.Closed ? 0 : 1); i++)
                        if (pl.GetSegmentType(i) == SegmentType.Line)
                        {
                            var s = pl.GetLineSegmentAt(i);
                            Add(s.StartPoint, s.EndPoint);
                        }
                    break;
            }
        }

        /// <summary>객체를 돌며(블록이면 펼쳐서) 선은 onLine, 문자는 onText로</summary>
        private static void Walk(Entity e, bool blocks, int depth, Action<Entity> onLine, Action<Entity> onText)
        {
            if (e is BlockReference br && blocks && depth < 8)
            {
                if (onText != null && br.AttributeCollection.Count > 0 && br.Database != null)
                    foreach (ObjectId aid in br.AttributeCollection)
                        if (aid.GetObject(OpenMode.ForRead) is AttributeReference ar && !ar.Invisible) onText(ar);
                var parts = new DBObjectCollection();
                try { br.Explode(parts); } catch (Autodesk.AutoCAD.Runtime.Exception) { return; }
                foreach (DBObject o in parts)
                {
                    if (o is Entity pe && !(pe is AttributeDefinition)) Walk(pe, true, depth + 1, onLine, onText);
                    o.Dispose();
                }
                return;
            }
            onLine?.Invoke(e);
            onText?.Invoke(e);
        }

        internal static List<XlTextItem> Texts(Transaction tr, IEnumerable<ObjectId> ids, bool blocks, Matrix3d? to = null)
        {
            var res = new List<XlTextItem>();
            foreach (var id in ids)
                Walk((Entity)tr.GetObject(id, OpenMode.ForRead), blocks, 0, null, e =>
                {
                    var it = TextItem(e, to);
                    if (it != null) res.Add(it);
                });
            return res;
        }

        /// <summary>문자 객체 → 표 인식용 항목 (범위는 실제 모양, 못 구하면 높이로 어림)</summary>
        internal static XlTextItem TextItem(Entity e, Matrix3d? to)
        {
            string text; double h; double rot; Point3d at;
            switch (e)
            {
                case DBText d: text = d.TextString; h = d.Height; rot = d.Rotation; at = d.Position; break;
                case MText m: text = m.Text; h = m.TextHeight; rot = m.Rotation; at = m.Location; break;
                default: return null;
            }
            if (string.IsNullOrWhiteSpace(text)) return null;
            Extents3d ext;
            try { ext = e.GeometricExtents; }
            catch (System.Exception)
            {
                ext = new Extents3d(at, at + new Vector3d(h * Math.Max(1, text.Length) * 0.8, h, 0));
            }
            if (to.HasValue) ext.TransformBy(to.Value);
            double r = Math.Abs(Math.Sin(rot));
            return new XlTextItem { Text = text, MinX = ext.MinPoint.X, MinY = ext.MinPoint.Y, MaxX = ext.MaxPoint.X, MaxY = ext.MaxPoint.Y, Height = h, Vertical = r > 0.9, Tag = e.ObjectId };
        }

        /// <summary>오차: 설정값, 없으면 문자 높이의 1/10 (문자 없으면 0.01)</summary>
        private static double Tol(double set, List<XlTextItem> texts) =>
            set > 0 ? set : texts.Count > 0 ? Math.Max(1e-4, texts.Min(t => t.Height) * 0.1) : 0.01;

        /// <summary>창으로 고른 범위 밖 선은 자른다 (일부만 선택해도 그 부분 표만)</summary>
        private static List<(double, double, double, double)> Clip(List<(double x1, double y1, double x2, double y2)> segs, double minX, double minY, double maxX, double maxY)
        {
            var res = new List<(double, double, double, double)>();
            foreach (var (x1, y1, x2, y2) in segs)
            {
                if (Math.Abs(y1 - y2) < 1e-9)
                {
                    if (y1 < minY || y1 > maxY) continue;
                    double a = Math.Max(Math.Min(x1, x2), minX), b = Math.Min(Math.Max(x1, x2), maxX);
                    if (b > a) res.Add((a, y1, b, y2));
                }
                else if (Math.Abs(x1 - x2) < 1e-9)
                {
                    if (x1 < minX || x1 > maxX) continue;
                    double a = Math.Max(Math.Min(y1, y2), minY), b = Math.Min(Math.Max(y1, y2), maxY);
                    if (b > a) res.Add((x1, a, x2, b));
                }
            }
            return res;
        }

        // ── XLOUT 캐드 선·문자 표 → 엑셀 ────────────────────────────────────

        [CommandMethod("DAONCAD", "XLOUT", CommandFlags.Modal)]
        public void TableToExcel()
        {
            if (!Acad.IsConsole && SettingsDialog.Show("XLOUT", "캐드 표 엑셀로", "선과 문자로 된 표를 병합·정렬·테두리째 엑셀로 내보냅니다. 엑셀이 없으면 CSV로 저장합니다.",
                SettingsStore.Load<XlOutSettings>("XLOUT"), new[] { new DialogAction("ok", "영역 지정") }) == null) return;
            XlOutSettings s;
            Point3d? p1;
            while (true)
            {
                s = SettingsStore.Load<XlOutSettings>("XLOUT");
                var o = new PromptPointOptions("\n표 영역 한쪽 모서리 [설정(S)]: ") { AppendKeywordsToMessage = false };
                o.Keywords.Add("S");
                var r = Acad.Ed.GetPoint(o);
                if (r.Status == PromptStatus.Keyword) { ShowOut(); continue; }
                if (r.Status != PromptStatus.OK) return;
                p1 = r.Value;
                break;
            }
            var c2 = Acad.Ed.GetCorner("\n반대쪽 모서리: ", p1.Value);
            if (c2.Status != PromptStatus.OK) return;
            var sel = Acad.Ed.SelectCrossingWindow(p1.Value, c2.Value);
            if (sel.Status != PromptStatus.OK) { Acad.Write("\n영역에 객체가 없습니다."); return; }

            var ucs = Acad.Ed.CurrentUserCoordinateSystem;
            var toUcs = ucs.Inverse();
            XlTable t;
            List<XlTextItem> texts;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ids = sel.Value.GetObjectIds();
                texts = Texts(tr, ids, s.Blocks, toUcs);
                var segs = Clip(Segments(tr, ids, s.Blocks, toUcs), Math.Min(p1.Value.X, c2.Value.X), Math.Min(p1.Value.Y, c2.Value.Y), Math.Max(p1.Value.X, c2.Value.X), Math.Max(p1.Value.Y, c2.Value.Y));
                t = XlRecognize.Build(segs, texts, Tol(s.Tol, texts));
            }
            if (t == null) { Acad.Write("\n표를 찾지 못했습니다. 가로·세로 선이 두 개 이상 있어야 합니다."); return; }
            Acad.Write($"\n표 {t.Rows}행 {t.Cols}열 (병합 {t.Merges.Count}곳)");
            var linked = Output(t, "XLOUT", s.UseSelection, s.ChooseSheet, Options(s));
            if (linked != null && s.Link && !s.Fast) LinkTexts(texts, linked.Value);
        }

        private static void ShowOut() =>
            SettingsDialog.Show("XLOUT", "캐드 표 엑셀로", "선과 문자로 된 표를 병합·정렬·테두리째 엑셀로 내보냅니다. 엑셀이 없으면 CSV로 저장합니다.",
                SettingsStore.Load<XlOutSettings>("XLOUT"), new[] { new DialogAction("ok", "확인") });

        private static XlIo.WriteOptions Options(XlOutSettings s) => new XlIo.WriteOptions
        {
            Borders = s.Borders, AlwaysOutline = s.Outline, NoMerge = s.NoMerge, AutoFit = s.AutoFit, Colors = s.Colors, Fast = s.Fast,
            Align = s.Align == XlOutAlign.Center ? -4108 : s.Align == XlOutAlign.Left ? -4131 : s.Align == XlOutAlign.Right ? -4152 : -1,
            NumbersRight = s.Align == XlOutAlign.NumbersRight,
        };

        /// <summary>표를 엑셀(칸 고르기) 또는 CSV로. 엑셀이면 (통합문서, 시트, 행, 열) 반환.</summary>
        private static (string book, string sheet, int row, int col)? Output(XlTable t, string what, bool useSelection, bool chooseSheet, XlIo.WriteOptions o)
        {
            var k = XlIo.AskSource("내보낼 곳");
            if (k == null) return null;
            if (k == "F")
            {
                var path = XlIo.AskSavePath("표 저장", "표.csv");
                if (path == null) return null;
                XlIo.WriteCsv(path, XlIo.Rows(t));
                Acad.Write($"\n저장했습니다: {path}");
                return null;
            }
            dynamic start = XlIo.PickStart("표의 왼쪽 위가 될 칸을 고르세요", useSelection, chooseSheet);
            if (start == null) return null;
            XlIo.WriteTable(start, t, o);
            ExcelLink.BackToCad();
            Acad.Write($"\n엑셀 {(string)start.Worksheet.Name}!{XlText.Column((int)start.Column - 1)}{(int)start.Row}부터 썼습니다.");
            return ((string)start.Worksheet.Parent.FullName, (string)start.Worksheet.Name, (int)start.Row - 1, (int)start.Column - 1);
        }

        /// <summary>표 문자에 엑셀 칸 주소를 적는다 (블록 안 문자는 제외)</summary>
        private static void LinkTexts(List<XlTextItem> texts, (string book, string sheet, int row, int col) at)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                // 같은 칸에 문자가 여러 개면 연결하지 않는다 (엑셀 한 칸 = 문자 하나만 맞출 수 있음)
                foreach (var g in texts.Where(x => x.Row >= 0 && x.Tag is ObjectId id && !id.IsNull && id.Database == Acad.Db).GroupBy(x => (x.Row, x.Col)))
                {
                    if (g.Count() != 1) continue;
                    var e = (Entity)tr.GetObject((ObjectId)g.First().Tag, OpenMode.ForWrite);
                    XlLink.Set(tr, e, at.book, at.sheet, at.row + g.Key.Row, at.col + g.Key.Col);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── XLTOUT 캐드 테이블 → 엑셀 ────────────────────────────────────────

        [CommandMethod("DAONCAD", "XLTOUT", CommandFlags.Modal)]
        public void TableEntityToExcel()
        {
            if (!Acad.IsConsole && SettingsDialog.Show("XLOUT", "캐드 테이블 엑셀로", "선택한 테이블 객체를 병합·정렬·테두리째 엑셀로 내보냅니다.",
                SettingsStore.Load<XlOutSettings>("XLOUT"), new[] { new DialogAction("ok", "테이블 선택") }) == null) return;
            ObjectId id;
            while (true)
            {
                var o = new PromptEntityOptions("\n엑셀로 내보낼 테이블 선택 [설정(S)]: ") { AppendKeywordsToMessage = false };
                o.Keywords.Add("S");
                o.SetRejectMessage("\n테이블을 고르세요.");
                o.AddAllowedClass(typeof(Table), true);
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword) { ShowOut(); continue; }
                if (r.Status != PromptStatus.OK) return;
                id = r.ObjectId;
                break;
            }
            var s = SettingsStore.Load<XlOutSettings>("XLOUT");
            XlTable t;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                t = FromTable((Table)tr.GetObject(id, OpenMode.ForRead));
            Acad.Write($"\n테이블 {t.Rows}행 {t.Cols}열");
            var at = Output(t, "XLTOUT", s.UseSelection, s.ChooseSheet, Options(s));
            if (at != null && s.Link)
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    XlLink.Set(tr, (Entity)tr.GetObject(id, OpenMode.ForWrite), at.Value.book, at.Value.sheet, at.Value.row, at.Value.col);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
        }

        internal static XlTable FromTable(Table tb)
        {
            int rows = tb.Rows.Count, cols = tb.Columns.Count;
            var t = new XlTable(rows, cols);
            for (int r = 0; r < rows; r++) t.RowH[r] = tb.Rows[r].Height;
            for (int c = 0; c < cols; c++) t.ColW[c] = tb.Columns[c].Width;
            var seen = new HashSet<(int, int)>();
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    var cell = tb.Cells[r, c];
                    if (cell.IsMerged == true)
                    {
                        var m = cell.GetMergeRange();
                        if (seen.Add((m.TopRow, m.LeftColumn))) t.Merges.Add((m.TopRow, m.LeftColumn, m.BottomRow, m.RightColumn));
                        if (m.TopRow != r || m.LeftColumn != c) continue;
                    }
                    var x = t.Cells[r, c];
                    x.Text = XlText.StripMText(cell.TextString ?? "");
                    var a = cell.Alignment ?? CellAlignment.MiddleCenter;
                    var n = a.ToString();
                    x.H = n.EndsWith("Left") ? XlH.Left : n.EndsWith("Right") ? XlH.Right : XlH.Center;
                    x.V = n.StartsWith("Top") ? XlV.Top : n.StartsWith("Bottom") ? XlV.Bottom : XlV.Center;
                    x.FontSize = cell.TextHeight ?? 1;
                    var cc = cell.ContentColor;
                    if (cc != null && cc.ColorMethod == Autodesk.AutoCAD.Colors.ColorMethod.ByColor) x.Color = cc.Red << 16 | cc.Green << 8 | cc.Blue;
                    if (cell.IsBackgroundColorNone == false && cell.BackgroundColor != null)
                    {
                        var bc = cell.BackgroundColor.ColorValue;
                        x.Back = bc.R << 16 | bc.G << 8 | bc.B;
                    }
                }
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    var b = tb.Cells[r, c].Borders;
                    t.HLine[r, c] |= b.Top.IsVisible != false;
                    t.HLine[r + 1, c] |= b.Bottom.IsVisible != false;
                    t.VLine[r, c] |= b.Left.IsVisible != false;
                    t.VLine[r, c + 1] |= b.Right.IsVisible != false;
                }
            t.ClearInsideMerges();
            return t;
        }

        // ── XLMOUT 여러 도면의 표 → 엑셀 ────────────────────────────────────

        [CommandMethod("DAONCAD", "XLMOUT", CommandFlags.Session)]
        public void ManyToExcel()
        {
            XlMultiSettings s = SettingsStore.Load<XlMultiSettings>("XLMOUT");
            if (!Acad.IsConsole)
            {
                if (SettingsDialog.Show("XLMOUT", "여러 도면의 표 엑셀로", "도면마다 같은 위치의 선·문자 표 또는 모든 테이블 객체를 한 엑셀(또는 CSV)로 모읍니다.",
                    s, new[] { new DialogAction("ok", "실행") }) == null) return;
                s = SettingsStore.Load<XlMultiSettings>("XLMOUT");
            }
            else
            {
                while (true)
                {
                    s = SettingsStore.Load<XlMultiSettings>("XLMOUT");
                    var k = Acad.AskKeyword($"여러 도면의 표 엑셀로 — {LabelAttribute.Of(s.Mode)} [실행(R)/설정(S)] <실행>: ", new[] { "R", "S" }, "R");
                    if (k == null) return;
                    if (k == "R") break;
                    SettingsDialog.Show("XLMOUT", "여러 도면의 표 엑셀로", "도면마다 같은 위치의 선·문자 표 또는 모든 테이블 객체를 한 엑셀(또는 CSV)로 모읍니다.",
                        s, new[] { new DialogAction("ok", "확인") });
                }
            }
            (double x1, double y1, double x2, double y2) win = default;
            if (s.Mode == XlMultiMode.SameWindow)
            {
                var a = Acad.GetPoint("표 영역 한쪽 모서리 (모든 도면에서 같은 위치)");
                if (a == null) return;
                var b = Acad.Ed.GetCorner("\n반대쪽 모서리: ", a.Value);
                if (b.Status != PromptStatus.OK) return;
                var pa = a.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem); var pb = b.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                win = (Math.Min(pa.X, pb.X), Math.Min(pa.Y, pb.Y), Math.Max(pa.X, pb.X), Math.Max(pa.Y, pb.Y));
            }
            var files = DrawingBatch.AskTargets("표를 모을");
            if (files == null) return;
            if (files.Count == 0 && !string.IsNullOrEmpty(Acad.Db.Filename)) files = new List<string> { Acad.Doc.Name };

            var found = new List<(string name, XlTable table)>();
            DrawingBatch.Run(files, (db, tr) =>
            {
                var tables = Find(db, tr, s, win);
                foreach (var t in tables) found.Add((Path.GetFileNameWithoutExtension(XlIo.DrawingPath(db)), t));
                return $"표 {tables.Count}개";
            }, false);
            if (found.Count == 0) { Acad.Write("\n찾은 표가 없습니다."); return; }

            var k2 = XlIo.AskSource("내보낼 곳");
            if (k2 == null) return;
            if (k2 == "F")
            {
                var path = XlIo.AskSavePath("표 저장", "표_모음.csv");
                if (path == null) return;
                var rows = new List<string[]>();
                foreach (var (name, t) in found)
                {
                    if (s.Title) rows.Add(new[] { name });
                    rows.AddRange(XlIo.Rows(t));
                    for (int i = 0; i < s.Gap; i++) rows.Add(new string[0]);
                }
                XlIo.WriteCsv(path, rows);
                Acad.Write($"\n표 {found.Count}개를 저장했습니다: {path}");
                return;
            }
            dynamic start = XlIo.PickStart("표를 쓸 첫 칸을 고르세요", s.UseSelection, false);
            if (start == null) return;
            int row = 0;
            foreach (var (name, t) in found)
            {
                if (s.Title) { start.Offset(row, 0).Value2 = name; row++; }
                XlIo.WriteTable(start.Offset(row, 0), t, new XlIo.WriteOptions { AutoFit = false });
                row += t.Rows + Math.Max(0, s.Gap);
            }
            try { start.Worksheet.UsedRange.Columns.AutoFit(); } catch (System.Exception) { }
            ExcelLink.BackToCad();
            Acad.Write($"\n표 {found.Count}개를 엑셀에 썼습니다.");
        }

        private static List<XlTable> Find(Database db, Transaction tr, XlMultiSettings s, (double x1, double y1, double x2, double y2) win)
        {
            var spaces = new List<ObjectId>();
            if (s.Layouts)
            {
                var dict = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
                foreach (DBDictionaryEntry de in dict)
                {
                    var lo = (Autodesk.AutoCAD.DatabaseServices.Layout)tr.GetObject(de.Value, OpenMode.ForRead);
                    if (!lo.ModelType) spaces.Add(lo.BlockTableRecordId);
                }
            }
            else spaces.Add(SymbolUtilityServices.GetBlockModelSpaceId(db));

            var res = new List<XlTable>();
            var layers = new HashSet<string>((s.Layers ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
            foreach (var sp in spaces)
            {
                var btr = (BlockTableRecord)tr.GetObject(sp, OpenMode.ForRead);
                if (s.Mode == XlMultiMode.AllTables)
                {
                    foreach (ObjectId id in btr)
                        if (tr.GetObject(id, OpenMode.ForRead) is Table tb) res.Add(FromTable(tb));
                    continue;
                }
                var ids = new List<ObjectId>();
                foreach (ObjectId id in btr)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    Extents3d ext;
                    try { ext = e.GeometricExtents; } catch (System.Exception) { continue; }
                    if (ext.MaxPoint.X < win.x1 || ext.MinPoint.X > win.x2 || ext.MaxPoint.Y < win.y1 || ext.MinPoint.Y > win.y2) continue;
                    ids.Add(id);
                }
                var texts = Texts(tr, ids, s.Blocks).Where(x => x.CX >= win.x1 && x.CX <= win.x2 && x.CY >= win.y1 && x.CY <= win.y2).ToList();
                var segs = Clip(Segments(tr, ids, s.Blocks, null, layers.Count > 0 ? (Func<Entity, bool>)(e => layers.Contains(e.Layer)) : null), win.x1, win.y1, win.x2, win.y2);
                var t = XlRecognize.Build(segs, texts, Tol(0, texts));
                if (t != null) res.Add(t);
            }
            return res;
        }

        // ── XLTXT 문자 → 엑셀 ───────────────────────────────────────────────

        private sealed class Picked
        {
            public string Text;
            public double X, Y, H;
            public ObjectId Id;
        }

        [CommandMethod("DAONCAD", "XLTXT", CommandFlags.Modal)]
        public void TextsToExcel()
        {
            if (!Acad.IsConsole && SettingsDialog.Show("XLTXT", "문자를 엑셀로", "고른 문자(치수·속성 값 포함 가능)를 정렬 순서대로 엑셀에 넣습니다. 그룹마다 열(또는 행)이 됩니다.",
                SettingsStore.Load<XlTextSettings>("XLTXT"), new[] { new DialogAction("ok", "문자 선택") }) == null) return;
            var groups = new List<List<Picked>>();
            XlTextSettings s = SettingsStore.Load<XlTextSettings>("XLTXT");
            while (true)
            {
                s = SettingsStore.Load<XlTextSettings>("XLTXT");
                var kw = LayerChangeCommands.SelectWithKeywords($"그룹 {groups.Count + 1} 문자 선택 (엔터: 끝)",
                    new[] { ("B", "닫힌 경계(B)"), ("S", "설정(S)") }, null, out var ids);
                if (kw == "S")
                {
                    SettingsDialog.Show("XLTXT", "문자를 엑셀로", "고른 문자(치수·속성 값 포함 가능)를 정렬 순서대로 엑셀에 넣습니다. 그룹마다 열(또는 행)이 됩니다.",
                        s, new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (kw == "B")
                {
                    ids = InsideBoundary(s.InsideOnly);
                    if (ids == null) continue;
                }
                if (ids == null || ids.Length == 0) break;
                var g = Collect(ids, s);
                if (g.Count == 0) { Acad.Write("\n조건에 맞는 문자가 없습니다."); continue; }
                double tol = g.Average(p => p.H) * Math.Max(0.01, s.RowTol);
                var order = XlText.Sort(g.Select(p => (p.X, p.Y, p.Text)).ToList(), s.Order, tol);
                groups.Add(order.Select(i => g[i]).ToList());
                Acad.Write($"\n그룹 {groups.Count}: 문자 {g.Count}개");
            }
            if (groups.Count == 0) return;

            var k = XlIo.AskSource("내보낼 곳");
            if (k == null) return;
            bool down = s.Dir == XlWriteDir.Down;
            if (k == "F")
            {
                var path = XlIo.AskSavePath("문자 저장", "문자.csv");
                if (path == null) return;
                int n = groups.Max(g => g.Count);
                var rows = down
                    ? Enumerable.Range(0, n).Select(i => groups.Select(g => i < g.Count ? g[i].Text : "").ToArray()).ToList()
                    : groups.Select(g => g.Select(p => p.Text).ToArray()).ToList();
                XlIo.WriteCsv(path, rows);
                Acad.Write($"\n문자 {groups.Sum(g => g.Count)}개를 저장했습니다: {path}");
            }
            else
            {
                dynamic start = null;
                for (int gi = 0; gi < groups.Count; gi++)
                {
                    dynamic cell = gi == 0 || !s.AutoGroup
                        ? XlIo.PickStart($"그룹 {gi + 1} 문자를 넣을 첫 칸을 고르세요", s.UseSelection && gi == 0, false)
                        : (down ? start.Offset(0, gi) : start.Offset(gi, 0));
                    if (cell == null) return;
                    if (gi == 0) start = cell;
                    var g = groups[gi];
                    var vals = down ? new object[g.Count, 1] : new object[1, g.Count];
                    for (int i = 0; i < g.Count; i++) { if (down) vals[i, 0] = Value(g[i].Text); else vals[0, i] = Value(g[i].Text); }
                    ExcelLink.Write(cell, vals);
                    if (s.Link)
                        using (var tr = Acad.Db.TransactionManager.StartTransaction())
                        {
                            string book = cell.Worksheet.Parent.FullName, sheet = cell.Worksheet.Name;
                            int r0 = (int)cell.Row - 1, c0 = (int)cell.Column - 1;
                            for (int i = 0; i < g.Count; i++)
                                if (!g[i].Id.IsNull) XlLink.Set(tr, (Entity)tr.GetObject(g[i].Id, OpenMode.ForWrite), book, sheet, r0 + (down ? i : 0), c0 + (down ? 0 : i));
                            global::DaonCad.Core.AnnotationFont.Commit(tr);
                        }
                }
                ExcelLink.BackToCad();
                Acad.Write($"\n문자 {groups.Sum(g => g.Count)}개를 엑셀에 넣었습니다.");
            }
            AfterExport(groups.SelectMany(g => g).Where(p => !p.Id.IsNull).Select(p => p.Id).Distinct().ToList(), s);
        }

        private static object Value(string s)
        {
            var n = XlText.Number(s);
            return n != null && n.Value.ToString("G15", System.Globalization.CultureInfo.InvariantCulture) == s.Trim() ? (object)n.Value : s;
        }

        private static ObjectId[] InsideBoundary(bool insideOnly)
        {
            var o = new PromptEntityOptions("\n닫힌 경계 선택 (폴리선·원·타원): ");
            o.SetRejectMessage("\n폴리선·원·타원을 고르세요.");
            o.AddAllowedClass(typeof(Polyline), true);
            o.AddAllowedClass(typeof(Circle), true);
            o.AddAllowedClass(typeof(Ellipse), true);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status != PromptStatus.OK) return null;
            var pts = new Point3dCollection();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var c = (Curve)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                foreach (var p in Vp.VpCore.Points(c)) pts.Add(p.TransformBy(Acad.Ed.CurrentUserCoordinateSystem.Inverse()));
            }
            var sel = insideOnly ? Acad.Ed.SelectWindowPolygon(pts) : Acad.Ed.SelectCrossingPolygon(pts);
            if (sel.Status != PromptStatus.OK) { Acad.Write("\n경계 안에 객체가 없습니다. (정점이 서로 교차하면 BPOLY로 새 경계를 만드세요)"); return null; }
            return sel.Value.GetObjectIds().Where(id => id != r.ObjectId).ToArray();
        }

        private static List<Picked> Collect(ObjectId[] ids, XlTextSettings s)
        {
            var res = new List<Picked>();
            var tags = new HashSet<string>((s.Tags ?? "").Split(',').Select(x => x.Trim().ToUpperInvariant()).Where(x => x.Length > 0));
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                void Add(string text, Point3d at, double h, ObjectId id)
                {
                    text = (text ?? "").Trim();
                    if (text.Length == 0) return;
                    if (!XlText.ContainsAny(text, s.Contains)) return;
                    if (s.NumbersOnly && !XlText.NumberOk(text, s.Cond, s.A, s.B)) return;
                    var p = at.TransformBy(Acad.Ed.CurrentUserCoordinateSystem.Inverse());
                    res.Add(new Picked { Text = text, X = p.X, Y = p.Y, H = h, Id = id });
                }
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    switch (e)
                    {
                        case DBText d:
                            Add(d.TextString, s.ByAlignment && d.HorizontalMode != TextHorizontalMode.TextLeft ? d.AlignmentPoint : d.Position, d.Height, id);
                            break;
                        case MText m: Add(m.Text, m.Location, m.TextHeight, id); break;
                        case Dimension dim when s.Dims:
                            Add(DimText(dim), dim.TextPosition, dim.Dimtxt * (dim.Dimscale > 0 ? dim.Dimscale : 1), ObjectId.Null);
                            break;
                        case MLeader ml when s.Dims && ml.ContentType == ContentType.MTextContent && ml.MText != null:
                            Add(ml.MText.Text, ml.MText.Location, ml.MText.TextHeight, ObjectId.Null);
                            break;
                        case BlockReference br when s.Attributes:
                            foreach (ObjectId aid in br.AttributeCollection)
                            {
                                var ar = (AttributeReference)tr.GetObject(aid, OpenMode.ForRead);
                                if (ar.Invisible || tags.Count > 0 && !tags.Contains(ar.Tag.ToUpperInvariant())) continue;
                                Add(ar.TextString, ar.Position, ar.Height, ObjectId.Null);
                            }
                            break;
                    }
                }
            }
            return res;
        }

        /// <summary>치수에 보이는 값 (재지정 문자가 있으면 그것, &lt;&gt;는 측정값)</summary>
        private static string DimText(Dimension d)
        {
            string m;
            try { m = d.FormatMeasurement(d.Measurement, ""); }
            catch (System.Exception) { m = Math.Round(d.Measurement, Math.Max(0, d.Dimdec)).ToString(System.Globalization.CultureInfo.InvariantCulture); }
            var t = d.DimensionText;
            return XlText.StripMText(string.IsNullOrEmpty(t) ? m : t.Replace("<>", m));
        }

        private static void AfterExport(List<ObjectId> ids, XlTextSettings s)
        {
            if (s.After == XlAfter.None || ids.Count == 0) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (s.After == XlAfter.Layer) LayerDb.Ensure(tr, Acad.Db, s.AfterLayer, 6);
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    if (s.After == XlAfter.Layer) e.Layer = s.AfterLayer;
                    else e.ColorIndex = Math.Max(1, Math.Min(255, s.AfterColor));
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write(s.After == XlAfter.Layer ? $"\n내보낸 문자 {ids.Count}개를 '{s.AfterLayer}' 레이어로 옮겼습니다." : $"\n내보낸 문자 {ids.Count}개 색을 {s.AfterColor}(으)로 바꿨습니다.");
        }


        [CommandMethod("DAONCAD", "XLFILL", CommandFlags.Modal)]
        public void FillTexts()
        {
            var s = SettingsStore.Load<XlTextSettings>("XLTXT");
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n엑셀 값을 넣을 문자들 선택 (정렬은 '문자를 엑셀로' 설정): " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "TEXT,MTEXT") }));
            if (r.Status != PromptStatus.OK) return;
            var picked = Collect(r.Value.GetObjectIds(), new XlTextSettings { Order = s.Order, ByAlignment = s.ByAlignment, RowTol = s.RowTol });
            if (picked.Count == 0) return;
            double tol = picked.Average(p => p.H) * Math.Max(0.01, s.RowTol);
            var order = XlText.Sort(picked.Select(p => (p.X, p.Y, p.Text)).ToList(), s.Order, tol).Select(i => picked[i]).ToList();

            var src = XlIo.Read("문자에 넣을 값", false, s.UseSelection, false);
            if (src == null) return;
            var t = src.Table;
            var vals = new List<string>();
            if (s.Dir == XlWriteDir.Down) { for (int c = 0; c < t.Cols; c++) for (int rr = 0; rr < t.Rows; rr++) vals.Add(t.Cells[rr, c].Text); }
            else { for (int rr = 0; rr < t.Rows; rr++) for (int c = 0; c < t.Cols; c++) vals.Add(t.Cells[rr, c].Text); }
            int n = Math.Min(vals.Count, order.Count);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                for (int i = 0; i < n; i++)
                {
                    var e = (Entity)tr.GetObject(order[i].Id, OpenMode.ForWrite);
                    if (e is DBText d) { d.TextString = vals[i]; d.AdjustAlignment(Acad.Db); }
                    else if (e is MText m) m.Contents = vals[i].Replace("\n", "\\P");
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개에 엑셀 값을 넣었습니다." + (vals.Count != order.Count ? $" (문자 {order.Count}개, 값 {vals.Count}개 — 적은 쪽까지만)" : ""));
        }
    }
}

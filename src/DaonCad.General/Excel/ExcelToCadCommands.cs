using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Layer;

[assembly: CommandClass(typeof(DaonCad.General.Xl.ExcelToCadCommands))]

namespace DaonCad.General.Xl
{
    public enum TableAnchor
    {
        [Label("표 왼쪽 위")] TopLeft,
        [Label("표 오른쪽 위")] TopRight,
        [Label("표 왼쪽 아래")] BottomLeft,
        [Label("표 오른쪽 아래")] BottomRight,
        [Label("표 가운데")] Center,
    }

    public sealed class XlDrawSettings
    {
        [Setting("정밀 분석 (서식·병합·테두리, 느림)", "엑셀", Tip = "끄면 값만 빠르게 읽고 테두리는 모두 그립니다.")] public bool Detail { get; set; } = true;
        [Setting("엑셀에서 미리 고른 범위 사용", "엑셀", Tip = "켜면 범위를 묻지 않고 엑셀에서 지금 선택된 범위를 씁니다.")] public bool UseSelection { get; set; }
        [Setting("엑셀 시트 선택", "엑셀")] public bool ChooseSheet { get; set; }
        [Setting("도면 ↔ 엑셀 업데이트 연결", "엑셀", Tip = "문자에 엑셀 칸 주소를 적어 두어 XLLINK로 서로 맞출 수 있습니다.")] public bool Link { get; set; } = true;
        [Setting("문자·표 전체 축척", "엑셀")] public double Scale { get; set; } = 1;
        [Setting("삽입 기준", "엑셀")] public TableAnchor Anchor { get; set; } = TableAnchor.TopLeft;

        [Setting("문자 쓰기", "문자", Column = 1)] public bool DrawText { get; set; } = true;
        [Setting("문자 레이어", "문자", Column = 1, Pick = PickKind.Layer)] public string TextLayer { get; set; } = "G-ANNO-TEXT";
        [Setting("문자 스타일", "문자", Column = 1, Pick = PickKind.TextStyle)] public string TextStyle { get; set; } = "";
        [Setting("문자 높이", "문자", Column = 1, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 3;
        [Setting("엑셀 기준 글꼴 크기 (pt)", "문자", Column = 1, Tip = "이 글꼴 크기가 위 문자 높이가 됩니다. 11 : 3이면 16pt는 4.36.")] public double RefFont { get; set; } = 11;
        [Setting("문자 폭 비율", "문자", Column = 1)] public double WidthFactor { get; set; } = 1;
        [Setting("문자 폭을 칸 안에 맞춤", "문자", Column = 1)] public bool FitWidth { get; set; } = true;
        [Setting("선~문자 간격 (문자 높이 ×, 0 = 자동)", "문자", Column = 1)] public double Pad { get; set; }
        [Setting("두 줄 이상 줄 간격 (문자 높이 ×, 0 = 1.5)", "문자", Column = 1)] public double LineGap { get; set; }
        [Setting("문자 사이 공백 지우기", "문자", Column = 1)] public bool RemoveSpaces { get; set; }
        [Setting("엑셀 글자 색 적용", "문자", Column = 1)] public bool ExcelColor { get; set; }

        [Setting("테두리 선 그리기", "테두리")] public bool DrawLines { get; set; } = true;
        [Setting("선 레이어", "테두리", Pick = PickKind.Layer)] public string LineLayer { get; set; } = "G-SHET-TABL";
        [Setting("셀 높이", "테두리")] public XlSizeMode RowMode { get; set; } = XlSizeMode.Auto;
        [Setting("셀 높이 값 (사용자·단위·비율)", "테두리")] public double RowValue { get; set; }
        [Setting("셀 너비", "테두리")] public XlSizeMode ColMode { get; set; } = XlSizeMode.Auto;
        [Setting("셀 너비 값 (사용자·단위·비율)", "테두리")] public double ColValue { get; set; }
        [Setting("셀 너비를 도면 표 선에서 가져오기", "테두리", Tip = "실행 중 도면 표의 세로선을 골라 열 너비로 씁니다.")] public bool ColFromCad { get; set; }
        [Setting("셀 비율 (문자 높이 대비, 0 = 기본 1.333)", "테두리")] public double Ratio { get; set; }
    }

    public sealed class XlTableSettings
    {
        [Setting("정밀 분석 (서식·병합·테두리, 느림)", "엑셀")] public bool Detail { get; set; } = true;
        [Setting("엑셀에서 미리 고른 범위 사용", "엑셀")] public bool UseSelection { get; set; }
        [Setting("엑셀 시트 선택", "엑셀")] public bool ChooseSheet { get; set; }
        [Setting("도면 ↔ 엑셀 업데이트 연결", "엑셀")] public bool Link { get; set; } = true;
        [Setting("전체 축척", "엑셀")] public double Scale { get; set; } = 1;
        [Setting("레이어", "테이블", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "G-SHET-TABL";
        [Setting("문자 스타일", "테이블", Column = 1, Pick = PickKind.TextStyle)] public string TextStyle { get; set; } = "";
        [Setting("문자 높이", "테이블", Column = 1, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 3;
        [Setting("엑셀 기준 글꼴 크기 (pt)", "테이블", Column = 1)] public double RefFont { get; set; } = 11;
        [Setting("행 높이 (문자 높이 ×, 0 = 엑셀 비율)", "테이블", Column = 1)] public double RowFactor { get; set; }
        [Setting("글자·배경 색 적용", "테이블", Column = 1)] public bool Colors { get; set; } = true;
        [Setting("엑셀 테두리 반영 (없는 선 숨김)", "테이블", Column = 1)] public bool Borders { get; set; } = true;
    }

    public sealed class XlLinkSettings
    {
        [Setting("고친 문자에 구름 표시 (엑셀 → 도면)", "구름 표시")] public bool Cloud { get; set; }
        [Setting("구름 레이어", "구름 표시", Pick = PickKind.Layer)] public string CloudLayer { get; set; } = "G-SHET-REVS";
        [Setting("구름 호 크기 (문자 높이 ×)", "구름 표시")] public double Arc { get; set; } = 1;
        [Setting("구름 여유 (문자 높이 ×)", "구름 표시")] public double Margin { get; set; } = 0.5;
    }

    /// <summary>도면 › 엑셀: 엑셀 표 → 선·문자 표(XLCAD), 캐드 테이블(XLTBL), 도면 ↔ 엑셀 업데이트(XLLINK)</summary>
    public sealed class ExcelToCadCommands
    {
        // ── XLCAD 엑셀 표 → 선·문자 표 ──────────────────────────────────────

        [CommandMethod("DAONCAD", "XLCAD", CommandFlags.Modal)]
        public void ExcelToLines()
        {
            var s = SettingsStore.Load<XlDrawSettings>("XLCAD");
            if (SettingsDialog.Show("XLCAD", "엑셀 표 캐드로", "엑셀 표를 행 높이·열 너비·병합·테두리·정렬대로 선과 문자로 그립니다. 엑셀이 없으면 CSV·TSV 파일도 됩니다.",
                    s, new[] { new DialogAction("go", "실행") }) == null) return;
            var src = XlIo.Read("캐드로 가져올 엑셀 표", s.Detail, s.UseSelection, s.ChooseSheet);
            if (src == null) return;
            var keepCols = Enumerable.Range(0, src.Table.Cols).Where(c => !src.Table.ColHidden[c]).ToList();
            var keepRows = Enumerable.Range(0, src.Table.Rows).Where(r => !src.Table.RowHidden[r]).ToList();
            var t = src.Table.Compact();
            var chars = keepCols.Select(c => src.ColChars[c]).ToArray();

            double sc = s.Scale > 0 ? s.Scale : 1, h = s.TextHeight * sc;
            for (int r = 0; r < t.Rows; r++) t.RowH[r] = XlSize.Convert(t.RowH[r], t.RowH[r], s.RowMode, s.TextHeight, s.RefFont, s.Ratio, s.RowValue) * (s.RowMode == XlSizeMode.Fixed || s.RowMode == XlSizeMode.Excel ? 1 : sc);
            for (int c = 0; c < t.Cols; c++) t.ColW[c] = XlSize.Convert(t.ColW[c], chars[c], s.ColMode, s.TextHeight, s.RefFont, s.Ratio, s.ColValue) * (s.ColMode == XlSizeMode.Fixed || s.ColMode == XlSizeMode.Excel ? 1 : sc);
            if (s.ColFromCad && !ColumnsFromDrawing(t)) return;

            var p = Acad.GetPoint($"표 삽입점 ({LabelAttribute.Of(s.Anchor)})");
            if (p == null) return;
            var ip = p.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
            double w = t.Width, ht = t.Height;
            double x0 = ip.X - (s.Anchor == TableAnchor.TopRight || s.Anchor == TableAnchor.BottomRight ? w : s.Anchor == TableAnchor.Center ? w / 2 : 0);
            double y0 = ip.Y + (s.Anchor == TableAnchor.BottomLeft || s.Anchor == TableAnchor.BottomRight ? ht : s.Anchor == TableAnchor.Center ? ht / 2 : 0);
            var xs = t.Xs(x0); var ys = t.Ys(y0);

            int lines = 0, texts = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                if (s.DrawLines)
                {
                    LayerDb.Ensure(tr, Acad.Db, s.LineLayer, 7);
                    foreach (var (ax, ay, bx, by) in t.Segments(xs, ys))
                    {
                        var l = new Line(new Point3d(ax, ay, 0), new Point3d(bx, by, 0));
                        l.SetDatabaseDefaults(Acad.Db);
                        l.Layer = s.LineLayer;
                        space.AppendEntity(l);
                        global::DaonCad.Core.AnnotationFont.Register(tr, l, true);
                        lines++;
                    }
                }
                if (s.DrawText)
                {
                    LayerDb.Ensure(tr, Acad.Db, s.TextLayer, 7);
                    var style = StyleId(tr, s.TextStyle);
                    bool link = s.Link && src.Sheet.Length > 0;
                    for (int r = 0; r < t.Rows; r++)
                        for (int c = 0; c < t.Cols; c++)
                        {
                            if (!t.IsOwner(r, c)) continue;
                            var cell = t.Cells[r, c];
                            var text = s.RemoveSpaces ? cell.Text.Replace(" ", "") : cell.Text;
                            if (text.Trim().Length == 0) continue;
                            var m = t.MergeAt(r, c);
                            var box = (xs[m.c1], ys[m.r2 + 1], xs[m.c2 + 1], ys[m.r1]);
                            double th = s.Detail ? cell.FontSize * s.TextHeight / Math.Max(s.RefFont, 1e-9) * sc : h;
                            foreach (var e in CellTexts(text, cell, box, th, s, style))
                            {
                                e.SetDatabaseDefaults(Acad.Db);
                                e.Layer = s.TextLayer;
                                if (!style.IsNull) e.TextStyleId = style;
                                if (s.ExcelColor && cell.Color.HasValue)
                                    e.Color = Color.FromRgb((byte)(cell.Color.Value >> 16), (byte)(cell.Color.Value >> 8 & 0xFF), (byte)(cell.Color.Value & 0xFF));
                                space.AppendEntity(e);
                                global::DaonCad.Core.AnnotationFont.Register(tr, e, true);
                                e.AdjustAlignment(Acad.Db);
                                if (s.FitWidth) Fit(e, box.Item3 - box.Item1, Pad(s, th));
                                if (link) XlLink.Set(tr, e, src.Book, src.Sheet, src.Row0 + keepRows[r], src.Col0 + keepCols[c]);
                                texts++;
                            }
                        }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n표 {t.Rows}행 {t.Cols}열을 그렸습니다: 선 {lines}개, 문자 {texts}개 (크기 {Acad.Fmt(w, 2)} × {Acad.Fmt(ht, 2)})");
        }

        private static double Pad(XlDrawSettings s, double th) => s.Pad > 0 ? s.Pad * th : th * 0.6;

        /// <summary>한 칸의 문자들 (여러 줄이면 줄마다 문자 하나)</summary>
        private static IEnumerable<DBText> CellTexts(string text, XlCell cell, (double x1, double y1, double x2, double y2) box, double th, XlDrawSettings s, ObjectId style)
        {
            var lines = text.Replace("\r", "").Split('\n');
            double gap = th * (s.LineGap > 0 ? s.LineGap : 1.5), pad = Pad(s, th);
            double total = gap * (lines.Length - 1);
            double cx = (box.x1 + box.x2) / 2, cy = (box.y1 + box.y2) / 2;
            if (cell.Vertical)
            {
                var v = new DBText { TextString = string.Join(" ", lines), Height = th, Rotation = Math.PI / 2, WidthFactor = s.WidthFactor,
                    HorizontalMode = TextHorizontalMode.TextCenter, VerticalMode = TextVerticalMode.TextVerticalMid };
                v.AlignmentPoint = new Point3d(cx, cy, 0);
                v.Position = v.AlignmentPoint;
                yield return v;
                yield break;
            }
            double first = cell.V == XlV.Top ? box.y2 - pad - th / 2 : cell.V == XlV.Bottom ? box.y1 + pad + th / 2 + total : cy + total / 2;
            var h = cell.H == XlH.General ? (cell.IsNumber ? XlH.Right : XlH.Left) : cell.H;
            double x = h == XlH.Left ? box.x1 + pad : h == XlH.Right ? box.x2 - pad : cx;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Length == 0) continue;
                var d = new DBText
                {
                    TextString = lines[i], Height = th, WidthFactor = s.WidthFactor > 0 ? s.WidthFactor : 1,
                    HorizontalMode = h == XlH.Left ? TextHorizontalMode.TextLeft : h == XlH.Right ? TextHorizontalMode.TextRight : TextHorizontalMode.TextCenter,
                    VerticalMode = TextVerticalMode.TextVerticalMid,
                };
                d.AlignmentPoint = new Point3d(x, first - i * gap, 0);
                d.Position = d.AlignmentPoint;
                yield return d;
            }
        }

        /// <summary>문자가 칸 너비를 넘으면 폭 비율을 줄인다</summary>
        private static void Fit(DBText e, double cellW, double pad)
        {
            try
            {
                var ext = e.GeometricExtents;
                double w = ext.MaxPoint.X - ext.MinPoint.X, avail = cellW - pad * 2;
                if (w > avail && avail > 0 && w > 0)
                {
                    e.WidthFactor = Math.Max(0.1, e.WidthFactor * avail / w);
                    e.AdjustAlignment(e.Database);
                }
            }
            catch (Autodesk.AutoCAD.Runtime.Exception) { }
        }

        internal static ObjectId StyleId(Transaction tr, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return ObjectId.Null;
            var st = (TextStyleTable)tr.GetObject(Acad.Db.TextStyleTableId, OpenMode.ForRead);
            return st.Has(name.Trim()) ? st[name.Trim()] : ObjectId.Null;
        }

        /// <summary>도면 표의 세로선을 골라 열 너비로 (모자라면 마지막 너비)</summary>
        private static bool ColumnsFromDrawing(XlTable t)
        {
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n캐드 표 너비를 가져올 선들 선택: " });
            if (r.Status != PromptStatus.OK) return false;
            var xs = new List<double>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                foreach (var seg in CadToExcelCommands.Segments(tr, r.Value.GetObjectIds(), false))
                    if (Math.Abs(seg.x1 - seg.x2) < 1e-6 && Math.Abs(seg.y1 - seg.y2) > 1e-6) xs.Add(seg.x1);
            var cl = XlRecognize.Cluster(xs, 0.01);
            if (cl.Count < 2) { Acad.Write("\n세로선을 두 개 이상 고르세요."); return false; }
            var widths = Enumerable.Range(0, cl.Count - 1).Select(i => cl[i + 1] - cl[i]).ToList();
            for (int c = 0; c < t.Cols; c++) t.ColW[c] = c < widths.Count ? widths[c] : widths[widths.Count - 1];
            return true;
        }

        // ── XLTBL 엑셀 표 → 캐드 테이블 ─────────────────────────────────────

        [CommandMethod("DAONCAD", "XLTBL", CommandFlags.Modal)]
        public void ExcelToTable()
        {
            var s = SettingsStore.Load<XlTableSettings>("XLTBL");
            if (SettingsDialog.Show("XLTBL", "엑셀 표 캐드 테이블 표로", "엑셀 표를 원래 모양(병합·열 너비·정렬·색)대로 캐드 테이블 객체로 만듭니다.",
                    s, new[] { new DialogAction("go", "실행") }) == null) return;
            var src = XlIo.Read("테이블로 가져올 엑셀 표", s.Detail, s.UseSelection, s.ChooseSheet);
            if (src == null) return;
            var t = src.Table.Compact();
            double sc = s.Scale > 0 ? s.Scale : 1, k = s.TextHeight / Math.Max(s.RefFont, 1e-9) * sc;
            var p = Acad.GetPoint("테이블 삽입점 (왼쪽 위)");
            if (p == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                LayerDb.Ensure(tr, Acad.Db, s.Layer, 7);
                var tb = new Table { TableStyle = Acad.Db.Tablestyle, Position = p.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem) };
                tb.SetDatabaseDefaults(Acad.Db);
                tb.Layer = s.Layer;
                tb.SetSize(t.Rows, t.Cols);
                var style = StyleId(tr, s.TextStyle);
                for (int r = 0; r < t.Rows; r++)
                {
                    tb.Rows[r].Style = "_DATA";
                    tb.Rows[r].Height = s.RowFactor > 0 ? s.TextHeight * sc * s.RowFactor : Math.Max(t.RowH[r] * k, s.TextHeight * sc * 1.5);
                }
                for (int c = 0; c < t.Cols; c++) tb.Columns[c].Width = Math.Max(t.ColW[c] * k, s.TextHeight * sc);
                foreach (var (r1, c1, r2, c2) in t.Merges) tb.MergeCells(CellRange.Create(tb, r1, c1, r2, c2));
                for (int r = 0; r < t.Rows; r++)
                    for (int c = 0; c < t.Cols; c++)
                    {
                        if (!t.IsOwner(r, c)) continue;
                        var x = t.Cells[r, c];
                        var cell = tb.Cells[r, c];
                        cell.TextString = x.Text.Replace("\n", "\\P");
                        cell.TextHeight = Math.Max(0.01, (s.Detail ? x.FontSize * k : s.TextHeight * sc));
                        if (!style.IsNull) cell.TextStyleId = style;
                        var h = x.H == XlH.General ? (x.IsNumber ? XlH.Right : XlH.Left) : x.H;
                        cell.Alignment = x.V == XlV.Top ? (h == XlH.Left ? CellAlignment.TopLeft : h == XlH.Right ? CellAlignment.TopRight : CellAlignment.TopCenter)
                            : x.V == XlV.Bottom ? (h == XlH.Left ? CellAlignment.BottomLeft : h == XlH.Right ? CellAlignment.BottomRight : CellAlignment.BottomCenter)
                            : (h == XlH.Left ? CellAlignment.MiddleLeft : h == XlH.Right ? CellAlignment.MiddleRight : CellAlignment.MiddleCenter);
                        if (s.Colors && x.Color.HasValue) cell.ContentColor = Rgb(x.Color.Value);
                        if (s.Colors && x.Back.HasValue) { cell.BackgroundColor = Rgb(x.Back.Value); cell.IsBackgroundColorNone = false; }
                        if (x.Vertical) cell.Contents[0].Rotation = Math.PI / 2;
                    }
                if (s.Borders && s.Detail) ApplyBorders(tb, t);
                tb.GenerateLayout();
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                space.AppendEntity(tb);
                global::DaonCad.Core.AnnotationFont.Register(tr, tb, true);
                if (s.Link && src.Sheet.Length > 0) XlLink.Set(tr, tb, src.Book, src.Sheet, src.Row0, src.Col0);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n테이블 {t.Rows}행 {t.Cols}열을 만들었습니다." + (t.Merges.Count > 0 ? $" (병합 {t.Merges.Count}곳)" : ""));
        }

        private static Color Rgb(int v) => Color.FromRgb((byte)(v >> 16), (byte)(v >> 8 & 0xFF), (byte)(v & 0xFF));

        /// <summary>엑셀에 없는 테두리는 숨긴다</summary>
        private static void ApplyBorders(Table tb, XlTable t)
        {
            for (int r = 0; r < t.Rows; r++)
                for (int c = 0; c < t.Cols; c++)
                {
                    var b = tb.Cells[r, c].Borders;
                    b.Top.IsVisible = t.HLine[r, c];
                    b.Bottom.IsVisible = t.HLine[r + 1, c];
                    b.Left.IsVisible = t.VLine[r, c];
                    b.Right.IsVisible = t.VLine[r, c + 1];
                }
        }

        // ── XLLINK 도면 ↔ 엑셀 업데이트 ─────────────────────────────────────

        [CommandMethod("DAONCAD", "XLLINK", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Update()
        {
            if (!Acad.IsConsole && SettingsDialog.Show("XLLINK", "도면 ↔ 엑셀 업데이트", "엑셀 값으로 도면 문자를 고칠 때 고친 문자에 구름 표시를 할지 정합니다.",
                    SettingsStore.Load<XlLinkSettings>("XLLINK"), new[] { new DialogAction("ok", "실행") }) == null)
                return;
            string k;
            while (true)
            {
                k = Acad.AskKeyword("엑셀 연결 [도면→엑셀(D)/엑셀→도면(E)/연결 확인(I)/연결 지우기(X)/설정(S)] <엑셀→도면>: ",
                    new[] { "D", "E", "I", "X", "S" }, "E");
                if (k == null) return;
                if (k != "S") break;
                SettingsDialog.Show("XLLINK", "도면 ↔ 엑셀 업데이트", "엑셀 값으로 도면 문자를 고칠 때 고친 문자에 구름 표시를 할지 정합니다.",
                    SettingsStore.Load<XlLinkSettings>("XLLINK"), new[] { new DialogAction("ok", "확인") });
            }
            ObjectId[] ids;
            var implied = Acad.Ed.SelectImplied();
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else
            {
                var f = new SelectionFilter(new[]
                {
                    new TypedValue((int)DxfCode.Start, "TEXT,MTEXT,ACAD_TABLE"),
                    new TypedValue((int)DxfCode.ExtendedDataRegAppName, XlLink.App),
                });
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n엑셀과 연결된 문자·테이블 선택 (모두: ALL): " }, f);
                if (r.Status != PromptStatus.OK) return;
                ids = r.Value.GetObjectIds();
            }

            if (k == "I" || k == "X")
            {
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    int n = 0;
                    foreach (var id in ids)
                    {
                        var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                        var info = XlLink.Get(e);
                        if (info == null) continue;
                        if (k == "X") XlLink.Clear(e);
                        else if (n < 20) Acad.Write($"\n  {e.GetType().Name}: {info}");
                        n++;
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write(k == "X" ? $"\n연결 정보 {n}개를 지웠습니다." : $"\n엑셀과 연결된 객체 {n}개");
                }
                return;
            }

            var app = ExcelLink.GetExcel(false);
            if (app == null) return;
            var cache = new Dictionary<string, dynamic>();
            var s = SettingsStore.Load<XlLinkSettings>("XLLINK");
            int done = 0, changed = 0, missing = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var clouds = new List<Extents3d>();
                double cloudH = 0;
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var info = XlLink.Get(e);
                    if (info == null) continue;
                    dynamic ws = XlLink.Sheet(app, info, cache);
                    if (ws == null) { missing++; continue; }
                    if (e is Table tb)
                    {
                        for (int r = 0; r < tb.Rows.Count; r++)
                            for (int c = 0; c < tb.Columns.Count; c++)
                            {
                                var cell = tb.Cells[r, c];
                                if (cell.IsMerged == true && (cell.GetMergeRange().TopRow != r || cell.GetMergeRange().LeftColumn != c)) continue;
                                dynamic xc = ws.Cells[info.Row + r + 1, info.Col + c + 1];
                                if (k == "D") xc.Value2 = XlText.StripMText(cell.TextString);
                                else
                                {
                                    var v = XlIo.CellString(xc.Text is string str && str.Trim('#').Length > 0 ? (object)str : xc.Value2);
                                    if (XlText.StripMText(cell.TextString) == v) continue;
                                    if (!tb.IsWriteEnabled) tb.UpgradeOpen();
                                    cell.TextString = v.Replace("\n", "\\P");
                                    changed++;
                                }
                            }
                        done++;
                        continue;
                    }
                    dynamic x = ws.Cells[info.Row + 1, info.Col + 1];
                    string cur = e is DBText dt ? dt.TextString : e is MText mt ? mt.Text : null;
                    if (cur == null) continue;
                    if (k == "D") x.Value2 = cur;
                    else
                    {
                        var v = XlIo.CellString(x.Text is string str && str.Trim('#').Length > 0 ? (object)str : x.Value2);
                        if (v != cur)
                        {
                            e.UpgradeOpen();
                            if (e is DBText d2) { d2.TextString = v; d2.AdjustAlignment(Acad.Db); cloudH = Math.Max(cloudH, d2.Height); }
                            else if (e is MText m2) { m2.Contents = v.Replace("\n", "\\P"); cloudH = Math.Max(cloudH, m2.TextHeight); }
                            var ext = XlGeom.ExtentsOf(e);
                            if (ext != null) clouds.Add(ext.Value);
                            changed++;
                        }
                    }
                    done++;
                }
                if (k == "E" && s.Cloud && clouds.Count > 0) DrawClouds(tr, clouds, cloudH, s);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write(k == "D" ? $"\n도면 값 {done}개를 엑셀에 썼습니다." : $"\n객체 {done}개를 엑셀과 비교해 {changed}곳을 고쳤습니다." + (s.Cloud && changed > 0 ? " (구름 표시)" : ""));
            if (missing > 0) Acad.Write($"\n엑셀 파일·시트를 찾지 못한 객체 {missing}개 (파일·시트 이름이 바뀌었으면 다시 내보내야 합니다)");
        }

        private static void DrawClouds(Transaction tr, List<Extents3d> boxes, double h, XlLinkSettings s)
        {
            LayerDb.Ensure(tr, Acad.Db, s.CloudLayer, 1);
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
            h = h > 0 ? h : 2.5;
            foreach (var b in boxes)
            {
                double m = h * Math.Max(0, s.Margin), arc = Math.Max(h * 0.2, h * s.Arc);
                var pts = XlGeom.CloudPoints(b.MinPoint.X - m, b.MinPoint.Y - m, b.MaxPoint.X + m, b.MaxPoint.Y + m, arc);
                var pl = new Polyline();
                for (int i = 0; i < pts.Count; i++) pl.AddVertexAt(i, pts[i], 0.5, 0, 0);
                pl.Closed = true;
                pl.SetDatabaseDefaults(Acad.Db);
                pl.Layer = s.CloudLayer;
                space.AppendEntity(pl);
                global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
            }
        }
    }

    /// <summary>엑셀 명령 공용 작은 도움 함수</summary>
    internal static class XlGeom
    {
        public static Extents3d? ExtentsOf(Entity e)
        {
            try { return e.GeometricExtents; } catch (Autodesk.AutoCAD.Runtime.Exception) { return null; }
        }

        /// <summary>사각형 둘레를 호 길이 arc로 나눈 꼭짓점 (반시계 방향 → 볼록 0.5가 바깥으로 부푼 구름)</summary>
        public static List<Point2d> CloudPoints(double x1, double y1, double x2, double y2, double arc)
        {
            var res = new List<Point2d>();
            var corners = new[] { new Point2d(x1, y1), new Point2d(x2, y1), new Point2d(x2, y2), new Point2d(x1, y2) };
            for (int i = 0; i < 4; i++)
            {
                var a = corners[i]; var b = corners[(i + 1) % 4];
                int n = Math.Max(1, (int)Math.Round(a.GetDistanceTo(b) / arc));
                for (int k = 0; k < n; k++) res.Add(a + (b - a) * k / n);
            }
            return res;
        }
    }
}

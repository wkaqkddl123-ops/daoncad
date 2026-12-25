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
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(DaonCad.General.Co.CoordCommands))]

namespace DaonCad.General.Co
{
    public sealed class CoordXySettings
    {
        [Setting("좌표", "좌표", Radio = true)] public CoordSystem System { get; set; } = CoordSystem.Civil;
        [Setting("소수 자리", "좌표")] public int Decimals { get; set; } = 3;
        [Setting("Z 값도 표기", "좌표")] public bool ShowZ { get; set; }
        [Setting("Z 소수 자리", "좌표")] public int ZDecimals { get; set; } = 3;
        [Setting("mm 도면에서 m 단위로", "좌표")] public bool MmToM { get; set; }
        [Setting("천 단위 쉼표", "좌표")] public bool Thousands { get; set; }
        [Setting("음수도 양수로 (상대 좌표 도면)", "좌표")] public bool Abs { get; set; }
        [Setting("UCS에서도 WCS 좌표로", "좌표")] public bool Wcs { get; set; } = true;

        [Setting("좌표 앞에 X·Y 글자", "글자", Column = 1)] public bool Letters { get; set; } = true;
        [Setting("X 글자", "글자", Column = 1)] public string XLetter { get; set; } = "X";
        [Setting("Y 글자", "글자", Column = 1)] public string YLetter { get; set; } = "Y";
        [Setting("글자와 숫자 사이", "글자", Column = 1)] public string Sep { get; set; } = "=";
        [Setting("문자 스타일", "글자", Column = 1, Pick = PickKind.TextStyle)] public string Style { get; set; } = "";
        [Setting("문자 높이", "글자", Column = 1, Pick = PickKind.TextHeight)] public double Height { get; set; } = 2.5;
        [Setting("문자 높이 = DIMSCALE × DIMTXT", "글자", Column = 1)] public bool DimHeight { get; set; }
        [Setting("문자 폭", "글자", Column = 1)] public double Width { get; set; } = 1;
        [Setting("레이어 (비우면 현재 레이어)", "글자", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("색상 (ACI, 256 = 레이어 색)", "글자", Column = 1)] public int Color { get; set; } = 256;

        [Setting("화살표", "지시선", Column = 1)] public bool Arrow { get; set; } = true;
        [Setting("화살표 길이 (0 = DIMASZ × DIMSCALE)", "지시선", Column = 1)] public double ArrowLen { get; set; }
        [Setting("실행 중 지시선 방향점 지정", "지시선", Column = 1)] public bool AskSide { get; set; }
        [Setting("그룹으로 묶기", "지시선", Column = 1)] public bool Group { get; set; } = true;
        [Setting("뷰가 돌아가 있어도 화면에 반듯하게", "지시선", Column = 1)] public bool Level { get; set; } = true;
        [Setting("실행 중 직교 모드 끄기", "지시선", Column = 1)] public bool OrthoOff { get; set; } = true;

        internal CoordFormat Format() => new CoordFormat
        {
            System = System, Decimals = Decimals, ZDecimals = ZDecimals, MmToM = MmToM, Thousands = Thousands, Abs = Abs,
            Letters = Letters, Sep = Sep ?? "", XLetter = XLetter ?? "X", YLetter = YLetter ?? "Y",
        };
    }

    public enum CoordSep
    {
        [Label("쉼표 (,)")] Comma,
        [Label("빈칸")] Space,
        [Label("탭")] Tab,
        [Label("사용자 지정")] Custom,
    }

    public enum CoordSortBasis
    {
        [Label("화면 좌표")] Screen,
        [Label("태양광 어레이 · 열 우선")] SolarColumns,
        [Label("태양광 어레이 · 행 우선")] SolarRows,
    }

    public enum BlockCoordBasis
    {
        [Label("삽입점")] Insertion,
        [Label("블록 외곽 중심")] ExtentsCenter,
        [Label("실제 중심 직접 지정")] PickedCenter,
    }

    /// <summary>순번 문자·도형 표기 (내보내기·순번 좌표 공용)</summary>
    public abstract class CoordNumberSettings
    {
        [Setting("순번 시작", "순번", Column = 1)] public int Start { get; set; } = 1;
        [Setting("자리 수 (0 채움, 1 = 그대로)", "순번", Column = 1)] public int Digits { get; set; } = 1;
        [Setting("머리말", "순번", Column = 1)] public string Prefix { get; set; } = "";
        [Setting("꼬리말", "순번", Column = 1)] public string Suffix { get; set; } = "";
        [Setting("도면에 순번 쓰기", "순번 도면 표기", Column = 1)] public bool DrawLabel { get; set; } = true;
        [Setting("표기 도형", "순번 도면 표기", Column = 1)] public LabelShape Shape { get; set; } = LabelShape.Circle;
        [Setting("도형 크기 (지름·한 변)", "순번 도면 표기", Column = 1)] public double Size { get; set; } = 5;
        [Setting("문자 스타일", "순번 도면 표기", Column = 1, Pick = PickKind.TextStyle)] public string Style { get; set; } = "";
        [Setting("문자 높이", "순번 도면 표기", Column = 1, Pick = PickKind.TextHeight)] public double Height { get; set; } = 2.5;
        [Setting("문자 폭", "순번 도면 표기", Column = 1)] public double Width { get; set; } = 1;
        [Setting("레이어", "순번 도면 표기", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "V-SURV-CODE";
        [Setting("점에서 X 방향 거리", "순번 도면 표기", Column = 1)] public double OffX { get; set; } = 4;
        [Setting("점에서 Y 방향 거리", "순번 도면 표기", Column = 1)] public double OffY { get; set; } = 4;
        [Setting("전체 축척 (높이·크기·거리에 곱함)", "순번 도면 표기", Column = 1)] public double Scale { get; set; } = 1;
    }

    public sealed class CoordExportSettings : CoordNumberSettings
    {
        [Setting("선 (양 끝점)", "대상")] public bool Lines { get; set; } = true;
        [Setting("폴리선 (정점)", "대상")] public bool Polylines { get; set; } = true;
        [Setting("문자", "대상")] public bool Texts { get; set; } = true;
        [Setting("점", "대상")] public bool Points { get; set; } = true;
        [Setting("블록", "대상")] public bool Blocks { get; set; } = true;
        [Setting("블록 좌표 기준", "블록 좌표", Radio = true)] public BlockCoordBasis BlockCoord { get; set; } = BlockCoordBasis.Insertion;
        [Setting("원·호·도넛 (중심)", "대상")] public bool Circles { get; set; } = true;
        [Setting("좌표", "좌표", Radio = true)] public CoordSystem System { get; set; } = CoordSystem.Civil;
        [Setting("소수 자리", "좌표")] public int Decimals { get; set; } = 3;
        [Setting("Z 좌표 포함", "좌표")] public bool Z { get; set; }
        [Setting("Z 소수 자리", "좌표")] public int ZDecimals { get; set; } = 3;
        [Setting("레이어 열", "열")] public bool LayerCol { get; set; }
        [Setting("문자 내용 열", "열")] public bool TextContent { get; set; } = true;
        [Setting("문자는 정렬점 좌표로", "열")] public bool TextAlign { get; set; }
        [Setting("블록 속성 값 열", "열")] public bool Attributes { get; set; }
        [Setting("속성 태그 (쉼표, 비우면 모두)", "열")] public string Tags { get; set; } = "";
        [Setting("머리글 줄", "열")] public bool Header { get; set; } = true;
        [Setting("순번 열·순번 표기", "열")] public bool Number { get; set; }
        [Setting("좌표 위치에 Point 추가", "순번 도면 표기", Column = 1)] public bool DrawExportPoints { get; set; }
        [Setting("중복 좌표 빼기", "정렬")] public bool Dedupe { get; set; } = true;
        [Setting("좌표 정렬", "정렬")] public bool Sort { get; set; }
        [Setting("정렬 방식", "정렬")] public XlTextOrder Order { get; set; } = XlTextOrder.RowsTop;
        [Setting("정렬 기준", "정렬", Radio = true)] public CoordSortBasis SortBasis { get; set; } = CoordSortBasis.Screen;
        [Setting("같은 줄로 볼 오차", "정렬")] public double SortTol { get; set; } = 0.1;
        [Setting("객체마다 한 줄 띄우기", "정렬")] public bool Separate { get; set; }
        [Setting("텍스트 파일 구분 문자", "파일")] public CoordSep FileSep { get; set; } = CoordSep.Comma;
        [Setting("사용자 구분 문자", "파일")] public string CustomSep { get; set; } = "/";
        [Setting("엑셀에서 미리 고른 칸에 쓰기", "파일")] public bool UseSelection { get; set; }
        [Setting("엑셀 시트 선택", "파일")] public bool ChooseSheet { get; set; }
    }

    public sealed class CoordPickSettings : CoordNumberSettings
    {
        [Setting("좌표", "좌표", Radio = true)] public CoordSystem System { get; set; } = CoordSystem.Civil;
        [Setting("소수 자리", "좌표")] public int Decimals { get; set; } = 3;
        [Setting("Z 값", "좌표")] public bool Z { get; set; }
        [Setting("Z 소수 자리", "좌표")] public int ZDecimals { get; set; } = 3;
        [Setting("순번 열", "좌표")] public bool NumberCol { get; set; } = true;
        [Setting("순번 증분", "좌표")] public int Step { get; set; } = 1;
        [Setting("지정 점에 Point 그리기", "좌표")] public bool DrawPoint { get; set; }
        [Setting("엑셀 칸 고른 뒤 엑셀 최소화", "엑셀")] public bool Minimize { get; set; } = true;
        [Setting("엑셀에서 미리 고른 칸에 쓰기", "엑셀")] public bool UseSelection { get; set; }
        [Setting("엑셀 시트 선택", "엑셀")] public bool ChooseSheet { get; set; }
    }

    /// <summary>도면 › 좌표: XY 좌표 쓰기(COXY), 좌표 내보내기(COEX), 순번 좌표 내보내기(CORN)</summary>
    public sealed class CoordCommands
    {
        // ── COXY XY 좌표 쓰기 ──────────────────────────────────────────────

        [CommandMethod("DAONCAD", "COXY", CommandFlags.Modal)]
        public void WriteXy()
        {
            if (!Acad.IsConsole && SettingsDialog.Show("COXY", "XY 좌표 쓰기", "지정한 점의 좌표를 지시선과 함께 씁니다. 토목 좌표는 X=북(캐드 Y), Y=동(캐드 X)입니다.",
                SettingsStore.Load<CoordXySettings>("COXY"), new[] { new DialogAction("ok", "점 지정") }) == null) return;
            object ortho = null;
            try
            {
                while (true)
                {
                    var s = SettingsStore.Load<CoordXySettings>("COXY");
                    if (s.OrthoOff && ortho == null) { ortho = AcApp.GetSystemVariable("ORTHOMODE"); AcApp.SetSystemVariable("ORTHOMODE", 0); }
                    var o = new PromptPointOptions($"\n좌표를 표기할 점 [설정 변경(S)] ({LabelAttribute.Of(s.System)}, 소수 {s.Decimals}) <끝>: ") { AppendKeywordsToMessage = false, AllowNone = true };
                    o.Keywords.Add("S");
                    var r = Acad.Ed.GetPoint(o);
                    if (r.Status == PromptStatus.Keyword)
                    {
                        SettingsDialog.Show("COXY", "XY 좌표 쓰기", "지정한 점의 좌표를 지시선과 함께 씁니다. 토목 좌표는 X=북(캐드 Y), Y=동(캐드 X)입니다.",
                            s, new[] { new DialogAction("ok", "확인") });
                        continue;
                    }
                    if (r.Status != PromptStatus.OK) return;
                    var p2r = Acad.Ed.GetPoint(new PromptPointOptions("\n지시선 다음 점: ") { BasePoint = r.Value, UseBasePoint = true });
                    if (p2r.Status != PromptStatus.OK) return;
                    var ucs = Acad.Ed.CurrentUserCoordinateSystem;
                    Point3d p1 = r.Value.TransformBy(ucs), p2 = p2r.Value.TransformBy(ucs);

                    double rot = s.Level ? -Convert.ToDouble(AcApp.GetSystemVariable("VIEWTWIST")) : Vector3d.XAxis.TransformBy(ucs).GetAngleTo(Vector3d.XAxis, -Vector3d.ZAxis);
                    var dir = new Vector3d(Math.Cos(rot), Math.Sin(rot), 0);
                    var up = new Vector3d(-dir.Y, dir.X, 0);
                    int side;
                    if (s.AskSide)
                    {
                        var p3 = Acad.Ed.GetPoint(new PromptPointOptions("\n지시선 방향점 (왼쪽·오른쪽): ") { BasePoint = p2r.Value, UseBasePoint = true });
                        if (p3.Status != PromptStatus.OK) return;
                        side = (p3.Value.TransformBy(ucs) - p2).DotProduct(dir) < 0 ? -1 : 1;
                    }
                    else side = (p2 - p1).DotProduct(dir) < 0 ? -1 : 1;

                    var c = s.Wcs ? p1 : r.Value;   // UCS 좌표로 쓰려면 입력값 그대로
                    var f = s.Format();
                    var (tx, ty) = f.Texts(c.X, c.Y);
                    var lines = new List<string> { tx, ty };
                    if (s.ShowZ) lines.Add(f.ZText(c.Z));

                    double h = s.DimHeight ? Convert.ToDouble(AcApp.GetSystemVariable("DIMSCALE")) * Convert.ToDouble(AcApp.GetSystemVariable("DIMTXT")) : s.Height;
                    if (h <= 0) h = 2.5;
                    double gap = h * 0.4;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        var d = new CoordDraw(tr);
                        var hm = side > 0 ? TextHorizontalMode.TextLeft : TextHorizontalMode.TextRight;
                        var start = p2 + dir * side * gap;
                        var texts = new List<DBText>
                        {
                            d.Text(lines[0], start + up * gap, h, s.Width, s.Style, s.Layer, hm, TextVerticalMode.TextBottom, rot),
                            d.Text(lines[1], start - up * gap, h, s.Width, s.Style, s.Layer, hm, TextVerticalMode.TextTop, rot),
                        };
                        if (lines.Count > 2) texts.Add(d.Text(lines[2], start - up * (gap * 2 + h * 1.3), h, s.Width, s.Style, s.Layer, hm, TextVerticalMode.TextTop, rot));
                        double w = texts.Max(t => Width(t, dir));
                        d.Line(p1, p2, s.Layer);
                        d.Line(p2, p2 + dir * side * (w + gap * 2), s.Layer);
                        if (s.Arrow)
                        {
                            double a = s.ArrowLen > 0 ? s.ArrowLen
                                : Convert.ToDouble(AcApp.GetSystemVariable("DIMASZ")) * Math.Max(1e-9, Convert.ToDouble(AcApp.GetSystemVariable("DIMSCALE")));
                            if ((p2 - p1).Length > a * 1.5) d.Arrow(p1, p2 - p1, a, s.Layer);
                        }
                        if (s.Color >= 0 && s.Color != 256 && s.Color <= 257)
                            foreach (var mid in d.Made)
                                if (tr.GetObject(mid, OpenMode.ForWrite) is Entity me) me.ColorIndex = s.Color;
                        if (s.Group) d.Group();
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
                    Acad.Write($"\n{string.Join("  ", lines)}");
                }
            }
            finally
            {
                if (ortho != null) AcApp.SetSystemVariable("ORTHOMODE", ortho);
            }
        }

        /// <summary>문자 길이 (dir 방향 투영)</summary>
        private static double Width(DBText t, Vector3d dir)
        {
            try
            {
                var e = t.GeometricExtents;
                var pts = new[] { e.MinPoint, e.MaxPoint, new Point3d(e.MinPoint.X, e.MaxPoint.Y, 0), new Point3d(e.MaxPoint.X, e.MinPoint.Y, 0) };
                // 기울어진 글자는 범위 상자가 커지므로 높이·글자 수 어림과 작은 쪽
                double proj = pts.Max(p => (p - Point3d.Origin).DotProduct(dir)) - pts.Min(p => (p - Point3d.Origin).DotProduct(dir));
                double est = t.Height * t.WidthFactor * XlIo.Width(t.TextString) * 0.75;
                return Math.Abs(dir.X) > 0.999 || Math.Abs(dir.Y) > 0.999 ? proj : Math.Min(proj, est);
            }
            catch (System.Exception) { return t.Height * t.WidthFactor * XlIo.Width(t.TextString) * 0.75; }
        }

        // ── COEX 좌표 내보내기 ─────────────────────────────────────────────

        private sealed class Item
        {
            public List<Point3d> Pts = new List<Point3d>();
            public string Layer = "", Text = "";
            public List<string> Attrs = new List<string>();
            public double? ModuleRotation;
        }



        private sealed class BlockCenterAnchor
        {
            public double X, Y, Z;
        }

        [CommandMethod("DAONCAD", "COEX", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Export()
        {
            if (!Acad.IsConsole && SettingsDialog.Show("COEX", "좌표 내보내기", "선·폴리선 정점, 문자·점·블록 삽입점, 원·호 중심 좌표를 엑셀이나 파일로 내보냅니다.",
                SettingsStore.Load<CoordExportSettings>("COEX"), new[] { new DialogAction("ok", "객체 선택") }) == null) return;
            CoordExportSettings s;
            ObjectId[] ids;
            var implied = Acad.Ed.SelectImplied();
            while (true)
            {
                s = SettingsStore.Load<CoordExportSettings>("COEX");
                if (implied.Status == PromptStatus.OK) { ids = implied.Value.GetObjectIds(); break; }
                var kw = Layer.LayerChangeCommands.SelectWithKeywords("좌표를 내보낼 객체 선택", new[] { ("S", "설정(S)") }, Filter(s), out ids);
                if (kw == "S")
                {
                    SettingsDialog.Show("COEX", "좌표 내보내기", "선·폴리선 정점, 문자·점·블록 삽입점, 원·호 중심 좌표를 엑셀이나 파일로 내보냅니다.",
                        s, new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (ids == null) return;
                break;
            }
            BlockCenterAnchor pickedCenter = null;
            if (s.Blocks && s.BlockCoord == BlockCoordBasis.PickedCenter)
            {
                pickedCenter = PickBlockCenter();
                if (pickedCenter == null) return;
            }
            var tagSet = new HashSet<string>((s.Tags ?? "").Split(',').Select(t => t.Trim().ToUpperInvariant()).Where(t => t.Length > 0));
            var items = new List<Item>();
            var tagOrder = new List<string>();
            var toUcs = Acad.Ed.CurrentUserCoordinateSystem.Inverse();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var it = new Item { Layer = e.Layer };
                    switch (e)
                    {
                        case Line l when s.Lines: it.Pts.Add(l.StartPoint); it.Pts.Add(l.EndPoint); break;
                        case Polyline pl when s.Polylines:
                            for (int i = 0; i < pl.NumberOfVertices; i++) it.Pts.Add(pl.GetPoint3dAt(i));
                            break;
                        case Polyline2d p2 when s.Polylines:
                            foreach (ObjectId v in p2) it.Pts.Add(((Vertex2d)tr.GetObject(v, OpenMode.ForRead)).Position);
                            break;
                        case Polyline3d p3 when s.Polylines:
                            foreach (ObjectId v in p3) it.Pts.Add(((PolylineVertex3d)tr.GetObject(v, OpenMode.ForRead)).Position);
                            break;
                        case DBText t when s.Texts:
                            it.Pts.Add(s.TextAlign && !(t.HorizontalMode == TextHorizontalMode.TextLeft && t.VerticalMode == TextVerticalMode.TextBase) ? t.AlignmentPoint : t.Position);
                            it.Text = t.TextString;
                            break;
                        case MText m when s.Texts: it.Pts.Add(m.Location); it.Text = m.Text; break;
                        case DBPoint p when s.Points: it.Pts.Add(p.Position); break;
                        case BlockReference br when s.Blocks:
                            it.Pts.Add(BlockCoordinate(br, s.BlockCoord, pickedCenter));
                            // 어레이 정렬은 선택한 블록의 실제 삽입 회전각을 기준으로 한다.
                            // 동적 블록(*U...)·협력사 모듈 블록도 TPVMOD 이름 검사를 통과하지 못해
                            // 화면 좌표 정렬로 되돌아가던 문제를 막는다.
                            it.ModuleRotation = br.Rotation;
                            if (s.Attributes)
                                foreach (ObjectId aid in br.AttributeCollection)
                                {
                                    var ar = (AttributeReference)tr.GetObject(aid, OpenMode.ForRead);
                                    var tag = ar.Tag.ToUpperInvariant();
                                    if (tagSet.Count > 0 && !tagSet.Contains(tag)) continue;
                                    if (!tagOrder.Contains(tag)) tagOrder.Add(tag);
                                    it.Attrs.Add(tag + "\u0001" + ar.TextString);
                                }
                            break;
                        case Circle ci when s.Circles: it.Pts.Add(ci.Center); break;
                        case Arc ar2 when s.Circles: it.Pts.Add(ar2.Center); break;
                    }
                    if (it.Pts.Count > 0) items.Add(it);
                }
            }
            if (items.Count == 0) { Acad.Write("\n내보낼 좌표가 없습니다."); return; }

            // 점 목록 (UCS 기준) + 정렬·중복
            var f = new CoordFormat { System = s.System, Decimals = s.Decimals, ZDecimals = s.ZDecimals, Letters = false };
            var rows = new List<(Point3d p, Item it)>();
            if (s.Separate)
            {
                var keys = items.Select(i => i.Pts[0].TransformBy(toUcs)).ToList();
                var order = s.Sort ? XlText.Sort(keys.Select((k, i) => (k.X, k.Y, items[i].Text)).ToList(), s.Order, s.SortTol) : Enumerable.Range(0, items.Count).ToList();
                foreach (var i in order)
                {
                    foreach (var p in items[i].Pts) rows.Add((p.TransformBy(toUcs), items[i]));
                    rows.Add((Point3d.Origin, null));   // 빈 줄
                }
            }
            else
            {
                rows = items.SelectMany(i => i.Pts.Select(p => (p.TransformBy(toUcs), i))).ToList();
                if (s.Dedupe)
                {
                    var keep = CoordMath.Dedupe(rows.Select(r => (r.p.X, r.p.Y)).ToList(), Math.Pow(10, -Math.Max(0, s.Decimals)) / 2);
                    rows = keep.Select(k => rows[k]).ToList();
                }
                // 태양광 어레이 기준을 고르면 별도 체크 없이 정렬을 강제한다.
                if (s.Sort || s.SortBasis != CoordSortBasis.Screen)
                {
                    if (s.SortBasis != CoordSortBasis.Screen && TrySortSolarArray(rows, s.SortBasis, s.Order, s.SortTol, out var arrayRows))
                        rows = arrayRows;
                    else
                    {
                        if (s.SortBasis != CoordSortBasis.Screen) Acad.Write("\n어레이 방향을 구할 좌표가 부족합니다. 화면 좌표 정렬로 처리합니다.");
                        rows = XlText.Sort(rows.Select(r => (r.p.X, r.p.Y, r.it.Text)).ToList(), s.Order, s.SortTol).Select(i => rows[i]).ToList();
                    }
                }
            }

            var head = new List<string>();
            if (s.Number) head.Add("번호");
            head.Add("X"); head.Add("Y");
            if (s.Z) head.Add("Z");
            if (s.LayerCol) head.Add("레이어");
            if (s.Texts && s.TextContent) head.Add("내용");
            head.AddRange(tagOrder);
            var table = new List<string[]>();
            if (s.Header) table.Add(head.ToArray());
            int no = 0;
            var labels = new List<(Point3d at, string text)>();
            var pointsToDraw = new List<Point3d>();
            foreach (var (p, it) in rows)
            {
                if (it == null) { table.Add(new string[0]); continue; }
                if (s.DrawExportPoints) pointsToDraw.Add(p.TransformBy(Acad.Ed.CurrentUserCoordinateSystem));
                var line = new List<string>();
                if (s.Number)
                {
                    var n = CoordMath.Serial(s.Start, 1, no++, s.Digits, s.Prefix, s.Suffix);
                    line.Add(n);
                    labels.Add((p.TransformBy(Acad.Ed.CurrentUserCoordinateSystem), n));
                }
                var (x, y) = f.Values(p.X, p.Y);
                line.Add(f.Number(x, s.Decimals)); line.Add(f.Number(y, s.Decimals));
                if (s.Z) line.Add(f.Number(p.Z, s.ZDecimals));
                if (s.LayerCol) line.Add(it.Layer);
                if (s.Texts && s.TextContent) line.Add(it.Text);
                foreach (var tag in tagOrder) line.Add(it.Attrs.Where(a => a.StartsWith(tag + "\u0001")).Select(a => a.Substring(tag.Length + 1)).FirstOrDefault() ?? "");
                table.Add(line.ToArray());
            }

            if (!Write(table, "좌표.csv", s.UseSelection, s.ChooseSheet, s.FileSep, s.CustomSep)) return;
            if (s.Number && s.DrawLabel && labels.Count > 0) DrawLabels(labels, s);
            if (pointsToDraw.Count > 0) DrawExportPoints(pointsToDraw, s.Layer);
            Acad.Write($"\n좌표 {rows.Count(r => r.it != null)}개를 내보냈습니다."
                + (s.Number && s.DrawLabel ? " (도면에 순번 표기)" : "")
                + (pointsToDraw.Count > 0 ? " (좌표 Point 추가)" : ""));
        }

        /// <summary>블록 삽입점이 도형 중앙이 아닐 때 적용할 실제 좌표 기준을 구한다.</summary>
        private static Point3d BlockCoordinate(BlockReference br, BlockCoordBasis basis, BlockCenterAnchor picked)
        {
            if (basis == BlockCoordBasis.ExtentsCenter)
            {
                try
                {
                    var e = br.GeometricExtents;
                    return new Point3d((e.MinPoint.X + e.MaxPoint.X) / 2, (e.MinPoint.Y + e.MaxPoint.Y) / 2, (e.MinPoint.Z + e.MaxPoint.Z) / 2);
                }
                catch (System.Exception) { return br.Position; }
            }
            if (basis != BlockCoordBasis.PickedCenter || picked == null) return br.Position;
            var x = new Vector3d(Math.Cos(br.Rotation), Math.Sin(br.Rotation), 0);
            var y = new Vector3d(-Math.Sin(br.Rotation), Math.Cos(br.Rotation), 0);
            return br.Position + x * (picked.X * br.ScaleFactors.X) + y * (picked.Y * br.ScaleFactors.Y) + Vector3d.ZAxis * (picked.Z * br.ScaleFactors.Z);
        }

        /// <summary>한 블록에서 사용자가 찍은 실제 중앙을 로컬 기준 오프셋으로 저장한다.</summary>
        private static BlockCenterAnchor PickBlockCenter()
        {
            var entity = Acad.Ed.GetEntity(new PromptEntityOptions("\n실제 중심의 기준 블록 1개 선택: ") { Message = "\n실제 중심의 기준 블록 1개 선택: " });
            if (entity.Status != PromptStatus.OK) return null;
            BlockReference br;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                br = tr.GetObject(entity.ObjectId, OpenMode.ForRead) as BlockReference;
                if (br == null) { Acad.Write("\n블록만 선택할 수 있습니다."); return null; }
                var point = Acad.Ed.GetPoint(new PromptPointOptions("\n선택한 블록의 실제 중심점 지정: ") { BasePoint = br.Position, UseBasePoint = true });
                if (point.Status != PromptStatus.OK) return null;
                var d = point.Value - br.Position;
                var x = new Vector3d(Math.Cos(br.Rotation), Math.Sin(br.Rotation), 0);
                var y = new Vector3d(-Math.Sin(br.Rotation), Math.Cos(br.Rotation), 0);
                double sx = Math.Abs(br.ScaleFactors.X) < 1e-9 ? 1 : br.ScaleFactors.X;
                double sy = Math.Abs(br.ScaleFactors.Y) < 1e-9 ? 1 : br.ScaleFactors.Y;
                double sz = Math.Abs(br.ScaleFactors.Z) < 1e-9 ? 1 : br.ScaleFactors.Z;
                return new BlockCenterAnchor { X = d.DotProduct(x) / sx, Y = d.DotProduct(y) / sy, Z = d.Z / sz };
            }
        }

        /// <summary>
        /// 태양광 모듈의 회전각을 로컬 어레이 축으로 삼아 번호 순서를 만든다.
        /// 열 우선은 진행방향을 바라볼 때 왼쪽 열부터, 각 열은 진행방향의 시작점부터 번호를 붙인다.
        /// 행 우선은 같은 기준축에서 위쪽 행부터, 각 행은 왼쪽에서 오른쪽으로 번호를 붙인다.
        /// </summary>
        private static bool TrySortSolarArray(List<(Point3d p, Item it)> rows, CoordSortBasis basis, XlTextOrder order, double tolerance,
            out List<(Point3d p, Item it)> ordered)
        {
            ordered = null;
            var angles = rows.Where(r => r.it != null && r.it.ModuleRotation.HasValue).Select(r => r.it.ModuleRotation.Value).ToList();
            if (rows.Count < 2) return false;

            // 모듈 회전은 180° 반전도 같은 축으로 보므로 2배 각도의 평균을 사용한다.
            double sin = angles.Sum(a => Math.Sin(a * 2.0));
            double cos = angles.Sum(a => Math.Cos(a * 2.0));
            double theta = 0.5 * Math.Atan2(sin, cos);
            var points = rows.Select(r => (r.p.X, r.p.Y, r.it?.Text ?? "")).ToList();
            theta = CoordMath.ArrayAngle(points, theta);
            ordered = CoordMath.SortArray(points, theta, basis == CoordSortBasis.SolarColumns, order, tolerance)
                .Select(i => rows[i]).ToList();
            return true;
        }

        private static SelectionFilter Filter(CoordExportSettings s)
        {
            var types = new List<string>();
            if (s.Lines) types.Add("LINE");
            if (s.Polylines) types.Add("LWPOLYLINE,POLYLINE");
            if (s.Texts) types.Add("TEXT,MTEXT");
            if (s.Points) types.Add("POINT");
            if (s.Blocks) types.Add("INSERT");
            if (s.Circles) types.Add("CIRCLE,ARC");
            return new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, types.Count > 0 ? string.Join(",", types) : "*") });
        }

        /// <summary>표를 엑셀(칸 고르기) 또는 텍스트·CSV 파일로. 취소하면 false.</summary>
        private static bool Write(List<string[]> table, string fileName, bool useSelection, bool chooseSheet, CoordSep sep, string custom)
        {
            var k = XlIo.AskSource("내보낼 곳");
            if (k == null) return false;
            if (k == "F")
            {
                var path = XlIo.AskSavePath("좌표 저장", fileName);
                if (path == null) return false;
                char c = sep == CoordSep.Space ? ' ' : sep == CoordSep.Tab ? '\t' : ',';
                string text = sep == CoordSep.Custom
                    ? string.Join("\r\n", table.Select(r => string.Join(custom ?? "/", r))) + "\r\n"
                    : XlText.ToCsv(table, c);
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path)));
                System.IO.File.WriteAllText(path, text, new System.Text.UTF8Encoding(true));
                Acad.Write($"\n저장했습니다: {path}");
                return true;
            }
            dynamic start = XlIo.PickStart("좌표를 쓸 첫 칸을 고르세요", useSelection, chooseSheet);
            if (start == null) return false;
            int cols = table.Max(r => r.Length);
            var arr = new object[table.Count, Math.Max(1, cols)];
            for (int i = 0; i < table.Count; i++)
                for (int j = 0; j < table[i].Length; j++)
                {
                    var n = XlText.Number(table[i][j]);
                    arr[i, j] = n != null && !table[i][j].Contains(",") && j < cols ? (object)n.Value : table[i][j];
                }
            ExcelLink.Write(start, arr);
            try { start.Resize(table.Count, Math.Max(1, cols)).Columns.AutoFit(); } catch (System.Exception) { }
            ExcelLink.BackToCad();
            return true;
        }

        private static void DrawLabels(List<(Point3d at, string text)> labels, CoordNumberSettings s)
        {
            double k = s.Scale > 0 ? s.Scale : 1;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var d = new CoordDraw(tr);
                foreach (var (at, text) in labels)
                    d.Label(text, at + new Vector3d(s.OffX * k, s.OffY * k, 0), s.Shape, s.Size * k, s.Height * k, s.Width, s.Style, s.Layer);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        private static void DrawExportPoints(IEnumerable<Point3d> points, string layer)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var d = new CoordDraw(tr);
                foreach (var point in points) d.Add(new DBPoint(point), layer);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── CORN 순번 좌표 내보내기 ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "CORN", CommandFlags.Modal)]
        public void PickToExcel()
        {
            CoordPickSettings s = SettingsStore.Load<CoordPickSettings>("CORN");
            if (!Acad.IsConsole)
            {
                if (SettingsDialog.Show("CORN", "순번 좌표 내보내기", "지정하는 점마다 일련 번호와 좌표를 엑셀(또는 파일)에 쓰고 도면에 번호를 표기합니다.",
                    s, new[] { new DialogAction("ok", "시작") }) == null) return;
                s = SettingsStore.Load<CoordPickSettings>("CORN");
            }
            else
            {
                while (true)
                {
                    s = SettingsStore.Load<CoordPickSettings>("CORN");
                    var k0 = Acad.AskKeyword($"순번 좌표 내보내기 ({LabelAttribute.Of(s.System)}, {CoordMath.Serial(s.Start, s.Step, 0, s.Digits, s.Prefix, s.Suffix)}부터) [시작(R)/설정(S)] <시작>: ", new[] { "R", "S" }, "R");
                    if (k0 == null) return;
                    if (k0 == "R") break;
                    SettingsDialog.Show("CORN", "순번 좌표 내보내기", "지정하는 점마다 일련 번호와 좌표를 엑셀(또는 파일)에 쓰고 도면에 번호를 표기합니다.",
                        s, new[] { new DialogAction("ok", "확인") });
                }
            }
            var k = XlIo.AskSource("좌표를 쓸 곳");
            if (k == null) return;
            dynamic start = null;
            string path = null;
            if (k == "E")
            {
                start = XlIo.PickStart("좌표를 쓸 첫 칸을 고르세요", s.UseSelection, s.ChooseSheet);
                if (start == null) return;
                if (s.Minimize) try { start.Application.WindowState = -4140; } catch (System.Exception) { }
                ExcelLink.BackToCad();
            }
            else
            {
                path = XlIo.AskSavePath("좌표 저장", "순번좌표.csv");
                if (path == null) return;
            }

            var f = new CoordFormat { System = s.System, Decimals = s.Decimals, ZDecimals = s.ZDecimals, Letters = false };
            var rows = new List<string[]>();
            var made = new List<List<ObjectId>>();
            double sc = s.Scale > 0 ? s.Scale : 1;
            while (true)
            {
                int i = rows.Count;
                var label = CoordMath.Serial(s.Start, s.Step, i, s.Digits, s.Prefix, s.Suffix);
                var o = new PromptPointOptions($"\n{label} 점 지정 " + (i > 0 ? "[되돌리기(U)] <끝>: " : "<끝>: ")) { AllowNone = true, AppendKeywordsToMessage = false };
                if (i > 0) o.Keywords.Add("U");
                var r = Acad.Ed.GetPoint(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    rows.RemoveAt(i - 1);
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        foreach (var id in made[i - 1]) if (!id.IsErased) tr.GetObject(id, OpenMode.ForWrite).Erase();
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
                    made.RemoveAt(i - 1);
                    if (start != null) start.Offset(i - 1, 0).Resize(1, 4).ClearContents();
                    continue;
                }
                if (r.Status != PromptStatus.OK) break;
                var p = r.Value;   // UCS
                var (x, y) = f.Values(p.X, p.Y);
                var row = new List<string>();
                if (s.NumberCol) row.Add(label);
                row.Add(f.Number(x, s.Decimals)); row.Add(f.Number(y, s.Decimals));
                if (s.Z) row.Add(f.Number(p.Z, s.ZDecimals));
                rows.Add(row.ToArray());
                if (start != null)
                {
                    var arr = new object[1, row.Count];
                    for (int j = 0; j < row.Count; j++) arr[0, j] = XlText.Number(row[j]) is double v && j >= (s.NumberCol ? 1 : 0) ? (object)v : row[j];
                    ExcelLink.Write(start.Offset(i, 0), arr);
                }
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var d = new CoordDraw(tr);
                    var w = p.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                    if (s.DrawPoint) d.Add(new DBPoint(w), s.Layer);
                    if (s.DrawLabel) d.Label(label, w + new Vector3d(s.OffX * sc, s.OffY * sc, 0), s.Shape, s.Size * sc, s.Height * sc, s.Width, s.Style, s.Layer);
                    made.Add(d.Made.ToList());
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Write($"  {string.Join(", ", row)}");
            }
            if (rows.Count == 0) return;
            if (path != null)
            {
                XlIo.WriteCsv(path, rows);
                Acad.Write($"\n좌표 {rows.Count}개를 저장했습니다: {path}");
            }
            else
            {
                try { start.Application.WindowState = -4143; start.Resize(rows.Count, rows[0].Length).Columns.AutoFit(); } catch (System.Exception) { }
                Acad.Write($"\n좌표 {rows.Count}개를 엑셀에 썼습니다.");
            }
        }
    }
}

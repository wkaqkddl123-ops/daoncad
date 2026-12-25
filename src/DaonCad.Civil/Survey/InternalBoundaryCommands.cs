using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.Civil.Terrain;
using DaonCad.Civil.Section;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.InternalBoundaryCommands))]

namespace DaonCad.Civil.Survey
{
    /// <summary>
    /// DS007 내부 경계선.
    /// (A) 외곽 경계선 + 내부 구획(분할)선 → 평면 그래프로 폐합해 외곽 안쪽 구획들을 자동 도출하고,
    /// (B) 외곽 없이 선택한 선·폴리선만으로도 닫힌 내부 경계를 만들어(끝점 폐합) 각 구획 경계선·
    ///     폐합면적을 작도하며 선택 시 면적 표까지 만든다.
    /// </summary>
    public sealed class InternalBoundaryCommands
    {
        private const string Code = "DS007";

        [CommandMethod("DAONCAD", "DS007", CommandFlags.Modal)]
        public void Run()
        {
            var s = SettingsStore.Load<InternalBoundarySettings>(Code);
            var key = SettingsDialog.Show(Code, "내부 경계선",
                "외곽 경계와 내부 분할선(또는 선택한 선·폴리선)으로 닫힌 구획을 폐합하고, 경계선·폐합면적을 작도하며 면적표를 만듭니다.",
                s, new[] { new DialogAction("go", "실행") });
            if (key == null) return;
            double tol = s.Tolerance >= 0 ? s.Tolerance : 0.05;

            ObjectId outerId = ObjectId.Null;
            if (s.UseOuter)
            {
                var po = new PromptEntityOptions("\n외곽 경계선(단지·사업부지, 닫힌 폴리선·원) 선택: ");
                po.SetRejectMessage("\n닫힌 폴리선·원을 선택하세요.");
                po.AddAllowedClass(typeof(Curve), true);
                var pr = Acad.Ed.GetEntity(po);
                if (pr.Status != PromptStatus.OK) return;
                outerId = pr.ObjectId;
            }

            var sel = Acad.Ed.GetSelection(
                new PromptSelectionOptions { MessageForAdding = "\n내부 경계(분할) 선·폴리선 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE,ARC,CIRCLE,SPLINE,ELLIPSE") }));
            if (sel.Status != PromptStatus.OK) return;

            var rowsOut = new List<object[]>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 2);
                if (s.WriteArea || s.WriteNumber) Acad.EnsureLayer(tr, s.AreaLayer, 1);
                if (s.MakeTable) Acad.EnsureLayer(tr, s.TableLayer, 7);

                var segs = new List<((double x, double y) a, (double x, double y) b)>();
                foreach (var id in sel.Value.GetObjectIds())
                    ExtractSegments(tr, id, segs);

                var outerRing = new List<(double x, double y)>();
                if (!outerId.IsNull)
                {
                    ExtractSegments(tr, outerId, segs);
                    outerRing = ExtractRing(tr, outerId);
                }

                if (segs.Count < 3) { Acad.Write("\n내부 경계선이 부족합니다."); tr.Abort(); return; }

                var parcels = PlanarFaces.Trace(segs, tol);

                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                int drawn = 0;
                double th = Math.Max(0.1, s.TextHeight);
                double minArea = Math.Max(tol * tol, s.MinArea);
                var found = new List<(List<(double x, double y)> poly, double area, double cx, double cy)>();
                foreach (var poly in parcels)
                {
                    if (poly.Count < 3) continue;
                    double area = Math.Abs(Shoelace(poly));
                    if (area < minArea) continue;
                    var (cx, cy) = Centroid(poly);
                    if (outerRing.Count >= 3 && !PointInPoly((cx, cy), outerRing)) continue;
                    found.Add((poly, area, cx, cy));
                }
                // 순번: 위→아래 행, 행 안에서 좌→우 (행 높이 = 평균 구획 크기의 절반)
                if (s.SortTopLeft && found.Count > 1)
                {
                    double band = Math.Max(tol, Math.Sqrt(found.Average(f => f.area)) * 0.5);
                    found = found.OrderByDescending(f => Math.Round(f.cy / band)).ThenBy(f => f.cx).ToList();
                }
                else found = found.OrderByDescending(f => f.area).ToList();

                string af = "F" + Math.Max(0, Math.Min(4, s.AreaDecimals));
                var list = new List<(double area, double cx, double cy)>();
                if (s.Hatch) Acad.EnsureLayer(tr, s.HatchLayer, 8);
                int no = 0;
                foreach (var f in found)
                {
                    no++;
                    var pl = MakeClosedPolyline(f.poly, s.Layer, 2);
                    var plId = space.AppendEntity(pl); global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                    if (s.Hatch)
                    {
                        var h = new Hatch { Layer = s.HatchLayer };
                        space.AppendEntity(h); tr.AddNewlyCreatedDBObject(h, true);
                        h.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
                        h.ColorIndex = 1 + (no - 1) % 6;   // 1~6 색 순환
                        h.Transparency = new Transparency((byte)180);
                        h.Associative = false;
                        h.AppendLoop(HatchLoopTypes.Outermost, new ObjectIdCollection { plId });
                        h.EvaluateHatch(true);
                    }
                    if (s.WriteArea || s.WriteNumber)
                    {
                        var parts = new List<string>();
                        if (s.WriteNumber) parts.Add((s.NumberPrefix ?? "") + no.ToString(CultureInfo.InvariantCulture));
                        if (s.WriteArea)
                            parts.Add(f.area.ToString(af, CultureInfo.InvariantCulture) + "㎡" + (s.ShowPyeong ? " (" + (f.area * 0.3025).ToString("0.##", CultureInfo.InvariantCulture) + "평)" : ""));
                        if (parts.Count == 2)
                        {
                            Acad.AddText(tr, new Point3d(f.cx, f.cy + th * 0.15, 0), th, parts[0], s.AreaLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                            Acad.AddText(tr, new Point3d(f.cx, f.cy - th * 0.15, 0), th * 0.8, parts[1], s.AreaLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop);
                        }
                        else Acad.AddText(tr, new Point3d(f.cx, f.cy, 0), th, parts[0], s.AreaLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                    }
                    list.Add((f.area, f.cx, f.cy));
                    drawn++;
                }

                if (s.MakeTable && list.Count > 0)
                {
                    var at = Acad.GetPoint("\n면적표 위치(왼쪽 위) 지정 <건너뜀>: ");
                    if (at != null) InsertAreaTable(tr, space, list, th, s.TableLayer, at.Value, s.NumberPrefix, af, s.ShowPyeong);
                }
                rowsOut = list.Select((x, k) => new object[] { (s.NumberPrefix ?? "") + (k + 1), Math.Round(x.area, Math.Max(0, Math.Min(4, s.AreaDecimals))),
                    Math.Round(x.area * 0.3025, 2), Math.Round(x.cx, 3), Math.Round(x.cy, 3) }).ToList();
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n내부 경계선 {drawn}개 작성" + (s.WriteArea ? $", 폐합면적 {list.Count}개 표기" : "") + $" (총 {list.Sum(x => x.area):N0}㎡)");
            }

            if (s.ExportFile && rowsOut.Count > 0)
            {
                var header = new[] { "구획", "면적(㎡)", "평", "중심 X", "중심 Y" };
                var path = Tables.PickSaveFile("구획 면적표 저장", "엑셀 파일 (*.xlsx)|*.xlsx|CSV 파일 (*.csv)|*.csv", "내부구획면적.xlsx");
                if (string.IsNullOrEmpty(path)) return;
                if (path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                {
                    var sb = new StringBuilder(string.Join(",", header) + "\r\n");
                    foreach (var row in rowsOut) sb.Append(string.Join(",", row.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture)))).Append("\r\n");
                    File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
                }
                else Tables.ToXlsx(path, header, rowsOut, "내부 구획 면적");
                Acad.Write("\n저장: " + path);
            }
        }

        private static void ExtractSegments(Transaction tr, ObjectId id, List<((double x, double y), (double x, double y))> segs)
        {
            var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
            if (e == null) return;
            if (e is Circle c)
            {
                int N = 72;
                var ring = new List<(double x, double y)>();
                for (int k = 0; k < N; k++) { double a = 2 * Math.PI * k / N; ring.Add((c.Center.X + c.Radius * Math.Cos(a), c.Center.Y + c.Radius * Math.Sin(a))); }
                for (int k = 0; k < N; k++) segs.Add((ring[k], ring[(k + 1) % N]));
                return;
            }
            if (e is Arc || e is Spline || e is Ellipse)
            {
                var cv = (Curve)e;
                var pts = Sample(cv);
                for (int i = 0; i + 1 < pts.Count; i++) segs.Add(((pts[i].X, pts[i].Y), (pts[i + 1].X, pts[i + 1].Y)));
                if (cv.Closed && pts.Count > 2) segs.Add(((pts[pts.Count - 1].X, pts[pts.Count - 1].Y), (pts[0].X, pts[0].Y)));
                return;
            }
            var verts = TerrainSource.Vertices(e, tr, out _, out bool closed);
            int n = verts.Count;
            for (int i = 0; i + 1 < n; i++) segs.Add(((verts[i].X, verts[i].Y), (verts[i + 1].X, verts[i + 1].Y)));
            if (closed && n >= 2) segs.Add(((verts[n - 1].X, verts[n - 1].Y), (verts[0].X, verts[0].Y)));
        }

        private static List<(double x, double y)> ExtractRing(Transaction tr, ObjectId id)
        {
            var ring = new List<(double x, double y)>();
            var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
            if (e == null) return ring;
            if (e is Circle c)
            {
                for (int k = 0; k < 72; k++) { double a = 2 * Math.PI * k / 72; ring.Add((c.Center.X + c.Radius * Math.Cos(a), c.Center.Y + c.Radius * Math.Sin(a))); }
                return ring;
            }
            if (e is Spline || e is Ellipse)
            {
                foreach (var p in Sample((Curve)e)) ring.Add((p.X, p.Y));
                return ring;
            }
            var verts = TerrainSource.Vertices(e, tr, out _, out bool closed);
            if (verts.Count == 0) return ring;
            if (!closed && verts.Count >= 2 && new Point3d(verts[0].X - verts[verts.Count - 1].X, verts[0].Y - verts[verts.Count - 1].Y, 0).DistanceTo(Point3d.Origin) < 1e-6) closed = true;
            int m = verts[0].IsEqualTo(verts[verts.Count - 1]) ? verts.Count - 1 : verts.Count;
            for (int i = 0; i < m; i++) ring.Add((verts[i].X, verts[i].Y));
            return ring;
        }

        /// <summary>호·스플라인·타원을 약 5° 또는 길이/72 간격 점으로</summary>
        private static List<Point3d> Sample(Curve c)
        {
            var pts = new List<Point3d>();
            double len = c.GetDistanceAtParameter(c.EndParam);
            int n = Math.Max(8, Math.Min(360, c is Arc a ? (int)Math.Ceiling(Math.Abs(a.TotalAngle) / (Math.PI / 36)) : 72));
            for (int k = 0; k <= n; k++) pts.Add(c.GetPointAtDist(Math.Min(len, len * k / n)));
            if (c.Closed && pts.Count > 1) pts.RemoveAt(pts.Count - 1);
            return pts;
        }

        private static Polyline MakeClosedPolyline(List<(double x, double y)> poly, string layer, int color)
        {
            var pl = new Polyline();
            for (int i = 0; i < poly.Count; i++) pl.AddVertexAt(i, new Point2d(poly[i].x, poly[i].y), 0, 0, 0);
            pl.Closed = true;
            pl.Layer = layer;
            if (color >= 0 && color < 256) pl.Color = Color.FromColorIndex(ColorMethod.ByAci, (short)color);
            return pl;
        }

        private static void InsertAreaTable(Transaction tr, BlockTableRecord space, List<(double area, double cx, double cy)> list, double th, string layer,
            Point3d at, string prefix, string areaFmt, bool pyeong)
        {
            var table = new Table { TableStyle = Acad.Db.Tablestyle, Position = at, Layer = layer };
            table.SetSize(list.Count + 3, 4);
            table.SetRowHeight(th * 1.8);
            table.SetColumnWidth(45);
            SetCell(table, 0, 0, "내부 구획 폐합면적", th);
            var headers = new[] { "구획", "폐합면적(㎡)", pyeong ? "평" : "-", "중심 X, Y" };
            for (int c = 0; c < 4; c++) SetCell(table, 1, c, headers[c], th);
            int r = 2, no = 1;
            foreach (var (area, cx, cy) in list)
            {
                SetCell(table, r, 0, (prefix ?? "") + no.ToString(CultureInfo.InvariantCulture), th);
                SetCell(table, r, 1, area.ToString(areaFmt, CultureInfo.InvariantCulture), th);
                SetCell(table, r, 2, pyeong ? (area * 0.3025).ToString("0.##", CultureInfo.InvariantCulture) : "", th);
                SetCell(table, r, 3, cx.ToString("0.##", CultureInfo.InvariantCulture) + ", " + cy.ToString("0.##", CultureInfo.InvariantCulture), th);
                r++; no++;
            }
            double sum = list.Sum(x => x.area);
            SetCell(table, r, 0, "합계", th);
            SetCell(table, r, 1, sum.ToString(areaFmt, CultureInfo.InvariantCulture), th);
            SetCell(table, r, 2, pyeong ? (sum * 0.3025).ToString("0.##", CultureInfo.InvariantCulture) : "", th);
            SetCell(table, r, 3, list.Count + "개 구획", th);
            space.AppendEntity(table);
            global::DaonCad.Core.AnnotationFont.Register(tr, table, true);
            table.GenerateLayout();
        }

        private static void SetCell(Table table, int row, int col, string text, double h)
        {
            table.Cells[row, col].TextString = text ?? "";
            table.Cells[row, col].TextHeight = h;
            table.Cells[row, col].Alignment = CellAlignment.MiddleCenter;
        }

        private static double Shoelace(IList<(double x, double y)> p)
        {
            double a = 0; int n = p.Count;
            for (int i = 0; i < n; i++) { int j = (i + 1) % n; a += p[i].x * p[j].y - p[j].x * p[i].y; }
            return a / 2;
        }

        private static (double x, double y) Centroid(IList<(double x, double y)> p)
        {
            int n = p.Count; if (n == 0) return (0, 0);
            double ax = 0, ay = 0, a = 0;
            for (int i = 0; i < n; i++)
            { int j = (i + 1) % n; double t = p[i].x * p[j].y - p[j].x * p[i].y; a += t; ax += (p[i].x + p[j].x) * t; ay += (p[i].y + p[j].y) * t; }
            return a == 0 ? (p[0].x, p[0].y) : (ax / (3 * a), ay / (3 * a));
        }

        private static bool PointInPoly((double x, double y) p, IList<(double x, double y)> ring)
        {
            bool c = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                var a = ring[i]; var b = ring[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) c = !c;
            }
            return c;
        }
    }

    public sealed class InternalBoundarySettings
    {
        [Setting("폐합 허용오차 (m)", "폐합", Column = 1, Tip = "끝점 간 이 거리 안이면 한 점으로 붙여 닫습니다")]
        public double Tolerance { get; set; } = 0.05;

        [Setting("외곽 경계선 사용", "폐합", Column = 1, Tip = "끄면 선택한 선·폴리선만으로 닫힌 경계를 폐합합니다 (B 모드)")]
        public bool UseOuter { get; set; } = true;

        [Setting("최소 면적 (㎡, 이보다 작은 조각 무시)", "폐합", Column = 1)]
        public double MinArea { get; set; } = 0.01;

        [Setting("구획 번호: 위→아래, 좌→우 순 (끄면 면적 큰 순)", "폐합", Column = 1)]
        public bool SortTopLeft { get; set; } = true;

        [Setting("구획 번호 표기", "표기", Column = 1)]
        public bool WriteNumber { get; set; } = true;

        [Setting("번호 머리말", "표기", Column = 1, Options = ",A-,구획 ,No.", EnableIf = "WriteNumber")]
        public string NumberPrefix { get; set; } = "";

        [Setting("면적 문자 표기", "표기", Column = 1)]
        public bool WriteArea { get; set; } = true;

        [Setting("면적 소수 자리", "표기", Column = 1)]
        public int AreaDecimals { get; set; } = 2;

        [Setting("평 함께 표기", "표기", Column = 1)]
        public bool ShowPyeong { get; set; } = true;

        [Setting("구획 색 채우기 (반투명 해치)", "표기", Column = 1)]
        public bool Hatch { get; set; }

        [Setting("문자 높이", "표기", Column = 1)]
        public double TextHeight { get; set; } = 1.5;

        [Setting("데이터 표(폐합면적) 생성", "데이터 표", Column = 1, Tip = "실행 끝에 표 위치를 지정 (Enter = 건너뜀)")]
        public bool MakeTable { get; set; } = true;

        [Setting("엑셀(xlsx)·CSV 저장", "데이터 표", Column = 1)]
        public bool ExportFile { get; set; }

        [Setting("내부 경계 레이어", "레이어", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-내부경계";

        [Setting("면적 문자 레이어", "레이어", Pick = PickKind.Layer)]
        public string AreaLayer { get; set; } = "DC-내부경계-면적";

        [Setting("해치 레이어", "레이어", Pick = PickKind.Layer)]
        public string HatchLayer { get; set; } = "DC-내부경계-해치";

        [Setting("데이터 표 레이어", "레이어", Pick = PickKind.Layer)]
        public string TableLayer { get; set; } = "DC-내부경계-표";
    }
}

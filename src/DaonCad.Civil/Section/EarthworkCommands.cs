using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Terrain;
using DaonCad.Civil.Area;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Section.EarthworkCommands))]

namespace DaonCad.Civil.Section
{
    public sealed class VolumeSettings
    {
        [Setting("격자 크기 (m)", "계산", Tip = "작을수록 정확하고 오래 걸린다. 드론 지형은 0.5~2m")]
        public double Cell { get; set; } = 1;

        [Setting("경계 폴리선 안만 계산", "계산")]
        public bool UseBoundary { get; set; }

        [Setting("경사면 계획고 사용", "경사면", Tip = "끄면 수평 계획고. 켜면 기준점 EL과 경사를 입력해 경사 계획면으로 계산.")]
        public bool SlopePlane { get; set; }

        [Setting("X방향 기울기 (%)", "경사면", EnableIf = "SlopePlane", Tip = "양수면 +X 방향으로 오르막")]
        public double SlopeX { get; set; }

        [Setting("Y방향 기울기 (%)", "경사면", EnableIf = "SlopePlane")]
        public double SlopeY { get; set; }

        [Setting("결과 문자 높이", "결과", Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2.5;

        [Setting("소수 자리", "결과")]
        public int Decimals { get; set; } = 2;

        [Setting("결과 표 레이어", "결과", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-토공-결과";

        [Setting("엑셀로도 내보내기", "결과")]
        public bool ToExcel { get; set; }
    }

    public enum EwtSpace
    {
        [Label("모형 + 모든 배치")] All,
        [Label("모형만")] Model,
        [Label("배치만")] Layouts,
        [Label("현재 공간")] Current,
    }

    public enum TableKind
    {
        [Label("속성 블록 (태그 값)")] Attribute,
        [Label("일반 블록 + 문자 (칸 영역 등록)")] Plain,
    }

    public sealed class EarthTableSettings
    {
        [Setting("토적표 형식", "토적표", Radio = true)]
        public TableKind Kind { get; set; } = TableKind.Attribute;

        [Setting("도면 전체에서 찾기", "토적표", Tip = "해제하면 실행 중 토적표 블록 선택")]
        public bool AllInDrawing { get; set; } = true;

        [Setting("측점 순서로 정렬", "토적표")]
        public bool SortByStation { get; set; } = true;

        [Setting("측점 구분", "토적표", Radio = true)]
        public StationKind StationKind { get; set; } = StationKind.Sta;

        [Setting("NO 측점 간격 (m)", "토적표", EnableIf = "StationKind=No")]
        public double NoInterval { get; set; } = 20;

        [Setting("검색 대상", "토적표", Tip = "도면 전체에서 찾을 때 볼 공간")]
        public EwtSpace Space { get; set; } = EwtSpace.All;

        [Setting("여러 도면 한 번에 (도면 파일 선택)", "토적표", Tip = "같은 도로의 횡단면도 파일들만 고르세요. 다른 도로를 섞으면 측점이 겹칩니다")]
        public bool MultiDrawings { get; set; }

        [Setting("측점 거리(누가거리) 열도 내보내기", "내보내기", Column = 1)]
        public bool WithDistance { get; set; } = true;

        [Setting("항목 사이 한 열씩 띄우기", "내보내기", Column = 1, Tip = "수식이 있는 시트에 '내용 있는 셀만 붙여넣기' 할 때")]
        public bool GapColumns { get; set; }

        [Setting("엑셀 시트 선택", "내보내기", Column = 1, EnableIf = "!SaveFile", Tip = "열린 엑셀의 시트를 골라 활성 셀부터 씀")]
        public bool ChooseSheet { get; set; }

        [Setting("xlsx·csv 파일로 저장 (엑셀 연결 안 함)", "내보내기", Column = 1)]
        public bool SaveFile { get; set; }

        // 등록 결과 (설정창에는 안 보임)
        public string BlockName { get; set; } = "";
        public string StationTag { get; set; } = "";
        /// <summary>속성: "태그;태그" / 일반: "이름|x1,y1,x2,y2;…" (블록 좌표). 첫 항목이 측점.</summary>
        public string Items { get; set; } = "";
    }

    /// <summary>
    /// SVV 삼각망 비교 토공량 — 현황·계획 두 삼각망(3D면)의 높이 차로 깎기·쌓기 양을 낸다.
    /// XSEX 토적표 내용 엑셀로 — 횡단면도 토적표 블록(속성 또는 칸 영역 등록)의 값을 측점 순서로 엑셀에.
    /// </summary>
    public sealed class EarthworkCommands
    {
        [CommandMethod("DAONCAD", "SVV", CommandFlags.Modal)]
        public void Volume()
        {
            const string code = "SVV";
            var s = SettingsStore.Load<VolumeSettings>(code);
            if (SettingsDialog.Show(code, "삼각망 비교 토공량",
                    "현황 지표면과 계획 지표면(각각 SVT 삼각망 3D면)을 격자로 비교해 깎기(절토)·쌓기(성토) 양을 계산합니다.", s,
                    new[] { new DialogAction("go", "계산") }) == null) return;

            var a = TerrainSource.SelectFaces("현황 지표면 삼각망(3D면) 선택: ");
            if (a == null) return;
            var b = TerrainSource.SelectFaces("계획 지표면 삼각망(3D면) 선택: ");
            if (b == null) return;
            List<(double x, double y)> poly = null;
            if (s.UseBoundary)
            {
                var bid = Acad.PickCurve("계산 범위 경계 폴리선 선택: ");
                if (bid.IsNull) return;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    poly = TerrainSource.Vertices((Entity)tr.GetObject(bid, OpenMode.ForRead), tr, out _, out _).Select(p => (p.X, p.Y)).ToList();
            }

            Tin ta, tb;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                ta = TerrainSource.FromFaces(tr, a);
                tb = TerrainSource.FromFaces(tr, b);
            }
            var la = ta.BoundaryLoops().SelectMany(l => l).ToList();
            var lb = tb.BoundaryLoops().SelectMany(l => l).ToList();
            if (la.Count == 0 || lb.Count == 0) { Acad.Write("\n삼각망 범위를 읽지 못했습니다."); return; }
            double minX = Math.Max(la.Min(p => p.x), lb.Min(p => p.x)), maxX = Math.Min(la.Max(p => p.x), lb.Max(p => p.x));
            double minY = Math.Max(la.Min(p => p.y), lb.Min(p => p.y)), maxY = Math.Min(la.Max(p => p.y), lb.Max(p => p.y));
            if (poly != null)
            {
                minX = Math.Max(minX, poly.Min(p => p.x)); maxX = Math.Min(maxX, poly.Max(p => p.x));
                minY = Math.Max(minY, poly.Min(p => p.y)); maxY = Math.Min(maxY, poly.Max(p => p.y));
            }
            if (maxX <= minX || maxY <= minY) { Acad.Write("\n두 지표면이 겹치는 범위가 없습니다."); return; }
            double cells = (maxX - minX) / s.Cell * ((maxY - minY) / s.Cell);
            if (cells > 2e7) { Acad.Write($"\n격자가 너무 많습니다 ({cells:N0}칸). 격자 크기를 키워 주세요."); return; }

            var r = SectionMath.Volume(ta.ZAt, tb.ZAt, minX, minY, maxX, maxY, s.Cell, poly == null ? null : (Func<double, double, bool>)((x, y) => SectionMath.InPolygon(poly, x, y)));
            var rows = new List<object[]>
            {
                new object[] { "깎기 (절토) ㎥", Math.Round(r.cut, s.Decimals) },
                new object[] { "쌓기 (성토) ㎥", Math.Round(r.fill, s.Decimals) },
                new object[] { "차이 (쌓기 − 깎기) ㎥", Math.Round(r.fill - r.cut, s.Decimals) },
                new object[] { "계산 면적 ㎡", Math.Round(r.area, s.Decimals) },
                new object[] { "격자 크기 m", s.Cell },
            };
            Acad.Write($"\n깎기 {r.cut.ToString("N" + s.Decimals, CultureInfo.InvariantCulture)}㎥, 쌓기 {r.fill.ToString("N" + s.Decimals, CultureInfo.InvariantCulture)}㎥, 면적 {r.area:N1}㎡ (격자 {r.cells:N0}칸)");
            var ins = Acad.GetPoint("결과 표 삽입점 지정 (엔터 = 표 안 그림): ");
            if (ins != null)
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Tables.Draw(tr, ins.Value, new[] { "항목", "값" }, rows, s.TextHeight, s.Layer, s.Decimals);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            if (s.ToExcel) Tables.ToExcel(new[] { "항목", "값" }, rows);
        }

        // ── QTYPLAN: 평면물량 (수평 계획고) ──────────────────────────────
        /// <summary>
        /// 현황 지표면(3D면)과 단일 수평 계획고 사이의 깎기(절토)·쌓기(성토) 물량을 계산한다.
        /// SVV(두 삼각망 비교)와 달리 수평 계획고 하나만 입력하면 되어 간편하다.
        /// </summary>
        [CommandMethod("DAONCAD", "QTYPLAN", CommandFlags.Modal)]
        public void PlanVolume()
        {
            const string code = "QTYPLAN";
            var s = SettingsStore.Load<VolumeSettings>(code);
            if (SettingsDialog.Show(code, "평면물량 (수평 계획고)",
                "현황 지표면(3D면)과 지정한 수평 계획고 사이의 깎기(절토)·쌓기(성토) 물량을 계산합니다.", s,
                new[] { new DialogAction("go", "계산") }) == null) return;

            var a = TerrainSource.SelectFaces("현황 지표면 삼각망(3D면) 선택: ");
            if (a == null) return;

            double planEl = 0, gx = 0, gy = 0, baseX = 0, baseY = 0;
            string planeDesc;
            if (s.SlopePlane)
            {
                var pt = Acad.GetPoint("경사면 기준점 선택 (EL이 기준 계획고인 지점): ");
                if (pt == null) return;
                baseX = pt.Value.X; baseY = pt.Value.Y; planEl = pt.Value.Z;
                gx = s.SlopeX / 100.0; gy = s.SlopeY / 100.0;
                planeDesc = "경사면 계획고";
            }
            else
            {
                var ask = Acad.GetString("수평 계획고 (EL) 입력 (엔터 = 점으로 지정): ", true)?.Trim();
                if (!string.IsNullOrEmpty(ask) && double.TryParse(ask, NumberStyles.Float, CultureInfo.InvariantCulture, out planEl))
                {
                    // 숫자로 입력됨
                }
                else
                {
                    var pt = Acad.GetPoint("수평 계획고를 가리키는 점 선택: ");
                    if (pt == null) return;
                    planEl = pt.Value.Z;
                }
                planeDesc = "수평 계획고";
            }

            List<(double x, double y)> poly = null;
            if (s.UseBoundary)
            {
                var bid = Acad.PickCurve("계산 범위 경계 폴리선 선택: ");
                if (bid.IsNull) return;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    poly = TerrainSource.Vertices((Entity)tr.GetObject(bid, OpenMode.ForRead), tr, out _, out _).Select(p => (p.X, p.Y)).ToList();
            }

            Tin ta;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                ta = TerrainSource.FromFaces(tr, a);
            var bnd = ta.BoundaryLoops().SelectMany(l => l).ToList();
            if (bnd.Count == 0) { Acad.Write("\n삼각망 범위를 읽지 못했습니다."); return; }
            double minX = bnd.Min(p => p.x), maxX = bnd.Max(p => p.x);
            double minY = bnd.Min(p => p.y), maxY = bnd.Max(p => p.y);
            if (poly != null)
            {
                minX = Math.Max(minX, poly.Min(p => p.x)); maxX = Math.Min(maxX, poly.Max(p => p.x));
                minY = Math.Max(minY, poly.Min(p => p.y)); maxY = Math.Min(maxY, poly.Max(p => p.y));
            }
            if (maxX <= minX || maxY <= minY) { Acad.Write("\n계산 범위가 비어 있습니다."); return; }
            double cells = (maxX - minX) / s.Cell * ((maxY - minY) / s.Cell);
            if (cells > 2e7) { Acad.Write($"\n격자가 너무 많습니다 ({cells:N0}칸). 격자 크기를 키워 주세요."); return; }

            Func<double, double, double?> design = s.SlopePlane
                ? (Func<double, double, double?>)((x, y) => PlaneElev(planEl, gx, gy, baseX, baseY, x, y))
                : (Func<double, double, double?>)((x, y) => planEl);
            var r = SectionMath.Volume(ta.ZAt, design, minX, minY, maxX, maxY, s.Cell,
                poly == null ? null : (Func<double, double, bool>)((x, y) => SectionMath.InPolygon(poly, x, y)));
            string planeInfo = s.SlopePlane
                ? $"경사면 기준 EL {planEl:N3} ({s.SlopeX:0.##}% X / {s.SlopeY:0.##}% Y)"
                : $"수평 계획고 EL {planEl:N3}";
            var rows = new List<object[]>
            {
                new object[] { planeDesc, planeInfo.Trim() },
                new object[] { "깎기 (절토) ㎥", Math.Round(r.cut, s.Decimals) },
                new object[] { "쌓기 (성토) ㎥", Math.Round(r.fill, s.Decimals) },
                new object[] { "차이 (쌓기 − 깎기) ㎥", Math.Round(r.fill - r.cut, s.Decimals) },
                new object[] { "계산 면적 ㎡", Math.Round(r.area, s.Decimals) },
                new object[] { "격자 크기 m", s.Cell },
            };
            Acad.Write($"\n{planeInfo.Replace("수평 계획고 EL", "수평 계획고")} → 깎기 {r.cut.ToString("N" + s.Decimals, CultureInfo.InvariantCulture)}㎥, 쌓기 {r.fill.ToString("N" + s.Decimals, CultureInfo.InvariantCulture)}㎥, 면적 {r.area:N1}㎡ (격자 {r.cells:N0}칸)");
            var ins = Acad.GetPoint("결과 표 삽입점 지정 (엔터 = 표 안 그림): ");
            if (ins != null)
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Tables.Draw(tr, ins.Value, new[] { "항목", "값" }, rows, s.TextHeight, s.Layer, s.Decimals);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            if (s.ToExcel) Tables.ToExcel(new[] { "항목", "값" }, rows);
        }

        /// <summary>경사면 설계면의 높이. gx·gy는 X/Y방향 기울기(단위당).</summary>
        public static double PlaneElev(double el, double gx, double gy, double bx, double by, double x, double y)
            => el + gx * (x - bx) + gy * (y - by);

        // ── XSEX ────────────────────────────────────────

        [CommandMethod("DAONCAD", "XSEX", CommandFlags.Modal)]
        public void TableToExcel()
        {
            const string code = "XSEX";
            var s = SettingsStore.Load<EarthTableSettings>(code);
            string info = Registered(s);
            while (true)
            {
                var key = SettingsDialog.Show(code, "토적표 내용 엑셀로",
                    "횡단면도의 토적표 값을 측점 순서로 엑셀에 내보냅니다. 먼저 [토적표 등록]으로 블록과 칸을 등록하세요.", s,
                    new[] { new DialogAction("REG", "토적표 등록"), new DialogAction("EDIT", "항목 수정") { EnableIf = "!MultiDrawings" },
                            new DialogAction("SHOW", "도면에 항목 확인"), new DialogAction("SAVE", "목록 저장"), new DialogAction("OPEN", "목록 열기"),
                            new DialogAction("go", "엑셀로 내보내기") }, info);
                if (key == null) return;
                switch (key)
                {
                    case "REG": info = Register(s) ?? info; SettingsStore.Save(code, s); continue;
                    case "EDIT": info = EditItems(s) ?? info; SettingsStore.Save(code, s); continue;
                    case "SHOW": info = ShowItems(s) ?? info; continue;
                    case "SAVE": info = SaveItems(s) ?? info; continue;
                    case "OPEN": info = OpenItems(s) ?? info; SettingsStore.Save(code, s); continue;
                }
                if (string.IsNullOrEmpty(s.BlockName)) { info = "먼저 토적표를 등록하세요."; continue; }
                break;
            }
            SettingsStore.Save(code, s);
            var msg = Export(s);
            if (msg != null) Acad.Write("\n" + msg);
        }

        private static string Serialize(List<(string name, double x1, double y1, double x2, double y2)> items, TableKind kind)
        {
            string N(double v) => v.ToString("R", CultureInfo.InvariantCulture);
            return string.Join(";", items.Select(i => kind == TableKind.Attribute || (i.x1 == 0 && i.x2 == 0 && i.y1 == 0 && i.y2 == 0)
                ? i.name : i.name + "|" + string.Join(",", N(i.x1), N(i.y1), N(i.x2), N(i.y2))));
        }

        /// <summary>항목 이름 수정·삭제·순서 변경, 선택 항목 위/아래에 새 칸 추가 (첫 항목 = 측점은 이름만 수정)</summary>
        private static string EditItems(EarthTableSettings s)
        {
            var items = Items(s);
            if (items.Count == 0) return "등록된 항목이 없습니다.";
            int k = Acad.IsConsole ? 0 : ListPicker.ChooseOne("수정할 항목 선택", items.Select((x, n) => (n == 0 ? "[측점] " : "") + x.name).ToList());
            if (k < 0) return null;
            var keys = k == 0 ? new[] { "R" } : s.Kind == TableKind.Attribute ? new[] { "R", "D", "U", "N" } : new[] { "R", "D", "U", "N", "A", "B", "P" };
            var kw = Acad.AskKeyword(k == 0 ? "\n[이름 수정(R)] <R>: "
                : s.Kind == TableKind.Attribute ? "\n[이름 수정(R)/삭제(D)/위로(U)/아래로(N)] <R>: "
                : "\n[이름 수정(R)/삭제(D)/위로(U)/아래로(N)/위에 추가(A)/아래에 추가(B)/위치 수정(P)] <R>: ", keys, "R");
            if (kw == null) return null;
            var it = items[k];
            switch (kw)
            {
                case "R":
                    var nm = Acad.GetString($"새 이름 <{it.name}>: ", allowSpaces: true);
                    if (!string.IsNullOrWhiteSpace(nm)) items[k] = (nm.Replace("|", "").Replace(";", "").Trim(), it.x1, it.y1, it.x2, it.y2);
                    if (k == 0 && s.Kind == TableKind.Attribute) s.StationTag = items[0].name;
                    break;
                case "D": items.RemoveAt(k); break;
                case "U": if (k > 1) { items.RemoveAt(k); items.Insert(k - 1, it); } break;
                case "N": if (k < items.Count - 1) { items.RemoveAt(k); items.Insert(k + 1, it); } break;
                case "A": case "B": case "P":
                    {
                        var box = PickBox(s, kw == "P" ? it.name : "새 항목");
                        if (box == null) return null;
                        if (kw == "P") { items[k] = (it.name, box.Value.x1, box.Value.y1, box.Value.x2, box.Value.y2); break; }
                        var nn = Acad.GetString("항목 이름 입력: ", allowSpaces: true);
                        if (string.IsNullOrWhiteSpace(nn)) nn = "항목" + items.Count;
                        items.Insert(kw == "A" ? k : k + 1, (nn.Replace("|", "").Replace(";", "").Trim(), box.Value.x1, box.Value.y1, box.Value.x2, box.Value.y2));
                        break;
                    }
            }
            s.Items = Serialize(items, s.Kind);
            return Registered(s);
        }

        /// <summary>등록 블록 하나를 골라 칸 영역을 그 블록 좌표로 받는다</summary>
        private static (double x1, double y1, double x2, double y2)? PickBox(EarthTableSettings s, string label)
        {
            var o = new PromptEntityOptions($"\n기준 토적표 블록 선택 ('{s.BlockName}'): ");
            o.SetRejectMessage("\n블록을 선택하세요.");
            o.AddAllowedClass(typeof(BlockReference), true);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status != PromptStatus.OK) return null;
            Matrix3d inv;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                inv = ((BlockReference)tr.GetObject(r.ObjectId, OpenMode.ForRead)).BlockTransform.Inverse();
            var a = Acad.GetPoint(label + " 칸 영역 첫 모서리 지정: ");
            if (a == null) return null;
            var cr = Acad.Ed.GetCorner(new PromptCornerOptions("\n반대 모서리 지정: ", a.Value));
            if (cr.Status != PromptStatus.OK) return null;
            var p1 = a.Value.TransformBy(inv);
            var p2 = cr.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem).TransformBy(inv);
            return (Math.Min(p1.X, p2.X), Math.Min(p1.Y, p2.Y), Math.Max(p1.X, p2.X), Math.Max(p1.Y, p2.Y));
        }

        /// <summary>선택한 토적표에 등록 칸을 사각형·이름으로 그려 확인 (레이어 DC-토적표-항목, 확인 후 지워도 됨)</summary>
        private static string ShowItems(EarthTableSettings s)
        {
            if (s.Kind == TableKind.Attribute) return "속성 블록은 태그로 읽으므로 칸 영역이 없습니다.";
            var items = Items(s);
            if (items.Count == 0) return "등록된 항목이 없습니다.";
            var o = new PromptEntityOptions("\n항목을 표시할 토적표 블록 선택: ");
            o.SetRejectMessage("\n블록을 선택하세요.");
            o.AddAllowedClass(typeof(BlockReference), true);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status != PromptStatus.OK) return null;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var br = (BlockReference)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                var m = br.BlockTransform;
                const string layer = "DC-토적표-항목";
                Acad.EnsureLayer(tr, layer, 1);
                foreach (var it in items)
                {
                    var pts = new[] { new Point3d(it.x1, it.y1, 0), new Point3d(it.x2, it.y1, 0), new Point3d(it.x2, it.y2, 0), new Point3d(it.x1, it.y2, 0) }
                        .Select(q => q.TransformBy(m)).Select(q => new Point2d(q.X, q.Y)).ToList();
                    ((Polyline)tr.GetObject(Acad.AddPolyline(tr, pts, layer, 0), OpenMode.ForWrite)).Closed = true;
                    double h = Math.Max(0.1, Math.Abs(it.y2 - it.y1) * Math.Abs(br.ScaleFactors.Y) * 0.35);
                    Acad.AddText(tr, new Point3d(pts[3].X, pts[3].Y + h * 0.2, 0), h, it.name, layer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            return $"항목 {items.Count}개를 'DC-토적표-항목' 레이어에 표시했습니다.";
        }

        private static string SaveItems(EarthTableSettings s)
        {
            if (string.IsNullOrEmpty(s.BlockName)) return "등록된 토적표가 없습니다.";
            var path = Tables.PickSaveFile("토적표 항목 목록 저장", "텍스트 파일 (*.txt)|*.txt", "토적표항목.txt");
            if (string.IsNullOrEmpty(path)) return null;
            File.WriteAllText(path, string.Join("\r\n", "DAONCAD-XSEX", s.Kind.ToString(), s.BlockName, s.StationTag ?? "", s.Items ?? ""), new UTF8Encoding(true));
            return "목록 저장: " + path;
        }

        private static string OpenItems(EarthTableSettings s)
        {
            var path = Acad.PickFile("토적표 항목 목록 열기", "텍스트 파일 (*.txt)|*.txt");
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            var lines = File.ReadAllLines(path, Encoding.UTF8);
            if (lines.Length < 5 || lines[0].Trim() != "DAONCAD-XSEX") return "다온CAD 토적표 항목 목록 파일이 아닙니다.";
            if (Enum.TryParse<TableKind>(lines[1].Trim(), out var kind)) s.Kind = kind;
            s.BlockName = lines[2].Trim();
            s.StationTag = lines[3].Trim();
            s.Items = lines[4].Trim();
            return Registered(s);
        }

        private static string Registered(EarthTableSettings s) =>
            string.IsNullOrEmpty(s.BlockName) ? "등록된 토적표 없음"
            : $"등록: 블록 '{s.BlockName}', 항목 {Items(s).Count}개 ({string.Join(", ", Items(s).Select(i => i.name).Take(8))})";

        private static List<(string name, double x1, double y1, double x2, double y2)> Items(EarthTableSettings s)
        {
            var r = new List<(string, double, double, double, double)>();
            foreach (var part in (s.Items ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split('|');
                if (kv.Length == 1) { r.Add((kv[0], 0, 0, 0, 0)); continue; }
                var n = kv[1].Split(',').Select(t => double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0).ToArray();
                if (n.Length == 4) r.Add((kv[0], Math.Min(n[0], n[2]), Math.Min(n[1], n[3]), Math.Max(n[0], n[2]), Math.Max(n[1], n[3])));
            }
            return r;
        }

        private static string Register(EarthTableSettings s)
        {
            var o = new PromptEntityOptions("\n토적표 블록 선택: ");
            o.SetRejectMessage("\n블록을 선택하세요.");
            o.AddAllowedClass(typeof(BlockReference), true);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status != PromptStatus.OK) return null;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var br = (BlockReference)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                var name = BlockName(tr, br);
                if (s.Kind == TableKind.Attribute)
                {
                    var tags = new List<string>();
                    foreach (ObjectId id in br.AttributeCollection)
                        if (tr.GetObject(id, OpenMode.ForRead) is AttributeReference ar) tags.Add(ar.Tag);
                    if (tags.Count == 0) return "속성이 없는 블록입니다. 토적표 형식을 '일반 블록'으로 바꿔 주세요.";
                    int k = Acad.IsConsole ? Math.Max(0, tags.FindIndex(t => t.Contains("측점") || t.ToUpperInvariant().Contains("STA")))
                        : ListPicker.ChooseOne("측점 값이 있는 태그 선택", tags);
                    if (k < 0) return null;
                    s.BlockName = name;
                    s.StationTag = tags[k];
                    s.Items = string.Join(";", new[] { tags[k] }.Concat(tags.Where((t, i) => i != k)));
                    return Registered(s);
                }
                var inv = br.BlockTransform.Inverse();
                var list = new List<string>();
                string Corner(string label)
                {
                    var a = Acad.GetPoint(label + " 칸 영역 첫 모서리 지정 (끝내려면 엔터): ");
                    if (a == null) return null;
                    var cr = Acad.Ed.GetCorner(new PromptCornerOptions("\n반대 모서리 지정: ", a.Value));
                    if (cr.Status != PromptStatus.OK) return null;
                    var p1 = a.Value.TransformBy(inv);
                    var p2 = cr.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem).TransformBy(inv);
                    return string.Join(",", new[] { p1.X, p1.Y, p2.X, p2.Y }.Select(v => v.ToString("R", CultureInfo.InvariantCulture)));
                }
                var sta = Corner("측점 값이 있는");
                if (sta == null) return null;
                list.Add("측점|" + sta);
                while (true)
                {
                    var c = Corner("토공 항목 값이 있는");
                    if (c == null) break;
                    var nm = Acad.GetString("항목 이름 입력 (예: 깎기토사): ", allowSpaces: true);
                    if (string.IsNullOrWhiteSpace(nm)) nm = "항목" + list.Count;
                    list.Add(nm.Replace("|", "").Replace(";", "") + "|" + c);
                }
                s.BlockName = name;
                s.StationTag = "측점";
                s.Items = string.Join(";", list);
                return Registered(s);
            }
        }

        private static string BlockName(Transaction tr, BlockReference br) =>
            ((BlockTableRecord)tr.GetObject(br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord, OpenMode.ForRead)).Name;

        private static string Export(EarthTableSettings s)
        {
            var items = Items(s);
            var rows = new List<(double? sta, object[] vals)>();
            var notes = new List<string>();
            if (s.MultiDrawings)
            {
                var files = PickDrawings();
                if (files == null || files.Count == 0) return null;
                foreach (var f in files)
                {
                    try
                    {
                        using (var db = new Database(false, true))
                        {
                            db.ReadDwgFile(f, FileOpenMode.OpenForReadAndAllShare, true, "");
                            db.CloseInput(true);
                            using (var tr = db.TransactionManager.StartTransaction())
                            {
                                int n = Collect(db, tr, s, items, null, rows);
                                notes.Add($"{Path.GetFileName(f)} {n}개");
                                tr.Commit();
                            }
                        }
                    }
                    catch (System.Exception ex) { notes.Add($"{Path.GetFileName(f)} 읽기 실패({ex.Message})"); }
                }
            }
            else
            {
                ObjectId[] picked = null;
                if (!s.AllInDrawing)
                {
                    var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n토적표 블록들 선택: " },
                        new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") }));
                    if (sel.Status != PromptStatus.OK) return "토적표 블록이 없습니다.";
                    picked = sel.Value.GetObjectIds();
                }
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    Collect(Acad.Db, tr, s, items, picked, rows);
            }
            if (rows.Count == 0) return $"블록 '{s.BlockName}' 토적표를 찾지 못했습니다." + (notes.Count > 0 ? " (" + string.Join(", ", notes) + ")" : "");
            var ordered = s.SortByStation ? rows.OrderBy(r => r.sta ?? double.MaxValue).ToList() : rows;
            var dup = ordered.Where(r => r.sta.HasValue).GroupBy(r => Math.Round(r.sta.Value, 3)).Count(g => g.Count() > 1);
            var (header, outRows) = AreaTableMath.Layout(items.Select(i => i.name).ToList(), ordered, s.WithDistance, s.GapColumns);
            bool ok;
            if (s.SaveFile)
            {
                var path = Tables.PickSaveFile("토적표 내용 저장", "엑셀 파일 (*.xlsx)|*.xlsx|CSV 파일 (*.csv)|*.csv", "토적표.xlsx");
                if (string.IsNullOrEmpty(path)) return null;
                if (path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) Tables.ToCsv(path, header, outRows);
                else Tables.ToXlsx(path, header, outRows, "토적표");
                ok = true;
            }
            else
            {
                if (s.ChooseSheet && !Acad.IsConsole)
                    try { var app = ExcelLink.GetExcel(true); if (app != null) ExcelLink.ChooseSheet(app); } catch (System.Exception) { }
                ok = Tables.ToExcel(header, outRows);
            }
            return ok ? $"토적표 {rows.Count}개 내보냄" + (notes.Count > 0 ? " — " + string.Join(", ", notes) : "") + (dup > 0 ? $" ※ 같은 측점 {dup}곳 (다른 도로 도면이 섞였는지 확인)" : "") : null;
        }

        private static List<string> PickDrawings()
        {
            if (Acad.IsConsole)
            {
                var line = Acad.GetString("횡단면도 파일 경로들 (; 로 구분): ", allowSpaces: true);
                return string.IsNullOrWhiteSpace(line) ? null : line.Split(';').Select(x => x.Trim().Trim('"')).Where(File.Exists).ToList();
            }
            return PickDrawingsDialog();
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static List<string> PickDrawingsDialog()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "다온CAD — 횡단면도 도면 선택 (여러 개)", Filter = "도면 (*.dwg)|*.dwg", Multiselect = true, CheckFileExists = true };
            return dlg.ShowDialog() == true ? dlg.FileNames.ToList() : null;
        }

        /// <summary>한 도면(db)에서 등록 토적표를 찾아 행 추가. picked 가 있으면 그 블록만. 반환 = 찾은 개수</summary>
        private static int Collect(Database db, Transaction tr, EarthTableSettings s, List<(string name, double x1, double y1, double x2, double y2)> items,
            ObjectId[] picked, List<(double? sta, object[] vals)> rows)
        {
            var ids = new List<ObjectId>();
            if (picked != null) ids.AddRange(picked);
            else
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                foreach (ObjectId sid in bt)
                {
                    var space = (BlockTableRecord)tr.GetObject(sid, OpenMode.ForRead);
                    if (!space.IsLayout) continue;
                    bool isModel = sid == bt[BlockTableRecord.ModelSpace];
                    if (s.Space == EwtSpace.Model && !isModel) continue;
                    if (s.Space == EwtSpace.Layouts && isModel) continue;
                    if (s.Space == EwtSpace.Current && db == Acad.Db && sid != db.CurrentSpaceId) continue;
                    if (s.Space == EwtSpace.Current && db != Acad.Db && !isModel) continue;
                    foreach (ObjectId id in space) if (id.ObjectClass.DxfName == "INSERT") ids.Add(id);
                }
            }
            var textCache = new Dictionary<ObjectId, List<(Point3d p, string t)>>();
            int found = 0;
            foreach (var id in ids)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br)) continue;
                if (!string.Equals(BlockName(tr, br), s.BlockName, StringComparison.OrdinalIgnoreCase)) continue;
                var vals = new object[items.Count];
                if (s.Kind == TableKind.Attribute)
                {
                    var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (ObjectId aid in br.AttributeCollection)
                        if (!aid.IsErased && tr.GetObject(aid, OpenMode.ForRead) is AttributeReference ar) map[ar.Tag] = ar.TextString;
                    for (int i = 0; i < items.Count; i++) vals[i] = Value(map.TryGetValue(items[i].name, out var v) ? v : "", i == 0);
                }
                else
                {
                    if (!textCache.TryGetValue(br.OwnerId, out var texts)) textCache[br.OwnerId] = texts = AllTexts(tr, br.OwnerId);
                    var inv = br.BlockTransform.Inverse();
                    for (int i = 0; i < items.Count; i++)
                    {
                        var it = items[i];
                        var hit = texts.Select(x => (q: x.p.TransformBy(inv), x.t))
                            .Where(x => x.q.X >= it.x1 && x.q.X <= it.x2 && x.q.Y >= it.y1 && x.q.Y <= it.y2)
                            .OrderByDescending(x => x.q.Y).ThenBy(x => x.q.X).Select(x => x.t).ToList();
                        vals[i] = Value(string.Join(" ", hit), i == 0);
                    }
                }
                rows.Add((Station.Parse(Convert.ToString(vals[0], CultureInfo.InvariantCulture), s.StationKind, s.NoInterval > 0 ? s.NoInterval : 20), vals));
                found++;
            }
            return found;
        }

        /// <summary>측점은 문자 그대로, 나머지는 숫자로 읽히면 숫자</summary>
        private static object Value(string text, bool isStation)
        {
            text = (text ?? "").Trim();
            if (isStation) return text;
            return double.TryParse(text.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? (object)d : text;
        }

        /// <summary>토적표 블록이 있는 공간(ownerId)의 문자들 — 배치·다른 도면의 토적표도 읽도록</summary>
        private static List<(Point3d p, string t)> AllTexts(Transaction tr, ObjectId ownerId)
        {
            var space = (BlockTableRecord)tr.GetObject(ownerId, OpenMode.ForRead);
            var list = new List<(Point3d, string)>();
            foreach (ObjectId id in space)
            {
                var o = tr.GetObject(id, OpenMode.ForRead);
                if (o is DBText t)
                {
                    var p = t.HorizontalMode == TextHorizontalMode.TextLeft && t.VerticalMode == TextVerticalMode.TextBase ? t.Position : t.AlignmentPoint;
                    if (t.Bounds.HasValue) { var b = t.Bounds.Value; p = new Point3d((b.MinPoint.X + b.MaxPoint.X) / 2, (b.MinPoint.Y + b.MaxPoint.Y) / 2, 0); }
                    list.Add((p, t.TextString));
                }
                else if (o is MText m)
                {
                    var p = m.Location;
                    if (m.Bounds.HasValue) { var b = m.Bounds.Value; p = new Point3d((b.MinPoint.X + b.MaxPoint.X) / 2, (b.MinPoint.Y + b.MaxPoint.Y) / 2, 0); }
                    list.Add((p, m.Text));
                }
            }
            return list;
        }
    }
}

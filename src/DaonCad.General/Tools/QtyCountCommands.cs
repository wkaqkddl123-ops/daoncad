using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tools.QtyCountCommands))]

namespace DaonCad.General.Tools
{
    // ── 개수 집계 공통: 대상 범위 ────────────────────────────────

    internal static class CountScope
    {
        public static readonly DialogAction[] Actions =
        {
            new DialogAction("ALL", "전체 (현재 공간)"),
            new DialogAction("ALLS", "전체 (모형+배치)"),
            new DialogAction("SEL", "도면에서 선택"),
            new DialogAction("DRAW", "폴리선 경계 그려서"),
            new DialogAction("PICK", "그려진 경계 선택"),
        };

        /// <summary>범위 안의 대상 객체. types = DXF 이름 쉼표 목록. 취소하면 null.</summary>
        public static List<ObjectId> Collect(string key, string types, bool excludeCrossing, bool deleteDrawn, bool excludeLocked, out int locked)
        {
            locked = 0;
            var typeSet = new HashSet<string>(types.Split(','), StringComparer.OrdinalIgnoreCase);
            List<ObjectId> ids;
            if (key == "SEL")
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n집계할 객체 선택: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, types) }));
                if (r.Status != PromptStatus.OK) return null;
                ids = r.Value.GetObjectIds().ToList();
            }
            else if (key == "ALL" || key == "ALLS")
            {
                ids = new List<ObjectId>();
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    foreach (var sp in Spaces(tr, key == "ALLS"))
                        foreach (ObjectId id in (BlockTableRecord)tr.GetObject(sp, OpenMode.ForRead))
                            if (typeSet.Contains(id.ObjectClass.DxfName)) ids.Add(id);
            }
            else
            {
                var ring = key == "DRAW" ? DrawRing(deleteDrawn) : PickRing();
                if (ring == null || ring.Count < 3) return null;
                ids = new List<ObjectId>();
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    foreach (ObjectId id in (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead))
                    {
                        if (!typeSet.Contains(id.ObjectClass.DxfName)) continue;
                        var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                        if (InRing(e, ring, excludeCrossing)) ids.Add(id);
                    }
            }
            if (excludeLocked)
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    ids = LenLabel.DropLocked(tr, ids, out locked).ToList();
            return ids;
        }

        public static IEnumerable<ObjectId> Spaces(Transaction tr, bool all)
        {
            if (!all) { yield return Acad.Db.CurrentSpaceId; yield break; }
            var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId id in bt)
                if (((BlockTableRecord)tr.GetObject(id, OpenMode.ForRead)).IsLayout) yield return id;
        }

        private static bool InRing(Entity e, List<Point2d> ring, bool excludeCrossing)
        {
            var ext = AreaGeom.Ext(e);
            if (ext == null) return false;
            var a = ext.Value.MinPoint; var b = ext.Value.MaxPoint;
            var corners = new[] { new Point2d(a.X, a.Y), new Point2d(b.X, a.Y), new Point2d(b.X, b.Y), new Point2d(a.X, b.Y) };
            int inside = corners.Count(c => AreaGeom.Inside(ring, c));
            if (inside == 4)
            {
                // 박스가 다 안에 있어도 경계 정점이 박스 안으로 파고들면 걸침
                bool vertexIn = ring.Any(p => p.X > a.X && p.X < b.X && p.Y > a.Y && p.Y < b.Y);
                return !excludeCrossing || !vertexIn;
            }
            if (excludeCrossing) return false;
            if (inside > 0) return true;
            Point3d? anchor = e is BlockReference br ? br.Position : e is DBText t ? t.Position : e is MText m ? m.Location : (Point3d?)null;
            if (anchor.HasValue && AreaGeom.Inside(ring, new Point2d(anchor.Value.X, anchor.Value.Y))) return true;
            return ring.Any(p => p.X >= a.X && p.X <= b.X && p.Y >= a.Y && p.Y <= b.Y);
        }

        private static List<Point2d> DrawRing(bool deleteDrawn)
        {
            var pts = new List<Point3d>();
            var ucs = Acad.Ed.CurrentUserCoordinateSystem;
            var first = Acad.Ed.GetPoint("\n경계 첫 점 지정: ");
            if (first.Status != PromptStatus.OK) return null;
            pts.Add(first.Value);
            while (true)
            {
                var o = new PromptPointOptions(pts.Count < 3 ? "\n다음 점 지정: " : "\n다음 점 지정 (엔터 = 닫고 끝): ")
                { UseBasePoint = true, BasePoint = pts[pts.Count - 1], UseDashedLine = true, AllowNone = pts.Count >= 3 };
                var r = Acad.Ed.GetPoint(o);
                if (r.Status == PromptStatus.None) break;
                if (r.Status != PromptStatus.OK) return null;
                pts.Add(r.Value);
            }
            var wcs = pts.Select(p => p.TransformBy(ucs)).ToList();
            if (!deleteDrawn)
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var pl = new Polyline();
                    for (int i = 0; i < wcs.Count; i++) pl.AddVertexAt(i, new Point2d(wcs[i].X, wcs[i].Y), 0, 0, 0);
                    pl.Closed = true;
                    Acad.Add(tr, pl, (string)Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("CLAYER"));
                    tr.Commit();
                }
            return wcs.Select(p => new Point2d(p.X, p.Y)).ToList();
        }

        private static List<Point2d> PickRing()
        {
            var o = new PromptEntityOptions("\n경계로 쓸 닫힌 객체(폴리선·원·타원) 선택: ");
            o.SetRejectMessage("\n폴리선·원·타원만 선택할 수 있습니다.");
            o.AddAllowedClass(typeof(Polyline), true); o.AddAllowedClass(typeof(Circle), true); o.AddAllowedClass(typeof(Ellipse), true);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status != PromptStatus.OK) return null;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var e = (Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                if (e is Polyline pl && !pl.Closed && pl.StartPoint.DistanceTo(pl.EndPoint) > 1e-9) { Acad.Write("\n닫힌 폴리선이 아닙니다."); return null; }
                return AreaGeom.Ring(e);
            }
        }

        /// <summary>쉼표 목록 와일드카드(* ?) 중 하나라도 맞으면 true. 목록이 비면 true.</summary>
        public static bool Match(string s, string patterns)
        {
            var list = (patterns ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            if (list.Count == 0) return true;
            return list.Any(p => Regex.IsMatch(s ?? "", "^" + Regex.Escape(p).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase));
        }

        /// <summary>결과 출력: 표(T)·엑셀(E)·명령창(C)</summary>
        public static string AskOutput() => Acad.AskKeyword("결과 [표 그리기(T)/엑셀로 내보내기(E)/명령창만(C)] <T>: ", new[] { "T", "E", "C" }, "T");

        public static void ToExcel(string[] header, List<string[]> rows, bool chooseSheet)
        {
            dynamic app = null;
            try { app = ExcelLink.GetExcel(true); } catch { }
            if (app == null)
            {
                var path = Xl.XlIo.AskSavePath("집계 결과 저장", "집계.csv");
                if (string.IsNullOrEmpty(path)) return;
                Xl.XlIo.WriteCsv(path, new[] { header }.Concat(rows));
                Acad.Write($"\n엑셀을 쓸 수 없어 CSV로 저장했습니다: {path}");
                return;
            }
            try
            {
                if (app.Workbooks.Count == 0) app.Workbooks.Add();
                if (chooseSheet && !ExcelLink.ChooseSheet(app)) return;
                dynamic start = app.ActiveCell;
                var all = new[] { header }.Concat(rows).ToList();
                for (int r = 0; r < all.Count; r++)
                    for (int c = 0; c < all[r].Length; c++)
                    {
                        string v = all[r][c] ?? "";
                        if (double.TryParse(v.Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && r > 0) start.Offset(r, c).Value2 = d;
                        else start.Offset(r, c).Value2 = v;
                    }
                app.Visible = true;
                Acad.Write($"\n엑셀에 {rows.Count}행을 내보냈습니다.");
            }
            catch (System.Exception ex) { Acad.Write("\n엑셀 내보내기 실패: " + ex.Message); }
        }

        public static void Report(string title, string[] header, List<string[]> rows)
        {
            Acad.Write($"\n=== {title} ===");
            Acad.Write("\n" + string.Join(" | ", header));
            foreach (var r in rows) Acad.Write("\n" + string.Join(" | ", r.Select(x => x ?? "")));
        }
    }

    // ── 표 설정 공통 ──────────────────────────────────────────

    public class CountTableSettings
    {
        [Setting("표 제목", "표 그리기", Column = 2, Order = 1)] public string Title { get; set; } = "";
        [Setting("번호 열", "표 그리기", Column = 2, Order = 2)] public bool NoCol { get; set; } = true;
        [Setting("비고 열", "표 그리기", Column = 2, Order = 3)] public bool RemarkCol { get; set; } = false;
        [Setting("표에 합계 표시", "표 그리기", Column = 2, Order = 4)] public bool Total { get; set; } = true;
        [Setting("목록에서 뺄 항목 (쉼표, * ? 사용)", "표 그리기", Column = 2, Order = 5)] public string ExcludeItems { get; set; } = "";
        [Setting("엑셀 시트 선택 기능 사용", "표 그리기", Column = 2, Order = 6)] public bool ChooseSheet { get; set; } = false;
        [Setting("표 그룹으로 묶기", "표 그리기", Column = 2, Order = 7)] public bool GroupTable { get; set; } = false;
        [Setting("문자 글꼴 (문자 스타일)", "표 그리기", Column = 2, Order = 8, Pick = PickKind.TextStyle)] public string TextStyle { get; set; } = "";
        [Setting("문자 높이", "표 그리기", Column = 2, Order = 9, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("문자 폭", "표 그리기", Column = 2, Order = 10)] public double WidthFactor { get; set; } = 1.0;
        [Setting("문자 레이어", "표 그리기", Column = 2, Order = 11, Pick = PickKind.Layer)] public string TextLayer { get; set; } = "DC-수량표-문자";
        [Setting("표 레이어", "표 그리기", Column = 2, Order = 12, Pick = PickKind.Layer)] public string TableLayer { get; set; } = "DC-수량표";
    }

    public enum DynName
    {
        [Label("이름(가시성)")] NameVis,
        [Label("가시성 이름만")] VisOnly,
        [Label("블록 이름만")] NameOnly,
    }

    public sealed class CblSettings : CountTableSettings
    {
        [Setting("동적 블록 모양별 (가시성)", "설정", Column = 0)] public bool ByVisibility { get; set; } = false;
        [Setting("표기 방식", "설정", Column = 0, EnableIf = "ByVisibility")] public DynName VisName { get; set; } = DynName.NameVis;
        [Setting("외부참조 제외", "설정", Column = 0)] public bool ExcludeXref { get; set; } = true;
        [Setting("블록 안의 블록", "설정", Column = 0)] public bool Nested { get; set; } = false;
        [Setting("경계에 걸리는 블록 제외", "설정", Column = 0)] public bool ExcludeCrossing { get; set; } = false;
        [Setting("폴리선 경계 그린 후 삭제", "설정", Column = 0)] public bool DeleteDrawn { get; set; } = true;
        [Setting("잠긴 레이어 블록 제외", "설정", Column = 0)] public bool ExcludeLocked { get; set; } = false;
        [Setting("지정 블록만 집계 (선택한 기준 블록)", "설정", Column = 0, Tip = "켜면 먼저 기준 블록 하나를 고르고, 범위 안에서 그 블록만 센다")] public bool OnlyPicked { get; set; } = false;
        [Setting("표에 블록 미리보기", "설정", Column = 0)] public bool Preview { get; set; } = true;
    }

    public enum Cbl2Mode
    {
        [Label("선택 영역 내 모든 블록")] All,
        [Label("지정 블록만 집계")] Picked,
    }

    public enum Cbl2Output
    {
        [Label("도면에 표로 작성")] Table,
        [Label("명령창에 결과 표시")] Command,
        [Label("전체 개수만 문자로 작성")] TotalText,
        [Label("블록 위치 선으로 연결")] Connect,
    }

    public sealed class Cbl2Settings
    {
        [Setting("집계 방식", "블록 집계", Radio = true)] public Cbl2Mode Mode { get; set; } = Cbl2Mode.All;
        [Setting("집계 결과", "블록 집계", Radio = true)] public Cbl2Output Output { get; set; } = Cbl2Output.Table;
        [Setting("동적 블록 모양별 (가시성)", "블록 집계")] public bool ByVisibility { get; set; } = false;
        [Setting("표기 방식", "블록 집계", EnableIf = "ByVisibility")] public DynName VisName { get; set; } = DynName.NameVis;
        [Setting("외부참조 제외", "블록 집계")] public bool ExcludeXref { get; set; } = true;
        [Setting("블록 안의 블록", "블록 집계", EnableIf = "Mode=All")] public bool Nested { get; set; } = false;
        [Setting("레이어별 집계", "블록 집계")] public bool ByLayer { get; set; } = false;
        [Setting("레이어별 소계", "블록 집계", EnableIf = "ByLayer")] public bool LayerSubtotal { get; set; } = false;
        [Setting("잠긴 레이어 블록 제외", "블록 집계")] public bool ExcludeLocked { get; set; } = false;

        [Setting("표 그룹 묶기", "표 설정", Column = 1, EnableIf = "Output=Table")] public bool GroupTable { get; set; } = false;
        [Setting("표에 블록 표기", "표 설정", Column = 1, EnableIf = "Output=Table")] public bool ShowBlock { get; set; } = true;
        [Setting("표에 이름 표기", "표 설정", Column = 1, EnableIf = "Output=Table")] public bool ShowName { get; set; } = true;
        [Setting("문자 높이", "표 설정", Column = 1, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("지정 레이어 사용 (해제 = 현재 레이어)", "표 설정", Column = 1)] public bool UseLayer { get; set; } = false;
        [Setting("레이어", "표 설정", Column = 1, EnableIf = "UseLayer", Pick = PickKind.Layer)] public string Layer { get; set; } = "DC-블록수량";
        [Setting("문자 머리말", "문자 설정", Column = 1, EnableIf = "Output=TotalText")] public string Prefix { get; set; } = "";
        [Setting("문자 꼬리말", "문자 설정", Column = 1, EnableIf = "Output=TotalText")] public string Suffix { get; set; } = "EA";
    }

    public sealed class CtexSettings : CountTableSettings
    {
        [Setting("경계에 걸리는 객체는 제외", "집계 방법", Column = 0)] public bool ExcludeCrossing { get; set; } = false;
        [Setting("폴리선 경계 그린 후 삭제", "집계 방법", Column = 0)] public bool DeleteDrawn { get; set; } = true;
        [Setting("단일행 문자 (TEXT)", "검색 대상", Column = 0)] public bool UseText { get; set; } = true;
        [Setting("여러 줄 문자 (MTEXT)", "검색 대상", Column = 0)] public bool UseMText { get; set; } = true;
        [Setting("블록 속성 값", "검색 대상", Column = 0)] public bool UseAttrib { get; set; } = false;
        [Setting("띄어쓰기 무시", "검색 대상", Column = 0)] public bool IgnoreSpaces { get; set; } = false;
        [Setting("포함 문자만 집계 (쉼표, * ? 사용)", "검색 대상", Column = 0)] public string Include { get; set; } = "";
        [Setting("한글만 있는 문자 제외", "검색 대상", Column = 0)] public bool ExcludeHangul { get; set; } = false;
        [Setting("숫자만 있는 문자 제외", "검색 대상", Column = 0)] public bool ExcludeDigits { get; set; } = false;
        [Setting("잠긴 레이어 객체 제외", "검색 대상", Column = 0)] public bool ExcludeLocked { get; set; } = false;
    }

    public sealed class CecSettings : CountTableSettings
    {
        [Setting("경계에 걸리는 객체는 제외", "집계 방법", Column = 0)] public bool ExcludeCrossing { get; set; } = false;
        [Setting("폴리선 경계 그린 후 삭제", "집계 방법", Column = 0)] public bool DeleteDrawn { get; set; } = true;
        [Setting("선", "검색 객체 종류", Column = 0)] public bool UseLine { get; set; } = true;
        [Setting("폴리선", "검색 객체 종류", Column = 0)] public bool UsePolyline { get; set; } = true;
        [Setting("원", "검색 객체 종류", Column = 0)] public bool UseCircle { get; set; } = true;
        [Setting("호", "검색 객체 종류", Column = 0)] public bool UseArc { get; set; } = true;
        [Setting("점", "검색 객체 종류", Column = 0)] public bool UsePoint { get; set; } = true;
        [Setting("타원·스플라인", "검색 객체 종류", Column = 0)] public bool UseCurve { get; set; } = true;
        [Setting("문자", "검색 객체 종류", Column = 0)] public bool UseText { get; set; } = true;
        [Setting("블록", "검색 객체 종류", Column = 0)] public bool UseBlock { get; set; } = true;
        [Setting("해치", "검색 객체 종류", Column = 0)] public bool UseHatch { get; set; } = true;
        [Setting("잠긴 레이어 객체 제외", "검색 객체 종류", Column = 0)] public bool ExcludeLocked { get; set; } = false;
        [Setting("True Color를 256색으로 집계", "색상", Column = 1)] public bool TrueTo256 { get; set; } = true;
        [Setting("표에 색상 사각형 표기", "색상", Column = 1)] public bool Swatch { get; set; } = true;
    }

    public enum ClaMode
    {
        [Label("선택 객체 모든 레이어")] All,
        [Label("지정 레이어만")] Listed,
    }

    public sealed class ClaSettings : CountTableSettings
    {
        [Setting("레이어 집계 구분", "레이어", Column = 0, Radio = true)] public ClaMode Mode { get; set; } = ClaMode.All;
        [Setting("집계할 레이어 (쉼표, 이 순서로 표 작성)", "레이어", Column = 0, EnableIf = "Mode=Listed", Pick = PickKind.Layer)] public string Layers { get; set; } = "";
        [Setting("특정 문자 포함 레이어만 (쉼표)", "레이어", Column = 0)] public string Contains { get; set; } = "";
        [Setting("레이어 이름 내림차순", "레이어", Column = 0, EnableIf = "Mode=All")] public bool Descending { get; set; } = false;
        [Setting("집계 개수 0 레이어도 표에 표기", "레이어", Column = 0, EnableIf = "Mode=Listed")] public bool ShowZero { get; set; } = false;
        [Setting("표 문자 레이어는 각 레이어와 동일", "레이어", Column = 0)] public bool TextLayerSame { get; set; } = false;
        [Setting("잠긴 레이어 객체 제외", "레이어", Column = 0)] public bool ExcludeLocked { get; set; } = false;
    }

    /// <summary>공종별 수량집계 — 개수 집계 (DQ017·DQ018·DQ020·DQ021·DQ022)</summary>
    public sealed class QtyCountCommands
    {
        // ── 블록 이름·개수 ───────────────────────────────────────
        private sealed class BlockKey
        {
            public string Name, Display, Layer, Vis; public ObjectId Btr; public int Count; public List<Point3d> At = new List<Point3d>();
        }

        private static string VisibilityOf(BlockReference br)
        {
            if (!br.IsDynamicBlock) return null;
            try
            {
                foreach (DynamicBlockReferenceProperty p in br.DynamicBlockReferencePropertyCollection)
                    if (p.PropertyName.IndexOf("Visib", StringComparison.OrdinalIgnoreCase) >= 0 || p.PropertyName.Contains("가시성"))
                        return Convert.ToString(p.Value, CultureInfo.InvariantCulture);
            }
            catch { }
            return null;
        }

        private static bool SkipBtr(BlockTableRecord btr, bool excludeXref) =>
            btr.IsLayout || (excludeXref && (btr.IsFromExternalReference || btr.IsDependent));

        /// <summary>블록 참조 하나(와 안의 블록)를 센다. mult = 바깥 블록 수만큼 곱.</summary>
        private static void CountBlock(Transaction tr, BlockReference br, Dictionary<string, BlockKey> map, bool byVis, DynName visName,
            bool excludeXref, bool nested, bool byLayer, ObjectId onlyBtr, int depth)
        {
            if (depth > 16) return;
            var dynId = br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord;
            var btr = (BlockTableRecord)tr.GetObject(dynId, OpenMode.ForRead);
            if (SkipBtr(btr, excludeXref)) return;
            bool counted = onlyBtr.IsNull || onlyBtr == dynId;
            string vis = byVis ? VisibilityOf(br) : null;
            if (counted && !(btr.Name.StartsWith("*") && !br.IsDynamicBlock))
            {
                string disp = btr.Name;
                if (vis != null) disp = visName == DynName.VisOnly ? vis : visName == DynName.NameOnly ? btr.Name : btr.Name + "(" + vis + ")";
                string key = (byLayer ? br.Layer + "\u0001" : "") + btr.Name + "\u0001" + (vis ?? "");
                if (!map.TryGetValue(key, out var k)) map[key] = k = new BlockKey { Name = btr.Name, Display = disp, Layer = br.Layer, Vis = vis, Btr = dynId };
                k.Count++;
                k.At.Add(br.Position);
            }
            // 가시성 동적 블록은 안을 보지 않는다 (매뉴얼과 같음)
            if (!nested || br.IsDynamicBlock) return;
            var inner = (BlockTableRecord)tr.GetObject(br.BlockTableRecord, OpenMode.ForRead);
            foreach (ObjectId id in inner)
                if (id.ObjectClass.DxfName == "INSERT")
                {
                    var ib = (BlockReference)tr.GetObject(id, OpenMode.ForRead);
                    CountBlock(tr, ib, map, byVis, visName, excludeXref, true, byLayer, onlyBtr, depth + 1);
                }
        }

        private static ObjectId PickBlockBtr(string msg, out string name)
        {
            name = null;
            var o = new PromptEntityOptions("\n" + msg);
            o.SetRejectMessage("\n블록만 선택할 수 있습니다.");
            o.AddAllowedClass(typeof(BlockReference), true);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status != PromptStatus.OK) return ObjectId.Null;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var br = (BlockReference)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                var id = br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord;
                name = ((BlockTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name;
                return id;
            }
        }

        /// <summary>표 칸 안에 블록 미리보기 (크기 맞춤)</summary>
        private static ObjectId PreviewBlock(Transaction tr, ObjectId btrId, string vis, Point3d center, double w, double h, string layer)
        {
            var br = new BlockReference(Point3d.Origin, btrId);
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
            var id = space.AppendEntity(br);
            tr.AddNewlyCreatedDBObject(br, true);
            br.Layer = layer;
            if (vis != null)
                try
                {
                    foreach (DynamicBlockReferenceProperty p in br.DynamicBlockReferencePropertyCollection)
                        if (!p.ReadOnly && (p.PropertyName.IndexOf("Visib", StringComparison.OrdinalIgnoreCase) >= 0 || p.PropertyName.Contains("가시성"))) { p.Value = vis; break; }
                }
                catch { }
            var ext = AreaGeom.Ext(br);
            if (ext == null) { br.Erase(); return ObjectId.Null; }
            double bw = ext.Value.MaxPoint.X - ext.Value.MinPoint.X, bh = ext.Value.MaxPoint.Y - ext.Value.MinPoint.Y;
            double sc = Math.Min(bw > 1e-9 ? w / bw : double.MaxValue, bh > 1e-9 ? h / bh : double.MaxValue);
            if (sc == double.MaxValue || sc <= 0) sc = 1;
            var mid = new Point3d((ext.Value.MinPoint.X + ext.Value.MaxPoint.X) / 2, (ext.Value.MinPoint.Y + ext.Value.MaxPoint.Y) / 2, 0);
            br.TransformBy(Matrix3d.Scaling(sc, Point3d.Origin));
            br.TransformBy(Matrix3d.Displacement(center - new Point3d(mid.X * sc, mid.Y * sc, 0)));
            return id;
        }

        private static List<ObjectId> DrawCountTable(Transaction tr, CountTableSettings s, Point3d ins, string[] header, List<string[]> rows,
            int previewCol, Action<int, Point3d, double, double, List<ObjectId>> preview, Func<int, string> rowLayer = null)
        {
            double h = s.TextHeight > 0 ? s.TextHeight : 2.5;
            Acad.UseTextStyle(tr, s.TextStyle);
            Acad.EnsureLayer(tr, s.TextLayer, 7);
            Acad.EnsureLayer(tr, s.TableLayer, 8);
            var top = ins;
            var made = new List<ObjectId>();
            if (!string.IsNullOrWhiteSpace(s.Title))
            {
                made.Add(QtyTable.Text(tr, new Point3d(ins.X, ins.Y + h * 0.8, 0), h * 1.3, s.WidthFactor, s.Title, s.TextLayer, TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom));
            }
            var minW = new double[header.Length];
            if (previewCol >= 0) minW[previewCol] = h * 4;
            var numeric = header.Select(x => x == "수량" || x == "개수").ToArray();
            made.AddRange(QtyTable.Draw(tr, top, header, rows, numeric, h, s.WidthFactor, s.TextLayer, s.TableLayer, minW, out var left, out var width, out var rh));
            if (preview != null && previewCol >= 0)
                for (int i = 0; i < rows.Count; i++)
                {
                    var c = new Point3d(left[previewCol] + width[previewCol] / 2, top.Y - (i + 1.5) * rh, 0);
                    preview(i, c, width[previewCol] - h * 0.6, rh - h * 0.5, made);
                }
            if (rowLayer != null)
            {
                // 행 문자 레이어를 각 항목 레이어로 (머리글·합계 제외)
                foreach (var id in made)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is DBText t) || t.Layer != s.TextLayer) continue;
                    int row = (int)Math.Floor((top.Y - t.AlignmentPoint.Y) / rh) - 1;
                    if (t.HorizontalMode == TextHorizontalMode.TextLeft && t.VerticalMode == TextVerticalMode.TextBase) row = (int)Math.Floor((top.Y - t.Position.Y) / rh) - 1;
                    string lay = row >= 0 && row < rows.Count ? rowLayer(row) : null;
                    if (!string.IsNullOrEmpty(lay)) { t.UpgradeOpen(); t.Layer = lay; }
                }
            }
            if (s.GroupTable) QtyTable.Group(tr, made, "다온CAD 수량표");
            return made;
        }

        private static (string[] header, List<string[]> rows) Build(CountTableSettings s, string itemHead, List<(string item, int count)> items, bool withPreview)
        {
            var h = new List<string>();
            if (s.NoCol) h.Add("번호");
            if (withPreview) h.Add("모양");
            h.Add(itemHead); h.Add("수량");
            if (s.RemarkCol) h.Add("비고");
            var rows = new List<string[]>();
            int n = 1;
            foreach (var (item, count) in items)
            {
                var r = new List<string>();
                if (s.NoCol) r.Add((n++).ToString(CultureInfo.InvariantCulture));
                if (withPreview) r.Add("");
                r.Add(item); r.Add(count.ToString("#,0", CultureInfo.InvariantCulture));
                if (s.RemarkCol) r.Add("");
                rows.Add(r.ToArray());
            }
            if (s.Total)
            {
                var r = new string[h.Count];
                r[0] = "합계";
                r[h.IndexOf("수량")] = items.Sum(x => x.count).ToString("#,0", CultureInfo.InvariantCulture);
                rows.Add(r);
            }
            return (h.ToArray(), rows);
        }

        private static bool Output(CountTableSettings s, string title, string itemHead, List<(string item, int count)> items,
            bool withPreview, Action<int, Point3d, double, double, List<ObjectId>> preview, Func<int, string> rowLayer = null)
        {
            items = items.Where(x => !(s.ExcludeItems ?? "").Trim().Any() || !CountScope.Match(x.item, s.ExcludeItems)).ToList();
            if (items.Count == 0) { Acad.Write("\n집계된 항목이 없습니다."); return false; }
            var (header, rows) = Build(s, itemHead, items, withPreview);
            Acad.Write($"\n{title}: {items.Count}종, 합계 {items.Sum(x => x.count):#,0}개");
            var how = CountScope.AskOutput();
            if (how == null) return false;
            if (how == "C") { CountScope.Report(title, header, rows); return true; }
            if (how == "E")
            {
                int pc = withPreview ? Array.IndexOf(header, "모양") : -1;
                var xh = header.Where((x, i) => i != pc).ToArray();
                var xr = rows.Select(r => r.Where((x, i) => i != pc).ToArray()).ToList();
                CountScope.ToExcel(xh, xr, s.ChooseSheet);
                return true;
            }
            var ins = Acad.GetPoint("표 삽입점(왼쪽 위) 지정: ");
            if (ins == null) return false;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                DrawCountTable(tr, s, ins.Value, header, rows, withPreview ? Array.IndexOf(header, "모양") : -1, preview, rowLayer);
                tr.Commit();
            }
            return true;
        }

        // ── DQ017 블록 수량 집계 ───────────────────────────────────
        [CommandMethod("DAONCAD", "DQ017", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "DAON_BLOCK_COUNT", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "DAON_BLOCK_LIST", CommandFlags.Modal)]
        public void Cbl()
        {
            const string code = "DQ017";
            var s = SettingsStore.Load<CblSettings>(code);
            var key = SettingsDialog.Show(code, "블록 수량 집계", "블록 개수를 집계해 표로 그리거나 엑셀로 내보냅니다.\n집계 범위 버튼을 누르세요.", s, CountScope.Actions);
            if (key == null) return;
            ObjectId only = ObjectId.Null;
            if (s.OnlyPicked) { only = PickBlockBtr("집계 기준 블록 선택: ", out var nm); if (only.IsNull) return; Acad.Write($"\n기준 블록: {nm}"); }
            var ids = CountScope.Collect(key, "INSERT", s.ExcludeCrossing, s.DeleteDrawn, s.ExcludeLocked, out int locked);
            if (ids == null) return;
            var map = new Dictionary<string, BlockKey>();
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                foreach (var id in ids)
                    CountBlock(tr, (BlockReference)tr.GetObject(id, OpenMode.ForRead), map, s.ByVisibility, s.VisName, s.ExcludeXref, s.Nested, false, only, 0);
            if (locked > 0) Acad.Write($"\n잠긴 레이어 블록 {locked}개 제외");
            var list = map.Values.OrderBy(x => x.Display, StringComparer.CurrentCulture).ToList();
            var keep = list.Where(x => string.IsNullOrWhiteSpace(s.ExcludeItems) || !CountScope.Match(x.Display, s.ExcludeItems)).ToList();
            Output(s, "블록 수량", "블록 이름", keep.Select(x => (x.Display, x.Count)).ToList(), s.Preview,
                (i, c, w, h, made) => { if (i < keep.Count) { var pid = PreviewBlock(GetTr(), keep[i].Btr, keep[i].Vis, c, w, h, s.TableLayer); if (!pid.IsNull) made.Add(pid); } });
        }

        // 미리보기 콜백에서 쓰는 현재 트랜잭션
        private static Transaction GetTr() => Acad.Db.TransactionManager.TopTransaction;

        // ── DQ018 간편 블록 수량 집계 ─────────────────────────────
        [CommandMethod("DAONCAD", "DQ018", CommandFlags.Modal)]
        public void Cbl2()
        {
            const string code = "DQ018";
            var s = SettingsStore.Load<Cbl2Settings>(code);
            ObjectId only = ObjectId.Null;
            ObjectId[] ids;
            while (true)
            {
                Acad.Write($"\n<현재 설정: {(s.Mode == Cbl2Mode.All ? "영역 내 모든 블록" : "지정 블록만")}, 결과 = {(s.Output == Cbl2Output.Table ? "표" : s.Output == Cbl2Output.Command ? "명령창" : s.Output == Cbl2Output.TotalText ? "전체 개수 문자" : "선으로 연결")}>");
                if (s.Mode == Cbl2Mode.Picked)
                {
                    var o = new PromptEntityOptions("\n집계 기준 블록 선택 또는 [설정 변경(S)]: ", "S");
                    o.SetRejectMessage("\n블록만 선택할 수 있습니다.");
                    o.AddAllowedClass(typeof(BlockReference), true);
                    var r = Acad.Ed.GetEntity(o);
                    if (r.Status == PromptStatus.Keyword) { if (SettingsDialog.Show(code, "간편 블록 수량 집계", "창 없이 블록 개수를 집계합니다.", s, new[] { new DialogAction("go", "확인") }) == null) return; continue; }
                    if (r.Status != PromptStatus.OK) return;
                    using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                    {
                        var br = (BlockReference)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                        only = br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord;
                        Acad.Write($"\n기준 블록: {((BlockTableRecord)tr.GetObject(only, OpenMode.ForRead)).Name}");
                    }
                    var sr = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n블록 집계할 영역 지정: " },
                        new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") }));
                    if (sr.Status != PromptStatus.OK) return;
                    ids = sr.Value.GetObjectIds();
                    break;
                }
                var kw = Layer.LayerChangeCommands.SelectWithKeywords("블록 집계할 영역 지정 또는", new[] { ("S", "설정 변경(S)") },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") }), out ids);
                if (kw == "S") { if (SettingsDialog.Show(code, "간편 블록 수량 집계", "창 없이 블록 개수를 집계합니다.", s, new[] { new DialogAction("go", "확인") }) == null) return; continue; }
                if (ids == null) return;
                break;
            }
            int locked = 0;
            var map = new Dictionary<string, BlockKey>();
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                if (s.ExcludeLocked) ids = LenLabel.DropLocked(tr, ids, out locked);
                foreach (var id in ids)
                    CountBlock(tr, (BlockReference)tr.GetObject(id, OpenMode.ForRead), map, s.ByVisibility, s.VisName, s.ExcludeXref,
                        s.Mode == Cbl2Mode.All && s.Nested, s.ByLayer, only, 0);
            }
            if (map.Count == 0) { Acad.Write("\n집계된 블록이 없습니다."); return; }
            var list = map.Values.OrderBy(x => s.ByLayer ? x.Layer : "", StringComparer.CurrentCulture).ThenBy(x => x.Display, StringComparer.CurrentCulture).ToList();
            int total = list.Sum(x => x.Count);
            Acad.Write($"\n블록 {list.Count}종, 합계 {total:#,0}개" + (locked > 0 ? $" (잠긴 레이어 제외 {locked}개)" : ""));
            string layer = s.UseLayer ? s.Layer : (string)Autodesk.AutoCAD.ApplicationServices.Application.GetSystemVariable("CLAYER");
            double h = s.TextHeight > 0 ? s.TextHeight : 2.5;

            if (s.Output == Cbl2Output.Command)
            {
                foreach (var k in list) Acad.Write($"\n- {(s.ByLayer ? "[" + k.Layer + "] " : "")}{k.Display}: {k.Count:#,0}개");
                return;
            }
            if (s.Output == Cbl2Output.TotalText)
            {
                var p = Acad.GetPoint("문자를 삽입할 점 지정: ");
                if (p == null) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    if (s.UseLayer) Acad.EnsureLayer(tr, layer, 7);
                    Acad.AddText(tr, p.Value, h, (s.Prefix ?? "") + total.ToString("#,0", CultureInfo.InvariantCulture) + (s.Suffix ?? ""), layer);
                    tr.Commit();
                }
                return;
            }
            if (s.Output == Cbl2Output.Connect)
            {
                var p = Acad.GetPoint("찾은 블록을 표시할 연결선 위치 점 지정: ");
                if (p == null) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    if (s.UseLayer) Acad.EnsureLayer(tr, layer, 7);
                    int row = 0;
                    foreach (var k in list)
                    {
                        var hub = new Point3d(p.Value.X, p.Value.Y - row * h * 2.5, 0);
                        foreach (var at in k.At) Acad.Add(tr, new Line(hub, at), layer);
                        Acad.AddText(tr, new Point3d(hub.X + h * 0.5, hub.Y, 0), h, $"{k.Display}/{k.Count}", layer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                        row++;
                    }
                    tr.Commit();
                }
                return;
            }
            // 표
            var header = new List<string>();
            if (s.ShowBlock) header.Add("블록");
            if (s.ByLayer) header.Add("레이어");
            if (s.ShowName || !s.ShowBlock) header.Add("블록 이름");
            header.Add("수량");
            var rows = new List<string[]>();
            var rowBlock = new List<BlockKey>();
            string[] Row(BlockKey k, string lay, string name, int cnt)
            {
                var r = new List<string>();
                if (s.ShowBlock) r.Add("");
                if (s.ByLayer) r.Add(lay);
                if (s.ShowName || !s.ShowBlock) r.Add(name);
                r.Add(cnt.ToString("#,0", CultureInfo.InvariantCulture));
                rowBlock.Add(k);
                return r.ToArray();
            }
            for (int i = 0; i < list.Count; i++)
            {
                var k = list[i];
                rows.Add(Row(k, k.Layer, k.Display, k.Count));
                if (s.ByLayer && s.LayerSubtotal && (i == list.Count - 1 || list[i + 1].Layer != k.Layer))
                    rows.Add(Row(null, k.Layer + " 소계", "", list.Where(x => x.Layer == k.Layer).Sum(x => x.Count)));
            }
            rows.Add(Row(null, s.ByLayer ? "합계" : "", s.ByLayer ? "" : "합계", total));
            var ins = Acad.GetPoint("표 삽입점 지정: ");
            if (ins == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (s.UseLayer) Acad.EnsureLayer(tr, layer, 7);
                var ts = new CountTableSettings { TextHeight = h, TextLayer = layer, TableLayer = layer, GroupTable = s.GroupTable, Title = "", TextStyle = "" };
                int pc = s.ShowBlock ? 0 : -1;
                DrawCountTable(tr, ts, ins.Value, header.ToArray(), rows, pc,
                    (i, c, w, hh, made) => { if (rowBlock[i] != null) { var pid = PreviewBlock(tr, rowBlock[i].Btr, rowBlock[i].Vis, c, w, hh, layer); if (!pid.IsNull) made.Add(pid); } });
                tr.Commit();
            }
        }

        // ── DQ020 문자 수량 집계 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DQ020", CommandFlags.Modal)]
        public void Ctex()
        {
            const string code = "DQ020";
            var s = SettingsStore.Load<CtexSettings>(code);
            var key = SettingsDialog.Show(code, "문자 수량 집계", "같은 내용 문자 개수를 집계해 표로 그리거나 엑셀로 내보냅니다.\n집계 범위 버튼을 누르세요.", s, CountScope.Actions);
            if (key == null) return;
            var types = new List<string>();
            if (s.UseText) types.Add("TEXT");
            if (s.UseMText) types.Add("MTEXT");
            if (s.UseAttrib) types.Add("INSERT");
            if (types.Count == 0) { Acad.Write("\n검색 대상을 하나 이상 고르세요."); return; }
            var ids = CountScope.Collect(key, string.Join(",", types), s.ExcludeCrossing, s.DeleteDrawn, s.ExcludeLocked, out int locked);
            if (ids == null) return;
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            void Add(string txt)
            {
                if (txt == null) return;
                txt = txt.Trim();
                if (s.IgnoreSpaces) txt = Regex.Replace(txt, @"\s+", "");
                if (txt.Length == 0) return;
                if (!CountScope.Match(txt, s.Include)) return;
                if (s.ExcludeHangul && Regex.IsMatch(txt, @"^[\s가-힣ㄱ-ㅎㅏ-ㅣ]+$")) return;
                if (s.ExcludeDigits && Regex.IsMatch(txt, @"^[\s\d.,+\-]+$")) return;
                counts[txt] = counts.TryGetValue(txt, out int c) ? c + 1 : 1;
            }
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                foreach (var id in ids)
                {
                    var e = tr.GetObject(id, OpenMode.ForRead);
                    if (e is DBText t && s.UseText) Add(t.TextString);
                    else if (e is MText m && s.UseMText) Add(m.Text);
                    else if (e is BlockReference br && s.UseAttrib)
                        foreach (ObjectId aid in br.AttributeCollection)
                            if (tr.GetObject(aid, OpenMode.ForRead) is AttributeReference ar && !ar.Invisible) Add(ar.IsMTextAttribute ? ar.MTextAttribute.Text : ar.TextString);
                }
            if (locked > 0) Acad.Write($"\n잠긴 레이어 객체 {locked}개 제외");
            Output(s, "문자 수량", "문자 내용", counts.OrderBy(x => x.Key, StringComparer.CurrentCulture).Select(x => (x.Key, x.Value)).ToList(), false, null);
        }

        // ── DQ021 객체 색상별 개수 집계 ────────────────────────────
        [CommandMethod("DAONCAD", "DQ021", CommandFlags.Modal)]
        public void Cec()
        {
            const string code = "DQ021";
            var s = SettingsStore.Load<CecSettings>(code);
            var key = SettingsDialog.Show(code, "객체 색상별 개수 집계", "같은 색 객체 개수를 집계해 표로 그리거나 엑셀로 내보냅니다.\n색상은 객체 색(ByLayer면 레이어 색) 기준입니다.", s, CountScope.Actions);
            if (key == null) return;
            var types = new List<string>();
            if (s.UseLine) types.Add("LINE");
            if (s.UsePolyline) types.Add("LWPOLYLINE,POLYLINE");
            if (s.UseCircle) types.Add("CIRCLE");
            if (s.UseArc) types.Add("ARC");
            if (s.UsePoint) types.Add("POINT");
            if (s.UseCurve) types.Add("ELLIPSE,SPLINE");
            if (s.UseText) types.Add("TEXT,MTEXT");
            if (s.UseBlock) types.Add("INSERT");
            if (s.UseHatch) types.Add("HATCH");
            if (types.Count == 0) { Acad.Write("\n검색 객체 종류를 하나 이상 고르세요."); return; }
            var ids = CountScope.Collect(key, string.Join(",", types), s.ExcludeCrossing, s.DeleteDrawn, s.ExcludeLocked, out int locked);
            if (ids == null) return;
            var counts = new Dictionary<string, (Color color, int n)>();
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var col = e.Color;
                    if (col.IsByLayer) col = ((LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForRead)).Color;
                    string name;
                    if (col.ColorMethod == ColorMethod.ByColor)
                    {
                        if (s.TrueTo256)
                        {
                            short aci = EntityColor.LookUpAci(col.Red, col.Green, col.Blue);
                            col = Color.FromColorIndex(ColorMethod.ByAci, aci);
                            name = "색 " + aci;
                        }
                        else name = $"RGB {col.Red},{col.Green},{col.Blue}";
                    }
                    else if (col.IsByBlock) name = "블록별";
                    else name = "색 " + col.ColorIndex;
                    counts[name] = counts.TryGetValue(name, out var v) ? (v.color, v.n + 1) : (col, 1);
                }
            if (locked > 0) Acad.Write($"\n잠긴 레이어 객체 {locked}개 제외");
            int Ord(string n) => n.StartsWith("색 ") && int.TryParse(n.Substring(2), out int x) ? x : 1000;
            var list = counts.OrderBy(x => Ord(x.Key)).ThenBy(x => x.Key).ToList();
            var keep = list.Where(x => string.IsNullOrWhiteSpace(s.ExcludeItems) || !CountScope.Match(x.Key, s.ExcludeItems)).ToList();
            Output(s, "색상별 개수", "색상", keep.Select(x => (x.Key, x.Value.n)).ToList(), s.Swatch,
                (i, c, w, h, made) =>
                {
                    if (i >= keep.Count) return;
                    var tr = GetTr();
                    double sw = Math.Min(w, h * 2.2);
                    var pl = new Polyline();
                    pl.AddVertexAt(0, new Point2d(c.X - sw / 2, c.Y - h / 2), 0, 0, 0);
                    pl.AddVertexAt(1, new Point2d(c.X + sw / 2, c.Y - h / 2), 0, 0, 0);
                    pl.AddVertexAt(2, new Point2d(c.X + sw / 2, c.Y + h / 2), 0, 0, 0);
                    pl.AddVertexAt(3, new Point2d(c.X - sw / 2, c.Y + h / 2), 0, 0, 0);
                    pl.Closed = true;
                    var pid = Acad.Add(tr, pl, s.TableLayer);
                    made.Add(pid);
                    var hatch = new Hatch();
                    var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                    made.Add(space.AppendEntity(hatch));
                    tr.AddNewlyCreatedDBObject(hatch, true);
                    hatch.Layer = s.TableLayer;
                    hatch.SetHatchPattern(HatchPatternType.PreDefined, "SOLID");
                    hatch.Color = keep[i].Value.color.IsByBlock ? Color.FromColorIndex(ColorMethod.ByAci, 7) : keep[i].Value.color;
                    hatch.AppendLoop(HatchLoopTypes.Outermost, new ObjectIdCollection { pid });
                    try { hatch.EvaluateHatch(true); } catch { }
                });
        }

        // ── DQ022 객체 레이어별 개수 집계 ──────────────────────────
        [CommandMethod("DAONCAD", "DQ022", CommandFlags.Modal)]
        public void Cla()
        {
            const string code = "DQ022";
            var s = SettingsStore.Load<ClaSettings>(code);
            if (SettingsDialog.Show(code, "객체 레이어별 개수 집계", "선택한 객체를 레이어별로 세어 표로 그리거나 엑셀로 내보냅니다.", s,
                    new[] { new DialogAction("go", "객체 선택") }) == null) return;
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n레이어별로 셀 객체 선택: " });
            if (r.Status != PromptStatus.OK) return;
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            int locked = 0;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var ids = s.ExcludeLocked ? LenLabel.DropLocked(tr, r.Value.GetObjectIds(), out locked) : r.Value.GetObjectIds();
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    counts[e.Layer] = counts.TryGetValue(e.Layer, out int c) ? c + 1 : 1;
                }
            }
            var contains = (s.Contains ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            bool Ok(string lay) => contains.Count == 0 || contains.Any(c => lay.IndexOf(c, StringComparison.OrdinalIgnoreCase) >= 0);
            List<(string, int)> items;
            if (s.Mode == ClaMode.Listed)
            {
                var order = (s.Layers ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (order.Count == 0) { Acad.Write("\n집계할 레이어를 설정에 적으세요."); return; }
                items = order.Where(Ok).Select(l => (l, counts.TryGetValue(l, out int c) ? c : 0)).Where(x => s.ShowZero || x.Item2 > 0).ToList();
            }
            else
            {
                var q = counts.Where(x => Ok(x.Key));
                q = s.Descending ? q.OrderByDescending(x => x.Key, StringComparer.CurrentCulture) : q.OrderBy(x => x.Key, StringComparer.CurrentCulture);
                items = q.Select(x => (x.Key, x.Value)).ToList();
            }
            if (locked > 0) Acad.Write($"\n잠긴 레이어 객체 {locked}개 제외");
            var keep = items.Where(x => string.IsNullOrWhiteSpace(s.ExcludeItems) || !CountScope.Match(x.Item1, s.ExcludeItems)).ToList();
            Output(s, "레이어별 개수", "레이어", keep, false, null, s.TextLayerSame ? (Func<int, string>)(i => i < keep.Count ? keep[i].Item1 : null) : null);
        }
    }
}

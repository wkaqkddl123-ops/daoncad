using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Terrain.TinCommands))]

namespace DaonCad.Civil.Terrain
{
    public sealed class TinSettings : TerrainSourceSettings
    {
        [Setting("그린 후 맨 뒤로 보내기", "설정", Order = -10)]
        public bool SendToBack { get; set; } = true;

        [Setting("레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-삼각망";

        [Setting("색상 (ACI, 256=ByLayer)", "레이어 및 색상")]
        public int Color { get; set; } = 256;
    }

    public sealed class CdtinSettings : ObjectTypeSettings
    {
        [Setting("특정 레이어 객체만 선택", "설정", Order = -10)]
        public bool LayerFilter { get; set; } = false;

        [Setting("레이어 (쉼표로 여러 개)", "설정", Order = -10, EnableIf = "LayerFilter", Pick = PickKind.Layer)]
        public string Layers { get; set; } = "";

        [Setting("Z 값 0 이하 객체 제외", "설정", Order = -10)]
        public bool ExcludeZeroZ { get; set; } = true;

        [Setting("불필요 외측 삼각망 최소화", "설정", Order = -10)]
        public bool RemoveOuter { get; set; } = false;

        [Setting("정도 (1~5)", "설정", Order = -10, EnableIf = "RemoveOuter", Options = "1,1.5,2,2.5,3,3.5,4,4.5,5", Tip = "1: 조금, 5: 최대한 제거")]
        public double OuterDegree { get; set; } = 3;

        [Setting("그린 후 맨 뒤로 보내기", "설정", Order = -10)]
        public bool SendToBack { get; set; } = true;

        [Setting("레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-구속삼각망";

        [Setting("색상 (ACI, 256=ByLayer)", "레이어 및 색상")]
        public int Color { get; set; } = 256;
    }

    public enum ElMode
    {
        [Label("삼각망 내부 점 하나씩 지정")] Point,
        [Label("삼각망 내부 특정 객체 선택")] Objects,
        [Label("삼각망 선택 격자")] Grid,
    }

    public enum GridCount
    {
        [Label("지정")] Count,
        [Label("선택 범위 모두")] All,
    }

    public sealed class ElSettings
    {
        [Setting("실행 방식", "실행 방식", Radio = true)]
        public ElMode Mode { get; set; } = ElMode.Point;

        [Setting("블록", "특정 객체", EnableIf = "Mode=Objects")]
        public bool Blocks { get; set; } = true;

        [Setting("원", "특정 객체", EnableIf = "Mode=Objects")]
        public bool Circles { get; set; }

        [Setting("점", "특정 객체", EnableIf = "Mode=Objects")]
        public bool Points { get; set; }

        [Setting("특정 블록만 처리", "특정 객체", EnableIf = "Mode=Objects,Blocks")]
        public bool BlockFilter { get; set; }

        [Setting("블록 이름 (쉼표로 여러 개)", "특정 객체", EnableIf = "Mode=Objects,Blocks,BlockFilter")]
        public string BlockNames { get; set; } = "";

        [Setting("특정 레이어만 처리", "특정 객체", EnableIf = "Mode=Objects")]
        public bool LayerFilter { get; set; }

        [Setting("레이어 (쉼표로 여러 개)", "특정 객체", EnableIf = "Mode=Objects,LayerFilter", Pick = PickKind.Layer)]
        public string Layers { get; set; } = "";

        [Setting("X 간격", "격자", EnableIf = "Mode=Grid")]
        public double XSpacing { get; set; } = 20;

        [Setting("Y 간격", "격자", EnableIf = "Mode=Grid")]
        public double YSpacing { get; set; } = 20;

        [Setting("개수", "격자", Radio = true, EnableIf = "Mode=Grid")]
        public GridCount CountMode { get; set; } = GridCount.Count;

        [Setting("X 개수", "격자", EnableIf = "Mode=Grid,CountMode=Count")]
        public int XCount { get; set; } = 10;

        [Setting("Y 개수", "격자", EnableIf = "Mode=Grid,CountMode=Count")]
        public int YCount { get; set; } = 10;

        [Setting("글꼴 (문자 스타일)", "문자 설정", Column = 1, Pick = PickKind.TextStyle)]
        public string TextStyle { get; set; } = "";

        [Setting("높이", "문자 설정", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 0.5;

        [Setting("폭", "문자 설정", Column = 1)]
        public double WidthFactor { get; set; } = 1;

        [Setting("정렬", "문자 설정", Column = 1)]
        public Survey.TextAlign Align { get; set; } = Survey.TextAlign.Center;

        [Setting("점과 문자 이격 X", "문자 설정", Column = 1)]
        public double OffsetX { get; set; }

        [Setting("점과 문자 이격 Y", "문자 설정", Column = 1)]
        public double OffsetY { get; set; } = 0.25;

        [Setting("EL 문자 값 소수자리", "문자 설정", Column = 1)]
        public int Decimals { get; set; } = 2;

        [Setting("문자에도 Z 값 넣기", "문자 설정", Column = 1)]
        public bool TextAtZ { get; set; }

        [Setting("레이어", "레이어", Column = 1, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "EL";

        [Setting("색상 (ACI, 256=ByLayer)", "레이어", Column = 1)]
        public int Color { get; set; } = 256;
    }

    /// <summary>
    /// SVT 삼각망 그리기 — Z 값이 있는 점·선·폴리선·3D폴리선·블록으로 3D면 삼각망을 만든다 (브레이크 라인, 외측 정리).
    /// SVZ 삼각망 EL 구하기 — 삼각망(3D면) 안 점·객체·격자 위치의 EL을 문자로 쓴다.
    /// </summary>
    public sealed class TinCommands
    {
        [CommandMethod("DAONCAD", "SVT", CommandFlags.Modal)]
        public void DrawTin()
        {
            const string code = "SVT";
            var s = SettingsStore.Load<TinSettings>(code);
            var key = SettingsDialog.Show(code, "삼각망 그리기", "Z 값이 있는 객체로 삼각망(3D면)을 그립니다. 종·횡단 추출, 등고선, 토공량의 바탕이 됩니다.", s,
                new[] { new DialogAction("SEL", "객체 선택"), new DialogAction("TWO", "두 선 사이") });
            if (key == null) return;

            var src = new TerrainSource();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Tin tin;
                if (key == "SEL")
                {
                    if (!Gather(tr, s, src, "삼각망 작성 대상 객체 선택: ")) return;
                    tin = src.BuildTin(s);
                }
                else
                {
                    var ids = new List<ObjectId>();
                    foreach (var msg in new[] { "첫 번째 선 선택: ", "두 번째 선 선택: " })
                    {
                        var id = Acad.PickCurve(msg);
                        if (id.IsNull) return;
                        ids.Add(id);
                    }
                    src.CollectBreaklines(tr, ids, s.ExcludeZeroZ);
                    tin = Tin.Build(src.Points, src.Breaklines);
                    tin.KeepInside(BetweenPolygon(tr, ids[0], ids[1]));
                }

                if (tin.AliveCount == 0) { Acad.Write("\n삼각망을 만들 점이 부족합니다 (Z 값이 있는 점이 3개 이상 필요)."); return; }
                var faces = DrawFaces(tr, tin, s.Layer, s.Color);
                if (s.SendToBack) SendToBack(tr, faces);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n삼각망 {faces.Count:N0}개 작성 (점 {tin.PointCount:N0}개" +
                           (tin.Duplicates > 0 ? $", 같은 위치 점 {tin.Duplicates}개 합침" : "") +
                           (src.Breaklines.Count > 0 ? $", 브레이크 라인 {src.Breaklines.Count - tin.FailedConstraints}구간" : "") +
                           (tin.FailedConstraints > 0 ? $", 서로 교차해 넣지 못한 브레이크 라인 {tin.FailedConstraints}구간" : "") + ")");
            }
        }

        /// <summary>
        /// DS006 — 브레이크라인(도로 선형, 법면선, 측구 등)을 강제 구속하는 델로네 삼각망 직접 생성
        /// </summary>
        [CommandMethod("DAONCAD", "DS006", CommandFlags.Modal)]
        public void DrawConstrainedTin()
        {
            const string code = "DS006";
            var s = SettingsStore.Load<CdtinSettings>(code);
            if (SettingsDialog.Show(code, "구속 델로네 삼각망 (브레이크라인)", "표고점으로 삼각망을 만들되, 따로 고른 선(도로 중심선·측구·법면 두부선 등)을 삼각형 변이 넘지 않게 구속합니다.\n고른 선의 꼭짓점도 표고점으로 들어갑니다.", s,
                    new[] { new DialogAction("go", "객체 선택") }) == null) return;

            var ptIds = TerrainSource.Select(s, s.LayerFilter, s.Layers, "지형 표고점 객체 선택 (점·선·폴리선·3D폴리선·블록): ");
            if (ptIds == null || ptIds.Length == 0) return;
            var blSel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n구속 브레이크라인(도로 중심선, 측구, 법면두부선) 선택 (엔터 = 없음): " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE") }));

            var src = new TerrainSource();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                src.Collect(tr, ptIds, s.ExcludeZeroZ, false);
                int blObjects = 0;
                if (blSel.Status == PromptStatus.OK)
                {
                    var blIds = blSel.Value.GetObjectIds();
                    src.CollectBreaklines(tr, blIds, s.ExcludeZeroZ);
                    blObjects = blIds.Length;
                }
                if (src.Points.Count < 3) { Acad.Write("\n삼각망을 구성할 유효한 표고점이 3개 이상 필요합니다."); return; }

                var tin = Tin.Build(src.Points, src.Breaklines);
                if (s.RemoveOuter && tin.TriangleCount > 0)
                    tin.PeelOuter(tin.MedianEdge() * TerrainSource.OuterFactor(s.OuterDegree));
                if (tin.AliveCount == 0) { Acad.Write("\n구속 삼각망 생성 실패."); return; }

                var faces = DrawFaces(tr, tin, s.Layer, s.Color);
                if (s.SendToBack) SendToBack(tr, faces);
                global::DaonCad.Core.AnnotationFont.Commit(tr);

                Acad.Write($"\n구속 삼각망 작성: 면 {faces.Count:N0}개, 점 {tin.PointCount:N0}개" +
                           (blObjects > 0 ? $", 브레이크라인 객체 {blObjects}개 / {src.Breaklines.Count - tin.FailedConstraints}구간 보존" : ", 브레이크라인 없음") +
                           (tin.FailedConstraints > 0 ? $", 서로 교차해 넣지 못한 구간 {tin.FailedConstraints}개" : "") +
                           (tin.Duplicates > 0 ? $", 같은 위치 점 {tin.Duplicates}개 합침" : "") + ".");
            }
        }

        /// <summary>설정대로 객체를 고르고 점·브레이크 라인을 모은다</summary>
        internal static bool Gather(Transaction tr, TerrainSourceSettings s, TerrainSource src, string message)
        {
            var ids = TerrainSource.Select(s, s.LayerFilter, s.Layers, message);
            if (ids == null) return false;
            src.Collect(tr, ids, s.ExcludeZeroZ, s.Breaklines && s.BreaklineMode == BreaklineMode.Auto);
            if (s.Breaklines && s.BreaklineMode == BreaklineMode.Pick)
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n브레이크 라인으로 쓸 선 선택: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE") }));
                if (r.Status == PromptStatus.OK) src.CollectBreaklines(tr, r.Value.GetObjectIds(), s.ExcludeZeroZ);
            }
            Acad.Write($"\n객체 {src.Objects:N0}개에서 점 {src.Points.Count:N0}개를 모았습니다.");
            return src.Points.Count >= 3;
        }

        /// <summary>두 선을 이어 만든 닫힌 다각형 (두 번째 선은 첫 선 끝에서 이어지도록 방향을 맞춘다)</summary>
        private static List<(double x, double y)> BetweenPolygon(Transaction tr, ObjectId a, ObjectId b)
        {
            var pa = TerrainSource.Vertices((Entity)tr.GetObject(a, OpenMode.ForRead), tr, out _, out _);
            var pb = TerrainSource.Vertices((Entity)tr.GetObject(b, OpenMode.ForRead), tr, out _, out _);
            if (pa[pa.Count - 1].DistanceTo(pb[0]) > pa[pa.Count - 1].DistanceTo(pb[pb.Count - 1])) pb.Reverse();
            return pa.Concat(pb).Select(p => (p.X, p.Y)).ToList();
        }

        internal static List<ObjectId> DrawFaces(Transaction tr, Tin tin, string layer, int color)
        {
            Acad.EnsureLayer(tr, layer, 8);
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
            var ids = new List<ObjectId>();
            foreach (var (a, b, c) in tin.Faces())
            {
                Point3d P(int i) => new Point3d(tin.X[i] + tin.OriginX, tin.Y[i] + tin.OriginY, tin.Z[i]);
                var f = new Face(P(a), P(b), P(c), P(c), true, true, true, true) { Layer = layer };
                Colorize(f, color);
                ids.Add(space.AppendEntity(f));
                global::DaonCad.Core.AnnotationFont.Register(tr, f, true);
            }
            return ids;
        }

        internal static void Colorize(Entity e, int aci)
        {
            if (aci >= 0 && aci < 256) e.Color = Color.FromColorIndex(ColorMethod.ByAci, (short)aci);
        }

        internal static void SendToBack(Transaction tr, List<ObjectId> ids)
        {
            if (ids.Count == 0) return;
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
            var dot = (DrawOrderTable)tr.GetObject(space.DrawOrderTableId, OpenMode.ForWrite);
            dot.MoveToBottom(new ObjectIdCollection(ids.ToArray()));
        }

        // ── 삼각망 EL ────────────────────────────────────────

        [CommandMethod("DAONCAD", "SVZ", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "DC001", CommandFlags.Modal)]
        public void TinElevation()
        {
            const string code = "SVZ";
            var s = SettingsStore.Load<ElSettings>(code);
            if (SettingsDialog.Show(code, "삼각망 EL 구하기", "삼각망(3D면) 안의 점, 객체, 격자 위치 EL을 문자로 표기합니다.", s,
                    new[] { new DialogAction("go", "실행") }) == null) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Tin tin;
                if (s.Mode == ElMode.Grid)
                {
                    var faces = TerrainSource.SelectFaces("격자 EL을 만들 범위의 삼각망 3D면 선택: ");
                    if (faces == null) return;
                    tin = TerrainSource.FromFaces(tr, faces);
                }
                else
                {
                    var all = TerrainSource.AllFaces(tr);
                    if (all.Count == 0) { Acad.Write("\n도면에 삼각망(3D면)이 없습니다. 먼저 SVT로 삼각망을 그려 주세요."); return; }
                    tin = TerrainSource.FromFaces(tr, all);
                }
                Acad.EnsureLayer(tr, s.Layer, 3);
                Acad.UseTextStyle(tr, s.TextStyle);
                int n = 0;

                switch (s.Mode)
                {
                    case ElMode.Point:
                        while (true)
                        {
                            var p = Acad.GetPoint("삼각망 안의 EL 표기점 지정 (끝내려면 엔터): ");
                            if (p == null) break;
                            if (Mark(tr, s, tin, p.Value.X, p.Value.Y)) n++;
                            else Acad.Write("\n지정한 점이 삼각망 밖입니다.");
                            Acad.Db.TransactionManager.QueueForGraphicsFlush();
                        }
                        break;

                    case ElMode.Objects:
                        var types = new List<string>();
                        if (s.Blocks) types.Add("INSERT");
                        if (s.Circles) types.Add("CIRCLE");
                        if (s.Points) types.Add("POINT");
                        if (types.Count == 0) { Acad.Write("\n객체 종류(블록, 원, 점)를 하나 이상 체크하세요."); return; }
                        var tv = new List<TypedValue> { new TypedValue((int)DxfCode.Start, string.Join(",", types)) };
                        if (s.LayerFilter && s.Layers.Trim().Length > 0) tv.Add(new TypedValue((int)DxfCode.LayerName, s.Layers.Replace(" ", "")));
                        var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nEL을 표기할 객체 선택: " }, new SelectionFilter(tv.ToArray()));
                        if (sel.Status != PromptStatus.OK) return;
                        var names = new HashSet<string>(s.BlockNames.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0), StringComparer.OrdinalIgnoreCase);
                        foreach (var id in sel.Value.GetObjectIds())
                        {
                            var e = tr.GetObject(id, OpenMode.ForRead);
                            Point3d at;
                            if (e is BlockReference br)
                            {
                                if (s.BlockFilter && names.Count > 0 && !names.Contains(BlockName(tr, br))) continue;
                                at = br.Position;
                            }
                            else if (e is Circle c) at = c.Center;
                            else if (e is DBPoint pt) at = pt.Position;
                            else continue;
                            if (Mark(tr, s, tin, at.X, at.Y)) n++;
                        }
                        break;

                    case ElMode.Grid:
                        var start = Acad.GetPoint("격자 좌측 상단 시작 점 지정: ");
                        if (start == null) return;
                        double x0 = start.Value.X, y0 = start.Value.Y;
                        int nx = s.XCount, ny = s.YCount;
                        if (s.CountMode == GridCount.All)
                        {
                            var loops = tin.BoundaryLoops();
                            double maxX = loops.SelectMany(l => l).Max(p => p.x), minY = loops.SelectMany(l => l).Min(p => p.y);
                            nx = (int)Math.Floor((maxX - x0) / s.XSpacing) + 1;
                            ny = (int)Math.Floor((y0 - minY) / s.YSpacing) + 1;
                        }
                        for (int i = 0; i < nx; i++)
                            for (int j = 0; j < ny; j++)
                                if (Mark(tr, s, tin, x0 + i * s.XSpacing, y0 - j * s.YSpacing)) n++;
                        break;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\nEL {n}개 표기");
            }
        }

        private static string BlockName(Transaction tr, BlockReference br)
        {
            var id = br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord;
            return ((BlockTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name;
        }

        private static bool Mark(Transaction tr, ElSettings s, Tin tin, double x, double y)
        {
            var z = tin.ZAt(x, y);
            if (z == null) return false;
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
            var pt = new DBPoint(new Point3d(x, y, z.Value)) { Layer = s.Layer };
            Colorize(pt, s.Color);
            space.AppendEntity(pt);
            global::DaonCad.Core.AnnotationFont.Register(tr, pt, true);

            var pos = new Point3d(x + s.OffsetX, y + s.OffsetY, s.TextAtZ ? z.Value : 0);
            var h = s.Align == Survey.TextAlign.Left ? TextHorizontalMode.TextLeft : s.Align == Survey.TextAlign.Center ? TextHorizontalMode.TextCenter : TextHorizontalMode.TextRight;
            var id = Acad.AddText(tr, pos, s.TextHeight, Acad.Fmt(z.Value, s.Decimals), s.Layer, 0, h, TextVerticalMode.TextBase);
            var t = (DBText)tr.GetObject(id, OpenMode.ForWrite);
            t.WidthFactor = s.WidthFactor;
            Colorize(t, s.Color);
            return true;
        }
    }
}

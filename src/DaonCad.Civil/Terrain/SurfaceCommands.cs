using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Terrain.SurfaceCommands))]

namespace DaonCad.Civil.Terrain
{
    public sealed class BorderSettings : ObjectTypeSettings
    {
        [Setting("외곽선 여유도 (2~10)", "설정", Options = "2,2.5,3,3.5,4,5,6,8,10", Tip = "작을수록 점 안쪽으로 파고들고, 클수록 바깥쪽을 여유 있게 잇는다")]
        public double Degree { get; set; } = 3;

        [Setting("레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-지형외곽";

        [Setting("색상 (ACI, 256=ByLayer)", "레이어 및 색상")]
        public int Color { get; set; } = 1;
    }

    public enum SlopeSource
    {
        [Label("삼각망(3D면) 선택 그리기")] Faces,
        [Label("Z 값 가져올 객체 선택 그리기")] Objects,
    }

    public sealed class SlopeSettings : ObjectTypeSettings
    {
        [Setting("그리는 방식", "그리는 방식", Order = -40, Radio = true)]
        public SlopeSource Source { get; set; } = SlopeSource.Faces;

        [Setting("화살표 길이", "설정")]
        public double ArrowLength { get; set; } = 6;

        [Setting("화살표 레이어", "설정", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-경사방향";

        [Setting("높은 쪽 색상 (ACI)", "설정", Tip = "2 = 노란색")]
        public int HighColor { get; set; } = 2;

        [Setting("낮은 쪽 색상 (ACI)", "설정", Tip = "5 = 파란색")]
        public int LowColor { get; set; } = 5;
    }

    public enum ElMark
    {
        [Label("광선(RAY) 표시")] Ray,
        [Label("연결선 그리기")] Connect,
        [Label("원 그리기")] Circle,
    }

    public enum ElCompare
    {
        [Label("보다 큼 >")] Gt,
        [Label("보다 크거나 같음 >=")] Ge,
        [Label("보다 작음 <")] Lt,
        [Label("보다 작거나 같음 <=")] Le,
        [Label("같음 =")] Eq,
    }

    public sealed class SpecificElSettings : ObjectTypeSettings
    {
        [Setting("특정 레이어 객체 제외", "좌표 확인할 객체", Order = -20)]
        public bool ExcludeLayers { get; set; }

        [Setting("제외할 레이어 (쉼표로 여러 개)", "좌표 확인할 객체", Order = -20, EnableIf = "ExcludeLayers", Pick = PickKind.Layer)]
        public string Layers { get; set; } = "";

        [Setting("아래 EL 조건 점에", "설정")]
        public ElMark Mark { get; set; } = ElMark.Ray;

        [Setting("EL", "설정")]
        public double El { get; set; }

        [Setting("조건", "설정")]
        public ElCompare Compare { get; set; } = ElCompare.Eq;

        [Setting("원 반지름", "설정", EnableIf = "Mark=Circle")]
        public double Radius { get; set; } = 5;

        [Setting("레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-특정EL";

        [Setting("색상 (ACI, 256=ByLayer)", "레이어 및 색상")]
        public int Color { get; set; } = 1;

        public bool Matches(double z)
        {
            const double eps = 0.0005;
            switch (Compare)
            {
                case ElCompare.Gt: return z > El + eps;
                case ElCompare.Ge: return z >= El - eps;
                case ElCompare.Lt: return z < El - eps;
                case ElCompare.Le: return z <= El + eps;
                default: return Math.Abs(z - El) <= eps;
            }
        }
    }

    /// <summary>
    /// SVB 지형 최 외곽 경계 그리기 / SVS 지표면 경사 방향 그리기 / SVE 지형 특정 EL 조건 점에 표시
    /// </summary>
    public sealed class SurfaceCommands
    {
        // ── 외곽 경계 ────────────────────────────────────────

        [CommandMethod("DAONCAD", "SVB", CommandFlags.Modal)]
        public void OuterBorder()
        {
            const string code = "SVB";
            var s = SettingsStore.Load<BorderSettings>(code);
            if (SettingsDialog.Show(code, "지형 최 외곽 경계 그리기", "지형도의 가장 바깥 점들을 잇는 경계선을 그립니다.", s,
                    new[] { new DialogAction("go", "객체 선택") }) == null) return;

            var ids = TerrainSource.Select(s, false, null, "외곽 경계를 구할 지형 객체 선택: ");
            if (ids == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var src = new TerrainSource();
                src.Collect(tr, ids, false, false);
                var tin = Tin.Build(src.Points);
                if (tin.TriangleCount == 0) { Acad.Write("\n점이 부족합니다."); return; }
                tin.PeelOuter(tin.MedianEdge() * Math.Max(2, Math.Min(10, s.Degree)));
                var loops = tin.BoundaryLoops();
                if (loops.Count == 0) { Acad.Write("\n경계를 찾지 못했습니다."); return; }

                Acad.EnsureLayer(tr, s.Layer, 1);
                var pl = ContourCommands.MakePolyline(loops[0].Select(p => (p.x, p.y)).ToList(), true, 0);
                pl.Layer = s.Layer;
                TinCommands.Colorize(pl, s.Color);
                Acad.Add(tr, pl);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n외곽 경계 작성: 꼭짓점 {loops[0].Count}개, 면적 {Math.Abs(pl.Area):N1}㎡" + (loops.Count > 1 ? $" (떨어진 영역 {loops.Count - 1}개는 제외)" : ""));
            }
        }

        // ── 경사 방향 ────────────────────────────────────────

        [CommandMethod("DAONCAD", "SVS", CommandFlags.Modal)]
        public void SlopeArrows()
        {
            const string code = "SVS";
            var s = SettingsStore.Load<SlopeSettings>(code);
            if (SettingsDialog.Show(code, "지표면 경사 방향 그리기", "삼각망마다 물이 흐르는 방향(내리막)을 화살표로 표시합니다.", s,
                    new[] { new DialogAction("go", "선택") }) == null) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Tin tin;
                if (s.Source == SlopeSource.Faces)
                {
                    var faces = TerrainSource.SelectFaces("삼각망 3D면 선택: ");
                    if (faces == null) return;
                    tin = TerrainSource.FromFaces(tr, faces);
                }
                else
                {
                    var ids = TerrainSource.Select(s, false, null, "Z 값이 있는 지형 객체 선택: ");
                    if (ids == null) return;
                    var src = new TerrainSource();
                    src.Collect(tr, ids, true, false);
                    tin = Tin.Build(src.Points);
                }
                if (tin.AliveCount == 0) { Acad.Write("\n삼각망이 없습니다."); return; }
                if (tin.AliveCount > 50000 && !Acad.IsConsole && Acad.AskYesNo($"삼각형이 {tin.AliveCount:N0}개입니다. 화살표를 모두 그릴까요?", false) != true) return;

                var hi = Color.FromColorIndex(ColorMethod.ByAci, (short)s.HighColor).ColorValue;
                var lo = Color.FromColorIndex(ColorMethod.ByAci, (short)s.LowColor).ColorValue;
                double zmin = tin.Z.Min(), zmax = tin.Z.Max(), L = s.ArrowLength;
                Acad.EnsureLayer(tr, s.Layer, 7);
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                int n = 0;
                for (int t = 0; t < tin.TriangleCount; t++)
                {
                    if (!tin.Alive[t]) continue;
                    var (gx, gy) = tin.Gradient(t);
                    double g = Math.Sqrt(gx * gx + gy * gy);
                    if (g < 1e-9) continue;
                    double dx = -gx / g, dy = -gy / g; // 내리막
                    int a = tin.Triangles[3 * t], b = tin.Triangles[3 * t + 1], c = tin.Triangles[3 * t + 2];
                    double cx = (tin.X[a] + tin.X[b] + tin.X[c]) / 3 + tin.OriginX, cy = (tin.Y[a] + tin.Y[b] + tin.Y[c]) / 3 + tin.OriginY;
                    double cz = (tin.Z[a] + tin.Z[b] + tin.Z[c]) / 3;

                    var tail = new Point2d(cx - dx * L / 2, cy - dy * L / 2);
                    var neck = new Point2d(cx + dx * L * 0.15, cy + dy * L * 0.15);
                    var tip = new Point2d(cx + dx * L / 2, cy + dy * L / 2);
                    var pl = new Polyline();
                    pl.AddVertexAt(0, tail, 0, 0, 0);
                    pl.AddVertexAt(1, neck, 0, L * 0.25, 0);
                    pl.AddVertexAt(2, tip, 0, 0, 0);
                    pl.Elevation = 0;
                    pl.Layer = s.Layer;
                    double f = zmax > zmin ? (cz - zmin) / (zmax - zmin) : 0.5;
                    pl.Color = Color.FromRgb((byte)(lo.R + (hi.R - lo.R) * f), (byte)(lo.G + (hi.G - lo.G) * f), (byte)(lo.B + (hi.B - lo.B) * f));
                    space.AppendEntity(pl);
                    global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n경사 방향 화살표 {n:N0}개 (색: 낮은 쪽 → 높은 쪽)");
            }
        }

        // ── 특정 EL 점 표시 ──────────────────────────────────

        [CommandMethod("DAONCAD", "SVE", CommandFlags.Modal)]
        public void SpecificEl()
        {
            const string code = "SVE";
            var s = SettingsStore.Load<SpecificElSettings>(code);
            if (SettingsDialog.Show(code, "지형 특정 EL 조건 점에 표시", "선택한 객체의 꼭짓점 중 EL 조건에 맞는 점에 광선·연결선·원을 표시합니다. (예: EL = 0 인 점 찾기)", s,
                    new[] { new DialogAction("go", "객체 선택") }) == null) return;

            var tv = new List<TypedValue> { new TypedValue((int)DxfCode.Start, s.DxfTypes()) };
            if (s.ExcludeLayers && s.Layers.Trim().Length > 0)
            {
                tv.Add(new TypedValue((int)DxfCode.Operator, "<NOT"));
                tv.Add(new TypedValue((int)DxfCode.LayerName, s.Layers.Replace(" ", "")));
                tv.Add(new TypedValue((int)DxfCode.Operator, "NOT>"));
            }
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nEL을 확인할 객체 선택: " }, new SelectionFilter(tv.ToArray()));
            if (sel.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var found = new List<Point3d>();
                var seen = new HashSet<(long, long, long)>();
                foreach (var id in sel.Value.GetObjectIds())
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    foreach (var p in TerrainSource.Vertices(e, tr, out _, out _))
                        if (s.Matches(p.Z) && seen.Add(((long)Math.Round(p.X * 1000), (long)Math.Round(p.Y * 1000), (long)Math.Round(p.Z * 1000))))
                            found.Add(p);
                }
                Acad.Write($"\n조건에 맞는 점 {found.Count}개");
                if (found.Count == 0) return;

                Acad.EnsureLayer(tr, s.Layer, 1);
                Point3d? hub = null;
                if (s.Mark == ElMark.Connect)
                {
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    hub = Acad.GetPoint("찾은 점을 표시할 연결선 위치 점 지정: ");
                    if (hub == null) return;
                }
                using (var tr2 = s.Mark == ElMark.Connect ? Acad.Db.TransactionManager.StartTransaction() : null)
                {
                    var t = tr2 ?? tr;
                    foreach (var p in found)
                    {
                        Entity mark;
                        switch (s.Mark)
                        {
                            case ElMark.Ray: mark = new Ray { BasePoint = p, SecondPoint = p + new Vector3d(0, 1, 0) }; break;
                            case ElMark.Circle: mark = new Circle(p, Vector3d.ZAxis, s.Radius); break;
                            default: mark = new Line(hub.Value, p); break;
                        }
                        mark.Layer = s.Layer;
                        TinCommands.Colorize(mark, s.Color);
                        Acad.Add(t, mark);
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(t);
                }
            }
        }
    }
}

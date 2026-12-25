using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Pipe;
using DaonCad.Civil.Section;
using DaonCad.Civil.Terrain;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Draw.NetworkTopologyCommands))]

namespace DaonCad.Civil.Draw
{
    public sealed class NetworkTopologySettings
    {
        [Setting("절점 병합 허용오차", "검사 설정", Order = 1, Tip = "이 거리 안의 끝점·꼭짓점은 같은 절점")] public double Tolerance { get; set; } = 0.01;
        [Setting("평면(XY)으로만 연결 판단", "검사 설정", Order = 2, Tip = "관저고(Z)가 달라도 평면 위치가 같으면 연결로 본다")] public bool IgnoreZ { get; set; } = true;
        [Setting("끊김 의심 검출 거리", "검사 설정", Order = 3, Tip = "막다른 끝점에서 이 거리 안에 다른 절점·관로가 있으면 연결 누락 의심 (0 = 안 함)")] public double GapDistance { get; set; } = 0.5;
        [Setting("분기점 미분할(T) 검출", "검사 설정", Order = 4, Tip = "끝점이 다른 관로 중간에 닿았는데 그 관로가 끊어져 있지 않음")] public bool DetectTJunction { get; set; } = true;
        [Setting("중복 구간 검출", "검사 설정", Order = 5)] public bool DetectDuplicate { get; set; } = true;
        [Setting("관로 레이어 필터 (와일드카드)", "검사 설정", Order = 6, Tip = "예: *우수*,*오수*  — 비우면 전체")] public string LayerFilter { get; set; } = "";

        [Setting("막다른 절점 표시", "표시", Order = 10)] public bool MarkDangling { get; set; } = true;
        [Setting("분리 관망 번호 표시", "표시", Order = 11)] public bool MarkGroups { get; set; } = true;
        [Setting("표시 크기 (0=자동)", "표시", Order = 12)] public double MarkSize { get; set; } = 0.0;
        [Setting("문제 위치 순회 (N/X)", "표시", Order = 13)] public bool ReviewLoop { get; set; } = true;
        [Setting("표시 레이어", "표시", Order = 14, Pick = PickKind.Layer)] public string Layer { get; set; } = "DC-관망검사";
    }

    /// <summary>선·폴리선 기반 관망의 절점 연결성·분리 관망·끊김 의심·T 미분할·중복 구간을 검사한다.</summary>
    public sealed class NetworkTopologyCommands
    {
        private static readonly SelectionFilter PipeFilter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE") });

        private sealed class Source { public int No; public ObjectId Id; public string Handle, Layer; public double Length; public Point3d Start, End; }

        private static (NetworkTopologyEngine.Result res, List<Source> sources) Analyze(NetworkTopologySettings s, ObjectId[] ids)
        {
            var polys = new List<(int, IList<(double, double, double)>)>();
            var sources = new List<Source>();
            var pats = (s.LayerFilter ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is Entity entity)) continue;
                    if (pats.Count > 0 && !pats.Any(p => Wild(entity.Layer, p))) continue;
                    var points = TerrainSource.Vertices(entity, tr, out var isLine, out var closed);
                    if (!isLine || points.Count < 2) continue;
                    var pts = points.Select(p => (p.X, p.Y, p.Z)).ToList();
                    if (closed && points.Count > 2) pts.Add(pts[0]);
                    double len = 0; for (int i = 1; i < points.Count; i++) len += points[i].DistanceTo(points[i - 1]);
                    if (closed && points.Count > 2) len += points[points.Count - 1].DistanceTo(points[0]);
                    var src = new Source { No = sources.Count + 1, Id = id, Handle = entity.Handle.ToString(), Layer = entity.Layer, Length = len, Start = points[0], End = points[points.Count - 1] };
                    sources.Add(src);
                    polys.Add((src.No, pts));
                }
                tr.Commit();
            }
            var res = NetworkTopologyEngine.Analyze(polys, new NetworkTopologyEngine.Options
            {
                Tolerance = Math.Max(s.Tolerance, 1e-6), IgnoreZ = s.IgnoreZ, GapDistance = s.GapDistance, DetectTJunction = s.DetectTJunction, DetectDuplicate = s.DetectDuplicate
            });
            return (res, sources);
        }

        private static bool Wild(string name, string pattern) =>
            System.Text.RegularExpressions.Regex.IsMatch(name ?? "", "^" + System.Text.RegularExpressions.Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        private static ObjectId[] Select(string msg)
        {
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = msg }, PipeFilter);
            return sel.Status == PromptStatus.OK ? sel.Value.GetObjectIds() : null;
        }

        [CommandMethod("DAONCAD", "NETTOPOREPORT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ExportTopologyReport()
        {
            const string code = "NETTOPOREPORT";
            var s = SettingsStore.Load<NetworkTopologySettings>(code);
            if (SettingsDialog.Show(code, "관망 진단 보고서", "관로·절점·문제 목록을 엑셀(또는 xlsx/CSV)로 내보냅니다. 관로마다 관망 번호와 시·종점 절점 번호가 붙습니다.", s,
                new[] { new DialogAction("go", "관로 선택") }) == null) return;
            var ids = Select("\n보고서로 만들 관로 선·폴리선 선택: ");
            if (ids == null) return;
            var (res, sources) = Analyze(s, ids);
            if (sources.Count == 0) { Acad.Write("\n관로 구간이 없습니다."); return; }

            var nodeOf = new Func<Point3d, int>(p =>
            {
                int best = -1; double bd = double.MaxValue;
                foreach (var nd in res.Nodes) { double d = Math.Sqrt((nd.X - p.X) * (nd.X - p.X) + (nd.Y - p.Y) * (nd.Y - p.Y)); if (d < bd) { bd = d; best = nd.Index; } }
                return best + 1;
            });
            var rows = new List<object[]>();
            foreach (var src in sources)
                rows.Add(new object[] { src.No, src.Handle, src.Layer, Math.Round(src.Length, 3), res.SourceGroup.TryGetValue(src.No, out var g) ? g : 0,
                    nodeOf(src.Start), nodeOf(src.End), src.Start.X, src.Start.Y, src.Start.Z, src.End.X, src.End.Y, src.End.Z });
            rows.Add(new object[0]);
            rows.Add(new object[] { "절점NO", "X", "Y", "EL", "연결도", "관망", "상태" });
            foreach (var nd in res.Nodes.OrderBy(n => n.Group).ThenBy(n => n.X).ThenBy(n => n.Y))
                rows.Add(new object[] { nd.Index + 1, nd.X, nd.Y, nd.Z, nd.Degree, nd.Group, nd.Status });
            rows.Add(new object[0]);
            rows.Add(new object[] { "문제NO", "종류", "X", "Y", "거리", "설명" });
            int k = 1;
            foreach (var i in res.Issues.Where(i => i.Kind != NetworkTopologyEngine.Dangling).Concat(res.Issues.Where(i => i.Kind == NetworkTopologyEngine.Dangling)))
                rows.Add(new object[] { k++, i.Kind, i.X, i.Y, i.Distance > 0 ? Math.Round(i.Distance, 4) : (object)"", i.Message });

            Tables.ToExcel(new[] { "관로NO", "HANDLE", "LAYER", "LENGTH", "관망", "시점절점", "종점절점", "START_X", "START_Y", "START_EL", "END_X", "END_Y", "END_EL" }, rows);
            Acad.Write($"\n관망 진단 보고서 완료: 관로 {sources.Count}개, 절점 {res.Nodes.Count}개, 관망 {res.GroupCount}개, " +
                $"끊김 의심 {res.Count(NetworkTopologyEngine.Gap)}, 분기점 미분할 {res.Count(NetworkTopologyEngine.TJunction)}, 중복 {res.Count(NetworkTopologyEngine.Duplicate)}, 막다름 {res.Count(NetworkTopologyEngine.Dangling)}");
        }

        [CommandMethod("DAONCAD", "NETTOPOCHECK", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void CheckTopology()
        {
            const string code = "NETTOPOCHECK";
            var s = SettingsStore.Load<NetworkTopologySettings>(code);
            if (SettingsDialog.Show(code, "관망 위상 검사", "선·폴리선의 끝점과 꼭짓점을 절점으로 분석해 분리 관망, 막다른 절점, 끊김 의심(근접 끝점), 분기점 미분할(T), 중복 구간을 표시합니다.", s,
                new[] { new DialogAction("go", "관로 선택") }) == null) return;
            var ids = Select("\n검사할 관로 선·폴리선 선택: ");
            if (ids == null) return;
            var (res, sources) = Analyze(s, ids);
            if (res.Edges.Count == 0) { Acad.Write("\n검사할 관로 구간이 없습니다."); return; }

            double size = s.MarkSize > 0 ? s.MarkSize : Math.Max(Math.Max(s.Tolerance * 20, 0.2), s.GapDistance * 0.6);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 1);
                foreach (var i in res.Issues)
                {
                    var p = new Point3d(i.X, i.Y, s.IgnoreZ ? 0 : i.Z);
                    switch (i.Kind)
                    {
                        case NetworkTopologyEngine.Dangling:
                            if (s.MarkDangling) Mark(tr, new Circle(p, Vector3d.ZAxis, size), 1, s.Layer);
                            break;
                        case NetworkTopologyEngine.Gap:
                            Mark(tr, new Circle(p, Vector3d.ZAxis, size), 6, s.Layer);
                            Mark(tr, new Line(p, new Point3d(i.X2, i.Y2, s.IgnoreZ ? 0 : i.Z2)), 6, s.Layer);
                            Acad.AddText(tr, new Point3d(p.X + size, p.Y + size, p.Z), size * 0.8, $"끊김? {i.Distance:0.###}", s.Layer);
                            break;
                        case NetworkTopologyEngine.TJunction:
                            var sq = new Polyline();
                            sq.AddVertexAt(0, new Point2d(p.X - size, p.Y - size), 0, 0, 0); sq.AddVertexAt(1, new Point2d(p.X + size, p.Y - size), 0, 0, 0);
                            sq.AddVertexAt(2, new Point2d(p.X + size, p.Y + size), 0, 0, 0); sq.AddVertexAt(3, new Point2d(p.X - size, p.Y + size), 0, 0, 0);
                            sq.Closed = true; sq.Elevation = p.Z; Mark(tr, sq, 2, s.Layer);
                            break;
                        case NetworkTopologyEngine.Duplicate:
                            var e = res.Edges[i.Edge]; var a = res.Nodes[e.A]; var b = res.Nodes[e.B];
                            var dl = new Polyline(); dl.AddVertexAt(0, new Point2d(a.X, a.Y), 0, size * 0.5, size * 0.5); dl.AddVertexAt(1, new Point2d(b.X, b.Y), 0, size * 0.5, size * 0.5);
                            Mark(tr, dl, 4, s.Layer);
                            break;
                    }
                }
                if (s.MarkGroups && res.GroupCount > 1)
                    foreach (var g in res.Nodes.GroupBy(n => n.Group))
                    {
                        var first = g.OrderBy(n => n.X).First();
                        Acad.AddText(tr, new Point3d(first.X, first.Y + size * 1.5, 0), size * 1.2, $"관망 {g.Key} ({g.Count()}절점)", s.Layer);
                    }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            Acad.Write($"\n관망 위상 검사 완료: 관로구간 {res.Edges.Count:N0}, 절점 {res.Nodes.Count:N0}, 연결 관망 {res.GroupCount:N0}, " +
                $"막다름 {res.Count(NetworkTopologyEngine.Dangling):N0}, 끊김 의심 {res.Count(NetworkTopologyEngine.Gap):N0}(자홍), " +
                $"분기점 미분할 {res.Count(NetworkTopologyEngine.TJunction):N0}(노랑 사각), 중복 {res.Count(NetworkTopologyEngine.Duplicate):N0}(하늘 굵은선)" +
                (res.GroupCount > 1 ? "\n주의: 서로 분리된 관망이 있습니다. 끊김 의심·막다른 절점 표시를 확인하세요." : ""));

            var problems = res.Issues.Where(i => i.Kind != NetworkTopologyEngine.Dangling).ToList();
            if (s.ReviewLoop && problems.Count > 0)
            {
                for (int k = 0; k < problems.Count; k++)
                {
                    var i = problems[k];
                    double r = Math.Max(size * 8, i.Distance * 4);
                    Acad.ZoomTo(new Extents3d(new Point3d(i.X - r, i.Y - r, 0), new Point3d(i.X + r, i.Y + r, 0)));
                    Acad.Write($"\n[{k + 1}/{problems.Count}] {i.Kind}: {i.Message}");
                    if (k < problems.Count - 1 && Acad.AskKeyword("\n[다음(N)/종료(X)] <N>: ", new[] { "N", "X" }, "N") != "N") break;
                }
            }
        }

        private static void Mark(Transaction tr, Entity e, short color, string layer)
        {
            e.Color = Color.FromColorIndex(ColorMethod.ByAci, color);
            Acad.Add(tr, e, layer);
        }
    }
}

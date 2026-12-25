using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Terrain.DuplicatePointCommands))]

namespace DaonCad.Civil.Terrain
{
    public sealed class DedupSettings : ObjectTypeSettings
    {
        public DedupSettings() { UseLine = false; UseBlock = false; }

        [Setting("같은 위치로 볼 거리 (m)", "검사", Options = "0.001,0.005,0.01,0.05,0.1", Tip = "평면(XY) 거리가 이 값 이하면 중복")]
        public double Tolerance { get; set; } = 0.001;

        [Setting("Z 값이 다른 중복만 표시", "검사", Tip = "같은 위치에 높이가 다른 점 = 지형 오류 후보")]
        public bool OnlyZConflict { get; set; } = false;

        [Setting("Z 차이 허용 (m)", "검사", EnableIf = "OnlyZConflict")]
        public double ZTolerance { get; set; } = 0.01;

        [Setting("표시 원 반지름", "표시")]
        public double MarkerRadius { get; set; } = 0.5;

        [Setting("표시 레이어", "표시", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-중복점";

        [Setting("표시 색상 (ACI)", "표시")]
        public int Color { get; set; } = 1;
    }

    /// <summary>
    /// 중복점 점검 (DS005).
    /// 점·선·폴리선·3D폴리선·블록 좌표에서 지정 거리 이내로 겹친 위치를 찾아 표시·보고하고,
    /// 겹친 POINT·블록 객체는 하나만 남기고 정리한다.
    /// </summary>
    public sealed class DuplicatePointCommands
    {
        private struct Pt { public double X, Y, Z; public ObjectId Src; public bool Single; }

        [CommandMethod("DAONCAD", "DS005", CommandFlags.Modal)]
        public void Check()
        {
            const string code = "DS005";
            var s = SettingsStore.Load<DedupSettings>(code);
            if (SettingsDialog.Show(code, "중복점 점검", "같은 위치에 겹친 측점·꼭짓점을 찾아 원으로 표시합니다.\n겹친 점(POINT)·블록은 하나만 남기고 정리할 수 있습니다.", s,
                    new[] { new DialogAction("go", "객체 선택") }) == null) return;
            double tol = Math.Max(1e-6, s.Tolerance);

            var ids = TerrainSource.Select(s, false, "", "중복을 검사할 객체 선택: ");
            if (ids == null) return;

            var pts = new List<Pt>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is Entity e)) continue;
                    bool single = e is DBPoint || e is BlockReference;
                    var vs = TerrainSource.Vertices(e, tr, out _, out bool closed);
                    if (closed && vs.Count > 1 && vs[0].DistanceTo(vs[vs.Count - 1]) < 1e-9) vs.RemoveAt(vs.Count - 1);
                    foreach (var v in vs) pts.Add(new Pt { X = v.X, Y = v.Y, Z = v.Z, Src = id, Single = single });
                }
                tr.Commit();
            }
            if (pts.Count < 2) { Acad.Write("\n중복을 검사할 좌표가 2개 미만입니다."); return; }

            var groups = Group(pts, tol);
            int conflict = 0;
            var shown = new List<List<int>>();
            foreach (var g in groups)
            {
                double zmin = g.Min(i => pts[i].Z), zmax = g.Max(i => pts[i].Z);
                bool zc = zmax - zmin > Math.Max(0, s.ZTolerance);
                if (zc) conflict++;
                if (!s.OnlyZConflict || zc) shown.Add(g);
            }
            int dupCount = groups.Sum(g => g.Count - 1);
            if (groups.Count == 0)
            {
                Acad.Write($"\n중복점 없음 — 좌표 {pts.Count:N0}개 / 객체 {ids.Length:N0}개 검사 (기준 {tol:0.###}m).");
                return;
            }
            Acad.Write($"\n중복 {groups.Count:N0}곳 (겹친 좌표 {dupCount:N0}개), 그중 Z 값이 다른 곳 {conflict:N0}곳 — 좌표 {pts.Count:N0}개 / 객체 {ids.Length:N0}개 검사.");

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, (short)Math.Max(1, Math.Min(255, s.Color)));
                foreach (var g in shown)
                {
                    var p = pts[g[0]];
                    var circ = new Circle(new Point3d(p.X, p.Y, p.Z), Vector3d.ZAxis, s.MarkerRadius > 0 ? s.MarkerRadius : 0.5) { Layer = s.Layer };
                    TinCommands.Colorize(circ, s.Color);
                    Acad.Add(tr, circ);
                }
                tr.Commit();
            }
            if (s.OnlyZConflict) Acad.Write($"\nZ 값이 다른 {shown.Count:N0}곳에 원을 표시했습니다 (레이어 {s.Layer}).");

            // 점·블록 객체가 두 개 이상 겹친 곳만 정리 대상
            var erase = new List<ObjectId>();
            foreach (var g in groups)
            {
                var singles = g.Where(i => pts[i].Single).Select(i => pts[i].Src).Distinct().ToList();
                if (singles.Count > 1) erase.AddRange(singles.Skip(1));
            }
            if (erase.Count == 0) { Acad.Write("\n겹친 점·블록 객체는 없습니다 (선 꼭짓점끼리의 중복은 표시만 합니다)."); return; }
            var yes = Acad.AskYesNo($"겹친 점·블록 객체 {erase.Count:N0}개를 지우고 위치마다 하나만 남길까요?", false);
            if (yes != true) { Acad.Write("\n정리하지 않았습니다. 원은 중복 위치 표시입니다."); return; }
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int n = 0;
                foreach (var id in erase)
                    if (tr.GetObject(id, OpenMode.ForWrite) is Entity e) { e.Erase(); n++; }
                tr.Commit();
                Acad.Write($"\n점·블록 객체 {n:N0}개를 정리했습니다.");
            }
        }

        /// <summary>격자 칸(=허용 거리)으로 나눠 이웃 칸까지 비교해 tol 이내 점을 묶는다 (2개 이상 묶음만).</summary>
        private static List<List<int>> Group(List<Pt> pts, double tol)
        {
            var parent = Enumerable.Range(0, pts.Count).ToArray();
            int Find(int a) { while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; } return a; }
            var grid = new Dictionary<(long, long), List<int>>();
            double t2 = tol * tol;
            for (int i = 0; i < pts.Count; i++)
            {
                long cx = (long)Math.Floor(pts[i].X / tol), cy = (long)Math.Floor(pts[i].Y / tol);
                for (long dx = -1; dx <= 1; dx++)
                    for (long dy = -1; dy <= 1; dy++)
                        if (grid.TryGetValue((cx + dx, cy + dy), out var cell))
                            foreach (var j in cell)
                            {
                                double ex = pts[i].X - pts[j].X, ey = pts[i].Y - pts[j].Y;
                                if (ex * ex + ey * ey <= t2) { int a = Find(i), b = Find(j); if (a != b) parent[a] = b; }
                            }
                if (!grid.TryGetValue((cx, cy), out var own)) grid[(cx, cy)] = own = new List<int>();
                own.Add(i);
            }
            return Enumerable.Range(0, pts.Count).GroupBy(Find).Where(g => g.Count() > 1).Select(g => g.ToList()).ToList();
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Terrain.ElEditCommands))]

namespace DaonCad.Civil.Terrain
{
    public sealed class ElEditSettings
    {
        [Setting("꼭짓점 찾기 반경", "설정", Tip = "지정한 점에서 이 거리 안의 가장 가까운 꼭짓점을 고른다")]
        public double SearchRadius { get; set; } = 1.0;

        [Setting("수정한 꼭짓점 표시 (원)", "설정")]
        public bool Mark { get; set; } = true;

        [Setting("표시 원 반지름", "설정", EnableIf = "Mark")]
        public double MarkRadius { get; set; } = 0.3;

        [Setting("표시 레이어", "설정", EnableIf = "Mark", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-지반고수정";
    }

    /// <summary>
    /// 지반고(EL) 상호 편집 (ELEDIT).
    /// 지표면(3D면 삼각망) 꼭짓점을 도면에서 직접 골라 Z(지반고)를 고친다.
    /// 삼각망을 다시 만들지 않고 그 꼭짓점을 공유하는 3D면만 고치므로 삼각형 구성·레이어·색은 그대로다.
    /// 범위(W)로 여러 꼭짓점을 한꺼번에 지정값으로 바꾸거나 올리고 내릴 수 있다.
    /// </summary>
    public sealed class ElEditCommands
    {
        private sealed class Vtx
        {
            public double X, Y, Z;
            public readonly List<(ObjectId face, short idx)> Refs = new List<(ObjectId, short)>();
        }

        [CommandMethod("DAONCAD", "ELEDIT", CommandFlags.Modal)]
        public void Run()
        {
            const string code = "ELEDIT";
            var s = SettingsStore.Load<ElEditSettings>(code);
            if (SettingsDialog.Show(code, "지반고 상호 편집", "삼각망(3D면) 꼭짓점을 도면에서 골라 지반고(Z)를 고칩니다.\n삼각형 구성은 그대로 두고 높이만 바뀝니다.", s,
                    new[] { new DialogAction("go", "삼각망 선택") }) == null) return;

            var ids = TerrainSource.SelectFaces("지반고를 고칠 지표면 삼각망(3D면) 선택: ");
            if (ids == null || ids.Length == 0) return;

            // 꼭짓점 색인 (1mm 단위로 같은 위치 = 같은 꼭짓점)
            var map = new Dictionary<(long, long), Vtx>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is Face f)) continue;
                    for (short k = 0; k < 4; k++)
                    {
                        var p = f.GetVertexAt(k);
                        if (k == 3 && p.DistanceTo(f.GetVertexAt(2)) < 1e-9) continue;   // 삼각형 3D면의 4번째 = 3번째
                        var key = Key(p.X, p.Y);
                        if (!map.TryGetValue(key, out var v)) map[key] = v = new Vtx { X = p.X, Y = p.Y, Z = p.Z };
                        v.Refs.Add((id, k));
                    }
                }
                tr.Commit();
            }
            var verts = map.Values.ToList();
            if (verts.Count == 0) { Acad.Write("\n선택한 객체에 3D면이 없습니다."); return; }
            Acad.Write($"\n지표면 3D면 {ids.Length:N0}개, 꼭짓점 {verts.Count:N0}개.");

            var edited = new HashSet<Vtx>();
            var ucs = Acad.Ed.CurrentUserCoordinateSystem;
            while (true)
            {
                var o = new PromptPointOptions("\n고칠 꼭짓점 지정 [범위(W)/끝(X)] <끝>: ", "W X") { AllowNone = true };
                var r = Acad.Ed.GetPoint(o);
                if (r.Status == PromptStatus.Keyword && r.StringResult == "W")
                {
                    RangeEdit(verts, edited, ucs, s);
                    continue;
                }
                if (r.Status != PromptStatus.OK) break;

                var wp = r.Value.TransformBy(ucs);
                Vtx best = null; double bd = double.MaxValue;
                foreach (var v in verts)
                {
                    double dx = v.X - wp.X, dy = v.Y - wp.Y, d = dx * dx + dy * dy;
                    if (d < bd) { bd = d; best = v; }
                }
                double dist = Math.Sqrt(bd);
                if (best == null || dist > Math.Max(1e-6, s.SearchRadius))
                {
                    Acad.Write($"\n찾기 반경 {s.SearchRadius:0.###} 안에 꼭짓점이 없습니다 (가장 가까운 꼭짓점 {dist:0.###}m).");
                    continue;
                }
                var nz = Acad.GetDouble($"꼭짓점 ({F(best.X, 2)}, {F(best.Y, 2)}) 새 지반고 Z <{F(best.Z, 3)}>: ", best.Z, true);
                if (nz == null) break;
                if (Math.Abs(nz.Value - best.Z) < 1e-9) { Acad.Write("\n변경 없음."); continue; }
                double old = best.Z;
                Apply(new[] { best }, v => nz.Value, s);
                edited.Add(best);
                Acad.Write($"\n지반고 {F(old, 3)} → {F(best.Z, 3)} (3D면 {best.Refs.Count}개 수정)");
            }
            Acad.Write(edited.Count == 0 ? "\n고친 꼭짓점이 없습니다." : $"\n꼭짓점 {edited.Count:N0}개의 지반고를 고쳤습니다. 등고선·단면은 다시 만들어야 반영됩니다.");
        }

        private static void RangeEdit(List<Vtx> verts, HashSet<Vtx> edited, Matrix3d ucs, ElEditSettings s)
        {
            var p1 = Acad.Ed.GetPoint(new PromptPointOptions("\n범위 첫 구석 지정: "));
            if (p1.Status != PromptStatus.OK) return;
            var p2 = Acad.Ed.GetCorner(new PromptCornerOptions("\n범위 반대 구석 지정: ", p1.Value));
            if (p2.Status != PromptStatus.OK) return;
            // UCS 사각형 안 판정 (UCS로 바꿔 비교)
            var toUcs = ucs.Inverse();
            double x0 = Math.Min(p1.Value.X, p2.Value.X), x1 = Math.Max(p1.Value.X, p2.Value.X);
            double y0 = Math.Min(p1.Value.Y, p2.Value.Y), y1 = Math.Max(p1.Value.Y, p2.Value.Y);
            var sel = verts.Where(v =>
            {
                var u = new Point3d(v.X, v.Y, v.Z).TransformBy(toUcs);
                return u.X >= x0 && u.X <= x1 && u.Y >= y0 && u.Y <= y1;
            }).ToList();
            if (sel.Count == 0) { Acad.Write("\n범위 안에 꼭짓점이 없습니다."); return; }
            Acad.Write($"\n범위 안 꼭짓점 {sel.Count:N0}개 (Z {F(sel.Min(v => v.Z), 3)} ~ {F(sel.Max(v => v.Z), 3)}).");
            var mode = Acad.AskKeyword("고치는 방법 [지정값(S)/올리고 내리기(D)] <D>: ", new[] { "S", "D" }, "D");
            if (mode == null) return;
            if (mode == "S")
            {
                var z = Acad.GetDouble("모두 바꿀 지반고 Z: ", null, true);
                if (z == null) return;
                Apply(sel, v => z.Value, s);
            }
            else
            {
                var dz = Acad.GetDouble("올릴 높이 (내리면 음수): ", null, true);
                if (dz == null || Math.Abs(dz.Value) < 1e-12) return;
                Apply(sel, v => v.Z + dz.Value, s);
            }
            foreach (var v in sel) edited.Add(v);
            Acad.Write($"\n꼭짓점 {sel.Count:N0}개 수정 완료.");
        }

        /// <summary>꼭짓점 Z를 바꾸고 그 꼭짓점을 쓰는 3D면을 즉시 고친다 (한 번에 커밋해 화면 반영).</summary>
        private static void Apply(IEnumerable<Vtx> targets, Func<Vtx, double> newZ, ElEditSettings s)
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (s.Mark) Acad.EnsureLayer(tr, s.Layer, 6);
                foreach (var v in targets)
                {
                    v.Z = newZ(v);
                    foreach (var (face, idx) in v.Refs)
                    {
                        if (!(tr.GetObject(face, OpenMode.ForWrite) is Face f)) continue;
                        bool tri = f.GetVertexAt(3).DistanceTo(f.GetVertexAt(2)) < 1e-9;
                        f.SetVertexAt(idx, new Point3d(v.X, v.Y, v.Z));
                        if (tri && idx == 2) f.SetVertexAt(3, new Point3d(v.X, v.Y, v.Z));   // 삼각형 3D면은 3·4번 꼭짓점을 함께
                    }
                    if (s.Mark)
                        Acad.Add(tr, new Circle(new Point3d(v.X, v.Y, v.Z), Vector3d.ZAxis, s.MarkRadius > 0 ? s.MarkRadius : 0.3), s.Layer);
                }
                tr.Commit();
            }
        }

        private static (long, long) Key(double x, double y) => ((long)Math.Round(x * 1000), (long)Math.Round(y * 1000));
        private static string F(double v, int d) => v.ToString("F" + d, CultureInfo.InvariantCulture);
    }
}

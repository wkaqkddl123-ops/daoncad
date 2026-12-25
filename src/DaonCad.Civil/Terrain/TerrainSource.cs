using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Core;

namespace DaonCad.Civil.Terrain
{
    public enum BreaklineMode
    {
        [Label("Z 값이 있는 선 객체 모두 자동 적용")] Auto,
        [Label("실행 중 사용자 별도 선택")] Pick,
    }

    /// <summary>Z 값을 가져올 객체 종류 (삼각망·등고선·외곽·경사 등 공통)</summary>
    public class ObjectTypeSettings
    {
        [Setting("점", "Z 값 가져올 객체", Order = -30)]
        public bool UsePoint { get; set; } = true;

        [Setting("선", "Z 값 가져올 객체", Order = -30)]
        public bool UseLine { get; set; } = true;

        [Setting("폴리선", "Z 값 가져올 객체", Order = -30)]
        public bool UsePolyline { get; set; } = true;

        [Setting("3D 폴리선", "Z 값 가져올 객체", Order = -30)]
        public bool UsePolyline3d { get; set; } = true;

        [Setting("블록", "Z 값 가져올 객체", Order = -30)]
        public bool UseBlock { get; set; } = true;

        /// <summary>3D면(삼각망)도 선택 (설정창에는 안 보임 — 지표면을 받는 명령이 코드에서 켠다)</summary>
        public bool UseFace { get; set; } = false;

        /// <summary>선택 필터의 객체 이름 (POINT, LINE …)</summary>
        public string DxfTypes()
        {
            var t = new List<string>();
            if (UsePoint) t.Add("POINT");
            if (UseLine) t.Add("LINE");
            if (UsePolyline) t.Add("LWPOLYLINE");
            if (UsePolyline || UsePolyline3d) t.Add("POLYLINE");
            if (UseBlock) t.Add("INSERT");
            if (UseFace) t.Add("3DFACE");
            return string.Join(",", t);
        }
    }

    /// <summary>삼각망을 만드는 명령들의 공통 설정</summary>
    public class TerrainSourceSettings : ObjectTypeSettings
    {
        [Setting("특정 레이어 객체만 선택", "설정", Order = -10)]
        public bool LayerFilter { get; set; }

        [Setting("레이어 (쉼표로 여러 개)", "설정", Order = -10, EnableIf = "LayerFilter", Pick = PickKind.Layer)]
        public string Layers { get; set; } = "";

        [Setting("Z 값 0 이하 객체 제외", "설정", Order = -10)]
        public bool ExcludeZeroZ { get; set; } = true;

        [Setting("브레이크 라인 적용", "설정", Order = -10, Tip = "가까운 점끼리라도 삼각형 변이 선을 넘어가지 않게 한다")]
        public bool Breaklines { get; set; }

        [Setting("브레이크 라인 방식", "설정", Order = -10, Radio = true, EnableIf = "Breaklines")]
        public BreaklineMode BreaklineMode { get; set; } = BreaklineMode.Auto;

        [Setting("불필요 외측 삼각망 최소화", "설정", Order = -10, Tip = "오목한 지형 바깥쪽에 생기는 길쭉한 삼각형을 걷어낸다")]
        public bool RemoveOuter { get; set; }

        [Setting("정도 (1~5)", "설정", Order = -10, EnableIf = "RemoveOuter", Options = "1,1.5,2,2.5,3,3.5,4,4.5,5", Tip = "1: 조금, 5: 최대한 제거")]
        public double OuterDegree { get; set; } = 3;
    }

    /// <summary>도면 객체 → 삼각망 점·브레이크 라인</summary>
    public sealed class TerrainSource
    {
        public readonly List<(double x, double y, double z)> Points = new List<(double, double, double)>();
        public readonly List<(int a, int b)> Breaklines = new List<(int, int)>();
        public int Objects { get; private set; }

        /// <summary>설정한 객체 종류·레이어로 선택하게 한다. 취소하면 null.</summary>
        public static ObjectId[] Select(ObjectTypeSettings types, bool layerFilter, string layers, string message)
        {
            var tv = new List<TypedValue> { new TypedValue((int)DxfCode.Start, types.DxfTypes()) };
            if (layerFilter && !string.IsNullOrWhiteSpace(layers))
                tv.Add(new TypedValue((int)DxfCode.LayerName, string.Join(",", layers.Split(',').Select(l => l.Trim()))));
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n" + message }, new SelectionFilter(tv.ToArray()));
            return r.Status == PromptStatus.OK ? r.Value.GetObjectIds() : null;
        }

        /// <summary>객체들의 점(과 선이면 브레이크 라인 후보)을 모은다</summary>
        public void Collect(Transaction tr, IEnumerable<ObjectId> ids, bool excludeZero, bool breakFromLines)
        {
            foreach (var id in ids)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null) continue;
                var verts = Vertices(ent, tr, out bool isLine, out bool closed);
                if (verts.Count == 0) continue;
                Objects++;
                int prev = -1, first = -1;
                foreach (var p in verts)
                {
                    if (excludeZero && p.Z <= 0) { prev = -1; continue; }
                    int i = Points.Count;
                    Points.Add((p.X, p.Y, p.Z));
                    if (first == -1) first = i;
                    if (breakFromLines && isLine && prev >= 0) Breaklines.Add((prev, i));
                    prev = i;
                }
                if (breakFromLines && isLine && closed && prev >= 0 && first >= 0 && prev != first) Breaklines.Add((prev, first));
            }
        }

        /// <summary>브레이크 라인만 따로 고른 선에서 (점도 함께 넣는다)</summary>
        public void CollectBreaklines(Transaction tr, IEnumerable<ObjectId> ids, bool excludeZero)
        {
            foreach (var id in ids)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null) continue;
                var verts = Vertices(ent, tr, out bool isLine, out bool closed);
                if (!isLine) continue;
                int prev = -1, first = -1;
                foreach (var p in verts)
                {
                    if (excludeZero && p.Z <= 0) { prev = -1; continue; }
                    int i = Points.Count;
                    Points.Add((p.X, p.Y, p.Z));
                    if (first == -1) first = i;
                    if (prev >= 0) Breaklines.Add((prev, i));
                    prev = i;
                }
                if (closed && prev >= 0 && first >= 0 && prev != first) Breaklines.Add((prev, first));
            }
        }

        /// <summary>객체의 3D 꼭짓점. 폴리선 호는 잘게 나눈다.</summary>
        public static List<Point3d> Vertices(Entity ent, Transaction tr, out bool isLine, out bool closed)
        {
            var pts = new List<Point3d>();
            isLine = false; closed = false;
            switch (ent)
            {
                case DBPoint pt: pts.Add(pt.Position); break;
                case BlockReference br: pts.Add(br.Position); break;
                case Line ln: isLine = true; pts.Add(ln.StartPoint); pts.Add(ln.EndPoint); break;
                case Polyline pl:
                    isLine = true; closed = pl.Closed;
                    for (int i = 0; i < pl.NumberOfVertices; i++)
                    {
                        var p = pl.GetPoint3dAt(i);
                        pts.Add(p);
                        double bulge = pl.GetBulgeAt(i);
                        if (Math.Abs(bulge) > 1e-9 && (i < pl.NumberOfVertices - 1 || pl.Closed))
                        {
                            var arc = pl.GetArcSegmentAt(i);
                            int n = Math.Max(2, (int)Math.Ceiling(Math.Abs(4 * Math.Atan(bulge)) / (Math.PI / 18)));
                            for (int k = 1; k < n; k++)
                                pts.Add(arc.EvaluatePoint(arc.GetParameterOf(arc.StartPoint) + (arc.GetParameterOf(arc.EndPoint) - arc.GetParameterOf(arc.StartPoint)) * k / n));
                        }
                    }
                    break;
                case Polyline2d p2:
                    isLine = true; closed = p2.Closed;
                    foreach (ObjectId vid in p2)
                    {
                        var v = (Vertex2d)tr.GetObject(vid, OpenMode.ForRead);
                        if (v.VertexType != Vertex2dType.SplineControlVertex) pts.Add(new Point3d(v.Position.X, v.Position.Y, p2.Elevation));
                    }
                    break;
                case Polyline3d p3:
                    isLine = true; closed = p3.Closed;
                    foreach (ObjectId vid in p3)
                    {
                        var v = (PolylineVertex3d)tr.GetObject(vid, OpenMode.ForRead);
                        if (v.VertexType != Vertex3dType.ControlVertex) pts.Add(v.Position);
                    }
                    break;
            }
            return pts;
        }

        /// <summary>점·브레이크 라인으로 삼각망을 만들고, 설정에 따라 외측을 정리한다</summary>
        public Tin BuildTin(TerrainSourceSettings s)
        {
            var tin = Tin.Build(Points, Breaklines);
            if (s.RemoveOuter && tin.TriangleCount > 0)
                tin.PeelOuter(tin.MedianEdge() * OuterFactor(s.OuterDegree));
            return tin;
        }

        /// <summary>정도 1 → 중간 변 길이의 10배보다 긴 바깥 변만, 5 → 2배보다 긴 바깥 변까지 걷어낸다</summary>
        public static double OuterFactor(double degree) => 12 - 2 * Math.Max(1, Math.Min(5, degree));

        /// <summary>선택한 3D면으로 삼각망 (사각 3D면은 두 삼각형으로)</summary>
        public static Tin FromFaces(Transaction tr, IEnumerable<ObjectId> ids)
        {
            var tris = new List<((double, double, double), (double, double, double), (double, double, double))>();
            foreach (var id in ids)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is Face f)) continue;
                var v = Enumerable.Range(0, 4).Select(i => f.GetVertexAt((short)i)).Select(p => (p.X, p.Y, p.Z)).ToList();
                tris.Add((v[0], v[1], v[2]));
                if (v[3] != v[2] && v[3] != v[0]) tris.Add((v[0], v[2], v[3]));
            }
            return Tin.FromTriangles(tris);
        }

        /// <summary>현재 공간의 모든 3D면</summary>
        public static List<ObjectId> AllFaces(Transaction tr)
        {
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
            var cls = Autodesk.AutoCAD.Runtime.RXObject.GetClass(typeof(Face));
            return space.Cast<ObjectId>().Where(id => id.ObjectClass == cls).ToList();
        }

        public static ObjectId[] SelectFaces(string message)
        {
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n" + message },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "3DFACE") }));
            return r.Status == PromptStatus.OK ? r.Value.GetObjectIds() : null;
        }
    }
}

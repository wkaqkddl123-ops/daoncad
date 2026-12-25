using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.Civil.Terrain;
using System.Windows.Controls;
using W = System.Windows;
using WM = System.Windows.Media;
using W3 = System.Windows.Media.Media3D;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.TerrainMeshViewerCommands))]

namespace DaonCad.Civil.Survey
{
    /// <summary>
    /// 지형 메시 3D 뷰어 (DS010).
    /// 지표면(3D면 삼각망)을 WPF 3D로 대화형 탐색(마우스 드래그 회전, 휠 줌)한다.
    /// </summary>
    public sealed class TerrainMeshViewerCommands
    {
        [CommandMethod("DAONCAD", "DS010", CommandFlags.Modal)]
        public void View3d()
        {
            if (Acad.IsConsole) { Acad.Write("\n3D 뷰어는 화면 세션에서만 사용할 수 있습니다."); return; }
            ObjectId[] ids;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                ids = TerrainSource.SelectFaces("지표면 삼각망(3D면) 선택: ");
                if (ids == null) { global::DaonCad.Core.AnnotationFont.Commit(tr); return; }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Tin tin;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                tin = TerrainSource.FromFaces(tr, ids);
            if (tin.PointCount < 3 || tin.TriangleCount == 0) { Acad.Write("\n삼각망 꼭짓점이 없습니다."); return; }

            // WPF 스레드 컨텍스트에서 창 표시
            var viewer = new TerrainMeshViewer(tin);
            viewer.ShowDialog();
        }
    }

    /// <summary>WPF 3D 지형 메시 뷰어 창.</summary>
    public sealed class TerrainMeshViewer : W.Window
    {
        private readonly Viewport3D _vp = new Viewport3D();
        private readonly W3.PerspectiveCamera _cam = new W3.PerspectiveCamera { FieldOfView = 50 };
        private W3.Point3D _ctr;
        private double _yaw = -60, _pitch = 30, _dist = 1;
        private W.Point _last;
        private bool _drag;
        private readonly W3.ScaleTransform3D _zScale = new W3.ScaleTransform3D(1, 1, 1);
        private string _baseTitle;
        private double _dist0;

        private void SetZ(double k)
        {
            k = Math.Max(0.1, Math.Min(50, k));
            _zScale.ScaleZ = k;
            Title = _baseTitle + (Math.Abs(k - 1) > 1e-6 ? $"  [높이 ×{k:0.##}]" : "");
        }

        public TerrainMeshViewer(Tin tin)
        {
            Title = "다온CAD — 지형 메시 3D 뷰어";
            Width = 920; Height = 660;
            WindowStartupLocation = W.WindowStartupLocation.CenterScreen;
            Background = WM.Brushes.White;
            ResizeMode = W.ResizeMode.CanResize;

            // WPF 3D는 단정밀도로 그리므로 측량 좌표(수십만 m)를 그대로 쓰면 떨린다 → 중심을 원점으로 옮긴다
            double minZ = double.MaxValue, maxZ = double.MinValue, sx0 = 0, sy0 = 0;
            for (int i = 0; i < tin.PointCount; i++) { sx0 += tin.X[i]; sy0 += tin.Y[i]; minZ = Math.Min(minZ, tin.Z[i]); maxZ = Math.Max(maxZ, tin.Z[i]); }
            sx0 /= Math.Max(1, tin.PointCount); sy0 /= Math.Max(1, tin.PointCount);
            double z0 = (minZ + maxZ) / 2;
            var pts = new List<W3.Point3D>();
            for (int i = 0; i < tin.PointCount; i++) pts.Add(new W3.Point3D(tin.X[i] - sx0, tin.Y[i] - sy0, tin.Z[i] - z0));
            minZ -= z0; maxZ -= z0;

            var geo = new W3.MeshGeometry3D();
            var vert = new List<int>(tin.TriangleCount * 3);
            foreach (var (a, b, c) in tin.Faces())
            {
                if (a < 0 || b < 0 || c < 0 || a >= pts.Count || b >= pts.Count || c >= pts.Count) continue;
                vert.Add(a); vert.Add(b); vert.Add(c);
            }
            geo.Positions = ToCollection(pts);
            for (int i = 0; i < pts.Count; i++)
                geo.TextureCoordinates.Add(new W.Point(0, (pts[i].Z - minZ) / Math.Max(1e-9, maxZ - minZ)));
            geo.TriangleIndices = ToIntCollection(vert);
            geo.Normals = null;   // WPF가 계산 안 하므로, 평균색 렌더용(계산 생략, 단일광도 약함)

            _ctr = Center(pts);
            _dist = Span(pts) * 1.9 + 1e-3;

            var group = new W3.Model3DGroup();
            group.Children.Add(new W3.AmbientLight(WM.Color.FromRgb(70, 70, 70)));
            group.Children.Add(new W3.DirectionalLight(WM.Color.FromRgb(255, 255, 255), new W3.Vector3D(-0.5, -0.6, -1)));
            var mat = new W3.DiffuseMaterial(ElevationBrush());
            group.Children.Add(new W3.GeometryModel3D(geo, mat) { BackMaterial = mat, Transform = _zScale });

            _vp.Children.Add(new W3.ModelVisual3D { Content = group });
            _vp.Camera = _cam;

            _vp.MouseDown += (s, e) => { _drag = true; _last = e.GetPosition(_vp); _vp.CaptureMouse(); };
            _vp.MouseUp += (s, e) => { _drag = false; _vp.ReleaseMouseCapture(); };
            _vp.MouseMove += (s, e) =>
            {
                if (!_drag) return;
                var p = e.GetPosition(_vp);
                double dx = p.X - _last.X, dy = p.Y - _last.Y;
                _last = p;
                _yaw -= dx * 0.35;
                _pitch = Math.Max(-85, Math.Min(85, _pitch + dy * 0.35));
                UpdateCamera();
            };
            _vp.MouseWheel += (s, e) => { _dist *= e.Delta > 0 ? 0.88 : 1.12; UpdateCamera(); };

            Content = _vp;
            _baseTitle = Title + $"  (끌기: 회전 · 휠: 확대 · PgUp/PgDn: 높이 과장 · Home: 처음 · Esc: 닫기)  EL {minZ + z0:F1}~{maxZ + z0:F1}";
            Title = _baseTitle;
            KeyDown += (s, e) =>
            {
                if (e.Key == W.Input.Key.Escape) Close();
                else if (e.Key == W.Input.Key.PageUp) SetZ(_zScale.ScaleZ * 1.5);
                else if (e.Key == W.Input.Key.PageDown) SetZ(_zScale.ScaleZ / 1.5);
                else if (e.Key == W.Input.Key.Home) { SetZ(1); _yaw = -60; _pitch = 30; _dist = _dist0; UpdateCamera(); }
            };
            _dist0 = _dist;
            UpdateCamera();
        }

        private static WM.Brush ElevationBrush()
        {
            var g = new WM.LinearGradientBrush();
            g.StartPoint = new W.Point(0, 0); g.EndPoint = new W.Point(0, 1);
            g.GradientStops.Add(new WM.GradientStop(WM.Color.FromRgb(0x2E, 0x7D, 0x32), 0.0));
            g.GradientStops.Add(new WM.GradientStop(WM.Color.FromRgb(0x66, 0x99, 0x33), 0.35));
            g.GradientStops.Add(new WM.GradientStop(WM.Color.FromRgb(0xC8, 0x9B, 0x52), 0.7));
            g.GradientStops.Add(new WM.GradientStop(WM.Color.FromRgb(0xF5, 0xF5, 0xF5), 1.0));
            return g;
        }

        private void UpdateCamera()
        {
            double cy = Math.Cos(_pitch * Math.PI / 180), sy = Math.Sin(_pitch * Math.PI / 180);
            double cx = Math.Cos(_yaw * Math.PI / 180), sx = Math.Sin(_yaw * Math.PI / 180);
            double px = cx * cy, py = sx * cy, pz = sy;
            var pos = new W3.Point3D(_ctr.X + px * _dist, _ctr.Y + py * _dist, _ctr.Z + pz * _dist);
            _cam.Position = pos;
            _cam.LookDirection = new W3.Vector3D(_ctr.X - pos.X, _ctr.Y - pos.Y, _ctr.Z - pos.Z);
            _cam.UpDirection = new W3.Vector3D(0, 0, 1);
        }

        private static W3.Point3DCollection ToCollection(List<W3.Point3D> pts)
        {
            var c = new W3.Point3DCollection();
            foreach (var p in pts) c.Add(p);
            return c;
        }
        private static WM.Int32Collection ToIntCollection(List<int> v)
        {
            var c = new WM.Int32Collection();
            foreach (var i in v) c.Add(i);
            return c;
        }
        private static W3.Point3D Center(List<W3.Point3D> pts)
        {
            double x = 0, y = 0, z = 0; foreach (var p in pts) { x += p.X; y += p.Y; z += p.Z; }
            int n = Math.Max(1, pts.Count); return new W3.Point3D(x / n, y / n, z / n);
        }
        private static double Span(List<W3.Point3D> pts)
        {
            double x0 = double.MaxValue, x1 = double.MinValue, y0 = double.MaxValue, y1 = double.MinValue;
            foreach (var p in pts) { if (p.X < x0) x0 = p.X; if (p.X > x1) x1 = p.X; if (p.Y < y0) y0 = p.Y; if (p.Y > y1) y1 = p.Y; }
            return Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
        }
    }
}

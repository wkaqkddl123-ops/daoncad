using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Terrain.PlanSlopeSurfaceCommands))]

namespace DaonCad.Civil.Terrain
{
    public enum PlanSlopeSide
    {
        [Label("양쪽")] Both,
        [Label("좌측만")] Left,
        [Label("우측만")] Right
    }

    public sealed class PlanSlopeSurfaceSettings
    {
        [Setting("사면비 1 : N", "사면", Tip = "수직 1 : 수평 N. 예: 1:1.5이면 1.5 입력")]
        public double HorizontalPerVertical { get; set; } = 1.5;

        [Setting("사면 생성 간격 (m)", "사면")]
        public double SampleInterval { get; set; } = 5.0;

        [Setting("최대 사면 탐색거리 (m)", "사면")]
        public double MaxSearchDistance { get; set; } = 100.0;

        [Setting("생성 방향", "사면", Radio = true)]
        public PlanSlopeSide Side { get; set; } = PlanSlopeSide.Both;

        [Setting("3D 사면 면(3DFACE) 생성", "출력")]
        public bool CreateFaces { get; set; } = true;

        [Setting("사면선 생성", "출력")]
        public bool CreateSlopeLines { get; set; } = true;

        [Setting("절토/성토 구분 문자", "출력")]
        public bool CreateLabels { get; set; } = true;

        [Setting("문자 높이", "출력", EnableIf = "CreateLabels")]
        public double TextHeight { get; set; } = 1.8;

        [Setting("레이어 접두어", "레이어 및 색상")]
        public string LayerPrefix { get; set; } = "DC-계획사면";
    }

    /// <summary>고도값이 있는 계획선에서 기존 TIN 지표면까지 절토/성토 사면을 자동으로 접속한다.</summary>
    public sealed class PlanSlopeSurfaceCommands
    {
        private sealed class SlopeHit
        {
            public Point3d Top;
            public Point3d Toe;
            public bool IsFill;
        }

        [CommandMethod("DAONCAD", "PLANSLOPESURF", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "SLSURF", CommandFlags.Modal)]
        public void CreatePlanSlopeSurface()
        {
            const string code = "PLANSLOPESURF";
            var s = SettingsStore.Load<PlanSlopeSurfaceSettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "계획사면 Surface 생성",
                "고도값이 있는 계획 3D 폴리선을 기준으로 기존 TIN/3DFACE 지표면과 교차하는 절토·성토 사면선을 찾고 3D 사면 면을 생성합니다.",
                s, new[] { new DialogAction("go", "생성") }) == null) return;

            if (s.HorizontalPerVertical <= 0 || s.SampleInterval <= 0 || s.MaxSearchDistance <= 0)
            {
                Acad.Write("\n사면비·간격·최대 탐색거리는 0보다 커야 합니다.");
                return;
            }

            var groundIds = TerrainSource.Select(new ObjectTypeSettings { UsePolyline3d = true, UsePoint = true, UseFace = true }, false, "",
                "기존 지표면 객체(TIN/3DFACE/점군) 선택: ");
            if (groundIds == null || groundIds.Length == 0) return;

            var option = new PromptEntityOptions("\n계획고가 있는 3D 폴리선/선 선택: ");
            option.SetRejectMessage("\n선 또는 폴리선을 선택하세요.");
            option.AddAllowedClass(typeof(Curve), false);
            var selected = Acad.Ed.GetEntity(option);
            if (selected.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var tin = Terrain3DCommands.LoadOrBuildTin(tr, groundIds);
                var plan = tr.GetObject(selected.ObjectId, OpenMode.ForRead) as Curve;
                if (tin == null || tin.PointCount < 3 || plan == null) { Acad.Write("\n유효한 지표면 또는 계획선을 찾지 못했습니다."); return; }
                double length;
                try { length = plan.GetDistanceAtParameter(plan.EndParam); }
                catch { Acad.Write("\n계획선 길이를 읽을 수 없습니다."); return; }
                if (length < 0.001) { Acad.Write("\n계획선 길이가 너무 짧습니다."); return; }

                var left = new List<SlopeHit>();
                var right = new List<SlopeHit>();
                int steps = Math.Max(1, (int)Math.Ceiling(length / s.SampleInterval));
                for (int i = 0; i <= steps; i++)
                {
                    double station = length * i / steps;
                    Point3d p;
                    Vector3d tangent;
                    try
                    {
                        p = plan.GetPointAtDist(station);
                        tangent = plan.GetFirstDerivative(plan.GetParameterAtPoint(p));
                    }
                    catch { continue; }
                    var flat = new Vector3d(tangent.X, tangent.Y, 0);
                    if (flat.Length < 1e-8) continue;
                    flat = flat.GetNormal();
                    var normal = new Vector3d(-flat.Y, flat.X, 0);
                    if (s.Side != PlanSlopeSide.Right)
                    {
                        var hit = FindGroundHit(tin, p, normal, s.HorizontalPerVertical, s.MaxSearchDistance);
                        if (hit != null) left.Add(hit);
                    }
                    if (s.Side != PlanSlopeSide.Left)
                    {
                        var hit = FindGroundHit(tin, p, -normal, s.HorizontalPerVertical, s.MaxSearchDistance);
                        if (hit != null) right.Add(hit);
                    }
                }

                string fillLayer = s.LayerPrefix + "-성토";
                string cutLayer = s.LayerPrefix + "-절토";
                Acad.EnsureLayer(tr, fillLayer, 3);
                Acad.EnsureLayer(tr, cutLayer, 1);
                int made = DrawHits(tr, left, s, fillLayer, cutLayer) + DrawHits(tr, right, s, fillLayer, cutLayer);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n[계획사면 Surface] 사면 접속 {made:N0}개 (좌측 {left.Count:N0}, 우측 {right.Count:N0}) / 성토=녹색, 절토=빨강");
            }
        }

        private static SlopeHit FindGroundHit(Tin tin, Point3d top, Vector3d dir, double horizontalPerVertical, double maxDistance)
        {
            const double step = 0.5;
            double? firstGround = tin.ZAt(top.X, top.Y);
            if (!firstGround.HasValue) return null;
            bool fill = top.Z >= firstGround.Value;
            double sign = fill ? -1.0 : 1.0;
            double prevD = 0;
            double prev = top.Z - firstGround.Value;

            for (double d = step; d <= maxDistance + 1e-7; d += step)
            {
                double x = top.X + dir.X * d;
                double y = top.Y + dir.Y * d;
                double? ground = tin.ZAt(x, y);
                if (!ground.HasValue) continue;
                double design = top.Z + sign * d / horizontalPerVertical;
                double diff = design - ground.Value;
                if ((prev >= 0 && diff <= 0) || (prev <= 0 && diff >= 0))
                {
                    double ratio = Math.Abs(prev - diff) < 1e-12 ? 0 : Math.Max(0, Math.Min(1, Math.Abs(prev) / Math.Abs(prev - diff)));
                    double hitD = prevD + (d - prevD) * ratio;
                    double hx = top.X + dir.X * hitD;
                    double hy = top.Y + dir.Y * hitD;
                    double hz = tin.ZAt(hx, hy) ?? (top.Z + sign * hitD / horizontalPerVertical);
                    return new SlopeHit { Top = top, Toe = new Point3d(hx, hy, hz), IsFill = fill };
                }
                prevD = d;
                prev = diff;
            }
            return null;
        }

        private static int DrawHits(Transaction tr, List<SlopeHit> hits, PlanSlopeSurfaceSettings s, string fillLayer, string cutLayer)
        {
            int made = 0;
            foreach (var hit in hits)
            {
                string layer = hit.IsFill ? fillLayer : cutLayer;
                short color = hit.IsFill ? (short)3 : (short)1;
                if (s.CreateSlopeLines)
                    Acad.Add(tr, new Line(hit.Top, hit.Toe) { Layer = layer, Color = Color.FromColorIndex(ColorMethod.ByAci, color) });
                if (s.CreateLabels)
                {
                    var mid = new Point3d((hit.Top.X + hit.Toe.X) / 2, (hit.Top.Y + hit.Toe.Y) / 2, (hit.Top.Z + hit.Toe.Z) / 2);
                    Acad.Add(tr, new DBText { TextString = hit.IsFill ? "성토" : "절토", Position = mid, Height = s.TextHeight, Layer = layer, Color = Color.FromColorIndex(ColorMethod.ByAci, color) });
                }
                made++;
            }
            if (s.CreateFaces)
                for (int i = 0; i + 1 < hits.Count; i++)
                {
                    var a = hits[i]; var b = hits[i + 1];
                    if (a.IsFill != b.IsFill) continue;
                    string layer = a.IsFill ? fillLayer : cutLayer;
                    short color = a.IsFill ? (short)3 : (short)1;
                    Acad.Add(tr, new Face(a.Top, b.Top, b.Toe, a.Toe, true, true, true, true)
                    { Layer = layer, Color = Color.FromColorIndex(ColorMethod.ByAci, color) });
                }
            return made;
        }
    }
}

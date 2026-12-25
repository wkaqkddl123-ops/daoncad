using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Terrain.Terrain3DCommands))]

namespace DaonCad.Civil.Terrain
{
    // ── 1. 드론 정사영상 3D 지형 텍스처 / 메쉬 설정 ──────────────────

    public sealed class ImgOverlaySettings
    {
        [Setting("격자 3D면 메쉬 생성", "설정")]
        public bool CreateMeshGrid { get; set; } = true;

        [Setting("메쉬 격자 간격 (m)", "설정")]
        public double MeshGridSize { get; set; } = 5.0;

        [Setting("텍스처 재질 적용", "설정")]
        public bool ApplyMaterial { get; set; } = true;

        [Setting("레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-3D지형영상";

        [Setting("색상 (ACI, 256=ByLayer)", "레이어 및 색상")]
        public int Color { get; set; } = 256;
    }

    // ── 2. 2D 객체 3D 지형 투영 밀착 설정 ────────────────────────

    public sealed class ClampToGroundSettings
    {
        [Setting("중간 절점 분할 간격 (m, 0=정점만)", "설정", Tip = "작을수록 지형 굴곡을 더 정밀하게 따라갑니다")]
        public double SampleStep { get; set; } = 2.0;

        [Setting("지반고 기준 높이 오프셋 (m)", "설정", Tip = "+Z 방향 오프셋 (기초/구조물 여유고)")]
        public double OffsetZ { get; set; } = 0.0;

        [Setting("원본 2D 객체 유지", "설정")]
        public bool KeepOriginal { get; set; } = true;

        [Setting("3D 폴리선 레이어", "레이어 및 색상", Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-3D투영선";

        [Setting("색상 (ACI, 256=ByLayer)", "레이어 및 색상")]
        public int Color { get; set; } = 3;
    }

    // ── 3. 태양광 모듈 속성블록 고도 주입 설정 ──────────────────

    public sealed class AttbElevSettings
    {
        [Setting("블록 삽입점 Z값 이동", "설정")]
        public bool MoveBlockZ { get; set; } = true;

        [Setting("지반고 기준 높이 오프셋 (m)", "설정", Tip = "모듈 기둥/기초 상단 높이")]
        public double OffsetZ { get; set; } = 0.5;

        [Setting("속성 태그 값 갱신", "속성 태그")]
        public bool UpdateAttribute { get; set; } = true;

        [Setting("대상 속성 태그 (쉼표 구분)", "속성 태그", Tip = "ELEV, EL, GH, FH, Z, 표고 등")]
        public string AttributeTags { get; set; } = "ELEV,EL,GH,FH,Z,표고,높이,고도";

        [Setting("표고 문자 머리말", "속성 태그")]
        public string Prefix { get; set; } = "EL.";

        [Setting("소수점 자리수", "속성 태그")]
        public int Decimals { get; set; } = 3;
    }

    /// <summary>
    /// 드론 3D 지형 연동 명령어:
    /// 1. : 드론 정사영상 3D 지형 텍스처 오버레이 / 메쉬
    /// 2. (CURVE2G): 2D 선·폴리선 3D 지형 투영 밀착
    /// 3. (PVBLKELEV): 태양광 모듈 속성블록 지표면 고도 자동 주입
    /// </summary>
    public sealed class Terrain3DCommands
    {
        // ── 1. : 드론 정사영상 3D 지형 텍스처 / 메쉬 ───────────────────

        [CommandMethod("DAONCAD", "IMGSURF", CommandFlags.Modal)]
        public void ImageOverlay()
        {
            const string code = "IMGSURF";
            var s = SettingsStore.Load<ImgOverlaySettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "드론 정사영상 3D 지형 오버레이",
                "드론 정사영상(항공사진)과 지반 3D 메쉬를 연동하여 3D 지형 모델 및 텍스처 메쉬를 생성합니다.",
                s, new[] { new DialogAction("go", "실행") }) == null) return;

            // 1. 드론 정사영상 선택
            var optImg = new PromptEntityOptions("\n도면 내 드론 정사영상(RasterImage) 선택: ");
            optImg.SetRejectMessage("\nRasterImage 객체를 선택하세요.");
            optImg.AddAllowedClass(typeof(RasterImage), exactMatch: false);
            var resImg = Acad.Ed.GetEntity(optImg);
            if (resImg.Status != PromptStatus.OK) return;

            // 2. 3D 지형 객체 선택 (3DFace, Point, Polyline 등)
            var ids = TerrainSource.Select(new ObjectTypeSettings { UsePolyline3d = true, UsePoint = true, UseFace = true }, false, "", "지형 객체(3DFace, TIN, 점군 등) 선택: ");
            if (ids == null || ids.Length == 0) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var img = (RasterImage)tr.GetObject(resImg.ObjectId, OpenMode.ForRead);
                var bounds = ExtractImageBounds(img, tr);

                var tin = LoadOrBuildTin(tr, ids);
                if (tin == null || tin.PointCount < 3) { Acad.Write("\n유효한 3D 지형 점이 부족합니다."); return; }

                Acad.EnsureLayer(tr, s.Layer, (short)s.Color);

                // 3D 메쉬 그리드 생성
                if (s.CreateMeshGrid)
                {
                    double gs = Math.Max(0.5, s.MeshGridSize);
                    int nx = (int)Math.Ceiling(bounds.Width / gs);
                    int ny = (int)Math.Ceiling(bounds.Height / gs);
                    int count = 0;
                    if ((long)nx * ny > 200000)
                    {
                        var go = Acad.AskYesNo($"격자 {nx:N0}×{ny:N0} = {(long)nx * ny:N0}칸입니다. 도면이 무거워질 수 있습니다. 계속할까요? (격자 간격을 키우면 줄어듭니다)", false);
                        if (go != true) return;
                    }

                    for (int ix = 0; ix < nx; ix++)
                    {
                        for (int iy = 0; iy < ny; iy++)
                        {
                            double x1 = bounds.X0 + bounds.Udx * (ix * gs) + bounds.Vdx * (iy * gs);
                            double y1 = bounds.Y0 + bounds.Udy * (ix * gs) + bounds.Vdy * (iy * gs);

                            double x2 = bounds.X0 + bounds.Udx * ((ix + 1) * gs) + bounds.Vdx * (iy * gs);
                            double y2 = bounds.Y0 + bounds.Udy * ((ix + 1) * gs) + bounds.Vdy * (iy * gs);

                            double x3 = bounds.X0 + bounds.Udx * ((ix + 1) * gs) + bounds.Vdx * ((iy + 1) * gs);
                            double y3 = bounds.Y0 + bounds.Udy * ((ix + 1) * gs) + bounds.Vdy * ((iy + 1) * gs);

                            double x4 = bounds.X0 + bounds.Udx * (ix * gs) + bounds.Vdx * ((iy + 1) * gs);
                            double y4 = bounds.Y0 + bounds.Udy * (ix * gs) + bounds.Vdy * ((iy + 1) * gs);

                            double? z1 = tin.ZAt(x1, y1);
                            double? z2 = tin.ZAt(x2, y2);
                            double? z3 = tin.ZAt(x3, y3);
                            double? z4 = tin.ZAt(x4, y4);

                            if (!z1.HasValue || !z2.HasValue || !z3.HasValue || !z4.HasValue) continue;

                            // 4각 3D Face 작도
                            var f1 = new Face(new Point3d(x1, y1, z1.Value), new Point3d(x2, y2, z2.Value), new Point3d(x3, y3, z3.Value), new Point3d(x4, y4, z4.Value), true, true, true, true)
                            {
                                Layer = s.Layer
                            };
                            TinCommands.Colorize(f1, s.Color);
                            Acad.Add(tr, f1);
                            count++;
                        }
                    }
                    Acad.Write($"\n드론 정사영상 3D 지형 메쉬 {count}면을 생성했습니다. (격자 {gs:0.#}m)");
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        private static Terrain3DMath.ImageBounds ExtractImageBounds(RasterImage img, Transaction tr)
        {
            var cs = img.Orientation;
            var p0 = cs.Origin;
            var uVec = cs.Xaxis;
            var vVec = cs.Yaxis;
            double w = uVec.Length;
            double h = vVec.Length;
            var uDir = w > 1e-9 ? uVec / w : new Vector3d(1, 0, 0);
            var vDir = h > 1e-9 ? vVec / h : new Vector3d(0, 1, 0);

            string path = "";
            try
            {
                var def = (RasterImageDef)tr.GetObject(img.ImageDefId, OpenMode.ForRead);
                path = def.ActiveFileName;
            }
            catch (System.Exception) { }

            return new Terrain3DMath.ImageBounds
            {
                X0 = p0.X,
                Y0 = p0.Y,
                Udx = uDir.X,
                Udy = uDir.Y,
                Vdx = vDir.X,
                Vdy = vDir.Y,
                Width = w,
                Height = h,
                FilePath = path
            };
        }

        // ── 2. : 2D 객체 3D 지형 투영 밀착 ─────────────────────────

        [CommandMethod("DAONCAD", "CURVE2G", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ClampToGround()
        {
            const string code = "CURVE2G";
            var s = SettingsStore.Load<ClampToGroundSettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "2D 객체 3D 지형 투영 밀착",
                "2D 선, 폴리선, 모듈 어레이 경계선을 3D 지형면 고도에 맞춰 3D 폴리선으로 자동 밀착 투영합니다.",
                s, new[] { new DialogAction("go", "실행") }) == null) return;

            // 1. 지형 객체 선택
            var surfIds = TerrainSource.Select(new ObjectTypeSettings { UsePolyline3d = true, UsePoint = true, UseFace = true }, false, "", "지형 객체(TIN/3DFace/점군) 선택: ");
            if (surfIds == null || surfIds.Length == 0) return;

            // 2. 투영할 2D 선/폴리선 객체 선택
            var opt = new PromptSelectionOptions { MessageForAdding = "\n3D 지형에 투영 밀착할 2D 선·폴리선·호·원·스플라인 객체 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE,ARC,CIRCLE,SPLINE,ELLIPSE") });
            var res = Acad.Ed.GetSelection(opt, filter);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var tin = LoadOrBuildTin(tr, surfIds);
                if (tin == null || tin.PointCount < 3) { Acad.Write("\n유효한 3D 지형 점이 부족합니다."); return; }

                Acad.EnsureLayer(tr, s.Layer, (short)s.Color);
                int count = 0;

                foreach (var id in res.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var pts2d = Extract2DPoints(ent, tr, out bool closed);
                    if (pts2d.Count < 2) continue;

                    var pts3d = Terrain3DMath.ClampToGround(pts2d, tin, s.SampleStep, s.OffsetZ);
                    if (pts3d.Count < 2) continue;

                    var ptCol = new Point3dCollection();
                    foreach (var p in pts3d) ptCol.Add(new Point3d(p.x, p.y, p.z));

                    var pl3d = new Polyline3d(Poly3dType.SimplePoly, ptCol, closed)
                    {
                        Layer = s.Layer
                    };
                    TinCommands.Colorize(pl3d, s.Color);
                    Acad.Add(tr, pl3d);
                    count++;

                    if (!s.KeepOriginal)
                    {
                        ent.UpgradeOpen();
                        ent.Erase();
                    }
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n2D 객체 {count}개를 3D 지형면에 투영 밀착했습니다. (레이어: {s.Layer})");
            }
        }

        private static List<(double x, double y)> Extract2DPoints(Entity ent, Transaction tr, out bool closed)
        {
            var pts = new List<(double x, double y)>();
            closed = false;
            switch (ent)
            {
                case Line ln:
                    pts.Add((ln.StartPoint.X, ln.StartPoint.Y));
                    pts.Add((ln.EndPoint.X, ln.EndPoint.Y));
                    break;
                case Polyline pl:
                    closed = pl.Closed;
                    for (int i = 0; i < pl.NumberOfVertices; i++)
                    {
                        var p = pl.GetPoint2dAt(i);
                        pts.Add((p.X, p.Y));
                        // 호(벌지) 구간은 잘게 나눠 곡선을 따라가게 한다
                        bool hasNext = i + 1 < pl.NumberOfVertices || pl.Closed;
                        if (hasNext && Math.Abs(pl.GetBulgeAt(i)) > 1e-9)
                        {
                            double d0 = pl.GetDistanceAtParameter(i);
                            double d1 = i + 1 < pl.NumberOfVertices ? pl.GetDistanceAtParameter(i + 1) : pl.GetDistanceAtParameter(pl.EndParam);
                            int n = Math.Max(4, Math.Min(200, (int)Math.Ceiling((d1 - d0) / 1.0)));
                            for (int k = 1; k < n; k++)
                            {
                                var q = pl.GetPointAtDist(d0 + (d1 - d0) * k / n);
                                pts.Add((q.X, q.Y));
                            }
                        }
                    }
                    break;
                case Polyline2d p2:
                    closed = p2.Closed;
                    foreach (ObjectId vid in p2)
                    {
                        var v = (Vertex2d)tr.GetObject(vid, OpenMode.ForRead);
                        pts.Add((v.Position.X, v.Position.Y));
                    }
                    break;
                case Curve c:
                    // 호·원·스플라인·타원: 길이를 따라 1 도면단위(최소 16, 최대 500 등분)
                    try
                    {
                        closed = c.Closed;
                        double len = c.GetDistanceAtParameter(c.EndParam);
                        int n = Math.Max(16, Math.Min(500, (int)Math.Ceiling(len / 1.0)));
                        int last = closed ? n - 1 : n;
                        for (int k = 0; k <= last; k++)
                        {
                            var q = c.GetPointAtDist(Math.Min(len, len * k / n));
                            pts.Add((q.X, q.Y));
                        }
                    }
                    catch (System.Exception) { }
                    break;
            }
            return pts;
        }

        // ── 3. : 태양광 모듈 속성블록 고도 주입 ────────────────────

        [CommandMethod("DAONCAD", "PVBLKELEV", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void AttributeElevation()
        {
            const string code = "PVBLKELEV";
            var s = SettingsStore.Load<AttbElevSettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "태양광 모듈 속성블록 고도 자동 주입",
                "3D 지반면을 기준으로 평면 배치된 태양광 모듈 블록의 Z고도 이동 및 속성 태그(ELEV/EL/GH)를 일괄 업데이트합니다.",
                s, new[] { new DialogAction("go", "실행") }) == null) return;

            // 1. 지형 객체 선택
            var surfIds = TerrainSource.Select(new ObjectTypeSettings { UsePolyline3d = true, UsePoint = true, UseFace = true }, false, "", "지형 객체(TIN/3DFace/점군) 선택: ");
            if (surfIds == null || surfIds.Length == 0) return;

            // 2. 모듈 블록 선택
            var opt = new PromptSelectionOptions { MessageForAdding = "\n고도를 주입할 태양광 모듈 블록들 선택: " };
            var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "INSERT") });
            var res = Acad.Ed.GetSelection(opt, filter);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var tin = LoadOrBuildTin(tr, surfIds);
                if (tin == null || tin.PointCount < 3) { Acad.Write("\n유효한 3D 지형 점이 부족합니다."); return; }

                var targetTags = new HashSet<string>(
                    (s.AttributeTags ?? "").Split(',').Select(t => t.Trim().ToUpperInvariant()).Where(t => t.Length > 0));

                int updatedCount = 0;
                int movedCount = 0;
                int outside = 0, noTag = 0;
                var zVals = new List<double>();

                foreach (var id in res.Value.GetObjectIds())
                {
                    var br = (BlockReference)tr.GetObject(id, OpenMode.ForWrite);
                    var eval = Terrain3DMath.EvalBlockElev(br.Position.X, br.Position.Y, br.Position.Z, tin, s.OffsetZ, s.Decimals, s.Prefix);
                    if (!eval.Success) { outside++; continue; }

                    zVals.Add(eval.NewZ);

                    if (s.MoveBlockZ && Math.Abs(eval.NewZ - br.Position.Z) > 1e-9)
                    {
                        // Position만 바꾸면 속성 문자가 옛 높이에 남는다 → 블록과 속성을 함께 옮긴다
                        br.TransformBy(Matrix3d.Displacement(new Vector3d(0, 0, eval.NewZ - br.Position.Z)));
                        movedCount++;
                    }

                    if (s.UpdateAttribute)
                    {
                        bool hit = false;
                        foreach (ObjectId aid in br.AttributeCollection)
                        {
                            var ar = (AttributeReference)tr.GetObject(aid, OpenMode.ForWrite);
                            if (targetTags.Contains(ar.Tag.ToUpperInvariant()))
                            {
                                ar.TextString = eval.FormattedText;
                                updatedCount++;
                                hit = true;
                            }
                        }
                        if (!hit) noTag++;
                    }
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                if (zVals.Count > 0)
                {
                    Acad.Write($"\n블록 {zVals.Count}개 고도 주입 완료! (Z이동 {movedCount}개, 속성갱신 {updatedCount}개)");
                    Acad.Write($"\n  표고 범위: 최소 {zVals.Min():F3}m ~ 최대 {zVals.Max():F3}m (평균 {zVals.Average():F3}m)");
                    if (outside > 0) Acad.Write($"\n  지형면 밖이라 건너뛴 블록 {outside}개");
                    if (noTag > 0) Acad.Write($"\n  속성 태그({s.AttributeTags})가 없는 블록 {noTag}개 — 설정의 태그 이름을 확인하세요");
                }
                else
                {
                    Acad.Write("\n지형면 범위 내에 위치한 블록이 없습니다.");
                }
            }
        }

        // ── 공통 TIN 로더 (3DFace / 점군 자동 판별) ──────────────────────────

        public static Tin LoadOrBuildTin(Transaction tr, IEnumerable<ObjectId> ids)
        {
            var faces = new List<((double, double, double), (double, double, double), (double, double, double))>();
            var src = new TerrainSource();
            var idList = ids.ToList();

            foreach (var id in idList)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead);
                if (ent is Face f)
                {
                    var p0 = (f.GetVertexAt(0).X, f.GetVertexAt(0).Y, f.GetVertexAt(0).Z);
                    var p1 = (f.GetVertexAt(1).X, f.GetVertexAt(1).Y, f.GetVertexAt(1).Z);
                    var p2 = (f.GetVertexAt(2).X, f.GetVertexAt(2).Y, f.GetVertexAt(2).Z);
                    faces.Add((p0, p1, p2));
                    var p3 = f.GetVertexAt(3);
                    if (Math.Abs(p3.X - p2.Item1) > 1e-6 || Math.Abs(p3.Y - p2.Item2) > 1e-6)
                        faces.Add((p0, p2, (p3.X, p3.Y, p3.Z)));
                }
            }

            if (faces.Count >= 1)
                return Tin.FromTriangles(faces);

            src.Collect(tr, idList, false, false);
            if (src.Points.Count >= 3)
                return Tin.Build(src.Points);

            return null;
        }
    }
}

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tools.TlAreaCalcCommands))]

namespace DaonCad.General.Tools
{
    public sealed class TlAreaCalcSettings
    {
        [Setting("문자 크기", "문자 크기")]
        public double TextHeight { get; set; } = 3.5;

        [Setting("소수점 자릿수", "소수점 자릿수")]
        public int Decimals { get; set; } = 2;

        [Setting("평수 병기 여부", "평수 병기 여부")]
        public bool ShowPyeong { get; set; } = true;

        [Setting("도표 헤더 표시", "도표 헤더 표시")]
        public bool ShowHeader { get; set; } = true;
    }

    public class TlAreaCalcCommands
    {
        // DQ001·DQ002·DQ003(폐합면적 산출)는 AreaTableCommands.cs 로 옮김 (매뉴얼 기준 재작성)
        // CL·DQ014·DQ010·DQ015·DQ004·DQ005·DQ006(길이·면적 조회/표기)는 QtyLengthCommands.cs 로 옮김
        // DQ017·DQ018·DQ020·DQ021·DQ022(개수 집계)는 QtyCountCommands.cs 로 옮김
        // DQ007·DQ011·DQ012·DQ024·DQ009·DQ016·DQ019·DQ023·DQ008은 QtyMarkCommands.cs 로 옮김

        // ── [조회] 25. : 두 점간 상세 거리/각도 ─────────────────────────────
        [CommandMethod("DAONCAD", "DU001", CommandFlags.Modal)]
        public void Cd()
        {
            var p1 = Acad.Ed.GetPoint("\n첫 번째 점: ");
            if (p1.Status != PromptStatus.OK) return;
            var p2 = Acad.Ed.GetPoint("\n두 번째 점: ");
            if (p2.Status != PromptStatus.OK) return;

            double dx = p2.Value.X - p1.Value.X;
            double dy = p2.Value.Y - p1.Value.Y;
            double dz = p2.Value.Z - p1.Value.Z;
            double dist2d = Math.Sqrt(dx * dx + dy * dy);
            double dist3d = Math.Sqrt(dist2d * dist2d + dz * dz);
            double angDeg = Math.Atan2(dy, dx) * 180.0 / Math.PI;
            if (angDeg < 0) angDeg += 360.0;

            Acad.Write(string.Format(CultureInfo.InvariantCulture,
                "\n[DU001] 2D거리={0:F3}m, 3D거리={1:F3}m, dX={2:F3}m, dY={3:F3}m, dZ={4:F3}m, 각도={5:F2}°",
                dist2d, dist3d, dx, dy, dz, angDeg));
        }

        // ── [조회] 26. : 경사거리 및 경사율(%) 조회 ────────────────────────
        [CommandMethod("DAONCAD", "DU002", CommandFlags.Modal)]
        public void Sd()
        {
            // 두 점 사이 3D·수평 거리, 높이 차, 경사 (예전 DQ012 동작 — DQ012은 QtyMarkCommands의 선로 길이 집계로 바뀜)
            var p1 = Acad.Ed.GetPoint("\n첫 번째 점: ");
            if (p1.Status != PromptStatus.OK) return;
            var p2 = Acad.Ed.GetPoint(new PromptPointOptions("\n두 번째 점: ") { UseBasePoint = true, BasePoint = p1.Value });
            if (p2.Status != PromptStatus.OK) return;
            var d = TlMath.CalcDistances(p1.Value.X, p1.Value.Y, p1.Value.Z, p2.Value.X, p2.Value.Y, p2.Value.Z);
            Acad.Write(string.Format(CultureInfo.InvariantCulture,
                "\n[DU002] 3D거리: {0:F3}, 수평거리: {1:F3}, 높이차: {2:F3}, 경사: {3:F1}%", d.dist3d, d.hd, d.vd, d.slopePct));
        }

        // ── [조회] 27. DU003: 수직 거리(Z 높이차) 조회 ─────────────────────────
        [CommandMethod("DAONCAD", "DU003", CommandFlags.Modal)]
        public void Vsd()
        {
            var p1 = Acad.Ed.GetPoint("\n기준점 클릭: ");
            if (p1.Status != PromptStatus.OK) return;
            var p2 = Acad.Ed.GetPoint("\n비교점 클릭: ");
            if (p2.Status != PromptStatus.OK) return;

            double dz = p2.Value.Z - p1.Value.Z;
            Acad.Write(string.Format(CultureInfo.InvariantCulture, "\n[DU003] 수직 높이차 (dZ) = {0:F3} m", dz));
        }

        // ── [조회] 28. DU004: 수평 거리(XY 평면) 조회 ──────────────────────────
        [CommandMethod("DAONCAD", "DU004", CommandFlags.Modal)]
        public void Hsd()
        {
            var p1 = Acad.Ed.GetPoint("\n첫 번째 점: ");
            if (p1.Status != PromptStatus.OK) return;
            var p2 = Acad.Ed.GetPoint("\n두 번째 점: ");
            if (p2.Status != PromptStatus.OK) return;

            double dx = p2.Value.X - p1.Value.X;
            double dy = p2.Value.Y - p1.Value.Y;
            double hd = Math.Sqrt(dx * dx + dy * dy);
            Acad.Write(string.Format(CultureInfo.InvariantCulture, "\n[DU004] 수평 거리 (XY) = {0:F3} m (dX={1:F3}, dY={2:F3})", hd, dx, dy));
        }

        // ── [조회] 29. DU005: 연속 점간 누적 거리 실시간 조회 ──────────────────
        [CommandMethod("DAONCAD", "DU005", CommandFlags.Modal)]
        public void Dit()
        {
            var pPrev = Acad.Ed.GetPoint("\n시작점 클릭: ");
            if (pPrev.Status != PromptStatus.OK) return;

            double total = 0.0;
            int step = 1;
            while (true)
            {
                var opt = new PromptPointOptions($"\n다음 점 클릭 (Step {step}, 현재 누적={total:F3}m, 취소:ESC): ")
                {
                    BasePoint = pPrev.Value,
                    UseBasePoint = true
                };
                var pNext = Acad.Ed.GetPoint(opt);
                if (pNext.Status != PromptStatus.OK) break;

                double d = pPrev.Value.DistanceTo(pNext.Value);
                total += d;
                Acad.Write(string.Format(CultureInfo.InvariantCulture, "\n구간 거리={0:F3}m, 총 누적 거리={1:F3}m", d, total));
                pPrev = pNext;
                step++;
            }
        }

        // ── [조회] 30. DU006: 가장 가까운 점 측정 ─────────────────────────────
        [CommandMethod("DAONCAD", "DU006", CommandFlags.Modal)]
        public void Fnep()
        {
            var pBase = Acad.Ed.GetPoint("\n기준점 클릭: ");
            if (pBase.Status != PromptStatus.OK) return;

            var res = Acad.Ed.GetEntity("\n대상 객체 선택: ");
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (tr.GetObject(res.ObjectId, OpenMode.ForRead) is Curve c)
                {
                    var pClose = c.GetClosestPointTo(pBase.Value, false);
                    double dist = pBase.Value.DistanceTo(pClose);
                    Acad.Write(string.Format(CultureInfo.InvariantCulture,
                        "\n가장 가까운 점: ({0:F3}, {1:F3}, {2:F3}), 최단거리: {3:F3}m",
                        pClose.X, pClose.Y, pClose.Z, dist));
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── [조회] 31. DU007: 두 선간 교차점 거리 및 상대 위치 ────────────────
        [CommandMethod("DAONCAD", "DU007", CommandFlags.Modal)]
        public void Gsct()
        {
            var res1 = Acad.Ed.GetEntity("\n첫 번째 선형 객체 선택: ");
            if (res1.Status != PromptStatus.OK) return;
            var res2 = Acad.Ed.GetEntity("\n두 번째 선형 객체 선택: ");
            if (res2.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var c1 = tr.GetObject(res1.ObjectId, OpenMode.ForRead) as Curve;
                var c2 = tr.GetObject(res2.ObjectId, OpenMode.ForRead) as Curve;
                if (c1 != null && c2 != null)
                {
                    var pts = new Point3dCollection();
                    c1.IntersectWith(c2, Intersect.ExtendBoth, pts, IntPtr.Zero, IntPtr.Zero);
                    if (pts.Count > 0)
                    {
                        Acad.Write($"\n교차점 ({pts.Count}개 발견):");
                        foreach (Point3d p in pts)
                            Acad.Write(string.Format(CultureInfo.InvariantCulture, "\n- ({0:F3}, {1:F3}, {2:F3})", p.X, p.Y, p.Z));
                    }
                    else Acad.Write("\n두 선간 연장 교차점이 존재하지 않습니다.");
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── [조회] 32. DU008: 특정 점으로부터의 상대 오프셋 좌표 ───────────────
        [CommandMethod("DAONCAD", "DU008", CommandFlags.Modal)]
        public void Dfs()
        {
            var pBase = Acad.Ed.GetPoint("\n기준 원점(0,0,0 기준점) 클릭: ");
            if (pBase.Status != PromptStatus.OK) return;

            var pTarget = Acad.Ed.GetPoint("\n측정할 점 클릭: ");
            if (pTarget.Status != PromptStatus.OK) return;

            double dx = pTarget.Value.X - pBase.Value.X;
            double dy = pTarget.Value.Y - pBase.Value.Y;
            double dz = pTarget.Value.Z - pBase.Value.Z;
            Acad.Write(string.Format(CultureInfo.InvariantCulture, "\n상대 오프셋: dX={0:F3}m, dY={1:F3}m, dZ={2:F3}m", dx, dy, dz));
        }

        // ── [조회] 33. DU009: 객체 중심 좌표(Centroid) 조회 및 표기 ────────────
        [CommandMethod("DAONCAD", "DU009", CommandFlags.Modal)]
        public void Oco()
        {
            var res = Acad.Ed.GetEntity("\n중심점을 확인할 객체 선택: ");
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ent = tr.GetObject(res.ObjectId, OpenMode.ForRead) as Entity;
                if (ent != null)
                {
                    var ext = ent.GeometricExtents;
                    var center = new Point3d(
                        (ext.MinPoint.X + ext.MaxPoint.X) * 0.5,
                        (ext.MinPoint.Y + ext.MaxPoint.Y) * 0.5,
                        (ext.MinPoint.Z + ext.MaxPoint.Z) * 0.5);
                    Acad.Write(string.Format(CultureInfo.InvariantCulture,
                        "\n객체 중심 좌표: X={0:F3}, Y={1:F3}, Z={2:F3}", center.X, center.Y, center.Z));
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── [조회] 34. DU010: MassProp 단면/물성 간이 조회 ─────────────────────
        [CommandMethod("DAONCAD", "DU010", CommandFlags.Modal)]
        public void Semp()
        {
            var res = Acad.Ed.GetEntity("\n물성을 조회할 닫힌 객체 선택: ");
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ent = tr.GetObject(res.ObjectId, OpenMode.ForRead) as Entity;
                if (ent is Polyline pl && pl.Closed)
                {
                    var ext = pl.GeometricExtents;
                    double w = ext.MaxPoint.X - ext.MinPoint.X;
                    double h = ext.MaxPoint.Y - ext.MinPoint.Y;
                    Acad.Write(string.Format(CultureInfo.InvariantCulture,
                        "\n[DU010] 면적: {0:F3}m², 둘레: {1:F3}m, 경계박스: {2:F3}m x {3:F3}m", pl.Area, pl.Length, w, h));
                }
                else Acad.Write("\n닫힌 폴리선 객체를 선택해주세요.");
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }
    }
}

using System;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.Civil.Terrain;

[assembly: CommandClass(typeof(DaonCad.Civil.Alignment.SlopeIntersectCommands))]

namespace DaonCad.Civil.Alignment
{
    /// <summary>
    /// 법면(사면)·지표면 교차점 자동해석 (SLINTER).
    /// 사면 기준선과 경사(1:N) 기준으로 절·성토 사면이 내려가다 지표면(3D면)과
    /// 만나는 교차 지점을 자동으로 찾아 점과 교차고(EL)를 표기한다.
    /// </summary>
    public sealed class SlopeIntersectCommands
    {
        private const string Layer = "DC-법면교차";
        private const double SampleStep = 0.5;   // 기준선 탐색 간격(m)
        private const double TextHeight = 2.5;

        [CommandMethod("DAONCAD", "SLINTER", CommandFlags.Modal)]
        public void Run()
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var faces = TerrainSource.SelectFaces("지표면 삼각망(3D면) 선택: ");
                if (faces == null) { global::DaonCad.Core.AnnotationFont.Commit(tr); return; }
                var tin = TerrainSource.FromFaces(tr, faces);

                var o = new PromptEntityOptions("\n사면 기준선(폴리선·선) 선택: ");
                o.SetRejectMessage("\n선(폴리선·선)을 선택하세요.");
                o.AddAllowedClass(typeof(Curve), true);
                var r = Acad.Ed.GetEntity(o);
                if (r.Status != PromptStatus.OK) { global::DaonCad.Core.AnnotationFont.Commit(tr); return; }
                var line = tr.GetObject(r.ObjectId, OpenMode.ForRead) as Curve;
                if (line == null) { global::DaonCad.Core.AnnotationFont.Commit(tr); return; }

                var elStr = Acad.GetString("사면 기준고 (상단 계획고) EL: ", true)?.Trim();
                if (!double.TryParse(elStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double baseEl)) { global::DaonCad.Core.AnnotationFont.Commit(tr); return; }

                var slopeStr = Acad.GetString("경사 (1:N 또는 %*): ", true)?.Trim();
                var slope = ParseSlope(slopeStr);
                if (slope == null) { Acad.Write("\n경사를 읽지 못했습니다."); global::DaonCad.Core.AnnotationFont.Commit(tr); return; }

                Acad.EnsureLayer(tr, Layer, 1);
                double start = line.GetDistAtPoint(line.StartPoint);
                double end = line.GetDistanceAtParameter(line.EndParam);
                double L = Math.Max(0, end - start);

                // 순수 함수로 교차 거리·고를 계산 (지표면 Z는 람다로 주입)
                var crossings = SlopeIntersectMath.Intersections(L, SampleStep, baseEl, slope.Value, d =>
                {
                    var p = line.GetPointAtDist(start + d);
                    return tin.ZAt(p.X, p.Y);
                });
                int found = 0;
                foreach (var (dc, cZ) in crossings)
                {
                    var cp = line.GetPointAtDist(start + dc);
                    DrawPoint(tr, new Point3d(cp.X, cp.Y, cZ));
                    Acad.AddText(tr, new Point3d(cp.X, cp.Y, cZ + TextHeight * 0.4), TextHeight,
                        "교차 " + Acad.Fmt(cZ, 2), Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    found++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write(found > 0 ? $"\n법면·지표면 교차점 {found}개를 표기했습니다."
                                      : "\n교차점을 찾지 못했습니다. (기준고/경사/지표면 범위를 확인하세요)");
            }
        }

        private static void DrawPoint(Transaction tr, Point3d p)
        {
            var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
            var pt = new DBPoint(p) { ColorIndex = 1 };
            btr.AppendEntity(pt);
            global::DaonCad.Core.AnnotationFont.Register(tr, pt, true);
        }

        private static double? ParseSlope(string t) => SlopeIntersectMath.ParseSlope(t);
    }

    /// <summary>SLINTER 법면·지표면 교차 해석의 순수 계산부 (CAD 비의존).</summary>
    public static class SlopeIntersectMath
    {
        /// <summary>"1:N" 또는 "P*"(%) → 경사(수직/수평). 못 읽으면 null.</summary>
        public static double? ParseSlope(string t)
        {
            if (string.IsNullOrWhiteSpace(t)) return null;
            t = t.Trim();
            if (t.EndsWith("*") && double.TryParse(t.TrimEnd('*').Replace(",", "."), NumberStyles.Float, CultureInfo.InvariantCulture, out double pct))
                return pct / 100.0;
            var c = t.Split(':');
            if (c.Length == 2 && double.TryParse(c[0].Replace(",", "."), out double hi) && double.TryParse(c[1].Replace(",", "."), out double wid) && Math.Abs(wid) > 1e-12)
                return hi / wid;
            return null;
        }

        /// <summary>
        /// 기준선을 따라 step 간격으로 샘플링하며 사면고(baseEl - d*slope)와 지표면고가
        /// 교차하는 거리·교차고를 이진 보간으로 찾는다. surfZAt(d)는 거리 d의 지표면 Z(없으면 null).
        /// </summary>
        public static System.Collections.Generic.List<(double dist, double el)> Intersections(
            double length, double step, double baseEl, double slope, Func<double, double?> surfZAt)
        {
            var res = new System.Collections.Generic.List<(double, double)>();
            if (surfZAt == null || length < 0 || step <= 0) return res;
            double prevD = double.NaN, prevDiff = double.NaN;
            for (double d = 0; d <= length; d += step)
            {
                var surf = surfZAt(d);
                if (surf == null) { prevDiff = double.NaN; continue; }
                double diff = surf.Value - (baseEl - d * slope);
                if (!double.IsNaN(prevDiff) && Math.Sign(prevDiff) != 0 && Math.Sign(diff) != 0 && Math.Sign(prevDiff) != Math.Sign(diff))
                {
                    double lo = prevD, hi = d, flo = prevDiff;
                    for (int it = 0; it < 20; it++)
                    {
                        double mm = (lo + hi) / 2;
                        var ms = surfZAt(mm);
                        if (ms == null) break;
                        double mf = ms.Value - (baseEl - mm * slope);
                        if (Math.Sign(mf) == Math.Sign(flo)) { lo = mm; flo = mf; } else { hi = mm; }
                    }
                    double dc = (lo + hi) / 2;
                    res.Add((dc, baseEl - dc * slope));
                }
                prevD = d; prevDiff = diff;
            }
            return res;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace DaonCad.General.Dm
{
    /// <summary>
    /// 선형(회전)·정렬 치수 한 개의 모양: 보조선 원점 X1·X2, 치수선 지나는 점 L, 치수선 방향 U, 수직 N.
    /// 고친 값은 Apply로 치수에 다시 넣는다.
    /// </summary>
    internal sealed class Lin
    {
        public Dimension D;
        public Point3d X1, X2, L;
        public Vector3d U, N;

        public static Lin Of(Dimension d)
        {
            switch (d)
            {
                case RotatedDimension r:
                    var u = new Vector3d(Math.Cos(r.Rotation), Math.Sin(r.Rotation), 0);
                    return new Lin { D = d, X1 = r.XLine1Point, X2 = r.XLine2Point, L = r.DimLinePoint, U = u, N = new Vector3d(-u.Y, u.X, 0) };
                case AlignedDimension a:
                    var v = a.XLine2Point - a.XLine1Point;
                    if (v.Length < 1e-12) return null;
                    var ua = v.GetNormal();
                    return new Lin { D = d, X1 = a.XLine1Point, X2 = a.XLine2Point, L = a.DimLinePoint, U = ua, N = new Vector3d(-ua.Y, ua.X, 0) };
            }
            return null;
        }

        public bool IsRotated => D is RotatedDimension;

        /// <summary>치수선 위 X1·X2 발 (치수 끝점)</summary>
        public Point3d Foot(Point3d x) => L + U * (x - L).DotProduct(U);

        /// <summary>점의 치수선 기준 높이 (N 방향)</summary>
        public double Level(Point3d p) => (p - L).DotProduct(N);

        public double Along(Point3d p) => (p - X1).DotProduct(U);

        public double Length => Math.Abs((X2 - X1).DotProduct(U));

        public void Apply()
        {
            if (!D.IsWriteEnabled) D.UpgradeOpen();
            switch (D)
            {
                case RotatedDimension r: r.XLine1Point = X1; r.XLine2Point = X2; r.DimLinePoint = L; break;
                case AlignedDimension a: a.XLine1Point = X1; a.XLine2Point = X2; a.DimLinePoint = L; break;
            }
        }

        /// <summary>같은 방향(평행) 치수인지</summary>
        public bool Parallel(Lin o) => Math.Abs(Math.Abs(U.DotProduct(o.U)) - 1) < 1e-6;
    }

    /// <summary>치수 명령 공용: 고르기, 복제, 화살표 블록</summary>
    internal static class DmCore
    {
        public static readonly SelectionFilter Dims = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "DIMENSION") });

        /// <summary>치수 고르기 (먼저 고른 것 쓰기, 키워드 S = 설정). 취소면 null.</summary>
        public static string Pick(string prompt, out ObjectId[] ids, bool allowImplied = true, SelectionFilter filter = null, params (string, string)[] extra)
        {
            if (allowImplied)
            {
                var im = Acad.Ed.SelectImplied();
                if (im.Status == PromptStatus.OK) { ids = im.Value.GetObjectIds(); return null; }
            }
            var kws = extra.Concat(new[] { ("S", "설정 변경(S)") }).ToArray();
            return Layer.LayerChangeCommands.SelectWithKeywords(prompt, kws, filter ?? Dims, out ids);
        }

        /// <summary>같은 자리에 복제 (같은 공간)</summary>
        public static T Copy<T>(Transaction tr, T e) where T : Entity
        {
            var c = (T)e.Clone();
            var space = (BlockTableRecord)tr.GetObject(e.OwnerId, OpenMode.ForWrite);
            space.AppendEntity(c);
            global::DaonCad.Core.AnnotationFont.Register(tr, c, true);
            return c;
        }

        /// <summary>화살표 이름 → 블록 id ("" = 닫고 채움 기본 = Null). 미리 정의(_DOT 등)는 DIMBLK로 만들어 받는다.</summary>
        public static ObjectId Arrow(Transaction tr, Database db, string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0 || name.Equals("_CLOSEDFILLED", StringComparison.OrdinalIgnoreCase)) return ObjectId.Null;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            if (bt.Has(name)) return bt[name];
            if (!name.StartsWith("_")) return ObjectId.Null;
            var old = AcApp.GetSystemVariable("DIMBLK") as string ?? "";
            try
            {
                AcApp.SetSystemVariable("DIMBLK", name);
                AcApp.SetSystemVariable("DIMBLK", old.Length == 0 ? "." : old);
            }
            catch (System.Exception) { return ObjectId.Null; }
            return bt.Has(name) ? bt[name] : ObjectId.Null;
        }

        /// <summary>치수 문자 크기 (도면 단위) = DIMTXT × DIMSCALE</summary>
        public static double TextHeight(Dimension d) => d.Dimtxt * (d.Dimscale > 0 ? d.Dimscale : 1);

        /// <summary>치수 문자 폭 (도면 단위, 여러 줄 문자로 잰다)</summary>
        public static double TextWidth(Dimension d)
        {
            var s = Tx.TxCore.Get(d) ?? "";
            using (var m = new MText())
            {
                m.SetDatabaseDefaults(d.Database);
                m.TextStyleId = d.TextStyleId;
                m.TextHeight = TextHeight(d);
                m.Contents = Tx.TxCore.Escape(s);
                return m.ActualWidth;
            }
        }

        /// <summary>치수 값 문자열 (형식 그대로)</summary>
        public static string Measured(Dimension d)
        {
            try { return d.FormatMeasurement(d.Measurement, ""); } catch (System.Exception) { return d.Measurement.ToString("0.###"); }
        }

        public static List<Lin> Linears(Transaction tr, IEnumerable<ObjectId> ids, OpenMode mode = OpenMode.ForRead) =>
            ids.Select(id => tr.GetObject(id, mode) as Dimension).Where(d => d != null).Select(Lin.Of).Where(l => l != null).ToList();
    }
}

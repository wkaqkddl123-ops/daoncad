using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.FindHighLowCommand))]

namespace DaonCad.Civil
{
    public enum HighLowTarget
    {
        [Label("최저점 찾기")] Low,
        [Label("최고점 찾기")] High,
        [Label("최저, 최고점 모두 찾기")] Both,
    }

    public sealed class FindHighLowSettings : ProfileBaseSettings
    {
        [Setting("머리말", "설정", Tip = "예: FH= → FH=100.000")]
        public string Prefix { get; set; } = "FH=";

        [Setting("찾을 점", "표기 설정", Column = 1, Radio = true)]
        public HighLowTarget Target { get; set; } = HighLowTarget.Low;

        [Setting("측점 표기", "표기 설정", Column = 1)]
        public bool ShowStation { get; set; } = true;

        [Setting("계획고 표기", "표기 설정", Column = 1)]
        public bool ShowElevation { get; set; } = true;

        [Setting("레이어", "표기 설정", Column = 1, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "종단_최소_최대점";

        [Setting("문자 글꼴 (문자 스타일)", "표기 설정", Column = 1, Pick = PickKind.TextStyle, Tip = "비우면 현재 문자 스타일")]
        public string TextStyle { get; set; } = "";

        [Setting("문자 높이", "표기 설정", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2.5;

        [Setting("선 길이", "표기 설정", Column = 1)]
        public double LineLength { get; set; } = 10;
    }

    /// <summary>
    /// PFH 종단 최고/최저점 찾기 — 계획선이 오르다 내리는(또는 내리다 오르는) 곳을 찾는다.
    /// 종곡선을 잘게 나눠 그린 선이면 이웃 세 점의 포물선으로 꼭짓점 위치를 보정한다.
    /// </summary>
    public sealed class FindHighLowCommand
    {
        private const string Code = "PFH";

        [CommandMethod("DAONCAD", Code, CommandFlags.Modal)]
        public void Run()
        {
            var s = SettingsStore.Load<FindHighLowSettings>(Code);
            if (SettingsDialog.Show(Code, "종단 최고/최저점 찾기", "종단 계획선의 최저점, 최고점을 찾아 표기합니다.", s,
                    new[] { new DialogAction("go", "찾기") }) == null) return;

            var planId = Acad.PickCurve("종단 계획선 선택: ");
            if (planId.IsNull) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var plan = (Curve)tr.GetObject(planId, OpenMode.ForRead);
                var frame = s.NewFrame(CurveTools.MinX(plan));
                if (s.ShowElevation && !frame.AskElReference()) return;

                var pts = CurveTools.Vertices(plan, tr);
                var found = FindExtrema(pts, s.Target);
                if (found.Count == 0)
                {
                    Acad.Write("\n최고/최저점이 없습니다 (계획선이 한 방향으로만 오르거나 내립니다).");
                    return;
                }

                Acad.EnsureLayer(tr, s.Layer, 6);
                Acad.UseTextStyle(tr, s.TextStyle);
                foreach (var (p, isLow) in found)
                {
                    double sta = frame.Sta(p.X);
                    string staText = s.ShowStation ? s.Sta(sta) : null;
                    string elText = s.ShowElevation ? s.Prefix + Acad.Fmt(frame.El(p.Y), s.Decimals) : null;
                    ProfileDraw.Marker(tr, new Point3d(p.X, p.Y, 0), s.LineLength, staText, elText, s.TextHeight, s.Layer);
                    Acad.Write($"\n{(isLow ? "최저점" : "최고점")}: {s.Sta(sta)}" + (s.ShowElevation ? $" = {Acad.Fmt(frame.El(p.Y), s.Decimals)}" : ""));
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        /// <summary>꼭짓점 목록에서 안쪽 극점(양 끝 제외)을 찾는다. 평탄 구간은 가운데를 쓴다.</summary>
        public static List<(Point2d p, bool isLow)> FindExtrema(List<Point2d> pts, HighLowTarget target)
        {
            var res = new List<(Point2d, bool)>();
            const double eps = 1e-9;
            int n = pts.Count;
            for (int i = 1; i < n - 1; i++)
            {
                // 같은 높이가 이어지면 평탄 구간 끝까지
                int j = i;
                while (j < n - 1 && Math.Abs(pts[j + 1].Y - pts[i].Y) < eps) j++;
                if (j >= n - 1) break;

                double before = pts[i].Y - pts[i - 1].Y, after = pts[j + 1].Y - pts[j].Y;
                bool low = before < -eps && after > eps;
                bool high = before > eps && after < -eps;
                if ((low && target != HighLowTarget.High) || (high && target != HighLowTarget.Low))
                {
                    Point2d p = i == j ? Refine(pts, i) : new Point2d((pts[i].X + pts[j].X) / 2, pts[i].Y);
                    res.Add((p, low));
                }
                i = j;
            }
            return res;
        }

        /// <summary>
        /// 이웃 점들도 곡선 위(방향이 조금씩 꺾임)라면 세 점 포물선의 꼭짓점으로 보정.
        /// 직선 두 개가 만나는 IP라면 꼭짓점 그대로.
        /// </summary>
        private static Point2d Refine(List<Point2d> pts, int i)
        {
            if (i < 2 || i > pts.Count - 3) return pts[i];
            if (!Bends(pts, i - 1) || !Bends(pts, i + 1)) return pts[i];

            double x0 = pts[i - 1].X, y0 = pts[i - 1].Y, x1 = pts[i].X, y1 = pts[i].Y, x2 = pts[i + 1].X, y2 = pts[i + 1].Y;
            double d = (x0 - x1) * (x0 - x2) * (x1 - x2);
            if (Math.Abs(d) < 1e-12) return pts[i];
            double a = (x2 * (y1 - y0) + x1 * (y0 - y2) + x0 * (y2 - y1)) / d;
            double b = (x2 * x2 * (y0 - y1) + x1 * x1 * (y2 - y0) + x0 * x0 * (y1 - y2)) / d;
            double c = (x1 * x2 * (x1 - x2) * y0 + x2 * x0 * (x2 - x0) * y1 + x0 * x1 * (x0 - x1) * y2) / d;
            if (Math.Abs(a) < 1e-15) return pts[i];
            double xv = -b / (2 * a);
            if (xv < x0 || xv > x2) return pts[i];
            return new Point2d(xv, a * xv * xv + b * xv + c);
        }

        private static bool Bends(List<Point2d> pts, int k)
        {
            var v1 = pts[k] - pts[k - 1];
            var v2 = pts[k + 1] - pts[k];
            return Math.Abs(v1.GetAngleTo(v2)) > 1e-7;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Core;

namespace DaonCad.Civil.Survey
{
    /// <summary>좌표·점군 불러오기 공통: 점 줄이기와 범위 필터 (설정창 왼쪽 칸 아래)</summary>
    public class PointFilterSettings
    {
        [Setting("점 줄이기", "점 줄이기", Order = 10)]
        public ThinMode Thin { get; set; } = ThinMode.None;

        [Setting("격자 크기 (m)", "점 줄이기", Order = 10, EnableIf = "Thin=Grid", Tip = "이 크기 칸마다 점 하나")]
        public double CellSize { get; set; } = 1.0;

        [Setting("격자에 남길 점", "점 줄이기", Order = 10, EnableIf = "Thin=Grid")]
        public GridPick Pick { get; set; } = GridPick.Lowest;

        [Setting("N개마다 1개 (N)", "점 줄이기", Order = 10, EnableIf = "Thin=EveryN")]
        public int EveryN { get; set; } = 10;

        [Setting("도면에서 영역 지정해 그 안만 가져오기", "범위", Order = 20)]
        public bool ClipByWindow { get; set; }

        [Setting("Z = 0 인 점 제외", "범위", Order = 20)]
        public bool ExcludeZeroZ { get; set; }

        [Setting("Z 범위로 거르기", "범위", Order = 20)]
        public bool UseZRange { get; set; }

        [Setting("Z 최소", "범위", Order = 20, EnableIf = "UseZRange")]
        public double ZMin { get; set; } = -100;

        [Setting("Z 최대", "범위", Order = 20, EnableIf = "UseZRange")]
        public double ZMax { get; set; } = 3000;
    }

    /// <summary>읽은 점을 걸러서 줄인다</summary>
    public static class PointFilter
    {
        private const int ConfirmAbove = 300000;

        /// <summary>영역 지정 설정이면 사각형 두 점을 받는다. 취소하면 false.</summary>
        public static bool AskClip(PointFilterSettings s, out Extents2d? clip)
        {
            clip = null;
            if (!s.ClipByWindow) return true;
            var a = Acad.GetPoint("가져올 영역의 첫 번째 구석 지정: ");
            if (a == null) return false;
            var r = Acad.Ed.GetCorner(new Autodesk.AutoCAD.EditorInput.PromptCornerOptions("\n반대 구석 지정: ", a.Value));
            if (r.Status != Autodesk.AutoCAD.EditorInput.PromptStatus.OK) return false;
            var b = r.Value;
            clip = new Extents2d(Math.Min(a.Value.X, b.X), Math.Min(a.Value.Y, b.Y), Math.Max(a.Value.X, b.X), Math.Max(a.Value.Y, b.Y));
            return true;
        }

        /// <summary>거르고 줄인 점 목록. 너무 많아 사용자가 취소하면 null.</summary>
        public static List<SurveyPoint> Apply(PointFilterSettings s, IEnumerable<SurveyPoint> source, Extents2d? clip,
            Func<SurveyPoint, bool> extraFilter, string sourceLabel)
        {
            var thinner = new PointThinner(s.Thin, s.CellSize, s.Pick, s.EveryN);
            long read = 0, filtered = 0;

            Acad.Write($"\n{sourceLabel} 읽는 중...");
            foreach (var p in source)
            {
                read++;
                if (s.ExcludeZeroZ && Math.Abs(p.Z) < 1e-9) { filtered++; continue; }
                if (s.UseZRange && (p.Z < s.ZMin || p.Z > s.ZMax)) { filtered++; continue; }
                if (clip.HasValue && (p.X < clip.Value.MinPoint.X || p.X > clip.Value.MaxPoint.X || p.Y < clip.Value.MinPoint.Y || p.Y > clip.Value.MaxPoint.Y)) { filtered++; continue; }
                if (extraFilter != null && !extraFilter(p)) { filtered++; continue; }
                thinner.Add(p);
                if (read % 2000000 == 0) Acad.Write($"\n  {read:N0}점 읽음...");
            }
            var pts = thinner.Result();

            Acad.Write($"\n읽은 점 {read:N0}개, 걸러낸 점 {filtered:N0}개, 가져올 점 {pts.Count:N0}개");
            if (pts.Count > ConfirmAbove && !Acad.IsConsole)
            {
                var go = Acad.AskYesNo($"점이 {pts.Count:N0}개로 많아 도면이 무거워질 수 있습니다. 계속하겠습니까? (줄이려면 '격자 간소화' 사용)", false);
                if (go != true) return null;
            }
            return pts;
        }

        public static void Summary(List<SurveyPoint> pts)
        {
            if (pts.Count == 0) return;
            Acad.Write($"\n가져오기 완료: {pts.Count:N0}개  X {pts.Min(p => p.X):0.###} ~ {pts.Max(p => p.X):0.###}" +
                       $"  Y {pts.Min(p => p.Y):0.###} ~ {pts.Max(p => p.Y):0.###}  Z {pts.Min(p => p.Z):0.###} ~ {pts.Max(p => p.Z):0.###}");
        }

        public static void ZoomTo(List<SurveyPoint> pts)
        {
            if (pts.Count == 0 || Acad.IsConsole) return;
            Acad.ZoomTo(new Extents3d(new Point3d(pts.Min(p => p.X), pts.Min(p => p.Y), 0), new Point3d(pts.Max(p => p.X), pts.Max(p => p.Y), 0)));
        }
    }
}

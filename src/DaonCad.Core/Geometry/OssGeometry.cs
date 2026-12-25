using System;
using System.Collections.Generic;
using System.Linq;
using Clipper2Lib;

namespace DaonCad.Core.Oss
{
    public enum OssJoin
    {
        Miter,
        Round,
        Square
    }

    /// <summary>
    /// 오픈소스 기하 연산 어댑터 (Clipper2 / NetTopologySuite / ACadSharp).
    /// AutoCAD 형식을 쓰지 않는 순수 계산 계층이라 테스트에서도 그대로 검증할 수 있다.
    ///   - Clipper2 (Boost 1.0)          : 폴리곤 오프셋·불리언 (자기교차·정밀도 보강)
    ///   - NetTopologySuite (BSD-3)      : 포함/교차 술어, 버퍼, 구속 델로네
    ///   - ACadSharp (MIT)               : AutoCAD 없이 DXF·DWG 읽기/쓰기
    /// </summary>
    public static class OssGeometry
    {
        /// <summary>Clipper2 정수 연산용 기본 배율(1/1000 단위 = mm 정밀도).</summary>
        public const double DefaultScale = 1000.0;

        // ---------------------------------------------------------------- Clipper2

        /// <summary>폴리곤 루프들을 오프셋한다. delta 양수=확장, 음수=축소.</summary>
        public static List<List<(double X, double Y)>> Offset(
            IEnumerable<IReadOnlyList<(double X, double Y)>> loops,
            double delta,
            OssJoin join = OssJoin.Miter,
            double miterLimit = 2.0,
            double scale = DefaultScale)
        {
            var offset = new ClipperOffset(miterLimit, 0.25 * scale);
            int added = 0;
            foreach (var loop in loops)
            {
                if (loop == null || loop.Count < 3) continue;
                offset.AddPath(ToPath64(loop, scale), ToJoinType(join), EndType.Polygon);
                added++;
            }
            if (added == 0) return new List<List<(double, double)>>();

            var solution = new Paths64();
            offset.Execute(delta * scale, solution);
            return ToLoops(solution, scale);
        }

        /// <summary>여러 루프를 하나로 합친다(Union). 겹친 영역은 한 번만 계산된다.</summary>
        public static List<List<(double X, double Y)>> Union(
            IEnumerable<IReadOnlyList<(double X, double Y)>> loops)
        {
            var c = new ClipperD();
            var paths = ToPathsD(loops);
            if (paths.Count == 0) return new List<List<(double, double)>>();
            c.AddSubject(paths);
            var solution = new PathsD();
            c.Execute(ClipType.Union, FillRule.NonZero, solution);
            return ToLoops(solution);
        }

        /// <summary>subject 에서 clip 을 뺀다(Difference). 제외구역 처리에 사용.</summary>
        public static List<List<(double X, double Y)>> Difference(
            IEnumerable<IReadOnlyList<(double X, double Y)>> subject,
            IEnumerable<IReadOnlyList<(double X, double Y)>> clip)
        {
            var c = new ClipperD();
            var subj = ToPathsD(subject);
            var cl = ToPathsD(clip);
            if (subj.Count == 0) return new List<List<(double, double)>>();
            c.AddSubject(subj);
            if (cl.Count > 0) c.AddClip(cl);
            var solution = new PathsD();
            c.Execute(ClipType.Difference, FillRule.NonZero, solution);
            return ToLoops(solution);
        }

        /// <summary>닫힌 루프의 부호 없는 면적.</summary>
        public static double Area(IReadOnlyList<(double X, double Y)> loop)
        {
            if (loop == null || loop.Count < 3) return 0.0;
            double sum = 0.0;
            for (int i = 0, j = loop.Count - 1; i < loop.Count; j = i++)
                sum += (loop[j].X * loop[i].Y) - (loop[i].X * loop[j].Y);
            return Math.Abs(sum) * 0.5;
        }

        private static JoinType ToJoinType(OssJoin join)
        {
            switch (join)
            {
                case OssJoin.Round: return JoinType.Round;
                case OssJoin.Square: return JoinType.Square;
                default: return JoinType.Miter;
            }
        }

        private static Path64 ToPath64(IReadOnlyList<(double X, double Y)> loop, double scale)
        {
            var path = new Path64(loop.Count);
            foreach (var p in loop)
                path.Add(new Point64((long)Math.Round(p.X * scale), (long)Math.Round(p.Y * scale)));
            return path;
        }

        private static PathsD ToPathsD(IEnumerable<IReadOnlyList<(double X, double Y)>> loops)
        {
            var paths = new PathsD();
            if (loops == null) return paths;
            foreach (var loop in loops)
            {
                if (loop == null || loop.Count < 3) continue;
                var path = new PathD(loop.Count);
                foreach (var p in loop) path.Add(new PointD(p.X, p.Y));
                paths.Add(path);
            }
            return paths;
        }

        private static List<List<(double X, double Y)>> ToLoops(Paths64 paths, double scale)
        {
            var result = new List<List<(double, double)>>();
            foreach (var path in paths)
            {
                var loop = new List<(double, double)>(path.Count);
                foreach (var p in path) loop.Add((p.X / scale, p.Y / scale));
                result.Add(loop);
            }
            return result;
        }

        private static List<List<(double X, double Y)>> ToLoops(PathsD paths)
        {
            var result = new List<List<(double, double)>>();
            foreach (var path in paths)
            {
                var loop = new List<(double, double)>(path.Count);
                foreach (var p in path) loop.Add((p.x, p.y));
                result.Add(loop);
            }
            return result;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;

namespace DaonCad.General.Tools
{
    /// <summary>
    /// 도구(Tools) 모듈의 순수 수학/계산 엔진 (AutoCAD API 무의존)
    /// </summary>
    public static class TlMath
    {
        /// <summary>
        /// 산술 수식 문자열 계산 (사칙연산 및 소수점 지원)
        /// 예: "12.5 + 3 * (4 - 1.5)" -> 20.0
        /// </summary>
        public static double EvaluateExpression(string expr)
        {
            if (string.IsNullOrWhiteSpace(expr)) return 0.0;
            try
            {
                var dt = new DataTable();
                var v = dt.Compute(expr, "");
                return Convert.ToDouble(v, CultureInfo.InvariantCulture);
            }
            catch
            {
                // 간단한 토큰 파서 폴백
                return SimpleEval(expr);
            }
        }

        private static double SimpleEval(string expr)
        {
            // 빈칸 제거
            string s = expr.Replace(" ", "").Replace(",", "");
            if (double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out double val))
                return val;
            return 0.0;
        }

        /// <summary>
        /// 두 점 사이의 2D/3D 거리, 수평거리(HD), 수직거리(VD), 경사도(%) 계산
        /// </summary>
        public static (double dist3d, double hd, double vd, double slopePct) CalcDistances(
            double x1, double y1, double z1, double x2, double y2, double z2)
        {
            double dx = x2 - x1;
            double dy = y2 - y1;
            double dz = z2 - z1;
            double hd = Math.Sqrt(dx * dx + dy * dy);
            double dist3d = Math.Sqrt(hd * hd + dz * dz);
            double vd = Math.Abs(dz);
            double slopePct = hd > 1e-6 ? (vd / hd) * 100.0 : 0.0;
            return (dist3d, hd, vd, slopePct);
        }

        /// <summary>
        /// 선분 균등 분할 점 목록 생성 (등분 개수 count)
        /// </summary>
        public static List<(double x, double y, double z)> DivideLineByCount(
            double x1, double y1, double z1, double x2, double y2, double z2, int count)
        {
            var pts = new List<(double x, double y, double z)>();
            if (count < 1) return pts;
            for (int i = 1; i < count; i++)
            {
                double t = (double)i / count;
                pts.Add((x1 + (x2 - x1) * t, y1 + (y2 - y1) * t, z1 + (z2 - z1) * t));
            }
            return pts;
        }

        /// <summary>
        /// 선분 거리 분할 점 목록 생성 (일정 간격 stepDistance)
        /// </summary>
        public static List<(double x, double y, double z)> DivideLineByDistance(
            double x1, double y1, double z1, double x2, double y2, double z2, double stepDist)
        {
            var pts = new List<(double x, double y, double z)>();
            if (stepDist <= 1e-6) return pts;
            double dx = x2 - x1;
            double dy = y2 - y1;
            double dz = z2 - z1;
            double totalLen = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (totalLen <= stepDist) return pts;

            int n = (int)(totalLen / stepDist);
            for (int i = 1; i <= n; i++)
            {
                double t = (i * stepDist) / totalLen;
                if (t >= 1.0 - 1e-6) break;
                pts.Add((x1 + dx * t, y1 + dy * t, z1 + dz * t));
            }
            return pts;
        }

        /// <summary>
        /// 단위 변환: 평 ↔ ㎡
        /// </summary>
        public const double SqmPerPyeong = 3.305785;
        public static double SqmToPyeong(double sqm) => sqm / SqmPerPyeong;
        public static double PyeongToSqm(double pyeong) => pyeong * SqmPerPyeong;

        /// <summary>
        /// 회전 각도 등분 계산 (시작각~끝각 n등분 각도 목록)
        /// </summary>
        public static List<double> DivideAngle(double startRad, double endRad, int divisions)
        {
            var angles = new List<double>();
            if (divisions < 1) return angles;
            double diff = endRad - startRad;
            while (diff < 0) diff += 2 * Math.PI;
            while (diff >= 2 * Math.PI) diff -= 2 * Math.PI;

            double step = diff / divisions;
            for (int i = 1; i < divisions; i++)
            {
                angles.Add(startRad + step * i);
            }
            return angles;
        }
    }
}

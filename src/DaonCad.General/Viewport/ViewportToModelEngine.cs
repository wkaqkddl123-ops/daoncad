using System;

namespace DaonCad.General.Vp
{
    /// <summary>
    /// 순수 기하 뷰포트 변환 파라미터 (AutoCAD 종속성 없음)
    /// </summary>
    public struct VpTransformParam
    {
        public double PaperCenterX;
        public double PaperCenterY;
        public double PaperWidth;
        public double PaperHeight;
        public double ViewCenterX;
        public double ViewCenterY;
        public double CustomScale;    // 예: 1:100 -> 0.01
        public double TwistAngleRad;   // 라디안 회전각

        public double ScaleFactor => CustomScale > 1e-12 ? 1.0 / CustomScale : 1.0;

        public VpTransformParam(double paperCenterX, double paperCenterY, double paperWidth, double paperHeight,
                                double viewCenterX, double viewCenterY, double customScale, double twistAngleRad = 0.0)
        {
            PaperCenterX = paperCenterX;
            PaperCenterY = paperCenterY;
            PaperWidth = paperWidth;
            PaperHeight = paperHeight;
            ViewCenterX = viewCenterX;
            ViewCenterY = viewCenterY;
            CustomScale = customScale > 1e-12 ? customScale : 1.0;
            TwistAngleRad = twistAngleRad;
        }
    }

    /// <summary>
    /// 배치 뷰포트와 모형 공간 간 1:1 좌표 및 경계 변환 엔진 (순수 C#)
    /// </summary>
    public static class ViewportToModelEngine
    {
        /// <summary>
        /// 배치 공간의 2D 점을 모형 공간의 2D 실제 월드 좌표로 변환합니다.
        /// </summary>
        public static (double mx, double my) PaperToModel(VpTransformParam vp, double px, double py)
        {
            double scale = vp.CustomScale > 1e-12 ? vp.CustomScale : 1.0;
            double dx = (px - vp.PaperCenterX) / scale;
            double dy = (py - vp.PaperCenterY) / scale;

            double angle = vp.TwistAngleRad;
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);

            double rx = dx * cos - dy * sin;
            double ry = dx * sin + dy * cos;

            return (vp.ViewCenterX + rx, vp.ViewCenterY + ry);
        }

        /// <summary>
        /// 모형 공간의 2D 점을 배치 공간의 2D 좌표로 변환합니다.
        /// </summary>
        public static (double px, double py) ModelToPaper(VpTransformParam vp, double mx, double my)
        {
            double dx = mx - vp.ViewCenterX;
            double dy = my - vp.ViewCenterY;

            double angle = -vp.TwistAngleRad;
            double cos = Math.Cos(angle);
            double sin = Math.Sin(angle);

            double rx = dx * cos - dy * sin;
            double ry = dx * sin + dy * cos;

            double scale = vp.CustomScale > 1e-12 ? vp.CustomScale : 1.0;
            return (vp.PaperCenterX + rx * scale, vp.PaperCenterY + ry * scale);
        }

        /// <summary>
        /// 배치 뷰포트의 4개 외곽 모서리를 모형 공간 좌표계로 역투영한 4개 꼭짓점(LB, RB, RT, LT)을 반환합니다.
        /// </summary>
        public static (double x, double y)[] GetModelBoundaryCorners(VpTransformParam vp)
        {
            double hw = vp.PaperWidth * 0.5;
            double hh = vp.PaperHeight * 0.5;

            var pLB = PaperToModel(vp, vp.PaperCenterX - hw, vp.PaperCenterY - hh);
            var pRB = PaperToModel(vp, vp.PaperCenterX + hw, vp.PaperCenterY - hh);
            var pRT = PaperToModel(vp, vp.PaperCenterX + hw, vp.PaperCenterY + hh);
            var pLT = PaperToModel(vp, vp.PaperCenterX - hw, vp.PaperCenterY + hh);

            return new[] { pLB, pRB, pRT, pLT };
        }

        /// <summary>
        /// 배치 공간의 선분(시작점, 끝점)을 모형 공간으로 변환합니다.
        /// </summary>
        public static ((double x1, double y1), (double x2, double y2)) TransformLineToModel(
            VpTransformParam vp, double px1, double py1, double px2, double py2)
        {
            var p1 = PaperToModel(vp, px1, py1);
            var p2 = PaperToModel(vp, px2, py2);
            return (p1, p2);
        }
    }
}

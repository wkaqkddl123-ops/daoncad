using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Core;

namespace DaonCad.Civil
{
    /// <summary>
    /// 종단면도 레이어. 표준 레이어(기본)는 "DC-종단-…" 이름, 표준 레이어를 끄면 색상 번호 이름("1", "3" …)으로 만든다.
    /// </summary>
    public static class ProfileLayers
    {
        /// <summary>false면 색상 번호 레이어. 명령 시작 때 설정에서 정한다.</summary>
        public static bool Standard { get; set; } = true;

        private static string L(string name, short color) => Standard ? name : color.ToString();

        public static string Ground => L("DC-종단-지반선", 3);
        public static string Plan => L("DC-종단-계획선", 1);
        public static string Ip => L("DC-종단-IP", 8);
        public static string Grid => L("DC-종단-세로선", 9);
        public static string Table => L("DC-종단-표", 7);
        public static string Text => L("DC-종단-문자", 2);
        public static string Scale => L("DC-종단-축척", 7);
        public static string Mark => L("DC-종단-표기", 4);

        public static void EnsureAll(Transaction tr)
        {
            Acad.EnsureLayer(tr, Ground, 3);
            Acad.EnsureLayer(tr, Plan, 1);
            Acad.EnsureLayer(tr, Ip, 8);
            Acad.EnsureLayer(tr, Grid, 9);
            Acad.EnsureLayer(tr, Table, 7);
            Acad.EnsureLayer(tr, Text, 2);
            Acad.EnsureLayer(tr, Scale, 7);
            Acad.EnsureLayer(tr, Mark, 4);
        }
    }

    /// <summary>종단면도 그리기 공통 (표, 세로 문자, 축척 막대, 표기선)</summary>
    public static class ProfileDraw
    {
        private const double Up = Math.PI / 2;

        /// <summary>표 칸 안의 세로 문자: rowTop 바로 아래부터 아래쪽으로 쓴다 (x를 중심으로)</summary>
        public static void RowText(Transaction tr, double x, double rowTop, string text, double h, string layer = null) =>
            Acad.AddText(tr, new Point3d(x, rowTop - h * 0.7, 0), h, text, layer ?? ProfileLayers.Text, Up, TextHorizontalMode.TextRight, TextVerticalMode.TextVerticalMid);

        /// <summary>표 칸 안의 가로 문자 (칸 가운데)</summary>
        public static void RowTextH(Transaction tr, double x, double rowTop, double rowH, string text, double h, string layer = null) =>
            Acad.AddText(tr, new Point3d(x, rowTop - rowH / 2, 0), h, text, layer ?? ProfileLayers.Text, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);

        /// <summary>세로 문자에 필요한 칸 높이</summary>
        public static double RowHeight(int chars, double h) => chars * h * 0.95 + h * 1.6;

        /// <summary>
        /// 종단 표를 그린다. 제목 칸은 titleLeft~x0, 값 칸은 x0~x1. 각 행의 위쪽 Y를 돌려준다.
        /// </summary>
        public static double[] Table(Transaction tr, double titleLeft, double x0, double x1, double top,
            IList<(string title, double height)> rows, double titleH)
        {
            var tops = new double[rows.Count];
            double y = top;
            Acad.AddLine(tr, new Point3d(titleLeft, y, 0), new Point3d(x1, y, 0), ProfileLayers.Table);
            for (int i = 0; i < rows.Count; i++)
            {
                tops[i] = y;
                Acad.AddText(tr, new Point3d((titleLeft + x0) / 2, y - rows[i].height / 2, 0), titleH, rows[i].title,
                    ProfileLayers.Text, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                y -= rows[i].height;
                Acad.AddLine(tr, new Point3d(titleLeft, y, 0), new Point3d(x1, y, 0), ProfileLayers.Table);
            }
            Acad.AddLine(tr, new Point3d(titleLeft, top, 0), new Point3d(titleLeft, y, 0), ProfileLayers.Table);
            Acad.AddLine(tr, new Point3d(x0, top, 0), new Point3d(x0, y, 0), ProfileLayers.Table);
            Acad.AddLine(tr, new Point3d(x1, top, 0), new Point3d(x1, y, 0), ProfileLayers.Table);
            return tops;
        }

        /// <summary>
        /// 세로 축척 막대: 오른쪽 끝이 xRight, elBottom~elTop을 interval마다 칠한 칸/빈 칸으로 번갈아 그리고 EL을 쓴다.
        /// </summary>
        public static void ScaleBar(Transaction tr, ProfileFrame f, double xRight, double elBottom, double elTop,
            double interval, double width, double textH)
        {
            if (interval <= 0) return;
            double xl = xRight - width;
            int n = 0;
            for (double el = elBottom; el < elTop - 1e-9; el += interval, n++)
            {
                double y0 = f.Y(el), y1 = f.Y(Math.Min(el + interval, elTop));
                var rect = new[] { new Point2d(xl, y0), new Point2d(xRight, y0), new Point2d(xRight, y1), new Point2d(xl, y1), new Point2d(xl, y0) };
                Acad.AddPolyline(tr, rect, ProfileLayers.Scale);
                if (n % 2 == 0)
                {
                    var s = new Solid(new Point3d(xl, y0, 0), new Point3d(xRight, y0, 0), new Point3d(xl, y1, 0), new Point3d(xRight, y1, 0));
                    Acad.Add(tr, s, ProfileLayers.Scale);
                }
            }
            for (double el = elBottom; el <= elTop + 1e-9; el += interval)
                Acad.AddText(tr, new Point3d(xl - textH * 0.6, f.Y(el), 0), textH, Acad.Fmt(el, interval < 1 ? 1 : 0),
                    ProfileLayers.Scale, 0, TextHorizontalMode.TextRight, TextVerticalMode.TextVerticalMid);
        }

        /// <summary>자동 최하단 EL: 최저 EL보다 한 칸 이상 아래, interval 배수</summary>
        public static double AutoDatum(double minEl, double interval)
        {
            if (interval <= 0) interval = 1;
            return Math.Floor(minEl / interval) * interval - interval;
        }

        /// <summary>찾은 점 표기: 점에서 위로 len 길이 선, 왼쪽에 위쪽문자, 오른쪽에 아래쪽문자 (세로 글)</summary>
        public static void Marker(Transaction tr, Point3d p, double len, string leftText, string rightText, double h, string layer)
        {
            var top = new Point3d(p.X, p.Y + len, 0);
            Acad.AddLine(tr, new Point3d(p.X, p.Y, 0), top, layer);
            double gap = h * 0.4;
            if (!string.IsNullOrEmpty(leftText))
                Acad.AddText(tr, new Point3d(p.X - gap, p.Y + len * 0.1, 0), h, leftText, layer, Up);
            if (!string.IsNullOrEmpty(rightText))
                Acad.AddText(tr, new Point3d(p.X + gap + h, p.Y + len * 0.1, 0), h, rightText, layer, Up);
        }

        /// <summary>경사 문자 (선 방향으로, 선 위쪽)</summary>
        public static ObjectId GradeText(Transaction tr, Point3d a, Point3d b, string text, double h, string layer)
        {
            var mid = new Point3d((a.X + b.X) / 2, (a.Y + b.Y) / 2, 0);
            double ang = Math.Atan2(b.Y - a.Y, b.X - a.X);
            if (ang > Up || ang < -Up) ang += Math.PI;
            var off = new Vector3d(-Math.Sin(ang), Math.Cos(ang), 0) * (h * 0.6);
            return Acad.AddText(tr, mid + off, h, text, layer, ang, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
        }

        public static string GradeLabel(double grade, int decimals) =>
            "S=" + (grade >= 0 ? "+" : "") + Acad.Fmt(grade * 100, decimals) + "%";

        /// <summary>절성고 표기 (계획고 − 지반고). 성토 +, 절토 −</summary>
        public static string CutFillLabel(double plan, double ground, int decimals)
        {
            var d = plan - ground;
            return (d > 0 ? "+" : "") + Acad.Fmt(d, decimals);
        }
    }
}

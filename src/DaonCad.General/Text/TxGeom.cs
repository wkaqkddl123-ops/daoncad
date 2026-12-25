using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using DaonCad.Core;

namespace DaonCad.General.Tx
{
    /// <summary>문자와 함께 그릴 도형 (BC·공용)</summary>
    public enum TxShape
    {
        [Label("없음 (문자만)")] None,
        [Label("원")] Circle,
        [Label("정삼각형")] Triangle,
        [Label("정사각형")] Square,
        [Label("정오각형")] Pentagon,
        [Label("정육각형")] Hexagon,
        [Label("육각 (옆으로 긴)")] HexLong,
        [Label("마름모")] Diamond,
        [Label("타원")] Ellipse,
        [Label("직사각형")] Rect,
        [Label("라운드 사각 (반원)")] RoundHalf,
        [Label("라운드 사각 (반지름)")] RoundRadius,
    }

    /// <summary>선 위 여러 곳에 쓰기</summary>
    public enum TxCount
    {
        [Label("객체 중간에 하나")] Middle,
        [Label("지정 간격마다")] Spacing,
        [Label("지정 개수")] Count,
    }

    /// <summary>도형 꼭짓점 하나 (볼록 = 호)</summary>
    public struct TxVertex
    {
        public double X, Y, Bulge;
        public TxVertex(double x, double y, double bulge = 0) { X = x; Y = y; Bulge = bulge; }
    }

    /// <summary>문자 작성(2차) 계산 — 도형 모양, 선 위 위치, 목록 순서, 글꼴 외곽선 (AutoCAD 없이 검사 가능)</summary>
    public static class TxGeom
    {
        /// <summary>길이가 문자 따라 늘어나는 도형인지 (정다각형·원은 아님)</summary>
        public static bool Stretches(TxShape s) =>
            s == TxShape.HexLong || s == TxShape.Diamond || s == TxShape.Ellipse || s == TxShape.Rect || s == TxShape.RoundHalf || s == TxShape.RoundRadius;

        /// <summary>정다각형 꼭짓점 수 (원·늘어나는 도형은 0)</summary>
        public static int Sides(TxShape s) =>
            s == TxShape.Triangle ? 3 : s == TxShape.Square ? 4 : s == TxShape.Pentagon ? 5 : s == TxShape.Hexagon ? 6 : 0;

        /// <summary>
        /// 문자 상자(반폭 hw, 반높이 hh)를 여유 o만큼 띄워 감싸는 도형 크기 (a = 가로 반, b = 세로 반).
        /// 정다각형·원은 a = b = 감싸는 원 반지름 (꼭짓점까지).
        /// </summary>
        public static (double a, double b) Around(TxShape s, double hw, double hh, double o)
        {
            double w = hw + o, h = hh + o;
            int n = Sides(s);
            if (s == TxShape.Circle) { double r = Math.Sqrt(hw * hw + hh * hh) + o; return (r, r); }
            if (n > 0)
            {
                // 상자를 띄운 원에 접하는 정다각형 → 꼭짓점 반지름 = r / cos(π/n)
                double r = (Math.Sqrt(hw * hw + hh * hh) + o) / Math.Cos(Math.PI / n);
                return (r, r);
            }
            switch (s)
            {
                case TxShape.Diamond: return (w * 2, h * 2);
                case TxShape.Ellipse: return (w * Math.Sqrt(2), h * Math.Sqrt(2));
                case TxShape.HexLong: return (w + h * 0.6, h);
                default: return (w, h);
            }
        }

        /// <summary>
        /// 도형 외곽 (가운데 0,0, 회전 없음). 원·타원(폴리선 아님)은 null — 호출 쪽에서 원/타원 객체로 그린다.
        /// a·b = 가로·세로 반, r = 라운드 반지름, hex90 = 정육각형 90° 돌림, ellipsePoly = 타원을 폴리선으로.
        /// </summary>
        public static List<TxVertex> Outline(TxShape s, double a, double b, double r = 0, bool hex90 = false, bool ellipsePoly = false)
        {
            int n = Sides(s);
            if (n > 0)
            {
                // 삼각형·오각형은 꼭짓점이 위, 사각형은 변이 수평, 육각형은 꼭짓점이 옆 (90°면 위)
                double start = n == 4 ? Math.PI / 4 : n == 6 ? (hex90 ? Math.PI / 2 : 0) : Math.PI / 2;
                return Enumerable.Range(0, n).Select(i => new TxVertex(a * Math.Cos(start + i * 2 * Math.PI / n), a * Math.Sin(start + i * 2 * Math.PI / n))).ToList();
            }
            switch (s)
            {
                case TxShape.Rect:
                    return new List<TxVertex> { new TxVertex(-a, -b), new TxVertex(a, -b), new TxVertex(a, b), new TxVertex(-a, b) };
                case TxShape.Diamond:
                    return new List<TxVertex> { new TxVertex(-a, 0), new TxVertex(0, -b), new TxVertex(a, 0), new TxVertex(0, b) };
                case TxShape.HexLong:
                    double c = Math.Max(a - b * 0.6, 0);
                    return new List<TxVertex> { new TxVertex(-a, 0), new TxVertex(-c, -b), new TxVertex(c, -b), new TxVertex(a, 0), new TxVertex(c, b), new TxVertex(-c, b) };
                case TxShape.RoundHalf:
                    return Rounded(a, b, b);
                case TxShape.RoundRadius:
                    return Rounded(a, b, Math.Min(Math.Max(r, 0), Math.Min(a, b)));
                case TxShape.Ellipse when ellipsePoly:
                    return Enumerable.Range(0, 48).Select(i => new TxVertex(a * Math.Cos(i * Math.PI / 24), b * Math.Sin(i * Math.PI / 24))).ToList();
                default: return null;
            }
        }

        /// <summary>모서리 반지름 r인 사각형 (r = b면 양 끝 반원)</summary>
        private static List<TxVertex> Rounded(double a, double b, double r)
        {
            if (r <= 1e-12) return Outline(TxShape.Rect, a, b);
            double q = Math.Tan(Math.PI / 8);   // 90° 호의 볼록
            var v = new List<TxVertex>
            {
                new TxVertex(-a + r, -b), new TxVertex(a - r, -b, q), new TxVertex(a, -b + r), new TxVertex(a, b - r, q),
                new TxVertex(a - r, b), new TxVertex(-a + r, b, q), new TxVertex(-a, b - r), new TxVertex(-a, -b + r, q),
            };
            // 반원이면 직선 길이 0인 변을 뺀다
            var res = new List<TxVertex>();
            for (int i = 0; i < v.Count; i++)
            {
                var p = v[i]; var nx = v[(i + 1) % v.Count];
                if (Math.Abs(p.X - nx.X) < 1e-9 && Math.Abs(p.Y - nx.Y) < 1e-9) continue;
                res.Add(p);
            }
            return res;
        }

        /// <summary>BC 번호 글자: 시작 + 증분×k, 자리 수(0 채움)·소수 자리, 머리말·꼬리말. 숫자 없이면 머리말+꼬리말만.</summary>
        public static string Numbered(double start, double step, int k, int digits, int decimals, string prefix, string suffix, bool noNumber = false)
        {
            if (noNumber) return (prefix ?? "") + (suffix ?? "");
            double v = start + step * k;
            var s = TxMath.Format(Math.Abs(v), Math.Max(decimals, 0));
            int dot = s.IndexOf('.');
            int intLen = dot < 0 ? s.Length : dot;
            if (digits > intLen) s = new string('0', digits - intLen) + s;
            if (v < 0 && TxMath.RoundTo(v, Math.Max(decimals, 0), RoundMode.Round) != 0) s = "-" + s;
            return (prefix ?? "") + s + (suffix ?? "");
        }

        /// <summary>거꾸로 읽히지 않게: 90°보다 크고 270° 이하인 각은 180° 돌린다</summary>
        public static double Readable(double ang)
        {
            double a = Norm(ang);
            return a > Math.PI / 2 + 1e-9 && a <= Math.PI * 1.5 + 1e-9 ? Norm(a + Math.PI) : a;
        }

        public static double Norm(double a)
        {
            a %= 2 * Math.PI;
            return a < 0 ? a + 2 * Math.PI : a;
        }

        /// <summary>
        /// 선 위 글자 위치 (시작에서 잰 거리). Middle = 가운데 (vertexDist가 있으면 정점 사이 가운데마다),
        /// Spacing = value 간격 (value, 2·value … 길이 미만), Count = value개 고르게 (구간 가운데).
        /// </summary>
        public static List<double> Stations(double length, TxCount mode, double value, IList<double> vertexDist = null)
        {
            var res = new List<double>();
            if (length <= 1e-12) return res;
            switch (mode)
            {
                case TxCount.Spacing:
                    if (value <= 1e-12) break;
                    for (double d = value; d < length - 1e-9 && res.Count < 10000; d += value) res.Add(d);
                    break;
                case TxCount.Count:
                    int n = Math.Max(1, (int)Math.Round(value));
                    for (int i = 0; i < n; i++) res.Add(length * (i + 0.5) / n);
                    break;
                default:
                    if (vertexDist != null && vertexDist.Count > 2)
                        for (int i = 0; i + 1 < vertexDist.Count; i++)
                        {
                            if (vertexDist[i + 1] - vertexDist[i] > 1e-9) res.Add((vertexDist[i] + vertexDist[i + 1]) / 2);
                        }
                    else res.Add(length / 2);
                    break;
            }
            return res;
        }

        /// <summary>쉼표 목록 나누기 (빈 칸 뺌)</summary>
        public static List<string> SplitList(string s) =>
            (s ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();

        /// <summary>목록 다음 순번: 고른 문자 내용이 목록에 있으면 그다음, 없으면 처음 (끝이면 처음으로)</summary>
        public static int NextAfter(IList<string> list, string current)
        {
            if (list == null || list.Count == 0) return -1;
            int i = list.IndexOf((current ?? "").Trim());
            return i < 0 ? 0 : (i + 1) % list.Count;
        }

        /// <summary>곡선 따라 글자 거리: 글자 폭들과 간격으로 각 글자 가운데의 거리 (가운데 = center)</summary>
        public static List<double> Spread(IList<double> widths, double gap, double center)
        {
            double total = widths.Sum() + gap * Math.Max(widths.Count - 1, 0);
            double d = center - total / 2;
            var res = new List<double>();
            foreach (var w in widths) { res.Add(d + w / 2); d += w + gap; }
            return res;
        }

        // ── 글꼴 외곽선 ───────────────────────────────────────

        /// <summary>
        /// TrueType 글꼴의 글자 외곽선 (닫힌 고리들). 좌표는 글자 왼쪽 아래 = (0,0), 위가 +Y, 단위는 크기 100 기준.
        /// precision 0~20: 곡선 부분을 나누는 정도 (기본 5). 글꼴이 없으면 빈 목록.
        /// </summary>
        public static List<List<(double x, double y)>> Outlines(string text, string family, bool bold, bool italic, int precision)
        {
            var res = new List<List<(double x, double y)>>();
            if (string.IsNullOrEmpty(text) || string.IsNullOrWhiteSpace(family)) return res;
            FontFamily ff;
            try { ff = new FontFamily(family.Trim()); } catch (ArgumentException) { return res; }
            using (ff)
            using (var gp = new GraphicsPath())
            {
                var style = (bold ? FontStyle.Bold : 0) | (italic ? FontStyle.Italic : 0);
                if (!ff.IsStyleAvailable(style)) style = FontStyle.Regular;
                const float em = 100f;
                using (var fmt = (StringFormat)StringFormat.GenericTypographic.Clone())
                {
                    fmt.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
                    gp.AddString(text, ff, (int)style, em, new PointF(0, 0), fmt);
                }
                if (gp.PointCount == 0) return res;
                float flat = (float)(0.5 / (1 + Math.Max(0, Math.Min(precision, 20))));
                gp.Flatten(null, flat);
                var pts = gp.PathPoints;
                var types = gp.PathTypes;
                var cur = new List<(double x, double y)>();
                for (int i = 0; i < pts.Length; i++)
                {
                    int t = types[i] & 0x07;
                    if (t == 0 && cur.Count > 0) { Close(res, cur); cur = new List<(double x, double y)>(); }
                    // 화면 좌표(아래가 +Y)를 도면 좌표로
                    cur.Add((pts[i].X, -pts[i].Y));
                    if ((types[i] & 0x80) != 0) { Close(res, cur); cur = new List<(double x, double y)>(); }
                }
                Close(res, cur);
            }
            // 왼쪽 아래를 (0,0)으로
            if (res.Count > 0)
            {
                double mx = res.SelectMany(l => l).Min(p => p.x), my = res.SelectMany(l => l).Min(p => p.y);
                res = res.Select(l => l.Select(p => (p.x - mx, p.y - my)).ToList()).ToList();
            }
            return res;
        }

        /// <summary>글꼴 파일(arial.ttf 등)의 글꼴 이름. 상대 이름이면 Windows 글꼴 폴더에서 찾는다. 못 찾으면 null.</summary>
        public static string FamilyOf(string fontFile)
        {
            if (string.IsNullOrWhiteSpace(fontFile)) return null;
            var ext = System.IO.Path.GetExtension(fontFile).ToLowerInvariant();
            if (ext != ".ttf" && ext != ".ttc" && ext != ".otf") return null;
            var path = System.IO.Path.IsPathRooted(fontFile) ? fontFile : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), fontFile);
            if (!System.IO.File.Exists(path)) return null;
            try
            {
                using (var pfc = new System.Drawing.Text.PrivateFontCollection())
                {
                    pfc.AddFontFile(path);
                    return pfc.Families.Length > 0 ? pfc.Families[0].Name : null;
                }
            }
            catch (Exception) { return null; }
        }

        private static void Close(List<List<(double x, double y)>> res, List<(double x, double y)> loop)
        {
            // 끝점이 시작점과 같으면 뺀다, 너무 작은 고리는 버린다
            while (loop.Count > 1 && Math.Abs(loop[0].x - loop[loop.Count - 1].x) < 1e-6 && Math.Abs(loop[0].y - loop[loop.Count - 1].y) < 1e-6) loop.RemoveAt(loop.Count - 1);
            if (loop.Count >= 3) res.Add(loop);
        }
    }
}

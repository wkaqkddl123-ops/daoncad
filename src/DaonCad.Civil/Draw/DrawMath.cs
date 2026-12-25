using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DaonCad.Civil.Draw
{
    public enum SlopeKind
    {
        [DaonCad.Core.Label("1 : S (수직 1 기준)")] OneToS,
        [DaonCad.Core.Label("S : 1 (수평 1 기준)")] SToOne,
        [DaonCad.Core.Label("백분율 (%)")] Percent,
        [DaonCad.Core.Label("각도 (°)")] Degree,
    }

    /// <summary>SLLINE 실행 중 경사 입력 방식 (별표 * 의미)</summary>
    public enum SlopeStarMode
    {
        [DaonCad.Core.Label("사면 경사 기본, % 입력 시 * (예: 2*)")] SlopeDefault,
        [DaonCad.Core.Label("% 기본, 사면 경사 입력 시 * (예: 1.5*)")] PercentDefault,
        [DaonCad.Core.Label("항상 % 입력")] AlwaysPercent,
        [DaonCad.Core.Label("항상 사면 경사(1:S) 입력")] AlwaysSlope,
    }

    public enum WallKind
    {
        [DaonCad.Core.Label("역T형 옹벽")] InvertedT,
        [DaonCad.Core.Label("L형 옹벽")] LShape,
        [DaonCad.Core.Label("반중력식 옹벽")] SemiGravity,
    }

    /// <summary>
    /// 토목 › 그리기 20개 명령 순수 계산 로직 (AutoCAD 의존 없음 — 단위 테스트 가능).
    /// </summary>
    public static class DrawMath
    {
        private const double Eps = 1e-9;

        // ── 1. SLLINE / SLMARK (경사선·경사 표시) ──────────────────

        /// <summary>
        /// 경사 입력값(1:S, S:1, %, 각도)을 실제 수직/수평 비율(dy/dx, 무차원 양수)로 변환한다.
        /// skewDeg가 90이 아니면 사각 단면 보정(sin θ)을 적용한다.
        /// </summary>
        public static double SlopeRatio(SlopeKind kind, double val, double skewDeg = 90.0)
        {
            double a = Math.Abs(val);
            if (a < Eps) return 0;
            double sinSkew = Math.Sin(Math.Max(5.0, Math.Min(175.0, Math.Abs(skewDeg))) * Math.PI / 180.0);
            if (sinSkew < 1e-4) sinSkew = 1.0;

            switch (kind)
            {
                case SlopeKind.OneToS:
                    return (1.0 / a) * sinSkew;
                case SlopeKind.SToOne:
                    return a * sinSkew;
                case SlopeKind.Percent:
                    return a / 100.0;
                case SlopeKind.Degree:
                    return Math.Tan(a * Math.PI / 180.0);
                default:
                    return 1.0 / a;
            }
        }

        /// <summary>
        /// 기준점에서 수평거리(runM) 또는 수직높이(riseM)로 경사선 끝점 변위(도면 단위 dx, dy)를 계산한다.
        /// hScale=1000이면 1m = 도면 1.0, vScale=200이면 수직 1m = 도면 5.0.
        /// </summary>
        public static (double dx, double dy) SlopeDelta(
            SlopeKind kind, double slopeVal, double distM, bool byHorizontal,
            int signX = 1, int signY = -1, double hScale = 1000, double vScale = 1000, double skewDeg = 90)
        {
            double r = SlopeRatio(kind, slopeVal, skewDeg);
            double uH = 1000.0 / (hScale <= 0 ? 1000 : hScale);
            double uV = 1000.0 / (vScale <= 0 ? 1000 : vScale);
            double d = Math.Abs(distM);
            double runM, riseM;
            if (byHorizontal)
            {
                runM = d;
                riseM = d * r;
            }
            else
            {
                riseM = d;
                runM = r > Eps ? d / r : 0;
            }
            return ((signX >= 0 ? 1 : -1) * runM * uH, (signY >= 0 ? 1 : -1) * riseM * uV);
        }

        /// <summary>도면 두 점 사이의 실거리(dH, dV) 및 경사 제원을 계산한다.</summary>
        public static (double dH, double dV, double percent, double oneToS, double sToOne, double deg) AnalyzeSlope(
            double x1, double y1, double x2, double y2, double hScale = 1000, double vScale = 1000)
        {
            double uH = 1000.0 / (hScale <= 0 ? 1000 : hScale);
            double uV = 1000.0 / (vScale <= 0 ? 1000 : vScale);
            double dH = Math.Abs(x2 - x1) / uH;
            double dV = (y2 - y1) / uV;
            double absV = Math.Abs(dV);
            double pct = dH > Eps ? (dV / dH) * 100.0 : 0;
            double oneToS = absV > Eps ? dH / absV : 0;
            double sToOne = dH > Eps ? absV / dH : 0;
            double deg = Math.Atan2(absV, Math.Max(Eps, dH)) * 180.0 / Math.PI;
            return (dH, dV, pct, oneToS, sToOne, deg);
        }

        /// <summary>경사 표기 문자열 생성 (1:S, S:1, %, 각도)</summary>
        public static string FormatSlope(
            double x1, double y1, double x2, double y2, SlopeKind kind, int decimals = 1,
            string prefix = "", bool showSign = false, bool parenSign = false, bool noSpace = true,
            double hScale = 1000, double vScale = 1000)
        {
            var (_, dV, pct, oneToS, sToOne, deg) = AnalyzeSlope(x1, y1, x2, y2, hScale, vScale);
            string f = "F" + Math.Max(0, decimals);
            string sep = noSpace ? ":" : " : ";
            string sign = "";
            if (showSign && Math.Abs(dV) > Eps)
            {
                string s = dV >= 0 ? "+" : "-";
                sign = parenSign ? $"({s})" : s;
            }
            switch (kind)
            {
                case SlopeKind.OneToS:
                    return $"{prefix}1{sep}{oneToS.ToString(f, CultureInfo.InvariantCulture)}";
                case SlopeKind.SToOne:
                    return $"{prefix}{sToOne.ToString(f, CultureInfo.InvariantCulture)}{sep}1";
                case SlopeKind.Percent:
                    return $"{prefix}{sign}{Math.Abs(pct).ToString(f, CultureInfo.InvariantCulture)}%";
                case SlopeKind.Degree:
                    return $"{prefix}{sign}{deg.ToString(f, CultureInfo.InvariantCulture)}°";
                default:
                    return $"{prefix}1:{oneToS.ToString(f, CultureInfo.InvariantCulture)}";
            }
        }

        /// <summary>
        /// SLLINE 실행 중 경사 입력 해석. "1.5", "2*", "1:1.5", "2%", "-1.5" 등.
        /// 별표(*)의 의미는 mode에 따른다. "1:" 접두는 항상 사면, "%" 접미는 항상 % 로 본다.
        /// 항상-% 모드에서 사면 입력, 항상-사면 모드에서 % 입력은 거부(false).
        /// </summary>
        public static bool TryParseSlopeInput(string text, SlopeStarMode mode, out SlopeKind kind, out double value)
        {
            kind = SlopeKind.OneToS; value = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string t = text.Trim().Replace(" ", "");
            bool star = t.EndsWith("*");
            if (star) t = t.TrimEnd('*');
            bool pctMark = t.EndsWith("%");
            if (pctMark) t = t.TrimEnd('%');
            bool ratio = false;
            if (t.StartsWith("1:")) { t = t.Substring(2); ratio = true; }
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ||
                double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) < Eps) return false;
            bool isPercent;
            if (pctMark) isPercent = true;
            else if (ratio) isPercent = false;
            else
            {
                switch (mode)
                {
                    case SlopeStarMode.PercentDefault: isPercent = !star; break;
                    case SlopeStarMode.AlwaysPercent: isPercent = true; break;
                    case SlopeStarMode.AlwaysSlope: isPercent = false; break;
                    default: isPercent = star; break;
                }
            }
            if (mode == SlopeStarMode.AlwaysPercent && !isPercent) return false;
            if (mode == SlopeStarMode.AlwaysSlope && isPercent) return false;
            kind = isPercent ? SlopeKind.Percent : SlopeKind.OneToS;
            value = v;
            return true;
        }

        /// <summary>SLLINE 경사 입력 프롬프트 문구 (입력 방식별)</summary>
        public static string SlopeInputPrompt(SlopeStarMode mode)
        {
            switch (mode)
            {
                case SlopeStarMode.PercentDefault: return "% 경사 입력 (사면 경사 입력시 *사용 - 예:1.5*)";
                case SlopeStarMode.AlwaysPercent: return "% 경사 입력 (예:2)";
                case SlopeStarMode.AlwaysSlope: return "사면 경사 입력 (예:1.5)";
                default: return "사면 경사 입력 (% 입력시 *사용 - 예:2*)";
            }
        }

        /// <summary>현재 경사 설정의 표시 문자 (프롬프트 기본값 표기용)</summary>
        public static string SlopeValueText(SlopeKind kind, double value)
        {
            string v = value.ToString("0.###", CultureInfo.InvariantCulture);
            switch (kind)
            {
                case SlopeKind.Percent: return v + "%";
                case SlopeKind.SToOne: return v + ":1";
                case SlopeKind.Degree: return v + "°";
                default: return "1:" + v;
            }
        }

        /// <summary>
        /// SLLINE 수직 방향 부호. 방향점이 시작점보다 아래면 값과 무관하게 하향(-1),
        /// 위면 값의 부호대로(+ 위, - 아래), 수평이면 horizontalDown=true 시 항상 하향, 아니면 값의 부호대로.
        /// </summary>
        public static int SlopeSignY(double dirDy, double value, bool horizontalDown, double tol = 1e-7)
        {
            if (Math.Abs(dirDy) <= tol) return horizontalDown ? -1 : (value >= 0 ? 1 : -1);
            if (dirDy < 0) return -1;
            return value >= 0 ? 1 : -1;
        }

        /// <summary>평면 두 점의 수평 거리(m)와 각 점 EL로 경사 문자 생성 (SLMARK 평면 모드)</summary>
        public static string FormatPlanSlope(double distM, double el1, double el2, SlopeKind kind, int decimals = 1,
            string prefix = "", bool showSign = false, bool parenSign = false, bool noSpace = true)
            => FormatSlope(0, el1, Math.Abs(distM), el2, kind, decimals, prefix, showSign, parenSign, noSpace, 1000, 1000);

        /// <summary>
        /// 삼각 기호 두 변에 적을 숫자. verticalOne=true면 수직 변 "1"·수평 변 S(=dH/|dV|),
        /// false면 수평 변 "1"·수직 변 (=|dV|/dH). 경사가 0이거나 수직이면 빈 문자.
        /// </summary>
        public static (string hText, string vText) TriangleLegTexts(double dH, double dV, bool verticalOne, int decimals)
        {
            double h = Math.Abs(dH), v = Math.Abs(dV);
            if (h < Eps || v < Eps) return ("", "");
            string f = "F" + Math.Max(0, decimals);
            return verticalOne
                ? ((h / v).ToString(f, CultureInfo.InvariantCulture), "1")
                : ("1", (v / h).ToString(f, CultureInfo.InvariantCulture));
        }

        /// <summary>경사 삼각 기호 꼭짓점 3개(직각점, 수평점, 수직점) 계산</summary>
        public static ((double x, double y) corner, (double x, double y) pH, (double x, double y) pV) SlopeTriangle(
            (double x, double y) a, (double x, double y) b, double size, bool above = true)
        {
            double mx = (a.x + b.x) * 0.5, my = (a.y + b.y) * 0.5;
            double dx = b.x - a.x, dy = b.y - a.y;
            if (Math.Abs(dx) < Eps) dx = Eps;
            double r = Math.Abs(dy / dx);
            double w = size / Math.Sqrt(1 + r * r);
            double h = w * r;
            double sx = dx >= 0 ? 1 : -1;
            double sy = dy >= 0 ? 1 : -1;
            if (above)
            {
                var pH = (mx - sx * w * 0.5, my - sy * h * 0.5);
                var pV = (mx + sx * w * 0.5, my + sy * h * 0.5);
                var corner = (pH.Item1, pV.Item2);
                return (corner, pH, pV);
            }
            else
            {
                var pH = (mx + sx * w * 0.5, my + sy * h * 0.5);
                var pV = (mx - sx * w * 0.5, my - sy * h * 0.5);
                var corner = (pH.Item1, pV.Item2);
                return (corner, pH, pV);
            }
        }

        // ── 2. CVCORNER (가각 그리기: + DU031 GAGAK) ──────────────

        public sealed class CornerResult
        {
            public (double x, double y) Intersection { get; set; }
            public (double x, double y) CutA { get; set; }
            public (double x, double y) CutB { get; set; }
            public (double x, double y) KeepEndA { get; set; }
            public (double x, double y) KeepEndB { get; set; }
            public double LegA { get; set; }
            public double LegB { get; set; }
            public double ChordLength { get; set; }
            public double Bulge { get; set; }
        }

        /// <summary>
        /// 두 선분(a1-a2, b1-b2)의 교차점과 가각 절단점(CutA, CutB)을 계산한다.
        /// byChordLength=true이면 입력값(lenA)을 도로 가각 모퉁이 사선 길이(현 길이)로 보고 대칭 변 길이를 역산한다.
        /// </summary>
        public static CornerResult ComputeCorner(
            (double x, double y) a1, (double x, double y) a2,
            (double x, double y) b1, (double x, double y) b2,
            double lenA, double lenB, bool byChordLength = false, bool arcCorner = false)
        {
            double dax = a2.x - a1.x, day = a2.y - a1.y;
            double dbx = b2.x - b1.x, dby = b2.y - b1.y;
            double det = dax * (-dby) - day * (-dbx);
            if (Math.Abs(det) < Eps) return null;

            double rhsX = b1.x - a1.x, rhsY = b1.y - a1.y;
            double t = (rhsX * (-dby) - rhsY * (-dbx)) / det;
            var ip = (x: a1.x + t * dax, y: a1.y + t * day);

            // 교차점에서 더 먼 끝점을 남길 끝점(KeepEnd)으로 선택
            double da1 = Dist(ip, a1), da2 = Dist(ip, a2);
            var keepA = da1 >= da2 ? a1 : a2;
            double db1 = Dist(ip, b1), db2 = Dist(ip, b2);
            var keepB = db1 >= db2 ? b1 : b2;

            var ua = Unit((keepA.x - ip.x, keepA.y - ip.y));
            var ub = Unit((keepB.x - ip.x, keepB.y - ip.y));
            double dot = Math.Max(-1.0, Math.Min(1.0, ua.x * ub.x + ua.y * ub.y));
            double ang = Math.Acos(dot);
            if (ang < 1e-5 || ang > Math.PI - 1e-5) return null;

            double la = Math.Max(0.01, lenA);
            double lb = Math.Max(0.01, lenB);
            if (byChordLength)
            {
                double halfSin = Math.Sin(ang * 0.5);
                if (halfSin < 1e-5) return null;
                la = lb = la / (2.0 * halfSin);
            }

            var cutA = (x: ip.x + ua.x * la, y: ip.y + ua.y * la);
            var cutB = (x: ip.x + ub.x * lb, y: ip.y + ub.y * lb);
            double chord = Dist(cutA, cutB);
            double bulge = 0;
            if (arcCorner)
            {
                double cross = ua.x * ub.y - ua.y * ub.x;
                double sweep = Math.PI - ang;
                bulge = (cross >= 0 ? -1 : 1) * Math.Tan(sweep * 0.25);
            }

            return new CornerResult
            {
                Intersection = ip,
                CutA = cutA,
                CutB = cutB,
                KeepEndA = keepA,
                KeepEndB = keepB,
                LegA = la,
                LegB = lb,
                ChordLength = chord,
                Bulge = bulge,
            };
        }

        // ── 3. CVPIPE (배수관 그리기) ───────────────────────────

        /// <summary>관경(mm) 및 관종별 표준 관 두께(m) 반환 (흄관/VR관/파형강관)</summary>
        public static double StandardPipeWallM(double diaMm, string pipeKind = "흄관")
        {
            if (pipeKind != null && pipeKind.IndexOf("파형", StringComparison.OrdinalIgnoreCase) >= 0)
                return 0.004;
            if (diaMm <= 300) return 0.035;
            if (diaMm <= 450) return 0.042;
            if (diaMm <= 600) return 0.050;
            if (diaMm <= 800) return 0.065;
            if (diaMm <= 1000) return 0.082;
            if (diaMm <= 1200) return 0.095;
            if (diaMm <= 1500) return 0.115;
            return 0.140;
        }

        public sealed class PipeDrawResult
        {
            public ((double x, double y) a, (double x, double y) b) CenterLine { get; set; }
            public ((double x, double y) a, (double x, double y) b) InnerBottom { get; set; }
            public ((double x, double y) a, (double x, double y) b) InnerTop { get; set; }
            public ((double x, double y) a, (double x, double y) b) OuterBottom { get; set; }
            public ((double x, double y) a, (double x, double y) b) OuterTop { get; set; }
            public double LengthM { get; set; }
            public double SlopePct { get; set; }
            public string Label { get; set; }
        }

        /// <summary>
        /// 관저(또는 중심) 시작·끝점과 관경(mm)·두께(m)로 횡배수관 복선 좌표를 계산한다.
        /// offsetPerpendicular=true이면 관 진행방향에 직각(Offset), false이면 수직(Copy)으로 띄운다.
        /// </summary>
        public static PipeDrawResult BuildPipe(
            (double x, double y) p1, (double x, double y) p2,
            double diaMm, double wallThickM = 0, bool offsetPerpendicular = true, double scale = 1000)
        {
            double u = 1000.0 / (scale <= 0 ? 1000 : scale);
            double dM = Math.Max(0.1, diaMm / 1000.0);
            double tM = wallThickM > 0 ? wallThickM : StandardPipeWallM(diaMm);
            double dDraw = dM * u, tDraw = tM * u;

            double dx = p2.x - p1.x, dy = p2.y - p1.y;
            double lenDraw = Math.Sqrt(dx * dx + dy * dy);
            double lenM = lenDraw / u;
            double horizM = Math.Abs(dx) / u;
            double slopePct = horizM > Eps ? (Math.Abs(dy) / u) / horizM * 100.0 : 0;

            double nx = 0, ny = 1;
            if (offsetPerpendicular && lenDraw > Eps)
            {
                nx = -dy / lenDraw;
                ny = dx / lenDraw;
                if (ny < 0) { nx = -nx; ny = -ny; }
            }

            (double x, double y) Shift((double x, double y) p, double off) => (p.x + nx * off, p.y + ny * off);

            return new PipeDrawResult
            {
                OuterBottom = (Shift(p1, -tDraw), Shift(p2, -tDraw)),
                InnerBottom = (p1, p2),
                CenterLine = (Shift(p1, dDraw * 0.5), Shift(p2, dDraw * 0.5)),
                InnerTop = (Shift(p1, dDraw), Shift(p2, dDraw)),
                OuterTop = (Shift(p1, dDraw + tDraw), Shift(p2, dDraw + tDraw)),
                LengthM = lenM,
                SlopePct = slopePct,
                Label = $"D{(int)Math.Round(diaMm)} L={lenM:F2}m (S={slopePct:F1}%)",
            };
        }

        // ── 4. STDBOX (암거 표준도 단면: + DU031 boxDB) ──────────

        public sealed class BoxCulvertSpec
        {
            public int Cells { get; set; } = 1;
            public double B { get; set; } = 2.0;          // 내공폭 (m)
            public double H { get; set; } = 2.0;          // 내공고 (m)
            public double TopSlab { get; set; } = 0.30;   // 상부슬래브 두께 (m)
            public double BotSlab { get; set; } = 0.35;   // 하부슬래브 두께 (m)
            public double OuterWall { get; set; } = 0.30; // 외벽 두께 (m)
            public double MidWall { get; set; } = 0.25;   // 중간벽 두께 (m)
            public double HaunchW { get; set; } = 0.20;   // 헌치 폭 (m)
            public double HaunchH { get; set; } = 0.20;   // 헌치 높이 (m)
            public double LeanThick { get; set; } = 0.10; // 버림 콘크리트 두께 (m)
            public double LeanMargin { get; set; } = 0.10;// 버림 좌우 여유 (m)
        }

        public sealed class BoxCulvertGeom
        {
            public List<(double x, double y)> OuterLoop { get; set; } = new List<(double x, double y)>();
            public List<List<(double x, double y)>> InnerLoops { get; set; } = new List<List<(double x, double y)>>();
            public List<(double x, double y)> LeanLoop { get; set; } = new List<(double x, double y)>();
            public double TotalWidthM { get; set; }
            public double TotalHeightM { get; set; }
        }

        /// <summary>암거 표준 단면(외곽 + 내공 헌치 다각형 + 버림콘크리트) 좌표를 생성한다 (origin = 하단 중앙).</summary>
        public static BoxCulvertGeom BuildBoxCulvert((double x, double y) origin, BoxCulvertSpec s, double scale = 1000)
        {
            int n = Math.Max(1, Math.Min(4, s.Cells));
            double u = 1000.0 / (scale <= 0 ? 1000 : scale);
            double totalW = 2 * s.OuterWall + n * s.B + (n - 1) * s.MidWall;
            double totalH = s.BotSlab + s.H + s.TopSlab;

            double x0 = origin.x - totalW * 0.5 * u;
            double x1 = origin.x + totalW * 0.5 * u;
            double y0 = origin.y;
            double y1 = origin.y + totalH * u;

            var g = new BoxCulvertGeom
            {
                TotalWidthM = totalW,
                TotalHeightM = totalH,
                OuterLoop = new List<(double x, double y)> { (x0, y0), (x1, y0), (x1, y1), (x0, y1) },
            };

            if (s.LeanThick > 0)
            {
                double lx0 = x0 - s.LeanMargin * u, lx1 = x1 + s.LeanMargin * u;
                double ly0 = y0 - s.LeanThick * u;
                g.LeanLoop = new List<(double x, double y)> { (lx0, ly0), (lx1, ly0), (lx1, y0), (lx0, y0) };
            }

            double hw = Math.Min(s.HaunchW, s.B * 0.3) * u;
            double hh = Math.Min(s.HaunchH, s.H * 0.3) * u;
            for (int i = 0; i < n; i++)
            {
                double cx0 = x0 + (s.OuterWall + i * (s.B + s.MidWall)) * u;
                double cx1 = cx0 + s.B * u;
                double cy0 = y0 + s.BotSlab * u;
                double cy1 = cy0 + s.H * u;

                var cell = new List<(double x, double y)>();
                if (hw > Eps && hh > Eps)
                {
                    cell.Add((cx0 + hw, cy0));
                    cell.Add((cx1 - hw, cy0));
                    cell.Add((cx1, cy0 + hh));
                    cell.Add((cx1, cy1 - hh));
                    cell.Add((cx1 - hw, cy1));
                    cell.Add((cx0 + hw, cy1));
                    cell.Add((cx0, cy1 - hh));
                    cell.Add((cx0, cy0 + hh));
                }
                else
                {
                    cell.Add((cx0, cy0));
                    cell.Add((cx1, cy0));
                    cell.Add((cx1, cy1));
                    cell.Add((cx0, cy1));
                }
                g.InnerLoops.Add(cell);
            }
            return g;
        }

        // ── 5. STDWALL (옹벽 표준도 단면: + DU031 derdStu) ───────

        public sealed class RetainingWallSpec
        {
            public WallKind Kind { get; set; } = WallKind.InvertedT;
            public double H { get; set; } = 4.0;          // 옹벽 전체 높이 (m)
            public double BaseWidth { get; set; } = 2.6;  // 저판 전체 폭 B (m)
            public double BaseThick { get; set; } = 0.50; // 저판 두께 (m)
            public double ToeWidth { get; set; } = 0.70;  // 앞굽 폭 (m)
            public double TopWidth { get; set; } = 0.35;  // 천단 폭 (m)
            public double StemBotWidth { get; set; } = 0.55; // 벽체 하단 폭 (m)
            public double LeanThick { get; set; } = 0.10; // 버림 두께 (m)
            public double LeanMargin { get; set; } = 0.10;// 버림 여유폭 (m)
            public double BermWidth { get; set; } = 0.70; // 상단 소단 폭 (m)
            public bool FacingRight { get; set; } = false;// false=전면이 왼쪽, true=전면이 오른쪽
        }

        /// <summary>옹벽 형식과 높이 H(m)에 따른 국토부 표준도 제원 자동 산정</summary>
        public static RetainingWallSpec DefaultWallSpec(WallKind kind, double h, bool facingRight = false)
        {
            h = Math.Max(1.0, h);
            if (kind == WallKind.LShape)
            {
                return new RetainingWallSpec
                {
                    Kind = kind, H = h,
                    BaseWidth = Math.Round(h * 0.60, 2),
                    BaseThick = Math.Round(Math.Max(0.35, h * 0.12), 2),
                    ToeWidth = 0.15,
                    TopWidth = 0.30,
                    StemBotWidth = Math.Round(Math.Max(0.35, h * 0.12), 2),
                    FacingRight = facingRight,
                };
            }
            if (kind == WallKind.SemiGravity)
            {
                return new RetainingWallSpec
                {
                    Kind = kind, H = h,
                    BaseWidth = Math.Round(h * 0.58, 2),
                    BaseThick = Math.Round(Math.Max(0.45, h * 0.16), 2),
                    ToeWidth = Math.Round(h * 0.12, 2),
                    TopWidth = 0.50,
                    StemBotWidth = Math.Round(Math.Max(0.70, h * 0.32), 2),
                    FacingRight = facingRight,
                };
            }
            return new RetainingWallSpec
            {
                Kind = WallKind.InvertedT, H = h,
                BaseWidth = Math.Round(h * 0.65, 2),
                BaseThick = Math.Round(Math.Max(0.40, h * 0.12), 2),
                ToeWidth = Math.Round(h * 0.18, 2),
                TopWidth = 0.35,
                StemBotWidth = Math.Round(Math.Max(0.40, 0.35 + (h - sMin(h)) * 0.05), 2),
                FacingRight = facingRight,
            };
            double sMin(double v) => Math.Min(1.0, v);
        }

        /// <summary>옹벽 단면 외곽 다각형 및 버림콘크리트 다각형 생성 (origin = 앞굽 하단 모서리)</summary>
        public static (List<(double x, double y)> wallLoop, List<(double x, double y)> leanLoop, List<(double x, double y)> bermLine) BuildRetainingWall(
            (double x, double y) origin, RetainingWallSpec s, double scale = 1000)
        {
            double u = 1000.0 / (scale <= 0 ? 1000 : scale);
            int dir = s.FacingRight ? -1 : 1; // 배면(채움) 방향: 전면이 왼쪽이면 배면은 +X(오른쪽)
            (double x, double y) P(double dxM, double dyM) => (origin.x + dir * dxM * u, origin.y + dyM * u);

            double b = Math.Max(0.5, s.BaseWidth);
            double bt = Math.Max(0.2, Math.Min(s.H * 0.5, s.BaseThick));
            double toe = Math.Max(0, Math.Min(b * 0.6, s.ToeWidth));
            double topW = Math.Max(0.25, s.TopWidth);
            double botW = Math.Max(topW, s.StemBotWidth);
            double stemH = s.H - bt;
            double frontSlant = Math.Min(0.02 * stemH, (botW - topW) * 0.3);

            var wall = new List<(double x, double y)>
            {
                P(0, 0),
                P(b, 0),
                P(b, bt),
                P(toe + botW, bt),
                P(toe + frontSlant + topW, s.H),
                P(toe + frontSlant, s.H),
                P(toe, bt),
                P(0, bt),
            };

            var lean = new List<(double x, double y)>();
            if (s.LeanThick > 0)
            {
                double m = s.LeanMargin;
                lean.Add(P(-m, -s.LeanThick));
                lean.Add(P(b + m, -s.LeanThick));
                lean.Add(P(b + m, 0));
                lean.Add(P(-m, 0));
            }

            var berm = new List<(double x, double y)>();
            if (s.BermWidth > 0)
            {
                double bx = toe + frontSlant + topW;
                berm.Add(P(bx, s.H - 0.1));
                berm.Add(P(bx + s.BermWidth, s.H - 0.1));
            }
            return (wall, lean, berm);
        }

        // ── 6. STDMH (맨홀 표준도 단면/평면: + DU031 mhDB) ────────

        public sealed class ManholeSpec
        {
            public int Grade { get; set; } = 1;            // 1호~4호
            public bool IsCircular { get; set; } = true;
            public double InnerDia { get; set; } = 0.90;   // 내경 (m)
            public double Height { get; set; } = 2.50;     // 전체 높이 (m)
            public double WallThick { get; set; } = 0.20;  // 벽체 두께 (m)
            public double TopSlab { get; set; } = 0.20;    // 상부 슬래브 두께 (m)
            public double BotSlab { get; set; } = 0.25;    // 하부 슬래브 두께 (m)
            public double CoverDia { get; set; } = 0.60;   // 뚜껑 내경 (m)
            public double NeckHeight { get; set; } = 0.25; // 뚜껑/조절링 높이 (m)
            public double LeanThick { get; set; } = 0.10;  // 버림 두께 (m)
        }

        public static ManholeSpec DefaultManholeSpec(int grade, double height = 2.5)
        {
            int g = Math.Max(1, Math.Min(4, grade));
            double dia = g == 1 ? 0.90 : g == 2 ? 1.20 : g == 3 ? 1.50 : 1.80;
            double wt = g <= 2 ? 0.20 : 0.25;
            return new ManholeSpec
            {
                Grade = g,
                IsCircular = g <= 2,
                InnerDia = dia,
                Height = Math.Max(1.2, height),
                WallThick = wt,
                TopSlab = wt,
                BotSlab = wt + 0.05,
                CoverDia = 0.60,
                NeckHeight = 0.25,
                LeanThick = 0.10,
            };
        }

        public static (List<(double x, double y)> outerBody, List<(double x, double y)> innerChamber, List<(double x, double y)> neckBox, List<(double x, double y)> leanBox)
            BuildManholeSection((double x, double y) bottomCenter, ManholeSpec s, double hScale = 1000, double vScale = 1000)
        {
            double uH = 1000.0 / (hScale <= 0 ? 1000 : hScale);
            double uV = 1000.0 / (vScale <= 0 ? 1000 : vScale);
            double bodyW = s.InnerDia + 2 * s.WallThick;
            double bodyH = Math.Max(0.8, s.Height - s.NeckHeight);

            double x0 = bottomCenter.x - bodyW * 0.5 * uH;
            double x1 = bottomCenter.x + bodyW * 0.5 * uH;
            double y0 = bottomCenter.y;
            double y1 = bottomCenter.y + bodyH * uV;

            var outer = new List<(double x, double y)> { (x0, y0), (x1, y0), (x1, y1), (x0, y1) };
            double ix0 = bottomCenter.x - s.InnerDia * 0.5 * uH;
            double ix1 = bottomCenter.x + s.InnerDia * 0.5 * uH;
            double iy0 = y0 + s.BotSlab * uV;
            double iy1 = y1 - s.TopSlab * uV;
            var inner = new List<(double x, double y)> { (ix0, iy0), (ix1, iy0), (ix1, iy1), (ix0, iy1) };

            double nx0 = bottomCenter.x - (s.CoverDia * 0.5 + 0.12) * uH;
            double nx1 = bottomCenter.x + (s.CoverDia * 0.5 + 0.12) * uH;
            double ny1 = y1 + s.NeckHeight * uV;
            var neck = new List<(double x, double y)> { (nx0, y1), (nx1, y1), (nx1, ny1), (nx0, ny1) };

            var lean = new List<(double x, double y)>();
            if (s.LeanThick > 0)
            {
                double lx0 = x0 - 0.10 * uH, lx1 = x1 + 0.10 * uH;
                double ly0 = y0 - s.LeanThick * uV;
                lean.AddRange(new[] { (lx0, ly0), (lx1, ly0), (lx1, y0), (lx0, y0) });
            }
            return (outer, inner, neck, lean);
        }

        // ── 7~13. 도로 노면표시·테이퍼·집수정 (RDCROSS ~ RDWIDTH) ────

        /// <summary>횡단보도(RDCROSS) 줄무늬 사각형 다각형 목록 생성</summary>
        public static List<List<(double x, double y)>> CrosswalkStripes(
            (double x, double y) p1, (double x, double y) p2,
            double crosswalkWidth = 4.0, double stripeW = 0.45, double gapW = 0.45, double scale = 1000)
        {
            var stripes = new List<List<(double x, double y)>>();
            double u = 1000.0 / (scale <= 0 ? 1000 : scale);
            double dx = p2.x - p1.x, dy = p2.y - p1.y;
            double span = Math.Sqrt(dx * dx + dy * dy);
            if (span < Eps) return stripes;

            double ux = dx / span, uy = dy / span;
            double nx = -uy, ny = ux;
            double cw = Math.Max(0.5, crosswalkWidth) * u;
            double sw = Math.Max(0.1, stripeW) * u;
            double gw = Math.Max(0.1, gapW) * u;
            double pitch = sw + gw;

            int count = Math.Max(1, (int)Math.Floor((span + gw) / pitch));
            double totalUsed = count * sw + (count - 1) * gw;
            double startOff = Math.Max(0, (span - totalUsed) * 0.5);

            for (int i = 0; i < count; i++)
            {
                double s0 = startOff + i * pitch;
                double s1 = s0 + sw;
                if (s1 > span + 1e-6) break;
                var a = (p1.x + ux * s0 - nx * cw * 0.5, p1.y + uy * s0 - ny * cw * 0.5);
                var b = (p1.x + ux * s1 - nx * cw * 0.5, p1.y + uy * s1 - ny * cw * 0.5);
                var c = (p1.x + ux * s1 + nx * cw * 0.5, p1.y + uy * s1 + ny * cw * 0.5);
                var d = (p1.x + ux * s0 + nx * cw * 0.5, p1.y + uy * s0 + ny * cw * 0.5);
                stripes.Add(new List<(double x, double y)> { a, b, c, d });
            }
            return stripes;
        }

        /// <summary>과속방지턱(RDHUMP) 외곽 사각형 및 내부 빗금/다이아몬드 다각형 생성</summary>
        public static (List<(double x, double y)> outer, List<List<(double x, double y)>> bands) SpeedHump(
            (double x, double y) p1, (double x, double y) p2, double humpLength = 3.6, double bandWidth = 0.5, double scale = 1000)
        {
            double u = 1000.0 / (scale <= 0 ? 1000 : scale);
            double dx = p2.x - p1.x, dy = p2.y - p1.y;
            double roadW = Math.Sqrt(dx * dx + dy * dy);
            if (roadW < Eps) return (new List<(double x, double y)>(), new List<List<(double x, double y)>>());

            double ux = dx / roadW, uy = dy / roadW;
            double nx = -uy, ny = ux;
            double hl = Math.Max(0.5, humpLength) * u;
            double bw = Math.Max(0.2, bandWidth) * u;

            (double x, double y) Pt(double s, double n) => (p1.x + ux * s + nx * n, p1.y + uy * s + ny * n);
            var outer = new List<(double x, double y)>
            {
                Pt(0, -hl * 0.5), Pt(roadW, -hl * 0.5), Pt(roadW, hl * 0.5), Pt(0, hl * 0.5)
            };

            var bands = new List<List<(double x, double y)>>();
            int nBands = Math.Max(1, (int)Math.Floor(roadW / (bw * 2)));
            double step = roadW / (nBands * 2.0);
            for (int i = 0; i < nBands; i++)
            {
                double s0 = (2 * i + 0.5) * step;
                double s1 = s0 + step;
                double sMid = (s0 + s1) * 0.5;
                bands.Add(new List<(double x, double y)>
                {
                    Pt(s0, 0), Pt(sMid, -hl * 0.5), Pt(s1, 0), Pt(sMid, hl * 0.5)
                });
            }
            return (outer, bands);
        }

        /// <summary>갈매기 노면표시(RDCHEVRON) V자형 폴리선 목록 생성</summary>
        public static List<List<(double x, double y)>> ChevronLines(
            (double x, double y) pStart, (double x, double y) pEnd,
            double startWidth = 0.8, double endWidth = 3.5, double spacing = 1.45, double scale = 1000)
        {
            var list = new List<List<(double x, double y)>>();
            double u = 1000.0 / (scale <= 0 ? 1000 : scale);
            double dx = pEnd.x - pStart.x, dy = pEnd.y - pStart.y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < Eps) return list;

            double ux = dx / len, uy = dy / len;
            double nx = -uy, ny = ux;
            double step = Math.Max(0.2, spacing) * u;
            double w0 = Math.Max(0.1, startWidth) * u;
            double w1 = Math.Max(0.1, endWidth) * u;

            for (double d = 0; d <= len + 1e-6; d += step)
            {
                double t = Math.Min(1.0, d / len);
                double halfW = (w0 + (w1 - w0) * t) * 0.5;
                double back = halfW * 0.8;
                var apex = (pStart.x + ux * d, pStart.y + uy * d);
                var left = (apex.Item1 - ux * back + nx * halfW, apex.Item2 - uy * back + ny * halfW);
                var right = (apex.Item1 - ux * back - nx * halfW, apex.Item2 - uy * back - ny * halfW);
                list.Add(new List<(double x, double y)> { left, apex, right });
            }
            return list;
        }

        /// <summary>도로 테이퍼(RDTAPER) 완화구간 오프셋 비율 (0~1 구간에서 직선 또는 S자 코사인/3차곡선 보간)</summary>
        public static double TaperOffset(double t, double startOffset, double endOffset, bool smoothS)
        {
            double c = Math.Max(0.0, Math.Min(1.0, t));
            double ratio = smoothS ? (3 * c * c - 2 * c * c * c) : c;
            return startOffset + (endOffset - startOffset) * ratio;
        }

        /// <summary>집수정 심볼(RDINLET: 외곽 사각형 + 대각선) 좌표 계산</summary>
        public static (List<(double x, double y)> box, ((double x, double y) a, (double x, double y) b) diag) CatchBasinSymbol(
            (double x, double y) center, double angleRad, double lengthM = 1.0, double widthM = 0.8, double scale = 1000)
        {
            double u = 1000.0 / (scale <= 0 ? 1000 : scale);
            double hl = lengthM * 0.5 * u, hw = widthM * 0.5 * u;
            double cos = Math.Cos(angleRad), sin = Math.Sin(angleRad);
            (double x, double y) Pt(double lx, double ly) =>
                (center.x + lx * cos - ly * sin, center.y + lx * sin + ly * cos);
            var p0 = Pt(-hl, -hw);
            var p1 = Pt(hl, -hw);
            var p2 = Pt(hl, hw);
            var p3 = Pt(-hl, hw);
            return (new List<(double x, double y)> { p0, p1, p2, p3 }, (p0, p2));
        }

        // ── 도로·노면 매뉴얼 보완 (대조, 2026-12-15) ──

        /// <summary>
        /// 횡단보도 줄무늬 (범위 지정판). p1→p2 = 보행 방향, 줄무늬는 across 방향(없으면 p1→p2 직각)으로 놓인다.
        /// acrossFromM~acrossToM = 줄무늬가 놓일 폭 구간(m, across 방향 부호 거리), startPadM/endPadM = 시·종점 여유(화살표 자리).
        /// 사각(across 지정)이면 줄무늬가 평행사변형이 된다.
        /// </summary>
        public static List<List<(double x, double y)>> CrosswalkStripesRange(
            (double x, double y) p1, (double x, double y) p2,
            double acrossFromM, double acrossToM, double startPadM, double endPadM,
            double stripeW = 0.45, double gapW = 0.45, double scale = 1000, (double x, double y)? acrossDir = null)
        {
            var stripes = new List<List<(double x, double y)>>();
            double u = 1000.0 / (scale <= 0 ? 1000 : scale);
            double dx = p2.x - p1.x, dy = p2.y - p1.y;
            double span = Math.Sqrt(dx * dx + dy * dy);
            if (span < Eps) return stripes;
            double ux = dx / span, uy = dy / span;
            double ax = -uy, ay = ux;
            if (acrossDir.HasValue)
            {
                double l = Math.Sqrt(acrossDir.Value.x * acrossDir.Value.x + acrossDir.Value.y * acrossDir.Value.y);
                double sx = l > Eps ? acrossDir.Value.x / l : ax, sy = l > Eps ? acrossDir.Value.y / l : ay;
                // 보행 방향과 거의 나란하면 사각 무시
                if (Math.Abs(sx * uy - sy * ux) > 0.05)
                {
                    if (sx * ax + sy * ay < 0) { sx = -sx; sy = -sy; }
                    ax = sx; ay = sy;
                }
            }
            double sw = Math.Max(0.1, stripeW) * u, gw = Math.Max(0.05, gapW) * u, pitch = sw + gw;
            double a0 = startPadM * u, a1 = span - endPadM * u;
            double avail = a1 - a0;
            if (avail < sw - 1e-9) return stripes;
            int count = Math.Max(1, (int)Math.Floor((avail + gw) / pitch));
            double used = count * sw + (count - 1) * gw;
            double off = a0 + Math.Max(0, (avail - used) * 0.5);
            double f0 = acrossFromM * u, f1 = acrossToM * u;
            for (int i = 0; i < count; i++)
            {
                double s0 = off + i * pitch, s1 = s0 + sw;
                if (s1 > a1 + 1e-6) break;
                stripes.Add(new List<(double x, double y)>
                {
                    (p1.x + ux * s0 + ax * f0, p1.y + uy * s0 + ay * f0),
                    (p1.x + ux * s1 + ax * f0, p1.y + uy * s1 + ay * f0),
                    (p1.x + ux * s1 + ax * f1, p1.y + uy * s1 + ay * f1),
                    (p1.x + ux * s0 + ax * f1, p1.y + uy * s0 + ay * f1),
                });
            }
            return stripes;
        }

        /// <summary>
        /// 횡단보도 폭 구간 나누기: 폭 ≥ 양방향 구분 폭이면 사이 간격을 두고 2등분, 아니면 하나.
        /// 반환 = (from, to) m 목록 (중심 0 기준, across 방향 부호 거리).
        /// </summary>
        public static List<(double from, double to)> CrosswalkBands(double widthM, double twoWayMinWidthM, double centerGapM)
        {
            double w = Math.Max(0.5, widthM);
            if (twoWayMinWidthM > 0 && w >= twoWayMinWidthM - 1e-9)
            {
                double g = Math.Max(0, Math.Min(centerGapM, w * 0.5));
                return new List<(double from, double to)> { (-w * 0.5, -g * 0.5), (g * 0.5, w * 0.5) };
            }
            return new List<(double from, double to)> { (-w * 0.5, w * 0.5) };
        }

        /// <summary>보행자 유도 화살표 다각형 (꼬리 tail에서 dir 방향, 길이·폭 m). 꼬리 폭 = 폭의 40%, 머리 길이 = 길이의 40%.</summary>
        public static List<(double x, double y)> PedestrianArrow((double x, double y) tail, (double x, double y) dir,
            double lengthM, double widthM, double scale = 1000)
        {
            double u = 1000.0 / (scale <= 0 ? 1000 : scale);
            double l = Math.Sqrt(dir.x * dir.x + dir.y * dir.y);
            if (l < Eps) return new List<(double x, double y)>();
            double dxu = dir.x / l, dyu = dir.y / l, nx = -dyu, ny = dxu;
            double L = Math.Max(0.1, lengthM) * u, W = Math.Max(0.1, widthM) * u;
            double head = L * 0.4, sh = W * 0.2, hw = W * 0.5;
            (double x, double y) P(double a, double b) => (tail.x + dxu * a + nx * b, tail.y + dyu * a + ny * b);
            return new List<(double x, double y)>
            {
                P(0, -sh), P(L - head, -sh), P(L - head, -hw), P(L, 0), P(L - head, hw), P(L - head, sh), P(0, sh)
            };
        }

        /// <summary>
        /// 어린이 보호구역 30km 노면 표지 (2.0 × 2.8 m) — 도로 왼쪽 점 p1 → 오른쪽 점 p2 기준 양방향 2개.
        /// p1 쪽 절반은 방지턱 앞(−법선) 쪽, p2 쪽 절반은 +법선 쪽에 놓고, 각 차로 진행 차량이 읽도록 회전각을 준다.
        /// </summary>
        public static List<(List<(double x, double y)> box, (double x, double y) center, double rotation)> SchoolZoneMarks(
            (double x, double y) p1, (double x, double y) p2, double humpLengthM, double scale = 1000, double gapM = 1.0)
        {
            var res = new List<(List<(double x, double y)> box, (double x, double y) center, double rotation)>();
            double u = 1000.0 / (scale <= 0 ? 1000 : scale);
            double dx = p2.x - p1.x, dy = p2.y - p1.y, w = Math.Sqrt(dx * dx + dy * dy);
            if (w < Eps) return res;
            double ux = dx / w, uy = dy / w, nx = -uy, ny = ux;
            double bw = 2.0 * u, bl = 2.8 * u, dist = (Math.Max(0.5, humpLengthM) * 0.5 + Math.Max(0, gapM) + 1.4) * u;
            foreach (var (frac, side) in new[] { (0.25, -1.0), (0.75, 1.0) })
            {
                double cx = p1.x + ux * w * frac + nx * dist * side, cy = p1.y + uy * w * frac + ny * dist * side;
                (double x, double y) P(double a, double b) => (cx + ux * a + nx * b, cy + uy * a + ny * b);
                var box = new List<(double x, double y)> { P(-bw / 2, -bl / 2), P(bw / 2, -bl / 2), P(bw / 2, bl / 2), P(-bw / 2, bl / 2) };
                double rot = Math.Atan2(uy, ux) + (side > 0 ? Math.PI : 0);
                res.Add((box, (cx, cy), rot));
            }
            return res;
        }

        /// <summary>구간 s0~s1(순서 무관)에 간격 step으로 놓는 측점 목록 (시작점 포함, 끝점은 간격이 맞을 때만).</summary>
        public static List<double> StationsBetween(double s0, double s1, double step)
        {
            var res = new List<double>();
            double a = Math.Min(s0, s1), b = Math.Max(s0, s1);
            if (step <= Eps) { res.Add(a); if (b - a > Eps) res.Add(b); return res; }
            int n = (int)Math.Floor((b - a) / step + 1e-9);
            for (int i = 0; i <= n; i++) res.Add(a + i * step);
            return res;
        }

        /// <summary>길이 length를 도색 paint·빈 gap 반복으로 나눈 도색 구간 (start부터 시작)</summary>
        public static List<(double a, double b)> DashSegments(double length, double paint, double gap, double start = 0)
        {
            var res = new List<(double a, double b)>();
            if (length <= Eps || paint <= Eps) return res;
            double pitch = paint + Math.Max(0, gap);
            for (double s = Math.Max(0, start); s < length - 1e-9; s += pitch)
                res.Add((s, Math.Min(length, s + paint)));
            return res;
        }

        /// <summary>색깔 유도선 위 갈매기(진행 방향 표시) ＞ 모양: 중심 at, 진행 방향 dir, 유도선 폭 laneW(도면 단위)</summary>
        public static List<(double x, double y)> GuideChevron((double x, double y) at, (double x, double y) dir, double laneW)
        {
            double l = Math.Sqrt(dir.x * dir.x + dir.y * dir.y);
            if (l < Eps || laneW <= Eps) return new List<(double x, double y)>();
            double dxu = dir.x / l, dyu = dir.y / l, nx = -dyu, ny = dxu, h = laneW * 0.5;
            return new List<(double x, double y)>
            {
                (at.x - dxu * h * 0.5 + nx * h, at.y - dyu * h * 0.5 + ny * h),
                (at.x + dxu * h * 0.5, at.y + dyu * h * 0.5),
                (at.x - dxu * h * 0.5 - nx * h, at.y - dyu * h * 0.5 - ny * h),
            };
        }

        /// <summary>
        /// 차로 폭 목록: 위치점 기준 각 차선까지의 부호 거리(offsets, 도면 단위)를 정렬해 이웃 간 폭(m)을 만든다.
        /// excludeAtLeastM/excludeAtMostM 가 있으면 그 이상/이하 폭은 뺀다(중분대·측대 등). 반환 = (from, to, widthM).
        /// </summary>
        public static List<(double from, double to, double widthM)> LaneWidths(IEnumerable<double> offsets, double scale = 1000,
            double? excludeAtLeastM = null, double? excludeAtMostM = null)
        {
            double u = 1000.0 / (scale <= 0 ? 1000 : scale);
            var o = offsets.OrderBy(v => v).ToList();
            var res = new List<(double from, double to, double widthM)>();
            for (int i = 0; i + 1 < o.Count; i++)
            {
                double w = (o[i + 1] - o[i]) / u;
                if (w < 1e-6) continue;
                if (excludeAtLeastM.HasValue && w >= excludeAtLeastM.Value - 1e-9) continue;
                if (excludeAtMostM.HasValue && w <= excludeAtMostM.Value + 1e-9) continue;
                res.Add((o[i], o[i + 1], w));
            }
            return res;
        }

        // ── 14. CVLEAN (버림 콘크리트) ─────────────────────────

        /// <summary>구조물 바닥 두 점(p1, p2)으로 버림 콘크리트 4점 사각형을 생성한다.</summary>
        public static List<(double x, double y)> LeanConcrete(
            (double x, double y) p1, (double x, double y) p2,
            double thickM = 0.10, double marginM = 0.10, double scale = 1000)
        {
            double u = 1000.0 / (scale <= 0 ? 1000 : scale);
            double dx = p2.x - p1.x, dy = p2.y - p1.y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < Eps) return new List<(double x, double y)>();

            double ux = dx / len, uy = dy / len;
            // 아래쪽 법선
            double nx = uy, ny = -ux;
            if (ny > 0) { nx = -nx; ny = -ny; }

            double m = marginM * u, t = thickM * u;
            var a = (p1.x - ux * m, p1.y - uy * m);
            var b = (p2.x + ux * m, p2.y + uy * m);
            var c = (b.Item1 + nx * t, b.Item2 + ny * t);
            var d = (a.Item1 + nx * t, a.Item2 + ny * t);
            return new List<(double x, double y)> { a, b, c, d };
        }

        // ── 15. CVGRID (좌표 GRID) ─────────────────────────────

        /// <summary>영역(min~max) 안의 격자 눈금 위치 목록 반환 (snapToStep=true면 간격 배수에 맞춤)</summary>
        public static List<double> GridTicks(double minVal, double maxVal, double step, bool snapToStep = true)
        {
            var res = new List<double>();
            if (step <= Eps) return res;
            double lo = Math.Min(minVal, maxVal), hi = Math.Max(minVal, maxVal);
            double start = snapToStep ? Math.Ceiling((lo - 1e-9) / step) * step : lo;
            for (int i = 0; i < 10000; i++)
            {
                double v = start + i * step;
                if (v > hi + 1e-7) break;
                res.Add(Math.Round(v, 6));
            }
            return res;
        }

        // ── 16. CVBORE (주상도 그리기) ────────────────────────

        public sealed class BoreStratum
        {
            public string Name { get; set; }
            public double DepthTo { get; set; }
            public string NValue { get; set; }
        }

        public sealed class BoreLayerBox
        {
            public string Name { get; set; }
            public double TopDepth { get; set; }
            public double BotDepth { get; set; }
            public double Thickness => BotDepth - TopDepth;
            public double TopEl { get; set; }
            public double BotEl { get; set; }
            public double TopY { get; set; }
            public double BotY { get; set; }
            public string HatchPattern { get; set; }
            public string NValue { get; set; }
        }

        /// <summary>"매립층:1.5:8/30;풍화토:4.5:22/30;풍화암:8.0:50/15;연암:12.0:50/5" 문자열을 파싱하고 주상도 구간을 계산한다.</summary>
        public static List<BoreLayerBox> BuildBoreLayers(
            string specText, double groundEl, double topY, double vScale = 1000)
        {
            double uV = 1000.0 / (vScale <= 0 ? 1000 : vScale);
            var list = new List<BoreLayerBox>();
            if (string.IsNullOrWhiteSpace(specText)) return list;

            double prevDepth = 0;
            foreach (var raw in specText.Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = raw.Split(':').Select(p => p.Trim()).ToArray();
                if (parts.Length < 2) continue;
                string name = parts[0];
                if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double depthTo)) continue;
                if (depthTo <= prevDepth + 1e-6) depthTo = prevDepth + Math.Max(0.5, depthTo);
                string nVal = parts.Length >= 3 ? parts[2] : "";

                list.Add(new BoreLayerBox
                {
                    Name = name,
                    TopDepth = prevDepth,
                    BotDepth = depthTo,
                    TopEl = groundEl - prevDepth,
                    BotEl = groundEl - depthTo,
                    TopY = topY - prevDepth * uV,
                    BotY = topY - depthTo * uV,
                    HatchPattern = SoilHatchPattern(name),
                    NValue = nVal,
                });
                prevDepth = depthTo;
            }
            return list;
        }

        public static string SoilHatchPattern(string name)
        {
            if (string.IsNullOrEmpty(name)) return "ANSI31";
            if (name.Contains("경암")) return "ANSI37";
            if (name.Contains("연암")) return "ANSI33";
            if (name.Contains("풍화암")) return "ANSI32";
            if (name.Contains("풍화토")) return "ANSI31";
            return "EARTH";
        }


        public sealed class WallDevNode
        {
            public double Sta { get; set; }
            public double FoundEl { get; set; }
            public double TopEl { get; set; }
            public double BaseThick { get; set; } = 0.5;
        }

        public sealed class WallDevPanel
        {
            public double StartSta { get; set; }
            public double EndSta { get; set; }
            public double Length => EndSta - StartSta;
            public double StartFoundEl { get; set; }
            public double EndFoundEl { get; set; }
            public double StartTopEl { get; set; }
            public double EndTopEl { get; set; }
            public double DesignHeight { get; set; }
        }

        /// <summary>옹벽 전개도 측점 노드들을 신축이음 간격(jointSpan)으로 분할하고 패널별 계획 높이를 계산한다.</summary>
        public static List<WallDevPanel> BuildWallDevelopment(
            IList<WallDevNode> nodes, double jointSpan = 20.0, bool roundHalfMeter = false, IEnumerable<double> extraBreaks = null)
        {
            var panels = new List<WallDevPanel>();
            if (nodes == null || nodes.Count < 2) return panels;
            var sorted = nodes.OrderBy(n => n.Sta).ToList();

            var breaks = new SortedSet<double>();
            foreach (var n in sorted) breaks.Add(Math.Round(n.Sta, 4));
            if (extraBreaks != null)
                foreach (var b in extraBreaks)
                    if (b > sorted[0].Sta + 1e-6 && b < sorted[sorted.Count - 1].Sta - 1e-6) breaks.Add(Math.Round(b, 4));
            if (jointSpan > 0.5)
            {
                double s0 = sorted[0].Sta, s1 = sorted[sorted.Count - 1].Sta;
                for (double s = Math.Ceiling((s0 + 1e-6) / jointSpan) * jointSpan; s < s1 - 1e-6; s += jointSpan)
                    breaks.Add(Math.Round(s, 4));
            }

            double Interp(double sta, Func<WallDevNode, double> sel)
            {
                if (sta <= sorted[0].Sta) return sel(sorted[0]);
                for (int i = 0; i + 1 < sorted.Count; i++)
                {
                    if (sta <= sorted[i + 1].Sta + 1e-6)
                    {
                        double span = sorted[i + 1].Sta - sorted[i].Sta;
                        double t = span > Eps ? (sta - sorted[i].Sta) / span : 0;
                        return sel(sorted[i]) + (sel(sorted[i + 1]) - sel(sorted[i])) * t;
                    }
                }
                return sel(sorted[sorted.Count - 1]);
            }

            var stas = breaks.ToList();
            for (int i = 0; i + 1 < stas.Count; i++)
            {
                double sa = stas[i], sb = stas[i + 1];
                if (sb - sa < 1e-4) continue;
                double fa = Interp(sa, x => x.FoundEl), fb = Interp(sb, x => x.FoundEl);
                double ta = Interp(sa, x => x.TopEl), tb = Interp(sb, x => x.TopEl);
                double hMax = Math.Max(ta - fa, tb - fb);
                if (roundHalfMeter)
                    hMax = Math.Ceiling(hMax * 2.0 - 1e-6) * 0.5;
                panels.Add(new WallDevPanel
                {
                    StartSta = sa, EndSta = sb,
                    StartFoundEl = fa, EndFoundEl = fb,
                    StartTopEl = roundHalfMeter ? fa + hMax : ta,
                    EndTopEl = roundHalfMeter ? fb + hMax : tb,
                    DesignHeight = hMax,
                });
            }
            return panels;
        }

        // ── 18. STREVDEV (호안 전개도) ────────────────────────

        public sealed class RevetNode
        {
            public double Sta { get; set; }
            public double BedEl { get; set; }
            public double TopEl { get; set; }
            public double SlopeN { get; set; } = 1.5;
            public double FdnDepth { get; set; } = 1.0;
            /// <summary>곡선 반지름 (m, 0 = 직선). + = 호안이 곡선 바깥쪽, − = 안쪽</summary>
            public double Radius { get; set; }
            /// <summary>선형 중심 ~ 호안머리 거리 (m, 곡선부 보정용)</summary>
            public double TopOffset { get; set; }
        }

        /// <summary>
        /// radius 부호 + = 호안이 곡선 바깥(연장 늘어남), − = 안쪽(줄어듦), 0 = 직선. 반환 (호안머리 연장, 호안기초 연장).
        /// </summary>
        public static (double top, double bottom) RevetCurveLengths(double centerLen, double radius, double topOffset, double horiz)
        {
            if (Math.Abs(radius) < Eps || centerLen <= 0) return (centerLen, centerLen);
            double r = Math.Abs(radius), sgn = radius > 0 ? 1 : -1;
            double rt = Math.Max(0, r + sgn * topOffset), rb = Math.Max(0, r + sgn * (topOffset + horiz));
            return (centerLen * rt / r, centerLen * rb / r);
        }

        /// <summary>
        /// 예: 59.95 / 20 / 0 자리 → 20, 20, 19.95. 맞춘 값이 최대 연장을 넘으면 내림, 나머지가 범위를 벗어나면 그냥 등분. decimals &lt; 0 이면 그대로 등분.
        /// </summary>
        public static List<double> ExpansionJointLengths(double length, double maxJoint, int decimals = -1)
        {
            var res = new List<double>();
            if (length <= Eps) return res;
            if (maxJoint <= Eps || length <= maxJoint + 1e-9) { res.Add(length); return res; }
            int n = (int)Math.Ceiling(length / maxJoint - 1e-9);
            double each = length / n;
            if (decimals >= 0)
            {
                double f = Math.Pow(10, Math.Min(6, decimals));
                double r = Math.Round(each * f, MidpointRounding.AwayFromZero) / f;
                if (r > maxJoint + 1e-9) r = Math.Floor(each * f + 1e-9) / f;
                double last = length - r * (n - 1);
                if (r > Eps && last > Eps && last <= maxJoint + 1e-9) each = r;
            }
            for (int i = 0; i < n - 1; i++) res.Add(each);
            res.Add(length - each * (n - 1));
            return res;
        }

        /// <summary>측점 목록(입력 구간 경계)에서 구간마다 ExpansionJointLengths 로 나눈 신축이음 측점(경계 제외)</summary>
        public static List<double> WallJointStations(IEnumerable<double> nodeStas, double maxJoint, int decimals = -1)
        {
            var s = nodeStas.Distinct().OrderBy(v => v).ToList();
            var res = new List<double>();
            for (int i = 0; i + 1 < s.Count; i++)
            {
                double acc = s[i];
                var parts = ExpansionJointLengths(s[i + 1] - s[i], maxJoint, decimals);
                for (int k = 0; k + 1 < parts.Count; k++) { acc += parts[k]; res.Add(Math.Round(acc, 6)); }
            }
            return res;
        }

        /// <summary>점이 다각형 안에 있는가 (짝홀 규칙)</summary>
        public static bool PointInPolygon((double x, double y) p, IList<(double x, double y)> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                var a = poly[i]; var b = poly[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        /// <summary>선분 a-b 를 다각형(ㄷ자 등 오목 포함) 안쪽 부분들로 자른다</summary>
        public static List<((double x, double y) a, (double x, double y) b)> ClipSegmentToPolygon(
            (double x, double y) a, (double x, double y) b, IList<(double x, double y)> poly)
        {
            var res = new List<((double x, double y) a, (double x, double y) b)>();
            if (poly == null || poly.Count < 3) return res;
            double dx = b.x - a.x, dy = b.y - a.y;
            var ts = new List<double> { 0, 1 };
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                var p = poly[j]; var q = poly[i];
                double ex = q.x - p.x, ey = q.y - p.y;
                double den = dx * ey - dy * ex;
                if (Math.Abs(den) < 1e-12) continue;
                double t = ((p.x - a.x) * ey - (p.y - a.y) * ex) / den;
                double s = ((p.x - a.x) * dy - (p.y - a.y) * dx) / den;
                if (t > 1e-12 && t < 1 - 1e-12 && s >= -1e-12 && s <= 1 + 1e-12) ts.Add(t);
            }
            ts = ts.Distinct().OrderBy(t => t).ToList();
            for (int k = 0; k + 1 < ts.Count; k++)
            {
                double t0 = ts[k], t1 = ts[k + 1];
                if (t1 - t0 < 1e-9) continue;
                double tm = (t0 + t1) * 0.5;
                if (!PointInPolygon((a.x + dx * tm, a.y + dy * tm), poly)) continue;
                var p0 = (a.x + dx * t0, a.y + dy * t0); var p1 = (a.x + dx * t1, a.y + dy * t1);
                if (res.Count > 0 && Math.Abs(res[res.Count - 1].b.x - p0.Item1) < 1e-9 && Math.Abs(res[res.Count - 1].b.y - p0.Item2) < 1e-9)
                    res[res.Count - 1] = (res[res.Count - 1].a, p1);
                else res.Add((p0, p1));
            }
            return res;
        }

        /// <summary>
        /// 누가깊이 = 숫자 문자, 지층이름 = 숫자 아닌 문자, N치 = '/' 포함 문자. 각각 위→아래(y 큰 순) 정렬해 짝짓는다.
        /// 반환 = "이름:깊이:N;..." (BuildBoreLayers 입력 형식).
        /// </summary>
        public static string BoreSpecFromTexts(IEnumerable<(string text, double y)> depthTexts,
            IEnumerable<(string text, double y)> nameTexts, IEnumerable<(string text, double y)> nTexts)
        {
            var depths = (depthTexts ?? Enumerable.Empty<(string text, double y)>())
                .Select(t => (v: ParseLooseNumber(t.text), t.y)).Where(t => t.v.HasValue).OrderByDescending(t => t.y).Select(t => t.v.Value).ToList();
            var names = (nameTexts ?? Enumerable.Empty<(string text, double y)>())
                .Where(t => !string.IsNullOrWhiteSpace(t.text) && !ParseLooseNumber(t.text).HasValue && !t.text.Contains("/"))
                .OrderByDescending(t => t.y).Select(t => t.text.Trim()).ToList();
            var ns = (nTexts ?? Enumerable.Empty<(string text, double y)>())
                .Where(t => t.text != null && t.text.Contains("/")).OrderByDescending(t => t.y).Select(t => t.text.Trim()).ToList();
            var parts = new List<string>();
            for (int i = 0; i < depths.Count; i++)
            {
                string nm = i < names.Count ? names[i].Replace(":", " ").Replace(";", " ") : $"지층{i + 1}";
                string nv = i < ns.Count ? ns[i] : "";
                parts.Add($"{nm}:{depths[i].ToString("0.###", CultureInfo.InvariantCulture)}:{nv}");
            }
            return string.Join(";", parts);
        }

        private static double? ParseLooseNumber(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var t = s.Trim().TrimStart('-', '+', 'G', 'L', '.').Replace("m", "").Replace(",", "").Trim();
            return double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : (double?)null;
        }

        public sealed class RevetSegment
        {
            public double StartSta { get; set; }
            public double EndSta { get; set; }
            public double Length => EndSta - StartSta;
            public double StartSlopeLen { get; set; }
            public double EndSlopeLen { get; set; }
            public double Area => 0.5 * (StartSlopeLen + EndSlopeLen) * Length;
            public double FdnVolume { get; set; }
        }

        /// <summary>호안 전개도 구간별 사면장(비탈면 길이 = dH * √(1+N²))과 호안 면적을 산출한다.</summary>
        public static List<RevetSegment> BuildRevetmentDevelopment(IList<RevetNode> nodes)
        {
            var segs = new List<RevetSegment>();
            if (nodes == null || nodes.Count < 2) return segs;
            var sorted = nodes.OrderBy(n => n.Sta).ToList();

            double SlopeLen(RevetNode n)
            {
                double dh = Math.Max(0, n.TopEl - n.BedEl);
                return n.SlopeN > 1.0 ? dh * Math.Sqrt(1.0 + n.SlopeN * n.SlopeN) : dh;
            }

            for (int i = 0; i + 1 < sorted.Count; i++)
            {
                var a = sorted[i];
                var b = sorted[i + 1];
                double len = b.Sta - a.Sta;
                if (len <= Eps) continue;
                double la = SlopeLen(a), lb = SlopeLen(b);
                segs.Add(new RevetSegment
                {
                    StartSta = a.Sta,
                    EndSta = b.Sta,
                    StartSlopeLen = la,
                    EndSlopeLen = lb,
                    FdnVolume = 0.5 * (a.FdnDepth + b.FdnDepth) * len,
                });
            }
            return segs;
        }

        // ── 19. SLASPECT (사면 방향 분석: ) ──────────────

        public static readonly string[] Compass8 = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        public static readonly string[] Compass8Kor = { "북(N)", "북동(NE)", "동(E)", "남동(SE)", "남(S)", "남서(SW)", "서(W)", "북서(NW)" };

        public sealed class AspectCell
        {
            public (double x, double y, double z) Center { get; set; }
            public double Area2D { get; set; }
            public double Area3D { get; set; }
            public double SlopeDeg { get; set; }
            public double AzimuthDeg { get; set; } // 북(0°) 기준 시계방향 최대하강 방위각
            public int DirectionIndex { get; set; } // 0=N .. 7=NW, -1=평지
            public string DirectionCode => DirectionIndex >= 0 && DirectionIndex < 8 ? Compass8[DirectionIndex] : "FLAT";
        }

        /// <summary>3D 삼각형 하나에서 경사도(°), 최대하강 방위각(북=0° 시계방향), 8방위 분류, 평면·경사면적을 계산한다.</summary>
        public static AspectCell AnalyzeTriangleAspect(
            (double x, double y, double z) a,
            (double x, double y, double z) b,
            (double x, double y, double z) c)
        {
            double ux = b.x - a.x, uy = b.y - a.y, uz = b.z - a.z;
            double vx = c.x - a.x, vy = c.y - a.y, vz = c.z - a.z;
            double nx = uy * vz - uz * vy;
            double ny = uz * vx - ux * vz;
            double nz = ux * vy - uy * vx;
            if (nz < 0) { nx = -nx; ny = -ny; nz = -nz; }

            double norm = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            double area3D = norm * 0.5;
            double area2D = Math.Abs(nz) * 0.5;
            var center = ((a.x + b.x + c.x) / 3.0, (a.y + b.y + c.y) / 3.0, (a.z + b.z + c.z) / 3.0);

            double nh = Math.Sqrt(nx * nx + ny * ny);
            if (nh < 1e-8 || norm < 1e-8)
            {
                return new AspectCell
                {
                    Center = center, Area2D = area2D, Area3D = area3D,
                    SlopeDeg = 0, AzimuthDeg = 0, DirectionIndex = -1,
                };
            }

            double slopeDeg = Math.Atan2(nh, nz) * 180.0 / Math.PI;
            // 법선의 수평 성분 (nx, ny)가 가리키는 방향이 곧 최대 하강(물 흐름) 방향
            double az = Math.Atan2(nx, ny) * 180.0 / Math.PI;
            if (az < 0) az += 360.0;
            int dirIdx = ((int)Math.Floor((az + 22.5) / 45.0)) % 8;

            return new AspectCell
            {
                Center = center,
                Area2D = area2D,
                Area3D = area3D,
                SlopeDeg = slopeDeg,
                AzimuthDeg = az,
                DirectionIndex = dirIdx,
            };
        }


        public sealed class TempDevNode
        {
            public double Sta { get; set; }
            public double GroundEl { get; set; }
            public double ExcavEl { get; set; }
            public double Depth => Math.Max(0, GroundEl - ExcavEl);
        }

        public sealed class TempDevSummary
        {
            public List<TempDevNode> Nodes { get; set; } = new List<TempDevNode>();
            public List<double> PileStations { get; set; } = new List<double>();
            public List<(double staA, double staB, double el, int tier)> StrutSpans { get; set; } = new List<(double, double, double, int)>();
            public double TotalLengthM { get; set; }
            public double MaxDepthM { get; set; }
            public double TotalAreaM2 { get; set; }
        }

        /// <summary>
        /// 가시설 전개도(지반선, 굴착선, H-Pile 엄지말뚝 간격, 버팀보/띠장 단별 표고 및 연장·면적)를 산출한다.
        /// </summary>
        public static TempDevSummary BuildTempShoringDev(
            IList<TempDevNode> nodes, double pileInterval = 2.0, double strutVertInterval = 2.5, double embedDepth = 1.5)
        {
            var res = new TempDevSummary();
            if (nodes == null || nodes.Count < 2) return res;
            var sorted = nodes.OrderBy(n => n.Sta).ToList();
            res.Nodes = sorted;
            double s0 = sorted[0].Sta, s1 = sorted[sorted.Count - 1].Sta;
            res.TotalLengthM = Math.Max(0, s1 - s0);
            res.MaxDepthM = sorted.Max(n => n.Depth);

            double step = Math.Max(0.5, pileInterval);
            for (double s = s0; s <= s1 + 1e-6; s += step)
                res.PileStations.Add(Math.Round(Math.Min(s1, s), 4));

            for (int i = 0; i + 1 < sorted.Count; i++)
            {
                var a = sorted[i];
                var b = sorted[i + 1];
                double len = b.Sta - a.Sta;
                if (len <= Eps) continue;
                double dA = a.Depth + Math.Max(0, embedDepth);
                double dB = b.Depth + Math.Max(0, embedDepth);
                res.TotalAreaM2 += 0.5 * (dA + dB) * len;

                double topMin = Math.Min(a.GroundEl, b.GroundEl);
                double botMax = Math.Max(a.ExcavEl, b.ExcavEl);
                if (strutVertInterval > 0.3)
                {
                    int tier = 1;
                    for (double el = topMin - strutVertInterval; el > botMax + 0.3; el -= strutVertInterval)
                    {
                        res.StrutSpans.Add((a.Sta, b.Sta, Math.Round(el, 3), tier));
                        tier++;
                    }
                }
            }
            res.TotalAreaM2 = Math.Round(res.TotalAreaM2, 2);
            return res;
        }

        // ── 21. STMSWALL (보강토옹벽 전개도·물량표: DU031 derdBlkStu) ──

        public sealed class MseWallNode
        {
            public double Sta { get; set; }
            public double FoundEl { get; set; }
            public double TopEl { get; set; }
        }

        public sealed class MseWallPanel
        {
            public double StartSta { get; set; }
            public double EndSta { get; set; }
            public double Length => EndSta - StartSta;
            public double StepFoundEl { get; set; }
            public double StepTopEl { get; set; }
            public double TotalHeight => Math.Max(0, StepTopEl - StepFoundEl);
            public double EmbedDepth { get; set; }
            public double ExposedHeight => Math.Max(0, TotalHeight - EmbedDepth);
            public double ExposedArea => Math.Round(ExposedHeight * Length, 2);
            public double EmbedArea => Math.Round(EmbedDepth * Length, 2);
            public double TotalArea => Math.Round(TotalHeight * Length, 2);
            public int BlockCourses { get; set; }
        }

        /// <summary>
        /// 보강토옹벽 측점 자료로부터 블록 단높이(blockH, 예: 0.2m)와 근입깊이(embedDepth, 예: 0.6m)를 반영한
        /// 계단식 패널 전개도 및 노출/근입/전체 면적 물량을 산출한다.
        /// </summary>
        public static List<MseWallPanel> BuildMseWallDev(
            IList<MseWallNode> nodes, double blockH = 0.20, double embedDepth = 0.60, double maxPanelSpan = 10.0)
        {
            var panels = new List<MseWallPanel>();
            if (nodes == null || nodes.Count < 2) return panels;
            var sorted = nodes.OrderBy(n => n.Sta).ToList();
            double bh = Math.Max(0.05, blockH);
            double emb = Math.Max(0, embedDepth);

            var devNodes = sorted.Select(n => new WallDevNode { Sta = n.Sta, FoundEl = n.FoundEl, TopEl = n.TopEl }).ToList();
            var rawPanels = BuildWallDevelopment(devNodes, maxPanelSpan, false);

            foreach (var p in rawPanels)
            {
                double fEl = Math.Min(p.StartFoundEl, p.EndFoundEl);
                double tEl = Math.Max(p.StartTopEl, p.EndTopEl);
                double rawH = Math.Max(bh, tEl - fEl);
                int courses = Math.Max(1, (int)Math.Ceiling((rawH - 1e-6) / bh));
                double steppedH = Math.Round(courses * bh, 3);
                panels.Add(new MseWallPanel
                {
                    StartSta = p.StartSta,
                    EndSta = p.EndSta,
                    StepFoundEl = Math.Round(fEl, 3),
                    StepTopEl = Math.Round(fEl + steppedH, 3),
                    EmbedDepth = Math.Min(steppedH, emb),
                    BlockCourses = courses,
                });
            }
            return panels;
        }


        public sealed class PipeNetSpan
        {
            public string FromMh { get; set; }
            public string ToMh { get; set; }
            public (double x, double y) P1 { get; set; }
            public (double x, double y) P2 { get; set; }
            public double LengthM { get; set; }
            public double DiaMm { get; set; }
            public double SlopePct { get; set; }
            public string PipeKind { get; set; }
            public string Label => $"{PipeKind} D{(int)Math.Round(DiaMm)} L={LengthM:F1}m (i={SlopePct:F1}%)";
        }

        /// <summary>평면 관로 정점 열로부터 맨홀 번호(MH-1..N)와 구간별 관로 제원 라벨 데이터를 생성한다.</summary>
        public static (List<(string name, double x, double y)> manholes, List<PipeNetSpan> spans) BuildPipeNetwork(
            IList<(double x, double y)> vertices, string mhPrefix = "MH-", int startNo = 1,
            string pipeKind = "THP", double diaMm = 300, double slopePct = 1.0, double scale = 1000)
        {
            var mhs = new List<(string name, double x, double y)>();
            var spans = new List<PipeNetSpan>();
            if (vertices == null || vertices.Count == 0) return (mhs, spans);

            double u = 1000.0 / (scale <= 0 ? 1000 : scale);
            for (int i = 0; i < vertices.Count; i++)
                mhs.Add(($"{mhPrefix}{startNo + i}", vertices[i].x, vertices[i].y));

            for (int i = 0; i + 1 < vertices.Count; i++)
            {
                double lenM = Math.Round(Dist(vertices[i], vertices[i + 1]) / u, 2);
                spans.Add(new PipeNetSpan
                {
                    FromMh = mhs[i].name,
                    ToMh = mhs[i + 1].name,
                    P1 = vertices[i],
                    P2 = vertices[i + 1],
                    LengthM = lenM,
                    DiaMm = diaMm,
                    SlopePct = slopePct,
                    PipeKind = pipeKind,
                });
            }
            return (mhs, spans);
        }


        public sealed class DrainTrapEntry
        {
            public string Id { get; set; }
            public string TrapType { get; set; }
            public double DiaMm { get; set; }
            public double LengthM { get; set; }
            public (double x, double y) StartPt { get; set; }
            public (double x, double y) EndPt { get; set; }
            public string Label => $"{Id} (D{(int)Math.Round(DiaMm)}, L={LengthM:F2}m)";
        }

        /// <summary>배수설비 연결관 선분 목록으로부터 번호·관경·연장 집계 행과 총연장을 산출한다.</summary>
        public static (List<DrainTrapEntry> items, double totalLengthM) BuildDrainTrapList(
            IList<((double x, double y) p1, (double x, double y) p2)> lines,
            string prefix = "DP-", int startNo = 1, string trapType = "오수받이", double diaMm = 150, double scale = 1000)
        {
            var items = new List<DrainTrapEntry>();
            if (lines == null) return (items, 0);
            double u = 1000.0 / (scale <= 0 ? 1000 : scale);
            for (int i = 0; i < lines.Count; i++)
            {
                double lenM = Math.Round(Dist(lines[i].p1, lines[i].p2) / u, 2);
                items.Add(new DrainTrapEntry
                {
                    Id = $"{prefix}{startNo + i}",
                    TrapType = trapType,
                    DiaMm = diaMm,
                    LengthM = lenM,
                    StartPt = lines[i].p1,
                    EndPt = lines[i].p2,
                });
            }
            double total = Math.Round(items.Sum(x => x.LengthM), 2);
            return (items, total);
        }

        private static double Dist((double x, double y) a, (double x, double y) b) =>
            Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y));

        private static (double x, double y) Unit((double x, double y) v)
        {
            double l = Math.Sqrt(v.x * v.x + v.y * v.y);
            return l < Eps ? (1, 0) : (v.x / l, v.y / l);
        }
    }
}

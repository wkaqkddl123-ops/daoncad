using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace DaonCad.Civil.Section
{
    /// <summary>
    /// 횡단 2차 (층따기·라운딩·사면·측구·폴대·하천 제방·GRID) 계산 — AutoCAD 형식 없음, 단위 검사 가능.
    /// 좌표는 도면 단위 (x 오른쪽, y 위). 지반선은 x 순서 폴리선.
    /// </summary>
    public static class XsMath
    {
        // 지정한 원본 창을 각 중심선 중점에 평행 이동. 완전히 포함된 객체만 묶는다.
        public static int WindowOwner(IList<(double x, double y)> centers,
            (double left, double bottom, double right, double top) window,
            (double left, double bottom, double right, double top) entity)
        {
            int owner = -1;
            for (int i = 0; i < centers.Count; i++)
            {
                var c = centers[i];
                if (entity.left < c.x + window.left - Eps || entity.right > c.x + window.right + Eps ||
                    entity.bottom < c.y + window.bottom - Eps || entity.top > c.y + window.top + Eps) continue;
                if (owner >= 0) return -2;
                owner = i;
            }
            return owner;
        }

        public static (double mark, double text) WaterPositions(double left, double right, double center,
            bool useCenter, double offset, double height, double textFactor)
        {
            double mark = (useCenter ? center : (left + right) / 2) + offset;
            return (mark, mark + height * textFactor);
        }

        private const double Eps = 1e-9;

        // ── 측점 문자 ─────────────────────────────────────

        private static readonly Regex StaRx = new Regex(@"(STA|NO)?\s*\.?\s*(-?\d+)\s*\+\s*(\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
        private static readonly Regex NoOnlyRx = new Regex(@"NO\s*\.?\s*(\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
        private static readonly Regex NumRx = new Regex(@"^\s*-?\d+(?:\.\d+)?\s*$");

        /// <summary>도면 측점 문자 → 누가거리. 괄호 안 설명은 버린다 ("1+0 (XX2교)"). 못 읽으면 null.</summary>
        public static double? StaFromText(string text, StationKind kind, double noInterval)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var s = Regex.Replace(text, @"\([^)]*\)|\[[^\]]*\]", " ");
            var m = StaRx.Match(s);
            if (m.Success)
            {
                var k = m.Groups[1].Success ? (m.Groups[1].Value.ToUpperInvariant() == "NO" ? StationKind.No : StationKind.Sta) : kind;
                double a = double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                double b = double.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
                double sign = a < 0 || m.Groups[2].Value.StartsWith("-") ? -1 : 1;
                return sign * (Math.Abs(a) * (k == StationKind.Sta ? 1000 : noInterval) + b);
            }
            var n = NoOnlyRx.Match(s);
            if (n.Success) return double.Parse(n.Groups[1].Value, CultureInfo.InvariantCulture) * noInterval;
            return IsNumber(s) ? double.Parse(s.Trim(), CultureInfo.InvariantCulture) : (double?)null;
        }

        /// <summary>숫자로만 된 문자인가 (지반고 인식 문자가 없을 때)</summary>
        public static bool IsNumber(string s) => s != null && NumRx.IsMatch(s);

        /// <summary>인식 문자 목록 (쉼표 구분) 중 하나라도 포함하나. 목록이 비면 null.</summary>
        public static bool? HasKey(string text, string keys)
        {
            var list = (keys ?? "").Split(',').Select(k => k.Trim()).Where(k => k.Length > 0).ToList();
            if (list.Count == 0) return null;
            return list.Any(k => (text ?? "").IndexOf(k, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // ── 폴리선 도움 ─────────────────────────────────────

        /// <summary>지반선의 x 위치 높이 (범위 밖이면 null)</summary>
        public static double? YAt(IList<(double x, double y)> g, double x)
        {
            for (int i = 0; i + 1 < g.Count; i++)
            {
                double x0 = Math.Min(g[i].x, g[i + 1].x), x1 = Math.Max(g[i].x, g[i + 1].x);
                if (x < x0 - Eps || x > x1 + Eps) continue;
                double dx = g[i + 1].x - g[i].x;
                if (Math.Abs(dx) < Eps) return Math.Max(g[i].y, g[i + 1].y);
                return g[i].y + (g[i + 1].y - g[i].y) * (x - g[i].x) / dx;
            }
            return null;
        }

        /// <summary>선분 a→b와 폴리선의 첫 교점 매개변수 t (0 &lt; t ≤ 1). 없으면 null.</summary>
        public static double? Hit(IList<(double x, double y)> g, (double x, double y) a, (double x, double y) b, double minT = 1e-7)
        {
            double? best = null;
            for (int i = 0; i + 1 < g.Count; i++)
                if (SectionMath.Intersect(a.x, a.y, b.x, b.y, g[i].x, g[i].y, g[i + 1].x, g[i + 1].y, out var t, out var u)
                    && t > minT && t <= 1 + Eps && u >= -Eps && u <= 1 + Eps && (best == null || t < best))
                    best = t;
            return best;
        }

        public static (double x, double y) Lerp((double x, double y) a, (double x, double y) b, double t) =>
            (a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);

        /// <summary>폴리선의 x 구간 [lo, hi] 부분 (끝은 보간)</summary>
        public static List<(double x, double y)> Clip(IList<(double x, double y)> g, double lo, double hi)
        {
            var r = new List<(double x, double y)>();
            var ylo = YAt(g, lo); if (ylo.HasValue) r.Add((lo, ylo.Value));
            r.AddRange(g.Where(p => p.x > lo + Eps && p.x < hi - Eps));
            var yhi = YAt(g, hi); if (yhi.HasValue) r.Add((hi, yhi.Value));
            return r.OrderBy(p => p.x).ToList();
        }

        // ── CUT 층따기 ───────────────────────────────────────

        /// <summary>
        /// 층따기 계단. ground = 지반선, xa·xb = 시작·끝 x (순서 무관), h = 층 높이, drain = 배수층 경사 (0.04 = 4%, 안쪽이 높게),
        /// minH = 마지막 층 최소 높이 (작으면 앞 층과 합침), excludeN = 1:N보다 완만한 구간 제외 (0 = 제외 없음).
        /// 결과: 이어진 계단 폴리선들 (구간마다).
        /// </summary>
        public static List<List<(double x, double y)>> Bench(IList<(double x, double y)> ground, double xa, double xb,
            double h, double drain, double minH, double excludeN)
        {
            var result = new List<List<(double x, double y)>>();
            if (h <= 0) return result;
            double lo = Math.Min(xa, xb), hi = Math.Max(xa, xb);
            var g = Clip(ground, lo, hi);
            if (g.Count < 2) return result;
            bool mirror = g[g.Count - 1].y < g[0].y;
            if (mirror) g = g.Select(p => (-p.x, p.y)).Reverse().ToList();

            // 가파른 구간 묶음
            var runs = new List<(int a, int b)>();
            int start = -1;
            for (int i = 0; i + 1 < g.Count; i++)
            {
                double dx = g[i + 1].x - g[i].x, dy = g[i + 1].y - g[i].y;
                bool steep = excludeN <= 0 ? dy > -Eps : dx < Eps || dy / dx >= 1 / excludeN - Eps;
                if (steep && start < 0) start = i;
                if (!steep && start >= 0) { runs.Add((start, i)); start = -1; }
            }
            if (start >= 0) runs.Add((start, g.Count - 1));

            foreach (var (ia, ib) in runs)
            {
                var run = g.Skip(ia).Take(ib - ia + 1).ToList();
                var steps = new List<((double x, double y) p, double xe)>();
                var p = run[0];
                double x1 = run[run.Count - 1].x;
                for (int guard = 0; guard < 10000; guard++)
                {
                    double? xe = RiseX(run, p, drain, h);
                    if (xe.HasValue && xe.Value <= x1 + Eps)
                    {
                        steps.Add((p, xe.Value));
                        p = (xe.Value, YAt(run, xe.Value) ?? p.y + h);
                        if (xe.Value >= x1 - Eps) break;
                        continue;
                    }
                    double rem = run[run.Count - 1].y - (p.y + drain * (x1 - p.x));
                    if (rem >= minH - Eps && rem > Eps) steps.Add((p, x1));
                    else if (rem > Eps && steps.Count > 0) { var last = steps[steps.Count - 1]; steps[steps.Count - 1] = (last.p, x1); }
                    break;
                }
                if (steps.Count == 0) continue;
                var chain = new List<(double x, double y)> { steps[0].p };
                foreach (var (sp, xe) in steps)
                {
                    double ty = sp.y + drain * (xe - sp.x);
                    if (chain.Count > 0 && Math.Abs(chain[chain.Count - 1].x - sp.x) + Math.Abs(chain[chain.Count - 1].y - sp.y) > Eps) chain.Add(sp);
                    chain.Add((xe, ty));
                    chain.Add((xe, YAt(run, xe) ?? ty));
                }
                result.Add(mirror ? chain.Select(q => (-q.x, q.y)).ToList() : chain);
            }
            return result;
        }

        /// <summary>p에서 시작한 층(경사 drain) 위로 지반이 h 높아지는 첫 x</summary>
        private static double? RiseX(IList<(double x, double y)> g, (double x, double y) p, double drain, double h)
        {
            double F(double x, double y) => y - (p.y + drain * (x - p.x)) - h;
            for (int i = 0; i + 1 < g.Count; i++)
            {
                if (g[i + 1].x <= p.x + Eps) continue;
                var a = g[i].x < p.x ? (p.x, YAt(g, p.x) ?? g[i].y) : g[i];
                var b = g[i + 1];
                double fa = F(a.Item1, a.Item2), fb = F(b.x, b.y);
                if (fa >= -Eps && a.Item1 > p.x + Eps) return a.Item1;
                if (fb >= -Eps)
                {
                    double t = Math.Abs(fb - fa) < Eps ? 1 : -fa / (fb - fa);
                    return a.Item1 + (b.x - a.Item1) * Math.Max(0, Math.Min(1, t));
                }
            }
            return null;
        }

        // ── 라운딩 ───────────────────────────────────────

        /// <summary>
        /// 꺾인 점 p에서 u(사면 쪽)·v(지반 쪽) 방향으로 접선 길이 t만큼 떨어진 두 점을 잇는 원호.
        /// 결과: 접점 t1(사면)·t2(지반), t1→t2 bulge, 반지름. 일직선이면 null.
        /// </summary>
        public static ((double x, double y) t1, (double x, double y) t2, double bulge, double r)? Fillet(
            (double x, double y) p, (double x, double y) u, (double x, double y) v, double t)
        {
            u = Unit(u); v = Unit(v);
            double dot = Math.Max(-1, Math.Min(1, u.x * v.x + u.y * v.y));
            double th = Math.Acos(dot);
            if (th < 1e-6 || th > Math.PI - 1e-6 || t <= 0) return null;
            var a = (p.x + u.x * t, p.y + u.y * t);
            var b = (p.x + v.x * t, p.y + v.y * t);
            double turn = Math.Sign(-u.x * v.y + u.y * v.x);
            double bulge = turn * Math.Tan((Math.PI - th) / 4);
            return (a, b, bulge, t * Math.Tan(th / 2));
        }

        /// <summary>두 선이 x 범위 [lo, hi]에서 처음 교차하는 x (없으면 null)</summary>
        public static double? CrossX(IList<(double x, double y)> a, IList<(double x, double y)> b, double lo, double hi)
        {
            var xs = a.Select(p => p.x).Concat(b.Select(p => p.x)).Where(x => x > lo && x < hi).Concat(new[] { lo, hi }).Distinct().OrderBy(x => x).ToList();
            double? prev = null; double px = 0;
            foreach (var x in xs)
            {
                var ya = YAt(a, x); var yb = YAt(b, x);
                if (!ya.HasValue || !yb.HasValue) { prev = null; continue; }
                double d = ya.Value - yb.Value;
                if (Math.Abs(d) < 1e-9) return x;
                if (prev.HasValue && Math.Sign(prev.Value) != Math.Sign(d)) return px + (x - px) * prev.Value / (prev.Value - d);
                prev = d; px = x;
            }
            return null;
        }
        public static double Dist((double x, double y) a, (double x, double y) b) => Math.Sqrt((a.x - b.x) * (a.x - b.x) + (a.y - b.y) * (a.y - b.y));

        /// <summary>깎기 사면 꼭대기(높은 끝)와 바깥 방향(+1 오른쪽, −1 왼쪽), 꼭대기 바로 앞 점</summary>
        public static (double x, double y) SlopeTop(IList<(double x, double y)> s) => s[s.Count - 1].y >= s[0].y ? s[s.Count - 1] : s[0];

        /// <summary>지반선을 x 위치에서 side 방향으로 경로 거리 d만큼 간 점</summary>
        public static (double x, double y)? AlongGround(IList<(double x, double y)> g, double x0, int side, double d)
        {
            var pts = g.OrderBy(p => p.x * side).ToList();
            var y0 = YAt(g, x0);
            if (!y0.HasValue) return null;
            var cur = (x: x0, y: y0.Value);
            double left = d;
            foreach (var p in pts.Where(p => (p.x - x0) * side > 1e-9))
            {
                double l = Dist(cur, p);
                if (l >= left) return (cur.x + (p.x - cur.x) * left / l, cur.y + (p.y - cur.y) * left / l);
                left -= l; cur = p;
            }
            return null;
        }

        /// <summary>
        /// 깎기부 라운딩: 사면 꼭대기에서 사면 쪽·지반 쪽으로 L. 
        /// horizontal = 지반선쪽 수평거리 L (호 + 짧은 직선 tail), 아니면 지반선을 따라 사거리 L (fillet).
        /// </summary>
        public static ((double x, double y) t1, (double x, double y) t2, double bulge, (double x, double y)? tail)? CutRounding(
            IList<(double x, double y)> slope, IList<(double x, double y)> ground, double L, bool horizontal)
        {
            if (slope.Count < 2 || ground.Count < 2 || L <= 0) return null;
            bool lastTop = slope[slope.Count - 1].y >= slope[0].y;
            var top = lastTop ? slope[slope.Count - 1] : slope[0];
            var prev = lastTop ? slope[slope.Count - 2] : slope[1];
            int side = top.x >= prev.x ? 1 : -1;
            (double x, double y)? g;
            if (horizontal)
            {
                var gy = YAt(ground, top.x + side * L);
                g = gy.HasValue ? (top.x + side * L, gy.Value) : ((double, double)?)null;
            }
            else g = AlongGround(ground, top.x, side, L);
            if (!g.HasValue) return null;
            var f = Fillet(top, (prev.x - top.x, prev.y - top.y), (g.Value.x - top.x, g.Value.y - top.y), L);
            if (f == null) return null;
            var (t1, t2, bulge, _) = f.Value;
            (double x, double y)? tail = horizontal && Dist(t2, g.Value) > 1e-6 ? g : null;
            return (t1, t2, bulge, tail);
        }
        public static (double x, double y) Unit((double x, double y) v)
        {
            double l = Math.Sqrt(v.x * v.x + v.y * v.y);
            return l < Eps ? (1, 0) : (v.x / l, v.y / l);
        }

        /// <summary>
        /// 측구 끝을 지반에 맞춤: 사면 하단 구간(toe→near) 연장선 위 시작점 o에서 바깥(side)으로 폭 w 떨어진 점이 지반 위에 오는 o.
        /// 사면을 따라 위·아래로 찾는다 (없으면 null).
        /// </summary>
        public static (double x, double y)? FitDitch((double x, double y) toe, (double x, double y) near, int side, double w, IList<(double x, double y)> ground)
        {
            var d = Unit((near.x - toe.x, near.y - toe.y));
            double F(double s) { var o = (toe.x + d.x * s, toe.y + d.y * s); var gy = YAt(ground, o.Item1 + side * w); return gy.HasValue ? o.Item2 - gy.Value : double.NaN; }
            double lo = -1000 * Math.Max(1, w), hi = 1000 * Math.Max(1, w);
            // 0 근처부터 바깥으로 부호 바뀌는 구간 탐색
            double step = Math.Max(w, 0.1) / 4, f0 = F(0);
            if (double.IsNaN(f0)) return null;
            if (Math.Abs(f0) < 1e-9) return toe;
            for (double s = step; s < hi; s += step)
                foreach (var sg in new[] { s, -s })
                {
                    if (sg < lo) continue;
                    double prev = sg > 0 ? sg - step : sg + step, fa = F(prev), fb = F(sg);
                    if (double.IsNaN(fa) || double.IsNaN(fb) || Math.Sign(fa) == Math.Sign(fb)) continue;
                    double a = prev, b = sg;
                    for (int k = 0; k < 60; k++) { double m = (a + b) / 2, fm = F(m); if (double.IsNaN(fm)) break; if (Math.Sign(fm) == Math.Sign(F(a))) a = m; else b = m; }
                    double r = (a + b) / 2;
                    return (toe.x + d.x * r, toe.y + d.y * r);
                }
            return null;
        }
        /// <summary>원호(bulge)를 간격 step 이하로 나눈 점들 (시작·끝 포함)</summary>
        public static List<(double x, double y)> ArcPoints((double x, double y) a, (double x, double y) b, double bulge, double step)
        {
            var r = new List<(double x, double y)> { a };
            double chord = Math.Sqrt((b.x - a.x) * (b.x - a.x) + (b.y - a.y) * (b.y - a.y));
            if (Math.Abs(bulge) < Eps || chord < Eps) { r.Add(b); return r; }
            double th = 4 * Math.Atan(bulge), rad = chord / (2 * Math.Sin(Math.Abs(th) / 2));
            double len = Math.Abs(th) * rad;
            int n = Math.Max(1, (int)Math.Ceiling(len / Math.Max(step, 1e-6) - 1e-9));
            // 중심
            double mx = (a.x + b.x) / 2, my = (a.y + b.y) / 2, d = rad * Math.Cos(Math.Abs(th) / 2);
            double nx = -(b.y - a.y) / chord, ny = (b.x - a.x) / chord; // 왼쪽 법선
            double s = th > 0 ? 1 : -1;
            if (Math.Abs(th) > Math.PI) d = -d;
            double cx = mx + nx * d * s, cy = my + ny * d * s;
            double a0 = Math.Atan2(a.y - cy, a.x - cx);
            for (int i = 1; i < n; i++) { double ang = a0 + th * i / n; r.Add((cx + rad * Math.Cos(ang), cy + rad * Math.Sin(ang))); }
            r.Add(b);
            return r;
        }

        // ── 횡단 사면 ────────────────────────────────────

        /// <summary>
        /// 사면 사슬. s = 시작 점, side = +1 오른쪽 / −1 왼쪽, cut = 깎기(위로) / 쌓기(아래로),
        /// ratios = 단별 1:N (마지막 값이 계속), bermH·bermW = 소단 높이·폭 (도면 단위, 0 = 소단 없음), bermSlope = 소단 경사(0.04),
        /// minLast = 마지막 단 최소 높이. 지반선을 만나면 끝 (못 만나면 maxH까지).
        /// </summary>
        public static List<(double x, double y)> SlopeChain((double x, double y) s, int side, bool cut, IList<double> ratios,
            double bermH, double bermW, double bermSlope, double minLast, IList<(double x, double y)> ground, double maxH, double firstH = 0)
        {
            var pts = new List<(double x, double y)> { s };
            double vy = cut ? 1 : -1;
            var cur = s;
            for (int stage = 0; stage < 60; stage++)
            {
                double n = ratios.Count == 0 ? 1.5 : ratios[Math.Min(stage, ratios.Count - 1)];
                double h = bermH > 0 ? (stage == 0 && firstH > 0 ? firstH : bermH) : maxH;
                var end = (cur.x + side * n * h, cur.y + vy * h);
                var far = (cur.x + side * n * maxH, cur.y + vy * maxH);
                var t = Hit(ground, cur, far);
                if (t.HasValue)
                {
                    var hp = Lerp(cur, far, t.Value);
                    double rise = Math.Abs(hp.y - cur.y);
                    // 소단 높이 안에서 만나거나, 남은 높이가 최소 높이보다 작으면 그대로 지반까지
                    if (bermH <= 0 || rise <= h + minLast + Eps) { pts.Add(hp); return pts; }
                }
                else if (bermH <= 0) { pts.Add(far); return pts; }
                pts.Add(end);
                var bEnd = (end.Item1 + side * bermW, end.Item2 + (cut ? 1 : -1) * bermW * bermSlope);
                var tb = Hit(ground, end, bEnd);
                if (tb.HasValue) { pts.Add(Lerp(end, bEnd, tb.Value)); return pts; }
                pts.Add(bEnd);
                cur = bEnd;
                if (Math.Abs(cur.y - s.y) > maxH) break;
            }
            return pts;
        }

        /// <summary>절대 사면: 소단 높이를 도로 중심 EL(cy) 기준으로 맞출 때 첫 단 높이. r = 시작점이 중심보다 사면 방향으로 높은 양.</summary>
        public static double AbsFirstHeight(double startY, double centerY, bool cut, double bermH, double minLast)
        {
            if (bermH <= 0) return 0;
            double r = (startY - centerY) * (cut ? 1 : -1);
            double k = Math.Floor(r / bermH + 1e-9) + 1;
            double h = k * bermH - r;
            return h < minLast - Eps ? h + bermH : h;
        }

        /// <summary>
        /// 사면 전개: 시작점부터 꺾인 점들 (수평거리, EL) → 점마다 누계 길이 (사거리 또는 수직 높이)와 구간별 소단 여부 (경사 ≤ bermPct%).
        /// </summary>
        public static (List<double> cum, List<bool> berm) Develop(IList<(double dx, double el)> pts, bool vertical, double bermPct)
        {
            var cum = new List<double> { 0 }; var berm = new List<bool>();
            for (int i = 1; i < pts.Count; i++)
            {
                double dx = Math.Abs(pts[i].dx - pts[i - 1].dx), dz = Math.Abs(pts[i].el - pts[i - 1].el);
                berm.Add(dx > Eps && dz / dx * 100 <= bermPct + Eps);
                cum.Add(cum[i - 1] + (vertical ? dz : Math.Sqrt(dx * dx + dz * dz)));
            }
            return (cum, berm);
        }
        // ── 측구 ─────────────────────────────────────────

        /// <summary>
        /// V형 측구 단면 (윗면 선, 바닥 콘크리트 선). 기준 = 퇴적 공간 시작 (안쪽 위), side = 바깥 방향.
        /// ws = 퇴적 공간 폭, b = 윗폭, d = 깊이, t = 두께 (모두 도면 단위)
        /// </summary>
        public static (List<(double x, double y)> top, List<(double x, double y)> bottom, (double x, double y) outer) VDitch(
            (double x, double y) o, int side, double ws, double b, double d, double t)
        {
            (double x, double y) P(double dx, double dy) => (o.x + side * dx, o.y + dy);
            var top = new List<(double x, double y)> { P(0, 0) };
            if (ws > Eps) top.Add(P(ws, 0));
            top.Add(P(ws + b / 2, -d));
            top.Add(P(ws + b, 0));
            var bottom = new List<(double x, double y)> { P(ws, 0), P(ws, -t), P(ws + b / 2, -d - t), P(ws + b, -t), P(ws + b, 0) };
            return (top, bottom, P(ws + b, 0));
        }

        /// <summary>산마루 측구 (사다리꼴). 기준 = 안쪽 윗모서리, bt = 윗폭, bb = 바닥폭, d = 깊이, t = 두께</summary>
        public static (List<(double x, double y)> inner, List<(double x, double y)> outerLine, (double x, double y) outer) BermDitch(
            (double x, double y) o, int side, double bt, double bb, double d, double t)
        {
            (double x, double y) P(double dx, double dy) => (o.x + side * dx, o.y + dy);
            double e = (bt - bb) / 2;
            var inner = new List<(double x, double y)> { P(0, 0), P(e, -d), P(e + bb, -d), P(bt, 0) };
            var outerLine = new List<(double x, double y)> { P(-t, 0), P(e - t * 0.5, -d - t), P(e + bb + t * 0.5, -d - t), P(bt + t, 0) };
            return (inner, outerLine, P(bt + t, 0));
        }

        /// <summary>점 a에서 바깥(side)으로 지반까지 연결: 지반이 위면 깎기 1:cutN, 아래면 쌓기 1:fillN</summary>
        public static List<(double x, double y)> Connect((double x, double y) a, int side, double cutN, double fillN,
            IList<(double x, double y)> ground, double maxH)
        {
            var gy = YAt(ground, a.x);
            bool up = gy.HasValue && gy.Value > a.y;
            double n = up ? cutN : fillN;
            var far = (a.x + side * n * maxH, a.y + (up ? maxH : -maxH));
            var t = Hit(ground, a, far, 0);
            return new List<(double x, double y)> { a, t.HasValue ? Lerp(a, far, t.Value) : far };
        }

        /// <summary>직선 (p, dir)이 높이 y인 점 (수평이면 null)</summary>
        public static (double x, double y)? AtY((double x, double y) p, (double x, double y) dir, double y) =>
            Math.Abs(dir.y) < Eps ? ((double x, double y)?)null : (p.x + dir.x * (y - p.y) / dir.y, y);

        /// <summary>f(y) = 0 이분법 (lo·hi에서 부호가 달라야 함)</summary>
        public static double? Bisect(Func<double, double?> f, double lo, double hi, int iter = 80)
        {
            var flo = f(lo); var fhi = f(hi);
            if (flo == null || fhi == null || Math.Sign(flo.Value) == Math.Sign(fhi.Value)) return null;
            for (int i = 0; i < iter; i++)
            {
                double m = (lo + hi) / 2;
                var fm = f(m);
                if (fm == null) return null;
                if (Math.Sign(fm.Value) == Math.Sign(flo.Value)) { lo = m; flo = fm; } else hi = m;
            }
            return (lo + hi) / 2;
        }

        // ── 폴대 ────────────────────────────────────────

        /// <summary>폴대 눈금: 아래 = align 단위 내림, 위 = step 단위로 최고점 이상 (fixedH > 0이면 그 높이 이상)</summary>
        public static List<double> PoleLevels(double minZ, double maxZ, double step, double align, double fixedH = 0)
        {
            if (step <= 0) step = 1;
            if (align <= 0) align = step;
            double bottom = Math.Floor(minZ / align + 1e-9) * align;
            double span = fixedH > 0 ? fixedH : maxZ - bottom;
            if (!Finite(span / step) || span / step > 10000) return new List<double>();
            int n = Math.Max(1, (int)Math.Ceiling(span / step - 1e-9));
            return Enumerable.Range(0, n + 1).Select(i => Math.Round(bottom + i * step, 9)).ToList();
        }

        public static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        // 선형에 수직인 거리와 진행 방향의 높이 차를 각각 실제 m로 환산한다.
        public static (double offset, double rise) ProfileOffset(double dx, double dy, double u, double uv, bool flat)
            => (dx / u, flat ? 0 : dy / uv);

        public static List<(double x, double y)> SampleGround(IList<(double x, double y)> ground, double step)
        {
            if (step == 0) return ground.ToList();
            var result = new List<(double x, double y)>();
            if (ground.Count < 2 || !Finite(step) || step < 0) return result;
            double first = Math.Ceiling((ground.Min(p => p.x) - Eps) / step);
            double last = Math.Floor((ground.Max(p => p.x) + Eps) / step);
            if (!Finite(last - first) || last - first > 9999) return result;
            for (int i = 0; i <= last - first; i++)
            {
                double off = (first + i) * step;
                double? el = YAt(ground, off);
                if (el.HasValue) result.Add((off, el.Value));
            }
            return result;
        }

        public static double CrossStationKey(double station) => Math.Round(station, 1, MidpointRounding.AwayFromZero);

        // 교차선의 시작점과 끝점이 바뀌어도 오른쪽은 선형 진행 방향을 기준으로 한다.
        public static (double x, double y)? CrossDirection(double dx, double dy, double fx, double fy, bool reverse)
        {
            double len = Math.Sqrt(dx * dx + dy * dy);
            double dot = dx * fy - dy * fx;
            if (!Finite(len) || len < Eps || Math.Abs(dot) <= Eps * len) return null;
            double sign = (dot > 0 ? 1 : -1) * (reverse ? -1 : 1);
            return (dx / len * sign, dy / len * sign);
        }

        public static (double dx, double dy, double firstY) DivideFrame(double width, double height,
            int cols, int rows, bool topDown, double stagger)
        {
            double dx = width / (cols + 1.0);
            double dy = (height - Math.Abs(stagger)) / (rows + 1.0);
            return (dx, dy, (topDown ? rows : 1) * dy + Math.Max(0, -stagger));
        }

        public static (double x, double y) FrameOffset(int index, int cols, int rows, double dx, double dy,
            bool topDown, double stagger, double sheetX, double sheetY, int sheetsAcross)
        {
            int per = (int)Math.Min(int.MaxValue, (long)Math.Max(1, cols) * Math.Max(1, rows));
            int sheet = index / per, col = index % per / Math.Max(1, rows), row = index % per % Math.Max(1, rows);
            int sx = sheetsAcross > 0 ? sheet % sheetsAcross : sheet;
            int sy = sheetsAcross > 0 ? sheet / sheetsAcross : 0;
            return (sx * sheetX + col * dx, -sy * sheetY + (topDown ? -1 : 1) * row * dy + (col % 2) * stagger);
        }

        // 표의 열 수만으로 홍수량·여유고·수위를 추정하지 않는다.
        public sealed class WaterTable
        {
            private readonly List<(double sta, double v)> levels = new List<(double, double)>();
            private readonly List<(double sta, double v)> normal = new List<(double, double)>();
            private readonly List<(double sta, double v)> extras = new List<(double, double)>();
            public int Count => levels.Count;
            public bool HasNormal => normal.Count != 0;
            public bool HasExtra => extras.Count != 0;

            public static WaterTable Read(IEnumerable<string[]> rows, StationKind kind, double interval,
                bool extra, bool swl, out string error, bool height = false)
            {
                error = null;
                var data = new WaterTable();
                int cols = 2 + (extra ? 1 : 0) + (swl ? 1 : 0);
                var seen = new HashSet<double>();
                int line = 0;
                foreach (var row in rows)
                {
                    line++;
                    if (row.All(string.IsNullOrWhiteSpace)) continue;
                    if (row.Length != cols)
                    { error = $"{line}행은 {row.Length}열입니다. 선택한 자료 형식({cols}열)을 확인하세요."; return null; }
                    if (seen.Count == 0 && Regex.IsMatch(row[0].Trim(), @"^(측점|누가거리|STA|NO|STATION)\.?$", RegexOptions.IgnoreCase))
                    {
                        string h = row[extra ? 2 : 1].ToUpperInvariant().Replace(".", "").Replace(" ", "");
                        string q = row[1].Trim().ToUpperInvariant();
                        if (extra && (height ? q.Contains("홍수량") || q == "Q" : q.Contains("여유고")))
                        { error = "홍수량과 여유고의 열 설정을 확인하세요."; return null; }
                        if (!h.Contains("HWL") && !h.Contains("홍수위"))
                        { error = "홍수위 열 제목과 선택 형식이 다릅니다."; return null; }
                        continue;
                    }
                    var sta = StaFromText(row[0], kind, interval);
                    if (!sta.HasValue || !Finite(sta.Value) || !seen.Add(sta.Value))
                    { error = $"{line}행 측점이 잘못되었거나 중복됩니다."; return null; }
                    for (int j = 1; j < cols; j++)
                    {
                        if (string.IsNullOrWhiteSpace(row[j])) continue;
                        if (!double.TryParse(row[j].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var val)
                            || !Finite(val) || (extra && j == 1 && val < 0))
                        { error = $"{line}행 {j + 1}열 값을 확인하세요."; return null; }
                        var dest = extra && j == 1 ? data.extras : swl && j == cols - 1 ? data.normal : data.levels;
                        dest.Add((sta.Value, val));
                    }
                }
                if (data.Count == 0 || (swl && !data.HasNormal) || (extra && !data.HasExtra))
                { error = "선택한 자료에 유효한 수위 또는 선택 열 값이 없습니다."; return null; }
                foreach (var list in new[] { data.levels, data.normal, data.extras })
                    list.Sort((a, b) => a.sta.CompareTo(b.sta));
                return data;
            }

            private static double? At(List<(double sta, double v)> list, double sta, bool interpolate)
            {
                int lo = 0, hi = list.Count;
                while (lo < hi)
                {
                    int mid = lo + (hi - lo) / 2;
                    if (list[mid].sta < sta - Eps) lo = mid + 1;
                    else hi = mid;
                }
                if (lo < list.Count && Math.Abs(list[lo].sta - sta) <= Eps) return list[lo].v;
                if (!interpolate || lo == 0 || lo == list.Count) return null;
                var a = list[lo - 1]; var b = list[lo];
                return a.v + (b.v - a.v) * ((sta - a.sta) / (b.sta - a.sta));
            }

            public (double? hwl, double? swl, double? extra) Lookup(double sta, bool interpolate)
                => (At(levels, sta, interpolate), At(normal, sta, interpolate), At(extras, sta, interpolate));
        }

        // ── 여유고 ──────────────────────────────────────

        /// <summary>계획 홍수량(㎥/s)에 따른 제방 여유고 (하천설계기준 표)</summary>
        public static double Freeboard(double q)
        {
            if (q < 200) return 0.6;
            if (q < 500) return 0.8;
            if (q < 2000) return 1.0;
            if (q < 5000) return 1.2;
            if (q < 10000) return 1.5;
            return 2.0;
        }

        /// <summary>측점 목록 (정렬됨)에서 선형 보간 (범위 밖은 끝값, 비면 null)</summary>
        public static double? Interp(IList<(double sta, double v)> rows, double sta)
        {
            if (rows.Count == 0) return null;
            if (sta <= rows[0].sta) return rows[0].v;
            for (int i = 0; i + 1 < rows.Count; i++)
                if (sta <= rows[i + 1].sta + Eps)
                {
                    double span = rows[i + 1].sta - rows[i].sta;
                    return span < Eps ? rows[i].v : rows[i].v + (rows[i + 1].v - rows[i].v) * (sta - rows[i].sta) / span;
                }
            return rows[rows.Count - 1].v;
        }

        // ── 제방 ────────────────────────────────────────

        /// <summary>한쪽 제방 계획 (m 단위, 중심 기준 거리·EL)</summary>
        public sealed class LeveeSide
        {
            public int Side = 1;            // −1 좌안, +1 우안
            public double Bed, Crown;       // 하상고, 제방 계획고
            public double BedHalf;          // 중심 ~ 하폭 끝
            public double CrownWidth;       // 제방(둑마루) 폭
            public double FrontN = 2, BackN = 2;   // 제외지(앞비탈)·제내지(뒷비탈) 1:N
            public double? RevetN;          // 호안 경사 (HWL 아래)
            public double? Hwl;
            public double CrownSlopePct;    // 둑마루 바깥 내림 %
        }

        // 열 이름 기준으로 측점별 계획을 파싱한다. 좌·우 공용 비탈은 방향별 값보다 후순위다.
        public static Dictionary<double, (LeveeSide left, LeveeSide right)> ReadBanks(
            object[,] values, StationKind kind, double interval, bool left, bool right, out string error)
        {
            error = null;
            var plans = new Dictionary<double, (LeveeSide left, LeveeSide right)>();
            int n = values.GetLength(0), cols = values.GetLength(1);
            if (n < 2 || cols < 2) { error = "제목 행과 측점별 제방 자료를 함께 선택하세요."; return null; }
            string Cell(int row, int col) => Convert.ToString(values[row, col], CultureInfo.InvariantCulture)?.Trim() ?? "";
            var headers = new Dictionary<string, int>();
            for (int j = 0; j < cols; j++)
            {
                string name = Regex.Replace(Cell(0, j), @"\([^)]*\)|[\s.]", "").ToUpperInvariant()
                    .Replace("좌안", "좌").Replace("우안", "우").Replace("계획하폭", "하폭").Replace("계획제방폭", "제방폭")
                    .Replace("둑마루폭", "제방폭").Replace("제방고", "계획고").Replace("제내지경사", "뒷비탈경사")
                    .Replace("제외지경사", "앞비탈경사").Replace("계획하상고", "하상고").Replace("누가거리", "측점")
                    .Replace("계획홍수위", "HWL").Replace("홍수위", "HWL");
                if (name == "하상") name = "하상고";
                if (name.Length == 0) continue;
                if (headers.ContainsKey(name)) { error = $"열 제목 중복: {name}"; return null; }
                headers.Add(name, j);
            }
            if (!headers.TryGetValue("측점", out var station)) { error = "측점 또는 누가거리 열이 필요합니다."; return null; }
            for (int i = 1; i < n; i++)
            {
                if (Enumerable.Range(0, cols).All(j => Cell(i, j).Length == 0)) continue;
                var sta = StaFromText(Cell(i, station), kind, interval);
                if (!sta.HasValue || !Finite(sta.Value) || plans.ContainsKey(Math.Round(sta.Value, 6)))
                { error = $"{i + 1}행의 측점이 잘못되었거나 중복됩니다."; return null; }
                double? Number(string name, bool optional = false)
                {
                    if (!headers.TryGetValue(name, out var j) || Cell(i, j).Length == 0)
                    {
                        if (optional) return null;
                        throw new FormatException(name + " 누락");
                    }
                    string raw = Cell(i, j);
                    if (name.EndsWith("경사") && raw.StartsWith("1:")) raw = raw.Substring(2);
                    if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && Finite(value))
                        return value;
                    throw new FormatException(name + " 숫자 오류");
                }
                LeveeSide Side(int sign)
                {
                    string dir = sign < 0 ? "좌" : "우";
                    double? Get(string name, bool common = false, bool optional = false)
                    {
                        if (headers.ContainsKey(dir + name)) return Number(dir + name, optional);
                        if (common || !left || !right) return Number(name, optional);
                        return Number(dir + name, optional);
                    }
                    var b = new LeveeSide
                    {
                        Side = sign, Bed = Number("하상고").Value, Crown = Get("계획고").Value,
                        BedHalf = Get("하폭", false, !left || !right) ?? 0, CrownWidth = Get("제방폭").Value,
                        FrontN = Get("앞비탈경사", true).Value, BackN = Get("뒷비탈경사", true).Value,
                        CrownSlopePct = Number("제방경사", true) ?? 0, RevetN = Get("호안경사", true, true),
                        Hwl = Number("HWL", true)
                    };
                    if (b.Crown <= b.Bed || b.BedHalf < 0 || b.CrownWidth <= 0 || b.FrontN < 0 || b.BackN < 0 || b.RevetN < 0)
                        throw new FormatException(dir + "안 높이·폭·경사 범위 오류");
                    if (b.RevetN.HasValue && !(b.Hwl > b.Bed && b.Hwl < b.Crown))
                        throw new FormatException(dir + "안 호안 경사에는 하상고와 제방고 사이 HWL이 필요합니다.");
                    return b;
                }
                try { plans.Add(Math.Round(sta.Value, 6), (left ? Side(-1) : null, right ? Side(1) : null)); }
                catch (FormatException ex) { error = $"{i + 1}행 {ex.Message}"; return null; }
            }
            if (plans.Count == 0) { error = "측점별 제방 자료가 없습니다."; return null; }
            return plans;
        }

        /// <summary>하폭 끝 → 앞비탈 → 둑마루 → 뒷비탈(지반까지). ground = (거리, EL) 지반선.</summary>
        public static List<(double x, double y)> Levee(LeveeSide L, IList<(double x, double y)> ground, double maxDrop = 100)
        {
            int s = L.Side;
            var pts = new List<(double x, double y)>();
            double x = s * L.BedHalf, y = L.Bed;
            pts.Add((x, y));
            if (L.RevetN.HasValue && L.Hwl.HasValue && L.Hwl > L.Bed + Eps && L.Hwl < L.Crown - Eps)
            {
                x += s * (L.Hwl.Value - y) * L.RevetN.Value; y = L.Hwl.Value; pts.Add((x, y));
            }
            x += s * (L.Crown - y) * L.FrontN; y = L.Crown; pts.Add((x, y));
            x += s * L.CrownWidth; y -= L.CrownWidth * L.CrownSlopePct / 100; pts.Add((x, y));
            var far = (x + s * L.BackN * maxDrop, y - maxDrop);
            var t = Hit(ground, (x, y), far, 0);
            // 검색 한계점은 실제 지반 교점이 아니다. 미교차 단면은 호출자가 보고한다.
            if (!t.HasValue)
            {
                double? atEdge = YAt(ground, x);
                if (!atEdge.HasValue || Math.Abs(atEdge.Value - y) > Eps) pts.Clear();
                return pts;
            }
            pts.Add(Lerp((x, y), far, t.Value));
            return pts;
        }

        // ── GRID ─────────────────────────────────────────

        /// <summary>선분 p0→p1 중 닫힌 다각형 안 구간들 (매개변수 t 쌍)</summary>
        public static List<(double t0, double t1)> ClipToPolygon(IList<(double x, double y)> poly, (double x, double y) p0, (double x, double y) p1)
        {
            var ts = new List<double> { 0, 1 };
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % poly.Count];
                if (SectionMath.Intersect(p0.x, p0.y, p1.x, p1.y, a.x, a.y, b.x, b.y, out var t, out var u) && t > 0 && t < 1 && u >= -Eps && u <= 1 + Eps)
                    ts.Add(t);
            }
            ts.Sort();
            var r = new List<(double, double)>();
            for (int i = 0; i + 1 < ts.Count; i++)
            {
                if (ts[i + 1] - ts[i] < 1e-9) continue;
                var m = Lerp(p0, p1, (ts[i] + ts[i + 1]) / 2);
                if (!SectionMath.InPolygon(poly, m.x, m.y)) continue;
                if (r.Count > 0 && Math.Abs(r[r.Count - 1].Item2 - ts[i]) < 1e-9) r[r.Count - 1] = (r[r.Count - 1].Item1, ts[i + 1]);
                else r.Add((ts[i], ts[i + 1]));
            }
            return r;
        }

        /// <summary>lo ~ hi 사이에서 기준 v0로부터 step 배수 위치들</summary>
        public static List<double> Ticks(double lo, double hi, double v0, double step)
        {
            var r = new List<double>();
            if (step <= 0 || hi < lo) return r;
            double k0 = Math.Ceiling((lo - v0) / step - 1e-9), k1 = Math.Floor((hi - v0) / step + 1e-9);
            for (double k = k0; k <= k1 && r.Count < 100000; k++) r.Add(v0 + k * step);
            return r;
        }

        // ── 거리별 데이터 보간 ─────────────────────────

        /// <summary>
        /// 빈 값(null)을 측점 거리 비례로 보간. interval > 0 이면 그 배수 측점(없는 것)을 끼워 넣는다.
        /// 위·아래 값이 없는 빈칸은 그대로 null.
        /// </summary>
        public static (List<double> sta, List<double?[]> vals) FillGaps(IList<double> sta, IList<double?[]> vals, double interval)
        {
            if (sta.Count != vals.Count || sta.Any(v => !Finite(v)) ||
                vals.Any(row => row == null || row.Any(v => v.HasValue && !Finite(v.Value))) ||
                !Finite(interval) || interval < 0)
                throw new ArgumentException("측점과 보간 값을 확인하세요.");
            var S = sta.ToList();
            var V = vals.Select(r => (double?[])r.Clone()).ToList();
            int cols = V.Count == 0 ? 0 : V.Max(r => r.Length);
            var order = Enumerable.Range(0, S.Count).OrderBy(i => S[i]).ToList();
            for (int i = 1; i < order.Count; i++)
                if (S[order[i]] - S[order[i - 1]] < Eps)
                    throw new ArgumentException($"측점 {S[order[i]]}이 중복됩니다. 하나의 행으로 합치세요.");
            if (interval > 0 && S.Count > 1)
            {
                // 원본과 정체인 목록을 한 번씩 순회한다.
                var existing = order.Select(i => S[i]).ToList();
                int pos = 0;
                foreach (var t in Alignment.AlignmentData.Regular(existing[0], existing[existing.Count - 1], interval))
                {
                    while (pos < existing.Count && existing[pos] < t - 1e-6) pos++;
                    if (pos < existing.Count && Math.Abs(existing[pos] - t) <= 1e-6) continue;
                    S.Add(t);
                    V.Add(new double?[cols]);
                }
                var sorted = Enumerable.Range(0, S.Count).OrderBy(i => S[i]).ToList();
                S = sorted.Select(i => S[i]).ToList();
                V = sorted.Select(i => V[i]).ToList();
                order = Enumerable.Range(0, S.Count).ToList();
            }
            for (int i = 0; i < V.Count; i++)
                if (V[i].Length < cols) { var row = V[i]; Array.Resize(ref row, cols); V[i] = row; }
            // 원본 행 순서는 유지하면서 측점 순서의 실측값 두 개 사이만 채운다.
            for (int c = 0; c < cols; c++)
            {
                int prev = -1;
                for (int j = 0; j < order.Count; j++)
                {
                    int end = order[j];
                    if (!V[end][c].HasValue) continue;
                    if (prev >= 0)
                    {
                        int start = order[prev];
                        for (int k = prev + 1; k < j; k++)
                        {
                            int i = order[k];
                            double fraction = (S[i] - S[start]) / (S[end] - S[start]);
                            V[i][c] = V[start][c] * (1 - fraction) + V[end][c] * fraction;
                        }
                    }
                    prev = j;
                }
            }
            return (S, V);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DaonCad.General.Bk
{
    public enum BkSortOrder
    {
        [Core.Label("왼쪽→오른쪽, 위→아래")] LeftToRightTopToBottom,
        [Core.Label("왼쪽→오른쪽, 아래→위")] LeftToRightBottomToTop,
        [Core.Label("위→아래, 왼쪽→오른쪽")] TopToBottomLeftToRight,
        [Core.Label("아래→위, 왼쪽→오른쪽")] BottomToTopLeftToRight,
        [Core.Label("선택한 순서")] PickOrder,
    }

    public enum BkAnchor
    {
        [Core.Label("블록 삽입점")] Insertion,
        [Core.Label("왼쪽 아래")] BottomLeft,
        [Core.Label("가운데 아래")] BottomCenter,
        [Core.Label("오른쪽 아래")] BottomRight,
        [Core.Label("왼쪽 가운데")] MiddleLeft,
        [Core.Label("정중앙(중심)")] MiddleCenter,
        [Core.Label("오른쪽 가운데")] MiddleRight,
        [Core.Label("왼쪽 위")] TopLeft,
        [Core.Label("가운데 위")] TopCenter,
        [Core.Label("오른쪽 위")] TopRight,
    }

    public enum BkMirrorMode
    {
        [Core.Label("좌우 대칭(X)")] LeftRight,
        [Core.Label("상하 대칭(Y)")] UpDown,
        [Core.Label("각도별 대칭(E)")] ByAngle,
        [Core.Label("상하좌우 대칭(XY)")] BothXY,
    }

    public enum BkHAlign
    {
        [Core.Label("왼쪽 정렬")] Left,
        [Core.Label("가운데 정렬")] Center,
        [Core.Label("오른쪽 정렬")] Right,
    }

    public enum BkVAlign
    {
        [Core.Label("유지 (수평만 정렬)")] Keep,
        [Core.Label("위쪽 정렬")] Top,
        [Core.Label("수직 중앙 정렬")] Middle,
        [Core.Label("아래쪽 정렬")] Bottom,
    }

    public enum BkNameConflict
    {
        [Core.Label("이름 변경 안 함")] Skip,
        [Core.Label("기존 블록으로 통합/교체")] Merge,
        [Core.Label("이름 뒤에 (번호) 붙임")] AppendNumber,
    }

    /// <summary>
    /// 치수·블록 › 블록 42개 명령 순수 계산 모듈 (AutoCAD 의존성 없음 — 단위 테스트 검증용)
    /// </summary>
    public static class BkMath
    {
        /// <summary>AutoCAD 테이블 이름에 사용할 수 없는 문자</summary>
        public const string InvalidChars = "<>/\\\":;?*|,=`";

        private static readonly Regex LastNumberRx = new Regex(@"[-+]?\d+(?:\.\d+)?", RegexOptions.Compiled);

        /// <summary>유효한 블록 이름인지 검사</summary>
        public static bool IsValidName(string name, bool allowAnonymous = false)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;
            if (name.Trim() != name || name.Length > 255) return false;
            var checkPart = name;
            if (name.StartsWith("*", StringComparison.Ordinal))
            {
                if (!allowAnonymous) return false;
                checkPart = name.Substring(1);
                if (checkPart.Length == 0) return false;
            }
            return checkPart.IndexOfAny(InvalidChars.ToCharArray()) < 0 && !checkPart.Any(char.IsControl);
        }

        /// <summary>사용 불가 문자를 _로 치환하고 앞뒤 공백을 제거하여 안전한 블록 이름 반환</summary>
        public static string SanitizeName(string name, string fallback = "DAON_BLK")
        {
            var trimmed = (name ?? "").Trim().TrimStart('*').Trim();
            var sb = new StringBuilder();
            foreach (var ch in trimmed)
            {
                if (InvalidChars.IndexOf(ch) >= 0 || char.IsControl(ch))
                    sb.Append('_');
                else
                    sb.Append(ch);
            }
            var res = sb.ToString().Trim();
            return res.Length == 0 ? fallback : (res.Length > 255 ? res.Substring(0, 255) : res);
        }

        /// <summary>빠른 블록 만들기(BKQUICK) 자동 이름 생성</summary>
        public static string AutoName(string prefix, DateTime date, int seq, int digits = 3, bool paren = false)
        {
            var p = SanitizeName(prefix, "DAON_BLK");
            var num = Math.Max(1, seq).ToString(CultureInfo.InvariantCulture).PadLeft(Math.Max(1, digits), '0');
            if (date != default)
                return $"{p}_{date:yyyyMMdd}_{num}";
            return paren ? $"{p}({num})" : $"{p}_{num}";
        }

        /// <summary>기존 블록 이름 목록과 겹치지 않는 다음 고유 이름 생성</summary>
        public static string NextUniqueName(string baseName, IEnumerable<string> existing, bool paren = true, int digits = 1, bool allowBaseIfFree = false)
        {
            var clean = SanitizeName(baseName, "DAON_BLK");
            var set = new HashSet<string>(existing ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            if (allowBaseIfFree && !set.Contains(clean)) return clean;

            for (int i = 1; i < 100000; i++)
            {
                var num = i.ToString(CultureInfo.InvariantCulture).PadLeft(Math.Max(1, digits), '0');
                var candidate = paren ? $"{clean}({num})" : $"{clean}_{num}";
                if (!set.Contains(candidate)) return candidate;
            }
            return clean + "_" + Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant();
        }

        /// <summary>임의 블록 이름 생성 (BKRENRND: 난수 알파벳숫자 또는 날짜시간 형식)</summary>
        public static string RandomName(string prefix, int seed, bool dateTimeMode = false, DateTime now = default, IEnumerable<string> existing = null)
        {
            var p = string.IsNullOrWhiteSpace(prefix) ? "BLK_" : SanitizeName(prefix, "BLK_");
            var set = new HashSet<string>(existing ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            if (dateTimeMode)
            {
                var dt = now == default ? DateTime.Now : now;
                var baseCandidate = $"{p}{dt:yyyyMMddHHmmssfff}";
                if (!set.Contains(baseCandidate)) return baseCandidate;
                return NextUniqueName(baseCandidate, set, paren: false, digits: 2);
            }

            const string chars = "0123456789ABCDEFGHJKLMNPQRSTUVWXYZ";
            var rnd = new Random(seed);
            for (int attempt = 0; attempt < 1000; attempt++)
            {
                var sb = new StringBuilder(p);
                for (int i = 0; i < 8; i++)
                    sb.Append(chars[rnd.Next(chars.Length)]);
                var candidate = sb.ToString();
                if (!set.Contains(candidate)) return candidate;
            }
            return p + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
        }

        /// <summary>외부참조 결합 블록 이름(외부참조$0$블록이름) 정리 (BKRENALL)</summary>
        public static string CleanXrefBoundName(string name, bool keepPrefixWithHyphen)
        {
            if (string.IsNullOrEmpty(name)) return "";
            int idx = name.IndexOf("$0$", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return name;
            var xrefPart = name.Substring(0, idx);
            var blockPart = name.Substring(idx + 3);
            if (blockPart.Length == 0) return name;
            return keepPrefixWithHyphen && xrefPart.Length > 0 ? $"{xrefPart}-{blockPart}" : blockPart;
        }

        /// <summary>와일드카드(*, ?) 및 쉼표(,) 다중 패턴 이름 매칭</summary>
        public static bool WildcardMatch(string name, string pattern)
        {
            if (string.IsNullOrWhiteSpace(pattern) || pattern.Trim() == "*") return true;
            if (string.IsNullOrEmpty(name)) return false;
            foreach (var raw in pattern.Split(','))
            {
                var p = raw.Trim();
                if (p.Length == 0) continue;
                var rxPattern = "^" + Regex.Escape(p).Replace("\\*", ".*").Replace("\\?", ".") + "$";
                if (Regex.IsMatch(name, rxPattern, RegexOptions.IgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>블록 이름 일괄 변경 계획 수립 (BKRENALL)</summary>
        public static List<(string from, string to, bool merged)> PlanBatchRename(
            IList<string> targets,
            IEnumerable<string> allExisting,
            string find,
            string replace,
            string prefix,
            string suffix,
            bool addSerial,
            int serialStart,
            int serialStep,
            int serialDigits,
            BkNameConflict conflictMode = BkNameConflict.AppendNumber)
        {
            var exist = new HashSet<string>(allExisting ?? targets, StringComparer.OrdinalIgnoreCase);
            var targetSet = new HashSet<string>(targets, StringComparer.OrdinalIgnoreCase);
            var occupied = new HashSet<string>(exist.Where(x => !targetSet.Contains(x)), StringComparer.OrdinalIgnoreCase);
            var result = new List<(string from, string to, bool merged)>();

            for (int i = 0; i < targets.Count; i++)
            {
                var from = targets[i];
                if (string.IsNullOrWhiteSpace(from) || from.StartsWith("*", StringComparison.Ordinal) || from.IndexOf('|') >= 0)
                    continue;

                var s = from;
                if (!string.IsNullOrEmpty(find))
                    s = Regex.Replace(s, Regex.Escape(find), (replace ?? "").Replace("$", "$$"), RegexOptions.IgnoreCase);
                s = (prefix ?? "") + s + (suffix ?? "");
                if (addSerial)
                {
                    var num = (serialStart + i * serialStep).ToString(CultureInfo.InvariantCulture).PadLeft(Math.Max(1, serialDigits), '0');
                    s += num;
                }
                s = SanitizeName(s, from);
                if (string.Equals(from, s, StringComparison.Ordinal))
                {
                    occupied.Add(from);
                    continue;
                }

                bool hasConflict = occupied.Contains(s);
                if (!hasConflict)
                {
                    occupied.Add(s);
                    result.Add((from, s, false));
                }
                else if (conflictMode == BkNameConflict.Skip)
                {
                    occupied.Add(from);
                }
                else if (conflictMode == BkNameConflict.Merge)
                {
                    result.Add((from, s, true));
                }
                else
                {
                    var unique = NextUniqueName(s, occupied, paren: true, digits: 1);
                    occupied.Add(unique);
                    result.Add((from, unique, false));
                }
            }
            return result;
        }

        /// <summary>블록 좌표 정렬 순서 계산 (BKNUM)</summary>
        public static List<int> SortIndices(IList<(double x, double y)> pts, BkSortOrder order, double tolerance = 1e-3)
        {
            var indices = Enumerable.Range(0, pts.Count).ToList();
            if (order == BkSortOrder.PickOrder || pts.Count <= 1) return indices;

            double tol = Math.Max(0, tolerance);
            double Quantize(double v, bool descending)
            {
                if (tol <= 1e-9) return descending ? -v : v;
                double q = Math.Round(v / tol) * tol;
                return descending ? -q : q;
            }

            switch (order)
            {
                case BkSortOrder.LeftToRightTopToBottom:
                    return indices.OrderBy(i => Quantize(pts[i].x, false)).ThenByDescending(i => pts[i].y).ToList();
                case BkSortOrder.LeftToRightBottomToTop:
                    return indices.OrderBy(i => Quantize(pts[i].x, false)).ThenBy(i => pts[i].y).ToList();
                case BkSortOrder.TopToBottomLeftToRight:
                    return indices.OrderBy(i => Quantize(pts[i].y, true)).ThenBy(i => pts[i].x).ToList();
                case BkSortOrder.BottomToTopLeftToRight:
                    return indices.OrderBy(i => Quantize(pts[i].y, false)).ThenBy(i => pts[i].x).ToList();
                default:
                    return indices;
            }
        }

        /// <summary>일련번호 문자열 생성 (BKNUM)</summary>
        public static string FormatNumber(string prefix, int start, int step, int index, int digits, string suffix)
        {
            int val = start + index * step;
            string num = val < 0
                ? "-" + Math.Abs(val).ToString(CultureInfo.InvariantCulture).PadLeft(Math.Max(1, digits), '0')
                : val.ToString(CultureInfo.InvariantCulture).PadLeft(Math.Max(1, digits), '0');
            return (prefix ?? "") + num + (suffix ?? "");
        }

        /// <summary>경계 상자(minX, minY, maxX, maxY)에서 9개 기준 위치 좌표 계산</summary>
        public static (double x, double y) AnchorPoint(double minX, double minY, double maxX, double maxY, BkAnchor anchor, double insX = 0, double insY = 0)
        {
            double cx = (minX + maxX) * 0.5;
            double cy = (minY + maxY) * 0.5;
            switch (anchor)
            {
                case BkAnchor.BottomLeft: return (minX, minY);
                case BkAnchor.BottomCenter: return (cx, minY);
                case BkAnchor.BottomRight: return (maxX, minY);
                case BkAnchor.MiddleLeft: return (minX, cy);
                case BkAnchor.MiddleCenter: return (cx, cy);
                case BkAnchor.MiddleRight: return (maxX, cy);
                case BkAnchor.TopLeft: return (minX, maxY);
                case BkAnchor.TopCenter: return (cx, maxY);
                case BkAnchor.TopRight: return (maxX, maxY);
                default: return (insX, insY);
            }
        }

        /// <summary>
        /// 새 월드 기준점(worldX, worldY)을 블록 참조(insX, insY, sx, sy, rotRad) 기준의 블록 정의 로컬 이동량(localDx, localDy)으로 변환 (BKBASE)
        /// </summary>
        public static (double localDx, double localDy) WorldToLocalDelta(
            double insX, double insY, double sx, double sy, double rotRad, double worldX, double worldY)
        {
            double vx = worldX - insX;
            double vy = worldY - insY;
            double cos = Math.Cos(rotRad);
            double sin = Math.Sin(rotRad);
            double rx = vx * cos + vy * sin;
            double ry = -vx * sin + vy * cos;
            double lx = Math.Abs(sx) > 1e-12 ? rx / sx : rx;
            double ly = Math.Abs(sy) > 1e-12 ? ry / sy : ry;
            return (lx, ly);
        }

        /// <summary>
        /// 블록 정의의 기준점이 로컬 (localDx, localDy)만큼 이동했을 때(정의 내부 객체는 -localDx, -localDy 이동),
        /// 각 블록 참조의 월드 위치가 그대로 유지되도록 보정된 새 삽입점 계산 (BKBASE)
        /// </summary>
        public static (double newInsX, double newInsY) CompensateInsertionPoint(
            double insX, double insY, double sx, double sy, double rotRad, double localDx, double localDy)
        {
            double scaledX = sx * localDx;
            double scaledY = sy * localDy;
            double cos = Math.Cos(rotRad);
            double sin = Math.Sin(rotRad);
            double wx = scaledX * cos - scaledY * sin;
            double wy = scaledX * sin + scaledY * cos;
            return (insX + wx, insY + wy);
        }

        /// <summary>다중 삽입 블록(MInsertBlock)의 행·열 개별 블록 삽입 위치 계산 (BKXMINS)</summary>
        public static List<(double x, double y)> MInsertPositions(
            double insX, double insY, double rotRad, int cols, int rows, double colSpacing, double rowSpacing)
        {
            var res = new List<(double x, double y)>();
            int cCount = Math.Max(1, cols);
            int rCount = Math.Max(1, rows);
            double cos = Math.Cos(rotRad);
            double sin = Math.Sin(rotRad);
            for (int r = 0; r < rCount; r++)
            {
                for (int c = 0; c < cCount; c++)
                {
                    double lx = c * colSpacing;
                    double ly = r * rowSpacing;
                    double wx = insX + lx * cos - ly * sin;
                    double wy = insY + lx * sin + ly * cos;
                    res.Add((wx, wy));
                }
            }
            return res;
        }

        /// <summary>폴리선이 도넛(닫힌 2정점 반원 아크 폴리선)인지 판별하고 중심·외경을 계산 (BKCIRCLE)</summary>
        public static bool IsDonut(
            bool closed,
            IList<(double x, double y, double bulge, double width)> vertices,
            out double centerX,
            out double centerY,
            out double outerDiameter)
        {
            centerX = 0;
            centerY = 0;
            outerDiameter = 0;
            if (!closed || vertices == null || vertices.Count != 2) return false;
            var v0 = vertices[0];
            var v1 = vertices[1];
            if (Math.Abs(Math.Abs(v0.bulge) - 1.0) > 1e-2 || Math.Abs(Math.Abs(v1.bulge) - 1.0) > 1e-2)
                return false;
            double dx = v1.x - v0.x;
            double dy = v1.y - v0.y;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < 1e-9) return false;
            centerX = (v0.x + v1.x) * 0.5;
            centerY = (v0.y + v1.y) * 0.5;
            outerDiameter = dist + Math.Max(0, (v0.width + v1.width) * 0.5);
            return true;
        }

        /// <summary>원/도넛 지름과 기준 블록 크기로 삽입 축척 계산 (BKCIRCLE)</summary>
        public static double CircleToBlockScale(double diameter, double baseSize, bool scaleToFit)
        {
            if (!scaleToFit || baseSize <= 1e-9 || diameter <= 1e-9) return 1.0;
            return diameter / baseSize;
        }

        /// <summary>각도를 0 ~ 2π 범위로 정규화</summary>
        public static double NormalizeAngleRad(double rad)
        {
            double twoPi = 2.0 * Math.PI;
            double r = rad % twoPi;
            return r < 0 ? r + twoPi : r;
        }

        /// <summary>제자리 대칭(BKMIRROR) 적용 후의 (새 X축척, 새 Y축척, 새 회전각 라디안) 계산</summary>
        public static (double sx, double sy, double rotRad) MirrorInPlace(
            double sx,
            double sy,
            double rotRad,
            BkMirrorMode mode,
            IList<double> horizontalAnglesDeg = null,
            double angleTolDeg = 1.0)
        {
            var effectiveMode = mode;
            if (mode == BkMirrorMode.ByAngle)
            {
                double deg = NormalizeAngleRad(rotRad) * 180.0 / Math.PI;
                var hAngles = horizontalAnglesDeg != null && horizontalAnglesDeg.Count > 0
                    ? horizontalAnglesDeg
                    : new[] { 0.0, 180.0 };
                bool isHoriz = hAngles.Any(a =>
                {
                    double diff = Math.Abs((deg - a) % 360.0);
                    if (diff > 180.0) diff = 360.0 - diff;
                    return diff <= Math.Max(0.01, angleTolDeg);
                });
                effectiveMode = isHoriz ? BkMirrorMode.UpDown : BkMirrorMode.LeftRight;
            }

            switch (effectiveMode)
            {
                case BkMirrorMode.LeftRight:
                    return (-sx, sy, NormalizeAngleRad(-rotRad));
                case BkMirrorMode.UpDown:
                    return (sx, -sy, NormalizeAngleRad(-rotRad));
                case BkMirrorMode.BothXY:
                    return (-sx, -sy, NormalizeAngleRad(rotRad));
                default:
                    return (sx, sy, NormalizeAngleRad(rotRad));
            }
        }

        /// <summary>점(px, py)에서 선분(x1,y1)-(x2,y2)까지의 수선의 발, 거리, 접선 각도 계산 (BKROTLINE)</summary>
        public static (double footX, double footY, double dist, double angleRad) ClosestOnSegment(
            double px, double py, double x1, double y1, double x2, double y2, double addAngleDeg = 0)
        {
            double dx = x2 - x1;
            double dy = y2 - y1;
            double lenSq = dx * dx + dy * dy;
            double t = lenSq > 1e-18 ? Math.Max(0.0, Math.Min(1.0, ((px - x1) * dx + (py - y1) * dy) / lenSq)) : 0.0;
            double fx = x1 + t * dx;
            double fy = y1 + t * dy;
            double dist = Math.Sqrt((px - fx) * (px - fx) + (py - fy) * (py - fy));
            double ang = Math.Atan2(dy, dx) + addAngleDeg * Math.PI / 180.0;
            return (fx, fy, dist, NormalizeAngleRad(ang));
        }

        /// <summary>문자열에서 숫자(각도/표고 등)를 추출. 여러 숫자가 있으면 마지막 숫자를 반환 (BKROTTXT)</summary>
        public static double? ParseAngleFromText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var cleaned = text.Replace(",", "");
            var matches = LastNumberRx.Matches(cleaned);
            if (matches.Count == 0) return null;
            var last = matches[matches.Count - 1].Value;
            return double.TryParse(last, NumberStyles.Float, CultureInfo.InvariantCulture, out var val) ? val : (double?)null;
        }

        /// <summary>블록 위치(bx, by)에서 가장 가까운 숫자 문자의 각도(도)를 매칭 (BKROTTXT)</summary>
        public static bool MatchNearestTextAngle(
            double bx, double by,
            IList<(double tx, double ty, string text)> texts,
            double maxDist,
            out double angleDeg)
        {
            angleDeg = 0;
            if (texts == null || texts.Count == 0) return false;
            double bestDistSq = maxDist > 0 ? maxDist * maxDist : double.MaxValue;
            bool found = false;
            foreach (var item in texts)
            {
                var parsed = ParseAngleFromText(item.text);
                if (!parsed.HasValue) continue;
                double dSq = (bx - item.tx) * (bx - item.tx) + (by - item.ty) * (by - item.ty);
                if (dSq <= bestDistSq)
                {
                    bestDistSq = dSq;
                    angleDeg = parsed.Value;
                    found = true;
                }
            }
            return found;
        }

        /// <summary>표의 수직선 X좌표들과 수평선 Y좌표들로부터 점(bx, by)이 속한 셀 경계를 찾는다 (BKTABLE)</summary>
        public static bool FindTableCell(
            double bx, double by,
            IEnumerable<double> verticalLinesX,
            IEnumerable<double> horizontalLinesY,
            out double left, out double right, out double bottom, out double top,
            double tol = 1e-3)
        {
            left = right = bottom = top = 0;
            var xs = DeduplicateSorted(verticalLinesX, tol);
            var ys = DeduplicateSorted(horizontalLinesY, tol);
            if (xs.Count < 2 || ys.Count < 2) return false;

            int xi = -1;
            for (int i = 0; i < xs.Count - 1; i++)
            {
                if (bx >= xs[i] - tol && bx <= xs[i + 1] + tol)
                {
                    xi = i;
                    break;
                }
            }
            int yi = -1;
            for (int i = 0; i < ys.Count - 1; i++)
            {
                if (by >= ys[i] - tol && by <= ys[i + 1] + tol)
                {
                    yi = i;
                    break;
                }
            }
            if (xi < 0 || yi < 0) return false;
            left = xs[xi];
            right = xs[xi + 1];
            bottom = ys[yi];
            top = ys[yi + 1];
            return right > left + tol && top > bottom + tol;
        }

        private static List<double> DeduplicateSorted(IEnumerable<double> vals, double tol)
        {
            var res = new List<double>();
            if (vals == null) return res;
            foreach (var v in vals.OrderBy(x => x))
            {
                if (res.Count == 0 || v - res[res.Count - 1] > tol)
                    res.Add(v);
            }
            return res;
        }

        /// <summary>표 셀(cellLeft~cellRight, cellBottom~cellTop) 내부로 블록을 정렬한 새 삽입점 계산 (BKTABLE)</summary>
        public static (double newInsX, double newInsY) AlignInCell(
            double insX, double insY,
            double blkMinX, double blkMinY, double blkMaxX, double blkMaxY,
            double cellLeft, double cellRight, double cellBottom, double cellTop,
            BkHAlign hAlign, BkVAlign vAlign, double margin = 0)
        {
            double nx = insX;
            double ny = insY;
            switch (hAlign)
            {
                case BkHAlign.Left:
                    nx = insX + (cellLeft + margin - blkMinX);
                    break;
                case BkHAlign.Center:
                    nx = insX + ((cellLeft + cellRight) * 0.5 - (blkMinX + blkMaxX) * 0.5);
                    break;
                case BkHAlign.Right:
                    nx = insX + (cellRight - margin - blkMaxX);
                    break;
            }
            switch (vAlign)
            {
                case BkVAlign.Top:
                    ny = insY + (cellTop - margin - blkMaxY);
                    break;
                case BkVAlign.Middle:
                    ny = insY + ((cellBottom + cellTop) * 0.5 - (blkMinY + blkMaxY) * 0.5);
                    break;
                case BkVAlign.Bottom:
                    ny = insY + (cellBottom + margin - blkMinY);
                    break;
            }
            return (nx, ny);
        }

        /// <summary>사각형 대각선 두 점의 중심과 블록 이동 후 새 삽입점 계산 (BKMOVECEN)</summary>
        public static (double centerX, double centerY, double newInsX, double newInsY) MoveToRectCenter(
            double x1, double y1, double x2, double y2,
            double insX, double insY,
            double refX, double refY)
        {
            double cx = (x1 + x2) * 0.5;
            double cy = (y1 + y2) * 0.5;
            return (cx, cy, insX + (cx - refX), insY + (cy - refY));
        }

        /// <summary>
        /// 삼각망(3DFACE) 내부 선형 보간 또는 주변 표고점/문자(x, y, z) 최근접 탐색으로 (bx, by) 위치의 지형 표고 Z 산출 (BKELEV)
        /// </summary>
        public static double? InterpolateElevation(
            double bx, double by,
            IList<(double x1, double y1, double z1, double x2, double y2, double z2, double x3, double y3, double z3)> triangles,
            IList<(double x, double y, double z)> samplePoints,
            double maxSearchDist = 0)
        {
            if (triangles != null)
            {
                foreach (var t in triangles)
                {
                    double det = (t.y2 - t.y3) * (t.x1 - t.x3) + (t.x3 - t.x2) * (t.y1 - t.y3);
                    if (Math.Abs(det) < 1e-12) continue;
                    double l1 = ((t.y2 - t.y3) * (bx - t.x3) + (t.x3 - t.x2) * (by - t.y3)) / det;
                    double l2 = ((t.y3 - t.y1) * (bx - t.x3) + (t.x1 - t.x3) * (by - t.y3)) / det;
                    double l3 = 1.0 - l1 - l2;
                    if (l1 >= -1e-6 && l2 >= -1e-6 && l3 >= -1e-6)
                        return l1 * t.z1 + l2 * t.z2 + l3 * t.z3;
                }
            }

            if (samplePoints != null && samplePoints.Count > 0)
            {
                double maxDistSq = maxSearchDist > 0 ? maxSearchDist * maxSearchDist : double.MaxValue;
                double bestSq = maxDistSq;
                double? bestZ = null;
                foreach (var p in samplePoints)
                {
                    double dSq = (bx - p.x) * (bx - p.x) + (by - p.y) * (by - p.y);
                    if (dSq <= bestSq)
                    {
                        bestSq = dSq;
                        bestZ = p.z;
                    }
                }
                return bestZ;
            }
            return null;
        }

        /// <summary>표고 값을 접두사·소수 자리수·접미사 형식으로 포맷 (BKELEV)</summary>
        public static string FormatElevation(double z, string prefix = "EL.", int decimals = 2, string suffix = "")
        {
            int dec = Math.Max(0, Math.Min(6, decimals));
            return (prefix ?? "") + z.ToString("F" + dec, CultureInfo.InvariantCulture) + (suffix ?? "");
        }
    }
}

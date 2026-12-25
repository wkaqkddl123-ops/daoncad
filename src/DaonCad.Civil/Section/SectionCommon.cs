using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Civil.Terrain;
using DaonCad.Core;

namespace DaonCad.Civil.Section
{
    public enum TerrainScope
    {
        [Label("도면 전체 (현재 공간)")] All,
        [Label("실행 중 선택")] Pick,
    }

    /// <summary>지형 읽기 설정 (TerrainCutSettings, 횡단 추출 설정이 함께 쓴다)</summary>
    public interface ITerrainCut
    {
        TerrainScope Scope { get; }
        bool LayerFilter { get; }
        string Layers { get; }
        bool ExcludeZero { get; }
        bool ExcludeNegative { get; }
        bool Thin { get; }
        double ThinDist { get; }
        double ThinDz { get; }
        bool DropSameZ { get; }
    }

    public static class TerrainCutExt
    {
        /// <summary>교차점 → 정리된 지반선</summary>
        public static List<(double d, double z)> Clean(this ITerrainCut s, List<(double d, double z)> pts) =>
            s.Thin || s.DropSameZ ? SectionMath.Thin(pts, s.Thin ? s.ThinDist : 0, s.Thin ? s.ThinDz : 0, s.DropSameZ) : pts;
    }

    /// <summary>지형도에서 종·횡단을 뽑는 명령들의 지형 설정</summary>
    public class TerrainCutSettings : ITerrainCut
    {
        [Setting("지형 객체", "지형", Order = -20, Radio = true, Tip = "Z 값이 있는 선·폴리선·3D폴리선·3D면(삼각망)과 만나는 점을 읽는다")]
        public TerrainScope Scope { get; set; } = TerrainScope.All;

        [Setting("특정 레이어 지형만", "지형", Order = -20)]
        public bool LayerFilter { get; set; }

        [Setting("레이어 (쉼표로 여러 개)", "지형", Order = -20, EnableIf = "LayerFilter", Pick = PickKind.Layer)]
        public string Layers { get; set; } = "";

        [Setting("Z값 0 지반 제외", "지형", Order = -20)]
        public bool ExcludeZero { get; set; } = true;

        [Setting("Z값 0 미만 지반 제외", "지형", Order = -20, Tip = "해안 등 지형이 0 아래일 때만 해제")]
        public bool ExcludeNegative { get; set; } = true;

        [Setting("지정 차이 이하 정점 제거", "정점 정리", Order = -15, Tip = "삼각망에서 뽑으면 정점이 너무 촘촘해질 때")]
        public bool Thin { get; set; }

        [Setting("거리 차이 (m)", "정점 정리", Order = -15, EnableIf = "Thin")]
        public double ThinDist { get; set; } = 0.2;

        [Setting("높이 차이 (m)", "정점 정리", Order = -15, EnableIf = "Thin")]
        public double ThinDz { get; set; } = 0.02;

        [Setting("이전 점과 같은 높이 정점 제거", "정점 정리", Order = -15)]
        public bool DropSameZ { get; set; }
    }

    /// <summary>도면 객체 → 지형 선분, 곡선 → 평면 경로</summary>
    public static class TerrainSegs
    {
        public const string Types = "LINE,LWPOLYLINE,POLYLINE,3DFACE";

        /// <summary>설정대로 지형 객체 id (취소하면 null)</summary>
        public static List<ObjectId> Gather(Transaction tr, ITerrainCut s, ICollection<ObjectId> exclude)
        {
            var tv = new List<TypedValue> { new TypedValue((int)DxfCode.Start, Types) };
            if (s.LayerFilter && !string.IsNullOrWhiteSpace(s.Layers))
                tv.Add(new TypedValue((int)DxfCode.LayerName, string.Join(",", s.Layers.Split(',').Select(l => l.Trim()))));
            var filter = new SelectionFilter(tv.ToArray());
            PromptSelectionResult r;
            if (s.Scope == TerrainScope.Pick)
                r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n지형 객체 선택 (Z 값이 있는 선·3D면): " }, filter);
            else
                r = Acad.Ed.SelectAll(filter);
            if (r.Status != PromptStatus.OK) { if (s.Scope == TerrainScope.All) Acad.Write("\n도면에 지형 객체(선·폴리선·3D면)가 없습니다."); return null; }
            var space = Acad.Db.CurrentSpaceId;
            return r.Value.GetObjectIds().Where(id => !exclude.Contains(id) && ((Entity)tr.GetObject(id, OpenMode.ForRead)).OwnerId == space).ToList();
        }

        public static List<Seg3> Collect(Transaction tr, IEnumerable<ObjectId> ids)
        {
            var segs = new List<Seg3>();
            foreach (var id in ids)
            {
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent is Face f)
                {
                    var v = Enumerable.Range(0, 4).Select(i => f.GetVertexAt((short)i)).ToList();
                    int n = v[3].DistanceTo(v[2]) < 1e-9 || v[3].DistanceTo(v[0]) < 1e-9 ? 3 : 4;
                    for (int i = 0; i < n; i++) Add(segs, v[i], v[(i + 1) % n]);
                    if (n == 4) Add(segs, v[0], v[2]);
                    continue;
                }
                if (ent == null) continue;
                var pts = TerrainSource.Vertices(ent, tr, out bool isLine, out bool closed);
                if (!isLine) continue;
                for (int i = 0; i + 1 < pts.Count; i++) Add(segs, pts[i], pts[i + 1]);
                if (closed && pts.Count > 2) Add(segs, pts[pts.Count - 1], pts[0]);
            }
            return segs;
        }

        /// <summary>지형 객체 중 3D면을 삼각형으로 (사각 면은 둘로)</summary>
        public static List<(double x1, double y1, double z1, double x2, double y2, double z2, double x3, double y3, double z3)> Triangles(Transaction tr, IEnumerable<ObjectId> ids)
        {
            var r = new List<(double, double, double, double, double, double, double, double, double)>();
            foreach (var id in ids)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is Face f)) continue;
                var v = Enumerable.Range(0, 4).Select(i => f.GetVertexAt((short)i)).ToList();
                r.Add((v[0].X, v[0].Y, v[0].Z, v[1].X, v[1].Y, v[1].Z, v[2].X, v[2].Y, v[2].Z));
                if (v[3].DistanceTo(v[2]) > 1e-9 && v[3].DistanceTo(v[0]) > 1e-9)
                    r.Add((v[0].X, v[0].Y, v[0].Z, v[2].X, v[2].Y, v[2].Z, v[3].X, v[3].Y, v[3].Z));
            }
            return r;
        }

        /// <summary>경로 시·종점이 3D면 안이면 정확한 높이를 지반 교차점 목록에 넣는다</summary>
        public static List<(double d, double z)> PinEndsOnFaces(List<(double d, double z)> cut, IList<(double x, double y)> path, double len,
            List<(double x1, double y1, double z1, double x2, double y2, double z2, double x3, double y3, double z3)> tris, bool excludeZero, bool excludeNegative)
        {
            if (tris.Count == 0 || path.Count < 2) return cut;
            var a = path[0]; var b = path[path.Count - 1];
            return SectionMath.PinEnds(cut, 0, len,
                SectionMath.TriZ(tris, a.x, a.y, excludeZero, excludeNegative),
                SectionMath.TriZ(tris, b.x, b.y, excludeZero, excludeNegative));
        }

        private static void Add(List<Seg3> segs, Point3d a, Point3d b)
        {
            if (Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y) < 1e-12) return;
            segs.Add(new Seg3(a.X, a.Y, a.Z, b.X, b.Y, b.Z));
        }

        /// <summary>곡선의 평면 경로 (호는 잘게). 거리는 곡선 길이와 거의 같다.</summary>
        public static List<(double x, double y)> Path(Curve c, Transaction tr)
        {
            if (c is Arc || c is Circle || c is Spline || c is Ellipse)
            {
                double len = c.GetDistanceAtParameter(c.EndParam);
                int n = Math.Max(8, Math.Min(2000, (int)Math.Ceiling(len / 0.5)));
                return Enumerable.Range(0, n + 1).Select(i => c.GetPointAtDist(len * i / n)).Select(p => (p.X, p.Y)).ToList();
            }
            var pts = TerrainSource.Vertices(c, tr, out _, out bool closed).Select(p => (p.X, p.Y)).ToList();
            if (closed && pts.Count > 0) pts.Add(pts[0]);
            return pts;
        }

        /// <summary>경로 거리 d의 평면 점</summary>
        public static (double x, double y) PointAt(IList<(double x, double y)> path, double[] ch, double d)
        {
            for (int i = 0; i + 1 < path.Count; i++)
                if (d <= ch[i + 1] + 1e-9 || i + 2 == path.Count)
                {
                    double span = ch[i + 1] - ch[i], t = span < 1e-12 ? 0 : (d - ch[i]) / span;
                    return (path[i].x + (path[i + 1].x - path[i].x) * t, path[i].y + (path[i + 1].y - path[i].y) * t);
                }
            return path.Count > 0 ? path[0] : (0, 0);
        }

        /// <summary>선형 진행 방향 확인 (시점에서 화살표 미리 보기 대신 시점 표시 후 예/아니오)</summary>
        public static bool? ConfirmDirection(Curve c)
        {
            var p = c.StartPoint;
            Acad.Write($"\n선형 시점: ({p.X:F3}, {p.Y:F3})");
            try
            {
                var dir = c.GetFirstDerivative(c.StartParam).GetNormal();
                double len = Math.Max(1, c.GetDistanceAtParameter(c.EndParam) * 0.05);
                var tip = p + dir * len;
                Acad.Ed.DrawVector(p, tip, 1, true);
                Acad.Ed.DrawVector(tip, tip + dir.RotateBy(Math.PI * 5 / 6, Vector3d.ZAxis) * len * 0.3, 1, true);
                Acad.Ed.DrawVector(tip, tip + dir.RotateBy(-Math.PI * 5 / 6, Vector3d.ZAxis) * len * 0.3, 1, true);
            }
            catch (Exception) { }
            return Acad.AskYesNo("선형 진행 방향이 맞습니까?", true);
        }
    }

    public enum VertexLabel
    {
        [Label("표기 안 함")] None,
        [Label("절대 거리 / 절대 높이")] AbsAbs,
        [Label("절대 거리 / 중심 기준 상대 높이")] AbsRel,
        [Label("높이만")] ZOnly,
    }

    public enum XsFormat
    {
        [Label("지반 중심 기준 좌, 우 구분 (거리·높이(좌), 측점, 거리·높이(우))")] CenterSplit,
        [Label("지반 중심 기준 1열 (측점, 거리 −좌 +우, 높이)")] CenterColumn,
        [Label("지반 왼쪽부터 1열 (측점, 거리, 높이)")] LeftColumn,
    }

    public enum XsValues
    {
        [Label("절대 거리 / 절대 지반고")] AbsAbs,
        [Label("상대 거리 / 상대 지반고")] RelRel,
        [Label("상대 거리 / 절대 지반고")] RelAbs,
        [Label("절대 거리 / 중심 기준 높이 차")] AbsCenter,
        [Label("절대 거리 / 상대 지반고")] AbsRel,
    }

    /// <summary>횡단 그리기 공통 설정 (XST, XS3, XSD)</summary>
    public class XsDrawSettings
    {
        [Setting("지반선 레이어", "횡단 그리기", Column = 1, Pick = PickKind.Layer)]
        public string GroundLayer { get; set; } = "DC-횡단-지반선";

        [Setting("중심·측점 레이어", "횡단 그리기", Column = 1, Pick = PickKind.Layer)]
        public string CenterLayer { get; set; } = "DC-횡단-중심";

        [Setting("문자 레이어", "횡단 그리기", Column = 1, Pick = PickKind.Layer)]
        public string TextLayer { get; set; } = "DC-횡단-문자";

        [Setting("중심 세로선 길이", "횡단 그리기", Column = 1)]
        public double CenterLength { get; set; } = 10;

        [Setting("측점, 지반고 문자 높이", "횡단 그리기", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.0;

        [Setting("지반고 머리말/꼬리말", "횡단 그리기", Column = 1, Tip = "예: GH=/m → GH=12.34m")]
        public string GroundPrefix { get; set; } = "GH=";

        [Setting("거리 소수 자리", "횡단 그리기", Column = 1)]
        public int DistDecimals { get; set; } = 2;

        [Setting("높이 소수 자리", "횡단 그리기", Column = 1)]
        public int ZDecimals { get; set; } = 3;

        [Setting("정점마다 거리/높이", "횡단 그리기", Column = 1)]
        public VertexLabel VertexLabels { get; set; } = VertexLabel.None;

        [Setting("정점 문자 높이", "횡단 그리기", Column = 1, EnableIf = "VertexLabels=AbsAbs|AbsRel|ZOnly")]
        public double VertexTextHeight { get; set; } = 0.5;

        [Setting("정점 문자 각도 (도)", "횡단 그리기", Column = 1, EnableIf = "VertexLabels=AbsAbs|AbsRel|ZOnly")]
        public double VertexAngle { get; set; } = 90;

        [Setting("지반선 색상 (0 = 레이어 색)", "횡단 그리기", Column = 1)]
        public int GroundColor { get; set; }

        public string GroundText(double z)
        {
            var parts = (GroundPrefix ?? "").Split('/');
            return parts[0] + Acad.Fmt(z, Math.Min(ZDecimals, 3)) + (parts.Length > 1 ? parts[1] : "");
        }
    }

    /// <summary>한 횡단면 (중심 기준 거리 −좌 / +우, 높이)</summary>
    public sealed class CrossSection
    {
        public double Station;
        public string Label;
        public List<(double off, double z)> Points = new List<(double, double)>();
        public double? CenterZ => SectionMath.ZAt(Points.Select(p => (p.off, p.z)).ToList(), 0);
    }

    public static class XsDraw
    {
        /// <summary>
        /// 횡단 하나를 그린다. ins = 중심 지반 위치 (도면에서 1:1). 지반선은 ins 기준 (거리, 높이 − 중심 높이).
        /// 돌려주는 값: 그린 범위 (위·아래)
        /// </summary>
        public static (double minY, double maxY) Draw(Transaction tr, Point3d ins, CrossSection xs, XsDrawSettings s)
        {
            Acad.EnsureLayer(tr, s.GroundLayer, 3);
            Acad.EnsureLayer(tr, s.CenterLayer, 1);
            Acad.EnsureLayer(tr, s.TextLayer, 2);
            var pts = xs.Points;
            if (pts.Count == 0) return (ins.Y, ins.Y);
            double zc = xs.CenterZ ?? pts.OrderBy(p => Math.Abs(p.off)).First().z;
            Point2d P((double off, double z) p) => new Point2d(ins.X + p.off, ins.Y + p.z - zc);
            var gid = Acad.AddPolyline(tr, pts.Select(P).ToList(), s.GroundLayer);
            if (s.GroundColor > 0 && s.GroundColor < 256) ((Entity)tr.GetObject(gid, OpenMode.ForWrite)).ColorIndex = s.GroundColor;

            double top = ins.Y + Math.Max(s.CenterLength, pts.Max(p => p.z) - zc + s.TextHeight);
            Acad.AddLine(tr, new Point3d(ins.X, ins.Y - s.CenterLength * 0.2, 0), new Point3d(ins.X, top, 0), s.CenterLayer);
            double h = s.TextHeight;
            if (!string.IsNullOrEmpty(xs.Label))
                Acad.AddText(tr, new Point3d(ins.X, top + h * 2.0, 0), h * 1.2, xs.Label, s.CenterLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
            Acad.AddText(tr, new Point3d(ins.X, top + h * 0.5, 0), h, s.GroundText(zc), s.TextLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);

            if (s.VertexLabels != VertexLabel.None)
                foreach (var p in pts)
                {
                    string t = s.VertexLabels == VertexLabel.ZOnly ? Acad.Fmt(p.z, s.ZDecimals)
                        : Acad.Fmt(p.off, s.DistDecimals) + "/" + Acad.Fmt(s.VertexLabels == VertexLabel.AbsRel ? p.z - zc : p.z, s.ZDecimals);
                    var at = P(p);
                    Acad.AddText(tr, new Point3d(at.X, at.Y + s.VertexTextHeight * 0.5, 0), s.VertexTextHeight, t, s.TextLayer, s.VertexAngle * Math.PI / 180);
                }
            double minY = ins.Y + pts.Min(p => p.z) - zc;
            return (Math.Min(minY, ins.Y - s.CenterLength * 0.2), top + h * 3.5);
        }

        /// <summary>횡단 자료 파일 (측점 거리, 중심 기준 거리, EL) — XSD가 다시 읽는다</summary>
        public static void WriteCsv(string path, IEnumerable<CrossSection> list)
        {
            var sb = new StringBuilder("STATION,OFFSET,EL\r\n");
            foreach (var xs in list)
                foreach (var p in xs.Points)
                    sb.Append(xs.Station.ToString("0.###", CultureInfo.InvariantCulture)).Append(',')
                      .Append(p.off.ToString("0.###", CultureInfo.InvariantCulture)).Append(',')
                      .Append(p.z.ToString("0.###", CultureInfo.InvariantCulture)).Append("\r\n");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
        }
    }

    /// <summary>
    /// 횡단 자료 읽기 (3열: 측점, 거리, 높이 — 측점이 빈 줄은 앞 측점).
    /// 측점은 거리 숫자나 0+000 형식. 거리 방식: 중심 기준(−좌 +우) 또는 왼쪽부터.
    /// </summary>
    public enum XsSide
    {
        [Label("좌, 우측")] Both,
        [Label("좌측만")] Left,
        [Label("우측만")] Right,
    }

    /// <summary>횡단 경계 폭 자료 (측점, 좌·우 거리 여러 개)</summary>
    public static class XsWidthData
    {
        /// <summary>
        /// 행 → 측점별 좌·우 폭 (안쪽부터). 형식: 측점, [구분(좌/우/L/R)], 거리. 측점 칸이 비면 앞 측점.
        /// 구분 열이 없으면: 음수 거리가 있으면 음수=좌, 아니면 side에 따라 좌·우 번갈아(Both) 또는 한쪽.
        /// </summary>
        public static List<(double sta, List<double> left, List<double> right)> Parse(IList<string[]> rows, StationKind kind, double interval, XsSide side)
        {
            var res = new List<(double sta, List<double> left, List<double> right)>();
            bool anyNeg = rows.Any(r => r.Length >= 2 && Alignment.AlignDraw.Num(r[r.Length >= 3 ? 2 : 1]) is double v && v < 0);
            (double sta, List<double> left, List<double> right)? cur = null;
            int alt = 0;
            foreach (var r in rows)
            {
                if (r.Length < 2) continue;
                string st = (r[0] ?? "").Trim();
                if (st.Length > 0)
                {
                    var sv = Alignment.AlignDraw.Num(st) ?? Station.Parse(st, kind, interval);
                    if (sv == null) continue; // 제목 행
                    if (cur == null || Math.Abs(cur.Value.sta - sv.Value) > 1e-9) { cur = (sv.Value, new List<double>(), new List<double>()); res.Add(cur.Value); alt = 0; }
                }
                if (cur == null) continue;
                string lab = r.Length >= 3 ? (r[1] ?? "").Trim().ToUpperInvariant() : "";
                var d = Alignment.AlignDraw.Num(r[r.Length >= 3 ? 2 : 1]);
                if (d == null) continue;
                bool left;
                if (lab == "좌" || lab == "L" || lab == "좌측") left = true;
                else if (lab == "우" || lab == "R" || lab == "우측") left = false;
                else if (anyNeg) left = d.Value < 0;
                else left = side == XsSide.Left || (side == XsSide.Both && alt++ % 2 == 0);
                (left ? cur.Value.left : cur.Value.right).Add(Math.Abs(d.Value));
            }
            return res;
        }

        /// <summary>측점 사이를 n등분해 폭을 직선 보간 (점 수가 같은 쪽만)</summary>
        public static List<(double sta, List<double> left, List<double> right)> Divide(IList<(double sta, List<double> left, List<double> right)> rows, int n)
        {
            var o = rows.OrderBy(r => r.sta).ToList();
            if (n <= 1 || o.Count < 2) return o;
            var res = new List<(double sta, List<double> left, List<double> right)>();
            for (int i = 0; i + 1 < o.Count; i++)
            {
                var a = o[i]; var b = o[i + 1];
                res.Add(a);
                for (int k = 1; k < n; k++)
                {
                    double t = (double)k / n;
                    List<double> L(List<double> x, List<double> y) => x.Count == y.Count ? x.Zip(y, (p, q) => p + (q - p) * t).ToList() : (t < 0.5 ? x : y).ToList();
                    res.Add((a.sta + (b.sta - a.sta) * t, L(a.left, b.left), L(a.right, b.right)));
                }
            }
            res.Add(o[o.Count - 1]);
            return res;
        }
    }

    public static class XsData
    {
        public static List<CrossSection> FromRows(IEnumerable<string[]> rows, StationKind kind, double noInterval, bool fromLeft, bool relativeZ)
        {
            var list = new List<CrossSection>();
            CrossSection cur = null;
            foreach (var r in rows)
            {
                if (r.Length < 3) continue;
                var staText = r[0]?.Trim() ?? "";
                if (!double.TryParse(r[1]?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var off)) continue;
                if (!double.TryParse(r[2]?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var z)) continue;
                if (staText.Length > 0)
                {
                    var sta = Station.Parse(staText, kind, noInterval);
                    if (sta == null) continue; // 머리글
                    if (cur == null || Math.Abs(cur.Station - sta.Value) > 1e-6)
                    {
                        cur = new CrossSection { Station = sta.Value };
                        list.Add(cur);
                    }
                }
                if (cur == null) continue;
                cur.Points.Add((off, z));
            }
            foreach (var xs in list)
            {
                xs.Points = xs.Points.OrderBy(p => p.off).ToList();
                if (fromLeft && xs.Points.Count > 0)
                {
                    double o0 = xs.Points[0].off;
                    xs.Points = xs.Points.Select(p => (p.off - o0, p.z)).ToList();
                }
                if (relativeZ)
                {
                    // 상대 높이: 중심(0) 값이 절대 높이, 나머지는 중심 기준 차이
                    var c = xs.Points.FirstOrDefault(p => Math.Abs(p.off) < 1e-9);
                    double zc = c.z;
                    xs.Points = xs.Points.Select(p => Math.Abs(p.off) < 1e-9 ? p : (p.off, zc + p.z)).ToList();
                }
            }
            return list;
        }

        /// <summary>
        /// 횡단 형식·거리/높이 방식에 따라 읽는다.
        /// 좌, 우 구분: 거리(좌), 높이(좌), 측점, 거리(우), 높이(우) — 측점 아래 칸이 중심 지반고, 좌·우는 중심에서 바깥쪽 순서.
        /// 상대 거리 = 앞 점(중심 쪽)과의 거리, 상대 지반고 = 앞 점과의 높이 차.
        /// </summary>
        public static List<CrossSection> FromTable(IEnumerable<string[]> rows, XsFormat fmt, XsValues vals, StationKind kind, double interval)
        {
            if (fmt == XsFormat.CenterSplit) return FromSplit(rows, vals, kind, interval);
            var raw = new List<(double sta, List<(double d, double z)> pts)>();
            foreach (var r in rows)
            {
                if (r.Length < 3) continue;
                var staText = r[0]?.Trim() ?? "";
                var d = Num(r[1]); var z = Num(r[2]);
                if (staText.Length > 0)
                {
                    var sta = Station.Parse(staText, kind, interval);
                    if (sta == null || d == null || z == null) continue; // 머리글
                    if (raw.Count == 0 || Math.Abs(raw[raw.Count - 1].sta - sta.Value) > 1e-6) raw.Add((sta.Value, new List<(double, double)>()));
                }
                if (raw.Count == 0 || d == null || z == null) continue;
                raw[raw.Count - 1].pts.Add((d.Value, z.Value));
            }
            var list = new List<CrossSection>();
            foreach (var (sta, pts) in raw)
            {
                List<(double, double)> res;
                if (fmt == XsFormat.LeftColumn) res = FromLeftList(pts, vals);
                else
                {
                    int c = pts.FindIndex(p => Math.Abs(p.d) < 1e-9);
                    if (c < 0)
                    {
                        if (vals != XsValues.AbsAbs) continue; // 상대 값은 중심(거리 0) 행이 있어야 한다
                        res = pts.Select(p => (p.d, p.z)).ToList();
                    }
                    else
                    {
                        double zc = pts[c].z;
                        var left = Enumerable.Range(0, c).Reverse().Select(i => pts[i]).ToList();     // 중심 쪽부터
                        var right = pts.Skip(c + 1).ToList();
                        res = Side(left, zc, -1, vals).Concat(new[] { (0.0, zc) }).Concat(Side(right, zc, 1, vals)).ToList();
                    }
                }
                list.Add(new CrossSection { Station = sta, Points = res.OrderBy(p => p.Item1).ToList() });
            }
            return list;
        }

        private static List<CrossSection> FromSplit(IEnumerable<string[]> rows, XsValues vals, StationKind kind, double interval)
        {
            var list = new List<CrossSection>();
            double sta = 0; double? zc = null; bool open = false;
            var left = new List<(double d, double z)>(); var right = new List<(double d, double z)>();
            void Close()
            {
                if (!open) return;
                open = false;
                if (zc == null && vals != XsValues.AbsAbs) return;
                double c = zc ?? 0;
                var pts = Side(left, c, -1, vals).Concat(Side(right, c, 1, vals)).ToList();
                if (zc != null) pts.Add((0, c));
                list.Add(new CrossSection { Station = sta, Points = pts.OrderBy(p => p.Item1).ToList() });
            }
            foreach (var r in rows)
            {
                string Cell(int i) => i < r.Length ? (r[i] ?? "").Trim() : "";
                var mid = Cell(2);
                if (mid.Length > 0)
                {
                    if (!open || zc != null)
                    {
                        var s = Station.Parse(mid, kind, interval);
                        if (s == null) continue; // 머리글
                        Close();
                        sta = s.Value; zc = null; open = true; left.Clear(); right.Clear();
                    }
                    else zc = Num(mid);
                }
                if (!open) continue;
                var dl = Num(Cell(0)); var zl = Num(Cell(1)); var dr = Num(Cell(3)); var zr = Num(Cell(4));
                if (dl.HasValue && zl.HasValue) left.Add((dl.Value, zl.Value));
                if (dr.HasValue && zr.HasValue) right.Add((dr.Value, zr.Value));
            }
            Close();
            return list;
        }

        /// <summary>한쪽 점들 (중심 쪽부터) → (중심 기준 거리, EL)</summary>
        private static IEnumerable<(double, double)> Side(List<(double d, double z)> pts, double zc, int sign, XsValues vals)
        {
            double off = 0, z = zc;
            foreach (var p in pts)
            {
                switch (vals)
                {
                    case XsValues.RelRel: off += Math.Abs(p.d); z += p.z; break;
                    case XsValues.RelAbs: off += Math.Abs(p.d); z = p.z; break;
                    case XsValues.AbsCenter: off = Math.Abs(p.d); z = zc + p.z; break;
                    case XsValues.AbsRel: off = Math.Abs(p.d); z += p.z; break;
                    default: off = Math.Abs(p.d); z = p.z; break;
                }
                yield return (sign * off, z);
            }
        }

        /// <summary>왼쪽부터 1열 → 맨 왼쪽이 0 (첫 행 높이는 절대)</summary>
        private static List<(double, double)> FromLeftList(List<(double d, double z)> pts, XsValues vals)
        {
            var res = new List<(double, double)>();
            if (pts.Count == 0) return res;
            double d0 = pts[0].d, z0 = pts[0].z, off = 0, z = z0;
            res.Add((0, z0));
            for (int i = 1; i < pts.Count; i++)
            {
                var p = pts[i];
                switch (vals)
                {
                    case XsValues.RelRel: off += Math.Abs(p.d); z += p.z; break;
                    case XsValues.RelAbs: off += Math.Abs(p.d); z = p.z; break;
                    case XsValues.AbsCenter: off = p.d - d0; z = z0 + p.z; break;
                    case XsValues.AbsRel: off = p.d - d0; z += p.z; break;
                    default: off = p.d - d0; z = p.z; break;
                }
                res.Add((off, z));
            }
            return res;
        }

        /// <summary>한쪽 점들 (중심 쪽부터, (중심 기준 |거리|, EL)) → 내보낼 (거리, 높이)</summary>
        private static List<(double d, double z)> Encode(IList<(double off, double z)> side, double zc, XsValues vals)
        {
            var r = new List<(double d, double z)>();
            double po = 0, pz = zc;
            foreach (var p in side)
            {
                double o = Math.Abs(p.off);
                switch (vals)
                {
                    case XsValues.RelRel: r.Add((o - po, p.z - pz)); break;
                    case XsValues.RelAbs: r.Add((o - po, p.z)); break;
                    case XsValues.AbsCenter: r.Add((o, p.z - zc)); break;
                    case XsValues.AbsRel: r.Add((o, p.z - pz)); break;
                    default: r.Add((o, p.z)); break;
                }
                po = o; pz = p.z;
            }
            return r;
        }

        /// <summary>
        /// 횡단 하나 → 야장 행 (읽기 FromTable과 같은 형식). pts = (중심 기준 거리, EL), 중심이 없으면 보간해 넣는다.
        /// form: 0 = 좌·우 구분, 1 = 중심 기준 1열, 2 = 왼쪽부터 1열, 3 = 중심 기준 1행.
        /// 1열(중심 기준)은 거리 상대 → 절대, 높이 상대 → 중심 기준으로 바꾼다.
        /// </summary>
        public static List<object[]> ToRows(object sta, IList<(double off, double z)> pts, int form, XsValues vals, bool leftNegative, int dd, int zd)
        {
            var rows = new List<object[]>();
            var o = pts.OrderBy(p => p.off).ToList();
            if (o.Count == 0) return rows;
            double zc = SectionMath.ZAt(o, 0) ?? o.OrderBy(p => Math.Abs(p.off)).First().z;
            var left = o.Where(p => p.off < -1e-9).OrderByDescending(p => p.off).ToList();
            var right = o.Where(p => p.off > 1e-9).ToList();
            object D(double v, bool l) => Math.Round(l && leftNegative ? -v : v, dd);
            object Z(double v) => Math.Round(v, zd);
            if (form == 2)
            {
                double d0 = o[0].off, z0 = o[0].z, po = d0, pz = z0;
                for (int i = 0; i < o.Count; i++)
                {
                    var p = o[i]; double dd2, zz;
                    if (i == 0) { dd2 = 0; zz = z0; }
                    else switch (vals)
                    {
                        case XsValues.RelRel: dd2 = p.off - po; zz = p.z - pz; break;
                        case XsValues.RelAbs: dd2 = p.off - po; zz = p.z; break;
                        case XsValues.AbsCenter: dd2 = p.off - d0; zz = p.z - z0; break;
                        case XsValues.AbsRel: dd2 = p.off - d0; zz = p.z - pz; break;
                        default: dd2 = p.off - d0; zz = p.z; break;
                    }
                    rows.Add(new[] { i == 0 ? sta : "", Math.Round(dd2, dd), Z(zz) });
                    po = p.off; pz = p.z;
                }
                return rows;
            }
            if (form == 1)
            {
                var v1 = vals == XsValues.AbsAbs || vals == XsValues.RelAbs ? XsValues.AbsAbs : XsValues.AbsCenter;
                var le = Encode(left, zc, v1); var re = Encode(right, zc, v1);
                for (int i = le.Count - 1; i >= 0; i--) rows.Add(new[] { "", D(le[i].d, true), Z(le[i].z) });
                rows.Add(new[] { "", 0.0, Z(zc) });
                foreach (var p in re) rows.Add(new[] { "", D(p.d, false), Z(p.z) });
                rows[0][0] = sta;
                return rows;
            }
            var l2 = Encode(left, zc, vals); var r2 = Encode(right, zc, vals);
            if (form == 3)
            {
                var row = new List<object> { sta, Z(zc), "좌" };
                foreach (var p in l2) { row.Add(D(p.d, true)); row.Add(Z(p.z)); }
                row.Add("우");
                foreach (var p in r2) { row.Add(D(p.d, false)); row.Add(Z(p.z)); }
                rows.Add(row.ToArray());
                return rows;
            }
            int n = Math.Max(2, Math.Max(l2.Count, r2.Count));
            for (int i = 0; i < n; i++)
                rows.Add(new[]
                {
                    i < l2.Count ? D(l2[i].d, true) : "", i < l2.Count ? Z(l2[i].z) : "",
                    i == 0 ? sta : i == 1 ? Z(zc) : "",
                    i < r2.Count ? D(r2[i].d, false) : "", i < r2.Count ? Z(r2[i].z) : "",
                });
            return rows;
        }

        /// <summary>
        /// 횡단 절·성토 면적: 겹치는 거리 범위에서 계획선이 지반선보다 위면 성토, 아래면 절토.
        /// 두 선 모두 (중심 기준 거리, EL).
        /// </summary>
        public static (double cut, double fill) CutFill(IList<(double x, double z)> ground, IList<(double x, double z)> plan)
        {
            if (ground.Count < 2 || plan.Count < 2) return (0, 0);
            var g = ground.OrderBy(p => p.x).Select(p => (p.x, p.z)).ToList();
            var pl = plan.OrderBy(p => p.x).Select(p => (p.x, p.z)).ToList();
            double a = Math.Max(g[0].Item1, pl[0].Item1), b = Math.Min(g[g.Count - 1].Item1, pl[pl.Count - 1].Item1);
            if (b - a < 1e-9) return (0, 0);
            var xs = g.Select(p => p.Item1).Concat(pl.Select(p => p.Item1)).Where(x => x > a && x < b).Concat(new[] { a, b }).Distinct().OrderBy(x => x).ToList();
            double cut = 0, fill = 0;
            double D(double x) => (SectionMath.ZAt(pl, x) ?? 0) - (SectionMath.ZAt(g, x) ?? 0);
            for (int i = 0; i + 1 < xs.Count; i++)
            {
                double w = xs[i + 1] - xs[i];
                if (w < 1e-12) continue;
                double d0 = D(xs[i]), d1 = D(xs[i + 1]);
                if (d0 >= 0 && d1 >= 0) fill += (d0 + d1) / 2 * w;
                else if (d0 <= 0 && d1 <= 0) cut -= (d0 + d1) / 2 * w;
                else
                {
                    double xz = w * d0 / (d0 - d1);
                    if (d0 > 0) { fill += d0 * xz / 2; cut -= d1 * (w - xz) / 2; }
                    else { cut -= d0 * xz / 2; fill += d1 * (w - xz) / 2; }
                }
            }
            return (cut, fill);
        }

        /// <summary>토적표 (양단면 평균법): 측점 순서대로 거리, 절·성토량, 누계</summary>
        public static List<(double sta, double dist, double cutVol, double fillVol, double cutSum, double fillSum)> Volumes(IList<(double sta, double cut, double fill)> rows)
        {
            var r = new List<(double, double, double, double, double, double)>();
            double cs = 0, fs = 0;
            var o = rows.OrderBy(x => x.sta).ToList();
            for (int i = 0; i < o.Count; i++)
            {
                double d = i == 0 ? 0 : o[i].sta - o[i - 1].sta;
                double cv = i == 0 ? 0 : (o[i].cut + o[i - 1].cut) / 2 * d, fv = i == 0 ? 0 : (o[i].fill + o[i - 1].fill) / 2 * d;
                cs += cv; fs += fv;
                r.Add((o[i].sta, d, cv, fv, cs, fs));
            }
            return r;
        }

        /// <summary>제외 측점 목록 (쉼표·공백 구분)</summary>
        public static List<double> StationList(string text, StationKind kind, double interval) =>
            (text ?? "").Split(new[] { ',', ';', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => Station.Parse(t.Trim(), kind, interval)).Where(v => v.HasValue).Select(v => v.Value).ToList();

        private static double? Num(string s) =>
            double.TryParse((s ?? "").Trim().Replace(",", ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null;

        public static List<string[]> ReadCsv(string path)
        {
            byte[] b = File.ReadAllBytes(path);
            string text;
            try { text = new UTF8Encoding(false, true).GetString(b); }
            catch (DecoderFallbackException)
            {
#if NET
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
                text = Encoding.GetEncoding(949).GetString(b);
            }
            return Pipe.PipeNetImport.ParseDelimited(text, true)
                .Where(row => row.Length > 1 || !string.IsNullOrWhiteSpace(row[0])).ToList();
        }
    }
}

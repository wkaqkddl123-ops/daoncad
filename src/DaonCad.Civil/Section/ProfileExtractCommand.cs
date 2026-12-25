using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Section.ProfileExtractCommand))]

namespace DaonCad.Civil.Section
{
    public enum ProfileMarks
    {
        [Label("종단 측점 간격만")] Interval,
        [Label("지형과 교차점(+측점)만")] Crossings,
        [Label("측점 간격 및 + 측점 모두")] Both,
        [Label("엑셀 측점 목록")] Excel,
        [Label("그려진 횡단선 선택")] DrawnLines,
    }

    public sealed class ProfileExtractSettings : TerrainCutSettings
    {
        [Setting("측점 구분", "기본 설정", Radio = true)]
        public StationKind Kind { get; set; } = StationKind.Sta;

        [Setting("선형 시작 거리", "기본 설정", Tip = "숫자 또는 0+000. Broken Chain, 분리 구간 등")]
        public string StartDistance { get; set; } = "0";

        [Setting("종단 측점 간격 (m)", "기본 설정", Tip = "세로선·지반고 표기 간격, NO 측점 번호 간격")]
        public double Interval { get; set; } = 20;

        [Setting("H 축척", "기본 설정", Options = ProfileBaseSettings.HScales)]
        public double HScale { get; set; } = 1000;

        [Setting("V 축척", "기본 설정", Options = ProfileBaseSettings.VScales, Tip = "166.6666667 = EL 10m가 도면 60일 때")]
        public double VScale { get; set; } = 200;

        [Setting("시, 종점 Z 값 없는 구간", "기본 설정")]
        public EndMode Ends { get; set; } = EndMode.Extend;

        [Setting("세로선·지반고 표기", "표기", Column = 1, Radio = true)]
        public ProfileMarks Marks { get; set; } = ProfileMarks.Interval;

        [Setting("엑셀 목록에 정체인 자동 삽입", "표기", Column = 1, EnableIf = "Marks=Excel")]
        public bool AddFullChains { get; set; } = true;

        [Setting("횡단선 레이어만 (쉼표로)", "표기", Column = 1, EnableIf = "Marks=DrawnLines", Pick = PickKind.Layer)]
        public string CrossLayers { get; set; } = "";

        [Setting("표 문자 높이", "표기", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2.5;

        [Setting("표 제목 문자 높이", "표기", Column = 1, Pick = PickKind.TextHeight)]
        public double TitleHeight { get; set; } = 3.0;

        [Setting("표 한 칸 높이 (0 = 자동)", "표기", Column = 1)]
        public double RowHeight { get; set; }

        [Setting("지반고 소수 자리", "표기", Column = 1)]
        public int Decimals { get; set; } = 2;

        [Setting("종단 최하단 높이 지정", "표기", Column = 1)]
        public bool FixDatum { get; set; }

        [Setting("최하단 높이", "표기", Column = 1, EnableIf = "FixDatum")]
        public double DatumEl { get; set; }

        [Setting("축척 막대 그리기", "표기", Column = 1)]
        public bool ScaleBar { get; set; } = true;

        [Setting("축척 막대 EL 간격", "표기", Column = 1, Options = "1,2,5,10", EnableIf = "ScaleBar")]
        public double BarInterval { get; set; } = 1;

        [Setting("축척 막대 폭", "표기", Column = 1, Options = "1,2,3,5", EnableIf = "ScaleBar")]
        public double BarWidth { get; set; } = 2;

        [Setting("표준 레이어 사용", "표기", Column = 1, Tip = "해제하면 색상 번호 이름의 레이어")]
        public bool StandardLayers { get; set; } = true;

        public double Start() => Station.Parse(StartDistance, Kind, Interval) ?? 0;
        public string Sta(double sta) => Station.Format(sta, Kind, Interval, 3, true);
    }

    /// <summary>
    /// PFT 지형도에서 종단 추출 — 선형과 지형(Z 값 선·3D면)의 교차점으로 종단 지반선·세로선·종단 표를 그린다. 지반고 엑셀로 내보내기.
    /// </summary>
    public sealed class ProfileExtractCommand
    {
        private const string Code = "PFT";

        [CommandMethod("DAONCAD", Code, CommandFlags.Modal)]
        public void Run()
        {
            var s = SettingsStore.Load<ProfileExtractSettings>(Code);
            var key = SettingsDialog.Show(Code, "지형도에서 종단 추출",
                "선형과 Z 값이 있는 지형(선·폴리선·3D폴리선·삼각망 3D면)의 교차점으로 종단 지반선을 그립니다. 교차점이 적으면 먼저 SVT로 삼각망을 그리세요.", s,
                new[] { new DialogAction("go", "종단 추출"), new DialogAction("XLS", "지반고 엑셀로") });
            if (key == null) return;
            ProfileLayers.Standard = s.StandardLayers;
            string msg = key == "XLS" ? GroundToExcel(s) : Extract(s);
            if (msg != null) Acad.Write("\n" + msg);
        }

        /// <summary>선형 고르기: 고른 위치가 끝점 쪽이면 거꾸로</summary>
        internal static (ObjectId id, bool reversed) PickAlignment(string msg)
        {
            var o = new PromptEntityOptions("\n" + msg);
            o.SetRejectMessage("\n선이나 폴리선을 선택하세요.");
            o.AddAllowedClass(typeof(Curve), false);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status != PromptStatus.OK) return (ObjectId.Null, false);
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var c = (Curve)tr.GetObject(r.ObjectId, OpenMode.ForRead);
                var p = r.PickedPoint.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                var near = c.GetClosestPointTo(p, Vector3d.ZAxis, false);
                double d = c.GetDistAtPoint(near), len = c.GetDistanceAtParameter(c.EndParam);
                return (r.ObjectId, !c.Closed && d > len / 2);
            }
        }

        private static string Extract(ProfileExtractSettings s)
        {
            var (aid, rev) = PickAlignment("선형의 시점 쪽 선택: ");
            if (aid.IsNull) return null;
            List<(double sta, double z)> ground;
            List<double> marks;
            double start = s.Start(), len;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var c = (Curve)tr.GetObject(aid, OpenMode.ForRead);
                var path = TerrainSegs.Path(c, tr);
                if (rev) path.Reverse();
                var ch = SectionMath.Chainage(path);
                len = ch[ch.Length - 1];
                var terr = TerrainSegs.Gather(tr, s, new HashSet<ObjectId> { aid });
                if (terr == null) return null;
                var cut = SectionMath.Cut(path, TerrainSegs.Collect(tr, terr), s.ExcludeZero, s.ExcludeNegative);
                if (cut.Count == 0) return "선형과 만나는 지형(Z 값이 있는 선·3D면)이 없습니다.";
                cut = TerrainSegs.PinEndsOnFaces(cut, path, len, TerrainSegs.Triangles(tr, terr), s.ExcludeZero, s.ExcludeNegative);
                var g = s.Clean(SectionMath.FillEnds(cut, 0, len, s.Ends));
                ground = g.Select(p => (start + p.d, p.z)).ToList();

                marks = new List<double>();
                if (s.Marks == ProfileMarks.Interval || s.Marks == ProfileMarks.Both)
                    marks.AddRange(CurveTools.IntervalStations(start, start + len, s.Interval, includeEnds: true));
                if (s.Marks == ProfileMarks.Crossings || s.Marks == ProfileMarks.Both)
                    marks.AddRange(ground.Select(p => p.sta));
                if (s.Marks == ProfileMarks.DrawnLines)
                {
                    var ids = SelectCrossLines(s.CrossLayers);
                    if (ids == null) return null;
                    foreach (var id in ids)
                    {
                        var x = (Curve)tr.GetObject(id, OpenMode.ForRead);
                        var pts = new Point3dCollection();
                        c.IntersectWith(x, Intersect.OnBothOperands, new Plane(), pts, IntPtr.Zero, IntPtr.Zero);
                        foreach (Point3d p in pts)
                        {
                            double d = c.GetDistAtPoint(c.GetClosestPointTo(p, false));
                            marks.Add(start + (rev ? len - d : d));
                        }
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            if (s.Marks == ProfileMarks.Excel)
            {
                var list = ExcelStations(s.Kind, s.Interval, s.AddFullChains, start, start + len);
                if (list == null) return null;
                marks.AddRange(list);
            }
            marks = Dedupe(marks.Where(m => m >= start - 1e-6 && m <= start + len + 1e-6), 1e-4);

            var ins = Acad.GetPoint("종단 삽입점 지정 (종단 표 왼쪽 위): ");
            if (ins == null) return null;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var datum = DrawProfile(tr, ins.Value, ground, marks, s);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                return $"종단 추출 완료: 길이 {Acad.Fmt(len, 2)}m, 지반 정점 {ground.Count}개, 세로선 {marks.Count}개 (최하단 EL {Acad.Fmt(datum, 2)})";
            }
        }

        /// <summary>종단 지반선·세로선·표·축척 막대 (ins = 표 값 칸 왼쪽 위 = 최하단 높이 위치). 최하단 EL을 돌려준다.</summary>
        internal static double DrawProfile(Transaction tr, Point3d ins, List<(double sta, double z)> ground, List<double> marks, ProfileExtractSettings s)
        {
            ProfileLayers.EnsureAll(tr);
            double start = ground[0].sta;
            var f = new ProfileFrame(s.HScale, s.VScale) { OriginX = ins.X, OriginSta = start, RefY = ins.Y };
            double bar = Math.Max(0.1, s.BarInterval);
            f.RefEl = s.FixDatum ? s.DatumEl : ProfileDraw.AutoDatum(ground.Min(p => p.z), bar);
            var gl = ground.Select(p => (p.sta, p.z)).ToList();

            Acad.AddPolyline(tr, ground.Select(p => new Point2d(f.X(p.sta), f.Y(p.z))).ToList(), ProfileLayers.Ground);
            foreach (var m in marks)
            {
                var z = SectionMath.ZAt(gl, m);
                if (z == null) continue;
                Acad.AddLine(tr, new Point3d(f.X(m), f.Y(z.Value), 0), new Point3d(f.X(m), ins.Y, 0), ProfileLayers.Grid);
            }

            double h = s.TextHeight;
            double rh(int chars) => s.RowHeight > 0 ? s.RowHeight : ProfileDraw.RowHeight(chars, h);
            var rows = new List<(string, double)> { ("지 반 고", rh(8)), ("누가 거리", rh(9)), ("측    점", rh(12)) };
            double x0 = ins.X, x1 = f.X(ground[ground.Count - 1].sta), titleW = s.TitleHeight * 7;
            var tops = ProfileDraw.Table(tr, x0 - titleW, x0, x1, ins.Y, rows, s.TitleHeight);
            foreach (var m in marks)
            {
                var z = SectionMath.ZAt(gl, m);
                double x = f.X(m);
                if (z != null) ProfileDraw.RowText(tr, x, tops[0], Acad.Fmt(z.Value, s.Decimals), h);
                ProfileDraw.RowText(tr, x, tops[1], Acad.Fmt(m, 2), h);
                ProfileDraw.RowText(tr, x, tops[2], s.Sta(m), h);
            }
            if (s.ScaleBar)
            {
                double topEl = Math.Ceiling(ground.Max(p => p.z) / bar) * bar + bar;
                ProfileDraw.ScaleBar(tr, f, x0 - titleW - h, f.RefEl, topEl, bar, s.BarWidth * 1000.0 / s.HScale, h);
            }
            return f.RefEl;
        }

        internal static ObjectId[] SelectCrossLines(string layers)
        {
            var tv = new List<TypedValue> { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE,ARC") };
            if (!string.IsNullOrWhiteSpace(layers)) tv.Add(new TypedValue((int)DxfCode.LayerName, string.Join(",", layers.Split(',').Select(l => l.Trim()))));
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n횡단선들 선택: " }, new SelectionFilter(tv.ToArray()));
            return r.Status == PromptStatus.OK ? r.Value.GetObjectIds() : null;
        }

        /// <summary>엑셀 측점 목록 (누가거리 숫자 또는 측점 형식). 정체인 자동 삽입이면 간격마다 측점을 더한다.</summary>
        internal static List<double> ExcelStations(StationKind kind, double interval, bool addFull, double from, double to)
        {
            var app = ExcelLink.GetExcel(false);
            if (app == null) return null;
            var range = ExcelLink.PickRange(app, "측점 목록 범위를 선택하세요 (한 열).", true);
            if (range == null) return null;
            object[,] v = ExcelLink.Values(range);
            var list = new List<double>();
            for (int i = 0; i < v.GetLength(0); i++)
            {
                var d = Station.FromCell(v[i, 0], kind, interval);
                if (d.HasValue) list.Add(d.Value);
            }
            if (addFull) list.AddRange(CurveTools.IntervalStations(from, to, interval, includeEnds: false));
            Acad.Write($"\n엑셀 측점 {list.Count}개");
            return list;
        }

        /// <summary>종단 지반선을 골라 측점·누가거리·지반고를 엑셀로</summary>
        private static string GroundToExcel(ProfileExtractSettings s)
        {
            var id = Acad.PickCurve("종단 지반선 선택: ");
            if (id.IsNull) return null;
            var rows = new List<object[]>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
                var f = new ProfileFrame(s.HScale, s.VScale) { OriginX = CurveTools.MinX(c), OriginSta = s.Start() };
                if (!f.AskElReference()) return null;
                foreach (var p in CurveTools.Vertices(c, tr).OrderBy(p => p.X))
                {
                    double sta = f.Sta(p.X);
                    rows.Add(new object[] { s.Sta(sta), Math.Round(sta, 3), Math.Round(f.El(p.Y), s.Decimals) });
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            return Tables.ToExcel(new[] { "측점", "누가거리", "지반고" }, rows) ? $"지반고 {rows.Count}개 내보냄" : null;
        }

        /// <summary>정렬하고 tol 안의 값은 하나만</summary>
        internal static List<double> Dedupe(IEnumerable<double> values, double tol)
        {
            var r = new List<double>();
            foreach (var v in values.OrderBy(v => v))
                if (r.Count == 0 || v - r[r.Count - 1] > tol) r.Add(v);
            return r;
        }
    }
}

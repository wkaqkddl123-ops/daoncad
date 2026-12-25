using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.Civil.Section;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.StationGridCommands))]

namespace DaonCad.Civil.Survey
{
    /// <summary>
    /// STAGRD 측점 그리드.
    /// 기준선(중심선)을 따라 일정 간격으로 측점을 배치하고, 좌·우 폭만큼 횡방향 격자를 그려
    /// 측점·좌표를 표기한다. 동시에 각 그리드 점의 측점 데이터(순번·측점·오프셋·X·Y·Z)를
    /// 도면 표 또는 엑셀로 내보내 측량 데이터를 검토·활용할 수 있게 한다.
    /// </summary>
    public sealed class StationGridCommands
    {
        private const string Code = "STAGRD";

        [CommandMethod("DAONCAD", "STAGRD", CommandFlags.Modal)]
        public void DrawGrid()
        {
            var s = SettingsStore.Load<StationGridSettings>(Code);
            var key = SettingsDialog.Show(Code, "측점 그리드",
                "기준선을 따라 측점 격자를 그리고, 그리드 점의 측점 데이터(순번·측점·오프셋·X·Y·Z)를 표·엑셀로 만듭니다.",
                s, new[] { new DialogAction("go", "실행") });
            if (key == null) return;

            var o = new PromptEntityOptions("\n기준선(중심선 폴리선·선·호) 선택: ");
            o.SetRejectMessage("\n선(폴리선·선·호)을 선택하세요.");
            o.AddAllowedClass(typeof(Curve), false);
            var er = Acad.Ed.GetEntity(o);
            if (er.Status != PromptStatus.OK) return;

            double startSta = Station.Parse(s.StartStation, s.Kind, s.NoInterval) ?? 0;
            var iv0 = s.StationInterval > 0 ? s.StationInterval : 20;
            if (s.CrossInterval <= 0) s.CrossInterval = 10;

            var offsets = !string.IsNullOrWhiteSpace(s.CustomOffsets) ? StationLayout.ParseOffsets(s.CustomOffsets)
                : StationLayout.GridOffsets(s.LeftWidth, s.RightWidth, s.CrossInterval);
            if (offsets.Count == 0) offsets.Add(0);
            double minOff = offsets.Min(), maxOff = offsets.Max();

            var rows = new List<object[]>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var line = tr.GetObject(er.ObjectId, OpenMode.ForRead) as Curve;
                if (line == null) { tr.Abort(); return; }
                double end = line.GetDistanceAtParameter(line.EndParam);

                bool reverse = false;
                if (s.PickedEndIsStart)
                    reverse = line.GetDistAtPoint(line.GetClosestPointTo(er.PickedPoint, false)) > end / 2;
                double d0 = 0;
                if (s.PickStartPoint)
                {
                    var start = Acad.GetPoint("\n측점 시작 지점 지정: ");
                    if (start == null) { tr.Abort(); return; }
                    double dp = line.GetDistAtPoint(line.GetClosestPointTo(start.Value, false));
                    d0 = reverse ? end - dp : dp;
                }

                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.MajorLayer, 3);
                Acad.EnsureLayer(tr, s.MinorLayer, 8);
                if (s.DrawNodes || s.WriteStationText || s.WriteCoord || s.WriteOffsetName) Acad.EnsureLayer(tr, s.TextLayer, 4);
                if (s.DrawNodes) Acad.EnsureVisiblePoints();

                // 측점(스테이션) 수집
                var stations = new List<(double sta, double along, Point3d pt, Vector3d perp, Vector3d tan)>();
                foreach (var d in StationLayout.Distances(end, d0, iv0, 0, s.IncludeEnd, startSta, s.SnapToInterval))
                {
                    double cd = reverse ? end - d : d;
                    var pt = line.GetPointAtDist(cd);
                    var tan = line.GetFirstDerivative(line.GetParameterAtDistance(cd));
                    if (reverse) tan = -tan;
                    tan = tan.Length < 1e-12 ? Vector3d.XAxis : new Vector3d(tan.X, tan.Y, 0).GetNormal();
                    var perp = new Vector3d(tan.Y, -tan.X, 0);     // 진행 방향 오른쪽 = +
                    stations.Add((startSta + (d - d0), d - d0, pt, perp, tan));
                }
                if (stations.Count == 0) { Acad.Write("\n그리드를 만들 측점이 없습니다."); tr.Abort(); return; }

                int nodes = stations.Count * offsets.Count;
                bool makeTable = s.MakeTable;
                if (nodes > 3000 && makeTable)
                { Acad.Write($"\n그리드 점이 {nodes:N0}개라 도면 표는 생략합니다 (엑셀 저장은 가능)."); makeTable = false; }

                Point3d N((double sta, double along, Point3d pt, Vector3d perp, Vector3d tan) st, double off) =>
                    new Point3d(st.pt.X + st.perp.X * off, st.pt.Y + st.perp.Y * off, st.pt.Z);

                // ── 그리드 작도 ──
                int crossLines = 0, longLines = 0;
                foreach (var st in stations)
                {
                    DrawLine(tr, space, N(st, minOff), N(st, maxOff), s.MajorLayer, 3);
                    crossLines++;
                }
                foreach (var off in offsets)
                {
                    var pts = stations.Select(st => N(st, off)).ToList();
                    if (pts.Count >= 2) { DrawPolyline(tr, space, pts, s.MinorLayer, Math.Abs(off) < 1e-9 ? 1 : 8); longLines++; }
                }

                // ── 노드 점·표기 ──
                int marked = 0, coordTxt = 0, staTxt = 0;
                double th = s.TextHeight > 0 ? s.TextHeight : 1.5;
                foreach (var st in stations)
                {
                    string staText = Station.Format(st.sta, s.Kind, s.NoInterval, s.StaDecimals);
                    double ang = Math.Atan2(st.perp.Y, st.perp.X);
                    bool flip = ang > Math.PI / 2 || ang <= -Math.PI / 2;
                    if (s.WriteStationText)
                    {
                        Acad.AddText(tr, N(st, maxOff + th * 0.8), th, (s.Prefix ?? "") + staText, s.TextLayer, flip ? ang + Math.PI : ang,
                            flip ? TextHorizontalMode.TextRight : TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                        staTxt++;
                    }
                    double along = Math.Atan2(st.tan.Y, st.tan.X);
                    if (along > Math.PI / 2 || along <= -Math.PI / 2) along += Math.PI;
                    foreach (var off in offsets)
                    {
                        var np = N(st, off);
                        if (s.DrawNodes)
                        {
                            var db = new DBPoint(np) { Layer = s.TextLayer };
                            space.AppendEntity(db); global::DaonCad.Core.AnnotationFont.Register(tr, db, true);
                            marked++;
                        }
                        string lbl = StationLayout.OffsetName(off);
                        if (s.WriteCoord || s.WriteOffsetName)
                        {
                            string txt = (s.WriteOffsetName ? lbl : "") + (s.WriteOffsetName && s.WriteCoord ? " " : "")
                                + (s.WriteCoord ? StationLayout.CoordText(np.X, np.Y, s.CivilCoord, s.CoordDecimals, " ") : "");
                            Acad.AddText(tr, new Point3d(np.X + st.tan.X * th * 0.3, np.Y + st.tan.Y * th * 0.3, np.Z), th * 0.7, txt,
                                s.TextLayer, along, TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);
                            coordTxt++;
                        }
                        double cx = s.CivilCoord ? np.Y : np.X, cy = s.CivilCoord ? np.X : np.Y;
                        var row = new List<object> { rows.Count + 1, staText, Math.Round(st.along, 3), lbl,
                            Math.Round(cx, Math.Max(0, s.CoordDecimals)), Math.Round(cy, Math.Max(0, s.CoordDecimals)) };
                        if (s.IncludeZ) row.Add(Math.Round(np.Z, 3));
                        rows.Add(row.ToArray());
                    }
                }

                // ── 측점 데이터 표 ──
                if (makeTable && rows.Count > 0)
                {
                    var at = s.PickTablePosition ? Acad.GetPoint("\n데이터 표 위치(왼쪽 위) 지정 <기준선 아래>: ") : null;
                    var pos = at ?? new Point3d(stations[0].pt.X, stations[0].pt.Y - Math.Abs(minOff) - 15, 0);
                    Tables.Draw(tr, pos, Header(s), rows, Math.Max(0.5, th), s.TableLayer, Math.Max(0, s.CoordDecimals));
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);

                var sb = new StringBuilder();
                sb.Append($"\n측점 그리드: 측점 {stations.Count}개, 오프셋 {offsets.Count}개, 그리드 점 {nodes:N0}개{(reverse ? " (선 반대 방향)" : "")}.");
                sb.Append($"\n  주선(횡방향) {crossLines}개, 보조선(종방향) {longLines}개, 점 표기 {marked}개, 측점 문자 {staTxt}개, 점 문자 {coordTxt}개");
                if (makeTable) sb.Append($", 데이터 표 {nodes:N0}행");
                Acad.Write(sb.ToString());
            }

            if (s.ExportFile && rows.Count > 0)
            {
                var path = Tables.PickSaveFile("측점 그리드 데이터 저장", "엑셀 파일 (*.xlsx)|*.xlsx|CSV 파일 (*.csv)|*.csv", "측점그리드.xlsx");
                if (string.IsNullOrEmpty(path)) return;
                var header = Header(s);
                if (path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                {
                    var sb = new StringBuilder(string.Join(",", header) + "\r\n");
                    foreach (var row in rows) sb.Append(string.Join(",", row.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture)))).Append("\r\n");
                    File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
                }
                else Tables.ToXlsx(path, header, rows, "측점 그리드 데이터");
                Acad.Write("\n저장: " + path);
            }
        }

        private static string[] Header(StationGridSettings s) => s.IncludeZ
            ? new[] { "순번", "측점", "누가거리(m)", "오프셋", "X", "Y", "Z(m)" }
            : new[] { "순번", "측점", "누가거리(m)", "오프셋", "X", "Y" };

        private static void DrawLine(Transaction tr, BlockTableRecord space, Point3d a, Point3d b, string layer, int color)
        {
            var ln = new Line(a, b) { Layer = layer };
            if (color >= 0 && color < 256) ln.Color = Color.FromColorIndex(ColorMethod.ByAci, (short)color);
            space.AppendEntity(ln); global::DaonCad.Core.AnnotationFont.Register(tr, ln, true);
        }

        private static void DrawPolyline(Transaction tr, BlockTableRecord space, IReadOnlyList<Point3d> pts, string layer, int color)
        {
            var pl = new Polyline();
            for (int i = 0; i < pts.Count; i++) pl.AddVertexAt(i, new Point2d(pts[i].X, pts[i].Y), 0, 0, 0);
            pl.Layer = layer;
            if (color >= 0 && color < 256) pl.Color = Color.FromColorIndex(ColorMethod.ByAci, (short)color);
            space.AppendEntity(pl); global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
        }
    }

    public sealed class StationGridSettings
    {
        [Setting("측점 형식", "측점", Column = 1, Radio = true)]
        public StationKind Kind { get; set; } = StationKind.Sta;

        [Setting("NO 측점 간격 (m)", "측점", Column = 1, EnableIf = "Kind=No")]
        public double NoInterval { get; set; } = 20;

        [Setting("시작 측점 (0+000 또는 거리)", "측점", Column = 1)]
        public string StartStation { get; set; } = "0+000";

        [Setting("측점 간격 (m)", "측점", Column = 1)]
        public double StationInterval { get; set; } = 20;

        [Setting("간격 배수 측점에 맞춤", "측점", Column = 1, Tip = "시작 0+013 → 0+020, 0+040 …")]
        public bool SnapToInterval { get; set; } = true;

        [Setting("종점도 측점으로 추가", "측점", Column = 1)]
        public bool IncludeEnd { get; set; } = true;

        [Setting("선택한 쪽이 시점", "측점", Column = 1, Tip = "선 방향과 관계없이 선택할 때 집은 쪽 끝이 시점")]
        public bool PickedEndIsStart { get; set; } = true;

        [Setting("시작 지점 직접 지정", "측점", Column = 1)]
        public bool PickStartPoint { get; set; }

        [Setting("좌측 폭 (m)", "그리드", Column = 1)]
        public double LeftWidth { get; set; } = 30;

        [Setting("우측 폭 (m)", "그리드", Column = 1)]
        public double RightWidth { get; set; } = 30;

        [Setting("횡방향 간격 (m)", "그리드", Column = 1)]
        public double CrossInterval { get; set; } = 10;

        [Setting("오프셋 직접 지정 (쉼표, 비우면 폭·간격)", "그리드", Column = 1, Tip = "예: -12,-6,-3.5,0,3.5,6,12 또는 L6,C,R6. 입력하면 좌·우 폭·간격 대신 사용")]
        public string CustomOffsets { get; set; } = "";

        [Setting("문자 높이", "표기", Column = 2, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.5;

        [Setting("측점 문자 표기", "표기", Column = 2)]
        public bool WriteStationText { get; set; } = true;

        [Setting("측점 머리말", "표기", Column = 2, Options = ",STA. ,NO. ")]
        public string Prefix { get; set; } = "";

        [Setting("측점 소수 자리", "표기", Column = 2)]
        public int StaDecimals { get; set; } = 3;

        [Setting("점 이름(L10·C·R10) 표기", "표기", Column = 2)]
        public bool WriteOffsetName { get; set; }

        [Setting("좌표 문자 표기", "표기", Column = 2)]
        public bool WriteCoord { get; set; }

        [Setting("토목 좌표 (X=북, Y=동)", "표기", Column = 2, Tip = "끄면 CAD 좌표 그대로. 표·엑셀에도 적용")]
        public bool CivilCoord { get; set; } = true;

        [Setting("좌표 소수 자리", "표기", Column = 2)]
        public int CoordDecimals { get; set; } = 3;

        [Setting("그리드 점 표시", "표기", Column = 2)]
        public bool DrawNodes { get; set; } = true;

        [Setting("측점 데이터 표 생성", "데이터 표", Column = 1)]
        public bool MakeTable { get; set; } = true;

        [Setting("표 위치 직접 지정", "데이터 표", Column = 1, EnableIf = "MakeTable")]
        public bool PickTablePosition { get; set; } = true;

        [Setting("데이터 표 열: Z 포함", "데이터 표", Column = 1)]
        public bool IncludeZ { get; set; } = true;

        [Setting("엑셀(xlsx)·CSV 저장", "데이터 표", Column = 1)]
        public bool ExportFile { get; set; }

        [Setting("주그리드 레이어", "레이어", Pick = PickKind.Layer)]
        public string MajorLayer { get; set; } = "DC-측점-그리드주";

        [Setting("보조그리드 레이어", "레이어", Pick = PickKind.Layer)]
        public string MinorLayer { get; set; } = "DC-측점-그리드부";

        [Setting("표기 레이어", "레이어", Pick = PickKind.Layer)]
        public string TextLayer { get; set; } = "DC-측점";

        [Setting("데이터 표 레이어", "레이어", Pick = PickKind.Layer)]
        public string TableLayer { get; set; } = "DC-측점-표";
    }
}

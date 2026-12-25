using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.Civil.Section;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.CrossStationCommands))]

namespace DaonCad.Civil.Survey
{
    public enum XsstMark
    {
        [Label("점")] Point,
        [Label("원")] Circle,
        [Label("십자")] Cross,
        [Label("없음")] None,
    }

    public sealed class CrossStationSettings
    {
        [Setting("측점 형식", "측점", Order = -30, Radio = true)]
        public StationKind Kind { get; set; } = StationKind.Sta;

        [Setting("NO 측점 간격 (m)", "측점", Order = -30, EnableIf = "Kind=No")]
        public double NoInterval { get; set; } = 20;

        [Setting("시작 측점 (0+000 또는 거리)", "측점", Order = -29, Tip = "첫 측점의 체인 값. Broken Chain·분리 차선이면 그 값을 넣는다")]
        public string StartStation { get; set; } = "0+000";

        [Setting("측점 간격 (m)", "측점", Order = -29)]
        public double Interval { get; set; } = 20;

        [Setting("측점 개수 (0 = 끝까지)", "측점", Order = -28)]
        public int Count { get; set; }

        [Setting("간격 배수 측점에 맞춤", "측점", Order = -28, Tip = "시작 측점이 0+013이면 다음은 0+020, 0+040 … (끄면 0+033, 0+053 …)")]
        public bool SnapToInterval { get; set; } = true;

        [Setting("종점도 측점으로 추가", "측점", Order = -28)]
        public bool IncludeEnd { get; set; } = true;

        [Setting("선택한 쪽이 시점", "측점", Order = -27, Tip = "선을 그린 방향과 관계없이 선택할 때 집은 쪽 끝을 시점으로 한다")]
        public bool PickedEndIsStart { get; set; } = true;

        [Setting("시작 지점 직접 지정 (기준선 중간부터)", "측점", Order = -27)]
        public bool PickStartPoint { get; set; }

        [Setting("횡단 측설 오프셋 (m, 쉼표)", "측설점", Order = -20, Options = "0,5,10,-10;-5;0;5;10,L3.5;C;R3.5",
            Tip = "측점마다 좌(-)·우(+) 이 거리의 측설점 좌표를 구함. '10'만 넣으면 ±10. L5·R5·C 표기도 됨")]
        public string Offsets { get; set; } = "0";

        [Setting("횡단선 그리기", "측설점", Order = -19, Tip = "측설점 좌우 끝까지(오프셋 0뿐이면 아래 길이) 횡단 방향 선")]
        public bool DrawCrossLine { get; set; } = true;

        [Setting("횡단선 반길이 (오프셋 없을 때)", "측설점", Order = -19, EnableIf = "DrawCrossLine")]
        public double CrossHalf { get; set; } = 5;

        [Setting("점 표시", "측설점", Order = -18)]
        public XsstMark Mark { get; set; } = XsstMark.Point;

        [Setting("측점 문자", "표기", Order = -10)]
        public bool WriteStation { get; set; } = true;

        [Setting("측점 문자 머리말", "표기", Order = -10, EnableIf = "WriteStation", Options = ",STA. ,NO. ")]
        public string Prefix { get; set; } = "";

        [Setting("측점 소수 자리", "표기", Order = -10)]
        public int StaDecimals { get; set; } = 3;

        [Setting("좌표 문자", "표기", Order = -9)]
        public bool WriteCoord { get; set; } = true;

        [Setting("토목 좌표 (X=북, Y=동)", "표기", Order = -9, Tip = "끄면 CAD 좌표(수학 좌표) 그대로. 성과표에도 적용")]
        public bool CivilCoord { get; set; } = true;

        [Setting("좌표 소수 자리", "표기", Order = -9)]
        public int CoordDecimals { get; set; } = 3;

        [Setting("문자 높이", "표기", Order = -8, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.5;

        [Setting("레이어", "표기", Order = -8, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-측점";

        [Setting("측설 성과표 도면에 그리기", "성과표", Order = 0)]
        public bool DrawTable { get; set; }

        [Setting("측설 성과표 파일 저장 (xlsx·csv)", "성과표", Order = 0, Tip = "측점·누가거리·오프셋·X·Y·Z")]
        public bool ExportXlsx { get; set; }
    }

    /// <summary>
    /// 도로 횡단 측량·측설 (DS008).
    /// 기준선(중심선)을 따라 측점을 배치하고, 측점마다 좌·우 오프셋 측설점의 좌표를 구해 표기·성과표로 낸다.
    /// </summary>
    public sealed class CrossStationCommands
    {
        private const string Code = "DS008";
        private static readonly string[] Header = { "측점", "누가거리(m)", "오프셋", "X", "Y", "Z" };

        [CommandMethod("DAONCAD", "DS008", CommandFlags.Modal)]
        public void Run()
        {
            var s = SettingsStore.Load<CrossStationSettings>(Code);
            if (SettingsDialog.Show(Code, "도로 횡단 측량·측설",
                "기준선을 따라 측점을 배치하고, 측점마다 좌·우 오프셋 측설점 좌표를 표기하며 측설 성과표(도면 표·엑셀)를 만듭니다.", s,
                new[] { new DialogAction("go", "실행") }) == null) return;

            double iv = s.Interval > 0 ? s.Interval : 20;
            double startSta = Station.Parse(s.StartStation, s.Kind, s.NoInterval) ?? 0;
            var offsets = StationLayout.ParseOffsets(s.Offsets);
            if (offsets.Count == 0) offsets.Add(0);

            var o = new PromptEntityOptions("\n기준선(중심선 폴리선·선·호) 선택: ");
            o.SetRejectMessage("\n선(폴리선·선·호)을 선택하세요.");
            o.AddAllowedClass(typeof(Curve), false);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status != PromptStatus.OK) return;

            var rows = new List<object[]>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var line = tr.GetObject(r.ObjectId, OpenMode.ForRead) as Curve;
                if (line == null) { tr.Abort(); return; }
                double total = line.GetDistanceAtParameter(line.EndParam);

                bool reverse = false;
                if (s.PickedEndIsStart)
                {
                    var pk = line.GetClosestPointTo(r.PickedPoint, false);
                    reverse = line.GetDistAtPoint(pk) > total / 2;
                }
                double d0 = 0;
                if (s.PickStartPoint)
                {
                    var sp = Acad.GetPoint("\n측점 시작 지점 지정: ");
                    if (sp == null) { tr.Abort(); return; }
                    double dp = line.GetDistAtPoint(line.GetClosestPointTo(sp.Value, false));
                    d0 = reverse ? total - dp : dp;
                }

                var dists = StationLayout.Distances(total, d0, iv, s.Count, s.IncludeEnd, startSta, s.SnapToInterval);
                if (dists.Count == 0) { Acad.Write("\n배치할 측점이 없습니다."); tr.Abort(); return; }

                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 3);
                if (s.Mark == XsstMark.Point) Acad.EnsureVisiblePoints();
                double th = s.TextHeight > 0 ? s.TextHeight : 1.5;
                double minOff = offsets.Min(), maxOff = offsets.Max();
                if (maxOff - minOff < 1e-9) { minOff = -Math.Abs(s.CrossHalf); maxOff = Math.Abs(s.CrossHalf); }

                foreach (var d in dists)
                {
                    double cd = reverse ? total - d : d;
                    var pt = line.GetPointAtDist(cd);
                    var tan = line.GetFirstDerivative(line.GetParameterAtDistance(cd));
                    if (reverse) tan = -tan;
                    var t2 = new Vector2d(tan.X, tan.Y);
                    t2 = t2.Length < 1e-12 ? new Vector2d(1, 0) : t2.GetNormal();
                    var right = new Vector2d(t2.Y, -t2.X);   // 진행 방향 오른쪽
                    double sta = startSta + (d - d0);
                    string staPlain = Station.Format(sta, s.Kind, s.NoInterval, s.StaDecimals);

                    Point3d P(double off) => new Point3d(pt.X + right.X * off, pt.Y + right.Y * off, pt.Z);
                    if (s.DrawCrossLine) Acad.AddLine(tr, P(minOff), P(maxOff), s.Layer);

                    if (s.WriteStation)
                    {
                        // 횡단선 끝 바깥, 횡단 방향으로 (거꾸로 안 읽히게)
                        double ang = Math.Atan2(right.Y, right.X);
                        bool flip = ang > Math.PI / 2 || ang <= -Math.PI / 2;
                        Acad.AddText(tr, P(maxOff + th * 0.8), th, (s.Prefix ?? "") + staPlain, s.Layer, flip ? ang + Math.PI : ang,
                            flip ? TextHorizontalMode.TextRight : TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                    }

                    double along = Math.Atan2(t2.Y, t2.X);
                    if (along > Math.PI / 2 || along <= -Math.PI / 2) along += Math.PI;
                    foreach (var off in offsets)
                    {
                        var p = P(off);
                        switch (s.Mark)
                        {
                            case XsstMark.Point: Acad.Add(tr, new DBPoint(p), s.Layer); break;
                            case XsstMark.Circle: Acad.Add(tr, new Circle(p, Vector3d.ZAxis, th * 0.3), s.Layer); break;
                            case XsstMark.Cross:
                                Acad.AddLine(tr, new Point3d(p.X - th * 0.4, p.Y, p.Z), new Point3d(p.X + th * 0.4, p.Y, p.Z), s.Layer);
                                Acad.AddLine(tr, new Point3d(p.X, p.Y - th * 0.4, p.Z), new Point3d(p.X, p.Y + th * 0.4, p.Z), s.Layer);
                                break;
                        }
                        if (s.WriteCoord)
                        {
                            string txt = (offsets.Count > 1 ? StationLayout.OffsetName(off) + " " : "") + StationLayout.CoordText(p.X, p.Y, s.CivilCoord, s.CoordDecimals);
                            Acad.AddText(tr, new Point3d(p.X + t2.X * th * 0.4, p.Y + t2.Y * th * 0.4, p.Z), th * 0.7, txt, s.Layer, along,
                                TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);
                        }
                        double cx = s.CivilCoord ? p.Y : p.X, cy = s.CivilCoord ? p.X : p.Y;
                        rows.Add(new object[] { staPlain, Math.Round(d - d0, 3), StationLayout.OffsetName(off),
                            Math.Round(cx, Math.Max(0, s.CoordDecimals)), Math.Round(cy, Math.Max(0, s.CoordDecimals)), Math.Round(p.Z, 3) });
                    }
                }

                if (s.DrawTable && rows.Count > 0)
                {
                    var at = Acad.GetPoint("\n측설 성과표 위치(왼쪽 위) 지정 <건너뜀>: ");
                    if (at != null) Tables.Draw(tr, at.Value, Header, rows, th, s.Layer, Math.Max(0, s.CoordDecimals));
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n횡단 측점 {dists.Count}개 × 측설점 {offsets.Count}개 = {rows.Count}점 표기 (시작 {Station.Format(startSta, s.Kind, s.NoInterval, s.StaDecimals)}, 간격 {iv:0.###}m{(reverse ? ", 선 반대 방향" : "")}).");
            }

            if (s.ExportXlsx && rows.Count > 0)
            {
                var path = Tables.PickSaveFile("측설 성과표 저장", "엑셀 파일 (*.xlsx)|*.xlsx|CSV 파일 (*.csv)|*.csv", "횡단측설성과표.xlsx");
                if (string.IsNullOrEmpty(path)) return;
                if (path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                {
                    var sb = new StringBuilder(string.Join(",", Header) + "\r\n");
                    foreach (var row in rows) sb.Append(string.Join(",", row.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture)))).Append("\r\n");
                    File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
                }
                else Tables.ToXlsx(path, Header, rows, "횡단 측설 성과표");
                Acad.Write("\n성과표 저장: " + path);
            }
        }
    }
}

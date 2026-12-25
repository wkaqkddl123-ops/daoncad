using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Structure.ReinfGridCommands))]

namespace DaonCad.Civil.Structure
{
    public class ReinfLayer
    {
        public int Index;
        public double Elev2D;      // 지반면 기준 높이 (m)
        public double LengthM;     // 보강재 연장 (m, 뒤채움 방향)
    }

    /// <summary>내적 안정 검토가 붙은 보강재 층</summary>
    public sealed class ReinfLayerCheck : ReinfLayer
    {
        public double DepthZ;      // 상단에서 깊이 (m)
        public double SpacingSv;   // 분담 수직간격 (m)
        public double SigmaV;      // 연직응력 γz+q (kN/㎡)
        public double Tmax;        // 최대 인장력 (kN/m)
        public double La;          // 주동영역 길이 (m)
        public double Le;          // 필요 정착(저항)길이 (m)
        public double Lreq;        // 필요 길이 La+Le (m)
        public double Tal;         // 적용 보강재 장기설계강도 (kN/m)
        public double FsRupture;   // 파단 안전율 Tal/Tmax
        public double FsPullout;   // 인발 안전율 (적용 길이 기준)
        public bool Ok;
    }

    public sealed class ReinfGridInput
    {
        public double H = 4.0;               // 보강토옹벽 높이 (m)
        public double CourseH = 0.2;         // 블록 1단 높이 (m)
        public int SpacingCourses = 3;       // 보강재 수직간격 (단 수)
        public int FirstCourse = 1;          // 첫 보강재 위치 (아래에서 몇 단)
        public double Gamma = 19.0;          // 보강토체 단위중량
        public double PhiDeg = 30.0;         // 보강토체 내부마찰각
        public double SurchargeQ = 10.0;     // 상재하중 (kN/㎡) — 인장력에는 넣고 인발 저항에는 뺀다
        public double Ci = 0.8;              // 상호작용계수 (F* = Ci·tanφ)
        public double Alpha = 0.8;           // 크기효과 보정계수 (지오그리드 0.8)
        public double FsPulloutMin = 1.5;
        public double FsRuptureMin = 1.0;    // Tal 이 감소계수 적용된 장기설계강도일 때 1.0
        public double[] Grades = { 40, 60, 80, 100 };  // 보강재 등급 Tal (kN/m)
        public double MinLengthRatio = 0.7;  // 최소 길이 비율 (×H)
        public double MinLength = 2.5;       // 최소 길이 (m)
        public double MinLe = 1.0;           // 최소 정착길이 (m)
        public double LengthRound = 0.1;     // 길이 올림 단위 (m)
        public bool Uniform = true;          // 전 층 같은 길이
    }

    /// <summary>
    /// 보강토옹벽 보강재(그리드) 배치·내적 안정 간이 설계.
    /// Design: 코스마다 배치·길이 선형 보간 (이전 방식). Check: Rankine 파괴면 + 분담간격 인장력 + 인발·파단 검토.
    /// 간이 검토용이며 실시설계는 보강토옹벽 설계기준 확인 필요.
    /// </summary>
    public static class ReinfGridDesign
    {
        public static List<ReinfLayer> Design(double H, double course, double wallLen, double baseFactor, double topFactor)
        {
            var list = new List<ReinfLayer>();
            if (H <= 0 || course <= 0 || course >= H) return list;
            int idx = 1;
            for (double y = course; y <= H + 1e-9; y += course, idx++)
            {
                double t = (y - course) / (H - course);   // 0..1 (하단..상단)
                double f = baseFactor + (topFactor - baseFactor) * t;
                list.Add(new ReinfLayer { Index = idx, Elev2D = y, LengthM = wallLen > 0 ? wallLen * f : f });
            }
            return list;
        }

        public static List<object[]> ReportRows(IList<ReinfLayer> layers)
        {
            var rows = new List<object[]>();
            foreach (var l in layers) rows.Add(new object[] { l.Index, Math.Round(l.Elev2D, 2), Math.Round(l.LengthM, 2) });
            return rows;
        }

        /// <summary>"40, 60, 80" → 오름차순 등급 배열</summary>
        public static double[] ParseGrades(string s)
        {
            var list = new List<double>();
            foreach (var p in (s ?? "").Split(new[] { ',', ';', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries))
                if (double.TryParse(p.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0) list.Add(v);
            list.Sort();
            return list.Count > 0 ? list.ToArray() : new[] { 40.0, 60.0, 80.0, 100.0 };
        }

        /// <summary>보강재 높이 목록: 첫 단부터 수직간격(단 수)마다, 상단(H) 미만까지</summary>
        public static List<double> LayerElevations(double H, double course, int spacingCourses, int firstCourse)
        {
            var ys = new List<double>();
            if (H <= 0 || course <= 0) return ys;
            int n = Math.Max(1, spacingCourses), c = Math.Max(1, firstCourse);
            for (double y = course * c; y < H - 1e-9; y += course * n) ys.Add(Math.Round(y, 6));
            return ys;
        }

        /// <summary>내적 안정 검토 (Rankine 파괴면, 분담간격 인장력, 인발·파단). 길이는 Uniform 이면 최대값으로 통일.</summary>
        public static List<ReinfLayerCheck> Check(ReinfGridInput i)
        {
            var ys = LayerElevations(i.H, i.CourseH, i.SpacingCourses, i.FirstCourse);
            var res = new List<ReinfLayerCheck>();
            if (ys.Count == 0) return res;
            double phi = i.PhiDeg * Math.PI / 180.0;
            double ka = Math.Pow(Math.Tan(Math.PI / 4 - phi / 2), 2.0);
            double tan45 = Math.Tan(Math.PI / 4 - phi / 2);
            double fStar = Math.Max(1e-6, i.Ci * Math.Tan(phi));
            var grades = (i.Grades == null || i.Grades.Length == 0 ? new[] { 40.0, 60.0, 80.0, 100.0 } : i.Grades.OrderBy(g => g).ToArray());
            for (int k = 0; k < ys.Count; k++)
            {
                double y = ys[k];
                double below = k == 0 ? 0 : ys[k - 1], above = k == ys.Count - 1 ? i.H : ys[k + 1];
                double sv = (above - below) / 2.0 + (k == 0 ? (y - 0) / 2.0 : 0) + (k == ys.Count - 1 ? (i.H - y) / 2.0 : 0);
                double z = i.H - y;
                double sigV = i.Gamma * z + i.SurchargeQ;
                double tmax = ka * sigV * sv;
                double la = y * tan45;
                double sigVr = Math.Max(i.Gamma * z, 1e-6);                                  // 인발 저항: 활하중 제외
                double le = Math.Max(i.MinLe, i.FsPulloutMin * tmax / (2.0 * fStar * i.Alpha * sigVr));
                var r = new ReinfLayerCheck { Index = k + 1, Elev2D = y, DepthZ = z, SpacingSv = sv, SigmaV = sigV, Tmax = tmax, La = la, Le = le, Lreq = la + le };
                r.Tal = grades.FirstOrDefault(g => g >= i.FsRuptureMin * tmax);
                if (r.Tal <= 0) r.Tal = grades[grades.Length - 1];
                r.FsRupture = tmax > 1e-9 ? r.Tal / tmax : double.MaxValue;
                res.Add(r);
            }
            double minL = Math.Max(i.MinLength, i.MinLengthRatio * i.H);
            double RoundUp(double v) => i.LengthRound > 0 ? Math.Ceiling(v / i.LengthRound - 1e-9) * i.LengthRound : v;
            double uni = RoundUp(Math.Max(minL, res.Max(r => r.Lreq)));
            foreach (var r in res)
            {
                r.LengthM = i.Uniform ? uni : RoundUp(Math.Max(minL, r.Lreq));
                double sigVr = Math.Max(i.Gamma * r.DepthZ, 1e-6);
                double leAvail = Math.Max(0, r.LengthM - r.La);
                r.FsPullout = r.Tmax > 1e-9 ? 2.0 * fStar * i.Alpha * sigVr * leAvail / r.Tmax : double.MaxValue;
                r.Ok = r.FsRupture >= i.FsRuptureMin - 1e-9 && r.FsPullout >= i.FsPulloutMin - 1e-9;
            }
            return res;
        }

        public static List<object[]> CheckRows(IList<ReinfLayerCheck> layers) =>
            layers.Select(l => new object[]
            {
                l.Index, l.Elev2D.ToString("0.00"), l.SpacingSv.ToString("0.00"), l.Tmax.ToString("0.0"), l.La.ToString("0.00"), l.Le.ToString("0.00"),
                l.LengthM.ToString("0.00"), l.Tal.ToString("0"), (l.FsRupture > 99 ? "99+" : l.FsRupture.ToString("0.00")),
                (l.FsPullout > 99 ? "99+" : l.FsPullout.ToString("0.00")), l.Ok ? "O.K" : "N.G"
            }).ToList();

        public static readonly string[] CheckHeader = { "층", "높이(m)", "Sv(m)", "Tmax(kN/m)", "La(m)", "Le(m)", "L(m)", "Tal(kN/m)", "파단FS", "인발FS", "판정" };
    }

    public enum ReinfMode
    {
        [Label("내적 안정 설계 (인발·파단 검토)")] Internal,
        [Label("길이계수 보간 (간이 배치)")] Linear,
    }

    public sealed class ReinfGridSettings
    {
        [Setting("설계 방식", "배치", Radio = true, Order = 1)] public ReinfMode Mode { get; set; } = ReinfMode.Internal;
        [Setting("옹벽 높이 H (m)", "배치", Order = 2)] public double H { get; set; } = 4.0;
        [Setting("블록 1단 높이 (m)", "배치", Order = 3)] public double CourseH { get; set; } = 0.2;
        [Setting("보강재 수직간격 (단 수)", "배치", Order = 4, EnableIf = "Mode=Internal", Tip = "예: 블록 0.2m × 3단 = 0.6m 간격")] public int SpacingCourses { get; set; } = 3;
        [Setting("첫 보강재 위치 (아래에서 단)", "배치", Order = 5, EnableIf = "Mode=Internal")] public int FirstCourse { get; set; } = 1;
        [Setting("전 층 같은 길이", "배치", Order = 6, EnableIf = "Mode=Internal")] public bool Uniform { get; set; } = true;
        [Setting("최소 길이 비율 (×H)", "배치", Order = 7, EnableIf = "Mode=Internal")] public double MinLengthRatio { get; set; } = 0.7;
        [Setting("최소 길이 (m)", "배치", Order = 8, EnableIf = "Mode=Internal")] public double MinLength { get; set; } = 2.5;
        [Setting("길이 올림 단위 (m)", "배치", Order = 9, EnableIf = "Mode=Internal")] public double LengthRound { get; set; } = 0.1;

        [Setting("보강토 단위중량 (kN/m³)", "토질·보강재", Order = 10, EnableIf = "Mode=Internal")] public double Gamma { get; set; } = 19.0;
        [Setting("보강토 내부마찰각 (°)", "토질·보강재", Order = 11, EnableIf = "Mode=Internal")] public double PhiDeg { get; set; } = 30.0;
        [Setting("상재하중 q (kN/㎡)", "토질·보강재", Order = 12, EnableIf = "Mode=Internal")] public double SurchargeQ { get; set; } = 10.0;
        [Setting("상호작용계수 Ci", "토질·보강재", Order = 13, EnableIf = "Mode=Internal", Tip = "인발시험값. 없으면 지오그리드 0.8")] public double Ci { get; set; } = 0.8;
        [Setting("크기효과 보정계수 α", "토질·보강재", Order = 14, EnableIf = "Mode=Internal", Tip = "지오그리드 0.8, 띠형 0.6~1.0")] public double Alpha { get; set; } = 0.8;
        [Setting("보강재 등급 Tal (kN/m)", "토질·보강재", Order = 15, EnableIf = "Mode=Internal", Tip = "장기설계강도(감소계수 적용). 층마다 필요한 가장 낮은 등급을 고른다")] public string Grades { get; set; } = "40,60,80,100";
        [Setting("인발 안전율", "토질·보강재", Order = 16, EnableIf = "Mode=Internal")] public double FsPulloutMin { get; set; } = 1.5;
        [Setting("파단 안전율", "토질·보강재", Order = 17, EnableIf = "Mode=Internal", Tip = "Tal 이 장기설계강도이면 1.0")] public double FsRuptureMin { get; set; } = 1.0;

        [Setting("외적 안정 검토 (보강토체=중력식)", "외적 안정", Order = 20, EnableIf = "Mode=Internal")] public bool ExternalCheck { get; set; } = true;
        [Setting("배면토 단위중량 (kN/m³)", "외적 안정", Order = 21, EnableIf = "Mode=Internal,ExternalCheck")] public double RetainedGamma { get; set; } = 19.0;
        [Setting("배면토 내부마찰각 (°)", "외적 안정", Order = 22, EnableIf = "Mode=Internal,ExternalCheck")] public double RetainedPhi { get; set; } = 30.0;
        [Setting("기초지반 내부마찰각 (°)", "외적 안정", Order = 23, EnableIf = "Mode=Internal,ExternalCheck")] public double FoundPhi { get; set; } = 30.0;
        [Setting("기초지반 점착력 (kN/㎡)", "외적 안정", Order = 24, EnableIf = "Mode=Internal,ExternalCheck")] public double FoundC { get; set; } = 0.0;
        [Setting("근입 깊이 (m)", "외적 안정", Order = 25, EnableIf = "Mode=Internal,ExternalCheck")] public double EmbedDf { get; set; } = 0.5;

        [Setting("보강재 최대연장 (m)", "길이계수 보간", Order = 30, EnableIf = "Mode=Linear")] public double WallLen { get; set; } = 3.0;
        [Setting("하단 길이계수", "길이계수 보간", Order = 31, EnableIf = "Mode=Linear")] public double BaseFactor { get; set; } = 1.0;
        [Setting("상단 길이계수", "길이계수 보간", Order = 32, EnableIf = "Mode=Linear")] public double TopFactor { get; set; } = 0.7;

        [Setting("뒷채움 방향 왼쪽", "출력", Order = 40, Tip = "끄면 오른쪽으로 그린다")] public bool ToLeft { get; set; } = true;
        [Setting("파괴면·층 번호 표기", "출력", Order = 41)] public bool Annotate { get; set; } = true;
        [Setting("도면에 배치표 작성", "출력", Order = 42)] public bool DrawTable { get; set; } = true;
        [Setting("도면 축척 (1m = 도면단위)", "출력", Order = 43, Options = "1,1000")] public double UnitScale { get; set; } = 1.0;
        [Setting("문자 크기", "출력", Order = 44, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 0.15;
        [Setting("레이어", "출력", Order = 45, Pick = PickKind.Layer)] public string Layer { get; set; } = "DC-보강토-그리드";
        [Setting("엑셀(.xlsx) 저장", "출력", Order = 46)] public bool SaveXlsx { get; set; }
    }

    /// <summary>
    /// REINFGRID: 보강토옹벽 보강재 배치 — 내적 안정(인발·파단) 설계 + 외적 안정(중력식) 검토, 단면 배치도·배치표·xlsx.
    /// </summary>
    public sealed class ReinfGridCommands
    {
        private const string Code = "REINFGRID";

        [CommandMethod("DAONCAD", "REINFGRID", CommandFlags.Modal)]
        public void Run()
        {
            var s = SettingsStore.Load<ReinfGridSettings>(Code);
            if (SettingsDialog.Show(Code, "보강토옹벽 보강재 배치", "보강재 수직간격·길이·등급을 정하고 층마다 인발·파단을 검토합니다. 보강토체를 중력식 옹벽으로 보고 외적 안정도 검토합니다.", s,
                new[] { new DialogAction("go", "배치") }) == null) return;
            if (s.H <= 0 || s.CourseH <= 0 || s.CourseH >= s.H) { Acad.Write("\n옹벽 높이와 블록 1단 높이를 확인하세요."); return; }

            List<ReinfLayer> layers;
            List<ReinfLayerCheck> checks = null;
            WallCheckResult ext = null;
            if (s.Mode == ReinfMode.Linear)
                layers = ReinfGridDesign.Design(s.H, s.CourseH, s.WallLen, s.BaseFactor, s.TopFactor);
            else
            {
                var inp = new ReinfGridInput
                {
                    H = s.H, CourseH = s.CourseH, SpacingCourses = s.SpacingCourses, FirstCourse = s.FirstCourse, Gamma = s.Gamma, PhiDeg = s.PhiDeg,
                    SurchargeQ = s.SurchargeQ, Ci = s.Ci, Alpha = s.Alpha, FsPulloutMin = s.FsPulloutMin, FsRuptureMin = s.FsRuptureMin,
                    Grades = ReinfGridDesign.ParseGrades(s.Grades), MinLengthRatio = s.MinLengthRatio, MinLength = s.MinLength, LengthRound = s.LengthRound, Uniform = s.Uniform
                };
                checks = ReinfGridDesign.Check(inp);
                layers = checks.Cast<ReinfLayer>().ToList();
                if (s.ExternalCheck && checks.Count > 0)
                {
                    double L = checks.Max(c => c.LengthM);
                    ext = WallCheckMath.Evaluate(new WallCheckInput
                    {
                        HeightH = s.H, Gamma = s.RetainedGamma, PhiDeg = s.RetainedPhi, SurchargeQ = s.SurchargeQ, WallWeightKN = s.Gamma * s.H * L,
                        BaseWidthB = L, WallCentroidX = L / 2.0, FoundPhiDeg = s.FoundPhi, FoundCohesion = s.FoundC, FoundGamma = s.Gamma, EmbedDf = s.EmbedDf,
                        OtByEccentricity = true
                    });
                }
            }
            if (layers.Count == 0) { Acad.Write("\n배치할 보강재가 없습니다 (H와 1단 높이 확인)."); return; }

            Acad.Write($"\n[보강재 배치] H={s.H:F2}m → 보강재 {layers.Count}층");
            if (checks != null)
            {
                foreach (var c in checks)
                    Acad.Write($"\n  {c.Index,2}층 y={c.Elev2D:F2}m L={c.LengthM:F2}m Tmax={c.Tmax:F1} Tal={c.Tal:0} 파단FS={c.FsRupture:F2} 인발FS={c.FsPullout:F2} {(c.Ok ? "O.K" : "N.G")}");
                int ng = checks.Count(c => !c.Ok);
                Acad.Write(ng == 0 ? "\n  내적 안정: 전 층 만족" : $"\n  내적 안정: {ng}개 층 N.G — 등급 추가·간격 축소 검토");
                if (ext != null) Acad.Write("\n  외적 안정(상시): " + ext);
            }
            else foreach (var l in layers) Acad.Write($"\n  {l.Index,2}층: 높이 {l.Elev2D:F2}m, 연장 {l.LengthM:F2}m");

            var o = Acad.GetPoint("\n옹벽 전면 하단(기준점) 지정 <원점>: ") ?? Point3d.Origin;
            DrawSection(s, layers, checks, ext, o);

            if (s.SaveXlsx)
            {
                string xp = DaonCad.Civil.Section.Tables.PickSaveFile("보강재 배치표(.xlsx) 저장", "Excel 파일 (*.xlsx)|*.xlsx", "보강재배치표.xlsx");
                if (!string.IsNullOrWhiteSpace(xp))
                {
                    bool ok = checks != null
                        ? DaonCad.Civil.Section.Tables.ToXlsx(xp, ReinfGridDesign.CheckHeader, ReinfGridDesign.CheckRows(checks), "보강재 배치·내적 안정 검토")
                        : DaonCad.Civil.Section.Tables.ToXlsx(xp, new[] { "층", "높이(m)", "연장(m)" }, ReinfGridDesign.ReportRows(layers), "보강재 자동 포설 배치표");
                    Acad.Write(ok ? "\n.xlsx 저장 완료: " + xp : "\n.xlsx 저장 실패.");
                }
            }
        }

        private static void DrawSection(ReinfGridSettings s, List<ReinfLayer> layers, List<ReinfLayerCheck> checks, WallCheckResult ext, Point3d o)
        {
            double k = s.UnitScale > 0 ? s.UnitScale : 1.0, dir = s.ToLeft ? -1.0 : 1.0, H = s.H;
            double th = s.TextHeight > 0 ? s.TextHeight : 0.15 * k;
            Point3d P(double x, double y) => new Point3d(o.X + dir * x * k, o.Y + y * k, o.Z);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 3);
                string faceLayer = s.Layer + "-전면";
                Acad.EnsureLayer(tr, faceLayer, 1);
                Acad.AddLine(tr, P(0, 0), P(0, H), faceLayer);                                      // 벽체 전면
                double maxL = layers.Max(l => l.LengthM);
                Acad.AddLine(tr, P(0, 0), P(maxL, 0), s.Layer);                                     // 기초면
                foreach (var l in layers)
                {
                    Acad.AddLine(tr, P(0, l.Elev2D), P(l.LengthM, l.Elev2D), s.Layer);
                    if (s.Annotate)
                    {
                        var c = l as ReinfLayerCheck;
                        string label = c != null ? $"G{l.Index} L={l.LengthM:0.0#} T{c.Tal:0}" + (c.Ok ? "" : " N.G") : $"G{l.Index} L={l.LengthM:0.0#}";
                        Acad.AddText(tr, P(l.LengthM + 0.1, l.Elev2D), th, label, s.Layer, 0,
                            s.ToLeft ? TextHorizontalMode.TextRight : TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                    }
                }
                if (checks != null)
                {
                    double ph = s.PhiDeg * Math.PI / 180.0;
                    string fl = s.Layer + "-파괴면";
                    Acad.EnsureLayer(tr, fl, 2);
                    Acad.AddLine(tr, P(0, 0), P(H * Math.Tan(Math.PI / 4 - ph / 2), H), fl);             // Rankine 파괴면
                    if (s.Annotate) Acad.AddText(tr, P(H * Math.Tan(Math.PI / 4 - ph / 2), H + 0.1), th, $"파괴면 45°+φ/2", fl);
                }
                if (s.DrawTable)
                {
                    var top = new Point3d(o.X + (s.ToLeft ? 1.0 : maxL + 2.0) * k, o.Y + H * k, o.Z);
                    Acad.AddText(tr, new Point3d(top.X, top.Y + th * 1.5, top.Z), th * 1.3, checks != null ? "보강재 배치·내적 안정 검토" : "보강재 배치표", s.Layer);
                    if (checks != null)
                    {
                        DaonCad.Civil.Section.Tables.Draw(tr, top, ReinfGridDesign.CheckHeader, ReinfGridDesign.CheckRows(checks), th, s.Layer);
                        if (ext != null)
                        {
                            double y2 = top.Y - (checks.Count + 1) * 2.2 * th - 4 * th;
                            Acad.AddText(tr, new Point3d(top.X, y2 + th * 1.5, top.Z), th * 1.3, "외적 안정 (보강토체 = 중력식, 상시)", s.Layer);
                            DaonCad.Civil.Section.Tables.Draw(tr, new Point3d(top.X, y2, top.Z), new[] { "항목", "상시", "지진시" }, WallCheckMath.CompareRows(ext, null), th, s.Layer);
                        }
                    }
                    else DaonCad.Civil.Section.Tables.Draw(tr, top, new[] { "층", "높이(m)", "연장(m)" }, ReinfGridDesign.ReportRows(layers), th, s.Layer);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Section.HydraulicCommands))]

namespace DaonCad.Civil.Section
{
    public enum HydraulicFlowKind
    {
        [Label("우수 (합리식 Q = CIA/360)")] Storm,
        [Label("오수 (계획시간최대 오수량 + 지하수량)")] Sewage,
    }

    public enum RainfallFormula
    {
        [Label("강우강도 직접 입력")] Fixed,
        [Label("Talbot  I = a / (t + b)")] Talbot,
        [Label("Sherman  I = a / t^n")] Sherman,
        [Label("Japanese  I = a / (√t + b)")] Japanese,
    }

    /// <summary>수리계산 입력</summary>
    public sealed class HydraulicInput
    {
        public HydraulicFlowKind Kind = HydraulicFlowKind.Storm;
        public double AreaHa = 1.5;
        public double RunoffC = 0.85;
        public RainfallFormula Formula = RainfallFormula.Fixed;
        public double IntensityI = 80;          // Fixed 일 때 mm/hr
        public double A = 3000, B = 20, Nexp = 0.6;  // 강우강도식 상수
        public double InletTimeMin = 7;          // 유입시간 (분)
        public double PipeLengthM;               // 유하시간 계산용 관로 연장 (m)
        public double Population;                // 오수: 계획 인구 (인)
        public double SewageLpcd = 300;          // 1인1일 평균 오수량 (ℓ/인·일)
        public double PeakFactor = 1.5;          // 첨두계수 (시간최대/일평균)
        public double GroundwaterLpcd = 30;      // 지하수 원단위 (ℓ/인·일)
        public double ManningN = 0.013;
        public double SlopeDenominator = 100;    // 1/N
        public double CapacityRatio = 0.8;       // 설계유량 ≤ 만관유량 × 비율
        public double[] Diameters = { 300, 450, 600, 700, 800, 900, 1000, 1200, 1500, 1800, 2000 };
        public double FixedDiameterMm;           // 0 = 자동 선정
        public double MinVelocity = 0.8, MaxVelocity = 3.0;
    }

    public sealed class HydraulicResult
    {
        public double DesignQ;                   // 계획유량 (m³/s)
        public double IntensityUsed;             // 적용 강우강도 (mm/hr)
        public double ConcTimeMin;               // 도달시간 (분)
        public double DiameterMm;
        public double FullVelocity, FullQ;       // 만관 유속·유량
        public double DepthRatio;                // 계획유량 수심비 h/D
        public double DesignVelocity;            // 계획유량 실유속
        public bool CapacityOk, VelocityOk, Exceeded;
        public string Verdict;
    }

    /// <summary>합리식·오수량·Manning 원형관 수리계산 (순수 계산, 테스트 대상)</summary>
    public static class HydraulicMath
    {
        public static double Intensity(HydraulicInput i, double tMin)
        {
            double t = Math.Max(0.1, tMin);
            switch (i.Formula)
            {
                case RainfallFormula.Talbot: return i.A / (t + i.B);
                case RainfallFormula.Sherman: return i.A / Math.Pow(t, i.Nexp);
                case RainfallFormula.Japanese: return i.A / (Math.Sqrt(t) + i.B);
                default: return i.IntensityI;
            }
        }

        public static double RationalQ(double c, double iMmHr, double areaHa) => c * iMmHr * areaHa / 360.0;

        /// <summary>계획시간최대 오수량 + 지하수량 (m³/s)</summary>
        public static double SewageQ(double pop, double lpcd, double peak, double gwLpcd) =>
            pop * (lpcd * peak + gwLpcd) / 1000.0 / 86400.0;

        /// <summary>원형관 만관 (유속 m/s, 유량 m³/s)</summary>
        public static (double v, double q) FullFlow(double diaM, double n, double slope)
        {
            double v = (1.0 / n) * Math.Pow(diaM / 4.0, 2.0 / 3.0) * Math.Sqrt(Math.Max(0, slope));
            return (v, v * Math.PI * diaM * diaM / 4.0);
        }

        /// <summary>원형관 부분 수심 유량 (θ = 수면 중심각, rad)</summary>
        public static (double q, double v, double depthRatio) PartialFlow(double diaM, double n, double slope, double theta)
        {
            double a = diaM * diaM / 8.0 * (theta - Math.Sin(theta));
            double p = diaM * theta / 2.0;
            double r = p > 1e-12 ? a / p : 0;
            double v = (1.0 / n) * Math.Pow(r, 2.0 / 3.0) * Math.Sqrt(Math.Max(0, slope));
            return (v * a, v, (1 - Math.Cos(theta / 2.0)) / 2.0);
        }

        /// <summary>계획유량에 대한 수심비·실유속 (최대 유량 수심 0.938D 까지에서 이분법)</summary>
        public static (double depthRatio, double v) SolveDepth(double diaM, double n, double slope, double q)
        {
            double lo = 1e-6, hi = 5.278;   // 5.278 rad ≈ h/D 0.938 (최대 유량)
            if (PartialFlow(diaM, n, slope, hi).q < q) { var f = PartialFlow(diaM, n, slope, hi); return (1.0, f.v); }
            for (int k = 0; k < 80; k++)
            {
                double mid = (lo + hi) / 2;
                if (PartialFlow(diaM, n, slope, mid).q < q) lo = mid; else hi = mid;
            }
            var r = PartialFlow(diaM, n, slope, (lo + hi) / 2);
            return (r.depthRatio, r.v);
        }

        public static double[] ParseDiameters(string s)
        {
            var list = new List<double>();
            foreach (var p in (s ?? "").Split(new[] { ',', ';', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries))
                if (double.TryParse(p.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0) list.Add(v);
            list.Sort();
            return list.Count > 0 ? list.ToArray() : new HydraulicInput().Diameters;
        }

        public static HydraulicResult Compute(HydraulicInput i)
        {
            var r = new HydraulicResult();
            double slope = 1.0 / Math.Max(1.0, i.SlopeDenominator);
            var dias = (i.FixedDiameterMm > 0 ? new[] { i.FixedDiameterMm } : (i.Diameters ?? new HydraulicInput().Diameters).OrderBy(d => d).ToArray());
            double vGuess = 1.0;
            for (int iter = 0; iter < 12; iter++)
            {
                if (i.Kind == HydraulicFlowKind.Storm)
                {
                    r.ConcTimeMin = i.InletTimeMin + (i.PipeLengthM > 0 ? i.PipeLengthM / Math.Max(0.1, vGuess) / 60.0 : 0);
                    r.IntensityUsed = Intensity(i, r.ConcTimeMin);
                    r.DesignQ = RationalQ(i.RunoffC, r.IntensityUsed, i.AreaHa);
                }
                else r.DesignQ = SewageQ(i.Population, i.SewageLpcd, i.PeakFactor, i.GroundwaterLpcd);

                r.Exceeded = true;
                foreach (var d in dias)
                {
                    var f = FullFlow(d / 1000.0, i.ManningN, slope);
                    r.DiameterMm = d; r.FullVelocity = f.v; r.FullQ = f.q;
                    if (f.q * i.CapacityRatio >= r.DesignQ) { r.Exceeded = false; break; }
                }
                var dv = SolveDepth(r.DiameterMm / 1000.0, i.ManningN, slope, r.DesignQ);
                r.DepthRatio = dv.depthRatio; r.DesignVelocity = dv.v;
                if (i.Kind != HydraulicFlowKind.Storm || i.PipeLengthM <= 0 || Math.Abs(dv.v - vGuess) < 0.005) break;
                vGuess = Math.Max(0.3, dv.v);
            }
            r.CapacityOk = !r.Exceeded;
            r.VelocityOk = r.DesignVelocity >= i.MinVelocity - 1e-9 && r.DesignVelocity <= i.MaxVelocity + 1e-9;
            var fail = new List<string>();
            if (!r.CapacityOk) fail.Add(i.FixedDiameterMm > 0 ? "통수능 부족" : "최대 관경으로도 부족(암거 검토)");
            if (r.DesignVelocity < i.MinVelocity) fail.Add($"유속 {r.DesignVelocity:0.00} < {i.MinVelocity:0.0}");
            if (r.DesignVelocity > i.MaxVelocity) fail.Add($"유속 {r.DesignVelocity:0.00} > {i.MaxVelocity:0.0}");
            r.Verdict = fail.Count == 0 ? "적합" : "재검토 (" + string.Join(", ", fail) + ")";
            return r;
        }

        public static List<object[]> Rows(HydraulicInput i, HydraulicResult r)
        {
            var rows = new List<object[]>();
            void R(string a, string b) => rows.Add(new object[] { a, b });
            if (i.Kind == HydraulicFlowKind.Storm)
            {
                R("유역 면적 A", $"{i.AreaHa:0.000} ha ({i.AreaHa * 10000:#,0} m²)");
                R("유출계수 C", i.RunoffC.ToString("0.00"));
                if (i.Formula != RainfallFormula.Fixed)
                {
                    R("강우강도식", LabelAttribute.Of(i.Formula) + $"  (a={i.A:0.###}, b={i.B:0.###}" + (i.Formula == RainfallFormula.Sherman ? $", n={i.Nexp:0.###})" : ")"));
                    R("도달시간 t", $"{r.ConcTimeMin:0.0} 분 (유입 {i.InletTimeMin:0.0} + 유하 {r.ConcTimeMin - i.InletTimeMin:0.0})");
                }
                R("강우강도 I", $"{r.IntensityUsed:0.0} mm/hr");
            }
            else
            {
                R("계획 인구", $"{i.Population:#,0} 인");
                R("1인1일 평균 오수량", $"{i.SewageLpcd:0} ℓ/인·일 × 첨두 {i.PeakFactor:0.00}");
                R("지하수 원단위", $"{i.GroundwaterLpcd:0} ℓ/인·일");
            }
            R("계획유량 Q", $"{r.DesignQ:0.0000} m³/s");
            R("관로 구배 S", $"1/{i.SlopeDenominator:0} ({100.0 / Math.Max(1, i.SlopeDenominator):0.000}%)");
            R("조도계수 n", i.ManningN.ToString("0.000"));
            R(i.FixedDiameterMm > 0 ? "관경 D (고정)" : "산정 관경 D", $"D{r.DiameterMm:0} mm");
            R("만관 유량 / 유속", $"{r.FullQ:0.0000} m³/s / {r.FullVelocity:0.00} m/s");
            R("통수능 비 Q/Qfull", $"{(r.FullQ > 0 ? r.DesignQ / r.FullQ * 100 : 0):0.0}% (허용 {i.CapacityRatio * 100:0}%)");
            R("계획 수심비 h/D", r.DepthRatio.ToString("0.000"));
            R("계획유량 유속 v", $"{r.DesignVelocity:0.00} m/s (허용 {i.MinVelocity:0.0}~{i.MaxVelocity:0.0})");
            R("판정", r.Verdict);
            return rows;
        }
    }

    /// <summary>수리계산 설정</summary>
    public sealed class HydraulicSettings
    {
        [Setting("계산 종류", "유량", Radio = true, Order = 1)] public HydraulicFlowKind Kind { get; set; } = HydraulicFlowKind.Storm;
        [Setting("유역면적 A (ha)", "유량", Order = 2, EnableIf = "Kind=Storm", Tip = "'면적 선택'으로 닫힌 폴리선 면적 합계를 넣을 수 있습니다")] public double AreaHa { get; set; } = 1.5;
        [Setting("유출계수 C", "유량", Order = 3, EnableIf = "Kind=Storm", Options = "0.9,0.85,0.65,0.3,0.2", Tip = "아스팔트/지붕 0.85~0.90, 단지 0.65, 녹지 0.20~0.30")] public double RunoffCoeffC { get; set; } = 0.85;
        [Setting("강우강도", "유량", Order = 4, EnableIf = "Kind=Storm")] public RainfallFormula Formula { get; set; } = RainfallFormula.Fixed;
        [Setting("설계 강우강도 I (mm/hr)", "유량", Order = 5, EnableIf = "Kind=Storm,Formula=Fixed")] public double RainfallIntensity { get; set; } = 80.0;
        [Setting("강우강도식 상수 a", "유량", Order = 6, EnableIf = "Kind=Storm,!Formula=Fixed")] public double FormulaA { get; set; } = 3000.0;
        [Setting("강우강도식 상수 b", "유량", Order = 7, EnableIf = "Kind=Storm,Formula=Talbot|Japanese")] public double FormulaB { get; set; } = 20.0;
        [Setting("강우강도식 지수 n", "유량", Order = 8, EnableIf = "Kind=Storm,Formula=Sherman")] public double FormulaN { get; set; } = 0.6;
        [Setting("유입시간 (분)", "유량", Order = 9, EnableIf = "Kind=Storm,!Formula=Fixed", Tip = "보통 5~10분")] public double InletTime { get; set; } = 7.0;
        [Setting("관로 연장 (m, 유하시간)", "유량", Order = 10, EnableIf = "Kind=Storm,!Formula=Fixed", Tip = "0 이면 유입시간만")] public double PipeLength { get; set; } = 0.0;

        [Setting("계획 인구 (인)", "오수량", Order = 15, EnableIf = "Kind=Sewage")] public double Population { get; set; } = 5000;
        [Setting("1인1일 평균 오수량 (ℓ)", "오수량", Order = 16, EnableIf = "Kind=Sewage")] public double SewageLpcd { get; set; } = 300;
        [Setting("첨두계수 (시간최대/일평균)", "오수량", Order = 17, EnableIf = "Kind=Sewage", Tip = "일최대/일평균 × 시간최대/일최대 (예 1.3×1.5)")] public double PeakFactor { get; set; } = 1.95;
        [Setting("지하수 원단위 (ℓ/인·일)", "오수량", Order = 18, EnableIf = "Kind=Sewage", Tip = "일최대 오수량의 10~20%")] public double GroundwaterLpcd { get; set; } = 40;

        [Setting("마닝 조도계수 n", "관로 수리", Order = 20, Options = "0.013,0.012,0.010", Tip = "콘크리트관 0.013, PE/PVC/파형강관 0.010~0.012")] public double ManningN { get; set; } = 0.013;
        [Setting("관로 경사 S (1/N)", "관로 수리", Order = 21, Tip = "예: 100 이면 1/100 (1%)")] public double SlopeDenominator { get; set; } = 100.0;
        [Setting("통수능 여유율 (%)", "관로 수리", Order = 22, Tip = "계획유량 ≤ 만관유량 × 여유율 (우수 80%, 오수 50~80%)")] public double SafetyRatioPercent { get; set; } = 80.0;
        [Setting("표준 관경 목록 (mm)", "관로 수리", Order = 23)] public string Diameters { get; set; } = "300,450,600,700,800,900,1000,1200,1500,1800,2000";
        [Setting("관경 고정 (mm, 0=자동)", "관로 수리", Order = 24, Tip = "기존 관경의 통수능·유속만 검토")] public double FixedDiameter { get; set; } = 0;
        [Setting("최소 유속 (m/s)", "관로 수리", Order = 25, Tip = "우수 0.8 / 오수 0.6")] public double MinVelocity { get; set; } = 0.8;
        [Setting("최대 유속 (m/s)", "관로 수리", Order = 26)] public double MaxVelocity { get; set; } = 3.0;

        [Setting("도면 단위 (1m = 도면단위)", "표기", Order = 30, Options = "1,1000", Tip = "면적 선택 시 환산")] public double UnitScale { get; set; } = 1.0;
        [Setting("표기 레이어", "표기", Order = 31, Pick = PickKind.Layer)] public string Layer { get; set; } = "DC-수리-계산표";
        [Setting("문자 크기", "표기", Order = 32, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("엑셀(.xlsx) 저장", "표기", Order = 33)] public bool SaveXlsx { get; set; }
    }

    /// <summary>
    /// HYDRAULIC: 우수(합리식·강우강도식·도달시간) / 오수(시간최대+지하수) 유량 → Manning 원형관 관경 선정, 수심비·실유속 검토, 계산표.
    /// </summary>
    public static class HydraulicCommands
    {
        private const string Code = "HYDRAULIC";

        [CommandMethod("DAONCAD", "HYDRAULIC", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "DN_HYDRAULIC", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "SWMM", CommandFlags.Modal)]
        public static void RunHydraulic()
        {
            var s = SettingsStore.Load<HydraulicSettings>(Code);
            while (true)
            {
                var act = SettingsDialog.Show(Code, "우수·오수 수리계산", "계획유량을 구하고 Manning 공식으로 관경을 정한 뒤 계획 수심비·유속을 검토합니다.", s,
                    new[] { new DialogAction("go", "계산"), new DialogAction("area", "면적 선택") { EnableIf = "Kind=Storm" } });
                if (act == null) return;
                if (act != "area") break;
                var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n유역 경계(닫힌 폴리선·원·영역) 선택: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE,POLYLINE,CIRCLE,REGION,HATCH") }));
                if (sel.Status != PromptStatus.OK) continue;
                double area = 0;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var id in sel.Value.GetObjectIds())
                    {
                        var e = tr.GetObject(id, OpenMode.ForRead);
                        try
                        {
                            if (e is Curve c && c.Closed) area += Math.Abs(c.Area);
                            else if (e is Region rg) area += rg.Area;
                            else if (e is Hatch h) area += h.Area;
                        }
                        catch { }
                    }
                    tr.Commit();
                }
                double k = s.UnitScale > 0 ? s.UnitScale : 1.0;
                s.AreaHa = Math.Round(area / (k * k) / 10000.0, 4);
                Acad.Write($"\n유역면적 {area / (k * k):#,0.0} m² = {s.AreaHa:0.0000} ha");
            }
            SettingsStore.Save(Code, s);

            var inp = new HydraulicInput
            {
                Kind = s.Kind, AreaHa = s.AreaHa, RunoffC = s.RunoffCoeffC, Formula = s.Formula, IntensityI = s.RainfallIntensity,
                A = s.FormulaA, B = s.FormulaB, Nexp = s.FormulaN, InletTimeMin = s.InletTime, PipeLengthM = s.PipeLength,
                Population = s.Population, SewageLpcd = s.SewageLpcd, PeakFactor = s.PeakFactor, GroundwaterLpcd = s.GroundwaterLpcd,
                ManningN = s.ManningN > 0 ? s.ManningN : 0.013, SlopeDenominator = s.SlopeDenominator, CapacityRatio = Math.Max(0.05, s.SafetyRatioPercent / 100.0),
                Diameters = HydraulicMath.ParseDiameters(s.Diameters), FixedDiameterMm = s.FixedDiameter, MinVelocity = s.MinVelocity, MaxVelocity = s.MaxVelocity
            };
            var r = HydraulicMath.Compute(inp);
            var rows = HydraulicMath.Rows(inp, r);
            Acad.Write($"\n[다온CAD] 수리계산: 계획유량 {r.DesignQ:0.0000} m³/s → D{r.DiameterMm:0}mm, 수심비 {r.DepthRatio:0.00}, 유속 {r.DesignVelocity:0.00} m/s — {r.Verdict}");
            if (r.Exceeded && inp.FixedDiameterMm <= 0) Acad.Write("\n[경고] 최대 관경으로도 유량이 부족합니다. 암거(Box Culvert)나 구배 조정을 검토하세요.");

            var pt = Acad.GetPoint("\n수리계산표 삽입 위치 <건너뜀>: ");
            if (pt.HasValue)
            {
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.EnsureLayer(tr, s.Layer, 4);
                    double th = s.TextHeight > 0 ? s.TextHeight : 2.5;
                    Acad.AddText(tr, new Point3d(pt.Value.X, pt.Value.Y + th * 1.5, pt.Value.Z), th * 1.3,
                        inp.Kind == HydraulicFlowKind.Storm ? "우수관로 수리계산서 (합리식)" : "오수관로 수리계산서", s.Layer);
                    Tables.Draw(tr, pt.Value, new[] { "항목", "값" }, rows, th, s.Layer);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            if (s.SaveXlsx)
            {
                string xp = Tables.PickSaveFile("수리계산서(.xlsx) 저장", "Excel 파일 (*.xlsx)|*.xlsx", "수리계산서.xlsx");
                if (!string.IsNullOrWhiteSpace(xp))
                    Acad.Write(Tables.ToXlsx(xp, new[] { "항목", "값" }, rows, "수리계산서") ? "\n.xlsx 저장 완료: " + xp : "\n.xlsx 저장 실패.");
            }
        }
    }
}

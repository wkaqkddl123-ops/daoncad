using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Structure.WallCheckCommands))]

namespace DaonCad.Civil.Structure
{
    public sealed class WallCheckInput
    {
        public double HeightH;          // 옹벽 유효높이 (m, 보강토면 또는 저판 상단)
        public double Gamma;            // 뒷채움 토체 단위중량 (kN/m³)
        public double PhiDeg;           // 뒷채움 내부마찰각 (°)
        public double BackslopeDeg;     // 절토면(뒷채움 표면) 경사 β (°, 0=수평, 절토면 토압 고려)
        public double SurchargeQ;       // 등분포 상재하중 (kN/㎡)
        public double WallWeightKN;     // 벽체 자중/연장 (kN/m)
        public double BaseWidthB;       // 저판 폭 (m)
        public double WallCentroidX;    // 벽체 중심에서 앞굽(toe)까지 거리 (m, 0이면 B/2 = 중앙 배치)
        public double FricCoefMu;       // 기초·지반 마찰계수 (0이면 tan(2φ/3) 자동)
        public double QuKN;             // 극한 지지력 (kN/㎡, 0이면 기초지반 정수로 계산)
        public double PassiveKN;        // 수동토압 저항 (kN/m, 없으면 0=보수적)

        // ── 이하 선택 항목 (0/false 이면 이전 간이 검토와 같은 결과) ──
        public double HeelWidth;        // 뒷굽 폭 (m) — 뒷굽 위 흙 무게를 저항에 넣는다 (역T형·L형)
        public double HeelSoilHeight;   // 뒷굽 위 흙 높이 (m, 0이면 H)
        public bool SurchargeOnHeel;    // 뒷굽 위 상재하중을 저항(연직력)에 포함
        public double EmbedDf;          // 근입 깊이 Df (m)
        public bool UsePassive;         // 근입부 수동토압(Rankine Kp) 활동 저항 포함
        public double FoundPhiDeg;      // 기초지반 내부마찰각 (°) — qu·μ 계산용
        public double FoundCohesion;    // 기초지반 점착력 c (kN/㎡)
        public double FoundGamma;       // 기초지반 단위중량 (kN/m³, 0이면 γ)
        public double Kh;               // 수평 지진계수 (0이면 지진시 생략)
        public double WallCentroidY;    // 벽체 무게중심 높이 (m, 0이면 H/2) — 지진 관성력 작용고
        public double SlipMin, OtMin, BearingMin;  // 상시 판정 기준 (0이면 1.5/2.0/3.0). 지진시는 1.1/1.5/2.0
        public bool OtByEccentricity;   // 편심(상시 B/6, 지진시 B/3)도 판정
    }

    public sealed class WallCheckResult
    {
        public bool Seismic;
        public double Ka;               // 지진시는 KAE
        public double PaKN;             // 수평력 합계 (지진시는 동적 증분·관성력 포함)
        public double PaHeightM;        // 합력 작용높이 (기초면 기준)
        public double PvKN;             // 연직 토압 성분 (경사 뒷채움)
        public double VerticalKN;       // 총 연직력 V
        public double InertiaKN;        // 벽체 관성력 (지진시)
        public double PassiveKN;        // 적용한 수동 저항
        public double MoverturnKNm;     // 전도모멘트
        public double MresistKNm;       // 저항모멘트
        public double FoS_slip;         // 활동 안전율
        public double FoS_ot;           // 전도 안전율
        public double Qmax, Qmin;       // 지반반력 (kN/㎡)
        public double QuUsed;           // 적용 극한 지지력 (kN/㎡)
        public double FoS_bearing;      // 지지력 안전율
        public double EccentricityM;    // 편심 (m)
        public double EccLimit;         // 허용 편심 (B/6 또는 B/3)
        public double SlipMin = WallCheckMath.FoS_SlipMin, OtMin = WallCheckMath.FoS_OtMin, BearingMin = WallCheckMath.FoS_BearingMin;
        public bool SlipOk, OtOk, BearingOk, EccOk = true;
        public string Verdict;

        public override string ToString() =>
            $"Ka={Ka:F3}, Pa={PaKN:F1}kN/m, 활동 FoS={FoS_slip:F2}(≥{SlipMin:0.0#}), 전도 FoS={FoS_ot:F2}(≥{OtMin:0.0#}), " +
            $"지지력 FoS={FoS_bearing:F2}(≥{BearingMin:0.0#}), e={EccentricityM:F3}m → {Verdict}";
    }

    /// <summary>
    /// 옹벽 간이 안정 검토(활동·전도·편심·지지력, 상시·지진시).
    /// Rankine 주동토압(경사 뒷채움) + Mononobe-Okabe 지진토압(증분 0.6H) + 강체 모델 + 유효폭(B−2e) 지지력.
    /// 설계 개요 검토용이며, 실시설계·법적확인은 해당 설계기준(KDS 11 80 05 등)에 따른 정식 구조계산 필요.
    /// </summary>
    public static class WallCheckMath
    {
        public const double FoS_SlipMin = 1.5;
        public const double FoS_OtMin = 2.0;
        public const double FoS_BearingMin = 3.0;
        public const double FoS_SlipMinEq = 1.1;
        public const double FoS_OtMinEq = 1.5;
        public const double FoS_BearingMinEq = 2.0;

        private static double Rad(double d) => d * Math.PI / 180.0;

        /// <summary>Rankine 주동토압계수 (경사 뒷채움 β)</summary>
        public static double RankineKa(double phiDeg, double betaDeg)
        {
            double phi = Rad(phiDeg), bet = Rad(betaDeg);
            double inner = Math.Pow(Math.Cos(bet), 2.0) - Math.Pow(Math.Cos(phi), 2.0);
            return inner > 1e-12
                ? Math.Cos(bet) * (Math.Cos(bet) - Math.Sqrt(inner)) / (Math.Cos(bet) + Math.Sqrt(inner))
                : 10.0;   // β→φ 이면 토압 급증 (보수적 상한)
        }

        /// <summary>Rankine 수동토압계수 tan²(45+φ/2)</summary>
        public static double RankineKp(double phiDeg) => Math.Pow(Math.Tan(Rad(45.0 + phiDeg / 2.0)), 2.0);

        /// <summary>Mononobe-Okabe 지진시 주동토압계수 (연직 배면, 벽면마찰 0, kv=0). 성립하지 않으면 10.</summary>
        public static double MononobeOkabeKae(double phiDeg, double betaDeg, double kh)
        {
            double phi = Rad(phiDeg), bet = Rad(betaDeg), th = Math.Atan(Math.Max(0, kh));
            double s = Math.Sin(phi - th - bet);
            if (s < 0) return 10.0;
            double root = Math.Sqrt(Math.Sin(phi) * s / (Math.Cos(th) * Math.Cos(bet)));
            return Math.Pow(Math.Cos(phi - th), 2.0) / (Math.Cos(th) * Math.Cos(th) * Math.Pow(1.0 + root, 2.0));
        }

        /// <summary>띠기초 극한지지력 (Vesic 지지력계수, 유효폭 B') kN/㎡</summary>
        public static double UltimateBearing(double c, double phiDeg, double gamma, double df, double bEff)
        {
            double phi = Rad(phiDeg);
            double nq = phiDeg > 0.01 ? Math.Exp(Math.PI * Math.Tan(phi)) * Math.Pow(Math.Tan(Rad(45 + phiDeg / 2.0)), 2.0) : 1.0;
            double nc = phiDeg > 0.01 ? (nq - 1.0) / Math.Tan(phi) : 5.14;
            double ng = 2.0 * (nq + 1.0) * Math.Tan(phi);
            return c * nc + gamma * Math.Max(0, df) * nq + 0.5 * gamma * Math.Max(0, bEff) * ng;
        }

        public static WallCheckResult Evaluate(WallCheckInput i) => Evaluate(i, false);

        public static WallCheckResult Evaluate(WallCheckInput i, bool seismic)
        {
            var r = new WallCheckResult { Seismic = seismic && i.Kh > 0 };
            seismic = r.Seismic;
            double H = Math.Max(0.1, i.HeightH);
            double B = Math.Max(0.1, i.BaseWidthB);
            double cb = Math.Cos(Rad(i.BackslopeDeg)), sb = Math.Sin(Rad(i.BackslopeDeg));

            r.Ka = RankineKa(i.PhiDeg, i.BackslopeDeg);
            double Ps = 0.5 * r.Ka * i.Gamma * H * H;   // 토압 (삼각형, 뒷채움 경사 방향)
            double Psq = r.Ka * i.SurchargeQ * H;        // 상재하중 토압 (직사각형)
            r.PvKN = (Ps + Psq) * sb;
            double ph = (Ps + Psq) * cb;
            double mo = Ps * cb * (H / 3.0) + Psq * cb * (H / 2.0);

            double W = i.WallWeightKN;
            if (seismic)
            {
                double kae = MononobeOkabeKae(i.PhiDeg, i.BackslopeDeg, i.Kh);
                double dP = Math.Max(0, 0.5 * (kae - r.Ka) * i.Gamma * H * H * cb);   // 동적 증분 (0.6H 작용)
                double dPq = Math.Max(0, (kae - r.Ka) * i.SurchargeQ * H * cb);        // 상재하중 증분 (H/2)
                r.InertiaKN = i.Kh * W;
                double yw = i.WallCentroidY > 0 ? i.WallCentroidY : H / 2.0;
                ph += dP + dPq + r.InertiaKN;
                mo += dP * 0.6 * H + dPq * H / 2.0 + r.InertiaKN * yw;
                r.Ka = kae;
            }
            r.PaKN = ph;
            r.PaHeightM = ph > 1e-9 ? mo / ph : H / 3.0;
            r.MoverturnKNm = mo;

            // 연직력과 저항모멘트 (앞굽 기준)
            double xw = i.WallCentroidX > 0 ? i.WallCentroidX : B / 2.0; // 기대식: 앞쪽, 뒷물식: 뒤로 — 중심 거리로 반영
            double V = W, Mr = W * xw;
            if (i.HeelWidth > 0)
            {
                double heel = Math.Min(i.HeelWidth, B);
                double hs = i.HeelSoilHeight > 0 ? i.HeelSoilHeight : H;
                double ws = i.Gamma * heel * hs + (i.SurchargeOnHeel ? i.SurchargeQ * heel : 0.0);
                V += ws; Mr += ws * (B - heel / 2.0);
            }
            if (r.PvKN > 1e-9) { V += r.PvKN; Mr += r.PvKN * B; }
            r.VerticalKN = V;
            r.MresistKNm = Mr;

            double phiF = i.FoundPhiDeg > 0 ? i.FoundPhiDeg : i.PhiDeg;
            double gF = i.FoundGamma > 0 ? i.FoundGamma : i.Gamma;
            double mu = i.FricCoefMu > 0 ? i.FricCoefMu : Math.Tan(2.0 / 3.0 * Rad(phiF));
            double pp = i.PassiveKN;
            if (pp <= 0 && i.UsePassive && i.EmbedDf > 0) pp = 0.5 * RankineKp(phiF) * gF * i.EmbedDf * i.EmbedDf;
            r.PassiveKN = pp;
            r.FoS_slip = r.PaKN > 1e-9 ? (V * mu + pp) / r.PaKN : double.MaxValue;
            r.FoS_ot = r.MoverturnKNm > 1e-9 ? r.MresistKNm / r.MoverturnKNm : double.MaxValue;

            double Mnet = r.MresistKNm - r.MoverturnKNm;
            r.EccentricityM = V > 1e-9 ? (B / 2.0 - Mnet / V) : 0.0;
            double e = Math.Abs(r.EccentricityM);
            if (e > B / 6.0)
            {
                // 인장부 발생 → 삼각분포로 근사
                double a = B / 2.0 - e; // 합력 위치 (가까운 끝에서)
                r.Qmax = a > 1e-6 ? 2.0 * V / (3.0 * a) : double.MaxValue;
                r.Qmin = 0;
            }
            else
            {
                r.Qmax = V / B * (1.0 + 6.0 * e / B);
                r.Qmin = V / B * (1.0 - 6.0 * e / B);
            }
            if (i.QuKN > 0) r.QuUsed = i.QuKN;
            else if (i.FoundPhiDeg > 0 || i.FoundCohesion > 0) r.QuUsed = UltimateBearing(i.FoundCohesion, i.FoundPhiDeg, gF, i.EmbedDf, B - 2.0 * e);
            r.FoS_bearing = (r.QuUsed > 0 && r.Qmax > 1e-9) ? r.QuUsed / r.Qmax : 0.0;

            if (seismic) { r.SlipMin = FoS_SlipMinEq; r.OtMin = FoS_OtMinEq; r.BearingMin = FoS_BearingMinEq; }
            else
            {
                if (i.SlipMin > 0) r.SlipMin = i.SlipMin;
                if (i.OtMin > 0) r.OtMin = i.OtMin;
                if (i.BearingMin > 0) r.BearingMin = i.BearingMin;
            }
            r.EccLimit = seismic ? B / 3.0 : B / 6.0;

            r.SlipOk = r.FoS_slip >= r.SlipMin;
            r.OtOk = r.FoS_ot >= r.OtMin;
            r.BearingOk = r.FoS_bearing >= r.BearingMin;
            if (i.OtByEccentricity) r.EccOk = e <= r.EccLimit + 1e-9;

            var fail = new List<string>();
            if (!r.SlipOk) fail.Add("활동");
            if (!r.OtOk) fail.Add("전도");
            if (!r.EccOk) fail.Add("편심");
            if (!r.BearingOk) fail.Add("지지력");
            r.Verdict = fail.Count == 0 ? "적합" : "재검토(" + string.Join("·", fail) + ")";
            return r;
        }

        public static List<object[]> ReportRows(WallCheckInput i, WallCheckResult r)
        {
            return new List<object[]>
            {
                new object[] { "옹벽 유효높이 H (m)", Math.Round(i.HeightH, 2) },
                new object[] { "뒷채움 단위중량 γ (kN/m³)", Math.Round(i.Gamma, 1) },
                new object[] { "내부마찰각 φ (°)", Math.Round(i.PhiDeg, 1) },
                new object[] { "상재하중 q (kN/㎡)", Math.Round(i.SurchargeQ, 1) },
                new object[] { "벽체 자중 W (kN/m)", Math.Round(i.WallWeightKN, 1) },
                new object[] { "저판 폭 B (m)", Math.Round(i.BaseWidthB, 2) },
                new object[] { "절토면 경사 β (°)", i.BackslopeDeg },
                new object[] { "벽체 중심-앞굽 거리 xw (m)", i.WallCentroidX > 0 ? i.WallCentroidX : Math.Round(Math.Max(0.1, i.BaseWidthB) / 2.0, 2) },
                new object[] { "주동토압계수 Ka", Math.Round(r.Ka, 4) },
                new object[] { "주동토압 합력 Pa (kN/m)", Math.Round(r.PaKN, 1) },
                new object[] { "활동 안전율 (≥" + r.SlipMin.ToString("0.0#") + ")", Math.Round(r.FoS_slip, 2) },
                new object[] { "전도 안전율 (≥" + r.OtMin.ToString("0.0#") + ")", Math.Round(r.FoS_ot, 2) },
                new object[] { "지지력 안전율 (≥" + r.BearingMin.ToString("0.0#") + ")", Math.Round(r.FoS_bearing, 2) },
                new object[] { "종합 판정", r.Verdict },
            };
        }

        /// <summary>상시·지진시 비교표 행 (항목, 상시, 지진시). 지진시가 없으면 "-".</summary>
        public static List<object[]> CompareRows(WallCheckResult n, WallCheckResult s)
        {
            string F(double v) => v >= double.MaxValue / 2 ? "∞" : v.ToString("0.00");
            string Fs(WallCheckResult r) => F(r.FoS_slip) + " ≥" + r.SlipMin.ToString("0.0#") + (r.SlipOk ? " O.K" : " N.G");
            string Fo(WallCheckResult r) => F(r.FoS_ot) + " ≥" + r.OtMin.ToString("0.0#") + (r.OtOk ? " O.K" : " N.G");
            string Fb(WallCheckResult r) => F(r.FoS_bearing) + " ≥" + r.BearingMin.ToString("0.0#") + (r.BearingOk ? " O.K" : " N.G");
            string Fe(WallCheckResult r) => r.EccentricityM.ToString("0.000") + " ≤" + r.EccLimit.ToString("0.000") + (r.EccOk ? "" : " N.G");
            object Row(string name, Func<WallCheckResult, string> f) => new object[] { name, f(n), s == null ? "-" : f(s) };
            return new List<object[]>
            {
                (object[])Row("토압계수 Ka / KAE", r => r.Ka.ToString("0.000")),
                (object[])Row("수평력 H (kN/m)", r => r.PaKN.ToString("0.0")),
                (object[])Row("연직력 V (kN/m)", r => r.VerticalKN.ToString("0.0")),
                (object[])Row("전도/저항 모멘트 (kN·m/m)", r => r.MoverturnKNm.ToString("0.0") + " / " + r.MresistKNm.ToString("0.0")),
                (object[])Row("활동 안전율", Fs),
                (object[])Row("전도 안전율", Fo),
                (object[])Row("편심 e (m)", Fe),
                (object[])Row("지반반력 qmax/qmin (kN/㎡)", r => r.Qmax.ToString("0.0") + " / " + r.Qmin.ToString("0.0")),
                (object[])Row("극한지지력 qu (kN/㎡)", r => r.QuUsed.ToString("0.0")),
                (object[])Row("지지력 안전율", Fb),
                (object[])Row("판정", r => r.Verdict),
            };
        }
    }

    public sealed class WallCheckSettings
    {
        [Setting("옹벽 유효높이 H (m)", "옹벽 제원", Order = 1)] public double HeightH { get; set; } = 4.0;
        [Setting("저판 폭 B (m)", "옹벽 제원", Order = 2)] public double BaseWidthB { get; set; } = 3.0;
        [Setting("벽체 자중 W (kN/m)", "옹벽 제원", Order = 3, Tip = "벽체+저판 콘크리트 무게 (24.5kN/m³ × 단면적)")] public double WallWeightKN { get; set; } = 200.0;
        [Setting("벽체 중심-앞굽 거리 xw (m)", "옹벽 제원", Order = 4, Tip = "0 = 저판 중앙(B/2)")] public double WallCentroidX { get; set; } = 0.0;
        [Setting("벽체 무게중심 높이 (m)", "옹벽 제원", Order = 5, Tip = "지진시 관성력 작용 높이. 0 = H/2")] public double WallCentroidY { get; set; } = 0.0;
        [Setting("뒷굽 폭 (m)", "옹벽 제원", Order = 6, Tip = "역T형·L형 옹벽 뒷굽 위 흙 무게를 저항으로 넣는다. 0 = 중력식")] public double HeelWidth { get; set; } = 0.0;
        [Setting("뒷굽 위 흙 높이 (m)", "옹벽 제원", Order = 7, Tip = "0 = H")] public double HeelSoilHeight { get; set; } = 0.0;

        [Setting("뒷채움 단위중량 γ (kN/m³)", "뒷채움·하중", Order = 10)] public double Gamma { get; set; } = 18.0;
        [Setting("뒷채움 내부마찰각 φ (°)", "뒷채움·하중", Order = 11)] public double PhiDeg { get; set; } = 30.0;
        [Setting("뒷채움 경사 β (°)", "뒷채움·하중", Order = 12, Tip = "0 = 수평. 경사 토압의 연직 성분은 저항으로 들어간다")] public double BackslopeDeg { get; set; } = 0.0;
        [Setting("상재하중 q (kN/㎡)", "뒷채움·하중", Order = 13, Tip = "도로 10~13kN/㎡")] public double SurchargeQ { get; set; } = 10.0;
        [Setting("뒷굽 위 상재하중을 저항에 포함", "뒷채움·하중", Order = 14, Tip = "보통은 불리하도록 제외(끔)")] public bool SurchargeOnHeel { get; set; }

        [Setting("기초 마찰계수 μ (0=자동)", "기초지반", Order = 20, Tip = "0 = tan(2φ/3), φ는 기초지반 값")] public double FricCoefMu { get; set; } = 0.0;
        [Setting("극한 지지력 qu (kN/㎡, 0=계산)", "기초지반", Order = 21, Tip = "0 이면 아래 기초지반 정수로 유효폭(B-2e) 지지력 계산")] public double QuKN { get; set; } = 0.0;
        [Setting("기초지반 내부마찰각 (°)", "기초지반", Order = 22)] public double FoundPhiDeg { get; set; } = 30.0;
        [Setting("기초지반 점착력 c (kN/㎡)", "기초지반", Order = 23)] public double FoundCohesion { get; set; } = 0.0;
        [Setting("기초지반 단위중량 (kN/m³)", "기초지반", Order = 24, Tip = "0 = 뒷채움 γ")] public double FoundGamma { get; set; } = 19.0;
        [Setting("근입 깊이 Df (m)", "기초지반", Order = 25)] public double EmbedDf { get; set; } = 1.0;
        [Setting("근입부 수동토압 활동 저항 포함", "기초지반", Order = 26, Tip = "세굴·굴착 우려가 있으면 끔 (보수적)")] public bool UsePassive { get; set; }

        [Setting("수평 지진계수 kh (0=생략)", "지진시", Order = 30, Tip = "설계 지반가속도(g) × 0.5 정도. 0 이면 지진시 검토 생략")] public double Kh { get; set; } = 0.077;

        [Setting("상시 활동 안전율", "판정 기준", Order = 40, Tip = "지진시는 1.1")] public double SlipMin { get; set; } = 1.5;
        [Setting("상시 전도 안전율", "판정 기준", Order = 41, Tip = "지진시는 1.5")] public double OtMin { get; set; } = 2.0;
        [Setting("상시 지지력 안전율", "판정 기준", Order = 42, Tip = "지진시는 2.0")] public double BearingMin { get; set; } = 3.0;
        [Setting("편심 판정 (상시 B/6, 지진시 B/3)", "판정 기준", Order = 43)] public bool OtByEccentricity { get; set; } = true;

        [Setting("도면에 검토표 작성", "출력", Order = 50)] public bool DrawTable { get; set; } = true;
        [Setting("단면 개략도·토압도 작성", "출력", Order = 51)] public bool DrawSketch { get; set; } = true;
        [Setting("도면 축척 (1m = 도면단위)", "출력", Order = 52, Options = "1,1000", Tip = "m 단위 도면 1, mm 단위 도면 1000")] public double UnitScale { get; set; } = 1.0;
        [Setting("문자 크기", "출력", Order = 53, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 0.25;
        [Setting("레이어", "출력", Order = 54, Pick = PickKind.Layer)] public string Layer { get; set; } = "DC-옹벽검토";
        [Setting("엑셀(.xlsx) 저장", "출력", Order = 55)] public bool SaveXlsx { get; set; }
    }

    /// <summary>
    /// WALLCHK: 옹벽 안정 검토(활동·전도·편심·지지력, 상시·지진시) — 설정창 입력, 도면 검토표·개략도, xlsx.
    /// </summary>
    public sealed class WallCheckCommands
    {
        private const string Code = "WALLCHK";

        [CommandMethod("DAONCAD", "WALLCHK", CommandFlags.Modal)]
        public void Run()
        {
            var s = SettingsStore.Load<WallCheckSettings>(Code);
            if (SettingsDialog.Show(Code, "옹벽 안정 검토", "옹벽 제원·토질·하중으로 활동·전도·편심·지지력을 상시와 지진시(Mononobe-Okabe)로 검토합니다. 개요 검토용입니다.", s,
                new[] { new DialogAction("go", "검토 실행") }) == null) return;

            var inp = new WallCheckInput
            {
                HeightH = s.HeightH, Gamma = s.Gamma, PhiDeg = s.PhiDeg, BackslopeDeg = s.BackslopeDeg, SurchargeQ = s.SurchargeQ,
                WallWeightKN = s.WallWeightKN, BaseWidthB = s.BaseWidthB, WallCentroidX = s.WallCentroidX, WallCentroidY = s.WallCentroidY,
                FricCoefMu = s.FricCoefMu, QuKN = s.QuKN, HeelWidth = s.HeelWidth, HeelSoilHeight = s.HeelSoilHeight, SurchargeOnHeel = s.SurchargeOnHeel,
                EmbedDf = s.EmbedDf, UsePassive = s.UsePassive, FoundPhiDeg = s.FoundPhiDeg, FoundCohesion = s.FoundCohesion, FoundGamma = s.FoundGamma,
                Kh = s.Kh, SlipMin = s.SlipMin, OtMin = s.OtMin, BearingMin = s.BearingMin, OtByEccentricity = s.OtByEccentricity
            };
            if (inp.QuKN <= 0 && inp.FoundPhiDeg <= 0 && inp.FoundCohesion <= 0) { Acad.Write("\n극한 지지력 또는 기초지반 정수(φ, c)를 입력하세요."); return; }
            var rn = WallCheckMath.Evaluate(inp, false);
            var rs = inp.Kh > 0 ? WallCheckMath.Evaluate(inp, true) : null;

            Acad.Write("\n[옹벽 안정 검토]");
            Acad.Write("\n  상시 : " + rn);
            if (rs != null) Acad.Write("\n  지진시: " + rs);

            if (s.DrawTable || s.DrawSketch)
            {
                var p = Acad.GetPoint(s.DrawSketch ? "\n개략도 앞굽(저판 앞끝) 위치 지정 <건너뜀>: " : "\n검토표 위치 지정 <건너뜀>: ");
                if (p.HasValue) Draw(s, inp, rn, rs, p.Value);
            }

            if (s.SaveXlsx)
            {
                string xp = DaonCad.Civil.Section.Tables.PickSaveFile("옹벽 안정 검토(.xlsx) 저장", "Excel 파일 (*.xlsx)|*.xlsx", "옹벽안정검토.xlsx");
                if (!string.IsNullOrWhiteSpace(xp))
                {
                    var rows = WallCheckMath.ReportRows(inp, rn);
                    rows.Add(new object[] { "", "" });
                    foreach (var row in WallCheckMath.CompareRows(rn, rs)) rows.Add(new object[] { row[0] + " [상시 | 지진시]", row[1] + " | " + row[2] });
                    Acad.Write(DaonCad.Civil.Section.Tables.ToXlsx(xp, new[] { "항목", "값" }, rows, "옹벽 안정 검토") ? "\n.xlsx 저장 완료: " + xp : "\n.xlsx 저장 실패.");
                }
            }
        }

        private static void Draw(WallCheckSettings s, WallCheckInput i, WallCheckResult rn, WallCheckResult rs, Point3d o)
        {
            double k = s.UnitScale > 0 ? s.UnitScale : 1.0;
            double th = s.TextHeight > 0 ? s.TextHeight : 0.25 * k;
            double H = Math.Max(0.1, i.HeightH), B = Math.Max(0.1, i.BaseWidthB);
            double tanB = Math.Tan(i.BackslopeDeg * Math.PI / 180.0);
            Point3d P(double x, double y) => new Point3d(o.X + x * k, o.Y + y * k, o.Z);
            Point2d Q(double x, double y) => new Point2d(o.X + x * k, o.Y + y * k);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.Layer, 3);
                double tableX = 0;
                if (s.DrawSketch)
                {
                    double t = Math.Max(0.3, H * 0.1);
                    double heel = Math.Min(Math.Max(0, i.HeelWidth), B * 0.8);
                    Acad.AddPolyline(tr, new[] { Q(0, 0), Q(B, 0), Q(B, t), Q(0, t), Q(0, 0) }, s.Layer);           // 저판
                    if (heel > 0)
                    {
                        double sw = Math.Max(0.3, H * 0.08), xb = B - heel;                                          // 역T형 개략
                        Acad.AddPolyline(tr, new[] { Q(xb - sw, t), Q(xb - sw * 0.6, H), Q(xb, H), Q(xb, t) }, s.Layer);
                    }
                    else Acad.AddPolyline(tr, new[] { Q(B * 0.15, t), Q(B * 0.6, H), Q(B, H), Q(B, t) }, s.Layer);  // 중력식 개략
                    double run = Math.Max(H, 2.0);
                    Acad.AddLine(tr, P(B, H), P(B + run, H + tanB * run), s.Layer);                                 // 뒷채움 지표
                    // 상시 토압 분포도와 합력
                    double pTop = rn.Ka * i.SurchargeQ, pBot = pTop + rn.Ka * i.Gamma * H;
                    double ps = pBot > 1e-9 ? H * 0.4 / pBot : 1.0;
                    Acad.AddPolyline(tr, new[] { Q(B, H), Q(B + pTop * ps, H), Q(B + pBot * ps, 0), Q(B, 0) }, s.Layer);
                    double ya = rn.PaHeightM;
                    Acad.AddLine(tr, P(B + pBot * ps + H * 0.2, ya), P(B, ya), s.Layer);
                    Acad.AddText(tr, P(B + pBot * ps + H * 0.2, ya), th, $" Pa={rn.PaKN:0.0}kN/m (y={ya:0.00}m)", s.Layer);
                    double xr = B / 2.0 - rn.EccentricityM;                                                          // 합력 위치
                    Acad.AddLine(tr, P(xr, -0.05 * H), P(xr, -0.2 * H), s.Layer);
                    Acad.AddText(tr, P(xr, -0.22 * H), th, $"R  e={rn.EccentricityM:0.000}m", s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop);
                    Acad.AddText(tr, P(B / 2, -0.22 * H - th * 2.0 / k), th, $"B={B:0.00}m  H={H:0.00}m", s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop);
                    tableX = (B + run + 1.0) * k;
                }
                if (s.DrawTable)
                {
                    var top = new Point3d(o.X + tableX, o.Y + H * k, o.Z);
                    Acad.AddText(tr, new Point3d(top.X, top.Y + th * 1.5, top.Z), th * 1.3, "옹벽 안정 검토 (개요)", s.Layer);
                    DaonCad.Civil.Section.Tables.Draw(tr, top, new[] { "항목", "상시", rs != null ? $"지진시 (kh={i.Kh:0.###})" : "지진시" },
                        WallCheckMath.CompareRows(rn, rs), th, s.Layer);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace DaonCad.Core
{
    /// <summary>
    /// 산지전용 평균경사도·급경사 허가기준의 시·도 조례별 완화 규정 DB (공용).
    /// 다온CAD(Civil 토목·지형)와 다온PV 모두 이 단일 소스를 참조한다.
    /// 근거: 산지관리법 시행령 별표4(2025.1.7 개정·시행, 대통령령 제35189호) + 시·도 위임 조례.
    /// </summary>
    public sealed class SlopeReliefRule
    {
        public string Region;          // 시·도 (전국 기본 포함)
        public string Scope;           // 적용대상 (전체/인구감소지역/인구감소 외/특정시군)
        public double AvgLimitDeg;     // 평균경사도 상한(°)
        public double AreaLimitDeg;    // 100㎡ 분할 시 급경사 판정 기준 각도(°)
        public double AreaLimitPct;    // 급경사지 면적 상한(%)
        public double ElevationLimitPct; // 표고 상한(%, 기본 50) — 0이면 비대상
        public double WoodStockPct;    // 입목축적 상한(%, 기본 150)
        public string Basis;           // 근거(조례·시행령 조문)
        public string Note;            // 비고
        public string Label => $"{Region} · {Scope} — 평균 {AvgLimitDeg}° / {AreaLimitDeg}°÷{AreaLimitPct}%" +
            (ElevationLimitPct > 0 ? $" / 표고{ElevationLimitPct:0}" : "") + $"%";
    }

    /// <summary>산지전용 평균경사도 허가기준 완화 카탈로그.</summary>
    public static class SlopeReliefCatalog
    {
        public static readonly SlopeReliefRule National = new SlopeReliefRule
        {
            Region = "전국", Scope = "기본",
            AvgLimitDeg = 25.0, AreaLimitDeg = 25.0, AreaLimitPct = 40.0,
            ElevationLimitPct = 50.0, WoodStockPct = 150.0,
            Basis = "산지관리법 시행령 별표4 제2호다목1)",
            Note = "스키장 35°는 별도"
        };

        public static readonly SlopeReliefRule Relief10 = new SlopeReliefRule
        {
            Region = "전국", Scope = "위원회 심의 10% 완화",
            AvgLimitDeg = 27.5, AreaLimitDeg = 25.0, AreaLimitPct = 50.0,
            ElevationLimitPct = 50.0, WoodStockPct = 150.0,
            Basis = "시행령 별표4 비고(지형여건 불리) 10%완화",
            Note = "타당성조사 후 지방/중앙위원회 심의"
        };

        // 시·도 위임 조례(2025 개정령에 따른 조례 제·개정) — 완화(10~20%) 및 강화(김포 18°) 함께 추적
        public static readonly IReadOnlyList<SlopeReliefRule> Regional = new List<SlopeReliefRule>
        {
            new SlopeReliefRule{ Region="강원특별자치도", Scope="인구감소지역(태백·삼척·홍천·횡성·영월·평창·정선·철원·화천·양구·고성·양양)",
                AvgLimitDeg=30.0, AreaLimitDeg=30.0, AreaLimitPct=40.0, ElevationLimitPct=60.0, WoodStockPct=180.0,
                Basis="강원특별자치도 산지전용허가 기준 조례(2025.8 시행) 별표1",
                Note="인구감소지역 최대 20% 완화" },
            new SlopeReliefRule{ Region="강원특별자치도", Scope="인구감소 외(춘천·원주·강릉·동해·속초·인제)",
                AvgLimitDeg=27.5, AreaLimitDeg=27.5, AreaLimitPct=40.0, ElevationLimitPct=55.0, WoodStockPct=165.0,
                Basis="강원특별자치도 산지전용허가 기준 조례(2025.8 시행) 별표1",
                Note="10% 완화" },
            new SlopeReliefRule{ Region="경상북도 영주시", Scope="인구감소지역(시 전체)",
                AvgLimitDeg=30.0, AreaLimitDeg=30.0, AreaLimitPct=40.0, ElevationLimitPct=60.0, WoodStockPct=180.0,
                Basis="영주시 산지전용허가기준 조례(2026 의결) — 시행령 별표4 비고 20%완화",
                Note="인구감소지역 25°→30°" },
            new SlopeReliefRule{ Region="경기도 김포시", Scope="시 전체(엄격)",
                AvgLimitDeg=18.0, AreaLimitDeg=18.0, AreaLimitPct=40.0, ElevationLimitPct=0, WoodStockPct=0,
                Basis="김포시 산지전용허가기준 조례(2025.9 의결) 별표1 — 강화형",
                Note="시행령보다 강화(25°→18°), 시군별 확인 요망" },
        };

        /// <summary>시·도명(또는 특시군) 일부로 완화 기준을 찾는다. 없으면 기본(전국 25°)을 반환.</summary>
        public static SlopeReliefRule Find(string region)
        {
            if (!string.IsNullOrWhiteSpace(region))
                foreach (var r in Regional)
                    if (r.Region.IndexOf(region, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        r.Scope.IndexOf(region, StringComparison.OrdinalIgnoreCase) >= 0)
                        return r;
            return National;
        }

        public static IEnumerable<SlopeReliefRule> All => new[] { National, Relief10 }.Concat(Regional);
    }

    /// <summary>
    /// 평균경사도 결과를 완화 기준에 대해 평가한다.
    /// avgSlopeDeg: 가중평균경사도(°), over25Pct: 100㎡분할 급경사(25°이상) 면적 비율(%)
    /// </summary>
    public static class SlopeReliefJudge
    {
        public static string Evaluate(double avgSlopeDeg, double over25Pct, SlopeReliefRule rule)
        {
            if (rule == null) return "데이터 부족";
            if (avgSlopeDeg <= rule.AvgLimitDeg && over25Pct <= rule.AreaLimitPct)
                return "적합";
            if (avgSlopeDeg <= SlopeReliefCatalog.National.AvgLimitDeg && over25Pct <= SlopeReliefCatalog.National.AreaLimitPct)
                return "기본 기준(전국 25°/40%)은 충족";
            return "기준 미충족(완화 초과)";
        }
    }
}

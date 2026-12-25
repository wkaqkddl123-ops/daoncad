using System;
using System.Globalization;
using System.IO;

namespace DaonCad.Civil.Draw
{
    /// <summary>
    /// 하천표준도/암거 등 표준도 제원DB(CSV) 조회 — 순수 로직(AutoCAD 비의존, 테스트 가능).
    /// CSV 열: 관종,관경mm,두께mm  (헤더행 허용, #주석 허용). 필요 시 열 추가 확장.
    /// 파일이 없거나 규격이 없으면 false(기존 수동값 유지 — 안전).
    /// </summary>
    public static class CvPipeStdCatalog
    {
        /// <summary>CSV에서 (관종, 관경mm)에 해당하는 관 두께(m)를 찾는다.</summary>
        public static bool TryGetWallThickM(string csvPath, string pipeKind, double diaMm, out double thickM)
        {
            thickM = 0;
            if (string.IsNullOrWhiteSpace(csvPath) || !File.Exists(csvPath)) return false;
            var ci = CultureInfo.InvariantCulture;
            foreach (var raw in File.ReadAllLines(csvPath))
            {
                var line = (raw ?? "").Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var p = line.Split(',', ';', '\t');
                if (p.Length < 3) continue;
                var kind = p[0].Trim();
                if (kind.Equals("관종", StringComparison.OrdinalIgnoreCase) ||
                    kind.Equals("pipe", StringComparison.OrdinalIgnoreCase)) continue; // 헤더
                if (!double.TryParse(p[1].Trim(), NumberStyles.Any, ci, out var dia)) continue;
                if (!double.TryParse(p[2].Trim(), NumberStyles.Any, ci, out var tmm)) continue;
                if (Math.Abs(dia - diaMm) < 0.5 && kind.Equals(pipeKind ?? "", StringComparison.OrdinalIgnoreCase))
                {
                    thickM = tmm / 1000.0;
                    return true;
                }
            }
            return false;
        }
    }
}

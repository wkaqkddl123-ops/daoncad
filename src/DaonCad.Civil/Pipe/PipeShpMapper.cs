using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace DaonCad.Civil.Pipe
{
    /// <summary>
    /// 국토부 지하시설물 표준 SHP(SWL_PIPS, SWL_MANH 등) 필드 자동 매핑 및 해석기
    /// </summary>
    public static class PipeShpMapper
    {
        public sealed class ShpFieldMapping
        {
            public string PipeIdField { get; set; } = "PIPE_ID";
            public string FromMhField { get; set; } = "FROM_MH";
            public string ToMhField { get; set; } = "TO_MH";
            public string DiameterField { get; set; } = "DIAMETER";
            public string MaterialField { get; set; } = "MATERIAL";
            public string StartInvField { get; set; } = "START_INV";
            public string EndInvField { get; set; } = "END_INV";

            public string MhIdField { get; set; } = "MH_ID";
            public string GroundElField { get; set; } = "GROUND_EL";
            public string InvertElField { get; set; } = "INVERT_EL";
            public string DepthField { get; set; } = "DEPTH";
        }

        public static ShpFieldMapping AutoDetectFields(IEnumerable<string> availableFields)
        {
            var mapping = new ShpFieldMapping();
            var fields = availableFields.Select(f => f.Trim().ToUpperInvariant()).ToList();

            foreach (var f in fields)
            {
                if (f.Contains("PIPE") && (f.Contains("ID") || f.Contains("NUM") || f.Contains("NO"))) mapping.PipeIdField = f;
                else if (f.Contains("FROM") || f.Contains("UP_MH") || f.Contains("시점")) mapping.FromMhField = f;
                else if (f.Contains("TO") || f.Contains("DOWN_MH") || f.Contains("종점")) mapping.ToMhField = f;
                else if (f.Contains("DIA") || f.Contains("CALIBER") || f.Contains("구경") || f.Contains("관경")) mapping.DiameterField = f;
                else if (f.Contains("MAT") || f.Contains("관종") || f.Contains("재질")) mapping.MaterialField = f;
                else if (f.Contains("INV1") || f.Contains("START_INV") || f.Contains("BEG_INV")) mapping.StartInvField = f;
                else if (f.Contains("INV2") || f.Contains("END_INV")) mapping.EndInvField = f;
                else if (f.Contains("MANH") || f.Contains("MH_ID") || f.Contains("맨홀")) mapping.MhIdField = f;
                else if (f.Contains("GL") || f.Contains("GROUND")) mapping.GroundElField = f;
                else if (f.Contains("IL") || f.Contains("INVERT")) mapping.InvertElField = f;
            }

            return mapping;
        }

        public static PipeRecord ConvertToPipeRecord(Dictionary<string, string> attributes, ShpFieldMapping mapping, int rowNo)
        {
            string GetVal(string key) => attributes.TryGetValue(key.ToUpperInvariant(), out var v) ? v : "";
            double? GetNum(string key) => double.TryParse(GetVal(key), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : (double?)null;

            return new PipeRecord
            {
                Row = rowNo,
                PipeId = GetVal(mapping.PipeIdField),
                StartMh = GetVal(mapping.FromMhField),
                EndMh = GetVal(mapping.ToMhField),
                DiameterMm = GetNum(mapping.DiameterField),
                Material = GetVal(mapping.MaterialField),
                StartInvert = GetNum(mapping.StartInvField) ?? 0.0,
                EndInvert = GetNum(mapping.EndInvField) ?? 0.0
            };
        }
    }
}

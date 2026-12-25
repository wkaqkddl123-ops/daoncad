using System;
using System.Collections.Generic;
using System.Linq;

namespace DaonCad.Civil.Section
{
    /// <summary>종단 밴드표의 개별 행 정의</summary>
    public sealed class ProfileBandRow
    {
        public string Title { get; set; } = "";        // 측점, 지반고, 계획고, 절토고, 성토고, 관저고, 구배, 관경, 맨홀번호 등
        public double RowHeight { get; set; } = 10.0;
        public string Layer { get; set; } = "DC-종단-표";
        public short Color { get; set; } = 7;
        public double TextHeight { get; set; } = 2.5;
        public string BlockName { get; set; } = "";    // 속성 블록 스킨 사용 시 블록명
        public string AttributeTag { get; set; } = ""; // 속성 태그
    }

    /// <summary>회사/발주처별 종단 테이블 스킨 정의 (.NET Framework 4.8 / .NET 8 / 10 전 플랫폼 호환)</summary>
    public sealed class ProfileTableSkin
    {
        public string SkinName { get; set; } = "한국도로공사_표준스킨";
        public string Version { get; set; } = "1.0";
        public double HeaderWidth { get; set; } = 35.0;
        public double ColumnWidth { get; set; } = 20.0;
        public double TextScale { get; set; } = 1.0;
        public List<ProfileBandRow> Bands { get; set; } = new List<ProfileBandRow>();

        public static ProfileTableSkin CreateDefaultCivilSkin()
        {
            return new ProfileTableSkin
            {
                SkinName = "국토부_도로토목_표준스킨",
                Bands = new List<ProfileBandRow>
                {
                    new ProfileBandRow { Title = "측점 (STA)", RowHeight = 10.0, TextHeight = 2.5 },
                    new ProfileBandRow { Title = "지반고 (GH)", RowHeight = 12.0, TextHeight = 2.5 },
                    new ProfileBandRow { Title = "계획고 (PH)", RowHeight = 12.0, TextHeight = 2.5 },
                    new ProfileBandRow { Title = "절·성토고", RowHeight = 10.0, TextHeight = 2.0 },
                    new ProfileBandRow { Title = "구배 및 곡선", RowHeight = 15.0, TextHeight = 2.5 }
                }
            };
        }

        public static ProfileTableSkin CreatePipeDrainSkin()
        {
            return new ProfileTableSkin
            {
                SkinName = "환경부_하수관로_표준스킨",
                Bands = new List<ProfileBandRow>
                {
                    new ProfileBandRow { Title = "맨홀 번호", RowHeight = 10.0, TextHeight = 2.5 },
                    new ProfileBandRow { Title = "맨홀 지반고", RowHeight = 12.0, TextHeight = 2.5 },
                    new ProfileBandRow { Title = "관저고 (Invert)", RowHeight = 12.0, TextHeight = 2.5 },
                    new ProfileBandRow { Title = "굴착 심도 (H)", RowHeight = 10.0, TextHeight = 2.0 },
                    new ProfileBandRow { Title = "관경 및 관종", RowHeight = 12.0, TextHeight = 2.5 },
                    new ProfileBandRow { Title = "구배 / 유량", RowHeight = 15.0, TextHeight = 2.5 }
                }
            };
        }

        public string ToJson()
        {
#if NET48
            return new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(this);
#else
            return System.Text.Json.JsonSerializer.Serialize(this, new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
#endif
        }

        public static ProfileTableSkin FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new FormatException("종단 서식이 비어 있습니다.");
            ProfileTableSkin skin;
            try
            {
                json = json.TrimStart('\uFEFF');
#if NET48
                skin = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<ProfileTableSkin>(json);
            }
            catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is FormatException || e is OverflowException)
#else
                skin = System.Text.Json.JsonSerializer.Deserialize<ProfileTableSkin>(json);
            }
            catch (System.Text.Json.JsonException e)
#endif
            { throw new FormatException("종단 서식 JSON을 읽지 못했습니다.", e); }
            bool Valid(double x) => x > 0 && !double.IsInfinity(x);
            if (skin == null || skin.Bands == null || skin.Bands.Count == 0 || !Valid(skin.HeaderWidth)
                || !Valid(skin.ColumnWidth) || !Valid(skin.TextScale) || skin.Bands.Any(b => b == null ||
                    string.IsNullOrWhiteSpace(b.Title) || !Valid(b.RowHeight) || !Valid(b.TextHeight)))
                throw new FormatException("종단 서식의 행 제목, 폭, 높이와 문자 축척을 확인하세요.");
            return skin;
        }
    }
}

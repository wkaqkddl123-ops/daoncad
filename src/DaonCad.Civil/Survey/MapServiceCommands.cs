using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.MapServiceCommands))]

namespace DaonCad.Civil.Survey
{
    /// <summary>사용자(커스텀) 지도서비스 설정.</summary>
    public sealed class MapServiceSettings
    {
        [Setting("사용자 지도서비스 사용", "서비스")]
        public bool Active { get; set; }

        [Setting("서비스 이름", "서비스")]
        public string Name { get; set; } = "내 지도";

        [Setting("종류", "서비스", Radio = true, Tip = "XYZ/TMS: 슬라이스 타일 · WMS: GetMap")]
        public TileMapEngine.CustomMapKind Kind { get; set; } = TileMapEngine.CustomMapKind.Xyz;

        [Setting("URL 템플릿", "서비스", Tip = "XYZ: https://서버/{z}/{x}/{y}.png · WMS: https://서버?bbox={bbox}&width={width}&height={height}&{key}")]
        public string Url { get; set; } = "";

        [Setting("API 키 (필요시)", "서비스")]
        public string ApiKey { get; set; } = "";
    }

    /// <summary>
    /// 사용자(커스텀) 지도서비스 등록·활성화 (TILEMAPSRV).
    /// WMS/WMTS/TMS/XYZ URL 템플릿을 등록하고, 활성화하면 타일 URL이 우선 사용된다.
    /// (기본 VWorld/Esri/OSM 고정 공급자에 사용자 정의 지도서비스를 얹는 방식)
    /// </summary>
    public sealed class MapServiceCommands
    {
        [CommandMethod("DAONCAD", "TILEMAPSRV", CommandFlags.Modal)]
        public void Run()
        {
            const string code = "TILEMAPSRV";
            var s = SettingsStore.Load<MapServiceSettings>(code);
            string info = Describe(s);

            while (true)
            {
                var key = SettingsDialog.Show(code, "사용자 지도서비스",
                    "WMS/WMTS/TMS/XYZ URL 템플릿을 등록·활성화합니다. 활성화하면 타일 배경이 등록한 서비스로 그려집니다.",
                    s, new[] { new DialogAction("GO", "저장·활성화"), new DialogAction("OFF", "상태만 조회") }, info);
                if (key == null) return;

                SettingsStore.Save(code, s);
                if (key == "GO")
                {
                    TileMapEngine.SetActiveCustom(s.Active, s);
                    if (s.Active && string.IsNullOrWhiteSpace(s.Url))
                        Acad.Write("\n[경고] URL이 비어 있습니다. '사용'을 꺼두거나 URL을 입력하세요.");
                    else
                        Acad.Write(s.Active
                            ? "\n사용자 지도서비스가 활성화되었습니다: " + (s.Name ?? "") + (s.Kind == TileMapEngine.CustomMapKind.Wms ? " (WMS)" : " (XYZ)")
                            : "\n사용자 지도서비스를 비활성화했습니다 (기본 공급자 사용).");
                    return;
                }
                info = Describe(s);
            }
        }

        private static string Describe(MapServiceSettings s)
        {
            if (s == null || string.IsNullOrWhiteSpace(s.Name) && string.IsNullOrWhiteSpace(s.Url))
                return "등록된 사용자 지도서비스가 없습니다. 아래에서 등록하세요.";
            return (s.Active ? "● 활성 " : "○ 비활성 ") + $"'{s.Name}' ({ (s.Kind == TileMapEngine.CustomMapKind.Wms ? "WMS" : "XYZ") })\n" + s.Url;
        }
    }
}

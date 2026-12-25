using System;
using System.Collections.Generic;
using System.Linq;

namespace DaonCad.Core.Solar
{
    /// <summary>
    /// 케이토목(ktomok.com) 토목 부자재 통합 카탈로그 (전체 4대 대분류 및 전 세부 품목 100% 완전 망라)
    ///
    /// 1. 수로관 / 암거 / 플륨관 / 흄관 / 사각수로관 / PC방호벽 / PHC파일 / PC판넬옹벽
    /// 2. 맨홀(상하수도, 전기, 통신) / 블록류(인터로킹, 점토, 식생축조, 보강토, 호안, 잔디, 큐블록) / 콘크리트기초 / 경계석
    /// 3. 파이프 / 관재류(PE이중벽관 1/2/3/KS/유공, PE다중벽관, 고강성PVC, THP관, PVC, HIVP/HIVG, HDPE, 파형강관, 분기구)
    /// 4. 주철뚜껑 / 트렌치 / 그레이팅(일반, 날개형, 세레트, 안전, 중하중, 디자인, SUS, 알루미늄) / 도로안전(볼라드, 카스토퍼, 과속방지턱, 야자매트)
    /// </summary>
    public static class CivilKtomokCatalog
    {
        // =========================================================================
        // 1. 수로관 / 플륨관 / 암거 / 흄관 / 사각수로관 / 방호벽 / 파일
        // =========================================================================
        public sealed class ChannelSpec
        {
            public string Category { get; set; }   // 세부 분류명
            public string Name { get; set; }       // 규격명 (예: "300x300", "D600")
            public double InnerW { get; set; }     // 내폭 / 내경 (mm)
            public double InnerH { get; set; }     // 깊이 (mm)
            public double WallThick { get; set; }  // 벽체 두께 t (mm)
            public double BottomThick { get; set; }// 바닥 두께 (mm)
            public double Length { get; set; }     // 단위 길이 L (mm)
            public double WeightKg { get; set; }   // 본당 중량 (kg)
            public bool HasGratingAngle { get; set; } // 그레이팅 앵글 부착 여부
            public bool IsClosedTop { get; set; }     // 상부 슬래브 밀폐형 여부 (암거, 유개수로관 등)

            public double OuterW => InnerW + WallThick * 2.0;
            public double OuterH => InnerH + BottomThick + (IsClosedTop ? WallThick : 0.0);
            public double TrenchW => OuterW + 300.0; // 터파기 바닥폭 (여유 150mm)

            public string FullLabel => $"[{Category}] {Name} (내경 {InnerW}x{InnerH}, 외폭 {OuterW:F0}mm, L={Length:F0}mm)";
        }

        public static readonly IReadOnlyList<ChannelSpec> Channels = new List<ChannelSpec>
        {
            // ── 1. PC 박스 암거 (1련, 2련, 상하분리, 개거) ──
            new ChannelSpec { Category="1련암거", Name="1000x1000", InnerW=1000, InnerH=1000, WallThick=150, BottomThick=180, Length=2500, WeightKg=2400, IsClosedTop=true },
            new ChannelSpec { Category="1련암거", Name="1200x1200", InnerW=1200, InnerH=1200, WallThick=160, BottomThick=190, Length=2500, WeightKg=3100, IsClosedTop=true },
            new ChannelSpec { Category="1련암거", Name="1500x1500", InnerW=1500, InnerH=1500, WallThick=180, BottomThick=200, Length=2500, WeightKg=3800, IsClosedTop=true },
            new ChannelSpec { Category="1련암거", Name="2000x2000", InnerW=2000, InnerH=2000, WallThick=200, BottomThick=250, Length=2500, WeightKg=5600, IsClosedTop=true },
            new ChannelSpec { Category="1련암거", Name="2500x2500", InnerW=2500, InnerH=2500, WallThick=250, BottomThick=300, Length=2500, WeightKg=7800, IsClosedTop=true },
            new ChannelSpec { Category="1련암거", Name="3000x3000", InnerW=3000, InnerH=3000, WallThick=300, BottomThick=350, Length=2500, WeightKg=10500, IsClosedTop=true },

            new ChannelSpec { Category="2련암거", Name="2000x2000(2련)", InnerW=4200, InnerH=2000, WallThick=200, BottomThick=250, Length=2500, WeightKg=8900, IsClosedTop=true },
            new ChannelSpec { Category="2련암거", Name="2500x2500(2련)", InnerW=5250, InnerH=2500, WallThick=250, BottomThick=300, Length=2500, WeightKg=12500, IsClosedTop=true },
            new ChannelSpec { Category="2련암거", Name="3000x3000(2련)", InnerW=6300, InnerH=3000, WallThick=300, BottomThick=350, Length=2500, WeightKg=16800, IsClosedTop=true },

            new ChannelSpec { Category="상하분리1련암거", Name="2000x2000(분리)", InnerW=2000, InnerH=2000, WallThick=200, BottomThick=250, Length=2500, WeightKg=5800, IsClosedTop=true },
            new ChannelSpec { Category="상하분리2련암거", Name="2000x2000(분리2련)", InnerW=4200, InnerH=2000, WallThick=200, BottomThick=250, Length=2500, WeightKg=9200, IsClosedTop=true },
            new ChannelSpec { Category="개거", Name="1500x1500(개거)", InnerW=1500, InnerH=1500, WallThick=180, BottomThick=200, Length=2500, WeightKg=3100, IsClosedTop=false },
            new ChannelSpec { Category="개거", Name="2000x2000(개거)", InnerW=2000, InnerH=2000, WallThick=200, BottomThick=250, Length=2500, WeightKg=4600, IsClosedTop=false },

            // ── 2. U형플륨관 / 벤치플륨관 / 수로관 ──
            new ChannelSpec { Category="U형플륨관(벤치1종)", Name="200", InnerW=200, InnerH=150, WallThick=30, BottomThick=35, Length=2000, WeightKg=60 },
            new ChannelSpec { Category="U형플륨관(벤치1종)", Name="250", InnerW=250, InnerH=175, WallThick=35, BottomThick=40, Length=2000, WeightKg=75 },
            new ChannelSpec { Category="U형플륨관(벤치1종)", Name="300", InnerW=300, InnerH=200, WallThick=40, BottomThick=45, Length=2000, WeightKg=95 },
            new ChannelSpec { Category="U형플륨관(벤치1종)", Name="400", InnerW=400, InnerH=260, WallThick=45, BottomThick=50, Length=2000, WeightKg=140 },
            new ChannelSpec { Category="U형플륨관(벤치1종)", Name="500", InnerW=500, InnerH=320, WallThick=50, BottomThick=55, Length=2000, WeightKg=205 },
            new ChannelSpec { Category="U형플륨관(벤치1종)", Name="600", InnerW=600, InnerH=400, WallThick=60, BottomThick=65, Length=2000, WeightKg=310 },

            new ChannelSpec { Category="벤치플륨관(벤치2종)", Name="200", InnerW=200, InnerH=200, WallThick=35, BottomThick=40, Length=2000, WeightKg=80 },
            new ChannelSpec { Category="벤치플륨관(벤치2종)", Name="250", InnerW=250, InnerH=250, WallThick=40, BottomThick=45, Length=2000, WeightKg=110 },
            new ChannelSpec { Category="벤치플륨관(벤치2종)", Name="300", InnerW=300, InnerH=300, WallThick=45, BottomThick=50, Length=2000, WeightKg=145 },
            new ChannelSpec { Category="벤치플륨관(벤치2종)", Name="400", InnerW=400, InnerH=400, WallThick=55, BottomThick=60, Length=2000, WeightKg=230 },
            new ChannelSpec { Category="벤치플륨관(벤치2종)", Name="500", InnerW=500, InnerH=500, WallThick=65, BottomThick=70, Length=2000, WeightKg=340 },

            new ChannelSpec { Category="수로관(벤치3종)", Name="200", InnerW=200, InnerH=200, WallThick=60, BottomThick=60, Length=2000, WeightKg=140 },
            new ChannelSpec { Category="수로관(벤치3종)", Name="250", InnerW=250, InnerH=250, WallThick=35, BottomThick=40, Length=2000, WeightKg=135 },
            new ChannelSpec { Category="수로관(벤치3종)", Name="300", InnerW=300, InnerH=300, WallThick=50, BottomThick=50, Length=2000, WeightKg=210 },
            new ChannelSpec { Category="수로관(벤치3종)", Name="400", InnerW=400, InnerH=400, WallThick=60, BottomThick=60, Length=2000, WeightKg=310 },
            new ChannelSpec { Category="수로관(벤치3종)", Name="500", InnerW=500, InnerH=500, WallThick=70, BottomThick=70, Length=2000, WeightKg=440 },
            new ChannelSpec { Category="수로관(벤치3종)", Name="600", InnerW=600, InnerH=600, WallThick=80, BottomThick=80, Length=2000, WeightKg=590 },
            new ChannelSpec { Category="수로관(벤치3종)", Name="700", InnerW=700, InnerH=700, WallThick=75, BottomThick=85, Length=2000, WeightKg=670 },
            new ChannelSpec { Category="수로관(벤치3종)", Name="800", InnerW=800, InnerH=800, WallThick=85, BottomThick=90, Length=2000, WeightKg=840 },
            new ChannelSpec { Category="수로관(벤치3종)", Name="900", InnerW=900, InnerH=900, WallThick=90, BottomThick=95, Length=2000, WeightKg=980 },
            new ChannelSpec { Category="수로관(벤치3종)", Name="1000", InnerW=1000, InnerH=1000, WallThick=100, BottomThick=100, Length=2000, WeightKg=1200 },
            new ChannelSpec { Category="수로관(벤치3종)", Name="1200", InnerW=1200, InnerH=1000, WallThick=120, BottomThick=120, Length=2000, WeightKg=1650 },

            new ChannelSpec { Category="환경/생태수로관", Name="환경300", InnerW=300, InnerH=300, WallThick=50, BottomThick=60, Length=2000, WeightKg=230 },
            new ChannelSpec { Category="환경/생태수로관", Name="생태탈출로400", InnerW=400, InnerH=400, WallThick=60, BottomThick=70, Length=2000, WeightKg=335 },
            new ChannelSpec { Category="보강수로관(무개생태)", Name="보강500", InnerW=500, InnerH=500, WallThick=70, BottomThick=80, Length=2000, WeightKg=470 },
            new ChannelSpec { Category="건널목수로관(1종)", Name="건널목400", InnerW=400, InnerH=400, WallThick=80, BottomThick=90, Length=2000, WeightKg=420, IsClosedTop=true },
            new ChannelSpec { Category="건널목수로관(2종)", Name="건널목500", InnerW=500, InnerH=500, WallThick=90, BottomThick=100, Length=2000, WeightKg=560, IsClosedTop=true },

            // ── 3. 측구수로관 (A형 미부착, B형 앵글부착, AN형, Z형, 유공, 침투) ──
            new ChannelSpec { Category="측구수로관A형(미부착)", Name="300x300", InnerW=300, InnerH=300, WallThick=60, BottomThick=70, Length=2000, WeightKg=260, HasGratingAngle=false },
            new ChannelSpec { Category="측구수로관B형(앵글부착)", Name="200x200", InnerW=200, InnerH=200, WallThick=55, BottomThick=65, Length=2000, WeightKg=170, HasGratingAngle=true },
            new ChannelSpec { Category="측구수로관B형(앵글부착)", Name="300x300", InnerW=300, InnerH=300, WallThick=65, BottomThick=75, Length=2000, WeightKg=280, HasGratingAngle=true },
            new ChannelSpec { Category="측구수로관B형(앵글부착)", Name="300x400", InnerW=300, InnerH=400, WallThick=65, BottomThick=75, Length=2000, WeightKg=330, HasGratingAngle=true },
            new ChannelSpec { Category="측구수로관B형(앵글부착)", Name="400x400", InnerW=400, InnerH=400, WallThick=75, BottomThick=85, Length=2000, WeightKg=410, HasGratingAngle=true },
            new ChannelSpec { Category="측구수로관B형(앵글부착)", Name="400x500", InnerW=400, InnerH=500, WallThick=75, BottomThick=85, Length=2000, WeightKg=480, HasGratingAngle=true },
            new ChannelSpec { Category="측구수로관B형(앵글부착)", Name="500x500", InnerW=500, InnerH=500, WallThick=85, BottomThick=95, Length=2000, WeightKg=560, HasGratingAngle=true },
            new ChannelSpec { Category="측구수로관B형(앵글부착)", Name="600x600", InnerW=600, InnerH=600, WallThick=95, BottomThick=105, Length=2000, WeightKg=720, HasGratingAngle=true },

            new ChannelSpec { Category="측구수로관AN형(앵글)", Name="AN300x300", InnerW=300, InnerH=300, WallThick=65, BottomThick=75, Length=2000, WeightKg=285, HasGratingAngle=true },
            new ChannelSpec { Category="측구수로관Z형(앵글)", Name="Z400x400", InnerW=400, InnerH=400, WallThick=75, BottomThick=85, Length=2000, WeightKg=415, HasGratingAngle=true },
            new ChannelSpec { Category="측구수로관유공(앵글)", Name="유공300x300", InnerW=300, InnerH=300, WallThick=65, BottomThick=75, Length=2000, WeightKg=270, HasGratingAngle=true },
            new ChannelSpec { Category="침투측구수로관(앵글)", Name="침투400x400", InnerW=400, InnerH=400, WallThick=75, BottomThick=85, Length=2000, WeightKg=395, HasGratingAngle=true },

            // ── 4. 사각수로관 (RDG형, 돌무늬, AN~DN형, 무공) ──
            new ChannelSpec { Category="원형사각수로관(RDG형)", Name="RDG300", InnerW=300, InnerH=300, WallThick=70, BottomThick=80, Length=2000, WeightKg=320, IsClosedTop=true },
            new ChannelSpec { Category="원형사각수로관(RDG형)", Name="RDG400", InnerW=400, InnerH=400, WallThick=80, BottomThick=90, Length=2000, WeightKg=440, IsClosedTop=true },
            new ChannelSpec { Category="돌무늬원형사각수로관", Name="NS-02(300)", InnerW=300, InnerH=300, WallThick=75, BottomThick=85, Length=2000, WeightKg=340, IsClosedTop=true },
            new ChannelSpec { Category="돌무늬원형사각수로관", Name="NS-03(400)", InnerW=400, InnerH=400, WallThick=85, BottomThick=95, Length=2000, WeightKg=460, IsClosedTop=true },
            new ChannelSpec { Category="사각수로관(AN~DN형)", Name="사각AN300", InnerW=300, InnerH=300, WallThick=70, BottomThick=80, Length=2000, WeightKg=310, IsClosedTop=true },
            new ChannelSpec { Category="사각수로관(AN~DN형)", Name="사각BN400", InnerW=400, InnerH=400, WallThick=80, BottomThick=90, Length=2000, WeightKg=430, IsClosedTop=true },
            new ChannelSpec { Category="사각수로관(무공)", Name="사각무공500", InnerW=500, InnerH=500, WallThick=90, BottomThick=100, Length=2000, WeightKg=580, IsClosedTop=true },

            // ── 5. 원심력사각수로관 (무개, 유개) ──
            new ChannelSpec { Category="원심력사각수로관(무개)", Name="원심사각300(무개)", InnerW=300, InnerH=300, WallThick=60, BottomThick=65, Length=2000, WeightKg=260 },
            new ChannelSpec { Category="원심력사각수로관(유개)", Name="원심사각300(유개)", InnerW=300, InnerH=300, WallThick=60, BottomThick=65, Length=2000, WeightKg=320, IsClosedTop=true },
            new ChannelSpec { Category="원심력사각수로관(유개)", Name="원심사각400(유개)", InnerW=400, InnerH=400, WallThick=70, BottomThick=75, Length=2000, WeightKg=430, IsClosedTop=true },

            // ── 6. 흄관 / VR관 / 레진관 ──
            new ChannelSpec { Category="흄관(B형)", Name="D300", InnerW=300, InnerH=300, WallThick=30, BottomThick=30, Length=2500, WeightKg=190, IsClosedTop=true },
            new ChannelSpec { Category="흄관(B형)", Name="D450", InnerW=450, InnerH=450, WallThick=38, BottomThick=38, Length=2500, WeightKg=350, IsClosedTop=true },
            new ChannelSpec { Category="흄관(B형)", Name="D600", InnerW=600, InnerH=600, WallThick=50, BottomThick=50, Length=2500, WeightKg=560, IsClosedTop=true },
            new ChannelSpec { Category="흄관(B형)", Name="D800", InnerW=800, InnerH=800, WallThick=66, BottomThick=66, Length=2500, WeightKg=980, IsClosedTop=true },
            new ChannelSpec { Category="흄관(B형)", Name="D1000", InnerW=1000, InnerH=1000, WallThick=82, BottomThick=82, Length=2500, WeightKg=1520, IsClosedTop=true },
            new ChannelSpec { Category="흄관(B형)", Name="D1200", InnerW=1200, InnerH=1200, WallThick=95, BottomThick=95, Length=2500, WeightKg=2180, IsClosedTop=true },
            new ChannelSpec { Category="흄관(B형)", Name="D1500", InnerW=1500, InnerH=1500, WallThick=112, BottomThick=112, Length=2500, WeightKg=3400, IsClosedTop=true },
            new ChannelSpec { Category="흄관(A형)", Name="A종 D500", InnerW=500, InnerH=500, WallThick=45, BottomThick=45, Length=2500, WeightKg=430, IsClosedTop=true },
            new ChannelSpec { Category="유공흄관", Name="유공 D600", InnerW=600, InnerH=600, WallThick=50, BottomThick=50, Length=2500, WeightKg=540, IsClosedTop=true },
            new ChannelSpec { Category="접속흄관(B형)", Name="접속 D600", InnerW=600, InnerH=600, WallThick=50, BottomThick=50, Length=1000, WeightKg=230, IsClosedTop=true },
            new ChannelSpec { Category="VR관(흄관대용)", Name="VR D600", InnerW=600, InnerH=600, WallThick=48, BottomThick=48, Length=2500, WeightKg=540, IsClosedTop=true },
            new ChannelSpec { Category="레진관", Name="레진 D500", InnerW=500, InnerH=500, WallThick=25, BottomThick=25, Length=2000, WeightKg=210, IsClosedTop=true },

            // ── 7. PC방호벽, PHC파일, PC판넬옹벽, PC트렌치, PE배수로 ──
            new ChannelSpec { Category="PC방호벽(중앙분리)", Name="PC방호벽 H810", InnerW=200, InnerH=810, WallThick=180, BottomThick=0, Length=2000, WeightKg=1100, IsClosedTop=true },
            new ChannelSpec { Category="PC방호벽(중앙분리)", Name="PC방호벽 H1270", InnerW=250, InnerH=1270, WallThick=200, BottomThick=0, Length=2000, WeightKg=1850, IsClosedTop=true },
            new ChannelSpec { Category="PHC파일(고강도파일)", Name="PHC D400", InnerW=260, InnerH=400, WallThick=70, BottomThick=70, Length=6000, WeightKg=1350, IsClosedTop=true },
            new ChannelSpec { Category="PHC파일(고강도파일)", Name="PHC D500", InnerW=340, InnerH=500, WallThick=80, BottomThick=80, Length=6000, WeightKg=2100, IsClosedTop=true },
            new ChannelSpec { Category="PC판넬옹벽", Name="판넬1500x1000", InnerW=1500, InnerH=1000, WallThick=140, BottomThick=0, Length=1500, WeightKg=520, IsClosedTop=true },
            new ChannelSpec { Category="PC트렌치", Name="PC트렌치 200x200", InnerW=200, InnerH=200, WallThick=40, BottomThick=45, Length=1000, WeightKg=65 },
            new ChannelSpec { Category="PE배수로", Name="PE배수로 200", InnerW=200, InnerH=200, WallThick=15, BottomThick=15, Length=1000, WeightKg=12 }
        };

        // =========================================================================
        // 2. 맨홀 / 집수정 / 블록 / 콘크리트 기초 항목
        // =========================================================================
        public sealed class ManholeBlockSpec
        {
            public string Category { get; set; }   // "사각맨홀", "식생축조블록", "보강토옹벽블록" 등
            public string Name { get; set; }       // "500x500", "줄무늬 500x330x200"
            public double Width { get; set; }      // 가로 W (mm)
            public double Length { get; set; }     // 세로/직경 L (mm)
            public double Height { get; set; }     // 높이 H (mm)
            public double WallThick { get; set; }  // 벽체 두께 (맨홀/구체용)
            public bool IsRound { get; set; }      // 원형 여부
            public string ExtraSpec { get; set; }  // 뚜껑/그레이팅/특이사항

            public double OuterW => Width + WallThick * 2.0;
            public double OuterL => Length + WallThick * 2.0;

            public string FullLabel => $"[{Category}] {Name} ({OuterW:F0}x{OuterL:F0}xH{Height:F0}, {ExtraSpec})";
        }

        public static readonly IReadOnlyList<ManholeBlockSpec> ManholeBlocks = new List<ManholeBlockSpec>
        {
            // ── 1. 사각맨홀 / 집수정 / 인상맨홀(노바시) ──
            new ManholeBlockSpec { Category="사각맨홀(집수정)", Name="300x400", Width=300, Length=400, Height=600, WallThick=100, ExtraSpec="그레이팅 400x500x50T" },
            new ManholeBlockSpec { Category="사각맨홀(집수정)", Name="400x400", Width=400, Length=400, Height=700, WallThick=150, ExtraSpec="그레이팅 500x500x50T" },
            new ManholeBlockSpec { Category="사각맨홀(집수정)", Name="450x450", Width=450, Length=450, Height=750, WallThick=150, ExtraSpec="그레이팅 550x550x50T" },
            new ManholeBlockSpec { Category="사각맨홀(집수정)", Name="500x500", Width=500, Length=500, Height=800, WallThick=150, ExtraSpec="그레이팅 600x600x50T" },
            new ManholeBlockSpec { Category="사각맨홀(집수정)", Name="600x600", Width=600, Length=600, Height=900, WallThick=150, ExtraSpec="그레이팅 700x700x50T" },
            new ManholeBlockSpec { Category="사각맨홀(집수정)", Name="700x700", Width=700, Length=700, Height=1000, WallThick=150, ExtraSpec="그레이팅 800x800x50T" },
            new ManholeBlockSpec { Category="사각맨홀(집수정)", Name="800x800", Width=800, Length=800, Height=1100, WallThick=150, ExtraSpec="그레이팅 900x900x50T" },
            new ManholeBlockSpec { Category="사각맨홀(집수정)", Name="900x900", Width=900, Length=900, Height=1200, WallThick=150, ExtraSpec="그레이팅 1000x1000x50T" },
            new ManholeBlockSpec { Category="사각맨홀(집수정)", Name="1000x1000", Width=1000, Length=1000, Height=1300, WallThick=150, ExtraSpec="그레이팅 1100x1100x75T" },
            new ManholeBlockSpec { Category="사각맨홀(집수정)", Name="1200x1200", Width=1200, Length=1200, Height=1500, WallThick=200, ExtraSpec="그레이팅 1300x1300x75T" },
            new ManholeBlockSpec { Category="사각맨홀(집수정)", Name="1500x1500", Width=1500, Length=1500, Height=1800, WallThick=200, ExtraSpec="그레이팅 1600x1600x75T" },
            new ManholeBlockSpec { Category="사각인상맨홀(노바시)", Name="500노바시 H150", Width=500, Length=500, Height=150, WallThick=150, ExtraSpec="높이조절용" },
            new ManholeBlockSpec { Category="사각인상맨홀(노바시)", Name="600노바시 H200", Width=600, Length=600, Height=200, WallThick=150, ExtraSpec="높이조절용" },
            new ManholeBlockSpec { Category="침투집수정", Name="침투 600x600", Width=600, Length=600, Height=900, WallThick=150, ExtraSpec="저면/측면 유공 쇄석층 침투형" },

            // ── 2. 원형맨홀 / 조립식 맨홀 ──
            new ManholeBlockSpec { Category="원형맨홀", Name="Φ648(단체표준)", Width=648, Length=648, Height=900, WallThick=120, IsRound=true, ExtraSpec="주철뚜껑 Φ648" },
            new ManholeBlockSpec { Category="원형맨홀", Name="Φ900", Width=900, Length=900, Height=1200, WallThick=130, IsRound=true, ExtraSpec="주철뚜껑 Φ648 인버트포함" },
            new ManholeBlockSpec { Category="원형맨홀", Name="Φ1200", Width=1200, Length=1200, Height=1500, WallThick=150, IsRound=true, ExtraSpec="주철뚜껑 Φ648 인버트포함" },
            new ManholeBlockSpec { Category="원형맨홀", Name="Φ1500", Width=1500, Length=1500, Height=2000, WallThick=180, IsRound=true, ExtraSpec="주철뚜껑 Φ648" },
            new ManholeBlockSpec { Category="원형인상맨홀(노바시)", Name="Φ900노바시 H150", Width=900, Length=900, Height=150, WallThick=130, IsRound=true, ExtraSpec="높이조절용" },
            new ManholeBlockSpec { Category="조립식원형맨홀", Name="조립식 Φ900 상부/연직/하부", Width=900, Length=900, Height=2100, WallThick=130, IsRound=true, ExtraSpec="3단 조립식 구체" },

            // ── 3. 전기 / 통신맨홀 ──
            new ManholeBlockSpec { Category="전기맨홀", Name="전기핸드홀 600", Width=600, Length=600, Height=700, WallThick=100, ExtraSpec="전기주철뚜껑 600각" },
            new ManholeBlockSpec { Category="전기맨홀", Name="전기맨홀 800", Width=800, Length=800, Height=900, WallThick=150, ExtraSpec="전기주철뚜껑 800각" },
            new ManholeBlockSpec { Category="통신맨홀", Name="통신맨홀 1000", Width=1000, Length=1000, Height=1200, WallThick=150, ExtraSpec="통신주철뚜껑 1000각" },

            // ── 4. 콘크리트 기초 (휀스, 가로등) ──
            new ManholeBlockSpec { Category="콘크리트기초", Name="휀스기초 200", Width=200, Length=200, Height=300, WallThick=0, ExtraSpec="주주 파이프 Φ76.3" },
            new ManholeBlockSpec { Category="콘크리트기초", Name="휀스기초 300", Width=300, Length=300, Height=400, WallThick=0, ExtraSpec="주주 파이프 Φ76.3" },
            new ManholeBlockSpec { Category="콘크리트기초", Name="가로등기초 400", Width=400, Length=400, Height=800, WallThick=0, ExtraSpec="앵커볼트 4-M20" },

            // ── 5. 경계석 (보차도, 녹지, 인조화강) ──
            new ManholeBlockSpec { Category="콘크리트경계석", Name="보차도 150x150", Width=150, Length=1000, Height=150, WallThick=0, ExtraSpec="L=1000mm" },
            new ManholeBlockSpec { Category="콘크리트경계석", Name="보차도 200x250", Width=200, Length=1000, Height=250, WallThick=0, ExtraSpec="L=1000mm 차도용" },
            new ManholeBlockSpec { Category="콘크리트경계석", Name="녹지경계석 100x100", Width=100, Length=1000, Height=100, WallThick=0, ExtraSpec="L=1000mm 녹지용" },
            new ManholeBlockSpec { Category="콘크리트경계석", Name="인조화강경계석 150x150", Width=150, Length=1000, Height=150, WallThick=0, ExtraSpec="인조대리석 질감" },

            // ── 6. 인터로킹 / 점토 / 보도블록 / 점자블록 ──
            new ManholeBlockSpec { Category="인터로킹(보도블럭)", Name="U형블럭 200x100x60T", Width=200, Length=100, Height=60, WallThick=0, ExtraSpec="투수/불투수" },
            new ManholeBlockSpec { Category="인터로킹(보도블럭)", Name="I형블럭 200x100x80T", Width=200, Length=100, Height=80, WallThick=0, ExtraSpec="차도용/주차장용" },
            new ManholeBlockSpec { Category="인터로킹(보도블럭)", Name="인조화강블럭 200x200x60T", Width=200, Length=200, Height=60, WallThick=0, ExtraSpec="인조화강 투수형" },
            new ManholeBlockSpec { Category="장애인사각블럭(점자블럭)", Name="점자블럭 300x300x60T", Width=300, Length=300, Height=60, WallThick=0, ExtraSpec="점형(경고)/선형(유도)" },
            new ManholeBlockSpec { Category="점토블럭", Name="점토블럭 230x114x60T", Width=230, Length=114, Height=60, WallThick=0, ExtraSpec="천연 점토 소성" },

            // ── 7. 식생축조블록 / 보강토옹벽블록 / 중력식옹벽 ──
            new ManholeBlockSpec { Category="식생축조블록", Name="축조블록(곡선/평면) 1000x500x750", Width=1000, Length=500, Height=750, WallThick=0, ExtraSpec="중량 450kg/EA, 식생토 충진" },
            new ManholeBlockSpec { Category="식생축조블록", Name="축조블록 1000x500x500", Width=1000, Length=500, Height=500, WallThick=0, ExtraSpec="중량 320kg/EA" },
            new ManholeBlockSpec { Category="보강토옹벽블록", Name="줄무늬 500x330x200", Width=500, Length=330, Height=200, WallThick=0, ExtraSpec="지오그리드 연계형" },
            new ManholeBlockSpec { Category="보강토옹벽블록", Name="민무늬/혼합 500x330x200", Width=500, Length=330, Height=200, WallThick=0, ExtraSpec="전면 고급 질감" },
            new ManholeBlockSpec { Category="보강토옹벽블록", Name="보강토 마감형(캡블록)", Width=500, Length=330, Height=150, WallThick=0, ExtraSpec="상부 캡 마감" },
            new ManholeBlockSpec { Category="중력식옹벽블록", Name="중력식블록 1000x1000x500", Width=1000, Length=1000, Height=500, WallThick=0, ExtraSpec="자중식 옹벽" },

            // ── 8. 호안블록, 잔디블록, 담장블록(큐블록), 수목보호틀, 빗물받이블록 ──
            new ManholeBlockSpec { Category="호안블록", Name="호안블록(저류/식생) 500x500x120", Width=500, Length=500, Height=120, WallThick=0, ExtraSpec="사면보호 및 하천 호안용" },
            new ManholeBlockSpec { Category="잔디블록", Name="격자잔디블록 500x500x100", Width=500, Length=500, Height=100, WallThick=0, ExtraSpec="친환경 잔디 식재용" },
            new ManholeBlockSpec { Category="잔디블록", Name="원형/라인 잔디블록", Width=400, Length=400, Height=100, WallThick=0, ExtraSpec="주차장 녹화" },
            new ManholeBlockSpec { Category="담장블록", Name="디자인블록(큐블록) 190x190x190", Width=190, Length=190, Height=190, WallThick=0, ExtraSpec="타공 디자인 벽체" },
            new ManholeBlockSpec { Category="담장블록", Name="콘크리트벽돌 190x90x57", Width=190, Length=90, Height=57, WallThick=0, ExtraSpec="표준 시멘트벽돌" },
            new ManholeBlockSpec { Category="수목보호틀", Name="수목보호틀 1200x1200", Width=1200, Length=1200, Height=100, WallThick=0, ExtraSpec="인조석 수목 보호" },
            new ManholeBlockSpec { Category="빗물받이블록", Name="빗물받이블록 400x500", Width=400, Length=500, Height=300, WallThick=60, ExtraSpec="도로 측구 유입구" }
        };

        // =========================================================================
        // 3. 파이프 / 관재류 / 배관 / 분기구
        // =========================================================================
        public sealed class PipeSpec
        {
            public string Category { get; set; }   // "PE이중벽관1종", "THP주름관", "HIVP", "파형강관" 등
            public string Name { get; set; }       // "D150", "D300", "D600"
            public double InnerDia { get; set; }   // 내경 (mm)
            public double OuterDia { get; set; }   // 외경 (mm)
            public double StandardLen { get; set;} // 표준 길이 (mm)
            public bool IsPerforated { get; set; } // 유공관 여부

            public string FullLabel => $"[{Category}] {Name} (내경 {InnerDia:F0}mm / 외경 {OuterDia:F0}mm, L={StandardLen:F0}mm)";
        }

        public static readonly IReadOnlyList<PipeSpec> Pipes = new List<PipeSpec>
        {
            // ── 1. PE이중벽관 (1종, 2종, 3종, KS, 유공관) ──
            new PipeSpec { Category="PE이중벽관(1종)", Name="D150", InnerDia=150, OuterDia=178, StandardLen=6000 },
            new PipeSpec { Category="PE이중벽관(1종)", Name="D200", InnerDia=200, OuterDia=236, StandardLen=6000 },
            new PipeSpec { Category="PE이중벽관(1종)", Name="D250", InnerDia=250, OuterDia=293, StandardLen=6000 },
            new PipeSpec { Category="PE이중벽관(1종)", Name="D300", InnerDia=300, OuterDia=352, StandardLen=6000 },
            new PipeSpec { Category="PE이중벽관(1종)", Name="D400", InnerDia=400, OuterDia=468, StandardLen=6000 },
            new PipeSpec { Category="PE이중벽관(1종)", Name="D500", InnerDia=500, OuterDia=580, StandardLen=6000 },
            new PipeSpec { Category="PE이중벽관(1종)", Name="D600", InnerDia=600, OuterDia=695, StandardLen=6000 },
            new PipeSpec { Category="PE이중벽관(1종)", Name="D800", InnerDia=800, OuterDia=920, StandardLen=6000 },
            new PipeSpec { Category="PE이중벽관(1종)", Name="D1000", InnerDia=1000, OuterDia=1140, StandardLen=6000 },

            new PipeSpec { Category="PE이중벽관(2종)", Name="2종 D300", InnerDia=300, OuterDia=348, StandardLen=6000 },
            new PipeSpec { Category="PE이중벽관(3종)", Name="3종 D300", InnerDia=300, OuterDia=345, StandardLen=6000 },
            new PipeSpec { Category="PE이중벽관(KS)", Name="KS D300", InnerDia=300, OuterDia=352, StandardLen=6000 },
            new PipeSpec { Category="PE이중벽관유공관", Name="1종유공 D300", InnerDia=300, OuterDia=352, StandardLen=6000, IsPerforated=true },
            new PipeSpec { Category="PE이중벽관유공관", Name="1종유공 D400", InnerDia=400, OuterDia=468, StandardLen=6000, IsPerforated=true },

            // ── 2. PE다중벽관 및 고강성PVC이중벽관 ──
            new PipeSpec { Category="PE다중벽관", Name="다중 D300", InnerDia=300, OuterDia=355, StandardLen=6000 },
            new PipeSpec { Category="PE다중벽관", Name="다중 D400", InnerDia=400, OuterDia=470, StandardLen=6000 },
            new PipeSpec { Category="PE다중벽관", Name="다중 D500", InnerDia=500, OuterDia=585, StandardLen=6000 },
            new PipeSpec { Category="고강성PVC이중벽관", Name="고강성 D200", InnerDia=200, OuterDia=225, StandardLen=6000 },
            new PipeSpec { Category="고강성PVC이중벽관", Name="고강성 D300", InnerDia=300, OuterDia=335, StandardLen=6000 },
            new PipeSpec { Category="고강성PVC이중벽관", Name="고강성 D400", InnerDia=400, OuterDia=445, StandardLen=6000 },

            // ── 3. THP주름관 및 HDPE관 ──
            new PipeSpec { Category="THP주름관", Name="D100", InnerDia=100, OuterDia=118, StandardLen=6000 },
            new PipeSpec { Category="THP주름관", Name="D150", InnerDia=150, OuterDia=175, StandardLen=6000 },
            new PipeSpec { Category="THP주름관", Name="D200", InnerDia=200, OuterDia=230, StandardLen=6000 },
            new PipeSpec { Category="THP주름관", Name="D250", InnerDia=250, OuterDia=285, StandardLen=6000 },
            new PipeSpec { Category="THP주름관", Name="D300", InnerDia=300, OuterDia=345, StandardLen=6000 },
            new PipeSpec { Category="THP주름관", Name="D400", InnerDia=400, OuterDia=455, StandardLen=6000 },
            new PipeSpec { Category="THP주름관", Name="D500", InnerDia=500, OuterDia=565, StandardLen=6000 },
            new PipeSpec { Category="THP주름관", Name="D600", InnerDia=600, OuterDia=680, StandardLen=6000 },
            new PipeSpec { Category="THP유공관", Name="THP유공 D200", InnerDia=200, OuterDia=230, StandardLen=6000, IsPerforated=true },
            new PipeSpec { Category="THP유공관", Name="THP유공 D300", InnerDia=300, OuterDia=345, StandardLen=6000, IsPerforated=true },
            new PipeSpec { Category="HDPE이중벽관", Name="HDPE D300", InnerDia=300, OuterDia=350, StandardLen=6000 },

            // ── 4. PVC관 (VG1, VG2) 및 소형맨홀/오수받이 ──
            new PipeSpec { Category="PVC관(VG1)", Name="D50", InnerDia=50, OuterDia=60, StandardLen=4000 },
            new PipeSpec { Category="PVC관(VG1)", Name="D75", InnerDia=75, OuterDia=89, StandardLen=4000 },
            new PipeSpec { Category="PVC관(VG1)", Name="D100", InnerDia=100, OuterDia=114, StandardLen=4000 },
            new PipeSpec { Category="PVC관(VG1)", Name="D150", InnerDia=150, OuterDia=165, StandardLen=4000 },
            new PipeSpec { Category="PVC관(VG1)", Name="D200", InnerDia=200, OuterDia=216, StandardLen=4000 },
            new PipeSpec { Category="PVC관(VG2)", Name="VG2 D100", InnerDia=100, OuterDia=114, StandardLen=4000 },
            new PipeSpec { Category="PVC소형맨홀/오수받이", Name="PVC맨홀 Φ300", InnerDia=300, OuterDia=318, StandardLen=1000 },
            new PipeSpec { Category="PVC소형맨홀/오수받이", Name="PVC오수받이 Φ400", InnerDia=400, OuterDia=420, StandardLen=1000 },

            // ── 5. HIVP / HIVG관 (수도용 내충격 / 하수관) ──
            new PipeSpec { Category="HIVP내충격용수도관", Name="HIVP D50", InnerDia=50, OuterDia=60, StandardLen=6000 },
            new PipeSpec { Category="HIVP내충격용수도관", Name="HIVP D100", InnerDia=100, OuterDia=114, StandardLen=6000 },
            new PipeSpec { Category="HIVP내충격용수도관", Name="HIVP D150", InnerDia=150, OuterDia=165, StandardLen=6000 },
            new PipeSpec { Category="HIVG하수관", Name="HIVG1 D150", InnerDia=150, OuterDia=165, StandardLen=6000 },
            new PipeSpec { Category="HIVG하수관", Name="HIVG1 D200", InnerDia=200, OuterDia=216, StandardLen=6000 },

            // ── 6. 파형강관 (일반, 유공관, 내면/양면피복) ──
            new PipeSpec { Category="파형강관", Name="강관 D300", InnerDia=300, OuterDia=320, StandardLen=6000 },
            new PipeSpec { Category="파형강관", Name="강관 D500", InnerDia=500, OuterDia=525, StandardLen=6000 },
            new PipeSpec { Category="파형강관", Name="강관 D800", InnerDia=800, OuterDia=830, StandardLen=6000 },
            new PipeSpec { Category="파형강관(내면피복)", Name="내면피복 D600", InnerDia=600, OuterDia=630, StandardLen=6000 },
            new PipeSpec { Category="파형강관(양면피복)", Name="양면피복 D800", InnerDia=800, OuterDia=835, StandardLen=6000 },
            new PipeSpec { Category="파형강관(유공관)", Name="파형유공 D300", InnerDia=300, OuterDia=320, StandardLen=6000, IsPerforated=true }
        };

        // =========================================================================
        // 4. 주철뚜껑 / 트렌치 / 그레이팅 / 도로안전용품 / 기타 잡자재
        // =========================================================================
        public sealed class GratingSteelSpec
        {
            public string Category { get; set; }   // "주철뚜껑", "그레이팅", "도로안전" 등
            public string Name { get; set; }       // 품목명
            public double Width { get; set; }      // 폭 W (mm)
            public double Length { get; set; }     // 길이 L (mm)
            public double Height { get; set; }     // 높이/두께 T (mm)
            public string Feature { get; set; }    // 하중등급, 특징

            public string FullLabel => $"[{Category}] {Name} ({Width:F0}x{Length:F0}x{Height:F0}T, {Feature})";
        }

        public static readonly IReadOnlyList<GratingSteelSpec> GratingSteelList = new List<GratingSteelSpec>
        {
            // ── 1. 주철뚜껑 및 트렌치 ──
            new GratingSteelSpec { Category="주철뚜껑", Name="원형주철뚜껑 Φ648", Width=648, Length=648, Height=50, Feature="우수/오수/전기/통신 밀폐잠금형" },
            new GratingSteelSpec { Category="주철뚜껑", Name="사각주철뚜껑 500각", Width=500, Length=500, Height=50, Feature="닥타일 주철 차도용" },
            new GratingSteelSpec { Category="주철뚜껑", Name="사각주철뚜껑 600각", Width=600, Length=600, Height=50, Feature="닥타일 주철 차도용" },
            new GratingSteelSpec { Category="무소음트렌치", Name="무소음트렌치 300폭", Width=300, Length=1000, Height=50, Feature="충격흡수 고무패킹 일체형" },
            new GratingSteelSpec { Category="무소음트렌치", Name="무소음트렌치 400폭", Width=400, Length=1000, Height=50, Feature="차도 횡단용 무소음" },
            new GratingSteelSpec { Category="알루미늄트렌치", Name="AL트렌치 200폭", Width=200, Length=1000, Height=30, Feature="건물 내/외부 조경 트렌치" },

            // ── 2. 그레이팅 (일반수로, 맨홀용, 날개형, 세레트바, 안전, 중하중, 디자인, SUS) ──
            new GratingSteelSpec { Category="그레이팅(수로용)", Name="스틸그레이팅 300폭", Width=300, Length=995, Height=38, Feature="KS F 4522 표준" },
            new GratingSteelSpec { Category="그레이팅(수로용)", Name="스틸그레이팅 400폭", Width=400, Length=995, Height=50, Feature="KS 차도용 T-20" },
            new GratingSteelSpec { Category="그레이팅(맨홀용)", Name="집수정그레이팅 500x500", Width=500, Length=500, Height=50, Feature="앵글안착 사각 집수정용" },
            new GratingSteelSpec { Category="그레이팅(맨홀용)", Name="집수정그레이팅 600x600", Width=600, Length=600, Height=50, Feature="앵글안착 사각 집수정용" },
            new GratingSteelSpec { Category="플륨관용(날개형U-TYPE)", Name="날개형그레이팅 300", Width=360, Length=995, Height=44, Feature="플륨관 상단 직접 거치형" },
            new GratingSteelSpec { Category="플륨관용(날개형U-TYPE)", Name="날개형그레이팅 400", Width=460, Length=995, Height=50, Feature="플륨관 상단 직접 거치형" },
            new GratingSteelSpec { Category="톱니바(세레트바)", Name="세레트그레이팅 300폭", Width=300, Length=995, Height=38, Feature="미끄럼방지 톱니바" },
            new GratingSteelSpec { Category="안전그레이팅", Name="안전그레이팅 300폭", Width=300, Length=995, Height=38, Feature="발빠짐/휠체어 바퀴 방지 미세목" },
            new GratingSteelSpec { Category="중하중그레이팅", Name="중하중그레이팅 400폭", Width=400, Length=995, Height=75, Feature="44t 이상 덤프트럭/중장비 통과용" },
            new GratingSteelSpec { Category="디자인그레이팅", Name="디자인그레이팅 300폭", Width=300, Length=995, Height=38, Feature="문양/칼라 주물식 조경용" },
            new GratingSteelSpec { Category="SUS그레이팅", Name="SUS304그레이팅 300폭", Width=300, Length=995, Height=32, Feature="스테인리스 내식성" },

            // ── 3. 도로안전용품 및 잡자재 ──
            new GratingSteelSpec { Category="도로안전용품", Name="고무 카스토퍼", Width=150, Length=750, Height=120, Feature="반사경 내장 주차스토퍼" },
            new GratingSteelSpec { Category="도로안전용품", Name="과속방지턱 500x500", Width=500, Length=500, Height=75, Feature="고무 조립식 과속방지턱" },
            new GratingSteelSpec { Category="도로안전용품", Name="우레탄볼라드 H750", Width=80, Length=80, Height=750, Feature="원형 복원 탄성 볼라드" },
            new GratingSteelSpec { Category="도로안전용품", Name="스텐볼라드 Φ114 H800", Width=114, Length=114, Height=800, Feature="스테인리스 고정식" },
            new GratingSteelSpec { Category="도로안전용품", Name="낙엽방지덮개 300폭", Width=300, Length=995, Height=10, Feature="오물유입방지 EPDM/PE망" },
            new GratingSteelSpec { Category="토목잡자재", Name="야자매트 폭 1.0m", Width=1000, Length=10000, Height=35, Feature="천연 코코넛 롤 매트" },
            new GratingSteelSpec { Category="토목잡자재", Name="토목용부직포 200g", Width=2000, Length=50000, Height=2, Feature="배수필터/지반안정용" },
            new GratingSteelSpec { Category="토목잡자재", Name="와이어메쉬 #8 (Φ4.0)", Width=1800, Length=1800, Height=4, Feature="150x150 격자 바닥보강용" }
        };

        // ── 빠른 검색 헬퍼 ──
        /// <summary>흄관(B형) 관경(mm)에 해당하는 관 두께(m)를 찾는다(표준 제원).</summary>
        public static bool TryGetHumPipeWallThick(double diaMm, out double thickM)
        {
            thickM = 0;
            foreach (var c in Channels)
            {
                if (c.Category != null && c.Category.Contains("흄관") && Math.Abs(c.InnerW - diaMm) < 0.5)
                {
                    thickM = c.WallThick / 1000.0;
                    return true;
                }
            }
            return false;
        }

        /// <summary>암거 표준(1련암거) 내공(mm)으로 벽체·바닥 두께(mm)를 찾는다.</summary>
        public static bool TryGetCulvertBySize(double innerWMm, double innerHMm, out double wallThickMm, out double bottomThickMm)
        {
            wallThickMm = 0; bottomThickMm = 0;
            foreach (var c in Channels)
            {
                if (c.Category == null || !c.Category.Contains("암거")) continue;
                if (Math.Abs(c.InnerW - innerWMm) < 0.5 && Math.Abs(c.InnerH - innerHMm) < 0.5)
                {
                    wallThickMm = c.WallThick; bottomThickMm = c.BottomThick; return true;
                }
            }
            return false;
        }

        public static ChannelSpec FindChannel(string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword)) return Channels[18]; // 수로관 300 기본
            return Channels.FirstOrDefault(c => c.Name.Equals(keyword, StringComparison.OrdinalIgnoreCase) ||
                                                c.FullLabel.Contains(keyword) ||
                                                c.Category.Contains(keyword)) ?? Channels[18];
        }

        public static ManholeBlockSpec FindManholeBlock(string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword)) return ManholeBlocks[3]; // 사각 500x500 기본
            return ManholeBlocks.FirstOrDefault(m => m.Name.Contains(keyword) ||
                                                     m.FullLabel.Contains(keyword) ||
                                                     m.Category.Contains(keyword)) ?? ManholeBlocks[3];
        }

        public static PipeSpec FindPipe(string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword)) return Pipes[3]; // PE D300 기본
            return Pipes.FirstOrDefault(p => p.Name.Equals(keyword, StringComparison.OrdinalIgnoreCase) ||
                                             p.FullLabel.Contains(keyword) ||
                                             p.Category.Contains(keyword)) ?? Pipes[3];
        }

        public static GratingSteelSpec FindGratingSteel(string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword)) return GratingSteelList[6]; // 그레이팅 300 기본
            return GratingSteelList.FirstOrDefault(g => g.Name.Contains(keyword) ||
                                                        g.FullLabel.Contains(keyword) ||
                                                        g.Category.Contains(keyword)) ?? GratingSteelList[6];
        }
    }
}

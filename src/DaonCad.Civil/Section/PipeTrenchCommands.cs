using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Section.PipeTrenchCommands))]

namespace DaonCad.Civil.Section
{
    public enum PipeBeddingMaterial
    {
        [Label("모래 기초")] Sand,
        [Label("콘크리트 기초")] Concrete,
    }

    public enum SideClearanceMode
    {
        [Label("자동 (D≤500: 0.3m, 그 외 0.4m)")] Auto,
        [Label("직접 입력")] Manual,
    }

    /// <summary>관로 터파기 단면 계산 입력 (m, mm 표기 외 모두 m)</summary>
    public sealed class PipeTrenchInput
    {
        public double DiameterMm = 500;      // 호칭 관경
        public double ThicknessMm;           // 관 두께 (외경 = D + 2t)
        public double Cover = 1.2;           // 토피 (지표 ~ 관 상단 외면)
        public SideClearanceMode SideMode = SideClearanceMode.Auto;
        public double SideClearance = 0.3;   // 관 양측 여유폭
        public double SlopeN = 0.3;          // 굴착 사면 1:N (0 = 수직)
        public PipeBeddingMaterial Material = PipeBeddingMaterial.Sand;
        public double BeddingAngle = 120;     // 지지각 60/90/120/180/360
        public double BaseThickness = 0.1;    // 관 아래 기초 두께
        public double SandCover;              // 관 상단 위 모래 보호층 두께 (0 = 없음)
        public double PavementThickness = 0.2;
        public double PavementExtra = 0.3;    // 포장 절단·복구 여유폭 (한쪽)
    }

    /// <summary>단위 길이(1m)당 단면 수량</summary>
    public sealed class PipeTrenchSection
    {
        public double OuterDia, Radius, Depth, BottomWidth, TopWidth, Side;
        public double BeddingTop;             // 트렌치 바닥에서 기초 상단까지 높이
        public double SandTop;                // 트렌치 바닥에서 모래 보호층 상단까지 높이
        public double Excavation, PipeArea, Bedding, SandFill, PavementInTrench, Backfill, Surplus;
        public double PavementWidth, PavementArea;
        public List<(double from, double to, double area)> DepthBands = new List<(double, double, double)>();
    }

    /// <summary>관로 터파기·되메우기 단면 수량 (순수 계산, 테스트 대상)</summary>
    public static class PipeTrenchMath
    {
        /// <summary>반지름 R 원에서 아래쪽 현 높이 h 까지의 활꼴 넓이 (h=2R 이면 원 전체)</summary>
        public static double SegmentArea(double R, double h)
        {
            if (R <= 0 || h <= 0) return 0;
            if (h >= 2 * R) return Math.PI * R * R;
            return R * R * Math.Acos((R - h) / R) - (R - h) * Math.Sqrt(Math.Max(0, 2 * R * h - h * h));
        }

        public static double AutoSideClearance(double diameterMm) => diameterMm <= 500 ? 0.3 : 0.4;

        public static PipeTrenchSection Compute(PipeTrenchInput i)
        {
            var s = new PipeTrenchSection();
            s.OuterDia = (Math.Max(0, i.DiameterMm) + 2 * Math.Max(0, i.ThicknessMm)) / 1000.0;
            double R = s.Radius = s.OuterDia / 2.0;
            double N = Math.Max(0, i.SlopeN), tb = Math.Max(0, i.BaseThickness);
            s.Side = i.SideMode == SideClearanceMode.Auto ? AutoSideClearance(i.DiameterMm) : Math.Max(0, i.SideClearance);
            s.Depth = Math.Max(0, i.Cover) + s.OuterDia + tb;
            s.BottomWidth = s.OuterDia + 2 * s.Side;
            s.TopWidth = s.BottomWidth + 2 * N * s.Depth;
            double Trap(double y1, double y2) // 트렌치 바닥에서 높이 y1~y2 구간 넓이
            {
                y1 = Math.Max(0, Math.Min(s.Depth, y1)); y2 = Math.Max(0, Math.Min(s.Depth, y2));
                return y2 <= y1 ? 0 : (s.BottomWidth + N * (y1 + y2)) * (y2 - y1);
            }
            s.Excavation = Trap(0, s.Depth);
            s.PipeArea = Math.PI * R * R;

            bool full = i.BeddingAngle >= 359.9;
            double h = full ? 2 * R : R * (1 - Math.Cos(Math.Min(180, Math.Max(0, i.BeddingAngle)) / 2.0 * Math.PI / 180.0));
            double seg = full ? s.PipeArea : SegmentArea(R, h);
            s.BeddingTop = tb + h + (full ? tb : 0);
            s.Bedding = Trap(0, s.BeddingTop) - seg;

            s.SandTop = s.BeddingTop;
            if (i.SandCover > 0)
            {
                double top = tb + 2 * R + i.SandCover;
                if (top > s.BeddingTop)
                {
                    s.SandFill = Math.Max(0, Trap(s.BeddingTop, top) - (s.PipeArea - seg));   // 기초 위로 나온 관 단면을 뺀다
                    
                    s.SandTop = top;
                }
            }
            double tp = Math.Max(0, i.PavementThickness);
            s.PavementInTrench = Trap(s.Depth - tp, s.Depth);
            s.PavementWidth = tp > 0 ? s.TopWidth + 2 * Math.Max(0, i.PavementExtra) : 0;
            s.PavementArea = s.PavementWidth * tp;
            s.Backfill = Math.Max(0, s.Excavation - s.PipeArea - s.Bedding - s.SandFill - s.PavementInTrench);
            s.Surplus = s.Excavation - s.Backfill;

            for (double d = 0; d < s.Depth - 1e-9; d += 1.0)        // 깊이별(1m) 터파기 — 지표에서 깊이
            {
                double d2 = Math.Min(s.Depth, d + 1.0);
                s.DepthBands.Add((d, d2, Trap(s.Depth - d2, s.Depth - d)));
            }
            return s;
        }

        /// <summary>표 행: 항목, 단위, 시점(1m당), 종점(1m당), 총수량(평균단면법)</summary>
        public static List<object[]> TableRows(PipeTrenchSection a, PipeTrenchSection b, double length)
        {
            var rows = new List<object[]>();
            void R(string name, string unit, double va, double vb, bool vol = true) =>
                rows.Add(new object[] { name, unit, va.ToString("0.000"), vb.ToString("0.000"), length > 0 ? ((va + vb) / 2.0 * length).ToString(vol ? "0.00" : "0.00") : "-" });
            R("터파기", "m³", a.Excavation, b.Excavation);
            int bands = Math.Max(a.DepthBands.Count, b.DepthBands.Count);
            for (int k = 0; k < bands; k++)
            {
                double va = k < a.DepthBands.Count ? a.DepthBands[k].area : 0, vb = k < b.DepthBands.Count ? b.DepthBands[k].area : 0;
                R($"  └ 깊이 {k}~{k + 1}m", "m³", va, vb);
            }
            R("관 기초", "m³", a.Bedding, b.Bedding);
            if (a.SandFill > 0 || b.SandFill > 0) R("모래 되메우기(관 보호)", "m³", a.SandFill, b.SandFill);
            R("되메우기(양질토)", "m³", a.Backfill, b.Backfill);
            R("잔토 처리", "m³", a.Surplus, b.Surplus);
            if (a.PavementWidth > 0) { R("포장 절단·복구 폭", "m", a.PavementWidth, b.PavementWidth, false); R("포장 복구", "m³", a.PavementArea, b.PavementArea); }
            R("관 외경 단면", "m²", a.PipeArea, b.PipeArea);
            return rows;
        }
    }

    /// <summary>관로 터파기 및 되메우기 산출 설정</summary>
    public sealed class PipeTrenchSettings
    {
        [Setting("관경 D (mm)", "관로 제원", Order = 1, Options = "200,250,300,400,450,500,600,700,800,900,1000,1200")] public double PipeDiameterMm { get; set; } = 500.0;
        [Setting("관 두께 (mm)", "관로 제원", Order = 2, Tip = "외경 = D + 2×두께. 0 이면 호칭경으로 계산")] public double PipeThicknessMm { get; set; } = 0.0;
        [Setting("시점 토피 (m)", "관로 제원", Order = 3, Tip = "지표면에서 관 상단 외면까지 (표준 1.2m)")] public double CoverDepth { get; set; } = 1.2;
        [Setting("종점 토피 (m, 0=시점과 같음)", "관로 제원", Order = 4)] public double CoverDepthEnd { get; set; } = 0.0;
        [Setting("관로 연장 (m, 0=1m당만)", "관로 제원", Order = 5, Tip = "'관로 선택'으로 도면의 관로선 길이를 넣을 수 있습니다")] public double Length { get; set; } = 0.0;

        [Setting("관 여유폭", "굴착 제원", Order = 10, Radio = true)] public SideClearanceMode SideMode { get; set; } = SideClearanceMode.Auto;
        [Setting("관 여유폭 S (m)", "굴착 제원", Order = 11, EnableIf = "SideMode=Manual")] public double SideClearance { get; set; } = 0.3;
        [Setting("굴착 사면 경사 (1:N, 0=수직)", "굴착 제원", Order = 12, Options = "0,0.3,0.5,1.0", Tip = "토사 1:0.3 / 흙막이 수직 0")] public double TrenchSlope { get; set; } = 0.3;

        [Setting("기초 재료", "기초/되메우기", Order = 20, Radio = true)] public PipeBeddingMaterial Bedding { get; set; } = PipeBeddingMaterial.Sand;
        [Setting("지지각 (°)", "기초/되메우기", Order = 21, Options = "60,90,120,180,360", Tip = "모래 S1~S4: 60·90·120·180 / 콘크리트 C1~C4: 90·120·180·360(전체 감싸기)")] public double BeddingAngle { get; set; } = 120;
        [Setting("관 아래 기초 두께 (m)", "기초/되메우기", Order = 22, Options = "0.1,0.15,0.2")] public double BaseThickness { get; set; } = 0.1;
        [Setting("관 상단 모래 보호층 (m)", "기초/되메우기", Order = 23, Tip = "관 상단 위로 모래 되메우기 두께. 0 = 없음")] public double SandCover { get; set; } = 0.0;

        [Setting("포장 두께 (m)", "포장 복구", Order = 30, Tip = "도로 구간 표층+기층 두께 (0이면 비포장)")] public double PavementThickness { get; set; } = 0.2;
        [Setting("포장 절단 여유폭 (한쪽, m)", "포장 복구", Order = 31)] public double PavementExtra { get; set; } = 0.3;

        [Setting("도면 축척 (1m = 도면단위)", "표기", Order = 40, Options = "1,1000")] public double UnitScale { get; set; } = 1.0;
        [Setting("치수 문자 표기", "표기", Order = 41)] public bool DrawDims { get; set; } = true;
        [Setting("물량 요약표 작성", "표기", Order = 42)] public bool DrawVolumeTable { get; set; } = true;
        [Setting("문자 크기", "표기", Order = 43, Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 0.15;
        [Setting("엑셀(.xlsx) 저장", "표기", Order = 44)] public bool SaveXlsx { get; set; }

        [Setting("터파기선 레이어", "레이어", Pick = PickKind.Layer)] public string TrenchLayer { get; set; } = "DC-관로-터파기";
        [Setting("관체 레이어", "레이어", Pick = PickKind.Layer)] public string PipeLayer { get; set; } = "DC-관로-관체";
        [Setting("기초 레이어", "레이어", Pick = PickKind.Layer)] public string BeddingLayer { get; set; } = "DC-관로-기초";
        [Setting("물량표 레이어", "레이어", Pick = PickKind.Layer)] public string TableLayer { get; set; } = "DC-관로-물량표";
    }

    /// <summary>
    /// PIPETRENCH: 관로 터파기 단면도 및 토적표(터파기·기초·되메우기·잔토·포장복구, 깊이별, 평균단면법 총수량)
    /// </summary>
    public static class PipeTrenchCommands
    {
        private const string Code = "PIPETRENCH";

        [CommandMethod("DAONCAD", "PIPETRENCH", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "DN_PIPETRENCH", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "TRENCH", CommandFlags.Modal)]
        public static void RunPipeTrench()
        {
            var s = SettingsStore.Load<PipeTrenchSettings>(Code);
            while (true)
            {
                var act = SettingsDialog.Show(Code, "관로 터파기·되메우기 산출", "관경·토피·기초 형식으로 굴착 단면을 그리고 1m당·총 수량(평균단면법)을 산출합니다.", s,
                    new[] { new DialogAction("go", "단면 작도"), new DialogAction("pick", "관로 선택(연장)") });
                if (act == null) return;
                if (act == "pick")
                {
                    var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n연장을 잴 관로선 선택: " },
                        new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE,ARC,SPLINE") }));
                    if (sel.Status == PromptStatus.OK)
                    {
                        double len = 0;
                        using (var tr = Acad.Db.TransactionManager.StartTransaction())
                        {
                            foreach (var id in sel.Value.GetObjectIds())
                                if (tr.GetObject(id, OpenMode.ForRead) is Curve c) len += c.GetDistanceAtParameter(c.EndParam) - c.GetDistanceAtParameter(c.StartParam);
                            tr.Commit();
                        }
                        s.Length = Math.Round(len / (s.UnitScale > 0 ? s.UnitScale : 1.0), 3);
                        Acad.Write($"\n관로 연장 {s.Length:0.000} m");
                    }
                    continue;
                }
                break;
            }
            SettingsStore.Save(Code, s);

            var a = PipeTrenchMath.Compute(MakeInput(s, s.CoverDepth));
            var b = PipeTrenchMath.Compute(MakeInput(s, s.CoverDepthEnd > 0 ? s.CoverDepthEnd : s.CoverDepth));

            var ppr = Acad.GetPoint("\n관로 중심(지표면 위치)을 지정하세요: ");
            if (!ppr.HasValue) return;
            var glPt = ppr.Value;
            double k = s.UnitScale > 0 ? s.UnitScale : 1.0;
            double th = s.TextHeight > 0 ? s.TextHeight : 0.15 * k;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.TrenchLayer, 1);
                Acad.EnsureLayer(tr, s.PipeLayer, 6);
                Acad.EnsureLayer(tr, s.BeddingLayer, 2);
                Acad.EnsureLayer(tr, s.TableLayer, 7);
                Point2d P(double x, double yFromBottom) => new Point2d(glPt.X + x * k, glPt.Y + (yFromBottom - a.Depth) * k);
                Point3d P3(double x, double y) { var p = P(x, y); return new Point3d(p.X, p.Y, glPt.Z); }
                double N = Math.Max(0, s.TrenchSlope), bw = a.BottomWidth / 2, tw = a.TopWidth / 2, tb = Math.Max(0, s.BaseThickness);
                double Wd(double y) => bw + N * y;   // 바닥에서 높이 y 의 반폭

                Acad.AddLine(tr, P3(-tw - 1.0, a.Depth), P3(tw + 1.0, a.Depth), s.TrenchLayer);                         // 지표
                Acad.AddPolyline(tr, new[] { P(-tw, a.Depth), P(-bw, 0), P(bw, 0), P(tw, a.Depth) }, s.TrenchLayer);  // 굴착선
                var pc = P3(0, tb + a.Radius);
                Acad.Add(tr, new Circle(pc, Vector3d.ZAxis, a.Radius * k), s.PipeLayer);                                 // 관 외경
                if (s.PipeThicknessMm > 0) Acad.Add(tr, new Circle(pc, Vector3d.ZAxis, s.PipeDiameterMm / 2000.0 * k), s.PipeLayer);
                var bedPts = new[] { P(-bw, 0), P(-Wd(a.BeddingTop), a.BeddingTop), P(Wd(a.BeddingTop), a.BeddingTop), P(bw, 0) };   // 기초 상단선
                Acad.AddPolyline(tr, bedPts, s.BeddingLayer);
                if (a.SandTop > a.BeddingTop + 1e-9) Acad.AddLine(tr, P3(-Wd(a.SandTop), a.SandTop), P3(Wd(a.SandTop), a.SandTop), s.BeddingLayer);
                if (s.PavementThickness > 0)
                {
                    double yp = a.Depth - s.PavementThickness;
                    Acad.AddLine(tr, P3(-a.PavementWidth / 2, yp), P3(a.PavementWidth / 2, yp), s.TrenchLayer);
                    Acad.AddLine(tr, P3(-a.PavementWidth / 2, yp), P3(-a.PavementWidth / 2, a.Depth), s.TrenchLayer);
                    Acad.AddLine(tr, P3(a.PavementWidth / 2, yp), P3(a.PavementWidth / 2, a.Depth), s.TrenchLayer);
                }
                if (s.DrawDims)
                {
                    Acad.AddText(tr, P3(0, -th * 1.2 / k), th, $"B={a.BottomWidth:0.00}m", s.TableLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop);
                    Acad.AddText(tr, P3(0, a.Depth + th * 0.6 / k), th, $"T={a.TopWidth:0.00}m", s.TableLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    Acad.AddText(tr, P3(tw + 0.3, a.Depth / 2), th, $"H={a.Depth:0.00}m (토피 {s.CoverDepth:0.00})", s.TableLayer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                    Acad.AddText(tr, P3(0, tb + a.Radius), th, $"D{s.PipeDiameterMm:0}", s.PipeLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                    Acad.AddText(tr, P3(bw + 0.05, a.BeddingTop / 2), th * 0.8, $"{LabelAttribute.Of(s.Bedding)} {s.BeddingAngle:0}°", s.BeddingLayer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                }
                if (s.DrawVolumeTable)
                {
                    var top = new Point3d(glPt.X + (tw + 3.0) * k, glPt.Y, glPt.Z);
                    double endCover = s.CoverDepthEnd > 0 ? s.CoverDepthEnd : s.CoverDepth;
                    Acad.AddText(tr, new Point3d(top.X, top.Y + th * 1.5, top.Z), th * 1.2,
                        $"관로 굴착 토적표 (D{s.PipeDiameterMm:0}mm, 토피 {s.CoverDepth:0.00}~{endCover:0.00}m" + (s.Length > 0 ? $", L={s.Length:0.00}m)" : ")"), s.TableLayer);
                    Tables.Draw(tr, top, new[] { "항목", "단위", "시점 1m당", "종점 1m당", s.Length > 0 ? "총수량" : "총수량(연장 없음)" },
                        PipeTrenchMath.TableRows(a, b, s.Length), th, s.TableLayer, 3);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            Acad.Write($"\n[다온CAD] D{s.PipeDiameterMm:0}mm 굴착 단면: 깊이 {a.Depth:0.00}m, 바닥폭 {a.BottomWidth:0.00}m, 상폭 {a.TopWidth:0.00}m — 터파기 {a.Excavation:0.000}m³/m, 되메우기 {a.Backfill:0.000}m³/m");
            if (s.SaveXlsx)
            {
                string xp = Tables.PickSaveFile("관로 토적표(.xlsx) 저장", "Excel 파일 (*.xlsx)|*.xlsx", "관로토적표.xlsx");
                if (!string.IsNullOrWhiteSpace(xp))
                    Acad.Write(Tables.ToXlsx(xp, new[] { "항목", "단위", "시점 1m당", "종점 1m당", "총수량" }, PipeTrenchMath.TableRows(a, b, s.Length), "관로 굴착 토적표") ? "\n.xlsx 저장 완료: " + xp : "\n.xlsx 저장 실패.");
            }
        }

        private static PipeTrenchInput MakeInput(PipeTrenchSettings s, double cover) => new PipeTrenchInput
        {
            DiameterMm = s.PipeDiameterMm, ThicknessMm = s.PipeThicknessMm, Cover = cover, SideMode = s.SideMode, SideClearance = s.SideClearance,
            SlopeN = s.TrenchSlope, Material = s.Bedding, BeddingAngle = s.BeddingAngle, BaseThickness = s.BaseThickness, SandCover = s.SandCover,
            PavementThickness = s.PavementThickness, PavementExtra = s.PavementExtra
        };
    }
}

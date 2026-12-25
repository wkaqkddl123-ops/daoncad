using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Section.BermSlopeCommands))]

namespace DaonCad.Civil.Section
{
    public enum BermDitchKind
    {
        [Label("측구 없음 (소단만)")] None,
        [Label("V형 측구 (폭0.4m, 깊이0.3m)")] VDitch,
        [Label("U형 플룸관 (300x300)")] UFlume,
    }

    /// <summary>
    /// 비탈면 소단 및 소단측구 자동 배치 설정
    /// </summary>
    public sealed class BermSlopeSettings
    {
        [Setting("소단 기준 높이 H (m)", "소단 제원", Tip = "절/성토 높이 이 간격마다 소단 설치 (표준 5.0m)")]
        public double StepHeight { get; set; } = 5.0;

        [Setting("소단 폭 W (m)", "소단 제원", Tip = "표준 소단 폭 (1.0 ~ 1.5m)")]
        public double BermWidth { get; set; } = 1.0;

        [Setting("소단 역구배 (%)", "소단 제원", Tip = "배수를 위해 안쪽으로 기울이는 경사 (기본 4%)")]
        public double BermSlopePercent { get; set; } = 4.0;

        [Setting("1단 사면 경사 (1:N)", "사면 경사")]
        public double SlopeStage1 { get; set; } = 1.0;

        [Setting("2단 사면 경사 (1:N)", "사면 경사")]
        public double SlopeStage2 { get; set; } = 1.2;

        [Setting("3단 이상 사면 경사 (1:N)", "사면 경사")]
        public double SlopeStage3 { get; set; } = 1.5;

        [Setting("소단 측구 형식", "배수 측구", Radio = true)]
        public BermDitchKind DitchKind { get; set; } = BermDitchKind.VDitch;

        [Setting("사면 레이어", "레이어", Pick = PickKind.Layer)]
        public string SlopeLayer { get; set; } = "DC-사면";

        [Setting("소단측구 레이어", "레이어", Pick = PickKind.Layer)]
        public string DitchLayer { get; set; } = "DC-사면-소단측구";
    }

    /// <summary>
    /// 비탈면 소단(Berm) 및 측구 자동 배치 커맨드
    /// 다스(DU031) derdSlp 연동
    /// </summary>
    public static class BermSlopeCommands
    {
        public static readonly BermSlopeSettings Settings = new BermSlopeSettings();

        [CommandMethod("DAONCAD", "BERMSLOPE", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "DN_BERMSLOPE", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "BERM", CommandFlags.Modal)]
        public static void RunBermSlope()
        {
            var doc = Autodesk.AutoCAD.ApplicationServices.Application.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            var db = doc.Database;

            ed.WriteMessage("\n[다온CAD] 비탈면 소단(Berm) 및 배수측구 자동 전개\n");

            // 1. 사면 시작점(노상 법어깨 또는 깎기/쌓기 시작점) 지정
            var ppo1 = new PromptPointOptions("\n사면 시작점(법어깨/Toe)을 지정하세요: ");
            var ppr1 = ed.GetPoint(ppo1);
            if (ppr1.Status != PromptStatus.OK) return;
            var startPt = ppr1.Value;

            // 2. 전체 사면 목표 높이(ΔH) 지정
            var pdo = new PromptDoubleOptions("\n전체 사면 높이(H, m)를 입력하세요 (+:절토상향, -:성토하향) <12.0>: ")
            {
                DefaultValue = 12.0
            };
            var pdr = ed.GetDouble(pdo);
            if (pdr.Status != PromptStatus.OK) return;
            double totalH = pdr.Value;

            // 3. 전개 방향 (좌/우)
            var pko = new PromptKeywordOptions("\n사면 전개 방향을 선택하세요 [좌측(L)/우측(R)]: ");
            pko.Keywords.Add("L", "L", "좌측(L)");
            pko.Keywords.Add("R", "R", "우측(R)");
            pko.Keywords.Default = "R";
            var pkr = ed.GetKeywords(pko);
            if (pkr.Status == PromptStatus.Cancel) return;
            double dir = (pkr.StringResult == "L") ? -1.0 : 1.0;

            using (var tr = db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var btr = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);

                EnsureBermLayers(db, tr);

                // 소단 단수 계산
                double stepH = Math.Abs(Settings.StepHeight);
                double remH = Math.Abs(totalH);
                double signY = (totalH >= 0) ? 1.0 : -1.0;

                var slopePts = new List<Point3d> { startPt };
                var ditchPositions = new List<Point3d>();

                Point3d current = startPt;
                int stage = 1;

                while (remH > 0.001)
                {
                    double currentStepH = Math.Min(remH, stepH);

                    // 단별 사면 경사 산정 (1:N)
                    double n = (stage == 1) ? Settings.SlopeStage1 :
                               (stage == 2) ? Settings.SlopeStage2 : Settings.SlopeStage3;

                    double dx = currentStepH * n * dir;
                    double dy = currentStepH * signY;

                    var nextPt = new Point3d(current.X + dx, current.Y + dy, 0);
                    slopePts.Add(nextPt);
                    current = nextPt;

                    remH -= currentStepH;

                    // 다음 단이 남아있으면 소단(Berm) 전개
                    if (remH > 0.001)
                    {
                        double bermDx = Settings.BermWidth * dir;
                        double bermDy = -Settings.BermWidth * (Settings.BermSlopePercent / 100.0) * signY; // 역구배

                        var bermEnd = new Point3d(current.X + bermDx, current.Y + bermDy, 0);
                        slopePts.Add(bermEnd);

                        // 소단측구 위치 기록
                        ditchPositions.Add(new Point3d(current.X + bermDx * 0.3, current.Y + bermDy * 0.3, 0));

                        current = bermEnd;
                        stage++;
                    }
                }

                // 사면 폴리라인 작도
                var pl = new Polyline();
                for (int i = 0; i < slopePts.Count; i++)
                {
                    pl.AddVertexAt(i, new Point2d(slopePts[i].X, slopePts[i].Y), 0, 0, 0);
                }
                pl.Layer = Settings.SlopeLayer;
                pl.Color = Color.FromColorIndex(ColorMethod.ByAci, 4); // Cyan
                btr.AppendEntity(pl);
                global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);

                // 소단측구 작도
                if (Settings.DitchKind != BermDitchKind.None)
                {
                    foreach (var dpt in ditchPositions)
                    {
                        DrawBermDitch(btr, tr, dpt, Settings.DitchKind, Settings.DitchLayer);
                    }
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            ed.WriteMessage("\n[다온CAD] 사면 높이 {0:0.0}m (소단 {1}개소) 전개가 완료되었습니다.\n",
                Math.Abs(totalH), Math.Max(0, (int)Math.Floor(Math.Abs(totalH) / Settings.StepHeight)));
        }

        private static void EnsureBermLayers(Database db, Transaction tr)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForWrite);
            var layers = new[]
            {
                new { Name = Settings.SlopeLayer, ColorIndex = (short)4 },     // Cyan
                new { Name = Settings.DitchLayer, ColorIndex = (short)2 },     // Yellow
            };

            foreach (var item in layers)
            {
                if (!lt.Has(item.Name))
                {
                    var ltr = new LayerTableRecord
                    {
                        Name = item.Name,
                        Color = Color.FromColorIndex(ColorMethod.ByAci, item.ColorIndex)
                    };
                    lt.Add(ltr);
                    global::DaonCad.Core.AnnotationFont.Register(tr, ltr, true);
                }
            }
        }

        private static void DrawBermDitch(BlockTableRecord btr, Transaction tr, Point3d pt, BermDitchKind kind, string layer)
        {
            var pl = new Polyline();
            if (kind == BermDitchKind.VDitch)
            {
                // V형 측구 (폭 0.4m, 깊이 0.3m)
                pl.AddVertexAt(0, new Point2d(pt.X - 0.2, pt.Y), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(pt.X, pt.Y - 0.3), 0, 0, 0);
                pl.AddVertexAt(2, new Point2d(pt.X + 0.2, pt.Y), 0, 0, 0);
            }
            else
            {
                // U형 플룸관 (300x300)
                pl.AddVertexAt(0, new Point2d(pt.X - 0.15, pt.Y), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(pt.X - 0.15, pt.Y - 0.3), 0, 0, 0);
                pl.AddVertexAt(2, new Point2d(pt.X + 0.15, pt.Y - 0.3), 0, 0, 0);
                pl.AddVertexAt(3, new Point2d(pt.X + 0.15, pt.Y), 0, 0, 0);
            }

            pl.Layer = layer;
            pl.Color = Color.FromColorIndex(ColorMethod.ByAci, 2); // Yellow
            btr.AppendEntity(pl);
            global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
        }
    }
}

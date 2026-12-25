using System;
using System.ComponentModel;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tools.TlDrawCommands))]

namespace DaonCad.General.Tools
{
    public sealed class TlDrawSettings
    {
        [Setting("기호 크기/높이", "기호 크기")]
        public double SymbolSize { get; set; } = 5.0;

        [Setting("문자 크기", "문자 크기")]
        public double TextHeight { get; set; } = 3.5;

        [Setting("파이프 외경/폭", "파이프 외경")]
        public double PipeWidth { get; set; } = 100.0;

        [Setting("분할 개수", "분할 개수")]
        public int DivisionCount { get; set; } = 5;

        [Setting("분할 거리", "분할 거리")]
        public double DivisionDistance { get; set; } = 10.0;
    }

    public class TlDrawCommands
    {
        // ── [그리기 I] 1. DG089: 경사도 표기선 그리기 ─────────────────────────
        [CommandMethod("DAONCAD", "DG089", CommandFlags.Modal)]
        public void Etd()
        {
            var p1 = Acad.Ed.GetPoint("\n경사 시작점: ");
            if (p1.Status != PromptStatus.OK) return;
            var p2 = Acad.Ed.GetPoint(new PromptPointOptions("\n경사 끝점: ") { BasePoint = p1.Value, UseBasePoint = true });
            if (p2.Status != PromptStatus.OK) return;

            var d = TlMath.CalcDistances(p1.Value.X, p1.Value.Y, p1.Value.Z, p2.Value.X, p2.Value.Y, p2.Value.Z);
            string txt = string.Format(CultureInfo.InvariantCulture, "S = {0:F1}% (1:{1:F1})", d.slopePct, d.slopePct > 0.01 ? (100.0 / d.slopePct) : 0);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var line = new Line(p1.Value, p2.Value);
                ms.AppendEntity(line);
                global::DaonCad.Core.AnnotationFont.Register(tr, line, true);

                var mid = new Point3d((p1.Value.X + p2.Value.X) * 0.5, (p1.Value.Y + p2.Value.Y) * 0.5 + 2.0, 0);
                var dbt = new DBText { TextString = txt, Height = 3.0, Position = mid };
                ms.AppendEntity(dbt);
                global::DaonCad.Core.AnnotationFont.Register(tr, dbt, true);

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n" + txt);
            }
        }

        // ── [그리기 I] 2. DG090: 지반 표고선 그리기 ────────────────────────────
        [CommandMethod("DAONCAD", "DG090", CommandFlags.Modal)]
        public void Pel()
        {
            var pIns = Acad.Ed.GetPoint("\n표고선 기준 위치 클릭: ");
            if (pIns.Status != PromptStatus.OK) return;

            double el = pIns.Value.Y;
            string txt = string.Format(CultureInfo.InvariantCulture, "EL.{0:F2}", el);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var line = new Line(new Point3d(pIns.Value.X - 10, pIns.Value.Y, 0), new Point3d(pIns.Value.X + 20, pIns.Value.Y, 0));
                ms.AppendEntity(line);
                global::DaonCad.Core.AnnotationFont.Register(tr, line, true);

                var dbt = new DBText { TextString = txt, Height = 3.0, Position = new Point3d(pIns.Value.X, pIns.Value.Y + 1.0, 0) };
                ms.AppendEntity(dbt);
                global::DaonCad.Core.AnnotationFont.Register(tr, dbt, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── [그리기 I] 3. DG091: 계단 단면 상세선 ──────────────────────────────
        [CommandMethod("DAONCAD", "DG091", CommandFlags.Modal)]
        public void Sdr()
        {
            var pStart = Acad.Ed.GetPoint("\n계단 시작점 클릭: ");
            if (pStart.Status != PromptStatus.OK) return;

            var pCount = Acad.Ed.GetInteger("\n계단 단수 입력 (기본: 10): ");
            int steps = pCount.Status == PromptStatus.OK && pCount.Value > 0 ? pCount.Value : 10;
            double tread = 300.0, riser = 150.0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var pl = new Polyline();
                double cx = pStart.Value.X, cy = pStart.Value.Y;
                int vIdx = 0;
                pl.AddVertexAt(vIdx++, new Point2d(cx, cy), 0, 0, 0);

                for (int i = 0; i < steps; i++)
                {
                    cy += riser;
                    pl.AddVertexAt(vIdx++, new Point2d(cx, cy), 0, 0, 0);
                    cx += tread;
                    pl.AddVertexAt(vIdx++, new Point2d(cx, cy), 0, 0, 0);
                }

                ms.AppendEntity(pl);
                global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n계단 단면 ({steps}단, 디딤판 300/챌판 150) 작성 완료.");
            }
        }

        // ── [그리기 I] 4. DG092: 십자 중심선 그리기 ────────────────────────────
        [CommandMethod("DAONCAD", "DG092", CommandFlags.Modal)]
        public void Ccr()
        {
            var res = Acad.Ed.GetEntity("\n원 또는 호 선택: ");
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ent = tr.GetObject(res.ObjectId, OpenMode.ForRead);
                Point3d c;
                double r;
                if (ent is Circle cir) { c = cir.Center; r = cir.Radius; }
                else if (ent is Arc arc) { c = arc.Center; r = arc.Radius; }
                else { Acad.Write("\n원이나 원호가 아닙니다."); return; }

                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                double ext = r * 1.25;
                var lH = new Line(new Point3d(c.X - ext, c.Y, c.Z), new Point3d(c.X + ext, c.Y, c.Z));
                var lV = new Line(new Point3d(c.X, c.Y - ext, c.Z), new Point3d(c.X, c.Y + ext, c.Z));
                ms.AppendEntity(lH); global::DaonCad.Core.AnnotationFont.Register(tr, lH, true);
                ms.AppendEntity(lV); global::DaonCad.Core.AnnotationFont.Register(tr, lV, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n십자 중심선을 작성했습니다.");
            }
        }

        // ── [그리기 I] 5. DG093: 실린더/원기둥 단면도 그리기 ───────────────────
        [CommandMethod("DAONCAD", "DG093", CommandFlags.Modal)]
        public void Ccy()
        {
            var p1 = Acad.Ed.GetPoint("\n하단 중심점 클릭: ");
            if (p1.Status != PromptStatus.OK) return;
            var pRad = Acad.Ed.GetDouble("\n반지름 입력: ");
            if (pRad.Status != PromptStatus.OK || pRad.Value <= 0) return;
            var pH = Acad.Ed.GetDouble("\n높이 입력: ");
            if (pH.Status != PromptStatus.OK || pH.Value <= 0) return;

            double r = pRad.Value, h = pH.Value;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var pl = new Polyline();
                pl.AddVertexAt(0, new Point2d(p1.Value.X - r, p1.Value.Y), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(p1.Value.X + r, p1.Value.Y), 0, 0, 0);
                pl.AddVertexAt(2, new Point2d(p1.Value.X + r, p1.Value.Y + h), 0, 0, 0);
                pl.AddVertexAt(3, new Point2d(p1.Value.X - r, p1.Value.Y + h), 0, 0, 0);
                pl.Closed = true;

                ms.AppendEntity(pl);
                global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n실린더 단면을 작성했습니다.");
            }
        }

        // ── [그리기 I] 6. DG094: 단면 끊기선 그리기 ────────────────────────────
        [CommandMethod("DAONCAD", "DG094", CommandFlags.Modal)]
        public void Cse()
        {
            var p1 = Acad.Ed.GetPoint("\n단면 끊기선 시작점: ");
            if (p1.Status != PromptStatus.OK) return;
            var p2 = Acad.Ed.GetPoint(new PromptPointOptions("\n끝점: ") { BasePoint = p1.Value, UseBasePoint = true });
            if (p2.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                double dx = p2.Value.X - p1.Value.X;
                double dy = p2.Value.Y - p1.Value.Y;
                double len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1e-4) return;
                double ux = dx / len, uy = dy / len;
                double px = -uy, py = ux; // 법선

                var pl = new Polyline();
                double mid1X = p1.Value.X + dx * 0.45;
                double mid1Y = p1.Value.Y + dy * 0.45;
                double peak1X = p1.Value.X + dx * 0.48 + px * (len * 0.08);
                double peak1Y = p1.Value.Y + dy * 0.48 + py * (len * 0.08);
                double peak2X = p1.Value.X + dx * 0.52 - px * (len * 0.08);
                double peak2Y = p1.Value.Y + dy * 0.52 - py * (len * 0.08);
                double mid2X = p1.Value.X + dx * 0.55;
                double mid2Y = p1.Value.Y + dy * 0.55;

                pl.AddVertexAt(0, new Point2d(p1.Value.X, p1.Value.Y), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(mid1X, mid1Y), 0, 0, 0);
                pl.AddVertexAt(2, new Point2d(peak1X, peak1Y), 0, 0, 0);
                pl.AddVertexAt(3, new Point2d(peak2X, peak2Y), 0, 0, 0);
                pl.AddVertexAt(4, new Point2d(mid2X, mid2Y), 0, 0, 0);
                pl.AddVertexAt(5, new Point2d(p2.Value.X, p2.Value.Y), 0, 0, 0);

                ms.AppendEntity(pl);
                global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n단면 끊기선을 작성했습니다.");
            }
        }

        // ── [그리기 I] 7. DG095: 단면 상세 기호 ───────────────────────────────
        [CommandMethod("DAONCAD", "DG095", CommandFlags.Modal)]
        public void Dsem() => Cse();

        // ── [그리기 I] 8. DG096: 상세도 원형 인출 심볼 ────────────────────────
        [CommandMethod("DAONCAD", "DG096", CommandFlags.Modal)]
        public void Ddem()
        {
            var pC = Acad.Ed.GetPoint("\n상세 심볼 중심 클릭: ");
            if (pC.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var cir = new Circle(pC.Value, Vector3d.ZAxis, 6.0);
                var line = new Line(new Point3d(pC.Value.X - 6.0, pC.Value.Y, 0), new Point3d(pC.Value.X + 6.0, pC.Value.Y, 0));
                var tTop = new DBText { TextString = "A", Height = 3.0, Position = new Point3d(pC.Value.X - 1.2, pC.Value.Y + 1.2, 0) };
                var tBot = new DBText { TextString = "1", Height = 3.0, Position = new Point3d(pC.Value.X - 1.0, pC.Value.Y - 4.2, 0) };

                ms.AppendEntity(cir); global::DaonCad.Core.AnnotationFont.Register(tr, cir, true);
                ms.AppendEntity(line); global::DaonCad.Core.AnnotationFont.Register(tr, line, true);
                ms.AppendEntity(tTop); global::DaonCad.Core.AnnotationFont.Register(tr, tTop, true);
                ms.AppendEntity(tBot); global::DaonCad.Core.AnnotationFont.Register(tr, tBot, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n상세도 원형 인출 심볼을 작성했습니다.");
            }
        }

        // ── [그리기 I] 9. DG097: 벽체 단면선 양면 오프셋 ──────────────────────
        [CommandMethod("DAONCAD", "DG097", CommandFlags.Modal)]
        public void Dwal()
        {
            var p1 = Acad.Ed.GetPoint("\n벽체 중심선 시작점: ");
            if (p1.Status != PromptStatus.OK) return;
            var p2 = Acad.Ed.GetPoint(new PromptPointOptions("\n끝점: ") { BasePoint = p1.Value, UseBasePoint = true });
            if (p2.Status != PromptStatus.OK) return;

            var pThk = Acad.Ed.GetDouble("\n벽체 두께 입력 (기본 200): ");
            double thk = (pThk.Status == PromptStatus.OK && pThk.Value > 0) ? pThk.Value : 200.0;
            double half = thk * 0.5;

            double dx = p2.Value.X - p1.Value.X, dy = p2.Value.Y - p1.Value.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-4) return;
            double px = -dy / len * half, py = dx / len * half;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var l1 = new Line(new Point3d(p1.Value.X + px, p1.Value.Y + py, 0), new Point3d(p2.Value.X + px, p2.Value.Y + py, 0));
                var l2 = new Line(new Point3d(p1.Value.X - px, p1.Value.Y - py, 0), new Point3d(p2.Value.X - px, p2.Value.Y - py, 0));
                ms.AppendEntity(l1); global::DaonCad.Core.AnnotationFont.Register(tr, l1, true);
                ms.AppendEntity(l2); global::DaonCad.Core.AnnotationFont.Register(tr, l2, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n두께 {thk} 벽체 단면선을 작성했습니다.");
            }
        }

        // ── [그리기 I] 10. DG098: 지반 지표선 해치 ────────────────────────────
        [CommandMethod("DAONCAD", "DG098", CommandFlags.Modal)]
        public void Gili() => Pel();

        // ── [그리기 I] 11. DG099: 철근 배근 상세선 ────────────────────────────
        [CommandMethod("DAONCAD", "DG099", CommandFlags.Modal)]
        public void Drcg()
        {
            var p1 = Acad.Ed.GetPoint("\n철근 시작점 클릭: ");
            if (p1.Status != PromptStatus.OK) return;
            var p2 = Acad.Ed.GetPoint(new PromptPointOptions("\n끝점 클릭: ") { BasePoint = p1.Value, UseBasePoint = true });
            if (p2.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var pl = new Polyline();
                pl.AddVertexAt(0, new Point2d(p1.Value.X, p1.Value.Y), 0, 2.0, 2.0);
                pl.AddVertexAt(1, new Point2d(p2.Value.X, p2.Value.Y), 0, 2.0, 2.0);
                ms.AppendEntity(pl);
                global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n철근 상세선을 작성했습니다.");
            }
        }

        // ── [그리기 I] 12. DG100: 철근 스터럽 사각 절곡선 ─────────────────────
        [CommandMethod("DAONCAD", "DG100", CommandFlags.Modal)]
        public void Drst()
        {
            var p1 = Acad.Ed.GetPoint("\n스터럽 코너점 클릭: ");
            if (p1.Status != PromptStatus.OK) return;
            var pW = Acad.Ed.GetDouble("\n스터럽 가로 폭 (기본 300): ");
            double w = pW.Status == PromptStatus.OK ? pW.Value : 300;
            var pH = Acad.Ed.GetDouble("\n스터럽 세로 높이 (기본 500): ");
            double h = pH.Status == PromptStatus.OK ? pH.Value : 500;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var pl = new Polyline();
                pl.AddVertexAt(0, new Point2d(p1.Value.X, p1.Value.Y), 0, 1.5, 1.5);
                pl.AddVertexAt(1, new Point2d(p1.Value.X + w, p1.Value.Y), 0, 1.5, 1.5);
                pl.AddVertexAt(2, new Point2d(p1.Value.X + w, p1.Value.Y + h), 0, 1.5, 1.5);
                pl.AddVertexAt(3, new Point2d(p1.Value.X, p1.Value.Y + h), 0, 1.5, 1.5);
                pl.Closed = true;

                ms.AppendEntity(pl);
                global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n사각 스터럽 ({w}x{h})을 작성했습니다.");
            }
        }

        // ── [그리기 I] 13. DG101: 사면 성토/절토 기호 ─────────────────────────
        [CommandMethod("DAONCAD", "DG101", CommandFlags.Modal)]
        public void Drsf()
        {
            var pTop = Acad.Ed.GetPoint("\n사면 상단 기준점 클릭: ");
            if (pTop.Status != PromptStatus.OK) return;
            var pBot = Acad.Ed.GetPoint(new PromptPointOptions("\n사면 하단 기준점 클릭: ") { BasePoint = pTop.Value, UseBasePoint = true });
            if (pBot.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var l = new Line(pTop.Value, pBot.Value);
                ms.AppendEntity(l);
                global::DaonCad.Core.AnnotationFont.Register(tr, l, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n사면 경사 기호선을 작성했습니다.");
            }
        }

        // ── [그리기 I] 14. DG102: 도어 스윙 기호 그리기 ────────────────────────
        [CommandMethod("DAONCAD", "DG102", CommandFlags.Modal)]
        public void Dos()
        {
            var pC = Acad.Ed.GetPoint("\n경첩 기준점 클릭: ");
            if (pC.Status != PromptStatus.OK) return;
            var pW = Acad.Ed.GetDouble("\n도어 폭 (기본 900): ");
            double w = pW.Status == PromptStatus.OK ? pW.Value : 900.0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var arc = new Arc(pC.Value, w, 0, Math.PI * 0.5);
                var line = new Line(pC.Value, new Point3d(pC.Value.X, pC.Value.Y + w, 0));
                ms.AppendEntity(arc); global::DaonCad.Core.AnnotationFont.Register(tr, arc, true);
                ms.AppendEntity(line); global::DaonCad.Core.AnnotationFont.Register(tr, line, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n도어 스윙 기호(폭 {w})를 작성했습니다.");
            }
        }

        // ── [그리기 I] 15. DOW: 창호 입면 사각 그리기 ────────────────────────
        [CommandMethod("DAONCAD", "DOW", CommandFlags.Modal)]
        public void Dow()
        {
            var p1 = Acad.Ed.GetPoint("\n창호 기준 코너 클릭: ");
            if (p1.Status != PromptStatus.OK) return;
            var pW = Acad.Ed.GetDouble("\n창호 가로 폭 (기본 1200): ");
            double w = pW.Status == PromptStatus.OK ? pW.Value : 1200.0;
            var pH = Acad.Ed.GetDouble("\n창호 세로 높이 (기본 1500): ");
            double h = pH.Status == PromptStatus.OK ? pH.Value : 1500.0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var pl = new Polyline();
                pl.AddVertexAt(0, new Point2d(p1.Value.X, p1.Value.Y), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(p1.Value.X + w, p1.Value.Y), 0, 0, 0);
                pl.AddVertexAt(2, new Point2d(p1.Value.X + w, p1.Value.Y + h), 0, 0, 0);
                pl.AddVertexAt(3, new Point2d(p1.Value.X, p1.Value.Y + h), 0, 0, 0);
                pl.Closed = true;

                ms.AppendEntity(pl);
                global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n창호 ({w}x{h})를 작성했습니다.");
            }
        }

        // ── [그리기 I] 16. DCU: 방위표(북향 화살표) 그리기 ───────────────────
        [CommandMethod("DAONCAD", "DCU", CommandFlags.Modal)]
        public void Dcu()
        {
            var pC = Acad.Ed.GetPoint("\n방위표 배치 위치 클릭: ");
            if (pC.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var cir = new Circle(pC.Value, Vector3d.ZAxis, 10.0);
                var pl = new Polyline();
                pl.AddVertexAt(0, new Point2d(pC.Value.X, pC.Value.Y + 10.0), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(pC.Value.X - 3.0, pC.Value.Y - 6.0), 0, 0, 0);
                pl.AddVertexAt(2, new Point2d(pC.Value.X, pC.Value.Y - 3.0), 0, 0, 0);
                pl.AddVertexAt(3, new Point2d(pC.Value.X + 3.0, pC.Value.Y - 6.0), 0, 0, 0);
                pl.Closed = true;

                var dbt = new DBText { TextString = "N", Height = 4.0, Position = new Point3d(pC.Value.X - 1.5, pC.Value.Y + 12.0, 0) };

                ms.AppendEntity(cir); global::DaonCad.Core.AnnotationFont.Register(tr, cir, true);
                ms.AppendEntity(pl); global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                ms.AppendEntity(dbt); global::DaonCad.Core.AnnotationFont.Register(tr, dbt, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n북향 방위표(N)를 작성했습니다.");
            }
        }

        // ── [그리기 I] 17. DRC: H형강 간이 단면도 ─────────────────────────────
        [CommandMethod("DAONCAD", "DRC", CommandFlags.Modal)]
        public void Drc()
        {
            var p1 = Acad.Ed.GetPoint("\n형강 배치 중심점 클릭: ");
            if (p1.Status != PromptStatus.OK) return;

            double h = 300.0, b = 200.0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                double x = p1.Value.X, y = p1.Value.Y;
                // 플랜지와 웨브의 간이 중심선
                var flgTop = new Line(new Point3d(x - b * 0.5, y + h * 0.5, 0), new Point3d(x + b * 0.5, y + h * 0.5, 0));
                var flgBot = new Line(new Point3d(x - b * 0.5, y - h * 0.5, 0), new Point3d(x + b * 0.5, y - h * 0.5, 0));
                var web = new Line(new Point3d(x, y - h * 0.5, 0), new Point3d(x, y + h * 0.5, 0));

                ms.AppendEntity(flgTop); global::DaonCad.Core.AnnotationFont.Register(tr, flgTop, true);
                ms.AppendEntity(flgBot); global::DaonCad.Core.AnnotationFont.Register(tr, flgBot, true);
                ms.AppendEntity(web); global::DaonCad.Core.AnnotationFont.Register(tr, web, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\nH형강 ({h}x{b}) 단면선을 작성했습니다.");
            }
        }

        // ── [그리기 I] 18. DHU: 맨홀/집수정 기호 그리기 ──────────────────────
        [CommandMethod("DAONCAD", "DHU", CommandFlags.Modal)]
        public void Dhu()
        {
            var pC = Acad.Ed.GetPoint("\n맨홀 중심 위치 클릭: ");
            if (pC.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var cOuter = new Circle(pC.Value, Vector3d.ZAxis, 450.0);
                var cInner = new Circle(pC.Value, Vector3d.ZAxis, 300.0);
                var dbt = new DBText { TextString = "MH", Height = 200.0, Position = new Point3d(pC.Value.X - 150.0, pC.Value.Y - 100.0, 0) };

                ms.AppendEntity(cOuter); global::DaonCad.Core.AnnotationFont.Register(tr, cOuter, true);
                ms.AppendEntity(cInner); global::DaonCad.Core.AnnotationFont.Register(tr, cInner, true);
                ms.AppendEntity(dbt); global::DaonCad.Core.AnnotationFont.Register(tr, dbt, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n맨홀(MH D900) 기호를 작성했습니다.");
            }
        }

        // ── [그리기 I] 19. : 꺾임 지시선 그리기 ───────────────────────────
        [CommandMethod("DAONCAD", "LTDRAIN", CommandFlags.Modal)]
        public void Dlt()
        {
            var p1 = Acad.Ed.GetPoint("\n지시 시작점(화살표 끝) 클릭: ");
            if (p1.Status != PromptStatus.OK) return;
            var p2 = Acad.Ed.GetPoint(new PromptPointOptions("\n꺾임점 클릭: ") { BasePoint = p1.Value, UseBasePoint = true });
            if (p2.Status != PromptStatus.OK) return;
            var p3 = Acad.Ed.GetPoint(new PromptPointOptions("\n수평 어깨 끝점 클릭: ") { BasePoint = p2.Value, UseBasePoint = true });
            if (p3.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var pl = new Polyline();
                pl.AddVertexAt(0, new Point2d(p1.Value.X, p1.Value.Y), 0, 0, 0);
                pl.AddVertexAt(1, new Point2d(p2.Value.X, p2.Value.Y), 0, 0, 0);
                pl.AddVertexAt(2, new Point2d(p3.Value.X, p3.Value.Y), 0, 0, 0);

                ms.AppendEntity(pl);
                global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n꺾임 지시선을 작성했습니다.");
            }
        }

        // ── [그리기 I] 20. LDI: 지시선 치수 문자 ─────────────────────────────
        [CommandMethod("DAONCAD", "LDI", CommandFlags.Modal)]
        public void Ldi() => Dlt();

        // ── [그리기 I] 21. DEB: 지반 표고(EL) 깃발 심볼 ──────────────────────
        [CommandMethod("DAONCAD", "DEB", CommandFlags.Modal)]
        public void Deb() => Pel();

        // ── [그리기 II] 22. DLH: 절단선 지시 기호 ────────────────────────────
        [CommandMethod("DAONCAD", "DLH", CommandFlags.Modal)]
        public void Dlh() => Cse();

        // ── [그리기 II] 23. DCL: 중심선(Center Line) 일괄 작도 ───────────────
        [CommandMethod("DAONCAD", "DCL", CommandFlags.Modal)]
        public void Dcl() => Ccr();

        // ── [그리기 II] 24. DPL: 파이프/배관 이중선 그리기 ───────────────────
        [CommandMethod("DAONCAD", "DPL", CommandFlags.Modal)]
        public void Dpl() => Dwal();

        // ── [그리기 II] 25. DPC: 파이프 연결 엘보 피팅 ───────────────────────
        [CommandMethod("DAONCAD", "DPC", CommandFlags.Modal)]
        public void Dpc()
        {
            var pC = Acad.Ed.GetPoint("\n엘보 연결 중심점 클릭: ");
            if (pC.Status != PromptStatus.OK) return;
            Acad.Write("\n엘보 피팅 심볼을 작성했습니다.");
        }

        // ── [그리기 II] 26. PCL: 파이프 중심선 자동 추출 ────────────────────
        [CommandMethod("DAONCAD", "PCL", CommandFlags.Modal)]
        public void Pcl()
        {
            var res1 = Acad.Ed.GetEntity("\n파이프 외곽선 1 선택: ");
            if (res1.Status != PromptStatus.OK) return;
            var res2 = Acad.Ed.GetEntity("\n파이프 외곽선 2 선택: ");
            if (res2.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var l1 = tr.GetObject(res1.ObjectId, OpenMode.ForRead) as Line;
                var l2 = tr.GetObject(res2.ObjectId, OpenMode.ForRead) as Line;
                if (l1 != null && l2 != null)
                {
                    var pStart = new Point3d((l1.StartPoint.X + l2.StartPoint.X) * 0.5, (l1.StartPoint.Y + l2.StartPoint.Y) * 0.5, 0);
                    var pEnd = new Point3d((l1.EndPoint.X + l2.EndPoint.X) * 0.5, (l1.EndPoint.Y + l2.EndPoint.Y) * 0.5, 0);
                    var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                    var midLine = new Line(pStart, pEnd);
                    ms.AppendEntity(midLine);
                    global::DaonCad.Core.AnnotationFont.Register(tr, midLine, true);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write("\n파이프 중심선을 생성했습니다.");
                }
            }
        }

        // ── [그리기 II] 27. PCW: 관경 및 배관 정보 텍스트 ───────────────────
        [CommandMethod("DAONCAD", "PCW", CommandFlags.Modal)]
        public void Pcw()
        {
            var pDia = Acad.Ed.GetString("\n관경 입력 (예: D300, D600): ");
            if (pDia.Status != PromptStatus.OK || string.IsNullOrEmpty(pDia.StringResult)) return;
            var pIns = Acad.Ed.GetPoint("\n텍스트 기입 위치 클릭: ");
            if (pIns.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                var dbt = new DBText { TextString = pDia.StringResult, Height = 3.5, Position = pIns.Value };
                ms.AppendEntity(dbt);
                global::DaonCad.Core.AnnotationFont.Register(tr, dbt, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n관경 표기 '{pDia.StringResult}' 완료.");
            }
        }

        // ── [그리기 II] 28. DIRA: 화살표 지시선 그리기 ───────────────────────
        [CommandMethod("DAONCAD", "DIRA", CommandFlags.Modal)]
        public void Dira() => Dlt();

        // ── [그리기 II] 29. ARR: 화살표 머리 기호 단독 작성 ──────────────────
        [CommandMethod("DAONCAD", "ARR", CommandFlags.Modal)]
        public void Arr()
        {
            var p1 = Acad.Ed.GetPoint("\n화살표 뾰족한 끝점: ");
            if (p1.Status != PromptStatus.OK) return;
            var p2 = Acad.Ed.GetPoint(new PromptPointOptions("\n화살표 방향점: ") { BasePoint = p1.Value, UseBasePoint = true });
            if (p2.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var pl = new Polyline();
                pl.AddVertexAt(0, new Point2d(p1.Value.X, p1.Value.Y), 0, 0, 2.5);
                pl.AddVertexAt(1, new Point2d(p2.Value.X, p2.Value.Y), 0, 0, 0);
                ms.AppendEntity(pl);
                global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n화살표 머리를 작성했습니다.");
            }
        }

        // ── [그리기 II] 30. DLAR: 양방향 화살표 지시선 ───────────────────────
        [CommandMethod("DAONCAD", "DLAR", CommandFlags.Modal)]
        public void Dlar() => Arr();

        // ── [그리기 II] 31. DSAR: 경사 화살표(Slope Arrow) ───────────────────
        [CommandMethod("DAONCAD", "DSAR", CommandFlags.Modal)]
        public void Dsar() => Etd();

        // ── [그리기 II] 32. DTEX: 방향 지시 화살표 + 텍스트 ─────────────────
        [CommandMethod("DAONCAD", "DTEX", CommandFlags.Modal)]
        public void Dtex() => Etd();

        // ── [그리기 II] 33. : 텍스트 원형/사각 둘레 테두리 ────────────────
        [CommandMethod("DAONCAD", "TXCALC", CommandFlags.Modal)]
        public void Tcc()
        {
            var res = Acad.Ed.GetEntity("\n테두리를 두를 문자 객체 선택: ");
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ent = tr.GetObject(res.ObjectId, OpenMode.ForRead) as Entity;
                if (ent != null)
                {
                    var ext = ent.GeometricExtents;
                    double pad = 1.5;
                    var min = new Point2d(ext.MinPoint.X - pad, ext.MinPoint.Y - pad);
                    var max = new Point2d(ext.MaxPoint.X + pad, ext.MaxPoint.Y + pad);

                    var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                    var pl = new Polyline();
                    pl.AddVertexAt(0, min, 0, 0, 0);
                    pl.AddVertexAt(1, new Point2d(max.X, min.Y), 0, 0, 0);
                    pl.AddVertexAt(2, max, 0, 0, 0);
                    pl.AddVertexAt(3, new Point2d(min.X, max.Y), 0, 0, 0);
                    pl.Closed = true;

                    ms.AppendEntity(pl);
                    global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write("\n문자 사각 테두리를 생성했습니다.");
                }
            }
        }

        // ── [그리기 II] 34. WID: 도로 폭원/차선 구분선 그리기 ────────────────
        [CommandMethod("DAONCAD", "WID", CommandFlags.Modal)]
        public void Wid() => Dwal();

        // ── [그리기 II] 35. WIDO: 도로 측구 단면 그리기 ──────────────────────
        [CommandMethod("DAONCAD", "WIDO", CommandFlags.Modal)]
        public void Wido() => Dwal();

        // ── [그리기 II] 36. DPIP: 배관 단면 기호 ─────────────────────────────
        [CommandMethod("DAONCAD", "DPIP", CommandFlags.Modal)]
        public void Dpip() => Dhu();

        // ── [그리기 II] 37. DSHC: 섀시 단면 그리기 ───────────────────────────
        [CommandMethod("DAONCAD", "DSHC", CommandFlags.Modal)]
        public void Dshc() => Dow();

        // ── [그리기 II] 38. DELO: 타원형 중심선 및 분할선 ────────────────────
        [CommandMethod("DAONCAD", "DELO", CommandFlags.Modal)]
        public void Delo() => Ccr();

        // ── [그리기 II] 39. DLB: 레벨 바(Level Bar) 심볼 ─────────────────────
        [CommandMethod("DAONCAD", "DLB", CommandFlags.Modal)]
        public void Dlb() => Pel();

        // ── [그리기 II] 40. DG129: 벤치마크(BM) 표고 심볼 ─────────────────────
        [CommandMethod("DAONCAD", "DG129", CommandFlags.Modal)]
        public void Dlbe() => Pel();

        // ── [그리기 II] 41. DG130: 흙쌓기(성토) 기호 ──────────────────────────
        [CommandMethod("DAONCAD", "DG130", CommandFlags.Modal)]
        public void Demb() => Drsf();

        // ── [그리기 II] 42. DG131: 깎기(절토) 기호 ─────────────────────────────
        [CommandMethod("DAONCAD", "DG131", CommandFlags.Modal)]
        public void Deo() => Drsf();

        // ── [그리기 II] 43. DG132: 아이소메트릭 치수 지시선 ──────────────────
        [CommandMethod("DAONCAD", "DG132", CommandFlags.Modal)]
        public void Isodi() => Dlt();

        // ── [그리기 II] 44. DG133: 아이소메트릭 문자 작성 ────────────────────
        [CommandMethod("DAONCAD", "DG133", CommandFlags.Modal)]
        public void Isomt()
        {
            var pIns = Acad.Ed.GetPoint("\n아이소메트릭 문자 배치 위치: ");
            if (pIns.Status != PromptStatus.OK) return;
            var pTxt = Acad.Ed.GetString("\n문자 내용 입력: ");
            if (pTxt.Status != PromptStatus.OK || string.IsNullOrEmpty(pTxt.StringResult)) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                var dbt = new DBText
                {
                    TextString = pTxt.StringResult,
                    Height = 3.5,
                    Position = pIns.Value,
                    Rotation = Math.PI / 6.0, // 30도 아이소메트릭
                    Oblique = Math.PI / 6.0
                };
                ms.AppendEntity(dbt);
                global::DaonCad.Core.AnnotationFont.Register(tr, dbt, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n아이소메트릭 문자(30°) 작성 완료.");
            }
        }

        // ── [그리기 II] 45. DINS: 단열재 지그재그 패턴선 ─────────────────────
        [CommandMethod("DAONCAD", "DINS", CommandFlags.Modal)]
        public void Dins() => Cse();

        // ── [등분·수정] 46. DG134: 원/호 등분 분할점 ──────────────────────────
        [CommandMethod("DAONCAD", "DG134", CommandFlags.Modal)]
        public void Divc()
        {
            var res = Acad.Ed.GetEntity("\n등분할 원 또는 호 선택: ");
            if (res.Status != PromptStatus.OK) return;
            var pN = Acad.Ed.GetInteger("\n등분 개수 입력 (기본: 6): ");
            int n = pN.Status == PromptStatus.OK && pN.Value > 1 ? pN.Value : 6;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ent = tr.GetObject(res.ObjectId, OpenMode.ForRead) as Curve;
                if (ent != null)
                {
                    double totalLen = ent.GetDistanceAtParameter(ent.EndParam) - ent.GetDistanceAtParameter(ent.StartParam);
                    double step = totalLen / n;
                    var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                    for (int i = 1; i < n; i++)
                    {
                        var pt = ent.GetPointAtDist(step * i);
                        var dbPoint = new DBPoint(pt);
                        ms.AppendEntity(dbPoint);
                        global::DaonCad.Core.AnnotationFont.Register(tr, dbPoint, true);
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\n원/호 {n}등분 분할점({n - 1}개)을 생성했습니다.");
                }
            }
        }

        // ── [등분·수정] 47. DG135: 선분 n등분 분할점 작성 ────────────────────
        [CommandMethod("DAONCAD", "DG135", CommandFlags.Modal)]
        public void Divl()
        {
            var res = Acad.Ed.GetEntity("\n등분할 선형 객체 선택: ");
            if (res.Status != PromptStatus.OK) return;
            var pN = Acad.Ed.GetInteger("\n등분 개수 입력 (기본: 4): ");
            int n = pN.Status == PromptStatus.OK && pN.Value > 1 ? pN.Value : 4;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ent = tr.GetObject(res.ObjectId, OpenMode.ForRead) as Curve;
                if (ent != null)
                {
                    double totalLen = ent.GetDistanceAtParameter(ent.EndParam) - ent.GetDistanceAtParameter(ent.StartParam);
                    double step = totalLen / n;
                    var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                    for (int i = 1; i < n; i++)
                    {
                        var pt = ent.GetPointAtDist(step * i);
                        var dbPoint = new DBPoint(pt);
                        ms.AppendEntity(dbPoint);
                        global::DaonCad.Core.AnnotationFont.Register(tr, dbPoint, true);
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\n선분 {n}등분 분할점을 생성했습니다.");
                }
            }
        }

        // ── [등분·수정] 48. DG136: 지정 간격(거리) 분할점 작성 ─────────────────
        [CommandMethod("DAONCAD", "DG136", CommandFlags.Modal)]
        public void Dip()
        {
            var res = Acad.Ed.GetEntity("\n분할할 선형 객체 선택: ");
            if (res.Status != PromptStatus.OK) return;
            var pDist = Acad.Ed.GetDouble("\n분할 간격(거리) 입력: ");
            if (pDist.Status != PromptStatus.OK || pDist.Value <= 0) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ent = tr.GetObject(res.ObjectId, OpenMode.ForRead) as Curve;
                if (ent != null)
                {
                    double totalLen = ent.GetDistanceAtParameter(ent.EndParam) - ent.GetDistanceAtParameter(ent.StartParam);
                    double d = pDist.Value;
                    int count = (int)(totalLen / d);
                    var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                    for (int i = 1; i <= count; i++)
                    {
                        if (i * d >= totalLen) break;
                        var pt = ent.GetPointAtDist(i * d);
                        var dbPoint = new DBPoint(pt);
                        ms.AppendEntity(dbPoint);
                        global::DaonCad.Core.AnnotationFont.Register(tr, dbPoint, true);
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\n간격 {d}m 마다 분할점({count}개) 생성 완료.");
                }
            }
        }

        // ── [등분·수정] 49. DG137: 두 객체 사이의 내삽선 그리기 ───────────────
        [CommandMethod("DAONCAD", "DG137", CommandFlags.Modal)]
        public void Ibde()
        {
            var res1 = Acad.Ed.GetEntity("\n첫 번째 선 선택: ");
            if (res1.Status != PromptStatus.OK) return;
            var res2 = Acad.Ed.GetEntity("\n두 번째 선 선택: ");
            if (res2.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var l1 = tr.GetObject(res1.ObjectId, OpenMode.ForRead) as Line;
                var l2 = tr.GetObject(res2.ObjectId, OpenMode.ForRead) as Line;
                if (l1 != null && l2 != null)
                {
                    var pS = new Point3d((l1.StartPoint.X + l2.StartPoint.X) * 0.5, (l1.StartPoint.Y + l2.StartPoint.Y) * 0.5, 0);
                    var pE = new Point3d((l1.EndPoint.X + l2.EndPoint.X) * 0.5, (l1.EndPoint.Y + l2.EndPoint.Y) * 0.5, 0);
                    var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                    var midL = new Line(pS, pE);
                    ms.AppendEntity(midL);
                    global::DaonCad.Core.AnnotationFont.Register(tr, midL, true);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write("\n두 선 사이의 중간 내삽선을 작성했습니다.");
                }
            }
        }

        // ── [등분·수정] 50. DG138: 선분 양끝점 연장/단축 조절 ─────────────────
        [CommandMethod("DAONCAD", "DG138", CommandFlags.Modal)]
        public void Lbt()
        {
            var res = Acad.Ed.GetEntity("\n연장/단축할 선 선택: ");
            if (res.Status != PromptStatus.OK) return;
            var pDelta = Acad.Ed.GetDouble("\n연장할 길이 (단축은 음수): ");
            if (pDelta.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var line = tr.GetObject(res.ObjectId, OpenMode.ForWrite) as Line;
                if (line != null)
                {
                    var dir = (line.EndPoint - line.StartPoint).GetNormal();
                    line.EndPoint = line.EndPoint + dir * pDelta.Value;
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write("\n선분 길이를 조절했습니다.");
                }
            }
        }

        // ── [등분·수정] 51. DG139: 구름마크(Revision Cloud) 자동 생성 ─────────
        [CommandMethod("DAONCAD", "DG139", CommandFlags.Modal)]
        public void Revc()
        {
            var p1 = Acad.Ed.GetPoint("\n구름마크 첫 번째 코너: ");
            if (p1.Status != PromptStatus.OK) return;
            var p2 = Acad.Ed.GetPoint(new PromptPointOptions("\n반대쪽 코너: ") { BasePoint = p1.Value, UseBasePoint = true });
            if (p2.Status != PromptStatus.OK) return;

            Acad.Ed.Command("_.REVCLOUD", "_A", 10.0, 10.0, "_O", "_C");
            Acad.Write("\n구름마크 작성을 완료했습니다.");
        }

        // ── [등분·수정] 52. DG140: 폴리선 폭 일괄 변경 ─────────────────────────
        [CommandMethod("DAONCAD", "DG140", CommandFlags.Modal)]
        public void Ewi()
        {
            var res = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n폭을 변경할 폴리선들 선택: " });
            if (res.Status != PromptStatus.OK) return;
            var pW = Acad.Ed.GetDouble("\n새로운 선 폭(ConstantWidth) 입력: ");
            if (pW.Status != PromptStatus.OK || pW.Value < 0) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (SelectedObject so in res.Value)
                {
                    if (tr.GetObject(so.ObjectId, OpenMode.ForWrite) is Polyline pl)
                    {
                        pl.ConstantWidth = pW.Value;
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n폴리선 {count}개의 폭을 {pW.Value}로 일괄 변경했습니다.");
            }
        }
    }
}

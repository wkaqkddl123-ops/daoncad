using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using Application = Autodesk.AutoCAD.ApplicationServices.Application;

[assembly: CommandClass(typeof(DaonCad.General.Tools.TlBatchUtilCommands))]

namespace DaonCad.General.Tools
{
    public sealed class TlBatchSettings
    {
        [Setting("도면 기본 축척", "도면 축척")]
        public double DrawingScale { get; set; } = 100.0;

        [Setting("퍼지 반복 횟수", "반복 횟수")]
        public int PurgePasses { get; set; } = 3;
    }

    public class TlBatchUtilCommands
    {
        public sealed class BackgroundColorSettings { public int PreviousColor { get; set; } = 0; }
        public static int NormalizeBackgroundColor(int value) => value >= 0 && value <= 0xFFFFFF ? value : 0;
        // ── [계산·플롯·일괄] 1. DU011: 수식 계산기 ────────────────────────────
        [CommandMethod("DAONCAD", "DU011", CommandFlags.Modal)]
        public void Calc()
        {
            var pExpr = Acad.Ed.GetString("\n계산할 수식 입력 (예: 12.5*4+18): ");
            if (pExpr.Status != PromptStatus.OK || string.IsNullOrWhiteSpace(pExpr.StringResult)) return;

            double res = TlMath.EvaluateExpression(pExpr.StringResult);
            Acad.Write(string.Format(CultureInfo.InvariantCulture, "\n[DU011] {0} = {1}", pExpr.StringResult, res));
        }

        // ── [계산·플롯·일괄] 2. DU012: 다중 플롯 대화상자 ───────────────────────
        [CommandMethod("DAONCAD", "DU012", CommandFlags.Modal)]
        public void Mpl()
        {
            Acad.Write("\n다중 플롯(DU012) 대화상자를 호출합니다.");
            Acad.Ed.Command("_.PUBLISH");
        }

        // ── [계산·플롯·일괄] 3. DU013: 여러 DWG 일괄 처리 ─────────────────────
        [CommandMethod("DAONCAD", "DU013", CommandFlags.Session)]
        public void Mdwg()
        {
            var files = DrawingBatch.PickDrawings();
            if (files == null || files.Count == 0) { Acad.Write("\n선택한 도면이 없어 취소했습니다."); return; }
            var mode = Acad.AskKeyword("일괄 작업 [도면검사(A)/퍼지(P)] <도면검사>: ", new[] { "A", "P" }, "A");
            if (mode == null) return;
            var results = DrawingBatch.RunDetailed(files, (db, tr) =>
            {
                if (mode == "A")
                {
                    db.UpdateExt(true);
                    return "도면 읽기 검사 및 범위 갱신 완료";
                }
                var ids = new ObjectIdCollection();
                foreach (ObjectId id in (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead)) ids.Add(id);
                db.Purge(ids);
                int erased = 0;
                foreach (ObjectId id in ids) { var o = tr.GetObject(id, OpenMode.ForWrite, false); if (o != null && !o.IsErased) { o.Erase(); erased++; } }
                return "미사용 블록 " + erased + "개 정리";
            }, save: true, backup: true);
            int done = results.Count(x => x.Success), saved = results.Count(x => x.Saved), backedUp = results.Count(x => !string.IsNullOrEmpty(x.BackupPath));
            Acad.Write($"\n[DU013] 성공 {done}, 실패 {results.Count - done}, 저장 {saved}, 고유 백업 {backedUp}개.");
        }

        // ── [계산·플롯·일괄] 4. DU014: 다중 사각형 일괄 배치 ─────────────────
        [CommandMethod("DAONCAD", "DU014", CommandFlags.Modal)]
        public void Mrec()
        {
            var pW = Acad.Ed.GetDouble("\n사각형 가로 폭: ");
            if (pW.Status != PromptStatus.OK || pW.Value <= 0) return;
            var pH = Acad.Ed.GetDouble("\n사각형 세로 높이: ");
            if (pH.Status != PromptStatus.OK || pH.Value <= 0) return;

            while (true)
            {
                var pIns = Acad.Ed.GetPoint("\n사각형 배치 기준점 클릭 (종료: ESC): ");
                if (pIns.Status != PromptStatus.OK) break;

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                    var pl = new Polyline();
                    pl.AddVertexAt(0, new Point2d(pIns.Value.X, pIns.Value.Y), 0, 0, 0);
                    pl.AddVertexAt(1, new Point2d(pIns.Value.X + pW.Value, pIns.Value.Y), 0, 0, 0);
                    pl.AddVertexAt(2, new Point2d(pIns.Value.X + pW.Value, pIns.Value.Y + pH.Value), 0, 0, 0);
                    pl.AddVertexAt(3, new Point2d(pIns.Value.X, pIns.Value.Y + pH.Value), 0, 0, 0);
                    pl.Closed = true;

                    ms.AppendEntity(pl);
                    global::DaonCad.Core.AnnotationFont.Register(tr, pl, true);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
        }

        // ── [계산·플롯·일괄] 5. DU015: 이미지 다중 삽입 ───────────────────────
        [CommandMethod("DAONCAD", "DU015", CommandFlags.Modal)]
        public void Mini()
        {
            var files = PickImages();
            if (files == null || files.Length == 0) return;
            var p = Acad.Ed.GetPoint("\n첫 이미지 삽입점: ");
            if (p.Status != PromptStatus.OK) return;
            var gap = Acad.Ed.GetDouble("\n이미지 사이 간격 <120>: ");
            double step = gap.Status == PromptStatus.OK && gap.Value > 0 ? gap.Value : 120.0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                var dictId = RasterImageDef.GetImageDictionary(Acad.Db);
                if (dictId.IsNull) dictId = RasterImageDef.CreateImageDictionary(Acad.Db);
                var dict = (DBDictionary)tr.GetObject(dictId, OpenMode.ForWrite);
                RasterImage.EnableReactors(true);
                int count = 0, failed = 0;
                foreach (var file in files)
                {
                    try
                    {
                        string key = "DAON_IMG_" + Guid.NewGuid().ToString("N");
                        var def = new RasterImageDef { SourceFileName = file };
                        def.Load(); ObjectId defId = dict.SetAt(key, def); tr.AddNewlyCreatedDBObject(def, true);
                        double ratio = def.Size.X > 0 ? def.Size.Y / def.Size.X : 1.0;
                        var image = new RasterImage { ImageDefId = defId };
                        image.Orientation = new CoordinateSystem3d(
                            new Point3d(p.Value.X + count * step, p.Value.Y, p.Value.Z),
                            new Vector3d(100, 0, 0), new Vector3d(0, 100 * ratio, 0));
                        ObjectId imageId = space.AppendEntity(image); tr.AddNewlyCreatedDBObject(image, true); image.AssociateRasterDef(def);
                        if (imageId.IsNull) throw new InvalidOperationException("이미지 객체를 생성하지 못했습니다.");
                        count++;
                    }
                    catch (System.Exception ex) { failed++; Acad.Write("\n이미지 삽입 실패 " + Path.GetFileName(file) + ": " + ex.Message); }
                }
                tr.Commit();
                Acad.Write($"\n이미지 삽입 성공 {count}개, 실패 {failed}개.");
            }
        }

        // ── [계산·플롯·일괄] 6. DU016: 배치 탭 일괄 관리 ───────────────────────
        [CommandMethod("DAONCAD", "DU016", CommandFlags.Modal)]
        public void Brl()
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var dict = (DBDictionary)tr.GetObject(Acad.Db.LayoutDictionaryId, OpenMode.ForRead);
                Acad.Write($"\n도면 내 배치(Layout) 개수: {dict.Count}개");
                foreach (var entry in dict)
                {
                    Acad.Write($"\n- {entry.Key}");
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── [계산·플롯·일괄] 7. DU017: 캐시 및 메모리 정리 ───────────────────
        [CommandMethod("DAONCAD", "DU017", CommandFlags.Modal)]
        public void Ccad()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Acad.Write("\n.NET 메모리 가비지 컬렉션 및 캐시 정리를 수행했습니다.");
        }

        // ── [선택] 8. DU018: 동일 속성 객체 빠른 선택 ──────────────────────────
        [CommandMethod("DAONCAD", "DU018", CommandFlags.Modal)]
        public void Fse()
        {
            var res = Acad.Ed.GetEntity("\n기준 객체 선택: ");
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ent = tr.GetObject(res.ObjectId, OpenMode.ForRead) as Entity;
                if (ent != null)
                {
                    var filter = new SelectionFilter(new[]
                    {
                        new TypedValue((int)DxfCode.Start, ent.GetRXClass().DxfName),
                        new TypedValue((int)DxfCode.LayerName, ent.Layer)
                    });
                    var sel = Acad.Ed.SelectAll(filter);
                    if (sel.Status == PromptStatus.OK)
                    {
                        Acad.Ed.SetImpliedSelection(sel.Value.GetObjectIds());
                        Acad.Write($"\n동일 유형/레이어 객체 {sel.Value.Count}개가 선택되었습니다.");
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── [선택] 9. DU019: 동일 색상 객체 일괄 선택 ──────────────────────────
        [CommandMethod("DAONCAD", "DU019", CommandFlags.Modal)]
        public void Fsc()
        {
            var res = Acad.Ed.GetEntity("\n기준 색상 객체 선택: ");
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ent = tr.GetObject(res.ObjectId, OpenMode.ForRead) as Entity;
                if (ent != null)
                {
                    var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Color, ent.ColorIndex) });
                    var sel = Acad.Ed.SelectAll(filter);
                    if (sel.Status == PromptStatus.OK)
                    {
                        Acad.Ed.SetImpliedSelection(sel.Value.GetObjectIds());
                        Acad.Write($"\n색상 {ent.ColorIndex}번 객체 {sel.Value.Count}개가 선택되었습니다.");
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── [선택] 10. DU020: 동일 레이어 객체 일괄 선택 ───────────────────────
        [CommandMethod("DAONCAD", "DU020", CommandFlags.Modal)]
        public void Fsl()
        {
            var res = Acad.Ed.GetEntity("\n기준 레이어 객체 선택: ");
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ent = tr.GetObject(res.ObjectId, OpenMode.ForRead) as Entity;
                if (ent != null)
                {
                    var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.LayerName, ent.Layer) });
                    var sel = Acad.Ed.SelectAll(filter);
                    if (sel.Status == PromptStatus.OK)
                    {
                        Acad.Ed.SetImpliedSelection(sel.Value.GetObjectIds());
                        Acad.Write($"\n레이어 [{ent.Layer}] 객체 {sel.Value.Count}개가 선택되었습니다.");
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── [선택] 11. DU021: 동일 이름 블록 일괄 선택 ─────────────────────────
        [CommandMethod("DAONCAD", "DU021", CommandFlags.Modal)]
        public void Fsb()
        {
            var res = Acad.Ed.GetEntity("\n기준 블록 선택: ");
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (tr.GetObject(res.ObjectId, OpenMode.ForRead) is BlockReference br)
                {
                    var filter = new SelectionFilter(new[]
                    {
                        new TypedValue((int)DxfCode.Start, "INSERT"),
                        new TypedValue((int)DxfCode.BlockName, br.Name)
                    });
                    var sel = Acad.Ed.SelectAll(filter);
                    if (sel.Status == PromptStatus.OK)
                    {
                        Acad.Ed.SetImpliedSelection(sel.Value.GetObjectIds());
                        Acad.Write($"\n블록 [{br.Name}] {sel.Value.Count}개가 선택되었습니다.");
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── [선택] 12. DU022: 동일 패턴 해치 일괄 선택 ─────────────────────────
        [CommandMethod("DAONCAD", "DU022", CommandFlags.Modal)]
        public void Fsh()
        {
            var res = Acad.Ed.GetEntity("\n기준 해치 선택: ");
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (tr.GetObject(res.ObjectId, OpenMode.ForRead) is Hatch h)
                {
                    var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "HATCH") });
                    var sel = Acad.Ed.SelectAll(filter);
                    if (sel.Status == PromptStatus.OK)
                    {
                        var matching = new List<ObjectId>();
                        foreach (SelectedObject so in sel.Value)
                        {
                            if (tr.GetObject(so.ObjectId, OpenMode.ForRead) is Hatch item && item.PatternName == h.PatternName)
                                matching.Add(so.ObjectId);
                        }
                        Acad.Ed.SetImpliedSelection(matching.ToArray());
                        Acad.Write($"\n동일 해치 패턴 [{h.PatternName}] {matching.Count}개 선택 완료.");
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── [선택] 13. DU023: 동일 선종류 객체 일괄 선택 ──────────────────────
        [CommandMethod("DAONCAD", "DU023", CommandFlags.Modal)]
        public void Fslt()
        {
            var res = Acad.Ed.GetEntity("\n기준 선종류 객체 선택: ");
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ent = tr.GetObject(res.ObjectId, OpenMode.ForRead) as Entity;
                if (ent != null)
                {
                    string lt = ent.Linetype;
                    var filter = new SelectionFilter(new[] { new TypedValue((int)DxfCode.LinetypeName, lt) });
                    var sel = Acad.Ed.SelectAll(filter);
                    if (sel.Status == PromptStatus.OK)
                    {
                        Acad.Ed.SetImpliedSelection(sel.Value.GetObjectIds());
                        Acad.Write($"\n선종류 [{lt}] 객체 {sel.Value.Count}개가 선택되었습니다.");
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── [선택] 14. DU024: 동일 스타일 문자 일괄 선택 ───────────────────────
        [CommandMethod("DAONCAD", "DU024", CommandFlags.Modal)]
        public void Fst()
        {
            var res = Acad.Ed.GetEntity("\n기준 문자 선택: ");
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ent = tr.GetObject(res.ObjectId, OpenMode.ForRead);
                string style = null;
                if (ent is DBText dbt) style = dbt.TextStyleName;
                else if (ent is MText mt) style = mt.TextStyleName;

                if (!string.IsNullOrEmpty(style))
                {
                    var filter = new SelectionFilter(new[]
                    {
                        new TypedValue((int)DxfCode.TextStyleName, style)
                    });
                    var sel = Acad.Ed.SelectAll(filter);
                    if (sel.Status == PromptStatus.OK)
                    {
                        Acad.Ed.SetImpliedSelection(sel.Value.GetObjectIds());
                        Acad.Write($"\n문자 스타일 [{style}] 객체 {sel.Value.Count}개가 선택되었습니다.");
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── [선택] 15. DU025: 선택 집합에서 하나씩 건너뛰어 선택 ─────────────
        [CommandMethod("DAONCAD", "DU025", CommandFlags.Modal)]
        public void Seoe()
        {
            var picked = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n하나씩 건너뛰어 선택할 객체: " });
            if (picked.Status != PromptStatus.OK || picked.Value == null || picked.Value.Count == 0)
            { Acad.Ed.SetImpliedSelection(Array.Empty<ObjectId>()); Acad.Write("\n선택한 객체가 없어 취소했습니다."); return; }
            var selected = EveryOther(picked.Value.GetObjectIds());
            Acad.Ed.SetImpliedSelection(selected);
            Acad.Write(selected.Length == 1 && picked.Value.Count == 1
                ? "\n단일 객체를 그대로 선택했습니다."
                : $"\n{picked.Value.Count}개 중 {selected.Length}개를 하나씩 건너뛰어 선택했습니다.");
        }

        // ── [퍼지·삭제] 16. : 완벽 퍼지 ───────────────────────────────────
        [CommandMethod("DAONCAD", "DU026", CommandFlags.Modal)]
        public void Pp()
        {
            for (int i = 0; i < 3; i++)
            {
                Acad.Ed.Command("_-PURGE", "_ALL", "*", "_N");
            }
            Acad.Write("\n도면 미사용 객체 3회 연속 일괄 퍼지(PURGE ALL) 완료.");
        }

        // ── [퍼지·삭제] 17. DU027: RegApps 퍼지 ────────────────────────────────
        [CommandMethod("DAONCAD", "DU027", CommandFlags.Modal)]
        public void Ppo()
        {
            Acad.Ed.Command("_-PURGE", "_R", "*", "_N");
            Acad.Write("\n미사용 RegApp 퍼지 완료.");
        }

        // ── [퍼지·삭제] 18. DU028: 빈 문자 일괄 삭제 ───────────────────────────
        [CommandMethod("DAONCAD", "DU028", CommandFlags.Modal)]
        public void Dde()
        {
            int deleted = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                foreach (ObjectId id in ms)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead);
                    if (ent is DBText dbt && string.IsNullOrWhiteSpace(dbt.TextString))
                    {
                        dbt.UpgradeOpen();
                        dbt.Erase();
                        deleted++;
                    }
                    else if (ent is MText mt && string.IsNullOrWhiteSpace(mt.Contents))
                    {
                        mt.UpgradeOpen();
                        mt.Erase();
                        deleted++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n내용이 비어있는 빈 문자 객체 {deleted}개를 삭제했습니다.");
        }

        // ── [퍼지·삭제] 19. DU029: 길이 0인 선 일괄 삭제 ───────────────────────
        [CommandMethod("DAONCAD", "DU029", CommandFlags.Modal)]
        public void Doe()
        {
            int deleted = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                foreach (ObjectId id in ms)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead);
                    if (ent is Line l && l.Length < 1e-6)
                    {
                        l.UpgradeOpen(); l.Erase(); deleted++;
                    }
                    else if (ent is Polyline pl && pl.Length < 1e-6)
                    {
                        pl.UpgradeOpen(); pl.Erase(); deleted++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n길이가 0인 선/폴리선 {deleted}개를 삭제했습니다.");
        }

        // ── [퍼지·삭제] 20. DU030: 고립된 점 일괄 삭제 ─────────────────────────
        [CommandMethod("DAONCAD", "DU030", CommandFlags.Modal)]
        public void Dee()
        {
            int deleted = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);

                foreach (ObjectId id in ms)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead);
                    if (ent is DBPoint pt)
                    {
                        pt.UpgradeOpen(); pt.Erase(); deleted++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n점(DBPoint) 객체 {deleted}개를 삭제했습니다.");
        }

        // ── [퍼지·삭제] 21. DU031: 올클린 삭제 (빈문자+0길이선+점) ─────────────
        [CommandMethod("DAONCAD", "DU031", CommandFlags.Modal)]
        public void Das()
        {
            Dde();
            Doe();
            Dee();
            Acad.Write("\n도면 내 찌꺼기 객체 전체 정리를 마쳤습니다.");
        }

        // ── [퍼지·삭제] 22. DU032: 프록시 객체 정리 ──────────────────────────
        [CommandMethod("DAONCAD", "DU032", CommandFlags.Modal)]
        public void Dpro()
        {
            var targets = new List<ObjectId>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var blocks = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                foreach (ObjectId blockId in blocks)
                {
                    var block = (BlockTableRecord)tr.GetObject(blockId, OpenMode.ForRead);
                    if (block.IsFromExternalReference || block.IsDependent || block.IsLayout || block.Name.StartsWith("*", StringComparison.Ordinal)) continue;
                    foreach (ObjectId id in block)
                    {
                        var obj = tr.GetObject(id, OpenMode.ForRead, false);
                        if (obj != null && string.Equals(obj.GetRXClass().DxfName, "ACAD_PROXY_ENTITY", StringComparison.OrdinalIgnoreCase)) targets.Add(id);
                    }
                }
            }
            Acad.Write($"\n삭제 후보 프록시 {targets.Count}개(모형/일반 명명 블록, Xref·레이아웃·익명 블록 제외).");
            if (targets.Count == 0 || Acad.AskKeyword("데이터 손실 가능성이 있습니다. 삭제할까요? [예(Y)/아니오(N)] <아니오>: ", new[] { "Y", "N" }, "N") != "Y") return;
            int removed = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in targets) { var obj = tr.GetObject(id, OpenMode.ForWrite, false); if (obj != null && !obj.IsErased) { obj.Erase(); removed++; } }
                tr.Commit();
            }
            Acad.Write($"\n프록시 엔티티 {removed}개를 삭제했습니다.");
        }

        // ── [유틸] 23. DU033: WMF 이미지 클립보드 복사 ────────────────────────
        [CommandMethod("DAONCAD", "DU033", CommandFlags.Modal)]
        public void Cwmf()
        {
            Acad.Ed.Command("_.WMFOUT");
        }

        // ── [유틸] 24. : 배경색 반전 토글 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DU034", CommandFlags.Modal)]
        public void Bg()
        {
            try
            {
                dynamic display = ((dynamic)Application.AcadApplication).Preferences.Display;
                int current = Convert.ToInt32(display.GraphicsWinModelBackgrndColor);
                var setting = SettingsStore.Load<BackgroundColorSettings>("background-color");
                int previous = NormalizeBackgroundColor(setting.PreviousColor);
                if (current == 0xFFFFFF) display.GraphicsWinModelBackgrndColor = previous == 0 ? 0 : previous;
                else
                {
                    setting.PreviousColor = NormalizeBackgroundColor(current);
                    SettingsStore.Save("background-color", setting);
                    display.GraphicsWinModelBackgrndColor = 0xFFFFFF;
                }
                Acad.Ed.Regen();
                Acad.Write("\n모형공간 배경색을 이전 색상과 흰색 사이에서 전환했습니다.");
            }
            catch (System.Exception ex) { Acad.Write("\n배경색 변경 실패: " + ex.Message); }
        }

        // ── [유틸] 25. DU035: 열린 도면 모두 닫기 ─────────────────────────────
        [CommandMethod("DAONCAD", "DU035", CommandFlags.Session)]
        public void Cadr()
        {
            var choice = Acad.AskKeyword("모든 도면 닫기 [저장(S)/저장안함(D)] <저장>: ", new[] { "S", "D" }, "S");
            if (choice == null) return;
            CloseAll(choice == "S");
        }

        // ── [유틸] 26~30. DU036~5: 도면 저장/닫기 ────────────────────────────
        [CommandMethod("DAONCAD", "DU036", CommandFlags.Session)]
        public void Cadr1() => CloseAllWithPrompt();

        [CommandMethod("DAONCAD", "DU037", CommandFlags.Session)]
        public void Cadr2() => CloseAll(false);

        [CommandMethod("DAONCAD", "DU038", CommandFlags.Session)]
        public void Cadr3() => CloseAll(true);

        [CommandMethod("DAONCAD", "DU039", CommandFlags.Session)]
        public void Cadr4() => SaveAll();

        [CommandMethod("DAONCAD", "DU040", CommandFlags.Session)]
        public void Cadr5() => SaveAllToFolder();

        // ── [유틸] 31. DU041: 직교 모드(Ortho) 토글 ────────────────────────────
        [CommandMethod("DAONCAD", "DU041", CommandFlags.Modal)]
        public void Orc()
        {
            int current = Convert.ToInt32(Application.GetSystemVariable("ORTHOMODE"));
            Application.SetSystemVariable("ORTHOMODE", current == 0 ? 1 : 0);
            Acad.Write($"\n직교 모드(ORTHO): {(current == 0 ? "켜짐" : "꺼짐")}");
        }

        // ── [유틸] 32. DU042: 현재 도면을 읽기 전용으로 다시 열기 ──────────────
        [CommandMethod("DAONCAD", "DU042", CommandFlags.Session)]
        public void Oro()
        {
            var doc = Application.DocumentManager.MdiActiveDocument;
            if (doc == null || string.IsNullOrWhiteSpace(doc.Database.Filename) || !File.Exists(doc.Database.Filename))
            { Acad.Write("\n먼저 도면을 저장해야 읽기 전용으로 다시 열 수 있습니다."); return; }
            string path = doc.Database.Filename;
            try { using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { } }
            catch (System.Exception ex) { Acad.Write("\n파일 접근 검증 실패: " + ex.Message + " 수동으로 원본 도면을 확인한 뒤 OPEN 명령으로 여십시오."); return; }
            var save = Acad.AskKeyword("읽기 전용 재열기 전 변경사항 [저장(S)/버림(D)/취소(C)] <취소>: ", new[] { "S", "D", "C" }, "C");
            if (save == null || save == "C") return;
            try
            {
                if (save == "S") doc.CloseAndSave(path); else doc.CloseAndDiscard();
                var reopened = Application.DocumentManager.Open(path, true);
                if (reopened == null) throw new IOException("읽기 전용 문서를 열지 못했습니다.");
            }
            catch (System.Exception ex) { Acad.Write("\n읽기 전용 재열기 실패: " + ex.Message + " 수동 복구: OPEN 명령에서 다음 파일을 여십시오: " + path); }
        }

        // ── [유틸] 33. DU043: 이름 충돌을 피하는 블록 붙여넣기 ────────────────
        [CommandMethod("DAONCAD", "DU043", CommandFlags.Modal)]
        public void Acv()
        {
            Acad.Write("\n클립보드 객체를 고유 익명 블록으로 붙여 넣습니다. 삽입점을 지정하십시오.");
            Acad.Ed.Command("_.PASTEBLOCK");
        }

        // ── [유틸] 34. DU044: Z축 좌표 0으로 평면화 (Flatten) ─────────────────
        [CommandMethod("DAONCAD", "DU044", CommandFlags.Modal)]
        public void Zbr()
        {
            var res = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nZ좌표를 0으로 만들 객체들 선택: " });
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (SelectedObject so in res.Value)
                {
                    var ent = tr.GetObject(so.ObjectId, OpenMode.ForWrite) as Entity;
                    if (ent is Line l)
                    {
                        l.StartPoint = new Point3d(l.StartPoint.X, l.StartPoint.Y, 0);
                        l.EndPoint = new Point3d(l.EndPoint.X, l.EndPoint.Y, 0);
                        count++;
                    }
                    else if (ent is Polyline pl)
                    {
                        pl.Elevation = 0;
                        count++;
                    }
                    else if (ent is Circle c)
                    {
                        c.Center = new Point3d(c.Center.X, c.Center.Y, 0);
                        count++;
                    }
                    else if (ent is DBText dbt)
                    {
                        dbt.Position = new Point3d(dbt.Position.X, dbt.Position.Y, 0);
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n선택한 객체 {count}개의 Z좌표를 0으로 평면화했습니다.");
            }
        }

        // ── [유틸] 35. DU045: 외부참조 레이어 잠금/해제 ────────────────────────
        [CommandMethod("DAONCAD", "DU045", CommandFlags.Modal)]
        public void Vll()
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                int count = 0;
                foreach (ObjectId lId in lt)
                {
                    var ltr = (LayerTableRecord)tr.GetObject(lId, OpenMode.ForRead);
                    if (ltr.Name.Contains("|")) // 외부참조 레이어
                    {
                        ltr.UpgradeOpen();
                        ltr.IsLocked = !ltr.IsLocked;
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n외부참조(Xref) 레이어 {count}개의 잠금 상태를 반전했습니다.");
            }
        }

        // ── [유틸] 36. DU046: 파일 이름 및 경로 클립보드 복사 ───────────────────
        [CommandMethod("DAONCAD", "DU046", CommandFlags.Modal)]
        public void Fsn()
        {
            string path = Acad.Db.Filename;
            if (!string.IsNullOrEmpty(path))
            {
                Clipboard.SetText(path);
                Acad.Write($"\n도면 전체 경로 복사 완료: {path}");
            }
            else Acad.Write("\n도면이 아직 저장되지 않았습니다.");
        }

        // ── [유틸] 37. DU047: 도면 저장 폴더 열기 ──────────────────────────────
        [CommandMethod("DAONCAD", "DU047", CommandFlags.Modal)]
        public void Fff()
        {
            string path = Acad.Db.Filename;
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                Process.Start("explorer.exe", $"/select,\"{path}\"");
                Acad.Write($"\n폴더 열기: {Path.GetDirectoryName(path)}");
            }
            else Acad.Write("\n도면이 아직 저장되지 않았습니다.");
        }

        // ── [유틸] 38. DU048: PDF 내보내기 ────────────────────────────────────
        [CommandMethod("DAONCAD", "DU048", CommandFlags.Modal)]
        public void Pdft()
        {
            Acad.Ed.Command("_.EXPORT_PDF");
        }

        // ── [유틸] 39. DU049: 도면 축척 적용 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DU049", CommandFlags.Modal)]
        public void Dsc()
        {
            var pScale = Acad.Ed.GetDouble("\n도면 축척 입력 (예: 100, 200, 500): ");
            if (pScale.Status != PromptStatus.OK || pScale.Value <= 0) return;

            Application.SetSystemVariable("LTSCALE", pScale.Value * 0.1);
            Application.SetSystemVariable("DIMSCALE", pScale.Value);
            Acad.Write($"\n축척 1:{pScale.Value} 적용 (DIMSCALE={pScale.Value}, LTSCALE={pScale.Value * 0.1})");
        }

        // ── [유틸] 40. DU050: 선 색상 일괄 변경 ────────────────────────────────
        [CommandMethod("DAONCAD", "DU050", CommandFlags.Modal)]
        public void Cfc()
        {
            var res = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n색상을 변경할 객체들 선택: " });
            if (res.Status != PromptStatus.OK) return;
            var pCol = Acad.Ed.GetInteger("\n색상 번호 입력 (1:빨강, 2:노랑, 3:초록, 4:하늘, 7:흰색, 256:ByLayer): ");
            if (pCol.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (SelectedObject so in res.Value)
                {
                    var ent = tr.GetObject(so.ObjectId, OpenMode.ForWrite) as Entity;
                    if (ent != null)
                    {
                        ent.ColorIndex = pCol.Value;
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {count}개의 색상을 {pCol.Value}번으로 변경했습니다.");
            }
        }

        // ── [유틸] 41. DU051: 단축키 및 시스템 변수 안내 ──────────────────────
        [CommandMethod("DAONCAD", "DU051", CommandFlags.Modal)]
        public void Hcmd()
        {
            var input = Acad.Ed.GetString("\n한/영 전환 오류로 입력된 한글 명령(초성·자모)을 입력: ");
            if (input.Status != PromptStatus.OK || string.IsNullOrWhiteSpace(input.StringResult)) return;
            string command = KoreanKeysToEnglish(input.StringResult.Trim());
            if (command == input.StringResult.Trim()) { Acad.Write("\n변환 가능한 두벌식 한글 자모가 없습니다. 전역 키보드 훅은 안전상 설치하지 않습니다."); return; }
            Acad.Write("\n변환 명령: " + command);
            Acad.Ed.Command(command);
        }

        // ── [유틸] 42. DU052: 선택 객체 확장 데이터 삭제 ─────────────────────
        [CommandMethod("DAONCAD", "DU052", CommandFlags.Modal)]
        public void Delx()
        {
            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\nXData/확장 사전을 삭제할 객체 선택: " });
            if (sel.Status != PromptStatus.OK) return;
            var scope = Acad.AskKeyword("삭제 범위 [XData만(X)/XData와 확장사전(E)] <XData만>: ", new[] { "X", "E" }, "X");
            if (scope == null) return;
            string warning = scope == "E" ? "XData와 확장사전" : "XData만";
            if (Acad.AskKeyword(warning + " 삭제는 데이터 손실을 일으킬 수 있습니다. 계속할까요? [예(Y)/아니오(N)] <아니오>: ", new[] { "Y", "N" }, "N") != "Y") return;
            int count = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (ObjectId id in sel.Value.GetObjectIds())
                {
                    var obj = tr.GetObject(id, OpenMode.ForWrite, false);
                    if (obj == null) continue;
                    bool changed = false;
                    if (obj.XData != null) { obj.XData = null; changed = true; }
                    if (scope == "E" && !obj.ExtensionDictionary.IsNull)
                    {
                        obj.ReleaseExtensionDictionary();
                        changed = true;
                    }
                    if (changed) count++;
                }
                tr.Commit();
            }
            Acad.Write($"\n객체 {count}개의 {warning} 삭제를 완료했습니다. UNDO 한 번으로 되돌릴 수 있습니다.");
        }

        [CommandMethod("DAONCAD", "DU054", CommandFlags.Modal)]

        // ── [설정] 43. DU053: 다온CAD 전체 설정 초기화 ───────────────────────
        [CommandMethod("DAONCAD", "DU053", CommandFlags.Modal)]
        public void Reset()
        {
            string folder = SettingsStore.Folder;
            if (!Directory.Exists(folder)) { Acad.Write("\n초기화할 다온CAD 설정이 없습니다."); return; }
            var answer = Acad.AskKeyword("설정을 백업하고 초기화할까요? [예(Y)/아니오(N)] <아니오>: ", new[] { "Y", "N" }, "N");
            if (answer != "Y") return;
            string backup = folder.TrimEnd(Path.DirectorySeparatorChar) + "_backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
            CopyDirectory(folder, backup);
            Directory.Delete(folder, true);
            Directory.CreateDirectory(folder);
            Acad.Write("\n설정을 백업 후 초기화했습니다. 백업: " + backup);
        }

        internal static ObjectId[] EveryOther(ObjectId[] ids) => ids == null ? Array.Empty<ObjectId>() : ids.Where((id, index) => index % 2 == 0).ToArray();

        private static string[] PickImages()
        {
            if (Acad.IsConsole) return (Acad.GetString("이미지 경로(여러 개는 ;): ", true) ?? "").Split(';').Select(x => x.Trim().Trim('"')).Where(File.Exists).ToArray();
            using (var dlg = new OpenFileDialog { Title = "삽입할 이미지 선택", Filter = "이미지|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff", Multiselect = true })
                return dlg.ShowDialog() == DialogResult.OK ? dlg.FileNames : null;
        }

        private static List<Document> Documents() => Application.DocumentManager.Cast<Document>()
            .OrderBy(d => d == Application.DocumentManager.MdiActiveDocument ? 1 : 0).ToList();

        private static bool HasPath(Document d) => !string.IsNullOrWhiteSpace(d.Database.Filename) && File.Exists(d.Database.Filename);

        private static void CloseAll(bool save)
        {
            foreach (var doc in Documents())
            {
                try { if (save && HasPath(doc)) doc.CloseAndSave(doc.Database.Filename); else if (save) Acad.Write("\n저장 경로가 없는 도면은 닫지 않았습니다: " + doc.Name); else doc.CloseAndDiscard(); }
                catch (System.Exception ex) { Acad.Write("\n닫기 실패 " + doc.Name + ": " + ex.Message); }
            }
        }

        private static void CloseAllWithPrompt()
        {
            foreach (var doc in Documents())
            {
                Application.DocumentManager.MdiActiveDocument = doc;
                var answer = Acad.AskKeyword($"'{doc.Name}' [저장(S)/버림(D)/취소(C)] <취소>: ", new[] { "S", "D", "C" }, "C");
                if (answer == "C" || answer == null) continue;
                if (answer == "S" && HasPath(doc)) doc.CloseAndSave(doc.Database.Filename);
                else if (answer == "D") doc.CloseAndDiscard();
                else Acad.Write("\n저장 경로가 없어 닫지 않았습니다: " + doc.Name);
            }
        }

        private static void SaveAll()
        {
            int saved = 0, skipped = 0, failed = 0;
            foreach (var doc in Documents())
            {
                try
                {
                    if (!HasPath(doc) || doc.IsReadOnly) { skipped++; Acad.Write("\n저장 건너뜀(미저장/읽기전용): " + doc.Name); continue; }
                    using (doc.LockDocument()) doc.Database.SaveAs(doc.Database.Filename, true, doc.Database.OriginalFileVersion, doc.Database.SecurityParameters);
                    saved++;
                }
                catch (System.Exception ex) { failed++; Acad.Write("\n저장 실패 " + doc.Name + ": " + ex.Message); }
            }
            Acad.Write($"\n전체 저장: 성공 {saved}, 건너뜀 {skipped}, 실패 {failed}개.");
        }

        private static void SaveAllToFolder()
        {
            string folder;
            if (Acad.IsConsole) folder = Acad.GetString("저장 폴더: ", true)?.Trim('"');
            else using (var dlg = new FolderBrowserDialog { Description = "모든 도면을 저장할 폴더" }) folder = dlg.ShowDialog() == DialogResult.OK ? dlg.SelectedPath : null;
            if (string.IsNullOrWhiteSpace(folder)) return;
            Directory.CreateDirectory(folder);
            foreach (var doc in Documents())
            {
                string name = Path.GetFileName(doc.Database.Filename);
                if (string.IsNullOrWhiteSpace(name)) name = Path.GetFileNameWithoutExtension(doc.Name) + ".dwg";
                string path = UniquePath(folder, name);
                try { using (doc.LockDocument()) doc.Database.SaveAs(path, DwgVersion.Current); } catch (System.Exception ex) { Acad.Write("\n다른 이름 저장 실패 " + doc.Name + ": " + ex.Message); }
            }
        }

        internal static string UniquePath(string folder, string fileName)
        {
            string path = Path.Combine(folder, fileName); if (!File.Exists(path)) return path;
            string stem = Path.GetFileNameWithoutExtension(fileName), ext = Path.GetExtension(fileName);
            for (int i = 1; ; i++) { path = Path.Combine(folder, stem + "_" + i + ext); if (!File.Exists(path)) return path; }
        }

        private static void CopyDirectory(string source, string target)
        {
            Directory.CreateDirectory(target);
            foreach (var file in Directory.GetFiles(source)) File.Copy(file, Path.Combine(target, Path.GetFileName(file)), true);
            foreach (var dir in Directory.GetDirectories(source)) CopyDirectory(dir, Path.Combine(target, Path.GetFileName(dir)));
        }

        private static readonly string[] HangulInitial = { "r", "R", "s", "e", "E", "f", "a", "q", "Q", "t", "T", "d", "w", "W", "c", "z", "x", "v", "g" };
        private static readonly string[] HangulVowel = { "k", "o", "i", "O", "j", "p", "u", "P", "h", "hk", "ho", "hl", "y", "n", "nj", "np", "nl", "b", "m", "ml", "l" };
        private static readonly string[] HangulFinal = { "", "r", "R", "rt", "s", "sw", "sg", "e", "f", "fr", "fa", "fq", "ft", "fx", "fv", "fg", "a", "q", "qt", "t", "T", "d", "w", "c", "z", "x", "v", "g" };
        private const string CompatibilityJamo = "ㄱㄲㄳㄴㄵㄶㄷㄸㄹㄺㄻㄼㄽㄾㄿㅀㅁㅂㅃㅄㅅㅆㅇㅈㅉㅊㅋㅌㅍㅎㅏㅐㅑㅒㅓㅔㅕㅖㅗㅘㅙㅚㅛㅜㅝㅞㅟㅠㅡㅢㅣ";
        private static readonly string[] CompatibilityKeys = { "r","R","rt","s","sw","sg","e","E","f","fr","fa","fq","ft","fx","fv","fg","a","q","Q","qt","t","T","d","w","W","c","z","x","v","g","k","o","i","O","j","p","u","P","h","hk","ho","hl","y","n","nj","np","nl","b","m","ml","l" };

        internal static string KoreanKeysToEnglish(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";
            var output = new System.Text.StringBuilder(text.Length * 3);
            foreach (char c in text)
            {
                int syllable = c - 0xAC00;
                if (syllable >= 0 && syllable <= 0xD7A3 - 0xAC00)
                {
                    output.Append(HangulInitial[syllable / 588]);
                    output.Append(HangulVowel[(syllable % 588) / 28]);
                    output.Append(HangulFinal[syllable % 28]);
                    continue;
                }
                int compatibility = CompatibilityJamo.IndexOf(c);
                if (compatibility >= 0) { output.Append(CompatibilityKeys[compatibility]); continue; }
                if (c >= 0x1100 && c <= 0x1112) { output.Append(HangulInitial[c - 0x1100]); continue; }
                if (c >= 0x1161 && c <= 0x1175) { output.Append(HangulVowel[c - 0x1161]); continue; }
                if (c >= 0x11A8 && c <= 0x11C2) { output.Append(HangulFinal[c - 0x11A7]); continue; }
                output.Append(c);
            }
            return output.ToString();
        }

        // ── [설정] 44. DU055: 도움말 안내창 ───────────────────────────────────
        [CommandMethod("DAONCAD", "DU055", CommandFlags.Modal)]
        public void Help()
        {
            Acad.Write("\n[다온CAD 0.17.0] 745개 전체 명령어 모음 도움말.");
        }

        // ── [설정] 45. EDITCMD: 단축키 정의 편집 ─────────────────────────────
        [CommandMethod("DAONCAD", "EDITCMD", CommandFlags.Modal)]
        public void Editcmd() => Mdhpgp();

        // ── [설정] 46. DU056: acad.pgp 열기 및 재초기화 ───────────────────────
        [CommandMethod("DAONCAD", "DU056", CommandFlags.Modal)]
        public void Mdhpgp()
        {
            Acad.Ed.Command("_.AI_EDITPGP");
            Acad.Ed.Command("_.REINIT", 16);
            Acad.Write("\nacad.pgp 편집기를 열고 단축키를 재로드했습니다.");
        }
    }
}

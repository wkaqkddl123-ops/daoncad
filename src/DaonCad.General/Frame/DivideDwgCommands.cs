using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Vp;

[assembly: CommandClass(typeof(DaonCad.General.Fr.DivideDwgCommands))]

namespace DaonCad.General.Fr
{
    public sealed class DivideDwgSettings
    {
        [Setting("저장 폴더 (비우면 원본 도면 폴더)", "저장 경로")]
        public string OutputFolder { get; set; } = "";

        [Setting("정렬 순서", "정렬", Radio = true)]
        public VpSortOrder Order { get; set; } = VpSortOrder.TopLeft;

        [Setting("도곽 완전히 포함된 객체만 (체크 해제 시 걸친 객체 포함)", "추출")]
        public bool InsideOnly { get; set; } = true;

        [Setting("파일명 형식 ({drawing}=도면명, {index:D2}=순번, {name}=도곽명)", "저장 경로")]
        public string FilePattern { get; set; } = "{drawing}_{index:D2}";
    }

    /// <summary>
    /// 한 도면 내 여러 도곽을 각각의 개별 DWG 파일로 분할 저장 (DIVIDEDWG / FRSPLIT)
    /// </summary>
    public sealed class DivideDwgCommands
    {
        [CommandMethod("DAONCAD", "DIVIDEDWG", CommandFlags.Modal)]
        public void DivideDwg()
        {
            ExecuteDivide();
        }

        private static void ExecuteDivide()
        {
            var doc = Acad.Doc;
            if (doc == null) return;
            var db = doc.Database;
            var ed = doc.Editor;

            var s = SettingsStore.Load<DivideDwgSettings>("DIVIDEDWG");
            if (!Acad.IsConsole)
            {
                var dlg = SettingsDialog.Show("DIVIDEDWG", "도면 분할 저장",
                    "도면 내 여러 도곽(블록 또는 사각형 폴리선)을 선택하여 각각 독립된 개별 DWG 파일로 일괄 저장합니다.",
                    s, new[] { new DialogAction("ok", "실행") });
                if (dlg == null) return;
            }

            // 1. 도곽 객체 선택 (블록 또는 폴리라인)
            var pso = new PromptSelectionOptions
            {
                MessageForAdding = "\n분할할 도곽(블록 또는 사각형 폴리선)들을 선택하세요: "
            };
            var selRes = ed.GetSelection(pso);
            if (selRes.Status != PromptStatus.OK || selRes.Value == null || selRes.Value.Count == 0)
            {
                Acad.Write("\n선택된 도곽이 없습니다.");
                return;
            }

            var frameRects = new List<(ObjectId id, FrameRect rect)>();

            using (var tr = db.TransactionManager.StartTransaction())
            {
                foreach (SelectedObject so in selRes.Value)
                {
                    if (so == null) continue;
                    var ent = tr.GetObject(so.ObjectId, OpenMode.ForRead) as Entity;
                    if (ent == null) continue;

                    string frameName = "";
                    if (ent is BlockReference br)
                    {
                        var btrId = br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord;
                        var btr = tr.GetObject(btrId, OpenMode.ForRead) as BlockTableRecord;
                        frameName = btr != null ? btr.Name : "Block";
                    }
                    else if (ent is Polyline pl)
                    {
                        frameName = "Sheet";
                    }

                    Extents3d ext;
                    try
                    {
                        ext = ent.GeometricExtents;
                    }
                    catch
                    {
                        continue;
                    }

                    var fr = new FrameRect(ext.MinPoint.X, ext.MinPoint.Y, ext.MaxPoint.X, ext.MaxPoint.Y, frameName);
                    if (fr.Width > 1.0 && fr.Height > 1.0)
                    {
                        frameRects.Add((ent.ObjectId, fr));
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            if (frameRects.Count == 0)
            {
                Acad.Write("\n유효한 도곽 크기를 가진 객체가 없습니다.");
                return;
            }

            // 2. 엔진을 통해 정렬 및 순번 부여
            var rawRects = frameRects.Select(x => x.rect).ToList();
            var sortedRects = DivideDwgEngine.SortFrames(rawRects, s.Order, 10.0);

            // 3. 저장 폴더 확정
            string outDir = s.OutputFolder;
            if (string.IsNullOrWhiteSpace(outDir) || !Directory.Exists(outDir))
            {
                string dwgDir = Path.GetDirectoryName(db.Filename);
                outDir = !string.IsNullOrEmpty(dwgDir) ? dwgDir : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            }

            string baseDwgName = Path.GetFileNameWithoutExtension(db.Filename);
            if (string.IsNullOrEmpty(baseDwgName)) baseDwgName = "Drawing";

            var fileNames = sortedRects.Select(fr => DivideDwgEngine.GenerateFileName(baseDwgName, fr, s.FilePattern)).ToList();
            var uniqueNames = DivideDwgEngine.ResolveUniqueFileNames(fileNames);

            Acad.Write($"\n총 {sortedRects.Count}개 도곽을 개별 DWG 파일로 분할 저장을 시작합니다...");

            int successCount = 0;

            // 4. 각 도곽 범위 내 객체 수집 및 WBLOCK 분할 저장
            using (doc.LockDocument())
            {
                for (int i = 0; i < sortedRects.Count; i++)
                {
                    var fr = sortedRects[i];
                    string targetPath = Path.Combine(outDir, uniqueNames[i]);

                    var idsInFrame = new ObjectIdCollection();

                    using (var tr = db.TransactionManager.StartTransaction())
                    {
                        var btr = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
                        foreach (ObjectId objId in btr)
                        {
                            var ent = tr.GetObject(objId, OpenMode.ForRead) as Entity;
                            if (ent == null || ent.IsErased) continue;

                            Extents3d eExt;
                            try { eExt = ent.GeometricExtents; } catch { continue; }

                            bool match = s.InsideOnly
                                ? fr.ContainsBox(eExt.MinPoint.X, eExt.MinPoint.Y, eExt.MaxPoint.X, eExt.MaxPoint.Y)
                                : fr.IntersectsBox(eExt.MinPoint.X, eExt.MinPoint.Y, eExt.MaxPoint.X, eExt.MaxPoint.Y);

                            if (match)
                            {
                                idsInFrame.Add(objId);
                            }
                        }
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }

                    if (idsInFrame.Count == 0)
                    {
                        Acad.Write($"\n  [{i + 1}/{sortedRects.Count}] {uniqueNames[i]}: 도곽 내 객체가 없어 건너뜁니다.");
                        continue;
                    }

                    try
                    {
                        var basePt = new Point3d(fr.MinX, fr.MinY, 0);
                        using (var subDb = db.Wblock(idsInFrame, basePt))
                        {
                            subDb.SaveAs(targetPath, DwgVersion.Current);
                        }
                        successCount++;
                        Acad.Write($"\n  [{i + 1}/{sortedRects.Count}] 완료: {uniqueNames[i]} ({idsInFrame.Count}개 객체)");
                    }
                    catch (System.Exception ex)
                    {
                        Acad.Write($"\n  [{i + 1}/{sortedRects.Count}] 실패: {uniqueNames[i]} - {ex.Message}");
                    }
                }
            }

            Acad.Write($"\n[DIVIDEDWG] 총 {sortedRects.Count}개 중 {successCount}개 도면 분할 저장 완료! (저장 폴더: {outDir})");
        }
    }
}

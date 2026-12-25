using System;
using System.IO;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tools.TlImageRelinkCommands))]

namespace DaonCad.General.Tools
{
    /// <summary>이동된 도면의 RasterImage 원본 경로를 같은 파일명 기준으로 복구한다.</summary>
    public sealed class TlImageRelinkCommands
    {
        [CommandMethod("DAONCAD", "IMGRELINK", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void RelinkImages()
        {
            var selected = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n재연결할 래스터 이미지 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "IMAGE") }));
            if (selected.Status != PromptStatus.OK) return;
            var folder = Acad.GetString("새 이미지 폴더 경로: ", true)?.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) { Acad.Write("\n유효한 폴더 경로가 아닙니다."); return; }
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var changed = 0; var missing = 0;
                foreach (var id in selected.Value.GetObjectIds())
                {
                    var image = tr.GetObject(id, OpenMode.ForRead) as RasterImage; if (image == null) continue;
                    var definition = tr.GetObject(image.ImageDefId, OpenMode.ForWrite) as RasterImageDef; if (definition == null) continue;
                    var file = Path.Combine(folder, Path.GetFileName(definition.SourceFileName));
                    if (!File.Exists(file)) { missing++; continue; }
                    definition.SourceFileName = file; changed++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n이미지 경로 재연결: {changed:N0}개" + (missing > 0 ? $", 새 폴더에 없는 파일 {missing:N0}개" : ""));
            }
        }
    }
}

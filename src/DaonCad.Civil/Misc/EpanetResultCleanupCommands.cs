using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Misc.EpanetResultCleanupCommands))]
namespace DaonCad.Civil.Misc
{
    /// <summary>반복 해석 전 다온CAD가 작성한 EPANET 결과 표기만 제거한다.</summary>
    public sealed class EpanetResultCleanupCommands
    {
        [CommandMethod("DAONCAD", "EPANETCLEARRESULTS", CommandFlags.Modal)]
        public void Clear()
        {
            var answer = Acad.GetString("이전 EPANET 결과 표기만 삭제합니다. 계속하려면 Y 입력: ", true);
            if (!string.Equals(answer, "Y", System.StringComparison.OrdinalIgnoreCase)) return;
            var count = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                foreach (ObjectId id in space)
                {
                    var e = tr.GetObject(id, OpenMode.ForWrite) as Entity; if (e == null) continue;
                    if (e.Layer == "DC-EPANET-결과" || e.Layer == "DC-EPANET-절점") { e.Erase(); count++; }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\nEPANET 결과 표기 " + count.ToString("N0") + "개를 삭제했습니다. 원본 관망은 유지됩니다.");
        }
    }
}

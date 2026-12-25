using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.Civil.Section;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.StationExplorerAndElevationCommands))]

namespace DaonCad.Civil.Survey
{
    /// <summary>측점 블록 속성 관리와 두 EL 문자 직선보간용 빠른 현장 명령.</summary>
    public sealed class StationExplorerAndElevationCommands
    {
        private sealed class StationBlock
        {
            public ObjectId Id;
            public string Name;
            public string Handle;
            public Dictionary<string, string> Attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        [CommandMethod("DAONCAD", "STATIONEXPLORER", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "STEX", CommandFlags.Modal)]
        public void StationExplorer()
        {
            List<StationBlock> blocks;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                blocks = FindStationBlocks(tr);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            if (blocks.Count == 0)
            {
                Acad.Write("\n측점 블록을 찾지 못했습니다. 블록명 CHAIN-*, STATION-* 또는 STA/CHAIN 속성 태그가 있는 블록을 현재 공간에서 찾습니다.");
                return;
            }

            var tags = blocks.SelectMany(x => x.Attributes.Keys).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();
            Acad.Write($"\n[측점 탐색기] 블록 {blocks.Count:N0}개 / 속성 태그: {(tags.Count == 0 ? "없음" : string.Join(", ", tags))}");
            foreach (var item in blocks.Take(30))
                Acad.Write($"\n  {item.Name} [{item.Handle}]  {string.Join(" | ", item.Attributes.Select(x => x.Key + "=" + x.Value))}");
            if (blocks.Count > 30) Acad.Write("\n  ... 처음 30개만 표시했습니다.");
            if (tags.Count == 0) { Acad.Write("\n편집할 속성이 없는 블록입니다."); return; }

            var mode = Acad.AskKeyword("\n[속성 태그별 일괄변경(E)/목록만 보기(L)] <L>: ", new[] { "E", "L" }, "L");
            if (mode != "E") return;
            var tagPrompt = new PromptStringOptions("\n변경할 속성 태그 입력 (예: ROUTE, 노선명): ") { AllowSpaces = true };
            var tagResult = Acad.Ed.GetString(tagPrompt);
            if (tagResult.Status != PromptStatus.OK) return;
            string tag = tagResult.StringResult.Trim();
            if (!tags.Any(x => string.Equals(x, tag, StringComparison.OrdinalIgnoreCase)))
            {
                Acad.Write("\n현재 측점 블록에 없는 속성 태그입니다. 위 목록의 태그를 입력하세요.");
                return;
            }
            var valueResult = Acad.Ed.GetString(new PromptStringOptions("\n새 값 입력: ") { AllowSpaces = true });
            if (valueResult.Status != PromptStatus.OK) return;
            int changed = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var item in blocks)
                {
                    var br = tr.GetObject(item.Id, OpenMode.ForRead) as BlockReference;
                    if (br == null) continue;
                    foreach (ObjectId aid in br.AttributeCollection)
                    {
                        var ar = tr.GetObject(aid, OpenMode.ForWrite) as AttributeReference;
                        if (ar == null || !string.Equals(ar.Tag, tag, StringComparison.OrdinalIgnoreCase)) continue;
                        ar.TextString = valueResult.StringResult;
                        changed++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n[측점 탐색기] {tag} 속성 {changed:N0}개를 '{valueResult.StringResult}'(으)로 변경했습니다.");
        }

        [CommandMethod("DAONCAD", "GROUNDELEVFIND", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "ELINTERP", CommandFlags.Modal)]
        public void InterpolateGroundElevation()
        {
            var first = PickElevationText("\n첫 번째 기준 EL 문자 선택: ");
            if (first == null) return;
            var second = PickElevationText("\n두 번째 기준 EL 문자 선택: ");
            if (second == null) return;
            double distance = first.Value.p.DistanceTo(second.Value.p);
            if (distance < 1e-8) { Acad.Write("\n두 기준 문자의 위치가 같습니다."); return; }

            var decResult = Acad.Ed.GetInteger(new PromptIntegerOptions("\n소수 자리 <2>: ") { DefaultValue = 2, UseDefaultValue = true, AllowNegative = false, AllowZero = true });
            if (decResult.Status != PromptStatus.OK) return;
            int decimals = Math.Max(0, Math.Min(6, decResult.Value));
            var heightResult = Acad.Ed.GetDouble(new PromptDoubleOptions("\n표기 문자 높이 <1.8>: ") { DefaultValue = 1.8, UseDefaultValue = true, AllowNegative = false, AllowZero = false });
            if (heightResult.Status != PromptStatus.OK) return;

            int made = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                const string layer = "DC-지반고-보간";
                Acad.EnsureLayer(tr, layer, 4);
                while (true)
                {
                    var point = Acad.Ed.GetPoint(new PromptPointOptions("\n지반고를 표기할 위치 선택 <Enter=종료>: ") { AllowNone = true });
                    if (point.Status != PromptStatus.OK) break;
                    double t = ((point.Value.X - first.Value.p.X) * (second.Value.p.X - first.Value.p.X) +
                                (point.Value.Y - first.Value.p.Y) * (second.Value.p.Y - first.Value.p.Y)) / (distance * distance);
                    double elevation = first.Value.el + (second.Value.el - first.Value.el) * t;
                    Acad.AddText(tr, point.Value, heightResult.Value,
                        "EL." + elevation.ToString("F" + decimals, CultureInfo.InvariantCulture), layer, 0);
                    made++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            string format = "F" + decimals;
            Acad.Write("\n[지반고 직선보간] EL." + first.Value.el.ToString(format, CultureInfo.InvariantCulture) +
                " ~ EL." + second.Value.el.ToString(format, CultureInfo.InvariantCulture) +
                " 기준으로 " + made.ToString("N0") + "개 표기했습니다.");
        }

        private static List<StationBlock> FindStationBlocks(Transaction tr)
        {
            var result = new List<StationBlock>();
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
            foreach (ObjectId id in space)
            {
                var br = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                if (br == null) continue;
                var block = (BlockTableRecord)tr.GetObject(br.IsDynamicBlock ? br.DynamicBlockTableRecord : br.BlockTableRecord, OpenMode.ForRead);
                string name = block.Name ?? "";
                var item = new StationBlock { Id = id, Name = name, Handle = br.Handle.ToString() };
                foreach (ObjectId aid in br.AttributeCollection)
                {
                    var ar = tr.GetObject(aid, OpenMode.ForRead) as AttributeReference;
                    if (ar != null) item.Attributes[ar.Tag] = ar.TextString;
                }
                bool nameMatch = name.StartsWith("CHAIN", StringComparison.OrdinalIgnoreCase) || name.StartsWith("STATION", StringComparison.OrdinalIgnoreCase);
                bool tagMatch = item.Attributes.Keys.Any(x => x.IndexOf("CHAIN", StringComparison.OrdinalIgnoreCase) >= 0 || x.IndexOf("STA", StringComparison.OrdinalIgnoreCase) >= 0 || x.IndexOf("측점", StringComparison.OrdinalIgnoreCase) >= 0);
                if (nameMatch || tagMatch) result.Add(item);
            }
            return result;
        }

        private static (Point3d p, double el)? PickElevationText(string message)
        {
            var option = new PromptEntityOptions(message);
            option.SetRejectMessage("\n숫자가 포함된 TEXT 또는 MTEXT를 선택하세요.");
            option.AddAllowedClass(typeof(DBText), false);
            option.AddAllowedClass(typeof(MText), false);
            var result = Acad.Ed.GetEntity(option);
            if (result.Status != PromptStatus.OK) return null;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var entity = tr.GetObject(result.ObjectId, OpenMode.ForRead) as Entity;
                string text = entity is DBText db ? db.TextString : entity is MText mt ? mt.Contents : "";
                double? elevation = SectionMath.LastNumber(text);
                if (!elevation.HasValue) { Acad.Write("\n선택한 문자에서 숫자를 찾지 못했습니다."); return null; }
                Point3d position = entity is DBText d ? d.Position : ((MText)entity).Location;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                return (position, elevation.Value);
            }
        }
    }
}

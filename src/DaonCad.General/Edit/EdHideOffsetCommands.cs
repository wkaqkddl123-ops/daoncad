using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Ed.EdHideOffsetCommands))]

namespace DaonCad.General.Ed
{
    // ── 설정 클래스들 ─────────────────────────────────────────────────────────

    public sealed class EdOffsetSettings
    {
        [Setting("기본 오프셋 거리(m/mm)", "오프셋")]
        public double Distance { get; set; } = 1.0;

        [Setting("반복 횟수", "오프셋")]
        public int RepeatCount { get; set; } = 5;

        [Setting("증분 거리 (0 = 일정 간격)", "오프셋")]
        public double StepDistance { get; set; } = 0.0;

        [Setting("양쪽 동시 오프셋", "오프셋")]
        public bool BothSides { get; set; } = false;

        [Setting("오프셋 후 원본 객체 삭제", "오프셋")]
        public bool EraseSource { get; set; } = false;

        [Setting("대상 레이어 (비우면 현재 레이어)", "오프셋", Pick = PickKind.Layer)]
        public string TargetLayer { get; set; } = "";
    }

    public class EdHideOffsetCommands
    {
        // ── [숨기기] 1. DE001: 선택한 객체 숨기기 ──────────────────────────────
        [CommandMethod("DAONCAD", "DE001", CommandFlags.Modal)]
        public void Vse()
        {
            var opt = new PromptSelectionOptions { MessageForAdding = "\n숨길 객체들 선택: " };
            var res = Acad.Ed.GetSelection(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                int count = 0;
                foreach (var id in res.Value.GetObjectIds())
                {
                    var ent = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    ent.Visible = false;
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {count}개를 화면에서 숨겼습니다. (DE006 명령으로 다시 표시)");
            }
        }

        // ── [숨기기] 2. DE002: 블록 숨기기 보이기 ──────────────────────────────
        [CommandMethod("DAONCAD", "DE002", CommandFlags.Modal)]
        public void Bvo()
        {
            var mode = new PromptKeywordOptions("\n블록 표시 [숨기기(H)/모두표시(S)]", "H S") { AllowNone = true };
            mode.Keywords.Default = "H";
            var selectedMode = Acad.Ed.GetKeywords(mode);
            if (selectedMode.Status != PromptStatus.OK) return;
            if (selectedMode.StringResult == "S")
            {
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                    int count = 0;
                    foreach (ObjectId id in space)
                    {
                        var block = tr.GetObject(id, OpenMode.ForRead) as BlockReference;
                        if (block == null || block.Visible) continue;
                        block.UpgradeOpen();
                        block.Visible = true;
                        count++;
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\n현재 공간의 숨겨진 블록 {count}개를 표시 상태로 변경했습니다. 레이어 상태는 변경하지 않습니다.");
                }
                return;
            }

            var opt = new PromptEntityOptions("\n숨길 블록 선택: ");
            opt.AddAllowedClass(typeof(BlockReference), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var blk = (BlockReference)tr.GetObject(res.ObjectId, OpenMode.ForWrite);
                blk.Visible = false;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write("\n블록을 숨겼습니다. DE002의 모두표시 옵션으로 복구할 수 있습니다.");
            }
        }

        // ── [숨기기] 3. DE003: 색상별 끄기, 켜기 ───────────────────────────────
        [CommandMethod("DAONCAD", "DE003", CommandFlags.Modal)]
        public void Vsc()
        {
            var opt = new PromptEntityOptions("\n기준 색상의 객체 선택: ");
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;
            var action = new PromptKeywordOptions("\n해당 색상 객체 [숨기기(H)/표시(S)]", "H S") { AllowNone = true };
            action.Keywords.Default = "H";
            var choice = Acad.Ed.GetKeywords(action);
            if (choice.Status != PromptStatus.OK) return;
            bool visible = choice.StringResult == "S";

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var refEnt = (Entity)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                var targetColor = refEnt.Color;

                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                int count = 0;
                foreach (ObjectId id in btr)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (ent != null && ent.Color.Equals(targetColor) && ent.Visible != visible)
                    {
                        ent.UpgradeOpen();
                        ent.Visible = visible;
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n현재 공간에서 해당 색상 객체 {count}개를 {(visible ? "표시" : "숨김")} 상태로 변경했습니다. 레이어 상태는 변경하지 않습니다.");
            }
        }

        // ── [숨기기] 4. DE004: 선택한 색상만 보이기 ───────────────────────────
        [CommandMethod("DAONCAD", "DE004", CommandFlags.Modal)]
        public void Vol()
        {
            var opt = new PromptEntityOptions("\n이 색상만 남기고 숨길 기준 객체 선택: ");
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var refEnt = (Entity)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                var targetColor = refEnt.Color;

                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                int count = 0;
                foreach (ObjectId id in btr)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (ent != null && ent.Visible && !ent.Color.Equals(targetColor))
                    {
                        ent.UpgradeOpen();
                        ent.Visible = false;
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n선택한 색상 외 다른 색상 객체 {count}개를 숨겼습니다.");
            }
        }

        // ── [Offset] 5. : 여러 번 Offset ──────────────────────────────────
        [CommandMethod("DAONCAD", "DE005", CommandFlags.Modal)]
        public void Rf()
        {
            const string code = "DE005";
            var s = SettingsStore.Load<EdOffsetSettings>(code);
            if (SettingsDialog.Show(code, "여러 번 Offset", "선택한 객체를 지정한 횟수만큼 연속 오프셋합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;
            if (s.Distance <= 0 || s.RepeatCount <= 0 || s.StepDistance < 0)
            {
                Acad.Write("\n거리는 양수, 횟수는 1 이상, 증분은 0 이상이어야 합니다.");
                return;
            }

            var opt = new PromptEntityOptions("\n오프셋할 선/폴리선/원/호 선택: ");
            opt.AddAllowedClass(typeof(Curve), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            var pDir = Acad.Ed.GetPoint("\n오프셋할 방향 클릭: ");
            if (pDir.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var curve = (Curve)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);

                double sign;
                DBObjectCollection positive = null;
                DBObjectCollection negative = null;
                try
                {
                    positive = curve.GetOffsetCurves(s.Distance);
                    negative = curve.GetOffsetCurves(-s.Distance);
                    double positiveDistance = NearestDistance(positive, pDir.Value);
                    double negativeDistance = NearestDistance(negative, pDir.Value);
                    if (double.IsInfinity(positiveDistance) && double.IsInfinity(negativeDistance))
                        throw new System.InvalidOperationException("방향을 판별할 수 없습니다.");
                    sign = positiveDistance <= negativeDistance ? 1.0 : -1.0;
                }
                catch (System.Exception ex)
                {
                    Acad.Write("\nOffset 방향 확인 실패: " + ex.Message);
                    return;
                }
                finally
                {
                    DisposeCollection(positive);
                    DisposeCollection(negative);
                }
                int created = 0;
                int completed = 0;
                for (int i = 1; i <= s.RepeatCount; i++)
                {
                    double distance = s.Distance + (i - 1) * s.StepDistance;
                    foreach (double side in s.BothSides ? new[] { sign, -sign } : new[] { sign })
                    {
                        try
                        {
                            var offsets = curve.GetOffsetCurves(distance * side);
                            int before = created;
                            foreach (DBObject sub in offsets)
                            {
                                var ent = (Entity)sub;
                                if (!string.IsNullOrWhiteSpace(s.TargetLayer)) ent.Layer = s.TargetLayer;
                                btr.AppendEntity(ent);
                                global::DaonCad.Core.AnnotationFont.Register(tr, ent, true);
                                created++;
                            }
                            if (created > before) completed++;
                        }
                        catch (System.Exception ex) { Acad.Write("\nOffset 일부 실패: " + ex.Message); }
                    }
                }

                int expected = s.RepeatCount * (s.BothSides ? 2 : 1);
                if (s.EraseSource && completed == expected)
                {
                    curve.UpgradeOpen();
                    curve.Erase();
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\nOffset 객체 {created}개를 생성했습니다." +
                    (s.EraseSource && completed != expected ? " 일부 Offset이 실패하여 원본을 보존했습니다." : ""));
            }
        }

        private static double NearestDistance(DBObjectCollection curves, Point3d point)
        {
            double nearest = double.PositiveInfinity;
            if (curves == null) return nearest;
            foreach (DBObject obj in curves)
                if (obj is Curve candidate)
                    nearest = Math.Min(nearest, candidate.GetClosestPointTo(point, false).DistanceTo(point));
            return nearest;
        }

        private static void DisposeCollection(DBObjectCollection objects)
        {
            if (objects == null) return;
            foreach (DBObject obj in objects) obj.Dispose();
        }

        // ── [Offset] 6. DE006: 모든 객체 보이기 ───────────────────────────────
        [CommandMethod("DAONCAD", "DE006", CommandFlags.Modal)]
        public void Von()
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var btr = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                int count = 0;
                foreach (ObjectId id in btr)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (ent != null && !ent.Visible)
                    {
                        ent.UpgradeOpen();
                        ent.Visible = true;
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n현재 공간의 숨겨진 객체 {count}개를 표시 상태로 변경했습니다. 꺼져 있거나 동결된 레이어의 객체는 보이지 않을 수 있습니다.");
            }
        }

        // ── [Offset] 7. DE007: 증분 Offset ────────────────────────────────────
        [CommandMethod("DAONCAD", "DE007", CommandFlags.Modal)]
        public void Iof()
        {
            const string code = "DE007";
            var s = SettingsStore.Load<EdOffsetSettings>(code);
            s.StepDistance = s.StepDistance == 0 ? 0.5 : s.StepDistance;
            if (SettingsDialog.Show(code, "증분 Offset", "지정한 거리만큼 점진적으로 증가/감소하며 오프셋합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;
            Rf();
        }

        // ── [Offset] 8. DE008: 양쪽 증분 Offset ────────────────────────────────
        [CommandMethod("DAONCAD", "DE008", CommandFlags.Modal)]
        public void Bsf()
        {
            const string code = "DE008";
            var s = SettingsStore.Load<EdOffsetSettings>(code);
            s.BothSides = true;
            if (SettingsDialog.Show(code, "양쪽 증분 Offset", "양쪽 방향으로 점진적 증분 오프셋을 수행합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;
            Rf();
        }

        // ── [Offset] 9. DE009: 양쪽 Offset ────────────────────────────────────
        [CommandMethod("DAONCAD", "DE009", CommandFlags.Modal)]
        public void Obs()
        {
            const string code = "DE009";
            var s = SettingsStore.Load<EdOffsetSettings>(code);
            s.BothSides = true;
            if (SettingsDialog.Show(code, "양쪽 Offset", "양쪽 대칭 방향으로 오프셋을 수행합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;
            Rf();
        }

        // ── [Offset] 10. DE010: 레이어로 Offset ────────────────────────────────
        [CommandMethod("DAONCAD", "DE010", CommandFlags.Modal)]
        public void Otl()
        {
            const string code = "DE010";
            var s = SettingsStore.Load<EdOffsetSettings>(code);
            if (SettingsDialog.Show(code, "지정 레이어로 Offset", "오프셋된 새 객체를 지정한 레이어로 자동 배치합니다.", s, new[] { new DialogAction("ok", "확인") }) == null) return;
            Rf();
        }

        // ── [Offset] 11. DE011: 닫힌 객체 Offset ──────────────────────────────
        [CommandMethod("DAONCAD", "DE011", CommandFlags.Modal)]
        public void Ceo() => Rf();

        // ── [Offset] 12. DE012: Offset 후 결합 ────────────────────────────────
        [CommandMethod("DAONCAD", "DE012", CommandFlags.Modal)]
        public void Joo() => Rf();

        // ── [참조] 13. DE013: 참조 경로 변경, 결합 ───────────────────────────
        [CommandMethod("DAONCAD", "DE013", CommandFlags.Modal)]
        public void Chrp()
        {
            Acad.Write("\n[DE013] 외부참조 관리자(XREF)를 호출합니다.");
            Acad.Ed.Command("_.XREF");
        }

        // ── [참조] 14. DE014: 외부참조 사용된 도면 확인 ─────────────────────
        [CommandMethod("DAONCAD", "DE014", CommandFlags.Modal)]
        public void Cwrd()
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                int count = 0;
                foreach (ObjectId btrId in bt)
                {
                    var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                    if (btr.IsFromExternalReference)
                    {
                        Acad.Write($"\n외부참조: {btr.Name} (경로: {btr.PathName})");
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n총 {count}개의 외부참조가 도면에 첨부되어 있습니다.");
            }
        }

        // ── [참조] 15. DE015: 외부참조 결합, 삽입 (Bind) ──────────────────────
        [CommandMethod("DAONCAD", "DE015", CommandFlags.Modal)]
        public void Bxr()
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
                var xrefIds = new ObjectIdCollection();
                foreach (ObjectId id in bt)
                {
                    var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    if (btr.IsFromExternalReference && !btr.IsUnloaded)
                        xrefIds.Add(id);
                }

                if (xrefIds.Count > 0)
                {
                    Acad.Db.BindXrefs(xrefIds, true); // true = Insert mode
                    Acad.Write($"\n외부참조 {xrefIds.Count}개를 도면에 결합(Bind)했습니다.");
                }
                else Acad.Write("\n결합할 외부참조가 없습니다.");
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        // ── [참조] 16. DE016: 외부참조 선택 잠금/해제 ────────────────────────
        [CommandMethod("DAONCAD", "DE016", CommandFlags.Modal)]
        public void Loxr()
        {
            var opt = new PromptEntityOptions("\n잠그거나 해제할 외부참조 선택: ");
            opt.AddAllowedClass(typeof(BlockReference), exactMatch: false);
            var res = Acad.Ed.GetEntity(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var blk = (BlockReference)tr.GetObject(res.ObjectId, OpenMode.ForRead);
                var ltr = (LayerTableRecord)tr.GetObject(blk.LayerId, OpenMode.ForWrite);
                ltr.IsLocked = !ltr.IsLocked;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n외부참조 레이어 '{ltr.Name}'을(를) {(ltr.IsLocked ? "잠금" : "잠금 해제")}했습니다.");
            }
        }

        // ── [참조] 17. DE017: 모든 외부참조 결합, 삽입 ───────────────────────
        [CommandMethod("DAONCAD", "DE017", CommandFlags.Modal)]
        public void Baxr() => Bxr();

        // ── [참조] 18. DE018: 외부참조 분리 (Detach) ──────────────────────────
        [CommandMethod("DAONCAD", "DE018", CommandFlags.Modal)]
        public void Dxr()
        {
            Acad.Write("\n[DE018] 외부참조 관리자에서 분리(Detach)를 실행합니다.");
            Acad.Ed.Command("_.CLASSICXREF");
        }

        // ── [참조] 19. DE019: 외부참조 언로드 ─────────────────────────────────
        [CommandMethod("DAONCAD", "DE019", CommandFlags.Modal)]
        public void Uxr()
        {
            Acad.Write("\n[DE019] 외부참조 언로드를 실행합니다.");
            Acad.Ed.Command("_.-XREF", "_U", "*");
        }

        // ── [참조] 20. DE020: 외부참조 다시 로드 ──────────────────────────────
        [CommandMethod("DAONCAD", "DE020", CommandFlags.Modal)]
        public void Rxr()
        {
            Acad.Write("\n[DE020] 외부참조 재로드를 실행합니다.");
            Acad.Ed.Command("_.-XREF", "_R", "*");
        }

        // ── [참조] 21. DE021: 모든 외부참조 다시 로드 ────────────────────────
        [CommandMethod("DAONCAD", "DE021", CommandFlags.Modal)]
        public void Raxr() => Rxr();

        // ── [참조] 22. DE022: 선택한 외부참조 교체 ───────────────────────────
        [CommandMethod("DAONCAD", "DE022", CommandFlags.Modal)]
        public void Chxr() => Chrp();

        // ── [참조] 23. DE023: 외부참조 경로, 파일 교체 ───────────────────────
        [CommandMethod("DAONCAD", "DE023", CommandFlags.Modal)]
        public void Chxm() => Chrp();

        // ── [참조] 24. DE024: 외부참조 결합 문자 $ 삭제 ───────────────────────
        [CommandMethod("DAONCAD", "DE024", CommandFlags.Modal)]
        public void Dbt()
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForWrite);
                int count = 0;
                foreach (ObjectId id in lt)
                {
                    var ltr = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    if (ltr.Name.Contains("$"))
                    {
                        string newName = ltr.Name.Substring(ltr.Name.LastIndexOf('$') + 1);
                        if (!lt.Has(newName))
                        {
                            ltr.UpgradeOpen();
                            ltr.Name = newName;
                            count++;
                        }
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n외부참조 결합 특수문자($)를 포함한 레이어 {count}개의 이름을 정리했습니다.");
            }
        }

        // ── [참조] 25. DE025: 참조 이미지를 OLE 객체로 변환 ───────────────────
        [CommandMethod("DAONCAD", "DE025", CommandFlags.Modal)]
        public void Iole()
        {
            Acad.Write("\n[DE025] OLE 객체 삽입(INSERTOBJ)을 실행합니다.");
            Acad.Ed.Command("_.INSERTOBJ");
        }

        // ── [그룹] 26. DE026: 객체 그룹 묶기 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DE026", CommandFlags.Modal)]
        public void Bgr()
        {
            var opt = new PromptSelectionOptions { MessageForAdding = "\n그룹으로 묶을 객체들 선택: " };
            var res = Acad.Ed.GetSelection(opt);
            if (res.Status != PromptStatus.OK) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var gd = (DBDictionary)tr.GetObject(Acad.Db.GroupDictionaryId, OpenMode.ForWrite);
                var grp = new Group();
                foreach (var id in res.Value.GetObjectIds()) grp.Append(id);

                string grpName = "*"; // 익명 그룹
                gd.SetAt(grpName, grp);
                global::DaonCad.Core.AnnotationFont.Register(tr, grp, true);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {res.Value.Count}개를 하나의 그룹으로 묶었습니다.");
            }
        }

        // ── [그룹] 27. DE027: 선택 그룹 풀기 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DE027", CommandFlags.Modal)]
        public void Ugr()
        {
            Acad.Write("\n[DE027] 그룹 풀기(UNGROUP)를 실행합니다.");
            Acad.Ed.Command("_.UNGROUP");
        }

        // ── [그룹] 28. DE028: 그룹에 객체 추가 ─────────────────────────────────
        [CommandMethod("DAONCAD", "DE028", CommandFlags.Modal)]
        public void Agr()
        {
            Acad.Write("\n[DE028] 그룹 편집(GROUPEDIT)을 실행합니다.");
            Acad.Ed.Command("_.GROUPEDIT");
        }

        // ── [그룹] 29. DE029: 모든 그룹 풀기 ──────────────────────────────────
        [CommandMethod("DAONCAD", "DE029", CommandFlags.Modal)]
        public void Egr()
        {
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var gd = (DBDictionary)tr.GetObject(Acad.Db.GroupDictionaryId, OpenMode.ForWrite);
                int count = 0;
                foreach (var entry in gd)
                {
                    var grp = tr.GetObject(entry.Value, OpenMode.ForWrite) as Group;
                    if (grp != null)
                    {
                        grp.Erase();
                        count++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n도면 내 모든 그룹 {count}개를 해제했습니다.");
            }
        }

        // ── [그룹] 30. DE030: 그룹에서 객체 제거 ───────────────────────────────
        [CommandMethod("DAONCAD", "DE030", CommandFlags.Modal)]
        public void Rgr() => Agr();
    }
}

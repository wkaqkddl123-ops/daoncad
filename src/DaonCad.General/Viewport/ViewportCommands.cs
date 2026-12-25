using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Layer;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Application;
using AcViewport = Autodesk.AutoCAD.DatabaseServices.Viewport;

[assembly: CommandClass(typeof(DaonCad.General.Vp.ViewportCommands))]

namespace DaonCad.General.Vp
{
    public sealed class VpOverrideSettings
    {
        [Setting("VP 동결", "적용할 상태")] public bool Freeze { get; set; } = true;
        [Setting("VP 색상", "적용할 상태")] public bool Color { get; set; } = true;
        [Setting("VP 선종류", "적용할 상태")] public bool Linetype { get; set; } = true;
        [Setting("VP 선가중치", "적용할 상태")] public bool LineWeight { get; set; } = true;
        [Setting("VP 투명도", "적용할 상태")] public bool Transparency { get; set; } = true;
        [Setting("VP 플롯 스타일", "적용할 상태")] public bool PlotStyle { get; set; } = true;
    }

    public sealed class VpResetSettings
    {
        [Setting("VP 동결 해제도 함께", "초기화할 상태", Tip = "끄면 VP 동결은 그대로 두고 색상 등 재지정만 지웁니다.")] public bool Freeze { get; set; }
        [Setting("VP 색상", "초기화할 상태")] public bool Color { get; set; } = true;
        [Setting("VP 선종류", "초기화할 상태")] public bool Linetype { get; set; } = true;
        [Setting("VP 선가중치", "초기화할 상태")] public bool LineWeight { get; set; } = true;
        [Setting("VP 투명도", "초기화할 상태")] public bool Transparency { get; set; } = true;
        [Setting("VP 플롯 스타일", "초기화할 상태")] public bool PlotStyle { get; set; } = true;
        [Setting("목록에서 고른 레이어만", "대상 레이어", Tip = "끄면 모든 레이어를 초기화합니다.")] public bool PickLayers { get; set; }
    }

    public enum ColorInput
    {
        [Label("색상 선택 창")] Dialog,
        [Label("색상 번호 직접 입력")] Number,
    }

    public sealed class VpColorSettings
    {
        [Setting("색상 입력", "색상", Radio = true)] public ColorInput Input { get; set; } = ColorInput.Dialog;
    }

    /// <summary>
    /// 도면 › 뷰포트: 잠금(VPLCK·VPULK·VPLCKA·VPULKA), VP 레이어(VPFRZ·VPFLO·VPTHW·VPCLR·VPRST·VPMLY), 모형/배치 전환(VPTM)
    /// </summary>
    public sealed class ViewportCommands
    {
        // ── 잠금 ──────────────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "VPLCK", CommandFlags.Modal)] public void Lock() => LockPicked(true);
        [CommandMethod("DAONCAD", "VPULK", CommandFlags.Modal)] public void Unlock() => LockPicked(false);
        [CommandMethod("DAONCAD", "VPLCKA", CommandFlags.Modal)] public void LockAll() => LockLayout(true);
        [CommandMethod("DAONCAD", "VPULKA", CommandFlags.Modal)] public void UnlockAll() => LockLayout(false);

        private static void LockPicked(bool on)
        {
            if (!VpCore.RequirePaper()) return;
            var ids = VpCore.PickViewports(on ? "잠글 뷰포트 선택" : "잠금 해제할 뷰포트 선택");
            if (ids == null) return;
            Acad.Write($"\n뷰포트 {SetLock(ids, on)}개를 {(on ? "잠갔습니다" : "잠금 해제했습니다")}.");
        }

        private static void LockLayout(bool on)
        {
            if (!VpCore.RequirePaper(false)) return;
            List<ObjectId> ids;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                ids = VpCore.AllViewports(tr, VpCore.CurrentLayoutBtr(tr, Acad.Db));
            Acad.Write($"\n현재 배치의 뷰포트 {SetLock(ids, on)}개를 {(on ? "잠갔습니다" : "잠금 해제했습니다")}.");
        }

        private static int SetLock(IEnumerable<ObjectId> ids, bool on)
        {
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var vp = (AcViewport)tr.GetObject(id, OpenMode.ForWrite);
                    vp.Locked = on;
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            return n;
        }

        // ── VP 동결 ────────────────────────────────────────────────────────

        /// <summary>
        /// 뷰포트 안 객체를 골라 그 레이어를 그 뷰포트에서만 동결. 배치(종이)에 있으면 먼저 뷰포트 안으로 들어간다.
        /// 선택 방식(하나씩/윈도우·블록 내부)은 레이어 명령과 같은 설정을 쓴다.
        /// </summary>
        [CommandMethod("DAONCAD", "VPFRZ", CommandFlags.Modal)]
        public void Freeze()
        {
            var vpId = EnterViewport();
            if (vpId.IsNull) return;
            var picked = LayerPicker.Collect("이 뷰포트에서 동결할 레이어의 객체 선택", false, l => Acad.Write($"  레이어: {l}"));
            if (picked == null || picked.Layers.Count == 0) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                var ids = picked.Layers.Where(lt.Has).Select(n => lt[n]).ToList();
                var vp = (AcViewport)tr.GetObject(vpId, OpenMode.ForWrite);
                vp.FreezeLayersInViewport(ids.GetEnumerator());
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Ed.Regen();
            Acad.Write($"\n이 뷰포트에서 레이어 {picked.Layers.Count}개를 동결했습니다: {string.Join(", ", picked.Layers.Take(8))}{(picked.Layers.Count > 8 ? " …" : "")}");
        }

        /// <summary>VP 동결된 레이어만 보이게 (실행할 때마다 VP 동결 반전)</summary>
        [CommandMethod("DAONCAD", "VPFLO", CommandFlags.Modal)]
        public void FlipFrozen()
        {
            if (!VpCore.RequirePaper(false)) return;
            ObjectId vpId = Convert.ToInt32(AcApp.GetSystemVariable("CVPORT")) != 1
                ? Acad.Ed.CurrentViewportObjectId
                : VpCore.PickViewport("VP 동결을 뒤집을 뷰포트 선택");
            if (vpId.IsNull) return;
            int frozen, thawed;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var vp = (AcViewport)tr.GetObject(vpId, OpenMode.ForWrite);
                var was = new HashSet<ObjectId>(vp.GetFrozenLayers().Cast<ObjectId>());
                if (was.Count == 0) { Acad.Write("\n이 뷰포트에 VP 동결된 레이어가 없습니다."); return; }
                var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                var others = lt.Cast<ObjectId>().Where(id => !was.Contains(id)).ToList();
                vp.ThawLayersInViewport(was.ToList().GetEnumerator());
                if (others.Count > 0) vp.FreezeLayersInViewport(others.GetEnumerator());
                frozen = others.Count; thawed = was.Count;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Ed.Regen();
            Acad.Write($"\nVP 동결을 뒤집었습니다: 레이어 {thawed}개 보이고 {frozen}개 동결. 다시 실행하면 돌아갑니다.");
        }

        [CommandMethod("DAONCAD", "VPTHW", CommandFlags.Modal)]
        public void ThawAll()
        {
            if (!VpCore.RequirePaper()) return;
            var ids = VpCore.PickViewports("모든 레이어를 VP 동결 해제할 뷰포트 선택");
            if (ids == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids) ((AcViewport)tr.GetObject(id, OpenMode.ForWrite)).ThawAllLayersInViewport();
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Ed.Regen();
            Acad.Write($"\n뷰포트 {ids.Count}개의 VP 동결을 모두 풀었습니다.");
        }

        // ── VP 색상 ────────────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "VPCLR", CommandFlags.Modal)]
        public void ViewportColor()
        {
            var vpId = EnterViewport();
            if (vpId.IsNull) return;
            var picked = LayerPicker.Collect("VP 색상을 바꿀 레이어의 객체 선택", false, l => Acad.Write($"  레이어: {l}"));
            if (picked == null || picked.Layers.Count == 0) return;
            while (true)
            {
                var s = SettingsStore.Load<VpColorSettings>("VPCLR");
                Autodesk.AutoCAD.Colors.Color c;
                if (s.Input == ColorInput.Number || Acad.IsConsole)
                {
                    var t = Acad.GetString("색상 번호 또는 R,G,B [설정 변경(S)]: ", true)?.Trim();
                    if (string.IsNullOrEmpty(t)) return;
                    if (t.Equals("S", StringComparison.OrdinalIgnoreCase)) { ShowColorSettings(); continue; }
                    c = LayerInput.ParseColor(t);
                    if (c == null) { Acad.Write("\n1~255 번호나 R,G,B로 적어 주세요."); continue; }
                }
                else c = LayerInput.AskColor();
                if (c == null) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                    foreach (var n in picked.Layers.Where(lt.Has))
                    {
                        var rec = (LayerTableRecord)tr.GetObject(lt[n], OpenMode.ForWrite);
                        rec.GetViewportOverrides(vpId).Color = c;
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Ed.Regen();
                Acad.Write($"\n이 뷰포트에서 레이어 {picked.Layers.Count}개의 색을 {LayerInput.ColorText(c)}(으)로 바꿨습니다.");
                return;
            }
        }

        private static void ShowColorSettings() =>
            SettingsDialog.Show("VPCLR", "뷰포트 레이어 색상", "색상을 창에서 고를지 번호로 입력할지 정합니다.",
                SettingsStore.Load<VpColorSettings>("VPCLR"), new[] { new DialogAction("ok", "확인") });

        // ── VP 재지정 초기화 ────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "VPRST", CommandFlags.Modal)]
        public void ResetOverrides()
        {
            if (!VpCore.RequirePaper()) return;
            if (!Acad.IsConsole && SettingsDialog.Show("VPRST", "뷰포트 레이어 재지정 초기화", "체크한 상태만 원래 레이어 값으로 되돌립니다. 이 작업은 실행 취소(U)로 되돌릴 수 없습니다.", SettingsStore.Load<VpResetSettings>("VPRST"), new[] { new DialogAction("ok", "실행") }) == null) return;
            List<ObjectId> ids;
            while (true)
            {
                var kw = LayerChangeCommands.SelectWithKeywords("재지정을 초기화할 뷰포트 선택", new[] { ("S", "설정 변경(S)") }, VpCore.ViewportFilter(), out var picked);
                if (kw == "S")
                {
                    SettingsDialog.Show("VPRST", "뷰포트 레이어 재지정 초기화",
                        "체크한 상태만 원래 레이어 값으로 되돌립니다. 이 작업은 실행 취소(U)로 되돌릴 수 없습니다.",
                        SettingsStore.Load<VpResetSettings>("VPRST"), new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (picked == null) return;
                ids = picked.ToList();
                break;
            }
            var s = SettingsStore.Load<VpResetSettings>("VPRST");
            HashSet<string> only = null;
            if (s.PickLayers)
            {
                var chosen = LayerInput.ChooseLayers("초기화할 레이어");
                if (chosen == null) return;
                only = new HashSet<string>(chosen, StringComparer.OrdinalIgnoreCase);
            }
            int layers = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                foreach (var vpId in ids)
                {
                    var vp = (AcViewport)tr.GetObject(vpId, OpenMode.ForWrite);
                    if (vp.Number == 1) continue;
                    var thaw = new List<ObjectId>();
                    foreach (ObjectId lid in lt)
                    {
                        var rec = (LayerTableRecord)tr.GetObject(lid, OpenMode.ForRead);
                        if (only != null && !only.Contains(rec.Name)) continue;
                        if (s.Freeze && vp.IsLayerFrozenInViewport(lid)) thaw.Add(lid);
                        if (!rec.HasViewportOverrides(vpId)) continue;
                        rec.UpgradeOpen();
                        var o = rec.GetViewportOverrides(vpId);
                        if (s.Color && s.Linetype && s.LineWeight && s.Transparency && s.PlotStyle) o.RemoveOverrides();
                        else
                        {
                            if (s.Color) o.IsColorOverridden = false;
                            if (s.Linetype) o.IsLinetypeOverridden = false;
                            if (s.LineWeight) o.IsLineWeightOverridden = false;
                            if (s.Transparency) o.IsTransparencyOverridden = false;
                            if (s.PlotStyle) o.IsPlotStyleOverridden = false;
                        }
                        layers++;
                    }
                    if (thaw.Count > 0) vp.ThawLayersInViewport(thaw.GetEnumerator());
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Ed.Regen();
            Acad.Write($"\n뷰포트 {ids.Count}개에서 레이어 재지정 {layers}건을 초기화했습니다.");
        }

        // ── VPMLY 뷰포트 레이어 상태를 다른 뷰포트에 ─────────────────────────

        /// <summary>다른 배치에 적용하려고 기억해 둔 원본 상태 (한 번 쓰면 지움)</summary>
        private static VpLayerState _carry;

        private sealed class VpLayerState
        {
            public HashSet<ObjectId> Frozen = new HashSet<ObjectId>();
            public Dictionary<ObjectId, (Autodesk.AutoCAD.Colors.Color c, ObjectId lt, LineWeight? lw, Autodesk.AutoCAD.Colors.Transparency? tr, string ps)> Ovr =
                new Dictionary<ObjectId, (Autodesk.AutoCAD.Colors.Color, ObjectId, LineWeight?, Autodesk.AutoCAD.Colors.Transparency?, string)>();
        }

        [CommandMethod("DAONCAD", "VPMLY", CommandFlags.Modal)]
        public void MatchLayers()
        {
            if (!VpCore.RequirePaper()) return;
            if (!Acad.IsConsole && SettingsDialog.Show("VPMLY", "뷰포트 레이어 상태 적용", "체크한 VP 레이어 상태만 대상 뷰포트에 맞춥니다. 실행 취소로 되돌릴 수 없습니다.", SettingsStore.Load<VpOverrideSettings>("VPMLY"), new[] { new DialogAction("ok", "실행") }) == null) return;
            VpLayerState src = null;
            while (src == null)
            {
                var o = new PromptEntityOptions("\n원본 뷰포트 선택 " + (_carry != null ? "[복원(T)/설정 변경(S)]: " : "[설정 변경(S)]: ")) { AppendKeywordsToMessage = false };
                if (_carry != null) o.Keywords.Add("T");
                o.Keywords.Add("S");
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    if (r.StringResult.ToUpperInvariant() == "T") { src = _carry; _carry = null; break; }
                    SettingsDialog.Show("VPMLY", "뷰포트 레이어 상태 적용", "체크한 VP 레이어 상태만 대상 뷰포트에 맞춥니다. 실행 취소로 되돌릴 수 없습니다.",
                        SettingsStore.Load<VpOverrideSettings>("VPMLY"), new[] { new DialogAction("ok", "확인") });
                    continue;
                }
                if (r.Status != PromptStatus.OK) return;
                var vpId = VpCore.ViewportOf(r.ObjectId);
                if (vpId.IsNull) { Acad.Write("\n뷰포트가 아닙니다."); continue; }
                _carry = null;
                src = Read(vpId);
            }

            var kw = LayerChangeCommands.SelectWithKeywords("대상 뷰포트 선택", new[] { ("T", "다른 배치탭(T)") }, VpCore.ViewportFilter(), out var targets);
            if (kw == "T")
            {
                _carry = src;
                Acad.Write("\n원본 상태를 기억했습니다. 다른 배치 탭에서 VPMLY를 실행하고 [복원(T)]을 고르세요.");
                return;
            }
            if (targets == null) return;
            var s = SettingsStore.Load<VpOverrideSettings>("VPMLY");
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                foreach (var id in targets)
                {
                    var vp = (AcViewport)tr.GetObject(id, OpenMode.ForWrite);
                    if (vp.Number == 1) continue;
                    if (s.Freeze)
                    {
                        vp.ThawAllLayersInViewport();
                        if (src.Frozen.Count > 0) vp.FreezeLayersInViewport(src.Frozen.Where(x => !x.IsErased).ToList().GetEnumerator());
                    }
                    foreach (ObjectId lid in lt)
                    {
                        var rec = (LayerTableRecord)tr.GetObject(lid, OpenMode.ForRead);
                        src.Ovr.TryGetValue(lid, out var ov);
                        bool has = src.Ovr.ContainsKey(lid);
                        if (!has && !rec.HasViewportOverrides(id)) continue;
                        rec.UpgradeOpen();
                        var o = rec.GetViewportOverrides(id);
                        if (s.Color) { if (has && ov.c != null) o.Color = ov.c; else o.IsColorOverridden = false; }
                        if (s.Linetype) { if (has && !ov.lt.IsNull) o.LinetypeObjectId = ov.lt; else o.IsLinetypeOverridden = false; }
                        if (s.LineWeight) { if (has && ov.lw.HasValue) o.LineWeight = ov.lw.Value; else o.IsLineWeightOverridden = false; }
                        if (s.Transparency) { if (has && ov.tr.HasValue) o.Transparency = ov.tr.Value; else o.IsTransparencyOverridden = false; }
                        if (s.PlotStyle) { if (has && ov.ps != null) o.PlotStyleName = ov.ps; else o.IsPlotStyleOverridden = false; }
                    }
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Ed.Regen();
            Acad.Write($"\n뷰포트 {n}개에 원본 VP 레이어 상태를 적용했습니다.");
        }

        private static VpLayerState Read(ObjectId vpId)
        {
            var st = new VpLayerState();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var vp = (AcViewport)tr.GetObject(vpId, OpenMode.ForRead);
                foreach (ObjectId id in vp.GetFrozenLayers()) st.Frozen.Add(id);
                var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                foreach (ObjectId lid in lt)
                {
                    var rec = (LayerTableRecord)tr.GetObject(lid, OpenMode.ForRead);
                    if (!rec.HasViewportOverrides(vpId)) continue;
                    var o = rec.GetViewportOverrides(vpId);
                    st.Ovr[lid] = (o.IsColorOverridden ? o.Color : null,
                                   o.IsLinetypeOverridden ? o.LinetypeObjectId : ObjectId.Null,
                                   o.IsLineWeightOverridden ? o.LineWeight : (LineWeight?)null,
                                   o.IsTransparencyOverridden ? o.Transparency : (Autodesk.AutoCAD.Colors.Transparency?)null,
                                   o.IsPlotStyleOverridden ? o.PlotStyleName : null);
                }
            }
            return st;
        }

        // ── 모형/배치 전환 ────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "VPTM", CommandFlags.Modal)]
        public void ToggleModel()
        {
            bool model = Acad.Db.TileMode;
            AcApp.SetSystemVariable("TILEMODE", model ? 0 : 1);
            Acad.Write(model ? $"\n배치 '{LayoutManager.Current.CurrentLayout}'(으)로 전환했습니다." : "\n모형으로 전환했습니다.");
        }

        // ── 공용 ─────────────────────────────────────────────────────────

        /// <summary>
        /// 뷰포트 안(모형 공간)으로 들어간 상태로 만든다. 이미 안이면 그 뷰포트, 종이 공간이면 뷰포트를 골라 들어간다.
        /// </summary>
        internal static ObjectId EnterViewport()
        {
            if (!VpCore.RequirePaper(false)) return ObjectId.Null;
            if (Convert.ToInt32(AcApp.GetSystemVariable("CVPORT")) != 1) return Acad.Ed.CurrentViewportObjectId;
            var id = VpCore.PickViewport("작업할 뷰포트 선택");
            if (id.IsNull) return id;
            int number;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                number = ((AcViewport)tr.GetObject(id, OpenMode.ForRead)).Number;
            if (number < 2) { Acad.Write("\n꺼진 뷰포트는 쓸 수 없습니다."); return ObjectId.Null; }
            Acad.Ed.SwitchToModelSpace();
            AcApp.SetSystemVariable("CVPORT", number);
            return Acad.Ed.CurrentViewportObjectId;
        }
    }
}

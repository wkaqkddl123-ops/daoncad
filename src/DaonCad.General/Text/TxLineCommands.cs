using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Co;

[assembly: CommandClass(typeof(DaonCad.General.Tx.TxLineCommands))]

namespace DaonCad.General.Tx
{
    public enum LineMode
    {
        [Label("선에 문자 쓰고 선 자르기")] WriteCut,
        [Label("선택 문자에 걸리는 선 자르기")] CutByText,
        [Label("선 위·아래 문자 쓰기")] WriteSide,
    }

    public enum CutKind { [Label("문자 주위로 선 자르기")] Trim, [Label("자르지 않고 배경 마스크 (여러 줄 문자)")] Mask }

    public enum SidePos { [Label("선 위")] Above, [Label("선 아래")] Below, [Label("선 가운데 (걸치게)")] Center }

    public sealed class TxLineSettings
    {
        [Setting("방식", "방식", Radio = true)] public LineMode Mode { get; set; } = LineMode.WriteCut;
        [Setting("내용", "문자")] public string Content { get; set; } = "A";
        [Setting("문자 높이", "문자", Pick = PickKind.TextHeight)] public double Height { get; set; } = 2.5;
        [Setting("문자 폭", "문자")] public double Width { get; set; } = 1;
        [Setting("문자 스타일", "문자", Pick = PickKind.TextStyle)] public string Style { get; set; } = "";
        [Setting("문자 방향 선에 맞춰 회전", "문자")] public bool Align { get; set; } = true;
        [Setting("선과 같은 레이어", "문자")] public bool SameLayer { get; set; } = true;
        [Setting("지정 레이어", "문자", Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("색 (256 = 도면층별)", "문자")] public int Color { get; set; } = 256;
        [Setting("문자 개수", "개수", Column = 1)] public TxCount Count { get; set; } = TxCount.Middle;
        [Setting("폴리선은 정점 사이 중간마다", "개수", Column = 1)] public bool PerSegment { get; set; }
        [Setting("간격", "개수", Column = 1)] public double Spacing { get; set; } = 20;
        [Setting("개수", "개수", Column = 1)] public int Number { get; set; } = 3;
        [Setting("자르기", "자르기", Column = 1, Radio = true)] public CutKind Cut { get; set; } = CutKind.Trim;
        [Setting("자르는 여유 (문자 높이 ×)", "자르기", Column = 1)] public double Margin { get; set; } = 0.3;
        [Setting("마스크 크기 (문자 높이 ×, 1~5)", "자르기", Column = 1)] public double MaskScale { get; set; } = 1.5;
        [Setting("이 내용 문자만 (빈칸 = 모두)", "문자 선택 거르기", Column = 1)] public string OnlyText { get; set; } = "";
        [Setting("이 레이어 문자만 (빈칸 = 모두)", "문자 선택 거르기", Column = 1, Pick = PickKind.Layer)] public string OnlyLayer { get; set; } = "";
        [Setting("이 레이어 선만 자르기 (빈칸 = 모두)", "문자 선택 거르기", Column = 1, Pick = PickKind.Layer)] public string LineLayer { get; set; } = "";
        [Setting("문자 위치", "선 위·아래", Column = 1)] public SidePos Side { get; set; } = SidePos.Above;
        [Setting("선과 간격", "선 위·아래", Column = 1)] public double SideGap { get; set; } = 0.5;
    }

    public sealed class TxMaskSettings
    {
        [Setting("단일행 문자", "적용 객체")] public bool Text { get; set; } = true;
        [Setting("여러 줄 문자", "적용 객체")] public bool MText { get; set; } = true;
        [Setting("치수 문자", "적용 객체")] public bool Dim { get; set; } = true;
        [Setting("다중 지시선 문자", "적용 객체")] public bool Leader { get; set; } = true;
        [Setting("솔리드 해치로 (아니면 객체 가리기)", "마스크", Column = 1)] public bool Solid { get; set; }
        [Setting("해치 색 (ACI)", "마스크", Column = 1)] public int Color { get; set; } = 8;
        [Setting("간격 (문자 높이 ×)", "마스크", Column = 1)] public double Gap { get; set; } = 0.35;
    }

    /// <summary>문자 › 작성: 선에 문자 쓰기·문자로 선 자르기(TXLINE), 문자 마스크(TXMASK)</summary>
    public sealed class TxLineCommands
    {
        private static readonly TypedValue[] CurveFilter = { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE,ARC,CIRCLE,ELLIPSE,SPLINE") };

        // ── TXLINE ─────────────────────────────────────────────────────

        private static string ShowLine(string run) =>
            SettingsDialog.Show("TXLINE", "선에 문자 쓰기, 문자로 선 자르기", "선에 문자를 쓰고 문자 주위 선을 자르거나, 선택한 문자에 걸리는 선을 자르거나, 선 위·아래에 문자를 씁니다.",
                SettingsStore.Load<TxLineSettings>("TXLINE"), new[] { new DialogAction("run", run) });

        [CommandMethod("DAONCAD", "TXLINE", CommandFlags.Modal)]
        public void TextOnLine()
        {
            if (ShowLine("실행") == null) return;
            var s = SettingsStore.Load<TxLineSettings>("TXLINE");
            if (s.Mode == LineMode.CutByText) { CutByText(s); return; }
            if (string.IsNullOrEmpty(s.Content)) { Acad.Write("\n쓸 내용을 넣어야 합니다."); return; }
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n문자를 쓸 선 선택: " }, new SelectionFilter(CurveFilter));
            if (r.Status != PromptStatus.OK) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in r.Value.GetObjectIds())
                {
                    var c = (Curve)tr.GetObject(id, OpenMode.ForRead);
                    var sts = TxGeom.Stations(TxDraw.Length(c), s.Count, s.Count == TxCount.Spacing ? s.Spacing : s.Number,
                        s.Count == TxCount.Middle && s.PerSegment ? TxDraw.VertexDist(c) : null);
                    string layer = s.SameLayer ? c.Layer : s.Layer;
                    var color = TxDraw.Aci(s.Color);
                    var boxes = new List<TxBox>();
                    foreach (var d in sts)
                    {
                        var (p, ang) = TxDraw.At(c, d);
                        double a = s.Align ? TxGeom.Readable(ang) : 0;
                        if (s.Mode == LineMode.WriteSide) { SideText(tr, s, p, a, layer, color); n++; continue; }
                        if (s.Cut == CutKind.Mask)
                        {
                            TxDraw.MaskedText(tr, s.Content, p, s.Height, a, new CoordDraw(tr).Style(s.Style), s.Width, s.MaskScale, layer, color);
                            n++;
                            continue;
                        }
                        var t = new CoordDraw(tr).Text(s.Content, p, s.Height, s.Width, s.Style, layer, rotation: a);
                        t.Color = color;
                        var b = TxDraw.Box(t);
                        if (b != null) boxes.Add(b.Value.Grow(s.Height * Math.Max(0, s.Margin)));
                        n++;
                    }
                    // 쓴 문자마다 선 자르기 (조각난 선들에 차례로)
                    var pieces = new List<ObjectId> { id };
                    foreach (var b in boxes) pieces = pieces.SelectMany(pid => TxDraw.TrimInside(tr, pid, b)).ToList();
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개를 썼습니다.");
        }

        private static void SideText(Transaction tr, TxLineSettings s, Point3d p, double a, string layer, Color color)
        {
            var nrm = new Vector3d(-Math.Sin(a), Math.Cos(a), 0);
            var cd = new CoordDraw(tr);
            DBText t;
            if (s.Side == SidePos.Above) t = cd.Text(s.Content, p + nrm * s.SideGap, s.Height, s.Width, s.Style, layer, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom, a);
            else if (s.Side == SidePos.Below) t = cd.Text(s.Content, p - nrm * s.SideGap, s.Height, s.Width, s.Style, layer, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop, a);
            else t = cd.Text(s.Content, p, s.Height, s.Width, s.Style, layer, rotation: a);
            t.Color = color;
        }

        /// <summary>선택한 문자(거르기 적용)에 걸리는 선을 자르거나, 문자를 마스크 쓴 여러 줄 문자로 바꾼다</summary>
        private static void CutByText(TxLineSettings s)
        {
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n선을 자를 문자 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, TxCore.TextTypes) }));
            if (r.Status != PromptStatus.OK) return;
            int n = 0, cut = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in r.Value.GetObjectIds())
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var txt = TxCore.Get(e);
                    if (!string.IsNullOrEmpty(s.OnlyText) && txt?.Trim() != s.OnlyText.Trim()) continue;
                    if (!string.IsNullOrWhiteSpace(s.OnlyLayer) && !string.Equals(e.Layer, s.OnlyLayer.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
                    var box = TxDraw.Box(e);
                    if (box == null) continue;
                    n++;
                    double h = TxCore.Height(e);
                    if (s.Cut == CutKind.Mask)
                    {
                        if (e is MText mt) { mt.UpgradeOpen(); mt.BackgroundFill = true; mt.UseBackgroundColor = true; mt.BackgroundScaleFactor = Math.Max(1, Math.Min(5, s.MaskScale)); continue; }
                        var d = (DBText)e;
                        var m = TxDraw.MaskedText(tr, txt, box.Value.C, h, d.Rotation, d.TextStyleId, d.WidthFactor, s.MaskScale, e.Layer);
                        m.Color = e.Color;
                        e.UpgradeOpen();
                        e.Erase();
                        continue;
                    }
                    var g = box.Value.Grow(h * Math.Max(0, s.Margin));
                    foreach (var cid in TxDraw.CurvesNear(tr, g, s.LineLayer))
                        if (TxDraw.TrimInside(tr, cid, g).FirstOrDefault() != cid) cut++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write(s.Cut == CutKind.Mask ? $"\n문자 {n}개에 마스크를 썼습니다." : $"\n문자 {n}개 주위 선 {cut}개를 잘랐습니다.");
        }

        // ── TXMASK ─────────────────────────────────────────────────────

        private static void ShowMask() =>
            SettingsDialog.Show("TXMASK", "문자 마스크", "선택한 문자 뒤를 객체 가리기나 솔리드 해치로 가립니다 (문자와 그룹). 치수·다중 지시선은 자체 배경 채우기를 씁니다.",
                SettingsStore.Load<TxMaskSettings>("TXMASK"), new[] { new DialogAction("ok", "확인") });

        [CommandMethod("DAONCAD", "TXMASK", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Mask()
        {
            bool remove = false;
            ObjectId[] ids;
            var implied = Acad.Ed.SelectImplied();
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else
                while (true)
                {
                    var s0 = SettingsStore.Load<TxMaskSettings>("TXMASK");
                    var types = new List<string>();
                    if (s0.Text) types.Add("TEXT");
                    if (s0.MText) types.Add("MTEXT");
                    if (s0.Dim) types.Add("DIMENSION");
                    if (s0.Leader) types.Add("MULTILEADER");
                    if (types.Count == 0) { Acad.Write("\n적용 객체를 하나 이상 고르세요."); ShowMask(); continue; }
                    var kw = Layer.LayerChangeCommands.SelectWithKeywords(remove ? "마스크를 지울 문자 선택" : "마스크 적용할 문자 선택",
                        new[] { ("S", "설정 변경(S)"), ("E", remove ? "적용으로(E)" : "제거로(E)") },
                        new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, string.Join(",", types)) }), out ids);
                    if (kw == "S") { ShowMask(); continue; }
                    if (kw == "E") { remove = !remove; continue; }
                    if (ids == null) return;
                    break;
                }
            var s = SettingsStore.Load<TxMaskSettings>("TXMASK");
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                    if (remove ? Unmask(tr, id) : MaskOne(tr, id, s)) n++;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write(remove ? $"\n{n}개 마스크를 지웠습니다." : $"\n{n}개에 마스크를 적용했습니다.");
        }

        internal static bool MaskOne(Transaction tr, ObjectId id, TxMaskSettings s)
        {
            var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
            var color = Color.FromColorIndex(ColorMethod.ByAci, (short)Math.Max(1, Math.Min(255, s.Color)));
            switch (e)
            {
                case Dimension dim:
                    dim.UpgradeOpen();
                    if (s.Solid) { dim.Dimtfill = 2; dim.Dimtfillclr = color; } else dim.Dimtfill = 1;
                    return true;
                case MLeader ml when ml.ContentType == ContentType.MTextContent && ml.MText != null:
                    ml.UpgradeOpen();
                    var mt = ml.MText;
                    mt.BackgroundFill = true;
                    if (s.Solid) { mt.UseBackgroundColor = false; mt.BackgroundFillColor = color; } else mt.UseBackgroundColor = true;
                    mt.BackgroundScaleFactor = Math.Max(1, Math.Min(5, 1 + s.Gap * 2));
                    ml.MText = mt;
                    return true;
                case DBText _:
                case MText _:
                    if (TxDraw.GroupsOf(tr, e, TxDraw.MaskGroup).Count > 0) Unmask(tr, id);
                    var box = TxDraw.Box(e);
                    if (box == null) return false;
                    var pts = box.Value.Grow(TxCore.Height(e) * Math.Max(0, s.Gap)).Corners();
                    var m = s.Solid ? TxDraw.Solid(tr, pts, e.Layer, color) : TxDraw.Wipe(tr, pts, e.Layer);
                    if (m.IsNull) return false;
                    TxDraw.Below(tr, new[] { m }, id);
                    TxDraw.Group(tr, new[] { id, m }, TxDraw.MaskGroup);
                    return true;
            }
            return false;
        }

        internal static bool Unmask(Transaction tr, ObjectId id)
        {
            var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
            switch (e)
            {
                case Dimension dim:
                    if (dim.Dimtfill == 0) return false;
                    dim.UpgradeOpen(); dim.Dimtfill = 0;
                    return true;
                case MLeader ml when ml.ContentType == ContentType.MTextContent && ml.MText != null:
                    var mt = ml.MText;
                    if (!mt.BackgroundFill) return false;
                    ml.UpgradeOpen(); mt.BackgroundFill = false; ml.MText = mt;
                    return true;
            }
            bool any = false;
            foreach (var g in TxDraw.GroupsOf(tr, e, TxDraw.MaskGroup))
            {
                foreach (var mid in g.GetAllEntityIds())
                    if (mid != id && !mid.IsErased && tr.GetObject(mid, OpenMode.ForRead) is Entity me && (me is Wipeout || me is Hatch))
                    { me.UpgradeOpen(); me.Erase(); }
                g.UpgradeOpen();
                g.Erase();
                any = true;
            }
            return any;
        }
    }
}

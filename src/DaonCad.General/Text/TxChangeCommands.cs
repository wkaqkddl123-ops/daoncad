using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using DaonCad.General.Xl;

[assembly: CommandClass(typeof(DaonCad.General.Tx.TxChangeCommands))]

namespace DaonCad.General.Tx
{
    /// <summary>문자 특성 바꾸기 (체크한 것만) — TXPROP·TXPROPL·TXINCIR·TXINSHP 공용</summary>
    public class TxPropSettings
    {
        [Setting("높이 바꾸기", "문자 특성")] public bool ChHeight { get; set; }
        [Setting("높이", "문자 특성", Pick = PickKind.TextHeight)] public double Height { get; set; } = 2.5;
        [Setting("폭 비율 바꾸기 (단일행)", "문자 특성")] public bool ChWidth { get; set; }
        [Setting("폭 비율", "문자 특성")] public double Width { get; set; } = 1;
        [Setting("기울기 바꾸기 (단일행, −85~85°)", "문자 특성")] public bool ChOblique { get; set; }
        [Setting("기울기 (도)", "문자 특성")] public double Oblique { get; set; }
        [Setting("회전 바꾸기", "문자 특성")] public bool ChRotation { get; set; }
        [Setting("회전 (도)", "문자 특성")] public double Rotation { get; set; }
        [Setting("스타일 바꾸기", "문자 특성", Column = 1)] public bool ChStyle { get; set; }
        [Setting("문자 스타일", "문자 특성", Column = 1, Pick = PickKind.TextStyle)] public string Style { get; set; } = "";
        [Setting("레이어 바꾸기", "문자 특성", Column = 1)] public bool ChLayer { get; set; }
        [Setting("레이어", "문자 특성", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("색 바꾸기", "문자 특성", Column = 1)] public bool ChColor { get; set; }
        [Setting("색 (256 = 도면층별)", "문자 특성", Column = 1)] public int Color { get; set; } = 256;
        [Setting("정렬점 바꾸기 (위치 그대로, 단일행)", "문자 특성", Column = 1)] public bool ChJust { get; set; }
        [Setting("정렬점", "문자 특성", Column = 1)] public AttrJust Just { get; set; } = AttrJust.MiddleCenter;

        internal bool Any => ChHeight || ChWidth || ChOblique || ChRotation || ChStyle || ChLayer || ChColor || ChJust;
    }

    public sealed class TxPropLineSettings : TxPropSettings
    {
        [Setting("선 특성에 맞추기 (아니면 아래 특성으로)", "선과 맞춤")] public bool Match { get; set; } = true;
        [Setting("레이어 맞추기", "선과 맞춤")] public bool MLayer { get; set; } = true;
        [Setting("색 맞추기", "선과 맞춤")] public bool MColor { get; set; } = true;
        [Setting("선종류 맞추기", "선과 맞춤")] public bool MLinetype { get; set; }
        [Setting("선 가중치 맞추기", "선과 맞춤")] public bool MWeight { get; set; }
    }

    public enum ShapeBase { [Label("고른 원과 반지름 같은 원")] Circle, [Label("고른 블록과 이름 같은 블록")] Block, [Label("고른 폴리선과 같은 모양")] Polyline }

    public enum ShapePivot { [Label("도형 가운데")] Center, [Label("도형 아래")] Bottom }

    public sealed class TxInShapeSettings : TxPropSettings
    {
        [Setting("기준 객체", "처리")] public ShapeBase Base { get; set; } = ShapeBase.Circle;
        [Setting("문자 특성 바꾸기 (아래 체크한 특성)", "처리")] public bool Props { get; set; } = true;
        [Setting("도형과 함께 회전", "처리")] public bool Rotate { get; set; }
        [Setting("도형과 함께 축척", "처리")] public bool Scale { get; set; }
        [Setting("기준 객체와 같은 레이어만", "처리")] public bool SameLayer { get; set; }
        [Setting("회전·축척 기준", "처리")] public ShapePivot Pivot { get; set; } = ShapePivot.Center;
        [Setting("도형 안 다른 선도 함께 회전·축척", "처리")] public bool Inner { get; set; }
        [Setting("끝나면 문자 선택", "처리")] public bool SelectAfter { get; set; } = true;
    }

    public sealed class TxDelSettings
    {
        [Setting("지정 문자 삭제", "지정 문자")] public bool UseMarker { get; set; } = true;
        [Setting("지정 문자", "지정 문자")] public string Marker { get; set; } = "";
        [Setting("삭제 처리", "지정 문자")] public MarkerCut Cut { get; set; } = MarkerCut.Marker;
        [Setting("쉼표로 여러 지정 문자", "지정 문자")] public bool Multi { get; set; }
        [Setting("대소문자 구분", "지정 문자")] public bool MatchCase { get; set; }
        [Setting("개수만큼 삭제", "개수")] public bool UseCount { get; set; }
        [Setting("앞에서 몇 글자", "개수")] public int Front { get; set; }
        [Setting("뒤에서 몇 글자", "개수")] public int Back { get; set; }
        [Setting("중간: 몇 번째 글자부터", "개수")] public int MidFrom { get; set; }
        [Setting("중간: 몇 글자", "개수")] public int MidCount { get; set; }
        [Setting("공백", "공백·괄호", Column = 1)] public SpaceMode Space { get; set; } = SpaceMode.Keep;
        [Setting("글자 사이 공백 수", "공백·괄호", Column = 1)] public int SpaceCount { get; set; } = 1;
        [Setting("맨 앞에 넣기", "공백·괄호", Column = 1)] public string Prefix { get; set; } = "";
        [Setting("맨 뒤에 넣기", "공백·괄호", Column = 1)] public string Suffix { get; set; } = "";
        [Setting("괄호", "공백·괄호", Column = 1)] public BracketMode Bracket { get; set; } = BracketMode.Keep;
        [Setting("괄호 종류 (여는 것·닫는 것)", "공백·괄호", Column = 1)] public string Brackets { get; set; } = "()";
        [Setting("적용 전 미리 보기 (명령행에 바뀔 내용)", "기타", Column = 1)] public bool Preview { get; set; } = true;
        [Setting("블록 안 문자·속성도", "기타", Column = 1)] public bool InBlocks { get; set; }

        internal DeleteRule Rule => new DeleteRule
        {
            UseMarker = UseMarker, Marker = Marker ?? "", Cut = Cut, MarkerMulti = Multi, MatchCase = MatchCase,
            UseCount = UseCount, Front = Front, Back = Back, MidFrom = MidFrom, MidCount = MidCount,
            Space = Space, SpaceCount = SpaceCount, Prefix = Prefix ?? "", Suffix = Suffix ?? "", Bracket = Bracket, Brackets = Brackets ?? "()",
        };
    }

    public sealed class TxAppendSettings
    {
        [Setting("사이 공백 수", "덧붙이기")] public int Spaces { get; set; } = 1;
        [Setting("앞에 붙이기 (아니면 뒤)", "덧붙이기")] public bool Front { get; set; }
    }

    public enum JoinMode
    {
        [Label("여러 문자 선택, 모두 합치기")] All,
        [Label("여러 문자 선택, 몇 개씩 합치기")] ByCount,
        [Label("하나씩 고른 순서대로")] OneByOne,
        [Label("한 열씩 선택, 행마다 합치기")] Columns,
        [Label("한 행씩 선택, 열마다 합치기")] Rows,
        [Label("원 안의 문자끼리")] InCircles,
    }

    public enum JoinPlace { [Label("첫 문자를 고침")] First, [Label("지정 점에 새로 쓰기")] New }

    public sealed class TxJoinSettings
    {
        [Setting("합치는 방식", "방식", Radio = true)] public JoinMode Mode { get; set; } = JoinMode.All;
        [Setting("정렬 순서", "방식")] public XlTextOrder Order { get; set; } = XlTextOrder.RowsTop;
        [Setting("고른 순서대로 (정렬 안 함)", "방식")] public bool Picked { get; set; }
        [Setting("한 행씩 따로 합치기", "방식")] public bool PerRow { get; set; }
        [Setting("몇 개씩", "방식")] public int Count { get; set; } = 2;
        [Setting("하나씩: 이 개수마다 바로 합치기 (0 = 엔터로)", "방식")] public int AutoCount { get; set; }
        [Setting("결과", "놓기", Column = 1)] public JoinPlace Place { get; set; } = JoinPlace.First;
        [Setting("새로 쓸 때 줄 간격 (문자 높이 ×)", "놓기", Column = 1)] public double LineGap { get; set; } = 1.6;
        [Setting("합친 뒤 나머지 문자 지우기", "놓기", Column = 1)] public bool DeleteRest { get; set; } = true;
        [Setting("잠긴 레이어 문자도", "놓기", Column = 1)] public bool Locked { get; set; }
        [Setting("사이 공백 수", "글자", Column = 1)] public int Spaces { get; set; }
        [Setting("머리말", "글자", Column = 1)] public string Prefix { get; set; } = "";
        [Setting("사이 글자", "글자", Column = 1)] public string Joiner { get; set; } = "";
        [Setting("꼬리말", "글자", Column = 1)] public string Suffix { get; set; } = "";
        [Setting("머리말·꼬리말을 문자마다", "글자", Column = 1)] public bool EachAffix { get; set; }

        internal JoinRule Rule => new JoinRule { Spaces = Spaces, Prefix = Prefix ?? "", Joiner = Joiner ?? "", Suffix = Suffix ?? "", EachAffix = EachAffix };
    }

    public enum SplitMode { [Label("특정 문자(공백)에서 자르기")] ByText, [Label("자를 점 지정")] ByPoint }

    public enum SplitDrop { [Label("안 함")] None, [Label("자른 앞쪽 지우기")] Front, [Label("자른 뒤쪽 지우기")] Back }

    public sealed class TxSplitSettings
    {
        [Setting("자르는 방법", "방법", Radio = true)] public SplitMode Mode { get; set; } = SplitMode.ByText;
        [Setting("특정 문자 (비우면 공백마다)", "자를 기준")] public string Marker { get; set; } = "";
        [Setting("특정 문자 앞에서 자르기 (아니면 뒤에서)", "자를 기준")] public bool Before { get; set; } = true;
        [Setting("처음 한 번만", "자를 기준")] public bool Once { get; set; }
        [Setting("자른 뒤 지우기 (처음 한 곳)", "자를 기준")] public SplitDrop Drop { get; set; } = SplitDrop.None;
        [Setting("조각 앞·뒤 공백 지우기", "추가", Column = 1)] public bool Trim { get; set; } = true;
        [Setting("자른 곳에서 줄 넘김", "추가", Column = 1)] public bool LineBreak { get; set; }
        [Setting("줄 간격 (문자 높이 ×)", "추가", Column = 1)] public double LineGap { get; set; } = 1.6;
    }

    public sealed class TxOffsetSettings
    {
        [Setting("거리", "Offset")] public double Dist { get; set; } = 1;
        [Setting("문자 높이 비율", "Offset")] public double Ratio { get; set; } = 0.5;
        [Setting("비율로 (아니면 거리)", "Offset")] public bool UseRatio { get; set; }
        [Setting("양방향일 때 원본 지우기", "Offset")] public bool DeleteOriginal { get; set; } = true;
    }

    /// <summary>
    /// 문자 II › 변경: 특성 일괄(TXPROP), 선 위 문자 특성(TXPROPL), 도형 안 문자(TXINSHP), 원 안 문자(TXINCIR), 내용 일부 삭제(TXDEL), 덧붙이기(TXAPPEND),
    /// 합치기(TXJOIN), 자르기(TXSPLIT), Offset 위·아래(TXOFF)·좌·우(TXOFFH)·복사(TXOFFC)·양방향(TXOFF2)
    /// </summary>
    public sealed class TxChangeCommands
    {
        private static readonly SelectionFilter Texts = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, TxCore.TextTypes) });

        // ── 특성 바꾸기 공용 ─────────────────────────────────────────────

        internal static void ApplyProps(Transaction tr, Entity e, TxPropSettings s)
        {
            var db = e.Database;
            if (!e.IsWriteEnabled) e.UpgradeOpen();
            if (s.ChStyle && !string.IsNullOrWhiteSpace(s.Style))
            {
                var st = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
                if (st.Has(s.Style.Trim()))
                {
                    if (e is DBText d0) d0.TextStyleId = st[s.Style.Trim()];
                    else if (e is MText m0) m0.TextStyleId = st[s.Style.Trim()];
                }
            }
            if (s.ChLayer && !string.IsNullOrWhiteSpace(s.Layer)) { Layer.LayerDb.Ensure(tr, db, s.Layer.Trim(), 7); e.Layer = s.Layer.Trim(); }
            if (s.ChColor) e.Color = TxDraw.Aci(s.Color);
            if (e is DBText d)
            {
                if (s.ChJust && s.Just != AttrJust.Keep)
                {
                    var (hm, vm) = Modes(s.Just);
                    TxAlignCommands.Justify(d, hm, vm);
                }
                if (s.ChHeight && s.Height > 0) d.Height = s.Height;
                if (s.ChWidth && s.Width > 0) d.WidthFactor = s.Width;
                if (s.ChOblique && Math.Abs(s.Oblique) <= 85) d.Oblique = s.Oblique * Math.PI / 180;
                if (s.ChRotation) d.Rotation = s.Rotation * Math.PI / 180;
                d.AdjustAlignment(db);
            }
            else if (e is MText m)
            {
                if (s.ChHeight && s.Height > 0) m.TextHeight = s.Height;
                if (s.ChRotation) m.Rotation = s.Rotation * Math.PI / 180;
            }
        }

        internal static (TextHorizontalMode, TextVerticalMode) Modes(AttrJust j)
        {
            switch (j)
            {
                case AttrJust.BottomLeft: return (TextHorizontalMode.TextLeft, TextVerticalMode.TextBase);
                case AttrJust.MiddleLeft: return (TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                case AttrJust.MiddleRight: return (TextHorizontalMode.TextRight, TextVerticalMode.TextVerticalMid);
                default: return (TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
            }
        }

        /// <summary>고른 문자의 특성을 설정에 넣는다 (특성 가져오기)</summary>
        private static void PullProps(TxPropSettings s)
        {
            var id = TxCore.PickOne("특성을 가져올 문자 선택");
            if (id.IsNull) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                s.Height = TxCore.Height(e);
                s.Rotation = TxCore.Rotation(e) * 180 / Math.PI;
                s.Layer = e.Layer;
                s.Color = e.ColorIndex;
                var style = e is DBText d ? d.TextStyleId : e is MText m ? m.TextStyleId : ObjectId.Null;
                if (!style.IsNull) s.Style = ((TextStyleTableRecord)tr.GetObject(style, OpenMode.ForRead)).Name;
                if (e is DBText dt) { s.Width = dt.WidthFactor; s.Oblique = dt.Oblique * 180 / Math.PI; }
            }
            Acad.Write($"\n특성을 가져왔습니다: 높이 {s.Height:0.###}, 레이어 {s.Layer}, 스타일 {s.Style}");
        }

        // ── TXPROP 문자 특성 일괄 ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXPROP", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Props()
        {
            var implied = Acad.Ed.SelectImplied();
            var s = SettingsStore.Load<TxPropSettings>("TXPROP");
            while (true)
            {
                var k = SettingsDialog.Show("TXPROP", "문자 특성 일괄 변경", "체크한 특성만 바꿉니다. [특성 가져오기]로 도면 문자의 특성을 칸에 채울 수 있습니다.",
                    s, new[] { new DialogAction("run", implied.Status == PromptStatus.OK ? $"적용 ({implied.Value.Count}개)" : "선택해서 적용"), new DialogAction("pull", "특성 가져오기") });
                if (k == null) return;
                if (k == "pull") { PullProps(s); SettingsStore.Save("TXPROP", s); continue; }
                break;
            }
            s = SettingsStore.Load<TxPropSettings>("TXPROP");
            ObjectId[] ids;
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n특성을 바꿀 문자 선택: " }, Texts);
                if (r.Status != PromptStatus.OK) return;
                ids = r.Value.GetObjectIds();
            }
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids) ApplyProps(tr, (Entity)tr.GetObject(id, OpenMode.ForRead), s);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {ids.Length}개의 특성을 바꿨습니다.");
        }

        // ── TXPROPL 선 위 문자 특성 ───────────────────────────────────────

        [CommandMethod("DAONCAD", "TXPROPL", CommandFlags.Modal)]
        public void PropsOnLine()
        {
            if (SettingsDialog.Show("TXPROPL", "선 위 문자 특성 변경", "고른 선에 걸치는 문자를 선의 특성(레이어·색·선종류·가중치)에 맞추거나 지정 특성으로 바꿉니다.",
                    SettingsStore.Load<TxPropLineSettings>("TXPROPL"), new[] { new DialogAction("run", "선 선택") }) == null) return;
            var s = SettingsStore.Load<TxPropLineSettings>("TXPROPL");
            int total = 0;
            while (true)
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n문자에 걸친 선 선택 (엔터: 끝): " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE,ARC,CIRCLE,ELLIPSE,SPLINE") }));
                if (r.Status != PromptStatus.OK) break;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var texts = SpaceTexts(tr);
                    foreach (var cid in r.Value.GetObjectIds())
                    {
                        var c = (Curve)tr.GetObject(cid, OpenMode.ForRead);
                        foreach (var (tid, box) in texts)
                        {
                            if (!OnCurve(c, box)) continue;
                            var t = (Entity)tr.GetObject(tid, OpenMode.ForWrite);
                            if (s.Match)
                            {
                                if (s.MLayer) t.LayerId = c.LayerId;
                                if (s.MColor) t.Color = c.Color;
                                if (s.MLinetype) t.LinetypeId = c.LinetypeId;
                                if (s.MWeight) t.LineWeight = c.LineWeight;
                            }
                            else ApplyProps(tr, t, s);
                            total++;
                        }
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            Acad.Write($"\n문자 {total}개를 바꿨습니다.");
        }

        /// <summary>현재 공간 문자들과 상자</summary>
        private static List<(ObjectId id, TxBox box)> SpaceTexts(Transaction tr)
        {
            var res = new List<(ObjectId, TxBox)>();
            var sp = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
            foreach (ObjectId id in sp)
            {
                var n = id.ObjectClass.DxfName;
                if (n != "TEXT" && n != "MTEXT") continue;
                var b = TxDraw.Box((Entity)tr.GetObject(id, OpenMode.ForRead));
                if (b != null) res.Add((id, b.Value));
            }
            return res;
        }

        /// <summary>선이 문자 상자를 지나는지</summary>
        private static bool OnCurve(Curve c, TxBox box)
        {
            try
            {
                if (box.Contains(c.GetClosestPointTo(box.C, false))) return true;
                foreach (var p in box.Corners())
                    if (box.Contains(c.GetClosestPointTo(p, false))) return true;
            }
            catch (Autodesk.AutoCAD.Runtime.Exception) { }
            return false;
        }

        // ── TXINCIR 원 안 문자 ───────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXINCIR", CommandFlags.Modal)]
        public void InCircles()
        {
            if (SettingsDialog.Show("TXINCIR", "원 안의 문자 선택", "고른 원 안의 문자를 선택합니다. 특성을 체크하면 그 특성으로 바꿉니다.",
                    SettingsStore.Load<TxPropSettings>("TXINCIR"), new[] { new DialogAction("run", "원 선택") }) == null) return;
            var s = SettingsStore.Load<TxPropSettings>("TXINCIR");
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n원 선택: " }, new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "CIRCLE") }));
            if (r.Status != PromptStatus.OK) return;
            var found = new List<ObjectId>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var texts = SpaceTexts(tr);
                foreach (var cid in r.Value.GetObjectIds())
                {
                    var c = (Circle)tr.GetObject(cid, OpenMode.ForRead);
                    found.AddRange(texts.Where(t => t.box.C.DistanceTo(c.Center) < c.Radius).Select(t => t.id));
                }
                found = found.Distinct().ToList();
                if (s.Any) foreach (var id in found) ApplyProps(tr, (Entity)tr.GetObject(id, OpenMode.ForRead), s);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n원 안의 문자 {found.Count}개" + (s.Any ? "의 특성을 바꿨습니다." : "를 선택했습니다."));
            if (found.Count > 0) Acad.Ed.SetImpliedSelection(found.ToArray());
        }

        // ── TXINSHP 원·도형 안 문자 ──────────────────────────────────────

        [CommandMethod("DAONCAD", "TXINSHP", CommandFlags.Modal)]
        public void InShapes()
        {
            if (SettingsDialog.Show("TXINSHP", "원·도형 안 문자 변경, 선택", "고른 원(같은 반지름)·블록(같은 이름)·폴리선(같은 모양) 안의 문자를 바꾸거나 선택하고, 도형과 함께 회전·축척합니다.",
                    SettingsStore.Load<TxInShapeSettings>("TXINSHP"), new[] { new DialogAction("run", "기준 객체 선택") }) == null) return;
            var s = SettingsStore.Load<TxInShapeSettings>("TXINSHP");
            var o = new PromptEntityOptions($"\n기준 {(s.Base == ShapeBase.Circle ? "원" : s.Base == ShapeBase.Block ? "블록" : "폴리선")} 선택: ");
            o.SetRejectMessage("\n기준 객체 종류가 아닙니다.");
            o.AddAllowedClass(s.Base == ShapeBase.Circle ? typeof(Circle) : s.Base == ShapeBase.Block ? typeof(BlockReference) : typeof(Polyline), false);
            var br0 = Acad.Ed.GetEntity(o);
            if (br0.Status != PromptStatus.OK) return;
            var dxf = s.Base == ShapeBase.Circle ? "CIRCLE" : s.Base == ShapeBase.Block ? "INSERT" : "LWPOLYLINE";
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n처리할 도형들 선택: " }, new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, dxf) }));
            if (r.Status != PromptStatus.OK) return;
            double? angle = null, scale = null;
            if (s.Rotate) { angle = Acad.GetDouble("회전 각도 (도)", 90); if (angle == null) return; }
            if (s.Scale) { scale = Acad.GetDouble("축척", 1, false); if (scale == null || scale <= 0) return; }
            var picked = new List<ObjectId>();
            int shapes = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var baseEnt = (Entity)tr.GetObject(br0.ObjectId, OpenMode.ForRead);
                var texts = SpaceTexts(tr);
                var others = s.Inner ? SpaceCurves(tr) : new List<ObjectId>();
                foreach (var id in r.Value.GetObjectIds())
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    if (s.SameLayer && e.LayerId != baseEnt.LayerId) continue;
                    if (!SameShape(tr, baseEnt, e)) continue;
                    var inside = Inside(tr, e);
                    if (inside == null) continue;
                    shapes++;
                    var mine = texts.Where(t => inside(t.box.C)).Select(t => t.id).ToList();
                    picked.AddRange(mine);
                    if (s.Props && s.Any) foreach (var t in mine) ApplyProps(tr, (Entity)tr.GetObject(t, OpenMode.ForRead), s);
                    if (angle == null && scale == null) continue;
                    var ext = e.GeometricExtents;
                    var c = new Point3d((ext.MinPoint.X + ext.MaxPoint.X) / 2, (ext.MinPoint.Y + ext.MaxPoint.Y) / 2, 0);
                    var pivot = s.Pivot == ShapePivot.Bottom ? new Point3d(c.X, ext.MinPoint.Y, 0) : c;
                    var m = Matrix3d.Identity;
                    if (angle != null) m = Matrix3d.Rotation(angle.Value * Math.PI / 180, Vector3d.ZAxis, pivot) * m;
                    if (scale != null) m = Matrix3d.Scaling(scale.Value, pivot) * m;
                    var move = new List<ObjectId> { id };
                    move.AddRange(mine);
                    if (s.Inner) move.AddRange(others.Where(x => x != id && Fully(tr, x, inside)));
                    foreach (var mid in move.Distinct()) ((Entity)tr.GetObject(mid, OpenMode.ForWrite)).TransformBy(m);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n도형 {shapes}개, 안의 문자 {picked.Count}개를 처리했습니다.");
            if (s.SelectAfter && picked.Count > 0) Acad.Ed.SetImpliedSelection(picked.Distinct().ToArray());
        }

        private static List<ObjectId> SpaceCurves(Transaction tr)
        {
            var sp = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
            var cls = Autodesk.AutoCAD.Runtime.RXObject.GetClass(typeof(Curve));
            return sp.Cast<ObjectId>().Where(id => id.ObjectClass.IsDerivedFrom(cls)).ToList();
        }

        private static bool Fully(Transaction tr, ObjectId id, Func<Point3d, bool> inside)
        {
            try
            {
                var x = ((Entity)tr.GetObject(id, OpenMode.ForRead)).GeometricExtents;
                return inside(x.MinPoint) && inside(x.MaxPoint) && inside(new Point3d(x.MinPoint.X, x.MaxPoint.Y, 0)) && inside(new Point3d(x.MaxPoint.X, x.MinPoint.Y, 0));
            }
            catch (Autodesk.AutoCAD.Runtime.Exception) { return false; }
        }

        private static bool SameShape(Transaction tr, Entity a, Entity b)
        {
            switch (a)
            {
                case Circle ca when b is Circle cb: return Math.Abs(ca.Radius - cb.Radius) <= ca.Radius * 1e-6;
                case BlockReference ra when b is BlockReference rb: return Name(tr, ra).Equals(Name(tr, rb), StringComparison.OrdinalIgnoreCase);
                case Polyline pa when b is Polyline pb:
                    return pa.NumberOfVertices == pb.NumberOfVertices && Math.Abs(pa.Length - pb.Length) <= pa.Length * 1e-6
                        && (!pa.Closed || Math.Abs(pa.Area - pb.Area) <= Math.Max(pa.Area, 1e-9) * 1e-6);
            }
            return false;
        }

        private static string Name(Transaction tr, BlockReference br) =>
            br.IsDynamicBlock ? ((BlockTableRecord)tr.GetObject(br.DynamicBlockTableRecord, OpenMode.ForRead)).Name : br.Name;

        /// <summary>도형 안 판정 함수 (원: 반지름 안, 폴리선: 다각형 안, 블록: 안의 원 또는 범위)</summary>
        private static Func<Point3d, bool> Inside(Transaction tr, Entity e)
        {
            switch (e)
            {
                case Circle c: return p => p.DistanceTo(c.Center) < c.Radius;
                case Polyline pl:
                    var pts = Enumerable.Range(0, pl.NumberOfVertices).Select(i => pl.GetPoint2dAt(i)).ToList();
                    return p => InPolygon(pts, p.X, p.Y);
                case BlockReference br:
                    try
                    {
                        var x = br.GeometricExtents;
                        var c = new Point3d((x.MinPoint.X + x.MaxPoint.X) / 2, (x.MinPoint.Y + x.MaxPoint.Y) / 2, 0);
                        double r = Math.Min(x.MaxPoint.X - x.MinPoint.X, x.MaxPoint.Y - x.MinPoint.Y) / 2;
                        return p => new Point3d(p.X, p.Y, 0).DistanceTo(c) < r;
                    }
                    catch (Autodesk.AutoCAD.Runtime.Exception) { return null; }
            }
            return null;
        }

        internal static bool InPolygon(IList<Point2d> poly, double x, double y)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if ((poly[i].Y > y) != (poly[j].Y > y) && x < (poly[j].X - poly[i].X) * (y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X) inside = !inside;
            return inside;
        }

        // ── TXDEL 내용 일부 삭제 ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXDEL", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void DeletePart()
        {
            var implied = Acad.Ed.SelectImplied();
            if (SettingsDialog.Show("TXDEL", "문자 내용 일부 삭제", "지정 문자·개수만큼·공백·괄호 조건으로 내용을 고칩니다. 체크한 것만 위에서부터 차례로 적용합니다.",
                    SettingsStore.Load<TxDelSettings>("TXDEL"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<TxDelSettings>("TXDEL");
            ObjectId[] ids;
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n고칠 문자 선택: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, s.InBlocks ? TxCore.TextTypes + ",INSERT,MULTILEADER" : TxCore.TextTypes + ",MULTILEADER") }));
                if (r.Status != PromptStatus.OK) return;
                ids = r.Value.GetObjectIds();
            }
            var rule = s.Rule;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var t = new TxTargets { InBlocks = s.InBlocks, Attr = s.InBlocks, SkipOff = false };
                var hits = TxScan.Collect(Acad.Db, tr, FindScope.Selection, t, ids);
                var changes = hits.Select(h => (h, v: TxEdit.Delete(h.Text, rule))).Where(x => x.v != x.h.Text).ToList();
                if (changes.Count == 0) { Acad.Write("\n바뀔 문자가 없습니다."); return; }
                foreach (var (h, v) in changes.Take(15)) Acad.Write($"\n  {TxFindCommands.Short(h.Text)} → {TxFindCommands.Short(v)}");
                if (changes.Count > 15) Acad.Write($"\n  … 외 {changes.Count - 15}개");
                if (s.Preview && !Acad.IsConsole && Acad.AskYesNo($"문자 {changes.Count}개를 바꿀까요?", true) != true) return;
                foreach (var (h, v) in changes) TxScan.SetText(tr, h.Id, v);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n문자 {changes.Count}개를 고쳤습니다.");
            }
        }

        // ── TXAPPEND 덧붙이기 ────────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXAPPEND", CommandFlags.Modal)]
        public void Append()
        {
            var s = SettingsStore.Load<TxAppendSettings>("TXAPPEND");
            string add;
            while (true)
            {
                var o = new PromptEntityOptions($"\n덧붙일 내용이 있는 문자 선택 [공백 수(S)] <공백 {s.Spaces}>: ") { AppendKeywordsToMessage = false };
                o.Keywords.Add("S");
                var r = Acad.Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword)
                {
                    var v = Acad.GetDouble("사이 공백 수", s.Spaces, false);
                    if (v != null) { s.Spaces = (int)v.Value; SettingsStore.Save("TXAPPEND", s); }
                    continue;
                }
                if (r.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction()) add = TxCore.Get((Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead));
                if (add == null) { Acad.Write("\n문자가 아닙니다."); continue; }
                break;
            }
            var sr = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n붙일 대상 문자들 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, TxCore.TextTypes + ",MULTILEADER") }));
            if (sr.Status != PromptStatus.OK) return;
            var k = Acad.AskKeyword($"[앞에 붙이기(F)/뒤에 붙이기(B)] <{(s.Front ? "F" : "B")}>: ", new[] { "F", "B" }, s.Front ? "F" : "B");
            if (k == null) return;
            s.Front = k == "F";
            SettingsStore.Save("TXAPPEND", s);
            var gap = new string(' ', Math.Max(0, s.Spaces));
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in sr.Value.GetObjectIds())
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var t = TxCore.Get(e);
                    if (t != null && TxCore.Set(e, s.Front ? add + gap + t : t + gap + add)) n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개에 덧붙였습니다.");
        }

        // ── TXJOIN 합치기 ───────────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXJOIN", CommandFlags.Modal)]
        public void Join()
        {
            if (SettingsDialog.Show("TXJOIN", "문자 합치기", "여러 문자를 정렬 순서대로 하나로 합칩니다. 몇 개씩, 하나씩, 열·행별, 원 안 문자끼리도 됩니다.",
                    SettingsStore.Load<TxJoinSettings>("TXJOIN"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<TxJoinSettings>("TXJOIN");
            switch (s.Mode)
            {
                case JoinMode.Columns:
                case JoinMode.Rows:
                    var sets = new List<List<ObjectId>>();
                    while (true)
                    {
                        var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = $"\n합칠 문자 {(s.Mode == JoinMode.Columns ? "열" : "행")} {sets.Count + 1} 선택 (엔터: 끝): " }, Texts);
                        if (r.Status != PromptStatus.OK) break;
                        using (var tr = Acad.Db.TransactionManager.StartTransaction())
                            sets.Add(TxCore.Ordered(tr, r.Value.GetObjectIds(), s.Mode == JoinMode.Columns ? XlTextOrder.TopDown : XlTextOrder.LeftRight));
                    }
                    if (sets.Count < 2) return;
                    int len = sets.Max(x => x.Count);
                    var groups = Enumerable.Range(0, len).Select(i => sets.Where(x => i < x.Count).Select(x => x[i]).ToList()).ToList();
                    Place(groups, s);
                    return;
                case JoinMode.OneByOne:
                    while (true)
                    {
                        var list = new List<ObjectId>();
                        while (true)
                        {
                            var id = TxCore.PickOne($"합칠 문자 {list.Count + 1} 선택 (엔터: 합치기)", true);
                            if (id.IsNull) break;
                            if (!list.Contains(id)) list.Add(id);
                            if (s.AutoCount > 1 && list.Count >= s.AutoCount) break;
                        }
                        if (list.Count < 2) return;
                        Place(new List<List<ObjectId>> { list }, s);
                    }
                case JoinMode.InCircles:
                    var cr = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n원 선택: " }, new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "CIRCLE") }));
                    if (cr.Status != PromptStatus.OK) return;
                    var cg = new List<List<ObjectId>>();
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        var texts = SpaceTexts(tr);
                        foreach (var cid in cr.Value.GetObjectIds())
                        {
                            var c = (Circle)tr.GetObject(cid, OpenMode.ForRead);
                            var ins = texts.Where(t => t.box.C.DistanceTo(c.Center) < c.Radius).Select(t => t.id).ToList();
                            if (ins.Count > 1) cg.Add(TxCore.Ordered(tr, ins, s.Order));
                        }
                    }
                    Place(cg, s);
                    return;
                default:
                    while (true)
                    {
                        var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n합칠 문자들 선택 (엔터: 끝): " }, Texts);
                        if (r.Status != PromptStatus.OK) return;
                        List<List<ObjectId>> groups2;
                        using (var tr = Acad.Db.TransactionManager.StartTransaction())
                        {
                            var ids = r.Value.GetObjectIds();
                            var ordered = s.Picked ? ids.ToList() : TxCore.Ordered(tr, ids, s.Order);
                            if (s.Mode == JoinMode.ByCount)
                            {
                                int n = s.Count;
                                if (n < 2) { var v = Acad.GetDouble("몇 개씩", 2, false); if (v == null) return; n = Math.Max(2, (int)v.Value); }
                                groups2 = Enumerable.Range(0, (ordered.Count + n - 1) / n).Select(i => ordered.Skip(i * n).Take(n).ToList()).ToList();
                            }
                            else groups2 = s.PerRow ? Rows(tr, ordered) : new List<List<ObjectId>> { ordered };
                        }
                        Place(groups2, s);
                    }
            }
        }

        /// <summary>위치 순서 목록을 줄(Y)로 묶기 (오차 = 높이 × 0.5)</summary>
        private static List<List<ObjectId>> Rows(Transaction tr, List<ObjectId> ordered)
        {
            var res = new List<List<ObjectId>>();
            var toUcs = Acad.Ed.CurrentUserCoordinateSystem.Inverse();
            double lastY = double.NaN, tol = 0;
            foreach (var id in ordered)
            {
                var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                double y = TxCore.Center(e).TransformBy(toUcs).Y;
                if (res.Count == 0 || Math.Abs(y - lastY) > tol) { res.Add(new List<ObjectId>()); lastY = y; tol = TxCore.Height(e) * 0.5; }
                res[res.Count - 1].Add(id);
            }
            return res;
        }

        /// <summary>묶음마다 합친 내용을 첫 문자에 넣거나 지정 점에 새로 쓴다</summary>
        private static void Place(List<List<ObjectId>> groups, TxJoinSettings s)
        {
            groups = groups.Where(g => g.Count > 0).ToList();
            if (groups.Count == 0) return;
            Point3d? at = null;
            if (s.Place == JoinPlace.New) { at = Acad.GetPoint("합친 문자 쓸 점"); if (at == null) return; }
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var all = groups.SelectMany(g => g).ToList();
                Action work = () =>
                {
                    for (int i = 0; i < groups.Count; i++)
                    {
                        var g = groups[i];
                        var first = (Entity)tr.GetObject(g[0], OpenMode.ForRead);
                        var text = TxEdit.Join(g.Select(id => TxCore.Get((Entity)tr.GetObject(id, OpenMode.ForRead)) ?? "").ToList(), s.Rule);
                        if (at != null)
                        {
                            double h = TxCore.Height(first);
                            double rot = TxCore.Rotation(first);
                            var down = new Vector3d(Math.Sin(rot), -Math.Cos(rot), 0);
                            var t = TxCore.CopyLike(tr, first, text, Point3d.Origin);
                            t.TransformBy(Matrix3d.Displacement(at.Value + down * (h * s.LineGap * i) - t.Position));
                            if (s.DeleteRest) foreach (var id in g) tr.GetObject(id, OpenMode.ForWrite).Erase();
                        }
                        else
                        {
                            TxCore.Set(first, text);
                            if (s.DeleteRest) foreach (var id in g.Skip(1)) tr.GetObject(id, OpenMode.ForWrite).Erase();
                        }
                    }
                };
                if (s.Locked) TxScan.Unlocked(Acad.Db, tr, all, work); else work();
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n{groups.Count}묶음을 합쳤습니다.");
        }

        // ── TXSPLIT 자르기 ──────────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXSPLIT", CommandFlags.Modal)]
        public void Split()
        {
            if (SettingsDialog.Show("TXSPLIT", "문자 자르기", "문자를 공백·특정 문자에서 또는 지정한 점에서 자릅니다. 위치는 그대로이고, 줄 넘김도 됩니다 (단일행 문자).",
                    SettingsStore.Load<TxSplitSettings>("TXSPLIT"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<TxSplitSettings>("TXSPLIT");
            if (s.Mode == SplitMode.ByPoint)
            {
                while (true)
                {
                    var id = TxCore.PickOne("자를 문자 선택 (엔터: 끝)", true);
                    if (id.IsNull) return;
                    var p = Acad.GetPoint("자를 점");
                    if (p == null) return;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        if (!(tr.GetObject(id, OpenMode.ForRead) is DBText d)) { Acad.Write("\n단일행 문자만 자를 수 있습니다."); continue; }
                        var dir = new Vector3d(Math.Cos(d.Rotation), Math.Sin(d.Rotation), 0);
                        double dist = (p.Value - d.Position).DotProduct(dir);
                        int k = 1;
                        while (k < d.TextString.Length && Prefix(d, k) < dist) k++;
                        if (k <= 0 || k >= d.TextString.Length) { Acad.Write("\n문자 밖입니다."); continue; }
                        Rebuild(tr, d, TxEdit.Pieces(d.TextString, new[] { k }, s.Trim), s);
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
                }
            }
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n자를 문자 선택: " }, new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "TEXT") }));
            if (r.Status != PromptStatus.OK) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in r.Value.GetObjectIds())
                {
                    var d = (DBText)tr.GetObject(id, OpenMode.ForRead);
                    var text = d.TextString;
                    var cuts = TxEdit.SplitAt(text, s.Marker, s.Before, s.Once || s.Drop != SplitDrop.None);
                    if (cuts.Count == 0) continue;
                    var pieces = TxEdit.Pieces(text, cuts, s.Trim);
                    if (s.Drop == SplitDrop.Front && pieces.Count > 1) pieces = pieces.Skip(1).ToList();
                    else if (s.Drop == SplitDrop.Back && pieces.Count > 1) pieces = pieces.Take(1).ToList();
                    Rebuild(tr, d, pieces, s);
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개를 잘랐습니다.");
        }

        /// <summary>앞 k 글자 폭 (끝 공백까지 재려고 'I'를 붙여 잰 뒤 뺀다)</summary>
        private static double Prefix(DBText d, int k)
        {
            if (k <= 0) return 0;
            using (var c = (DBText)d.Clone())
            {
                c.HorizontalMode = TextHorizontalMode.TextLeft; c.VerticalMode = TextVerticalMode.TextBase;
                c.TextString = d.TextString.Substring(0, k) + "I";
                double a = TxCore.Width(c);
                c.TextString = "I";
                return Math.Max(0, a - TxCore.Width(c));
            }
        }

        /// <summary>조각들을 원래 자리(또는 줄 넘김)에 새 문자로 만들고 원본을 지운다</summary>
        private static void Rebuild(Transaction tr, DBText d, List<(int start, string text)> pieces, TxSplitSettings s)
        {
            if (pieces.Count == 0) return;
            var dir = new Vector3d(Math.Cos(d.Rotation), Math.Sin(d.Rotation), 0);
            var down = new Vector3d(Math.Sin(d.Rotation), -Math.Cos(d.Rotation), 0);
            var space = (BlockTableRecord)tr.GetObject(d.OwnerId, OpenMode.ForWrite);
            for (int i = 0; i < pieces.Count; i++)
            {
                var t = (DBText)d.Clone();
                t.HorizontalMode = TextHorizontalMode.TextLeft;
                t.VerticalMode = TextVerticalMode.TextBase;
                t.TextString = pieces[i].text;
                t.Position = s.LineBreak ? d.Position + down * (d.Height * s.LineGap * i) : d.Position + dir * Prefix(d, pieces[i].start);
                space.AppendEntity(t);
                global::DaonCad.Core.AnnotationFont.Register(tr, t, true);
                t.AdjustAlignment(d.Database);
            }
            d.UpgradeOpen();
            d.Erase();
        }

        // ── Offset 4종 ─────────────────────────────────────────────────

        [CommandMethod("DAONCAD", "TXOFF", CommandFlags.Modal | CommandFlags.UsePickSet)] public void OffUp() => Offset("TXOFF", "Offset", false, false, false);
        [CommandMethod("DAONCAD", "TXOFFH", CommandFlags.Modal | CommandFlags.UsePickSet)] public void OffSide() => Offset("TXOFFH", "수평 Offset", true, false, false);
        [CommandMethod("DAONCAD", "TXOFFC", CommandFlags.Modal | CommandFlags.UsePickSet)] public void OffCopy() => Offset("TXOFFC", "복사 Offset", false, true, false);
        [CommandMethod("DAONCAD", "TXOFF2", CommandFlags.Modal | CommandFlags.UsePickSet)] public void OffBoth() => Offset("TXOFF2", "양방향 Offset", false, true, true);

        /// <summary>문자 방향 기준 위(+)·아래(−) 또는 오른쪽(+)·왼쪽(−)으로 이동/복사. 거리 또는 문자 높이 비율.</summary>
        private static void Offset(string code, string name, bool sideways, bool copy, bool both)
        {
            var s = SettingsStore.Load<TxOffsetSettings>("TXOFF");
            ObjectId[] ids;
            var implied = Acad.Ed.SelectImplied();
            if (implied.Status == PromptStatus.OK) ids = implied.Value.GetObjectIds();
            else
                while (true)
                {
                    var kw = TxCore.Select($"{name}할 문자 선택", false, out ids);
                    if (kw == "S")
                    {
                        if (both)
                        {
                            var yn = Acad.AskYesNo("Offset 후 원본 문자 지우기", s.DeleteOriginal);
                            if (yn != null) { s.DeleteOriginal = yn.Value; SettingsStore.Save("TXOFF", s); }
                        }
                        continue;
                    }
                    if (ids == null) return;
                    break;
                }
            while (true)
            {
                var o = s.UseRatio
                    ? new PromptDoubleOptions($"\n{name} 문자 높이 비율 입력 또는 [거리 입력(D)] <{s.Ratio}>: ") { AllowNone = true, AppendKeywordsToMessage = false }
                    : new PromptDoubleOptions($"\n{name} 거리 입력 (+ {(sideways ? "오른쪽" : "위")}, − {(sideways ? "왼쪽" : "아래")}) 또는 [문자 비율 입력(P)] <{s.Dist}>: ") { AllowNone = true, AppendKeywordsToMessage = false };
                o.Keywords.Add(s.UseRatio ? "D" : "P");
                var r = Acad.Ed.GetDouble(o);
                if (r.Status == PromptStatus.Keyword) { s.UseRatio = !s.UseRatio; SettingsStore.Save("TXOFF", s); continue; }
                if (r.Status == PromptStatus.OK) { if (s.UseRatio) s.Ratio = r.Value; else s.Dist = r.Value; SettingsStore.Save("TXOFF", s); }
                else if (r.Status != PromptStatus.None) return;
                break;
            }
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    if (!TxCore.IsText(e)) continue;
                    double d = s.UseRatio ? TxCore.Height(e) * s.Ratio : s.Dist;
                    double rot = TxCore.Rotation(e);
                    var v = sideways ? new Vector3d(Math.Cos(rot), Math.Sin(rot), 0) : new Vector3d(-Math.Sin(rot), Math.Cos(rot), 0);
                    var space = (BlockTableRecord)tr.GetObject(e.OwnerId, OpenMode.ForWrite);
                    foreach (var sign in both ? new[] { 1.0, -1.0 } : new[] { 1.0 })
                    {
                        var m = Matrix3d.Displacement(v * d * sign);
                        if (copy)
                        {
                            var c = (Entity)e.Clone();
                            c.TransformBy(m);
                            space.AppendEntity(c);
                            global::DaonCad.Core.AnnotationFont.Register(tr, c, true);
                        }
                        else { e.UpgradeOpen(); e.TransformBy(m); }
                    }
                    if (both && s.DeleteOriginal) { e.UpgradeOpen(); e.Erase(); }
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개를 {name}했습니다.");
        }
    }
}

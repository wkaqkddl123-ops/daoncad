using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tx.TxEffectCommands))]

namespace DaonCad.General.Tx
{
    public sealed class TxOutlineSettings
    {
        [Setting("단일행 문자", "대상")] public bool Text { get; set; } = true;
        [Setting("여러 줄 문자", "대상")] public bool MText { get; set; } = true;
        [Setting("외곽선 만든 뒤 원본 문자 지우기", "설정")] public bool DeleteSource { get; set; }
        [Setting("곡선 정밀도 (0~20, 기본 5)", "설정")] public int Precision { get; set; } = 5;
        [Setting("원본 문자와 같은 레이어·색", "레이어·색", Column = 1)] public bool Same { get; set; } = true;
        [Setting("지정 레이어", "레이어·색", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("지정 색 (256 = 도면층별)", "레이어·색", Column = 1)] public int Color { get; set; } = 256;
    }

    public enum ShadowKind { [Label("문자 외곽선 (두께 있는 폴리선)")] Outline, [Label("문자 복사 (뒤로 비켜 놓기)")] Copy }

    public sealed class TxShadowSettings
    {
        [Setting("단일행 문자", "대상")] public bool Text { get; set; } = true;
        [Setting("여러 줄 문자", "대상")] public bool MText { get; set; } = true;
        [Setting("그림자 모양", "모양", Radio = true)] public ShadowKind Kind { get; set; } = ShadowKind.Outline;
        [Setting("곡선 정밀도 (0~20)", "모양")] public int Precision { get; set; } = 5;
        [Setting("외곽선 두께 (문자 높이 %)", "모양")] public double Thickness { get; set; } = 10;
        [Setting("복사 X 거리 (문자 높이 %)", "모양")] public double OffX { get; set; } = 8;
        [Setting("복사 Y 거리 (문자 높이 %)", "모양")] public double OffY { get; set; } = -8;
        [Setting("원본 문자와 같은 레이어", "그림자", Column = 1)] public bool SameLayer { get; set; } = true;
        [Setting("지정 레이어", "그림자", Column = 1, Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("그림자 색 (ACI)", "그림자", Column = 1)] public int Color { get; set; } = 8;
        [Setting("원본 문자와 그룹으로", "그림자", Column = 1)] public bool Group { get; set; } = true;
        [Setting("원본 문자 색 바꾸기 (-1 = 그대로)", "원본", Column = 1)] public int SourceColor { get; set; } = -1;
    }

    /// <summary>문자 › 기타: 외곽선 추출(TXOUT), 그림자(TXSHADOW). 트루타입 글꼴만 (SHX는 건너뜀).</summary>
    public sealed class TxEffectCommands
    {
        /// <summary>대상 문자 고르기 (S = 설정 바꾼 뒤 다시 고르기)</summary>
        private static ObjectId[] Pick(string code, string title, Func<(bool text, bool mtext)> targets, Action show)
        {
            while (true)
            {
                var (text, mtext) = targets();
                var types = (text ? "TEXT" : "") + (text && mtext ? "," : "") + (mtext ? "MTEXT" : "");
                if (types.Length == 0) { Acad.Write("\n대상 객체를 하나 이상 고르세요."); show(); return null; }
                var kw = Layer.LayerChangeCommands.SelectWithKeywords(title, new[] { ("S", "설정 변경(S)") },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, types) }), out var ids);
                if (kw == "S") { show(); continue; }
                return ids;
            }
        }

        // ── TXOUT 외곽선 ───────────────────────────────────────────────

        private static void ShowOut() =>
            SettingsDialog.Show("TXOUT", "문자 외곽선 추출", "선택한 문자의 글자 외곽을 닫힌 폴리선으로 만듭니다. 트루타입 글꼴만 됩니다 (SHX는 TXTEXP 사용).",
                SettingsStore.Load<TxOutlineSettings>("TXOUT"), new[] { new DialogAction("ok", "확인") });

        [CommandMethod("DAONCAD", "TXOUT", CommandFlags.Modal)]
        public void Outline()
        {
            var ids = Pick("TXOUT", "외곽선을 만들 문자 선택", () => { var x = SettingsStore.Load<TxOutlineSettings>("TXOUT"); return (x.Text, x.MText); }, ShowOut);
            if (ids == null) return;
            var s = SettingsStore.Load<TxOutlineSettings>("TXOUT");
            int n = 0, skip = 0, lines = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    var loops = Loops(tr, e, s.Precision);
                    if (loops == null) { skip++; continue; }
                    string layer = s.Same ? e.Layer : s.Layer;
                    var color = s.Same ? e.Color : TxDraw.Aci(s.Color);
                    foreach (var l in loops) { TxDraw.Add(tr, Closed(l, 0), layer, color); lines++; }
                    if (s.DeleteSource) { e.UpgradeOpen(); e.Erase(); }
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개에서 외곽선 {lines}개를 만들었습니다." + (skip > 0 ? $" 트루타입이 아니거나 글꼴을 못 찾은 {skip}개는 건너뛰었습니다." : ""));
        }

        // ── TXSHADOW 그림자 ────────────────────────────────────────────

        private static void ShowShadow() =>
            SettingsDialog.Show("TXSHADOW", "문자 그림자", "문자 외곽선을 두껍게 그리거나 문자를 비켜 복사해 그림자를 만듭니다 (원본 문자 뒤로).",
                SettingsStore.Load<TxShadowSettings>("TXSHADOW"), new[] { new DialogAction("ok", "확인") });

        [CommandMethod("DAONCAD", "TXSHADOW", CommandFlags.Modal)]
        public void Shadow()
        {
            var ids = Pick("TXSHADOW", "그림자를 넣을 문자 선택", () => { var x = SettingsStore.Load<TxShadowSettings>("TXSHADOW"); return (x.Text, x.MText); }, ShowShadow);
            if (ids == null) return;
            var s = SettingsStore.Load<TxShadowSettings>("TXSHADOW");
            int n = 0, skip = 0;
            var color = TxDraw.Aci(s.Color);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    string layer = s.SameLayer ? e.Layer : s.Layer;
                    double h = TxCore.Height(e);
                    var made = new List<ObjectId>();
                    if (s.Kind == ShadowKind.Outline)
                    {
                        var loops = Loops(tr, e, s.Precision);
                        if (loops == null) { skip++; continue; }
                        foreach (var l in loops) made.Add(TxDraw.Add(tr, Closed(l, h * Math.Max(0, s.Thickness) / 100), layer, color));
                    }
                    else
                    {
                        var c = (Entity)e.Clone();
                        double rot = TxCore.Rotation(e);
                        var u = new Vector3d(Math.Cos(rot), Math.Sin(rot), 0);
                        var v = new Vector3d(-Math.Sin(rot), Math.Cos(rot), 0);
                        c.TransformBy(Matrix3d.Displacement((u * s.OffX + v * s.OffY) * h / 100));
                        made.Add(TxDraw.Add(tr, c, layer, color));
                    }
                    TxDraw.Below(tr, made, id);
                    if (s.SourceColor >= 0) { e.UpgradeOpen(); e.Color = TxDraw.Aci(s.SourceColor); }
                    if (s.Group) TxDraw.Group(tr, made.Concat(new[] { id }), "다온CAD 문자 그림자");
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n문자 {n}개에 그림자를 넣었습니다." + (skip > 0 ? $" 트루타입이 아닌 {skip}개는 건너뛰었습니다." : ""));
        }

        // ── 공용: 문자 → 외곽 고리 (도면 좌표) ───────────────────────────

        /// <summary>문자 글자 외곽 고리들. 트루타입이 아니면 null. 여러 줄 문자는 줄 조각으로 나눠 처리.</summary>
        internal static List<List<Point3d>> Loops(Transaction tr, Entity e, int precision)
        {
            var parts = new List<DBText>();
            var owned = new List<DBObject>();
            if (e is DBText d) parts.Add(d);
            else if (e is MText m)
            {
                var objs = new DBObjectCollection();
                try { m.Explode(objs); } catch (Autodesk.AutoCAD.Runtime.Exception) { return null; }
                foreach (DBObject o in objs) { owned.Add(o); if (o is DBText t) parts.Add(t); }
            }
            else return null;
            try
            {
                var res = new List<List<Point3d>>();
                foreach (var t in parts)
                {
                    if (string.IsNullOrWhiteSpace(t.TextString)) continue;
                    var st = (TextStyleTableRecord)tr.GetObject(t.TextStyleId, OpenMode.ForRead);
                    var font = st.Font;
                    // 글꼴 이름이 없으면 글꼴 파일에서 찾는다 (SHX면 null)
                    var family = string.IsNullOrWhiteSpace(font.TypeFace) ? TxGeom.FamilyOf(st.FileName) : font.TypeFace;
                    if (string.IsNullOrWhiteSpace(family) || family.StartsWith("@")) return null;
                    var raw = TxGeom.Outlines(t.TextString, family, font.Bold, font.Italic, precision);
                    if (raw.Count == 0) return null;
                    var box = TxDraw.Box(t);
                    if (box == null) continue;
                    // 기울기는 글꼴 좌표에서 미리 기울인다
                    double sh = Math.Tan(t.Oblique);
                    if (Math.Abs(sh) > 1e-9) raw = raw.Select(l => l.Select(p => (p.x + p.y * sh, p.y)).ToList()).ToList();
                    double w = raw.SelectMany(l => l).Max(p => p.x) - raw.SelectMany(l => l).Min(p => p.x);
                    double hh = raw.SelectMany(l => l).Max(p => p.y);
                    double x0 = raw.SelectMany(l => l).Min(p => p.x);
                    if (w <= 1e-9 || hh <= 1e-9) continue;
                    // 가로는 문자 범위 폭에 맞추고, 세로는 폭 비율(폭 계수 반영)로 — 글자 모양 비율 유지
                    double sx = box.Value.Hw * 2 / w;
                    double sy = sx / (t.WidthFactor > 0 ? t.WidthFactor : 1);
                    double y0 = -hh * sy / 2;
                    foreach (var l in raw)
                        res.Add(l.Select(p => box.Value.At(-box.Value.Hw + (p.x - x0) * sx, y0 + p.y * sy)).ToList());
                }
                return res.Count > 0 ? res : null;
            }
            finally { foreach (var o in owned) o.Dispose(); }
        }

        private static Polyline Closed(List<Point3d> pts, double width)
        {
            var pl = new Polyline();
            for (int i = 0; i < pts.Count; i++) pl.AddVertexAt(i, new Point2d(pts[i].X, pts[i].Y), 0, 0, 0);
            pl.Closed = true;
            pl.Elevation = pts.Count > 0 ? pts[0].Z : 0;
            if (width > 0) pl.ConstantWidth = width;
            return pl;
        }
    }
}

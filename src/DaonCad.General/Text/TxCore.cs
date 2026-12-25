using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using DaonCad.Core;
using DaonCad.General.Xl;

namespace DaonCad.General.Tx
{
    public enum HeightFrom
    {
        [Label("선택 문자 높이와 같게")] First,
        [Label("지정 높이")] Fixed,
    }

    public enum LayerFrom
    {
        [Label("선택 문자 레이어와 같게")] First,
        [Label("현재 레이어")] Current,
        [Label("지정 레이어")] Named,
    }

    /// <summary>결과 문자 표기 공통 설정 (사칙연산·수식·평 변환 등)</summary>
    public class TxResultSettings
    {
        [Setting("문자 높이", "결과 표기", Radio = true)] public HeightFrom HeightMode { get; set; } = HeightFrom.First;
        [Setting("지정 높이", "결과 표기", Pick = PickKind.TextHeight)] public double Height { get; set; } = 2.5;
        [Setting("소수 자리 (음수 = 10·100 단위)", "결과 표기")] public int Decimals { get; set; } = 2;
        [Setting("자리 처리", "결과 표기")] public RoundMode Round { get; set; } = RoundMode.Round;
        [Setting("레이어", "결과 표기", Radio = true)] public LayerFrom LayerMode { get; set; } = LayerFrom.First;
        [Setting("지정 레이어", "결과 표기", Pick = PickKind.Layer)] public string Layer { get; set; } = "";
        [Setting("머리말", "결과 표기")] public string Prefix { get; set; } = "";
        [Setting("꼬리말", "결과 표기")] public string Suffix { get; set; } = "";
        [Setting("천 단위 쉼표", "결과 표기")] public bool Thousands { get; set; }
        [Setting("결과 표기 후 선택 문자 지우기", "기타", Column = 1)] public bool DeleteSource { get; set; }
        [Setting("결과값 클립보드로 복사", "기타", Column = 1)] public bool Clipboard { get; set; }
        [Setting("숫자 인식", "숫자 인식", Column = 1)] public NumPick Pick { get; set; } = NumPick.Last;
        [Setting("앞·뒤 몇 글자", "숫자 인식", Column = 1)] public int PickCount { get; set; } = 3;
        [Setting("지정 글자", "숫자 인식", Column = 1)] public string Marker { get; set; } = "";

        internal NumRule Rule => new NumRule { Pick = Pick, Count = PickCount, Marker = Marker ?? "" };
        internal string Number(double v) => (Prefix ?? "") + TxMath.Format(v, Decimals, Round, Thousands) + (Suffix ?? "");
    }

    /// <summary>문자 객체 공용: 내용·높이·위치 읽기/쓰기, 고르기, 새 문자, 결과 표기</summary>
    internal static class TxCore
    {
        public const string TextTypes = "TEXT,MTEXT";

        public static bool IsText(Entity e) => e is DBText || e is MText;

        public static string Get(Entity e)
        {
            switch (e)
            {
                case DBText d: return d.TextString;
                case MText m: return m.Text;
                case Dimension dim:
                    var t = dim.DimensionText;
                    string meas;
                    try { meas = dim.FormatMeasurement(dim.Measurement, ""); } catch (System.Exception) { meas = dim.Measurement.ToString("0.###"); }
                    return XlText.StripMText(string.IsNullOrEmpty(t) ? meas : t.Replace("<>", meas));
                case MLeader ml when ml.ContentType == ContentType.MTextContent && ml.MText != null: return ml.MText.Text;
                default: return null;
            }
        }

        /// <summary>내용 바꾸기 (열려 있지 않으면 쓰기로 연다). 바뀌었으면 true.</summary>
        public static bool Set(Entity e, string v)
        {
            if (Get(e) == v) return false;
            if (!e.IsWriteEnabled) e.UpgradeOpen();
            switch (e)
            {
                case AttributeReference ar: ar.TextString = v; ar.AdjustAlignment(e.Database); return true;
                case DBText d: d.TextString = v; d.AdjustAlignment(e.Database); return true;
                case MText m: m.Contents = Escape(v); return true;
                case Dimension dim: dim.DimensionText = v; return true;
                case MLeader ml:
                    var mt = ml.MText; mt.Contents = Escape(v); ml.MText = mt; return true;
            }
            return false;
        }

        /// <summary>MText 내용으로 넣을 글자: 줄바꿈 → \P, 역슬래시·중괄호는 이스케이프</summary>
        public static string Escape(string v) =>
            (v ?? "").Replace("\\", "\\\\").Replace("{", "\\{").Replace("}", "\\}").Replace("\r", "").Replace("\n", "\\P");

        public static double Height(Entity e) =>
            e is DBText d ? d.Height : e is MText m ? m.TextHeight : e is Dimension dim ? dim.Dimtxt * (dim.Dimscale > 0 ? dim.Dimscale : 1) : 2.5;

        public static double Rotation(Entity e) => e is DBText d ? d.Rotation : e is MText m ? m.Rotation : 0;

        /// <summary>정렬점 (단일행 문자는 왼쪽 아래 기준이면 삽입점)</summary>
        public static Point3d Anchor(Entity e)
        {
            if (e is DBText d) return d.HorizontalMode == TextHorizontalMode.TextLeft && d.VerticalMode == TextVerticalMode.TextBase ? d.Position : d.AlignmentPoint;
            if (e is MText m) return m.Location;
            return Center(e);
        }

        public static Point3d Center(Entity e)
        {
            try { var x = e.GeometricExtents; return new Point3d((x.MinPoint.X + x.MaxPoint.X) / 2, (x.MinPoint.Y + x.MaxPoint.Y) / 2, 0); }
            catch (System.Exception) { return e is DBText d ? d.Position : e is MText m ? m.Location : Point3d.Origin; }
        }

        /// <summary>문자 실제 폭 (문자 방향 기준)</summary>
        public static double Width(Entity e)
        {
            if (e is MText m) return m.ActualWidth;
            if (e is DBText d)
            {
                try
                {
                    // 회전을 풀어 범위를 잰다
                    var c = (DBText)d.Clone();
                    c.Rotation = 0;
                    var x = c.GeometricExtents;
                    c.Dispose();
                    return x.MaxPoint.X - x.MinPoint.X;
                }
                catch (System.Exception) { return d.Height * d.WidthFactor * XlIo.Width(d.TextString) * 0.75; }
            }
            return 0;
        }

        /// <summary>문자 고르기 (키워드 S = 설정). 치수 허용이면 DIMENSION도.</summary>
        public static string Select(string prompt, bool dims, out ObjectId[] ids, params (string key, string text)[] extra)
        {
            var kws = extra.Concat(new[] { ("S", "설정 변경(S)") }).ToArray();
            var f = new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, dims ? TextTypes + ",DIMENSION,MULTILEADER" : TextTypes) });
            return Layer.LayerChangeCommands.SelectWithKeywords(prompt, kws, f, out ids);
        }

        /// <summary>문자 하나 고르기 (블록 안 속성·문자는 nested)</summary>
        public static ObjectId PickOne(string prompt, bool allowNone = false)
        {
            while (true)
            {
                var o = new PromptEntityOptions("\n" + prompt + ": ") { AllowNone = allowNone };
                var r = Acad.Ed.GetEntity(o);
                if (r.Status != PromptStatus.OK) return ObjectId.Null;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    if (Get((Entity)tr.GetObject(r.ObjectId, OpenMode.ForRead)) != null) return r.ObjectId;
                Acad.Write("\n문자가 아닙니다.");
            }
        }

        /// <summary>새 단일행 문자 (정렬점 기준). space가 null이면 현재 공간.</summary>
        public static DBText NewText(Transaction tr, string s, Point3d at, double h, double rotation, string layer, ObjectId style,
            TextHorizontalMode hm = TextHorizontalMode.TextLeft, TextVerticalMode vm = TextVerticalMode.TextBase, double width = 1)
        {
            var db = Acad.Db;
            var t = new DBText { TextString = s, Height = h > 0 ? h : 2.5, Rotation = rotation, HorizontalMode = hm, VerticalMode = vm, WidthFactor = width > 0 ? width : 1 };
            t.SetDatabaseDefaults(db);
            if (!style.IsNull) t.TextStyleId = style;
            if (!string.IsNullOrWhiteSpace(layer)) { Layer.LayerDb.Ensure(tr, db, layer.Trim(), 7); t.Layer = layer.Trim(); }
            t.Position = at;
            if (hm != TextHorizontalMode.TextLeft || vm != TextVerticalMode.TextBase) t.AlignmentPoint = at;
            var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
            space.AppendEntity(t);
            global::DaonCad.Core.AnnotationFont.Register(tr, t, true);
            t.AdjustAlignment(db);
            return t;
        }

        /// <summary>같은 특성의 새 문자 (원본 높이·각도·스타일·레이어·정렬)</summary>
        public static DBText CopyLike(Transaction tr, Entity src, string s, Point3d at)
        {
            if (src is DBText d)
            {
                var c = (DBText)d.Clone();
                c.TextString = s;
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                space.AppendEntity(c);
                global::DaonCad.Core.AnnotationFont.Register(tr, c, true);
                c.TransformBy(Matrix3d.Displacement(at - Anchor(d)));
                c.AdjustAlignment(Acad.Db);
                return c;
            }
            var t = NewText(tr, s, at, Height(src), Rotation(src), src.Layer, src is MText m ? m.TextStyleId : ObjectId.Null);
            return t;
        }

        // ── 결과 표기 (점 지정 또는 기존 문자 고치기) ──────────────────────────

        /// <summary>새로 쓰기(true)/기존 문자 고치기(false) 상태 — 명령마다 기억</summary>
        private static readonly Dictionary<string, bool> NewMode = new Dictionary<string, bool>();

        /// <summary>
        /// 결과 글자를 도면에: [문자 선택(T)]로 바꾸면 기존 문자 고치기, [삽입점 지정(S)]로 되돌림. 취소하면 false.
        /// src = 첫 선택 문자 (높이·레이어·각도 기준).
        /// </summary>
        public static bool Output(string code, string result, Entity src, TxResultSettings s, ObjectId[] sources = null)
        {
            if (!NewMode.TryGetValue(code, out var newText)) newText = true;
            Acad.Write($"\n결과: {result}");
            if (s.Clipboard) ToClipboard(result);
            while (true)
            {
                if (newText)
                {
                    var o = new PromptPointOptions("\n문자를 삽입할 점 지정 또는 [문자 선택(T)]: ") { AppendKeywordsToMessage = false };
                    o.Keywords.Add("T");
                    var r = Acad.Ed.GetPoint(o);
                    if (r.Status == PromptStatus.Keyword) { newText = false; NewMode[code] = false; continue; }
                    if (r.Status != PromptStatus.OK) return false;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        double h = s.HeightMode == HeightFrom.Fixed || src == null ? s.Height : Height(src);
                        string layer = s.LayerMode == LayerFrom.Named ? s.Layer : s.LayerMode == LayerFrom.First && src != null ? src.Layer : null;
                        NewText(tr, result, r.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem), h, src != null ? Rotation(src) : 0, layer,
                            src is DBText dt ? dt.TextStyleId : src is MText mt ? mt.TextStyleId : ObjectId.Null);
                        Erase(tr, s, sources);
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
                    return true;
                }
                var k = new PromptEntityOptions("\n수정할 문자 선택 또는 [삽입점 지정(S)]: ") { AppendKeywordsToMessage = false };
                k.Keywords.Add("S");
                var e = Acad.Ed.GetEntity(k);
                if (e.Status == PromptStatus.Keyword) { newText = true; NewMode[code] = true; continue; }
                if (e.Status != PromptStatus.OK) return false;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var ent = (Entity)tr.GetObject(e.ObjectId, OpenMode.ForWrite);
                    if (Get(ent) == null) { Acad.Write("\n문자가 아닙니다."); continue; }
                    Set(ent, result);
                    Erase(tr, s, sources?.Where(i => i != e.ObjectId).ToArray());
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                return true;
            }
        }

        private static void Erase(Transaction tr, TxResultSettings s, ObjectId[] ids)
        {
            if (!s.DeleteSource || ids == null) return;
            foreach (var id in ids) if (!id.IsErased) tr.GetObject(id, OpenMode.ForWrite).Erase();
        }

        public static void ToClipboard(string s)
        {
            if (Acad.IsConsole) return;
            try { Clip(s); } catch (System.Exception) { Acad.Write("\n클립보드에 복사하지 못했습니다."); }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void Clip(string s) => System.Windows.Forms.Clipboard.SetText(s ?? "");

        public static string FromClipboard()
        {
            if (Acad.IsConsole) return null;
            try { return ClipGet(); } catch (System.Exception) { return null; }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static string ClipGet() => System.Windows.Forms.Clipboard.ContainsText() ? System.Windows.Forms.Clipboard.GetText() : null;

        /// <summary>문자 id들을 위치 순서로 (정렬 방식, 줄 오차 = 평균 높이 × 0.5)</summary>
        public static List<ObjectId> Ordered(Transaction tr, IEnumerable<ObjectId> ids, XlTextOrder order)
        {
            var list = ids.Select(id => (id, e: (Entity)tr.GetObject(id, OpenMode.ForRead))).Where(x => Get(x.e) != null).ToList();
            if (list.Count == 0) return new List<ObjectId>();
            var toUcs = Acad.Ed.CurrentUserCoordinateSystem.Inverse();
            var pts = list.Select(x => { var p = Center(x.e).TransformBy(toUcs); return (p.X, p.Y, Get(x.e)); }).ToList();
            double tol = list.Average(x => Height(x.e)) * 0.5;
            return XlText.Sort(pts, order, tol).Select(i => list[i].id).ToList();
        }
    }
}

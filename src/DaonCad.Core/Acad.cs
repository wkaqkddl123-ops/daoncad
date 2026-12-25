using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace DaonCad.Core
{
    /// <summary>모든 명령이 같이 쓰는 AutoCAD 도우미: 문서/편집기, 레이어, 객체 추가, 문자.</summary>
    public static class Acad
    {
        /// <summary>accoreconsole(화면 없는 엔진)에서 실행 중인지</summary>
        public static bool IsConsole { get; } =
            System.Diagnostics.Process.GetCurrentProcess().ProcessName.IndexOf("accoreconsole", StringComparison.OrdinalIgnoreCase) >= 0;

        public static Document Doc => AcApp.DocumentManager.MdiActiveDocument;
        public static Editor Ed => Doc.Editor;
        public static Database Db => Doc.Database;

        public static void Write(string msg) => Ed.WriteMessage(msg);

        /// <summary>레이어가 없으면 만든다 (colorIndex: ACI 색상 번호)</summary>
        public static ObjectId EnsureLayer(Transaction tr, string name, short colorIndex)
        {
            var lt = (LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(name)) return lt[name];
            lt.UpgradeOpen();
            if (colorIndex < 1 || colorIndex > 255) colorIndex = 7;   // 레이어 색은 1~255 (256=ByLayer·0=ByBlock은 레이어에 못 씀)
            var ltr = new LayerTableRecord { Name = name, Color = Color.FromColorIndex(ColorMethod.ByAci, colorIndex) };
            var id = lt.Add(ltr);
            global::DaonCad.Core.AnnotationFont.Register(tr, ltr, true);
            return id;
        }

        /// <summary>현재 공간(모형/배치)에 객체를 넣는다</summary>
        public static ObjectId Add(Transaction tr, Entity ent, string layer = null)
        {
            if (layer != null) ent.Layer = layer;
            var space = (BlockTableRecord)tr.GetObject(Db.CurrentSpaceId, OpenMode.ForWrite);
            var id = space.AppendEntity(ent);
            global::DaonCad.Core.AnnotationFont.Register(tr, ent, true);
            return id;
        }

        public static ObjectId AddLine(Transaction tr, Point3d a, Point3d b, string layer) =>
            Add(tr, new Line(a, b), layer);

        /// <summary>
        /// 다음에 만드는 문자에 쓸 문자 스타일 (명령 시작 때 설정의 "문자 글꼴"로 정한다). 비우면 현재 문자 스타일.
        /// </summary>
        public static void UseTextStyle(Transaction tr, string name)
        {
            _textStyle = ObjectId.Null;
            if (string.IsNullOrWhiteSpace(name)) return;
            var ts = (TextStyleTable)tr.GetObject(Db.TextStyleTableId, OpenMode.ForRead);
            if (ts.Has(name)) _textStyle = ts[name];
            else Write($"\n문자 스타일 '{name}'이(가) 없어 현재 문자 스타일을 씁니다.");
        }
        private static ObjectId _textStyle = ObjectId.Null;

        /// <summary>단일행 문자. rotation은 라디안.</summary>
        public static ObjectId AddText(Transaction tr, Point3d pos, double height, string text, string layer,
            double rotation = 0, TextHorizontalMode h = TextHorizontalMode.TextLeft, TextVerticalMode v = TextVerticalMode.TextBase)
        {
            var t = new DBText
            {
                TextString = text,
                Height = height,
                Rotation = rotation,
                TextStyleId = _textStyle.IsNull || _textStyle.IsErased || _textStyle.Database != Db ? Db.Textstyle : _textStyle,
                Position = pos,
            };
            if (h != TextHorizontalMode.TextLeft || v != TextVerticalMode.TextBase)
            {
                t.HorizontalMode = h;
                t.VerticalMode = v;
                t.AlignmentPoint = pos;
            }
            var id = Add(tr, t, layer);
            t.AdjustAlignment(Db);
            return id;
        }

        public static ObjectId AddPolyline(Transaction tr, System.Collections.Generic.IList<Point2d> pts, string layer, double width = 0)
        {
            var pl = new Polyline();
            for (int i = 0; i < pts.Count; i++) pl.AddVertexAt(i, pts[i], 0, width, width);
            return Add(tr, pl, layer);
        }

        /// <summary>현재 뷰를 범위에 맞춘다 (여백 5%)</summary>
        public static void ZoomTo(Extents3d ext)
        {
            using (var view = Ed.GetCurrentView())
            {
                // WCS → 뷰 좌표
                var dcsToWcs = Matrix3d.Rotation(-view.ViewTwist, view.ViewDirection, view.Target)
                    * Matrix3d.Displacement(view.Target - Point3d.Origin)
                    * Matrix3d.PlaneToWorld(view.ViewDirection);
                var e = ext;
                e.TransformBy(dcsToWcs.Inverse());

                double w = Math.Max(e.MaxPoint.X - e.MinPoint.X, 1e-3) * 1.05;
                double h = Math.Max(e.MaxPoint.Y - e.MinPoint.Y, 1e-3) * 1.05;
                double ratio = view.Width / view.Height;
                if (w / h > ratio) h = w / ratio; else w = h * ratio;
                view.CenterPoint = new Point2d((e.MinPoint.X + e.MaxPoint.X) / 2, (e.MinPoint.Y + e.MaxPoint.Y) / 2);
                view.Width = w;
                view.Height = h;
                Ed.SetCurrentView(view);
            }
        }

        /// <summary>점 모양이 안 보이게(PDMODE 0) 되어 있으면 X 모양으로 보이게 한다</summary>
        public static void EnsureVisiblePoints()
        {
            if (Convert.ToInt32(AcApp.GetSystemVariable("PDMODE")) == 0)
            {
                AcApp.SetSystemVariable("PDMODE", 3);
                AcApp.SetSystemVariable("PDSIZE", -0.6);
            }
        }

        /// <summary>파일 고르기. 콘솔에서는 경로를 입력받는다.</summary>
        public static string PickFile(string title, string filter)
        {
            if (IsConsole) return GetString(title + " (파일 경로): ", allowSpaces: true)?.Trim('"');
            return PickFileDialog(title, filter);
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static string PickFileDialog(string title, string filter)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Title = "다온CAD — " + title, Filter = filter, CheckFileExists = true };
            return dlg.ShowDialog() == true ? dlg.FileName : null;
        }

        // ── 입력 ──────────────────────────────────────────────

        public static Point3d? GetPoint(string msg, Point3d? basePt = null)
        {
            var o = new PromptPointOptions("\n" + msg) { AllowNone = true };
            if (basePt.HasValue) { o.BasePoint = basePt.Value; o.UseBasePoint = true; }
            var r = Ed.GetPoint(o);
            return r.Status == PromptStatus.OK ? r.Value.TransformBy(Ed.CurrentUserCoordinateSystem) : (Point3d?)null;
        }

        /// <summary>점 지정 또는 문자 입력 (예: 측점 "0+120"). 둘 다 없으면(엔터/취소) (null, null).</summary>
        public static (Point3d? point, string text) GetPointOrText(string msg)
        {
            var o = new PromptPointOptions("\n" + msg) { AllowNone = true, AllowArbitraryInput = true };
            var r = Ed.GetPoint(o);
            if (r.Status == PromptStatus.OK) return (r.Value.TransformBy(Ed.CurrentUserCoordinateSystem), null);
            if (r.Status == PromptStatus.Keyword && !string.IsNullOrWhiteSpace(r.StringResult)) return (null, r.StringResult);
            return (null, null);
        }

        public static double? GetDouble(string msg, double? def = null, bool allowNegative = true)
        {
            var o = new PromptDoubleOptions("\n" + msg) { AllowNone = def.HasValue, AllowNegative = allowNegative };
            if (def.HasValue) { o.DefaultValue = def.Value; o.UseDefaultValue = true; }
            var r = Ed.GetDouble(o);
            if (r.Status == PromptStatus.OK) return r.Value;
            if (r.Status == PromptStatus.None && def.HasValue) return def.Value;
            return null;
        }

        public static string GetString(string msg, bool allowSpaces = false)
        {
            var r = Ed.GetString(new PromptStringOptions("\n" + msg) { AllowSpaces = allowSpaces });
            return r.Status == PromptStatus.OK ? r.StringResult : null;
        }

        /// <summary>[예(Y)/아니오(N)] 질문. 취소하면 null.</summary>
        public static bool? AskYesNo(string msg, bool def)
        {
            var o = new PromptKeywordOptions($"\n{msg} [예(Y)/아니오(N)] <{(def ? "Y" : "N")}>: ") { AllowNone = true };
            o.Keywords.Add("Y", "Y", "예(Y)");
            o.Keywords.Add("N", "N", "아니오(N)");
            o.AppendKeywordsToMessage = false;
            var r = Ed.GetKeywords(o);
            if (r.Status == PromptStatus.None) return def;
            if (r.Status != PromptStatus.OK) return null;
            return r.StringResult == "Y";
        }

        /// <summary>키워드 하나 고르기 (msg에 [..] 표시 포함). 엔터 = def, 취소 = null.</summary>
        public static string AskKeyword(string msg, IEnumerable<string> keywords, string def)
        {
            var o = new PromptKeywordOptions("\n" + msg) { AllowNone = true, AppendKeywordsToMessage = false };
            foreach (var k in keywords) o.Keywords.Add(k);
            var r = Ed.GetKeywords(o);
            if (r.Status == PromptStatus.None) return def;
            return r.Status == PromptStatus.OK ? r.StringResult : null;
        }

        /// <summary>곡선(폴리선, 선, 호 …) 하나를 고른다</summary>
        public static ObjectId PickCurve(string msg, bool allowNone = false)
        {
            var o = new PromptEntityOptions("\n" + msg) { AllowNone = allowNone };
            o.SetRejectMessage("\n선이나 폴리선을 선택하세요.");
            o.AddAllowedClass(typeof(Curve), false);
            var r = Ed.GetEntity(o);
            return r.Status == PromptStatus.OK ? r.ObjectId : ObjectId.Null;
        }

        /// <summary>
        /// "지정한 점의 EL 값 문자 선택 또는 [EL 값 입력(E)]" — 문자를 고르면 그 안의 숫자를, E면 직접 입력값을 돌려준다.
        /// </summary>
        public static double? GetNumberFromTextOrInput(string msg)
        {
            while (true)
            {
                var o = new PromptEntityOptions($"\n{msg} 또는 [값 입력(E)]: ") { AllowNone = false };
                o.Keywords.Add("E", "E", "값 입력(E)");
                o.AppendKeywordsToMessage = false;
                var r = Ed.GetEntity(o);
                if (r.Status == PromptStatus.Keyword) return GetDouble("값 입력: ");
                if (r.Status != PromptStatus.OK) return null;

                string s = null;
                using (var tr = Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var obj = tr.GetObject(r.ObjectId, OpenMode.ForRead);
                    if (obj is DBText t) s = t.TextString;
                    else if (obj is MText m) s = m.Text;
                    else if (obj is AttributeReference a) s = a.TextString;
                    else if (obj is Dimension d) s = string.IsNullOrEmpty(d.DimensionText) || d.DimensionText == "<>" ? d.Measurement.ToString(CultureInfo.InvariantCulture) : d.DimensionText;
                }
                var n = ParseNumber(s);
                if (n.HasValue) return n;
                Write("\n선택한 객체에서 숫자를 찾지 못했습니다.");
            }
        }

        private static readonly Regex NumberRx = new Regex(@"[-+]?\d+(?:[.,]\d+)?", RegexOptions.Compiled);

        /// <summary>문자열에서 첫 숫자 ("EL.123.45" → 123.45)</summary>
        public static double? ParseNumber(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            var m = NumberRx.Match(s.Replace(",", ""));
            if (!m.Success) return null;
            return double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : (double?)null;
        }

        public static string Fmt(double v, int decimals) =>
            v.ToString("F" + Math.Max(0, decimals), CultureInfo.InvariantCulture);
    }
}

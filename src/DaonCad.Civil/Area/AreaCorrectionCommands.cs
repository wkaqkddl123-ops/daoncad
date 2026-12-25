using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Area.AreaCorrectionCommands))]

namespace DaonCad.Civil.Area
{
    /// <summary>지적면적 보정 순수 계산 (외부 의존 없음 → 단위테스트).</summary>
    public static class AreaCorrectionMath
    {
        public static double PolygonArea(IList<(double x, double y)> p)
        {
            double s = 0;
            for (int i = 0; i < p.Count; i++) { int j = (i + 1) % p.Count; s += p[i].x * p[j].y - p[j].x * p[i].y; }
            return s / 2.0;
        }

        public static (double x, double y) Centroid(IList<(double x, double y)> p)
        {
            double a = PolygonArea(p);
            if (Math.Abs(a) < 1e-12) return (p.Count > 0 ? p[0].x : 0, p.Count > 0 ? p[0].y : 0);
            double cx = 0, cy = 0;
            for (int i = 0; i < p.Count; i++)
            {
                int j = (i + 1) % p.Count;
                double cr = p[i].x * p[j].y - p[j].x * p[i].y;
                cx += (p[i].x + p[j].x) * cr; cy += (p[i].y + p[j].y) * cr;
            }
            return (cx / (6 * a), cy / (6 * a));
        }

        /// <summary>면적 보정계수 C = 지적면적 / CAD면적 (C값을 곱해 면적을 보정).</summary>
        public static double Correction(double cadArea, double officialArea) => cadArea <= 0 || officialArea <= 0 ? 0 : officialArea / cadArea;

        /// <summary>도형을 축척 보정할 선형계수 = √C (면적을 C배로).</summary>
        public static double LinearScale(double correction) => correction > 0 ? Math.Sqrt(correction) : 0;

        public static double Pyeong(double m2) => m2 * 0.3025;

        /// <summary>"1,234.5", "1234.5㎡", "1234.5 m2" → 1234.5. 숫자 외 문자(지번 등)가 섞이면 null.</summary>
        public static double? ParseArea(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            var t = s.Trim().Replace(",", "").Replace("㎡", "").Replace("m2", "").Replace("M2", "").Replace("m²", "").Trim();
            return double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) && v > 0 ? v : (double?)null;
        }
    }

    public enum AreacBase
    {
        [Label("도형 중심")] Centroid,
        [Label("첫 꼭짓점 (한 점 고정)")] FirstVertex,
        [Label("점 지정")] Pick,
    }

    public sealed class AreaCorrectionSettings
    {
        [Setting("면적 보정까지 (끄면 C값 보고만)", "보정")]
        public bool Modify { get; set; } = true;

        [Setting("원본은 남기고 복사본을 보정", "보정", EnableIf = "Modify")]
        public bool KeepOriginal { get; set; }

        [Setting("축척 기준점", "보정", Radio = true, EnableIf = "Modify")]
        public AreacBase Base { get; set; } = AreacBase.Centroid;

        [Setting("도면 1단위 = m", "보정", Tip = "mm 도면이면 0.001")]
        public double UnitToM { get; set; } = 1;

        [Setting("지적면적을 도형 안 문자에서 읽기", "지적면적", Column = 1, Tip = "도형 안 숫자 문자(예: 1,234.5 / 1234.5㎡)를 지적면적으로. 없으면 입력")]
        public bool FromText { get; set; }

        [Setting("면적 문자 레이어 (비우면 전체)", "지적면적", Column = 1, Pick = PickKind.Layer, EnableIf = "FromText")]
        public string TextLayers { get; set; } = "";

        [Setting("보정 결과 문자 쓰기", "결과", Column = 1)]
        public bool WriteText { get; set; }

        [Setting("문자 높이", "결과", Column = 1, Pick = PickKind.TextHeight, EnableIf = "WriteText")]
        public double TextHeight { get; set; } = 2;

        [Setting("레이어", "결과", Column = 1, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-지적보정";

        [Setting("결과 표 엑셀로", "결과", Column = 1)]
        public bool ToExcel { get; set; }
    }

    /// <summary>
    /// DS009: CAD도면의 측정 면적을 지적(공부) 면적으로 보정한다.
    /// 면적 보정계수 C(지적면적/CAD면적)를 산출·보고하고, 선택한 도형을 √C 로 기준점에서 축척 보정하여 면적을 맞춘다 (호 포함).
    /// </summary>
    public sealed class AreaCorrectionCommands
    {
        [CommandMethod("DAONCAD", "DS009", CommandFlags.Modal)]
        public void Run()
        {
            const string code = "DS009";
            var s = SettingsStore.Load<AreaCorrectionSettings>(code);
            if (SettingsDialog.Show(code, "지적면적 보정",
                "닫힌 폴리선의 CAD 면적을 지적(공부) 면적과 비교해 보정계수 C를 구하고, √C 축척으로 도형 면적을 지적면적에 맞춥니다.", s,
                new[] { new DialogAction("go", "실행") }) == null) return;
            SettingsStore.Save(code, s);
            double u2 = (s.UnitToM > 0 ? s.UnitToM : 1); u2 *= u2;

            var sel = Acad.Ed.GetSelection(
                new PromptSelectionOptions { MessageForAdding = "\n지적면적으로 보정할 닫힌 폴리선(면적선) 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LWPOLYLINE") }));
            if (sel.Status != PromptStatus.OK) return;
            var ids = sel.Value.GetObjectIds();
            if (ids.Length == 0) return;

            Point3d? fixedBase = null;
            if (s.Modify && s.Base == AreacBase.Pick)
            {
                fixedBase = Acad.GetPoint("축척 기준점 지정: ");
                if (fixedBase == null) return;
            }

            var rows = new List<object[]>();
            int done = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var texts = s.FromText ? AreaTexts(tr, s.TextLayers) : null;
                if (s.WriteText || s.KeepOriginal) Acad.EnsureLayer(tr, s.Layer, 3);
                foreach (var id in ids)
                {
                    var pl = tr.GetObject(id, OpenMode.ForRead) as Polyline;
                    if (pl == null || !pl.Closed || pl.NumberOfVertices < 3) continue;

                    var pts = PolylinePts(pl);
                    double cad = Math.Abs(pl.Area) * u2;
                    if (cad < 1e-6) continue;
                    var (cx, cy) = AreaCorrectionMath.Centroid(pts);

                    double? official = null;
                    if (texts != null)
                    {
                        var hit = texts.Where(x => PointIn(pts, x.x, x.y)).Select(x => x.v).ToList();
                        if (hit.Count == 1) official = hit[0];
                        else if (hit.Count > 1) Acad.Write($"\n  [H:{pl.Handle}] 안에 숫자 문자 {hit.Count}개 — 직접 입력하세요.");
                    }
                    if (official == null)
                        official = Acad.GetDouble($"\n[H:{pl.Handle}] CAD면적 {cad:N2}㎡({AreaCorrectionMath.Pyeong(cad):N1}평) — 지적면적(㎡) 입력 <변경 없음>: ", cad, false);
                    if (official == null) break;   // ESC = 중단 (앞의 보정은 유지)

                    double C = AreaCorrectionMath.Correction(cad, official.Value);
                    double sf = AreaCorrectionMath.LinearScale(C);
                    rows.Add(new object[] { pl.Handle.ToString(), Math.Round(cad, 2), Math.Round(official.Value, 2), Math.Round(official.Value - cad, 2), Math.Round(C, 6), Math.Round(sf, 6) });
                    if (Math.Abs(C - 1.0) < 1e-9 || !(C > 0)) { Acad.Write($"\n  [H:{pl.Handle}] 보정 없음 (지적면적 = CAD면적)"); continue; }

                    string msg = $"CAD {cad:N2}㎡ → 지적 {official.Value:N2}㎡ | C={C:F5} (√C={sf:F5})";
                    if (s.Modify)
                    {
                        var target = pl;
                        if (s.KeepOriginal)
                        {
                            target = (Polyline)pl.Clone();
                            Acad.Add(tr, target, s.Layer);
                        }
                        else target.UpgradeOpen();
                        var bp = fixedBase ?? (s.Base == AreacBase.FirstVertex ? pl.GetPoint3dAt(0) : new Point3d(cx, cy, pl.Elevation));
                        target.TransformBy(Matrix3d.Scaling(sf, bp));
                        msg += $" | 보정 후 {Math.Abs(target.Area) * u2:N2}㎡" + (s.KeepOriginal ? " (복사본)" : "");
                        done++;
                    }
                    Acad.Write($"\n  [H:{pl.Handle}] {msg}");
                    if (s.WriteText)
                        Acad.AddText(tr, new Point3d(cx, cy, 0), s.TextHeight, $"지적 {official.Value:N2}㎡ (C={C:F4})", s.Layer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            if (rows.Count == 0) { Acad.Write("\n보정할 도형이 없습니다."); return; }
            Acad.Write(s.Modify ? $"\n[지적면적 보정 완료] {done}개 도형을 √C 축척으로 보정했습니다." : $"\n[보정계수 보고] {rows.Count}개 (도형은 그대로).");
            if (s.ToExcel)
                DaonCad.Civil.Section.Tables.ToExcel(new[] { "핸들", "CAD면적(㎡)", "지적면적(㎡)", "차이(㎡)", "보정계수 C", "√C" }, rows);
        }

        /// <summary>숫자로 읽히는 문자 (쉼표·㎡·m2·평 단위 제거)</summary>
        private static List<(double x, double y, double v)> AreaTexts(Transaction tr, string layers)
        {
            var tv = new List<TypedValue> { new TypedValue((int)DxfCode.Start, "TEXT,MTEXT") };
            if (!string.IsNullOrWhiteSpace(layers)) tv.Add(new TypedValue((int)DxfCode.LayerName, string.Join(",", layers.Split(',').Select(x => x.Trim()))));
            var r = Acad.Ed.SelectAll(new SelectionFilter(tv.ToArray()));
            var list = new List<(double, double, double)>();
            if (r.Status != PromptStatus.OK) return list;
            foreach (var id in r.Value.GetObjectIds())
            {
                var e = tr.GetObject(id, OpenMode.ForRead);
                string str; Point3d p;
                if (e is DBText t) { str = t.TextString; p = t.Position; }
                else if (e is MText m) { str = m.Text; p = m.Location; }
                else continue;
                var v = AreaCorrectionMath.ParseArea(str);
                if (v != null) list.Add((p.X, p.Y, v.Value));
            }
            return list;
        }

        private static bool PointIn(IList<(double x, double y)> poly, double x, double y)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if ((poly[i].y > y) != (poly[j].y > y) && x < (poly[j].x - poly[i].x) * (y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x) inside = !inside;
            return inside;
        }

        private static List<(double x, double y)> PolylinePts(Polyline pl)
        {
            var p = new List<(double x, double y)>();
            for (int i = 0; i < pl.NumberOfVertices; i++) { var v = pl.GetPoint2dAt(i); p.Add((v.X, v.Y)); }
            return p;
        }
    }
}

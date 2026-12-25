using System;
using System.Collections.Generic;
using System.Globalization;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.GeoAlignCommands))]

namespace DaonCad.Civil.Survey
{
    public enum GeoAlignScope
    {
        [Label("현재 공간 전체")] All,
        [Label("선택한 객체만")] Selection,
    }

    public enum GeoAlignMode
    {
        [Label("이동 · 회전 · 축척")] Similarity,
        [Label("이동 · 회전만 (축척 1)")] Rigid,
    }

    public enum GeoInputOrder
    {
        [Label("토목 좌표 (X = 북, Y = 동)")] Civil,
        [Label("수학 좌표 (X = 동, Y = 북, 캐드와 같음)")] Math,
    }

    public sealed class GeoAlignSettings
    {
        [Setting("옮길 대상", "대상", Radio = true)]
        public GeoAlignScope Scope { get; set; } = GeoAlignScope.All;

        [Setting("변환", "변환", Radio = true, Tip = "도면이 이미 m 단위면 '이동·회전만' — 두 점 거리 차이는 오차로만 보고")]
        public GeoAlignMode Mode { get; set; } = GeoAlignMode.Similarity;

        [Setting("입력 좌표 순서", "실제 좌표", Radio = true)]
        public GeoInputOrder Order { get; set; } = GeoInputOrder.Civil;

        [Setting("축척 차이 경고 기준 (%)", "변환", Tip = "구한 축척이 1에서 이만큼 넘게 벗어나면 확인을 묻는다")]
        public double WarnScalePct { get; set; } = 1.0;
    }

    /// <summary>
    /// 두 점 기반 지리참조 (GEO2PT).
    /// 도면의 기준점 2개를 실제 좌표(국내 TM 등) 2곳에 맞춰 도면(또는 선택 객체)을
    /// 이동·회전(·축척) 보정한다. 실제 좌표는 직접 입력하거나 도면에서 지정할 수 있다.
    /// </summary>
    public sealed class GeoAlignCommands
    {
        [CommandMethod("DAONCAD", "GEO2PT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Align()
        {
            const string code = "GEO2PT";
            var s = SettingsStore.Load<GeoAlignSettings>(code);
            if (!Acad.IsConsole && SettingsDialog.Show(code, "두 점 지리참조 정렬",
                    "도면의 기준점 두 곳을 실제 좌표 두 곳에 맞춰 이동·회전(·축척)합니다. 실제 좌표는 입력하거나 도면에서 지정합니다.",
                    s, new[] { new DialogAction("go", "기준점 지정") }) == null) return;

            ObjectId[] ids = null;
            if (s.Scope == GeoAlignScope.Selection)
            {
                var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n옮길 객체 선택: " });
                if (sel.Status != PromptStatus.OK) return;
                ids = sel.Value.GetObjectIds();
            }

            var ucs = Acad.Ed.CurrentUserCoordinateSystem;
            var a = Acad.GetPoint("기준점 1 (도면에서 옮길 점): "); if (a == null) return;
            var b = Acad.GetPoint("기준점 2 (도면에서 옮길 점): "); if (b == null) return;
            var A = a.Value.TransformBy(ucs); var B = b.Value.TransformBy(ucs);   // GetPoint 는 UCS 좌표
            if (!Target("1", s, out var T1)) return;
            if (!Target("2", s, out var T2)) return;

            var v1 = B - A; var v2 = T2 - T1;
            v1 = new Vector3d(v1.X, v1.Y, 0); v2 = new Vector3d(v2.X, v2.Y, 0);
            if (v1.Length < 1e-9 || v2.Length < 1e-9) { Acad.Write("\n두 점이 같아 변환할 수 없습니다."); return; }

            double scale = v2.Length / v1.Length;
            double theta = Math.Atan2(v2.Y, v2.X) - Math.Atan2(v1.Y, v1.X);
            double useScale = s.Mode == GeoAlignMode.Rigid ? 1.0 : scale;
            double pct = Math.Abs(scale - 1) * 100;
            if (s.Mode == GeoAlignMode.Similarity && pct > Math.Max(0, s.WarnScalePct)
                && Acad.AskYesNo($"구한 축척이 ×{scale:F6} (1과 {pct:F2}% 차이)입니다. 단위(mm↔m)나 기준점이 맞는지 확인하세요. 그대로 적용할까요?", false) != true) return;

            // 기준점 1 → 원점 → 회전 → 축척 → 실제 좌표 1 (두 점의 가운데를 맞추면 이동·회전만일 때 오차가 양쪽으로 나뉨)
            var from = s.Mode == GeoAlignMode.Rigid ? new Point3d((A.X + B.X) / 2, (A.Y + B.Y) / 2, 0) : new Point3d(A.X, A.Y, 0);
            var to = s.Mode == GeoAlignMode.Rigid ? new Point3d((T1.X + T2.X) / 2, (T1.Y + T2.Y) / 2, 0) : new Point3d(T1.X, T1.Y, 0);
            var m = Matrix3d.Displacement(to - Point3d.Origin)
                * Matrix3d.Scaling(useScale, Point3d.Origin)
                * Matrix3d.Rotation(theta, Vector3d.ZAxis, Point3d.Origin)
                * Matrix3d.Displacement(Point3d.Origin - from);

            int count = 0, failed = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                IEnumerable<ObjectId> list = ids;
                if (list == null)
                {
                    var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                    var all = new List<ObjectId>();
                    foreach (ObjectId id in space) all.Add(id);
                    list = all;
                }
                foreach (var id in list)
                {
                    var e = tr.GetObject(id, OpenMode.ForWrite, false, true) as Entity;   // 잠긴 레이어도
                    if (e == null) continue;
                    if (e is AttributeReference) continue;   // 블록과 함께 움직임
                    try { e.TransformBy(m); count++; }
                    catch (System.Exception) { failed++; }
                }
                tr.Commit();
            }

            var A2 = A.TransformBy(m); var B2 = B.TransformBy(m);
            double e1 = Dist2d(A2, T1), e2 = Dist2d(B2, T2);
            Acad.Write($"\n{(ids == null ? "현재 공간" : "선택")} 객체 {count}개를 정렬했습니다 — 회전 {theta * 180 / Math.PI:F4}°, 축척 ×{useScale.ToString("F6", CultureInfo.InvariantCulture)}" +
                (s.Mode == GeoAlignMode.Rigid ? $" (두 점 거리 비 ×{scale:F6})" : ""));
            Acad.Write($"\n  기준점 오차: 1번 {e1:F4} · 2번 {e2:F4}" + (failed > 0 ? $"\n  변환하지 못한 객체 {failed}개 (예: 비균등 축척이 안 되는 객체)" : ""));
            if (count > 0) Acad.Ed.Regen();
        }

        private static double Dist2d(Point3d p, Point3d q) => Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y));

        /// <summary>실제 좌표: 숫자 두 개 입력(설정 순서) 또는 P = 도면에서 지정(이미 실제 좌표에 있는 점·문자 위치 등).</summary>
        private static bool Target(string n, GeoAlignSettings s, out Point3d pt)
        {
            pt = Point3d.Origin;
            string order = s.Order == GeoInputOrder.Civil ? "X(북),Y(동)" : "X(동),Y(북)";
            while (true)
            {
                var txt = Acad.GetString($"\n기준점 {n} 실제 좌표 {order} 입력 또는 [도면에서 지정(P)]: ", true)?.Trim();
                if (txt == null || txt.Length == 0) return false;
                if (txt.Equals("P", StringComparison.OrdinalIgnoreCase))
                {
                    var p = Acad.GetPoint($"기준점 {n}이 갈 실제 위치 지정: ");
                    if (p == null) return false;
                    pt = p.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                    return true;
                }
                if (TryPair(txt, out double x, out double y))
                {
                    pt = s.Order == GeoInputOrder.Civil ? new Point3d(y, x, 0) : new Point3d(x, y, 0);
                    return true;
                }
                Acad.Write("\n숫자 두 개를 쉼표나 공백으로 나눠 입력하세요 (예: 551234.567, 198765.432).");
            }
        }

        internal static bool TryPair(string s, out double x, out double y)
        {
            x = y = 0;
            var p = (s ?? "").Replace("(", " ").Replace(")", " ").Split(new[] { ',', ' ', '\t', ';' }, StringSplitOptions.RemoveEmptyEntries);
            return p.Length >= 2
                && double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                && double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y);
        }
    }
}

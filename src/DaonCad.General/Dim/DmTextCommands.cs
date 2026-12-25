using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Dm.DmTextCommands))]

namespace DaonCad.General.Dm
{
    public enum TextMoveMode { [Label("자동 (줄바꿈 \\X — 늘이면 따라감)")] Auto, [Label("문자 위치 이동")] Move }

    public sealed class DmTextSettings
    {
        [Setting("위·아래 이동 방식", "위·아래")] public TextMoveMode Mode { get; set; } = TextMoveMode.Auto;
        [Setting("좁은 치수 판정: 문자 길이 ×", "자동 위·아래")] public double MulFlat { get; set; } = 1.5;
        [Setting("좁은 치수 판정 (문자 90°): 문자 높이 ×", "자동 위·아래")] public double MulRot { get; set; } = 2;
        [Setting("좌·우·양쪽: 문자 아래 지시선 없음", "좌·우", Column = 1)] public bool NoLeader { get; set; } = true;
        [Setting("좌·우·양쪽: 먼저 원래 위치로 되돌리기", "좌·우", Column = 1)] public bool ResetFirst { get; set; } = true;
        [Setting("마지막 방향 왼쪽", "좌·우", Column = 1)] public bool Left { get; set; } = true;
        [Setting("양쪽: 붙은 치수로 볼 오차", "좌·우", Column = 1)] public double Tol { get; set; } = 0.01;
        [Setting("원래 위치로 돌릴 때 줄바꿈도 지우기", "원래대로", Column = 1)] public bool StripBreaks { get; set; } = true;
    }

    /// <summary>
    /// 치수 › 치수 문자: 값 원래대로(DMRESET), 값 고정(DMFIX), 위치 원래대로(DMTXHOME), 좁은 치수 자동 위·아래(DMTXAUTO), 위·아래(DMTXUD), 좌·우(DMTXLR),
    /// 양쪽(DMTXSIDE), 자유 이동(DMTXFREE), 90° 회전(DMTX90), 뒤집기(DMTXFLIP)
    /// </summary>
    public sealed class DmTextCommands
    {
        private static void ShowSettings() =>
            SettingsDialog.Show("DMTEXT", "치수 문자 이동 설정", "치수 문자 위·아래·좌·우·양쪽 이동과 원래대로 되돌리기 설정입니다.",
                SettingsStore.Load<DmTextSettings>("DMTEXT"), new[] { new DialogAction("ok", "확인") });

        /// <summary>치수 고르기 (S = 설정) 후 각 치수에 work. 바꾼 개수를 쓴다.</summary>
        private static void Each(string prompt, Func<Transaction, Dimension, DmTextSettings, bool> work, string done)
        {
            ObjectId[] ids;
            while (true)
            {
                var kw = DmCore.Pick(prompt, out ids);
                if (kw == "S") { ShowSettings(); continue; }
                if (ids == null) return;
                break;
            }
            var s = SettingsStore.Load<DmTextSettings>("DMTEXT");
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                    if (tr.GetObject(id, OpenMode.ForWrite) is Dimension d && work(tr, d, s)) n++;
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n치수 {n}개 {done}");
        }

        [CommandMethod("DAONCAD", "DMRESET", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ResetValue() => Each("값을 원래대로 할 치수 선택", (tr, d, s) =>
        {
            if (string.IsNullOrEmpty(d.DimensionText)) return false;
            d.DimensionText = "";
            return true;
        }, "값을 원래대로 했습니다.");

        [CommandMethod("DAONCAD", "DMFIX", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void FixValue() => Each("값을 고정할 치수 선택", (tr, d, s) =>
        {
            var t = d.DimensionText;
            var m = DmCore.Measured(d);
            if (!string.IsNullOrEmpty(t) && !t.Contains("<>")) return false;
            d.DimensionText = string.IsNullOrEmpty(t) ? m : t.Replace("<>", m);
            return true;
        }, "값을 고정했습니다.");

        [CommandMethod("DAONCAD", "DMTXHOME", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Home() => Each("문자 위치를 원래대로 할 치수 선택", (tr, d, s) => { Home(d, s.StripBreaks); return true; }, "문자 위치를 원래대로 했습니다.");

        private static void Home(Dimension d, bool strip)
        {
            if (strip && !string.IsNullOrEmpty(d.DimensionText))
            {
                var t = DmMath.StripBreaks(d.DimensionText);
                d.DimensionText = t == "<>" ? "" : t;
            }
            d.Dimtmove = 0;
            d.UsingDefaultTextPosition = true;
        }

        [CommandMethod("DAONCAD", "DMTXUD", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void UpDown() => Each("문자를 위·아래로 옮길 치수 선택", (tr, d, s) =>
        {
            var l = Lin.Of(d);
            if (s.Mode == TextMoveMode.Auto || l == null) { d.DimensionText = DmMath.ToggleBelow(d.DimensionText); return true; }
            var tp = d.TextPosition;
            double level = (tp - l.L).DotProduct(l.N);
            d.Dimtmove = 2;
            d.TextPosition = tp - l.N * (2 * level);
            return true;
        }, "문자를 옮겼습니다.");

        [CommandMethod("DAONCAD", "DMTXAUTO", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void AutoUpDown()
        {
            ObjectId[] ids;
            while (true)
            {
                var kw = DmCore.Pick("좁은 치수 문자를 위·아래로 나눌 치수들 선택", out ids);
                if (kw == "S") { ShowSettings(); continue; }
                if (ids == null) return;
                break;
            }
            var s = SettingsStore.Load<DmTextSettings>("DMTEXT");
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lins = DmCore.Linears(tr, ids, OpenMode.ForWrite);
                if (lins.Count == 0) return;
                var b = lins[0];
                var narrow = lins.Where(l => DmMath.Narrow(l.Length, DmCore.TextWidth(l.D), DmCore.TextHeight(l.D), Math.Abs(Math.Sin(l.D.TextRotation)) > 0.7, s.MulFlat, s.MulRot))
                    .OrderBy(l => b.Along(l.Foot(l.X1) + (l.Foot(l.X2) - l.Foot(l.X1)) / 2)).ToList();
                for (int i = 0; i < narrow.Count; i++)
                {
                    var t = narrow[i].D.DimensionText ?? "";
                    bool below = t.StartsWith("\\X");
                    if ((i % 2 == 1) != below) { narrow[i].D.DimensionText = DmMath.ToggleBelow(t); n++; }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n좁은 치수 {narrow.Count}개 중 {n}개 문자를 아래로 옮겼습니다.");
            }
        }

        /// <summary>문자를 치수선 끝 바깥으로 (toMinus = U의 반대쪽 끝)</summary>
        private static bool Outside(Dimension d, Point3d end, Vector3d outward, DmTextSettings s)
        {
            var l = Lin.Of(d);
            if (l == null) return false;
            if (s.ResetFirst) { Home(d, true); d.RecomputeDimensionBlock(true); }
            double h = DmCore.TextHeight(d), w = DmCore.TextWidth(d);
            double asz = d.Dimasz * (d.Dimscale > 0 ? d.Dimscale : 1), gap = Math.Abs(d.Dimgap) * (d.Dimscale > 0 ? d.Dimscale : 1);
            double level = (d.TextPosition - l.L).DotProduct(l.N);
            if (Math.Abs(level) < 1e-9) level = gap + h / 2;
            d.Dimtmove = s.NoLeader ? 2 : 1;
            d.TextPosition = end + outward.GetNormal() * (w / 2 + asz + gap) + l.N * level;
            return true;
        }

        [CommandMethod("DAONCAD", "DMTXLR", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void LeftRight()
        {
            ObjectId[] ids;
            while (true)
            {
                var kw = DmCore.Pick("문자를 좌·우로 옮길 치수 선택", out ids);
                if (kw == "S") { ShowSettings(); continue; }
                if (ids == null) return;
                break;
            }
            var s = SettingsStore.Load<DmTextSettings>("DMTEXT");
            var k = Acad.AskKeyword($"방향 [좌(L)/우(R)] <{(s.Left ? "L" : "R")}>: ", new[] { "L", "R" }, s.Left ? "L" : "R");
            if (k == null) return;
            s.Left = k == "L";
            SettingsStore.Save("DMTEXT", s);
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var l in DmCore.Linears(tr, ids, OpenMode.ForWrite))
                {
                    // 화면 기준 왼쪽 = X가 작은 쪽 (세로면 아래쪽)
                    var u = l.U.X < -1e-9 || (Math.Abs(l.U.X) <= 1e-9 && l.U.Y < 0) ? -l.U : l.U;
                    var a = l.Foot(l.X1); var b = l.Foot(l.X2);
                    var lo = (a - b).DotProduct(u) < 0 ? a : b; var hi = lo == a ? b : a;
                    if (Outside(l.D, s.Left ? lo : hi, s.Left ? -u : u, s)) n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n치수 {n}개 문자를 옮겼습니다.");
        }

        [CommandMethod("DAONCAD", "DMTXSIDE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void BothSides()
        {
            ObjectId[] ids;
            while (true)
            {
                var kw = DmCore.Pick("문자를 양쪽으로 옮길 (붙어 있는) 치수들 선택", out ids);
                if (kw == "S") { ShowSettings(); continue; }
                if (ids == null) return;
                break;
            }
            var s = SettingsStore.Load<DmTextSettings>("DMTEXT");
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lins = DmCore.Linears(tr, ids, OpenMode.ForWrite);
                var used = new HashSet<Lin>();
                foreach (var a in lins)
                {
                    if (used.Contains(a)) continue;
                    foreach (var b in lins)
                    {
                        if (b == a || used.Contains(b) || !a.Parallel(b)) continue;
                        double tol = Math.Max(s.Tol, 1e-6) * Math.Max(1, DmCore.TextHeight(a.D));
                        var shared = new[] { a.Foot(a.X1), a.Foot(a.X2) }.SelectMany(p => new[] { b.Foot(b.X1), b.Foot(b.X2) }.Select(q => (p, q)))
                            .Where(x => x.p.DistanceTo(x.q) <= tol).Select(x => (Point3d?)x.p).FirstOrDefault();
                        if (shared == null) continue;
                        var aOut = a.Foot(a.X1).DistanceTo(shared.Value) > a.Foot(a.X2).DistanceTo(shared.Value) ? a.Foot(a.X1) : a.Foot(a.X2);
                        var bOut = b.Foot(b.X1).DistanceTo(shared.Value) > b.Foot(b.X2).DistanceTo(shared.Value) ? b.Foot(b.X1) : b.Foot(b.X2);
                        if (Outside(a.D, aOut, aOut - shared.Value, s)) n++;
                        if (Outside(b.D, bOut, bOut - shared.Value, s)) n++;
                        used.Add(a); used.Add(b);
                        break;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n치수 {n}개 문자를 양쪽으로 옮겼습니다.");
        }

        [CommandMethod("DAONCAD", "DMTXFREE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Free()
        {
            ObjectId[] ids;
            var kw = DmCore.Pick("문자를 자유 이동하게 할 치수 선택", out ids, true, null, ("B", "원래대로 복원(B)"));
            bool restore = kw == "B";
            if (restore)
            {
                kw = DmCore.Pick("원래대로 복원할 치수 선택", out ids, false);
            }
            if (ids == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                    if (tr.GetObject(id, OpenMode.ForWrite) is Dimension d)
                    {
                        d.Dimtmove = restore ? 0 : 2;
                        if (restore) d.UsingDefaultTextPosition = true;
                    }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write(restore ? $"\n치수 {ids.Length}개를 원래대로 했습니다." : $"\n치수 {ids.Length}개 문자를 자유롭게 옮길 수 있습니다.");
        }

        [CommandMethod("DAONCAD", "DMTX90", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Rotate90() => Each("문자를 90° 돌릴 치수 선택", (tr, d, s) =>
        {
            d.TextRotation = Math.Abs(d.TextRotation - Math.PI / 2) < 1e-6 ? 0 : Math.PI / 2;
            return true;
        }, "문자를 돌렸습니다.");

        [CommandMethod("DAONCAD", "DMTXFLIP", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Flip() => Each("문자를 뒤집을 치수 선택", (tr, d, s) =>
        {
            d.TextRotation = DmMath.Flip(d.TextRotation);
            return true;
        }, "문자를 뒤집었습니다.");
    }
}

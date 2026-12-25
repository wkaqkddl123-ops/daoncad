using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Dm.DmEditCommands))]

namespace DaonCad.General.Dm
{
    public sealed class DmSpaceSettings
    {
        [Setting("자동: 문자 높이(× 치수 축척) × 배수", "자동 간격")] public double AutoMul { get; set; } = 2;
        [Setting("자동: 치수 스타일 기준선 간격(DIMDLI) 사용", "자동 간격")] public bool UseDimdli { get; set; }
        [Setting("고정 간격 (고정값비율에 쓰임)", "고정 간격")] public double Fixed { get; set; } = 10;
        [Setting("실행 중 묻지 않고 자동 간격", "기타")] public bool AutoNoPrompt { get; set; }
        [Setting("같은 줄로 볼 오차 (문자 높이 ×)", "기타")] public double Tol { get; set; } = 0.1;
        [Setting("마지막 간격", "기타")] public double Last { get; set; } = 10;
    }

    public enum ExtLenMode { [Label("치수선 고정, 보조선 시작점 이동")] FixLine, [Label("보조선 시작점 고정, 치수선 이동")] FixOrigin }

    public sealed class DmExtLenSettings
    {
        [Setting("길이 적용", "보조선 길이", Radio = true)] public ExtLenMode Mode { get; set; } = ExtLenMode.FixLine;
        [Setting("원점에서 간격 0 (DIMEXO = 0)", "보조선 길이")] public bool ZeroGap { get; set; } = true;
        [Setting("마지막 길이", "보조선 길이")] public double Last { get; set; } = 10;
    }

    public sealed class DmPointSettings
    {
        [Setting("지정 점과 가까운 쪽 보조선 (아니면 치수 고른 쪽)", "늘리기·줄이기")] public bool Near { get; set; } = true;
    }

    public sealed class DmSplitSettings
    {
        [Setting("<> 가 있는 문자 재지정은 유지", "문자")] public bool KeepOverride { get; set; } = true;
        [Setting("합칠 때 재지정 숫자 더하기 (모두 숫자일 때)", "문자")] public bool SumOverrides { get; set; }
        [Setting("등분 개수", "등분")] public int Count { get; set; } = 2;
    }

    public enum DmScaleMode { [Label("축척 값 입력 (2x = 지금의 2배)")] Value, [Label("고른 도곽(블록) 축척과 같게")] Frame, [Label("치수 문자가 지정 높이가 되게")] TextHeight }

    public sealed class DmScaleSettings
    {
        [Setting("방법", "축척", Radio = true)] public DmScaleMode Mode { get; set; } = DmScaleMode.Value;
        [Setting("도곽 축척 × ", "축척")] public double FrameMul { get; set; } = 1;
        [Setting("지정 문자 높이", "축척")] public double Height { get; set; } = 2.5;
        [Setting("치수선 위치도 축척에 맞게", "기타", Column = 1)] public bool AdjustLines { get; set; } = true;
        [Setting("다중 지시선도", "기타", Column = 1)] public bool MLeader { get; set; } = true;
        [Setting("일반 지시선도", "기타", Column = 1)] public bool Leader { get; set; }
        [Setting("마지막 입력", "기타", Column = 1)] public string Last { get; set; } = "1";
    }

    public enum ArrowShape
    {
        [Label("닫고 채움 (기본)")] ClosedFilled, [Label("닫힘")] Closed, [Label("닫고 비움")] ClosedBlank, [Label("열림")] Open, [Label("열림 30°")] Open30,
        [Label("직각")] Open90, [Label("건축 눈금")] ArchTick, [Label("기울기")] Oblique, [Label("점")] Dot, [Label("작은 점")] DotSmall, [Label("빈 점")] DotBlank,
        [Label("원점 표시")] Origin, [Label("적분")] Integral, [Label("상자 채움")] BoxFilled, [Label("상자 비움")] BoxBlank, [Label("없음")] None, [Label("지정 블록")] Block,
    }

    public sealed class DmArrowSettings
    {
        [Setting("고른 치수 전체 (아니면 사각 영역의 화살표만)", "변경")] public bool All { get; set; } = true;
        [Setting("화살표 모양", "모양")] public ArrowShape Shape { get; set; } = ArrowShape.ArchTick;
        [Setting("지정 블록 이름", "모양")] public string Block { get; set; } = "";
        [Setting("크기 값 지정 (아니면 지금 크기 ×)", "크기", Column = 1)] public bool FixedSize { get; set; }
        [Setting("크기 (치수 축척 1일 때)", "크기", Column = 1)] public double Size { get; set; } = 2.5;
        [Setting("지금 크기 ×", "크기", Column = 1)] public double Mul { get; set; } = 1;
    }

    public sealed class DmTextPropSettings
    {
        [Setting("치수", "대상")] public bool Dims { get; set; } = true;
        [Setting("다중 지시선", "대상")] public bool Leaders { get; set; } = true;
        [Setting("높이 바꾸기", "문자 특성")] public bool ChHeight { get; set; }
        [Setting("높이", "문자 특성")] public double Height { get; set; } = 2.5;
        [Setting("높이를 화면에 보이는 크기로 (치수)", "문자 특성")] public bool ScreenHeight { get; set; }
        [Setting("폭 비율 바꾸기", "문자 특성")] public bool ChWidth { get; set; }
        [Setting("폭 비율", "문자 특성")] public double Width { get; set; } = 0.8;
        [Setting("기울기 바꾸기 (−85~85°)", "문자 특성")] public bool ChOblique { get; set; }
        [Setting("기울기 (도)", "문자 특성")] public double Oblique { get; set; } = 15;
        [Setting("색 바꾸기", "문자 특성", Column = 1)] public bool ChColor { get; set; }
        [Setting("색 (ACI, 0 = 블록별, 256 = 도면층별)", "문자 특성", Column = 1)] public int Color { get; set; } = 1;
        [Setting("스타일 바꾸기", "문자 특성", Column = 1)] public bool ChStyle { get; set; }
        [Setting("문자 스타일", "문자 특성", Column = 1, Pick = PickKind.TextStyle)] public string Style { get; set; } = "";
        [Setting("회전 바꾸기 (치수 문자 기본 방향에서)", "문자 특성", Column = 1)] public bool ChRotation { get; set; }
        [Setting("회전 (도)", "문자 특성", Column = 1)] public double Rotation { get; set; }
    }

    /// <summary>
    /// 치수 › 수정/변경: 간격(DMSPACE), 치수선 위치(DMLINE), 보조선 시작점(DMEXT)·길이(DMEXTL), 점으로 늘리기(DMPOINT), 나누기(DMDIV), 합치기(DMJOIN), 등분(DMEQ),
    /// 정렬 → 회전 치수(DMROT), 축척(DMSCALE), 화살표(DMARROW), 치수·지시선 문자 특성(DMTEXTP)
    /// </summary>
    public sealed class DmEditCommands
    {
        private static ObjectId PickDim(string prompt, out Point3d picked, out bool keyword, params string[] keywords)
        {
            picked = Point3d.Origin;
            keyword = false;
            var o = new PromptEntityOptions("\n" + prompt + ": ") { AppendKeywordsToMessage = false };
            foreach (var k in keywords) o.Keywords.Add(k);
            o.SetRejectMessage("\n치수를 선택하세요.");
            o.AddAllowedClass(typeof(Dimension), false);
            var r = Acad.Ed.GetEntity(o);
            if (r.Status == PromptStatus.Keyword) { keyword = true; return ObjectId.Null; }
            if (r.Status != PromptStatus.OK) return ObjectId.Null;
            picked = r.PickedPoint.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
            return r.ObjectId;
        }

        private static ObjectId[] Select(string prompt, string store, Action settings)
        {
            while (true)
            {
                var kw = DmCore.Pick(prompt, out var ids);
                if (kw == "S") { settings?.Invoke(); continue; }
                return ids;
            }
        }

        private static void Show<T>(string code, string title, string desc) where T : new() =>
            SettingsDialog.Show(code, title, desc, SettingsStore.Load<T>(code), new[] { new DialogAction("ok", "확인") });

        // ── DMSPACE 치수 간격 ────────────────────────────────────────────

        [CommandMethod("DAONCAD", "DMSPACE", CommandFlags.Modal)]
        public void Space()
        {
            ObjectId baseId;
            while (true)
            {
                baseId = PickDim("기준 치수 선택 [설정 변경(S)]", out _, out var kw, "S");
                if (kw) { Show<DmSpaceSettings>("DMSPACE", "치수 간격 조정", "기준 치수에서 치수선 사이 간격을 같게 맞춥니다. 간격 0이면 모두 기준 높이로."); continue; }
                if (baseId.IsNull) return;
                break;
            }
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n간격을 맞출 치수들 선택: " }, DmCore.Dims);
            if (r.Status != PromptStatus.OK) return;
            var s = SettingsStore.Load<DmSpaceSettings>("DMSPACE");
            double gap;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var bd = (Dimension)tr.GetObject(baseId, OpenMode.ForRead);
                double auto = s.UseDimdli ? bd.Dimdli * (bd.Dimscale > 0 ? bd.Dimscale : 1) : DmCore.TextHeight(bd) * s.AutoMul;
                if (s.AutoNoPrompt) gap = auto;
                else
                {
                    var o = new PromptDoubleOptions($"\n간격 입력 또는 [자동(A)/고정값비율(F)] <{s.Last}>: ") { AllowNone = true, AllowNegative = false, AppendKeywordsToMessage = false };
                    o.Keywords.Add("A"); o.Keywords.Add("F");
                    var g = Acad.Ed.GetDouble(o);
                    if (g.Status == PromptStatus.Keyword && g.StringResult == "A") gap = auto;
                    else if (g.Status == PromptStatus.Keyword)
                    {
                        var ratio = Acad.GetDouble($"고정 간격 {s.Fixed} × 비율", 1, false);
                        if (ratio == null) return;
                        gap = s.Fixed * ratio.Value;
                    }
                    else if (g.Status == PromptStatus.OK) gap = g.Value;
                    else if (g.Status == PromptStatus.None) gap = s.Last;
                    else return;
                }
                s.Last = gap;
                SettingsStore.Save("DMSPACE", s);
                var b = Lin.Of(bd);
                if (b == null) { Acad.Write("\n기준은 선형·정렬 치수여야 합니다."); return; }
                var lins = DmCore.Linears(tr, r.Value.GetObjectIds().Where(i => i != baseId)).Where(l => l.Parallel(b)).ToList();
                var offs = lins.Select(l => b.Level(l.L)).ToList();
                var target = DmMath.Space(offs, gap, DmCore.TextHeight(bd) * Math.Max(0, s.Tol));
                for (int i = 0; i < lins.Count; i++)
                {
                    lins[i].L += b.N * (target[i] - offs[i]);
                    lins[i].Apply();
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n치수 {lins.Count}개 간격을 {gap:0.###}로 맞췄습니다.");
            }
        }

        // ── DMLINE 치수선 위치 / DMEXT 보조선 시작점 ───────────────────────

        [CommandMethod("DAONCAD", "DMLINE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void LinePos() => MoveTo("치수선 위치를 바꿀 치수 선택", "치수선 위치 점", (l, p) => l.L += l.N * (p - l.L).DotProduct(l.N));

        [CommandMethod("DAONCAD", "DMEXT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ExtStart() => MoveTo("보조선 시작점을 바꿀 치수 선택", "보조선 시작점 위치", (l, p) =>
        {
            l.X1 += l.N * (p - l.X1).DotProduct(l.N);
            l.X2 += l.N * (p - l.X2).DotProduct(l.N);
        });

        private static void MoveTo(string prompt, string pointPrompt, Action<Lin, Point3d> change)
        {
            var im = Acad.Ed.SelectImplied();
            ObjectId[] ids;
            if (im.Status == PromptStatus.OK) ids = im.Value.GetObjectIds();
            else
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n" + prompt + ": " }, DmCore.Dims);
                if (r.Status != PromptStatus.OK) return;
                ids = r.Value.GetObjectIds();
            }
            var p = Acad.GetPoint(pointPrompt);
            if (p == null) return;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lins = DmCore.Linears(tr, ids);
                foreach (var l in lins) { change(l, p.Value); l.Apply(); }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n치수 {lins.Count}개를 맞췄습니다.");
            }
        }

        // ── DMEXTL 보조선 길이 ─────────────────────────────────────────

        [CommandMethod("DAONCAD", "DMEXTL", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void ExtLength()
        {
            var ids = Select("보조선 길이를 바꿀 치수 선택", "DMEXTL", () => Show<DmExtLenSettings>("DMEXTL", "치수 보조선 길이 변경", "보조선 길이(시작점 ~ 치수선)를 입력 값으로 맞춥니다."));
            if (ids == null) return;
            var s = SettingsStore.Load<DmExtLenSettings>("DMEXTL");
            var len = Acad.GetDouble("보조선 길이", s.Last, false);
            if (len == null) return;
            s.Last = len.Value;
            SettingsStore.Save("DMEXTL", s);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lins = DmCore.Linears(tr, ids);
                foreach (var l in lins)
                {
                    if (s.Mode == ExtLenMode.FixLine)
                    {
                        Point3d Fit(Point3d x)
                        {
                            double h = (l.L - x).DotProduct(l.N);
                            double sign = h < 0 ? -1 : 1;
                            return x + l.N * (h - sign * len.Value);
                        }
                        l.X1 = Fit(l.X1);
                        l.X2 = Fit(l.X2);
                        if (s.ZeroGap) { l.D.UpgradeOpen(); l.D.Dimexo = 0; }
                    }
                    else
                    {
                        double h = (l.L - l.X1).DotProduct(l.N);
                        double sign = h < 0 ? -1 : 1;
                        l.L += l.N * (sign * len.Value - h);
                    }
                    l.Apply();
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n치수 {lins.Count}개 보조선 길이를 {len.Value:0.###}로 맞췄습니다.");
            }
        }

        // ── DMPOINT 점으로 늘리기·줄이기 ─────────────────────────────────

        [CommandMethod("DAONCAD", "DMPOINT", CommandFlags.Modal)]
        public void PointStretch()
        {
            while (true)
            {
                var id = PickDim("늘리거나 줄일 치수 선택 [설정 변경(S)] <끝>", out var picked, out var kw, "S");
                if (kw) { Show<DmPointSettings>("DMPOINT", "점 지정 치수 늘리기/줄이기", "지정한 점까지 보조선을 옮겨 치수를 늘리거나 줄입니다 (보조선 길이는 그대로)."); continue; }
                if (id.IsNull) return;
                var p = Acad.GetPoint("치수점 위치");
                if (p == null) return;
                var s = SettingsStore.Load<DmPointSettings>("DMPOINT");
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var l = Lin.Of((Dimension)tr.GetObject(id, OpenMode.ForRead));
                    if (l == null) { Acad.Write("\n선형·정렬 치수만 됩니다."); continue; }
                    var refPt = s.Near ? p.Value : picked;
                    bool first = Math.Abs(l.Along(refPt) - l.Along(l.X1)) <= Math.Abs(l.Along(refPt) - l.Along(l.X2));
                    if (first) l.X1 += l.U * (p.Value - l.X1).DotProduct(l.U);
                    else l.X2 += l.U * (p.Value - l.X2).DotProduct(l.U);
                    l.Apply();
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
        }

        // ── DMDIV 나누기 / DMJOIN 합치기 / DMEQ 등분 ─────────────────────

        [CommandMethod("DAONCAD", "DMDIV", CommandFlags.Modal)]
        public void Divide()
        {
            ObjectId id;
            while (true)
            {
                id = PickDim("나눌 치수 선택 [설정 변경(S)]", out _, out var kw, "S");
                if (kw) { ShowSplit(); continue; }
                if (id.IsNull) return;
                break;
            }
            var s = SettingsStore.Load<DmSplitSettings>("DMDIV");
            var pieces = new List<ObjectId> { id };
            while (true)
            {
                var o = new PromptPointOptions("\n치수를 나눌 점 지정 또는 [선 선택(E)/블록 선택(B)] <끝>: ") { AllowNone = true, AppendKeywordsToMessage = false };
                o.Keywords.Add("E"); o.Keywords.Add("B");
                var r = Acad.Ed.GetPoint(o);
                var pts = new List<Point3d>();
                bool finish = false;
                if (r.Status == PromptStatus.Keyword)
                {
                    var sr = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = r.StringResult == "E" ? "\n나눌 위치 선 선택: " : "\n나눌 위치 블록 선택: " },
                        new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, r.StringResult == "E" ? "LINE,LWPOLYLINE" : "INSERT") }));
                    if (sr.Status != PromptStatus.OK) return;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                        foreach (var oid in sr.Value.GetObjectIds())
                            switch (tr.GetObject(oid, OpenMode.ForRead))
                            {
                                case Line ln: pts.Add(ln.StartPoint); pts.Add(ln.EndPoint); break;
                                case Polyline pl: for (int i = 0; i < pl.NumberOfVertices; i++) pts.Add(pl.GetPoint3dAt(i)); break;
                                case BlockReference br: pts.Add(br.Position); break;
                            }
                    finish = true;
                }
                else if (r.Status == PromptStatus.OK) pts.Add(r.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem));
                else return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var p in pts) SplitAt(tr, pieces, p, s.KeepOverride);
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                if (finish) { Acad.Write($"\n치수 {pieces.Count}개로 나눴습니다."); return; }
            }
        }

        private static void ShowSplit() => Show<DmSplitSettings>("DMDIV", "치수 나누기·합치기·등분", "선형·정렬 치수를 점마다 나누거나, 같은 방향 치수를 하나로 합치거나, 개수로 등분합니다.");

        /// <summary>점이 들어가는 조각을 그 점에서 둘로 나눈다</summary>
        private static void SplitAt(Transaction tr, List<ObjectId> pieces, Point3d p, bool keep)
        {
            foreach (var pid in pieces.ToList())
            {
                var l = Lin.Of((Dimension)tr.GetObject(pid, OpenMode.ForWrite));
                if (l == null) continue;
                double a = l.Along(l.X1), b = l.Along(l.X2), t = l.Along(p);
                if (t <= Math.Min(a, b) + 1e-9 || t >= Math.Max(a, b) - 1e-9) continue;
                var cut = l.X1 + (l.X2 - l.X1) * ((t - a) / (b - a));
                var c = DmCore.Copy(tr, l.D);
                var lc = Lin.Of(c);
                l.X2 = cut; l.Apply();
                lc.X1 = cut; lc.Apply();
                l.D.DimensionText = c.DimensionText = DmMath.KeepOverride(l.D.DimensionText, keep);
                pieces.Add(c.ObjectId);
                return;
            }
        }

        [CommandMethod("DAONCAD", "DMJOIN", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Join()
        {
            var ids = Select("합칠 치수 선택", "DMDIV", ShowSplit);
            if (ids == null) return;
            var s = SettingsStore.Load<DmSplitSettings>("DMDIV");
            int made = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lins = DmCore.Linears(tr, ids, OpenMode.ForWrite);
                while (lins.Count > 0)
                {
                    var b = lins[0];
                    var group = lins.Where(l => l.Parallel(b)).ToList();
                    lins = lins.Except(group).ToList();
                    if (group.Count < 2) continue;
                    var pts = group.SelectMany(l => new[] { l.X1, l.X2 }).OrderBy(b.Along).ToList();
                    double? sum = s.SumOverrides ? DmMath.SumOverrides(group.Select(l => l.D.DimensionText)) : null;
                    bool forward = b.Along(b.X2) >= b.Along(b.X1);
                    b.X1 = forward ? pts.First() : pts.Last();
                    b.X2 = forward ? pts.Last() : pts.First();
                    b.Apply();
                    b.D.DimensionText = sum != null ? sum.Value.ToString("0.########", CultureInfo.InvariantCulture) : DmMath.KeepOverride(b.D.DimensionText, s.KeepOverride);
                    foreach (var l in group.Skip(1)) l.D.Erase();
                    made++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n치수 {made}묶음을 합쳤습니다.");
        }

        [CommandMethod("DAONCAD", "DMEQ", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Equal()
        {
            var ids = Select("등분할 치수 선택", "DMDIV", ShowSplit);
            if (ids == null) return;
            var s = SettingsStore.Load<DmSplitSettings>("DMDIV");
            var n = Acad.GetDouble("등분 개수", s.Count, false);
            if (n == null || n.Value < 2) return;
            s.Count = (int)n.Value;
            SettingsStore.Save("DMDIV", s);
            int done = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var l = Lin.Of((Dimension)tr.GetObject(id, OpenMode.ForWrite));
                    if (l == null) continue;
                    var pieces = new List<ObjectId> { id };
                    var x1 = l.X1; var x2 = l.X2;
                    foreach (var f in DmMath.Equal(s.Count)) SplitAt(tr, pieces, x1 + (x2 - x1) * f, s.KeepOverride);
                    done++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n치수 {done}개를 {s.Count}등분했습니다.");
        }

        // ── DMROT 정렬 → 회전 치수 ───────────────────────────────────────

        [CommandMethod("DAONCAD", "DMROT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void AlignedToRotated()
        {
            DmCore.Pick("회전 치수로 바꿀 정렬 치수 선택", out var ids);
            if (ids == null) return;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is AlignedDimension a)) continue;
                    var v = a.XLine2Point - a.XLine1Point;
                    var rd = new RotatedDimension(Math.Atan2(v.Y, v.X), a.XLine1Point, a.XLine2Point, a.DimLinePoint, a.DimensionText, a.DimensionStyle);
                    rd.SetPropertiesFrom(a);
                    rd.Normal = a.Normal;
                    var space = (BlockTableRecord)tr.GetObject(a.OwnerId, OpenMode.ForWrite);
                    space.AppendEntity(rd);
                    global::DaonCad.Core.AnnotationFont.Register(tr, rd, true);
                    rd.SetDimstyleData(a.GetDimstyleData());
                    if (!a.UsingDefaultTextPosition) rd.TextPosition = a.TextPosition;
                    a.UpgradeOpen();
                    a.Erase();
                    n++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n정렬 치수 {n}개를 회전 치수로 바꿨습니다.");
        }

        // ── DMSCALE 치수 축척 ──────────────────────────────────────────

        [CommandMethod("DAONCAD", "DMSCALE", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Scale()
        {
            if (SettingsDialog.Show("DMSCALE", "치수 축척 변경", "치수(·지시선) 축척을 입력 값·도곽 축척·지정 문자 높이로 바꾸고, 치수선 위치도 축척에 맞게 옮깁니다.",
                    SettingsStore.Load<DmScaleSettings>("DMSCALE"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<DmScaleSettings>("DMSCALE");
            var types = "DIMENSION" + (s.MLeader ? ",MULTILEADER" : "") + (s.Leader ? ",LEADER" : "");
            DmCore.Pick("축척을 바꿀 치수 선택", out var ids, true, new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, types) }));
            if (ids == null) return;
            string input = null; double frame = 0;
            if (s.Mode == DmScaleMode.Value)
            {
                input = Acad.GetString($"치수 축척 (2x = 지금의 2배) <{s.Last}>");
                if (input == null) return;
                if (input.Trim().Length == 0) input = s.Last;
                s.Last = input; SettingsStore.Save("DMSCALE", s);
            }
            else if (s.Mode == DmScaleMode.Frame)
            {
                var o = new PromptEntityOptions("\n축척을 가져올 도곽(블록) 선택: ");
                o.SetRejectMessage("\n블록을 선택하세요.");
                o.AddAllowedClass(typeof(BlockReference), false);
                var r = Acad.Ed.GetEntity(o);
                if (r.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    frame = Math.Abs(((BlockReference)tr.GetObject(r.ObjectId, OpenMode.ForRead)).ScaleFactors.X) * (s.FrameMul > 0 ? s.FrameMul : 1);
            }
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    switch (e)
                    {
                        case Dimension d:
                            double old = d.Dimscale > 0 ? d.Dimscale : 1;
                            double? nw = s.Mode == DmScaleMode.Value ? DmMath.ParseScale(input, old) : s.Mode == DmScaleMode.Frame ? frame : (d.Dimtxt > 0 ? s.Height / d.Dimtxt : (double?)null);
                            if (nw == null || nw <= 0) continue;
                            var l = Lin.Of(d);
                            if (s.AdjustLines && l != null)
                            {
                                double h = (l.L - l.X1).DotProduct(l.N);
                                l.L += l.N * (h * nw.Value / old - h);
                                l.Apply();
                            }
                            d.Dimscale = nw.Value;
                            n++;
                            break;
                        case MLeader ml:
                            double mo = ml.Scale > 0 ? ml.Scale : 1;
                            double? mn = s.Mode == DmScaleMode.Value ? DmMath.ParseScale(input, mo) : s.Mode == DmScaleMode.Frame ? frame
                                : ml.TextHeight > 0 ? s.Height / (ml.TextHeight / mo) : (double?)null;
                            if (mn == null || mn <= 0) continue;
                            ml.Scale = mn.Value;
                            n++;
                            break;
                        case Leader ld when s.Mode != DmScaleMode.TextHeight:
                            double lo = ld.Dimscale > 0 ? ld.Dimscale : 1;
                            double? ln = s.Mode == DmScaleMode.Value ? DmMath.ParseScale(input, lo) : frame;
                            if (ln == null || ln <= 0) continue;
                            ld.Dimscale = ln.Value;
                            n++;
                            break;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n{n}개 축척을 바꿨습니다.");
        }

        // ── DMARROW 화살표 ────────────────────────────────────────────

        internal static string ArrowName(ArrowShape a, string block)
        {
            switch (a)
            {
                case ArrowShape.Closed: return "_CLOSED";
                case ArrowShape.ClosedBlank: return "_CLOSEDBLANK";
                case ArrowShape.Open: return "_OPEN";
                case ArrowShape.Open30: return "_OPEN30";
                case ArrowShape.Open90: return "_OPEN90";
                case ArrowShape.ArchTick: return "_ARCHTICK";
                case ArrowShape.Oblique: return "_OBLIQUE";
                case ArrowShape.Dot: return "_DOT";
                case ArrowShape.DotSmall: return "_DOTSMALL";
                case ArrowShape.DotBlank: return "_DOTBLANK";
                case ArrowShape.Origin: return "_ORIGIN";
                case ArrowShape.Integral: return "_INTEGRAL";
                case ArrowShape.BoxFilled: return "_BOXFILLED";
                case ArrowShape.BoxBlank: return "_BOXBLANK";
                case ArrowShape.None: return "_NONE";
                case ArrowShape.Block: return block ?? "";
                default: return "";
            }
        }

        [CommandMethod("DAONCAD", "DMARROW", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Arrow()
        {
            if (SettingsDialog.Show("DMARROW", "치수 화살표 모양 변경", "고른 치수 전체 또는 사각 영역 안의 화살표만 지정 모양·크기로 바꿉니다. 블록 화살표는 끝점이 삽입 기준점이어야 합니다.",
                    SettingsStore.Load<DmArrowSettings>("DMARROW"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<DmArrowSettings>("DMARROW");
            ObjectId arrow;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                arrow = DmCore.Arrow(tr, Acad.Db, ArrowName(s.Shape, s.Block));
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            if (s.Shape == ArrowShape.Block && arrow.IsNull) { Acad.Write($"\n'{s.Block}' 블록이 없습니다."); return; }
            void Size(Dimension d) { d.Dimasz = s.FixedSize ? s.Size : d.Dimasz * (s.Mul > 0 ? s.Mul : 1); }
            if (s.All)
            {
                DmCore.Pick("화살표를 바꿀 치수 선택", out var ids);
                if (ids == null) return;
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var id in ids)
                    {
                        var d = (Dimension)tr.GetObject(id, OpenMode.ForWrite);
                        d.Dimsah = true; d.Dimblk1 = arrow; d.Dimblk2 = arrow; d.Dimblk = arrow;
                        Size(d);
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Write($"\n치수 {ids.Length}개 화살표를 바꿨습니다.");
                return;
            }
            int n = 0;
            while (true)
            {
                var c1 = Acad.Ed.GetPoint(new PromptPointOptions("\n바꿀 화살표 영역 첫 구석 <끝>: ") { AllowNone = true });
                if (c1.Status != PromptStatus.OK) break;
                var c2 = Acad.Ed.GetCorner(new PromptCornerOptions("\n반대 구석: ", c1.Value));
                if (c2.Status != PromptStatus.OK) break;
                var sel = Acad.Ed.SelectCrossingWindow(c1.Value, c2.Value, DmCore.Dims);
                if (sel.Status != PromptStatus.OK) continue;
                var ucs = Acad.Ed.CurrentUserCoordinateSystem;
                var a = c1.Value.TransformBy(ucs); var b = c2.Value.TransformBy(ucs);
                bool In(Point3d p) => p.X >= Math.Min(a.X, b.X) && p.X <= Math.Max(a.X, b.X) && p.Y >= Math.Min(a.Y, b.Y) && p.Y <= Math.Max(a.Y, b.Y);
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    foreach (var l in DmCore.Linears(tr, sel.Value.GetObjectIds(), OpenMode.ForWrite))
                    {
                        bool i1 = In(l.Foot(l.X1)), i2 = In(l.Foot(l.X2));
                        if (!i1 && !i2) continue;
                        var d = l.D;
                        if (!d.Dimsah) { d.Dimsah = true; d.Dimblk1 = d.Dimblk; d.Dimblk2 = d.Dimblk; }
                        if (i1) d.Dimblk1 = arrow;
                        if (i2) d.Dimblk2 = arrow;
                        Size(d);
                        n++;
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            Acad.Write($"\n치수 {n}개 화살표를 바꿨습니다.");
        }

        // ── DMTEXTP 치수·다중 지시선 문자 특성 ───────────────────────────

        private static readonly Regex FormatCode = new Regex(@"\\[WQ][^;]*;", RegexOptions.Compiled);

        /// <summary>문자 재지정에 폭·기울기 서식 씌우기 (기존 \W \Q는 지움)</summary>
        internal static string Wrap(string text, double? width, double? oblique)
        {
            var body = FormatCode.Replace(text ?? "", "");
            if (body.StartsWith("{") && body.EndsWith("}") && body.IndexOf('{', 1) < 0) body = body.Substring(1, body.Length - 2);
            var ci = CultureInfo.InvariantCulture;
            var code = (width != null ? "\\W" + width.Value.ToString("0.###", ci) + ";" : "") + (oblique != null ? "\\Q" + oblique.Value.ToString("0.##", ci) + ";" : "");
            return code.Length == 0 ? body : "{" + code + body + "}";
        }

        [CommandMethod("DAONCAD", "DMTEXTP", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void TextProps()
        {
            var im = Acad.Ed.SelectImplied();
            if (SettingsDialog.Show("DMTEXTP", "치수·다중 지시선 문자 특성 변경", "체크한 특성만 바꿉니다. 치수 높이는 입력 값 × 치수 축척 (화면 크기로를 켜면 보이는 크기 그대로).",
                    SettingsStore.Load<DmTextPropSettings>("DMTEXTP"), new[] { new DialogAction("run", "실행") }) == null) return;
            var s = SettingsStore.Load<DmTextPropSettings>("DMTEXTP");
            ObjectId[] ids;
            if (im.Status == PromptStatus.OK) ids = im.Value.GetObjectIds();
            else
            {
                var types = (s.Dims ? "DIMENSION" : "") + (s.Dims && s.Leaders ? "," : "") + (s.Leaders ? "MULTILEADER" : "");
                if (types.Length == 0) return;
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n특성을 바꿀 치수·지시선 선택: " }, new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, types) }));
                if (r.Status != PromptStatus.OK) return;
                ids = r.Value.GetObjectIds();
            }
            ObjectId style = ObjectId.Null;
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (s.ChStyle)
                {
                    var st = (TextStyleTable)tr.GetObject(Acad.Db.TextStyleTableId, OpenMode.ForRead);
                    if (st.Has((s.Style ?? "").Trim())) style = st[s.Style.Trim()];
                }
                var color = Tx.TxDraw.Aci(s.Color);
                double? w = s.ChWidth && s.Width > 0 ? s.Width : (double?)null, ob = s.ChOblique && Math.Abs(s.Oblique) <= 85 ? s.Oblique : (double?)null;
                foreach (var id in ids)
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                    if (e is Dimension d && s.Dims)
                    {
                        if (s.ChHeight && s.Height > 0) d.Dimtxt = s.ScreenHeight ? s.Height / (d.Dimscale > 0 ? d.Dimscale : 1) : s.Height;
                        if (s.ChColor) d.Dimclrt = color;
                        if (!style.IsNull) d.TextStyleId = style;
                        if (w != null || ob != null) d.DimensionText = Wrap(string.IsNullOrEmpty(d.DimensionText) ? "<>" : d.DimensionText, w, ob);
                        if (s.ChRotation) d.TextRotation = s.Rotation * Math.PI / 180;
                        n++;
                    }
                    else if (e is MLeader ml && s.Leaders && ml.ContentType == ContentType.MTextContent)
                    {
                        if (s.ChHeight && s.Height > 0) ml.TextHeight = s.Height;
                        if (s.ChColor) ml.TextColor = color;
                        if (!style.IsNull) ml.TextStyleId = style;
                        if (w != null || ob != null || s.ChRotation)
                        {
                            var mt = ml.MText;
                            if (w != null || ob != null) mt.Contents = Wrap(mt.Contents, w, ob);
                            if (s.ChRotation) mt.Rotation = s.Rotation * Math.PI / 180;
                            ml.MText = mt;
                        }
                        n++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n{n}개 문자 특성을 바꿨습니다.");
        }
    }
}

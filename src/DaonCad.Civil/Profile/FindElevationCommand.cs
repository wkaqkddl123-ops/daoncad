using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.FindElevationCommand))]

namespace DaonCad.Civil
{
    public enum ElevationFindMode
    {
        [Label("거리/측점 입력 또는 점 지정")] Input,
        [Label("엑셀 측점 목록")] ExcelList,
        [Label("입력 간격마다")] Interval,
    }

    public sealed class FindElevationSettings : ProfileBaseSettings
    {
        // ── 왼쪽: 설정 ───────────────────────────────────────
        [Setting("머리말", "설정", Tip = "도면에 표기할 때만. 예: FH= → FH=100.000")]
        public string Prefix { get; set; } = "FH=";

        [Setting("엑셀 시트 선택 기능 사용", "설정", Tip = "열려 있는 엑셀 시트 목록에서 골라 연결 (해제하면 마지막 활성 시트)")]
        public bool UseSheetSelect { get; set; } = true;

        [Setting("찾은 값 평면 선형에 표기", "설정")]
        public bool OnAlignment { get; set; }

        [Setting("문자 각도", "설정", EnableIf = "OnAlignment")]
        public MarkTextDir AlignTextDir { get; set; } = MarkTextDir.Along;

        [Setting("점 표기", "설정", EnableIf = "OnAlignment")]
        public bool AlignPoint { get; set; } = true;

        [Setting("선 표기", "설정", EnableIf = "OnAlignment")]
        public bool AlignLine { get; set; }

        [Setting("선 길이 (평면)", "설정", EnableIf = "OnAlignment,AlignLine")]
        public double AlignLineLength { get; set; } = 3;

        // ── 오른쪽: 찾기 설정 ────────────────────────────────
        [Setting("찾는 방법", "찾기 설정", Column = 1, Radio = true)]
        public ElevationFindMode Mode { get; set; } = ElevationFindMode.Input;

        [Setting("입력·점 지정 결과: 도면", "찾기 설정", Column = 1, EnableIf = "Mode=Input")]
        public bool InputToDrawing { get; set; } = true;

        [Setting("입력·점 지정 결과: 명령창", "찾기 설정", Column = 1, EnableIf = "Mode=Input")]
        public bool InputToCommandLine { get; set; } = true;

        [Setting("엑셀 측점 목록 결과: 도면", "찾기 설정", Column = 1, EnableIf = "Mode=ExcelList")]
        public bool ListToDrawing { get; set; } = true;

        [Setting("엑셀 측점 목록 결과: 엑셀 (측점 옆 셀)", "찾기 설정", Column = 1, EnableIf = "Mode=ExcelList")]
        public bool ListToExcel { get; set; } = true;

        [Setting("간격 거리", "찾기 설정", Column = 1, EnableIf = "Mode=Interval")]
        public double Interval { get; set; } = 5;

        [Setting("간격 결과: 도면", "찾기 설정", Column = 1, EnableIf = "Mode=Interval")]
        public bool IntervalToDrawing { get; set; } = true;

        [Setting("간격 결과: 엑셀", "찾기 설정", Column = 1, EnableIf = "Mode=Interval")]
        public bool IntervalToExcel { get; set; }

        [Setting("레이어", "도면 표기할 때 설정", Column = 1, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "EL";

        [Setting("문자 글꼴 (문자 스타일)", "도면 표기할 때 설정", Column = 1, Pick = PickKind.TextStyle, Tip = "비우면 현재 문자 스타일")]
        public string TextStyle { get; set; } = "";

        [Setting("문자 높이", "도면 표기할 때 설정", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2;

        [Setting("선 길이", "도면 표기할 때 설정", Column = 1)]
        public double LineLength { get; set; } = 10;

        /// <summary>지금 찾는 방법의 결과 대상</summary>
        public bool ToDrawing => Mode == ElevationFindMode.Input ? InputToDrawing : Mode == ElevationFindMode.ExcelList ? ListToDrawing : IntervalToDrawing;
        public bool ToCommandLine => Mode == ElevationFindMode.Input ? InputToCommandLine : true;
        public bool ToExcel => Mode == ElevationFindMode.ExcelList ? ListToExcel : Mode == ElevationFindMode.Interval && IntervalToExcel;
    }

    /// <summary>PFE 종단 계획고 찾기 — 종단 계획선에서 원하는 측점의 계획고를 찾아 도면/명령창/엑셀에 표기</summary>
    public sealed class FindElevationCommand
    {
        private const string Code = "PFE";

        [CommandMethod("DAONCAD", Code, CommandFlags.Modal)]
        public void Run()
        {
            var s = SettingsStore.Load<FindElevationSettings>(Code);
            if (SettingsDialog.Show(Code, "종단 계획고 찾기", "종단 계획선에서 원하는 측점의 계획고를 찾습니다.", s,
                    new[] { new DialogAction("go", "찾기") }) == null) return;

            var planId = Acad.PickCurve("종단 계획선 선택: ");
            if (planId.IsNull) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var plan = (Curve)tr.GetObject(planId, OpenMode.ForRead);
                var frame = s.NewFrame(CurveTools.MinX(plan));
                if (!frame.AskElReference()) return;

                var align = s.OnAlignment ? PlanAlignment.Pick(tr, s.StartDist()) : null;
                if (s.ToDrawing || align != null) Acad.EnsureLayer(tr, s.Layer, 2);
                Acad.UseTextStyle(tr, s.TextStyle);

                var finder = new Finder(s, plan, frame, align, tr);
                switch (s.Mode)
                {
                    case ElevationFindMode.Input: finder.InputLoop(); break;
                    case ElevationFindMode.ExcelList: finder.FromExcelList(); break;
                    case ElevationFindMode.Interval: finder.ByInterval(); break;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
        }

        private sealed class Finder
        {
            private readonly FindElevationSettings _s;
            private readonly Curve _plan;
            private readonly ProfileFrame _f;
            private readonly PlanAlignment _align;
            private readonly Transaction _tr;

            public Finder(FindElevationSettings s, Curve plan, ProfileFrame f, PlanAlignment align, Transaction tr)
            {
                _s = s; _plan = plan; _f = f; _align = align; _tr = tr;
            }

            /// <summary>누가거리의 계획고. 계획선 범위 밖이면 null.</summary>
            private double? ElAt(double sta)
            {
                var y = CurveTools.YAtX(_plan, _f.X(sta));
                return y.HasValue ? _f.El(y.Value) : (double?)null;
            }

            private string ElText(double el) => _s.Prefix + Acad.Fmt(el, _s.Decimals);

            private void Report(double sta, double el, bool toDrawing)
            {
                if (_s.ToCommandLine)
                    Acad.Write($"\n{_s.Sta(sta)} = {Acad.Fmt(el, _s.Decimals)}");
                if (toDrawing)
                    ProfileDraw.Marker(_tr, new Point3d(_f.X(sta), _f.Y(el), 0), _s.LineLength, _s.Sta(sta), ElText(el), _s.TextHeight, _s.Layer);
                _align?.Mark(_tr, sta, ElText(el), _s);
            }

            public void InputLoop()
            {
                while (true)
                {
                    var (pt, text) = Acad.GetPointOrText("계획고를 찾을 거리/측점 입력 또는 점 지정 (끝내려면 엔터): ");
                    double sta;
                    if (pt.HasValue) sta = _f.Sta(pt.Value.X);
                    else if (text != null)
                    {
                        var v = _s.ParseSta(text);
                        if (v == null) { Acad.Write("\n거리 또는 측점 형식(0+000)으로 입력하세요."); continue; }
                        sta = v.Value;
                    }
                    else break;

                    var el = ElAt(sta);
                    if (el == null) { Acad.Write($"\n{_s.Sta(sta)} 은(는) 계획선 범위 밖입니다."); continue; }
                    Report(sta, el.Value, _s.ToDrawing);
                    Acad.Db.TransactionManager.QueueForGraphicsFlush();
                }
            }

            public void FromExcelList()
            {
                var app = ExcelLink.GetExcel(false);
                if (app == null) return;
                if (_s.UseSheetSelect && !ExcelLink.ChooseSheet(app)) return;
                var range = ExcelLink.PickRange(app, "측점(또는 누가거리) 목록 범위를 선택하세요.");
                if (range == null) return;

                var cells = ExcelLink.Values(range);
                int rows = cells.GetLength(0), cols = cells.GetLength(1);
                var outVals = new object[rows, 1];
                int found = 0;
                for (int i = 0; i < rows; i++)
                {
                    var sta = Station.FromCell(cells[i, 0], _s.Kind, _s.NoInterval);
                    if (sta == null) continue;
                    var el = ElAt(sta.Value);
                    if (el == null) { outVals[i, 0] = "범위 밖"; continue; }
                    outVals[i, 0] = Math.Round(el.Value, _s.Decimals);
                    Report(sta.Value, el.Value, _s.ToDrawing);
                    found++;
                }
                if (_s.ToExcel) ExcelLink.Write(range.Offset(0, cols), outVals);
                Acad.Write($"\n{found}개 측점의 계획고를 찾았습니다.");
            }

            public void ByInterval()
            {
                if (_s.Interval <= 0) { Acad.Write("\n찾기 간격을 0보다 크게 입력하세요."); return; }
                double start = _f.Sta(CurveTools.MinX(_plan)), end = _f.Sta(CurveTools.MaxX(_plan));
                var list = new List<(double sta, double el)>();
                foreach (var sta in CurveTools.IntervalStations(start, end, _s.Interval, includeEnds: true))
                {
                    var el = ElAt(sta);
                    if (el == null) continue;
                    list.Add((sta, el.Value));
                    Report(sta, el.Value, _s.ToDrawing);
                }

                if (_s.ToExcel && list.Count > 0)
                {
                    var app = ExcelLink.GetExcel(true);
                    if (app == null) return;
                    if (_s.UseSheetSelect && !ExcelLink.ChooseSheet(app)) return;
                    var cell = ExcelLink.PickRange(app, "측점, 계획고를 기록할 셀을 하나 선택하세요.");
                    if (cell == null) return;
                    var vals = new object[list.Count + 1, 2];
                    vals[0, 0] = "측점"; vals[0, 1] = "계획고";
                    for (int i = 0; i < list.Count; i++)
                    {
                        vals[i + 1, 0] = _s.Sta(list[i].sta, prefix: false);
                        vals[i + 1, 1] = Math.Round(list[i].el, _s.Decimals);
                    }
                    ExcelLink.Write(cell, vals);
                }
                Acad.Write($"\n{list.Count}개 측점의 계획고를 찾았습니다.");
            }
        }
    }

    /// <summary>평면 선형 중심선: 누가거리 위치에 찾은 값을 표기 (점, 수직선, 문자)</summary>
    public sealed class PlanAlignment
    {
        private readonly Curve _c;
        private readonly double _startSta;
        private readonly bool _reversed;

        private PlanAlignment(Curve c, double startSta, bool reversed)
        {
            _c = c; _startSta = startSta; _reversed = reversed;
        }

        /// <summary>선형 중심선 선택 + 진행 방향 확인. 엔터로 건너뛰면 null.</summary>
        public static PlanAlignment Pick(Transaction tr, double startSta)
        {
            var id = Acad.PickCurve("평면 선형 중심선 선택 (없으면 엔터): ", allowNone: true);
            if (id.IsNull) return null;
            var c = (Curve)tr.GetObject(id, OpenMode.ForRead);

            // 시점에 진행 방향 화살표를 잠깐 그려 확인
            var p = c.StartPoint;
            var dir = c.GetFirstDerivative(c.StartParam).GetNormal();
            double len = Math.Max(c.GetDistanceAtParameter(c.EndParam) * 0.05, 1);
            var tip = p + dir * len;
            var side = dir.RotateBy(Math.PI * 0.85, Vector3d.ZAxis) * len * 0.3;
            Acad.Ed.DrawVector(p, tip, 2, true);
            Acad.Ed.DrawVector(tip, tip + side, 2, true);
            Acad.Ed.DrawVector(tip, tip + side.RotateBy(Math.PI * 0.3, Vector3d.ZAxis), 2, true);

            var ok = Acad.AskYesNo("선형 진행 방향이 맞습니까?", true);
            Acad.Ed.Regen();
            if (ok == null) return null;
            return new PlanAlignment(c, startSta, reversed: ok == false);
        }

        public void Mark(Transaction tr, double sta, string text, FindElevationSettings s)
        {
            double total = _c.GetDistanceAtParameter(_c.EndParam);
            double d = sta - _startSta;
            if (d < -1e-6 || d > total + 1e-6) return;
            if (_reversed) d = total - d;
            var p = _c.GetPointAtDist(Math.Max(0, Math.Min(total, d)));
            var dir = _c.GetFirstDerivative(_c.GetParameterAtPoint(p)).GetNormal();
            if (_reversed) dir = -dir;
            var normal = dir.RotateBy(Math.PI / 2, Vector3d.ZAxis);

            if (s.AlignPoint) Acad.Add(tr, new DBPoint(p), s.Layer);
            if (s.AlignLine) Acad.AddLine(tr, p - normal * s.AlignLineLength / 2, p + normal * s.AlignLineLength / 2, s.Layer);

            var textDir = s.AlignTextDir == MarkTextDir.Along ? dir : normal;
            double ang = Math.Atan2(textDir.Y, textDir.X);
            if (ang > Math.PI / 2 || ang <= -Math.PI / 2) ang += Math.PI;
            var off = new Vector3d(-Math.Sin(ang), Math.Cos(ang), 0) * s.TextHeight * 0.5;
            Acad.AddText(tr, p + off, s.TextHeight, text, s.Layer, ang, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
        }
    }
}

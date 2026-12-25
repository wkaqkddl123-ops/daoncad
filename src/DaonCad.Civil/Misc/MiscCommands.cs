using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Alignment;
using DaonCad.Civil.Section;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Misc.MiscCommands))]

namespace DaonCad.Civil.Misc
{
    public enum CdMarkKind
    {
        [Label("원")] Circle,
        [Label("광선 (RAY, 멀리서도 보임)")] Ray,
        [Label("점")] Point,
    }

    public sealed class CdGapSettings
    {
        [Setting("일치 허용 오차 (m)", "검사 기준", Order = -20, Options = "0.001,0.0001,0.01", Tip = "이 거리 이하는 같은 정점으로 간주 (소수 셋째 자리 = 0.001)")]
        public double Eps { get; set; } = 0.001;

        [Setting("이격 검색 반경 (m)", "검사 기준", Order = -20, Tip = "인접 지적선과 이 거리 이내로 떨어진 정점을 찾음 (이보다 멀면 맞닿은 지적이 아님)")]
        public double SearchRadius { get; set; } = 0.5;

        [Setting("특정 레이어 선만 검색 (쉼표, 와일드카드)", "검사 기준", Order = -19, Tip = "예: 지적*,LT-CAD. 비우면 선택한 모든 선. '레이어 가져오기'로 도면에서 집어 옴")]
        public string LayerFilter { get; set; } = "";

        [Setting("이격 정점 검사", "검사 항목", Order = -15)]
        public bool CheckGap { get; set; } = true;

        [Setting("인접 변 위 정점 누락 검사", "검사 항목", Order = -15)]
        public bool CheckNoVertex { get; set; } = true;

        [Setting("표기 객체", "표기", Order = -12, Radio = true)]
        public CdMarkKind Mark { get; set; } = CdMarkKind.Circle;

        [Setting("표시 원 반지름 / 광선 길이 기준", "표기", Order = -10)]
        public double CircleRadius { get; set; } = 1.0;

        [Setting("이격 오류 레이어", "표기", Order = -10, Pick = PickKind.Layer)]
        public string GapLayer { get; set; } = "DC-지적-이격오류";

        [Setting("정점 누락 레이어", "표기", Order = -10, Pick = PickKind.Layer)]
        public string NoVertexLayer { get; set; } = "DC-지적-정점누락";

        [Setting("발견 위치 순회 (N/X)", "표기", Order = -9)]
        public bool ReviewLoop { get; set; }

        [Setting("좌표 목록 CSV 저장", "표기", Order = -9)]
        public bool SaveCsv { get; set; }
    }

    public sealed class AzLineSettings
    {
        [Setting("연속 폴리선으로 그리기", "작도 설정", Order = -20)]
        public bool AsPolyline { get; set; } = true;

        [Setting("방위각·거리 문자 함께 표기", "작도 설정", Order = -20)]
        public bool WriteLabel { get; set; }

        [Setting("방위각 표기 형식", "문자 설정", Order = -15)]
        public AzFormat Format { get; set; } = AzFormat.Dash;

        [Setting("초 소수 자리", "문자 설정", Order = -15)]
        public int SecDecimals { get; set; } = 2;

        [Setting("거리 소수 자리", "문자 설정", Order = -15)]
        public int DistDecimals { get; set; } = 2;

        [Setting("문자 높이", "문자 설정", Order = -15, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.5;

        [Setting("선 레이어", "문자 설정", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-방위각-선";
    }

    public enum AzTxtMode
    {
        [Label("선·폴리선 선택")] SelectCurve,
        [Label("두 점 직접 지정")] TwoPoints,
    }

    public sealed class AzTxtSettings
    {
        [Setting("실행 방식", "실행 설정", Order = -30, Radio = true)]
        public AzTxtMode Mode { get; set; } = AzTxtMode.SelectCurve;

        [Setting("방위각 표기 형식", "표기 형식", Order = -20)]
        public AzFormat Format { get; set; } = AzFormat.Dash;

        [Setting("초 소수 자리", "표기 형식", Order = -20)]
        public int SecDecimals { get; set; } = 2;

        [Setting("도 소수 자리", "표기 형식", Order = -20, EnableIf = "Format=Degree")]
        public int DegDecimals { get; set; } = 4;

        [Setting("거리 함께 표기", "표기 형식", Order = -20)]
        public bool IncludeDistance { get; set; } = true;

        [Setting("거리 소수 자리", "표기 형식", Order = -20, EnableIf = "IncludeDistance")]
        public int DistDecimals { get; set; } = 2;

        [Setting("선 각도에 맞춰 회전", "배치", Order = -10)]
        public bool AlignToLine { get; set; } = true;

        [Setting("문자 높이", "배치", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.5;

        [Setting("문자 레이어", "배치", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-방위각-문자";
    }

    public sealed class AzObsSettings
    {
        [Setting("시계 방향 관측각", "관측 설정", Order = -20, Tip = "해제하면 반시계 방향 관측각")]
        public bool Clockwise { get; set; } = true;

        [Setting("관측점에 원 표시", "관측 설정", Order = -20)]
        public bool DrawCircle { get; set; } = true;

        [Setting("관측각·거리 문자 표기", "관측 설정", Order = -20)]
        public bool WriteLabel { get; set; }

        [Setting("문자 높이", "관측 설정", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.2;

        [Setting("관측선 레이어", "관측 설정", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-관측각-선";
    }

    public sealed class XlItpSettings
    {
        [Setting("자료 원본", "실행 설정", Order = -30, Radio = true)]
        public XsSource Source { get; set; } = XsSource.File;

        [Setting("측점 구분", "측점 설정", Order = -20, Radio = true)]
        public StationKind Kind { get; set; } = StationKind.Sta;

        [Setting("NO 간격 (m)", "측점 설정", Order = -20, EnableIf = "Kind=No")]
        public double NoInterval { get; set; } = 20;

        [Setting("엑셀 시트 선택", "보간 설정", Order = -10, EnableIf = "Source=Excel")]
        public bool ChooseSheet { get; set; }

        [Setting("정체인 행 자동 추가", "보간 설정", Order = -10)]
        public bool AddFullChains { get; set; }

        [Setting("정체인 간격 (m)", "보간 설정", Order = -10, EnableIf = "AddFullChains")]
        public double ChainInterval { get; set; } = 20;

        [Setting("보간값 소수 자리", "보간 설정", Order = -10)]
        public int Decimals { get; set; } = 3;
    }

    public sealed class EpanetSettings
    {
        [Setting("프로젝트 제목", "EPANET 설정", Order = -30)]
        public string Title { get; set; } = "DaonCAD EPANET Network";

        [Setting("절점(Junction) 접두어", "EPANET 설정", Order = -20)]
        public string NodePrefix { get; set; } = "J";

        [Setting("관로(Pipe) 접두어", "EPANET 설정", Order = -20)]
        public string PipePrefix { get; set; } = "P";

        [Setting("관로 번호 인식 문자", "EPANET 설정", Order = -20, Tip = "비우면 문자 내 숫자를 관로 번호로 사용")]
        public string PipeKey { get; set; } = "";

        [Setting("기본 관경 (mm)", "관로 제원", Order = -15, Tip = "주변에 관경 문자가 없는 관로에 적용")]
        public double DefaultDiameter { get; set; } = 150;

        [Setting("Hazen-Williams 조도계수 C", "관로 제원", Order = -15, Options = "100,110,120,130,140,150", Tip = "주철관 100, 덕타일 110, 강관 120, PE/PVC 130")]
        public double Roughness { get; set; } = 110;

        [Setting("절점 결합 허용 오차 (m)", "인식·출력", Order = -10)]
        public double SnapTol { get; set; } = 0.5;

        [Setting("문자 검색 반경 (m)", "인식·출력", Order = -10)]
        public double TextRadius { get; set; } = 5.0;

        [Setting("소수 자리", "인식·출력", Order = -10)]
        public int Decimals { get; set; } = 2;

        [Setting("도면에 절점·관로 ID 표기", "인식·출력", Order = -10)]
        public bool MarkOnDrawing { get; set; } = true;

        [Setting("표기 문자 높이", "인식·출력", Order = -10, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 1.2;

        [Setting("표기 레이어", "인식·출력", Order = -10, Pick = PickKind.Layer)]
        public string Layer { get; set; } = "DC-EPANET";
    }

    public enum DitchKind
    {
        [Label("L형 측구 (L)")] L,
        [Label("U형 측구 (U)")] U,
        [Label("산마루 측구 (F)")] F,
        [Label("V형 측구 (V)")] V,
        [Label("배수관·도수로 (D)")] D,
        [Label("수로관·기타 (W)")] W,
        [Label("사용자 정의")] Custom,
    }

    public sealed class LtDrainSettings
    {
        [Setting("측구 종류", "배수 라인타입", Order = -22, Tip = "형식 문자 앞 글자와 선종류 설명에 쓰인다")]
        public DitchKind Kind { get; set; } = DitchKind.L;

        [Setting("도면 표기 형식 문자", "배수 라인타입", Order = -21, Options = "L,L1,L2,L3,U,U1,U2,F,F1,V,D,W", Tip = "도면에 반복 표시되는 문자 (예: L2-1). 공백만 넣으면 화살표만")]
        public string Code { get; set; } = "L";

        [Setting("사용자 정의 설명", "배수 라인타입", Order = -21, EnableIf = "Kind=Custom", Tip = "선종류 관리자에 보이는 설명 (예: 수로관)")]
        public string Description { get; set; } = "";

        [Setting("흐름 화살표 문자", "배수 라인타입", Order = -20, Options = ",>,>>,->", Tip = "형식 문자 뒤에 붙는 흐름 방향 표시. 비우면 없음")]
        public string Arrow { get; set; } = "";

        [Setting("문자 크기", "배수 라인타입", Order = -20)]
        public double TextSize { get; set; } = 1.2;

        [Setting("반복 간격", "배수 라인타입", Order = -20)]
        public double Spacing { get; set; } = 10.0;

        [Setting("선 축척 (객체 LTSCALE)", "배수 라인타입", Order = -20, Tip = "'축척 가져오기'로 도면 객체의 선종류 축척을 집어 옴")]
        public double Scale { get; set; } = 1.0;

        [Setting("문자 방향 반대로 (R 선종류 적용)", "배수 라인타입", Order = -20, Tip = "정·역방향 두 선종류를 항상 함께 만들고, 체크하면 역방향(R)을 적용")]
        public bool Reverse { get; set; }

        [Setting("같은 이름 선종류가 있으면 새 설정으로 갱신", "배수 라인타입", Order = -19, Tip = "끄면 도면에 이미 있는 정의를 그대로 씀")]
        public bool UpdateExisting { get; set; } = true;

        [Setting("완료 후 창 다시 보이기", "배수 라인타입", Order = -18)]
        public bool Repeat { get; set; }
    }

    public sealed class LtRoadSettings
    {
        [Setting("만들 차선 규격 (도색-빈칸 m, 쉼표)", "도로 차선", Order = -20, Options = "3-5,5-8,8-12,10-10,1.5-1.5,2-2,3-5;5-8;8-12;10-10",
            Tip = "여러 개면 ; 또는 쉼표로. 예: 3-5;5-8;10-10. 적용할 때는 첫 번째 규격을 쓴다")]
        public string Pattern { get; set; } = "3-5";

        [Setting("라인타입 축척 (LTSCALE)", "도로 차선", Order = -20)]
        public double Scale { get; set; } = 1.0;

        [Setting("폴리선 두께 부여 (m, 0=유지)", "도로 차선", Order = -20, Tip = "예: 0.15 = 15cm 차선 폭")]
        public double Width { get; set; } = 0.0;
    }

    /// <summary>
    /// 토목 2차 용지·기타·선종류 명령 8개:
    /// CDGAP, AZLINE, AZTXT, AZOBS, XLITP, EPANET, LTDRAIN, LTROAD.
    /// </summary>
    public sealed class MiscCommands
    {
        // ── CDGAP (지적선 점 이격 검사) ──────────────

        [CommandMethod("DAONCAD", "CDGAP", CommandFlags.Modal)]
        public void CheckCadastralGap()
        {
            const string code = "CDGAP";
            var s = SettingsStore.Load<CdGapSettings>(code);
            while (true)
            {
                var act = SettingsDialog.Show(code, "지적선 점 이격 검사",
                    "지적선 폴리선 정점이 인접 지적선과 미세하게 떨어져 있거나 인접 변에 정점이 누락된 곳을 찾아 표시합니다. 실행 전 중복 객체를 정리하면 좋습니다.", s,
                    new[] { new DialogAction("go", "이격 검사"), new DialogAction("layer", "레이어 가져오기") });
                if (act == null) return;
                if (act != "layer") break;
                var pr = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n검사할 지적선 레이어의 객체 선택: " });
                if (pr.Status != PromptStatus.OK) continue;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var names = pr.Value.GetObjectIds().Select(id => (tr.GetObject(id, OpenMode.ForRead) as Entity)?.Layer).Where(n => n != null).Distinct().ToList();
                    s.LayerFilter = string.Join(",", names);
                }
            }

            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n검사할 지적선(폴리선·선) 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE") }));
            if (r.Status != PromptStatus.OK) return;

            var pats = (s.LayerFilter ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
            var lines = new List<(IList<(double x, double y)> pts, bool closed)>();
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                foreach (var id in r.Value.GetObjectIds())
                {
                    var c = tr.GetObject(id, OpenMode.ForRead) as Curve;
                    if (c == null) continue;
                    if (pats.Count > 0 && !pats.Any(pt => WildMatch(c.Layer, pt))) continue;
                    var v = AlignDraw.Vertices(c).Select(p => (p.X, p.Y)).ToList();
                    if (v.Count >= 2) lines.Add((v, c.Closed));
                }
            }
            if (lines.Count < 2) { Acad.Write(pats.Count > 0 ? "\n지정 레이어의 지적선이 2개 이상 필요합니다." : "\n비교할 지적선이 2개 이상 필요합니다."); return; }

            var issues = CadastralMath.Check(lines, s.Eps, s.SearchRadius)
                .Where(x => (x.issue == CadastralMath.Issue.Gap && s.CheckGap) || (x.issue == CadastralMath.Issue.NoVertex && s.CheckNoVertex)).ToList();
            int gapCnt = 0, noVtxCnt = 0;
            double size = Math.Max(1e-6, s.CircleRadius);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                if (s.CheckGap) Acad.EnsureLayer(tr, s.GapLayer, 1);
                if (s.CheckNoVertex) Acad.EnsureLayer(tr, s.NoVertexLayer, 2);
                if (s.Mark == CdMarkKind.Point) Acad.EnsureVisiblePoints();

                foreach (var (x, y, issue) in issues)
                {
                    string layer = issue == CadastralMath.Issue.Gap ? s.GapLayer : s.NoVertexLayer;
                    var pt = new Point3d(x, y, 0);
                    switch (s.Mark)
                    {
                        case CdMarkKind.Ray: Acad.Add(tr, new Ray { BasePoint = pt, SecondPoint = new Point3d(x + size, y + size, 0) }, layer); break;
                        case CdMarkKind.Point: Acad.Add(tr, new DBPoint(pt), layer); break;
                        default: AlignDraw.Circle(tr, pt, size, layer); break;
                    }
                    if (issue == CadastralMath.Issue.Gap) gapCnt++; else noVtxCnt++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n지적선 검사 완료 (지적선 {lines.Count}개): 이격 오류 {gapCnt}개, 정점 누락 {noVtxCnt}개 발견.");

            if (s.SaveCsv && issues.Count > 0)
            {
                var path = Tables.PickSaveFile("지적선 이격 목록 CSV 저장", "CSV 파일 (*.csv)|*.csv", "지적선이격검사.csv");
                if (!string.IsNullOrEmpty(path))
                {
                    var sb = new StringBuilder("NO,종류,X,Y\r\n");
                    int n = 1;
                    foreach (var (x, y, issue) in issues)
                        sb.Append(n++).Append(',').Append(issue == CadastralMath.Issue.Gap ? "이격" : "정점누락").Append(',')
                          .Append(x.ToString("0.0000", CultureInfo.InvariantCulture)).Append(',').Append(y.ToString("0.0000", CultureInfo.InvariantCulture)).Append("\r\n");
                    File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
                    Acad.Write("\nCSV 저장: " + path);
                }
            }
            if (s.ReviewLoop)
                for (int k = 0; k < issues.Count; k++)
                {
                    var (x, y, issue) = issues[k];
                    double z = Math.Max(size * 10, s.SearchRadius * 20);
                    Acad.ZoomTo(new Extents3d(new Point3d(x - z, y - z, 0), new Point3d(x + z, y + z, 0)));
                    Acad.Write($"\n[{k + 1}/{issues.Count}] {(issue == CadastralMath.Issue.Gap ? "이격" : "정점 누락")} ({x:0.000}, {y:0.000})");
                    if (k < issues.Count - 1 && Acad.AskKeyword("\n[다음(N)/종료(X)] <N>: ", new[] { "N", "X" }, "N") != "N") break;
                }
        }

        private static bool WildMatch(string name, string pattern) =>
            System.Text.RegularExpressions.Regex.IsMatch(name ?? "", "^" + System.Text.RegularExpressions.Regex.Escape(pattern ?? "").Replace("\\*", ".*").Replace("\\?", ".") + "$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        // ── AZLINE (방위각 선 그리기) ─────────────────

        [CommandMethod("DAONCAD", "AZLINE", CommandFlags.Modal)]
        public void DrawAzimuthLine()
        {
            const string code = "AZLINE";
            var s = SettingsStore.Load<AzLineSettings>(code);
            if (SettingsDialog.Show(code, "방위각 선 그리기",
                    "북(Y축) 기준 시계 방향 방위각(도-분-초 또는 도)과 거리를 입력받아 선 또는 폴리선을 그립니다.", s,
                    new[] { new DialogAction("go", "선 그리기") }) == null) return;

            var startPt = Acad.GetPoint("시작점 지정: ");
            if (startPt == null) return;

            var pts = new List<Point2d> { new Point2d(startPt.Value.X, startPt.Value.Y) };
            var cur = startPt.Value;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 3);

                while (true)
                {
                    var azStr = Acad.GetString("방위각 입력 (예: 45-30-00 또는 45.5, 끝내려면 엔터): ");
                    if (string.IsNullOrWhiteSpace(azStr)) break;
                    var az = AzMath.ParseDms(azStr);
                    if (az == null) { Acad.Write("\n방위각 형식이 올바르지 않습니다."); continue; }

                    var dist = Acad.GetDouble("거리 입력: ", 10.0);
                    if (dist == null || dist.Value <= 0) break;

                    double rad = AzMath.ToCadAngle(az.Value);
                    var next = new Point3d(cur.X + dist.Value * Math.Cos(rad), cur.Y + dist.Value * Math.Sin(rad), 0);
                    pts.Add(new Point2d(next.X, next.Y));

                    if (!s.AsPolyline)
                        Acad.AddLine(tr, cur, next, s.Layer);

                    if (s.WriteLabel)
                    {
                        var mid = new Point3d((cur.X + next.X) / 2, (cur.Y + next.Y) / 2, 0);
                        string txt = $"{AzMath.Format(az.Value, s.Format, s.SecDecimals, 4)} L={Acad.Fmt(dist.Value, s.DistDecimals)}";
                        Acad.AddText(tr, mid, s.TextHeight, txt, s.Layer, ReadableAngle(rad), TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    }
                    cur = next;
                }

                if (s.AsPolyline && pts.Count >= 2)
                    Acad.AddPolyline(tr, pts, s.Layer);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            if (pts.Count >= 2) Acad.Write($"\n방위각 선 {pts.Count - 1}구간 작성 완료.");
        }

        // ── AZTXT (방위각 문자 쓰기) ──────────────────

        [CommandMethod("DAONCAD", "AZTXT", CommandFlags.Modal)]
        public void WriteAzimuthText()
        {
            const string code = "AZTXT";
            var s = SettingsStore.Load<AzTxtSettings>(code);
            if (SettingsDialog.Show(code, "방위각 문자 쓰기",
                    "선·폴리선 각 구간 또는 지정한 두 점의 방위각과 거리를 문자로 표기합니다.", s,
                    new[] { new DialogAction("go", "문자 쓰기") }) == null) return;

            int count = 0;
            if (s.Mode == AzTxtMode.TwoPoints)
            {
                while (true)
                {
                    var p1 = Acad.GetPoint("첫 번째 점 지정 (끝내려면 엔터): ");
                    if (p1 == null) break;
                    var p2 = Acad.GetPoint("두 번째 점 지정: ");
                    if (p2 == null) break;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    {
                        Acad.UseTextStyle(tr, null);
                        Acad.EnsureLayer(tr, s.Layer, 2);
                        AddAzSegmentLabel(tr, p1.Value, p2.Value, s);
                        global::DaonCad.Core.AnnotationFont.Commit(tr);
                    }
                    count++;
                }
            }
            else
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n방위각을 표기할 선·폴리선 선택: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE") }));
                if (r.Status != PromptStatus.OK) return;

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.UseTextStyle(tr, null);
                    Acad.EnsureLayer(tr, s.Layer, 2);
                    foreach (var id in r.Value.GetObjectIds())
                    {
                        var c = tr.GetObject(id, OpenMode.ForRead) as Curve;
                        if (c == null) continue;
                        var v = AlignDraw.Vertices(c);
                        for (int i = 0; i + 1 < v.Count; i++)
                        {
                            AddAzSegmentLabel(tr, new Point3d(v[i].X, v[i].Y, 0), new Point3d(v[i + 1].X, v[i + 1].Y, 0), s);
                            count++;
                        }
                    }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
            }
            if (count > 0) Acad.Write($"\n방위각 문자 {count}개소 표기 완료.");
        }

        private static void AddAzSegmentLabel(Transaction tr, Point3d a, Point3d b, AzTxtSettings s)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y, len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1e-6) return;
            double az = AzMath.Azimuth(dx, dy);
            string txt = AzMath.Format(az, s.Format, s.SecDecimals, s.DegDecimals);
            if (s.IncludeDistance) txt += $" (L={Acad.Fmt(len, s.DistDecimals)}m)";
            double ang = s.AlignToLine ? ReadableAngle(Math.Atan2(dy, dx)) : 0;
            var mid = new Point3d((a.X + b.X) / 2, (a.Y + b.Y) / 2, 0);
            Acad.AddText(tr, mid, s.TextHeight, txt, s.Layer, ang, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
        }

        private static double ReadableAngle(double rad)
        {
            while (rad > Math.PI) rad -= 2 * Math.PI;
            while (rad <= -Math.PI) rad += 2 * Math.PI;
            if (rad > Math.PI / 2) rad -= Math.PI;
            else if (rad <= -Math.PI / 2) rad += Math.PI;
            return rad;
        }

        // ── AZOBS (관측각으로 그리기) ─────────────────

        [CommandMethod("DAONCAD", "AZOBS", CommandFlags.Modal)]
        public void DrawObservedAngle()
        {
            const string code = "AZOBS";
            var s = SettingsStore.Load<AzObsSettings>(code);
            if (SettingsDialog.Show(code, "관측각으로 그리기",
                    "기계점과 후시점 기준선에서 관측각(시계/반시계 방향)과 거리를 입력받아 관측선을 작도합니다.", s,
                    new[] { new DialogAction("go", "관측선 그리기") }) == null) return;

            var stn = Acad.GetPoint("기계점(관측 기준점) 지정: ");
            if (stn == null) return;
            var bs = Acad.GetPoint("후시점(기준 방향점) 지정: ");
            if (bs == null) return;

            double backAz = AzMath.Azimuth(bs.Value.X - stn.Value.X, bs.Value.Y - stn.Value.Y);
            int count = 0;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.UseTextStyle(tr, null);
                Acad.EnsureLayer(tr, s.Layer, 4);

                while (true)
                {
                    var angStr = Acad.GetString("관측각 입력 (도-분-초 또는 도, 끝내려면 엔터): ");
                    if (string.IsNullOrWhiteSpace(angStr)) break;
                    var ang = AzMath.ParseDms(angStr);
                    if (ang == null) { Acad.Write("\n각도 형식이 올바르지 않습니다."); continue; }

                    var dist = Acad.GetDouble("관측 거리 입력: ", 10.0);
                    if (dist == null || dist.Value <= 0) break;

                    double obsAz = AzMath.Observe(backAz, ang.Value, s.Clockwise);
                    double rad = AzMath.ToCadAngle(obsAz);
                    var target = new Point3d(stn.Value.X + dist.Value * Math.Cos(rad), stn.Value.Y + dist.Value * Math.Sin(rad), 0);

                    Acad.AddLine(tr, stn.Value, target, s.Layer);
                    if (s.DrawCircle)
                        AlignDraw.Circle(tr, target, Math.Max(0.2, s.TextHeight * 0.3), s.Layer);
                    if (s.WriteLabel)
                    {
                        var mid = new Point3d((stn.Value.X + target.X) / 2, (stn.Value.Y + target.Y) / 2, 0);
                        Acad.AddText(tr, mid, s.TextHeight, $"{AzMath.Format(ang.Value, AzFormat.Dash, 1, 2)} L={Acad.Fmt(dist.Value, 2)}",
                            s.Layer, ReadableAngle(rad), TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    }
                    count++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            if (count > 0) Acad.Write($"\n관측선 {count}개 작성 완료.");
        }

        // ── XLITP (거리별 엑셀 데이터 보간) ──────────

        [CommandMethod("DAONCAD", "XLITP", CommandFlags.Modal)]
        public void InterpolateData()
        {
            const string code = "XLITP";
            var s = SettingsStore.Load<XlItpSettings>(code);
            if (SettingsDialog.Show(code, "거리별 엑셀 데이터 보간",
                    "첫 열의 측점(거리)에 비례하여 비어 있는 수치 셀들을 선형 보간하고, 필요 시 정체인 행을 자동 삽입합니다.", s,
                    new[] { new DialogAction("go", "데이터 보간") }) == null) return;

            if (s.Decimals < 0 || s.Decimals > 12 ||
                s.AddFullChains && (!XsMath.Finite(s.ChainInterval) || s.ChainInterval <= 0) ||
                s.Kind == StationKind.No && (!XsMath.Finite(s.NoInterval) || s.NoInterval <= 0))
            { Acad.Write("\n소수 자리(0~12)와 측점·정체인 간격(양수)을 확인하세요."); return; }
            var staList = new List<double>();
            var valRows = new List<double?[]>();
            int colCount = 0;

            if (s.Source == XsSource.File)
            {
                var path = Acad.PickFile("보간할 CSV 파일 선택 (첫 열=측점, 이후 열=값)", "CSV 파일 (*.csv;*.txt)|*.csv;*.txt|모든 파일 (*.*)|*.*");
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                foreach (var r in XsData.ReadCsv(path))
                {
                    if (r.Length < 2) continue;
                    var sta = XsMath.StaFromText(r[0], s.Kind, s.NoInterval);
                    if (sta == null) continue;
                    int cols = r.Length - 1;
                    colCount = Math.Max(colCount, cols);
                    var vals = new double?[cols];
                    for (int c = 0; c < cols; c++)
                        if (double.TryParse(r[c + 1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
                            vals[c] = v;
                    staList.Add(sta.Value);
                    valRows.Add(vals);
                }
            }
            else
            {
                var app = ExcelLink.GetExcel(false);
                if (app == null) return;
                if (s.ChooseSheet && !ExcelLink.ChooseSheet(app)) return;
                var range = ExcelLink.PickRange(app, "첫 열이 측점(거리)이고 오른쪽이 보간할 값인 범위를 선택하세요.", true);
                if (range == null) return;
                object[,] v = ExcelLink.Values(range);
                int rows = v.GetLength(0), cols = v.GetLength(1) - 1;
                if (cols < 1) return;
                colCount = cols;
                for (int r = 0; r < rows; r++)
                {
                    var sta = XsMath.StaFromText(Convert.ToString(v[r, 0], CultureInfo.InvariantCulture), s.Kind, s.NoInterval);
                    if (sta == null) continue;
                    var arr = new double?[cols];
                    for (int c = 0; c < cols; c++)
                        if (double.TryParse(Convert.ToString(v[r, c + 1], CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                            arr[c] = d;
                    staList.Add(sta.Value);
                    valRows.Add(arr);
                }
            }

            if (staList.Count < 2) { Acad.Write("\n보간할 측점 행이 2개 이상 필요합니다."); return; }
            List<double> outSta;
            List<double?[]> outVals;
            try { (outSta, outVals) = XsMath.FillGaps(staList, valRows, s.AddFullChains ? s.ChainInterval : 0); }
            catch (ArgumentException err) { Acad.Write("\n" + err.Message); return; }

            if (s.Source == XsSource.File)
            {
                var savePath = Tables.PickSaveFile("보간 결과 CSV 저장", "CSV 파일 (*.csv)|*.csv", "보간결과.csv");
                if (string.IsNullOrEmpty(savePath)) return;
                var sb = new StringBuilder();
                for (int i = 0; i < outSta.Count; i++)
                {
                    sb.Append(Station.Format(outSta[i], s.Kind, s.NoInterval, 2, true));
                    for (int c = 0; c < colCount; c++)
                        sb.Append(',').Append(outVals[i].Length > c && outVals[i][c].HasValue ? Acad.Fmt(outVals[i][c].Value, s.Decimals) : "");
                    sb.Append("\r\n");
                }
                File.WriteAllText(savePath, sb.ToString(), new UTF8Encoding(true));
                Acad.Write($"\n보간 결과 ({outSta.Count}행) 저장: {savePath}");
            }
            else
            {
                var header = new List<string> { "측점" };
                for (int c = 0; c < colCount; c++) header.Add($"값{c + 1}");
                var objRows = new List<object[]>();
                for (int i = 0; i < outSta.Count; i++)
                {
                    var row = new object[colCount + 1];
                    row[0] = Station.Format(outSta[i], s.Kind, s.NoInterval, 2, true);
                    for (int c = 0; c < colCount; c++)
                        if (outVals[i].Length > c && outVals[i][c].HasValue)
                            row[c + 1] = Math.Round(outVals[i][c].Value, s.Decimals);
                    objRows.Add(row);
                }
                Tables.ToExcel(header, objRows);
            }
        }

        // ── EPANET (EPANET 기본 데이터 만들기) ───────

        [CommandMethod("DAONCAD", "EPANET", CommandFlags.Modal)]
        public void ExportEpanetInp()
        {
            const string code = "EPANET";
            var s = SettingsStore.Load<EpanetSettings>(code);
            if (SettingsDialog.Show(code, "EPANET 기본 데이터 만들기",
                    "상수관망 선·폴리선과 관경·관로번호 문자를 인식하여 EPANET 입력 파일(*.inp)을 생성합니다.", s,
                    new[] { new DialogAction("go", "INP 생성") }) == null) return;

            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n관로 선·폴리선 및 관경·번호 문자 선택: " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE,TEXT,MTEXT") }));
            if (r.Status != PromptStatus.OK) return;

            var nodes = new List<(string id, double x, double y)>();
            var pipes = new List<EpanetMath.Pipe>();

            string FindOrAddNode(double x, double y)
            {
                for (int i = 0; i < nodes.Count; i++)
                {
                    double dx = nodes[i].x - x, dy = nodes[i].y - y;
                    if (dx * dx + dy * dy <= s.SnapTol * s.SnapTol) return nodes[i].id;
                }
                string id = s.NodePrefix + (nodes.Count + 1);
                nodes.Add((id, x, y));
                return id;
            }

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var texts = new List<(Point3d pt, string str)>();
                var curves = new List<Curve>();
                foreach (var id in r.Value.GetObjectIds())
                {
                    var e = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (e is Curve c && !(c is Circle)) curves.Add(c);
                    else if (e is DBText dt) texts.Add((dt.Position, dt.TextString));
                    else if (e is MText mt) texts.Add((mt.Location, mt.Text));
                }

                foreach (var c in curves)
                {
                    var v = AlignDraw.Vertices(c);
                    if (v.Count < 2) continue;
                    string n1 = FindOrAddNode(v[0].X, v[0].Y);
                    string n2 = FindOrAddNode(v[v.Count - 1].X, v[v.Count - 1].Y);
                    double len = c.GetDistanceAtParameter(c.EndParam);
                    var mid = c.GetPointAtDist(len / 2);

                    double dia = s.DefaultDiameter;
                    string pid = null;
                    foreach (var t in texts.OrderBy(x => x.pt.DistanceTo(mid)))
                    {
                        if (c.GetClosestPointTo(t.pt, false).DistanceTo(t.pt) > s.TextRadius) continue;
                        var d = EpanetMath.Diameter(t.str);
                        if (d != null) dia = d.Value;
                        if (pid == null) pid = EpanetMath.PipeId(t.str, s.PipeKey);
                    }
                    if (string.IsNullOrEmpty(pid)) pid = s.PipePrefix + (pipes.Count + 1);

                    var pipe = new EpanetMath.Pipe
                    {
                        Id = pid, From = n1, To = n2, Length = len, Diameter = dia,
                        SourceHandle = c.Handle.ToString(),
                        Vertices = v.Skip(1).Take(Math.Max(0, v.Count - 2)).Select(p => (p.X, p.Y)).ToList(),
                    };
                    pipes.Add(pipe);
                }

                if (s.MarkOnDrawing && pipes.Count > 0)
                {
                    Acad.UseTextStyle(tr, null);
                    Acad.EnsureLayer(tr, s.Layer, 3);
                    foreach (var n in nodes)
                    {
                        AlignDraw.Circle(tr, new Point3d(n.x, n.y, 0), s.TextHeight * 0.4, s.Layer);
                        Acad.AddText(tr, new Point3d(n.x + s.TextHeight * 0.5, n.y + s.TextHeight * 0.5, 0), s.TextHeight, n.id, s.Layer, 0);
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            if (pipes.Count == 0) { Acad.Write("\n선택된 관로 선이 없습니다."); return; }
            var savePath = Tables.PickSaveFile("EPANET INP 파일 저장", "EPANET 입력 파일 (*.inp)|*.inp", "network.inp");
            if (string.IsNullOrEmpty(savePath)) return;

            string inp = EpanetMath.Build(s.Title, nodes, pipes, s.Roughness, s.Decimals);
            File.WriteAllText(savePath, inp, new UTF8Encoding(false));
            string mapPath = Path.ChangeExtension(savePath, ".daon.csv");
            var map = new StringBuilder("EPANET_PIPE_ID,CAD_HANDLE,FROM_NODE,TO_NODE,LENGTH_M,DIAMETER_MM\r\n");
            foreach (var pipe in pipes)
                map.Append(pipe.Id).Append(',').Append(pipe.SourceHandle).Append(',').Append(pipe.From).Append(',').Append(pipe.To).Append(',')
                    .Append(pipe.Length.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(pipe.Diameter.ToString("R", CultureInfo.InvariantCulture)).Append("\r\n");
            File.WriteAllText(mapPath, map.ToString(), new UTF8Encoding(true));
            string nodeMapPath = Path.ChangeExtension(savePath, ".daon-nodes.csv");
            var nodeMap = new StringBuilder("EPANET_NODE_ID,X,Y\r\n");
            foreach (var node in nodes) nodeMap.Append(node.id).Append(',').Append(node.x.ToString("R", CultureInfo.InvariantCulture)).Append(',').Append(node.y.ToString("R", CultureInfo.InvariantCulture)).Append("\r\n");
            File.WriteAllText(nodeMapPath, nodeMap.ToString(), new UTF8Encoding(true));
            Acad.Write($"\nEPANET 파일 생성 완료 (절점 {nodes.Count}개, 관로 {pipes.Count}개): {savePath}\nCAD 관로 연결표: {mapPath}\nCAD 절점 연결표: {nodeMapPath}");
        }

        // ── LTDRAIN (배수 라인타입) ───────────────────

        /// <summary>선종류 이름에 못 쓰는 문자를 _ 로</summary>
        internal static string SafeLinetypeName(string s)
        {
            var sb = new StringBuilder();
            foreach (var ch in s ?? "") sb.Append("<>/\\\":;?*|,=`".IndexOf(ch) >= 0 || char.IsWhiteSpace(ch) ? '_' : ch);
            return sb.ToString();
        }

        /// <summary>배수 선종류 한 개를 만들거나 갱신. 문자 폭만큼 빈칸을 두고 문자를 가운데 놓는다.</summary>
        private static ObjectId EnsureDrainLinetype(Transaction tr, LinetypeTable ltTable, string name, string text, string desc, LtDrainSettings s, bool reverse)
        {
            bool exists = ltTable.Has(name);
            if (exists && !s.UpdateExisting) return ltTable[name];
            LinetypeTableRecord ltr;
            if (exists) ltr = (LinetypeTableRecord)tr.GetObject(ltTable[name], OpenMode.ForWrite);
            else { ltr = new LinetypeTableRecord { Name = name }; }
            double size = Math.Max(0.1, s.TextSize);
            double textW = Math.Max(1, text.Length) * size * 0.85;
            double margin = size * 0.4;
            double gap = textW + 2 * margin;
            double dash = Math.Max(size, Math.Max(2.0, s.Spacing) - gap);
            ltr.AsciiDescription = desc;
            ltr.PatternLength = dash + gap;
            ltr.NumDashes = 2;
            ltr.SetDashLengthAt(0, dash);
            ltr.SetDashLengthAt(1, -gap);
            ltr.SetShapeStyleAt(1, Acad.Db.Textstyle);
            ltr.SetShapeNumberAt(1, 0);
            ltr.SetShapeScaleAt(1, size);
            ltr.SetShapeRotationAt(1, reverse ? Math.PI : 0);
            // 문자 기준점: 정방향 = 빈칸 시작(뒤로 margin), 역방향 = 180° 돌았으므로 빈칸 끝 쪽에서 시작
            ltr.SetShapeOffsetAt(1, reverse ? new Vector2d(-margin, size * 0.5) : new Vector2d(-gap + margin, -size * 0.5));
            ltr.SetTextAt(1, text);
            if (!exists)
            {
                var id = ltTable.Add(ltr);
                tr.AddNewlyCreatedDBObject(ltr, true);
                return id;
            }
            return ltr.ObjectId;
        }

        [CommandMethod("DAONCAD", "LTDRAIN", CommandFlags.Modal)]
        public void ApplyDrainLinetype()
        {
            const string code = "LTDRAIN";
            var s = SettingsStore.Load<LtDrainSettings>(code);
            while (true)
            {
                var act = SettingsDialog.Show(code, "배수 라인타입",
                    "측구·배수관 표시용 문자 선종류(L, L1, U, F …, 흐름 화살표)를 정·역방향 두 개로 만들어 선택한 선에 적용합니다.", s,
                    new[] { new DialogAction("go", "라인타입 적용"), new DialogAction("scale", "축척 가져오기") });
                if (act == null) return;
                if (act == "scale")
                {
                    var pe = Acad.Ed.GetEntity("\n선종류 축척을 가져올 객체 선택: ");
                    if (pe.Status == PromptStatus.OK)
                        using (var tr0 = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                            if (tr0.GetObject(pe.ObjectId, OpenMode.ForRead) is Entity e0) { s.Scale = e0.LinetypeScale; Acad.Write($"\n선 축척 {s.Scale:0.###}"); }
                    continue;
                }

                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n배수 라인타입을 적용할 선·폴리선·원·호 선택: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE,ARC,CIRCLE,SPLINE,ELLIPSE") }));
                if (r.Status != PromptStatus.OK) return;
                var rev = Acad.AskYesNo("\n문자 방향을 반대로 바꾸시겠습니까?", s.Reverse);
                if (rev == null) return;
                s.Reverse = rev.Value;
                SettingsStore.Save(code, s);

                string sym = string.IsNullOrEmpty(s.Code) ? "L" : s.Code;
                string arrow = (s.Arrow ?? "").Trim();
                string text = (sym.Trim().Length == 0 ? sym : sym.Trim()) + (arrow.Length > 0 ? (sym.Trim().Length > 0 ? " " : "") + arrow : "");
                string baseName = "DAON_DRAIN_" + SafeLinetypeName(sym.Trim().Length == 0 ? "ARROW" + sym.Length : sym.Trim()) + (arrow.Length > 0 ? "_A" : "");
                string desc = s.Kind == DitchKind.Custom && !string.IsNullOrWhiteSpace(s.Description) ? s.Description : LabelAttribute.Of(s.Kind) + " " + sym.Trim();

                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var ltTable = (LinetypeTable)tr.GetObject(Acad.Db.LinetypeTableId, OpenMode.ForWrite);
                    var fwd = EnsureDrainLinetype(tr, ltTable, baseName, text, desc + " ->", s, false);
                    var bwd = EnsureDrainLinetype(tr, ltTable, baseName + "_R", text, desc + " <- (R)", s, true);
                    var ltId = s.Reverse ? bwd : fwd;

                    int cnt = 0;
                    foreach (var id in r.Value.GetObjectIds())
                        if (tr.GetObject(id, OpenMode.ForWrite) is Entity ent)
                        {
                            ent.LinetypeId = ltId;
                            ent.LinetypeScale = Math.Max(0.01, s.Scale);
                            if (ent is Polyline pl) pl.Plinegen = true;   // 꼭짓점마다 패턴이 끊기지 않게
                            cnt++;
                        }
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                    Acad.Write($"\n배수 라인타입 '{baseName}' / '{baseName}_R' 생성, {(s.Reverse ? baseName + "_R" : baseName)} 를 {cnt}개 객체에 적용.");
                }
                if (!s.Repeat) return;
            }
        }

        // ── LTROAD (도로 차선 라인타입) ─────────────

        /// <summary>"3-5;5-8, 10-10" → (도색, 빈칸) 목록. 잘못된 항목은 건너뜀</summary>
        public static List<(double dash, double gap)> ParseLanePatterns(string s)
        {
            var list = new List<(double, double)>();
            foreach (var item in (s ?? "").Split(new[] { ';', ',', '/', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = item.Split('-');
                if (parts.Length == 2 &&
                    double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d > 0 &&
                    double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var g) && g > 0 &&
                    !list.Contains((d, g)))
                    list.Add((d, g));
            }
            return list;
        }

        [CommandMethod("DAONCAD", "LTROAD", CommandFlags.Modal)]
        public void ApplyRoadLaneLinetype()
        {
            const string code = "LTROAD";
            var s = SettingsStore.Load<LtRoadSettings>(code);
            var act = SettingsDialog.Show(code, "도로 차선 라인타입",
                    "교통노면표시 점선 차선 규격(3-5, 5-8, 8-12, 10-10 등) 선종류를 한 번에 여러 개 만들고, 원하면 선택한 선에 첫 번째 규격을 적용합니다.", s,
                    new[] { new DialogAction("go", "만들고 선에 적용"), new DialogAction("load", "선종류만 만들기") });
            if (act == null) return;
            var pats = ParseLanePatterns(s.Pattern);
            if (pats.Count == 0) { pats.Add((3.0, 5.0)); Acad.Write("\n차선 규격을 읽지 못해 3-5 를 씁니다."); }

            SelectionSet ss = null;
            if (act == "go")
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n도로 차선 라인타입을 적용할 선·폴리선 선택: " },
                    new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE,ARC,SPLINE") }));
                if (r.Status != PromptStatus.OK) return;
                ss = r.Value;
            }

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ltTable = (LinetypeTable)tr.GetObject(Acad.Db.LinetypeTableId, OpenMode.ForRead);
                var made = new List<string>();
                ObjectId first = ObjectId.Null;
                foreach (var (dash, gap) in pats)
                {
                    string ltName = $"DAON_ROAD_{dash.ToString(CultureInfo.InvariantCulture).Replace('.', '_')}_{gap.ToString(CultureInfo.InvariantCulture).Replace('.', '_')}";
                    ObjectId ltId;
                    if (!ltTable.Has(ltName))
                    {
                        if (!ltTable.IsWriteEnabled) ltTable.UpgradeOpen();
                        var ltr = new LinetypeTableRecord
                        {
                            Name = ltName,
                            AsciiDescription = $"차선 도색 {dash}m - 빈칸 {gap}m",
                            PatternLength = dash + gap,
                            NumDashes = 2,
                        };
                        ltr.SetDashLengthAt(0, dash);
                        ltr.SetDashLengthAt(1, -gap);
                        ltId = ltTable.Add(ltr);
                        tr.AddNewlyCreatedDBObject(ltr, true);
                        made.Add(ltName);
                    }
                    else ltId = ltTable[ltName];
                    if (first.IsNull) first = ltId;
                }

                int cnt = 0;
                if (ss != null)
                    foreach (var id in ss.GetObjectIds())
                        if (tr.GetObject(id, OpenMode.ForWrite) is Entity ent)
                        {
                            ent.LinetypeId = first;
                            ent.LinetypeScale = Math.Max(0.01, s.Scale);
                            if (ent is Polyline pl) { pl.Plinegen = true; if (s.Width > 0) pl.ConstantWidth = s.Width; }
                            cnt++;
                        }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n차선 선종류 {pats.Count}종 준비 (새로 만듦 {made.Count}: {string.Join(", ", made)})" + (ss != null ? $", 첫 규격을 {cnt}개 객체에 적용." : "."));
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.ImportCommands))]

namespace DaonCad.Civil.Survey
{
    public sealed class PointCloudSettings : PointFilterSettings
    {
        [Setting("지면 점(분류 2)만 가져오기", "점군", Order = -10, Tip = "Pix4D·Metashape 등에서 지면 분류를 한 LAS일 때")]
        public bool GroundOnly { get; set; }

        [Setting("점 그리기 (Z값 포함)", "도면 표기", Order = 30)]
        public bool DrawPoints { get; set; } = true;

        [Setting("점 모양 보이게 설정 (PDMODE)", "도면 표기", Order = 30, EnableIf = "DrawPoints")]
        public bool PointStyle { get; set; } = true;

        [Setting("표고(Z) 문자 쓰기", "도면 표기", Order = 30)]
        public bool DrawZText { get; set; }

        [Setting("표고 소수 자리", "도면 표기", Order = 30, EnableIf = "DrawZText")]
        public int ZDecimals { get; set; } = 2;

        [Setting("문자 높이", "도면 표기", Order = 30, EnableIf = "DrawZText")]
        public double TextHeight { get; set; } = 0.5;

        [Setting("점 레이어", "도면 표기", Order = 30)]
        public string PointLayer { get; set; } = "DC-측량-점군";

        [Setting("표고 문자 레이어", "도면 표기", Order = 30, EnableIf = "DrawZText")]
        public string ZLayer { get; set; } = "DC-측량-점군표고";

        [Setting("가져온 뒤 그 범위로 화면 맞추기", "도면 표기", Order = 30)]
        public bool ZoomAfter { get; set; } = true;

        public PointCloudSettings()
        {
            Thin = ThinMode.Grid;
            CellSize = 1.0;
            Pick = GridPick.Lowest;
            ExcludeZeroZ = true;
        }
    }

    /// <summary>
    /// SVI 좌표 불러오기 (CSV·TXT·엑셀) — 토털스테이션, GNSS, 드론 점 내보내기 등 좌표 목록.
    /// SVL 점군 불러오기 (LAS) — 드론 사진측량·LiDAR 점군, 격자 간소화 / 지면 점만.
    /// </summary>
    public sealed class ImportCommands
    {
        [CommandMethod("DAONCAD", "SVI", CommandFlags.Modal)]
        public void ImportCoordinates()
        {
            const string code = "SVI";
            var s = SettingsStore.Load<CoordImportSettings>(code);
            string info = null;
            while (true)
            {
                var key = SettingsDialog.Show(code, "좌표 불러오기", "엑셀이나 CSV·TXT 파일의 좌표 목록으로 점, 문자, Z값, 연결선, 심볼 블록을 그립니다.", s,
                    new[] { new DialogAction("go", "불러오기"), new DialogAction("SYMMAP", "엑셀에서 심볼 목록 등록") }, info);
                if (key == null) return;
                if (key == "go") break;
                info = RegisterSymbolMap(s);
                SettingsStore.Save(code, s);
            }

            var reader = new TextPointReader(s.Layout, s.Delimiter, s.CustomDelimiter, s.UseSymbols);
            IEnumerable<SurveyPoint> points;
            string label;

            if (s.Source == CoordSource.File)
            {
                var path = Acad.PickFile("좌표 파일 선택", "좌표 파일 (*.csv;*.txt;*.xyz;*.pts;*.asc)|*.csv;*.txt;*.xyz;*.pts;*.asc|모든 파일 (*.*)|*.*");
                if (string.IsNullOrEmpty(path)) return;
                if (!File.Exists(path)) { Acad.Write("\n파일이 없습니다: " + path); return; }
                points = reader.ReadFile(path);
                label = Path.GetFileName(path);
            }
            else
            {
                var app = ExcelLink.GetExcel(false);
                if (app == null) return;
                var range = ExcelLink.PickRange(app, "좌표 목록 범위를 선택하세요 (머리글 포함 가능).", s.MinimizeExcel);
                if (range == null) return;
                object[,] v = ExcelLink.Values(range);
                var rows = new List<string[]>();
                for (int i = 0; i < v.GetLength(0); i++)
                {
                    var row = new string[v.GetLength(1)];
                    for (int j = 0; j < row.Length; j++) row[j] = Convert.ToString(v[i, j], System.Globalization.CultureInfo.InvariantCulture) ?? "";
                    rows.Add(row);
                }
                points = reader.ReadRows(rows);
                label = "엑셀 범위";
            }

            if (s.SwapXY) points = points.Select(p => { var x = p.X; p.X = p.Y; p.Y = x; return p; });
            if (!PointFilter.AskClip(s, out var clip)) return;

            List<SurveyPoint> pts;
            try { pts = PointFilter.Apply(s, points, clip, null, label); }
            catch (IOException ex) { Acad.Write("\n파일을 읽지 못했습니다: " + ex.Message); return; }
            if (pts == null || pts.Count == 0) return;

            bool hasZ = s.Layout == ColumnLayout.XYZ || s.Layout == ColumnLayout.NXYZ || s.Layout == ColumnLayout.NXYZT || s.Layout == ColumnLayout.NCodeXYZ
                || (s.Layout == ColumnLayout.Auto && reader.DetectedLayout != null && reader.DetectedLayout.Contains("Z"))
                || (s.Layout == ColumnLayout.Auto && reader.DetectedLayout == "머리글 이름" && pts.Any(p => Math.Abs(p.Z) > 1e-9));
            var drawer = new CoordDrawer(s, hasZ);
            drawer.Draw(pts);

            PointFilter.Summary(pts);
            Acad.Write($"\n열 구성: {reader.DetectedLayout ?? "-"}" + (reader.Skipped > 0 ? $", 좌표가 아닌 줄 {reader.Skipped}개 건너뜀" : "")
                + (drawer.Lines > 0 ? $", 연결선 {drawer.Lines}개" : "") + (drawer.Symbols > 0 ? $", 심볼 {drawer.Symbols}개" : ""));
            if (s.ZoomAfter) PointFilter.ZoomTo(pts);
        }

        /// <summary>엑셀의 [코드, 블록 이름] 두 열을 심볼 목록으로 등록</summary>
        private static string RegisterSymbolMap(CoordImportSettings s)
        {
            var app = ExcelLink.GetExcel(false);
            if (app == null) return "엑셀 파일을 먼저 열어 주세요.";
            var range = ExcelLink.PickRange(app, "코드와 블록 이름이 있는 셀 범위를 선택하세요 (2열).", s.MinimizeExcel);
            if (range == null) return null;
            object[,] v = ExcelLink.Values(range);
            if (v.GetLength(1) < 2) return "코드, 블록 이름 두 열을 선택해야 합니다.";
            var pairs = new List<string>();
            for (int i = 0; i < v.GetLength(0); i++)
            {
                var c = Convert.ToString(v[i, 0], System.Globalization.CultureInfo.InvariantCulture)?.Trim();
                var b = Convert.ToString(v[i, 1], System.Globalization.CultureInfo.InvariantCulture)?.Trim();
                if (!string.IsNullOrEmpty(c) && !string.IsNullOrEmpty(b)) pairs.Add(c + "=" + b);
            }
            s.SymbolMap = string.Join("; ", pairs);
            s.UseSymbols = true;
            return $"심볼 {pairs.Count}개 등록: " + string.Join(", ", pairs.Take(6)) + (pairs.Count > 6 ? " …" : "");
        }

        [CommandMethod("DAONCAD", "SVL", CommandFlags.Modal)]
        public void ImportPointCloud()
        {
            const string code = "SVL";
            var s = SettingsStore.Load<PointCloudSettings>(code);
            if (SettingsDialog.Show(code, "점군 불러오기 (LAS)", "드론 사진측량·LiDAR 점군을 격자로 줄여 점으로 가져옵니다.", s,
                    new[] { new DialogAction("go", "불러오기") }) == null) return;

            var path = Acad.PickFile("LAS 점군 선택", "LAS 점군 (*.las)|*.las|모든 파일 (*.*)|*.*");
            if (string.IsNullOrEmpty(path)) return;
            if (path.EndsWith(".laz", StringComparison.OrdinalIgnoreCase))
            {
                Acad.Write("\n압축된 LAZ는 직접 읽지 못합니다. CloudCompare나 LAStools로 LAS로 변환해 주세요.");
                return;
            }
            if (!PointFilter.AskClip(s, out var clip)) return;

            var las = new LasReader();
            List<SurveyPoint> pts;
            try
            {
                Func<SurveyPoint, bool> ground = p => p.Class == 2;
                pts = PointFilter.Apply(s, las.Read(path), clip, s.GroundOnly ? ground : null, Path.GetFileName(path));
            }
            catch (InvalidDataException ex) { Acad.Write("\n" + ex.Message); return; }
            catch (IOException ex) { Acad.Write("\n파일을 읽지 못했습니다: " + ex.Message); return; }
            if (pts == null || pts.Count == 0) return;

            DrawCloud(s, pts);
            PointFilter.Summary(pts);
            Acad.Write($"\nLAS {las.Version}, 파일 안의 점 {las.PointCount:N0}개");
            if (s.ZoomAfter) PointFilter.ZoomTo(pts);
        }

        private static void DrawCloud(PointCloudSettings s, List<SurveyPoint> pts)
        {
            using (var pm = new ProgressMeter())
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                pm.Start("다온CAD 점군 그리는 중");
                pm.SetLimit(pts.Count);
                if (s.DrawPoints) Acad.EnsureLayer(tr, s.PointLayer, 7);
                if (s.DrawZText) Acad.EnsureLayer(tr, s.ZLayer, 3);
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                int i = 0;
                foreach (var p in pts)
                {
                    if (s.DrawPoints)
                    {
                        var e = new DBPoint(new Point3d(p.X, p.Y, p.Z)) { Layer = s.PointLayer };
                        space.AppendEntity(e);
                        global::DaonCad.Core.AnnotationFont.Register(tr, e, true);
                    }
                    if (s.DrawZText)
                    {
                        var t = new DBText { Position = new Point3d(p.X + s.TextHeight * 0.4, p.Y - s.TextHeight * 1.1, 0), Height = s.TextHeight, TextString = Acad.Fmt(p.Z, s.ZDecimals), Layer = s.ZLayer, TextStyleId = Acad.Db.Textstyle };
                        space.AppendEntity(t);
                        global::DaonCad.Core.AnnotationFont.Register(tr, t, true);
                    }
                    if (++i % 1000 == 0) pm.MeterProgress();
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                pm.Stop();
            }
            if (s.DrawPoints && s.PointStyle) Acad.EnsureVisiblePoints();
        }
    }
}

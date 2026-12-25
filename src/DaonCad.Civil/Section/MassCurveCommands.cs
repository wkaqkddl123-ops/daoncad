using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Section.MassCurveCommands))]

namespace DaonCad.Civil.Section
{
    public enum MassInput
    {
        [Label("구간 토량 (㎥)")] Volume,
        [Label("단면적 (㎡, 평균단면법)")] Area,
    }

    /// <summary>토적곡선(유토곡선) 설정</summary>
    public sealed class MassCurveSettings
    {
        [Setting("입력 값", "자료", Radio = true, Tip = "열 순서: 측점, 누가거리(비우면 측점에서), 절토, 성토")]
        public MassInput Input { get; set; } = MassInput.Volume;

        [Setting("측점 구분", "자료", Radio = true, Tip = "누가거리 칸이 비었을 때 측점 문자를 읽는 방식")]
        public StationKind Kind { get; set; } = StationKind.No;

        [Setting("NO 측점 간격 (m)", "자료", EnableIf = "Kind=No")]
        public double NoInterval { get; set; } = 20;

        [Setting("토량변화율 C (다짐률)", "토공 계수", Tip = "순토량 = 절토 − 성토 ÷ C. 보통 토사 0.85~0.90")]
        public double SoilFactorC { get; set; } = 0.90;

        [Setting("도저 운반 한계 거리 (m)", "토공 계수", Tip = "평형점 사이가 이 거리 이하면 도저, 넘으면 덤프트럭")]
        public double DozerHaulDist { get; set; } = 50.0;

        [Setting("가로: 도면 1단위 = m", "도면 배율", Column = 1, Tip = "1 = 1:1 (m 단위 도면)")]
        public double HorizUnit { get; set; } = 1;

        [Setting("세로: 도면 1단위 = ㎥", "도면 배율", Column = 1, Tip = "누가 토량을 그릴 높이 배율")]
        public double VertUnit { get; set; } = 20;

        [Setting("평형점·최대/최소·운반 구간 표시", "도면 배율", Column = 1)]
        public bool MarkPoints { get; set; } = true;

        [Setting("아래에 측점 표 그리기", "도면 배율", Column = 1)]
        public bool DrawTable { get; set; } = true;

        [Setting("곡선 레이어", "레이어", Column = 1, Pick = PickKind.Layer)]
        public string CurveLayer { get; set; } = "DC-토공-유토곡선";

        [Setting("기저선 레이어", "레이어", Column = 1, Pick = PickKind.Layer)]
        public string BaseLayer { get; set; } = "DC-토공-기저선";

        [Setting("표 레이어", "레이어", Column = 1, Pick = PickKind.Layer)]
        public string TableLayer { get; set; } = "DC-토공-표";

        [Setting("문자 크기", "표기", Column = 1, Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2.5;

        [Setting("엑셀로도 내보내기", "표기", Column = 1)]
        public bool ToExcel { get; set; }
    }

    /// <summary>
    /// MASSCURVE 토적곡선(유토곡선)과 운반 구간 — 측점별 절·성토(구간 토량 또는 단면적)를 CSV·엑셀 범위에서 읽어 그린다.
    /// </summary>
    public sealed class MassCurveCommands
    {
        [CommandMethod("DAONCAD", "MASSCURVE", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "DN_MASSCURVE", CommandFlags.Modal)]
        [CommandMethod("DAONCAD", "HAUL", CommandFlags.Modal)]
        public void RunMassCurve()
        {
            const string code = "MASSCURVE";
            var s = SettingsStore.Load<MassCurveSettings>(code);
            string info = "자료 열 순서: 측점, 누가거리, 절토, 성토 (머리글 줄은 자동으로 건너뜀). 단면적 입력이면 평균단면법으로 구간 토량을 계산합니다.";
            List<MassStationData> list = null;
            while (list == null)
            {
                var key = SettingsDialog.Show(code, "토적곡선 (유토곡선)",
                    "측점별 절토·성토로 누가 토량 곡선을 그리고, 평형점과 운반 구간(도저/덤프)을 표시합니다.", s,
                    new[] { new DialogAction("csv", "CSV·텍스트 파일"), new DialogAction("xl", "엑셀 범위 선택"), new DialogAction("sample", "예제 자료로 보기") }, info);
                if (key == null) return;
                SettingsStore.Save(code, s);
                List<(string, string, string, string)> raw;
                switch (key)
                {
                    case "csv": raw = ReadCsv(); break;
                    case "xl": raw = ReadExcel(); break;
                    default: raw = Sample(); break;
                }
                if (raw == null) continue;
                var rows = Parse(raw, s, out int skipped);
                if (rows.Count < 2) { info = $"읽을 수 있는 측점이 2개 미만입니다 (건너뛴 줄 {skipped}). 열 순서를 확인하세요."; continue; }
                list = MassMath.Build(rows, s.SoilFactorC, s.Input == MassInput.Area);
                if (skipped > 0) Acad.Write($"\n숫자가 아닌 줄 {skipped}개는 건너뜀 (머리글 등).");
            }

            var bp = Acad.GetPoint("유토곡선 기준점 (시작 측점, 누가 토량 0) 지정: ");
            if (bp == null) return;
            var basePt = bp.Value;
            double hx = s.HorizUnit > 0 ? s.HorizUnit : 1, vy = s.VertUnit > 0 ? s.VertUnit : 20;
            double d0 = list[0].Distance;
            Point3d P(double dist, double cum) => new Point3d(basePt.X + (dist - d0) / hx, basePt.Y + cum / vy, 0);
            double th = s.TextHeight > 0 ? s.TextHeight : 2.5;
            var balance = MassMath.BalancePoints(list);
            var ext = MassMath.Extremes(list);
            var hauls = MassMath.Hauls(list, s.DozerHaulDist);

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                Acad.EnsureLayer(tr, s.CurveLayer, 3);
                Acad.EnsureLayer(tr, s.BaseLayer, 1);
                Acad.EnsureLayer(tr, s.TableLayer, 7);
                Acad.AddLine(tr, basePt, P(list[list.Count - 1].Distance, 0), s.BaseLayer);
                Acad.AddPolyline(tr, list.Select(x => { var p = P(x.Distance, x.CumVolume); return new Point2d(p.X, p.Y); }).ToList(), s.CurveLayer, 0);

                Acad.AddText(tr, new Point3d(basePt.X, Math.Max(P(d0, ext.max).Y, basePt.Y) + th * 3, 0), th * 1.3,
                    $"토적곡선  C={s.SoilFactorC:0.00}, 도저 {s.DozerHaulDist:0}m, 가로 1단위={hx:0.##}m · 세로 1단위={vy:0.##}㎥", s.TableLayer, 0,
                    TextHorizontalMode.TextLeft, TextVerticalMode.TextBottom);

                if (s.MarkPoints)
                {
                    foreach (var b in balance)
                    {
                        var p = P(b, 0);
                        Acad.Add(tr, new Circle(p, Vector3d.ZAxis, th * 0.4), s.BaseLayer);
                        Acad.AddText(tr, new Point3d(p.X, p.Y - th * 1.2, 0), th * 0.8, $"평형점 {b:0.0}m", s.BaseLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop);
                    }
                    if (ext.max > 0) Acad.AddText(tr, P(ext.maxAt, ext.max) + new Vector3d(0, th * 0.6, 0), th * 0.8, $"최대 {ext.max:N1}㎥", s.CurveLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    if (ext.min < 0) Acad.AddText(tr, P(ext.minAt, ext.min) - new Vector3d(0, th * 0.6, 0), th * 0.8, $"최소 {ext.min:N1}㎥", s.CurveLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextTop);
                    foreach (var h in hauls)
                    {
                        var pm = P((h.from + h.to) / 2, 0);
                        Acad.AddText(tr, new Point3d(pm.X, pm.Y + th * 0.4, 0), th * 0.7, $"{h.equip} {h.length:0}m · {h.volume:N0}㎥", s.CurveLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                    }
                }

                if (s.DrawTable) DrawMassTable(tr, basePt, list, s, P, Math.Min(P(d0, ext.min).Y, basePt.Y), th);
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            double finalNet = list[list.Count - 1].CumVolume;
            string balanceDesc = finalNet > 0 ? $"사토(남는 흙 반출) {finalNet:N1}㎥" : finalNet < 0 ? $"토취(부족한 흙 반입) {-finalNet:N1}㎥" : "토공 균형";
            Acad.Write($"\n토적곡선 완료: 측점 {list.Count}개, 연장 {list[list.Count - 1].Distance - d0:N1}m, 평형점 {balance.Count}곳, 최종 {balanceDesc}.");
            foreach (var h in hauls) Acad.Write($"\n  {h.from:0.0}~{h.to:0.0}m ({h.length:0.0}m) {h.equip} 운반 {h.volume:N1}㎥");

            if (s.ToExcel)
            {
                var header = new[] { "측점", "누가거리(m)", "절토(㎥)", "성토(㎥)", "순토량(㎥)", "누가토량(㎥)" };
                var rows = list.Select(x => new object[] { x.StationName, Math.Round(x.Distance, 3), Math.Round(x.CutVolume, 3), Math.Round(x.FillVolume, 3), Math.Round(x.NetVolume, 3), Math.Round(x.CumVolume, 3) }).ToList();
                rows.Add(new object[] { "합계", "", Math.Round(list.Sum(x => x.CutVolume), 3), Math.Round(list.Sum(x => x.FillVolume), 3), Math.Round(list.Sum(x => x.NetVolume), 3), Math.Round(finalNet, 3) });
                Tables.ToExcel(header, rows);
            }
        }

        private static List<(string sta, double dist, double cut, double fill)> Parse(List<(string, string, string, string)> raw, MassCurveSettings s, out int skipped)
        {
            skipped = 0;
            var r = new List<(string, double, double, double)>();
            double noi = s.NoInterval > 0 ? s.NoInterval : 20;
            foreach (var (sta, dist, cut, fill) in raw)
            {
                double? d = Acad.ParseNumber(dist) ?? Station.Parse(string.IsNullOrWhiteSpace(dist) ? sta : dist, s.Kind, noi);
                double? c = Acad.ParseNumber(cut), f = Acad.ParseNumber(fill);
                if (d == null || (c == null && f == null)) { skipped++; continue; }
                r.Add(((sta ?? "").Trim(), d.Value, c ?? 0, f ?? 0));
            }
            return r;
        }

        private static List<(string, string, string, string)> ReadCsv()
        {
            var path = Acad.PickFile("토적 자료 파일 (측점, 누가거리, 절토, 성토)", "CSV·텍스트 (*.csv;*.txt)|*.csv;*.txt|모든 파일 (*.*)|*.*");
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            var text = global::DaonCad.Civil.Pipe.PipeNetImport.ReadTextAuto(path);
            var list = new List<(string, string, string, string)>();
            foreach (var line in text.Split('\n'))
            {
                var l = line.Trim('\r', ' ');
                if (l.Length == 0 || l.StartsWith("#")) continue;
                var p = l.Split(new[] { ',', '\t', ';' });
                string G(int i) => i < p.Length ? p[i].Trim().Trim('"') : "";
                list.Add((G(0), G(1), G(2), G(3)));
            }
            return list;
        }

        private static List<(string, string, string, string)> ReadExcel()
        {
            if (Acad.IsConsole) { Acad.Write("\n엑셀 범위 선택은 대화형 AutoCAD에서만 됩니다."); return null; }
            try
            {
                var app = ExcelLink.GetExcel(false);
                if (app == null) { Acad.Write("\n열린 엑셀이 없습니다."); return null; }
                var rng = ExcelLink.PickRange(app, "측점, 누가거리, 절토, 성토 4열 범위를 선택하세요", true);
                if (rng == null) return null;
                object[,] v = ExcelLink.Values(rng);
                var list = new List<(string, string, string, string)>();
                string C(int i, int j) => j < v.GetLength(1) ? Convert.ToString(v[i, j], CultureInfo.InvariantCulture) ?? "" : "";
                for (int i = 0; i < v.GetLength(0); i++) list.Add((C(i, 0), C(i, 1), C(i, 2), C(i, 3)));
                return list;
            }
            catch (System.Exception ex) { Acad.Write("\n엑셀을 읽지 못했습니다: " + ex.Message); return null; }
        }

        private static List<(string, string, string, string)> Sample() => new List<(string, string, string, string)>
        {
            ("NO.0", "0", "0", "0"), ("NO.2", "40", "250", "50"), ("NO.4", "80", "520", "30"), ("NO.6", "120", "310", "80"),
            ("NO.8", "160", "80", "240"), ("NO.10", "200", "20", "450"), ("NO.12", "240", "0", "300"),
        };

        private static void DrawMassTable(Transaction tr, Point3d basePt, List<MassStationData> list, MassCurveSettings s, Func<double, double, Point3d> P, double lowY, double th)
        {
            string[] heads = { "측점", "누가거리(m)", "절토(㎥)", "성토(㎥)", "누가토량(㎥)" };
            double rowH = th * 2.2, top = lowY - th * 4;
            double left = basePt.X - th * 9;
            double x1 = P(list[list.Count - 1].Distance, 0).X + th * 4;
            for (int r = 0; r <= heads.Length; r++) Acad.AddLine(tr, new Point3d(left, top - r * rowH, 0), new Point3d(x1, top - r * rowH, 0), s.TableLayer);
            Acad.AddLine(tr, new Point3d(left, top, 0), new Point3d(left, top - heads.Length * rowH, 0), s.TableLayer);
            for (int r = 0; r < heads.Length; r++)
                Acad.AddText(tr, new Point3d(left + th * 0.4, top - (r + 0.5) * rowH, 0), th * 0.8, heads[r], s.TableLayer, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
            double lastX = double.MinValue;
            foreach (var m in list)
            {
                double x = P(m.Distance, 0).X;
                bool crowded = x - lastX < th * 4.5;   // 가까운 측점은 눈금만
                Acad.AddLine(tr, new Point3d(x, basePt.Y, 0), new Point3d(x, crowded ? top : top - heads.Length * rowH, 0), s.TableLayer);
                if (crowded) continue;
                lastX = x;
                var vals = new[] { m.StationName, m.Distance.ToString("0.0", CultureInfo.InvariantCulture), m.CutVolume.ToString("N1", CultureInfo.InvariantCulture),
                    m.FillVolume.ToString("N1", CultureInfo.InvariantCulture), m.CumVolume.ToString("N1", CultureInfo.InvariantCulture) };
                for (int r = 0; r < vals.Length; r++)
                    Acad.AddText(tr, new Point3d(x, top - (r + 0.5) * rowH, 0), th * 0.75, vals[r], s.TableLayer, 0, TextHorizontalMode.TextCenter, TextVerticalMode.TextVerticalMid);
            }
        }
    }
}

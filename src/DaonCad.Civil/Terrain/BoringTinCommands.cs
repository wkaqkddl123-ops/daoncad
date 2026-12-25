using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Terrain.BoringTinCommands))]

namespace DaonCad.Civil.Terrain
{
    /// <summary>시추공(보링) 한 곳의 지층 정보 (보링삼각망·지층 TIN 구성용).</summary>
    public sealed class BoringProfile
    {
        public string Name = "BH-1";
        public double X, Y;
        public double GroundEl;
        public double SoilDepth, WeatheredDepth, SoftRockDepth, HardRockDepth;

        public double WeatheredTopEl => GroundEl - SoilDepth;          // 풍화암 상단 (토사 아래)
        public double SoftRockTopEl => WeatheredTopEl - WeatheredDepth; // 연암 상단
        public double HardRockTopEl => SoftRockTopEl - SoftRockDepth;    // 경암 상단
    }

    /// <summary>보링으로 구성한 한 지층면(상단 고도면).</summary>
    public sealed class BoringLayerTin
    {
        public string LayerName;      // 지표면 / 풍화암 상단 / 연암 상단 / 경암 상단
        public short AciColor;
        public Tin Tin;
        public double TotalArea3D;
        public Func<BoringProfile, double> ZOf;
    }

    /// <summary>
    /// 여러 시추공의 각 지층 경계면 고도를 TIN으로 구성해 지형분석에 쓰는 순수 엔진.
    /// AutoCAD 비의존이라 단위 테스트에서 그대로 검증한다.
    /// </summary>
    public static class BoringMeshBuilder
    {
        private static double TriArea3D(double[] ax, double[] ay, double[] az, int a, int b, int c)
        {
            double ux = ax[b] - ax[a], uy = ay[b] - ay[a], uz = az[b] - az[a];
            double vx = ax[c] - ax[a], vy = ay[c] - ay[a], vz = az[c] - az[a];
            double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            return Math.Sqrt(nx * nx + ny * ny + nz * nz) / 2.0;
        }

        /// <summary>
        /// 시추공들로 지층별 상단 고도면(지표/풍화암/연암/경암)을 구성한다.
        /// </summary>
        public static List<BoringLayerTin> Build(IReadOnlyList<BoringProfile> holes)
        {
            var defs = new[]
            {
                new { Name = "지표면",       Z = new Func<BoringProfile, double>(b => b.GroundEl),      Color = (short)3 },
                new { Name = "풍화암 상단",  Z = new Func<BoringProfile, double>(b => b.WeatheredTopEl), Color = (short)2 },
                new { Name = "연암 상단",    Z = new Func<BoringProfile, double>(b => b.SoftRockTopEl),  Color = (short)30 },
                new { Name = "경암 상단",    Z = new Func<BoringProfile, double>(b => b.HardRockTopEl),  Color = (short)1 },
            };

            var layers = new List<BoringLayerTin>();
            foreach (var d in defs)
            {
                var pts = new List<(double x, double y, double z)>();
                foreach (var h in holes) pts.Add((h.X, h.Y, d.Z(h)));
                if (pts.Count < 3) continue;

                var tin = Tin.Build(pts);
                if (tin.TriangleCount == 0) continue;

                double area = 0.0;
                // Tin 좌표는 첫 점 기준 상대좌표 → 절대 좌표 복원
                double ox = tin.OriginX, oy = tin.OriginY;
                var ax = new double[tin.PointCount]; var ay = new double[tin.PointCount]; var az = new double[tin.PointCount];
                for (int i = 0; i < tin.PointCount; i++) { ax[i] = tin.X[i] + ox; ay[i] = tin.Y[i] + oy; az[i] = tin.Z[i]; }
                for (int t = 0; t < tin.TriangleCount; t++)
                {
                    int ia = tin.Triangles[3 * t], ib = tin.Triangles[3 * t + 1], ic = tin.Triangles[3 * t + 2];
                    area += TriArea3D(ax, ay, az, ia, ib, ic);
                }

                layers.Add(new BoringLayerTin { LayerName = d.Name, AciColor = d.Color, Tin = tin, TotalArea3D = area, ZOf = d.Z });
            }
            return layers;
        }

        /// <summary>시추 CSV 파싱. 열: 시추명, X, Y, 지반고, 토사두께, 풍화암두께, 연암두께, 경암두께.</summary>
        public static List<BoringProfile> ParseCsv(string path)
        {
            var list = new List<BoringProfile>();
            // 엑셀 CSV(CP949)·UTF-8 모두 — 인코딩 자동 판별
            foreach (var raw in global::DaonCad.Civil.Pipe.PipeNetImport.ReadTextAuto(path).Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#") || line.StartsWith("시추")) continue;
                var p = line.Split(',', '\t');
                if (p.Length < 7) continue;
                double G(string s, double dflt) { double r; return double.TryParse(s.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out r) ? r : dflt; }
                list.Add(new BoringProfile
                {
                    Name = p[0].Trim(),
                    X = G(p[1], 0), Y = G(p[2], 0), GroundEl = G(p[3], 0),
                    SoilDepth = G(p[4], 0), WeatheredDepth = G(p[5], 0), SoftRockDepth = G(p[6], 0),
                    HardRockDepth = p.Length > 7 ? G(p[7], 0) : 0
                });
            }
            return list;
        }
    }

    public sealed class BorTinSettings
    {
        [Setting("지표면", "그릴 지층면", Column = 0)]
        public bool DrawGround { get; set; } = true;

        [Setting("풍화암 상단", "그릴 지층면", Column = 0)]
        public bool DrawWeathered { get; set; } = true;

        [Setting("연암 상단", "그릴 지층면", Column = 0)]
        public bool DrawSoftRock { get; set; } = true;

        [Setting("경암 상단", "그릴 지층면", Column = 0)]
        public bool DrawHardRock { get; set; } = true;

        [Setting("레이어 머리말", "표시", Column = 1, Tip = "레이어 = 머리말 + 지층 이름")]
        public string LayerPrefix { get; set; } = "DC-보링-";

        [Setting("시추공 위치·이름 표시", "표시", Column = 1)]
        public bool MarkHoles { get; set; } = true;

        [Setting("문자 높이", "표시", Column = 1, EnableIf = "MarkHoles", Pick = PickKind.TextHeight)]
        public double TextHeight { get; set; } = 2.0;

        [Setting("그린 후 맨 뒤로 보내기", "표시", Column = 1)]
        public bool SendToBack { get; set; } = true;
    }

    /// <summary>
    /// BORTIN: 시추공 데이터를 지층별 TIN(삼각망)으로 구성해 3D 지층면과 면적을 산출한다.
    /// 기존 ROCKLINE(시추 주상도·암반선)과 데이터 모델을 공유하며, 여기서는 지층 고도면을 TIN으로 만든다.
    /// </summary>
    public sealed class BoringTinCommands
    {
        [CommandMethod("DAONCAD", "BORTIN", CommandFlags.Modal)]
        public void Run()
        {
            const string code = "BORTIN";
            var s = SettingsStore.Load<BorTinSettings>(code);
            if (SettingsDialog.Show(code, "보링삼각망", "시추공 CSV(시추명, X, Y, 지반고, 토사·풍화암·연암·경암 두께)로 지층별 상단 고도면을 3D면 삼각망으로 그립니다.\n엑셀에서 저장한 CSV(한글)도 그대로 읽습니다.", s,
                    new[] { new DialogAction("go", "CSV 파일 선택") }) == null) return;
            var path = Acad.PickFile("시추 CSV 선택", "CSV·텍스트 (*.csv;*.txt)|*.csv;*.txt|모든 파일 (*.*)|*.*");
            if (string.IsNullOrWhiteSpace(path)) return;

            List<BoringProfile> holes;
            try { holes = BoringMeshBuilder.ParseCsv(path); }
            catch (System.Exception ex) { Acad.Write("\nCSV를 읽지 못했습니다: " + ex.Message); return; }
            if (holes.Count < 3) { Acad.Write($"\n유효한 시추공이 3개 이상 필요합니다 (읽은 시추공 {holes.Count}개)."); return; }
            var same = holes.GroupBy(h => (Math.Round(h.X, 3), Math.Round(h.Y, 3))).Where(g => g.Count() > 1).ToList();
            if (same.Count > 0) Acad.Write($"\n같은 위치 시추공 {same.Count}곳 — 처음 것만 씁니다: " + string.Join(", ", same.Take(5).Select(g => string.Join("/", g.Select(h => h.Name)))));

            var want = new Dictionary<string, bool> { ["지표면"] = s.DrawGround, ["풍화암 상단"] = s.DrawWeathered, ["연암 상단"] = s.DrawSoftRock, ["경암 상단"] = s.DrawHardRock };
            var layers = BoringMeshBuilder.Build(holes).Where(L => !want.TryGetValue(L.LayerName, out var w) || w).ToList();
            if (layers.Count == 0) { Acad.Write("\n그릴 지층면이 없습니다 (설정에서 하나 이상 고르거나, 시추공이 한 직선 위에 있는지 확인)."); return; }

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var ids = new List<ObjectId>();
                foreach (var L in layers)
                {
                    string ln = (s.LayerPrefix ?? "") + L.LayerName;
                    Acad.EnsureLayer(tr, ln, L.AciColor);
                    var tin = L.Tin;
                    foreach (var (a, b, c) in tin.Faces())
                    {
                        Point3d P(int i) => new Point3d(tin.X[i] + tin.OriginX, tin.Y[i] + tin.OriginY, tin.Z[i]);
                        ids.Add(Acad.Add(tr, new Face(P(a), P(b), P(c), P(c), true, true, true, true), ln));
                    }
                }
                if (s.SendToBack) TinCommands.SendToBack(tr, ids);
                if (s.MarkHoles)
                {
                    string lp = (s.LayerPrefix ?? "") + "위치";
                    Acad.EnsureLayer(tr, lp, 7);
                    double th = s.TextHeight > 0 ? s.TextHeight : 2.0;
                    foreach (var h in holes)
                    {
                        Acad.Add(tr, new DBPoint(new Point3d(h.X, h.Y, h.GroundEl)), lp);
                        Acad.AddText(tr, new Point3d(h.X + th * 0.6, h.Y, h.GroundEl), th, h.Name, lp, 0, TextHorizontalMode.TextLeft, TextVerticalMode.TextVerticalMid);
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n보링삼각망: 시추 {holes.Count}개 → 지층면 {layers.Count}개");
            foreach (var L in layers)
                Acad.Write($"\n  {L.LayerName}: 3D 면적 {L.TotalArea3D:N1}㎡, 삼각형 {L.Tin.AliveCount}개 (레이어 {(s.LayerPrefix ?? "") + L.LayerName})");
        }
    }
}

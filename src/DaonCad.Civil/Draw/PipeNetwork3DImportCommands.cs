using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Civil.Pipe;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Draw.PipeNetwork3DImportCommands))]

namespace DaonCad.Civil.Draw
{
    /// <summary>
    /// PIPENET3DIMPORT: CSV/Excel의 관로 ID·맨홀·관저고로 평면 관로를 일괄 3D 관망으로 만든다.
    /// 계산·검증은 <see cref="PipeNetImport"/>(순수 엔진)가 하고, 여기서는 도면 읽기·쓰기만 한다.
    /// </summary>
    public sealed class PipeNetwork3DImportCommands
    {
        /// <summary>true이면 직선 관로를 3D Solid 원통으로 생성 (false=3D Polyline/Line).</summary>
        public static bool UseSolidPipes = false;

        private const string LayerPipe = "DC-관망-3D";
        private const string LayerMh = "DC-관망-3D-맨홀";
        private const string LayerLabel = "DC-관망-3D-라벨";

        [CommandMethod("DAONCAD", "PIPENET3DIMPORT", CommandFlags.Modal | CommandFlags.UsePickSet)]
        public void Import()
        {
            var path = Acad.PickFile("관망 3D 자료 (CSV/Excel)", "관망 자료 (*.csv;*.txt;*.tsv;*.xlsx)|*.csv;*.txt;*.tsv;*.xlsx|모든 파일 (*.*)|*.*");
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;

            PipeImportResult res;
            try { res = PipeNetImport.Parse(PipeNetImport.ReadTable(path)); }
            catch (System.Exception ex) { Acad.Write("\n파일을 읽지 못했습니다: " + ex.Message); return; }

            if (res.HasFatal)
            {
                foreach (var i in res.Issues) Acad.Write("\n[" + i.Kind + "] " + i.Message);
                Acad.Write("\n필수 열: " + string.Join(", ", PipeNetImport.Required) + " (한글 별칭: 관로ID, 시점맨홀, 종점맨홀, 시점관저고, 종점관저고)");
                return;
            }
            Acad.Write("\n파일에서 관로 " + res.Pipes.Count + "개, 맨홀 " + res.Manholes.Count + "개를 읽었습니다.");
            if (res.Pipes.Count == 0) { WriteReport(path, res); return; }

            var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n매칭할 평면 관로 선택 (Enter = 도면 전체 선·폴리선): " },
                new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE") }));
            ObjectId[] ids;
            if (sel.Status == PromptStatus.OK) ids = sel.Value.GetObjectIds();
            else if (sel.Status == PromptStatus.Error || sel.Status == PromptStatus.None)
            {
                var all = Acad.Ed.SelectAll(new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "LINE,LWPOLYLINE,POLYLINE") }));
                if (all.Status != PromptStatus.OK) { Acad.Write("\n도면에 선·폴리선이 없습니다."); return; }
                ids = all.Value.GetObjectIds();
            }
            else return;

            var labelTol = Acad.GetDouble("\n라벨 문자로 매칭할 때 관로 중앙에서 찾을 거리 <5.0>: ", 5.0, false) ?? 5.0;
            var textH = Acad.GetDouble("\n라벨 문자 높이 <1.0>: ", 1.0, false) ?? 1.0;

            int pipesMade = 0, mhMade = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                // 1) 후보 수집
                var curves = new Dictionary<string, Curve>(StringComparer.OrdinalIgnoreCase);
                var cands = new List<PipeCandidate>();
                var texts = CollectTexts(tr);
                foreach (var id in ids)
                {
                    if (!(tr.GetObject(id, OpenMode.ForRead) is Curve c)) continue;
                    if (c.Layer == LayerPipe) continue;   // 이전에 만든 3D 관로는 제외
                    var h = c.Handle.ToString();
                    curves[h] = c;
                    cands.Add(new PipeCandidate { Handle = h, Layer = c.Layer, XDataPipeId = ReadPipeId(c), LabelText = NearestText(texts, Mid(c), labelTol) });
                }

                // 2) 매칭
                var match = PipeNetImport.Match(res, cands);

                Acad.EnsureLayer(tr, LayerPipe, 4);
                Acad.EnsureLayer(tr, LayerMh, 2);
                Acad.EnsureLayer(tr, LayerLabel, 7);
                EnsureRegApp(tr);
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);

                // 3) 관로 3D 생성 (방향은 이미 놓인 맨홀 위치로 보정)
                var mhPos = new Dictionary<string, Point2d>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in res.Pipes)
                {
                    if (!match.TryGetValue(p.PipeId, out var handle)) continue;
                    var c = curves[handle];
                    var a = new Point2d(c.StartPoint.X, c.StartPoint.Y);
                    var b = new Point2d(c.EndPoint.X, c.EndPoint.Y);
                    bool flip = false;
                    if (mhPos.TryGetValue(p.StartMh, out var known)) flip = known.GetDistanceTo(b) < known.GetDistanceTo(a);
                    else if (mhPos.TryGetValue(p.EndMh, out var knownEnd)) flip = knownEnd.GetDistanceTo(a) < knownEnd.GetDistanceTo(b);
                    if (flip) { var t = a; a = b; b = t; }
                    if (!mhPos.ContainsKey(p.StartMh)) mhPos[p.StartMh] = a;
                    if (!mhPos.ContainsKey(p.EndMh)) mhPos[p.EndMh] = b;

                    var planLen = PlanLength(c);
                    PipeNetImport.CheckSlope(res, p, planLen);

                    var ent = Build3dPipe(c, flip, p.StartInvert, p.EndInvert, planLen, UseSolidPipes, p.DiameterMm);
                    ent.Layer = LayerPipe;
                    ent.ColorIndex = PipeNetImport.ColorFor(p.DiameterMm);
                    ent.LineWeight = ToLineWeight(PipeNetImport.LineWeightFor(p.DiameterMm));
                    space.AppendEntity(ent); global::DaonCad.Core.AnnotationFont.Register(tr, ent, true);
                    ent.XData = PipeXData(p, handle);
                    pipesMade++;

                    var mid = Mid(c);
                    var dir = b - a;
                    var rot = dir.Length > 1e-9 ? Math.Atan2(dir.Y, dir.X) : 0;
                    if (rot > Math.PI / 2 || rot < -Math.PI / 2) rot += Math.PI;    // 거꾸로 읽히지 않게
                    var midZ = (p.StartInvert + p.EndInvert) / 2.0;
                    Acad.AddText(tr, new Point3d(mid.X, mid.Y, midZ), textH, p.PipeId + "  " + PipeNetImport.PipeLabel(p, planLen), LayerLabel, rot,
                        TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                }

                // 4) 맨홀: 지반고~관저고 수직선 + 원 + 라벨
                foreach (var kv in mhPos)
                {
                    if (!res.Manholes.TryGetValue(kv.Key, out var m)) continue;
                    var top = m.Ground ?? m.MaxInvert + 1.0;
                    var pt = kv.Value;
                    var dia = Math.Max(0.9, res.Pipes.Where(x => x.StartMh.Equals(m.Id, StringComparison.OrdinalIgnoreCase) || x.EndMh.Equals(m.Id, StringComparison.OrdinalIgnoreCase))
                        .Select(x => (x.DiameterMm ?? 0) / 1000.0 + 0.6).DefaultIfEmpty(0.9).Max());
                    var shaft = new Line(new Point3d(pt.X, pt.Y, m.Invert), new Point3d(pt.X, pt.Y, top)) { Layer = LayerMh };
                    space.AppendEntity(shaft); global::DaonCad.Core.AnnotationFont.Register(tr, shaft, true);
                    var ring = new Circle(new Point3d(pt.X, pt.Y, top), Vector3d.ZAxis, dia / 2.0) { Layer = LayerMh };
                    space.AppendEntity(ring); global::DaonCad.Core.AnnotationFont.Register(tr, ring, true);
                    var bottom = new Circle(new Point3d(pt.X, pt.Y, m.Invert), Vector3d.ZAxis, dia / 2.0) { Layer = LayerMh };
                    space.AppendEntity(bottom); global::DaonCad.Core.AnnotationFont.Register(tr, bottom, true);
                    shaft.XData = MhXData(m);
                    var lines = PipeNetImport.ManholeLabel(m);
                    for (int i = 0; i < lines.Length; i++)
                        Acad.AddText(tr, new Point3d(pt.X + dia, pt.Y - i * textH * 1.4, top), textH, lines[i], LayerLabel);
                    mhMade++;
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            Acad.Write("\n3D 관로 " + pipesMade + "개, 맨홀 " + mhMade + "개 생성 (레이어 " + LayerPipe + " / " + LayerMh + " / " + LayerLabel + ").");
            WriteReport(path, res);
        }

        private static void WriteReport(string sourcePath, PipeImportResult res)
        {
            int err = res.ErrorCount, warn = res.Issues.Count - err;
            if (res.Issues.Count == 0) { Acad.Write("\n오류·경고 없음."); return; }
            var outPath = Path.Combine(Path.GetDirectoryName(sourcePath) ?? "", Path.GetFileNameWithoutExtension(sourcePath) + "_3D가져오기_오류.csv");
            try
            {
                PipeNetImport.WriteIssueCsv(outPath, res.Issues);
                Acad.Write("\n오류 " + err + "건, 경고 " + warn + "건 → 엑셀용 보고서: " + outPath);
            }
            catch (System.Exception ex)
            {
                Acad.Write("\n보고서를 저장하지 못했습니다 (" + ex.Message + "). 명령창 목록:");
                foreach (var i in res.Issues.Take(50)) Acad.Write("\n  " + i.Row + "행 " + i.PipeId + " [" + i.Kind + "] " + i.Message);
            }
        }

        private static double PlanLength(Curve c)
        {
            // 평면 길이: 정점 Z를 무시
            if (c is Line l) return new Point2d(l.StartPoint.X, l.StartPoint.Y).GetDistanceTo(new Point2d(l.EndPoint.X, l.EndPoint.Y));
            if (c is Polyline pl) return pl.Length;   // LWPOLYLINE은 평면
            double len = 0; Point3d? prev = null;
            if (c is Polyline2d || c is Polyline3d)
            {
                foreach (var v in Vertices(c)) { if (prev.HasValue) len += new Point2d(prev.Value.X, prev.Value.Y).GetDistanceTo(new Point2d(v.X, v.Y)); prev = v; }
                return len;
            }
            return c.GetDistanceAtParameter(c.EndParam) - c.GetDistanceAtParameter(c.StartParam);
        }

        private static List<Point3d> Vertices(Curve c)
        {
            var pts = new List<Point3d>();
            if (c is Line l) { pts.Add(l.StartPoint); pts.Add(l.EndPoint); }
            else if (c is Polyline pl) for (int i = 0; i < pl.NumberOfVertices; i++) pts.Add(pl.GetPoint3dAt(i));
            else if (c is Polyline2d || c is Polyline3d)
            {
                var tr = c.Database.TransactionManager.TopTransaction;
                foreach (ObjectId vid in (System.Collections.IEnumerable)c)
                {
                    var v = tr.GetObject(vid, OpenMode.ForRead);
                    if (v is Vertex2d v2) pts.Add(v2.Position);
                    else if (v is PolylineVertex3d v3) pts.Add(v3.Position);
                }
            }
            else { pts.Add(c.StartPoint); pts.Add(c.EndPoint); }
            return pts;
        }

        /// <summary>평면 정점을 따라 관저고를 길이 비례로 보간한 3D 폴리선.
        /// 직선 2정점이면 3D 선(Solid 모드가 아니면) 또는 3D Solid 원통(UseSolidPipes=true면).</summary>
        private static Entity Build3dPipe(Curve c, bool flip, double zStart, double zEnd, double planLen, bool useSolid, double? diameterMm)
        {
            var pts = Vertices(c);
            if (flip) pts.Reverse();
            if (pts.Count <= 2 && useSolid)
            {
                // 3D Solid 원통: 평면 직선(2정점) 관로만. 축을 p0→p1(관저고로 기울어진) 방향으로 정렬.
                double dia = diameterMm ?? 300;
                double r = dia / 1000.0 / 2.0;
                var p0 = new Point3d(pts[0].X, pts[0].Y, zStart);
                var p1 = new Point3d(pts[pts.Count - 1].X, pts[pts.Count - 1].Y, zEnd);
                var dir = p1 - p0;
                if (dir.Length <= 1e-9) return new Line(p0, p1);
                double len = dir.Length;
                Vector3d zN = dir.GetNormal();
                // 원통축(국부 Z)이 zN을 향하도록 정렬; zN과 거의 평행한 기준축은 피해 X축 기준축을 결정
                Vector3d xN = (Math.Abs(zN.Z) < 0.9)
                    ? Vector3d.ZAxis.CrossProduct(zN).GetNormal()
                    : Vector3d.XAxis.CrossProduct(zN).GetNormal();
                Vector3d yN = zN.CrossProduct(xN).GetNormal();
                var solid = new Solid3d();
                solid.CreateFrustum(len, r, r, r);   // 원통(축=Z·원점 중심) 생성
                solid.TransformBy(Matrix3d.AlignCoordinateSystem(Point3d.Origin, Vector3d.XAxis, Vector3d.YAxis, Vector3d.ZAxis, p0, xN, yN, zN));
                solid.TransformBy(Matrix3d.Displacement(zN * (len / 2.0)));   // 정중앙 배치 → 시점(p0)이 원통 시작이 되도록
                return solid;
            }
            if (pts.Count <= 2)
                return new Line(new Point3d(pts[0].X, pts[0].Y, zStart), new Point3d(pts[pts.Count - 1].X, pts[pts.Count - 1].Y, zEnd));
            var col = new Point3dCollection();
            double run = 0;
            for (int i = 0; i < pts.Count; i++)
            {
                if (i > 0) run += new Point2d(pts[i - 1].X, pts[i - 1].Y).GetDistanceTo(new Point2d(pts[i].X, pts[i].Y));
                var t = planLen > 1e-9 ? run / planLen : 0;
                col.Add(new Point3d(pts[i].X, pts[i].Y, zStart + (zEnd - zStart) * t));
            }
            return new Polyline3d(Poly3dType.SimplePoly, col, false);
        }

        private static Point3d Mid(Curve c)
        {
            try { return c.GetPointAtDist((c.GetDistanceAtParameter(c.EndParam) - c.GetDistanceAtParameter(c.StartParam)) / 2.0); }
            catch { return new Point3d((c.StartPoint.X + c.EndPoint.X) / 2, (c.StartPoint.Y + c.EndPoint.Y) / 2, 0); }
        }

        private static List<(Point2d pt, string text)> CollectTexts(Transaction tr)
        {
            var list = new List<(Point2d, string)>();
            var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
            foreach (ObjectId id in space)
            {
                if (id.ObjectClass.DxfName != "TEXT" && id.ObjectClass.DxfName != "MTEXT") continue;
                var e = tr.GetObject(id, OpenMode.ForRead);
                if (e is DBText t && !string.IsNullOrWhiteSpace(t.TextString)) list.Add((new Point2d(t.Position.X, t.Position.Y), t.TextString.Trim()));
                else if (e is MText m && !string.IsNullOrWhiteSpace(m.Text)) list.Add((new Point2d(m.Location.X, m.Location.Y), m.Text.Trim()));
            }
            return list;
        }

        private static string NearestText(List<(Point2d pt, string text)> texts, Point3d mid, double tol)
        {
            if (tol <= 0 || texts.Count == 0) return null;
            var m = new Point2d(mid.X, mid.Y);
            string best = null; double bd = tol;
            foreach (var t in texts)
            {
                var d = t.pt.GetDistanceTo(m);
                if (d <= bd) { bd = d; best = t.text; }
            }
            return best;
        }

        private static string ReadPipeId(Entity e)
        {
            using (var rb = e.GetXDataForApplication(PipeNetImport.XDataApp))
            {
                if (rb == null) return null;
                foreach (var tv in rb)
                    if (tv.TypeCode == (int)DxfCode.ExtendedDataAsciiString && tv.Value is string s && s.StartsWith("PIPE_ID=", StringComparison.OrdinalIgnoreCase))
                        return s.Substring(8).Trim();
            }
            return null;
        }

        private static void EnsureRegApp(Transaction tr)
        {
            var rat = (RegAppTable)tr.GetObject(Acad.Db.RegAppTableId, OpenMode.ForRead);
            if (rat.Has(PipeNetImport.XDataApp)) return;
            rat.UpgradeOpen();
            var r = new RegAppTableRecord { Name = PipeNetImport.XDataApp };
            rat.Add(r); global::DaonCad.Core.AnnotationFont.Register(tr, r, true);
        }

        private static ResultBuffer PipeXData(PipeRecord p, string sourceHandle)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var rb = new ResultBuffer(new TypedValue((int)DxfCode.ExtendedDataRegAppName, PipeNetImport.XDataApp));
            void S(string k, string v) { if (!string.IsNullOrWhiteSpace(v)) rb.Add(new TypedValue((int)DxfCode.ExtendedDataAsciiString, (k + "=" + v).Length > 250 ? (k + "=" + v).Substring(0, 250) : k + "=" + v)); }
            S("TYPE", "PIPE");
            S("PIPE_ID", p.PipeId); S("START_MH", p.StartMh); S("END_MH", p.EndMh);
            S("START_INVERT", p.StartInvert.ToString("0.###", inv)); S("END_INVERT", p.EndInvert.ToString("0.###", inv));
            if (p.DiameterMm.HasValue) S("DIAMETER_MM", p.DiameterMm.Value.ToString("0.#", inv));
            S("MATERIAL", p.Material);
            if (p.GroundStart.HasValue) S("GROUND_START", p.GroundStart.Value.ToString("0.###", inv));   // 관망 검토(PIPENETREVIEW) 최소 토피 검토용
            if (p.GroundEnd.HasValue) S("GROUND_END", p.GroundEnd.Value.ToString("0.###", inv));
            if (p.Flow.HasValue) S("FLOW", p.Flow.Value.ToString("0.####", inv));
            if (p.Velocity.HasValue) S("VELOCITY", p.Velocity.Value.ToString("0.###", inv));
            S("SOURCE_HANDLE", sourceHandle);
            return rb;
        }

        private static ResultBuffer MhXData(ManholeInfo m)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var rb = new ResultBuffer(new TypedValue((int)DxfCode.ExtendedDataRegAppName, PipeNetImport.XDataApp));
            rb.Add(new TypedValue((int)DxfCode.ExtendedDataAsciiString, "TYPE=MANHOLE"));
            rb.Add(new TypedValue((int)DxfCode.ExtendedDataAsciiString, "MH_ID=" + m.Id));
            if (m.Ground.HasValue) rb.Add(new TypedValue((int)DxfCode.ExtendedDataAsciiString, "GROUND_EL=" + m.Ground.Value.ToString("0.###", inv)));
            rb.Add(new TypedValue((int)DxfCode.ExtendedDataAsciiString, "INVERT_EL=" + m.Invert.ToString("0.###", inv)));
            if (m.Depth.HasValue) rb.Add(new TypedValue((int)DxfCode.ExtendedDataAsciiString, "DEPTH=" + m.Depth.Value.ToString("0.###", inv)));
            return rb;
        }

        private static LineWeight ToLineWeight(int hundredthsMm)
        {
            foreach (LineWeight lw in Enum.GetValues(typeof(LineWeight)))
                if ((int)lw == hundredthsMm) return lw;
            return LineWeight.ByLayer;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace DaonCad.Civil.Survey
{
    /// <summary>SVI: 읽은 좌표로 연결선, 문자, 문자2, Z값, 정점, 심볼 블록을 그린다</summary>
    public sealed class CoordDrawer
    {
        private readonly CoordImportSettings _s;
        private readonly bool _hasZ;
        private Transaction _tr;
        private BlockTableRecord _space;
        private ObjectId _style;
        private double _textRot;
        private Dictionary<string, string> _symbolMap;
        private readonly Dictionary<string, ObjectId> _blocks = new Dictionary<string, ObjectId>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _missingBlocks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public int Lines { get; private set; }
        public int Symbols { get; private set; }

        public CoordDrawer(CoordImportSettings s, bool hasZ)
        {
            _s = s;
            _hasZ = hasZ;
        }

        public void Draw(List<SurveyPoint> pts)
        {
            var s = _s;
            using (var pm = new ProgressMeter())
            using (_tr = Acad.Db.TransactionManager.StartTransaction())
            {
                pm.Start("다온CAD 좌표 그리는 중");
                pm.SetLimit(pts.Count);
                _space = (BlockTableRecord)_tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForWrite);
                _style = TextStyleId(s.TextStyle);
                _textRot = s.RotateTextToView ? -Convert.ToDouble(AcApp.GetSystemVariable("VIEWTWIST")) : 0;
                if (s.UseSymbols) _symbolMap = ParseMap(s.SymbolMap);

                if (s.DrawText) Acad.EnsureLayer(_tr, s.TextLayer, 7);
                if (s.DrawText2) Acad.EnsureLayer(_tr, s.Text2Layer, 7);
                if (s.DrawZ && _hasZ) Acad.EnsureLayer(_tr, s.ZLayer, 3);
                if (s.DrawVertex) Acad.EnsureLayer(_tr, s.VertexLayer, 7);
                if (s.DrawLine) Acad.EnsureLayer(_tr, s.LineLayer, 1);
                if (s.UseSymbols && !s.SymbolUseBlockLayer) Acad.EnsureLayer(_tr, s.SymbolLayer, 7);

                int i = 0;
                foreach (var p in pts)
                {
                    if (s.DrawVertex) Vertex(p);
                    if (s.DrawText && p.Name != null) Text(p, p.Name, s.TextLayer, s.TextColor, s.TextHeight, s.TextAlign, s.TextOffsetX, s.TextOffsetY, s.TextAtZ);
                    if (s.DrawText2 && p.Text2 != null) Text(p, p.Text2, s.Text2Layer, s.Text2Color, s.Text2Height, s.Text2Align, s.Text2OffsetX, s.Text2OffsetY, s.Text2AtZ);
                    if (s.DrawZ && _hasZ) Text(p, s.ZPrefix + Acad.Fmt(p.Z, s.ZDecimals), s.ZLayer, s.ZColor, s.ZHeight, s.ZAlign, s.ZOffsetX, s.ZOffsetY, s.ZTextAtZ);
                    if (s.UseSymbols && p.Code != null) Symbol(p);
                    if (++i % 1000 == 0) pm.MeterProgress();
                }

                if (s.DrawLine) ConnectLines(pts);
                global::DaonCad.Core.AnnotationFont.Commit(_tr);
                pm.Stop();
            }
            if (s.DrawVertex && s.VertexKind == VertexKind.Point && s.PointStyle) Acad.EnsureVisiblePoints();
            if (_missingBlocks.Count > 0)
                Acad.Write("\n찾지 못한 블록: " + string.Join(", ", _missingBlocks));
        }

        // ── 표기 객체 ───────────────────────────────────────

        private void Add(Entity e, string layer, int color)
        {
            e.Layer = layer;
            if (color >= 0 && color != 256) e.Color = Color.FromColorIndex(ColorMethod.ByAci, (short)color);
            _space.AppendEntity(e);
            global::DaonCad.Core.AnnotationFont.Register(_tr, e, true);
        }

        private void Vertex(SurveyPoint p)
        {
            var at = new Point3d(p.X, p.Y, _s.VertexAtZ ? p.Z : 0);
            switch (_s.VertexKind)
            {
                case VertexKind.Point:
                    Add(new DBPoint(at), _s.VertexLayer, _s.VertexColor);
                    break;
                case VertexKind.Circle:
                    Add(new Circle(at, Vector3d.ZAxis, _s.CircleRadius), _s.VertexLayer, _s.VertexColor);
                    break;
                case VertexKind.Block:
                    var id = BlockId(_s.VertexBlock, fromSymbols: false);
                    if (!id.IsNull)
                        Add(new BlockReference(at, id) { ScaleFactors = new Scale3d(_s.VertexBlockScale) }, _s.VertexLayer, _s.VertexColor);
                    break;
            }
        }

        private void Text(SurveyPoint p, string text, string layer, int color, double h, TextAlign align, double dx, double dy, bool atZ)
        {
            var off = new Vector3d(dx, dy, 0).RotateBy(_textRot, Vector3d.ZAxis);
            var pos = new Point3d(p.X, p.Y, atZ ? p.Z : 0) + off;
            var t = new DBText { TextString = text, Height = h, Rotation = _textRot, TextStyleId = _style, Position = pos };
            if (align != TextAlign.Left)
            {
                t.HorizontalMode = align == TextAlign.Center ? TextHorizontalMode.TextCenter : TextHorizontalMode.TextRight;
                t.AlignmentPoint = pos;
            }
            Add(t, layer, color);
            if (align != TextAlign.Left) t.AdjustAlignment(Acad.Db);
        }

        private void Symbol(SurveyPoint p)
        {
            foreach (var code in Split(p.Code, _s.SymbolSeparator))
            {
                var name = _symbolMap.TryGetValue(code, out var n) ? n : code;
                var id = BlockId(name, fromSymbols: true);
                if (id.IsNull) continue;
                var br = new BlockReference(new Point3d(p.X, p.Y, _hasZ ? p.Z : 0), id) { ScaleFactors = new Scale3d(_s.SymbolScale), Rotation = _textRot };
                string layer = _s.SymbolLayer;
                if (_s.SymbolUseBlockLayer && _symbolLayers.TryGetValue(name, out var bl)) layer = bl;
                Add(br, layer, 256);
                Symbols++;
            }
        }

        // ── 연결선 ──────────────────────────────────────────

        private void ConnectLines(List<SurveyPoint> pts)
        {
            var s = _s;
            var usable = pts.Where(p => !(s.UseSymbols && s.SymbolNoConnect && p.Code != null)).ToList();

            if (!s.ConnectByCode)
            {
                if (s.PairLines)
                    for (int i = 0; i + 1 < usable.Count; i += 2) Line(new List<SurveyPoint> { usable[i], usable[i + 1] }, false);
                else
                    Line(usable, false);
                return;
            }

            // 코드별로 순서대로 잇는다. 한 점에 "aa+bb"면 두 선에 모두 들어간다. CL=닫기, TR=자르기.
            var open = new Dictionary<string, List<SurveyPoint>>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in usable)
            {
                var field = s.ConnectField == ConnectField.Text2 ? p.Text2 : p.Name;
                if (string.IsNullOrWhiteSpace(field)) continue;
                var parts = Split(field, s.CodeSeparator).ToList();
                bool close = s.UseCloseTrim && parts.Remove(parts.FirstOrDefault(c => string.Equals(c, s.CloseCode, StringComparison.OrdinalIgnoreCase)) ?? "\0");
                bool trim = s.UseCloseTrim && parts.Remove(parts.FirstOrDefault(c => string.Equals(c, s.TrimCode, StringComparison.OrdinalIgnoreCase)) ?? "\0");

                foreach (var code in parts)
                {
                    if (!open.TryGetValue(code, out var run)) open[code] = run = new List<SurveyPoint>();
                    if (s.UseMaxDistance && run.Count > 0 && Dist(run[run.Count - 1], p) > s.MaxDistance)
                    {
                        Line(run, false);
                        run = open[code] = new List<SurveyPoint>();
                    }
                    run.Add(p);
                    if (close || trim)
                    {
                        Line(run, close);
                        open[code] = new List<SurveyPoint>();
                    }
                }
            }
            foreach (var run in open.Values) Line(run, false);
        }

        private void Line(List<SurveyPoint> run, bool closed)
        {
            if (run.Count < 2) return;
            if (_s.LineKind == LineKind.Polyline3d && _hasZ)
            {
                var pl = new Polyline3d();
                Add(pl, _s.LineLayer, _s.LineColor);
                foreach (var p in run)
                {
                    var v = new PolylineVertex3d(new Point3d(p.X, p.Y, p.Z));
                    pl.AppendVertex(v);
                    global::DaonCad.Core.AnnotationFont.Register(_tr, v, true);
                }
                pl.Closed = closed;
            }
            else
            {
                var pl = new Polyline();
                for (int i = 0; i < run.Count; i++) pl.AddVertexAt(i, new Point2d(run[i].X, run[i].Y), 0, 0, 0);
                pl.Closed = closed;
                Add(pl, _s.LineLayer, _s.LineColor);
            }
            Lines++;
        }

        private static double Dist(SurveyPoint a, SurveyPoint b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

        private static IEnumerable<string> Split(string text, string sep) =>
            (string.IsNullOrEmpty(sep) ? new[] { text } : text.Split(new[] { sep }, StringSplitOptions.RemoveEmptyEntries))
                .Select(c => c.Trim()).Where(c => c.Length > 0);

        // ── 블록 / 문자 스타일 ──────────────────────────────

        private readonly Dictionary<string, string> _symbolLayers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>도면에 있는 블록, 없으면 심볼 경로(폴더의 개별 dwg 또는 블록 도면)에서 가져온다</summary>
        private ObjectId BlockId(string name, bool fromSymbols)
        {
            if (string.IsNullOrWhiteSpace(name)) return ObjectId.Null;
            if (_blocks.TryGetValue(name, out var id)) return id;

            var bt = (BlockTable)_tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
            if (bt.Has(name)) id = bt[name];
            else if (fromSymbols && !string.IsNullOrEmpty(_s.SymbolPath)) id = LoadSymbol(name);

            if (id.IsNull) _missingBlocks.Add(name);
            _blocks[name] = id;
            return id;
        }

        private ObjectId LoadSymbol(string name)
        {
            try
            {
                if (_s.SymbolsAreFiles)
                {
                    var file = Path.Combine(_s.SymbolPath, name + ".dwg");
                    if (!File.Exists(file)) return ObjectId.Null;
                    using (var src = new Database(false, true))
                    {
                        src.ReadDwgFile(file, FileOpenMode.OpenForReadAndAllShare, true, null);
                        return Acad.Db.Insert(name, src, true);
                    }
                }

                if (!File.Exists(_s.SymbolPath)) return ObjectId.Null;
                using (var src = new Database(false, true))
                {
                    src.ReadDwgFile(_s.SymbolPath, FileOpenMode.OpenForReadAndAllShare, true, null);
                    using (var str = src.TransactionManager.StartOpenCloseTransaction())
                    {
                        var sbt = (BlockTable)str.GetObject(src.BlockTableId, OpenMode.ForRead);
                        if (!sbt.Has(name)) return ObjectId.Null;
                        var srcId = sbt[name];
                        // 블록 도면 안에서 이 블록이 놓인 레이어 (첫 참조)
                        var ms = (BlockTableRecord)str.GetObject(sbt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                        foreach (ObjectId eid in ms)
                            if (str.GetObject(eid, OpenMode.ForRead) is BlockReference r && r.BlockTableRecord == srcId)
                            {
                                _symbolLayers[name] = r.Layer;
                                Acad.EnsureLayer(_tr, r.Layer, 7);
                                break;
                            }
                        var ids = new ObjectIdCollection { srcId };
                        var map = new IdMapping();
                        src.WblockCloneObjects(ids, Acad.Db.BlockTableId, map, DuplicateRecordCloning.Ignore, false);
                        return map[srcId].Value;
                    }
                }
            }
            catch (Autodesk.AutoCAD.Runtime.Exception ex)
            {
                Acad.Write($"\n블록 '{name}'을(를) 가져오지 못했습니다: {ex.Message}");
                return ObjectId.Null;
            }
        }

        private ObjectId TextStyleId(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return Acad.Db.Textstyle;
            var ts = (TextStyleTable)_tr.GetObject(Acad.Db.TextStyleTableId, OpenMode.ForRead);
            return ts.Has(name) ? ts[name] : Acad.Db.Textstyle;
        }

        private static Dictionary<string, string> ParseMap(string text)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in (text ?? "").Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var i = pair.IndexOf('=');
                if (i > 0) map[pair.Substring(0, i).Trim()] = pair.Substring(i + 1).Trim();
            }
            return map;
        }
    }
}

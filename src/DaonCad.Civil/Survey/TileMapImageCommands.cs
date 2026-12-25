using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.TileMapImageCommands))]

namespace DaonCad.Civil.Survey
{
    /// <summary>
    /// 타일맵 이미지 관리 — 다온CAD 고유 명령.
    ///  · TILEMAPBG   배경 표시 켜기/끄기
    ///  · TILEMAPIMG  이미지 출력 (현재 화면/범위/폴리선) — PNG + PGW 월드파일
    ///  · TILEMAPCRS  도면 좌표계(EPSG) 설정·조회
    ///  · TILEMAPBW   흑백/원색 (흑백 사본 이미지로 교체·복원)
    ///  · TILEMAPBRI  밝기·대비·바램
    ///  · TILEMAPDEL  타일맵·미리보기 이미지 삭제 (정의·파일 정리 선택)
    /// 대상 = 레이어 DC-GIS-타일맵 · DC-GIS-미리보기 의 래스터 이미지.
    /// </summary>
    public sealed class TileMapImageCommands
    {
        private const string PreviewLayer = "DC-GIS-미리보기";
        private const string BwSuffix = "_흑백";
        private static string[] Layers()
        {
            var s = SettingsStore.Load<TileMapFetchSettings>("TILEMAPFETCH");
            var list = new List<string> { TileMapCore.TileLayer, PreviewLayer };
            if (!string.IsNullOrWhiteSpace(s.Layer) && !list.Contains(s.Layer)) list.Add(s.Layer);
            return list.ToArray();
        }

        private static List<ObjectId> Targets(Transaction tr)
        {
            var ids = TileMapCore.Images(tr, Layers());
            if (ids.Count == 0) Acad.Write("\n타일맵 이미지가 없습니다 (TILEMAPFETCH 로 먼저 불러오세요).");
            return ids;
        }

        // ── 배경 on/off ────────────────────────────────────────────
        [CommandMethod("DAONCAD", "TILEMAPBG", CommandFlags.Modal)]
        public void TileMapBackground()
        {
            var kw = Acad.AskKeyword("\n타일 배경 [켜기(ON)/끄기(OFF)] <켜기>: ", new[] { "ON", "OFF" }, "ON");
            if (kw == null) return;
            bool show = kw != "OFF";
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in Targets(tr)) { ((RasterImage)tr.GetObject(id, OpenMode.ForWrite)).ShowImage = show; n++; }
                tr.Commit();
            }
            if (n > 0) Acad.Write($"\n타일 배경 이미지 {n}개를 {(show ? "켰습니다" : "껐습니다 (이미지는 유지)")}.");
        }

        // ── 이미지 출력 ─────────────────────────────────────────────
        [CommandMethod("DAONCAD", "TILEMAPIMG", CommandFlags.Modal)]
        public void TileMapImage()
        {
            var kw = Acad.AskKeyword("\n출력 범위 [현재뷰(V)/지정범위(R)/폴리선(P)] <현재뷰>: ", new[] { "V", "R", "P" }, "V");
            if (kw == null) return;
            Point2d min, max;
            if (kw == "R")
            {
                var p1 = Acad.GetPoint("이미지 저장 영역 첫 모서리: ");
                if (p1 == null) return;
                var cr = Acad.Ed.GetCorner(new PromptCornerOptions("\n대각 모서리: ", p1.Value));
                if (cr.Status != PromptStatus.OK) return;
                var p2 = cr.Value.TransformBy(Acad.Ed.CurrentUserCoordinateSystem);
                min = new Point2d(Math.Min(p1.Value.X, p2.X), Math.Min(p1.Value.Y, p2.Y));
                max = new Point2d(Math.Max(p1.Value.X, p2.X), Math.Max(p1.Value.Y, p2.Y));
            }
            else if (kw == "P")
            {
                var po = new PromptEntityOptions("\n영역을 나타내는 폴리선 선택: ");
                po.SetRejectMessage("\n폴리선을 선택하세요.");
                po.AddAllowedClass(typeof(Polyline), true);
                po.AddAllowedClass(typeof(Polyline3d), true);
                var pr = Acad.Ed.GetEntity(po);
                if (pr.Status != PromptStatus.OK) return;
                using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
                {
                    var ex = ((Entity)tr.GetObject(pr.ObjectId, OpenMode.ForRead)).GeometricExtents;
                    min = new Point2d(ex.MinPoint.X, ex.MinPoint.Y);
                    max = new Point2d(ex.MaxPoint.X, ex.MaxPoint.Y);
                }
            }
            else if (!TileMapFetchCommands.ViewBounds(out min, out max)) return;

            string png = Section.Tables.PickSaveFile("타일맵 이미지 저장", "PNG 이미지 (*.png)|*.png",
                Path.Combine(TileMapCore.ImageFolder(), "타일맵출력_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png"));
            if (string.IsNullOrEmpty(png)) return;

            string result = null;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                // 영역과 가장 많이 겹치는 타일맵 이미지
                RasterImage best = null; double bestArea = 0;
                foreach (var id in TileMapCore.Images(tr, Layers()))
                {
                    var ri = (RasterImage)tr.GetObject(id, OpenMode.ForRead);
                    var ex = ri.GeometricExtents;
                    double ox = Math.Min(max.X, ex.MaxPoint.X) - Math.Max(min.X, ex.MinPoint.X);
                    double oy = Math.Min(max.Y, ex.MaxPoint.Y) - Math.Max(min.Y, ex.MinPoint.Y);
                    if (ox > 0 && oy > 0 && ox * oy > bestArea) { bestArea = ox * oy; best = ri; }
                }
                if (best == null) { Acad.Write("\n영역과 겹치는 타일맵 이미지가 없습니다."); return; }
                result = ExtractByBounds(tr, best, ref min, ref max, png);
            }
            if (result != null) { Acad.Write("\n" + result); return; }
            int w, h;
            using (var b = new Bitmap(png)) { w = b.Width; h = b.Height; }
            WritePgw(Path.ChangeExtension(png, ".pgw"), min, max, w, h);
            Acad.Write($"\n타일맵 이미지({w}×{h}) + PGW 월드파일 저장: {png}");
        }

        private static void WritePgw(string pgw, Point2d min, Point2d max, int imgW, int imgH)
        {
            double px = Math.Max(1e-9, max.X - min.X) / Math.Max(1, imgW), py = Math.Max(1e-9, max.Y - min.Y) / Math.Max(1, imgH);
            File.WriteAllText(pgw, string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0:F6}\r\n0.000000\r\n0.000000\r\n-{1:F6}\r\n{2:F6}\r\n{3:F6}\r\n", px, py, min.X + px / 2.0, max.Y - py / 2.0));
        }

        /// <summary>
        /// 원본 이미지 파일에서 영역에 해당하는 픽셀을 잘라 저장. 이미지 배치(원점·가로·세로 벡터)를 써서
        /// 픽셀 ↔ 도면 좌표를 맞추고, 이미지 밖으로 나간 부분은 잘라낸 뒤 min/max 를 실제 저장 범위로 고친다.
        /// 실패하면 이유 문자열, 성공하면 null.
        /// </summary>
        private static string ExtractByBounds(Transaction tr, RasterImage raster, ref Point2d min, ref Point2d max, string outPath)
        {
            var def = tr.GetObject(raster.ImageDefId, OpenMode.ForRead) as RasterImageDef;
            string file = def?.ActiveFileName;
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) file = def?.SourceFileName;
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return "이미지 원본 파일을 찾지 못했습니다: " + (def?.SourceFileName ?? "");
            var o = raster.Orientation;
            if (Math.Abs(o.Xaxis.Y) > 1e-9 || Math.Abs(o.Yaxis.X) > 1e-9) return "회전된 이미지는 잘라 저장할 수 없습니다.";
            double ew = o.Xaxis.X, eh = o.Yaxis.Y;
            if (ew <= 0 || eh <= 0) return "이미지 배치가 올바르지 않습니다 (뒤집힘).";
            try
            {
                using (var src = new Bitmap(file))
                {
                    int bw = src.Width, bh = src.Height;
                    double ox = o.Origin.X, oy = o.Origin.Y;   // 아래쪽 왼쪽
                    double x0 = Math.Max(min.X, ox), x1 = Math.Min(max.X, ox + ew);
                    double y0 = Math.Max(min.Y, oy), y1 = Math.Min(max.Y, oy + eh);
                    if (x1 <= x0 || y1 <= y0) return "영역이 이미지 밖입니다.";
                    int px0 = (int)Math.Floor((x0 - ox) / ew * bw), px1 = (int)Math.Ceiling((x1 - ox) / ew * bw);
                    int py0 = (int)Math.Floor((oy + eh - y1) / eh * bh), py1 = (int)Math.Ceiling((oy + eh - y0) / eh * bh);
                    px0 = Math.Max(0, px0); py0 = Math.Max(0, py0); px1 = Math.Min(bw, px1); py1 = Math.Min(bh, py1);
                    if (px1 - px0 < 1 || py1 - py0 < 1) return "잘라낼 픽셀이 없습니다.";
                    using (var crop = src.Clone(new Rectangle(px0, py0, px1 - px0, py1 - py0), PixelFormat.Format24bppRgb))
                        crop.Save(outPath, ImageFormat.Png);
                    min = new Point2d(ox + px0 * ew / bw, oy + eh - py1 * eh / bh);
                    max = new Point2d(ox + px1 * ew / bw, oy + eh - py0 * eh / bh);
                    return null;
                }
            }
            catch (System.Exception ex) { return "이미지 저장 실패: " + ex.Message; }
        }

        // ── 좌표계 EPSG ────────────────────────────────────────────
        [CommandMethod("DAONCAD", "TILEMAPCRS", CommandFlags.Modal)]
        public void TileMapCrs()
        {
            var cur = TileMapCore.DrawingEpsg();
            Acad.Write("\n현재 도면 좌표계: " + (cur.HasValue ? Describe(cur.Value) : "(설정 안 됨 — 웹타일은 TILEMAPFETCH 설정의 EPSG 사용)"));
            var res = Acad.AskKeyword("\n좌표계 [설정(S)/목록(L)/해제(D)/종료(X)] <종료>: ", new[] { "S", "L", "D", "X" }, "X");
            if (res == null || res == "X") return;
            if (res == "L") { Acad.Write("\n" + string.Join("\n", Codes.Select(Describe))); return; }
            if (res == "D")
            {
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var nd = (DBDictionary)tr.GetObject(Acad.Db.NamedObjectsDictionaryId, OpenMode.ForWrite);
                    if (nd.Contains(TileMapCore.AppName + "_EPSG")) tr.GetObject(nd.GetAt(TileMapCore.AppName + "_EPSG"), OpenMode.ForWrite).Erase();
                    tr.Commit();
                }
                Acad.Write("\n도면 좌표계 설정을 지웠습니다.");
                return;
            }
            Acad.Write("\n" + string.Join("  ", Codes.Select(c => c.ToString())));
            var d = Acad.GetDouble("사용할 EPSG 코드", cur ?? 5186, false);
            if (d == null) return;
            int code = (int)Math.Round(d.Value);
            if (!TileMapCore.Supported(code)) { Acad.Write($"\nEPSG:{code} 는 지원하지 않습니다. 목록(L)에서 고르세요."); return; }
            TileMapCore.StoreEpsg(code);
            Acad.Write("\n도면 좌표계 설정: " + Describe(code) + " (TILEMAPFETCH·TILEMAPPREV 가 이 값을 씁니다)");
        }

        private static readonly int[] Codes = { 5186, 5185, 5187, 5188, 5179, 5174, 5176, 5177, 5178, 5180, 5181, 5182, 4326 };

        private static string Describe(int epsg)
        {
            if (epsg == 4326) return "EPSG:4326 WGS84 위경도";
            var t = GeoTransform.GetTm(epsg);
            return t == null ? $"EPSG:{epsg} (지원 안 됨)" : $"EPSG:{epsg} {t.Name}";
        }

        // ── 흑백/원색 ──────────────────────────────────────────────
        [CommandMethod("DAONCAD", "TILEMAPBW", CommandFlags.Modal)]
        public void TileMapGrayScale()
        {
            var kw = Acad.AskKeyword("\n색상 모드 [흑백(BW)/원색(COLOR)] <흑백>: ", new[] { "BW", "COLOR" }, "BW");
            if (kw == null) return;
            bool bw = kw == "BW";
            int done = 0, skip = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var defs = new HashSet<ObjectId>();
                foreach (var id in Targets(tr)) defs.Add(((RasterImage)tr.GetObject(id, OpenMode.ForRead)).ImageDefId);
                foreach (var defId in defs)
                {
                    var def = (RasterImageDef)tr.GetObject(defId, OpenMode.ForWrite);
                    string cur = def.SourceFileName ?? "";
                    string name = Path.GetFileNameWithoutExtension(cur);
                    bool isBw = name.EndsWith(BwSuffix);
                    string target;
                    if (bw)
                    {
                        if (isBw) { skip++; continue; }
                        target = Path.Combine(Path.GetDirectoryName(cur) ?? "", name + BwSuffix + ".png");
                        if (!File.Exists(target))
                        {
                            string from = File.Exists(def.ActiveFileName ?? "") ? def.ActiveFileName : cur;
                            if (!File.Exists(from)) { skip++; continue; }
                            using (var src = new Bitmap(from)) using (var g = Gray(src)) g.Save(target, ImageFormat.Png);
                        }
                    }
                    else
                    {
                        if (!isBw) { skip++; continue; }
                        target = Path.Combine(Path.GetDirectoryName(cur) ?? "", name.Substring(0, name.Length - BwSuffix.Length) + Path.GetExtension(cur));
                        if (!File.Exists(target)) { skip++; continue; }
                    }
                    try { def.Unload(true); } catch (System.Exception) { }
                    def.SourceFileName = target;
                    try { def.Load(); } catch (System.Exception) { }
                    done++;
                }
                tr.Commit();
            }
            Acad.Ed.Regen();
            Acad.Write($"\n타일맵 {done}개를 {(bw ? "흑백" : "원색")}으로 바꿨습니다" + (skip > 0 ? $" (이미 같은 상태이거나 원본 없음 {skip}개)" : "") + ".");
        }

        private static Bitmap Gray(Bitmap src)
        {
            var dst = new Bitmap(src.Width, src.Height, PixelFormat.Format24bppRgb);
            var cm = new ColorMatrix(new[]
            {
                new[] { 0.299f, 0.299f, 0.299f, 0, 0 },
                new[] { 0.587f, 0.587f, 0.587f, 0, 0 },
                new[] { 0.114f, 0.114f, 0.114f, 0, 0 },
                new[] { 0f, 0, 0, 1, 0 },
                new[] { 0f, 0, 0, 0, 1 },
            });
            using (var g = Graphics.FromImage(dst))
            using (var ia = new ImageAttributes())
            {
                ia.SetColorMatrix(cm);
                g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
            return dst;
        }

        // ── 밝기 ───────────────────────────────────────────────────
        [CommandMethod("DAONCAD", "TILEMAPBRI", CommandFlags.Modal)]
        public void TileMapBrightness()
        {
            int curB = 50, curC = 50, curF = 0;
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var ids = Targets(tr);
                if (ids.Count == 0) return;
                var ri = (RasterImage)tr.GetObject(ids[0], OpenMode.ForRead);
                curB = ri.Brightness; curC = ri.Contrast; curF = ri.Fade;
            }
            Acad.Write($"\n현재 밝기 {curB - 50:+0;-0;0} · 대비 {curC - 50:+0;-0;0} · 바램 {curF} (밝기·대비 0 = 원래, 바램 0 = 선명)");
            var b = Acad.GetDouble("밝기 (-50 ~ 50, 0 = 원래)", curB - 50, true);
            if (b == null) return;
            var c = Acad.GetDouble("대비 (-50 ~ 50, 0 = 원래)", curC - 50, true);
            if (c == null) return;
            var f = Acad.GetDouble("바램 (0 ~ 80, 배경을 흐리게 해 도면이 잘 보이게)", curF, false);
            if (f == null) return;
            int nb = Clamp(50 + b.Value, 0, 100), nc = Clamp(50 + c.Value, 0, 100), nf = Clamp(f.Value, 0, 80);
            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                foreach (var id in Targets(tr))
                {
                    var ri = (RasterImage)tr.GetObject(id, OpenMode.ForWrite);
                    ri.Brightness = (byte)nb; ri.Contrast = (byte)nc; ri.Fade = (byte)nf;
                    n++;
                }
                tr.Commit();
            }
            Acad.Write($"\n타일맵 {n}개 — 밝기 {nb - 50:+0;-0;0} · 대비 {nc - 50:+0;-0;0} · 바램 {nf} 적용.");
        }

        private static int Clamp(double v, int lo, int hi) => Math.Max(lo, Math.Min(hi, (int)Math.Round(v)));

        // ── 삭제 ───────────────────────────────────────────────────
        [CommandMethod("DAONCAD", "TILEMAPDEL", CommandFlags.Modal)]
        public void TileMapDelete()
        {
            var kw = Acad.AskKeyword("\n삭제 대상 [전체(A)/선택(S)/미리보기만(P)] <전체>: ", new[] { "A", "S", "P" }, "A");
            if (kw == null) return;
            var erase = new List<ObjectId>();
            using (var tr = Acad.Db.TransactionManager.StartOpenCloseTransaction())
            {
                var all = TileMapCore.Images(tr, kw == "P" ? new[] { PreviewLayer } : Layers());
                if (kw == "S")
                {
                    var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n지울 타일맵 이미지 선택: " },
                        new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "IMAGE") }));
                    if (sel.Status != PromptStatus.OK) return;
                    var set = new HashSet<ObjectId>(all);
                    erase.AddRange(sel.Value.GetObjectIds().Where(set.Contains));
                }
                else erase.AddRange(all);
            }
            if (erase.Count == 0) { Acad.Write("\n지울 타일맵 이미지가 없습니다."); return; }
            bool files = Acad.AskYesNo($"\n이미지 {erase.Count}개를 지웁니다. 다른 곳에서 쓰지 않는 이미지 정의와 파일(타일맵 폴더)도 정리할까요?", true) == true;

            var orphanFiles = new List<string>();
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var defs = new HashSet<ObjectId>();
                foreach (var id in erase)
                {
                    var ri = (RasterImage)tr.GetObject(id, OpenMode.ForWrite);
                    defs.Add(ri.ImageDefId);
                    ri.Erase();
                }
                if (files)
                {
                    var dictId = RasterImageDef.GetImageDictionary(Acad.Db);
                    var dict = dictId.IsNull ? null : (DBDictionary)tr.GetObject(dictId, OpenMode.ForWrite);
                    foreach (var defId in defs)
                    {
                        var def = (RasterImageDef)tr.GetObject(defId, OpenMode.ForWrite);
                        if (StillUsed(tr, defId)) continue;
                        string src = def.SourceFileName ?? "";
                        if (dict != null)
                            foreach (DBDictionaryEntry en in dict) if (en.Value == defId) { dict.Remove(en.Key); break; }
                        def.Erase();
                        // 다온CAD가 만든 타일맵 폴더의 파일만 지운다 (사용자 원본 사진 등은 건드리지 않음)
                        string dir = Path.GetDirectoryName(src) ?? "";
                        if (dir.EndsWith("_타일맵") || dir.EndsWith("DaonCAD_타일맵") || dir.EndsWith("DaonCAD_TileMap"))
                        {
                            orphanFiles.Add(src);
                            string n = Path.GetFileNameWithoutExtension(src);
                            orphanFiles.Add(n.EndsWith(BwSuffix)
                                ? Path.Combine(dir, n.Substring(0, n.Length - BwSuffix.Length) + ".png")
                                : Path.Combine(dir, n + BwSuffix + ".png"));
                        }
                    }
                }
                tr.Commit();
            }
            int deleted = 0;
            foreach (var f in orphanFiles.Distinct())
                try { if (File.Exists(f)) { File.Delete(f); deleted++; } } catch (System.Exception) { }
            Acad.Write($"\n타일맵 이미지 {erase.Count}개 삭제" + (files ? $", 이미지 파일 {deleted}개 정리" : "") + ".");
        }

        private static bool StillUsed(Transaction tr, ObjectId defId)
        {
            var bt = (BlockTable)tr.GetObject(Acad.Db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId btrId in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                foreach (ObjectId id in btr)
                    if (id.ObjectClass.DxfName == "IMAGE" && tr.GetObject(id, OpenMode.ForRead) is RasterImage ri && !ri.IsErased && ri.ImageDefId == defId)
                        return true;
            }
            return false;
        }
    }
}

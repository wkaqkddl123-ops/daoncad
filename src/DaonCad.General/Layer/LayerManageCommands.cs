using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Layer.LayerManageCommands))]

namespace DaonCad.General.Layer
{
    // ── 설정 ────────────────────────────────────────────────────────────────

    public enum NewLayerSource
    {
        [Label("엑셀 목록 (이름, 색상, 선종류, 선가중치, 플롯, 설명)")] Excel,
        [Label("선택한 문자 내용")] Text,
        [Label("오늘 날짜 (YYYYMMDD)")] Today,
        [Label("숫자 범위 (이름·색상 = 번호)")] Numbers,
        [Label("사용자 목록")] List,
    }

    public sealed class NewLayerSettings
    {
        [Setting("만들 방식", "만들기", Radio = true)] public NewLayerSource Source { get; set; } = NewLayerSource.Excel;
        [Setting("색상 (번호 또는 R,G,B)", "만들기", EnableIf = "Source=Text|Today", Tip = "문자·날짜로 만들 때 레이어 색")] public string Color { get; set; } = "7";
        [Setting("문자 색상을 레이어 색으로", "문자 내용", Column = 1, EnableIf = "Source=Text")] public bool ColorFromText { get; set; }
        [Setting("선택한 문자도 그 레이어로 옮김", "문자 내용", Column = 1, EnableIf = "Source=Text")] public bool MoveText { get; set; }
        [Setting("시작 번호", "숫자 범위", Column = 1, EnableIf = "Source=Numbers")] public int From { get; set; } = 1;
        [Setting("끝 번호 (최대 255)", "숫자 범위", Column = 1, EnableIf = "Source=Numbers")] public int To { get; set; } = 8;
        [Setting("머리말", "숫자 범위", Column = 1, EnableIf = "Source=Numbers")] public string Prefix { get; set; } = "";
        [Setting("꼬리말", "숫자 범위", Column = 1, EnableIf = "Source=Numbers")] public string Suffix { get; set; } = "";
        [Setting("사용자 목록 (이름=색; 이름=색 …)", "사용자 목록", Column = 1, EnableIf = "Source=List", Tip = "예: 벽=1; 문=3; 창=5 (색 생략하면 7)")]
        public string List { get; set; } = "";
    }

    public enum LayerSort
    {
        [Label("레이어 이름")] Name,
        [Label("색상 번호")] Color,
        [Label("선종류 이름")] Linetype,
    }

    public sealed class LayerListSettings
    {
        [Setting("문자 높이", "항목", Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("문자 스타일", "항목", Pick = PickKind.TextStyle, Tip = "비우면 현재 문자 스타일")] public string TextStyle { get; set; } = "";
        [Setting("미리보기 선 길이 (문자 높이 배수)", "항목")] public double SampleLength { get; set; } = 12;
        [Setting("정렬 기준", "설정", Column = 1, Radio = true)] public LayerSort Sort { get; set; } = LayerSort.Name;
        [Setting("내림차순", "설정", Column = 1)] public bool Descending { get; set; }
        [Setting("꺼진 레이어 제외", "설정", Column = 1)] public bool SkipOff { get; set; }
        [Setting("동결 레이어 제외", "설정", Column = 1)] public bool SkipFrozen { get; set; }
        [Setting("외부참조 레이어 포함", "설정", Column = 1)] public bool IncludeXref { get; set; }
        [Setting("작성 후 끄기·동결 모두 해제", "설정", Column = 1, Tip = "목록이 모두 보이도록")] public bool ShowAll { get; set; }
    }

    public enum SheetLayout
    {
        [Label("하나의 시트 — 행별 (A열 도면, B열 레이어)")] Rows,
        [Label("하나의 시트 — 열별 (1행 도면 이름)")] Columns,
        [Label("도면별로 시트 만들기")] PerDrawing,
    }

    public sealed class LayerExcelSettings
    {
        [Setting("시트", "내보내기", Radio = true)] public SheetLayout Layout { get; set; } = SheetLayout.Rows;
        [Setting("외부참조 레이어 포함", "내보내기")] public bool IncludeXref { get; set; }
        [Setting("색상 번호", "추가 항목", Column = 1)] public bool Color { get; set; } = true;
        [Setting("선종류", "추가 항목", Column = 1)] public bool Linetype { get; set; } = true;
        [Setting("켜기·동결·잠금·플롯 상태", "추가 항목", Column = 1)] public bool State { get; set; }
    }

    public sealed class LayerNameTextSettings
    {
        [Setting("잠긴 레이어 객체 제외", "대상")] public bool SkipLocked { get; set; } = true;
        [Setting("문자 높이", "문자", Pick = PickKind.TextHeight)] public double TextHeight { get; set; } = 2.5;
        [Setting("문자 스타일", "문자", Pick = PickKind.TextStyle, Tip = "비우면 현재 문자 스타일")] public string TextStyle { get; set; } = "";
        [Setting("문자 폭 비율", "문자")] public double WidthFactor { get; set; } = 1.0;
        [Setting("레이어·색상을 객체와 같게", "표기", Column = 1)] public bool SameAsObject { get; set; } = true;
        [Setting("문자 레이어", "표기", Column = 1, Pick = PickKind.Layer, EnableIf = "!SameAsObject")] public string Layer { get; set; } = "레이어이름";
        [Setting("선과 문자 사이 간격", "표기", Column = 1)] public double Gap { get; set; } = 1.0;
        [Setting("폴리선은 꺾인 구간마다 표기", "표기", Column = 1)] public bool PerSegment { get; set; }
    }

    public enum HiddenTarget
    {
        [Label("동결·꺼진 레이어")] OffOrFrozen,
        [Label("꺼진 레이어만")] Off,
        [Label("동결 레이어만")] Frozen,
        [Label("사용자 지정 레이어")] Named,
    }

    public sealed class DeleteHiddenSettings
    {
        [Setting("삭제할 레이어 객체", "대상", Radio = true)] public HiddenTarget Target { get; set; } = HiddenTarget.OffOrFrozen;
        [Setting("레이어 이름 (쉼표로 여러 개)", "대상", EnableIf = "Target=Named", Pick = PickKind.Layer)] public string Names { get; set; } = "";
        [Setting("레이어에 블록이 있으면", "블록", Column = 1, Radio = true)] public BlockOnLayer Blocks { get; set; } = BlockOnLayer.Delete;
        [Setting("옮길 레이어", "블록", Column = 1, EnableIf = "Blocks=Move", Pick = PickKind.Layer)] public string MoveLayer { get; set; } = "삭제검토";
        [Setting("블록 안의 객체도 삭제", "기타", Column = 1)] public bool Inner { get; set; }
        [Setting("삭제 후 레이어 퍼지", "기타", Column = 1)] public bool Purge { get; set; } = true;
    }

    public enum NoPlotAction
    {
        [Label("레이어 끄기")] Off,
        [Label("레이어 동결")] Freeze,
        [Label("플롯하도록 변경")] Plot,
        [Label("객체와 레이어 삭제")] Delete,
        [Label("다른 레이어로 변경")] Move,
    }

    public sealed class NoPlotSettings
    {
        [Setting("처리 방식", "처리", Radio = true)] public NoPlotAction Action { get; set; } = NoPlotAction.Off;
        [Setting("변경할 레이어", "처리", EnableIf = "Action=Move", Pick = PickKind.Layer)] public string MoveLayer { get; set; } = "0";
        [Setting("블록 내부도 처리", "삭제·변경", Column = 1, EnableIf = "Action=Delete|Move")] public bool Inner { get; set; } = true;
        [Setting("레이어에 블록이 있으면", "삭제·변경", Column = 1, Radio = true, EnableIf = "Action=Delete")] public BlockOnLayer Blocks { get; set; } = BlockOnLayer.Delete;
        [Setting("블록을 옮길 레이어", "삭제·변경", Column = 1, EnableIf = "Action=Delete,Blocks=Move", Pick = PickKind.Layer)] public string BlockLayer { get; set; } = "0";
        [Setting("완료 후 레이어 퍼지", "삭제·변경", Column = 1, EnableIf = "Action=Delete|Move")] public bool Purge { get; set; } = true;
    }

    public enum ColorLayerMode
    {
        [Label("자동 (머리말 + 색 번호)")] Auto,
        [Label("사용자 목록 (색=레이어)")] List,
        [Label("실행 중 색마다 입력")] Ask,
    }

    public sealed class ColorLayerSettings
    {
        [Setting("정리 방식", "레이어", Radio = true)] public ColorLayerMode Mode { get; set; } = ColorLayerMode.Auto;
        [Setting("자동 이름 머리말", "레이어")] public string Prefix { get; set; } = "색상_";
        [Setting("색=레이어 목록", "레이어", EnableIf = "Mode=List", Tip = "예: 1=중심선, 3=경계, 7=외곽 (목록에 없는 색은 자동 이름)")] public string Map { get; set; } = "";
        [Setting("객체 색상을 ByLayer로", "정리", Column = 1, Tip = "옮긴 뒤 객체 색을 레이어 색에 맡깁니다.")] public bool ByLayer { get; set; } = true;
        [Setting("잠긴 레이어 객체도 변경", "정리", Column = 1)] public bool IncludeLocked { get; set; }
        [Setting("완료 후 레이어 퍼지", "정리", Column = 1)] public bool Purge { get; set; } = true;
        [Setting("문자 레이어 (비우면 색상별)", "종류별 지정 레이어", Column = 1, Tab = "종류별")] public string TextLayer { get; set; } = "";
        [Setting("치수 레이어", "종류별 지정 레이어", Column = 1, Tab = "종류별")] public string DimLayer { get; set; } = "";
        [Setting("해치 레이어", "종류별 지정 레이어", Column = 1, Tab = "종류별")] public string HatchLayer { get; set; } = "";
        [Setting("블록 레이어", "종류별 지정 레이어", Column = 1, Tab = "종류별")] public string BlockLayer { get; set; } = "";
    }

    public enum WblockMode
    {
        [Label("모든 레이어 각각 저장")] Each,
        [Label("선택 레이어 합쳐 저장")] Merged,
    }

    public sealed class LayerFileSettings
    {
        [Setting("저장할 레이어", "레이어", Radio = true)] public WblockMode Mode { get; set; } = WblockMode.Each;
        [Setting("0 레이어 포함", "레이어", EnableIf = "Mode=Each")] public bool Include0 { get; set; }
        [Setting("파일 이름 꼬리말", "저장", Column = 1, Tip = "각각 저장: 도면이름 + 꼬리말 + 레이어이름 / 합쳐 저장: 도면이름 + 꼬리말")] public string Suffix { get; set; } = "_";
        [Setting("저장 폴더 (비우면 도면 폴더)", "저장", Column = 1)] public string Folder { get; set; } = "";
    }

    public sealed class DeleteLayerSettings
    {
        [Setting("레이어에 블록이 있으면", "블록", Radio = true)] public BlockOnLayer Blocks { get; set; } = BlockOnLayer.Move;
        [Setting("블록을 옮길 레이어", "블록", EnableIf = "Blocks=Move", Pick = PickKind.Layer)] public string MoveLayer { get; set; } = "0";
        [Setting("블록 안의 객체도 삭제", "기타", Column = 1)] public bool Inner { get; set; } = true;
    }

    public sealed class MergeSettings
    {
        [Setting("색상", "병합 후 객체 특성", Radio = true)] public PropMode Color { get; set; } = PropMode.Keep;
        [Setting("선종류", "병합 후 객체 특성", Radio = true, Column = 1)] public PropMode Linetype { get; set; } = PropMode.Keep;
        [Setting("병합한 레이어 퍼지", "기타")] public bool Purge { get; set; } = true;
    }

    /// <summary>도면 › 레이어 관리 (1): 만들기·목록·엑셀·이름 쓰기·삭제·필터·플롯·색상 정리·파일 저장·병합</summary>
    public sealed class LayerManageCommands
    {
        private static readonly DialogAction[] Run = { new DialogAction("go", "실행") };

        // ── LYNEW 레이어 만들기 ─────────────────────────────────────────────

        [CommandMethod("DAONCAD", "LYNEW", CommandFlags.Modal)]
        public void NewLayers()
        {
            var s = SettingsStore.Load<NewLayerSettings>("LYNEW");
            if (SettingsDialog.Show("LYNEW", "레이어 만들기", "엑셀 목록·문자 내용·날짜·숫자·사용자 목록으로 레이어를 만듭니다.", s, Run) == null) return;

            var plan = new List<(string name, Color color, string lt, int? lw, bool? plot, string desc)>();
            var moveText = new List<(ObjectId id, string layer)>();
            var defColor = LayerInput.ParseColor(s.Color) ?? Color.FromColorIndex(ColorMethod.ByAci, 7);
            switch (s.Source)
            {
                case NewLayerSource.Excel:
                    var rows = LayerInput.ExcelRows("레이어 목록 범위 (이름, 색상, 선종류, 선가중치, 플롯, 설명)");
                    if (rows == null) return;
                    foreach (var r in rows)
                    {
                        var name = LayerNaming.Clean(r[0]);
                        if (name.Length == 0 || name == "이름") continue;
                        bool? plot = null;
                        if (r.Length > 4 && r[4].Trim().Length > 0)
                            plot = !(new[] { "아니오", "0", "false", "no", "n" }.Contains(r[4].Trim().ToLowerInvariant()));
                        plan.Add((name, r.Length > 1 ? LayerInput.ParseColor(r[1]) ?? defColor : defColor,
                            r.Length > 2 ? r[2].Trim() : "", r.Length > 3 ? LayerNaming.ParseLineWeight(r[3]) : null, plot, r.Length > 5 ? r[5] : ""));
                    }
                    break;
                case NewLayerSource.Text:
                    var sel = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n레이어 이름으로 쓸 문자 선택: " },
                        new SelectionFilter(new[] { new TypedValue((int)DxfCode.Start, "TEXT,MTEXT") }));
                    if (sel.Status != PromptStatus.OK) return;
                    using (var tr = Acad.Db.TransactionManager.StartTransaction())
                        foreach (var id in sel.Value.GetObjectIds())
                        {
                            var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                            var text = e is DBText t ? t.TextString : ((MText)e).Text;
                            var name = LayerNaming.Clean(text);
                            if (name.Length == 0) continue;
                            plan.Add((name, s.ColorFromText ? e.Color.IsByLayer ? defColor : e.Color : defColor, "", null, null, ""));
                            if (s.MoveText) moveText.Add((id, name));
                        }
                    break;
                case NewLayerSource.Today:
                    plan.Add((LayerNaming.Today(DateTime.Now), defColor, "", null, null, ""));
                    break;
                case NewLayerSource.Numbers:
                    foreach (var (name, c) in LayerNaming.Numbered(s.From, s.To, s.Prefix, s.Suffix))
                        plan.Add((LayerNaming.Clean(name), Color.FromColorIndex(ColorMethod.ByAci, c), "", null, null, ""));
                    break;
                case NewLayerSource.List:
                    foreach (var item in (s.List ?? "").Split(';', '\n'))
                    {
                        var kv = item.Split('=');
                        var name = LayerNaming.Clean(kv[0]);
                        if (name.Length == 0) continue;
                        plan.Add((name, kv.Length > 1 ? LayerInput.ParseColor(kv[1]) ?? defColor : defColor, "", null, null, ""));
                    }
                    break;
            }
            if (plan.Count == 0) { Acad.Write("\n만들 레이어가 없습니다."); return; }

            int made = 0, kept = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForWrite);
                foreach (var p in plan.GroupBy(p => p.name, StringComparer.OrdinalIgnoreCase).Select(g => g.First()))
                {
                    if (!LayerNaming.IsValid(p.name)) continue;
                    if (lt.Has(p.name)) { kept++; continue; }
                    var rec = new LayerTableRecord { Name = p.name, Color = p.color, LinetypeObjectId = LayerInput.Linetype(tr, Acad.Db, p.lt) };
                    if (p.lw.HasValue) rec.LineWeight = (LineWeight)p.lw.Value;
                    if (p.plot.HasValue) rec.IsPlottable = p.plot.Value;
                    if (!string.IsNullOrWhiteSpace(p.desc)) rec.Description = p.desc.Trim();
                    lt.Add(rec);
                    global::DaonCad.Core.AnnotationFont.Register(tr, rec, true);
                    made++;
                }
                foreach (var (id, layer) in moveText)
                    if (lt.Has(layer)) ((Entity)tr.GetObject(id, OpenMode.ForWrite, false, true)).LayerId = lt[layer];
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n레이어 {made}개를 만들었습니다." + (kept > 0 ? $" (이미 있는 {kept}개는 그대로)" : "") + (moveText.Count > 0 ? $" 문자 {moveText.Count}개를 옮겼습니다." : ""));
        }

        // ── LYLIST 레이어 목록 도면에 작성 ──────────────────────────────────

        [CommandMethod("DAONCAD", "LYLIST", CommandFlags.Modal)]
        public void ListToDrawing()
        {
            var s = SettingsStore.Load<LayerListSettings>("LYLIST");
            if (SettingsDialog.Show("LYLIST", "레이어 목록 도면에 작성", "레이어 이름, 색상 번호, 선종류, 미리보기 선을 표로 그립니다.", s, Run) == null) return;
            var at = Acad.GetPoint("목록을 작성할 위치 (왼쪽 위): ");
            if (at == null) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                var rows = new List<(LayerTableRecord rec, string ltName)>();
                foreach (ObjectId id in lt)
                {
                    var r = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    if (r.IsErased || (!s.IncludeXref && r.IsDependent)) continue;
                    if ((s.SkipOff && r.IsOff) || (s.SkipFrozen && r.IsFrozen)) continue;
                    rows.Add((r, LayerInput.LinetypeName(tr, r.LinetypeObjectId)));
                }
                IEnumerable<(LayerTableRecord rec, string ltName)> sorted =
                    s.Sort == LayerSort.Color ? rows.OrderBy(r => r.rec.Color.IsByAci ? r.rec.Color.ColorIndex : 256).ThenBy(r => r.rec.Name, LayerNaming.NaturalComparer.Instance)
                    : s.Sort == LayerSort.Linetype ? rows.OrderBy(r => r.ltName, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.rec.Name, LayerNaming.NaturalComparer.Instance)
                    : rows.OrderBy(r => r.rec.Name, LayerNaming.NaturalComparer.Instance);
                var list = sorted.ToList();
                if (s.Descending) list.Reverse();

                Acad.UseTextStyle(tr, s.TextStyle);
                double h = s.TextHeight, row = h * 2.2;
                double nameW = Math.Max(8, list.Max(r => (double)r.rec.Name.Length)) * h * 0.95;
                double colorW = h * 8, ltW = Math.Max(8, list.Max(r => (double)r.ltName.Length)) * h * 0.9, sampleW = h * s.SampleLength;
                var p0 = at.Value;
                for (int i = 0; i < list.Count; i++)
                {
                    var (rec, ltName) = list[i];
                    double y = p0.Y - i * row;
                    var color = rec.Color.IsByAci ? rec.Color.ColorIndex.ToString() : $"{rec.Color.Red},{rec.Color.Green},{rec.Color.Blue}";
                    Acad.AddText(tr, new Point3d(p0.X, y, 0), h, rec.Name, rec.Name);
                    Acad.AddText(tr, new Point3d(p0.X + nameW, y, 0), h, color, rec.Name);
                    Acad.AddText(tr, new Point3d(p0.X + nameW + colorW, y, 0), h, ltName, rec.Name);
                    double sx = p0.X + nameW + colorW + ltW;
                    Acad.AddLine(tr, new Point3d(sx, y + h / 2, 0), new Point3d(sx + sampleW, y + h / 2, 0), rec.Name);
                    if (s.ShowAll && (rec.IsOff || rec.IsFrozen) && rec.ObjectId != Acad.Db.Clayer)
                    {
                        rec.UpgradeOpen();
                        rec.IsOff = false;
                        rec.IsFrozen = false;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n레이어 {list.Count}개 목록을 작성했습니다.");
            }
            if (s.ShowAll) Acad.Ed.Regen();
        }

        // ── LYXLS 레이어 목록 엑셀로 ────────────────────────────────────────

        [CommandMethod("DAONCAD", "LYXLS", CommandFlags.Session)]
        public void ListToExcel()
        {
            var s = SettingsStore.Load<LayerExcelSettings>("LYXLS");
            if (SettingsDialog.Show("LYXLS", "레이어 목록 엑셀로", "현재 도면 또는 여러 도면의 레이어 목록을 엑셀로 내보냅니다.", s, Run) == null) return;
            var files = DrawingBatch.AskTargets("레이어 목록을 내보낼");
            if (files == null) return;

            var data = new List<(string drawing, List<string[]> rows)>();
            string[] Row(Transaction tr, LayerTableRecord r)
            {
                var cells = new List<string> { r.Name };
                if (s.Color) cells.Add(r.Color.IsByAci ? r.Color.ColorIndex.ToString() : $"{r.Color.Red},{r.Color.Green},{r.Color.Blue}");
                if (s.Linetype) cells.Add(LayerInput.LinetypeName(tr, r.LinetypeObjectId));
                if (s.State) cells.Add(string.Join(" ", new[] { r.IsOff ? "꺼짐" : "켜짐", r.IsFrozen ? "동결" : null, r.IsLocked ? "잠김" : null, r.IsPlottable ? null : "플롯X" }.Where(x => x != null)));
                return cells.ToArray();
            }
            string Collect(Database db, Transaction tr, string name)
            {
                var rows = new List<string[]>();
                foreach (ObjectId id in (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead))
                {
                    var r = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                    if (r.IsErased || (!s.IncludeXref && r.IsDependent)) continue;
                    rows.Add(Row(tr, r));
                }
                data.Add((name, rows.OrderBy(r => r[0], LayerNaming.NaturalComparer.Instance).ToList()));
                return $"레이어 {rows.Count}개";
            }

            if (files.Count == 0)
                using (Acad.Doc.LockDocument())
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    Collect(Acad.Db, tr, Path.GetFileName(Acad.Doc.Name));
            else
                DrawingBatch.Run(files, (db, tr) => Collect(db, tr, Path.GetFileName(db.Filename)), save: false);
            if (data.Count == 0) return;

            var app = ExcelLink.GetExcel(true);
            if (app == null) return;
            dynamic wb = app.Workbooks.Add();
            int extra = (s.Color ? 1 : 0) + (s.Linetype ? 1 : 0) + (s.State ? 1 : 0);
            var head = new List<string> { "레이어" };
            if (s.Color) head.Add("색상");
            if (s.Linetype) head.Add("선종류");
            if (s.State) head.Add("상태");

            if (s.Layout == SheetLayout.PerDrawing)
            {
                for (int i = 0; i < data.Count; i++)
                {
                    dynamic ws = i == 0 ? wb.Worksheets[1] : wb.Worksheets.Add(After: wb.Worksheets[wb.Worksheets.Count]);
                    var n = Path.GetFileNameWithoutExtension(data[i].drawing);
                    try { ws.Name = n.Length > 30 ? n.Substring(0, 30) : n; } catch (System.Exception) { }
                    ExcelLink.Write(ws.Range["A1"], Table(new[] { head.ToArray() }.Concat(data[i].rows).ToList(), 0));
                }
            }
            else if (s.Layout == SheetLayout.Rows)
            {
                var all = new List<string[]> { new[] { "도면" }.Concat(head).ToArray() };
                foreach (var (d, rows) in data) foreach (var r in rows) all.Add(new[] { d }.Concat(r).ToArray());
                ExcelLink.Write(wb.Worksheets[1].Range["A1"], Table(all, 0));
            }
            else
            {
                int w = 1 + extra, maxRows = data.Max(d => d.rows.Count);
                var grid = new object[maxRows + 2, data.Count * w];
                for (int c = 0; c < data.Count; c++)
                {
                    grid[0, c * w] = data[c].drawing;
                    for (int k = 0; k < head.Count; k++) grid[1, c * w + k] = head[k];
                    for (int r = 0; r < data[c].rows.Count; r++)
                        for (int k = 0; k < w; k++) grid[r + 2, c * w + k] = data[c].rows[r][k];
                }
                ExcelLink.Write(wb.Worksheets[1].Range["A1"], grid);
            }
            Acad.Write($"\n도면 {data.Count}개의 레이어 목록을 엑셀로 내보냈습니다.");
        }

        private static object[,] Table(List<string[]> rows, int _)
        {
            int cols = rows.Max(r => r.Length);
            var t = new object[rows.Count, cols];
            for (int i = 0; i < rows.Count; i++)
                for (int j = 0; j < rows[i].Length; j++) t[i, j] = rows[i][j];
            return t;
        }

        // ── LYTEXT 객체 레이어 이름 쓰기 ────────────────────────────────────

        [CommandMethod("DAONCAD", "LYTEXT", CommandFlags.Modal)]
        public void WriteLayerNames()
        {
            var s = SettingsStore.Load<LayerNameTextSettings>("LYTEXT");
            if (SettingsDialog.Show("LYTEXT", "객체 레이어 이름 쓰기", "선택한 객체 위에 그 객체의 레이어 이름을 씁니다.", s, Run) == null) return;
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n레이어 이름을 쓸 객체 선택: " });
            if (r.Status != PromptStatus.OK) return;

            int n = 0;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var locked = s.SkipLocked ? LayerDb.Locked(tr, Acad.Db) : new HashSet<string>();
                Acad.UseTextStyle(tr, s.TextStyle);
                if (!s.SameAsObject) Acad.EnsureLayer(tr, s.Layer, 7);
                foreach (var id in r.Value.GetObjectIds())
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    if (locked.Contains(e.Layer)) continue;
                    foreach (var (pos, ang) in LabelSpots(e, s.PerSegment))
                    {
                        var (rot, up) = Readable(ang);
                        var p = pos + up * (s.Gap);
                        var tid = Acad.AddText(tr, p, s.TextHeight, e.Layer, s.SameAsObject ? e.Layer : s.Layer, rot, TextHorizontalMode.TextCenter, TextVerticalMode.TextBottom);
                        var t = (DBText)tr.GetObject(tid, OpenMode.ForWrite);
                        t.WidthFactor = s.WidthFactor;
                        if (s.SameAsObject) t.Color = e.Color;
                        n++;
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write($"\n레이어 이름 {n}개를 썼습니다.");
        }

        /// <summary>표기 위치·방향: 곡선은 길이 중간(폴리선은 구간마다 옵션), 그 밖의 객체는 범위 중심</summary>
        private static IEnumerable<(Point3d pos, double angle)> LabelSpots(Entity e, bool perSegment)
        {
            if (e is Polyline pl && perSegment && pl.NumberOfVertices > 1)
            {
                int segs = pl.Closed ? pl.NumberOfVertices : pl.NumberOfVertices - 1;
                for (int i = 0; i < segs; i++)
                {
                    double d0 = pl.GetDistanceAtParameter(i), d1 = pl.GetDistanceAtParameter(i + 1 > pl.EndParam ? pl.EndParam : i + 1);
                    var p = pl.GetPointAtDist((d0 + d1) / 2);
                    var dir = pl.GetFirstDerivative(p);
                    yield return (p, Math.Atan2(dir.Y, dir.X));
                }
                yield break;
            }
            if (e is Curve c && !(e is Xline) && !(e is Ray))
            {
                Point3d p; Vector3d dir;
                try
                {
                    double len = c.GetDistanceAtParameter(c.EndParam);
                    p = c.GetPointAtDist(len / 2);
                    dir = c.GetFirstDerivative(p);
                }
                catch (Autodesk.AutoCAD.Runtime.Exception) { yield break; }
                yield return (p, Math.Atan2(dir.Y, dir.X));
                yield break;
            }
            Extents3d ext;
            try { ext = e.GeometricExtents; } catch (Autodesk.AutoCAD.Runtime.Exception) { yield break; }
            yield return (new Point3d((ext.MinPoint.X + ext.MaxPoint.X) / 2, (ext.MinPoint.Y + ext.MaxPoint.Y) / 2, 0), 0);
        }

        /// <summary>글자가 뒤집히지 않게 각도를 고르고, 글자 위쪽 방향 단위 벡터</summary>
        private static (double rot, Vector3d up) Readable(double ang)
        {
            while (ang <= -Math.PI / 2) ang += Math.PI;
            while (ang > Math.PI / 2) ang -= Math.PI;
            return (ang, new Vector3d(-Math.Sin(ang), Math.Cos(ang), 0));
        }

        // ── LYDELH 동결·꺼진 레이어 객체 삭제 ────────────────────────────────

        [CommandMethod("DAONCAD", "LYDELH", CommandFlags.Session)]
        public void DeleteHidden()
        {
            var s = SettingsStore.Load<DeleteHiddenSettings>("LYDELH");
            if (SettingsDialog.Show("LYDELH", "동결·꺼진 레이어 객체 삭제", "동결·꺼진 레이어 또는 지정한 레이어의 객체를 모두 지웁니다.", s,
                    new[] { new DialogAction("go", "삭제") }) == null) return;
            var files = DrawingBatch.AskTargets("객체를 지울");
            if (files == null) return;

            string Work(Database db, Transaction tr)
            {
                var layers = LayerAccess.Read(tr, db);
                var names = s.Target == HiddenTarget.Named
                    ? layers.Where(l => s.Names.Split(',').Any(n => string.Equals(n.Trim(), l.Name, StringComparison.OrdinalIgnoreCase))).Select(l => l.Name).ToList()
                    : layers.Where(l => s.Target == HiddenTarget.Off ? !l.On : s.Target == HiddenTarget.Frozen ? l.Frozen : (!l.On || l.Frozen)).Select(l => l.Name).ToList();
                if (names.Count == 0) return "대상 레이어 없음";
                var move = s.Blocks == BlockOnLayer.Move ? LayerDb.Ensure(tr, db, s.MoveLayer) : ObjectId.Null;
                var (erased, moved) = LayerDb.EraseOnLayers(tr, db, names, s.Blocks, move, s.Inner);
                var purged = s.Purge ? LayerDb.Purge(tr, db, names) : new List<string>();
                return $"레이어 {names.Count}개, 객체 {erased}개 삭제" + (moved > 0 ? $", 블록 {moved}개 옮김" : "") + (purged.Count > 0 ? $", 레이어 {purged.Count}개 퍼지" : "");
            }
            RunOn(files, Work, true);
        }

        /// <summary>현재 도면(files가 비었으면) 또는 여러 도면에 작업 실행</summary>
        internal static void RunOn(List<string> files, Func<Database, Transaction, string> work, bool save)
        {
            if (files.Count == 0)
            {
                using (Acad.Doc.LockDocument())
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    Acad.Write("\n" + work(Acad.Db, tr));
                    global::DaonCad.Core.AnnotationFont.Commit(tr);
                }
                Acad.Ed.Regen();
                return;
            }
            int n = DrawingBatch.Run(files, work, save);
            Acad.Write($"\n도면 {n}/{files.Count}개를 처리했습니다." + (save ? " 닫힌 도면은 저장했고 .bak 사본을 남겼습니다." : ""));
        }

        // ── LYFLT 레이어 필터 삭제 ──────────────────────────────────────────

        [CommandMethod("DAONCAD", "LYFLT", CommandFlags.Session)]
        public void DeleteFilters()
        {
            var files = DrawingBatch.AskTargets("레이어 필터를 지울");
            if (files == null) return;
            RunOn(files, (db, tr) =>
            {
                int n = 0;
                var tree = db.LayerFilters;
                foreach (var f in tree.Root.NestedFilters.Cast<Autodesk.AutoCAD.LayerManager.LayerFilter>().ToList())
                    if (f.AllowDelete) { tree.Root.NestedFilters.Remove(f); n++; }
                db.LayerFilters = tree;
                // 옛 형식 필터 사전
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                if (!lt.ExtensionDictionary.IsNull)
                {
                    var xd = (DBDictionary)tr.GetObject(lt.ExtensionDictionary, OpenMode.ForRead);
                    if (xd.Contains("ACAD_LAYERFILTERS"))
                    {
                        var old = (DBDictionary)tr.GetObject(xd.GetAt("ACAD_LAYERFILTERS"), OpenMode.ForWrite);
                        n += old.Count;
                        old.Erase();
                    }
                }
                return $"레이어 필터 {n}개 삭제";
            }, true);
        }

        // ── LYNPX 플롯 안 되는 레이어 조정 ──────────────────────────────────

        [CommandMethod("DAONCAD", "LYNPX", CommandFlags.Session)]
        public void FixNoPlot()
        {
            var s = SettingsStore.Load<NoPlotSettings>("LYNPX");
            if (SettingsDialog.Show("LYNPX", "플롯 안 되는 레이어 조정", "플롯 안 되는 레이어들을 끄기·동결·플롯 가능·삭제·다른 레이어로 정리합니다.", s, Run) == null) return;
            var files = DrawingBatch.AskTargets("정리할");
            if (files == null) return;
            RunOn(files, (db, tr) =>
            {
                var layers = LayerAccess.Read(tr, db);
                var names = layers.Where(l => !l.Plot && !l.Name.Equals("Defpoints", StringComparison.OrdinalIgnoreCase)).Select(l => l.Name).ToList();
                if (names.Count == 0) return "플롯 안 되는 레이어 없음";
                var cur = LayerAccess.Current(tr, db);
                switch (s.Action)
                {
                    case NoPlotAction.Off:
                    case NoPlotAction.Freeze:
                    case NoPlotAction.Plot:
                        var op = s.Action == NoPlotAction.Off ? LayerOp.Off : s.Action == NoPlotAction.Freeze ? LayerOp.Freeze : LayerOp.Plot;
                        var r = LayerRules.Apply(layers, cur, op, names);
                        LayerAccess.Write(tr, db, r);
                        return $"레이어 {r.Changed.Count}개 {(op == LayerOp.Off ? "끔" : op == LayerOp.Freeze ? "동결" : "플롯 가능으로")}";
                    case NoPlotAction.Delete:
                        var move = s.Blocks == BlockOnLayer.Move ? LayerDb.Ensure(tr, db, s.BlockLayer) : ObjectId.Null;
                        var (erased, moved) = LayerDb.EraseOnLayers(tr, db, names, s.Blocks, move, s.Inner);
                        var purged = s.Purge ? LayerDb.Purge(tr, db, names) : new List<string>();
                        return $"객체 {erased}개 삭제, 레이어 {purged.Count}개 퍼지" + (moved > 0 ? $", 블록 {moved}개 옮김" : "");
                    default:
                        var target = LayerDb.Ensure(tr, db, s.MoveLayer);
                        int n = s.Inner ? LayerDb.MergeInto(tr, db, names, target, new LayerDb.MoveOptions())
                                        : MoveInLayouts(tr, db, names, target);
                        var pg = s.Purge ? LayerDb.Purge(tr, db, names) : new List<string>();
                        return $"객체 {n}개를 '{s.MoveLayer}'(으)로 옮김, 레이어 {pg.Count}개 퍼지";
                }
            }, true);
        }

        private static int MoveInLayouts(Transaction tr, Database db, ICollection<string> layers, ObjectId target)
        {
            var set = new HashSet<string>(layers, StringComparer.OrdinalIgnoreCase);
            int n = 0;
            foreach (var btr in LayerDb.Blocks(tr, db, true).ToList())
                foreach (ObjectId id in btr)
                    if (tr.GetObject(id, OpenMode.ForRead) is Entity e && set.Contains(e.Layer) && !(e is Viewport))
                    {
                        ((Entity)tr.GetObject(id, OpenMode.ForWrite, false, true)).LayerId = target;
                        n++;
                    }
            return n;
        }

        // ── LYBYC 객체 색상별 레이어 정리 ───────────────────────────────────

        [CommandMethod("DAONCAD", "LYBYC", CommandFlags.Modal)]
        public void ByColor()
        {
            var s = SettingsStore.Load<ColorLayerSettings>("LYBYC");
            if (SettingsDialog.Show("LYBYC", "객체 색상별 레이어 정리", "객체 색마다 레이어를 만들고 그 레이어로 옮깁니다. 문자·치수·해치·블록은 따로 정할 수 있습니다.", s, Run) == null) return;
            var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n정리할 객체 선택: " });
            if (r.Status != PromptStatus.OK) return;
            var map = LayerNaming.ParseColorMap(s.Map);
            var asked = new Dictionary<string, string>();

            int moved = 0;
            var touched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var locked = LayerDb.Locked(tr, Acad.Db);
                foreach (var id in r.Value.GetObjectIds())
                {
                    var e = (Entity)tr.GetObject(id, OpenMode.ForRead);
                    if (!s.IncludeLocked && locked.Contains(e.Layer)) continue;
                    var fixedLayer = e is DBText || e is MText ? s.TextLayer : e is Dimension || e is Leader || e is MLeader ? s.DimLayer
                        : e is Hatch ? s.HatchLayer : e is BlockReference ? s.BlockLayer : "";
                    var color = e.Color.IsByLayer ? ((LayerTableRecord)tr.GetObject(e.LayerId, OpenMode.ForRead)).Color : e.Color;
                    string layer;
                    if (!string.IsNullOrWhiteSpace(fixedLayer)) layer = fixedLayer.Trim();
                    else
                    {
                        var key = color.IsByAci ? color.ColorIndex.ToString() : $"{color.Red}-{color.Green}-{color.Blue}";
                        if (s.Mode == ColorLayerMode.Ask)
                        {
                            if (!asked.TryGetValue(key, out layer))
                            {
                                layer = Acad.GetString($"색 {key} 객체의 레이어 이름 <{s.Prefix}{key}>: ", true)?.Trim();
                                if (layer == null) return;
                                if (layer.Length == 0) layer = s.Prefix + key;
                                asked[key] = layer;
                            }
                        }
                        else layer = color.IsByAci ? LayerNaming.ColorLayer(color.ColorIndex, s.Mode == ColorLayerMode.List ? map : null, s.Prefix) : s.Prefix + key;
                    }
                    layer = LayerNaming.Clean(layer);
                    var lid = LayerDb.Ensure(tr, Acad.Db, layer);
                    var rec = (LayerTableRecord)tr.GetObject(lid, OpenMode.ForRead);
                    if (string.IsNullOrWhiteSpace(fixedLayer) && rec.Color.ColorIndex == 7 && !(color.IsByAci && color.ColorIndex == 7))
                    {
                        rec.UpgradeOpen();
                        rec.Color = color;
                    }
                    touched.Add(e.Layer);
                    var w = (Entity)tr.GetObject(id, OpenMode.ForWrite, false, true);
                    w.LayerId = lid;
                    if (s.ByLayer && string.IsNullOrWhiteSpace(fixedLayer)) w.ColorIndex = 256;
                    moved++;
                }
                var purged = s.Purge ? LayerDb.Purge(tr, Acad.Db, touched) : new List<string>();
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {moved}개를 정리했습니다." + (purged.Count > 0 ? $" 빈 레이어 {purged.Count}개 퍼지." : ""));
            }
        }

        // ── LYW 레이어 객체 파일로 저장 ─────────────────────────────────────

        [CommandMethod("DAONCAD", "LYW", CommandFlags.Modal)]
        public void LayerToFile()
        {
            var s = SettingsStore.Load<LayerFileSettings>("LYW");
            if (SettingsDialog.Show("LYW", "레이어 객체 파일로 저장", "레이어의 객체(모형 공간)만 따로 도면 파일로 저장합니다.", s, Run) == null) return;
            if (!Acad.Doc.IsNamedDrawing && string.IsNullOrWhiteSpace(s.Folder)) { Acad.Write("\n도면을 먼저 저장하거나 저장 폴더를 지정하세요."); return; }
            var folder = string.IsNullOrWhiteSpace(s.Folder) ? Path.GetDirectoryName(Acad.Doc.Name) : s.Folder.Trim();
            var baseName = Path.GetFileNameWithoutExtension(Acad.Doc.Name);
            Directory.CreateDirectory(folder);

            List<List<string>> groups;
            if (s.Mode == WblockMode.Merged)
            {
                var chosen = LayerInput.ChooseLayers("파일로 저장할 레이어");
                if (chosen == null) return;
                groups = new List<List<string>> { chosen };
            }
            else
            {
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    groups = LayerAccess.Read(tr, Acad.Db).Where(l => !l.IsXref && (s.Include0 || l.Name != "0")).Select(l => new List<string> { l.Name }).ToList();
            }

            int saved = 0;
            foreach (var g in groups)
            {
                var set = new HashSet<string>(g, StringComparer.OrdinalIgnoreCase);
                var ids = new ObjectIdCollection();
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                {
                    var ms = (BlockTableRecord)tr.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(Acad.Db), OpenMode.ForRead);
                    foreach (ObjectId id in ms)
                        if (tr.GetObject(id, OpenMode.ForRead) is Entity e && set.Contains(e.Layer)) ids.Add(id);
                }
                if (ids.Count == 0) continue;
                var file = s.Mode == WblockMode.Merged ? baseName + s.Suffix.TrimEnd('_') : baseName + s.Suffix + LayerNaming.Clean(g[0]);
                var path = Path.Combine(folder, file + ".dwg");
                using (var outDb = Acad.Db.Wblock(ids, Point3d.Origin))
                    outDb.SaveAs(path, DwgVersion.Current);
                saved++;
                Acad.Write($"\n  {Path.GetFileName(path)} — 객체 {ids.Count}개");
            }
            Acad.Write($"\n파일 {saved}개를 저장했습니다: {folder}");
        }

        // ── LYDEL 지정 레이어 일괄 삭제 ─────────────────────────────────────

        [CommandMethod("DAONCAD", "LYDEL", CommandFlags.Session)]
        public void DeleteLayers()
        {
            var s = SettingsStore.Load<DeleteLayerSettings>("LYDEL");
            List<string> names;
            using (Acad.Doc.LockDocument())
            {
                if (SettingsDialog.Show("LYDEL", "지정 레이어 일괄 삭제", "지정한 레이어와 그 레이어의 객체를 지웁니다. 0·Defpoints·외부참조 레이어 자체는 지워지지 않습니다.", s,
                        new[] { new DialogAction("go", "레이어 고르기") }) == null) return;
                names = LayerInput.ChooseLayers("삭제할 레이어");
            }
            if (names == null) return;
            Acad.Write($"\n삭제할 레이어: {string.Join(", ", names.Take(12))}{(names.Count > 12 ? " …" : "")}");
            var files = DrawingBatch.AskTargets("레이어를 지울");
            if (files == null) return;
            if (files.Count > 0 && Acad.AskYesNo("여러 도면에서 지우면 되돌릴 수 없습니다 (.bak 사본은 남김). 계속할까요?", false) != true) return;
            RunOn(files, (db, tr) =>
            {
                var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
                var here = names.Where(lt.Has).ToList();
                if (here.Count == 0) return "해당 레이어 없음";
                if (here.Any(n => lt[n] == db.Clayer)) db.Clayer = lt["0"];
                var move = s.Blocks == BlockOnLayer.Move ? LayerDb.Ensure(tr, db, s.MoveLayer) : ObjectId.Null;
                var (erased, moved) = LayerDb.EraseOnLayers(tr, db, here, s.Blocks, move, s.Inner);
                var purged = LayerDb.Purge(tr, db, here);
                return $"객체 {erased}개, 레이어 {purged.Count}개 삭제" + (moved > 0 ? $", 블록 {moved}개 옮김" : "")
                    + (purged.Count < here.Count ? $" (지우지 못한 레이어 {here.Count - purged.Count}개 — 블록 안에서 쓰이거나 0·Defpoints)" : "");
            }, true);
        }

        // ── LYMRG 레이어 병합 ───────────────────────────────────────────────

        [CommandMethod("DAONCAD", "LYMRG", CommandFlags.Modal)]
        public void Merge()
        {
            var s = SettingsStore.Load<MergeSettings>("LYMRG");
            var sources = LayerInput.ChooseLayers("병합할 레이어들");
            if (sources == null) return;
            var target = LayerInput.ChooseOne("이 레이어로 병합");
            if (target == null) return;
            sources = sources.Where(n => !string.Equals(n, target, StringComparison.OrdinalIgnoreCase)).ToList();
            if (sources.Count == 0) return;
            if (SettingsDialog.Show("LYMRG", "레이어 병합", $"레이어 {sources.Count}개를 '{target}'(으)로 합칩니다.", s, new[] { new DialogAction("go", "병합") }) == null) return;

            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var tid = LayerDb.Ensure(tr, Acad.Db, target);
                var lt = (LayerTable)tr.GetObject(Acad.Db.LayerTableId, OpenMode.ForRead);
                if (sources.Any(n => lt.Has(n) && lt[n] == Acad.Db.Clayer)) Acad.Db.Clayer = tid;
                int n = LayerDb.MergeInto(tr, Acad.Db, sources, tid, new LayerDb.MoveOptions { Color = s.Color, Linetype = s.Linetype });
                var purged = s.Purge ? LayerDb.Purge(tr, Acad.Db, sources) : new List<string>();
                global::DaonCad.Core.AnnotationFont.Commit(tr);
                Acad.Write($"\n객체 {n}개를 '{target}'(으)로 병합했습니다." + (purged.Count > 0 ? $" 레이어 {purged.Count}개 퍼지." : ""));
            }
        }
    }
}

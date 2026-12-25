using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using DaonCad.Core;

namespace DaonCad.General.Layer
{
    /// <summary>레이어 관리 명령들이 함께 쓰는 입력: 레이어 여러 개 고르기, 색 고르기, 선종류·특성 적용</summary>
    internal static class LayerInput
    {
        /// <summary>
        /// 레이어 여러 개: [목록(L)/객체 선택(O)/이름 조건(N)]. 취소하면 null.
        /// </summary>
        public static List<string> ChooseLayers(string title, bool includeXref = false)
        {
            var k = Acad.AskKeyword($"{title} [목록(L)/객체 선택(O)/이름 조건(N)] <목록>: ", new[] { "L", "O", "N" }, "L");
            if (k == null) return null;
            List<LayerState> all;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
                all = LayerAccess.Read(tr, Acad.Db).Where(l => includeXref || !l.IsXref).OrderBy(l => l.Name, LayerNaming.NaturalComparer.Instance).ToList();

            if (k == "N")
            {
                var p = Acad.GetString("레이어 이름에 포함된 글자 (와일드카드 *, ? 가능, 쉼표로 여러 개): ", true);
                if (string.IsNullOrWhiteSpace(p)) return null;
                var hit = all.Where(l => LayerRules.NameMatches(l.Name, p)).Select(l => l.Name).ToList();
                Acad.Write($"\n맞는 레이어 {hit.Count}개");
                return hit.Count > 0 ? hit : null;
            }
            if (k == "O")
            {
                var r = Acad.Ed.GetSelection(new PromptSelectionOptions { MessageForAdding = "\n레이어를 가져올 객체 선택: " });
                if (r.Status != PromptStatus.OK) return null;
                var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                using (var tr = Acad.Db.TransactionManager.StartTransaction())
                    foreach (var id in r.Value.GetObjectIds()) set.Add(((Entity)tr.GetObject(id, OpenMode.ForRead)).Layer);
                Acad.Write($"\n레이어: {string.Join(", ", set.Take(10))}{(set.Count > 10 ? " …" : "")}");
                return set.ToList();
            }
            var chosen = ListPicker.Choose(title, all.Select(l => l.Name).ToList(), true, all.Select(LayerChangeCommands.Badge).ToList());
            return chosen == null || chosen.Count == 0 ? null : chosen.Select(i => all[i].Name).ToList();
        }

        /// <summary>대상 레이어 하나: 목록에서 고르거나 E로 새 이름 입력. 객체 선택은 호출하는 쪽에서.</summary>
        public static string ChooseOne(string title)
        {
            var k = Acad.AskKeyword($"{title} [목록(N)/이름 입력(E)] <목록>: ", new[] { "N", "E" }, "N");
            if (k == null) return null;
            if (k == "E")
            {
                var n = Acad.GetString("레이어 이름 (없으면 새로 만듦): ", true)?.Trim();
                if (string.IsNullOrEmpty(n)) return null;
                if (!LayerNaming.IsValid(n)) { Acad.Write($"\n레이어 이름에 쓸 수 없는 글자가 있습니다: {LayerNaming.Invalid}"); return null; }
                return n;
            }
            return LayerChangeCommands.ChooseLayer(title);
        }

        /// <summary>색 고르기: 화면이 있으면 캐드 색상 창, 콘솔이면 번호 입력. 취소하면 null.</summary>
        public static Color AskColor(Color initial = null)
        {
            if (Acad.IsConsole)
            {
                var s = Acad.GetString("색상 번호 또는 R,G,B: ", true);
                return ParseColor(s);
            }
            return ColorDialog(initial);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Color ColorDialog(Color initial)
        {
            var dlg = new Autodesk.AutoCAD.Windows.ColorDialog { IncludeByBlockByLayer = false };
            if (initial != null) dlg.Color = initial;
            return dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK ? dlg.Color : null;
        }

        public static Color ParseColor(string text)
        {
            if (!LayerNaming.ParseColor(text, out var aci, out var r, out var g, out var b)) return null;
            return aci > 0 ? Color.FromColorIndex(ColorMethod.ByAci, (short)aci) : Color.FromRgb(r, g, b);
        }

        public static string ColorText(Color c) =>
            c == null ? "" : c.IsByAci ? c.ColorIndex.ToString() : $"{c.Red},{c.Green},{c.Blue}";

        /// <summary>선종류 id. 도면에 없으면 acadiso.lin에서 불러오고, 그래도 없으면 Continuous.</summary>
        public static ObjectId Linetype(Transaction tr, Database db, string name)
        {
            var lt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
            if (string.IsNullOrWhiteSpace(name)) return lt["Continuous"];
            if (lt.Has(name)) return lt[name];
            foreach (var file in new[] { "acadiso.lin", "acad.lin" })
            {
                try
                {
                    db.LoadLineTypeFile(name, file);
                    lt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
                    if (lt.Has(name)) return lt[name];
                }
                catch (Autodesk.AutoCAD.Runtime.Exception) { }
            }
            return lt["Continuous"];
        }

        public static string LinetypeName(Transaction tr, ObjectId id) =>
            ((LinetypeTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name;

        /// <summary>엑셀 범위를 줄마다 글자 배열로. 엑셀이 없거나 취소하면 null.</summary>
        public static List<string[]> ExcelRows(string prompt)
        {
            var app = ExcelLink.GetExcel(false);
            if (app == null) return null;
            var range = ExcelLink.PickRange(app, prompt);
            if (range == null) return null;
            var v = ExcelLink.Values(range);
            var rows = new List<string[]>();
            for (int i = 0; i < v.GetLength(0); i++)
            {
                var row = new string[v.GetLength(1)];
                for (int j = 0; j < row.Length; j++) row[j] = Convert.ToString(v[i, j], System.Globalization.CultureInfo.InvariantCulture) ?? "";
                rows.Add(row);
            }
            return rows;
        }
    }
}

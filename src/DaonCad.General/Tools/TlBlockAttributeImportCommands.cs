using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tools.TlBlockAttributeImportCommands))]
namespace DaonCad.General.Tools
{
    /// <summary>BLOCKATTREXPORT 형식 CSV의 HANDLE+TAG 값으로 블록 속성을 갱신한다.</summary>
    public sealed class TlBlockAttributeImportCommands
    {
        [CommandMethod("DAONCAD", "BLOCKATTRIMPORT", CommandFlags.Modal)]
        public void Import()
        {
            var file = PickOpen(); if (string.IsNullOrWhiteSpace(file) || !File.Exists(file)) return;
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in File.ReadAllLines(file, Encoding.UTF8)) { var f = Csv(line); if (f.Count >= 8 && !string.Equals(f[0], "HANDLE", StringComparison.OrdinalIgnoreCase)) values[f[0] + "\u001f" + f[6]] = f[7]; }
            if (values.Count == 0) { Acad.Write("\n적용할 블록 속성 행이 없습니다."); return; }
            var changed = 0; var missed = values.Count;
            using (var tr = Acad.Db.TransactionManager.StartTransaction())
            {
                var space = (BlockTableRecord)tr.GetObject(Acad.Db.CurrentSpaceId, OpenMode.ForRead);
                foreach (ObjectId id in space)
                {
                    var block = tr.GetObject(id, OpenMode.ForRead) as BlockReference; if (block == null) continue;
                    foreach (ObjectId attId in block.AttributeCollection)
                    {
                        var att = tr.GetObject(attId, OpenMode.ForWrite) as AttributeReference; if (att == null) continue;
                        if (values.TryGetValue(block.Handle + "\u001f" + att.Tag, out var value)) { if (att.TextString != value) { att.TextString = value; changed++; } missed--; }
                    }
                }
                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }
            Acad.Write("\n블록 속성 CSV 반영: 변경 " + changed.ToString("N0") + "개" + (missed > 0 ? ", 도면에서 찾지 못한 행 " + missed.ToString("N0") + "개" : ""));
        }
        private static List<string> Csv(string text) { var r = new List<string>(); var b = new StringBuilder(); var q = false; for (var i = 0; i < text.Length; i++) { if (text[i] == '\"') { if (q && i + 1 < text.Length && text[i + 1] == '\"') { b.Append('\"'); i++; } else q = !q; } else if (text[i] == ',' && !q) { r.Add(b.ToString()); b.Clear(); } else b.Append(text[i]); } r.Add(b.ToString()); return r; }
        private static string PickOpen() { if (Acad.IsConsole) return Acad.GetString("블록 속성 CSV 경로 (엔터 = 취소): ", true)?.Trim('\"'); var dlg = new Microsoft.Win32.OpenFileDialog { Title = "다온CAD - 블록 속성 CSV 불러오기", Filter = "CSV (*.csv)|*.csv", CheckFileExists = true }; return dlg.ShowDialog() == true ? dlg.FileName : null; }
    }
}

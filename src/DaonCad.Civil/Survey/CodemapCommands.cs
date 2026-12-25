using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.Civil.Survey.CodemapCommands))]

namespace DaonCad.Civil.Survey
{
    /// <summary>측점코드표 설정 — 코드를 심볼 블록에 연결.</summary>
    public sealed class CodemapSettings
    {
        [Setting("코드=블록 목록 (세미콜론으로 구분)", "코드표", Tip = "예: t=C0236241; mh=맨홀; g=가로등  (코드와 블록 이름이 같으면 '코드=' 생략 가능)")]
        public string CodeMap { get; set; } = "";

        [Setting("심볼 블록이 각각 개별 파일로 있음", "심볼 위치", Tip = "체크: 폴더 안에 코드별 dwg / 해제: 블록 여러 개가 든 dwg 하나 (비우면 현재 도면 블록)")]
        public bool SymbolsAreFiles { get; set; }

        [Setting("블록 경로 (폴더 또는 dwg, 비우면 현재 도면)", "심볼 위치")]
        public string SymbolPath { get; set; } = "";

        [Setting("심볼 레이어", "심볼", Pick = PickKind.Layer)]
        public string SymbolLayer { get; set; } = "DC-측량-심볼";

        [Setting("심볼 축척", "심볼")]
        public double SymbolScale { get; set; } = 1;

        [Setting("한 점 여러 심볼 구분 문자", "심볼")]
        public string SymbolSeparator { get; set; } = "+";

        [Setting("엑셀 셀 지정 후 엑셀 최소화", "엑셀")]
        public bool MinimizeExcel { get; set; } = true;
    }

    /// <summary>
    /// 측점코드표 관리 (CODESET).
    /// 측량 현장에서 쓰는 측점 코드(예: t=나무, mh=맨홀, g=가로등)를 심볼 블록에 연결하는
    /// 코드표를 편집·엑셀/파일에서 불러오기·파일로 저장·블록 확인하고, [SVI 좌표 가져오기]의 심볼 설정에 적용한다.
    /// </summary>
    public sealed class CodemapCommands
    {
        [CommandMethod("DAONCAD", "CODESET", CommandFlags.Modal)]
        public void Run()
        {
            const string code = "CODESET";
            var s = SettingsStore.Load<CodemapSettings>(code);
            string info = Describe(s);
            while (true)
            {
                var key = SettingsDialog.Show(code, "측점코드표",
                    "측점 코드를 심볼 블록에 연결하는 코드표를 편집·저장하고, SVI 좌표 가져오기 심볼 설정에 적용합니다.",
                    s, new[]
                    {
                        new DialogAction("APPLY", "SVI에 적용"),
                        new DialogAction("XL", "엑셀에서 등록"),
                        new DialogAction("LOAD", "파일 불러오기"),
                        new DialogAction("SAVE", "파일로 저장"),
                        new DialogAction("FROMSVI", "SVI 설정 가져오기"),
                        new DialogAction("CHECK", "블록 확인"),
                    }, info);
                if (key == null) return;
                switch (key)
                {
                    case "APPLY":
                        Apply(s);
                        SettingsStore.Save(code, s);
                        return;
                    case "XL": info = FromExcel(s) ?? info; break;
                    case "LOAD": info = Load(s) ?? info; break;
                    case "SAVE": info = Save(s) ?? info; break;
                    case "FROMSVI":
                        var c = SettingsStore.Load<CoordImportSettings>("SVI");
                        s.CodeMap = c.SymbolMap ?? ""; s.SymbolsAreFiles = c.SymbolsAreFiles; s.SymbolPath = c.SymbolPath ?? "";
                        s.SymbolLayer = c.SymbolLayer; s.SymbolScale = c.SymbolScale; s.SymbolSeparator = c.SymbolSeparator;
                        info = "SVI 설정을 가져왔습니다.\n" + Describe(s);
                        break;
                    case "CHECK": info = Check(s); break;
                }
                SettingsStore.Save(code, s);
            }
        }

        /// <summary>"t=C0236241; mh=맨홀; g" → (코드, 블록). 같은 코드는 뒤의 것이 이김.</summary>
        internal static List<(string Code, string Block)> Parse(string map)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();
            foreach (var part in (map ?? "").Split(new[] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split(new[] { '=' }, 2);
                string c = kv[0].Trim(), b = (kv.Length > 1 ? kv[1] : kv[0]).Trim();
                if (c.Length == 0 || b.Length == 0) continue;
                if (!d.ContainsKey(c)) order.Add(c);
                d[c] = b;
            }
            return order.Select(c => (c, d[c])).ToList();
        }

        internal static string Join(IEnumerable<(string Code, string Block)> list)
            => string.Join("; ", list.Select(x => string.Equals(x.Code, x.Block, StringComparison.OrdinalIgnoreCase) ? x.Code : x.Code + "=" + x.Block));

        private static string Describe(CodemapSettings s)
        {
            var list = Parse(s.CodeMap);
            if (list.Count == 0) return "등록된 코드가 없습니다. 직접 입력하거나 엑셀·파일에서 등록하세요.";
            return $"코드 {list.Count}개: " + string.Join(", ", list.Take(10).Select(x => x.Code + "→" + x.Block)) + (list.Count > 10 ? " …" : "");
        }

        private static void Apply(CodemapSettings s)
        {
            var list = Parse(s.CodeMap);
            var c = SettingsStore.Load<CoordImportSettings>("SVI");
            c.UseSymbols = list.Count > 0;
            c.SymbolMap = Join(list);
            c.SymbolsAreFiles = s.SymbolsAreFiles;
            c.SymbolPath = s.SymbolPath ?? "";
            c.SymbolLayer = s.SymbolLayer;
            c.SymbolScale = s.SymbolScale > 0 ? s.SymbolScale : 1;
            c.SymbolSeparator = string.IsNullOrEmpty(s.SymbolSeparator) ? "+" : s.SymbolSeparator;
            SettingsStore.Save("SVI", c);
            Acad.Write($"\n코드 {list.Count}개를 [SVI 좌표 가져오기] 심볼 설정에 적용했습니다" + (list.Count > 0 ? " (코드별 심볼 블록 넣기 켜짐)." : " (코드표가 비어 심볼 넣기를 껐습니다)."));
        }

        private static string FromExcel(CodemapSettings s)
        {
            var app = ExcelLink.GetExcel(false);
            if (app == null) return "엑셀 파일을 먼저 열어 주세요.";
            var range = ExcelLink.PickRange(app, "코드와 블록 이름이 있는 셀 범위를 선택하세요 (2열).", s.MinimizeExcel);
            if (range == null) return null;
            object[,] v = ExcelLink.Values(range);
            if (v.GetLength(1) < 2) return "코드, 블록 이름 두 열을 선택해야 합니다.";
            var list = Parse(s.CodeMap);
            int n = 0;
            for (int i = 0; i < v.GetLength(0); i++)
            {
                var c = Convert.ToString(v[i, 0], CultureInfo.InvariantCulture)?.Trim();
                var b = Convert.ToString(v[i, 1], CultureInfo.InvariantCulture)?.Trim();
                if (string.IsNullOrEmpty(c) || string.IsNullOrEmpty(b)) continue;
                list.RemoveAll(x => string.Equals(x.Code, c, StringComparison.OrdinalIgnoreCase));
                list.Add((c, b)); n++;
            }
            s.CodeMap = Join(list);
            return $"엑셀에서 {n}개 등록 (같은 코드는 새 값으로 바꿈).\n" + Describe(s);
        }

        /// <summary>코드표 파일: 한 줄에 "코드,블록" (쉼표·탭·= 구분, # 줄은 주석)</summary>
        private static string Load(CodemapSettings s)
        {
            var path = Acad.PickFile("측점코드표 파일 선택", "코드표 (*.csv;*.txt)|*.csv;*.txt|모든 파일 (*.*)|*.*");
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            var text = Pipe.PipeNetImport.ReadTextAuto(path);
            var list = new List<(string, string)>();
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim().TrimStart('﻿');
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var kv = line.Split(new[] { ',', '\t', '=' }, 2);
                string c = kv[0].Trim().Trim('"'), b = (kv.Length > 1 ? kv[1] : kv[0]).Trim().Trim('"');
                if (c.Length == 0 || b.Length == 0 || (list.Count == 0 && (c == "코드" || c.Equals("CODE", StringComparison.OrdinalIgnoreCase)))) continue;
                list.Add((c, b));
            }
            if (list.Count == 0) return "파일에서 코드를 찾지 못했습니다 (한 줄에 '코드,블록').";
            s.CodeMap = Join(Parse(Join(list)));
            return $"{Path.GetFileName(path)}에서 {list.Count}개 불러옴.\n" + Describe(s);
        }

        private static string Save(CodemapSettings s)
        {
            var list = Parse(s.CodeMap);
            if (list.Count == 0) return "저장할 코드가 없습니다.";
            var path = Section.Tables.PickSaveFile("측점코드표 저장", "CSV (*.csv)|*.csv", "측점코드표.csv");
            if (string.IsNullOrEmpty(path)) return null;
            var sb = new StringBuilder("코드,블록\r\n");
            foreach (var x in list) sb.Append(x.Code).Append(',').Append(x.Block).Append("\r\n");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            return $"코드 {list.Count}개 저장: {path}";
        }

        /// <summary>코드표의 블록이 실제로 있는지: 개별 파일이면 폴더의 dwg, 블록 도면이면 그 도면, 경로가 비면 현재 도면.</summary>
        private static string Check(CodemapSettings s)
        {
            var list = Parse(s.CodeMap);
            if (list.Count == 0) return "확인할 코드가 없습니다.";
            var missing = new List<string>();
            string path = (s.SymbolPath ?? "").Trim().Trim('"');
            try
            {
                if (s.SymbolsAreFiles)
                {
                    if (!Directory.Exists(path)) return "블록 폴더가 없습니다: " + path;
                    foreach (var x in list) if (!File.Exists(Path.Combine(path, x.Block + ".dwg"))) missing.Add(x.Code + "→" + x.Block + ".dwg");
                }
                else
                {
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    void Collect(Database db)
                    {
                        using (var tr = db.TransactionManager.StartOpenCloseTransaction())
                        {
                            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                            foreach (ObjectId id in bt) names.Add(((BlockTableRecord)tr.GetObject(id, OpenMode.ForRead)).Name);
                        }
                    }
                    if (path.Length == 0) Collect(Acad.Db);
                    else
                    {
                        if (!File.Exists(path)) return "블록 도면이 없습니다: " + path;
                        using (var db = new Database(false, true)) { db.ReadDwgFile(path, FileOpenMode.OpenForReadAndAllShare, true, ""); Collect(db); }
                    }
                    foreach (var x in list) if (!names.Contains(x.Block)) missing.Add(x.Code + "→" + x.Block);
                }
            }
            catch (System.Exception ex) { return "블록 확인 실패: " + ex.Message; }
            string where = s.SymbolsAreFiles ? "폴더" : path.Length == 0 ? "현재 도면" : Path.GetFileName(path);
            return missing.Count == 0
                ? $"코드 {list.Count}개의 블록이 모두 {where}에 있습니다."
                : $"{where}에 없는 블록 {missing.Count}개: " + string.Join(", ", missing.Take(15)) + (missing.Count > 15 ? " …" : "");
        }
    }
}

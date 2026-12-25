using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Autodesk.AutoCAD.DatabaseServices;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace DaonCad.Core
{
    public sealed class DrawingBatchResult
    {
        public string Path { get; set; }
        public bool Success { get; set; }
        public bool Saved { get; set; }
        public string BackupPath { get; set; }
        public string Message { get; set; }
    }

    /// <summary>
    /// 여러 도면 일괄 처리: 대상 도면을 고르고, 열려 있는 도면은 그 도면에서, 닫힌 도면은 화면 없이 열어 처리한 뒤 저장한다.
    /// 저장 전에 같은 폴더에 .bak 사본을 남긴다(설정). 작업 함수는 넘겨받은 db만 써야 한다(Acad.Db 금지).
    /// </summary>
    public static class DrawingBatch
    {
        /// <summary>
        /// 대상 묻기: [현재 도면(C)/여러 도면(M)]. 현재 도면이면 빈 목록, 여러 도면이면 고른 파일들, 취소하면 null.
        /// </summary>
        public static List<string> AskTargets(string what)
        {
            var k = Acad.AskKeyword($"{what} 대상 [현재 도면(C)/여러 도면(M)] <현재 도면>: ", new[] { "C", "M" }, "C");
            if (k == null) return null;
            if (k == "C") return new List<string>();
            var files = PickDrawings();
            if (files == null || files.Count == 0) return null;
            Acad.Write($"\n대상 도면 {files.Count}개");
            return files;
        }

        public static List<string> PickDrawings()
        {
            if (Acad.IsConsole)
            {
                var s = Acad.GetString("도면 경로 (여러 개는 ; 로 구분): ", true);
                return s?.Split(';').Select(p => p.Trim().Trim('"')).Where(File.Exists).ToList();
            }
            return PickDialog();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static List<string> PickDialog()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "다온CAD — 처리할 도면 선택 (여러 개 가능)",
                Filter = "도면 (*.dwg)|*.dwg",
                Multiselect = true,
                CheckFileExists = true,
            };
            return dlg.ShowDialog() == true ? dlg.FileNames.ToList() : null;
        }

        /// <summary>
        /// 각 도면에 work(db, tr)를 실행. work는 결과 한 줄(로그)을 돌려준다. save=false면 읽기만.
        /// 처리한 도면 수.
        /// </summary>
        public static int Run(IList<string> files, Func<Database, Transaction, string> work, bool save, bool backup = true)
            => RunDetailed(files, work, save, backup).Count(x => x.Success);

        public static IReadOnlyList<DrawingBatchResult> RunDetailed(IList<string> files, Func<Database, Transaction, string> work, bool save, bool backup = true)
        {
            var results = new List<DrawingBatchResult>();
            foreach (var path in files)
            {
                var name = Path.GetFileName(path);
                var result = new DrawingBatchResult { Path = path };
                try
                {
                    var open = AcApp.DocumentManager.Cast<Autodesk.AutoCAD.ApplicationServices.Document>()
                        .FirstOrDefault(d => string.Equals(Path.GetFullPath(d.Name), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
                    string msg;
                    if (open != null)
                    {
                        using (open.LockDocument())
                        using (var tr = open.Database.TransactionManager.StartTransaction())
                        {
                            msg = Within(open.Database, () => work(open.Database, tr));
                            global::DaonCad.Core.AnnotationFont.Commit(tr);
                            if (save)
                            {
                                if (open.IsReadOnly) throw new IOException("읽기 전용 도면은 저장할 수 없습니다.");
                                if (backup) { result.BackupPath = UniqueBackupPath(path); File.Copy(path, result.BackupPath, false); }
                                open.Database.SaveAs(path, true, open.Database.OriginalFileVersion, open.Database.SecurityParameters);
                                result.Saved = true;
                            }
                        }
                    }
                    else
                    {
                        using (var db = new Database(false, true))
                        {
                            db.ReadDwgFile(path, FileShare.ReadWrite, false, "");
                            db.CloseInput(true);
                            using (var tr = db.TransactionManager.StartTransaction())
                            {
                                msg = Within(db, () => work(db, tr));
                                global::DaonCad.Core.AnnotationFont.Commit(tr);
                            }
                            if (save)
                            {
                                if (backup) { result.BackupPath = UniqueBackupPath(path); File.Copy(path, result.BackupPath, false); }
                                db.SaveAs(path, db.OriginalFileVersion);
                                result.Saved = true;
                            }
                        }
                    }
                    Acad.Write($"\n  {name}: {msg}");
                    result.Success = true;
                    result.Message = msg;
                }
                catch (System.Exception ex)
                {
                    result.Message = ex.Message;
                    Acad.Write($"\n  {name}: 실패 — {ex.Message}");
                }
                results.Add(result);
            }
            return results;
        }

        public static string UniqueBackupPath(string sourcePath)
        {
            string folder = Path.GetDirectoryName(sourcePath) ?? "";
            string stem = Path.GetFileNameWithoutExtension(sourcePath);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff");
            string path = Path.Combine(folder, stem + "." + stamp + ".bak");
            for (int i = 1; File.Exists(path); i++) path = Path.Combine(folder, stem + "." + stamp + "_" + i + ".bak");
            return path;
        }

        /// <summary>작업 중에는 그 도면을 작업 도면(WorkingDatabase)으로 둔다 (문자 정렬·퍼지 등이 작업 도면을 쓴다)</summary>
        private static string Within(Database db, Func<string> f)
        {
            var prev = HostApplicationServices.WorkingDatabase;
            HostApplicationServices.WorkingDatabase = db;
            try { return f(); }
            finally { HostApplicationServices.WorkingDatabase = prev; }
        }
    }
}

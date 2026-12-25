using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.GraphicsInterface;
using Autodesk.AutoCAD.Runtime;
using DaonCad.Core;

[assembly: CommandClass(typeof(DaonCad.General.Tx.FontFixCommands))]

namespace DaonCad.General.Tx
{
    public sealed class FontFixQuickSettings
    {
        [Setting("대체 기본 글꼴 (트루타입 또는 폰트명)", "복구 설정")]
        public string TargetFont { get; set; } = "맑은 고딕";

        [Setting("대체 큰 글꼴 (SHX 한글 폰트)", "복구 설정")]
        public string TargetBigFont { get; set; } = "whgtxt.shx";

        [Setting("여러 줄 문자(MTEXT) 내부 글꼴 강제 태그 제거", "복구 설정")]
        public bool StripMTextTags { get; set; } = true;
    }

    /// <summary>
    /// 물음표(???)로 깨지거나 누락된 도면 글꼴 원클릭 일괄 복구 명령 (FONTFIX)
    /// </summary>
    public sealed class FontFixCommands
    {
        [CommandMethod("DAONCAD", "FONTFIX", CommandFlags.Modal)]
        public void FixFontOneClick()
        {
            var doc = Acad.Doc;
            if (doc == null) return;
            var db = doc.Database;
            var ed = doc.Editor;

            var s = SettingsStore.Load<FontFixQuickSettings>("FONTFIX");

            // 설치된 폰트 목록 수집
            var installed = CollectInstalledFonts();

            int fixedStyles = 0;
            int updatedTexts = 0;

            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                var tst = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
                var fixedStyleIds = new HashSet<ObjectId>();

                foreach (ObjectId stId in tst)
                {
                    var rec = (TextStyleTableRecord)tr.GetObject(stId, OpenMode.ForRead);
                    string prim = rec.FileName;
                    string big = rec.BigFontFileName;
                    if (string.IsNullOrEmpty(prim) && rec.Font.TypeFace != null)
                    {
                        prim = rec.Font.TypeFace;
                    }

                    var diag = FontFixEngine.DiagnoseAndResolve(rec.Name, prim, big, installed, s.TargetFont, "txt.shx", s.TargetBigFont);

                    if (diag.IsMissing)
                    {
                        rec.UpgradeOpen();
                        if (diag.RecommendedPrimary.EndsWith(".shx", StringComparison.OrdinalIgnoreCase))
                        {
                            rec.FileName = diag.RecommendedPrimary;
                            rec.BigFontFileName = diag.RecommendedBigFont;
                        }
                        else
                        {
                            rec.Font = new FontDescriptor(diag.RecommendedPrimary, false, false, 0, 0);
                            rec.FileName = "";
                            rec.BigFontFileName = "";
                        }
                        fixedStyles++;
                        fixedStyleIds.Add(stId);
                        Acad.Write($"\n  [스타일 복구] '{rec.Name}': '{prim}' -> '{diag.RecommendedPrimary}'");
                    }
                }

                // MTEXT 태그 제거 및 텍스트 갱신
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                foreach (ObjectId btrId in bt)
                {
                    var btr = (BlockTableRecord)tr.GetObject(btrId, OpenMode.ForRead);
                    if (btr.IsFromExternalReference || btr.IsDependent) continue;

                    foreach (ObjectId entId in btr)
                    {
                        var ent = tr.GetObject(entId, OpenMode.ForRead) as Entity;
                        if (ent == null) continue;

                        if (ent is MText mt)
                        {
                            bool needUpdate = fixedStyleIds.Contains(mt.TextStyleId);
                            if (s.StripMTextTags && mt.Contents.IndexOf(@"\F", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                mt.UpgradeOpen();
                                mt.Contents = FontFixEngine.StripFontOverrides(mt.Contents);
                                needUpdate = true;
                            }
                            if (needUpdate) updatedTexts++;
                        }
                        else if (ent is DBText dbt && fixedStyleIds.Contains(dbt.TextStyleId))
                        {
                            updatedTexts++;
                        }
                    }
                }

                global::DaonCad.Core.AnnotationFont.Commit(tr);
            }

            // 뷰포트 재생성(Regen)
            try
            {
                ed.Regen();
            }
            catch { }

            Acad.Write($"\n[FONTFIX] 완료: 총 {fixedStyles}개 문자 스타일 복구, {updatedTexts}개 문자 객체 갱신 완료!");
        }

        private static HashSet<string> CollectInstalledFonts()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Windows Fonts 폴더
            try
            {
                var winFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
                if (Directory.Exists(winFonts))
                {
                    foreach (var f in Directory.EnumerateFiles(winFonts))
                    {
                        set.Add(Path.GetFileName(f));
                        set.Add(Path.GetFileNameWithoutExtension(f));
                    }
                }
            }
            catch { }

            // 기본 한글 폰트 추가
            set.Add("맑은 고딕");
            set.Add("굴림");
            set.Add("돋움");
            set.Add("바탕");
            set.Add("궁서");
            set.Add("Malgun Gothic");
            set.Add("Gulim");
            set.Add("gulim.ttc");
            set.Add("malgun.ttf");
            set.Add("txt.shx");
            set.Add("romans.shx");
            set.Add("whgtxt.shx");
            set.Add("ghfont.shx");

            return set;
        }
    }
}

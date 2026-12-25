using System.Linq;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.GraphicsInterface;

namespace DaonCad.Core
{
    /// <summary>다온CAD가 새로 기입하는 문자의 공통 한글 글꼴 정책.</summary>
    public static class AnnotationFont
    {
        public const string StyleName = "DAON_GULIM";
        public const string Typeface = "굴림";
        private static readonly Regex InlineFont = new Regex(@"(?<!\\)\\[Ff][^;]*;", RegexOptions.Compiled);
        private static readonly ConditionalWeakTable<Transaction, List<ObjectId>> Pending = new ConditionalWeakTable<Transaction, List<ObjectId>>();
        public static string RemoveFontOverrides(string text) => AnnotationText.RemoveFontOverrides(text);

        public static void Register(Transaction tr, DBObject obj, bool add)
        {
            tr.AddNewlyCreatedDBObject(obj, add);
            if (add && (obj is DBText || obj is MText || obj is Table || obj is Dimension || obj is MLeader))
                Pending.GetOrCreateValue(tr).Add(obj.ObjectId);
        }

        public static ObjectId Ensure(Transaction tr, Database db)
        {
            var styles = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
            TextStyleTableRecord style;
            if (styles.Has(StyleName))
            {
                style = (TextStyleTableRecord)tr.GetObject(styles[StyleName], OpenMode.ForRead);
                if (style.Font.TypeFace == Typeface && string.IsNullOrEmpty(style.BigFontFileName)) return style.ObjectId;
                style.UpgradeOpen();
            }
            else
            {
                styles.UpgradeOpen();
                style = new TextStyleTableRecord { Name = StyleName, TextSize = 0, XScale = 1 };
                styles.Add(style);
                tr.AddNewlyCreatedDBObject(style, true);
            }
            style.FileName = "gulim.ttc";
            style.BigFontFileName = "";
            style.Font = new FontDescriptor(Typeface, false, false, 129, 34);
            return style.ObjectId;
        }

        public static void Apply(Transaction tr, Entity entity)
        {
            if (!(entity is DBText || entity is MText || entity is Table || entity is Dimension || entity is MLeader)) return;
            var style = Ensure(tr, entity.Database);
            if (entity is DBText text)
            {
                text.TextStyleId = style;
                if (text is AttributeReference ar && ar.IsMTextAttribute)
                {
                    using (var mt = ar.MTextAttribute)
                    { mt.TextStyleId = style; mt.Contents = RemoveFontOverrides(mt.Contents); ar.MTextAttribute = mt; }
                    ar.UpdateMTextAttribute();
                }
                text.AdjustAlignment(entity.Database);
            }
            else if (entity is MText multi)
            { multi.TextStyleId = style; multi.Contents = RemoveFontOverrides(multi.Contents); }
            else if (entity is Table table)
            {
                table.Cells.TextStyleId = style;
                for (int row = 0; row < table.Rows.Count; row++)
                    for (int col = 0; col < table.Columns.Count; col++)
                    {
                        var cell = table.Cells[row, col];
                        string value = cell.TextString;
                        if (InlineFont.IsMatch(value ?? "")) cell.TextString = RemoveFontOverrides(value);
                    }
            }
            else if (entity is Dimension dim) dim.TextStyleId = style;
            else if (entity is MLeader leader)
            {
                leader.TextStyleId = style;
                if (leader.ContentType == ContentType.MTextContent)
                    using (var mt = leader.MText)
                    { if (mt != null) { mt.TextStyleId = style; mt.Contents = RemoveFontOverrides(mt.Contents); leader.MText = mt; } }
            }
        }

        /// <summary>커밋 직전 새 객체에 적용해 개별 생성기의 후속 스타일 지정까지 반영한다.</summary>
        public static void Commit(Transaction tr)
        {
            if (Pending.TryGetValue(tr, out var created))
            {
                foreach (var id in created.Distinct().ToList())
                {
                    if (id.IsErased || id.IsNull) continue;
                    var entity = tr.GetObject(id, OpenMode.ForWrite) as Entity;
                    if (entity != null) Apply(tr, entity);
                }
                Pending.Remove(tr);
            }
            tr.Commit();
        }
    }
}

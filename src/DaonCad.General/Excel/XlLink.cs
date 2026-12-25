using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using DaonCad.Core;

namespace DaonCad.General.Xl
{
    /// <summary>
    /// 도면 ↔ 엑셀 연결 정보: 문자·테이블에 보이지 않는 확장 데이터(XData)로 엑셀 파일·시트·칸 주소를 적어 둔다.
    /// 테이블은 왼쪽 위 칸 주소만 적고 각 칸은 그만큼 떨어진 칸.
    /// </summary>
    internal static class XlLink
    {
        public const string App = "DAONCAD_XL";

        public sealed class Info
        {
            public string Book = "", Sheet = "";
            public int Row, Col;
            public string Address => XlText.Column(Col) + (Row + 1);
            public override string ToString() => $"{Path.GetFileName(Book)} › {Sheet} › {Address}";
        }

        private static void Register(Transaction tr, Database db)
        {
            var rat = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
            if (rat.Has(App)) return;
            rat.UpgradeOpen();
            var r = new RegAppTableRecord { Name = App };
            rat.Add(r);
            global::DaonCad.Core.AnnotationFont.Register(tr, r, true);
        }

        public static void Set(Transaction tr, Entity e, string book, string sheet, int row, int col)
        {
            Register(tr, e.Database);
            if (!e.IsWriteEnabled) e.UpgradeOpen();
            e.XData = new ResultBuffer(
                new TypedValue((int)DxfCode.ExtendedDataRegAppName, App),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, book ?? ""),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, sheet ?? ""),
                new TypedValue((int)DxfCode.ExtendedDataInteger32, row),
                new TypedValue((int)DxfCode.ExtendedDataInteger32, col));
        }

        public static Info Get(Entity e)
        {
            var rb = e.GetXDataForApplication(App);
            if (rb == null) return null;
            var a = rb.AsArray();
            rb.Dispose();
            if (a.Length < 5) return null;
            return new Info { Book = Convert.ToString(a[1].Value), Sheet = Convert.ToString(a[2].Value), Row = Convert.ToInt32(a[3].Value), Col = Convert.ToInt32(a[4].Value) };
        }

        public static void Clear(Entity e)
        {
            if (e.GetXDataForApplication(App) == null) return;
            if (!e.IsWriteEnabled) e.UpgradeOpen();
            e.XData = new ResultBuffer(new TypedValue((int)DxfCode.ExtendedDataRegAppName, App));
        }

        /// <summary>연결된 엑셀 시트. 통합문서가 열려 있지 않으면 연다. 못 찾으면 null.</summary>
        public static dynamic Sheet(dynamic app, Info i, Dictionary<string, dynamic> cache)
        {
            var key = i.Book + "|" + i.Sheet;
            if (cache.TryGetValue(key, out var ws)) return ws;
            dynamic wb = null;
            foreach (dynamic b in app.Workbooks)
                if (string.Equals((string)b.FullName, i.Book, StringComparison.OrdinalIgnoreCase) || string.Equals((string)b.Name, Path.GetFileName(i.Book), StringComparison.OrdinalIgnoreCase)) { wb = b; break; }
            if (wb == null && File.Exists(i.Book)) wb = app.Workbooks.Open(i.Book);
            if (wb == null) { cache[key] = null; return null; }
            try { ws = wb.Worksheets[i.Sheet]; } catch (Exception) { ws = null; }
            cache[key] = ws;
            return ws;
        }
    }
}

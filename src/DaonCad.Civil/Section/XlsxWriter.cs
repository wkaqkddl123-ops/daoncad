using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace DaonCad.Civil.Section
{
    /// <summary>
    /// 외부 라이브러리·엑셀(COM) 설치 없이 ZIP+XML로 유효한 .xlsx 통합문서(단일 시트, inlineStr)를 만든다.
    ///
    /// ★ 다온CAD 엑셀 스타일 원칙 ★
    ///  · 표준양식서식(법령/관공서 지정 서식) → 해당 표준 템플릿을 그대로 준수 (별도로 다뤄야 함)
    ///  · 그 외 일반 보고서 → "다온CAD 고유 스타일" 적용: 제목(굵게·확대) + 다온 브랜드 헤더(색 #2B3A4A)
    /// 여기서는 일반 보고서용 기본 스타일을 제공한다.
    /// </summary>
    public static class XlsxWriter
    {
        // 다온CAD 브랜드 헤더 색 (짙은 남색)
        internal const string BrandHeaderRgb = "FF2B3A4A";

        public static void Write(
            string path,
            string sheetName,
            IList<string> header,
            IEnumerable<object[]> rows,
            string sheetTitle = null,
            bool styled = true)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            string safeName = SanitizeSheet(sheetName ?? "Sheet1");

            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                WriteEntry(zip, "[Content_Types].xml", ContentTypesXml(styled));
                WriteEntry(zip, "_rels/.rels", RootRels());
                WriteEntry(zip, "xl/workbook.xml", WorkbookXml(safeName));
                WriteEntry(zip, "xl/_rels/workbook.xml.rels", WorkbookRels(styled));
                if (styled) WriteEntry(zip, "xl/styles.xml", StylesXml());
                WriteEntry(zip, "xl/worksheets/sheet1.xml", SheetXml(styled, sheetTitle, header, rows));
            }
        }

        private static void WriteEntry(ZipArchive zip, string name, string content)
        {
            var e = zip.CreateEntry(name, CompressionLevel.Optimal);
            using (var s = e.Open())
            using (var w = new StreamWriter(s, new UTF8Encoding(false)))
                w.Write(content);
        }

        private static string SanitizeSheet(string name)
        {
            var sb = new StringBuilder();
            foreach (var ch in name) if (ch != ':' && ch != '\\' && ch != '/' && ch != '?' && ch != '*' && ch != '[' && ch != ']') sb.Append(ch);
            return sb.Length == 0 ? "Sheet1" : sb.ToString();
        }

        private static string Esc(string s) => SecurityElement.Escape(s ?? "") ?? "";

        private static string ContentTypesXml(bool styled) =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
            "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
            "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
            (styled ? "<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>" : "") +
            "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
            "</Types>";

        private static string RootRels() =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
            "</Relationships>";

        private static string WorkbookXml(string sheet) =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
            "<sheets><sheet name=\"" + Esc(sheet) + "\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>";

        private static string WorkbookRels(bool styled) =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
            (styled ? "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>" : "") +
            "</Relationships>";

        private static string StylesXml() =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
            "<numFmts count=\"0\"/>" +
            "<fonts count=\"3\">" +
            "<font><sz val=\"11\"/><name val=\"맑은 고딕\"/></font>" +
            "<font><b/><color rgb=\"FFFFFFFF\"/><sz val=\"11\"/><name val=\"맑은 고딕\"/></font>" +
            "<font><b/><sz val=\"14\"/><name val=\"맑은 고딕\"/></font>" +
            "</fonts>" +
            "<fills count=\"2\">" +
            "<fill><patternFill patternType=\"none\"/></fill>" +
            "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"" + BrandHeaderRgb + "\"/><bgColor indexed=\"64\"/></patternFill></fill>" +
            "</fills>" +
            "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>" +
            "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
            "<cellXfs count=\"3\">" +
            "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
            "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"1\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyFill=\"1\"/>" +
            "<xf numFmtId=\"0\" fontId=\"2\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>" +
            "</cellXfs>" +
            "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
            "<dxfs count=\"0\"/>" +
            "<tableStyles count=\"0\" defaultTableStyle=\"TableStyleMedium9\" defaultPivotStyle=\"PivotStyleLight16\"/>" +
            "</styleSheet>";

        private static string SheetXml(bool styled, string title, IList<string> header, IEnumerable<object[]> rows)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");

            int row = 0;
            // 다온CAD 고유 스타일 제목 행 (강조)
            if (!string.IsNullOrWhiteSpace(title))
            {
                row++;
                sb.Append("<row r=\"").Append(row).Append("\">");
                sb.Append(Cell(Ref(1, row), title, styled ? 2 : 0));
                sb.Append("</row>");
            }
            // 머리글 (다온 브랜드 헤더 색)
            if (header != null && header.Count > 0)
            {
                row++;
                sb.Append("<row r=\"").Append(row).Append("\">");
                for (int c = 0; c < header.Count; c++) sb.Append(Cell(Ref(c + 1, row), header[c], styled ? 1 : 0));
                sb.Append("</row>");
            }
            // 데이터
            foreach (var r in rows)
            {
                if (r == null) continue;
                row++;
                sb.Append("<row r=\"").Append(row).Append("\">");
                for (int c = 0; c < r.Length; c++) sb.Append(Cell(Ref(c + 1, row), r[c], 0));
                sb.Append("</row>");
            }

            sb.Append("</sheetData></worksheet>");
            return sb.ToString();
        }

        private static string Cell(string cellRef, object value, int style)
        {
            string styleAttr = style > 0 ? " s=\"" + style + "\"" : "";
            if (value is double d) return "<c r=\"" + cellRef + "\"" + styleAttr + "><v>" + d.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture) + "</v></c>";
            if (value is int i) return "<c r=\"" + cellRef + "\"" + styleAttr + "><v>" + i + "</v></c>";
            if (value is long l) return "<c r=\"" + cellRef + "\"" + styleAttr + "><v>" + l + "</v></c>";
            string s = value == null ? "" : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "";
            return "<c r=\"" + cellRef + "\"" + styleAttr + " t=\"inlineStr\"><is><t xml:space=\"preserve\">" + Esc(s) + "</t></is></c>";
        }

        private static string Ref(int col, int row)
        {
            var sb = new StringBuilder();
            int c = col;
            while (c > 0) { int m = (c - 1) % 26; sb.Insert(0, (char)('A' + m)); c = (c - 1) / 26; }
            sb.Append(row);
            return sb.ToString();
        }
    }
}

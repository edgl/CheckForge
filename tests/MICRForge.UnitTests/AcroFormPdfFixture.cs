using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using PdfSharp.Pdf.IO;
using Xunit;

namespace MICRForge.UnitTests
{
    internal static class AcroFormPdfFixture
    {
        public static byte[] Create(bool includeForm = true, string fieldType = "Text", string value = "")
        {
            var catalog = includeForm
                ? "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] /NeedAppearances true /DA (/F1 12 Tf 0 g) /DR << /Font << /F1 5 0 R >> >> >> >>"
                : "<< /Type /Catalog /Pages 2 0 R >>";
            var pdfFieldType = fieldType == "Text" ? "/Tx" : fieldType == "Button" ? "/Btn" : "/Ch";
            var fieldValue = fieldType == "Button" ? "/Off" : "(" + Escape(value) + ")";
            var field = "<< /Type /Annot /Subtype /Widget /FT " + pdfFieldType + " /T (Payee) /V " + fieldValue + " /Rect [72 700 300 730] /P 3 0 R /DA (/F1 12 Tf 0 g) /F 4 >>";
            var objects = new[]
            {
                catalog,
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> >> /Annots [4 0 R] /Contents 6 0 R >>",
                field,
                "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
                "<< /Length 0 >>\nstream\n\nendstream"
            };
            var output = new StringBuilder("%PDF-1.4\n");
            var offsets = new List<int> { 0 };
            for (var index = 0; index < objects.Length; index++)
            {
                offsets.Add(Encoding.ASCII.GetByteCount(output.ToString()));
                output.Append(index + 1).Append(" 0 obj\n").Append(objects[index]).Append("\nendobj\n");
            }
            var xrefOffset = Encoding.ASCII.GetByteCount(output.ToString());
            output.Append("xref\n0 ").Append(objects.Length + 1).Append("\n0000000000 65535 f \n");
            for (var index = 1; index < offsets.Count; index++)
                output.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
            output.Append("trailer\n<< /Size ").Append(objects.Length + 1).Append(" /Root 1 0 R >>\nstartxref\n")
                .Append(xrefOffset.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
            return Encoding.ASCII.GetBytes(output.ToString());
        }

        // This fixture has a single Unicode text run. Read that run from the flattened
        // page using PDFsharp's embedded glyph map, even when a VOID stamp follows it.
        public static string ReadPayee(byte[] pdf)
        {
            using (var doc = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Modify))
            {
                Assert.Null(doc.Internals.Catalog.Elements.GetDictionary("/AcroForm"));
                var page = doc.Pages[0];
                Assert.Null(page.Elements.GetArray("/Annots"));
                var content = Encoding.ASCII.GetString(page.Contents.CreateSingleContent().Stream.UnfilteredValue);
                var run = Regex.Match(content, @"(/F\d+) [\d.]+ Tf[^/]*?<([0-9A-F]+)> Tj");
                Assert.True(run.Success, "Missing payee text.");
                var fonts = page.Elements.GetDictionary("/Resources").Elements.GetDictionary("/Font");
                var map = fonts.Elements.GetDictionary(run.Groups[1].Value).Elements.GetDictionary("/ToUnicode");
                var mapping = Encoding.ASCII.GetString(map.Stream.UnfilteredValue);
                var glyphs = Regex.Matches(mapping, @"<([0-9A-F]{4})><\1><([0-9A-F]{4})>").Cast<Match>()
                    .ToDictionary(m => m.Groups[1].Value, m => (char)Convert.ToInt32(m.Groups[2].Value, 16));
                return Regex.Replace(run.Groups[2].Value, "....", m => glyphs[m.Value].ToString());
            }
        }

        private static string Escape(string value)
        {
            return value.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        }
    }
}

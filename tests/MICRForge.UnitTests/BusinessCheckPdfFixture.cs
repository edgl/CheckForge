using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace MICRForge.UnitTests
{
    internal static class BusinessCheckPdfFixture
    {
        private static readonly TextField[] Fields =
        {
            new TextField("IssueDate", 448, 681, 568, 705, 11, 2),
            new TextField("CheckNumber", 500, 742, 568, 764, 11, 2),
            new TextField("PayeeName", 48, 674, 420, 697, 12, 0),
            new TextField("AmountNumeric", 444, 640, 568, 665, 14, 2),
            new TextField("AmountInWords", 48, 620, 568, 638, 10, 0),
            new TextField("Memo", 48, 586, 315, 606, 9, 0),
            new TextField("StubPayee", 48, 439, 294, 461, 9, 0),
            new TextField("StubInvoiceNumber", 302, 439, 446, 461, 9, 0),
            new TextField("StubAmount", 458, 439, 566, 461, 10, 2)
        };

        public static byte[] Create()
        {
            using (var output = new MemoryStream())
            {
                WriteAscii(output, "%PDF-1.7\n%\xE2\xE3\xCF\xD3\n");
                var offsets = new long[15];
                var fieldReferences = new StringBuilder();
                for (var index = 0; index < Fields.Length; index++)
                {
                    if (index > 0)
                        fieldReferences.Append(' ');
                    fieldReferences.Append(5 + index).Append(" 0 R");
                }

                WriteObject(output, offsets, 1,
                    "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [" + fieldReferences +
                    "] /NeedAppearances true /DA (/F1 10 Tf 0 g) /DR << /Font << /F1 14 0 R >> >> >> >>");
                WriteObject(output, offsets, 2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");

                var annotations = new StringBuilder();
                for (var index = 0; index < Fields.Length; index++)
                {
                    if (index > 0)
                        annotations.Append(' ');
                    annotations.Append(5 + index).Append(" 0 R");
                }
                WriteObject(output, offsets, 3,
                    "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 14 0 R >> >> /Annots [" +
                    annotations + "] /Contents 4 0 R >>");
                WriteStreamObject(output, offsets, 4, string.Empty, Encoding.ASCII.GetBytes(CreatePageContent()));

                for (var index = 0; index < Fields.Length; index++)
                    WriteObject(output, offsets, 5 + index, CreateFieldObject(Fields[index]));

                WriteObject(output, offsets, 14, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
                var xrefOffset = output.Position;
                WriteAscii(output, "xref\n0 15\n0000000000 65535 f \n");
                for (var objectNumber = 1; objectNumber < offsets.Length; objectNumber++)
                    WriteAscii(output, offsets[objectNumber].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
                WriteAscii(output, "trailer\n<< /Size 15 /Root 1 0 R >>\nstartxref\n" +
                    xrefOffset.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n");
                return output.ToArray();
            }
        }

        private static string CreatePageContent()
        {
            var content = new StringBuilder();
            content.Append("0.15 0.27 0.38 rg\n");
            AddText(content, 48, 765, 15, "NORTHWIND DEMO INDUSTRIAL SUPPLY, INC.");
            AddText(content, 48, 748, 8, "100 DEMO STREET  |  SAMPLE CITY, ZZ 00000  |  AP@EXAMPLE.INVALID");
            content.Append("1 0 0 rg\n");
            AddText(content, 418, 733, 12, "VOID - DEMO ONLY");
            content.Append("0.10 0.10 0.10 rg\n");
            AddText(content, 496, 772, 7, "CHECK NO.");
            AddText(content, 48, 713, 8, "PAY TO THE ORDER OF");
            AddText(content, 448, 713, 8, "DATE");
            AddText(content, 444, 672, 8, "AMOUNT");
            AddText(content, 48, 644, 8, "AMOUNT IN WORDS");
            AddText(content, 48, 609, 8, "MEMO / INVOICE REFERENCE");
            AddText(content, 390, 609, 8, "AUTHORIZED SIGNATURE  (SAMPLE ONLY)");
            content.Append("0.55 0.60 0.64 RG 0.6 w 48 670 m 420 670 l S 444 637 m 568 637 l S 48 620 m 568 620 l S\n");
            content.Append("0.72 0.74 0.76 RG 0.5 w [3 3] 0 d 18 540 m 594 540 l S [] 0 d\n");
            content.Append("0.10 0.10 0.10 rg\n");
            AddText(content, 48, 505, 10, "DETACHABLE REMITTANCE ADVICE - VOID WITH CHECK");
            AddText(content, 48, 476, 8, "SUPPLIER");
            AddText(content, 302, 476, 8, "INVOICE NUMBER");
            AddText(content, 458, 476, 8, "PAYMENT AMOUNT");
            content.Append("0.55 0.60 0.64 RG 0.5 w 48 435 m 566 435 l S\n");
            content.Append("1 0 0 rg\n");
            AddText(content, 48, 220, 14, "VOID - NOT NEGOTIABLE - NO PAYMENT VALUE");
            content.Append("0.25 0.25 0.25 rg\n");
            AddText(content, 48, 198, 8, "SYNTHETIC TEST DATA ONLY. ROUTING AND ACCOUNT NUMBERS ARE INTENTIONALLY INVALID.");
            AddText(content, 48, 180, 8, "DO NOT PRESENT TO A BANK OR SEND TO A PRINTER CONNECTED TO LIVE CHECK STOCK.");
            return content.ToString();
        }

        private static string CreateFieldObject(TextField field)
        {
            return "<< /Type /Annot /Subtype /Widget /FT /Tx /T (" + field.Name + ") /V () /Rect [" +
                field.Left.ToString(CultureInfo.InvariantCulture) + " " + field.Bottom.ToString(CultureInfo.InvariantCulture) + " " +
                field.Right.ToString(CultureInfo.InvariantCulture) + " " + field.Top.ToString(CultureInfo.InvariantCulture) +
                "] /P 3 0 R /F 4 /DA (/" + field.FontName + " " + field.FontSize.ToString(CultureInfo.InvariantCulture) +
                " Tf 0 g) /Q " + field.Alignment.ToString(CultureInfo.InvariantCulture) + " /Border [0 0 0] /BS << /W 0 >> >>";
        }

        private static void AddText(StringBuilder content, int x, int y, int size, string text)
        {
            content.Append("BT /F1 ").Append(size.ToString(CultureInfo.InvariantCulture)).Append(" Tf ")
                .Append(x.ToString(CultureInfo.InvariantCulture)).Append(' ')
                .Append(y.ToString(CultureInfo.InvariantCulture)).Append(" Td (")
                .Append(EscapePdfString(text)).Append(") Tj ET\n");
        }

        private static string EscapePdfString(string value)
        {
            return value.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        }

        private static void WriteObject(Stream output, long[] offsets, int objectNumber, string value)
        {
            offsets[objectNumber] = output.Position;
            WriteAscii(output, objectNumber.ToString(CultureInfo.InvariantCulture) + " 0 obj\n" + value + "\nendobj\n");
        }

        private static void WriteStreamObject(Stream output, long[] offsets, int objectNumber, string extraDictionary, byte[] streamBytes)
        {
            offsets[objectNumber] = output.Position;
            WriteAscii(output, objectNumber.ToString(CultureInfo.InvariantCulture) + " 0 obj\n<< /Length " +
                streamBytes.Length.ToString(CultureInfo.InvariantCulture) + " " + extraDictionary + " >>\nstream\n");
            output.Write(streamBytes, 0, streamBytes.Length);
            WriteAscii(output, "\nendstream\nendobj\n");
        }

        private static void WriteAscii(Stream output, string value)
        {
            var bytes = Encoding.ASCII.GetBytes(value);
            output.Write(bytes, 0, bytes.Length);
        }

        private sealed class TextField
        {
            public TextField(string name, int left, int bottom, int right, int top, int fontSize, int alignment, string fontName = "F1")
            {
                Name = name;
                Left = left;
                Bottom = bottom;
                Right = right;
                Top = top;
                FontSize = fontSize;
                Alignment = alignment;
                FontName = fontName;
            }

            public string Name { get; private set; }
            public int Left { get; private set; }
            public int Bottom { get; private set; }
            public int Right { get; private set; }
            public int Top { get; private set; }
            public int FontSize { get; private set; }
            public int Alignment { get; private set; }
            public string FontName { get; private set; }
        }
    }
}

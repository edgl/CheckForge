using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using MICRForge.Pdf;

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

        public static string ReadPayee(byte[] pdf)
        {
            using (var document = PdfSharp.Pdf.IO.PdfReader.Open(new MemoryStream(pdf), PdfSharp.Pdf.IO.PdfDocumentOpenMode.Import))
                return document.Internals.Catalog.Elements.GetDictionary("/AcroForm").Elements
                    .GetArray("/Fields").Elements.GetDictionary(0).Elements.GetString("/V");
        }

        private static string Escape(string value)
        {
            return value.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)");
        }
    }

    internal sealed class FakePdfBoxProcessRunner : IExternalProcessRunner
    {
        public readonly List<string> Calls = new List<string>();
        public int ExitCode { get; set; }
        public string LastInputPath { get; private set; }
        public string LastFieldsPath { get; private set; }
        public string LastFieldsData { get; private set; }
        public string LastOutputPath { get; private set; }
        public string LastExecutablePath { get; private set; }

        public ExternalProcessResult Run(string executablePath, string arguments, TimeSpan timeout)
        {
            LastExecutablePath = executablePath;
            Calls.Add(arguments);
            var quoted = Regex.Matches(arguments, "\\\"(?<value>[^\\\"]*)\\\"");
            if (arguments.Contains(" fill "))
            {
                LastInputPath = quoted[1].Groups["value"].Value;
                LastFieldsPath = quoted[2].Groups["value"].Value;
                LastOutputPath = quoted[3].Groups["value"].Value;
                if (ExitCode == 0)
                {
                    LastFieldsData = File.ReadAllText(LastFieldsPath);
                    var encodedValue = LastFieldsData.Split('\t')[1];
                    var value = Encoding.UTF8.GetString(Convert.FromBase64String(encodedValue));
                    File.WriteAllBytes(LastOutputPath, AcroFormPdfFixture.Create(value: value));
                }
            }
            else if (arguments.Contains(" print "))
            {
                LastInputPath = quoted[1].Groups["value"].Value;
            }
            else
                throw new InvalidOperationException("Unexpected PDFBox bridge operation.");

            if (timeout <= TimeSpan.Zero)
                throw new InvalidOperationException("A positive process timeout is required.");
            return new ExternalProcessResult(ExitCode, string.Empty, string.Empty);
        }
    }
}

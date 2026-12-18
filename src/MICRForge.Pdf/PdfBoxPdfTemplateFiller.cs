using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace MICRForge.Pdf
{
    public interface IPdfTemplateFiller
    {
        byte[] Fill(byte[] templatePdf, IDictionary<string, string> mergeFields);
    }

    public sealed class PdfBoxPdfTemplateFiller : IPdfTemplateFiller
    {
        public const int MaximumTemplateBytes = 20 * 1024 * 1024;
        public const int MaximumOutputBytes = 40 * 1024 * 1024;
        private readonly PdfBoxBridgeProcess bridge;

        public PdfBoxPdfTemplateFiller(IExternalProcessRunner processRunner = null, TimeSpan? timeout = null,
            string javaExecutablePath = null, string bridgeJarPath = null)
        {
            bridge = new PdfBoxBridgeProcess(processRunner, timeout ?? TimeSpan.FromMinutes(1), javaExecutablePath, bridgeJarPath);
        }

        public byte[] Fill(byte[] templatePdf, IDictionary<string, string> mergeFields)
        {
            if (templatePdf == null)
                throw new ArgumentNullException(nameof(templatePdf));
            if (templatePdf.Length < 5 || templatePdf.Length > MaximumTemplateBytes)
                throw new InvalidDataException("The PDF template must be no larger than 20 MB.");
            if (mergeFields == null || mergeFields.Count == 0)
                throw new ArgumentException("At least one merge field is required.", nameof(mergeFields));

            var directory = Path.Combine(Path.GetTempPath(), "MICRForge-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            var inputPath = Path.Combine(directory, "template.pdf");
            var fieldsPath = Path.Combine(directory, "fields.txt");
            var outputPath = Path.Combine(directory, "filled.pdf");
            try
            {
                File.WriteAllBytes(inputPath, templatePdf);
                File.WriteAllText(fieldsPath, EncodeFields(mergeFields), new UTF8Encoding(false));

                ExternalProcessResult result;
                try
                {
                    result = bridge.Run("fill", WindowsCommandLine.QuoteArgument(inputPath) + " " +
                        WindowsCommandLine.QuoteArgument(fieldsPath) + " " + WindowsCommandLine.QuoteArgument(outputPath));
                }
                catch (ExternalProcessException exception)
                {
                    throw new InvalidOperationException(exception.TimedOut
                        ? "PDFBox timed out while filling the PDF template."
                        : "Unable to start the bundled PDFBox runtime. Ensure the application package includes its PDFBox runtime and bridge.", exception);
                }

                if (result.ExitCode != 0)
                    throw CreateFillException(result.ExitCode);

                var output = new FileInfo(outputPath);
                if (!output.Exists || output.Length < 5 || output.Length > MaximumOutputBytes)
                    throw new InvalidDataException("The filled PDF is missing, invalid, or exceeds the 40 MB output limit.");
                var filledPdf = File.ReadAllBytes(outputPath);
                if (Encoding.ASCII.GetString(filledPdf, 0, 5) != "%PDF-")
                    throw new InvalidDataException("PDFBox did not produce a valid PDF document.");
                return filledPdf;
            }
            finally
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }

        private static string EncodeFields(IDictionary<string, string> mergeFields)
        {
            var output = new StringBuilder();
            foreach (var field in mergeFields)
            {
                if (field.Key == null || field.Value == null)
                    throw new ArgumentException("Merge field names and values must not be null.", nameof(mergeFields));
                if (output.Length > 0)
                    output.Append('\n');
                output.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(field.Key)));
                output.Append('\t');
                output.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(field.Value)));
            }
            return output.ToString();
        }

        private static Exception CreateFillException(int exitCode)
        {
            switch (exitCode)
            {
                case 21: return new InvalidDataException("PDFBox could not read the PDF template.");
                case 22: return new InvalidDataException("The PDF template must contain AcroForm fields.");
                case 23: return new InvalidDataException("The PDF template does not contain one or more requested merge fields.");
                case 24: return new NotSupportedException("Only AcroForm text fields can be merged.");
                case 25: return new NotSupportedException("Encrypted, digitally signed, and XFA PDF templates are not supported.");
                default: return new InvalidOperationException("PDFBox failed while filling the PDF template.");
            }
        }
    }
}
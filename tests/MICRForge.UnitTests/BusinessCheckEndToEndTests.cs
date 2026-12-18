using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MICRForge.Pdf;
using MICRForge.Printers;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class BusinessCheckEndToEndTests
    {
        [PdfBoxAvailableFact]
        [Trait("Category", "RealIntegration")]
        public void FillsAndRoutesVoidedBusinessCheckPdfToBothCaptureDestinations()
        {
            var repositoryRoot = FindRepositoryRoot();
            var javaPath = Environment.GetEnvironmentVariable("MICRFORGE_JAVA_PATH");
            var bridgePath = Environment.GetEnvironmentVariable("MICRFORGE_PDFBOX_BRIDGE_JAR");
            var templateAssetPath = Path.Combine(repositoryRoot, "examples", "business-check-template.pdf");
            var outputDirectory = Environment.GetEnvironmentVariable("MICRFORGE_E2E_OUTPUT_DIRECTORY");
            if (string.IsNullOrWhiteSpace(outputDirectory))
                outputDirectory = Path.Combine(repositoryRoot, "artifacts", "e2e");
            outputDirectory = Path.GetFullPath(outputDirectory);
            Directory.CreateDirectory(outputDirectory);

            var templatePath = Path.Combine(outputDirectory, "business-check-template.pdf");
            var outputPath = Path.Combine(outputDirectory, "business-check-void.pdf");
            var temporaryDirectory = Path.Combine(Path.GetTempPath(), "MICRForge-BusinessCheckE2E-" + Guid.NewGuid().ToString("N"));
            var auditDirectory = Path.Combine(temporaryDirectory, "audit");
            Directory.CreateDirectory(temporaryDirectory);

            try
            {
                File.Copy(templateAssetPath, templatePath, true);

                var capture = new PdfArtifactCaptureTransport(outputPath);
                var service = new CheckPrintJobService(
                    new PdfBoxPdfTemplateFiller(javaExecutablePath: javaPath, bridgeJarPath: bridgePath),
                    capture,
                    new FilePrintAuditStore(auditDirectory));
                var request = new CheckPrintJobRequest
                {
                    TemplatePdfPath = templatePath,
                    CheckPrinter = "E2E-CAPTURE-CHECK-NOT-A-PRINTER",
                    CopyPrinter = "E2E-CAPTURE-REMITTANCE-NOT-A-PRINTER",
                    JobId = "e2e-business-demo-" + Guid.NewGuid().ToString("N"),
                    MergeFields = CreateBusinessPaymentFields()
                };

                var result = service.Print(request);

                Assert.True(result.Succeeded);
                Assert.Equal(request.CheckPrinter, result.Check.PrinterName);
                Assert.Equal(request.CopyPrinter, result.Copy.PrinterName);
                Assert.Equal(2, capture.Submissions.Count);
                Assert.Equal(request.CheckPrinter, capture.Submissions[0].PrinterName);
                Assert.Equal(request.CopyPrinter, capture.Submissions[1].PrinterName);
                Assert.NotEqual(capture.Submissions[0].Pdf, capture.Submissions[1].Pdf);
                Assert.Equal(capture.Submissions[0].Pdf, File.ReadAllBytes(outputPath));
                var auditFiles = Directory.GetFiles(auditDirectory, "*.audit");
                Assert.Single(auditFiles);
                var audit = File.ReadAllText(auditFiles[0]);
                Assert.Equal(2, audit.Split(new[] { "\tSpoolSubmitted\t" }, StringSplitOptions.None).Length - 1);
                Assert.DoesNotContain("Northwind Demo Supplier LLC", audit);

                var pdf = File.ReadAllBytes(outputPath);
                Assert.True(pdf.Length > 1024);
                Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdf, 0, 5));

                var filler = new PdfBoxPdfTemplateFiller(javaExecutablePath: javaPath, bridgeJarPath: bridgePath);
                Assert.Throws<InvalidDataException>(() => filler.Fill(File.ReadAllBytes(outputPath), CreateBusinessPaymentFields()));
            }
            finally
            {
                if (Directory.Exists(temporaryDirectory))
                    Directory.Delete(temporaryDirectory, true);
            }
        }

        private static IDictionary<string, string> CreateBusinessPaymentFields()
        {
            return new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["IssueDate"] = "12/13/2026",
                ["CheckNumber"] = "0001042",
                ["PayeeName"] = "Northwind Demo Supplier LLC",
                ["AmountNumeric"] = "$1,275.40",
                ["AmountInWords"] = "One thousand two hundred seventy-five and 40/100 dollars",
                ["Memo"] = "Invoice INV-DEMO-8041",
                ["StubPayee"] = "Northwind Demo Supplier LLC",
                ["StubInvoiceNumber"] = "INV-DEMO-8041",
                ["StubAmount"] = "$1,275.40"
            };
        }

        private static string FindRepositoryRoot()
        {
            var directory = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (directory != null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "CheckForge.slnx")))
                    return directory.FullName;
                directory = directory.Parent;
            }
            throw new DirectoryNotFoundException("Could not locate the CheckForge repository root.");
        }

        private sealed class PdfArtifactCaptureTransport : IPdfPrintTransport
        {
            private readonly string outputPath;

            public PdfArtifactCaptureTransport(string outputPath)
            {
                this.outputPath = outputPath;
                Submissions = new List<CapturedSubmission>();
            }

            public IList<CapturedSubmission> Submissions { get; private set; }

            public void Submit(byte[] pdf, string printerName)
            {
                if (Submissions.Count == 0)
                    File.WriteAllBytes(outputPath, pdf);
                else
                    Assert.NotEqual(Submissions[0].Pdf, pdf);
                Submissions.Add(new CapturedSubmission(printerName, (byte[])pdf.Clone()));
            }
        }

        private sealed class CapturedSubmission
        {
            public CapturedSubmission(string printerName, byte[] pdf)
            {
                PrinterName = printerName;
                Pdf = pdf;
            }

            public string PrinterName { get; private set; }
            public byte[] Pdf { get; private set; }
        }
    }
}

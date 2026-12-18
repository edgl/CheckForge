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
        [Fact]
        [Trait("Category", "RealIntegration")]
        public void FillsAndRoutesBusinessCheckAndVoidCopyToBothCaptureDestinations()
        {
            var templatePath = Path.Combine(FindRepositoryRoot(), "examples", "business-check-template.pdf");
            var auditDirectory = Path.Combine(Path.GetTempPath(), "CheckForge-Audit-" + Guid.NewGuid().ToString("N"));
            try
            {
                var capture = new CaptureTransport();
                var filler = new ManagedPdfTemplateFiller();
                var service = new CheckPrintJobService(filler, capture, new FilePrintAuditStore(auditDirectory));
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
                var auditFiles = Directory.GetFiles(auditDirectory, "*.audit");
                Assert.Single(auditFiles);
                var audit = File.ReadAllText(auditFiles[0]);
                Assert.Equal(2, audit.Split(new[] { "\tSpoolSubmitted\t" }, StringSplitOptions.None).Length - 1);
                Assert.DoesNotContain("Northwind Demo Supplier LLC", audit);

                foreach (var submission in capture.Submissions)
                {
                    Assert.Equal("%PDF-", Encoding.ASCII.GetString(submission.Pdf, 0, 5));
                    Assert.Throws<InvalidDataException>(() => filler.Fill(submission.Pdf, request.MergeFields));
                }
            }
            finally
            {
                if (Directory.Exists(auditDirectory))
                    Directory.Delete(auditDirectory, true);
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

        private sealed class CaptureTransport : IPdfPrintTransport
        {
            public List<(string PrinterName, byte[] Pdf)> Submissions { get; } = new List<(string, byte[])>();

            public void Submit(byte[] pdf, string printerName) => Submissions.Add((printerName, pdf));
        }
    }
}

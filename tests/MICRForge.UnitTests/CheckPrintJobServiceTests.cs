using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using MICRForge.Pdf;
using MICRForge.Printers;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class CheckPrintJobServiceTests
    {
        [Fact]
        public void BatchStdinStopsOnAmbiguousCopyAndReportsRemainingOutputs()
        {
            var transport = new FakePdfPrintTransport { FailingPrinter = "copy", AmbiguousFailure = true };
            var audit = new FakeAuditStore();
            var service = CreateService(transport, audit);
            var first = Request("first");
            var second = Request("second");
            first.TemplatePdfBase64 = second.TemplatePdfBase64 = Convert.ToBase64String(AcroFormPdfFixture.Create());
            first.CopyPrinter = "copy";
            first.CopyCount = 3;
            var bytes = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(new[] { first, second }));
            var results = service.ProcessRequestBatch(new MemoryStream(bytes));
            Assert.Equal(2, transport.Calls.Count);
            Assert.Equal("first", audit.RegisteredJobId);
            Assert.Equal("second", results[1].JobId);
            Assert.True(results[0].Copy.StatusAmbiguous);
            Assert.Equal("NotAttempted", results[0].Copies[1].Status);
            Assert.Equal("NotAttempted", results[1].Check.Status);
            Assert.Equal("NotAttempted", results[1].Copy.Status);
            Assert.All(results, r => Assert.False(r.Succeeded));
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(100)]
        public void CopyCountOutsideRangeCannotSubmitOriginal(int count)
        {
            var transport = new FakePdfPrintTransport();
            var service = CreateService(transport, new FakeAuditStore());
            var job = Request("invalid-count");
            job.CopyCount = count;
            job.TemplatePdfBase64 = Convert.ToBase64String(AcroFormPdfFixture.Create());
            Assert.Throws<ArgumentException>(() => service.Print(job));
            Assert.Empty(transport.Calls);
        }

        [Fact]
        public void PreflightsAllTemplatesAndIdsBeforeSendingAnything()
        {
            var transport = new FakePdfPrintTransport();
            var audit = new FakeAuditStore();
            var service = CreateService(transport, audit);
            var first = Request("first");
            var second = Request("first");
            first.TemplatePdfBase64 = Convert.ToBase64String(AcroFormPdfFixture.Create());
            second.TemplatePdfBase64 = "not base64";
            second.ReprintAcknowledged = true;
            Assert.Throws<ArgumentException>(() => service.PrintBatch(new[] { first, second }));
            second.JobId = "second";
            Assert.Throws<InvalidDataException>(() => service.PrintBatch(new[] { first, second }));
            Assert.Null(audit.RegisteredJobId);
            Assert.Empty(transport.Calls);
        }

        [Fact]
        public void DisabledJobsSkipAllSubmissionAndAudit()
        {
            var transport = new FakePdfPrintTransport();
            var audit = new FakeAuditStore();
            var first = Request("first");
            var second = Request("second");
            first.TemplatePdfBase64 = second.TemplatePdfBase64 = Convert.ToBase64String(AcroFormPdfFixture.Create());
            first.PrintEnabled = false;
            second.PrintCheck = false;
            second.CopyCount = 0;
            var results = CreateService(transport, audit).PrintBatch(new[] { first, second });
            Assert.All(results, r => Assert.Equal("Skipped", r.Copy.Status));
            Assert.Empty(transport.Calls);
            Assert.Null(audit.RegisteredJobId);
        }

        [Fact]
        public void SharedBatchInheritsAndOverridesFieldsWithoutChangingOtherRows()
        {
            var transport = new FakePdfPrintTransport();
            var audit = new FakeAuditStore();
            var service = CreateService(transport, audit);
            var batch = new CheckPrintBatchRequest
            {
                TemplatePdfBase64 = Convert.ToBase64String(AcroFormPdfFixture.Create()),
                CheckPrinter = "check",
                CopyPrinter = "copy",
                PrintEnabled = false,
                PrintCopies = false,
                CommonFields = { ["Payee"] = "Default" },
                Payments = new[]
                {
                    new CheckPayment { JobId = "one", MergeFields = { ["Payee"] = "First" } },
                    new CheckPayment { JobId = "two", MergeFields = { ["Payee"] = "Second" } }
                }
            };
            var skipped = service.PrintBatch(batch);
            Assert.All(skipped, job => Assert.Equal("Skipped", job.Check.Status));
            Assert.Null(audit.RegisteredJobId);
            Assert.Empty(transport.Calls);

            batch.PrintEnabled = true;
            batch.Payments[1].JobId = "one";
            Assert.Throws<ArgumentException>(() => service.PrintBatch(batch));
            Assert.Empty(transport.Calls);
            batch.Payments[1].JobId = "two";
            var bytes = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(batch));
            var results = service.ProcessRequestBatch(new MemoryStream(bytes));
            Assert.All(results, job => Assert.Empty(job.Copies));
            Assert.Equal(2, transport.Calls.Count);
            Assert.Equal("First", transport.Calls[0].Payee);
            Assert.Equal("Second", transport.Calls[1].Payee);
            Assert.Equal("Default", batch.CommonFields["Payee"]);
        }

        [Theory]
        [InlineData("{\"Payments\":[]}")]
        [InlineData("{\"Payments\":{}}")]
        [InlineData("{\"Payments\":[null]}")]
        [InlineData("{\"PrintEnabled\":\"false\",\"Payments\":[{}]}")]
        [InlineData("{\"Payments\":[{}, {\"PrintCheck\":0}]}")]
        [InlineData("{\"Payments\":[{\"CopyCount\":1.5}]}")]
        [InlineData("{\"Payments\":[{\"PrintCopys\":false}]}")]
        [InlineData("{\"MicrLine\":\"shared\",\"Payments\":[{}]}")]
        [InlineData("[]")]
        [InlineData("[null]")]
        [InlineData("[{\"CopyCount\":1.5}]")]
        [InlineData("[{\"PrintEnable\":false}]")]
        [InlineData("[{\"PrintCheck\":null}]")]
        public void InvalidBatchOrOutputTypesFailClosed(string input)
        {
            var transport = new FakePdfPrintTransport();
            var service = CreateService(transport, new FakeAuditStore());
            Assert.Throws<InvalidDataException>(() => service.ProcessRequestBatch(new MemoryStream(Encoding.UTF8.GetBytes(input))));
            Assert.Empty(transport.Calls);
        }

        [Fact]
        public void StreamApiFillsOnceAndSubmitsDistinctPdfsToNamedPrinters()
        {
            var transport = new FakePdfPrintTransport();
            var audit = new FakeAuditStore();
            var service = CreateService(transport, audit);

            var result = service.Print(new MemoryStream(AcroFormPdfFixture.Create()), Request("stream-job"));

            Assert.True(result.Succeeded);
            Assert.Equal("\\\\server\\check", result.Check.PrinterName);
            Assert.Equal("\\\\server\\copy", result.Copy.PrinterName);
            Assert.Equal(2, transport.Calls.Count);
            Assert.NotEqual(transport.Calls[0].Pdf, transport.Calls[1].Pdf);
            Assert.Equal("Example Payee", transport.Calls[0].Payee);
            Assert.Equal("Example Payee", transport.Calls[1].Payee);
            Assert.Equal("stream-job", audit.RegisteredJobId);
            Assert.Equal(new[] { "SpoolSubmitted", "SpoolSubmitted" }, audit.Records);
        }

        [Fact]
        public void AttemptsCopyWhenCheckPrinterHasAmbiguousStatus()
        {
            var transport = new FakePdfPrintTransport { FailingPrinter = "\\\\server\\check", AmbiguousFailure = true };
            var audit = new FakeAuditStore();
            var service = CreateService(transport, audit);

            var result = service.Print(new MemoryStream(AcroFormPdfFixture.Create()), Request("partial-job"));

            Assert.False(result.Succeeded);
            Assert.True(result.Check.StatusAmbiguous);
            Assert.True(result.Copy.Succeeded);
            Assert.Equal(2, transport.Calls.Count);
            Assert.Equal(new[] { "Ambiguous", "SpoolSubmitted" }, audit.Records);
        }

        [Fact]
        public void RequestStreamAcceptsCompleteJsonIncludingBase64Pdf()
        {
            var transport = new FakePdfPrintTransport();
            var request = Request("json-stream-job");
            request.TemplatePdfBase64 = Convert.ToBase64String(AcroFormPdfFixture.Create());
            var json = new JavaScriptSerializer().Serialize(request);
            var service = CreateService(transport, new FakeAuditStore());

            var result = service.ProcessRequest(new MemoryStream(Encoding.UTF8.GetBytes(json)));

            Assert.True(result.Succeeded);
            Assert.Equal(2, transport.Calls.Count);
            Assert.All(transport.Calls, call => Assert.Equal("Example Payee", call.Payee));
        }

        [Fact]
        public void ConfigFileResolvesTemplateRelativeToConfigLocation()
        {
            var directory = Path.Combine(Path.GetTempPath(), "MICRForge-PdfConfig-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                File.WriteAllBytes(Path.Combine(directory, "template.pdf"), AcroFormPdfFixture.Create());
                var request = Request("config-job");
                request.TemplatePdfPath = "template.pdf";
                var config = new JavaScriptSerializer().Serialize(request);
                var configPath = Path.Combine(directory, "job.json");
                File.WriteAllText(configPath, config, new UTF8Encoding(false));
                var transport = new FakePdfPrintTransport();
                var service = CreateService(transport, new FakeAuditStore());

                var result = service.ProcessConfigFile(configPath);

                Assert.True(result.Succeeded);
                Assert.Equal(2, transport.Calls.Count);
                Assert.All(transport.Calls, call => Assert.Equal("Example Payee", call.Payee));
            }
            finally
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void ExistingAuditBlocksWholeBatchAndCopyOnlyReprintCannotResubmitOriginal()
        {
            var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var transport = new FakePdfPrintTransport();
                var service = CreateService(transport, new FilePrintAuditStore(directory));
                var first = Request("new-payment");
                var old = Request("previous-payment");
                first.TemplatePdfBase64 = old.TemplatePdfBase64 = Convert.ToBase64String(AcroFormPdfFixture.Create());
                service.Print(old);
                Assert.Throws<InvalidOperationException>(() => service.PrintBatch(new[] { first, old }));
                Assert.Equal(2, transport.Calls.Count);
                Assert.Single(Directory.GetFiles(directory));
                old.ReprintAcknowledged = true;
                old.PrintCheck = false;
                old.CopyCount = 2;
                var result = service.PrintBatch(new[] { old })[0];
                Assert.Equal("Skipped", result.Check.Status);
                Assert.Equal(4, transport.Calls.Count);
                Assert.Equal(old.CopyPrinter, transport.Calls[2].Printer);
                Assert.Equal(old.CopyPrinter, transport.Calls[3].Printer);
                var audit = File.ReadAllText(Directory.GetFiles(directory)[0]);
                Assert.Contains("VoidCopy-2", audit);
                Assert.Equal(audit.IndexOf("Original"), audit.LastIndexOf("Original"));
                Assert.Contains("Original", audit);
            }
            finally { Directory.Delete(directory, true); }
        }

        [Fact]
        public void DuplicateJobIdIsBlockedUnlessCallerAcknowledgesReprint()
        {
            var directory = Path.Combine(Path.GetTempPath(), "MICRForge-PdfAudit-" + Guid.NewGuid().ToString("N"));
            try
            {
                var transport = new FakePdfPrintTransport();
                var service = CreateService(transport, new FilePrintAuditStore(directory));
                var request = Request("same-job");

                service.Print(new MemoryStream(AcroFormPdfFixture.Create()), request);
                Assert.Throws<InvalidOperationException>(() => service.Print(new MemoryStream(AcroFormPdfFixture.Create()), request));
                Assert.Equal(2, transport.Calls.Count);

                request.ReprintAcknowledged = true;
                service.Print(new MemoryStream(AcroFormPdfFixture.Create()), request);
                Assert.Equal(4, transport.Calls.Count);
            }
            finally
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void RejectsMissingPrinterBeforeRunningFormFillerOrPrinting()
        {
            var transport = new FakePdfPrintTransport();
            var runner = new FakePdfBoxProcessRunner();
            var service = new CheckPrintJobService(new PdfBoxPdfTemplateFiller(runner), transport, new FakeAuditStore());
            var request = Request("invalid-job");
            request.CheckPrinter = " ";

            Assert.Throws<ArgumentException>(() => service.Print(new MemoryStream(AcroFormPdfFixture.Create()), request));
            Assert.Empty(runner.Calls);
            Assert.Empty(transport.Calls);
        }

        [Fact]
        public void RejectsTooManyMergeFieldsBeforeFillingOrPrinting()
        {
            var transport = new FakePdfPrintTransport();
            var runner = new FakePdfBoxProcessRunner();
            var service = new CheckPrintJobService(new PdfBoxPdfTemplateFiller(runner), transport, new FakeAuditStore());
            var request = Request("too-many-fields");
            request.MergeFields = new Dictionary<string, string>();
            for (var index = 0; index < 1001; index++)
                request.MergeFields.Add("Field" + index, "value");

            Assert.Throws<ArgumentException>(() => service.Print(new MemoryStream(AcroFormPdfFixture.Create()), request));
            Assert.Empty(runner.Calls);
            Assert.Empty(transport.Calls);
        }

        private static CheckPrintJobService CreateService(FakePdfPrintTransport transport, IPrintAuditStore audit)
        {
            return new CheckPrintJobService(new PdfBoxPdfTemplateFiller(new FakePdfBoxProcessRunner()), transport, audit);
        }

        private static CheckPrintJobRequest Request(string jobId)
        {
            return new CheckPrintJobRequest
            {
                CheckPrinter = "\\\\server\\check",
                CopyPrinter = "\\\\server\\copy",
                JobId = jobId,
                MergeFields = new Dictionary<string, string> { ["Payee"] = "Example Payee" }
            };
        }

        private sealed class FakePdfPrintTransport : IPdfPrintTransport
        {
            public readonly List<PrintCall> Calls = new List<PrintCall>();
            public string FailingPrinter { get; set; }
            public bool AmbiguousFailure { get; set; }

            public void Submit(byte[] pdf, string printerName)
            {
                Calls.Add(new PrintCall(pdf, printerName, AcroFormPdfFixture.ReadPayee(pdf)));
                if (printerName == FailingPrinter)
                    throw new PdfPrintException("Simulated print failure.", AmbiguousFailure);
            }
        }

        private sealed class PrintCall
        {
            public PrintCall(byte[] pdf, string printer, string payee)
            {
                Pdf = pdf;
                Printer = printer;
                Payee = payee;
            }

            public byte[] Pdf { get; private set; }
            public string Printer { get; private set; }
            public string Payee { get; private set; }
        }

        private sealed class FakeAuditStore : IPrintAuditStore
        {
            public string RegisteredJobId { get; private set; }
            public readonly List<string> Records = new List<string>();

            public void Register(string jobId, bool reprintAcknowledged)
            {
                RegisteredJobId = jobId;
            }

            public void Record(string jobId, string status, uint spoolerJobId)
            {
                Records.Add(status);
            }
        }
    }
}

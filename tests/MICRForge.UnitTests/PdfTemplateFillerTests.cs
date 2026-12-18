using System;
using System.Collections.Generic;
using System.IO;
using MICRForge.Pdf;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class PdfTemplateFillerTests
    {
        [Fact]
        public void FillsAcroFormTextFieldUsingBase64SafeBridgeProtocol()
        {
            var runner = new FakePdfBoxProcessRunner();
            var filler = new PdfBoxPdfTemplateFiller(runner, javaExecutablePath: "C:\\Runtime\\bin\\java.exe", bridgeJarPath: "C:\\App\\pdfbox\\bridge.jar");

            var filled = filler.Fill(AcroFormPdfFixture.Create(),
                new Dictionary<string, string> { ["Payee"] = "R&D (West)" });

            Assert.Equal("R&D (West)", AcroFormPdfFixture.ReadPayee(filled));
            Assert.Equal("C:\\Runtime\\bin\\java.exe", runner.LastExecutablePath);
            Assert.Contains("-Djava.awt.headless=true -jar \"C:\\App\\pdfbox\\bridge.jar\" fill", runner.Calls[0]);
            Assert.Contains(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("R&D (West)")), runner.LastFieldsData);
            Assert.Single(runner.Calls);
            Assert.False(Directory.Exists(Path.GetDirectoryName(runner.LastInputPath)));
        }

        [Fact]
        public void RejectsUnknownFieldNamesBeforeFilling()
        {
            var runner = new FakePdfBoxProcessRunner { ExitCode = 23 };
            var filler = new PdfBoxPdfTemplateFiller(runner);

            Assert.Throws<InvalidDataException>(() => filler.Fill(AcroFormPdfFixture.Create(),
                new Dictionary<string, string> { ["Payee"] = "value" }));
            Assert.Single(runner.Calls);
        }

        [Fact]
        public void RejectsNonTextAcroFormFields()
        {
            var runner = new FakePdfBoxProcessRunner { ExitCode = 24 };
            var filler = new PdfBoxPdfTemplateFiller(runner);

            Assert.Throws<NotSupportedException>(() => filler.Fill(AcroFormPdfFixture.Create(fieldType: "Button"),
                new Dictionary<string, string> { ["Payee"] = "value" }));
            Assert.Single(runner.Calls);
        }

        [Fact]
        public void RejectsTemplatesWithoutAcroFormFields()
        {
            var runner = new FakePdfBoxProcessRunner { ExitCode = 22 };
            var filler = new PdfBoxPdfTemplateFiller(runner);

            Assert.Throws<InvalidDataException>(() => filler.Fill(AcroFormPdfFixture.Create(includeForm: false),
                new Dictionary<string, string> { ["Payee"] = "value" }));
        }

        [Fact]
        public void ReportsExternalFillFailureAndDoesNotReturnTemplateAsSuccess()
        {
            var runner = new FakePdfBoxProcessRunner { ExitCode = 29 };
            var filler = new PdfBoxPdfTemplateFiller(runner);

            Assert.Throws<InvalidOperationException>(() => filler.Fill(AcroFormPdfFixture.Create(),
                new Dictionary<string, string> { ["Payee"] = "value" }));
            Assert.Single(runner.Calls);
            Assert.False(File.Exists(runner.LastOutputPath));
        }

        [Fact]
        public void RejectsPdfDataBeyondMaximumSizeBeforeStartingProcess()
        {
            var runner = new FakePdfBoxProcessRunner();
            var filler = new PdfBoxPdfTemplateFiller(runner);

            Assert.Throws<InvalidDataException>(() => filler.Fill(
                new byte[PdfBoxPdfTemplateFiller.MaximumTemplateBytes + 1],
                new Dictionary<string, string> { ["Payee"] = "value" }));
            Assert.Empty(runner.Calls);
        }
    }
}

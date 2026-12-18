using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using MICRForge.Pdf;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class PdfBoxRealIntegrationTests
    {
        [PdfBoxAvailableFact]
        [Trait("Category", "RealIntegration")]
        public void PdfBoxBridgeFillsAndFlattensAcroFormTemplate()
        {
            var javaPath = Environment.GetEnvironmentVariable("MICRFORGE_JAVA_PATH");
            var bridgePath = Environment.GetEnvironmentVariable("MICRFORGE_PDFBOX_BRIDGE_JAR");
            var filler = new PdfBoxPdfTemplateFiller(javaExecutablePath: javaPath, bridgeJarPath: bridgePath);
            var filledPdf = filler.Fill(AcroFormPdfFixture.Create(),
                new Dictionary<string, string> { ["Payee"] = "Integration Payee" });
            var exception = Assert.Throws<InvalidDataException>(() => filler.Fill(filledPdf,
                new Dictionary<string, string> { ["Payee"] = "Must not be fillable" }));

            Assert.Contains("AcroForm", exception.Message);
            Assert.True(filledPdf.Length > 5);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(filledPdf, 0, 5));
        }

        [PdfBoxAvailableFact]
        [Trait("Category", "RealIntegration")]
        public void PdfBoxPrintTransportRejectsUnknownPrinterWithoutSubmitting()
        {
            var javaPath = Environment.GetEnvironmentVariable("MICRFORGE_JAVA_PATH");
            var bridgePath = Environment.GetEnvironmentVariable("MICRFORGE_PDFBOX_BRIDGE_JAR");
            var transport = new PdfBoxPrintTransport(javaExecutablePath: javaPath, bridgeJarPath: bridgePath);

            var exception = Assert.Throws<PdfPrintException>(() => transport.Submit(
                AcroFormPdfFixture.Create(), "MICRForge-Queue-Does-Not-Exist-" + Guid.NewGuid().ToString("N")));

            Assert.False(exception.StatusAmbiguous);
            Assert.Contains("queue was not found", exception.Message);
        }
    }
}
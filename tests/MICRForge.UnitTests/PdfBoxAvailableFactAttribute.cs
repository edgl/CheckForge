using System;
using System.IO;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class PdfBoxAvailableFactAttribute : FactAttribute
    {
        public PdfBoxAvailableFactAttribute()
        {
            var javaPath = Environment.GetEnvironmentVariable("MICRFORGE_JAVA_PATH");
            var bridgePath = Environment.GetEnvironmentVariable("MICRFORGE_PDFBOX_BRIDGE_JAR");
            if (string.IsNullOrWhiteSpace(javaPath) || !File.Exists(javaPath) ||
                string.IsNullOrWhiteSpace(bridgePath) || !File.Exists(bridgePath))
            {
                Skip = "Set MICRFORGE_JAVA_PATH and MICRFORGE_PDFBOX_BRIDGE_JAR to run real PDFBox integration tests.";
            }
        }
    }
}
using System;
using System.IO;
using System.Text.RegularExpressions;
using MICRForge.Pdf;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class PdfPrintTransportTests
    {
        [Fact]
        public void SendsPdfToExactPrinterThroughBundledPdfBoxAndDeletesTemporaryFile()
        {
            var runner = new FakeProcessRunner();
            var transport = new PdfBoxPrintTransport(runner, javaExecutablePath: "C:\\Runtime\\bin\\java.exe", bridgeJarPath: "C:\\App\\pdfbox\\bridge.jar");
            var bytes = new byte[] { 37, 80, 68, 70, 45, 49 };

            transport.Submit(bytes, "\\\\server\\check printer");

            Assert.Equal("C:\\Runtime\\bin\\java.exe", runner.ExecutablePath);
            Assert.Contains("-Djava.awt.headless=true -jar \"C:\\App\\pdfbox\\bridge.jar\" print", runner.Arguments);
            Assert.Contains("\"\\\\server\\check printer\"", runner.Arguments);
            Assert.Equal(bytes, runner.PdfDuringCall);
            Assert.False(File.Exists(runner.PdfPath));
        }

        [Fact]
        public void NonzeroPrintApplicationExitIsReportedAsAmbiguousAndCleansUp()
        {
            var runner = new FakeProcessRunner { ExitCode = 28 };
            var transport = new PdfBoxPrintTransport(runner);

            var exception = Assert.Throws<PdfPrintException>(() => transport.Submit(new byte[] { 37, 80, 68, 70, 45, 49 }, "queue"));

            Assert.True(exception.StatusAmbiguous);
            Assert.False(File.Exists(runner.PdfPath));
        }

        [Fact]
        public void ReportsProcessTimeoutAsAmbiguous()
        {
            var runner = new FakeProcessRunner { TimedOut = true };
            var transport = new PdfBoxPrintTransport(runner);

            var exception = Assert.Throws<PdfPrintException>(() => transport.Submit(new byte[] { 37, 80, 68, 70, 45, 49 }, "queue"));

            Assert.True(exception.StatusAmbiguous);
            Assert.False(File.Exists(runner.PdfPath));
        }

        [Fact]
        public void RejectsInvalidPrinterNameBeforeLaunchingApplication()
        {
            var runner = new FakeProcessRunner();
            var transport = new PdfBoxPrintTransport(runner);

            Assert.Throws<ArgumentException>(() => transport.Submit(new byte[] { 1 }, "queue\nother"));
            Assert.Null(runner.PdfPath);
        }

        [Theory]
        [InlineData(1, true)]
        [InlineData(26, false)]
        [InlineData(27, false)]
        [InlineData(29, true)]
        public void ClassifiesBridgeFailuresWithoutRetryingUncertainJobs(int exitCode, bool statusAmbiguous)
        {
            var runner = new FakeProcessRunner { ExitCode = exitCode };
            var transport = new PdfBoxPrintTransport(runner);

            var exception = Assert.Throws<PdfPrintException>(() => transport.Submit(new byte[] { 37, 80, 68, 70, 45, 49 }, "queue"));

            Assert.Equal(statusAmbiguous, exception.StatusAmbiguous);
            Assert.False(File.Exists(runner.PdfPath));
        }

        private sealed class FakeProcessRunner : IExternalProcessRunner
        {
            public string ExecutablePath { get; private set; }
            public string Arguments { get; private set; }
            public string PdfPath { get; private set; }
            public byte[] PdfDuringCall { get; private set; }
            public int ExitCode { get; set; }
            public bool TimedOut { get; set; }

            public ExternalProcessResult Run(string executablePath, string arguments, TimeSpan timeout)
            {
                ExecutablePath = executablePath;
                Arguments = arguments;
                var match = Regex.Match(arguments, "\\\"(?<path>[^\\\"]+MICRForge-[0-9a-f]{32}\\.pdf)\\\"");
                Assert.True(match.Success);
                PdfPath = match.Groups["path"].Value;
                Assert.True(File.Exists(PdfPath));
                PdfDuringCall = File.ReadAllBytes(PdfPath);
                Assert.True(timeout > TimeSpan.Zero);
                if (TimedOut)
                    throw new ExternalProcessException("timed out", true);
                return new ExternalProcessResult(ExitCode, string.Empty, string.Empty);
            }
        }
    }
}

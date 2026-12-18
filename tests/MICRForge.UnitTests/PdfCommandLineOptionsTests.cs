using System;
using MICRForge.Cli;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class PdfCommandLineOptionsTests
    {
        [Fact]
        public void ParsesParameterModeAndPreservesEqualsInFieldValue()
        {
            var options = PdfCommandLineOptions.Parse(new[]
            {
                "--template", "check.pdf", "--check-printer", "\\\\server\\check", "--copy-printer", "\\\\server\\copy",
                "--job-id", "job-1", "--field", "Payee=Example=Ltd"
            });

            Assert.Equal("check.pdf", options.Request.TemplatePdfPath);
            Assert.Equal("Example=Ltd", options.Request.MergeFields["Payee"]);
            Assert.False(options.ReadTemplateFromStandardInput);
        }

        [Fact]
        public void SupportsTemplateStreamAndSeparateRequestStreamModes()
        {
            var template = PdfCommandLineOptions.Parse(new[]
            {
                "--template-stdin", "--check-printer", "check", "--copy-printer", "copy", "--job-id", "job-2", "--field", "Payee=Example"
            });
            var request = PdfCommandLineOptions.Parse(new[] { "--request-stdin" });

            Assert.True(template.ReadTemplateFromStandardInput);
            Assert.True(request.ReadRequestFromStandardInput);
        }

        [Fact]
        public void PreviewOnlyWorksWithAConfigAndMicrIsSeparateFromMergeData()
        {
            var preview = PdfCommandLineOptions.Parse(new[] { "--config", "demo.json", "--preview-dir", "preview" });
            Assert.Equal("preview", preview.PreviewDirectory);
            Assert.Throws<ArgumentException>(() => PdfCommandLineOptions.Parse(new[] { "--request-stdin", "--preview-dir", "preview" }));
            var options = PdfCommandLineOptions.Parse(new[] {
                "--template", "check.pdf", "--check-printer", "check", "--copy-printer", "copy",
                "--job-id", "job-3", "--field", "Payee=Example", "--pdf-profile", "demo", "--micr-line", "T000T"
            });
            Assert.Equal("demo", options.Request.ProfileId);
            Assert.Equal("T000T", options.Request.MicrLine);
            Assert.Single(options.Request.MergeFields);
        }

        [Theory]
        [InlineData("--copy-count", "0")]
        [InlineData("--no-copies", null)]
        [InlineData("--no-print", null)]
        public void DisabledCopyNeedsNoCopyPrinter(string option, string count)
        {
            var args = new System.Collections.Generic.List<string> {
                "--template", "sample.pdf", "--job-id", "a", "--field", "Payee=X", "--check-printer", "original", option
            };
            if (count != null) args.Add(count);
            var request = PdfCommandLineOptions.Parse(args.ToArray()).Request;
            Assert.True(!request.PrintEnabled || !request.PrintCopies || request.CopyCount == 0);
        }

        [Fact]
        public void CopyOnlyCanSelectCountWithoutOriginalPrinter()
        {
            var args = new[] { "--template", "sample.pdf", "--job-id", "a", "--field", "Payee=X",
                "--no-check", "--copy-printer", "copies", "--copy-count", "3" };
            var request = PdfCommandLineOptions.Parse(args).Request;
            Assert.False(request.PrintCheck);
            Assert.Equal(3, request.CopyCount);
            args[args.Length - 1] = "-1";
            Assert.Throws<ArgumentException>(() => PdfCommandLineOptions.Parse(args));
        }

        [Fact]
        public void ConfigModeCannotBeCombinedWithParameterOptions()
        {
            Assert.Throws<ArgumentException>(() => PdfCommandLineOptions.Parse(new[] { "--config", "job.json", "--reprint-ack" }));
            Assert.Throws<ArgumentException>(() => PdfCommandLineOptions.Parse(new[] { "--config", "job.json", "--request-stdin" }));
        }

        [Fact]
        public void ExternalPdfToolPathOptionsAreNoLongerAccepted()
        {
            Assert.Throws<ArgumentException>(() => PdfCommandLineOptions.Parse(new[] { "--template", "check.pdf", "--pdf-form-filler", "pdftk.exe" }));
            Assert.Throws<ArgumentException>(() => PdfCommandLineOptions.Parse(new[] { "--template", "check.pdf", "--pdf-printer", "SumatraPDF.exe" }));
        }

        [Fact]
        public void RejectsDuplicateFieldsAndMissingRequiredOptions()
        {
            Assert.Throws<ArgumentException>(() => PdfCommandLineOptions.Parse(new[]
            {
                "--template", "check.pdf", "--check-printer", "check", "--copy-printer", "copy", "--job-id", "job-3",
                "--field", "Payee=A", "--field", "Payee=B"
            }));
            Assert.Throws<ArgumentException>(() => PdfCommandLineOptions.Parse(new[] { "--template", "check.pdf" }));
        }
    }
}

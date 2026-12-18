using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class BusinessCheckPdfFixtureTests
    {
        [Fact]
        public void CreatesLetterTemplateWithEmptyReservedBottomBand()
        {
            var repositoryRoot = FindRepositoryRoot();
            var generatedPdf = BusinessCheckPdfFixture.Create();
            var templatePath = Path.Combine(repositoryRoot, "examples", "business-check-template.pdf");
            var pdf = File.ReadAllBytes(templatePath);
            Assert.Equal(generatedPdf, pdf);
            var pdfText = Encoding.ASCII.GetString(pdf);

            Assert.Contains("/MediaBox [0 0 612 792]", pdfText);
            Assert.Contains("18 540 m 594 540 l S", pdfText);
            Assert.Contains("VOID - DEMO ONLY", pdfText);
            Assert.Contains("ROUTING AND ACCOUNT NUMBERS ARE INTENTIONALLY INVALID", pdfText);

            var fields = ReadFieldRectangles(pdfText);
            Assert.Equal(9, fields.Count);
            Assert.Contains("PayeeName", fields.Keys);
            Assert.DoesNotContain("MicrLine", fields.Keys);
            Assert.DoesNotContain("/MICR", pdfText);

            foreach (var name in new[] { "IssueDate", "CheckNumber", "PayeeName", "AmountNumeric", "AmountInWords", "Memo" })
                Assert.True(fields[name][1] >= 585, name + " must stay above the MICR band.");
        }

        [Fact]
        public void ExampleJobConfigResolvesTemplateAndUsesItsExactFieldNames()
        {
            var repositoryRoot = FindRepositoryRoot();
            var configPath = Path.Combine(repositoryRoot, "examples", "check-single.example.json");
            var config = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(configPath));
            var templatePath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(configPath), (string)config["TemplatePdfPath"]));
            var expectedTemplatePath = Path.GetFullPath(Path.Combine(repositoryRoot, "examples", "business-check-template.pdf"));
            var templateFields = ReadFieldRectangles(Encoding.ASCII.GetString(File.ReadAllBytes(templatePath)));
            var mergeFields = (Dictionary<string, object>)config["MergeFields"];

            Assert.Equal(expectedTemplatePath, templatePath);
            Assert.Equal(templateFields.Count, mergeFields.Count);
            Assert.DoesNotContain("MicrLine", mergeFields.Keys);
            Assert.True(config.ContainsKey("MicrLine"));
            foreach (var name in mergeFields.Keys)
                Assert.Contains(name, templateFields.Keys);
        }

        private static IDictionary<string, int[]> ReadFieldRectangles(string pdfText)
        {
            var fields = new Dictionary<string, int[]>(StringComparer.Ordinal);
            var matches = Regex.Matches(pdfText, @"/T \(([^)]+)\) /V \(\) /Rect \[(\d+) (\d+) (\d+) (\d+)\]");
            foreach (Match match in matches)
            {
                fields.Add(match.Groups[1].Value, new[]
                {
                    int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture),
                    int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture),
                    int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture),
                    int.Parse(match.Groups[5].Value, CultureInfo.InvariantCulture)
                });
            }
            return fields;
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
    }
}
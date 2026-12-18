using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using MICRForge.Pdf;
using MICRForge.Printers;
using PdfSharp.Pdf.IO;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class PdfMicrTests : IDisposable, IPdfPrintTransport, IPrintAuditStore
    {
        private readonly string directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;
        private readonly string config;
        private readonly CheckPrintJobRequest request;
        private readonly CheckPrintJobService service;
        private readonly List<byte[]> jobs = new List<byte[]>();
        private readonly List<string> queues = new List<string>();
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private readonly PdfPrinterProfile profile;
        private bool registered;

        public PdfMicrTests()
        {
            var root = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (root != null && !File.Exists(Path.Combine(root.FullName, "CheckForge.slnx")))
                root = root.Parent;
            var examples = Path.Combine(root.FullName, "examples");
            config = Path.Combine(examples, "check-single.example.json");
            request = json.Deserialize<CheckPrintJobRequest>(File.ReadAllText(config));
            request.TemplatePdfPath = Path.Combine(examples, request.TemplatePdfPath);
            var profiles = Path.Combine(examples, "pdf-profiles");
            profile = json.Deserialize<PdfPrinterProfile>(File.ReadAllText(Path.Combine(profiles, "demo-letter.json")));
            profile.FontFile = Path.GetFullPath(Path.Combine(profiles, profile.FontFile));
            service = new CheckPrintJobService(new ManagedPdfTemplateFiller(), this, this, directory);
            SaveProfile();
        }

        private void SaveProfile() => File.WriteAllText(Path.Combine(directory, "demo-letter.json"), json.Serialize(profile));
        public void Dispose() => Directory.Delete(directory, true);
        void IPrintAuditStore.Register(string id, bool reprint) => registered = true;
        void IPrintAuditStore.Record(string id, string status, uint spoolerJobId) => Assert.Equal("SpoolSubmitted", status);
        void IPdfPrintTransport.Submit(byte[] pdf, string queue)
        {
            Assert.True(registered);
            jobs.Add(pdf);
            queues.Add(queue);
        }

        private static string Contents(byte[] pdf)
        {
            using (var doc = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Modify))
            {
                Assert.Null(doc.Internals.Catalog.Elements.GetDictionary("/AcroForm"));
                Assert.Null(doc.Pages[0].Elements.GetArray("/Annots"));
                return Encoding.ASCII.GetString(doc.Pages[0].Contents.CreateSingleContent().Stream.UnfilteredValue);
            }
        }

        [Fact]
        public void SharedBatchExamplePreviewsAndDispatchesEachPaymentIndependently()
        {
            string batch = Path.Combine(Path.GetDirectoryName(config), "check-job.example.json");
            var preview = service.PreviewConfigFileBatch(batch);
            Assert.Equal(3, preview.Count);
            Assert.All(preview, p => Assert.Contains("VOID - PREVIEW", Contents(p.Check)));
            Assert.Empty(jobs);
            Assert.Throws<InvalidOperationException>(() => service.ProcessConfigFileBatch(batch));
            Assert.False(registered);

            profile.ApprovedForProduction = true; // Temporary profile, in-memory transport.
            SaveProfile();
            var results = service.ProcessConfigFileBatch(batch);
            Assert.Equal(3, results.Count);
            var check = request.CheckPrinter;
            Assert.Equal(new[] { check, request.CopyPrinter, request.CopyPrinter, check, check, check }, queues);
            for (int i = 0; i < jobs.Count; i++)
            {
                bool original = i == 0 || i == 3 || i == 5;
                Assert.Equal(original, Encoding.ASCII.GetString(jobs[i]).Contains("+MICR#20Encoding"));
                Assert.Equal(!original, Contents(jobs[i]).Contains("VOID - COPY"));
            }
        }

        [Fact]
        public void BatchExampleRoutesOnlyTheRequestedOriginalsAndVoidCopies()
        {
            string batch = Path.Combine(Path.GetDirectoryName(config), "check-batch.example.json");
            var previews = service.PreviewConfigFileBatch(batch);
            Assert.Equal(5, previews.Count);
            Assert.All(previews, p => Assert.Contains("VOID - PREVIEW", Contents(p.Check)));
            Assert.Empty(jobs);
            Assert.Throws<InvalidOperationException>(() => service.ProcessConfigFileBatch(batch));
            Assert.False(registered);

            profile.ApprovedForProduction = true; // Isolated test profile and in-memory capture only.
            profile.CheckOffsetXTwips = 30;
            profile.CopyOffsetXTwips = -40;
            SaveProfile();
            var results = service.ProcessConfigFileBatch(batch);
            Assert.Equal(5, results.Count);
            Assert.All(results, r => Assert.True(r.Succeeded));
            var c = request.CheckPrinter;
            var v = request.CopyPrinter;
            Assert.Equal(new[] { c, v, v, c, c, c, v, v, v }, queues);
            Assert.Equal(2, results[0].Copies.Count);
            Assert.Empty(results[2].Copies);
            Assert.Equal("Skipped", results[3].Check.Status);
            Assert.Equal(3, results[3].Copies.Count);
            Assert.Equal("Skipped", results[4].Check.Status);
            Assert.Empty(results[4].Copies);
            for (int i = 0; i < jobs.Count; i++)
            {
                var contents = Contents(jobs[i]);
                bool original = i == 0 || i == 3 || i == 5;
                Assert.Equal(original, contents.Contains("18 Tf"));
                Assert.Equal(original, Encoding.ASCII.GetString(jobs[i]).Contains("+MICR#20Encoding"));
                Assert.Equal(!original, contents.Contains("VOID - COPY"));
                Assert.Contains(queues[i] == c ? "1 0 0 1 1.5 0 cm" : "1 0 0 1 -2 0 cm", contents);
            }
        }

        [Fact]
        public void ASharedPrinterMustBeApprovedForCopies()
        {
            profile.ApprovedForProduction = true;
            profile.AllowCopiesOnCheckPrinter = false;
            SaveProfile();
            request.CopyPrinter = request.CheckPrinter;
            Assert.Throws<InvalidDataException>(() => service.Print(request));
            Assert.Empty(jobs);
        }

        [Fact]
        public void CalibratesEachSheetAndPrintsOnlyOneMicrLine()
        {
            profile.ApprovedForProduction = true; // Synthetic template, capture-only transport.
            profile.CheckOffsetXTwips = 30;
            profile.CheckOffsetYTwips = -20;
            profile.CopyOffsetXTwips = -40;
            profile.CopyOffsetYTwips = 10;
            SaveProfile();
            Assert.True(service.Print(request).Succeeded);
            Assert.Equal(new[] { request.CheckPrinter, request.CopyPrinter }, queues);
            var check = Contents(jobs[0]);
            var copy = Contents(jobs[1]);
            Assert.Contains("1 0 0 1 1.5 1 cm", check);
            Assert.Contains("1 0 0 1 -2 -0.5 cm", copy);
            Assert.Contains("18 Tf", check);
            Assert.Equal(32, Regex.Matches(check, @"<[0-9A-F]{4}> Tj").Count);
            Assert.DoesNotContain("VOID - COPY", check);
            Assert.Contains("VOID - COPY", copy);
            Assert.Contains("+MICR#20Encoding", Encoding.ASCII.GetString(jobs[0]));
            Assert.DoesNotContain("+MICR#20Encoding", Encoding.ASCII.GetString(jobs[1]));
            Assert.DoesNotContain("18 Tf", copy);
        }

        [Fact]
        public void PreviewUsesWindowsRasterizerWithoutSpooling()
        {
            var pair = service.PreviewConfigFile(config);
            Assert.Contains("VOID - PREVIEW", Contents(pair.Check));
            Assert.Contains("VOID - COPY", Contents(pair.Copy));
            Assert.False(registered);
            Assert.Empty(jobs);
            foreach (var pdf in new[] { pair.Check, pair.Copy })
            {
                using (var bitmap = WindowsPdfPrintTransport.RenderPage(pdf))
                {
                    Assert.Equal(5100, bitmap.Width);
                    Assert.Equal(6600, bitmap.Height);
                    int ink = 0, top = 2100, bottom = 0;
                    for (int y = 1750; y < 2000; y += 3)
                        for (int x = 100; x < 5000; x += 3)
                            if (bitmap.GetPixel(x, y).R < 128)
                            {
                                ink++;
                                top = Math.Min(top, y);
                                bottom = Math.Max(bottom, y);
                            }
                    if (pdf == pair.Check)
                    {
                        Assert.True(ink > 100);
                        // The detached check is 2100 dots tall. Ink must stay 3/16 to 7/16 inch above its cut.
                        Assert.InRange(2100 - bottom, 113, 262);
                        Assert.InRange(2100 - top, 113, 262);
                        // Independent gauge targets at 600 dpi, from a 5100px right cut edge.
                        // The first and last transit symbols span the tile boundary at 2400px.
                        foreach (int target in new[] { 1762, 2512 })
                        {
                            int last = -1;
                            for (int x = target - 65; x <= target + 8; x++)
                                for (int y = 1850; y < 1950; y++)
                                    if (bitmap.GetPixel(x, y).R < 128) last = x;
                            Assert.InRange(last, target - 1, target + 1);
                        }
                        for (int y = 1750; y < 2000; y += 2)
                            for (int x = 4013; x < 5100; x += 2)
                                Assert.True(bitmap.GetPixel(x, y).R >= 128, "Reserved amount field must be blank.");
                        // The three serial zeroes start in position 52, then advance 75 dots each.
                        int previous = -1;
                        for (int cell = 0; cell < 3; cell++)
                        {
                            int left = 1012 + 75 * cell;
                            int firstInk = -1;
                            for (int x = left + 4; x < left + 75 && firstInk < 0; x++)
                                for (int y = 1850; y < 1940; y++)
                                    if (bitmap.GetPixel(x, y).R < 128) { firstInk = x; break; }
                            Assert.InRange(firstInk, left + 19, left + 25);
                            if (cell != 0) Assert.Equal(75, firstInk - previous);
                            previous = firstInk;
                        }
                    }
                    else
                        Assert.Equal(0, ink);
                }
            }
        }

        [Theory]
        [InlineData("routing-shift")]
        [InlineData("reserved-amount")]
        [InlineData("demo")]
        [InlineData("no-profile")]
        [InlineData("traversal")]
        [InlineData("queue")]
        [InlineData("invalid-symbol")]
        [InlineData("template")]
        [InlineData("font")]
        [InlineData("merge")]
        [InlineData("band")]
        [InlineData("width")]
        [InlineData("overflow")]
        [InlineData("missing-line")]
        public void RejectsUnsafeJobBeforeAuditOrSpooling(string failure)
        {
            profile.ApprovedForProduction = failure != "demo";
            switch (failure)
            {
                case "routing-shift": profile.FirstPosition--; break;
                case "reserved-amount":
                    profile.LayoutMask += "########";
                    request.MicrLine += "00000000";
                    break;
                case "no-profile": request.ProfileId = null; break;
                case "traversal": request.ProfileId = "../demo-letter"; break;
                case "queue": request.CopyPrinter = "other"; break;
                case "invalid-symbol": request.MicrLine = request.MicrLine.Replace("T", "X"); break;
                case "template": profile.TemplateSha256 = "00"; break;
                case "font": profile.FontSha256 = "00"; break;
                case "merge": request.MergeFields["micrline"] = "123"; break;
                case "band": profile.CheckOffsetYTwips = -300; break;
                case "width": profile.CheckRightTwips = 13000; break;
                case "overflow": request.MergeFields["PayeeName"] = new string('X', 200); break;
                case "missing-line": request.MicrLine = null; break;
            }
            SaveProfile();
            var ex = Xunit.Record.Exception(() => service.Print(request));
            Assert.True(ex is InvalidDataException || ex is InvalidOperationException || ex is ArgumentException, ex?.ToString());
            Assert.False(registered);
            Assert.Empty(jobs);
        }
    }
}

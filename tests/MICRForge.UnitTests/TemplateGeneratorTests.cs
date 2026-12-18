using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MICRForge.Cli;
using MICRForge.Pdf;
using MICRForge.Printers;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PdfSharp.Pdf.IO;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class TemplateGeneratorTests : IDisposable, IPdfPrintTransport, IPrintAuditStore
    {
        private readonly string temp = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "Layout-" + Guid.NewGuid().ToString("N"))).FullName;
        private readonly List<string> queues = new List<string>();
        private readonly List<string> ids = new List<string>();
        private readonly string examples;
        private readonly CheckPrintJobService service;

        public TemplateGeneratorTests()
        {
            var folder = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (folder != null && !File.Exists(Path.Combine(folder.FullName, "CheckForge.slnx")))
                folder = folder.Parent;
            examples = Path.Combine(folder.FullName, "examples");
            service = new CheckPrintJobService(new ManagedPdfTemplateFiller(), this, this, temp)
            {
                LayoutAssetsDirectory = Path.Combine(examples, "assets")
            };
        }

        public void Dispose() => Directory.Delete(temp, true);
        void IPdfPrintTransport.Submit(byte[] pdf, string queue) => queues.Add(queue);
        void IPrintAuditStore.Register(string jobId, bool reprint) => ids.Add(jobId);
        void IPrintAuditStore.Record(string jobId, string status, uint spoolerId) => Assert.Equal("SpoolSubmitted", status);

        private string Layout(string position) => Path.Combine(examples, "layout-" + position + ".json");
        private string Batch(string position) => Path.Combine(examples, "layout-" + position + ".batch.json");

        private PdfPrinterProfile SaveTestProfile(string position, bool approved)
        {
            string path = Path.Combine(examples, "pdf-profiles", "layout-" + position + ".json");
            var profile = JsonConvert.DeserializeObject<PdfPrinterProfile>(File.ReadAllText(path));
            Assert.False(profile.ApprovedForProduction);
            // Font versions on Windows runners can differ from the example machine.
            // Bind this temporary capture profile to the pristine layout before any test edits.
            profile.TemplateSha256 = PdfTemplateGenerator.GenerateFile(Layout(position)).TemplateSha256;
            profile.ApprovedForProduction = approved;
            profile.FontFile = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path), profile.FontFile));
            File.WriteAllText(Path.Combine(temp, Path.GetFileName(path)), JsonConvert.SerializeObject(profile));
            return profile;
        }

        [Fact]
        public void EquivalentUnitsAndOrderingProduceTheSameBlankForm()
        {
            var original = CultureInfo.CurrentCulture;
            try
            {
                var expected = PdfTemplateGenerator.Generate(TemplateDefinition.Parse(
                    @"{""Fields"":{""A"":[720,1440],""B"":[7200,1440]}}"));
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                foreach (var pair in new[] { ("twips",1440m), ("mm",25.4m), ("inches",1m), ("points",72m) })
                {
                    var result = PdfTemplateGenerator.Generate(new TemplateDefinition
                    {
                        Units = pair.Item1,
                        Fields = { ["B"] = new TemplateElement(5 * pair.Item2, pair.Item2),
                                   ["A"] = new TemplateElement(pair.Item2 / 2, pair.Item2) }
                    });
                    Assert.Equal(expected.Pdf, result.Pdf);
                    Assert.Equal(expected.TemplateSha256, result.TemplateSha256);
                }
                var first = JObject.Parse(expected.ReportJson)["Geometry"]["Boxes"][0];
                Assert.Equal(6400, (int)first["Width"]);
            }
            finally { CultureInfo.CurrentCulture = original; }
        }

        [Theory]
        [InlineData(@"{""Fields"":{""A"":[0,0],""A"":[1,1]}}")]
        [InlineData(@"{""Fields"":{""A"":[0,0]},""units"":""mm"",""Units"":""points""}")]
        [InlineData(@"{""Fields"":{""A"":{""XY"":[0,0],""Bold"":""false""}}}")]
        [InlineData(@"{""Fields"":{""A"":{""XY"":[0,0],""Weight"":12}}}")]
        [InlineData(@"{""Fields"":{""A"":[0,0]},""Units"":""pixels""}")]
        [InlineData(@"{""Fields"":{""MicrLine"":[100,100]}}")]
        [InlineData(@"{""Fields"":{""Payee"":[40,4200]}}")]
        [InlineData(@"{""Fields"":{""Payee"":[-1,200]}}")]
        [InlineData(@"{""Fields"":{""A"":[240,60],""B"":[240,60]}}")]
        [InlineData(@"{""Fields"":{""A"":[0,0]},""Defaults"":{""Font"":""NotInstalled""}}")]
        [InlineData(@"{""Fields"":{""A"":[0,0]},""Images"":{""Logo"":{""File"":""assets/logo.png"",""XY"":[40,600]}}}")]
        [InlineData(@"{""Fields"":{""A"":[0,0]},""Images"":{""Logo"":{""File"":""assets/../logo.png"",""XY"":[40,600],""Width"":400}}}")]
        public void InvalidLayoutsAreRejected(string json)
        {
            Assert.Throws<InvalidDataException>(() =>
                PdfTemplateGenerator.Generate(TemplateDefinition.Parse(json), service.LayoutAssetsDirectory));
        }

        [Fact]
        public void GeneratedImagesArePortableAndDoNotStretch()
        {
            Directory.CreateDirectory(Path.Combine(temp, "assets"));
            string path = Path.Combine(temp, "assets", "logo.jpg");
            using (var bitmap = new Bitmap(40, 80)) bitmap.Save(path, ImageFormat.Jpeg);
            var layout = new TemplateDefinition
            {
                Fields = { ["A"] = new TemplateElement(500, 2400) },
                Images = {
                    ["One"] = new TemplateImage { File = "assets/logo.jpg", XY = new decimal[]{100,100}, Height = 600 },
                    ["Two"] = new TemplateImage { File = "assets/logo.jpg", XY = new decimal[]{900,100}, Width = 800, Height = 600 }
                }
            };
            var generated = PdfTemplateGenerator.Generate(layout, Path.GetDirectoryName(path));
            var boxes = JObject.Parse(generated.ReportJson)["Geometry"]["Boxes"];
            Assert.Equal(300, (int)boxes[1]["Width"]);
            Assert.Equal(new[] {1150, 100, 300, 600}, boxes[2]["ImageBounds"].ToObject<int[]>());
            File.Delete(path);
            var pair = service.Preview(new CheckPrintJobRequest
            {
                TemplatePdfBase64 = Convert.ToBase64String(generated.Pdf), PrintEnabled = false,
                JobId = "image", MergeFields = { ["A"] = "sample" }
            });
            Assert.NotEmpty(pair.Check);
            Assert.NotEmpty(pair.Copy);
            Assert.Throws<InvalidDataException>(() => PdfTemplateGenerator.Generate(layout, Path.GetDirectoryName(path)));
        }

        [Theory]
        [InlineData("--fit-to-page")]
        [InlineData("--center")]
        [InlineData("--scale")]
        [InlineData("--print-dialog")]
        public void NoInteractiveOrSizingOptions(string option)
        {
            Assert.Throws<ArgumentException>(() =>
                PdfCommandLineOptions.Parse(new[] { "--config", Batch("top"), option }));
        }

        [Fact]
        public void MissingLayoutMetadataCannotFallBackToALegacyForm()
        {
            var pdf = PdfTemplateGenerator.GenerateFile(Layout("bottom")).Pdf;
            int marker = Encoding.ASCII.GetString(pdf).IndexOf("/CheckForgeLayout", StringComparison.Ordinal);
            Assert.True(marker > 0);
            pdf[marker + 1] = (byte)'X';
            var fields = new Dictionary<string, string> { ["PayeeName"] = "Sample" };
            Assert.Throws<InvalidDataException>(() => new ManagedPdfTemplateFiller().Fill(pdf, fields));
        }

        [Fact]
        public void GenerationCommandCannotPrintOrOverwrite()
        {
            string dir = Path.Combine(temp, "generated");
            var args = new[] { "--generate-template", Layout("bottom"), "--output-dir", dir };
            Assert.True(PdfCommandLineOptions.IsPdfWorkflow(args));
            Assert.Throws<ArgumentException>(() => PdfCommandLineOptions.Parse(args.Concat(new[] { "--no-print" }).ToArray()));
            Assert.Throws<ArgumentException>(() => PdfCommandLineOptions.Parse(args.Concat(new[] { "--config", "x" }).ToArray()));
            Assert.Equal(0, PdfProgram.Run(args));
            var pdf = File.ReadAllBytes(Path.Combine(dir, "template.pdf"));
            Assert.True(File.Exists(Path.Combine(dir, "template-report.json")));
            Assert.Equal(4, PdfProgram.Run(args));
            Assert.Equal(pdf, File.ReadAllBytes(Path.Combine(dir, "template.pdf")));
        }

        [Fact]
        public void ConflictingSourcesAndStreamMixingAreRejected()
        {
            var request = new CheckPrintJobRequest
            {
                TemplateLayoutPath = Layout("top"), TemplateLayout = new TemplateDefinition(),
                PrintEnabled = false, JobId = "conflict", MergeFields = { ["A"] = "value" }
            };
            Assert.Throws<ArgumentException>(() => service.Print(request));
            request.TemplateLayout = null;
            Assert.Throws<ArgumentException>(() => service.Print(new MemoryStream(), request));
            request.TemplatePdfBase64 = "AAAA";
            Assert.Throws<ArgumentException>(() => service.Preview(request));
            Assert.Empty(ids);
        }

        [Fact]
        public void ASecondBatchRebuildsTheLayoutAndChecksApprovalAgain()
        {
            SaveTestProfile("bottom", true);
            var batch = JObject.Parse(File.ReadAllText(Path.Combine(examples, "layout-bottom.inline.json")));
            byte[] request = Encoding.UTF8.GetBytes(batch.ToString());
            service.LayoutAssetsDirectory = Path.Combine(temp, "assets");
            Directory.CreateDirectory(service.LayoutAssetsDirectory);
            string logo = Path.Combine(service.LayoutAssetsDirectory, "logo.png");
            File.Copy(Path.Combine(examples, "assets", "logo.png"), logo);
            using (var stream = new MemoryStream(request))
                Assert.All(service.ProcessRequestBatch(stream), result => Assert.True(result.Succeeded));
            Assert.Equal(6, queues.Count);
            Assert.Equal(3, ids.Count);

            File.Delete(logo);
            using (var changed = new Bitmap(600, 240)) changed.Save(logo, ImageFormat.Png);
            using (var stream = new MemoryStream(request))
            {
                var ex = Assert.Throws<InvalidDataException>(() => service.ProcessRequestBatch(stream));
                Assert.Contains("qualified PDF profile", ex.Message);
            }
            Assert.Equal(6, queues.Count);
            Assert.Equal(3, ids.Count);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(5400)]
        [InlineData(10800)]
        public void PreprintedStockUsesTheLayoutCutsWithoutAddingMicr(int top)
        {
            var request = new CheckPrintBatchRequest
            {
                TemplateLayout = new TemplateDefinition
                {
                    Check = new CheckBounds { Top = top, Height = 5040 },
                    Fields = { ["PayeeName"] = new TemplateElement(720, top + 420) }
                },
                PrintEnabled = false,
                Payments = new[]
                {
                    new CheckPayment { JobId = "preprinted", MergeFields = { ["PayeeName"] = "Demo" } }
                }
            };
            var pair = Assert.Single(service.PreviewBatch(request));
            foreach (byte[] pdf in new[] { pair.Check, pair.Copy })
            {
                Assert.DoesNotContain("+MICR#20Encoding", Encoding.ASCII.GetString(pdf));
                using (var bitmap = WindowsPdfPrintTransport.RenderPage(pdf))
                    CheckInk(bitmap, top * 600 / 1440, true);
            }
            Assert.Empty(queues);
            Assert.Empty(ids);
        }

        [Theory]
        [InlineData("amount")]
        [InlineData("missing")]
        [InlineData("additional")]
        [InlineData("coordinate")]
        [InlineData("font")]
        [InlineData("logo")]
        [InlineData("cut")]
        public void AnyInvalidRowOrChangedLayoutStopsBeforeAudit(string error)
        {
            var profile = SaveTestProfile("bottom", true);
            var batch = JObject.Parse(File.ReadAllText(Path.Combine(examples,"layout-bottom.inline.json")));
            var layout = batch["TemplateLayout"];
            var last = (JObject)batch["Payments"][2]["MergeFields"];
            switch (error)
            {
                case "amount": last["AmountNumeric"] = new string('8', 100); break;
                case "missing": last.Remove("Memo"); break;
                case "additional": last["Dummy"] = "x"; break;
                case "coordinate": layout["Fields"]["PayeeName"][0] = 721; break;
                case "font": layout["Defaults"]["FontSize"] = 12; break;
                case "logo":
                    using (var image = new Bitmap(600,240)) image.Save(Path.Combine(temp,"logo.png"), ImageFormat.Png);
                    service.LayoutAssetsDirectory = temp;
                    break;
                case "cut":
                    profile.CheckTopTwips -= 20;
                    File.WriteAllText(Path.Combine(temp,"layout-bottom.json"), JsonConvert.SerializeObject(profile));
                    break;
            }
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(batch.ToString())))
            {
                var ex = Assert.Throws<InvalidDataException>(() => service.ProcessRequestBatch(stream));
                if (error == "amount") Assert.Contains("Job 3", ex.Message);
                if (error == "coordinate" || error == "font" || error == "logo")
                    Assert.Contains("qualified PDF profile", ex.Message);
            }
            Assert.Empty(queues);
            Assert.Empty(ids);
        }

        [Theory]
        [InlineData("top",0)]
        [InlineData("middle",2250)]
        [InlineData("bottom",4500)]
        public void AllSourcesGiveMatchingPreviewsAndCaptureRouting(string position, int cut)
        {
            var profile = SaveTestProfile(position, false);
            var generated = PdfTemplateGenerator.GenerateFile(Layout(position));
            Assert.Equal(profile.TemplateSha256, generated.TemplateSha256);
            var report = JObject.Parse(generated.ReportJson);
            var payee = report["Geometry"]["Boxes"].Single(b => (string)b["Name"]=="PayeeName");
            Assert.Equal(720, (int)payee["X"]);
            Assert.Equal(cut + 750, (int)payee["Y"] * 600 / 1440);
            var reviewRoot = Environment.GetEnvironmentVariable("MICRFORGE_TEMPLATE_REVIEW");
            string dir = Path.Combine(reviewRoot ?? temp, position);
            Directory.CreateDirectory(dir);
            string blank = Path.Combine(dir, "template.pdf");
            File.WriteAllBytes(blank, generated.Pdf);
            File.WriteAllText(Path.Combine(dir, "template-report.json"), generated.ReportJson);
            var input = JObject.Parse(File.ReadAllText(Batch(position)));
            input.Remove("TemplateLayoutPath");
            var rasterHashes = new Dictionary<string,string>();
            foreach (string source in new[] { "file", "inline", "pdf" })
            {
                string path = Batch(position);
                if (source != "file")
                {
                    var job = (JObject)input.DeepClone();
                    if (source == "inline")
                    {
                        job["TemplateLayout"] = JObject.Parse(File.ReadAllText(Layout(position)));
                        Directory.CreateDirectory(Path.Combine(temp, "assets"));
                        File.Copy(Path.Combine(examples, "assets", "logo.png"), Path.Combine(temp,"assets","logo.png"));
                    }
                    else job["TemplatePdfPath"] = blank;
                    path = Path.Combine(temp, source + ".json");
                    File.WriteAllText(path, job.ToString());
                }
                var results = service.PreviewConfigFileBatch(path);
                Assert.Equal(3, results.Count);
                Assert.Empty(queues);
                Assert.Empty(ids);
                for (int i = 0; i < results.Count; i++)
                {
                    string folder = Path.Combine(dir, source, $"job-{i+1:D3}");
                    void Check(byte[] pdf, bool copy)
                    {
                        string name = copy ? "void-copy" : "check-preview";
                        Assert.Equal(!copy, Encoding.ASCII.GetString(pdf).Contains("+MICR#20Encoding"));
                        using (var doc = PdfReader.Open(new MemoryStream(pdf), PdfDocumentOpenMode.Modify))
                        {
                            Assert.Null(doc.Internals.Catalog.Elements.GetDictionary("/AcroForm"));
                            string text = Encoding.ASCII.GetString(doc.Pages[0].Contents.CreateSingleContent().Stream.UnfilteredValue);
                            Assert.Contains(copy ? "VOID - COPY" : "VOID - PREVIEW", text);
                        }
                        if (reviewRoot == null && i != 0) return;
                        using (var bitmap = WindowsPdfPrintTransport.RenderPage(pdf))
                        using (var png = new MemoryStream())
                        {
                            Assert.Equal(5100,bitmap.Width);
                            Assert.Equal(6600,bitmap.Height);
                            CheckInk(bitmap, cut, copy);
                            bitmap.Save(png, ImageFormat.Png);
                            string key = i + name;
                            using (var hash = System.Security.Cryptography.SHA256.Create())
                            {
                                string digest = Convert.ToBase64String(hash.ComputeHash(png.ToArray()));
                                if (source == "file") rasterHashes.Add(key,digest);
                                else Assert.Equal(rasterHashes[key], digest);
                            }
                            if (reviewRoot == null) return;
                            Directory.CreateDirectory(folder);
                            File.WriteAllBytes(Path.Combine(folder,name+".pdf"), pdf);
                            File.WriteAllBytes(Path.Combine(folder,name+".png"), png.ToArray());
                        }
                    }
                    Check(results[i].Check, false);
                    Check(results[i].Copy, true);
                }
            }
            Assert.Throws<InvalidOperationException>(() => service.ProcessConfigFileBatch(Batch(position)));
            Assert.Empty(ids);
            SaveTestProfile(position, true);
            foreach (string source in new[] { Batch(position), Path.Combine(temp,"inline.json"), Path.Combine(temp,"pdf.json") })
            {
                var results = service.ProcessConfigFileBatch(source);
                Assert.All(results, r => Assert.True(r.Succeeded));
                string c = profile.CheckPrinter;
                Assert.Equal(new[] { c,profile.CopyPrinter,profile.CopyPrinter,c,c,c },queues);
                queues.Clear();
            }
        }

        private static void CheckInk(Bitmap bitmap, int top, bool copy)
        {
            // Independent physical targets relative to the cut, including Windows raster tile boundaries.
            int found = 0;
            for (int x = 0; x < 5100; x += 4)
                for (int y = top+1725; y < top+2100; y += 4)
                    if (bitmap.GetPixel(x,y).R < 128)
                    {
                        Assert.InRange(y,top+1838,top+1987);
                        found++;
                    }
            if (copy) Assert.Equal(0,found);
            else
            {
                Assert.True(found > 100);
                foreach (int target in new[] {1762,2512})
                {
                    int last = -1;
                    for (int x = target-60; x <= target+8; x++)
                        for (int y = top+1850; y < top+1950; y++)
                            if (bitmap.GetPixel(x,y).R < 128) last = x;
                    Assert.InRange(last,target-1,target+1);
                }
            }
            Assert.True(Enumerable.Range(1500,2000).Any(x =>
            {
                var pixel = bitmap.GetPixel(x,top+860);
                return pixel.R > pixel.G+40;
            }), "VOID stamp is missing from the check face.");
        }
    }
}

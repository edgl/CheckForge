# Library integration

## PDF AcroForm check jobs

Reference `MICRForge.Pdf.dll`. The `CheckPrintJobService` API is the same entry point for Visual Studio projects and the standalone executable. Create a PDF with named AcroForm text fields that match the case-sensitive keys in `MergeFields`.

```csharp
using MICRForge.Pdf;
using System.Collections.Generic;

var service = new CheckPrintJobService();
var request = new CheckPrintJobRequest
{
	TemplatePdfPath = @"C:\Checks\business-check-template.pdf",
	CheckPrinter = @"\\server\check-printer",
	CopyPrinter = @"\\server\copy-printer",
	JobId = "caller-generated-unique-job-42",
	MergeFields = new Dictionary<string, string>
	{
		["PayeeName"] = "Example Payee",
		["AmountNumeric"] = "$125.00"
	}
};

CheckPrintJobResult result = service.Print(request);
if (!result.Succeeded)
{
	// Inspect result.Check and result.Copy independently; do not retry an ambiguous result automatically.
}
```

The default constructor uses ManagedPdfTemplateFiller and WindowsPdfPrintTransport. Deploy the complete .NET publish folder and use the [profile guide](BusinessCheckTemplate.md) for a check that needs MICR. The example above assumes preprinted stock. For MICR set request.ProfileId and request.MicrLine separately. A trusted host may supply the profile directory through new CheckPrintJobService(profileDirectory).

PreviewConfigFile(path) returns CheckDocuments.Check and CheckDocuments.Copy as separate VOID PDF byte arrays without printing or registering an audit job. It uses the service's profile directory. WindowsPdfPrintTransport.RenderPage(pdfBytes) returns a disposable 600 DPI bitmap for offline inspection. The service prepares both documents before submission and reports independent queue results. SpoolSubmitted only confirms submission.

## Multiple payments

Build a `CheckPrintBatchRequest` in memory with one template, printer pair and optional `ProfileId`. Put shared form values in `CommonFields`. Add a `CheckPayment` to `Payments` for each payment with its own `JobId`, `MergeFields` and, for MICR, `MicrLine`. A row overrides common field values, copy destination and count. Disabled batch outputs stay disabled. Call `service.PrintBatch(batch)` once. See the [working C# sample](../samples/CheckForgeDemo/ProgrammaticBatch.cs) and [capture-only walkthrough](GettingStarted.md#submit-several-payments-from-c-without-a-job-file).

The [matching JSON format](../examples/check-job.example.json) works with file and stream methods. The [full array](../examples/check-batch.example.json) also supports different templates or check queues per job. Preview without contacting a queue from a project folder with access to the examples.

```csharp
var previewService = new CheckPrintJobService(@"examples\pdf-profiles");
var previews = previewService.PreviewConfigFileBatch(@"examples\check-job.example.json");
foreach (var pair in previews)
{
    // pair.Check and pair.Copy contain the two VOID PDFs for this entry.
}
```

Live printing methods accept a file (`ProcessConfigFileBatch`), UTF-8 JSON stream (`ProcessRequestBatch`) or `IEnumerable<CheckPrintJobRequest>` (`PrintBatch`). Each returns ordered results. Use only one submission method per payment.

```csharp
// Live submission requires an approved payment file and production profiles.
var results = service.ProcessConfigFileBatch(@"C:\Checks\approved-batch.json");
foreach (var job in results)
{
    var original = job.Check.Status;
    foreach (var copy in job.Copies)
    {
        // Persist the per-copy status and ordinal in your payment system.
        var status = copy.Status;
    }
}
```

`Copy` retains the first failed copy result or the first successful one. With no copies it reports `Skipped` and `Copies` is empty. `Succeeded` covers all enabled outputs. It is true when every output was intentionally skipped. The single-job methods reject multi-payment requests before submission. See [batch options and recovery](CLI.md#batch-jobs-and-void-copies).

## Generate and fill in one call

Build [CheckForgeDemo](../samples/CheckForgeDemo/CheckForgeDemo.sln) with the `--layout` argument for a capture-only run. [ProgrammaticLayout.cs](../samples/CheckForgeDemo/ProgrammaticLayout.cs) creates a bottom check and [ProgrammaticBatch.cs](../samples/CheckForgeDemo/ProgrammaticBatch.cs) supplies three synthetic payments on preprinted stock. No job or layout file is needed.

```csharp
var service = new CheckPrintJobService {
    LayoutAssetsDirectory = Path.Combine(examples, "assets")
};
var batch = CheckForgeDemo.ProgrammaticBatch.CreatePayments();
batch.TemplateLayout = CheckForgeDemo.ProgrammaticLayout.CreateBottom();
var previews = service.PreviewBatch(batch);  // One VOID pair per payment
```

For a file instead, set only `batch.TemplateLayoutPath = Path.Combine(examples, "layout-bottom.json");` on the new batch. To generate separately, call `PdfTemplateGenerator.Generate(layout, assetsDirectory)` or `PdfTemplateGenerator.GenerateFile(path)`. Save `Pdf` and `ReportJson` and use `TemplatePdfPath` for future requests. Never provide more than one source. Streamed PDFs require all source properties to be unset.

For an individual job use `service.Preview(request)`. `PrintBatch` and `Print` submit enabled outputs immediately. Each invocation regenerates any supplied layout and checks the resulting PDF against the configured MICR profile before submission. Install the matching DLL set including Newtonsoft.Json. See [CLI and asset resolution](CLI.md) for JSON details.

## Other supported entry points


```csharp
// Stream a PDF template while keeping job data in the request object.
using (var template = File.OpenRead(@"C:\Checks\business-check-template.pdf"))
{
	request.TemplatePdfPath = null;
	result = service.Print(template, request);
}

// Read the JSON request/config schema from a file or stream.
result = service.ProcessConfigFile(@"C:\Checks\job.json");
using (var json = File.OpenRead(@"C:\Checks\job-request.json"))
	result = service.ProcessRequest(json);
```

`ProcessConfigFile` resolves a relative `TemplatePdfPath` against the config file location. `ProcessRequest` accepts UTF-8 JSON and can use `TemplatePdfBase64` for a complete streamed request. `Print(Stream, request)` accepts raw PDF bytes; the request must not also specify a template path or base64 PDF. PDF templates are limited to 20 MB, flattened output to 40 MB, and JSON requests to 36 MB. The default persistent duplicate-job audit state is under the current identity's `%LOCALAPPDATA%\MICRForge\print-audit`; use unique job IDs and only set `ReprintAcknowledged` after resolving the previous submission.

Use flat single-line text widgets with explicit font sizes. The managed filler uses black Arial and respects field alignment. Verify the layout after conversion. Hardware, stock, bank rules and signal strength require independent qualification.

## Legacy PCL integration

Reference `MICRForge.Core.dll` and `MICRForge.Pcl.dll` for parsing, validation, software rasterization, and PCL generation. The CLI project demonstrates dependency composition. No shell is started by the library API.

```csharp
using MICRForge.Core;
using MICRForge.Pcl;

var engine = new MicrForgeEngine(new Pcl5eRenderer());
var profile = new PrinterProfile
{
	Id = "dev-letter",
	Language = "PCL5E",
	PageWidthTwips = 12240,
	PageHeightTwips = 15840,
	RasterDpi = 600,
	ApprovedForProduction = false
};

var elements = engine.Parse("x:2160,y:5040,text:Example");
engine.Validate(elements, profile);
byte[] pcl = engine.RenderPcl(elements, profile, assetsDirectory: null);
```

A caller can construct typed elements directly and use `RenderPcl(IReadOnlyList<PrintElement>, ...)`, avoiding compact-string formatting entirely. Exceptions indicate parse, validation, asset, or rendering errors; treat generated PCL and input check data as sensitive.

## Explicit RAW printing

To use the Windows spooler, also reference `MICRForge.Printers.dll` and explicitly compose the service:

```csharp
using MICRForge.Printers;

var printService = new RawPrintService(new WindowsRawPrintTransport());
var printingEngine = new MicrForgeEngine(new Pcl5eRenderer(), printService);
var result = printingEngine.Print(elements, approvedProfile, approvedProfile.PrinterQueueName,
	assetsDirectory: null, jobId: "caller-generated-job-42");
```

The profile must be approved for production, declare PCL5E, and name the exact queue. `SpoolSubmitted` means the Windows spooler accepted the job, not that the physical page was printed. If `PrintSubmissionException.StatusAmbiguous` is true, do not automatically retry; inspect the queue and resolve the status before any reprint.

Every production attempt requires a caller-supplied job ID. `RawPrintService` stores a hashed-ID audit trail beneath `%LOCALAPPDATA%\MICRForge\print-audit`; a previously used ID is rejected unless `reprintAcknowledged: true` is explicitly supplied. Protect the audit directory and back it up according to local retention policy.

The example assets contain a freeware MICR TTF for the synthetic void preview only; the API does not use it as a PCL font or provide an approved bank layout. A caller-provided `IMicrFontProvider` and `IMicrRenderer` are needed for PCL MICR output; the default renderer rejects MICR jobs. Preserve the font's included `!license.txt` when redistributing it.

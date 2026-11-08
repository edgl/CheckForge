# Library integration

Reference `MICRForge.Core.dll` and `MICRForge.Pcl.dll` for parsing, validation, software rasterization, and PCL generation. The CLI project demonstrates dependency composition. No shell is started by the library API.

```csharp
using MICRForge.Core;
using MICRForge.Pcl;

var engine = new MicrForgeEngine(new Pcl5eRenderer());
var profile = new PrinterProfile
{
	Id = "dev-letter",
	Language = "PCL5E",
	PageWidthMils = 8500,
	PageHeightMils = 11000,
	RasterDpi = 600,
	ApprovedForProduction = false
};

var elements = engine.Parse("x:1500,y:3500,text:Example");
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

The API does not include a licensed MICR font or approved bank layout. A caller-provided `IMicrFontProvider` and `IMicrRenderer` must be independently qualified; the default renderer rejects MICR jobs.

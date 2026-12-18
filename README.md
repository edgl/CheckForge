# MICRForge

MICRForge prints business checks from fillable PDFs on Windows. The default .NET Framework 4.8.1 workflow uses PDFsharp-GDI to compose documents and Windows.Data.Pdf to render them. It requires no Java, Office or desktop PDF viewer. The optional Apache PDFBox bridge and legacy PCL 5e engine remain available.

[Open the illustrated Windows guide](docs/GettingStarted.html) · [Read the Markdown version](docs/GettingStarted.md)

## Build and preview

Use a 64-bit Windows development machine with the .NET Framework 4.8.1 targeting pack, a current .NET SDK and Windows SDK 10.0.26100.0 or 10.0.22621.0. For another installed SDK, set the MSBuild property `WindowsMetadataVersion` to its version.

```powershell
dotnet build CheckForge.slnx -c Release
dotnet test tests/MICRForge.UnitTests -c Release
dotnet publish src/MICRForge.Cli -c Release -o artifacts\windows
.\artifacts\windows\MICRForge.exe --config examples\check-single.example.json --preview-dir artifacts\preview
```

Use a new preview directory. Both documents are marked VOID. The CLI reads preview profiles from the config's adjacent `pdf-profiles` directory and never contacts a queue in preview mode. See the [example job](examples/check-single.example.json), [demo profile](examples/pdf-profiles/demo-letter.json) and [qualification procedure](docs/BusinessCheckTemplate.md).

## Batch jobs and copies

Set the printers, template and issue date once in [check-job.example.json](examples/check-job.example.json). Its `Payments` array contains three different payees, amounts and copy options. Preview the batch with `.\artifacts\windows\MICRForge.exe --config examples\check-job.example.json --preview-dir artifacts\three-payments`.

For a batch built entirely in C#, open the [Visual Studio sample](samples/CheckForgeDemo/CheckForgeDemo.sln) and run with `--batch`. [ProgrammaticBatch.cs](samples/CheckForgeDemo/ProgrammaticBatch.cs) submits three payments in one call. This demo captures six PDFs locally without using a printer.

For independent settings, preview the [five-job JSON array](examples/check-batch.example.json) with `MICRForge.exe --config examples/check-batch.example.json --preview-dir artifacts/batch-preview`. Set `PrintEnabled`, `PrintCheck`, `PrintCopies` and `CopyCount` per payment. Repeat the check queue name in `CopyPrinter` for an approved shared printer or use a separate queue. The default remains one original and one VOID copy. See [batch controls and recovery](docs/GettingStarted.md#batch-jobs-and-void-copies).

## Printing

Deploy the complete published directory. Install approved profiles in a protected `pdf-profiles` directory beside the executable. Submit a trusted job with `MICRForge.exe --config job.json` or `--request-stdin`. Each job requires a unique ID. See the [CLI](docs/CLI.md) and [library guide](docs/LibraryIntegration.md).

The service flattens ordinary fields once. It creates a separate VOID copy from this body before adding any MICR data to the check. For stock with preprinted MICR, omit both `ProfileId` and `MicrLine` to preserve the unprofiled workflow. Keep all MICR data out of ordinary fields and static artwork.

The Windows transport requires a matching sheet and 600 DPI on every enabled queue. It requests one simplex copy, compensates for hardware margins and uses a silent print controller. Use dedicated physical queues that do not prompt for output. Test the exact driver and stock. Investigate uncertain results before acknowledging a reprint. Protect job files, previews, audit records and the spooler.

The optional PDFBox path uses the two-path library constructor. Build it with a JDK and Maven via `mvn --batch-mode --file java/MICRForge.PdfBoxBridge/pom.xml verify`. The optional `scripts/package-pdfbox.ps1` adds those dependencies to the distribution. The CLI still defaults to Windows. Set `MICRFORGE_JAVA_PATH` and `MICRFORGE_PDFBOX_BRIDGE_JAR` to enable compatibility tests.

## Legacy PCL output

`MICRForge.Core.dll` exposes `MicrForgeEngine` and typed `PrintElement` APIs. Compose it with `MICRForge.Pcl.dll` for PCL output; `MICRForge.Printers.dll` provides opt-in Windows RAW printing. The legacy CLI still supports `--profile`, `--data`, and PCL actions; see the CLI reference.

PCL coordinates, page dimensions and offsets use integer twips (1/1440 inch). The development profile and bundled demo font cannot authorize production PCL MICR output. The default renderer rejects MICR without an approved provider and renderer. Review [printer qualification](docs/PrinterQualification.md) for device and optional GhostPCL tests.

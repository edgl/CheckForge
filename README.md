# MICRForge

MICRForge prints business checks from fillable PDFs on Windows. The .NET Framework 4.8.1 workflow uses PDFsharp-GDI to compose documents and Windows.Data.Pdf to render them. It requires no Office installation or desktop PDF viewer. The .NET PCL 5e engine remains available for compatible printers.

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

## Windows build artifacts

[GitHub Actions](https://github.com/edgl/CheckForge/actions/workflows/windows.yml) builds and tests the solution on Windows Server 2025 for pushes to `master`, pull requests to `master`, version tags starting with `v` and manual runs. Open a successful run and choose one ZIP from the summary or the **Artifacts** section. Version tags use the tag name. Other runs use the first 12 characters of the commit SHA.

| Download | Contents |
| --- | --- |
| `CheckForge-Customer-<version>.zip` | Extract all files and open **START-HERE.html**. Includes the product in `bin`, sample jobs, layout JSON, blank PDF templates with reports, unapproved demo profiles, demo assets and a standalone Visual Studio project. |
| `CheckForge-Windows-<version>.zip` | Deploy the EXE, configuration, DLLs and notices together. This archive excludes samples, fonts, profiles and tools. |

To build both locally on Windows, run `./scripts/package-windows.ps1` in PowerShell 7.3+ from the repository root with a current .NET SDK (10 or later). ZIPs go to `artifacts/packages`. The script publishes into a fresh staging folder, then extracts both archives, compares their binaries, checks the guide links, previews the bundled jobs, validates PCL and runs the standalone C# demo in capture mode. It never contacts a printer.

The staged **unapproved demo profiles only** use hashes of the blank templates generated on the build machine. Windows font versions can change those hashes. The fixed-PDF quick start is independent of generated layout hashes. Keep production profiles outside these packages. Review the [demo font license](examples/assets/micr-encoding/!license.txt) before redistribution. It restricts charging for distribution, including as part of a bundle.

To run the PCL rendering test locally, set `GHOSTPCL_PATH` to the full path of `gpcl6win64.exe`. The workflow verifies and installs GhostPCL for that test only. PDF tests use an isolated capture transport. A passing build does not qualify a physical printer.

## Template layouts

Use a saved PDF, a [reusable layout file](examples/layout-bottom.batch.json) or an [inline layout and payments](examples/layout-bottom.inline.json). The generator defaults to twips. It reserves the MICR band and supports separate check and voucher positions, labels, named fields and local PNG/JPEG logos.

```powershell
.\artifacts\windows\MICRForge.exe --generate-template examples\layout-bottom.json --output-dir artifacts\bottom
.\artifacts\windows\MICRForge.exe --config examples\layout-bottom.batch.json --preview-dir artifacts\bottom-preview
.\scripts\review-templates.ps1
```

The review script compares three layouts and three sources using synthetic payments and a capture printer. Open its local index to inspect the 54 preview documents. See the [diagram and layout specification](docs/TemplateGeneratorPlan.md) and [Visual Studio layout example](samples/CheckForgeDemo/ProgrammaticLayout.cs). Generated templates use the managed PDF path. Regenerated blanks must match the exact hash in the qualified MICR profile.

## Batch jobs and copies

Set the printers, template and issue date once in [check-job.example.json](examples/check-job.example.json). Its `Payments` array contains three different payees, amounts and copy options. Preview the batch with `.\artifacts\windows\MICRForge.exe --config examples\check-job.example.json --preview-dir artifacts\three-payments`.

For a batch built entirely in C#, open the [Visual Studio sample](samples/CheckForgeDemo/CheckForgeDemo.sln) and run with `--batch`. [ProgrammaticBatch.cs](samples/CheckForgeDemo/ProgrammaticBatch.cs) submits three payments in one call. This demo captures six PDFs locally without using a printer.

For independent settings, preview the [five-job JSON array](examples/check-batch.example.json) with `MICRForge.exe --config examples/check-batch.example.json --preview-dir artifacts/batch-preview`. Set `PrintEnabled`, `PrintCheck`, `PrintCopies` and `CopyCount` per payment. Repeat the check queue name in `CopyPrinter` for an approved shared printer or use a separate queue. The default remains one original and one VOID copy. See [batch controls and recovery](docs/GettingStarted.md#batch-jobs-and-void-copies).

## Printing

Deploy the complete published directory. Install approved profiles in a protected `pdf-profiles` directory beside the executable. Submit a trusted job with `MICRForge.exe --config job.json` or `--request-stdin`. Each job requires a unique ID. See the [CLI](docs/CLI.md) and [library guide](docs/LibraryIntegration.md).

The service flattens ordinary fields once. It creates a separate VOID copy from this body before adding any MICR data to the check. For stock with preprinted MICR, omit both `ProfileId` and `MicrLine` to preserve the unprofiled workflow. Keep all MICR data out of ordinary fields and static artwork.

The Windows transport requires a matching sheet and 600 DPI on every enabled queue. It requests one simplex copy, compensates for hardware margins and uses a silent print controller. Use dedicated physical queues that do not prompt for output. Test the exact driver and stock. Investigate uncertain results before acknowledging a reprint. Protect job files, previews, audit records and the spooler.

## Legacy PCL output

`MICRForge.Core.dll` exposes `MicrForgeEngine` and typed `PrintElement` APIs. Compose it with `MICRForge.Pcl.dll` for PCL output; `MICRForge.Printers.dll` provides opt-in Windows RAW printing. The legacy CLI still supports `--profile`, `--data`, and PCL actions; see the CLI reference.

PCL coordinates, page dimensions and offsets use integer twips (1/1440 inch). The development profile and bundled demo font cannot authorize production PCL MICR output. The default renderer rejects MICR without an approved provider and renderer. Review [printer qualification](docs/PrinterQualification.md) for device and optional GhostPCL tests.

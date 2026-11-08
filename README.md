# MICRForge

MICRForge is a .NET Framework 4.8.1 command-line tool and reusable library for generating PCL 5e check-page output from positioned text and image elements. It rasterizes normal text and images in software so output does not depend on printer-resident fonts.

## Build and test

On Windows with the .NET Framework 4.8.1 targeting pack installed:

```powershell
dotnet build CheckForge.slnx -c Release
dotnet test tests/MICRForge.UnitTests/MICRForge.UnitTests.csproj -c Release
```

GhostPCL is not bundled. See [GhostPCL and visual verification](docs/PrinterQualification.md#ghostpcl-visual-verification) for optional local simulation.

## Generate a sample PCL file

The repository includes a synthetic `examples/assets/logo.png`; run from the repository root in PowerShell:

```powershell
.\src\MICRForge.Cli\bin\Release\net481\MICRForge.exe --profile profiles\dev-letter.json --data-file examples\sample-job.txt --assets-dir examples\assets --out sample.pcl
```

`--out` only writes a file. It never submits a print job. Use `--data-file` for sensitive or long jobs; `--data` may be visible in process listings and shell history. The sample is synthetic and contains no bank or account data.

## CLI

```text
MICRForge --profile profile.json (--data <text> | --data-file job.txt) (--out file.pcl | --print --printer <queue> --job-id <id> [--reprint-ack] | --validate)
```

See [CLI reference](docs/CLI.md) for parsing syntax, limits, actions, and exit behavior.

## Library

`MICRForge.Core.dll` exposes `MicrForgeEngine` and typed `PrintElement` APIs. Compose it with `MICRForge.Pcl.dll` for PCL output; `MICRForge.Printers.dll` provides opt-in Windows RAW printing. See [library integration](docs/LibraryIntegration.md).

## Safety and limitations

- This implementation emits a conservative PCL 5e raster stream; it does not implement PCL XL, PDF, or arbitrary printer-language detection.
- Printer enumeration is informational only. RAW output is guarded by a production-approved PCL5E profile and exact configured queue match; a Windows queue name is not proof of device capability.
 Spooler acceptance is not proof of physical output, and uncertain jobs are never automatically retried. Production submissions require a caller-supplied job ID and persistent audit state; duplicate IDs need an explicit reprint acknowledgment.
- MICR input tokens are validated, but the default renderer intentionally rejects MICR output. A licensed and vendor-verified PCL E-13B soft-font provider, approved bank-specific renderer/profile, compatible magnetic toner and stock, and physical qualification are required. No font or bank profile is included.
- GhostPCL can show layout behavior only. Neither simulation nor generated PCL establishes bank approval, magnetic signal quality, printer compatibility, or physical MICR compliance.
- No check contents are logged by default. Keep data files, image assets, and generated PCL in appropriately protected locations.

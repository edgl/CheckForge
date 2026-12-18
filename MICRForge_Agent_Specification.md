# MICRForge — Agent Implementation Specification

**Version:** 1.0 (proposed MVP)  
**Application type:** Windows command-line EXE and reusable C# library  
**Target framework:** .NET Framework 4.8 (`net48`), using SDK-style projects  
**Primary output:** PCL 5/5e printer-language byte stream  
**Primary test target:** GhostPCL, without requiring a physical printer

## 1. Your assignment

Build a production-oriented but small, well-tested C# solution called **MICRForge**. Its job is to accept a **single compact parameter describing text and image positions**, create a full check page including an optional MICR line, generate raw PCL, and optionally send that PCL to a selected compatible laser printer. It must also be callable as a .NET Framework 4.8 DLL.

**Work in iterative milestones**. First implement parsing and output-to-file with tests; then graphics; then MICR soft-font support; then spooler integration and printer discovery. Do not claim physical MICR compliance based on simulation alone. Do not build a GUI or require actual printer hardware to run tests.

## 2. Scope, boundaries, and constraints

### MVP required

1. `MICRForge.exe` (console application) and `MICRForge.Core.dll` (reusable API), both targeting `net48`.
2. A single `--data` argument with repeatable `|`-separated elements, plus `--data-file` for secure/longer input.
3. Text elements, image elements, and MICR elements with precise coordinate handling.
4. PCL 5/5e generation using a conservative command subset, saved to `.pcl` for testing.
5. Rasterization of normal text and images into PCL-compatible graphics to avoid reliance on arbitrary printer-resident fonts.
6. An adapter for a supplied PCL E-13B font asset (do not invent/reconstruct a MICR font or substitute an ordinary font; preserve any distribution terms that accompany the font).
7. Raw Windows spooler transport for approved PCL-compatible printers only.
8. Printer profiles, position calibration offsets, careful validation, useful errors, and no automatic retry of check jobs.
9. GhostPCL simulation tests and parser/unit tests.
10. Simple integration guide for EXE and DLL consumers.

### Deferred (design extension points, but do not claim these are implemented)

- PCL XL/PCL 6 encoder: **separate backend**, not merely renamed PCL 5 commands.
- PDF generator and native-PDF printing.
- PostScript backend, complex template editor, graphic UI, distributed print service, printer certification automation.
- Automatic bank MICR approval or physical test equipment integration.

Not all laser printers understand PCL. If a device cannot be positively identified as supporting the selected printer language, reject raw printing; do not guess.

## 3. Coordinate model

- All `x`, `y`, `w`, `h`, profile page dimensions, and calibration offsets are **integer twips** (1 twip = 1/1440 inch).
- Origin `(0,0)` is the **top-left of the physical page**, not the device's imageable area.
- X increases rightward; Y increases downward.
- Text/image `x,y` refers to the top-left of the element's layout box. If a PCL command uses a character baseline or a different origin, convert internally.
- Size and printer-profile page dimensions use the same units.
- Default page: US Letter, `12240 × 15840` twips; override via an explicit, validated printer/profile configuration for custom check stock.
- Scale is **always 100%**; never auto-fit page contents.
- PCL coordinate conversion is deterministic and explicitly rounded. Do not convert to screen pixels. The 600/1200-DPI raster setting affects raster resolution, not physical element coordinates.
- Apply per-printer X/Y calibration offsets only inside the renderer; never mutate input coordinates.
- MICR glyph spacing and location must follow an approved bank/profile configuration, not arbitrary typographic layout.

## 4. Exact CLI syntax and grammar

### Normal use

**Windows CMD:**

```cmd
MICRForge.exe --profile profiles\dev-letter.json --out check.pcl --data "x:2160,y:5040,text:John Smith|x:8640,y:5040,text:$1,250.00|x:720,y:720,image:logo.png,w:2160,h:864"
```

**PowerShell:** use **single quotes** around `--data` so `$` is not expanded.

```powershell
.\MICRForge.exe --profile profiles\dev-letter.json --out check.pcl --data 'x:2160,y:5040,text:John Smith|x:8640,y:5040,text:$1,250.00|x:720,y:720,image:logo.png,w:2160,h:864'
```

### Supported element forms

- Text: `x:<int>,y:<int>,text:<value>`
- Text with options: `x:<int>,y:<int>,size:<pt>,font:<name>,text:<value>`
- Image: `x:<int>,y:<int>,image:<asset-name>,w:<int>,h:<int>` **or** `x:<int>,y:<int>,w:<int>,h:<int>,image:<asset-name>`
- MICR: `x:<int>,y:<int>,micr:<symbolic-micr-value>`

Examples:

```text
x:2160,y:5040,text:John Smith
x:8640,y:5040,size:11,text:$1,250.00
x:720,y:720,image:logo.png,w:2160,h:864
x:1728,y:14256,micr:{T}021000021{T}{O}123456789{O}000123
```

**Important:** MICR example is synthetic and **not an approved bank MICR format**. Actual printing is permitted only with a validated bank/profile definition.

### Parsing contract

1. `|` separates elements. Each element has exactly one payload field: `text`, `image`, or `micr`. `text` and `micr` must be last; for `image`, `w` and `h` may follow the image filename for backward compatibility with the customer's preferred example.
2. Only recognize exact ASCII field labels `x:`, `y:`, `w:`, `h:`, `size:`, `font:`, `text:`, `image:`, `micr:` (case-insensitive names are acceptable if consistent).
3. `x` and `y` are required, signed integer twip values. Positive `w` and `h` are required for images. Reject duplicate/unknown keys and out-of-range numbers.
4. `text:` or `micr:` must be last; everything after that marker is its value, so commas within `text` are legal (`$1,250.00`). For `image:` followed by `,w:` and `,h:`, parse known trailing numeric fields, and require commas within image filenames to be percent-encoded (`%2C`). Do not naively split ordinary text on every comma.
5. Split the raw string on literal `|` **before decoding** values. Within payloads, support percent-encoding: `%7C` for `|`, `%25` for `%`, `%2C` optionally for comma. Decode exactly once using UTF-8; reject invalid percent-encoding and invalid Unicode where practical. Do not treat `+` as a space.
6. Reject raw pipe, raw CR/LF, empty required payloads, malformed elements, invalid sizes, and any element extending outside page boundaries. For v1, multiline text is unsupported. Do not silently clip or reflow check fields.
7. Whitespace inside payloads is significant. Permit whitespace around numeric/header field values if explicitly documented, but preserve payloads exactly.
8. Set hard limits (for example: 1,000 elements/job, 16,384 characters/text element, 5 MB data-file, 10 MB individual image) and validate before rendering.
9. Text defaults: Arial-equivalent licensed/system font in the **software renderer**, 10 pt, normal weight, left anchored. Font names must come from an allowlist; do not rely on the printer having that font.
10. A strict `--data-file path` option reads the **same `|`-separated UTF-8 syntax** from a local file, without shell argument exposure or command-line length limitations. `--data` and `--data-file` are mutually exclusive.

### Required CLI switches

```text
--data "..."             Compact input string
--data-file job.txt       Input from UTF-8 file (recommended for sensitive data)
--profile profile.json    Required printer/layout configuration
--assets-dir path         Allowed root directory for referenced images
--out file.pcl            Write generated PCL; does not print
--printer "Queue Name"    Windows printer queue (with --print)
--print                   Explicitly submit to approved printer queue
--validate                Parse + validate only; do not print
--list-printers           List installed Windows printer queues
--help                    Usage and examples
```

One action is required: `--out`, `--print`, or `--validate`. Never print merely because `--printer` is provided. Give nonzero exit codes for parse errors, asset/profile errors, unsupported printer, rendering errors, and spooler errors. Output a short human-readable status and optional machine-readable JSON status; never print bank account values or raw check data to logs by default.

## 5. MICR input rules

- `{T}` = transit symbol, `{O}` = on-us, `{A}` = amount, `{D}` = dash (these are **input tokens**, not bytes/characters assumed by the printer). The engine maps tokens to the configured E-13B PCL soft-font encoding.
- A `micr:` payload is a *symbolic MICR layout string*. It must be checked against an **approved MICR profile** for the relevant bank/check format before production printing.
- The software must **not** assume any universal sequence of routing/account/check fields, or that an arbitrary `x,y` is acceptable. Store MICR bounding/anchor expectations and character spacing in the approved profile; reject out-of-tolerance positions rather than silently moving them.
- MICR cannot be resized, kerned, font-substituted, bolded, anti-aliased, or rendered using the ordinary text pipeline.
- Font files are configured in the profile. TTF/OTF files may pass profile file validation, but they are not PCL soft-font downloads. The configured `IMicrFontProvider` must convert them into a usable PCL E-13B soft-font command stream and symbol map; extension alone never establishes compatibility.
- Implement `IMicrFontProvider` and `IMicrRenderer`: load/validate font file, select non-conflicting font ID, emit correct PCL soft-font download commands and binary data, map symbols, position and render line.
- Download/reselect the font per job as needed. Verify ordering of PCL resets versus font download so the font is not inadvertently discarded.
- The final physical printer must have compatible magnetic MICR toner and approved stock. Simulation proves **layout logic only**, not magnetic or physical compliance.

## 6. Graphic and text rendering

**Text (non-MICR):** Render as monochrome raster (or a separate tested vector/font backend later) at the configured 600 DPI default. This avoids printer-resident font dependencies. Account for physical font size, glyph bounds, transparency, and consistent metrics. No truncation without an error.

**Images:** Resolve `image:<asset-name>` beneath `--assets-dir`. Support PNG and JPEG initially; BMP optionally. Prefer no arbitrary absolute paths or directory traversal. Validate extension, actual file contents, decoded dimensions and memory requirements. Resize into `w × h` bounding box while preserving aspect ratio; letterbox transparently/white instead of distorting. Convert to 1-bit monochrome with tested threshold/dithering. Position via PCL raster graphics commands and use a conservative compression mode where supported. Signature images are treated as sensitive assets.

**Page:** Emit necessary PCL job setup, page size, orientation, simplex, correct resolution and final page eject. Respect printer-specific margin limitations and profile settings. Do not generate a partially successful print stream if validation fails.

## 7. Printer support and discovery

- V1 generates **PCL 5e compatible output**; use PCL 5 common-subset commands when practical, but do not promise every historical PCL 5 device works without qualification.
- Make `IPrintRenderer` extensible so PCL XL, PDF, and Windows-GDI/PDF backends can be added separately later. **Do not implement a fake PCL XL backend that emits PCL 5e.**
- Define a `PrinterProfile` with at least: ID, Windows queue name, language, page width/height, raster DPI, tray (if supported), simplex, horizontal/vertical calibration offset, asset root, MICR font path, approved MICR profile ID, and `approvedForProduction` flag.
- Provide local printer enumeration via Windows APIs. Treat discovery as informational only.
- Optional PJL/IPP/SNMP probes may be used where the printer and connection permit; PJL queries require a bidirectional transport and must have timeouts. A Windows queue name or driver title alone is not proof of language support.
- Never send RAW PCL to an unknown/unsupported printer. Production output requires an explicitly approved profile and matching queue/capabilities.

## 8. RAW Windows spooler transport

- Implement `IPrintTransport` and `WindowsRawPrintTransport` using P/Invoke to `OpenPrinter`, `StartDocPrinter` (`pDatatype = "RAW"`), `StartPagePrinter`, `WritePrinter`, `EndPagePrinter`, `EndDocPrinter`, `ClosePrinter` and appropriate failure cleanup.
- Use correct `IntPtr`/marshalling for 32- and 64-bit Windows. Check **all return codes** and written byte counts; handle partial writes until buffer completion or error.
- No Windows print dialog. Send only **fully rendered and validated** PCL bytes. Never route PCL through GDI as plain text.
- Spooler acceptance is **not confirmation of physical printing**. Report `SpoolSubmitted` separately from confirmed physical output; do not automatically retry uncertain check jobs.
- No network/PJL discovery calls should be required just to save `.pcl` to disk or run unit tests.

## 9. Profiles and safety

Example **development-only** profile:

```json
{
  "id": "dev-letter",
  "language": "PCL5E",
  "pageWidthTwips": 12240,
  "pageHeightTwips": 15840,
  "rasterDpi": 600,
  "offsetXTwips": 0,
  "offsetYTwips": 0,
  "approvedForProduction": false,
  "micrFontFile": "assets/micr-encoding/micrenc.ttf",
  "micrProfileId": "DEVELOPMENT-ONLY"
}
```

The `DEVELOPMENT-ONLY` profile must not authorize production check printing. Normal text/image test jobs can be rendered without a MICR font; requests containing MICR require a valid supplied font and profile. Tests may use mock/fixture soft-font binary assets strictly for parser/command-stream tests, without claiming to validate E-13B shapes.

Do not ship bank account details or signatures in source control. Include font distribution terms whenever an asset is redistributed. Do not log check content, dump raw payloads, or retain temporary check images without an explicit secure debug option. For production, support a caller-supplied job ID and audit state; block accidental duplicate submission or require an explicit reprint acknowledgement. Avoid auto-retries after ambiguous spooler failures.

## 10. Solution layout

```text
MICRForge.sln
├── src/
│   ├── MICRForge.Core/           # net48; parsing, domain types, geometry, validation
│   ├── MICRForge.Pcl/            # net48; PCL5e generator, text/images, MICR adapter
│   ├── MICRForge.Printers/       # net48; profiles, Windows RAW spooler, optional discovery
│   └── MICRForge.Cli/            # net48 EXE; CLI and error/status handling
├── tests/
│   ├── MICRForge.UnitTests/      # parser, unit conversion, validation, encoding
│   └── MICRForge.IntegrationTests/ # output PCL + optional GhostPCL rendering
├── profiles/dev-letter.json
├── examples/
├── docs/CLI.md
├── docs/LibraryIntegration.md
├── docs/PrinterQualification.md
└── README.md
```

Use SDK-style `net48` projects with normal NuGet package management. Ensure every dependency supports .NET Framework 4.8. Do not require .NET 8/10 at customer runtime.

### Public library API (illustrative signatures; refine as needed)

```csharp
public sealed class MicrForgeEngine
{
    public ParseResult Parse(string data);
    public ValidationResult Validate(string data, PrinterProfile profile);
    public byte[] RenderPcl(string data, PrinterProfile profile, string assetsDirectory);
    public PrintSubmissionResult Print(string data, PrinterProfile profile,
                                       string printerQueue, string assetsDirectory);
}
```

Provide an overload accepting typed `IReadOnlyList<PrintElement>` so a .NET consumer is not required to assemble a shell-formatted string. DLL calls must never execute a shell.

## 11. Tests and simulator

### Mandatory automated unit tests

- One and multiple `|`-separated elements; valid text, image, and MICR kinds.
- Comma-containing text (`$1,250.00`), percent-encoded literal pipe (`A%7CB`), percent literal (`%25`), UTF-8 names, empty and malformed inputs.
- Correct numeric twip-to-PCL conversion, including origin, negative/out-of-bounds coordinates, `w`/`h` validity, different page sizes, nonzero calibration offsets.
- Preserve text payload exactly, except documented decoding; do not split inside values.
- Image loading, aspect-ratio preservation, raster dimensions, 1-bit conversion, oversized/untrusted/missing files.
- Font-not-found failure, invalid font mapping, token validation, MICR profile validation, PCL font download block construction.
- PCL page setup, reset/font ordering, raster placement, page ejection, deterministic output for identical inputs.
- RAW spooler transport via a mock; nonzero errors, partial writes, ambiguous spooling status, no retries.
- Reject unsafe path traversal, excessively long jobs and unsupported printer profiles.

### GhostPCL integration (optional dependency)

- Support configuring the local GhostPCL executable path, but do not bundle GhostPCL without reviewing its AGPL/commercial terms.
- Generate `.pcl` test fixtures, invoke GhostPCL to produce monochrome PNG at 600 DPI, and inspect page dimensions and approximate element position.
- Store approved golden images for regressions, with a documented way to update them after intentional changes.
- Make integration tests **skip clearly** if GhostPCL is missing; unit tests must still pass.
- Never claim GhostPCL can certify MICR magnetic signal or validate all printer implementations.

## 12. Definition of done

The agent must deliver:

1. Solution builds successfully in Release configuration on Windows using .NET Framework 4.8 tooling.
2. Running the example command outputs a valid `.pcl` file containing text and logo in the requested positions.
3. The same job can be submitted through the DLL to the PCL renderer, yielding identical PCL bytes.
4. GhostPCL can render at least one sample `.pcl` page to a preview image with correctly placed text and logo.
5. MICR support is clearly separated, produces a tested soft-font download/selection command stream **when a compatible font asset is supplied**, and fails safely otherwise.
6. Physical printing only occurs with `--print`, an explicitly approved printer profile, and successful validation. Print-dialog scaling is never exposed in the normal workflow.
7. Unit tests cover the parsing contract, images, positioning, MICR failure paths, profile safety, and transport error handling.
8. README includes installation/build commands, CLI help, sample data, how to integrate the DLL, how to run GhostPCL, current limitations, and the steps required for real MICR qualification.
9. The implementation does **not** falsely claim support for PCL XL or all laser printers and does **not** claim MICR compliance without bank-approved physical testing.

### Build milestone order

**M1:** Solution + parser + geometry + tests.  
**M2:** PCL 5e page output + regular raster text/images + GhostPCL visual tests.  
**M3:** Licensed PCL MICR soft-font integration + symbolic token validation + tests.  
**M4:** RAW Windows spooler, profile restrictions, robust CLI/DLL API, documentation.  
**M5 (later):** Additional real-printer profile qualifications, PCL XL/PDF backend if needed.

## 13. Authoritative implementation references

- Microsoft, RAW PCL printing: https://learn.microsoft.com/en-us/windows-hardware/drivers/print/raw-data-type
- Microsoft, `WritePrinter`: https://learn.microsoft.com/en-us/windows/win32/printdocs/writeprinter
- Microsoft, `net48` target framework: https://learn.microsoft.com/en-us/dotnet/core/tutorials/libraries
- HP, Printer Job Language technical reference: https://h10032.www1.hp.com/ctg/Manual/bpl13208.pdf
- Artifex GhostPDL / GhostPCL: https://github.com/ArtifexSoftware/ghostpdl
- ANSI X9.100-20 (E-13B glyphs, magnetic signal, tolerances): https://webstore.ansi.org/standards/ascx9/ansix9100202021
- ANSI X9.100-160-1 (MICR placement and location): https://webstore.ansi.org/standards/ascx9/ansix91001602021

**Agent instruction:** Start by creating the solution, project files, parser and unit tests. List assumptions and unresolved hardware/font licensing dependencies explicitly. Do not skip milestones or fabricate successful hardware tests. Provide a concise build/test report and usage examples when complete.

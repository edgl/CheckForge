# CLI reference

## PDF AcroForm workflow

The executable keeps the original PCL command-line interface and also supports PDF check jobs. PDF mode is selected by `--config`, `--request-stdin`, or any PDF job parameter. Templates must contain ordinary AcroForm text fields; each `--field name=value` must exactly match a template field name.

## Generate a template or supply the layout with a batch

Use these commands from the repository root after publishing into `artifacts\windows-release`. They work in PowerShell and Command Prompt. Choose new destination folders each time.

```bat
.\artifacts\windows-release\MICRForge.exe --generate-template examples\layout-bottom.json --output-dir artifacts\bottom
.\artifacts\windows-release\MICRForge.exe --config examples\layout-bottom.batch.json --preview-dir artifacts\layout-file
.\artifacts\windows-release\MICRForge.exe --config examples\layout-bottom.inline.json --preview-dir artifacts\layout-inline
```

The first command creates a blank `template.pdf` and `template-report.json` together. Generation only accepts those two switches. The other commands each write three pairs of VOID PDFs. **Keep `--preview-dir` for review.** Removing it requests live processing.

Choose one source on the job or at the top of a shared batch.

| Source | How to supply it |
| --- | --- |
| Saved PDF | `TemplatePdfPath` or `TemplatePdfBase64`. To use the first command's output, replace the layout property in a copy of the batch in `examples` with `"TemplatePdfPath":"../artifacts/bottom/template.pdf"`. |
| [Layout file](../examples/layout-bottom.batch.json) | `TemplateLayoutPath` points at reusable layout JSON. |
| [Inline layout](../examples/layout-bottom.inline.json) | `TemplateLayout` contains the same JSON object. |

Config paths resolve relative to the config file. Stdin paths resolve from the working directory. Put logos under `assets` beside the layout file, beside the config for inline layouts, or in the working directory's `assets` folder for inline stdin. Both layout sources generate one blank form per shared batch. The managed filler requires exactly the named fields after combining `CommonFields` and `MergeFields`.

Positions default to twips (1,440 per inch), measured from the top left of the sheet to the top left of each box. See the [layout guide and diagram](TemplateGeneratorPlan.md), [interactive examples](TemplatePreview.html) and [Visual Studio code](../samples/CheckForgeDemo/ProgrammaticLayout.cs).

For live MICR, each newly generated blank must match the approved PDF hash and cut edges. A change in installed fonts or artwork can change the hash. Investigate any mismatch before requalification. Never enable a demo profile. Submission has no sizing or confirmation dialog. Use a qualified physical queue at 600 DPI with driver scaling and prompts disabled.

## Batch jobs and VOID copies

Start with [check-job.example.json](../examples/check-job.example.json). It sends three payments together. From the project root, use a new preview folder each time.

```text
.\artifacts\windows-release\MICRForge.exe --config examples\check-job.example.json --preview-dir artifacts\three-payments
```

| Where | What belongs here |
| --- | --- |
| Top level | Set the template, profile, check printer, default copy printer and print options once. |
| `CommonFields` | Supply shared form values such as the issue date. |
| `Payments[]` | Give each payment a unique `JobId` and its own `MergeFields` for payee, serial number, numeric amount, amount in words, memo and stub. Keep `MicrLine` beside `MergeFields` when using a MICR profile. |

Open `job-001`, `job-002` and `job-003` to compare $125, $80 and $45. A payment can replace a common field by name or override `CopyPrinter` and `CopyCount`. A false `PrintEnabled`, `PrintCheck` or `PrintCopies` at either level disables that output. To change the check printer, template or profile between payments, use the full array below.

### Independent jobs

The [five-job example](../examples/check-batch.example.json) contains a JSON array. Each entry is a complete payment with its own JobId. Open PowerShell or Command Prompt at the project root. This single command works in either shell. Choose a new output folder for each run.

```text
.\artifacts\windows-release\MICRForge.exe --config examples\check-batch.example.json --preview-dir artifacts\my-batch-preview
```

Preview creates one check preview and one VOID copy for every entry, including disabled jobs. Open `job-001` through `job-005` to compare the five payments. The table shows the requested physical outputs if you used a qualified production setup. The demo cannot print.

| Entry | Original | VOID copies | Copy destination |
| --- | --- | --- | --- |
| 001 | 1 | 2 | Separate printer |
| 002 | 1 | 1 | Same printer |
| 003 | 1 | 0 | No copies |
| 004 | 0 | 3 | Separate printer |
| 005 | 0 | 0 | Payment disabled |

| Job setting | Default | Single-job CLI | How to use it |
| --- | --- | --- | --- |
| `PrintEnabled` | true | `--no-print` | False skips this payment without registering a print attempt. |
| `PrintCheck` | true | `--no-check` | False suppresses the original. |
| `PrintCopies` | true | `--no-copies` | False suppresses copies regardless of the count. |
| `CopyCount` | 1 | `--copy-count 2` | 0–99 VOID copies. Zero disables copies. This never repeats the original. |
| `CopyPrinter` | No default | `--copy-printer` | Specify the same queue as `CheckPrinter` or a separate approved queue. Omit when copies are disabled. |

Check that the queue has the correct stock. Routing a copy to the same queue can consume another sheet of check stock. A MICR profile must name the chosen copy queue or explicitly allow the check queue for VOID copies with `AllowCopiesOnCheckPrinter`. The latter uses the check queue's calibration.

To submit an approved batch use `--config` without `--preview-dir`, or pass either JSON batch format through `--request-stdin`. Never mix JSON mode with individual job switches. In C# use `PreviewConfigFileBatch` for preview, `ProcessConfigFileBatch` for printing from a file, `ProcessRequestBatch` for a stream or `PrintBatch` for request objects. Inspect the per-job `Check` status and `Copies` list in input order.

Limits are 500 entries, 36 MB of request JSON and 256 MB of prepared documents. Validation and rendering of all enabled jobs happen before submission. An empty array, duplicate job IDs within the same batch, invalid settings or a template error stop the batch. The default audit store also checks existing IDs before submission. An acknowledged reprint must still have a distinct ID from every other entry in the same batch.

After a failed or ambiguous original the current job still attempts its requested VOID copies. A failed or ambiguous copy stops subsequent copies. Either problem stops later enabled payments. `Skipped` means disabled and `NotAttempted` indicates the batch stopped. Earlier submissions cannot be rolled back. Reconcile all results before resubmitting anything. For a missing copy alone, use the original job ID, an authorized reprint acknowledgment and `PrintCheck` set to false.

### Input modes

Use a JSON config file (relative `TemplatePdfPath` values are resolved from the config file's directory):

```powershell
MICRForge.exe --config examples\check-single.example.json --preview-dir artifacts\preview
```

For stock with preprinted MICR, supply parameters directly using your own template.

```powershell
MICRForge.exe --template preprinted-stock.pdf --check-printer "\\server\check" --copy-printer "\\server\copy" --job-id "unique-job-42" --field "PayeeName=Example Payee" --field 'AmountNumeric=$125.00'
```

`--template-stdin` reads raw PDF bytes from standard input and is used with the other parameter-mode options. `--request-stdin` instead reads one complete UTF-8 JSON request from standard input; set `TemplatePdfBase64` in that JSON to include the PDF as part of the stream, or specify `TemplatePdfPath` for a file-backed template (relative paths use the process working directory; config-file relative paths use the config directory).

| Option | Meaning |
| --- | --- |
| --preview-dir directory | With --config only. Write check-preview.pdf and void-copy.pdf without submitting. Existing files are never overwritten. |
| --pdf-profile id | Select an installed MICR profile in parameter mode. |
| --micr-line value | Supply a symbolic line with --pdf-profile. Prefer JSON via stdin to keep sensitive data out of command history. |
| `--config file.json` | Read printers, template path, job ID, reprint flag, and merge fields from JSON. |
| `--request-stdin` | Read one JSON object or an array of jobs from standard input. |
| `--template file.pdf` | Use a PDF template file in parameter mode. |
| `--template-stdin` | Read raw template PDF bytes from standard input in parameter mode. |
| `--check-printer queue` | Printer queue for the check. |
| `--copy-printer queue` | Printer queue for the copy. |
| `--job-id id` | Caller-supplied unique ID required for every job. |
| `--field name=value` | Merge-field assignment; repeat for each AcroForm text field. |
| `--reprint-ack` | Explicitly acknowledge reprinting a previously used job ID (parameter mode). |

Use the [profile guide](BusinessCheckTemplate.md) for MICR jobs. Keep `ProfileId` with the template and `MicrLine` with each payment, outside `MergeFields`. The default Windows path supports flat, fixed-size single-line fields and renders merged values in black Arial. The PDF template limit is 20 MB, the flattened output limit is 40 MB, and request JSON is limited to 36 MB. A job may contain up to 1,000 fields. Each field value is limited to 16,384 characters and combined values to 5 MB.

The service prepares a separate VOID copy without MICR. It submits enabled outputs individually, requests simplex at 600 DPI and never automatically retries. `SpoolSubmitted` means the print service accepted the job, not that physical output was confirmed. A timeout or print failure may be ambiguous; the CLI does not retry automatically. Check the queue before deciding whether to reuse a job ID with `--reprint-ack`. The persistent audit file is stored under `%LOCALAPPDATA%\MICRForge\print-audit` for the current identity.

JSON properties use the request model names, for example:

```json
{
  "TemplatePdfPath": "preprinted-stock.pdf",
  "CheckPrinter": "\\\\server\\check",
  "CopyPrinter": "\\\\server\\copy",
  "JobId": "unique-job-42",
  "ReprintAcknowledged": false,
  "MergeFields": {
	"PayeeName": "Example Payee",
	"AmountNumeric": "$125.00"
  }
}
```

For `--request-stdin`, add `"TemplatePdfBase64": "..."` instead of `TemplatePdfPath` when the PDF is included in the JSON stream. Config files are local inputs and should be protected like check data.

## Legacy PCL workflow

## Required inputs

Provide exactly one data source and one action. A printer profile is required for every action other than `--help` and `--list-printers`.

```text
--data "..."             Compact input string
--data-file job.txt       Strict UTF-8 compact input file (recommended)
--profile profile.json    Layout/printer profile
--assets-dir path         Root directory for image assets
--out file.pcl            Render PCL to disk; does not print
--printer "Queue Name"    Queue to use with --print
--job-id id               Caller-supplied unique ID required with --print
--reprint-ack             Explicitly acknowledge a previously used ID
--print                   Explicitly submit to a compatible RAW queue
--validate                Validate and render in memory; do not print or save
--list-printers           List installed queues (informational only)
--help                    Show usage
```

`--printer` without `--print` never submits a job. `--print` requires `--printer`, `--job-id`, a production-approved PCL5E profile, and an exact case-insensitive queue-name match. Job IDs are recorded in a hashed audit file under `%LOCALAPPDATA%\MICRForge\print-audit`; a previously used ID is blocked unless `--reprint-ack` is explicitly supplied. Back up and protect this audit state.

## Compact syntax

Fields are comma-separated until the payload field. `|` separates elements. Labels are case-insensitive; values preserve whitespace. Text/MICR values continue to the end of the element, so text may contain commas.

```text
x:2160,y:5040,text:John Smith
x:8640,y:5040,size:11,text:$1,250.00
x:720,y:720,image:logo.png,w:2160,h:864
x:1728,y:14256,micr:{T}021000021{T}{O}123456789{O}000123
```

Elements support text (`x,y,text`), image (`x,y,image,w,h`, with `w,h` also accepted after the image name), and symbolic MICR (`x,y,micr`). Text defaults to Arial, 10 pt. The font allowlist is Arial, Times New Roman, and Courier New. Image assets must be simple filenames beneath the assets root; PNG and JPEG are supported, each limited to 10 MB. Image fit preserves aspect ratio on white.

The parser decodes percent escapes exactly once as UTF-8 after splitting on raw `|`. For example, `%7C` encodes a literal pipe, `%25` a percent sign, and `%2C` a comma in an image filename. `+` remains a plus. Raw CR/LF, empty elements, malformed escapes, duplicate/unknown fields, and multiline text are rejected. Hard limits include 1,000 elements, 16,384 text characters per element, and 5 MB input.

Coordinates, image dimensions, profile page dimensions, and calibration offsets are integer twips (1/1440 inch) from the physical page's top-left. The default US Letter profile is 12,240 × 15,840 twips. The renderer applies calibration offsets without changing parsed values, uses 100% scale, and rejects content outside the configured page. PCL logical-page margins are device-dependent and must be qualified for each printer.

Current PCL page setup supports US Letter in simplex only. Other page sizes, duplex, and tray selection are rejected instead of silently ignored. Profile geometry remains reusable for validation and future renderer backends.

## Profile

See `profiles/dev-letter.json`. It is explicitly not approved for production. Profile fields include language, page dimensions, raster DPI (600/1200), queue, tray/simplex settings, offsets, asset root, optional MICR font/profile, and `approvedForProduction`.

Profile-relative asset and font paths are resolved relative to the profile file. `--assets-dir` overrides the profile asset root. Production printing remains the caller's responsibility to qualify; queue enumeration does not detect PCL capability.

## Exit/status behavior

The CLI returns nonzero for invalid options/data, invalid profile/assets, rendering, and spooler errors. Output messages never include raw check contents. Spooler status is reported separately from physical output; an ambiguous status is not retried. Check the queue before deciding whether a reprint is safe.

# CheckForge for Windows

**Start with a preview.** You can create two sample PDFs without a printer, Microsoft Word or a live bank account. The executable is named **MICRForge.exe**. Double-clicking it will not start a setup wizard.

| I want to… | Start here |
| --- | --- |
| Try the program or call it from a script | [Run the EXE](#run-the-exe) |
| Submit several jobs or choose how many copies to print | [Batch jobs and VOID copies](#batch-jobs-and-void-copies) |
| Use the library from C# | [Use Visual Studio](#use-visual-studio) |
| Submit an approved job to the printer | [Print a live job](#print-a-live-job) |
| Resolve a problem or a possible duplicate | [Check the result](#check-the-result) |

## Run the EXE

Choose [PowerShell](#powershell) or [Windows Command Prompt](#windows-command-prompt-cmdexe) for the same sample job.

### PowerShell

1. Use a Windows PC with **.NET Framework 4.8.1**. In File Explorer, find the CheckForge project folder containing `CheckForge.slnx`. Verify that `artifacts\windows-release\MICRForge.exe` exists. If it is missing, see [Build the EXE](#build-the-exe).
2. Open that project folder containing `artifacts`, `examples`, `docs` and `src`. Click the address bar, type `powershell` and press **Enter**. This opens PowerShell in the correct folder.
3. Paste the following block and press **Enter**. Each run gets a fresh output folder. Keep **`--preview-dir`** in the command. Removing it requests real printing.

```powershell
$preview = Join-Path $PWD ("preview-" + [Guid]::NewGuid().ToString("N"))
& ".\artifacts\windows-release\MICRForge.exe" --config ".\examples\check-single.example.json" --preview-dir $preview
$code = $LASTEXITCODE
if ($code -eq 0) {
    Write-Output "Open this folder in File Explorer: $preview"
} else {
    Write-Output "CheckForge stopped with exit code $code"
}
```

4. Open the folder shown in PowerShell and review both files.

| File | What to expect |
| --- | --- |
| `check-preview.pdf` | **VOID - PREVIEW**, sample check 0001042 for $1,275.40 and a line of magnetic ink character recognition (MICR) symbols near the bottom of the check, above the tear line. |
| `void-copy.pdf` | **VOID - COPY**, matching payment details and a blank MICR area. |

**Try one change.** Copy [check-single.example.json](../examples/check-single.example.json) to `my-test.json` in the same folder. In Notepad, change both `PayeeName` and `StubPayee` to `Example Supply`. Keep the quotation marks and commas. Save, replace `check-single.example.json` with `my-test.json` in the command above and run the whole block again. Check the name on both the check and its stub.

The JSON file describes one payment. The [PDF template](../examples/business-check-template.pdf) supplies the layout. The [printer profile](../examples/pdf-profiles/demo-letter.json) supplies the font, alignment, stock and queue settings. Preview mode checks the queue names against the profile without contacting either printer. Leave the sample queues and account details unchanged.

### Windows Command Prompt (cmd.exe)

In File Explorer, open the folder containing `CheckForge.slnx`. Type `cmd` in the address bar and press **Enter**. If you use Windows Terminal, select **Command Prompt** and start in the same folder.

**Preview from the config file.** Run these three lines together. Open the folder shown at the end to review the two VOID PDFs. Keep `--preview-dir` in the command.

```bat
set "preview=%CD%\artifacts\preview-%RANDOM%-%RANDOM%"
".\artifacts\windows-release\MICRForge.exe" --config ".\examples\check-single.example.json" --preview-dir "%preview%"
if not errorlevel 1 echo "%preview%"
```

**Individual parameters request printing.** This example uses the same synthetic job. The demo profile cannot print. With approved settings the command submits immediately. Keep the caret (`^`) as the last character of each continued line. If you see `More?`, enter the next line.

```bat
".\artifacts\windows-release\MICRForge.exe" ^
  --template ".\examples\business-check-template.pdf" ^
  --check-printer "\\server\check-printer" ^
  --copy-printer "\\server\copy-printer" ^
  --job-id "replace-with-a-unique-job-id" ^
  --pdf-profile "demo-letter" ^
  --micr-line "O0001042O T000000000T O0000000000O" ^
  --field "IssueDate=12/13/2026" ^
  --field "CheckNumber=0001042" ^
  --field "PayeeName=Northwind Demo Supplier LLC" ^
  --field "AmountNumeric=$1,275.40" ^
  --field "AmountInWords=One thousand two hundred seventy-five and 40/100 dollars" ^
  --field "Memo=Invoice INV-DEMO-8041" ^
  --field "StubPayee=Northwind Demo Supplier LLC" ^
  --field "StubInvoiceNumber=INV-DEMO-8041" ^
  --field "StubAmount=$1,275.40"
```

Use double quotes for Command Prompt. Use a protected JSON file or standard input for real bank data.

### Build the EXE

Skip this step if you have the current release. With the [development prerequisites](../README.md#build-and-preview) installed, open PowerShell in the project folder and run this command to build the [command-line project](../src/MICRForge.Cli/MICRForge.Cli.csproj).

```powershell
dotnet publish .\src\MICRForge.Cli -c Release -o .\artifacts\windows-release
```

After it succeeds, return to [Run the EXE](#run-the-exe).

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

## Use Visual Studio

For a working example, open [CheckForgeDemo.sln](../samples/CheckForgeDemo/CheckForgeDemo.sln) in Visual Studio. The sample builds from source. Install the [development prerequisites](../README.md#build-and-preview) and the **.NET desktop development** workload. Select **Build → Build Solution**, then press **Ctrl+F5**. With no arguments the sample creates a single preview pair. Copy the folder path shown in the console into File Explorer. Each run writes both PDFs to a new folder under `artifacts\demo-preview`. See [Program.cs](../samples/CheckForgeDemo/Program.cs) for the complete example.

### Add previews to an existing C# desktop project

1. In **Project → Properties → Application**, check that the target is **.NET Framework 4.8.1**. Applications targeting a different runtime can call the EXE and inspect its exit code.
2. In Solution Explorer, right-click **References → Add Reference → Browse**. Choose `artifacts\windows-release\MICRForge.Pdf.dll` from the CheckForge folder and select **OK**. Set **Copy Local** to **True** in the reference properties.
3. Build the application. Confirm that all DLLs from `artifacts\windows-release` are beside your application's EXE. If your application already uses different versions of those libraries, resolve the version conflicts before testing. Keep your own application configuration.
4. Add the following class to your project. It creates a pair of VOID files and returns the folder path. Use the actual CheckForge project folder in place of `C:\CheckForge`.

```csharp
using System;
using System.IO;
using MICRForge.Pdf;

public static class CheckPreview
{
    public static string Create(string projectFolder)
    {
        string examples = Path.Combine(projectFolder, "examples");
        var service = new CheckPrintJobService(Path.Combine(examples, "pdf-profiles"));
        CheckDocuments pair = service.PreviewConfigFile(
            Path.Combine(examples, "check-single.example.json"));

        string output = Path.Combine(projectFolder, "preview-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(output);
        File.WriteAllBytes(Path.Combine(output, "check-preview.pdf"), pair.Check);
        File.WriteAllBytes(Path.Combine(output, "void-copy.pdf"), pair.Copy);
        return output;
    }
}
```

5. In a button handler or your console application's `Main` method, call `string folder = CheckPreview.Create(@"C:\CheckForge");`. Open the returned folder and check both PDFs. The caller needs write access to that location.

For more options, see the [service source](../src/MICRForge.Pdf/CheckPrintJobService.cs), [library examples](LibraryIntegration.md) and [command-line reference](CLI.md).

### Submit several payments from C# without a job file

1. Open [ProgrammaticBatch.cs](../samples/CheckForgeDemo/ProgrammaticBatch.cs). It builds a `CheckPayment[]` in memory. Use a row from your database for each payment and supply your persistent payment ID as `JobId`.
2. Under **Project → Properties → Debug**, enter `--batch` in the command line arguments and press **Ctrl+F5**. Clear the argument to restore single preview mode. You can also run the Debug build from the repository root in either shell.

```text
.\samples\CheckForgeDemo\bin\Debug\net481\CheckForgeDemo.exe --batch
```

3. Open the folder printed in the console under `artifacts\demo-batch`. [CapturePrinter](../samples/CheckForgeDemo/CapturePrinter.cs) saves six PDFs locally. Files 01, 04 and 06 are synthetic originals. Files 02, 03 and 05 are VOID copies. Here `SpoolSubmitted` means saved to disk. No Windows queue is contacted.

```cs
var results = service.PrintBatch(new CheckPrintBatchRequest
{
    TemplatePdfPath = templatePath,
    CheckPrinter = "DemoChecks",
    CopyPrinter = "DemoCopies",
    CommonFields = { ["IssueDate"] = "12/17/2026" },
    Payments = payments
});
```

The sample assumes preprinted MICR stock and reads only a template. For printer-applied MICR, use an approved `ProfileId` on the batch and a separate `MicrLine` on each payment as in the [three-payment example](../examples/check-job.example.json). The installed profile is separate from the job data. The default `CheckPrintJobService()` sends live jobs to Windows. Use persistent audit history and review each result before retrying.

## Print a live job

**Stop here until your bank and print administrator have verified the physical output.** The demonstration uses invalid account data. Never convert the demo to production by changing its approval flag. A PDF preview cannot verify magnetic signal strength, paper feed or alignment on cut stock.

Before the first payment, have the administrator complete the [printer qualification procedure](PrinterQualification.md) and [check layout review](BusinessCheckTemplate.md). Use the actual bank layout, matching stock, approved font, toner and printer settings. All enabled Windows queues must be available to the account running the program, use the correct default paper size and support 600 DPI. The program requests single-sided printing.

### Prepare one payment

- Use a protected production job folder and an approved template with an empty MICR area. Keep bank data out of command-line arguments, screenshots and logs. A preview using real payment data still contains sensitive information.
- Set `TemplatePdfPath` relative to the job file or use an absolute path. Match every `MergeFields` name exactly. Check the payee, date, check number, numeric and written amounts, and stub details against your payment record. These values are separate inputs.
- For a job that prints MICR, set `ProfileId` to the approved profile filename without `.json`. Set `MicrLine` at the top level, outside `MergeFields`. Follow the approved mask exactly, including spaces and leading zeroes. Match the printer names to the profile. Never place a MICR line in the template artwork or ordinary fields, which appear on both documents.
- Use one stable `JobId` per payment, such as the unique ID from your accounting system. Leave `ReprintAcknowledged` false. Save the job as UTF-8 JSON.

| How you run the job | Where CheckForge looks for `ProfileId.json` |
| --- | --- |
| EXE with `--preview-dir` | In `pdf-profiles` beside the job JSON |
| EXE for printing | In `pdf-profiles` beside `MICRForge.exe` |
| C# with `new CheckPrintJobService()` | In `pdf-profiles` beside your application's EXE |
| C# with `new CheckPrintJobService(profileDirectory)` | In the folder supplied by your application |

Protect production profiles and fonts from modification by payment submitters. If a font path is relative, it starts in the profile folder.

### Submit once, using either the EXE or C#

**The examples below send real print jobs. Choose only one.** Replace the paths with your installation and approved payment file. There is no confirmation dialog from CheckForge.

```powershell
& "C:\CheckForge\artifacts\windows-release\MICRForge.exe" --config "C:\Payments\approved-job.json"
$code = $LASTEXITCODE
Write-Output "Exit code: $code"
```

For Windows Command Prompt, run the following from the CheckForge project folder. The second line captures the exit code.

```bat
".\artifacts\windows-release\MICRForge.exe" --config "C:\Payments\approved-job.json"
set "code=%ERRORLEVEL%"
```

In a C# application, use the same `using` directives shown above. Call the following from the code that handles an authorized payment. Preserve both results in your application. If the call throws, stop and investigate before submitting again.

```csharp
var service = new CheckPrintJobService();
CheckPrintJobResult result = service.ProcessConfigFile(@"C:\Payments\approved-job.json");
string checkStatus = result.Check.Status;
string copyStatus = result.Copy.Status;
bool bothSubmitted = result.Succeeded;
```

## Check the result

| EXE exit code | Meaning and next step |
| --- | --- |
| `0` | Preview files were written or all enabled outputs succeeded. Skipped jobs do not print. For live jobs, confirm the actual output. |
| `2` | Invalid options. Check the spelling, quotes and paths in your command. |
| `4` | Processing stopped. Read the error. If printing was requested, verify both queues and the audit record before another attempt. |
| `5` | At least one submission failed or its outcome is uncertain. Read the separate check and copy statuses. |

**Check the two statuses independently.** `SpoolSubmitted` means Windows accepted the submission. `Failed` means that destination reported failure. `Ambiguous` means the job may already have reached the printer. **If only the copy failed, rerunning the job can print a second check.**

For a missing or uncertain check, stop automatic retries. Reconcile the printer trays, both Windows queues, payment records and audit history. The default audit folder is `%LOCALAPPDATA%\MICRForge\print-audit` for the Windows user running the application. Different computers or accounts can have separate histories. Never bypass a duplicate warning by assigning a new ID. Only after an authorized reprint decision, reuse the original ID and set `ReprintAcknowledged` to `true` for that one submission. This resubmits all enabled outputs. Disable the original for copy-only recovery.

### Common problems

| Symptom | What to check |
| --- | --- |
| The terminal cannot find the EXE | Open the terminal in the folder containing `CheckForge.slnx` and check the release path. |
| Preview file already exists | Run the whole preview block again to create a new folder. |
| Profile missing or unapproved | Check the profile locations above. Use the demo only with preview mode. |
| Template or font mismatch | Restore the exact qualified files. Have the administrator review any change before replacing the profile. |
| Field is too long | Correct the source value or have the template revised and qualified. Keep the full approved payment amount. |
| Missing DLL or assembly version error | Check the framework target and use a matching set of DLLs from the same build. |
| Paper size, resolution or queue error | Verify the printer name under the running Windows account, the driver, paper size and 600 DPI settings. Do not use fit-to-page scaling. |

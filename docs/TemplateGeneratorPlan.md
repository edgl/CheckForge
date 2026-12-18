# Phase 2 · PDF template generator

**Implementation and acceptance guide** · [Compare sample layouts and outputs](TemplatePreview.html) · [Existing three-payment batch](../examples/check-job.example.json)

Move the check below the voucher by changing the layout. Save a blank PDF for reuse, or provide the layout with the payments to generate the blank in memory once per batch. The first release targets one full-width check on a portrait US Letter sheet. It includes top, middle and bottom examples. The visual comparison uses synthetic data and illustrates the intended output.

## 1. How it works

```mermaid
flowchart TD
    A["TemplateLayoutPath or TemplateLayout<br/>Standalone generator or one call<br/>Coordinates, labels, fields and image boxes"] --> B["Validate geometry, fonts and assets<br/>Reserve the MICR area"]
    L["Local PNG or JPEG logos"] --> B
    B --> C["Embed artwork in a reusable PDF form<br/>Report fields and image positions"]
    P["TemplatePdfPath or TemplatePdfBase64<br/>Previously generated form"] --> D
    C --> D["Review the exact PDF<br/>Match its hash and cut edges to the profile"]
    D --> E["Fill and flatten one body per payment"]
    F["Batch data<br/>CommonFields + each payment's MergeFields"] --> E
    E --> G["Check preview<br/>VOID on the check face"]
    E --> H["VOID copy<br/>Blank MICR band"]
    I["Existing dedicated renderer<br/>Profile + payment MicrLine"] --> G
    G --> J["Review every preview pair"]
    H --> J
    J --> K["Separate live request only after qualification"]
```

**Example.** A bottom check starts 10,800 twips (7.5 inches) down the page. The payee box starts another 1,800 twips down, so its absolute position is `[720, 12600]`. The generated PDF contains an empty field named `PayeeName`. The first payment fills it with Northwind Demo. The next two payments reuse the box for Summit Demo and Cedar Demo. No payment values are saved in the template.

## 2. Layout contract

This excerpt shows part of the [bottom layout](../examples/layout-bottom.json). See the matching [batch](../examples/layout-bottom.batch.json) and [inline request](../examples/layout-bottom.inline.json).

```json
{
  "Units": "twips",
  "Check": { "Top": 10800, "Height": 5040 },
  "Defaults": { "Font": "Arial", "FontSize": 10 },
  "Images": {
    "CompanyLogo": {
      "File": "assets/logo.png",
      "XY": [720, 11160],
      "Width": 2160,
      "Height": 900,
      "Fit": "Contain"
    }
  },
  "Labels": {
    "PAY TO THE ORDER OF": [720, 12240],
    "AMOUNT": [9000, 12240]
  },
  "Fields": {
    "StubPayee": [720, 1800],
    "PayeeName": [720, 12600],
    "AmountNumeric": {
      "XY": [9000, 12600],
      "Width": 2520,
      "Height": 461,
      "FontSize": 13,
      "Bold": true,
      "Align": "Right"
    }
  }
}
```

- **Positions.** Measure from the physical sheet's top left to the box's top left. X grows right, Y grows down. Changing alignment moves text inside the box. No sections or section-relative arithmetic are required. `Check` only defines the physical cut edges for protection and stamping. Omission means a 3.5-inch top check.
- **Units.** Default to `twips`. Also accept `inches`, `mm` and `points`. Convert each dimension once using decimal arithmetic and round to the nearest integer twip, ties away from zero. One inch equals 1,440 twips, 25.4 mm or 72 points. Font sizes always use points. Convert boxes to PDF coordinates using left = X / 20 and bottom = (15,840 − Y − height) / 20. Printer DPI never changes the definition.
- **Names.** Each case-sensitive `Fields` key is the actual PDF form field name. `Labels` keys are literal text. Both accept `[X,Y]` or an object with `XY`. Reject duplicate keys before deserialization, unknown options, empty names, invalid form names and any attempt to use `MicrLine` as a field. Use distinct keys for repeated values, such as `PayeeName` and `StubPayee`, just as the current batch does.
- **Styles.** Apply element overrides over `Defaults` over Arial 10 pt, black, regular, left aligned. Support Arial, Times New Roman and Courier New with `Bold`, `Italic`, `FontSize`, `Align` (Left, Center, Right) and `Color` (#RRGGBB). Reject unavailable fonts or glyphs and unsupported embedding. Measure and draw with the same face and embed permitted subsets in completed PDFs.
- **Sizing.** `Width` and `Height` are optional per element. Size labels to their measured text. For fields, derive height from one line of the selected face plus 2 pt padding above and below. Derive width up to the next box on an overlapping row or the page's right edge, leaving a 4 pt gap. Use 2 pt horizontal padding on each side. Resolve positions in spatial order, independent of JSON key order. Report resolved rectangles. Reject nonpositive dimensions, overlap, out-of-bounds boxes, cut crossings and reserved-band intrusions. Reject overflow during merge with the field name and job index. Do not shrink, clip or wrap.
- **Payment values.** Keep the existing batch precedence. A payment's `MergeFields` override `CommonFields`. Generated forms require a value for every declared field. An explicit empty string allows a blank. Reject extra names. Legacy PDFs retain their current behavior.

### Static images and company logos

Use the optional `Images` object for one or more named placements. A name such as `CompanyLogo` identifies artwork in the layout report. It never becomes a merge field. Two entries can reuse the same image on the check and voucher.

- **Compact form.** `"CompanyLogo": {"File":"assets/logo.png","XY":[720,11160],"Width":2160}` uses the default unit of twips. Require at least one positive dimension. With only width or height, derive the other dimension from the oriented image's pixel aspect ratio. Ignore image DPI metadata. The [600 × 240 sample](../examples/assets/logo.png) at 2,160 twips wide is 864 twips tall.
- **Fixed box.** With both dimensions, center the full image inside the box and preserve its aspect ratio. `Contain` is the default and only supported fit. Apply collision, cut and MICR checks to the entire box, including unused space. Reserve it when computing automatic field widths. Preserve PNG transparency and normalize JPEG orientation before sizing.
- **Local files.** Resolve `assets/<filename>` within the layout's adjacent `assets` directory. The C# caller supplies the equivalent trusted asset directory. Allow static PNG and JPEG only. Check extensions and decoded formats, reject missing, corrupt or animated files, remote paths, traversal and reparse points. Allow up to 10 MiB per file and 30 million decoded pixels across the layout. Fail generation with the image name if any check fails. Never silently omit an image.
- **Embed once.** Embed image data in the static page content at generation time. Reuse identical image resources. Record each asset hash, box and actual drawn bounds in the report. The completed PDF must work without the source files. Checks, previews and VOID copies inherit the same artwork. Changing a logo requires regenerating the PDF and reviewing its new hash before approving the revised profile.

## 3. Run the generator

Use the managed Windows build. From the project root, run these commands in PowerShell or Command Prompt. Choose new output directories for each run.

```bat
.\artifacts\windows-release\MICRForge.exe --generate-template examples\layout-bottom.json --output-dir artifacts\bottom
.\artifacts\windows-release\MICRForge.exe --config examples\layout-bottom.batch.json --preview-dir artifacts\from-file
.\artifacts\windows-release\MICRForge.exe --config examples\layout-bottom.inline.json --preview-dir artifacts\from-inline
```

- **Saved PDF.** Generation creates only `template.pdf` and `template-report.json`. To preview the saved form, copy the batch config next to the original in `examples`. Replace its `TemplateLayoutPath` property with `"TemplatePdfPath":"../artifacts/bottom/template.pdf"` and use the new config with `--preview-dir`. The report lists the SHA-256 and resolved geometry. It is unnecessary for printing.
- **One call.** Choose exactly one source per job or shared batch. File references resolve beside the config. An inline layout reads images beside the config under `assets`. Layout files use their own adjacent `assets`. For C# and stdin see [Library integration](LibraryIntegration.md). A generated blank is shared across payments. Every enabled job must pass preflight before submission.
- **Approval.** The live MICR path requires the exact SHA-256 of the blank PDF, the qualified cuts, font and queues, and production approval. The same check applies after regenerating from a layout on each batch. An OS, typeface, generator or image change may alter the PDF. Investigate differences and qualify again before deploying. Keep approval profiles separate from requests. No command grants approval. All supplied profiles are unapproved.
- **Physical placement.** Set `CheckTopTwips` (defaults to zero), `CheckBottomTwips` and the absolute MICR baseline for the actual stock. The dedicated renderer owns MICR. VOID stamps stay on the check face above the protected strip. For preprinted stock omit both `ProfileId` and `MicrLine`. The generated PDF still supplies both cut edges. Existing legacy PDF and PCL workflows remain available. Generated forms require the managed PDF filler.
- **Submission.** The Windows transport uses a non-interactive print controller and 600 DPI device pixels. It rejects a reported stock or resolution mismatch. It provides no scaling, centering or preview dialog. Validate the installed driver separately with prompts, scaling and multi-page imposition disabled.

## 4. Visual acceptance test

Start with [the interactive comparison](TemplatePreview.html). Select a sample payment and switch between the named boxes, the merged check preview and its VOID copy. Compare the check position, the same payee in each applicable location, and the clear band. The diagram uses a guide in place of MICR ink. After restoring the solution, run `./scripts/review-templates.ps1` from PowerShell. Open the reported index to compare actual Windows renders, generated PDFs and reports. This test requires Windows and the same fonts as the preview profiles.

Toggle the sample logo or choose a local PNG or JPEG. The three layouts use the same 2,160 × 900 twip box, 720 twips from the left and 360 twips below the top cut. Its absolute Y positions are 360, 5,760 and 11,160 twips. The preview reads the selected image locally. For generation, place the file under `assets` beside the layout JSON.

| Case | Top cut (twips) | Expected composition | Payee XY (twips) |
| --- | ---: | --- | --- |
| A · Top | 0 | Check above one voucher | [720, 1800] |
| B · Middle | 5,400 | Voucher, check, file stub | [720, 7200] |
| C · Bottom | 10,800 | Voucher above check | [720, 12600] |

Run each layout with the [three-payment sample](../examples/check-job.example.json). Use a separate derived test request for each layout with its own template and matching demo profile. The middle layout adds `RecordPayee`, `RecordInvoiceNumber` and `RecordAmount` from the stub values. Keep the input sample unchanged.

| Payment | Expected original | Requested VOID copies in capture mode |
| --- | --- | --- |
| 0001042 · Northwind Demo | $125.00 | Two on the separate copy queue |
| 0001043 · Summit Demo | $80.00 | One on the check queue |
| 0001044 · Cedar Demo | $45.00 | None |

- **Generate and inspect.** Produce three blank templates and reports. Assert exact field names, rectangles, fonts and alignment. Show the three layouts side by side with a readable enlargement of each sheet.
- **Inspect logos.** Use the sample logo in all three templates. Remove the source asset from the temporary test directory after generation. At 600 DPI the 900 × 375 dot boxes should start at X = 300 and Y = 150, 2,400 and 4,650 dots. Check the 900 × 360 dot sample image is centered within one dot, with matching artwork on the original and copy before queue calibration. Compare only the image region and account for transparent padding.
- **Preview.** Save one pair for every payment regardless of copy count. Expect 3 sources × 3 layouts × 3 payments × 2 documents = **54 preview PDFs**. Under `artifacts/template-review-<id>/<layout>/<source>/job-NNN/` retain each PDF pair and 600 DPI renders, plus a local comparison index. Check every name, number, amount, memo and stub against the input.
- **Capture.** Use an isolated test profile, audit folder and in-memory transport. Expect six captured submissions per layout and source in order, including only the requested copies. Check the actual queue, count and returned status for every submission. Require zero real spooler calls.
- **Measure.** Rasterize with the Windows path. A Letter sheet is 5,100 × 6,600 dots at 600 DPI. Expected top cuts are 0, 2,250 and 4,500 dots. Check payee box origins at X = 300 and Y = 750, 3,000 and 5,250 dots, within one dot. Measure the box separately from the first glyph. Apply the existing MICR gauge assertions relative to each detached check's bottom and right cuts. Verify no MICR font or line in any copy, no ink in its reserved band and no VOID stamp on the voucher.
- **Record approval.** Compare against independently reviewed reference images. Inspect differences before replacing a reference. Keep sensitive values out of logs. Test physical stock, registration, magnetic readability and bank acceptance separately under the [qualification procedure](BusinessCheckTemplate.md). Preview success alone cannot enable live printing.

## 5. Regression and failure tests

| Test | Expected result |
| --- | --- |
| Default units | The preview opens in twips. Omitting `Units` in JSON or C# gives the same layout as explicit `twips`. Font sizes remain in points. |
| Equivalent coordinates in four units | [720, 1440] twips, [0.5, 1] inches, [12.7, 25.4] mm and [36, 72] points produce identical boxes. |
| Shorthand and extended forms | Matching properties resolve identically. Reordering keys changes no placement. |
| Font and size overrides | Regular, bold, italic, combined styles, colors and alignments survive merging. Missing faces and missing characters fail clearly. |
| Image sizing and reuse | Test width only, height only, a fixed box, transparent PNG, portrait JPEG, two placements of one image and omitted `Images`. Verify no stretching, cropping or movement of payment fields. |
| Invalid or changed logos | Reject unsupported files, missing dimensions, oversize images, unsafe paths and a box touching the interior of the MICR band. Replacing artwork must invalidate the previous template hash. |
| Invalid geometry | Negative positions, overlap, impossible sizes, ink across a cut or inside the reserved band fail before output. |
| Bad data in the final job | Missing or extra fields, oversize values, duplicate job IDs and invalid controls stop the batch before its first submission. |
| Profile mismatch | Wrong template hash, cuts, font or approval status block live output. Copy offsets never change the original. |
| Preprinted stock | Each layout stamps the correct face without adding MICR. |
| Existing customers | Repeat the current top-check, standalone job, full-array, shared batch and PCL suites. |

**First release boundaries.** Use fixed labels, fields and local PNG/JPEG artwork on one sheet. Defer SVG, remote assets, per-payment image changes, automatic invoice tables, visual drag-and-drop editing, custom paper sizes and automatic pagination.

# Printer and MICR qualification

MICRForge's development profile is intentionally `approvedForProduction: false`. Generated streams and GhostPCL previews are for layout/software testing only.

## PCL device qualification

For each intended printer/driver/connection, independently confirm its PCL5e support and RAW spooler behavior. A queue name, driver description, or successful `WritePrinter` call does not prove the device understands the stream. Verify page size, tray and simplex behavior, printable margins, output scale, raster resolution, image quality, calibration offsets, and behavior after errors using approved test stock. Do not send RAW PCL to an unverified device.

Use a profile dedicated to the qualified hardware/stock configuration. Do not use the development profile for production. The application does not discover PCL capability or certify printer models.

## GhostPCL visual verification

GhostPCL is an optional external dependency and is not bundled. Review its current AGPL/commercial licensing terms before use. Generate a `.pcl` file with `--out`, then use a locally installed GhostPCL executable to render a 600-DPI preview. Compare page dimensions and positions against an independently approved golden image. Keep the executable path and golden-image update process in the consuming test environment; no GhostPCL binary or golden check image is included here.

GhostPCL tests should clearly skip when the executable is unavailable. A software preview can detect layout regressions only; it cannot measure magnetic MICR signal, toner composition, stock interaction, or certify printer behavior.

## Production MICR prerequisites

1. Obtain a licensed, verified PCL E-13B soft font from its licensee/vendor and confirm the exact printer language/device compatibility.
2. Implement and review an `IMicrFontProvider` that validates that vendor's actual font file and supplies its encoding/map. A `.ttf` or `.otf` is not a PCL soft-font download file.
3. Implement a bank-specific `IMicrRenderer` and approved MICR profile with exact character mapping, placement, spacing, tolerances, and allowed symbolic field definitions. Do not infer a universal check format.
4. Test downloaded-font ordering and job reset behavior on the approved device. Ensure profile and queue approval cannot be supplied by an untrusted caller.
5. Qualify magnetic toner, stock, print density, signal strength, positioning, and all bank/regulatory requirements using approved physical instruments and bank review.
6. Document reprint acknowledgment and audit procedures. An ambiguous spooler result must never cause an automatic retry.

No MICR font, bank-approved profile, physical qualification, or compliance assertion is supplied by this repository.

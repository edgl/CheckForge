# CLI reference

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
x:1500,y:3500,text:John Smith
x:6000,y:3500,size:11,text:$1,250.00
x:500,y:500,image:logo.png,w:1500,h:600
x:1200,y:9900,micr:{T}021000021{T}{O}123456789{O}000123
```

Elements support text (`x,y,text`), image (`x,y,image,w,h`, with `w,h` also accepted after the image name), and symbolic MICR (`x,y,micr`). Text defaults to Arial, 10 pt. The font allowlist is Arial, Times New Roman, and Courier New. Image assets must be simple filenames beneath the assets root; PNG and JPEG are supported, each limited to 10 MB. Image fit preserves aspect ratio on white.

The parser decodes percent escapes exactly once as UTF-8 after splitting on raw `|`. For example, `%7C` encodes a literal pipe, `%25` a percent sign, and `%2C` a comma in an image filename. `+` remains a plus. Raw CR/LF, empty elements, malformed escapes, duplicate/unknown fields, and multiline text are rejected. Hard limits include 1,000 elements, 16,384 text characters per element, and 5 MB input.

Coordinates are integer mils (1/1000 inch) from the physical page's top-left. The renderer applies printer calibration offsets without changing parsed values, uses 100% scale, and rejects content outside the configured page. PCL logical-page margins are device-dependent and must be qualified for each printer.

Current PCL page setup supports US Letter in simplex only. Other page sizes, duplex, and tray selection are rejected instead of silently ignored. Profile geometry remains reusable for validation and future renderer backends.

## Profile

See `profiles/dev-letter.json`. It is explicitly not approved for production. Profile fields include language, page dimensions, raster DPI (600/1200), queue, tray/simplex settings, offsets, asset root, optional MICR font/profile, and `approvedForProduction`.

Profile-relative asset and font paths are resolved relative to the profile file. `--assets-dir` overrides the profile asset root. Production printing remains the caller's responsibility to qualify; queue enumeration does not detect PCL capability.

## Exit/status behavior

The CLI returns nonzero for invalid options/data, invalid profile/assets, rendering, and spooler errors. Output messages never include raw check contents. Spooler status is reported separately from physical output; an ambiguous status is not retried. Check the queue before deciding whether a reprint is safe.

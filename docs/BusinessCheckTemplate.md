# PDF check layout and printer qualification

The [example template](../examples/business-check-template.pdf) contains nine ordinary text widgets. The top 3.5 inches of US Letter form the detachable check. The lower 0.625 inch of that face is reserved for MICR. The renderer adds the line only to the check after flattening the body. It creates the VOID copy independently from the blank-band body. Never put MICR in the template artwork, metadata or another merge field. The renderer cannot identify arbitrary bank data already present in a document.

## Generated layouts

The [layout generator](TemplateGeneratorPlan.md) supports one full-width check on US Letter stock. Use the layout report to compare the physical cut edges with the profile. Set `CheckTopTwips` (zero if omitted), `CheckBottomTwips` and `CheckRightTwips` in absolute sheet coordinates. The MICR baseline also uses absolute sheet coordinates. See the [bottom-check demo profile](../examples/pdf-profiles/layout-bottom.json). Supply the hash of the blank PDF, never the JSON, report or filled check. The live workflow verifies this hash again when it regenerates the blank for a batch.

Windows submission opens no preview or sizing dialog. The device must report matching paper dimensions and 600 DPI. Qualify a dedicated queue with driver prompts, auto-centering, scaling and multiple pages per sheet disabled. Check its defaults under the account that runs the EXE.

## Reading the demo profile

See the [profile](../examples/pdf-profiles/demo-letter.json) and [job](../examples/check-single.example.json). These synthetic values illustrate the supported U.S. fixed-field format. They have no payment value.

- Coordinates and sizes use twips (1,440 per inch). `CheckRightTwips` and `CheckBottomTwips` locate the detached check's edges from the sheet's top left. `BaselineYTwips` measures down from the sheet top. Each point is 20 twips.
- The renderer puts the right edge of character position 1 at 450 twips (5/16 inch) from the right cut. Positions increase leftward by 180 twips (1/8 inch). It measures each glyph's actual outline before placing it. The lowest and highest ink must remain between 270 and 630 twips above the bottom cut.
- The demo starts at position 53. Its auxiliary on-us field occupies 53–45, position 44 stays empty, and the routing field spans 43–33 with transit symbols around nine digits. The on-us example occupies 31–20. Positions 12–1 stay empty for the amount. Floating transit fields and EPC codes are unsupported. Other account and check-number layouts need a reviewed mask.
- `LayoutMask` uses # for one ASCII digit, T for transit, O for on-us, D for dash and a literal space for an unused cell. `MicrLine` supplies digits in place of # and repeats the other characters exactly. Leading zeroes matter. `SymbolMap` lists the font-specific letters for transit, on-us, amount and dash, in that order. The demo font is licensed separately in [its original folder](../examples/assets/micr-encoding/). Never assume a replacement font shares its mapping or point size.
- The profile must name the exact queues, stock, template SHA-256 and font SHA-256. `FontFile` resolves relative to the profile directory. `StockId` identifies the intended stock for operators. The software cannot sense what paper is loaded or verify account ownership, routing validity, magnetic quality or bank acceptance.

## Calibrate before enabling production

1. Obtain the issuing bank's check specification, including auxiliary and on-us formatting. Use its approved blank artwork, actual cut dimensions, E-13B font, magnetic toner, device and driver. Use fixed-size single-line AcroForm text fields. The managed filler uses the resolved field styles on generated forms and black Arial at the declared point sizes on legacy forms. Check all field values for completeness.
2. Create a separate profile for each printer, stock and bank layout. Keep `ApprovedForProduction` false. Generate hashes with `Get-FileHash -Algorithm SHA256`. Review the template for a clear MICR band and trusted content. Keep production profiles and font files in an administrator-controlled location.
3. Generate VOID previews with synthetic data. Use a qualified test setup and print test stock at actual size, simplex, 600 DPI, with all fit, shrink and driver enhancements disabled. Never send the bundled example to a live check queue. Measure the detached paper from its bottom and right edges with a [MICR gauge](https://www.micrgauge.com/pdf/MICR-Position-Gauge-Instructions.pdf).
4. Apply registration corrections to each whole sheet. A positive X moves right and a positive Y moves down. If the check prints 0.025 inches too far right, subtract 36 twips from `CheckOffsetXTwips`. Adjust `CheckOffsetYTwips` and the separate `CopyOffsetXTwips` and `CopyOffsetYTwips` the same way. Recheck several sheets. Offsets cannot repair scale, skew or incorrect spacing.
5. Have the bank and a qualified verifier confirm positioning, shapes, magnetic signal and repeated physical reads. Only then approve that specific production profile. Repeat qualification after changes to stock, software, fonts, printer, driver or supplies. Do not approve the demo.

Reference guidance includes the [E-13B layout guide](https://www.morovia.com/manuals/micr4/manual.pdf), [ANSI X9.100-160-1](https://webstore.ansi.org/standards/ascx9/ansix91001602021) for placement and [ANSI X9.100-20](https://webstore.ansi.org/standards/ascx9/ansix9100202021) for glyphs and magnetic characteristics. Use the bank's applicable editions. Software tests do not establish compliance.

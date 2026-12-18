using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace MICRForge.Pdf
{
    // For simple business forms with one flat, single-line text widget per field.
    public sealed class ManagedPdfTemplateFiller : IPdfTemplateFiller
    {
        public byte[] Fill(byte[] templatePdf, IDictionary<string, string> mergeFields)
        {
            if (templatePdf == null || templatePdf.Length < 5 || templatePdf.Length > PdfBoxPdfTemplateFiller.MaximumTemplateBytes)
                throw new InvalidDataException("Expected a PDF template no larger than 20 MB.");
            if (mergeFields == null || mergeFields.Count == 0)
                throw new ArgumentException("At least one merge field is required.");
            using (var doc = PdfCheckRenderer.Open(templatePdf))
            {
                var catalog = doc.Internals.Catalog;
                var form = catalog.Elements.GetDictionary("/AcroForm");
                var fields = form?.Elements.GetArray("/Fields");
                if (fields == null || fields.Elements.Count == 0)
                    throw new InvalidDataException("The PDF template must contain AcroForm fields.");
                if (doc.SecuritySettings.IsEncrypted || form.Elements.ContainsKey("/XFA") ||
                    form.Elements.GetInteger("/SigFlags") != 0 || catalog.Elements.ContainsKey("/Perms") ||
                    catalog.Elements.ContainsKey("/OpenAction") || catalog.Elements.ContainsKey("/AA"))
                    throw new NotSupportedException("Use an unsigned, unencrypted, static AcroForm.");
                var remaining = new Dictionary<string, string>(mergeFields, StringComparer.Ordinal);
                foreach (var name in remaining.Keys)
                    if (string.Equals(name.Trim(), "MicrLine", StringComparison.OrdinalIgnoreCase))
                        throw new ArgumentException("A MICR line cannot be an ordinary merge field.");
                var widgets = new HashSet<PdfDictionary>();
                for (int i = 0; i < fields.Elements.Count; i++)
                {
                    var field = fields.Elements.GetDictionary(i);
                    if (field == null || field.Elements.GetName("/FT") != "/Tx" ||
                        field.Elements.ContainsKey("/Kids") || field.Elements.ContainsKey("/AA") ||
                        (field.Elements.GetInteger("/Ff") & (4096 | 8192 | 16777216 | 33554432)) != 0)
                        throw new NotSupportedException("Only flat, single-line text fields are supported.");
                    widgets.Add(field);
                }

                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (PdfPage page in doc.Pages)
                {
                    var annotations = page.Elements.GetArray("/Annots");
                    if (annotations == null)
                        continue;
                    using (var g = XGraphics.FromPdfPage(page))
                    {
                        for (int i = 0; i < annotations.Elements.Count; i++)
                        {
                            var field = annotations.Elements.GetDictionary(i);
                            if (!widgets.Remove(field) || field.Elements.GetName("/Subtype") != "/Widget")
                                throw new NotSupportedException("Unexpected annotation in check template.");
                            var name = field.Elements.GetString("/T");
                            if (string.IsNullOrWhiteSpace(name) || !seen.Add(name))
                                throw new InvalidDataException("Check field names must be unique.");
                            if (string.Equals(name.Trim(), "MicrLine", StringComparison.OrdinalIgnoreCase))
                                continue; // Remove the legacy widget and any stored value, even when omitted.
                            if (!remaining.TryGetValue(name, out var value))
                                value = field.Elements.GetString("/V");
                            remaining.Remove(name);
                            if (!string.IsNullOrEmpty(value))
                                DrawField(g, page, form, field, value);
                        }
                    }
                    page.Elements.Remove("/Annots");
                }
                if (widgets.Count != 0 || remaining.Count != 0)
                    throw new InvalidDataException("Missing or unknown text field in the PDF template.");
                catalog.Elements.Remove("/AcroForm");
                return PdfCheckRenderer.Save(doc);
            }
        }

        private static void DrawField(XGraphics g, PdfPage page, PdfDictionary form, PdfDictionary field, string value)
        {
            var r = field.Elements.GetRectangle("/Rect");
            var appearance = field.Elements.GetString("/DA");
            if (string.IsNullOrEmpty(appearance))
                appearance = form.Elements.GetString("/DA");
            var match = Regex.Match(appearance, @"(?:^|\s)(\d+(?:\.\d+)?)\s+Tf\b");
            if (!match.Success || !double.TryParse(match.Groups[1].Value, NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out var size) || size <= 0 || size > 144 ||
                r.X1 < 0 || r.Y1 < 0 || r.X2 > page.Width.Point || r.Y2 > page.Height.Point ||
                value.IndexOfAny(new[] { '\r', '\n', '\t', '\0' }) >= 0)
                throw new InvalidDataException("Invalid check field geometry, text or font size.");
            var font = new XFont("Arial", size, XFontStyleEx.Regular, new XPdfFontOptions(PdfFontEncoding.Unicode));
            var box = new XRect(r.X1 + 2, page.Height.Point - r.Y2, r.Width - 4, r.Height);
            var measured = g.MeasureString(value, font);
            if (measured.Width > box.Width || measured.Height > box.Height)
                throw new InvalidDataException("A check field is too long for its fixed box.");
            int alignment = field.Elements.ContainsKey("/Q") ? field.Elements.GetInteger("/Q") : form.Elements.GetInteger("/Q");
            var format = alignment == 2 ? XStringFormats.CenterRight : alignment == 1 ? XStringFormats.Center : XStringFormats.CenterLeft;
            g.DrawString(value, font, XBrushes.Black, box, format);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace MICRForge.Pdf
{
    public interface IPdfTemplateFiller
    {
        byte[] Fill(byte[] templatePdf, IDictionary<string, string> mergeFields);
    }

    // For simple business forms with one flat, single-line text widget per field.
    public sealed class ManagedPdfTemplateFiller : IPdfTemplateFiller
    {
        public byte[] Fill(byte[] templatePdf, IDictionary<string, string> mergeFields) =>
            Fill(templatePdf, mergeFields, out _);

        internal byte[] Fill(byte[] templatePdf, IDictionary<string, string> mergeFields, out TemplateGeometry geometry)
        {
            if (templatePdf == null || templatePdf.Length < 5 || templatePdf.Length > PdfLimits.MaximumTemplateBytes)
                throw new InvalidDataException("Expected a PDF template no larger than 20 MB.");
            if (mergeFields == null || mergeFields.Count == 0)
                throw new ArgumentException("At least one merge field is required.");
            using (var doc = PdfCheckRenderer.Open(templatePdf))
            {
                var catalog = doc.Internals.Catalog;
                geometry = BlankFormWriter.ReadGeometry(doc, templatePdf);
                var declared = geometry?.Boxes.Where(b => b.Kind == "Field").ToDictionary(b => b.Name, StringComparer.Ordinal);
                catalog.Elements.Remove(BlankFormWriter.Marker);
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
                            bool supplied = remaining.TryGetValue(name, out var value);
                            remaining.Remove(name);
                            if (declared != null)
                            {
                                if (!declared.TryGetValue(name, out var definition))
                                    throw new InvalidDataException("Template widget is missing its layout definition.");
                                if (!supplied) throw new InvalidDataException($"Missing value for {name}.");
                                DrawGeneratedField(g, definition, field, value);
                                declared.Remove(name);
                            }
                            else
                            {
                                if (!supplied) value = field.Elements.GetString("/V");
                                if (!string.IsNullOrEmpty(value)) DrawField(g, page, form, field, value);
                            }
                        }
                    }
                    page.Elements.Remove("/Annots");
                }
                if (widgets.Count != 0 || remaining.Count != 0 || declared?.Count > 0)
                    throw new InvalidDataException("Missing or unknown text field in the PDF template.");
                catalog.Elements.Remove("/AcroForm");
                return PdfCheckRenderer.Save(doc);
            }
        }

        private static void DrawGeneratedField(XGraphics g, TemplateBox box, PdfDictionary widget, string value)
        {
            var r = widget.Elements.GetRectangle("/Rect");
            if (Math.Abs(r.X1 * 20 - box.X) > 0.01 || Math.Abs(r.X2 * 20 - box.X - box.Width) > 0.01 ||
                Math.Abs((792 - r.Y2) * 20 - box.Y) > 0.01 || Math.Abs((792 - r.Y1) * 20 - box.Bottom) > 0.01)
                throw new InvalidDataException($"Widget bounds disagree with layout for {box.Name}.");
            var font = box.Font();
            var face = TemplateFonts.Resolve(box.Style);
            if (TemplateFonts.Fingerprint(face) != box.FontSha256)
                throw new InvalidDataException($"Font differs from the generated layout for {box.Name}.");
            if (value == "") return;
            if (value == null || value.Any(char.IsControl) || value.Any(c => !face.CharacterToGlyphMap.ContainsKey(c)))
                throw new InvalidDataException($"Unsupported character in {box.Name}.");
            var inner = new XRect(box.X/20d + 2, box.Y/20d + 2, box.Width/20d - 4, box.Height/20d - 4);
            var size = g.MeasureString(value, font);
            if (size.Width > inner.Width || size.Height > inner.Height)
                throw new InvalidDataException($"Value does not fit field {box.Name}.");
            var align = box.Style.Align == "Right" ? XStringFormats.CenterRight :
                box.Style.Align == "Center" ? XStringFormats.Center : XStringFormats.CenterLeft;
            g.DrawString(value, font, new XSolidBrush(box.Color), inner, align);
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

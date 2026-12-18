using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace MICRForge.Pdf
{
    public sealed class CheckDocuments
    {
        public byte[] Check { get; }
        public byte[] Copy { get; }

        internal CheckDocuments(byte[] check, byte[] copy)
        {
            Check = check;
            Copy = copy;
        }
    }

    internal static class PdfLimits
    {
        internal const int MaximumTemplateBytes = 20 * 1024 * 1024;
        internal const int MaximumOutputBytes = 40 * 1024 * 1024;
    }

    internal static class PdfCheckRenderer
    {
        private const int Pitch = 180; // E-13B nominal cell width in twips.

        internal static CheckDocuments Render(byte[] body, PdfPrinterProfile profile, string line, bool preview, TemplateGeometry geometry)
        {
            if (geometry != null && profile != null &&
                (profile.CheckTopTwips != geometry.CheckTopTwips || profile.CheckBottomTwips != geometry.CheckBottomTwips ||
                 profile.CheckRightTwips != TemplateGeometry.PageWidth))
                throw new InvalidDataException("The PDF profile does not match the generated check boundaries.");
            // Each document starts from the same blank-band body. Never pass the check to the copy path.
            var copy = Compose(body, profile, geometry, null, true, true);
            var check = Compose(body, profile, geometry, line, false, preview);
            return new CheckDocuments(check, copy);
        }

        internal static PdfDocument Open(byte[] bytes)
        {
            var doc = PdfReader.Open(new MemoryStream(bytes, false), PdfDocumentOpenMode.Modify);
            doc.RenderEvents.RenderTextEvent += (sender, e) =>
            {
                if (e.CodePointGlyphIndexPairs.Any(pair => pair.GlyphIndex == 0))
                    throw new InvalidDataException("A required glyph is missing in the selected PDF font.");
            };
            return doc;
        }

        internal static byte[] Save(PdfDocument doc)
        {
            using (var stream = new MemoryStream())
            {
                doc.Save(stream, false);
                if (stream.Length > PdfLimits.MaximumOutputBytes)
                    throw new InvalidDataException("Generated PDF exceeds 40 MB.");
                return stream.ToArray();
            }
        }

        private static byte[] Compose(byte[] body, PdfPrinterProfile p, TemplateGeometry geometry, string line, bool copy, bool markVoid)
        {
            using (var doc = Open(body))
            {
                if (doc.PageCount == 0 || (p != null && doc.PageCount != 1))
                    throw new InvalidDataException("A MICR profile requires a single check page.");
                foreach (PdfPage page in doc.Pages)
                {
                    var width = page.Width.Point;
                    var height = page.Height.Point;
                    if (page.Rotate != 0 || page.MediaBox.X1 != 0 || page.MediaBox.Y1 != 0 ||
                        (page.Elements.ContainsKey("/CropBox") && !page.CropBox.Equals(page.MediaBox)) ||
                        page.Elements.ContainsKey("/UserUnit"))
                        throw new NotSupportedException("Use unrotated, uncropped PDF pages with a zero origin and standard units.");
                    if (p != null && (Math.Abs(width * 20 - p.PageWidthTwips) > 0.01 ||
                                      Math.Abs(height * 20 - p.PageHeightTwips) > 0.01))
                        throw new InvalidDataException("The PDF page size does not match the stock profile.");

                    using (var g = XGraphics.FromPdfPage(page))
                    {
                        if (line != null)
                            DrawMicr(g, p, line);
                        if (markVoid)
                        {
                            double top = (p?.CheckTopTwips ?? geometry?.CheckTopTwips ?? 0) / 20.0;
                            double bottom = (p?.CheckBottomTwips ?? geometry?.CheckBottomTwips) / 20.0 ?? Math.Min(252, height);
                            double faceHeight = bottom - top;
                            var label = copy ? "VOID - COPY" : "VOID - PREVIEW";
                            var font = new XFont("Arial", Math.Min(35, Math.Min(width / 11, (faceHeight - 45) / 4)), XFontStyleEx.Bold);
                            g.TranslateTransform(width / 2, top + (faceHeight - 45) / 2);
                            g.RotateTransform(-12);
                            g.DrawString(label, font, new XSolidBrush(XColor.FromArgb(160, 190, 20, 20)), 0, 0, XStringFormats.Center);
                        }
                    }
                    if (p != null)
                    {
                        // Translate the entire sheet, including template artwork. PDF Y increases upward.
                        double dx = (copy ? p.CopyOffsetXTwips : p.CheckOffsetXTwips) / 20.0;
                        double dy = -(copy ? p.CopyOffsetYTwips : p.CheckOffsetYTwips) / 20.0;
                        var matrix = string.Format(CultureInfo.InvariantCulture, "q\n1 0 0 1 {0} {1} cm\n", dx, dy);
                        page.Contents.PrependContent().CreateStream(Encoding.ASCII.GetBytes(matrix));
                        page.Contents.AppendContent().CreateStream(Encoding.ASCII.GetBytes("\nQ\n"));
                    }
                }
                return Save(doc);
            }
        }

        private static void DrawMicr(XGraphics g, PdfPrinterProfile p, string line)
        {
            const int rightInset = 450; // 5/16 inch from the cut edge to the right edge of position 1.
            const int bandNear = 270, bandFar = 630; // 3/16 to 7/16 inch above the bottom cut.
            var metrics = new System.Windows.Media.GlyphTypeface(p.FontUri);
            using (var source = metrics.GetFontStream())
            using (var sha = System.Security.Cryptography.SHA256.Create())
                if (!sha.ComputeHash(source).SequenceEqual(sha.ComputeHash(p.FontBytes)))
                    throw new InvalidDataException("MICR font metrics do not match the embedded font.");

            var face = new XGlyphTypeface(XFontSource.GetOrCreateFrom(p.FontBytes));
            var font = new XFont(face, p.FontSizeTwips / 20.0, new XPdfFontOptions(PdfFontEncoding.Unicode), null);
            for (int i = 0; i < line.Length; i++)
            {
                char input = line[i];
                char slot = p.LayoutMask[i];
                if (slot == '#' ? input < '0' || input > '9' : input != slot)
                    throw new InvalidDataException("MICR symbols and digits must match the approved layout.");
                if (slot == ' ')
                    continue;
                char glyph = slot == '#' ? input : p.SymbolMap["TOAD".IndexOf(slot)];
                if (!metrics.CharacterToGlyphMap.TryGetValue(glyph, out var id) || id == 0)
                    throw new InvalidDataException("Missing MICR character in the approved font.");
                double size = p.FontSizeTwips / 20.0;
                var bounds = metrics.GetGlyphOutline(id, size, size).Bounds;
                int position = p.FirstPosition - i;
                int right = p.CheckRightTwips - rightInset - (position - 1) * Pitch;
                // Position the rightmost ink, not the text origin or the advance width.
                double x = right / 20.0 - bounds.Right;
                double y = p.BaselineYTwips / 20.0;
                double bottomClearance = (double)p.CheckBottomTwips - p.BaselineYTwips;
                if (bounds.IsEmpty || bounds.Width <= 0 || bounds.Height <= 0 ||
                    bounds.Width * 20 > Pitch || right - Pitch + Math.Min(0, p.CheckOffsetXTwips) < 0 ||
                    right + p.CheckOffsetXTwips > p.CheckRightTwips ||
                    bottomClearance - bounds.Bottom * 20 - Math.Max(0, p.CheckOffsetYTwips) < bandNear ||
                    bottomClearance - bounds.Top * 20 - Math.Min(0, p.CheckOffsetYTwips) > bandFar)
                    throw new InvalidDataException("MICR ink falls outside the permitted page or encoding band.");
                g.DrawString(glyph.ToString(), font, XBrushes.Black, x, y, XStringFormats.BaseLineLeft);
            }
        }
    }
}

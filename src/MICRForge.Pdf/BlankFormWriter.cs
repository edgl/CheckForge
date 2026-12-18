using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Media;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Filters;

namespace MICRForge.Pdf
{
    // Small, fixed PDF vocabulary for unsigned blank forms. Stable object order, no dates,
    // document IDs or random font subset tags. Completed payments still use PDFsharp.
    internal sealed class BlankFormWriter
    {
        internal const string Marker = "/CheckForgeLayout";
        private readonly List<byte[]> objects = new List<byte[]>();
        private readonly StringBuilder content = new StringBuilder();
        private static string N(double n) => n.ToString("0.#####", CultureInfo.InvariantCulture);
        private static string Hex(string s) => "<FEFF" + BitConverter.ToString(Encoding.BigEndianUnicode.GetBytes(s)).Replace("-", "") + ">";
        private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);
        private int Add(string text)
        {
            objects.Add(Ascii(text));
            return objects.Count;
        }

        private int Stream(string dictionary, byte[] compressed)
        {
            var header = Ascii($"<< {dictionary} /Length {compressed.Length} /Filter /FlateDecode >>\nstream\n");
            var footer = Ascii("\nendstream");
            var data = new byte[header.Length + compressed.Length + footer.Length];
            header.CopyTo(data, 0);
            compressed.CopyTo(data, header.Length);
            footer.CopyTo(data, header.Length + compressed.Length);
            objects.Add(data);
            return objects.Count;
        }

        internal static byte[] Write(TemplateGeometry geometry, IEnumerable<TemplateBitmap> images)
        {
            var writer = new BlankFormWriter();
            writer.Build(geometry, images);
            return writer.Finish();
        }

        private void Build(TemplateGeometry geometry, IEnumerable<TemplateBitmap> images)
        {
            Add(""); // 1: catalog
            Add("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            Add(""); // 3: page
            Add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
            var resources = new Dictionary<string, int>();
            foreach (var image in images.OrderBy(i => i.Hash, StringComparer.Ordinal))
            {
                if (resources.ContainsKey(image.Hash)) continue;
                string spec = $"/Type /XObject /Subtype /Image /BitsPerComponent 8 /Width {image.Width} /Height {image.Height}";
                string mask = image.Alpha == null ? "" : " /SMask " + Stream(spec + " /ColorSpace /DeviceGray", image.Alpha) + " 0 R";
                resources.Add(image.Hash, Stream(spec + " /ColorSpace /DeviceRGB" + mask, image.Rgb));
            }
            var fields = new List<string>();
            foreach (var box in geometry.Boxes)
            {
                if (box.Kind == "Label") DrawLabel(box);
                else if (box.Kind == "Field") fields.Add(Widget(box) + " 0 R");
                else
                {
                    int[] r = box.ImageBounds;
                    content.Append($"q {N(r[2]/20d)} 0 0 {N(r[3]/20d)} {N(r[0]/20d)} {N(792-(r[1]+r[3])/20d)} cm /I{resources[box.ImageSha256]} Do Q\n");
                }
                if (content.Length > 32 * 1024 * 1024) throw new InvalidDataException("Too much static artwork.");
            }
            int body = Stream("", Filtering.FlateDecode.Encode(Ascii(content.ToString())));
            var refs = "[" + string.Join(" ", fields) + "]";
            string xobjects = string.Join(" ", resources.Values.OrderBy(n=>n).Select(n => $"/I{n} {n} 0 R"));
            string metadata = Convert.ToBase64String(Encoding.UTF8.GetBytes(TemplateJson.Serialize(geometry)));
            objects[0] = Ascii($"<< /Type /Catalog /Pages 2 0 R {Marker} ({metadata}) " +
                $"/AcroForm << /Fields {refs} /NeedAppearances true /DA (/F1 10 Tf 0 g) /DR << /Font << /F1 4 0 R >> >> >> >>");
            objects[2] = Ascii("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] " +
                $"/Resources << /Font << /F1 4 0 R >> /XObject << {xobjects} >> >> /Annots {refs} /Contents {body} 0 R >>");
        }

        private int Widget(TemplateBox box)
        {
            string rect = $"{N(box.X/20d)} {N(792-box.Bottom/20d)} {N((box.X+box.Width)/20d)} {N(792-box.Y/20d)}";
            int align = box.Style.Align == "Right" ? 2 : box.Style.Align == "Center" ? 1 : 0;
            return Add($"<< /Type /Annot /Subtype /Widget /FT /Tx /T {Hex(box.Name)} /V () /Rect [{rect}] " +
                $"/P 3 0 R /F 4 /DA (/F1 {N((double)box.Style.FontSize)} Tf 0 g) /Q {align} /Border [0 0 0] >>");
        }

        // Static label outlines remain independent of the fonts installed on a PDF viewer.
        private void DrawLabel(TemplateBox box)
        {
            var face = TemplateFonts.Resolve(box.Style);
            double size = (double)box.Style.FontSize;
            var glyphs = box.Name.Select(c => face.CharacterToGlyphMap[c]).ToArray();
            double advance = glyphs.Sum(id => face.AdvanceWidths[id]) * size;
            double spare = box.Width / 20d - advance;
            double x = box.X/20d + (box.Style.Align == "Right" ? spare : box.Style.Align == "Center" ? spare/2 : 0);
            double baseline = box.Y/20d + (box.Height/20d - face.Height*size)/2 + face.Baseline*size;
            var color = box.Color;
            content.Append($"q {N(color.R/255d)} {N(color.G/255d)} {N(color.B/255d)} rg\n");
            foreach (var id in glyphs)
            {
                var outline = face.GetGlyphOutline(id, size, size).GetFlattenedPathGeometry(0.015, ToleranceType.Absolute);
                var bounds = outline.Bounds;
                if (!bounds.IsEmpty && (baseline + bounds.Top < box.Y / 20d || baseline + bounds.Bottom > box.Bottom / 20d))
                    throw new InvalidDataException($"Label {box.Name} extends outside its row. Increase its height.");
                foreach (var figure in outline.Figures)
                {
                    void Point(System.Windows.Point point, string op) =>
                        content.Append($"{N(x+point.X)} {N(792-baseline-point.Y)} {op}\n");
                    Point(figure.StartPoint, "m");
                    foreach (var segment in figure.Segments)
                    {
                        if (segment is LineSegment line) Point(line.Point, "l");
                        else if (segment is PolyLineSegment poly)
                            foreach (var point in poly.Points) Point(point, "l");
                        else throw new InvalidDataException("Invalid label outline.");
                    }
                    content.Append("h\n");
                }
                content.Append("f*\n");
                x += face.AdvanceWidths[id] * size;
            }
            content.Append("Q\n");
        }

        private byte[] Finish()
        {
            using (var output = new MemoryStream())
            {
                void Put(string text)
                {
                    var bytes = Ascii(text);
                    output.Write(bytes, 0, bytes.Length);
                }
                Put("%PDF-1.7\n%CheckForge-1\n");
                var offsets = new List<long>();
                foreach (byte[] obj in objects)
                {
                    offsets.Add(output.Position);
                    Put($"{offsets.Count} 0 obj\n");
                    output.Write(obj, 0, obj.Length);
                    Put("\nendobj\n");
                }
                long start = output.Position;
                Put($"xref\n0 {objects.Count+1}\n0000000000 65535 f \n");
                foreach (var offset in offsets) Put(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
                Put($"trailer\n<< /Size {objects.Count+1} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n");
                if (output.Length > PdfLimits.MaximumTemplateBytes)
                    throw new InvalidDataException("Generated template exceeds 20 MiB.");
                return output.ToArray();
            }
        }

        internal static bool HasHeader(byte[] pdf) =>
            Encoding.ASCII.GetString(pdf, 0, Math.Min(64, pdf.Length)).Contains("%CheckForge-");

        internal static TemplateGeometry ReadGeometry(PdfDocument document, byte[] pdf)
        {
            var catalog = document.Internals.Catalog;
            if (!catalog.Elements.ContainsKey(Marker))
            {
                if (HasHeader(pdf)) throw new InvalidDataException("Generated PDF is missing its layout.");
                return null;
            }
            byte[] data;
            try { data = Convert.FromBase64String(catalog.Elements.GetString(Marker)); }
            catch (FormatException e) { throw new InvalidDataException("Invalid template metadata.", e); }
            var geometry = TemplateJson.Convert<TemplateGeometry>(TemplateJson.Read(Encoding.UTF8.GetString(data)));
            geometry.Validate();
            if (document.PageCount != 1 || document.Pages[0].Width.Point != 612 || document.Pages[0].Height.Point != 792)
                throw new InvalidDataException("Generated templates require one portrait US Letter page.");
            return geometry;
        }
    }
}

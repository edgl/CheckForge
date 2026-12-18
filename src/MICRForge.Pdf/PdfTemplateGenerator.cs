using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace MICRForge.Pdf
{
    public sealed class GeneratedTemplate
    {
        public byte[] Pdf { get; }
        public string ReportJson { get; }
        public string TemplateSha256 { get; }

        internal GeneratedTemplate(byte[] pdf, TemplateGeometry geometry)
        {
            Pdf = pdf;
            TemplateSha256 = PdfTemplateGenerator.Hash(pdf);
            ReportJson = TemplateJson.Serialize(new { TemplateSha256, Geometry = geometry }, Formatting.Indented);
        }
    }

    internal sealed class TemplateGeometry
    {
        public int Version { get; set; }
        public int CheckTopTwips { get; set; }
        public int CheckBottomTwips { get; set; }
        public List<TemplateBox> Boxes { get; set; } = new List<TemplateBox>();
        internal const int PageWidth = 12240, PageHeight = 15840, ClearBand = 900;

        internal void Validate()
        {
            if (Version != 1 || CheckTopTwips < 0 || CheckBottomTwips > PageHeight ||
                CheckBottomTwips < 2880 || CheckTopTwips > CheckBottomTwips - 2880 ||
                Boxes == null || Boxes.Count == 0 || Boxes.Count > 1000)
                throw new InvalidDataException("Invalid template version, check bounds or element count.");
            var fields = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < Boxes.Count; i++)
            {
                var box = Boxes[i];
                if (box == null || box.X < 0 || box.Y < 0 || box.Width <= 0 || box.Height <= 0 ||
                    box.Width > PageWidth - box.X || box.Height > PageHeight - box.Y)
                    throw new InvalidDataException($"Element {i+1} is outside the page or has no space.");
                if (string.IsNullOrWhiteSpace(box.Name) || (box.Kind != "Field" && box.Kind != "Label" && box.Kind != "Image"))
                    throw new InvalidDataException("Invalid template element name or kind.");
                if (box.Kind == "Field" && (!fields.Add(box.Name) || box.Width <= 80 || box.Height <= 80))
                    throw new InvalidDataException("Duplicate or undersized field.");
                if (box.Y < CheckTopTwips && box.Bottom > CheckTopTwips ||
                    box.Y < CheckBottomTwips && box.Bottom > CheckBottomTwips - ClearBand)
                    throw new InvalidDataException($"{box.Name} crosses the check cut or enters the protected MICR band.");
                for (int j = 0; j < i; j++)
                {
                    var other = Boxes[j];
                    if (box.SharesRow(other) && box.X < other.X + other.Width && other.X < box.X + box.Width)
                        throw new InvalidDataException($"{box.Name} overlaps {other.Name}.");
                }
            }
            if (fields.Count == 0) throw new InvalidDataException("At least one named field is required.");
        }
    }

    // All layout calculations use twips. Only output to PDF and font measurement use points.
    internal sealed class TemplateBox
    {
        public string Name { get; set; }
        public string Kind { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public TemplateStyle Style { get; set; }
        public string FontSha256 { get; set; }
        public string ImageSha256 { get; set; }
        public int[] ImageBounds { get; set; }
        internal int Bottom => Y + Height;
        internal bool SharesRow(TemplateBox other) => Y < other.Bottom && other.Y < Bottom;

        internal XFont Font()
        {
            if (Style == null || Style.FontSize == null || Style.FontSize < 1 || Style.FontSize > 144 ||
                (Style.Font != "Arial" && Style.Font != "Courier New" && Style.Font != "Times New Roman") ||
                (Style.Align != "Left" && Style.Align != "Center" && Style.Align != "Right") ||
                !Regex.IsMatch(Style.Color ?? "", @"\A#[0-9a-fA-F]{6}\z"))
                throw new InvalidDataException($"Unsupported font, size, alignment or color on {Name}.");
            var style = XFontStyleEx.Regular;
            if (Style.Bold == true) style |= XFontStyleEx.Bold;
            if (Style.Italic == true) style |= XFontStyleEx.Italic;
            return new XFont(Style.Font, (double)Style.FontSize, style, new XPdfFontOptions(PdfFontEncoding.Unicode));
        }

        internal XColor Color => XColor.FromArgb(255, int.Parse(Style.Color.Substring(1,2), NumberStyles.HexNumber),
            int.Parse(Style.Color.Substring(3,2), NumberStyles.HexNumber), int.Parse(Style.Color.Substring(5,2), NumberStyles.HexNumber));
    }

    /// <summary>Builds a reusable blank AcroForm. No printer or payment data is involved.</summary>
    public static class PdfTemplateGenerator
    {
        internal static string Hash(byte[] data)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "");
        }

        public static GeneratedTemplate GenerateFile(string path)
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length < 2 || file.Length > 4 * 1024 * 1024)
                throw new InvalidDataException("Provide a layout file up to 4 MiB.");
            return Generate(TemplateDefinition.Parse(File.ReadAllText(file.FullName, new UTF8Encoding(false, true))),
                Path.Combine(file.DirectoryName, "assets"));
        }

        public static GeneratedTemplate Generate(TemplateDefinition layout, string assetsDirectory = null)
        {
            if (layout == null) throw new ArgumentNullException(nameof(layout));
            if (layout.Fields == null || layout.Fields.Count == 0 || layout.Labels == null || layout.Images == null ||
                layout.Fields.Count + layout.Images.Count + layout.Labels.Count > 1000)
                throw new InvalidDataException("Provide at least one field and at most 1,000 elements.");
            var builder = new LayoutBuilder(layout, assetsDirectory);
            return builder.Generate();
        }

        private sealed class LayoutBuilder
        {
            private readonly TemplateDefinition layout;
            private readonly string assetsDirectory;
            private readonly decimal scale;
            private readonly TemplateGeometry geometry = new TemplateGeometry { Version = 1 };
            private readonly Dictionary<string, TemplateBitmap> images = new Dictionary<string, TemplateBitmap>();
            private readonly Dictionary<string, System.Windows.Media.GlyphTypeface> faces =
                new Dictionary<string, System.Windows.Media.GlyphTypeface>();
            private long pixels;

            internal LayoutBuilder(TemplateDefinition layout, string assetsDirectory)
            {
                this.layout = layout;
                this.assetsDirectory = assetsDirectory;
                switch (layout.Units)
                {
                    case "twips": scale = 1; break;
                    case "inches": scale = 1440; break;
                    case "mm": scale = 1440m / 25.4m; break;
                    case "points": scale = 20; break;
                    default: throw new InvalidDataException("Units must be twips, inches, mm or points.");
                }
            }

            private int Twips(decimal value, bool size = false)
            {
                if (value < 0 || value > 15840)
                    throw new InvalidDataException("Coordinates and dimensions must fit the page.");
                int n = (int)Math.Round(value * scale, MidpointRounding.AwayFromZero);
                if (n > TemplateGeometry.PageHeight || (size && n == 0))
                    throw new InvalidDataException("Invalid layout dimension.");
                return n;
            }

            internal GeneratedTemplate Generate()
            {
                var check = layout.Check;
                geometry.CheckTopTwips = check == null ? 0 : Twips(check.Top);
                geometry.CheckBottomTwips = geometry.CheckTopTwips + (check == null ? 5040 : Twips(check.Height, true));
                using (var measure = XGraphics.CreateMeasureContext(new XSize(612,792), XGraphicsUnit.Point, XPageDirection.Downwards))
                {
                    foreach (var label in layout.Labels.OrderBy(x => x.Key, StringComparer.Ordinal))
                        AddText(label.Key, label.Value, "Label", measure);
                    foreach (var field in layout.Fields.OrderBy(x => x.Key, StringComparer.Ordinal))
                        AddText(field.Key, field.Value, "Field", measure);
                }
                foreach (var image in layout.Images.OrderBy(x => x.Key, StringComparer.Ordinal))
                    AddImage(image.Key, image.Value);

                foreach (var box in geometry.Boxes.Where(b => b.Width == 0))
                {
                    int edge = geometry.Boxes.Where(b => b.X > box.X && b.SharesRow(box))
                        .Select(b => b.X).DefaultIfEmpty(TemplateGeometry.PageWidth).Min();
                    box.Width = edge - box.X - 80;
                }
                geometry.Validate();
                return new GeneratedTemplate(BlankFormWriter.Write(geometry, images.Values), geometry);
            }

            private TemplateBox Add(string name, string kind, decimal[] xy)
            {
                if (string.IsNullOrWhiteSpace(name) || name.Length > 256 || name.Any(char.IsControl) ||
                    string.Equals(name.Trim(), "MicrLine", StringComparison.OrdinalIgnoreCase) ||
                    (kind == "Field" && (name.Contains(".") || name != name.Trim())) || xy?.Length != 2)
                    throw new InvalidDataException($"Invalid {kind} name or XY pair.");
                var box = new TemplateBox { Name = name, Kind = kind, X = Twips(xy[0]), Y = Twips(xy[1]) };
                geometry.Boxes.Add(box);
                return box;
            }

            private void AddText(string name, TemplateElement entry, string kind, XGraphics measure)
            {
                var box = Add(name, kind, entry?.XY);
                var d = layout.Defaults;
                var s = box.Style = new TemplateStyle
                {
                    Font = entry.Font ?? d?.Font ?? "Arial",
                    FontSize = entry.FontSize ?? d?.FontSize ?? 10,
                    Bold = entry.Bold ?? d?.Bold ?? false,
                    Italic = entry.Italic ?? d?.Italic ?? false,
                    Align = entry.Align ?? d?.Align ?? "Left",
                    Color = (entry.Color ?? d?.Color ?? "#000000").ToUpperInvariant()
                };
                var font = box.Font();
                string key = s.Font + s.Bold + s.Italic;
                if (!faces.TryGetValue(key, out var face))
                    faces.Add(key, face = TemplateFonts.Resolve(s));
                box.FontSha256 = TemplateFonts.Fingerprint(face);
                if (kind == "Label" && name.Any(c => !face.CharacterToGlyphMap.ContainsKey(c)))
                    throw new InvalidDataException("Label contains an unsupported character.");
                var measured = measure.MeasureString(kind == "Label" ? name : "Ag", font);
                var minHeight = (int)Math.Ceiling(measured.Height * 20) + (kind == "Field" ? 80 : 0);
                box.Height = entry.Height.HasValue ? Twips(entry.Height.Value, true) : minHeight;
                box.Width = entry.Width.HasValue ? Twips(entry.Width.Value, true) :
                    kind == "Label" ? (int)Math.Ceiling(measured.Width * 20) : 0;
                if (box.Height < minHeight || (kind == "Label" && measured.Width * 20 > box.Width))
                    throw new InvalidDataException($"{kind} {name} cannot fit the specified box.");
            }

            private void AddImage(string name, TemplateImage entry)
            {
                var box = Add(name, "Image", entry?.XY);
                if (entry.Fit != "Contain" || (!entry.Width.HasValue && !entry.Height.HasValue) || entry.File == null)
                    throw new InvalidDataException($"Image {name} requires File and a dimension. Use Contain.");
                if (!images.TryGetValue(entry.File, out var image))
                {
                    image = TemplateBitmap.Load(assetsDirectory, entry.File, name, ref pixels);
                    images.Add(entry.File, image);
                }
                box.ImageSha256 = image.Hash;
                decimal ratio = (decimal)image.Width / image.Height;
                int w = entry.Width.HasValue ? Twips(entry.Width.Value, true) : 0;
                int h = entry.Height.HasValue ? Twips(entry.Height.Value, true) : 0;
                int Round(decimal n) => checked((int)Math.Round(n, MidpointRounding.AwayFromZero));
                box.Width = w == 0 ? Round(h * ratio) : w;
                box.Height = h == 0 ? Round(w / ratio) : h;
                int drawnWidth = Round(Math.Min(box.Width, box.Height * ratio));
                int drawnHeight = Round(Math.Min(box.Height, box.Width / ratio));
                if (drawnWidth < 1 || drawnHeight < 1) throw new InvalidDataException($"Image {name} is too small.");
                box.ImageBounds = new[] { box.X + (box.Width-drawnWidth)/2, box.Y + (box.Height-drawnHeight)/2, drawnWidth, drawnHeight };
            }
        }
    }
}

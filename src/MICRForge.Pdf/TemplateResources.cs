using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfSharp.Pdf.Filters;

namespace MICRForge.Pdf
{
    internal static class TemplateFonts
    {
        private static readonly ConditionalWeakTable<GlyphTypeface, string> Hashes = new ConditionalWeakTable<GlyphTypeface, string>();

        internal static GlyphTypeface Resolve(TemplateStyle style)
        {
            string family = style.Font == "Arial" ? "arial" : style.Font == "Courier New" ? "cour" : "times";
            string suffix = style.Bold == true ? (style.Italic == true ? "bi" : "bd") : style.Italic == true ? "i" : "";
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), family + suffix + ".ttf");
            if (!File.Exists(path)) throw new InvalidDataException("Required font is unavailable: " + style.Font);
            var face = new GlyphTypeface(new Uri(path));
            if (face.EmbeddingRights != FontEmbeddingRight.Installable && face.EmbeddingRights != FontEmbeddingRight.Editable &&
                face.EmbeddingRights != FontEmbeddingRight.PreviewAndPrint)
                throw new InvalidDataException("Font does not permit the required embedding.");
            return face;
        }

        internal static string Fingerprint(GlyphTypeface face) => Hashes.GetValue(face, f =>
        {
            using (var stream = f.GetFontStream())
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
        });
    }

    internal sealed class TemplateBitmap
    {
        internal int Width, Height;
        internal string Hash;
        internal byte[] Rgb, Alpha;

        internal static TemplateBitmap Load(string directory, string relative, string name, ref long pixels)
        {
            string[] parts = relative.Split('/', '\\');
            if (string.IsNullOrWhiteSpace(directory) || parts.Length != 2 || parts[0] != "assets" ||
                parts[1].IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                !new[] { ".png", ".jpg", ".jpeg" }.Contains(Path.GetExtension(parts[1]), StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException($"Image {name} needs a local assets/filename.png or JPEG.");
            var root = new DirectoryInfo(directory);
            var file = new FileInfo(Path.Combine(root.FullName, parts[1]));
            if (!root.Exists || root.Attributes.HasFlag(FileAttributes.ReparsePoint) ||
                !file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint) || file.Length < 1 || file.Length > 10 * 1024 * 1024)
                throw new InvalidDataException($"Missing, unsafe or oversized image {name}.");

            try
            {
                byte[] data = File.ReadAllBytes(file.FullName);
                using (var stream = new MemoryStream(data, false))
                {
                    var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.None);
                    bool png = file.Extension.Equals(".png", StringComparison.OrdinalIgnoreCase);
                    if (decoder.Frames.Count != 1 || (png ? !(decoder is PngBitmapDecoder) || IsAnimated(data) : !(decoder is JpegBitmapDecoder)))
                        throw new InvalidDataException($"Unsupported or mismatched image {name}.");
                    var frame = decoder.Frames[0];
                    pixels += (long)frame.PixelWidth * frame.PixelHeight;
                    if (pixels > 30000000) throw new InvalidDataException("Decoded images exceed 30 million pixels per layout.");
                    int orientation = 1;
                    if (!png && frame.Metadata is BitmapMetadata metadata &&
                        metadata.GetQuery("/app1/ifd/{ushort=274}") is ushort value)
                        orientation = value;
                    var source = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
                    return Encode(source, orientation, PdfTemplateGenerator.Hash(data));
                }
            }
            catch (Exception e) when (e is FileFormatException || e is NotSupportedException ||
                e is ArgumentException || e is System.Runtime.InteropServices.COMException)
            {
                throw new InvalidDataException($"Unable to decode image {name}.", e);
            }
        }

        private static bool IsAnimated(byte[] data)
        {
            for (long pos = 8; pos + 12 <= data.Length;)
            {
                int i = (int)pos;
                string chunk = System.Text.Encoding.ASCII.GetString(data, i + 4, 4);
                if (chunk == "acTL") return true;
                if (chunk == "IDAT") return false;
                pos += 12L + ((long)data[i] << 24) + (data[i+1] << 16) + (data[i+2] << 8) + data[i+3];
            }
            return true;
        }

        private static TemplateBitmap Encode(BitmapSource source, int orientation, string hash)
        {
            int w = source.PixelWidth, h = source.PixelHeight;
            if (orientation < 1 || orientation > 8) throw new InvalidDataException("Invalid image orientation.");
            int width = orientation >= 5 ? h : w;
            var rgb = new byte[w * h * 3];
            var alpha = new byte[w * h];
            var row = new byte[w * 4];
            bool transparent = false;
            for (int y = 0; y < h; y++)
            {
                source.CopyPixels(new System.Windows.Int32Rect(0, y, w, 1), row, row.Length, 0);
                for (int x = 0; x < w; x++)
                {
                    int u = orientation == 2 || orientation == 3 || orientation == 7 || orientation == 8 ? w-1-x : x;
                    int v = orientation == 3 || orientation == 4 || orientation == 6 || orientation == 7 ? h-1-y : y;
                    int index = orientation >= 5 ? u*width + v : v*width + u;
                    rgb[index*3] = row[x*4+2];
                    rgb[index*3+1] = row[x*4+1];
                    rgb[index*3+2] = row[x*4];
                    alpha[index] = row[x*4+3];
                    transparent |= alpha[index] != 255;
                }
            }
            return new TemplateBitmap
            {
                Hash = hash, Width = width, Height = orientation >= 5 ? w : h,
                Rgb = Filtering.FlateDecode.Encode(rgb),
                Alpha = transparent ? Filtering.FlateDecode.Encode(alpha) : null
            };
        }
    }
}

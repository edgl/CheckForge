using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using MICRForge.Core;

namespace MICRForge.Pcl
{
    public sealed class Pcl5eRenderer : IPrintRenderer
    {
        private const int MaximumImageBytes = 10 * 1024 * 1024;
        private const long MaximumDecodedPixels = 30000000;

        private readonly IMicrFontProvider micrFontProvider;
        private readonly IMicrRenderer micrRenderer;

        public Pcl5eRenderer() : this(null, null)
        {
        }

        public Pcl5eRenderer(IMicrFontProvider micrFontProvider, IMicrRenderer micrRenderer)
        {
            this.micrFontProvider = micrFontProvider;
            this.micrRenderer = micrRenderer;
        }

        public byte[] Render(IReadOnlyList<PrintElement> elements, PrinterProfile profile, string assetsDirectory)
        {
            JobValidator.Validate(elements, profile);
            if (profile.PageWidthTwips != 12240 || profile.PageHeightTwips != 15840)
                throw new NotSupportedException("The current PCL page setup supports US Letter only; custom stock requires a qualified page-size backend.");
            if (!string.IsNullOrWhiteSpace(profile.Tray))
                throw new NotSupportedException("Tray selection is not supported by the current PCL renderer.");
            using (var output = new MemoryStream())
            {
                WriteAscii(output, "\u001bE");
                WriteAscii(output, "\x1b&l0O");
                WriteAscii(output, "\x1b&l2A");
                WriteAscii(output, "\x1b&l0S");
                WriteAscii(output, "\x1b*t" + profile.RasterDpi.ToString(System.Globalization.CultureInfo.InvariantCulture) + "R");
                MicrSoftFont loadedFont = null;

                foreach (var element in elements)
                {
                    var text = element as TextElement;
                    if (text != null)
                    {
                        var raster = RenderText(text, profile.RasterDpi);
                        WriteRaster(output, raster, text.XTwips, text.YTwips, profile);
                        continue;
                    }

                    var image = element as ImageElement;
                    if (image != null)
                    {
                        var raster = RenderImage(image, assetsDirectory, profile.RasterDpi);
                        WriteRaster(output, raster, image.XTwips, image.YTwips, profile);
                        continue;
                    }

                    var micr = element as MicrElement;
                    if (micr != null)
                    {
                        MicrFontPolicy.ValidateProfile(profile);
                        var normalized = MicrTokenParser.ValidateAndNormalize(micr.Value);
                        if (micrFontProvider == null || micrRenderer == null)
                            throw new NotSupportedException("MICR rendering requires a MICR font provider and renderer.");
                        if (loadedFont == null)
                        {
                            loadedFont = micrFontProvider.LoadVerifiedFont(profile);
                            if (loadedFont == null)
                                throw new InvalidOperationException("The configured MICR font provider did not return a font.");
                            ValidateSymbolMap(normalized, loadedFont);
                            output.Write(loadedFont.DownloadCommands, 0, loadedFont.DownloadCommands.Length);
                        }
                        else
                        {
                            ValidateSymbolMap(normalized, loadedFont);
                        }
                        micrRenderer.Render(micr, normalized, profile, loadedFont, output);
                    }
                }

                WriteAscii(output, "\f\u001bE");
                return output.ToArray();
            }
        }

        private static BitonalRaster RenderText(TextElement element, int dpi)
        {
            var pixelSize = (float)(element.SizePoints * dpi / 72m);
            FontFamily family;
            try
            {
                family = new FontFamily(element.Font);
            }
            catch (ArgumentException)
            {
                throw new InvalidOperationException("The configured software font is not installed: " + element.Font + ".");
            }

            using (family)
            using (var font = new Font(family, pixelSize, FontStyle.Regular, GraphicsUnit.Pixel))
            using (var measureBitmap = new Bitmap(1, 1, PixelFormat.Format24bppRgb))
            using (var measure = Graphics.FromImage(measureBitmap))
            {
                measure.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                var measured = measure.MeasureString(element.Text, font, int.MaxValue, StringFormat.GenericTypographic);
                var width = Math.Max(1, (int)Math.Ceiling(measured.Width) + 2);
                var height = Math.Max(1, (int)Math.Ceiling(measured.Height) + 2);
                if ((long)width * height > MaximumDecodedPixels)
                    throw new InvalidOperationException("Rendered text exceeds the raster memory limit.");
                using (var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb))
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(Color.White);
                    graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    graphics.DrawString(element.Text, font, Brushes.Black, new PointF(0, 0), StringFormat.GenericTypographic);
                    return ToBitonal(bitmap);
                }
            }
        }

        private static BitonalRaster RenderImage(ImageElement element, string assetsDirectory, int dpi)
        {
            if (string.IsNullOrWhiteSpace(assetsDirectory))
                throw new InvalidOperationException("An assets directory is required for image elements.");
            var root = Path.GetFullPath(assetsDirectory);
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Assets root must not be a reparse point.");
            var path = Path.GetFullPath(Path.Combine(root, element.AssetName));
            var rootPrefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!path.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Image path must remain beneath the configured assets directory.");
            var extension = Path.GetExtension(path);
            if (!string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Only PNG and JPEG image assets are supported.");
            var file = new FileInfo(path);
            if (!file.Exists)
                throw new FileNotFoundException("Image asset was not found.", element.AssetName);
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("Image assets must not be reparse points.");
            if (file.Length <= 0 || file.Length > MaximumImageBytes)
                throw new InvalidOperationException("Image asset must be no larger than 10 MB.");

            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var source = Image.FromStream(stream, false, true))
            {
                if ((long)source.Width * source.Height > MaximumDecodedPixels)
                    throw new InvalidOperationException("Decoded image dimensions exceed the memory limit.");
                var width = CoordinateConverter.TwipsToDots(element.WidthTwips, dpi);
                var height = CoordinateConverter.TwipsToDots(element.HeightTwips, dpi);
                if (width <= 0 || height <= 0 || (long)width * height > MaximumDecodedPixels)
                    throw new InvalidOperationException("Image output dimensions exceed the raster memory limit.");
                using (var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb))
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(Color.White);
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    var scale = Math.Min((double)width / source.Width, (double)height / source.Height);
                    var drawWidth = Math.Max(1, (int)Math.Round(source.Width * scale));
                    var drawHeight = Math.Max(1, (int)Math.Round(source.Height * scale));
                    var left = (width - drawWidth) / 2;
                    var top = (height - drawHeight) / 2;
                    graphics.DrawImage(source, new Rectangle(left, top, drawWidth, drawHeight));
                    return ToBitonal(bitmap);
                }
            }
        }

        private static BitonalRaster ToBitonal(Bitmap bitmap)
        {
            var rectangle = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
            var data = bitmap.LockBits(rectangle, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                var bytesPerRow = (bitmap.Width + 7) / 8;
                var raster = new BitonalRaster(bitmap.Width, bitmap.Height, new byte[bytesPerRow * bitmap.Height]);
                var row = new byte[Math.Abs(data.Stride)];
                for (var y = 0; y < bitmap.Height; y++)
                {
                    var sourceRow = IntPtr.Add(data.Scan0, y * data.Stride);
                    Marshal.Copy(sourceRow, row, 0, row.Length);
                    for (var x = 0; x < bitmap.Width; x++)
                    {
                        var offset = x * 3;
                        var luminance = (row[offset + 2] * 299 + row[offset + 1] * 587 + row[offset] * 114) / 1000;
                        if (luminance < 200)
                            raster.Bytes[y * bytesPerRow + x / 8] |= (byte)(0x80 >> (x & 7));
                    }
                }
                return raster;
            }
            finally
            {
                bitmap.UnlockBits(data);
            }
        }

        private static void WriteRaster(Stream output, BitonalRaster raster, int xTwips, int yTwips, PrinterProfile profile)
        {
            var x = checked(xTwips + profile.OffsetXTwips);
            var y = checked(yTwips + profile.OffsetYTwips);
            var widthTwips = decimal.Ceiling((decimal)raster.Width * 1440m / profile.RasterDpi);
            var heightTwips = decimal.Ceiling((decimal)raster.Height * 1440m / profile.RasterDpi);
            if (x < 0 || y < 0 || (long)x + widthTwips > profile.PageWidthTwips || (long)y + heightTwips > profile.PageHeightTwips)
                throw new InvalidOperationException("Element, including printer calibration offset, extends outside the configured page.");

            WriteAscii(output, "\x1b*p" + CoordinateConverter.TwipsToPclUnits(x).ToString(System.Globalization.CultureInfo.InvariantCulture) + "X");
            WriteAscii(output, "\x1b*p" + CoordinateConverter.TwipsToPclUnits(y).ToString(System.Globalization.CultureInfo.InvariantCulture) + "Y");
            WriteAscii(output, "\x1b*r1A");
            WriteAscii(output, "\x1b*r" + raster.Width.ToString(System.Globalization.CultureInfo.InvariantCulture) + "S");
            WriteAscii(output, "\x1b*r" + raster.Height.ToString(System.Globalization.CultureInfo.InvariantCulture) + "T");
            WriteAscii(output, "\x1b*b0M");
            for (var row = 0; row < raster.Height; row++)
            {
                WriteAscii(output, "\x1b*b" + raster.BytesPerRow.ToString(System.Globalization.CultureInfo.InvariantCulture) + "W");
                output.Write(raster.Bytes, row * raster.BytesPerRow, raster.BytesPerRow);
            }
            WriteAscii(output, "\x1b*rB");
        }

        private static void WriteAscii(Stream output, string value)
        {
            var bytes = Encoding.ASCII.GetBytes(value);
            output.Write(bytes, 0, bytes.Length);
        }

        private static void ValidateSymbolMap(string normalized, MicrSoftFont font)
        {
            for (var index = 0; index < normalized.Length;)
            {
                var length = normalized[index] == '{' ? normalized.IndexOf('}', index) - index + 1 : 1;
                var symbol = normalized.Substring(index, length);
                if (!font.SymbolMap.ContainsKey(symbol))
                    throw new InvalidOperationException("The configured MICR font provider does not map a required symbol.");
                index += length;
            }
        }

        private sealed class BitonalRaster
        {
            public BitonalRaster(int width, int height, byte[] bytes)
            {
                Width = width;
                Height = height;
                Bytes = bytes;
                BytesPerRow = (width + 7) / 8;
            }

            public int Width { get; private set; }
            public int Height { get; private set; }
            public int BytesPerRow { get; private set; }
            public byte[] Bytes { get; private set; }
        }
    }
}

using System;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace MICRForge.Pdf
{
    // Use the Windows PDF engine in memory, then send device pixels through the installed driver.
    public sealed class WindowsPdfPrintTransport : IPdfPrintTransport
    {
        private const int Dpi = 600;

        public void Submit(byte[] pdf, string printerName)
        {
            bool started = false;
            try
            {
                if (string.IsNullOrWhiteSpace(printerName) ||
                    !PrinterSettings.InstalledPrinters.Cast<string>().Contains(printerName, StringComparer.Ordinal))
                    throw new PdfPrintException("Requested Windows queue was not found.", false);

                using (var job = new PrintDocument { PrintController = new StandardPrintController(), DocumentName = "CheckForge" })
                using (var source = new MemoryStream(pdf, false))
                using (var stream = source.AsRandomAccessStream())
                {
                    var settings = job.PrinterSettings;
                    settings.PrinterName = printerName;
                    if (!settings.IsValid || settings.PrinterName != printerName || settings.PrintToFile)
                        throw new PdfPrintException("Invalid Windows printer configuration.", false);
                    settings.Copies = 1;
                    settings.Duplex = Duplex.Simplex;
                    var doc = Task.Run(async () => await PdfDocument.LoadFromStreamAsync(stream)).GetAwaiter().GetResult();
                    var page = job.DefaultPageSettings;
                    page.Landscape = false;
                    var resolution = settings.PrinterResolutions.Cast<PrinterResolution>()
                        .FirstOrDefault(r => r.X == Dpi && r.Y == Dpi);
                    if (resolution != null)
                        page.PrinterResolution = resolution;
                    // Never choose a different sheet or silently scale to the printable area.
                    for (uint i = 0; i < doc.PageCount; i++)
                    {
                        using (var sheet = doc.GetPage(i))
                            if (Math.Abs(sheet.Size.Width / 96 * 100 - page.PaperSize.Width) > .01 ||
                                Math.Abs(sheet.Size.Height / 96 * 100 - page.PaperSize.Height) > .01)
                                throw new PdfPrintException("The queue's default stock must match the PDF page.", false);
                    }

                    // A profiled check is a single page. Complete its raster and device checks
                    // before opening a spool job, so render failures cannot eject blank stock.
                    using (var firstPage = doc.GetPage(0))
                    using (var first = Rasterize(firstPage))
                    {
                        using (var measurement = settings.CreateMeasurementGraphics(page))
                            DeviceOrigin(measurement, first);

                        uint index = 0;
                        job.PrintPage += (sender, e) =>
                        {
                            if (index == 0)
                                DrawPage(e.Graphics, first);
                            else
                                using (var sheet = doc.GetPage(index))
                                using (var bitmap = Rasterize(sheet))
                                    DrawPage(e.Graphics, bitmap);
                            index++;
                            e.HasMorePages = index < doc.PageCount;
                        };
                        started = true;
                        job.Print();
                        if (index != doc.PageCount)
                            throw new PdfPrintException("Windows did not process every requested page.", true);
                    }
                }
            }
            catch (PdfPrintException) { throw; }
            catch (Exception ex)
            {
                throw new PdfPrintException(started ? "Windows print status is uncertain. Inspect the queue before reprinting."
                    : "Windows PDF or printer preflight failed before submission.", started, ex);
            }
        }

        [DllImport("gdi32.dll")]
        private static extern int GetDeviceCaps(IntPtr dc, int index);

        private static Point DeviceOrigin(Graphics g, Bitmap bitmap)
        {
            const int PhysicalWidth = 110, PhysicalHeight = 111, OffsetX = 112, OffsetY = 113;
            if (g.DpiX != Dpi || g.DpiY != Dpi)
                throw new InvalidOperationException("The printer must operate at 600 DPI.");
            var dc = g.GetHdc();
            try
            {
                if (GetDeviceCaps(dc, PhysicalWidth) != bitmap.Width || GetDeviceCaps(dc, PhysicalHeight) != bitmap.Height)
                    throw new InvalidOperationException("The device's physical sheet does not match the requested raster.");
                return new Point(-GetDeviceCaps(dc, OffsetX), -GetDeviceCaps(dc, OffsetY));
            }
            finally { g.ReleaseHdc(dc); }
        }

        private static void DrawPage(Graphics g, Bitmap bitmap)
        {
            // Read hardware offsets in dots instead of rounded hundredths of an inch.
            var origin = DeviceOrigin(g, bitmap);
            g.PageUnit = GraphicsUnit.Pixel;
            g.DrawImage(bitmap, new Rectangle(origin, bitmap.Size), 0, 0, bitmap.Width, bitmap.Height, GraphicsUnit.Pixel);
        }

        // Allows qualification of the exact driver input without opening a printer or a print job.
        public static Bitmap RenderPage(byte[] pdf, uint index = 0)
        {
            using (var source = new MemoryStream(pdf, false))
            using (var stream = source.AsRandomAccessStream())
            {
                var doc = Task.Run(async () => await PdfDocument.LoadFromStreamAsync(stream)).GetAwaiter().GetResult();
                using (var page = doc.GetPage(index))
                    return Rasterize(page);
            }
        }

        private static Bitmap Rasterize(PdfPage page)
        {
            int width = checked((int)Math.Round(page.Size.Width * Dpi / 96));
            int height = checked((int)Math.Round(page.Size.Height * Dpi / 96));
            if ((long)width * height > 60000000)
                throw new InvalidDataException("PDF sheet exceeds the raster size limit.");

            // Windows applies display scaling to the destination dimensions. Measure this
            // renderer instead of relying on the host process's DPI-awareness setting.
            double deviceScale;
            using (var probe = RenderTile(page, new Windows.Foundation.Rect(0, 0, 24, 24), 96, 96))
                deviceScale = probe.Width / 96.0;
            // Keep memory bounded and tile boundaries on whole 96-DPI and printer pixels.
            const int tile = 2400;
            var bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
            try
            {
                bitmap.SetResolution(Dpi, Dpi);
                using (var g = Graphics.FromImage(bitmap))
                {
                    g.PageUnit = GraphicsUnit.Pixel;
                    for (int y = 0; y < height; y += tile)
                        for (int x = 0; x < width; x += tile)
                        {
                            int w = Math.Min(tile, width - x);
                            int h = Math.Min(tile, height - y);
                            const double scale = 96.0 / Dpi;
                            var rect = new Windows.Foundation.Rect(x * scale, y * scale, w * scale, h * scale);
                            using (var image = RenderTile(page, rect, (uint)Math.Round(w / deviceScale), (uint)Math.Round(h / deviceScale)))
                            {
                                if (image.Width != w || image.Height != h)
                                    throw new InvalidDataException($"Windows rendered {image.Width}x{image.Height} instead of {w}x{h}.");
                                g.DrawImage(image, new Rectangle(x, y, w, h), 0, 0, w, h, GraphicsUnit.Pixel);
                            }
                        }
                }
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }

        private static Bitmap RenderTile(PdfPage page, Windows.Foundation.Rect rect, uint width, uint height)
        {
            var options = new PdfPageRenderOptions
            {
                SourceRect = rect,
                IsIgnoringHighContrast = true,
                DestinationWidth = width,
                DestinationHeight = height
            };
            using (var buffer = new InMemoryRandomAccessStream())
            {
                Task.Run(async () => await page.RenderToStreamAsync(buffer, options)).GetAwaiter().GetResult();
                buffer.Seek(0);
                using (var data = buffer.AsStreamForRead())
                using (var image = new Bitmap(data))
                {
                    return new Bitmap(image);
                }
            }
        }
    }
}

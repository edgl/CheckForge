using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using MICRForge.Core;
using MICRForge.Pcl;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class GhostPclFactAttribute : FactAttribute
    {
        public GhostPclFactAttribute()
        {
            var executable = Environment.GetEnvironmentVariable("GHOSTPCL_PATH");
            if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
                Skip = "Set GHOSTPCL_PATH to a locally installed GhostPCL executable to run this visual integration test.";
        }
    }

    public sealed class GhostPclIntegrationTests
    {
        [GhostPclFact]
        public void RendersTextAndImageOnA600DpiLetterPage()
        {
            var directory = Path.Combine(Path.GetTempPath(), "MICRForge-GhostPcl-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                var assetPath = Path.Combine(directory, "logo.png");
                using (var logo = new Bitmap(600, 240))
                using (var graphics = Graphics.FromImage(logo))
                using (var font = new Font("Arial", 96, FontStyle.Bold, GraphicsUnit.Pixel))
                {
                    graphics.Clear(Color.White);
                    graphics.FillRectangle(Brushes.Black, 0, 0, 120, 240);
                    graphics.DrawString("X", font, Brushes.White, 10, 55);
                    logo.Save(assetPath, ImageFormat.Png);
                }

                var profile = new PrinterProfile { Id = "ghostpcl-test", PageWidthTwips = 12240, PageHeightTwips = 15840, RasterDpi = 600 };
                var engine = new MicrForgeEngine(new Pcl5eRenderer());
                var data = "x:720,y:720,image:logo.png,w:2160,h:864|x:2160,y:2160,text:MICRForge";
                var pclPath = Path.Combine(directory, "job.pcl");
                File.WriteAllBytes(pclPath, engine.RenderPcl(data, profile, directory));

                var previewPath = Path.Combine(directory, "preview.png");
                var executable = Environment.GetEnvironmentVariable("GHOSTPCL_PATH");
                var startInfo = new ProcessStartInfo
                {
                    FileName = executable,
                    Arguments = "-dNOPAUSE -dBATCH -sDEVICE=pngmono -r600 -sOutputFile=\"" + previewPath + "\" \"" + pclPath + "\"",
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using (var process = Process.Start(startInfo))
                {
                    if (!process.WaitForExit(120000))
                    {
                        process.Kill();
                        Assert.Fail("GhostPCL did not finish within two minutes.");
                    }
                    Assert.Equal(0, process.ExitCode);
                    Assert.True(File.Exists(previewPath), "GhostPCL did not produce the expected preview.");
                }

                using (var preview = new Bitmap(previewPath))
                {
                    Assert.InRange(preview.Width, 5000, 5200);
                    Assert.InRange(preview.Height, 6500, 6700);
                    Assert.True(HasDarkPixel(preview, 250, 250, 1200, 700), "The image region is blank or misplaced.");
                    Assert.True(HasDarkPixel(preview, 850, 850, 1600, 1300), "The text region is blank or misplaced.");
                }
            }
            finally
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }

        private static bool HasDarkPixel(Bitmap bitmap, int left, int top, int right, int bottom)
        {
            right = Math.Min(right, bitmap.Width);
            bottom = Math.Min(bottom, bitmap.Height);
            for (var y = Math.Max(0, top); y < bottom; y += 3)
                for (var x = Math.Max(0, left); x < right; x += 3)
                    if (bitmap.GetPixel(x, y).GetBrightness() < 0.25f)
                        return true;
            return false;
        }
    }
}

using System.Text;
using MICRForge.Core;
using MICRForge.Pcl;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class PclRendererTests
    {
        [Fact]
        public void RendersDeterministicPclForTextWithPageSetupAndEject()
        {
            var parser = new CompactDataParser();
            var elements = parser.Parse("x:1440,y:2880,text:Test");
            var profile = new PrinterProfile { Id = "test", RasterDpi = 600 };
            var renderer = new Pcl5eRenderer();

            var first = renderer.Render(elements, profile, null);
            var second = renderer.Render(elements, profile, null);

            Assert.Equal(first, second);
            var stream = Encoding.ASCII.GetString(first);
            Assert.Contains("\u001bE", stream);
            Assert.Contains("\x1b*t600R", stream);
            Assert.Contains("\x1b*r1A", stream);
            Assert.Contains("\f\u001bE", stream);
        }

        [Fact]
        public void AppliesCalibrationOffsetInPclCoordinates()
        {
            var elements = new CompactDataParser().Parse("x:1440,y:2880,text:Test");
            var profile = new PrinterProfile { Id = "test", OffsetXTwips = 1440, OffsetYTwips = 720 };
            var output = Encoding.ASCII.GetString(new Pcl5eRenderer().Render(elements, profile, null));

            Assert.Contains("\x1b*p600X", output);
            Assert.Contains("\x1b*p750Y", output);
        }

        [Fact]
        public void RequiresApprovedProfileBeforeRenderingMicr()
        {
            var elements = new CompactDataParser().Parse("x:1728,y:14256,micr:{T}123");
            var renderer = new Pcl5eRenderer();

            Assert.Throws<System.InvalidOperationException>(() => renderer.Render(elements,
                new PrinterProfile { Id = "development" }, null));
        }

        [Fact]
        public void RejectsUnsupportedPageSizeAndTrayRatherThanIgnoringProfile()
        {
            var renderer = new Pcl5eRenderer();
            var elements = new CompactDataParser().Parse("x:1,y:1,text:test");
            var profile = new PrinterProfile { Id = "custom", PageWidthTwips = 12960 };

            Assert.Throws<System.NotSupportedException>(() => renderer.Render(elements, profile, null));
            profile.PageWidthTwips = 12240;
            profile.Tray = "Manual";
            Assert.Throws<System.NotSupportedException>(() => renderer.Render(elements, profile, null));
        }
    }
}

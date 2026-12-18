using System;
using System.Collections.Generic;
using MICRForge.Core;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class CoreContractTests
    {
        private readonly CompactDataParser parser = new CompactDataParser();

        [Fact]
        public void ParsesTextWithCommaAndPreservesPayload()
        {
            var elements = parser.Parse("x:2160,y:5040,size:11,text:$1,250.00");
            var text = Assert.IsType<TextElement>(Assert.Single(elements));
            Assert.Equal("$1,250.00", text.Text);
            Assert.Equal(11m, text.SizePoints);
        }

        [Fact]
        public void ParsesMultipleKindsAndImageOptionsAfterPayload()
        {
            var elements = parser.Parse("x:0,y:0,text:First|x:720,y:720,image:logo.png,w:2160,h:864|x:1728,y:14256,micr:{T}021000021");
            Assert.Equal(3, elements.Count);
            Assert.IsType<TextElement>(elements[0]);
            var image = Assert.IsType<ImageElement>(elements[1]);
            Assert.Equal(2160, image.WidthTwips);
            Assert.Equal(864, image.HeightTwips);
            Assert.IsType<MicrElement>(elements[2]);
        }

        [Theory]
        [InlineData("A%7CB", "A|B")]
        [InlineData("100%25", "100%")]
        [InlineData("Jos%C3%A9", "José")]
        public void DecodesUtf8PercentEncodingExactlyOnce(string encoded, string expected)
        {
            var element = Assert.IsType<TextElement>(Assert.Single(parser.Parse("x:0,y:0,text:" + encoded)));
            Assert.Equal(expected, element.Text);
        }

        [Fact]
        public void DoesNotConvertPlusToSpace()
        {
            var element = Assert.IsType<TextElement>(Assert.Single(parser.Parse("x:0,y:0,text:A+B")));
            Assert.Equal("A+B", element.Text);
        }

        [Theory]
        [InlineData("")]
        [InlineData("x:1,y:2,text:")]
        [InlineData("x:1,y:2,text:%")]
        [InlineData("x:1,y:2,text:%C3")]
        [InlineData("x:1,y:2,image:../logo.png,w:1,h:1")]
        [InlineData("x:1,y:2,text:One||x:1,y:2,text:Two")]
        [InlineData("x:1,y:2,unknown:v,text:One")]
        [InlineData("x:1,y:2,w:0,h:10,image:logo.png")]
        public void RejectsMalformedOrUnsafeInput(string input)
        {
            Assert.Throws<FormatException>(() => parser.Parse(input));
        }

        [Fact]
        public void RejectsRawNewlines()
        {
            Assert.Throws<FormatException>(() => parser.Parse("x:0,y:0,text:one\ntwo"));
        }

        [Theory]
        [InlineData(1440, 600, 600)]
        [InlineData(2, 600, 1)]
        [InlineData(-2, 600, -1)]
        public void ConvertsTwipsToDotsWithDeterministicRounding(int twips, int dpi, int expected)
        {
            Assert.Equal(expected, CoordinateConverter.TwipsToDots(twips, dpi));
        }

        [Theory]
        [InlineData(1440, 300)]
        [InlineData(4, 1)]
        [InlineData(-4, -1)]
        public void ConvertsTwipsToPclUnitsWithDeterministicRounding(int twips, int expected)
        {
            Assert.Equal(expected, CoordinateConverter.TwipsToPclUnits(twips));
        }

        [Fact]
        public void ValidatesCoordinatesAndImageBounds()
        {
            var profile = ValidProfile();
            JobValidator.Validate(parser.Parse("x:720,y:720,image:logo.png,w:2160,h:864"), profile);
            Assert.Throws<ArgumentOutOfRangeException>(() => JobValidator.Validate(
                parser.Parse("x:11520,y:720,image:logo.png,w:2160,h:864"), profile));
            Assert.Throws<ArgumentOutOfRangeException>(() => JobValidator.Validate(
                parser.Parse("x:-1,y:500,text:outside"), profile));
        }

        [Fact]
        public void RejectsFontsOutsideAllowlist()
        {
            Assert.Throws<ArgumentException>(() => JobValidator.Validate(
                parser.Parse("x:1,y:1,font:Unknown,text:example"), ValidProfile()));
        }

        [Fact]
        public void RejectsProfileWithUnsupportedLanguageOrDpi()
        {
            var profile = ValidProfile();
            profile.Language = "PCLXL";
            Assert.Throws<ArgumentException>(() => profile.Validate());
            profile.Language = "PCL5E";
            profile.RasterDpi = 300;
            Assert.Throws<ArgumentOutOfRangeException>(() => profile.Validate());
            profile.RasterDpi = 600;
            profile.Simplex = false;
            Assert.Throws<NotSupportedException>(() => profile.Validate());
        }

        private static PrinterProfile ValidProfile()
        {
            return new PrinterProfile { Id = "test", PageWidthTwips = 12240, PageHeightTwips = 15840, RasterDpi = 600 };
        }
    }
}

using System;
using MICRForge.Core;
using MICRForge.Pcl;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class MicrContractTests
    {
        [Theory]
        [InlineData("{T}021000021{T}{O}123456789{O}000123")]
        [InlineData("1234567890{A}{D}")]
        public void AcceptsOnlyDocumentedMicrTokensAndDigits(string value)
        {
            Assert.Equal(value, MicrTokenParser.ValidateAndNormalize(value));
        }

        [Theory]
        [InlineData("")]
        [InlineData("12 34")]
        [InlineData("{X}123")]
        [InlineData("{T123")]
        [InlineData("123}")]
        [InlineData("{t}123")]
        public void RejectsUnsupportedMicrSymbols(string value)
        {
            Assert.Throws<FormatException>(() => MicrTokenParser.ValidateAndNormalize(value));
        }

        [Fact]
        public void DevelopmentProfileCannotAuthorizeMicrOutput()
        {
            var profile = new PrinterProfile
            {
                Id = "dev-letter",
                ApprovedForProduction = false,
                MicrProfileId = "DEVELOPMENT-ONLY",
                MicrFontFile = "missing-font.pcl"
            };

            Assert.Throws<InvalidOperationException>(() => MicrFontPolicy.ValidateProfile(profile));
        }

        [Fact]
        public void GenericTrueTypeFontIsNeverAcceptedAsPclSoftFont()
        {
            var profile = new PrinterProfile
            {
                Id = "production",
                ApprovedForProduction = true,
                MicrProfileId = "bank-approved-profile",
                MicrFontFile = "micr.ttf"
            };

            Assert.Throws<InvalidOperationException>(() => MicrFontPolicy.ValidateProfile(profile));
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using MICRForge.Pdf;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class PdfTemplateFillerTests
    {
        private readonly ManagedPdfTemplateFiller filler = new ManagedPdfTemplateFiller();
        private readonly Dictionary<string, string> fields = new Dictionary<string, string> { ["Payee"] = "R&D (West)" };

        [Fact]
        public void FillsAndFlattensThePayee()
        {
            var filled = filler.Fill(AcroFormPdfFixture.Create(value: "Old payee"), fields);
            Assert.Equal(fields["Payee"], AcroFormPdfFixture.ReadPayee(filled));
            Assert.Throws<InvalidDataException>(() => filler.Fill(filled, fields));
        }

        [Fact]
        public void RejectsUnknownFieldNames()
        {
            fields.Add("Unknown", "value");
            Assert.Throws<InvalidDataException>(() => filler.Fill(AcroFormPdfFixture.Create(), fields));
        }

        [Fact]
        public void RejectsNonTextAcroFormFields()
        {
            Assert.Throws<NotSupportedException>(() => filler.Fill(AcroFormPdfFixture.Create(fieldType: "Button"), fields));
        }

        [Fact]
        public void RejectsTemplatesWithoutAcroFormFields()
        {
            Assert.Throws<InvalidDataException>(() => filler.Fill(AcroFormPdfFixture.Create(includeForm: false), fields));
        }

        [Fact]
        public void RejectsOversizedPdfBeforeParsing()
        {
            var error = Assert.Throws<InvalidDataException>(() => filler.Fill(new byte[20 * 1024 * 1024 + 1], fields));
            Assert.Contains("20 MB", error.Message);
        }
    }
}

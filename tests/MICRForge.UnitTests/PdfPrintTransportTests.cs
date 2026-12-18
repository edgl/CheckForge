using MICRForge.Pdf;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class PdfPrintTransportTests
    {
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData(" ")]
        public void MissingQueueFailsBeforeSubmission(string queue)
        {
            var transport = new WindowsPdfPrintTransport();
            var error = Assert.Throws<PdfPrintException>(() => transport.Submit(AcroFormPdfFixture.Create(), queue));
            Assert.False(error.StatusAmbiguous);
            Assert.Contains("queue was not found", error.Message);
        }
    }
}

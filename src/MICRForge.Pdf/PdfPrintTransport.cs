using System;

namespace MICRForge.Pdf
{
    public interface IPdfPrintTransport
    {
        void Submit(byte[] pdf, string printerName);
    }

    public sealed class PdfPrintException : Exception
    {
        public PdfPrintException(string message, bool statusAmbiguous, Exception innerException = null)
            : base(message, innerException)
        {
            StatusAmbiguous = statusAmbiguous;
        }

        public bool StatusAmbiguous { get; private set; }
    }
}

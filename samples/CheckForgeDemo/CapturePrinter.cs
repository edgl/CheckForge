using System;
using System.IO;
using MICRForge.Pdf;

namespace CheckForgeDemo
{
    // This sample transport has no connection to Windows printers.
    internal sealed class CapturePrinter : IPdfPrintTransport
    {
        private readonly string folder;
        private int sequence;

        public CapturePrinter(string folder)
        {
            this.folder = folder;
        }

        public void Submit(byte[] pdf, string printerName)
        {
            if (printerName != "DemoChecks" && printerName != "DemoCopies")
                throw new PdfPrintException("Expected a demo destination.", false);

            string path = Path.Combine(folder, $"{++sequence:D2}-{printerName}.pdf");
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                file.Write(pdf, 0, pdf.Length);
            Console.WriteLine("Saved " + Path.GetFileName(path));
        }
    }
}

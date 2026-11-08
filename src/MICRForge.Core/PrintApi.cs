using System;
using System.Collections.Generic;

namespace MICRForge.Core
{
    public interface IPrintRenderer
    {
        byte[] Render(IReadOnlyList<PrintElement> elements, PrinterProfile profile, string assetsDirectory);
    }

    public interface IPrintService
    {
        PrintSubmissionResult Print(byte[] pcl, PrinterProfile profile, string printerQueue, string jobId, bool reprintAcknowledged);
    }

    public sealed class PrintSubmissionResult
    {
        public PrintSubmissionResult(uint jobId)
        {
            JobId = jobId;
            SpoolSubmitted = true;
            Status = "SpoolSubmitted";
        }

        public uint JobId { get; private set; }
        public bool SpoolSubmitted { get; private set; }
        public string Status { get; private set; }
    }

    public sealed class MicrForgeEngine
    {
        private readonly CompactDataParser parser;
        private readonly IPrintRenderer renderer;
        private readonly IPrintService printService;

        public MicrForgeEngine(IPrintRenderer renderer, IPrintService printService = null)
        {
            this.parser = new CompactDataParser();
            this.renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
            this.printService = printService;
        }

        public IReadOnlyList<PrintElement> Parse(string data)
        {
            return parser.Parse(data);
        }

        public void Validate(string data, PrinterProfile profile)
        {
            Validate(parser.Parse(data), profile);
        }

        public void Validate(IReadOnlyList<PrintElement> elements, PrinterProfile profile)
        {
            JobValidator.Validate(elements, profile);
        }

        public byte[] RenderPcl(string data, PrinterProfile profile, string assetsDirectory)
        {
            return RenderPcl(parser.Parse(data), profile, assetsDirectory);
        }

        public byte[] RenderPcl(IReadOnlyList<PrintElement> elements, PrinterProfile profile, string assetsDirectory)
        {
            JobValidator.Validate(elements, profile);
            return renderer.Render(elements, profile, assetsDirectory);
        }

        public PrintSubmissionResult Print(string data, PrinterProfile profile, string printerQueue, string assetsDirectory, string jobId, bool reprintAcknowledged = false)
        {
            if (printService == null)
                throw new InvalidOperationException("No print service was supplied to this engine.");
            var pcl = RenderPcl(data, profile, assetsDirectory);
            return printService.Print(pcl, profile, printerQueue, jobId, reprintAcknowledged);
        }

        public PrintSubmissionResult Print(IReadOnlyList<PrintElement> elements, PrinterProfile profile, string printerQueue, string assetsDirectory, string jobId, bool reprintAcknowledged = false)
        {
            if (printService == null)
                throw new InvalidOperationException("No print service was supplied to this engine.");
            var pcl = RenderPcl(elements, profile, assetsDirectory);
            return printService.Print(pcl, profile, printerQueue, jobId, reprintAcknowledged);
        }
    }
}

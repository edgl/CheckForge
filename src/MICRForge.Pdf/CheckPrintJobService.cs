using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using MICRForge.Printers;

namespace MICRForge.Pdf
{
    public sealed class PrintDestinationResult
    {
        internal PrintDestinationResult(string printerName, string status, string message)
        {
            PrinterName = printerName;
            Status = status;
            Message = message;
        }

        public string PrinterName { get; private set; }
        public string Status { get; private set; }
        public string Message { get; private set; }
        public bool Succeeded { get { return Status == "SpoolSubmitted"; } }
        public bool StatusAmbiguous { get { return Status == "Ambiguous"; } }
    }

    public sealed class CheckPrintJobResult
    {
        internal CheckPrintJobResult(string jobId, PrintDestinationResult check, List<PrintDestinationResult> copies,
            string copyPrinter)
        {
            JobId = jobId;
            Check = check;
            Copies = copies.AsReadOnly();
            // Preserve the original single-copy API. Surface a failed attempt even if earlier copies succeeded.
            Copy = copies.FirstOrDefault(c => !c.Succeeded) ?? copies.FirstOrDefault()
                ?? new PrintDestinationResult(copyPrinter, "Skipped", "No VOID copies requested.");
        }

        public string JobId { get; }
        public PrintDestinationResult Check { get; }
        public PrintDestinationResult Copy { get; }
        public IReadOnlyList<PrintDestinationResult> Copies { get; }
        public bool Succeeded => (Check.Succeeded || Check.Status == "Skipped") && Copies.All(c => c.Succeeded);
    }

    public sealed class CheckPrintJobService
    {
        private const int MaximumRequestBytes = 36 * 1024 * 1024;
        private readonly string profileDirectory;

        /// <summary>Asset folder for inline C# and stdin layouts. Config files use their adjacent assets directory.</summary>
        public string LayoutAssetsDirectory { get; set; } = Path.Combine(Environment.CurrentDirectory, "assets");
        private readonly IPdfTemplateFiller templateFiller;
        private readonly IPdfPrintTransport printTransport;
        private readonly IPrintAuditStore auditStore;

        public CheckPrintJobService()
            : this(new ManagedPdfTemplateFiller(), new WindowsPdfPrintTransport(), DefaultAudit())
        {
        }

        private static IPrintAuditStore DefaultAudit()
        {
            return new FilePrintAuditStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MICRForge", "print-audit"));
        }

        public CheckPrintJobService(string profileDirectory)
            : this(new ManagedPdfTemplateFiller(), new WindowsPdfPrintTransport(), DefaultAudit(), profileDirectory)
        {
        }

        public CheckPrintJobService(IPdfTemplateFiller templateFiller, IPdfPrintTransport printTransport, IPrintAuditStore auditStore,
            string profileDirectory = null)
        {
            this.profileDirectory = profileDirectory ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pdf-profiles");
            this.templateFiller = templateFiller ?? throw new ArgumentNullException(nameof(templateFiller));
            this.printTransport = printTransport ?? throw new ArgumentNullException(nameof(printTransport));
            this.auditStore = auditStore ?? throw new ArgumentNullException(nameof(auditStore));
        }

        public CheckPrintJobResult Print(CheckPrintJobRequest request)
        {
            if (request == null)
                throw new ArgumentNullException(nameof(request));
            request = request.Snapshot();
            request.Validate(true);
            return Execute(request, request.IsDisabled ? null : Prepare(request.ReadTemplate(LayoutAssetsDirectory), request, false));
        }

        public CheckPrintJobResult Print(Stream templatePdf, CheckPrintJobRequest request)
        {
            if (templatePdf == null)
                throw new ArgumentNullException(nameof(templatePdf));
            if (request == null)
                throw new ArgumentNullException(nameof(request));
            request = request.Snapshot();
            request.Validate(false);
            return Execute(request, request.IsDisabled ? null :
                Prepare(ReadBounded(templatePdf, PdfLimits.MaximumTemplateBytes), request, false));
        }

        public CheckPrintJobResult ProcessConfigFile(string configPath) => Print(One(ReadConfig(configPath)));

        public CheckPrintJobResult ProcessRequest(Stream requestStream) => Print(One(ReadJobs(requestStream)));

        public CheckDocuments PreviewConfigFile(string configPath) => Preview(One(ReadConfig(configPath)));

        public IReadOnlyList<CheckDocuments> PreviewBatch(CheckPrintBatchRequest batch) =>
            PrepareBatch((batch ?? throw new ArgumentNullException(nameof(batch))).Expand(), true);

        public CheckDocuments Preview(CheckPrintJobRequest request)
        {
            request = request?.Snapshot() ?? throw new ArgumentNullException(nameof(request));
            request.Validate(true);
            return Prepare(request.ReadTemplate(LayoutAssetsDirectory), request, true);
        }

        private static CheckPrintJobRequest One(CheckPrintJobRequest[] jobs)
        {
            if (jobs.Length != 1)
                throw new ArgumentException("Multiple jobs require the corresponding batch method.");
            return jobs[0];
        }

        public IReadOnlyList<CheckPrintJobResult> ProcessConfigFileBatch(string configPath) => SubmitBatch(ReadConfig(configPath));

        public IReadOnlyList<CheckPrintJobResult> ProcessRequestBatch(Stream requestStream) => SubmitBatch(ReadJobs(requestStream));

        public IReadOnlyList<CheckDocuments> PreviewConfigFileBatch(string configPath) =>
            PrepareBatch(ReadConfig(configPath), true);

        /// <summary>Preflight all payments before submitting any output. Results follow payment order.</summary>
        public IReadOnlyList<CheckPrintJobResult> PrintBatch(CheckPrintBatchRequest batch)
        {
            if (batch == null)
                throw new ArgumentNullException(nameof(batch));
            return SubmitBatch(batch.Expand());
        }

        public IReadOnlyList<CheckPrintJobResult> PrintBatch(IEnumerable<CheckPrintJobRequest> requests)
        {
            if (requests == null)
                throw new ArgumentNullException(nameof(requests));
            return SubmitBatch(requests.Take(MaximumJobs + 1).Select(job => job?.Snapshot()).ToArray());
        }

        private IReadOnlyList<CheckPrintJobResult> SubmitBatch(CheckPrintJobRequest[] jobs)
        {
            var documents = PrepareBatch(jobs, false);
            var results = new List<CheckPrintJobResult>();
            bool stopped = false;
            for (int i = 0; i < jobs.Length; i++)
            {
                var result = Execute(jobs[i], documents[i], stopped);
                results.Add(result);
                if (!result.Succeeded)
                    stopped = true;
            }
            return results.AsReadOnly();
        }

        internal const int MaximumJobs = 500;
        private const int MaximumPreparedBytes = 256 * 1024 * 1024;

        private CheckDocuments[] PrepareBatch(CheckPrintJobRequest[] jobs, bool preview)
        {
            if (jobs.Length < 1 || jobs.Length > MaximumJobs)
                throw new ArgumentException("Provide 1 to 500 jobs.");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < jobs.Length; i++)
            {
                var job = jobs[i];
                if (job == null)
                    throw new ArgumentException($"Job {i + 1} is missing.");
                job.Validate(true);
                if (!seen.Add(job.JobId))
                    throw new ArgumentException($"Job {i + 1} repeats a JobId in this batch.");
                if (!preview && !job.IsDisabled && auditStore is IPrintAuditPreflight preflight)
                    preflight.EnsureAvailable(job.JobId, job.ReprintAcknowledged);
            }

            // Freeze the rendered output before any job is registered or sent to a queue.
            var documents = new CheckDocuments[jobs.Length];
            long total = 0;
            CheckPrintJobRequest previous = null;
            byte[] template = null;
            for (int i = 0; i < jobs.Length; i++)
            {
                var job = jobs[i];
                if (!preview && job.IsDisabled)
                    continue;
                // Reuse one template snapshot for consecutive payments without caching unrelated PDFs.
                CheckDocuments pair;
                try
                {
                    if (!job.SameTemplate(previous))
                        template = job.ReadTemplate(LayoutAssetsDirectory);
                    previous = job;
                    pair = Prepare(template, job, preview);
                }
                catch (InvalidDataException e)
                {
                    throw new InvalidDataException($"Job {i+1}: {e.Message}", e);
                }
                total += pair.Check.Length + pair.Copy.Length;
                if (total > MaximumPreparedBytes)
                    throw new InvalidDataException("Prepared PDFs exceed 256 MB. Split the batch into smaller requests.");
                documents[i] = pair;
            }
            return documents;
        }

        private static CheckPrintJobRequest[] ReadConfig(string configPath)
        {
            if (string.IsNullOrWhiteSpace(configPath))
                throw new ArgumentException("A config file path is required.", nameof(configPath));
            var fullPath = Path.GetFullPath(configPath);
            using (var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                var jobs = ReadJobs(stream);
                var directory = Path.GetDirectoryName(fullPath);
                string Resolve(string path) => string.IsNullOrWhiteSpace(path) ? path : Path.GetFullPath(Path.Combine(directory, path));
                foreach (var request in jobs)
                {
                    request.TemplatePdfPath = Resolve(request.TemplatePdfPath);
                    request.TemplateLayoutPath = Resolve(request.TemplateLayoutPath);
                    request.ConfigAssetsDirectory = Path.Combine(directory, "assets");
                }
                return jobs;
            }
        }

        private CheckDocuments Prepare(byte[] template, CheckPrintJobRequest request, bool preview)
        {
            if (template.Length < 5 || template.Length > PdfLimits.MaximumTemplateBytes)
                throw new InvalidDataException("Expected a PDF template no larger than 20 MB.");
            var profile = PdfPrinterProfile.Load(profileDirectory, request, template, preview);
            TemplateGeometry geometry = null;
            var body = templateFiller is ManagedPdfTemplateFiller managed
                ? managed.Fill(template, request.MergeFields, out geometry)
                : templateFiller.Fill(template, request.MergeFields);
            return PdfCheckRenderer.Render(body, profile, request.MicrLine, preview, geometry);
        }

        private CheckPrintJobResult Execute(CheckPrintJobRequest request, CheckDocuments documents, bool stopped = false)
        {
            var copies = new List<PrintDestinationResult>();
            bool enabled = !request.IsDisabled;
            if (enabled && !stopped)
                auditStore.Register(request.JobId, request.ReprintAcknowledged);

            var check = !enabled || !request.PrintCheck
                ? new PrintDestinationResult(request.CheckPrinter, "Skipped", "Original not requested.")
                : stopped ? NotAttempted(request.CheckPrinter) : Submit(request, request.CheckPrinter, documents.Check, 0);

            // A count only ever repeats the separately rendered, MICR-free VOID document.
            if (enabled)
                for (int i = 0; i < request.RequestedCopies; i++)
                {
                    var copy = stopped ? NotAttempted(request.CopyPrinter) : Submit(request, request.CopyPrinter, documents.Copy, i + 1);
                    copies.Add(copy);
                    if (!copy.Succeeded)
                        stopped = true;
                }
            return new CheckPrintJobResult(request.JobId, check, copies, request.CopyPrinter);
        }

        private static PrintDestinationResult NotAttempted(string printer) =>
            new PrintDestinationResult(printer, "NotAttempted", "Stopped after an earlier submission problem.");

        private void RecordOutput(string id, string status, int copyNumber)
        {
            if (auditStore is IPrintOutputAudit audit)
                audit.RecordOutput(id, status, copyNumber);
            else
                auditStore.Record(id, status, 0);
        }

        private PrintDestinationResult Submit(CheckPrintJobRequest request, string printer, byte[] pdf, int copyNumber)
        {
            try
            {
                printTransport.Submit(pdf, printer);
            }
            catch (PdfPrintException exception)
            {
                var status = exception.StatusAmbiguous ? "Ambiguous" : "Failed";
                RecordOutput(request.JobId, status, copyNumber);
                return new PrintDestinationResult(printer, status, exception.Message);
            }

            RecordOutput(request.JobId, "SpoolSubmitted", copyNumber);
            return new PrintDestinationResult(printer, "SpoolSubmitted", "The Windows print service accepted the job; physical output is not confirmed.");
        }

        private static CheckPrintJobRequest[] ReadJobs(Stream stream)
        {
            if (stream == null)
                throw new ArgumentNullException(nameof(stream));
            var bytes = ReadBounded(stream, MaximumRequestBytes);
            var offset = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
            var json = new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset);
            var root = TemplateJson.Read(json);
            if (root is JObject obj && obj.GetValue(nameof(CheckPrintBatchRequest.Payments), StringComparison.OrdinalIgnoreCase) != null)
            {
                var batch = TemplateJson.Convert<CheckPrintBatchRequest>(obj);
                if (batch.Payments == null || batch.Payments.Length < 1 || batch.Payments.Length > MaximumJobs)
                    throw new InvalidDataException("Provide 1 to 500 payments.");
                return batch.Expand();
            }
            if (!(root is JArray entries)) return new[] { TemplateJson.Convert<CheckPrintJobRequest>(root) };
            if (entries.Count < 1 || entries.Count > MaximumJobs)
                throw new InvalidDataException("Provide 1 to 500 jobs.");
            return entries.Select(TemplateJson.Convert<CheckPrintJobRequest>).ToArray();
        }

        private static byte[] ReadBounded(Stream stream, int maximumBytes)
        {
            using (var output = new MemoryStream())
            {
                var buffer = new byte[81920];
                int count;
                while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (output.Length + count > maximumBytes)
                        throw new InvalidDataException("Input exceeds the configured size limit.");
                    output.Write(buffer, 0, count);
                }
                return output.ToArray();
            }
        }
    }
}

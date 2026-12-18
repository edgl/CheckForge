using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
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

        public CheckPrintJobService(string javaExecutablePath, string pdfBoxBridgeJarPath)
            : this(new PdfBoxPdfTemplateFiller(javaExecutablePath: javaExecutablePath, bridgeJarPath: pdfBoxBridgeJarPath),
                new PdfBoxPrintTransport(javaExecutablePath: javaExecutablePath, bridgeJarPath: pdfBoxBridgeJarPath),
                DefaultAudit())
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
            return Execute(request, request.IsDisabled ? null : Prepare(request.ReadTemplate(), request, false));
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
                Prepare(ReadBounded(templatePdf, PdfBoxPdfTemplateFiller.MaximumTemplateBytes), request, false));
        }

        public CheckPrintJobResult ProcessConfigFile(string configPath) => Print(One(ReadConfig(configPath)));

        public CheckPrintJobResult ProcessRequest(Stream requestStream) => Print(One(ReadJobs(requestStream)));

        public CheckDocuments PreviewConfigFile(string configPath)
        {
            var request = One(ReadConfig(configPath));
            request.Validate(true);
            return Prepare(request.ReadTemplate(), request, true);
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
                if (previous == null || job.TemplatePdfPath != previous.TemplatePdfPath ||
                    job.TemplatePdfBase64 != previous.TemplatePdfBase64)
                    template = job.ReadTemplate();
                previous = job;
                var pair = Prepare(template, job, preview);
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
                foreach (var request in jobs)
                    if (!string.IsNullOrWhiteSpace(request.TemplatePdfPath) && !Path.IsPathRooted(request.TemplatePdfPath))
                        request.TemplatePdfPath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(fullPath), request.TemplatePdfPath));
                return jobs;
            }
        }

        private CheckDocuments Prepare(byte[] template, CheckPrintJobRequest request, bool preview)
        {
            if (template.Length < 5 || template.Length > PdfBoxPdfTemplateFiller.MaximumTemplateBytes)
                throw new InvalidDataException("Expected a PDF template no larger than 20 MB.");
            var profile = PdfPrinterProfile.Load(profileDirectory, request, template, preview);
            var body = templateFiller.Fill(template, request.MergeFields);
            return PdfCheckRenderer.Render(body, profile, request.MicrLine, preview);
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
            var serializer = new JavaScriptSerializer { MaxJsonLength = MaximumRequestBytes };
            var root = serializer.DeserializeObject(json);
            if (root is IDictionary<string, object> batch &&
                batch.Keys.Contains(nameof(CheckPrintBatchRequest.Payments), StringComparer.OrdinalIgnoreCase))
            {
                ValidateJson<CheckPrintBatchRequest>(batch, "Batch");
                return serializer.ConvertToType<CheckPrintBatchRequest>(batch).Expand();
            }

            var entries = root as object[] ?? new[] { root };
            ValidateRows<CheckPrintJobRequest>(entries);
            return entries.Select(serializer.ConvertToType<CheckPrintJobRequest>).ToArray();
        }

        private static void ValidateRows<T>(object[] entries)
        {
            if (entries == null || entries.Length < 1 || entries.Length > MaximumJobs)
                throw new InvalidDataException("Provide 1 to 500 jobs.");
            for (int i = 0; i < entries.Length; i++)
                ValidateJson<T>(entries[i] as IDictionary<string, object>, $"Job {i + 1}");
        }

        // Reject misspelled controls and coercions that could otherwise enable printing.
        private static void ValidateJson<T>(IDictionary<string, object> entry, string label)
        {
            if (entry == null)
                throw new InvalidDataException($"{label} must be a JSON object.");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in entry)
            {
                const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
                var type = typeof(T).GetProperty(field.Key, flags)?.PropertyType;
                if (type == null || !seen.Add(field.Key))
                    throw new InvalidDataException($"{label} has an unknown or repeated property.");
                if (type == typeof(CheckPayment[]))
                    ValidateRows<CheckPayment>(field.Value as object[]);
                if ((type == typeof(bool) && !(field.Value is bool)) ||
                    (type == typeof(int) && !(field.Value is int)) ||
                    (type == typeof(int?) && field.Value != null && !(field.Value is int)))
                    throw new InvalidDataException($"{label} has an invalid switch or copy count.");
            }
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

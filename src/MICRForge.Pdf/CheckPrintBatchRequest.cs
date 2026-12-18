using System;
using System.Collections.Generic;

namespace MICRForge.Pdf
{
    /// <summary>Shared template, printer queues and output limits for one group of payments.</summary>
    public sealed class CheckPrintBatchRequest
    {
        public string TemplatePdfPath { get; set; }
        public string TemplatePdfBase64 { get; set; }
        public string TemplateLayoutPath { get; set; }
        public TemplateDefinition TemplateLayout { get; set; }
        public string CheckPrinter { get; set; }
        public string CopyPrinter { get; set; }
        public string ProfileId { get; set; }
        public bool PrintEnabled { get; set; } = true;
        public bool PrintCheck { get; set; } = true;
        public bool PrintCopies { get; set; } = true;
        public int CopyCount { get; set; } = 1;
        public IDictionary<string, string> CommonFields { get; set; } = new Dictionary<string, string>();
        public CheckPayment[] Payments { get; set; }

        internal CheckPrintJobRequest[] Expand()
        {
            if (Payments == null || Payments.Length < 1 || Payments.Length > CheckPrintJobService.MaximumJobs)
                throw new ArgumentException("Provide 1 to 500 payments.");
            CheckPrintJobRequest.ValidateCopyCount(CopyCount);
            var jobs = new CheckPrintJobRequest[Payments.Length];
            for (int i = 0; i < jobs.Length; i++)
            {
                var payment = Payments[i];
                if (payment?.MergeFields == null || payment.MergeFields.Count == 0)
                    throw new ArgumentException($"Payment {i + 1} requires its own merge fields.");

                var fields = CommonFields == null
                    ? new Dictionary<string, string>(StringComparer.Ordinal)
                    : new Dictionary<string, string>(CommonFields, StringComparer.Ordinal);
                foreach (var field in payment.MergeFields)
                    fields[field.Key] = field.Value;

                // A payment can opt out of a batch output, never re-enable a disabled one.
                jobs[i] = new CheckPrintJobRequest
                {
                    TemplatePdfPath = TemplatePdfPath,
                    TemplatePdfBase64 = TemplatePdfBase64,
                    TemplateLayoutPath = TemplateLayoutPath,
                    TemplateLayout = TemplateLayout,
                    CheckPrinter = CheckPrinter,
                    CopyPrinter = payment.CopyPrinter ?? CopyPrinter,
                    ProfileId = ProfileId,
                    PrintEnabled = PrintEnabled && payment.PrintEnabled,
                    PrintCheck = PrintCheck && payment.PrintCheck,
                    PrintCopies = PrintCopies && payment.PrintCopies,
                    CopyCount = payment.CopyCount ?? CopyCount,
                    JobId = payment.JobId,
                    ReprintAcknowledged = payment.ReprintAcknowledged,
                    MicrLine = payment.MicrLine,
                    MergeFields = fields
                };
            }
            return jobs;
        }
    }

    /// <summary>One payment. Keep its unique audit ID and MICR line outside the printable merge fields.</summary>
    public sealed class CheckPayment
    {
        public string JobId { get; set; }
        public string MicrLine { get; set; }
        public bool ReprintAcknowledged { get; set; }
        public bool PrintEnabled { get; set; } = true;
        public bool PrintCheck { get; set; } = true;
        public bool PrintCopies { get; set; } = true;
        public string CopyPrinter { get; set; }
        public int? CopyCount { get; set; }
        public IDictionary<string, string> MergeFields { get; set; } = new Dictionary<string, string>();
    }
}

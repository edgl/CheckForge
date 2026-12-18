using System;
using System.Collections.Generic;
using System.IO;

namespace MICRForge.Pdf
{
    public sealed class CheckPrintJobRequest
    {
        public string TemplatePdfPath { get; set; }
        public string TemplatePdfBase64 { get; set; }
        public string TemplateLayoutPath { get; set; }
        public TemplateDefinition TemplateLayout { get; set; }
        public string CheckPrinter { get; set; }
        public string CopyPrinter { get; set; }
        public bool PrintEnabled { get; set; } = true;
        public bool PrintCheck { get; set; } = true;
        public bool PrintCopies { get; set; } = true;
        public int CopyCount { get; set; } = 1;
        public const int MaximumCopies = 99;

        internal int RequestedCopies => PrintCopies ? CopyCount : 0;
        internal bool IsDisabled => !PrintEnabled || (!PrintCheck && RequestedCopies == 0);

        public string ProfileId { get; set; }
        public string MicrLine { get; set; }
        public string JobId { get; set; }
        public bool ReprintAcknowledged { get; set; }
        public IDictionary<string, string> MergeFields { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);

        internal CheckPrintJobRequest Snapshot()
        {
            var job = (CheckPrintJobRequest)MemberwiseClone();
            if (MergeFields != null)
                job.MergeFields = new Dictionary<string, string>(MergeFields, StringComparer.Ordinal);
            return job;
        }

        internal static void ValidateCopyCount(int count)
        {
            if (count < 0 || count > MaximumCopies)
                throw new ArgumentException($"CopyCount must be between 0 and {MaximumCopies}.");
        }

        internal void Validate(bool templateRequired)
        {
            int supplied = (TemplatePdfPath == null ? 0 : 1) + (TemplatePdfBase64 == null ? 0 : 1)
                + (TemplateLayoutPath == null ? 0 : 1) + (TemplateLayout == null ? 0 : 1);
            if (supplied != (templateRequired ? 1 : 0) ||
                TemplatePdfPath != null && string.IsNullOrWhiteSpace(TemplatePdfPath) ||
                TemplateLayoutPath != null && string.IsNullOrWhiteSpace(TemplateLayoutPath) ||
                TemplatePdfBase64 != null && string.IsNullOrWhiteSpace(TemplatePdfBase64))
                throw new ArgumentException("Supply exactly one PDF or layout source, including any streamed PDF.");
            ValidateCopyCount(CopyCount);
            if (PrintEnabled && PrintCheck && string.IsNullOrWhiteSpace(CheckPrinter))
                throw new ArgumentException("The check printer is required.", nameof(CheckPrinter));
            if (PrintEnabled && RequestedCopies > 0 && string.IsNullOrWhiteSpace(CopyPrinter))
                throw new ArgumentException("The copy printer is required.", nameof(CopyPrinter));
            var controlCharacters = new[] { (char)13, (char)10, (char)0 };
            if (CheckPrinter?.IndexOfAny(controlCharacters) >= 0 || CopyPrinter?.IndexOfAny(controlCharacters) >= 0)
                throw new ArgumentException("Printer names must not contain control characters.");
            if (string.IsNullOrWhiteSpace(JobId) || JobId.Length > 128 || JobId.IndexOfAny(new[] { (char)9, (char)10, (char)13 }) >= 0)
                throw new ArgumentException("A unique job ID is required.", nameof(JobId));
            if (MergeFields == null || MergeFields.Count == 0)
                throw new ArgumentException("At least one merge field is required.", nameof(MergeFields));
            if (MergeFields.Count > 1000)
                throw new ArgumentException("No more than 1,000 merge fields are allowed.", nameof(MergeFields));
            var totalValueCharacters = 0L;
            foreach (var field in MergeFields)
            {
                if (string.Equals(field.Key?.Trim(), "MicrLine", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Use the top-level MicrLine and ProfileId. MICR cannot be merged into the shared body.");
                if (string.IsNullOrWhiteSpace(field.Key) || field.Key.Length > 256 || field.Key.IndexOfAny(controlCharacters) >= 0)
                    throw new ArgumentException("Merge field names must be non-empty and contain no control characters.", nameof(MergeFields));
                if (field.Value == null || field.Value.Length > 16384 || field.Value.IndexOf((char)0) >= 0)
                    throw new ArgumentException("Merge field values must be non-null, contain no null characters, and be no longer than 16,384 characters.", nameof(MergeFields));
                totalValueCharacters += field.Value.Length;
            }
            if (totalValueCharacters > 5 * 1024 * 1024)
                throw new ArgumentException("Combined merge field values must be no larger than 5 MB.", nameof(MergeFields));
        }

        internal string ConfigAssetsDirectory { get; set; }

        internal bool SameTemplate(CheckPrintJobRequest other) =>
            other != null && TemplatePdfPath == other.TemplatePdfPath && TemplatePdfBase64 == other.TemplatePdfBase64 &&
            TemplateLayoutPath == other.TemplateLayoutPath && TemplateLayout == other.TemplateLayout &&
            ConfigAssetsDirectory == other.ConfigAssetsDirectory;

        internal byte[] ReadTemplate(string assetsDirectory)
        {
            if (TemplateLayout != null)
                return PdfTemplateGenerator.Generate(TemplateLayout, ConfigAssetsDirectory ?? assetsDirectory).Pdf;
            if (TemplateLayoutPath != null)
                return PdfTemplateGenerator.GenerateFile(TemplateLayoutPath).Pdf;
            if (!string.IsNullOrWhiteSpace(TemplatePdfBase64))
            {
                try
                {
                    return Convert.FromBase64String(TemplatePdfBase64);
                }
                catch (FormatException exception)
                {
                    throw new InvalidDataException("The base64 PDF template is invalid.", exception);
                }
            }

            var file = new FileInfo(TemplatePdfPath);
            if (!file.Exists || file.Length <= 0 || file.Length > PdfLimits.MaximumTemplateBytes)
                throw new InvalidDataException("The PDF template must exist and be no larger than 20 MB.");
            return File.ReadAllBytes(file.FullName);
        }
    }
}

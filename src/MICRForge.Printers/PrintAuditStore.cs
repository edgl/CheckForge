using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MICRForge.Printers
{
    public interface IPrintAuditStore
    {
        void Register(string jobId, bool reprintAcknowledged);
        void Record(string jobId, string status, uint spoolerJobId);
    }

    public interface IPrintAuditPreflight
    {
        void EnsureAvailable(string jobId, bool reprintAcknowledged);
    }

    public interface IPrintOutputAudit
    {
        void RecordOutput(string jobId, string status, int copyNumber);
    }

    public sealed class FilePrintAuditStore : IPrintAuditStore, IPrintAuditPreflight, IPrintOutputAudit
    {
        private readonly string directory;

        public FilePrintAuditStore(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
                throw new ArgumentException("Audit directory is required.", nameof(directory));
            this.directory = Path.GetFullPath(directory);
        }

        // Read-only batch preflight. Register still reserves each ID atomically before submission.
        public void EnsureAvailable(string jobId, bool reprintAcknowledged)
        {
            ValidateJobId(jobId);
            if (!reprintAcknowledged && File.Exists(GetPath(jobId)))
                throw new InvalidOperationException("This job ID already has a spool attempt; explicit reprint acknowledgment is required.");
        }

        public void Register(string jobId, bool reprintAcknowledged)
        {
            ValidateJobId(jobId);
            Directory.CreateDirectory(directory);
            var path = GetPath(jobId);
            var entry = Hash(jobId) + "\tPending\t" + DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture) + Environment.NewLine;
            try
            {
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                    writer.Write(entry);
            }
            catch (IOException)
            {
                if (!File.Exists(path))
                    throw;
                if (!reprintAcknowledged)
                    throw new InvalidOperationException("This job ID already has a spool attempt; explicit reprint acknowledgment is required.");
                Append(path, Hash(jobId) + "\tReprintAcknowledged\t" + DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture) + Environment.NewLine);
            }
        }

        public void Record(string jobId, string status, uint spoolerJobId) =>
            RecordEntry(jobId, status, spoolerJobId, "");

        public void RecordOutput(string jobId, string status, int copyNumber) =>
            RecordEntry(jobId, status, 0, copyNumber == 0 ? "\tOriginal" : "\tVoidCopy-" + copyNumber);

        private void RecordEntry(string jobId, string status, uint spoolerJobId, string output)
        {
            ValidateJobId(jobId);
            if (status != "SpoolSubmitted" && status != "Failed" && status != "Ambiguous")
                throw new ArgumentException("Unsupported audit status.", nameof(status));
            var path = GetPath(jobId);
            if (!File.Exists(path))
                throw new InvalidOperationException("The job ID was not registered before submission.");
            Append(path, Hash(jobId) + "\t" + status + "\t" + spoolerJobId.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\t" + DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture) + output + Environment.NewLine);
        }

        private string GetPath(string jobId)
        {
            return Path.Combine(directory, Hash(jobId) + ".audit");
        }

        private static void Append(string path, string value)
        {
            using (var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                writer.Write(value);
        }

        private static void ValidateJobId(string jobId)
        {
            if (string.IsNullOrWhiteSpace(jobId) || jobId.Length > 128 || jobId.IndexOfAny(new[] { '\r', '\n', '\t' }) >= 0)
                throw new ArgumentException("A job ID of 1-128 non-control characters is required.", nameof(jobId));
        }

        private static string Hash(string jobId)
        {
            using (var sha256 = SHA256.Create())
            {
                var hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(jobId));
                var result = new StringBuilder(hash.Length * 2);
                foreach (var value in hash)
                    result.Append(value.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                return result.ToString();
            }
        }
    }
}

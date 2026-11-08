using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using MICRForge.Core;

namespace MICRForge.Printers
{
    public sealed class PrintSubmissionException : Exception
    {
        public PrintSubmissionException(string message, bool statusAmbiguous, uint jobId, Exception innerException = null)
            : base(message, innerException)
        {
            StatusAmbiguous = statusAmbiguous;
            JobId = jobId;
        }

        public bool StatusAmbiguous { get; private set; }
        public uint JobId { get; private set; }
    }

    public interface IPrintTransport
    {
        PrintSubmissionResult Submit(string printerQueue, string documentName, byte[] pcl);
    }

    public interface IRawSpoolerApi
    {
        bool OpenPrinter(string printerName, out IntPtr printer);
        uint StartDocPrinter(IntPtr printer, string documentName);
        bool StartPagePrinter(IntPtr printer);
        bool WritePrinter(IntPtr printer, byte[] data, out int bytesWritten);
        bool EndPagePrinter(IntPtr printer);
        bool EndDocPrinter(IntPtr printer);
        bool AbortPrinter(IntPtr printer);
        bool ClosePrinter(IntPtr printer);
        int LastError { get; }
    }

    public sealed class RawPrintService : IPrintService
    {
        private const int MaximumPclBytes = 100 * 1024 * 1024;
        private readonly IPrintTransport transport;
        private readonly IPrintAuditStore auditStore;

        public RawPrintService(IPrintTransport transport) : this(transport,
            new FilePrintAuditStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MICRForge", "print-audit")))
        {
        }

        public RawPrintService(IPrintTransport transport, IPrintAuditStore auditStore)
        {
            this.transport = transport ?? throw new ArgumentNullException(nameof(transport));
            this.auditStore = auditStore ?? throw new ArgumentNullException(nameof(auditStore));
        }

        public PrintSubmissionResult Print(byte[] pcl, PrinterProfile profile, string printerQueue, string jobId, bool reprintAcknowledged)
        {
            if (pcl == null || pcl.Length < 2 || pcl.Length > MaximumPclBytes || pcl[0] != 0x1b || pcl[1] != (byte)'E')
                throw new ArgumentException("Input must be a complete MICRForge PCL job no larger than 100 MB.", nameof(pcl));
            if (profile == null)
                throw new ArgumentNullException(nameof(profile));
            profile.Validate();
            if (!profile.ApprovedForProduction)
                throw new InvalidOperationException("RAW printing requires an explicitly approved production printer profile.");
            if (string.IsNullOrWhiteSpace(profile.PrinterQueueName) || string.IsNullOrWhiteSpace(printerQueue) ||
                !string.Equals(profile.PrinterQueueName, printerQueue, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The selected queue must exactly match the approved printer profile.");
            auditStore.Register(jobId, reprintAcknowledged);
            try
            {
                var result = transport.Submit(printerQueue, "MICRForge check job", pcl);
                try
                {
                    auditStore.Record(jobId, "SpoolSubmitted", result.JobId);
                }
                catch (Exception exception)
                {
                    throw new PrintSubmissionException("Job was submitted but audit recording failed; status is ambiguous and the job must not be retried", true, result.JobId, exception);
                }
                return result;
            }
            catch (PrintSubmissionException exception)
            {
                try
                {
                    auditStore.Record(jobId, exception.StatusAmbiguous ? "Ambiguous" : "Failed", exception.JobId);
                }
                catch (Exception auditException)
                {
                    throw new PrintSubmissionException("Spooler operation and audit recording failed; status is ambiguous and the job must not be retried", true, exception.JobId, auditException);
                }
                throw;
            }
            catch (Exception exception)
            {
                try
                {
                    auditStore.Record(jobId, "Failed", 0);
                }
                catch (Exception auditException)
                {
                    throw new PrintSubmissionException("Spooler operation and audit recording failed; status is ambiguous and the job must not be retried", true, 0, auditException);
                }
                throw new PrintSubmissionException("RAW spooler operation failed", false, 0, exception);
            }
        }
    }

    public sealed class WindowsRawPrintTransport : IPrintTransport
    {
        private const int ChunkSize = 64 * 1024;
        private readonly IRawSpoolerApi api;

        public WindowsRawPrintTransport() : this(new WindowsSpoolerApi())
        {
        }

        public WindowsRawPrintTransport(IRawSpoolerApi api)
        {
            this.api = api ?? throw new ArgumentNullException(nameof(api));
        }

        public PrintSubmissionResult Submit(string printerQueue, string documentName, byte[] pcl)
        {
            if (string.IsNullOrWhiteSpace(printerQueue))
                throw new ArgumentException("Printer queue is required.", nameof(printerQueue));
            if (pcl == null || pcl.Length == 0)
                throw new ArgumentException("PCL data is required.", nameof(pcl));

            IntPtr printer;
            if (!api.OpenPrinter(printerQueue, out printer))
                throw Failure("OpenPrinter failed", false, 0);

            uint jobId = 0;
            var documentStarted = false;
            var endDocumentAttempted = false;
            var submitted = false;
            PrintSubmissionException failure = null;
            try
            {
                jobId = api.StartDocPrinter(printer, documentName);
                if (jobId == 0)
                    throw Failure("StartDocPrinter failed", false, 0);
                documentStarted = true;
                if (!api.StartPagePrinter(printer))
                    throw Failure("StartPagePrinter failed", false, jobId);

                var offset = 0;
                while (offset < pcl.Length)
                {
                    var count = Math.Min(ChunkSize, pcl.Length - offset);
                    var chunk = new byte[count];
                    Buffer.BlockCopy(pcl, offset, chunk, 0, count);
                    int written;
                    if (!api.WritePrinter(printer, chunk, out written))
                        throw Failure("WritePrinter failed", false, jobId);
                    if (written <= 0 || written > count)
                        throw new PrintSubmissionException("WritePrinter returned an invalid byte count.", false, jobId);
                    offset += written;
                    if (written < count)
                    {
                        var remainder = new byte[count - written];
                        Buffer.BlockCopy(chunk, written, remainder, 0, remainder.Length);
                        var remainingOffset = offset;
                        while (remainder.Length > 0)
                        {
                            int partial;
                            if (!api.WritePrinter(printer, remainder, out partial))
                                throw Failure("WritePrinter failed during a partial write", false, jobId);
                            if (partial <= 0 || partial > remainder.Length)
                                throw new PrintSubmissionException("WritePrinter returned an invalid byte count.", false, jobId);
                            remainingOffset += partial;
                            var next = new byte[remainder.Length - partial];
                            Buffer.BlockCopy(remainder, partial, next, 0, next.Length);
                            remainder = next;
                        }
                        offset = remainingOffset;
                    }
                }

                if (!api.EndPagePrinter(printer))
                    throw Failure("EndPagePrinter failed", false, jobId);
                endDocumentAttempted = true;
                if (!api.EndDocPrinter(printer))
                    throw Failure("EndDocPrinter failed; spooler acceptance is ambiguous and the job will not be retried", true, jobId);
                documentStarted = false;
                submitted = true;
            }
            catch (PrintSubmissionException exception)
            {
                failure = exception;
            }
            catch (Exception exception)
            {
                failure = new PrintSubmissionException("RAW spooler operation failed", endDocumentAttempted, jobId, exception);
            }

            if (documentStarted && !endDocumentAttempted)
            {
                if (!api.AbortPrinter(printer) && failure != null && !failure.StatusAmbiguous)
                    failure = new PrintSubmissionException(failure.Message + "; abort status is ambiguous", true, jobId, failure);
            }

            if (!api.ClosePrinter(printer))
            {
                var closeError = Failure("ClosePrinter failed", submitted || endDocumentAttempted, jobId);
                if (failure == null)
                    failure = closeError;
            }

            if (failure != null)
                throw failure;
            return new PrintSubmissionResult(jobId);
        }

        private PrintSubmissionException Failure(string operation, bool ambiguous, uint jobId)
        {
            var error = new Win32Exception(api.LastError);
            return new PrintSubmissionException(operation + ": " + error.Message, ambiguous, jobId, error);
        }

        private sealed class WindowsSpoolerApi : IRawSpoolerApi
        {
            private const int DocumentInfoLevel = 1;

            public int LastError { get { return Marshal.GetLastWin32Error(); } }

            public bool OpenPrinter(string printerName, out IntPtr printer)
            {
                return NativeOpenPrinter(printerName, out printer, IntPtr.Zero);
            }

            public uint StartDocPrinter(IntPtr printer, string documentName)
            {
                var info = new DocInfo1 { DocumentName = documentName, DataType = "RAW" };
                return NativeStartDocPrinter(printer, DocumentInfoLevel, ref info);
            }

            public bool StartPagePrinter(IntPtr printer) { return NativeStartPagePrinter(printer); }
            public bool WritePrinter(IntPtr printer, byte[] data, out int bytesWritten) { return NativeWritePrinter(printer, data, data.Length, out bytesWritten); }
            public bool EndPagePrinter(IntPtr printer) { return NativeEndPagePrinter(printer); }
            public bool EndDocPrinter(IntPtr printer) { return NativeEndDocPrinter(printer); }
            public bool AbortPrinter(IntPtr printer) { return NativeAbortPrinter(printer); }
            public bool ClosePrinter(IntPtr printer) { return NativeClosePrinter(printer); }

            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            private struct DocInfo1
            {
                [MarshalAs(UnmanagedType.LPWStr)] public string DocumentName;
                [MarshalAs(UnmanagedType.LPWStr)] public string OutputFile;
                [MarshalAs(UnmanagedType.LPWStr)] public string DataType;
            }

            [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool NativeOpenPrinter(string printerName, out IntPtr printer, IntPtr defaults);

            [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
            private static extern uint NativeStartDocPrinter(IntPtr printer, int level, ref DocInfo1 documentInfo);

            [DllImport("winspool.drv", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool NativeStartPagePrinter(IntPtr printer);

            [DllImport("winspool.drv", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool NativeWritePrinter(IntPtr printer, byte[] data, int count, out int written);

            [DllImport("winspool.drv", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool NativeEndPagePrinter(IntPtr printer);

            [DllImport("winspool.drv", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool NativeEndDocPrinter(IntPtr printer);

            [DllImport("winspool.drv", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool NativeAbortPrinter(IntPtr printer);

            [DllImport("winspool.drv", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            private static extern bool NativeClosePrinter(IntPtr printer);
        }
    }
}

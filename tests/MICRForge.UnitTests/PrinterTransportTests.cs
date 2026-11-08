using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using MICRForge.Core;
using MICRForge.Printers;
using Xunit;

namespace MICRForge.UnitTests
{
    public sealed class PrinterTransportTests
    {
        [Fact]
        public void WritesPartialChunksUntilCompleteWithoutResubmittingJob()
        {
            var api = new FakeSpoolerApi { MaximumWrite = 3 };
            var transport = new WindowsRawPrintTransport(api);
            var data = new byte[] { 0x1b, (byte)'E', 1, 2, 3, 4, 5, 6 };

            var result = transport.Submit("approved queue", "job", data);

            Assert.True(result.SpoolSubmitted);
            Assert.Equal(17u, result.JobId);
            Assert.Equal(data, api.Written.ToArray());
            Assert.Equal(1, api.StartDocCount);
            Assert.Equal(1, api.EndDocCount);
            Assert.Equal(0, api.AbortCount);
            Assert.Equal(1, api.CloseCount);
        }

        [Fact]
        public void AbortsOnWriteFailureAndDoesNotRetryJob()
        {
            var api = new FakeSpoolerApi { MaximumWrite = 2, FailAfterSuccessfulWrites = 1 };
            var transport = new WindowsRawPrintTransport(api);
            var data = new byte[] { 0x1b, (byte)'E', 1, 2, 3, 4 };

            var error = Assert.Throws<PrintSubmissionException>(() => transport.Submit("queue", "job", data));

            Assert.False(error.StatusAmbiguous);
            Assert.Equal(1, api.StartDocCount);
            Assert.Equal(1, api.AbortCount);
            Assert.Equal(1, api.CloseCount);
        }

        [Fact]
        public void ProductionPrintRequiresApprovedMatchingProfile()
        {
            var transport = new CountingTransport();
            var service = new RawPrintService(transport);
            var data = new byte[] { 0x1b, (byte)'E', 1 };
            var profile = new PrinterProfile { Id = "dev", PrinterQueueName = "queue" };

            Assert.Throws<InvalidOperationException>(() => service.Print(data, profile, "queue", "job-1", false));
            profile.ApprovedForProduction = true;
            Assert.Throws<InvalidOperationException>(() => service.Print(data, profile, "other queue", "job-1", false));
            Assert.Equal(0, transport.CallCount);
        }

        [Fact]
        public void AuditStoreBlocksDuplicateJobIdUnlessReprintIsAcknowledged()
        {
            var directory = Path.Combine(Path.GetTempPath(), "MICRForge-Audit-" + Guid.NewGuid().ToString("N"));
            try
            {
                var transport = new CountingTransport();
                var service = new RawPrintService(transport, new FilePrintAuditStore(directory));
                var profile = new PrinterProfile { Id = "approved", PrinterQueueName = "queue", ApprovedForProduction = true };
                var data = new byte[] { 0x1b, (byte)'E', 1 };

                service.Print(data, profile, "queue", "job-42", false);
                Assert.Throws<InvalidOperationException>(() => service.Print(data, profile, "queue", "job-42", false));
                Assert.Equal(1, transport.CallCount);
                service.Print(data, profile, "queue", "job-42", true);
                Assert.Equal(2, transport.CallCount);
            }
            finally
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void AmbiguousSpoolerAttemptIsRecordedAndNotAutomaticallyRetried()
        {
            var directory = Path.Combine(Path.GetTempPath(), "MICRForge-Audit-" + Guid.NewGuid().ToString("N"));
            try
            {
                var transport = new FailingTransport();
                var service = new RawPrintService(transport, new FilePrintAuditStore(directory));
                var profile = new PrinterProfile { Id = "approved", PrinterQueueName = "queue", ApprovedForProduction = true };
                var data = new byte[] { 0x1b, (byte)'E', 1 };

                var error = Assert.Throws<PrintSubmissionException>(() => service.Print(data, profile, "queue", "job-ambiguous", false));
                Assert.True(error.StatusAmbiguous);
                Assert.Throws<InvalidOperationException>(() => service.Print(data, profile, "queue", "job-ambiguous", false));
                Assert.Equal(1, transport.CallCount);
            }
            finally
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            }
        }

        private sealed class CountingTransport : IPrintTransport
        {
            public int CallCount { get; private set; }
            public PrintSubmissionResult Submit(string printerQueue, string documentName, byte[] pcl)
            {
                CallCount++;
                return new PrintSubmissionResult(1);
            }
        }

        private sealed class FailingTransport : IPrintTransport
        {
            public int CallCount { get; private set; }
            public PrintSubmissionResult Submit(string printerQueue, string documentName, byte[] pcl)
            {
                CallCount++;
                throw new PrintSubmissionException("unknown", true, 44);
            }
        }

        private sealed class FakeSpoolerApi : IRawSpoolerApi
        {
            public readonly MemoryStream Written = new MemoryStream();
            public int MaximumWrite = int.MaxValue;
            public int FailAfterSuccessfulWrites = int.MaxValue;
            public int SuccessfulWrites;
            public int StartDocCount;
            public int EndDocCount;
            public int AbortCount;
            public int CloseCount;
            public int LastError { get { return 5; } }

            public bool OpenPrinter(string printerName, out IntPtr printer) { printer = new IntPtr(1); return true; }
            public uint StartDocPrinter(IntPtr printer, string documentName) { StartDocCount++; return 17; }
            public bool StartPagePrinter(IntPtr printer) { return true; }
            public bool WritePrinter(IntPtr printer, byte[] data, out int bytesWritten)
            {
                if (SuccessfulWrites >= FailAfterSuccessfulWrites)
                {
                    bytesWritten = 0;
                    return false;
                }
                bytesWritten = Math.Min(MaximumWrite, data.Length);
                Written.Write(data, 0, bytesWritten);
                SuccessfulWrites++;
                return true;
            }
            public bool EndPagePrinter(IntPtr printer) { return true; }
            public bool EndDocPrinter(IntPtr printer) { EndDocCount++; return true; }
            public bool AbortPrinter(IntPtr printer) { AbortCount++; return true; }
            public bool ClosePrinter(IntPtr printer) { CloseCount++; return true; }
        }
    }
}

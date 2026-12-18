using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace MICRForge.Pdf
{
    public sealed class ExternalProcessResult
    {
        public ExternalProcessResult(int exitCode, string standardOutput, string standardError)
        {
            ExitCode = exitCode;
            StandardOutput = standardOutput ?? string.Empty;
            StandardError = standardError ?? string.Empty;
        }

        public int ExitCode { get; private set; }
        public string StandardOutput { get; private set; }
        public string StandardError { get; private set; }
    }

    public sealed class ExternalProcessException : Exception
    {
        public ExternalProcessException(string message, bool timedOut, Exception innerException = null)
            : base(message, innerException)
        {
            TimedOut = timedOut;
        }

        public bool TimedOut { get; private set; }
    }

    public interface IExternalProcessRunner
    {
        ExternalProcessResult Run(string executablePath, string arguments, TimeSpan timeout);
    }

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

    public sealed class PdfBoxPrintTransport : IPdfPrintTransport
    {
        private readonly PdfBoxBridgeProcess bridge;

        public PdfBoxPrintTransport(IExternalProcessRunner processRunner = null, TimeSpan? timeout = null,
            string javaExecutablePath = null, string bridgeJarPath = null)
        {
            bridge = new PdfBoxBridgeProcess(processRunner, timeout ?? TimeSpan.FromMinutes(2), javaExecutablePath, bridgeJarPath);
        }

        public void Submit(byte[] pdf, string printerName)
        {
            if (pdf == null || pdf.Length < 5 || pdf.Length > PdfBoxPdfTemplateFiller.MaximumOutputBytes)
                throw new ArgumentException("A filled PDF no larger than 40 MB is required.", nameof(pdf));
            if (Encoding.ASCII.GetString(pdf, 0, 5) != "%PDF-")
                throw new ArgumentException("A valid PDF document is required.", nameof(pdf));
            if (string.IsNullOrWhiteSpace(printerName) || printerName.IndexOfAny(new[] { (char)13, (char)10, (char)0 }) >= 0)
                throw new ArgumentException("A valid printer name is required.", nameof(printerName));

            var path = Path.Combine(Path.GetTempPath(), "MICRForge-" + Guid.NewGuid().ToString("N") + ".pdf");
            try
            {
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    stream.Write(pdf, 0, pdf.Length);

                ExternalProcessResult result;
                try
                {
                    result = bridge.Run("print", WindowsCommandLine.QuoteArgument(path) + " " + WindowsCommandLine.QuoteArgument(printerName));
                }
                catch (ExternalProcessException exception)
                {
                    throw new PdfPrintException(exception.TimedOut
                        ? "PDFBox print timed out; spooler acceptance is unknown."
                        : "Unable to start the bundled PDFBox runtime; no print submission was made.", exception.TimedOut, exception);
                }
                if (result.ExitCode == 26)
                    throw new PdfPrintException("The requested printer queue was not found; no print submission was made.", false);
                if (result.ExitCode == 27)
                    throw new PdfPrintException("The printer does not report simplex support; no print submission was made.", false);
                if (result.ExitCode != 0)
                {
                    var definitelyNotSubmitted = result.ExitCode == 20 || result.ExitCode == 21;
                    throw new PdfPrintException("PDFBox reported a print failure; spooler acceptance is unknown.", !definitelyNotSubmitted);
                }
            }
            finally
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
        }
    }

    public sealed class WindowsExternalProcessRunner : IExternalProcessRunner
    {
        public ExternalProcessResult Run(string executablePath, string arguments, TimeSpan timeout)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                Arguments = arguments,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = new UTF8Encoding(false),
                StandardErrorEncoding = new UTF8Encoding(false)
            };

            Process process;
            try
            {
                process = Process.Start(startInfo);
            }
            catch (Exception exception) when (exception is InvalidOperationException || exception is System.ComponentModel.Win32Exception)
            {
                throw new ExternalProcessException("Unable to start the configured external application.", false, exception);
            }
            if (process == null)
                throw new ExternalProcessException("Unable to start the configured external application.", false);

            using (process)
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit((int)Math.Min(int.MaxValue, timeout.TotalMilliseconds)))
                {
                    try
                    {
                        process.Kill();
                        process.WaitForExit();
                        Task.WaitAll(output, error);
                    }
                    catch (System.ComponentModel.Win32Exception exception)
                    {
                        throw new ExternalProcessException("The external application timed out and could not be stopped.", true, exception);
                    }
                    throw new ExternalProcessException("The external application timed out.", true);
                }
                Task.WaitAll(output, error);
                return new ExternalProcessResult(process.ExitCode, output.Result, error.Result);
            }
        }
    }

    internal static class WindowsCommandLine
    {
        public static string QuoteArgument(string value)
        {
            var result = new StringBuilder(value.Length + 2);
            result.Append('"');
            var backslashes = 0;
            foreach (var character in value)
            {
                if (character == '\\')
                {
                    backslashes++;
                    continue;
                }
                if (character == '"')
                {
                    result.Append('\\', backslashes * 2 + 1);
                    result.Append('"');
                    backslashes = 0;
                    continue;
                }
                result.Append('\\', backslashes);
                result.Append(character);
                backslashes = 0;
            }
            result.Append('\\', backslashes * 2);
            result.Append('"');
            return result.ToString();
        }
    }
}

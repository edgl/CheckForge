using System;
using System.IO;

namespace MICRForge.Pdf
{
    internal sealed class PdfBoxBridgeProcess
    {
        private readonly IExternalProcessRunner processRunner;
        private readonly string javaExecutablePath;
        private readonly string bridgeJarPath;
        private readonly TimeSpan timeout;

        public PdfBoxBridgeProcess(IExternalProcessRunner processRunner, TimeSpan timeout, string javaExecutablePath, string bridgeJarPath)
        {
            this.processRunner = processRunner ?? new WindowsExternalProcessRunner();
            this.timeout = timeout;
            this.javaExecutablePath = string.IsNullOrWhiteSpace(javaExecutablePath)
                ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pdfbox-runtime", "bin", "java.exe")
                : javaExecutablePath;
            this.bridgeJarPath = string.IsNullOrWhiteSpace(bridgeJarPath)
                ? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "pdfbox", "MICRForge.PdfBoxBridge.jar")
                : bridgeJarPath;
            if (timeout <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException(nameof(timeout));
        }

        public ExternalProcessResult Run(string operation, string operationArguments)
        {
            var arguments = "-Djava.awt.headless=true -jar " + WindowsCommandLine.QuoteArgument(bridgeJarPath) +
                " " + operation + (string.IsNullOrEmpty(operationArguments) ? string.Empty : " " + operationArguments);
            return processRunner.Run(javaExecutablePath, arguments, timeout);
        }
    }
}
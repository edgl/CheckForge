using System;
using System.Collections.Generic;
using System.IO;
using MICRForge.Pdf;

namespace MICRForge.Cli
{
    internal static class PdfProgram
    {
        public static int Run(string[] args)
        {
            PdfCommandLineOptions options;
            try
            {
                options = PdfCommandLineOptions.Parse(args);
            }
            catch (ArgumentException exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 2;
            }

            if (options.ShowHelp)
            {
                PrintUsage();
                return 0;
            }

            try
            {
                if (options.GenerateLayout != null)
                {
                    Generate(options.GenerateLayout, options.OutputDirectory);
                    return 0;
                }
                if (options.PreviewDirectory != null)
                {
                    var profiles = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(options.ConfigPath)), "pdf-profiles");
                    var previews = new CheckPrintJobService(profiles).PreviewConfigFileBatch(options.ConfigPath);
                    for (int i = 0; i < previews.Count; i++)
                    {
                        var folder = previews.Count == 1 ? options.PreviewDirectory :
                            Path.Combine(options.PreviewDirectory, $"job-{i + 1:D3}");
                        Directory.CreateDirectory(folder);
                        WriteNew(Path.Combine(folder, "check-preview.pdf"), previews[i].Check);
                        WriteNew(Path.Combine(folder, "void-copy.pdf"), previews[i].Copy);
                    }
                    Console.WriteLine(previews.Count == 1 ? "Created two VOID previews. No printer was contacted."
                        : $"Created {previews.Count} pairs of VOID previews. No printer was contacted.");
                    return 0;
                }
                var service = new CheckPrintJobService();
                IReadOnlyList<CheckPrintJobResult> results;
                if (options.ConfigPath != null)
                    results = service.ProcessConfigFileBatch(options.ConfigPath);
                else if (options.ReadRequestFromStandardInput)
                    results = service.ProcessRequestBatch(Console.OpenStandardInput());
                else if (options.ReadTemplateFromStandardInput)
                    results = new[] { service.Print(Console.OpenStandardInput(), options.Request) };
                else
                    results = new[] { service.Print(options.Request) };

                bool succeeded = true;
                for (int i = 0; i < results.Count; i++)
                {
                    if (results.Count > 1)
                        Console.WriteLine($"Job {i + 1} of {results.Count}");
                    var result = results[i];
                    PrintDestination(result.Check, "check");
                    if (result.Copies.Count <= 1)
                        PrintDestination(result.Copy, "copy");
                    else
                        for (int j = 0; j < result.Copies.Count; j++)
                            PrintDestination(result.Copies[j], $"copy {j + 1} of {result.Copies.Count}");
                    succeeded &= result.Succeeded;
                }
                return succeeded ? 0 : 5;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine("PDF check job failed: " + SafeMessage(exception));
                return 4;
            }
        }

        private static void Generate(string path, string destination)
        {
            var target = new DirectoryInfo(destination);
            if (target.Exists || File.Exists(target.FullName) || target.Parent == null)
                throw new IOException("Choose a new directory for the generated template.");
            var template = PdfTemplateGenerator.GenerateFile(path);
            string stage = Path.Combine(target.Parent.FullName, ".checkforge-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            try
            {
                WriteNew(Path.Combine(stage, "template.pdf"), template.Pdf);
                WriteNew(Path.Combine(stage, "template-report.json"), System.Text.Encoding.UTF8.GetBytes(template.ReportJson));
                Directory.Move(stage, target.FullName);
            }
            finally
            {
                if (Directory.Exists(stage))
                {
                    File.Delete(Path.Combine(stage, "template.pdf"));
                    File.Delete(Path.Combine(stage, "template-report.json"));
                    Directory.Delete(stage);
                }
            }
            Console.WriteLine("Created template.pdf and template-report.json. No printer was contacted.");
            Console.WriteLine("Template SHA-256: " + template.TemplateSha256);
        }

        private static void WriteNew(string path, byte[] bytes)
        {
            using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                output.Write(bytes, 0, bytes.Length);
        }

        private static void PrintDestination(PrintDestinationResult destination, string label)
        {
            Console.WriteLine(label + " printer: " + destination.Status + ". " + destination.Message);
        }

        private static string SafeMessage(Exception exception)
        {
            if (exception is ArgumentException || exception is InvalidDataException || exception is InvalidOperationException ||
                exception is NotSupportedException || exception is IOException || exception is FormatException)
                return exception.Message;
            return "Unexpected processing error.";
        }

        private static void PrintUsage()
        {
            Console.WriteLine("MICRForge --generate-template layout.json --output-dir new-folder");
            Console.WriteLine("MICRForge --config job.json | --request-stdin | --template file.pdf --check-printer <queue> --copy-printer <queue> --job-id <id> --field name=value [--field name=value] [--reprint-ack]");
            Console.WriteLine("  --template-stdin      Read the PDF template from standard input (parameter mode)");
            Console.WriteLine("  --config              Read a JSON job, shared settings with Payments, or an array of jobs");
            Console.WriteLine("  --request-stdin       Read a complete JSON request from standard input");
            Console.WriteLine("  --no-print, --no-check, --no-copies, --copy-count 0..99 control parameter-mode output.");
            Console.WriteLine("Use --config job.json --preview-dir folder for VOID previews. Parameter mode supports --pdf-profile id --micr-line value.");
        }
    }
}

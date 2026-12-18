using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using MICRForge.Core;
using MICRForge.Pcl;
using MICRForge.Printers;
using MICRForge.Pdf;

namespace MICRForge.Cli
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (PdfCommandLineOptions.IsPdfWorkflow(args))
                return PdfProgram.Run(args);
            return LegacyMain(args);
        }

        private static int LegacyMain(string[] args)
        {
            Options options;
            try
            {
                options = Options.Parse(args);
            }
            catch (ArgumentException exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 2;
            }

            if (options.Help)
            {
                PrintUsage();
                return 0;
            }
            if (options.ListPrinters)
            {
                try
                {
                    foreach (var queue in PrinterDiscovery.ListInstalledQueues())
                        Console.WriteLine(queue);
                    return 0;
                }
                catch
                {
                    Console.Error.WriteLine("Unable to enumerate installed printer queues.");
                    return 5;
                }
            }

            string data;
            try
            {
                data = options.DataFile == null ? options.Data : ReadDataFile(options.DataFile);
            }
            catch
            {
                Console.Error.WriteLine("Unable to read the UTF-8 data file.");
                return 3;
            }

            PrinterProfile profile;
            try
            {
                profile = LoadProfile(options.Profile);
            }
            catch
            {
                Console.Error.WriteLine("Unable to load or validate the printer profile.");
                return 4;
            }

            var assetsDirectory = ResolveAssetsDirectory(options.AssetsDirectory, profile);
            var renderer = new Pcl5eRenderer();
            var printService = new RawPrintService(new WindowsRawPrintTransport());
            var engine = new MicrForgeEngine(renderer, printService);
            IReadOnlyList<PrintElement> elements;
            try
            {
                elements = engine.Parse(data);
                engine.Validate(elements, profile);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine("Input validation failed: " + SafeMessage(exception));
                return 3;
            }

            if (options.Validate)
            {
                try
                {
                    engine.RenderPcl(elements, profile, assetsDirectory);
                    Console.WriteLine("Validation succeeded.");
                    return 0;
                }
                catch (Exception exception)
                {
                    Console.Error.WriteLine("Rendering validation failed: " + SafeMessage(exception));
                    return 4;
                }
            }

            byte[] pcl;
            try
            {
                pcl = engine.RenderPcl(elements, profile, assetsDirectory);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine("Rendering failed: " + SafeMessage(exception));
                return 4;
            }

            if (options.OutputFile != null)
            {
                try
                {
                    WriteAtomically(options.OutputFile, pcl);
                    Console.WriteLine("PCL file written.");
                    return 0;
                }
                catch
                {
                    Console.Error.WriteLine("Unable to write the PCL output file.");
                    return 4;
                }
            }

            try
            {
                var result = printService.Print(pcl, profile, options.Printer, options.JobId, options.ReprintAcknowledged);
                Console.WriteLine(result.Status + ". Spooler job ID: " + result.JobId.ToString(System.Globalization.CultureInfo.InvariantCulture) + ". Physical output is not confirmed.");
                return 0;
            }
            catch (PrintSubmissionException exception)
            {
                Console.Error.WriteLine(exception.StatusAmbiguous
                    ? "Spooler status is ambiguous. Do not retry automatically; check the printer queue before deciding whether to reprint."
                    : "Spooler submission failed. No automatic retry was made.");
                return 5;
            }
            catch
            {
                Console.Error.WriteLine("Spooler submission failed. No automatic retry was made.");
                return 5;
            }
        }

        private static string ReadDataFile(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length == 0 || info.Length > CompactDataParser.MaximumInputCharacters)
                throw new InvalidDataException("Data file size is invalid.");
            var bytes = File.ReadAllBytes(path);
            var offset = bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf ? 3 : 0;
            return new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset);
        }

        private static PrinterProfile LoadProfile(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length <= 0 || info.Length > 1024 * 1024)
                throw new InvalidDataException("Profile file size is invalid.");
            var serializer = new JavaScriptSerializer { MaxJsonLength = 1024 * 1024 };
            var profile = serializer.Deserialize<PrinterProfile>(File.ReadAllText(path, new UTF8Encoding(false, true)));
            if (profile == null)
                throw new InvalidDataException("Profile is empty.");
            var baseDirectory = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrWhiteSpace(profile.AssetRoot) && !Path.IsPathRooted(profile.AssetRoot))
                profile.AssetRoot = Path.GetFullPath(Path.Combine(baseDirectory, profile.AssetRoot));
            if (!string.IsNullOrWhiteSpace(profile.MicrFontFile) && !Path.IsPathRooted(profile.MicrFontFile))
                profile.MicrFontFile = Path.GetFullPath(Path.Combine(baseDirectory, profile.MicrFontFile));
            profile.Validate();
            return profile;
        }

        private static string ResolveAssetsDirectory(string option, PrinterProfile profile)
        {
            if (!string.IsNullOrWhiteSpace(option))
                return Path.GetFullPath(option);
            return string.IsNullOrWhiteSpace(profile.AssetRoot) ? Environment.CurrentDirectory : profile.AssetRoot;
        }

        private static void WriteAtomically(string path, byte[] contents)
        {
            var destination = Path.GetFullPath(path);
            var directory = Path.GetDirectoryName(destination);
            if (!Directory.Exists(directory))
                throw new DirectoryNotFoundException();
            var temporary = Path.Combine(directory, "." + Path.GetFileName(destination) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    stream.Write(contents, 0, contents.Length);
                if (File.Exists(destination))
                    File.Replace(temporary, destination, null);
                else
                    File.Move(temporary, destination);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }

        private static string SafeMessage(Exception exception)
        {
            if (exception is FormatException || exception is ArgumentException || exception is InvalidOperationException || exception is NotSupportedException)
                return exception.Message;
            return "Unexpected validation error.";
        }

        private static void PrintUsage()
        {
            Console.WriteLine("Generate a blank form: MICRForge --generate-template layout.json --output-dir new-folder");
            Console.WriteLine("PDF sources: TemplatePdfPath, TemplatePdfBase64, TemplateLayoutPath or TemplateLayout.");
            Console.WriteLine("PDF batches: --config accepts one job, shared settings with Payments, or an array of jobs. Use --no-print, --no-check, --no-copies or --copy-count 0..99 in parameter mode.");
            Console.WriteLine("PDF preview: MICRForge --config job.json --preview-dir folder (no printing)");
            Console.WriteLine("PDF check printing: MICRForge --config job.json | --request-stdin | --template file.pdf --check-printer <queue> --copy-printer <queue> --job-id <id> --field name=value");
            Console.WriteLine("  --template-stdin      Read the PDF template from standard input");
            Console.WriteLine("  --help                Show this help");
            Console.WriteLine("Legacy PCL mode: MICRForge --profile profile.json (--data <text> | --data-file job.txt) (--out file.pcl | --print --printer <queue> --job-id <id> [--reprint-ack] | --validate)");
            Console.WriteLine("  --assets-dir path   Root for referenced PNG/JPEG assets");
            Console.WriteLine("  --list-printers     List installed queues (informational only)");
            Console.WriteLine("  --help              Show this help");
            Console.WriteLine("Use --data-file for sensitive or long check data. --printer alone never prints.");
        }

        private sealed class Options
        {
            public string Data { get; private set; }
            public string DataFile { get; private set; }
            public string Profile { get; private set; }
            public string AssetsDirectory { get; private set; }
            public string OutputFile { get; private set; }
            public string Printer { get; private set; }
            public string JobId { get; private set; }
            public bool Print { get; private set; }
            public bool ReprintAcknowledged { get; private set; }
            public bool Validate { get; private set; }
            public bool ListPrinters { get; private set; }
            public bool Help { get; private set; }

            public static Options Parse(string[] args)
            {
                var options = new Options();
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                for (var index = 0; index < args.Length; index++)
                {
                    var name = args[index];
                    if (!name.StartsWith("--", StringComparison.Ordinal) || !seen.Add(name))
                        throw new ArgumentException("Invalid or repeated command-line option.");
                    switch (name)
                    {
                        case "--help": options.Help = true; break;
                        case "--print": options.Print = true; break;
                        case "--reprint-ack": options.ReprintAcknowledged = true; break;
                        case "--validate": options.Validate = true; break;
                        case "--list-printers": options.ListPrinters = true; break;
                        case "--data": options.Data = ReadValue(args, ref index, name); break;
                        case "--data-file": options.DataFile = ReadValue(args, ref index, name); break;
                        case "--profile": options.Profile = ReadValue(args, ref index, name); break;
                        case "--assets-dir": options.AssetsDirectory = ReadValue(args, ref index, name); break;
                        case "--out": options.OutputFile = ReadValue(args, ref index, name); break;
                        case "--printer": options.Printer = ReadValue(args, ref index, name); break;
                        case "--job-id": options.JobId = ReadValue(args, ref index, name); break;
                        default: throw new ArgumentException("Unknown command-line option.");
                    }
                }

                if (options.Help)
                    return options;
                if (options.ListPrinters)
                {
                    if (seen.Count != 1)
                        throw new ArgumentException("--list-printers cannot be combined with other options.");
                    return options;
                }
                if ((options.Data == null) == (options.DataFile == null))
                    throw new ArgumentException("Specify exactly one of --data or --data-file.");
                if (string.IsNullOrWhiteSpace(options.Profile))
                    throw new ArgumentException("--profile is required.");
                var actionCount = (options.OutputFile == null ? 0 : 1) + (options.Print ? 1 : 0) + (options.Validate ? 1 : 0);
                if (actionCount != 1)
                    throw new ArgumentException("Specify exactly one of --out, --print, or --validate.");
                if (options.Print && string.IsNullOrWhiteSpace(options.Printer))
                    throw new ArgumentException("--printer is required with --print.");
                if (options.Print && string.IsNullOrWhiteSpace(options.JobId))
                    throw new ArgumentException("--job-id is required with --print.");
                if (!options.Print && (options.JobId != null || options.ReprintAcknowledged))
                    throw new ArgumentException("--job-id and --reprint-ack are only valid with --print.");
                return options;
            }

            private static string ReadValue(string[] args, ref int index, string option)
            {
                if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("A value is required for " + option + ".");
                return args[++index];
            }
        }
    }
}

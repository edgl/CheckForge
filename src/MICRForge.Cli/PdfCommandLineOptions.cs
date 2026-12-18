using System;
using System.Collections.Generic;
using MICRForge.Pdf;

namespace MICRForge.Cli
{
    internal sealed class PdfCommandLineOptions
    {
        public string GenerateLayout { get; private set; }
        public string OutputDirectory { get; private set; }
        public string PreviewDirectory { get; private set; }
        public string ConfigPath { get; private set; }
        public bool ReadRequestFromStandardInput { get; private set; }
        public bool ReadTemplateFromStandardInput { get; private set; }
        public bool ShowHelp { get; private set; }
        public CheckPrintJobRequest Request { get; private set; }

        public static bool IsPdfWorkflow(string[] args)
        {
            foreach (var argument in args)
            {
                if (argument == "--generate-template" || argument == "--output-dir" ||
                    argument == "--config" || argument == "--request-stdin" || argument == "--template" ||
                    argument == "--template-stdin" || argument == "--check-printer" || argument == "--copy-printer" || argument == "--field" ||
                    argument == "--pdf-profile" || argument == "--micr-line" || argument == "--preview-dir" ||
                    argument == "--copy-count" || argument == "--no-check" || argument == "--no-copies" || argument == "--no-print")
                    return true;
            }
            return false;
        }

        public static PdfCommandLineOptions Parse(string[] args)
        {
            if (args == null)
                throw new ArgumentNullException(nameof(args));

            var options = new PdfCommandLineOptions();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string profileId = null, micrLine = null;
            string template = null;
            string checkPrinter = null;
            string copyPrinter = null;
            string jobId = null;
            var templateFromStream = false;
            var requestFromStream = false;
            int copyCount = 1;
            var reprintAcknowledged = false;
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);

            for (var index = 0; index < args.Length; index++)
            {
                var name = args[index];
                if (!name.StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("Invalid command-line option.");
                if (name == "--field")
                {
                    var assignment = ReadValue(args, ref index, name);
                    var separator = assignment.IndexOf('=');
                    if (separator <= 0)
                        throw new ArgumentException("--field values must use name=value format.");
                    var fieldName = assignment.Substring(0, separator);
                    if (fields.ContainsKey(fieldName))
                        throw new ArgumentException("Merge field names must be unique.");
                    fields.Add(fieldName, assignment.Substring(separator + 1));
                    continue;
                }
                if (!seen.Add(name))
                    throw new ArgumentException("Repeated command-line option.");

                switch (name)
                {
                    case "--no-print":
                    case "--no-check":
                    case "--no-copies":
                        break;
                    case "--copy-count":
                        if (!int.TryParse(ReadValue(args, ref index, name), out copyCount) ||
                            copyCount < 0 || copyCount > CheckPrintJobRequest.MaximumCopies)
                            throw new ArgumentException("--copy-count requires an integer from 0 to 99.");
                        break;
                    case "--help": options.ShowHelp = true; break;
                    case "--generate-template": options.GenerateLayout = ReadValue(args, ref index, name); break;
                    case "--output-dir": options.OutputDirectory = ReadValue(args, ref index, name); break;
                    case "--preview-dir": options.PreviewDirectory = ReadValue(args, ref index, name); break;
                    case "--pdf-profile": profileId = ReadValue(args, ref index, name); break;
                    case "--micr-line": micrLine = ReadValue(args, ref index, name); break;
                    case "--config": options.ConfigPath = ReadValue(args, ref index, name); break;
                    case "--request-stdin": requestFromStream = true; break;
                    case "--template-stdin": templateFromStream = true; break;
                    case "--template": template = ReadValue(args, ref index, name); break;
                    case "--check-printer": checkPrinter = ReadValue(args, ref index, name); break;
                    case "--copy-printer": copyPrinter = ReadValue(args, ref index, name); break;
                    case "--job-id": jobId = ReadValue(args, ref index, name); break;
                    case "--reprint-ack": reprintAcknowledged = true; break;
                    default: throw new ArgumentException("Unknown PDF command-line option.");
                }
            }

            if (options.ShowHelp)
            {
                if (args.Length != 1)
                    throw new ArgumentException("--help cannot be combined with other options.");
                return options;
            }

            if (options.GenerateLayout != null || options.OutputDirectory != null)
            {
                if (options.GenerateLayout == null || options.OutputDirectory == null || seen.Count != 2 || fields.Count != 0)
                    throw new ArgumentException("Use --generate-template layout.json --output-dir new-folder alone.");
                return options;
            }

            var configMode = options.ConfigPath != null;
            if (options.PreviewDirectory != null && !configMode)
                throw new ArgumentException("--preview-dir requires --config.");
            if (configMode || requestFromStream)
            {
                var inputOption = configMode ? "--config" : "--request-stdin";
                foreach (var option in seen)
                {
                    if (option != inputOption && option != "--preview-dir")
                        throw new ArgumentException("Use either --config <file> or --request-stdin.");
                }
                if (configMode == requestFromStream || fields.Count != 0)
                    throw new ArgumentException("Use either --config <file> or --request-stdin.");
                options.ReadRequestFromStandardInput = requestFromStream;
                return options;
            }

            if ((template == null) == !templateFromStream)
                throw new ArgumentException("Specify exactly one of --template <file> or --template-stdin.");
            bool enabled = !seen.Contains("--no-print");
            bool original = !seen.Contains("--no-check");
            bool copies = !seen.Contains("--no-copies");
            if ((enabled && original && string.IsNullOrWhiteSpace(checkPrinter)) ||
                (enabled && copies && copyCount > 0 && string.IsNullOrWhiteSpace(copyPrinter)) ||
                string.IsNullOrWhiteSpace(jobId) || fields.Count == 0)
                throw new ArgumentException("Provide a printer per enabled output, --job-id and at least one --field name=value.");

            options.ReadTemplateFromStandardInput = templateFromStream;
            options.Request = new CheckPrintJobRequest
            {
                TemplatePdfPath = template,
                PrintEnabled = enabled,
                PrintCheck = original,
                PrintCopies = copies,
                CopyCount = copyCount,
                CheckPrinter = checkPrinter,
                CopyPrinter = copyPrinter,
                ProfileId = profileId,
                MicrLine = micrLine,
                JobId = jobId,
                ReprintAcknowledged = reprintAcknowledged,
                MergeFields = fields
            };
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

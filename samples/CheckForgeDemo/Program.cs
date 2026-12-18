using System;
using System.IO;
using MICRForge.Pdf;
using MICRForge.Printers;

namespace CheckForgeDemo
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            bool batch = args.Length == 1 && args[0] == "--batch";
            bool layout = args.Length == 1 && args[0] == "--layout";
            if (args.Length != 0 && !batch && !layout)
            {
                Console.Error.WriteLine("Usage: CheckForgeDemo.exe [--batch | --layout]");
                return 2;
            }

            try
            {
                var root = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
                while (root != null && !File.Exists(Path.Combine(root.FullName, "examples", "business-check-template.pdf")))
                    root = root.Parent;
                if (root == null)
                    throw new DirectoryNotFoundException("Keep the sample in the CheckForge repository, beside the examples folder.");

                var examples = Path.Combine(root.FullName, "examples");
                if (batch || layout)
                    return RunBatch(root.FullName, examples, layout);

                var service = new CheckPrintJobService(Path.Combine(examples, "pdf-profiles"));
                var documents = service.PreviewConfigFile(Path.Combine(examples, "check-single.example.json"));

                var output = Path.Combine(root.FullName, "artifacts", "demo-preview", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(output);
                File.WriteAllBytes(Path.Combine(output, "check-preview.pdf"), documents.Check);
                File.WriteAllBytes(Path.Combine(output, "void-copy.pdf"), documents.Copy);

                Console.WriteLine("Created two VOID PDFs. No printer was contacted.");
                Console.WriteLine(output);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Could not create the example PDFs. " + ex.Message);
                return 1;
            }
        }

        private static int RunBatch(string root, string examples, bool layout)
        {
            string output = Path.Combine(root, "artifacts", layout ? "demo-layout" : "demo-batch", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(output);
            Console.WriteLine("Capture only. No printer will be contacted.");
            Console.WriteLine(output);

            // Each isolated demo run gets its own audit folder. Live jobs need persistent history.
            var service = new CheckPrintJobService(
                new ManagedPdfTemplateFiller(),
                new CapturePrinter(output),
                new FilePrintAuditStore(Path.Combine(output, "audit")));

            var results = layout
                ? ProgrammaticLayout.Submit(service, Path.Combine(examples, "assets"))
                : ProgrammaticBatch.Submit(service, Path.Combine(examples, "business-check-template.pdf"));
            bool succeeded = true;
            foreach (var result in results)
            {
                Console.WriteLine($"{result.JobId}  Original: {result.Check.Status}");
                for (int i = 0; i < result.Copies.Count; i++)
                    Console.WriteLine($"  VOID copy {i + 1}: {result.Copies[i].Status}");
                succeeded &= result.Succeeded;
            }

            Console.WriteLine("SpoolSubmitted in this demo means the PDF was saved locally.");
            return succeeded ? 0 : 5;
        }
    }
}

using System.Collections.Generic;
using System.Drawing.Printing;

namespace MICRForge.Printers
{
    public static class PrinterDiscovery
    {
        public static IReadOnlyList<string> ListInstalledQueues()
        {
            var queues = new List<string>();
            foreach (string queue in PrinterSettings.InstalledPrinters)
                queues.Add(queue);
            return queues.AsReadOnly();
        }
    }
}

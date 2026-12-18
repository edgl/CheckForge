using System.Collections.Generic;
using MICRForge.Pdf;

namespace CheckForgeDemo
{
    // The caller supplies a capture transport in this demo. All coordinates are twips.
    public static class ProgrammaticLayout
    {
        public static IReadOnlyList<CheckPrintJobResult> Submit(
            CheckPrintJobService service, string assetsDirectory)
        {
            service.LayoutAssetsDirectory = assetsDirectory;
            var batch = ProgrammaticBatch.CreatePayments();
            batch.TemplateLayout = CreateBottom();
            return service.PrintBatch(batch);
        }

        public static TemplateDefinition CreateBottom() => new TemplateDefinition
        {
            Check = new CheckBounds { Top = 10800, Height = 5040 },
            Defaults = new TemplateStyle { Font = "Arial", FontSize = 11 },
            Images =
            {
                ["CompanyLogo"] = new TemplateImage
                {
                    File = "assets/logo.png", XY = new decimal[] { 720, 11160 }, Width = 2160
                }
            },
            Labels =
            {
                ["PAYMENT VOUCHER"] = new TemplateElement(720, 700) { Bold = true, FontSize = 17 },
                ["SUPPLIER"] = new TemplateElement(720, 1400),
                ["INVOICE NUMBER"] = new TemplateElement(5340, 1400),
                ["PAYMENT"] = new TemplateElement(8940, 1400),
                ["VOID - DEMO ONLY"] = new TemplateElement(3080, 11180) { Bold = true, Color = "#A33522" },
                ["DATE"] = new TemplateElement(6920, 11060),
                ["CHECK NO."] = new TemplateElement(9400, 11060),
                ["PAY TO THE ORDER OF"] = new TemplateElement(720, 12240),
                ["AMOUNT"] = new TemplateElement(9000, 12240),
                ["MEMO"] = new TemplateElement(720, 13840)
            },
            Fields =
            {
                ["StubPayee"] = new TemplateElement(720, 1800),
                ["StubInvoiceNumber"] = new TemplateElement(5340, 1800),
                ["StubAmount"] = new TemplateElement(8940, 1800) { Width = 2580, Align = "Right" },
                ["IssueDate"] = new TemplateElement(6920, 11400),
                ["CheckNumber"] = new TemplateElement(9400, 11400),
                ["PayeeName"] = new TemplateElement(720, 12600),
                ["AmountNumeric"] = new TemplateElement(9000, 12600)
                    { Width = 2520, Align = "Right", Bold = true, FontSize = 13 },
                ["AmountInWords"] = new TemplateElement(720, 13220),
                ["Memo"] = new TemplateElement(720, 14180)
            }
        };
    }
}

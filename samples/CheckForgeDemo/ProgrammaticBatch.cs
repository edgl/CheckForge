using System.Collections.Generic;
using MICRForge.Pdf;

namespace CheckForgeDemo
{
    public static class ProgrammaticBatch
    {
        public static IReadOnlyList<CheckPrintJobResult> Submit(
            CheckPrintJobService service, string templatePath)
        {
            var batch = CreatePayments();
            batch.TemplatePdfPath = templatePath;
            return service.PrintBatch(batch);
        }

        public static CheckPrintBatchRequest CreatePayments()
        {
            // Synthetic payments on stock with preprinted MICR.
            const string checks = "DemoChecks";

            CheckPayment Payment(string number, string payee,
                string amount, string words)
            {
                string invoice = "INV-" + number;
                return new CheckPayment
                {
                    JobId = "demo-payment-" + number,
                    MergeFields =
                    {
                        ["CheckNumber"] = number,
                        ["PayeeName"] = payee, ["StubPayee"] = payee,
                        ["AmountNumeric"] = amount, ["StubAmount"] = amount,
                        ["AmountInWords"] = words,
                        ["Memo"] = invoice, ["StubInvoiceNumber"] = invoice
                    }
                };
            }

            var payments = new[]
            {
                Payment("0001042", "Northwind Demo", "$125.00",
                    "One hundred twenty-five and 00/100 dollars"),
                Payment("0001043", "Summit Demo", "$80.00",
                    "Eighty and 00/100 dollars"),
                Payment("0001044", "Cedar Demo", "$45.00",
                    "Forty-five and 00/100 dollars")
            };
            payments[0].CopyCount = 2;
            payments[1].CopyPrinter = checks;
            payments[2].PrintCopies = false;

            return new CheckPrintBatchRequest
            {
                CheckPrinter = checks,
                CopyPrinter = "DemoCopies",
                CommonFields = { ["IssueDate"] = "12/17/2026" },
                Payments = payments
            };
        }
    }
}

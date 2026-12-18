using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace MICRForge.Pdf
{
    // Only the deployment can choose the profile directory. Job data supplies a simple ID.
    public sealed class PdfPrinterProfile
    {
        public bool ApprovedForProduction { get; set; }
        public string StockId { get; set; }
        public string CheckPrinter { get; set; }
        public string CopyPrinter { get; set; }
        public bool AllowCopiesOnCheckPrinter { get; set; }
        public string TemplateSha256 { get; set; }
        public string FontFile { get; set; }
        public string FontSha256 { get; set; }
        public int FontSizeTwips { get; set; }
        public int PageWidthTwips { get; set; }
        public int PageHeightTwips { get; set; }
        public int CheckTopTwips { get; set; }
        public int CheckBottomTwips { get; set; }
        public int CheckRightTwips { get; set; }
        public int FirstPosition { get; set; }
        public int BaselineYTwips { get; set; }
        public int CheckOffsetXTwips { get; set; }
        public int CheckOffsetYTwips { get; set; }
        public int CopyOffsetXTwips { get; set; }
        public int CopyOffsetYTwips { get; set; }
        public string LayoutMask { get; set; }
        public string SymbolMap { get; set; }
        internal Uri FontUri { get; private set; }
        internal byte[] FontBytes { get; private set; }

        internal static PdfPrinterProfile Load(string directory, CheckPrintJobRequest job, byte[] template, bool preview)
        {
            if (job.ProfileId == null && job.MicrLine == null)
                return null;
            if (!Regex.IsMatch(job.ProfileId ?? "", @"\A[a-zA-Z0-9_-]{1,64}\z"))
                throw new ArgumentException("MICR requires a valid deployed PDF profile ID.");
            var path = Path.Combine(directory, job.ProfileId + ".json");
            if (!File.Exists(path) || new FileInfo(path).Length > 65536)
                throw new InvalidDataException("PDF profile missing or too large.");
            var p = new JavaScriptSerializer().Deserialize<PdfPrinterProfile>(File.ReadAllText(path));
            if (p == null || (!preview && !p.ApprovedForProduction))
                throw new InvalidOperationException("This PDF profile is not approved for printing. Use preview mode.");
            bool onCheckQueue = job.CopyPrinter == p.CheckPrinter && !string.IsNullOrWhiteSpace(p.CheckPrinter);
            bool approvedCopy = job.CopyPrinter == p.CopyPrinter || (onCheckQueue && p.AllowCopiesOnCheckPrinter);
            if (string.IsNullOrWhiteSpace(p.StockId) ||
                (!string.IsNullOrWhiteSpace(job.CheckPrinter) && p.CheckPrinter != job.CheckPrinter) ||
                (job.RequestedCopies > 0 && !string.IsNullOrWhiteSpace(job.CopyPrinter) && !approvedCopy))
                throw new InvalidDataException("Stock or printer queues do not match the PDF profile.");
            if (onCheckQueue && job.CopyPrinter != p.CopyPrinter)
            {
                p.CopyOffsetXTwips = p.CheckOffsetXTwips;
                p.CopyOffsetYTwips = p.CheckOffsetYTwips;
            }
            VerifyHash(template, p.TemplateSha256);
            foreach (int shift in new[] { p.CheckOffsetXTwips, p.CheckOffsetYTwips, p.CopyOffsetXTwips, p.CopyOffsetYTwips })
                if (shift < -360 || shift > 360)
                    throw new InvalidDataException("Calibration exceeds one quarter inch.");
            if (p.PageWidthTwips < 4320 || p.PageHeightTwips < 4320 ||
                p.PageWidthTwips > 28800 || p.PageHeightTwips > 28800 ||
                p.CheckTopTwips < 0 || p.CheckBottomTwips < 2880 || p.CheckTopTwips > p.CheckBottomTwips - 2880 || p.CheckBottomTwips > p.PageHeightTwips)
                throw new InvalidDataException("Invalid PDF profile page or check size.");
            if (string.IsNullOrEmpty(p.LayoutMask) || !Regex.IsMatch(p.LayoutMask, @"\A[# TODA]{1,100}\z") ||
                !p.LayoutMask.Contains("#") || job.MicrLine == null || job.MicrLine.Length != p.LayoutMask.Length)
                throw new InvalidDataException("MICR requires a line matching the profile layout.");
            // U.S. fixed transit layout. Numbering starts at the right, with 1-12 reserved
            // for the amount. This renderer does not presume floating fields or EPC codes.
            int transit = p.FirstPosition - 43;
            if (p.CheckRightTwips <= 0 || p.CheckRightTwips > p.PageWidthTwips ||
                p.FirstPosition < 43 || p.FirstPosition > 65 || p.FirstPosition - p.LayoutMask.Length < 12 ||
                p.LayoutMask.Length < transit + 11 || p.LayoutMask.Substring(transit, 11) != "T#########T" ||
                p.LayoutMask.IndexOf('T') != transit || p.LayoutMask.LastIndexOf('T') != transit + 10 ||
                (transit > 0 && p.LayoutMask[transit - 1] != ' ') || p.LayoutMask.Contains("A"))
                throw new InvalidDataException("Expected fixed US transit positions 43 through 33, blank EPC and reserved amount cells.");
            if (!Regex.IsMatch(p.SymbolMap ?? "", @"\A[A-Za-z]{4}\z") ||
                new HashSet<char>(p.SymbolMap).Count != 4)
                throw new InvalidDataException("Provide four distinct font codes for transit, on-us, amount and dash.");
            if (p.FontSizeTwips < 100 || p.FontSizeTwips > 600 || string.IsNullOrWhiteSpace(p.FontFile))
                throw new InvalidDataException("Invalid MICR font settings.");
            var font = new FileInfo(Path.Combine(directory, p.FontFile));
            if (!font.Exists || font.Length < 12 || font.Length > 10 * 1024 * 1024)
                throw new InvalidDataException("Missing or invalid MICR font.");
            p.FontUri = new Uri(font.FullName);
            p.FontBytes = File.ReadAllBytes(font.FullName);
            VerifyHash(p.FontBytes, p.FontSha256);
            return p;
        }

        private static void VerifyHash(byte[] data, string expected)
        {
            using (var sha = SHA256.Create())
                if (!string.Equals(BitConverter.ToString(sha.ComputeHash(data)).Replace("-", ""), expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Template or MICR font does not match the qualified PDF profile.");
        }
    }
}

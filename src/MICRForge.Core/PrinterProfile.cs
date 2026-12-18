using System;

namespace MICRForge.Core
{
    public sealed class PrinterProfile
    {
        public string Id { get; set; }
        public string PrinterQueueName { get; set; }
        public string Language { get; set; } = "PCL5E";
        public int PageWidthTwips { get; set; } = 12240;
        public int PageHeightTwips { get; set; } = 15840;
        public int RasterDpi { get; set; } = 600;
        public int OffsetXTwips { get; set; }
        public int OffsetYTwips { get; set; }
        public string Tray { get; set; }
        public bool Simplex { get; set; } = true;
        public string AssetRoot { get; set; }
        public string MicrFontFile { get; set; }
        public string MicrProfileId { get; set; }
        public bool ApprovedForProduction { get; set; }

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Id))
                throw new ArgumentException("Profile ID is required.", nameof(Id));
            if (!string.Equals(Language, "PCL5E", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Only the PCL5E language is supported.", nameof(Language));
            if (PageWidthTwips <= 0 || PageHeightTwips <= 0 || PageWidthTwips > 43200 || PageHeightTwips > 43200)
                throw new ArgumentOutOfRangeException(nameof(PageWidthTwips), "Page dimensions must be between 1 and 43,200 twips.");
            if (RasterDpi != 600 && RasterDpi != 1200)
                throw new ArgumentOutOfRangeException(nameof(RasterDpi), "Raster DPI must be 600 or 1200.");
            if (!Simplex)
                throw new NotSupportedException("Only simplex output is currently supported.");
            if (Math.Abs((long)OffsetXTwips) > PageWidthTwips || Math.Abs((long)OffsetYTwips) > PageHeightTwips)
                throw new ArgumentOutOfRangeException(nameof(OffsetXTwips), "Calibration offsets cannot exceed page dimensions.");
        }
    }
}

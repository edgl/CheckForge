using System;

namespace MICRForge.Core
{
    public sealed class PrinterProfile
    {
        public string Id { get; set; }
        public string PrinterQueueName { get; set; }
        public string Language { get; set; } = "PCL5E";
        public int PageWidthMils { get; set; } = 8500;
        public int PageHeightMils { get; set; } = 11000;
        public int RasterDpi { get; set; } = 600;
        public int OffsetXMils { get; set; }
        public int OffsetYMils { get; set; }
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
            if (PageWidthMils <= 0 || PageHeightMils <= 0 || PageWidthMils > 30000 || PageHeightMils > 30000)
                throw new ArgumentOutOfRangeException(nameof(PageWidthMils), "Page dimensions must be between 1 and 30,000 mils.");
            if (RasterDpi != 600 && RasterDpi != 1200)
                throw new ArgumentOutOfRangeException(nameof(RasterDpi), "Raster DPI must be 600 or 1200.");
            if (!Simplex)
                throw new NotSupportedException("Only simplex output is currently supported.");
            if (Math.Abs((long)OffsetXMils) > PageWidthMils || Math.Abs((long)OffsetYMils) > PageHeightMils)
                throw new ArgumentOutOfRangeException(nameof(OffsetXMils), "Calibration offsets cannot exceed page dimensions.");
        }
    }
}

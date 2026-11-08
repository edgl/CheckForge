using System;
using System.Collections.Generic;
using System.IO;
using MICRForge.Core;

namespace MICRForge.Pcl
{
    public interface IMicrFontProvider
    {
        MicrSoftFont LoadVerifiedFont(PrinterProfile profile);
    }

    public interface IMicrRenderer
    {
        void Render(MicrElement element, string normalizedSymbols, PrinterProfile profile, MicrSoftFont font, Stream output);
    }

    public sealed class MicrSoftFont
    {
        public MicrSoftFont(int fontId, byte[] downloadCommands, IReadOnlyDictionary<string, byte> symbolMap)
        {
            if (fontId <= 0 || fontId > 32767)
                throw new ArgumentOutOfRangeException(nameof(fontId));
            if (downloadCommands == null || downloadCommands.Length == 0)
                throw new ArgumentException("Verified font download commands are required.", nameof(downloadCommands));
            if (symbolMap == null || symbolMap.Count == 0)
                throw new ArgumentException("A vendor-verified symbol map is required.", nameof(symbolMap));
            FontId = fontId;
            DownloadCommands = (byte[])downloadCommands.Clone();
            SymbolMap = symbolMap;
        }

        public int FontId { get; private set; }
        public byte[] DownloadCommands { get; private set; }
        public IReadOnlyDictionary<string, byte> SymbolMap { get; private set; }
    }

    public static class MicrFontPolicy
    {
        public static void ValidateProfile(PrinterProfile profile)
        {
            if (profile == null)
                throw new ArgumentNullException(nameof(profile));
            if (!profile.ApprovedForProduction || string.IsNullOrWhiteSpace(profile.MicrProfileId) ||
                string.Equals(profile.MicrProfileId, "DEVELOPMENT-ONLY", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("MICR output requires an explicitly approved production MICR profile.");
            var extension = Path.GetExtension(profile.MicrFontFile);
            if (string.Equals(extension, ".ttf", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(extension, ".otf", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("A generic TrueType/OpenType font is not a PCL soft-font download file.");
            if (string.IsNullOrWhiteSpace(profile.MicrFontFile) || !File.Exists(profile.MicrFontFile))
                throw new InvalidOperationException("A licensed PCL E-13B soft-font file must be supplied in the profile.");
            if (new FileInfo(profile.MicrFontFile).Length > 10 * 1024 * 1024)
                throw new InvalidOperationException("MICR soft-font files must not exceed 10 MB.");
        }
    }
}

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
                throw new ArgumentException("MICR font download commands are required.", nameof(downloadCommands));
            if (symbolMap == null || symbolMap.Count == 0)
                throw new ArgumentException("A MICR symbol map is required.", nameof(symbolMap));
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
            if (string.IsNullOrWhiteSpace(profile.MicrFontFile) || !File.Exists(profile.MicrFontFile))
                throw new InvalidOperationException("A MICR font file must be supplied in the profile.");
            var fontFile = new FileInfo(profile.MicrFontFile);
            if (fontFile.Length == 0)
                throw new InvalidOperationException("The configured MICR font file is empty.");
            if (fontFile.Length > 10 * 1024 * 1024)
                throw new InvalidOperationException("MICR soft-font files must not exceed 10 MB.");
        }
    }
}

using System;
using System.Collections.Generic;

namespace MICRForge.Core
{
    public static class JobValidator
    {
        private static readonly HashSet<string> AllowedFonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Arial",
            "Times New Roman",
            "Courier New"
        };

        public static void Validate(IReadOnlyList<PrintElement> elements, PrinterProfile profile)
        {
            if (elements == null)
                throw new ArgumentNullException(nameof(elements));
            if (profile == null)
                throw new ArgumentNullException(nameof(profile));
            profile.Validate();
            if (elements.Count == 0 || elements.Count > CompactDataParser.MaximumElements)
                throw new ArgumentException("Job must contain between 1 and 1,000 elements.", nameof(elements));

            foreach (var element in elements)
            {
                if (element == null)
                    throw new ArgumentException("Job contains a null element.", nameof(elements));
                if (element.XTwips < 0 || element.YTwips < 0 || element.XTwips >= profile.PageWidthTwips || element.YTwips >= profile.PageHeightTwips)
                    throw new ArgumentOutOfRangeException(nameof(elements), "Element origin lies outside the configured page.");

                var image = element as ImageElement;
                if (image != null)
                {
                    if (image.WidthTwips <= 0 || image.HeightTwips <= 0 ||
                        (long)image.XTwips + image.WidthTwips > profile.PageWidthTwips ||
                        (long)image.YTwips + image.HeightTwips > profile.PageHeightTwips)
                        throw new ArgumentOutOfRangeException(nameof(elements), "Image extends outside the configured page.");
                    ValidateAssetName(image.AssetName);
                    continue;
                }

                var text = element as TextElement;
                if (text != null)
                {
                    if (text.SizePoints <= 0m || text.SizePoints > 200m)
                        throw new ArgumentOutOfRangeException(nameof(elements), "Text size is outside the supported range.");
                    if (!AllowedFonts.Contains(text.Font))
                        throw new ArgumentException("Font is not in the supported font allowlist.", nameof(elements));
                    if (text.Text.Length == 0 || text.Text.Length > CompactDataParser.MaximumTextCharacters ||
                        text.Text.IndexOf('\r') >= 0 || text.Text.IndexOf('\n') >= 0)
                        throw new ArgumentException("Text payload is empty, too long, or multiline.", nameof(elements));
                    continue;
                }

                var micr = element as MicrElement;
                if (micr != null)
                {
                    MicrTokenParser.ValidateAndNormalize(micr.Value);
                    continue;
                }

                throw new ArgumentException("Unsupported print element type.", nameof(elements));
            }
        }

        private static void ValidateAssetName(string assetName)
        {
            if (string.IsNullOrWhiteSpace(assetName) || assetName.Length > 260 ||
                assetName.IndexOf('/') >= 0 || assetName.IndexOf('\\') >= 0 ||
                assetName.IndexOf(':') >= 0 || assetName == "." || assetName == "..")
                throw new ArgumentException("Image asset must be a simple filename beneath the configured assets directory.", nameof(assetName));
        }
    }
}

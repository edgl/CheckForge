using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace MICRForge.Core
{
    public sealed class CompactDataParser
    {
        public const int MaximumElements = 1000;
        public const int MaximumTextCharacters = 16384;
        public const int MaximumInputCharacters = 5 * 1024 * 1024;

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        public IReadOnlyList<PrintElement> Parse(string data)
        {
            if (data == null)
                throw new ArgumentNullException(nameof(data));
            if (data.Length == 0)
                throw new FormatException("Input must contain at least one element.");
            if (data.Length > MaximumInputCharacters)
                throw new FormatException("Input exceeds the 5 MB limit.");
            if (data.IndexOf('\r') >= 0 || data.IndexOf('\n') >= 0)
                throw new FormatException("Raw CR/LF is not supported in compact input.");

            var rawElements = data.Split('|');
            if (rawElements.Length > MaximumElements)
                throw new FormatException("A job may contain no more than 1,000 elements.");

            var elements = new List<PrintElement>(rawElements.Length);
            foreach (var rawElement in rawElements)
            {
                if (rawElement.Length == 0)
                    throw new FormatException("Empty elements are not allowed.");
                elements.Add(ParseElement(rawElement));
            }
            return elements.AsReadOnly();
        }

        private static PrintElement ParseElement(string raw)
        {
            var fields = raw.Split(',');
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var payloadIndex = -1;
            var payloadKey = (string)null;

            for (var index = 0; index < fields.Length; index++)
            {
                var field = fields[index];
                var colon = field.IndexOf(':');
                if (colon <= 0)
                    throw new FormatException("Malformed field in element.");
                var key = field.Substring(0, colon).Trim();
                if (string.Equals(key, "text", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(key, "image", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(key, "micr", StringComparison.OrdinalIgnoreCase))
                {
                    if (payloadIndex >= 0)
                        throw new FormatException("An element must contain exactly one payload field.");
                    payloadIndex = index;
                    payloadKey = key.ToLowerInvariant();
                    if (payloadKey == "text" || payloadKey == "micr")
                        break;
                }
                else
                {
                    if (!IsHeaderKey(key))
                        throw new FormatException("Unknown field name.");
                    if (values.ContainsKey(key))
                        throw new FormatException("Duplicate field name.");
                    values.Add(key, field.Substring(colon + 1).Trim());
                }
            }

            if (payloadIndex < 0)
                throw new FormatException("Element must contain a text, image, or micr payload.");

            string payload;
            if (payloadKey == "text" || payloadKey == "micr")
            {
                var marker = payloadKey + ":";
                var start = raw.IndexOf(marker, StringComparison.OrdinalIgnoreCase) + marker.Length;
                payload = Decode(raw.Substring(start));
            }
            else
            {
                payload = Decode(fields[payloadIndex].Substring(fields[payloadIndex].IndexOf(':') + 1));
            }

            if (payload.Length == 0)
                throw new FormatException("Payload must not be empty.");
            if (!values.TryGetValue("x", out var xValue) || !values.TryGetValue("y", out var yValue))
                throw new FormatException("x and y are required.");
            var x = ParseInt(xValue, "x");
            var y = ParseInt(yValue, "y");

            if (payloadKey == "text")
            {
                if (payload.Length > MaximumTextCharacters)
                    throw new FormatException("Text exceeds the 16,384 character limit.");
                var size = values.TryGetValue("size", out var sizeValue) ? ParseDecimal(sizeValue, "size") : 10m;
                if (size <= 0m || size > 200m)
                    throw new FormatException("Text size must be greater than 0 and no more than 200 points.");
                var font = values.TryGetValue("font", out var fontValue) ? fontValue : "Arial";
                if (font.Length == 0 || font.Length > 64)
                    throw new FormatException("Font name is invalid.");
                return new TextElement(x, y, payload, size, font);
            }

            if (payloadKey == "micr")
                return new MicrElement(x, y, payload);

            if (!values.TryGetValue("w", out var widthValue) || !values.TryGetValue("h", out var heightValue))
                throw new FormatException("Images require positive w and h values.");
            var width = ParseInt(widthValue, "w");
            var height = ParseInt(heightValue, "h");
            if (width <= 0 || height <= 0)
                throw new FormatException("Image w and h must be positive.");
            if (payload.Length > 260 || payload.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new FormatException("Image asset name is invalid.");
            return new ImageElement(x, y, payload, width, height);
        }

        private static bool IsHeaderKey(string key)
        {
            return string.Equals(key, "x", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "y", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "w", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "h", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "size", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "font", StringComparison.OrdinalIgnoreCase);
        }

        private static int ParseInt(string value, string name)
        {
            if (!int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var result))
                throw new FormatException("Invalid integer value for " + name + ".");
            return result;
        }

        private static decimal ParseDecimal(string value, string name)
        {
            if (!decimal.TryParse(value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var result))
                throw new FormatException("Invalid numeric value for " + name + ".");
            return result;
        }

        private static string Decode(string value)
        {
            using (var bytes = new MemoryStream())
            {
                for (var index = 0; index < value.Length; index++)
                {
                    if (value[index] == '%')
                    {
                        if (index + 2 >= value.Length || !TryHex(value[index + 1], out var high) || !TryHex(value[index + 2], out var low))
                            throw new FormatException("Invalid percent encoding in payload.");
                        bytes.WriteByte((byte)((high << 4) | low));
                        index += 2;
                    }
                    else
                    {
                        var length = char.IsHighSurrogate(value[index]) ? 2 : 1;
                        if (length == 2 && (index + 1 >= value.Length || !char.IsLowSurrogate(value[index + 1])))
                            throw new FormatException("Invalid Unicode in payload.");
                        if (char.IsLowSurrogate(value[index]))
                            throw new FormatException("Invalid Unicode in payload.");
                        var encoded = StrictUtf8.GetBytes(value.Substring(index, length));
                        bytes.Write(encoded, 0, encoded.Length);
                        index += length - 1;
                    }
                }
                try
                {
                    return StrictUtf8.GetString(bytes.ToArray());
                }
                catch (DecoderFallbackException)
                {
                    throw new FormatException("Payload contains invalid UTF-8 percent encoding.");
                }
            }
        }

        private static bool TryHex(char value, out int result)
        {
            if (value >= '0' && value <= '9') result = value - '0';
            else if (value >= 'A' && value <= 'F') result = value - 'A' + 10;
            else if (value >= 'a' && value <= 'f') result = value - 'a' + 10;
            else { result = 0; return false; }
            return true;
        }
    }
}

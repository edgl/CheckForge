using System;
using System.Text;

namespace MICRForge.Core
{
    public static class MicrTokenParser
    {
        public static string ValidateAndNormalize(string value)
        {
            if (string.IsNullOrEmpty(value))
                throw new FormatException("MICR value must not be empty.");

            var normalized = new StringBuilder(value.Length);
            for (var index = 0; index < value.Length;)
            {
                var current = value[index];
                if (current >= '0' && current <= '9')
                {
                    normalized.Append(current);
                    index++;
                    continue;
                }

                if (current != '{')
                    throw new FormatException("MICR values may contain only digits and {T}, {O}, {A}, or {D} tokens.");
                var closing = value.IndexOf('}', index + 1);
                if (closing < 0)
                    throw new FormatException("MICR token is missing its closing brace.");
                var token = value.Substring(index, closing - index + 1);
                if (token != "{T}" && token != "{O}" && token != "{A}" && token != "{D}")
                    throw new FormatException("Unknown or invalid MICR token.");
                normalized.Append(token);
                index = closing + 1;
            }
            return normalized.ToString();
        }
    }
}

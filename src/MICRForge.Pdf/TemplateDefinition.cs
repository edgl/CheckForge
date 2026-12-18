using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MICRForge.Pdf
{
    /// <summary>Coordinates are absolute, measured from the top left of a Letter sheet.</summary>
    public sealed class TemplateDefinition
    {
        public string Units { get; set; } = "twips";
        public CheckBounds Check { get; set; }
        public TemplateStyle Defaults { get; set; }
        public Dictionary<string, TemplateElement> Fields { get; set; } = new Dictionary<string, TemplateElement>();
        public Dictionary<string, TemplateElement> Labels { get; set; } = new Dictionary<string, TemplateElement>();
        public Dictionary<string, TemplateImage> Images { get; set; } = new Dictionary<string, TemplateImage>();

        public static TemplateDefinition Parse(string json) =>
            TemplateJson.Convert<TemplateDefinition>(TemplateJson.Read(json));
    }

    public sealed class CheckBounds
    {
        public decimal Top { get; set; }
        public decimal Height { get; set; }
    }

    public class TemplateStyle
    {
        public string Font { get; set; }
        public decimal? FontSize { get; set; }
        public bool? Bold { get; set; }
        public bool? Italic { get; set; }
        public string Color { get; set; }
        public string Align { get; set; }
    }

    public sealed class TemplateElement : TemplateStyle
    {
        public decimal[] XY { get; set; }
        public decimal? Width { get; set; }
        public decimal? Height { get; set; }

        public TemplateElement() { }
        public TemplateElement(decimal x, decimal y) { XY = new[] { x, y }; }
    }

    public sealed class TemplateImage
    {
        public string File { get; set; }
        public decimal[] XY { get; set; }
        public decimal? Width { get; set; }
        public decimal? Height { get; set; }
        public string Fit { get; set; } = "Contain";
    }

    // Validate the original tokens before binding. In particular, a malformed print switch
    // must never silently take its default value or be coerced from a string.
    internal static class TemplateJson
    {
        // Host applications can customize JsonConvert.DefaultSettings. Keep the approved
        // form bytes independent of those settings, including naming and type metadata.
        internal static string Serialize(object value, Formatting formatting = Formatting.None)
        {
            using (var output = new StringWriter(System.Globalization.CultureInfo.InvariantCulture))
            {
                JsonSerializer.Create(new JsonSerializerSettings { Formatting = formatting }).Serialize(output, value);
                return output.ToString();
            }
        }

        internal static JToken Read(string json)
        {
            try
            {
                using (var reader = new JsonTextReader(new StringReader(json))
                {
                    DateParseHandling = DateParseHandling.None,
                    FloatParseHandling = FloatParseHandling.Decimal,
                    MaxDepth = 32
                })
                {
                    var token = JToken.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                    if (reader.Read()) throw new InvalidDataException("Expected one JSON document.");
                    return token;
                }
            }
            catch (JsonException e) { throw new InvalidDataException("Invalid JSON or repeated property.", e); }
        }

        internal static T Convert<T>(JToken token)
        {
            if (!(token is JObject)) throw new InvalidDataException("Expected a JSON object.");
            Validate(token, typeof(T));
            try
            {
                return token.ToObject<T>(JsonSerializer.Create(new JsonSerializerSettings
                {
                    MetadataPropertyHandling = MetadataPropertyHandling.Ignore,
                    MissingMemberHandling = MissingMemberHandling.Error
                }));
            }
            catch (JsonException e) { throw new InvalidDataException("Invalid job or layout property.", e); }
        }

        private static void Validate(JToken value, Type type)
        {
            var nullable = Nullable.GetUnderlyingType(type);
            if (value.Type == JTokenType.Null && (!type.IsValueType || nullable != null)) return;
            type = nullable ?? type;
            if (type == typeof(bool) && value.Type == JTokenType.Boolean ||
                type == typeof(int) && value.Type == JTokenType.Integer ||
                type == typeof(decimal) && (value.Type == JTokenType.Integer || value.Type == JTokenType.Float) ||
                type == typeof(string) && value.Type == JTokenType.String) return;

            bool list = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>);
            if ((type.IsArray || list) && value is JArray array)
            {
                foreach (var item in array)
                {
                    if (item.Type == JTokenType.Null) throw new InvalidDataException("An array entry is missing.");
                    Validate(item, list ? type.GetGenericArguments()[0] : type.GetElementType());
                }
                return;
            }
            if (!(value is JObject obj) || type == typeof(string) || type.IsArray || list || type.IsValueType)
                throw new InvalidDataException("Invalid JSON type for " + value.Path + ".");

            if (type.IsGenericType && type.GetGenericArguments().Length == 2)
            {
                var itemType = type.GetGenericArguments()[1];
                foreach (var entry in obj.Properties())
                {
                    if (itemType == typeof(TemplateElement) && entry.Value is JArray pair)
                        entry.Value = new JObject { ["XY"] = pair };
                    Validate(entry.Value, itemType);
                }
                return;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in obj.Properties())
            {
                const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
                var property = type.GetProperty(entry.Name, flags);
                if (property == null || !property.CanWrite || !seen.Add(entry.Name))
                    throw new InvalidDataException("Unknown or repeated property " + entry.Name + ".");
                Validate(entry.Value, property.PropertyType);
            }
        }
    }
}

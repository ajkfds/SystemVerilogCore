using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SystemVerilogCore.Ui
{
    /// <summary>
    /// Serialises an enum as its camelCase name (<c>Primary</c> → <c>"primary"</c>).
    ///
    /// <para>
    /// The UI tree crosses a JSON boundary into a webview, and the rest of this
    /// protocol (and the LSP wire in general) is camelCase. Using
    /// <see cref="JsonStringEnumConverter"/> directly would emit the C# member
    /// names, so a client would have to know both spellings. Reading is
    /// case-insensitive so an older client that sends <c>"Primary"</c> still
    /// works.
    /// </para>
    /// </summary>
    public sealed class CamelCaseEnumConverter<TEnum> : JsonConverter<TEnum>
        where TEnum : struct, Enum
    {
        /// <inheritdoc/>
        public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null) return default;

            if (reader.TokenType == JsonTokenType.Number)
            {
                // Tolerate a numeric enum value: a client that forgot to use the
                // name still describes a valid node.
                return (TEnum)Enum.ToObject(typeof(TEnum), reader.GetInt32());
            }

            string? text = reader.GetString();
            if (string.IsNullOrEmpty(text)) return default;

            // Case-insensitive so "Primary" and "primary" both resolve.
            return Enum.TryParse(text, ignoreCase: true, out TEnum parsed) ? parsed : default;
        }

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options)
        {
            string name = value.ToString();
            writer.WriteStringValue(char.ToLowerInvariant(name[0]) + name.Substring(1));
        }
    }
}

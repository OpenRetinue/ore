// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Ore.Content.Reading;

/// <summary>Reads each record with a <see cref="ShortFormAttribute"/> from its object or from the value of that member alone.</summary>
/// <param name="except">The record that is read as usual, since the converter for its short form asks for it.</param>
internal sealed class ShortFormJsonConverterFactory(Type? except = null) : JsonConverterFactory
{
    public override bool CanConvert(Type typeToConvert) => typeToConvert != except && typeToConvert.IsDefined(typeof(ShortFormAttribute), inherit: false);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
    {
        JsonSerializerOptions asUsual = new(options);
        asUsual.Converters[asUsual.Converters.IndexOf(this)] = new ShortFormJsonConverterFactory(typeToConvert);
        var converter = (JsonConverter)Activator.CreateInstance(
            typeof(Converter<>).MakeGenericType(typeToConvert), typeToConvert.GetCustomAttribute<ShortFormAttribute>()!.Member, asUsual)!;
        // Another one deeper inside of it can have its short form too.
        asUsual.TypeInfoResolver = asUsual.TypeInfoResolver?.WithAddedModifier(info =>
        {
            foreach (JsonPropertyInfo member in info.Properties.Where(member => member.PropertyType == typeToConvert))
            {
                member.CustomConverter ??= converter;
            }
        });
        return converter;
    }

    [SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Made by Activator.CreateInstance in the factory.")]
    private sealed class Converter<T>(string member, JsonSerializerOptions asUsual) : JsonConverter<T>, IHasShortForm
        where T : class
    {
        private readonly ConcurrentDictionary<T, T>? _shared = typeof(T).IsDefined(typeof(SharedWhenEqualAttribute), inherit: false) ? new() : null;

        public JsonTypeInfo Record => asUsual.GetTypeInfo(typeof(T));

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            T read = ReadOne(ref reader);
            return _shared is null ? read : _shared.GetOrAdd(read, read);
        }

        private T ReadOne(ref Utf8JsonReader reader)
        {
            if (reader.TokenType == JsonTokenType.StartObject)
            {
                return NestedJson.Read<T>(ref reader, asUsual);
            }
            try
            {
                return ReadAlone(ref reader);
            }
            catch (JsonException error)
            {
                // Its place is in the long form, which nobody wrote.
                throw new JsonException(ContentReader.MessageOf(error));
            }
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => JsonSerializer.Serialize(writer, value, asUsual);

        private T ReadAlone(ref Utf8JsonReader reader)
        {
            ArrayBufferWriter<byte> text = new();
            using (Utf8JsonWriter writer = new(text))
            {
                using var alone = JsonDocument.ParseValue(ref reader);
                writer.WriteStartObject();
                writer.WritePropertyName(member);
                alone.RootElement.WriteTo(writer);
                writer.WriteEndObject();
            }
            return JsonSerializer.Deserialize<T>(text.WrittenSpan, asUsual)!;
        }
    }
}

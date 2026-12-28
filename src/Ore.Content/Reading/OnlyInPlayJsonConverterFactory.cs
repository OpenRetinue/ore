// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Content.Reading;

internal sealed class OnlyInPlayJsonConverterFactory : JsonConverterFactory
{
    // JSON lets no variant of a record have a converter of its own, so ContentReader refuses those.
    public override bool CanConvert(Type typeToConvert) => typeToConvert.IsValueType && typeof(IOnlyInPlay).IsAssignableFrom(typeToConvert);

    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(typeof(Converter<>).MakeGenericType(typeToConvert))!;

    [SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Made by Activator.CreateInstance in the factory.")]
    private sealed class Converter<T> : JsonConverter<T>
        where T : notnull
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => throw Refusal();

        public override T ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw Refusal();

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => throw Refusal();

        private static JsonException Refusal() => new($"Content cannot say what {typeof(T).Name} it is. It is set in play.");
    }
}

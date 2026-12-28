// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Content;

/// <summary>Reads and writes a reference as its id, also as the key of a table.</summary>
public sealed class DefinitionReferenceJsonConverterFactory : JsonConverterFactory
{
    private static readonly DefinitionIdJsonConverter Ids = new();

    /// <summary>Whether the type is a <see cref="DefinitionReference{T}"/> of any kind of definition.</summary>
    public override bool CanConvert(Type typeToConvert) =>
        typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(DefinitionReference<>);

    /// <summary>Makes the converter that reads a reference of that kind from its id.</summary>
    public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
        (JsonConverter)Activator.CreateInstance(
            typeof(Converter<>).MakeGenericType(typeToConvert.GetGenericArguments()))!;

    [SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Made by Activator.CreateInstance in the factory.")]
    private sealed class Converter<T> : JsonConverter<DefinitionReference<T>>
        where T : class, IDefinition
    {
        public override DefinitionReference<T> Read(
            ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            new(Ids.Read(ref reader, typeof(DefinitionId), options));

        public override void Write(
            Utf8JsonWriter writer, DefinitionReference<T> value, JsonSerializerOptions options) =>
            Ids.Write(writer, value.Id, options);

        public override DefinitionReference<T> ReadAsPropertyName(
            ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            new(Ids.ReadAsPropertyName(ref reader, typeof(DefinitionId), options));

        public override void WriteAsPropertyName(
            Utf8JsonWriter writer, DefinitionReference<T> value, JsonSerializerOptions options) =>
            Ids.WriteAsPropertyName(writer, value.Id, options);
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Content;

/// <summary>Reads one value, or a list of them, for a member of a record where most have only one.</summary>
public sealed class OneOrMoreJsonConverter<T> : JsonConverter<IReadOnlyList<T>>, IReadsElements
{
    /// <summary>Reads a JSON array, or a single value as a list of one.</summary>
    public override IReadOnlyList<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType == JsonTokenType.StartArray
            ? NestedJson.Read<T[]>(ref reader, options)
            : [NestedJson.Read<T>(ref reader, options)];

    /// <summary>Writes the list as a JSON array, also when it has one value.</summary>
    public override void Write(Utf8JsonWriter writer, IReadOnlyList<T> value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value.ToArray(), options);
}

/// <summary>A converter for a list that reads each element as usual, so that references in them are found.</summary>
internal interface IReadsElements;

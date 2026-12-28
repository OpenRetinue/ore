// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Simulation.State;

/// <summary>Reads and writes a remembered identifier as <see cref="EntityIdJsonConverter"/> does.</summary>
public sealed class WeakIdJsonConverter : JsonConverter<WeakId>
{
    private static readonly EntityIdJsonConverter Identifiers = new();

    /// <inheritdoc/>
    public override WeakId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(Identifiers.Read(ref reader, typeof(EntityId), options));

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, WeakId value, JsonSerializerOptions options) =>
        Identifiers.Write(writer, value.Target, options);

    /// <inheritdoc/>
    public override WeakId ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(Identifiers.ReadAsPropertyName(ref reader, typeof(EntityId), options));

    /// <inheritdoc/>
    public override void WriteAsPropertyName(Utf8JsonWriter writer, WeakId value, JsonSerializerOptions options) =>
        Identifiers.WriteAsPropertyName(writer, value.Target, options);
}

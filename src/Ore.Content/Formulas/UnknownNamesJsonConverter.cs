// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content.References;

namespace Ore.Content.Formulas;

/// <summary>Stands in for <see cref="ConditionJsonConverter"/> where a game has given no names, so that a record can have a condition that such a game leaves out.</summary>
public sealed class UnknownNamesJsonConverter : JsonConverter<Condition>, IReadsReferences
{
    IEnumerable<Type> IReadsReferences.Kinds => [];

    /// <exception cref="JsonException">Always.</exception>
    public override Condition Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        throw new JsonException($"A condition can be read only with the names that it may use, from a {nameof(ConditionJsonConverter)}.");

    /// <summary>Writes the condition as the text that it was read from.</summary>
    public override void Write(Utf8JsonWriter writer, Condition value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString());
}

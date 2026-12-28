// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Ore.Simulation.State;

/// <summary>How the values of a kind are saved and read, and when they fall due.</summary>
internal sealed class ValueForm<T>(JsonTypeInfo<T> savedForm, Func<T, long?>? dueTick)
    where T : struct
{
    private readonly JsonTypeInfo<T> _savedForm = ReadExactly(savedForm);

    public DueTimes<T>? CreateDueTimes() => dueTick is null ? null : new DueTimes<T>(dueTick);

    /// <exception cref="JsonException">The value does not have the members of its type.</exception>
    public T Read(JsonElement saved)
    {
        try
        {
            return saved.Deserialize(_savedForm);
        }
        catch (JsonException error)
        {
            throw new JsonException($"{error.Message} If the type was changed, its version has to be raised.", error);
        }
    }

    public JsonElement Write(in T value) => JsonSerializer.SerializeToElement(value, _savedForm);

    /// <summary>Writes a value as it is now once it is asked to.</summary>
    public Func<JsonElement> WriteLater(T value) => () => Write(value);

    /// <summary>Writes a value with the number that names it, and whether it is still to be taken when it falls due.
    /// </summary>
    public void WriteRow(Utf8JsonWriter writer, ulong name, in T value, bool? isDue)
    {
        writer.WriteStartArray();
        writer.WriteNumberValue(name);
        JsonSerializer.Serialize(writer, value, _savedForm);
        if (isDue is { } due)
        {
            writer.WriteBooleanValue(due);
        }
        writer.WriteEndArray();
    }

    // JSON has no number for infinity or NaN, and .NET refuses to write them unless it may use their names. It would
    // also read a type that was changed without an error, with defaults for what is missing.
    private static JsonTypeInfo<T> ReadExactly(JsonTypeInfo<T> savedForm)
    {
        JsonSerializerOptions options = new(savedForm.Options)
        {
            TypeInfoResolver = savedForm.Options.TypeInfoResolver?.WithAddedModifier(RequireEveryMember),
            RespectRequiredConstructorParameters = true,
        };
        options.NumberHandling |= JsonNumberHandling.AllowNamedFloatingPointLiterals;
        return (JsonTypeInfo<T>)options.GetTypeInfo(typeof(T));
    }

    private static void RequireEveryMember(JsonTypeInfo type)
    {
        if (type.Kind != JsonTypeInfoKind.Object)
        {
            return;
        }
        type.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
        foreach (JsonPropertyInfo property in type.Properties)
        {
            // The option requires what only the constructor sets. .NET refuses to have that marked here.
            property.IsRequired |= property.Set is not null;
        }
    }
}

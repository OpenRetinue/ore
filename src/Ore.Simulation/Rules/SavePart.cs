// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Ore.Simulation.Rules;

/// <summary>What a mechanism keeps in a save of a world, as <see cref="RuleSchemaBuilder.AddToSave"/> declares it.</summary>
internal abstract class SavePart(string name)
{
    public string Name { get; } = name;

    /// <summary>Takes it from a world, or null for nothing.</summary>
    public abstract SavedPart? Take(in SaveScope scope);

    /// <summary>Gives it to a new world.</summary>
    /// <exception cref="JsonException">It was read from a text and does not fit.</exception>
    public abstract void Give(World world, SavedPart saved);
}

/// <inheritdoc/>
internal sealed class SavePart<T>(string name, JsonTypeInfo<T> savedForm, Func<SaveScope, T?> take, Action<World, T> give) : SavePart(name)
    where T : class
{
    public override SavedPart? Take(in SaveScope scope) => take(scope) is { } value ? new SavedValue(value, savedForm) : null;

    public override void Give(World world, SavedPart saved) => give(world, saved switch
    {
        SavedValue known => known.Value,
        SavedText text => text.Json.Deserialize(savedForm) ?? throw new JsonException($"'{Name}' of the save says nothing."),
        _ => throw new ArgumentException("It is of another kind.", nameof(saved)),
    });

    // Written only when the save is, which may be on another thread.
    private sealed class SavedValue(T value, JsonTypeInfo<T> form) : SavedPart
    {
        public T Value { get; } = value;

        public override void Write(Utf8JsonWriter writer) => JsonSerializer.Serialize(writer, Value, form);
    }
}

/// <summary>What a save has of one mechanism.</summary>
internal abstract class SavedPart
{
    public abstract void Write(Utf8JsonWriter writer);
}

/// <summary>The same as it was read, until a world with the mechanism is made from it.</summary>
internal sealed class SavedText(JsonElement json) : SavedPart
{
    public JsonElement Json { get; } = json;

    public override void Write(Utf8JsonWriter writer) => Json.WriteTo(writer);
}

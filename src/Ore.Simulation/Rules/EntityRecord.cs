// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ore.Simulation.Rules;

/// <summary>What lasts of an entity that is gone and is not as content makes it: its states and rules that last, to be laid over a new one with
/// <see cref="NewEntity.Record"/>. It holds names
/// and JSON, so it outlives the entity, the world and a change of the content. <see cref="WorldView.TakeRecord"/> takes one.</summary>
public sealed record EntityRecord
{
    /// <summary>The states, by the name of their kind.</summary>
    public IReadOnlyDictionary<string, RecordedValue> States { get; init => field = value ?? RecordedValue.None; } = RecordedValue.None;

    /// <summary>The rules, in the order in which they were attached.</summary>
    public IReadOnlyList<RecordedRule> Rules { get; init => field = value ?? []; } = [];
}

/// <summary>A value as its kind writes it. What was taken of a world is written when it is first asked for, which may be on another thread.</summary>
public sealed record RecordedValue
{
    // It is written as Value.
    [JsonIgnore]
    private readonly Lazy<JsonElement> _value;

    /// <param name="value">The value, or JSON's null for a state that content gives and that was lost.</param>
    /// <param name="version">The version of the saved form.</param>
    [JsonConstructor]
    public RecordedValue(JsonElement value, int version = 1) => (_value, Version) = (new(value), version);

    /// <param name="write">Writes something that nothing changes.</param>
    /// <param name="version">The version of the saved form.</param>
    internal RecordedValue(Func<JsonElement> write, int version) => (_value, Version) = (new(write, LazyThreadSafetyMode.PublicationOnly), version);

    /// <summary>The value, or JSON's null for a state that content gives and that was lost.</summary>
    public JsonElement Value => _value.Value;

    /// <summary>The version of the saved form.</summary>
    public int Version { get; }

    internal static IReadOnlyDictionary<string, RecordedValue> None { get; } = new Dictionary<string, RecordedValue>().AsReadOnly();
}

/// <summary>A rule that lasts.</summary>
/// <param name="Name">The name of the rule.</param>
/// <param name="Parameters">Its parameters.</param>
/// <param name="IsGiven">Whether content gives it to each entity of this kind. It is then there again, with the parameters of the day, and goes on with what it
/// has here. If content no longer gives it, it is gone.</param>
public sealed record RecordedRule(string Name, RecordedValue Parameters, bool IsGiven)
{
    /// <summary>Whether it has ended although content gives it, such as a trap that has gone off. It is then not given again.</summary>
    public bool HasEnded { get; init; }

    /// <summary>The place in <see cref="EntityRecord.Rules"/> of the one that attached it with <see cref="Lasts.WithRule"/>, or null if it ends by itself. It comes back only with
    /// that one, and ends with it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? EndsWith { get; init; }

    /// <summary>What it remembers, and the time that it has left.</summary>
    public IReadOnlyDictionary<string, RecordedValue> States { get; init => field = value ?? RecordedValue.None; } = RecordedValue.None;
}

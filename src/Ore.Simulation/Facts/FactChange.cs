// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Simulation.State;

namespace Ore.Simulation.Facts;

/// <summary>A change of a fact in content, such as what an answer does: <c>{ "fact": "rats_killed", "add": 1 }</c> or
/// <c>{ "fact": "speaker.mood", "to": "angry" }</c>.</summary>
public sealed record FactChange
{
    /// <param name="fact">The fact.</param>
    /// <param name="to">Its new value: true or false, a number, or a name.</param>
    /// <param name="add">What to add to a number instead.</param>
    /// <exception cref="ArgumentException">There is not one of the two, it does not fit the type of the fact, or the fact is one that is only read.</exception>
    public FactChange(FactName fact, JsonElement? to = null, float? add = null)
    {
        ArgumentNullException.ThrowIfNull(fact);
        if (to is null == add is null)
        {
            throw new ArgumentException($"A change of '{fact}' needs either 'to' or 'add'.", nameof(to));
        }
        if (fact.Fact.KeptBy is { } keeper)
        {
            throw new ArgumentException($"'{fact}' is set only by {keeper}.", nameof(fact));
        }
        if (add is not null && (fact.Fact.Type != FactType.Number || !float.IsFinite(add.Value)))
        {
            throw new ArgumentException($"{add} cannot be added to '{fact}'.", nameof(add));
        }
        (Fact, To, Add) = (fact, to, add);
        Value = to is { } given ? fact.Fact.Read(given) : add!.Value;
    }

    /// <summary>The fact that changes, with the role of whose it is.</summary>
    public FactName Fact { get; }

    /// <summary>The new value as content has written it, or null if <see cref="Add"/> says what to add.</summary>
    public JsonElement? To { get; }

    /// <summary>What is added to a number, below 0 to take away, or null if <see cref="To"/> has the new value.</summary>
    public float? Add { get; }

    [JsonIgnore]
    private float Value { get; }

    /// <summary>The request that makes the change, for those who have the roles.</summary>
    /// <exception cref="InvalidOperationException">Nobody has the role of the fact.</exception>
    public SetFact For(FactScope scope, EntityId source = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return new SetFact(Fact.Fact, Value, Fact.Role is { } role ? scope[role] : default, source) { Adds = Add is not null };
    }
}

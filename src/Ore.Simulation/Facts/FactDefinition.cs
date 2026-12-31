// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Content.Formulas;

namespace Ore.Simulation.Facts;

/// <summary>Something that a game remembers, with a name and a type, for conversations, quests and triggers to read and to set. Whether
/// somebody is dead or has a key is no fact, since the world knows it.</summary>
/// <remarks>In code every value is a number: 1 or 0 for a flag, and for a choice the place of the name, from 0.</remarks>
public sealed record FactDefinition : IDefinition
{
    /// <param name="id">The name, as a formula can hold it.</param>
    /// <param name="type">What the value is.</param>
    /// <param name="values">The names of a choice, in their order.</param>
    /// <param name="default">The value before it is set. Without it this is off, 0 or the first name.</param>
    /// <param name="of">What has a value.</param>
    /// <param name="onlyRises">Whether setting a lower value does nothing, so that telling something twice or too late does no harm.
    /// </param>
    /// <param name="resetsOnLoad">Whether it is as new after the load of a save at a waypoint.</param>
    /// <exception cref="ArgumentException">The name cannot be in a formula, a choice has no names or something else has, or the default
    /// does not fit the type.</exception>
    public FactDefinition(
        DefinitionId id,
        FactType type,
        IReadOnlyList<string>? values = null,
        JsonElement? @default = null,
        FactOwner of = FactOwner.World,
        bool onlyRises = false,
        bool resetsOnLoad = false)
    {
        if (!FormulaVariables.TryGetName(id, out string name))
        {
            throw new ArgumentException($"'{id}' cannot be the name of a fact. It needs letters, digits and underscores.", nameof(id));
        }
        if (type != FactType.Choice && values is not null)
        {
            throw new ArgumentException($"'{id}' has values, and is no choice.", nameof(values));
        }
        (Id, Name, Type, Values, Default, Of, OnlyRises, ResetsOnLoad) = (id, name, type, values, @default, of, onlyRises, resetsOnLoad);
        FormulaType = type switch
        {
            FactType.Flag => FormulaType.Flag,
            FactType.Number => FormulaType.Number,
            _ => FormulaType.Choice(values ?? []),
        };
        DefaultValue = @default is { } given ? Read(given) : 0;
    }

    /// <inheritdoc/>
    public DefinitionId Id { get; }

    internal string Name { get; }

    /// <summary>What its value is.</summary>
    public FactType Type { get; }

    /// <summary>The names of a choice in their order, by whose place code reads the value, or null for any other type.</summary>
    public IReadOnlyList<string>? Values { get; }

    /// <summary>The value before it is set as content has written it, or null for off, 0 or the first name. Code reads <see cref="DefaultValue"/>.</summary>
    public JsonElement? Default { get; }

    /// <summary>What has a value of its own, such as the world or each actor.</summary>
    public FactOwner Of { get; }

    /// <summary>Whether setting a lower value does nothing. It is not refused.</summary>
    public bool OnlyRises { get; }

    /// <summary>Whether a save at a waypoint leaves its value out, so that after the load it is as if nothing had set it. Within one world nothing is different for it, and a full save
    /// keeps it.</summary>
    public bool ResetsOnLoad { get; }

    /// <summary>The value before it is set.</summary>
    public float DefaultValue { get; }

    /// <summary>What keeps it, as a message names it, such as "the clock", or null for a fact that anybody may set. One that is kept is only read: content that changes it is a problem, and
    /// <see cref="SetFact"/> is refused. Whatever keeps it sets it in an operation, with <see cref="Rules.OperationChanges.SetFact"/>. Only code declares such a fact.</summary>
    [JsonIgnore]
    public string? KeptBy { get; init; }

    internal FormulaType FormulaType { get; }

    /// <summary>The value that a name of this choice stands for.</summary>
    /// <exception cref="ArgumentException">It is not one of its names.</exception>
    public float ValueOf(string name) => TryGetValue(name, out float value) ? value
        : throw new ArgumentException($"'{name}' is not a value of '{Id}'.", nameof(name));

    /// <summary>Reads a value that is written as a text: <c>true</c> or <c>false</c>, a number, or one of the names of a choice.</summary>
    public bool TryRead(string text, out float value)
    {
        ArgumentNullException.ThrowIfNull(text);
        value = 0;
        switch (Type)
        {
            case FactType.Flag:
                bool isFlag = bool.TryParse(text, out bool flag);
                value = flag ? 1 : 0;
                return isFlag;
            case FactType.Number:
                return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && float.IsFinite(value);
            default:
                return TryGetValue(text, out value);
        }
    }

    /// <summary>The value that content gives.</summary>
    /// <exception cref="ArgumentException">It does not fit the type.</exception>
    internal float Read(JsonElement given)
    {
        float value = 0;
        bool fits = Type switch
        {
            FactType.Flag => given.ValueKind is JsonValueKind.True or JsonValueKind.False,
            FactType.Number => given.ValueKind == JsonValueKind.Number && given.TryGetSingle(out value) && float.IsFinite(value),
            _ => given.ValueKind == JsonValueKind.String && TryGetValue(given.GetString()!, out value),
        };
        return !fits ? throw new ArgumentException($"{given.GetRawText()} is not a value of '{Id}'.", nameof(given))
            : given.ValueKind == JsonValueKind.True ? 1
            : value;
    }

    internal bool Fits(float value) => Type switch
    {
        FactType.Flag => value is 0 or 1,
        FactType.Number => float.IsFinite(value),
        _ => value >= 0 && value < FormulaType.Values.Count && value == MathF.Floor(value),
    };

    internal bool TryGetValue(string name, out float value)
    {
        for (int index = 0; index < FormulaType.Values.Count; index++)
        {
            if (FormulaType.Values[index] == name)
            {
                value = index;
                return true;
            }
        }
        value = 0;
        return false;
    }
}

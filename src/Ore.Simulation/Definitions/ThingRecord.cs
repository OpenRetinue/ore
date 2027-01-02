// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Definitions;

/// <summary>What lasts of something that was made from a definition, with all that it held. It says only what is not as the definition says, so the rest follows
/// the content of the day. It is data, so it outlives the world and a change of the content, and a screen can read it. <see cref="EntityDefinitions.TakeRecord"/>
/// takes one, and <see cref="EntityDefinitions.Make(ThingRecord, Navigation.NavigationPlace?, float, double)"/> makes the thing again.</summary>
/// <param name="Definition">The definition from which it was made.</param>
public record ThingRecord(DefinitionId Definition)
{
    /// <summary>Its name in the world, if it had one.</summary>
    public DefinitionId? Name { get; init; }

    /// <summary>Its states and rules that last and are not as new, or null if there are none.</summary>
    public EntityRecord? Record { get; init; }

    /// <summary>What it was made with, for an item with modifiers.</summary>
    public MadeItem? Made { get; init; }

    /// <summary>What it held, or null if that is what its definition says.</summary>
    public IReadOnlyList<HeldRecord>? Holds { get; init; }

    /// <summary>The same, but nothing that it held has a name, at any depth.</summary>
    internal ThingRecord WithoutNamesOfHeld() =>
        this with { Holds = Holds is { } holds ? [.. holds.Select(static held => (HeldRecord)held.WithoutNamesOfHeld() with { Name = null })] : null };

    /// <summary>Writes it as JSON in UTF-8, without what is as usual.</summary>
    public byte[] ToJson() => JsonSerializer.SerializeToUtf8Bytes(this, RecordForms.Thing);

    /// <summary>Reads what <see cref="ToJson"/> wrote.</summary>
    /// <exception cref="JsonException">It is no record.</exception>
    public static ThingRecord FromJson(ReadOnlySpan<byte> json) =>
        JsonSerializer.Deserialize(json, RecordForms.Thing) ?? throw new JsonException("It is no record of a thing.");
}

/// <summary>An item that somebody or something held.</summary>
/// <param name="Definition">The definition from which it was made.</param>
public sealed record HeldRecord(DefinitionId Definition) : ThingRecord(Definition)
{
    /// <summary>How many it stood for.</summary>
    public int Count { get; init => field = Math.Max(1, value); } = 1;

    /// <summary>The names of the slots in which it was worn, or none if it was carried.</summary>
    public IReadOnlyList<string> Slots { get; init => field = value ?? []; } = [];

    /// <summary>Its place in the grid of the holder, if that has one.</summary>
    public GridCell? Cell { get; init; }
}

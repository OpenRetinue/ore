// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;

namespace Ore.Simulation.Items;

/// <summary>Which slot of a kind an item takes when it is put on and nobody names one.</summary>
public enum EquipmentFill
{
    /// <summary>The first free one that takes it, and else the first in exchange.</summary>
    [JsonStringEnumMemberName("free_or_first")]
    FreeOrFirst,

    /// <summary>The first free one that takes it, and else the last in exchange.</summary>
    [JsonStringEnumMemberName("free_or_last")]
    FreeOrLast,

    /// <summary>The first free one that takes it. Nothing comes off for it.</summary>
    [JsonStringEnumMemberName("free")]
    Free,

    /// <summary>Always the first, in exchange for what is worn there, also if another is free.</summary>
    [JsonStringEnumMemberName("first")]
    First,
}

/// <summary>
/// The slots that somebody wears things in, such as those of a humanoid, each with a kind that says what fits there. An item has one too if others are set
/// into it, such as the gems of a sword. Kinds and names are those of the game. Content has them in the folder <c>equipment</c>, and an entity names its own.
/// </summary>
/// <param name="Id">Its name.</param>
public sealed record EquipmentLayout(DefinitionId Id) : IDefinition
{
    /// <summary>The kind of each slot by its name, in the order in which an item looks for a free one.</summary>
    public OrderedDictionary<string, DefinitionId> Slots { get; init; } = [];

    /// <summary>Sets of slots of which one is in use at a time, such as a sword with a shield, and a bow. They are chosen with <see cref="ChooseSet"/>, and the
    /// rules of what is worn in the others sleep. A slot in none is always in use.</summary>
    public IReadOnlyList<IReadOnlyList<string>> Sets { get; init; } = [];

    /// <summary>Which slot is taken, by the kind of the slots. Without an entry it is <see cref="EquipmentFill.FreeOrFirst"/> for somebody and
    /// <see cref="EquipmentFill.Free"/> for an item that others are set into.</summary>
    public OrderedDictionary<string, EquipmentFill> Fills { get; init; } = [];
}

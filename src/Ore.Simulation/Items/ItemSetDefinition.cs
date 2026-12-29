// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Items;

/// <summary>Items that belong together, such as an armour of several pieces: whoever wears some of them has rules by their number. An item names it with
/// <see cref="EntityDefinition.ItemSet"/>. It has nothing to do with the sets of weapons of an <see cref="EquipmentLayout"/>.</summary>
/// <param name="Id">The name.</param>
public sealed record ItemSetDefinition(DefinitionId Id) : IDefinition
{
    /// <summary>What its wearer gets. All steps whose <see cref="ItemSetStep.Pieces"/> have the number of pieces worn count at once.</summary>
    public IReadOnlyList<ItemSetStep> Steps { get; init; } = [];
}

/// <summary>A piece of an <see cref="ItemSetDefinition"/>, which counts once however many of its items somebody wears.</summary>
/// <param name="Name">The <see cref="EntityDefinition.SetPiece"/> of its items, or the id of an item that has none.</param>
/// <param name="Items">The items that are this piece, such as a plain and a fine helmet, in the order of their ids.</param>
public sealed record ItemSetPiece(DefinitionId Name, IReadOnlyList<EntityDefinition> Items);

/// <summary>What the wearer of an <see cref="ItemSetDefinition"/> gets with some numbers of pieces.</summary>
/// <param name="Pieces">The numbers of pieces with which it counts. Without a <see cref="LevelRange.Most"/> it adds to the steps after it, and otherwise a later one can take its place.</param>
public sealed record ItemSetStep(LevelRange Pieces)
{
    /// <summary>The rules, which act for the wearer as those of an item do. The names only serve to tell them apart.</summary>
    public OrderedDictionary<string, RuleParameters> Gives { get; init; } = [];
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Frozen;
using Ore.Content;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>A modifier that an item can be made with: which items it fits, at which levels and rarities, which others it
/// keeps away, what it rolls and what it gives.</summary>
/// <typeparam name="TGift">What a modifier gives its item, such as rules that contribute.</typeparam>
public sealed record ItemModifier<TGift>(DefinitionId Id, ModifierSlot Slot) : IDefinition
{
    /// <summary>The item levels it appears at.</summary>
    public LevelRange Levels { get; init; } = LevelRange.Any;

    /// <summary>How likely it is against the other modifiers that fit. 0 is never picked, though it can be named.</summary>
    public double Weight { get; init; } = 1;

    /// <summary>Groups of marks. The item has to share at least one mark with every group, such as a kind of item and a skill.
    /// No groups fits every item.</summary>
    public IReadOnlyList<IReadOnlyList<DefinitionId>> Fits { get; init; } = [];

    /// <summary>The rarities it appears with. None means every rarity.</summary>
    public IReadOnlyList<DefinitionId> Rarities { get; init; } = [];

    /// <summary>Its family. Two modifiers of one family never meet on an item.</summary>
    public string? Family { get; init; }

    /// <summary>The families that it keeps away from its item, and that keep it away.</summary>
    public IReadOnlyList<string> Excludes { get; init; } = [];

    /// <summary>What it rolls when the item is made, by names under which <see cref="PickedModifier.Values"/> keeps the numbers.</summary>
    public IReadOnlyDictionary<string, ModifierRoll> Rolls { get; init; } = FrozenDictionary<string, ModifierRoll>.Empty;

    /// <summary>What it gives its item, each under a key, so that a modifier that inherits can change or remove it.</summary>
    public IReadOnlyDictionary<string, TGift> Gives { get; init; } = FrozenDictionary<string, TGift>.Empty;

    /// <summary>Whether an item with <paramref name="marks"/> has a mark of every group of <see cref="Fits"/>.</summary>
    public bool FitsMarks(IReadOnlySet<DefinitionId> marks)
    {
        return MarkGroups.Fit(Fits, marks);
    }

    /// <summary>Whether this and another can never be on one item, by <see cref="Family"/> and <see cref="Excludes"/>.</summary>
    internal bool IsKeptFrom(ItemModifier<TGift> other) => Keeps(this, other) || Keeps(other, this);

    private static bool Keeps(ItemModifier<TGift> one, ItemModifier<TGift> other) =>
        other.Family is { } family && (string.Equals(one.Family, family, StringComparison.Ordinal) || one.Excludes.Contains(family));

    /// <summary>Rolls its numbers, those that <paramref name="here"/> names within what it says.</summary>
    internal Dictionary<string, float> Roll(RandomNumbers random, IReadOnlyDictionary<string, ModifierRoll>? here = null)
    {
        Dictionary<string, float> values = new(Rolls.Count, StringComparer.Ordinal);
        // In the order of their names, so that a draw does not depend on how a dictionary is laid out.
        foreach ((string name, ModifierRoll roll) in Rolls.OrderBy(static one => one.Key, StringComparer.Ordinal))
        {
            values.Add(name, (here?.TryGetValue(name, out ModifierRoll range) == true ? range with { Whole = roll.Whole } : roll).Draw(random));
        }
        return values;
    }
}

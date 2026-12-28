// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Items.Modifiers;

/// <summary>What an item was made with, which it keeps as the rule <c>items:made</c>. Only <see cref="ItemModifiers.Change"/> gives it another one: its
/// effects, name and value are worked out from it with the content of the day.</summary>
/// <param name="Level">Its item level.</param>
/// <param name="Rarity">Its rarity, or the default for none.</param>
/// <param name="Modifiers">Its modifiers with what each rolled.</param>
public sealed record MadeItem(int Level, DefinitionId Rarity, IReadOnlyList<PickedModifier> Modifiers) : RuleParameters
{
    /// <summary>Whether the other has the same level and rarity, and the same modifiers in the same order with the same numbers.</summary>
    public bool Equals(MadeItem? other) =>
        other is not null && Level == other.Level && Rarity == other.Rarity && Modifiers.Count == other.Modifiers.Count
        && Modifiers.Zip(other.Modifiers).All(static pair => pair.First.IsAlike(pair.Second));

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Level, Rarity, Modifiers.Count);
}

internal sealed class MadeItemRule : Rule<MadeItem>
{
    internal const string Name = "items:made";

    protected internal override Lifetime? GetLifetime(MadeItem parameters) => Lifetime.UntilRemoved;
}

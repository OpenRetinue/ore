// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Trade;

/// <summary>Something of which a store never runs out.</summary>
/// <param name="What">The definition of the item.</param>
/// <param name="Count">How many of it lie there at once.</param>
/// <param name="Made">What each is made with, or null.</param>
internal sealed record EndlessGood(DefinitionId What, int Count, MadeItem? Made);

/// <summary>Looks after a group of a store from when it is drawn until it is drawn anew.</summary>
/// <param name="Group">The group.</param>
/// <param name="Endless">What never runs out.</param>
internal sealed record KeptStock(DefinitionId Group, IReadOnlyList<EndlessGood> Endless) : RuleParameters
{
    public bool Equals(KeptStock? other) => other is not null && Group == other.Group && Endless.SequenceEqual(other.Endless);

    public override int GetHashCode() => HashCode.Combine(Group, Endless.Count);
}

/// <param name="IsAsked">Whether new goods are on their way.</param>
/// <param name="IsStale">Whether something has left since they were asked for.</param>
internal readonly record struct KeptStockState(bool IsAsked, bool IsStale);

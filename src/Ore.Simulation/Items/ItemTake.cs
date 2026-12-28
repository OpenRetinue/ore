// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>So many items of a kind that are used up, for <see cref="MoveItems.Takes"/>.</summary>
/// <param name="What">The id of their definition, or one of its marks.</param>
/// <param name="Count">How many. A pile counts for as many as are in it.</param>
/// <param name="From">Who holds them, also in a bag, or a group for all of its members who are not away.</param>
public readonly record struct ItemTake(DefinitionId What, int Count, EntityId From)
{
    /// <summary>Whether what is worn counts too.</summary>
    public bool TakesWorn { get; init; }

    /// <summary>Whether what is worn goes only after all that is not, also after that of others in the group. It needs <see cref="TakesWorn"/>.</summary>
    public bool WornLast { get; init; }
}

/// <summary>Items that <see cref="MoveItems.Takes"/> uses up. When it has happened, whoever held them is told it. An item of which none is
/// left has ended, and can be read until the next step begins.</summary>
/// <param name="Item">The item or pile.</param>
/// <param name="From">Who holds it, which is the bag for what is in one.</param>
/// <param name="Count">How many of it.</param>
public readonly record struct ItemTaken(EntityId Item, EntityId From, int Count);

/// <summary>The <see cref="Rules.Refusal.Subject"/> of <see cref="ItemRefusals.NotEnoughItems"/>.</summary>
/// <param name="Takes">Each take that cannot be met, with how many are missing as its <see cref="ItemTake.Count"/>.</param>
public sealed record MissingItems(IReadOnlyList<ItemTake> Takes)
{
    /// <inheritdoc/>
    public override string ToString() =>
        string.Join(", ", Takes.Select(static take => string.Create(CultureInfo.CurrentCulture, $"{take.Count} {take.What}")));
}

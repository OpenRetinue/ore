// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>What came of <see cref="MoveItems"/>.</summary>
/// <param name="Moves">What each item did, in the order of the request.</param>
public readonly record struct ItemsMoved(IReadOnlyList<ItemMoved> Moves)
{
    /// <summary>What <see cref="MoveItems.Takes"/> has used up.</summary>
    public IReadOnlyList<ItemTaken> Taken => Plan?.Taken ?? (IReadOnlyList<ItemTaken>)[];

    /// <summary>What has become an amount, with how many did not fit and stay where they were.</summary>
    public IReadOnlyList<ItemBecameAmount> Became => Plan?.Became ?? (IReadOnlyList<ItemBecameAmount>)[];

    /// <summary>What was paid, with how much of it did not fit.</summary>
    public IReadOnlyList<AmountPaid> Paid => Plan?.Payments.All ?? (IReadOnlyList<AmountPaid>)[];

    // Those of the request itself come first.
    internal IReadOnlyList<AmountPaid> PaidAsAsked(in MoveItems request) => request.Payments is { Count: > 0 } own ? [.. Paid.Skip(own.Count)] : Paid;

    internal PlannedMoves? Plan { get; init; }

    internal IReadOnlyList<(EntityId Item, EntityId Holder, GridCell? Cell)>? Cells { get; init; }
}

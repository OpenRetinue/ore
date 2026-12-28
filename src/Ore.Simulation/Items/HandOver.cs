// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>An order to walk up to somebody and give them an item. Content calls it <c>items:hand-over</c>.</summary>
/// <remarks>
/// They follow whoever gets it until they are in reach, for as long as the order lasts. The item is theirs until the time of the hand is over, and what they wear comes off only then.
/// It fills the piles of the other and gives what finds room there, and <see cref="HandedOver"/> says how many stayed. It is refused beforehand if the other is dead or gone or has no room.
/// If that comes about on the way, or the item gets elsewhere, it ends as failed, and <see cref="HandOverRefused"/> is told.
/// Whether the other may have the item at all is said by rules that <see cref="IRefuse{TRequest}"/> of <see cref="MoveItems"/>.
/// </remarks>
/// <param name="Item">What to give, which they have themselves or in a bag of theirs.</param>
/// <param name="To">Who gets it, or a thing that holds items, such as a chest, with a body or with life.</param>
/// <param name="Speed">How fast to walk there, in metres per second.</param>
public sealed record HandOver(EntityId Item, EntityId To, float Speed) : RuleParameters
{
    /// <summary>How many of a pile, or null for all. If there are fewer in the end, those go.</summary>
    public int? Count { get; init; }
}

/// <summary>Somebody stands before somebody else and holds an item out to them, such as for a clip. It is told to both.</summary>
/// <param name="Who">Who gives it.</param>
/// <param name="To">Who gets it.</param>
/// <param name="Item">The item.</param>
/// <param name="Seconds">How long it takes until the other has it.</param>
public readonly record struct HandingOver(EntityId Who, EntityId To, EntityId Item, float Seconds);

/// <summary>Somebody has given an item to somebody else. It is told to both.</summary>
/// <param name="Who">Who gave it.</param>
/// <param name="To">Who got it.</param>
/// <param name="Item">The item, which is gone if all of it went into piles that the other had.</param>
/// <param name="Count">How many the other got.</param>
/// <param name="Stayed">How many of it are still with whoever gave it.</param>
public readonly record struct HandedOver(EntityId Who, EntityId To, EntityId Item, int Count, int Stayed);

/// <summary>Somebody was on their way to give an item to somebody else and cannot. It is told to both, or to the one alone if the other does not exist any more.</summary>
/// <param name="Who">Who was to give it.</param>
/// <param name="To">Who was to get it.</param>
/// <param name="Item">The item.</param>
/// <param name="Why">Why not.</param>
public readonly record struct HandOverRefused(EntityId Who, EntityId To, EntityId Item, Refusal Why);

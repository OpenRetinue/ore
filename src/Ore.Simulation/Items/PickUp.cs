// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>An order to go to an item on the ground and pick it up. Content calls it <c>items:pick-up</c>.</summary>
/// <remarks>
/// It fills the piles that they carry and takes what finds room, and <see cref="PickedUp"/> says how many stayed. It ends as failed, and
/// <see cref="PickUpRefused"/> is told, if there is no room or no way, or once somebody else has the item. Until the hand has closed nothing is taken.
/// Whether they may have the item at all is said by rules that <see cref="IRefuse{TRequest}"/> of <see cref="MoveItems"/>, so that no other
/// way of moving it gets around them.
/// </remarks>
/// <param name="Item">What to pick up.</param>
/// <param name="Speed">How fast to walk there, in metres per second.</param>
public sealed record PickUp(EntityId Item, float Speed) : RuleParameters;

/// <summary>Somebody stands at an item and closes their hand on it, such as for a clip. It is told to them.</summary>
/// <param name="Who">Who picks it up.</param>
/// <param name="Item">The item.</param>
/// <param name="Seconds">How long it takes until they have it.</param>
public readonly record struct PickingUp(EntityId Who, EntityId Item, float Seconds);

/// <summary>Somebody has picked something up. It is told to them.</summary>
/// <param name="Who">Who picked it up.</param>
/// <param name="Item">The item, which is gone if all of it went into piles that they had.</param>
/// <param name="Count">How many they got.</param>
/// <param name="Stayed">How many still lie there, since there was no room for them.</param>
public readonly record struct PickedUp(EntityId Who, EntityId Item, int Count, int Stayed);

/// <summary>Somebody was to pick something up and cannot. It is told to them.</summary>
/// <param name="Who">Who tried.</param>
/// <param name="Item">The item.</param>
/// <param name="Why">Why not.</param>
public readonly record struct PickUpRefused(EntityId Who, EntityId Item, Refusal Why);

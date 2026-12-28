// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <param name="Step">What it does now.</param>
/// <param name="Walk">The present walk, or the default.</param>
/// <param name="Place">The place around the target, or null without one.</param>
/// <param name="Middle">Where the target was at the last look, or when the places were offered.</param>
/// <param name="IsInReach">What was told last.</param>
/// <param name="Tried">How many walks in a row did not get to a place. As many of the nearest places are left out of the next choice.</param>
/// <param name="StayedAt">Where they have stayed near on the way to their place, within reach of the target.</param>
/// <param name="StayedSince">The tick since when, over all their tries, or null if they come on or are not within reach.</param>
/// <param name="Stance">How they stand at their place.</param>
/// <param name="RunSpeed">How fast they run, or null if they do not yet.</param>
/// <param name="Blow">The blow after which they give room to somebody who waits, or the default.</param>
/// <param name="Ring">What was around the target when they last looked whether they can give room, or null if they have not since it moved.</param>
/// <param name="Vain">What stood around the target when they last found no place that they can get to, or null if they have not.</param>
/// <param name="VainSince">The tick in which they noted that.</param>
/// <param name="WaitsSince">The tick since when they have waited for a place, or null once they have come into reach from one.</param>
/// <param name="ClaimedAt">Where the target was when they claimed their turn.</param>
/// <param name="Beside">How many were beside them when they were stopped on the way without a turn.</param>
/// <param name="Gap">How far they were from the target at the last look at which they came nearer for a blow, or null if they do not.</param>
internal readonly record struct ApproachState(
    ApproachStep Step, WeakId Walk, PlaceAround? Place, Vector3 Middle, bool IsInReach, int Tried,
    Vector3 StayedAt = default, long? StayedSince = null, ApproachStance Stance = default,
    float? RunSpeed = null, WeakId Blow = default, ApproachRing? Ring = null, ApproachStanders? Vain = null, long VainSince = 0, long? WaitsSince = null,
    Vector3 ClaimedAt = default, int Beside = 0, ApproachGap? Gap = null);

/// <param name="Distance">From middle to middle along the ground, in metres.</param>
/// <param name="Since">The tick of the look.</param>
internal readonly record struct ApproachGap(float Distance, long Since);

/// <param name="Others">The places of the others, and which of them are still on the way.</param>
/// <param name="Additions">How often ground had been opened or added in the world.</param>
internal readonly record struct ApproachRing(float Others, long Additions);

/// <param name="Middle">Where the target is.</param>
/// <param name="Around">The sum of where those who keep their places near it stand.</param>
/// <param name="Beside">The same of those who stand in the way of whoever looks.</param>
/// <param name="Count">How many both are.</param>
/// <param name="Additions">How often ground had been opened or added in the world.</param>
internal readonly record struct ApproachStanders(Vector3 Middle, Vector3 Around, Vector3 Beside, int Count, long Additions);

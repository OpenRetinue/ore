// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Formations;

/// <param name="Leader">Whom the places are around.</param>
/// <param name="Middle">Where they are laid around.</param>
/// <param name="Facing">How they are turned.</param>
/// <param name="IsWalking">Whether the leader was on a walk then.</param>
/// <param name="Followers">Who has which place, or null before the first leader.</param>
/// <param name="Trail">Where the leader has walked, the oldest point first.</param>
internal readonly record struct FormationState(
    WeakId Leader, Vector3 Middle, float Facing, bool IsWalking, IReadOnlyList<Follower>? Followers, IReadOnlyList<Vector3>? Trail)
{
    /// <summary>The platform on which the leader is, on the way or at rest. The middle, the facing and the trail are then as on its deck.</summary>
    public WeakId Deck { get; init; }

    /// <summary>What to add to the direction of <see cref="FaceFormation"/> to have it as the facing is, since it turns along with a deck.</summary>
    public float TurnOfAsked { get; init; }
}

/// <param name="Who">The follower.</param>
/// <param name="Number">The number of the place in the formation, or one past these for a follower without one.</param>
/// <param name="Place">Where to stand.</param>
internal readonly record struct Follower(WeakId Who, int Number, KeptPlace Place);

internal enum FormationTimer
{
    Look,
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Movement;

/// <summary>How far a walker has come along its path. Save it with the walker.</summary>
/// <param name="NextCorner">The index of the corner that it walks to.</param>
/// <param name="LeastMetersLeft">How short the rest of its path has become, over all corners.</param>
/// <param name="StalledSeconds">For how long it has come no nearer to the goal.</param>
/// <param name="StayedAt">The place that it has stayed near.</param>
/// <param name="StayedSeconds">For how long it has stayed there.</param>
/// <param name="HeldUpSeconds">For how much of <paramref name="StalledSeconds"/> it has stayed about as near to the goal as it had come. It starts anew once it is pushed away.</param>
public readonly record struct PathProgress(
    int NextCorner, float LeastMetersLeft, float StalledSeconds, Vector3 StayedAt = default, float StayedSeconds = 0, float HeldUpSeconds = 0)
{
    /// <summary>For the path of a new order, or of a new try after <see cref="WalkStatus.Stalled"/>. A walker that gets a new path
    /// on its way uses <see cref="PathFollowing.ContinueOnNewPath"/>, or else it forgets how long it has been stuck and never
    /// pushes. The first corner of a path is where the walker sets out.</summary>
    public static PathProgress Start => new(1, float.MaxValue, 0);
}

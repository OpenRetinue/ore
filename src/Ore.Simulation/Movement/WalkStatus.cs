// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Movement;

/// <summary>How a walk along a path stands.</summary>
public enum WalkStatus
{
    /// <summary>The walker is on the way.</summary>
    Walking,

    /// <summary>
    /// The walker was pushed to where it cannot walk straight to its next corner. It needs a new path, and its progress
    /// goes on with <see cref="PathFollowing.ContinueOnNewPath"/>.
    /// </summary>
    OffPath,

    /// <summary>The walker is at the goal.</summary>
    Arrived,

    /// <summary>The walker is near the goal and comes no nearer, for example because somebody stands there.</summary>
    StoppedNearGoal,

    /// <summary>
    /// The walker has not come forward for a long time, or has stayed in one place. One that goes back and forth
    /// between two places far apart is not found.
    /// </summary>
    Stalled,
}

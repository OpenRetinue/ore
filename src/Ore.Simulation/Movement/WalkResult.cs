// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Movement;

/// <summary>How a <see cref="Walk"/> ended.</summary>
public enum WalkResult
{
    /// <summary>The body is within range of a goal.</summary>
    Arrived,

    /// <summary>It is near the goal and came no nearer, for example because somebody stands there.</summary>
    StoppedNearGoal,

    /// <summary>No path leads to any goal.</summary>
    NoPath,

    /// <summary>It did not come forward for too long, or the ground that it needs was not there in time.</summary>
    GaveUp,

    /// <summary>Another walk has taken its place, and goes on from where this one was.</summary>
    Replaced,

    /// <summary>Something else that moves bodies has taken this one, such as a throw.</summary>
    Taken,

    /// <summary>The body was put somewhere else, as by <see cref="PutBodies"/>.</summary>
    Put,

    /// <summary>Anything else ended it, such as the rule that started it, or the body left or went down.</summary>
    Cancelled,
}

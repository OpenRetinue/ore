// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Movement;

/// <summary>What a walk waits for that goes on by itself.</summary>
public enum WalkWait
{
    /// <summary>It does not wait.</summary>
    Nothing,

    /// <summary>The walker rides on a platform and no way on the deck leads to its goal, or the deck has no ground that is loaded. It walks once the platform has arrived.</summary>
    Ride,
}

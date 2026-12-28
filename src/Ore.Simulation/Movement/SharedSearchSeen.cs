// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;

namespace Ore.Simulation.Movement;

/// <summary>How far the shared search has come that a walk waits for, on which ground and to which goal, so that a loaded world goes on from there. One was lost if
/// the goal or the ground has changed while the walk waited.</summary>
internal readonly record struct SharedSearchSeen(long Nodes, GroundSeen Ground, NavigationPlace Goal, float Range, bool WasLost);

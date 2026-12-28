// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


namespace Ore.Simulation.Movement;

/// <summary>How often the world has seen the ground change, in its own count, which the save keeps. A navigator counts for itself, and
/// one that is made for a loaded world starts again.</summary>
internal readonly record struct GroundSeen(long Revision, long Additions, long CostChanges = 0);

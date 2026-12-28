// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>What a save keeps of the world itself.</summary>
internal readonly record struct WorldState(long Tick, int TicksPerSecond, RandomState Random, long NextOrder);

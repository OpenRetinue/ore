// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Physics;
using Ore.Physics.Ragdolls;
using Ore.Simulation.Ragdolls;

namespace Ore.Simulation;

/// <summary>What a world uses for what is solid and for finding bodies near each other.</summary>
/// <param name="Ground">Knows what is solid, for <see cref="WorldView.IsClear(System.Numerics.Vector3, System.Numerics.Vector3)"/>. Without it
/// everybody sees through walls.</param>
/// <param name="SpatialIndexes">Makes the indexes in which the world finds bodies by their place. Without it each search tests every
/// body.</param>
/// <param name="Ragdolls">Lets the dead fall, for a game with <see cref="RagdollRules.AddRagdolls"/>. It is emptied when the world
/// is made, and serves this world alone. Without it they lie where they died.</param>
public sealed record WorldPhysics(ISolidGround? Ground = null, ISpatialIndexProvider? SpatialIndexes = null, IRagdollWorld? Ragdolls = null);

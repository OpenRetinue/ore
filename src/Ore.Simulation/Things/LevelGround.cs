// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Things;

/// <summary>Makes its owner a piece of the ground of the level that is there only in some positions of its <see cref="Mechanism"/>, such as a bridge that falls or rubble that is
/// cleared. Content calls it <c>things:ground</c>. The owner is a thing of a level with a volume, which is the space on the piece.</summary>
/// <remarks>The ground is gone as soon as the thing begins to leave the position, and back once it has arrived. It waits for nobody: whoever stands on it as it goes comes to the
/// nearest open ground. While its owner is dead, and once it is removed, it is gone.</remarks>
/// <param name="In">The positions in which the ground is there, or null for all of them, also without a mechanism.</param>
public sealed record LevelGround(IReadOnlyList<string>? In = null) : RuleParameters
{
    /// <summary>Whether it has a floor that comes and goes with it, see <see cref="Levels.FindStops"/>. If not, such as for rubble, it is only solid, and the floor below stays
    /// as it is.</summary>
    public bool Walked { get; init; } = true;

    /// <summary>Whether that floor is to join other ground. If not, nobody is told that it does not.</summary>
    public bool Joins { get; init; } = true;

    /// <summary>The terrain of that floor, or null for plain ground.</summary>
    public DefinitionReference<TerrainDefinition>? Terrain { get; init; }
}

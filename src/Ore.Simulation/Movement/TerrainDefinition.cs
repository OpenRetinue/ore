// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;

namespace Ore.Simulation.Movement;

/// <summary>A terrain of the ground, such as a swamp or a road, whose name a navigation mesh gives to its triangles.</summary>
public sealed record TerrainDefinition : IDefinition
{
    /// <summary>The name, which the navigation mesh gives to its triangles.</summary>
    public required DefinitionId Id { get; init; }

    /// <summary>A factor on how fast somebody moves there by their own will, above 0. Rules contribute to it, see <see cref="TerrainSpeed"/>.</summary>
    public float Speed { get; init; } = 1;

    /// <summary>What a metre there costs a path, where a metre of plain ground costs 1, or null for the time that it takes at <see cref="Speed"/>, at least 1. The same for everybody.</summary>
    public float? PathCost { get; init; }
}

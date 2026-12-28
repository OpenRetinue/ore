// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Exploration;

/// <summary>A floor of a region, which has squares of its own.</summary>
/// <param name="Region">The name of the region.</param>
/// <param name="Floor">The <see cref="Regions.Piece.Floor"/> of its pieces, or null for those without one.</param>
public readonly record struct ExploredLayer(string Region, string? Floor = null);

/// <summary>A rectangle of squares, with the first and the last of them. The square 0, 0 begins at the origin of the world and goes on along X and Z.</summary>
/// <param name="MinX">The first along X.</param>
/// <param name="MinZ">The first along Z.</param>
/// <param name="MaxX">The last along X.</param>
/// <param name="MaxZ">The last along Z.</param>
public readonly record struct SquareArea(int MinX, int MinZ, int MaxX, int MaxZ)
{
    /// <summary>How many squares it has along X.</summary>
    public int Width => MaxX - MinX + 1;

    /// <summary>How many squares it has along Z.</summary>
    public int Depth => MaxZ - MinZ + 1;

    internal SquareArea With(int x, int z) => new(Math.Min(MinX, x), Math.Min(MinZ, z), Math.Max(MaxX, x), Math.Max(MaxZ, z));

    internal static SquareArea None => new(int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
}

/// <summary>Told to the world when squares were uncovered, or farther than before, so that whoever draws them draws only these again.</summary>
/// <param name="World">The <see cref="World.Entity"/>.</param>
/// <param name="Layer">Where they are.</param>
/// <param name="Squares">The smallest rectangle around them. Others in it may be as they were.</param>
public readonly record struct AreaExplored(State.EntityId World, ExploredLayer Layer, SquareArea Squares);

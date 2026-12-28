// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using Ore.Content;

namespace Ore.Simulation.Regions;

/// <summary>
/// A piece of a region, which wakes and falls asleep as a whole, such as a room, a cellar or a stretch of open land. The region is the
/// name of its file or folder, as in <c>pieces/castle.json</c> or <c>pieces/castle/cellar.json</c>.
/// </summary>
/// <param name="Id">Its id, which no other piece of the game has.</param>
/// <param name="Min">The lowest corner of its box, in the world frame.</param>
/// <param name="Max">The highest corner.</param>
/// <param name="Links">Where it joins other pieces, also of other regions. A link joins both ways, so it is written on one side.</param>
/// <param name="Apart">The regions that are never there together with that of the piece, such as one that lies too little above it. It holds both ways and for the whole
/// region, so it is written once.</param>
/// <param name="Floor">The name of its floor, so that what is explored of it is kept apart from the other floors of the region, such as a cave below a street. Without it the
/// piece belongs to the floor without a name.</param>
public sealed record Piece(DefinitionId Id, Vector3 Min, Vector3 Max, IReadOnlyList<PieceLink>? Links = null, IReadOnlyList<string>? Apart = null, string? Floor = null) : IDefinition
{
    internal bool Holds(Vector3 point) => HoldsOnGround(point) && point.Y >= Min.Y && point.Y <= Max.Y;

    internal bool HoldsOnGround(Vector3 point) => point.X >= Min.X && point.X <= Max.X && point.Z >= Min.Z && point.Z <= Max.Z;
}

/// <summary>Where a piece joins another, such as a door or the seam between two regions.</summary>
/// <param name="To">The piece on the other side.</param>
/// <param name="At">Where they meet. A source reaches the other piece when it reaches this point.</param>
public sealed record PieceLink(DefinitionReference<Piece> To, Vector3 At);

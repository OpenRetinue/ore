// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Physics;

/// <summary>A point on top of solid ground.</summary>
/// <param name="Piece">The key of the piece of ground.</param>
/// <param name="Height">In metres, exactly under or above the point that was asked for.</param>
/// <param name="Normal">The direction in which the surface faces, of length 1.</param>
public readonly record struct GroundHit(ulong Piece, float Height, Vector3 Normal);

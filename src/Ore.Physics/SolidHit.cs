// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Physics;

/// <summary>Where a moving sphere first touches solid ground.</summary>
/// <param name="Piece">The key of the piece of ground.</param>
/// <param name="Fraction">The part of the way until then, from 0 to 1. It is 0 when it touches at the start.</param>
/// <param name="Normal">
/// The direction away from the surface, of length 1, or zero for a sphere that touches at the start.
/// </param>
public readonly record struct SolidHit(ulong Piece, float Fraction, Vector3 Normal);

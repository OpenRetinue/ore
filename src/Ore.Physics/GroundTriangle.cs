// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Physics;

/// <summary>A triangle of the solid ground, in world coordinates.</summary>
/// <param name="Piece">The key of the piece that it belongs to.</param>
/// <param name="A">The first corner. The three are counter-clockwise when seen from the side that can be stood on.</param>
/// <param name="B">The second corner.</param>
/// <param name="C">The third corner.</param>
public readonly record struct GroundTriangle(ulong Piece, Vector3 A, Vector3 B, Vector3 C);

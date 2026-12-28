// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation;

/// <summary>The shape of walkable ground, for whoever draws it as a whole, such as on a map.</summary>
/// <param name="Vertices">The corners, in the frame of the world.</param>
/// <param name="Triangles">Three indices of vertices for each triangle.</param>
/// <param name="Borders">Two indices of vertices for each line at which the ground ends.</param>
public sealed record GroundSurface(IReadOnlyList<Vector3> Vertices, IReadOnlyList<int> Triangles, IReadOnlyList<int> Borders);

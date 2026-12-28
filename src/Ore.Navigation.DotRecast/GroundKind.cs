// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Navigation.DotRecast;

/// <summary>What the polygons of an area have in common: Recast joins no ground of two kinds, so that each polygon is of one.</summary>
/// <param name="Layers">The layers of the ground.</param>
/// <param name="Region">Whose ground it is in a tile that regions share, by its place in <see cref="GroundRegions.Names"/>, or -1 in all other tiles.</param>
/// <param name="Terrain">Its name in <see cref="NavigationGeometry.TriangleTerrains"/>, or null for plain ground.</param>
internal readonly record struct GroundKind(uint Layers, int Region, string? Terrain);

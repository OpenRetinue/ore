// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Regions;

/// <summary>Where one area joins another, such as a seam between two regions or a door between two rooms.</summary>
/// <param name="Neighbour">The area on the other side.</param>
/// <param name="Point">Where they meet, in the world frame.</param>
public readonly record struct AreaLink(int Neighbour, Vector3 Point);

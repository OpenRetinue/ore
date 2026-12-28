// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Presentation.Maps;

/// <summary>What a map looks at.</summary>
/// <param name="Who">Whose map it is, such as whoever is led, or the default for nobody.</param>
/// <param name="Middle">The middle of the map, in world coordinates.</param>
/// <param name="Radius">How far around it to look, in metres. Heights count too.</param>
public readonly record struct MapFocus(EntityId Who, Vector3 Middle, float Radius);

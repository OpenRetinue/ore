// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Where somebody was as what a reaction answers happened to them, for shots that begin there also once they are dead or gone.</summary>
/// <param name="Who">Who it was.</param>
/// <param name="Middle">The middle of their body.</param>
/// <param name="Bottom">Where they stood.</param>
internal readonly record struct WhereStruck(EntityId Who, Vector3 Middle, Vector3 Bottom);

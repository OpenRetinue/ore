// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.AI.Remembering;

/// <summary>Where members of a group have seen somebody, as an entry of the memory of the group. Those about the same one follow each other, each from another part of the group. One
/// is for all members who see them from about the same place, and reaches whoever is near any of them, so it does not matter who looked last.</summary>
/// <param name="Other">Who it is.</param>
/// <param name="From">Where the member stood who noticed them first.</param>
/// <param name="Spread">How far from there others stood who saw them too, in metres.</param>
/// <param name="Place">Where they were.</param>
/// <param name="Tick">When that was.</param>
internal readonly record struct GroupSighting(WeakId Other, Vector3 From, float Spread, NavigationPlace Place, long Tick);

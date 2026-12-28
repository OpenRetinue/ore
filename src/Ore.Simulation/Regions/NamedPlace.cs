// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <summary>Where something is that content names, as <see cref="NamedPlaces"/> finds it, such as for a marker on a map.</summary>
/// <param name="Name">The name.</param>
/// <param name="Who">What has the name, or the default for an arrival and for what is not in the world now.</param>
/// <param name="At">Where it is now, or where it is made again when somebody comes near. Of a volume it is the middle.</param>
/// <param name="Region">The region of an arrival or of what is not in the world now, and null for what is there, also asleep.</param>
/// <param name="IsHidden">Whether it is not seen, as <see cref="Things.HidingRules.IsHidden"/> says, so that a map does not give it away. Of what is not in the world now nobody can
/// say whether a <c>while</c> holds, so a <see cref="Things.Hidden"/> with one counts.</param>
public readonly record struct NamedPlace(DefinitionId Name, EntityId Who, Vector3 At, string? Region, bool IsHidden);

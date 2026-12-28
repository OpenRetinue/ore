// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Navigation;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>What an ability is aimed at: somebody or a point on the ground.</summary>
/// <param name="Who">Somebody, or the default for a point.</param>
/// <param name="Point">The point, or null for somebody.</param>
[method: JsonConstructor]
public readonly record struct AbilityTarget(EntityId Who, NavigationPlace? Point)
{
    /// <summary>Somebody or something.</summary>
    public AbilityTarget(EntityId who)
        : this(who, null)
    {
    }

    /// <summary>A point on the ground.</summary>
    public AbilityTarget(NavigationPlace point)
        : this(default, point)
    {
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation.Abilities;

/// <summary>On an entity that does the rest of a use and is the means of its blows, such as an area that spreads. A shot is none, since somebody can turn it away.</summary>
internal interface IContinuesUse
{
    /// <summary>The ability with the numbers of the use.</summary>
    AbilityShot Kept { get; }

    /// <summary>The place that its blows come from, or null if that is where the use left from.</summary>
    Vector3? Origin => null;
}

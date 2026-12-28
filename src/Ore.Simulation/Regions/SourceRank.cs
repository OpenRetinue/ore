// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Regions;

/// <summary>Whose reach counts first where two areas are never there at once.</summary>
internal enum SourceRank
{
    /// <summary>Whoever leads their group.</summary>
    Leads,

    Follows,

    /// <summary>A place that a rule <see cref="KeepsAwake"/> keeps.</summary>
    Keeps,

    /// <summary>Whoever is away, such as on a journey, and needs no ground. Who is sure to come back to where they are, such as after a scene, is not among them.</summary>
    Away,
}

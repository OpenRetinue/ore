// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Navigation;

/// <summary>A side of one of the pieces that a navigator's ground is made of, for whoever draws the ground, such as while a level is built.</summary>
/// <param name="Start">Where it begins.</param>
/// <param name="End">Where it ends.</param>
/// <param name="Kind">What lies there.</param>
public readonly record struct GroundLine(Vector3 Start, Vector3 End, GroundLineKind Kind);

/// <summary>What a <see cref="GroundLine"/> is.</summary>
public enum GroundLineKind
{
    /// <summary>Open ground goes on behind it.</summary>
    Within,

    /// <summary>The ground ends there.</summary>
    Border,

    /// <summary>It belongs to ground that an obstacle closes.</summary>
    Closed,
}

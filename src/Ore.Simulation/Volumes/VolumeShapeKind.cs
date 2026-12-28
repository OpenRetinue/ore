// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Volumes;

/// <summary>The kinds of <see cref="VolumeShape"/>.</summary>
public enum VolumeShapeKind
{
    /// <summary>As wide as it is high and deep.</summary>
    Sphere,

    /// <summary>Upright.</summary>
    Cylinder,

    /// <summary>Upright, and turned by its facing.</summary>
    Box,
}

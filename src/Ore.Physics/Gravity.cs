// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Physics;

/// <summary>What pulls falling bodies down, the same for a throw and for a ragdoll.</summary>
public static class Gravity
{
    /// <summary>The acceleration of a fall, in metres per second squared.</summary>
    public const float MetersPerSecondSquared = 9.81f;
}

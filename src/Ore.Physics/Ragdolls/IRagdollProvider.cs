// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Physics.Ragdolls;

/// <summary>Makes the worlds in which dead bodies fall.</summary>
public interface IRagdollProvider
{
    /// <summary>Makes a world whose bodies fall onto the ground of a level, and onto nothing else.</summary>
    /// <exception cref="ArgumentException">The provider cannot use this kind of ground.</exception>
    IRagdollWorld Create(ISolidGround ground);
}

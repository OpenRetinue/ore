// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Physics.Ragdolls;

namespace Ore.Physics.Bepu;

/// <summary>Makes worlds of falling bodies on a <see cref="BepuSolidGround"/>.</summary>
public sealed class BepuRagdollProvider : IRagdollProvider
{
    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The ground is not a <see cref="BepuSolidGround"/>.</exception>
    public IRagdollWorld Create(ISolidGround ground) =>
        ground as BepuSolidGround is { } solid ? new BepuRagdollWorld(solid)
        : throw new ArgumentException("Falling bodies need ground of Bepu.", nameof(ground));
}

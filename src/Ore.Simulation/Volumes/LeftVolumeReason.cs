// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Volumes;

/// <summary>Why a body is no longer inside a volume.</summary>
public enum LeftVolumeReason
{
    /// <summary>Its place is no longer in the shape: it moved or was put somewhere, or the volume has another shape.</summary>
    Outside,

    /// <summary>The body died, and the volume does not count it any more.</summary>
    Died,

    /// <summary><see cref="VolumeOptions.Counts"/> does not count it any more for another reason.</summary>
    NotCounted,

    /// <summary>The body or the volume has left the active world, and not only to sleep where it is (<see cref="Rules.LeaveWorld.StaysInVolumes"/>).</summary>
    Away,

    /// <summary>The body or the volume was removed.</summary>
    Removed,

    /// <summary>The volume was turned off.</summary>
    TurnedOff,
}

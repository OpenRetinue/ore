// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Movement;

/// <summary>Why a body is in <see cref="World.BodyChanges"/>. Several can come together. Without any it has only turned, or has come
/// to rest.</summary>
[Flags]
public enum BodyChangeCauses
{
    /// <summary>It has only turned, or has come to rest.</summary>
    None = 0,

    /// <summary>It moved by its own will, such as on a walk.</summary>
    ByItself = 1,

    /// <summary>It was put there, so nothing should be drawn between its last place and this one. This is also so for a body that is
    /// new, that has returned, or whose world was loaded.</summary>
    Put = 2,

    /// <summary>It was removed or has left the active world.</summary>
    Gone = 4,

    /// <summary>Somebody who overlapped it pushed it aside, which is no part of its own velocity.</summary>
    Pushed = 8,

    /// <summary>A <see cref="Fling"/> moved it, which is no part of its own velocity.</summary>
    Thrown = 16,

    /// <summary>It is on a <see cref="Jump"/> or has just landed. <see cref="WorldView.TryGetJump"/> tells how far it is. This is no
    /// part of its own velocity.</summary>
    InTheAir = 32,

    /// <summary>It is dead and falls as a ragdoll, which is no part of its own velocity.</summary>
    Falling = 64,

    /// <summary>It rides on a platform that moved (<see cref="MovePlatform"/>), which is no part of its own velocity.</summary>
    Riding = 128,
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.State;

namespace Ore.Simulation.Projectiles;

/// <summary>Somebody whom a projectile passes over.</summary>
/// <param name="Who">They may be gone.</param>
/// <param name="Tick">The step since which it does, or <see cref="long.MaxValue"/> for whoever it passes over for good.</param>
/// <param name="Reason">Why it does.</param>
internal readonly record struct StruckBody(WeakId Who, long Tick, PassReason Reason = PassReason.Struck);

/// <summary>Why a projectile passes over somebody.</summary>
internal enum PassReason
{
    /// <summary>It has struck them.</summary>
    Struck,

    /// <summary>Somebody has stepped in for them.</summary>
    Spared,

    /// <summary>They are a volume that has let it in, which is not asked again. It can still strike them, such as a door.</summary>
    LetIn,
}

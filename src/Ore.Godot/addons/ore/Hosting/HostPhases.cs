// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;

namespace Ore.Godot;

/// <summary>Where a <see cref="WorldHost"/> spent the time of a physics tick, which <see cref="WorldHost.LastTick"/> holds.</summary>
/// <param name="Events">Telling the events, before and after the step, and taking the bodies that are gone out of the tree.</param>
/// <param name="Step">The step of the world.</param>
/// <param name="Projectiles">Making and moving the nodes of the shots.</param>
/// <param name="Bodies">Making and moving the nodes of the bodies.</param>
/// <param name="Handlers">The handlers of <see cref="WorldHost.Stepped"/>.</param>
public readonly record struct HostPhases(TimeSpan Events, TimeSpan Step, TimeSpan Projectiles, TimeSpan Bodies, TimeSpan Handlers)
{
    /// <summary>The time of all phases.</summary>
    public TimeSpan Total => Events + Step + Projectiles + Bodies + Handlers;

    /// <summary>Adds the phases of two ticks.</summary>
    public static HostPhases operator +(HostPhases left, HostPhases right) => new(
        left.Events + right.Events,
        left.Step + right.Step,
        left.Projectiles + right.Projectiles,
        left.Bodies + right.Bodies,
        left.Handlers + right.Handlers);
}

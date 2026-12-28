// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Volumes;

/// <summary>Asks for a volume to get another shape, or to be turned off or on. <see cref="VolumeChanged"/> is told.</summary>
/// <remarks>Once it is off, everybody has left. Whoever is inside the new shape, or is there when it is turned on, enters in the next
/// step, and whoever is no longer inside leaves then.</remarks>
/// <param name="Volume">The volume.</param>
public readonly record struct ChangeVolume(EntityId Volume)
{
    /// <summary>The new shape, or null for the one that it has.</summary>
    public VolumeShape? Shape { get; init; }

    /// <summary>Whether it is off from now on, or null for no change.</summary>
    public bool? IsOff { get; init; }
}

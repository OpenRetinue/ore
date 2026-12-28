// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Something has left the active world. Its rules hear this before they sleep or end.</summary>
public readonly record struct Left(EntityId Entity)
{
    /// <summary>Whether it only sleeps where it is, as <see cref="LeaveWorld.StaysInVolumes"/> says.</summary>
    public bool StaysInVolumes { get; init; }

    /// <summary>Whether what is bound to it stays, as <see cref="LeaveWorld.KeepsBonds"/> says.</summary>
    public bool KeepsBonds { get; init; }
}

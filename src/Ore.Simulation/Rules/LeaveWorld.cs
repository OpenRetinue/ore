// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Asks for something to leave the active world, with all that it holds. What is away cannot be harmed or healed, and
/// its rules sleep or end.</summary>
/// <param name="Entity">Who or what leaves.</param>
public readonly record struct LeaveWorld(EntityId Entity)
{
    /// <summary>Whether it only sleeps where it is. Then a body stays in the volumes that it is in, without being told to have left and entered them, and those who
    /// sleep in a volume stay in it while that is away. Otherwise it leaves them, as somebody does who goes elsewhere.
    /// Who sleeps already can still be asked to go elsewhere.</summary>
    public bool StaysInVolumes { get; init; }

    /// <summary>Whether what is bound to them stays, since they are sure to come back, such as after a scene: what they have made or given with an ability that
    /// says until the user leaves, and their control over somebody. Without it, that ends. Orders and what is under way end in any case.
    /// They keep the regions around them as if they were there, and come along on a journey of their group.</summary>
    public bool KeepsBonds { get; init; }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Actors;

/// <summary>Asks for another amount of life that is neither harm nor healing, through <see cref="Life.SetLife"/>, as for a boss
/// that takes over the life of its double. It never fells or kills, and wakes only if <see cref="Wakes"/> or <see cref="GetsUp"/> says so.</summary>
/// <param name="Target">Whose life is set. The life of the dead cannot be.</param>
/// <param name="Amount">The new life. More than the full life gives the full life, and less than the death line gives that line.
/// It is refused when the target is up and could not stand with it.</param>
/// <param name="Source">Who does it, if anyone.</param>
public readonly record struct SetLife(EntityId Target, double Amount, EntityId Source = default)
{
    /// <summary>Whether whoever is down stands up if the new life is enough, as when it comes back by itself.</summary>
    public bool Wakes { get; init; }

    /// <summary>Whether whoever is down stands up as the dead do with <see cref="Revive"/>: whatever <see cref="LifeSettings.WakesAt"/> says, and with <see cref="LifeSettings.LeastLife"/> at least.</summary>
    public bool GetsUp { get; init; }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Things;

/// <summary>Where a <see cref="Mechanism"/> is now.</summary>
/// <param name="From">The position that it left, or the present one if it has not moved yet.</param>
/// <param name="To">The position to which it goes, or where it is.</param>
/// <param name="Wanted">Where it is to be in the end. This is another than <paramref name="To"/> if it was sent elsewhere on the way, and it
/// goes there after arriving.</param>
/// <param name="Fraction">How far it is on the way, from 0 to 1. An animation is shown at this point.</param>
/// <param name="Seconds">The seconds since it left, or infinity if it has not moved yet.</param>
public readonly record struct MechanismStatus(string From, string To, string Wanted, float Fraction, float Seconds)
{
    /// <summary>Whether it is on the way from one position to another.</summary>
    public bool IsMoving => Fraction < 1;

    /// <summary>Where it is, or null on the way.</summary>
    public string? Position => IsMoving ? null : To;
}

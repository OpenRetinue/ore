// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Things.Moving;

/// <summary>Where a mechanism is, from which all else follows. One that has never moved has none.</summary>
/// <param name="From">The position that it left.</param>
/// <param name="To">The one to which it goes or went.</param>
/// <param name="Wanted">Where it is to be in the end. If it was sent elsewhere on the way, this is another than <paramref name="To"/>.</param>
/// <param name="BeganAt">The tick in which it left.</param>
/// <param name="IsOnTheWay">Whether its arrival has not been told yet. By its time it can be there already, such as after being away.</param>
internal readonly record struct MechanismState(int From, int To, int Wanted, long BeganAt, bool IsOnTheWay);

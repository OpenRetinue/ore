// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Things.Timing;

/// <param name="IsRunning">Whether it runs.</param>
/// <param name="BeganAt">The tick at which it was started.</param>
/// <param name="Turns">How many turns have come since then.</param>
internal readonly record struct CycleState(bool IsRunning, long BeganAt, int Turns);

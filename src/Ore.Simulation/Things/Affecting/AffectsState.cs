// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Things.Affecting;

/// <param name="BeganAt">The tick from which the turns are counted.</param>
/// <param name="IsWaiting">Whether the timer for the next turn runs, which it does only while somebody is inside.</param>
internal readonly record struct AffectsState(long BeganAt, bool IsWaiting);

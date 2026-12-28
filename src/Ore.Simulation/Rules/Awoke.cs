// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Tells a rule that it is awake again. Its timers go on by themselves.</summary>
/// <param name="Reasons">Why it slept, as far as that was not over before. With <see cref="SleepReasons.OwnerDead"/> the owner was
/// brought back just now, such as for a weakness that follows.</param>
public readonly record struct Awoke(SleepReasons Reasons);

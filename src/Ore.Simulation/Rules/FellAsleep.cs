// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <summary>Tells a rule that it sleeps from now on: it is not asked or told anything, and its timers stand still or only count
/// on. It cannot start anything that it would have to hear from again.</summary>
public readonly record struct FellAsleep(SleepReasons Reasons);

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.TimeOfDay;

/// <summary>It is an hour of <see cref="WorldClock.AddHour"/>, or time was passed beyond it. The world is told. After a jump each hour strikes once, however often it was due, in the order in
/// which they were due last.</summary>
/// <param name="World">The entity of the world.</param>
/// <param name="Hour">The hour as it was added.</param>
public readonly record struct HourStruck(EntityId World, float Hour);

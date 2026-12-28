// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Definitions;
using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <summary>Something that was left in a region is not made again, since somebody else has its name now. Its record is dropped, so this is told once.</summary>
/// <param name="Other">Who has the name.</param>
/// <param name="Record">What was left, with all that it held.</param>
public readonly record struct LeftThingDropped(EntityId Other, ThingRecord Record);

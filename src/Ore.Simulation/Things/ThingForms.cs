// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Simulation.Things.Affecting;
using Ore.Simulation.Things.Moving;
using Ore.Simulation.Things.Timing;
using Ore.Simulation.Things.Using;

namespace Ore.Simulation.Things;

/// <summary>How the state of things is saved.</summary>
[JsonSerializable(typeof(AffectsState))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(CycleState))]
[JsonSerializable(typeof(DueTurn))]
[JsonSerializable(typeof(MechanismState))]
[JsonSerializable(typeof(SpillsState))]
[JsonSerializable(typeof(UsableState))]
[JsonSerializable(typeof(UseState))]
internal sealed partial class ThingForms : JsonSerializerContext;

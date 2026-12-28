// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace Ore.Simulation.Tests.State;

/// <summary>The saved form of a state that is a plain number.</summary>
[JsonSerializable(typeof(int))]
internal sealed partial class NumberForms : JsonSerializerContext;

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.AI.Remembering;
using Ore.Simulation.State;

namespace Ore.AI;

[JsonSourceGenerationOptions(Converters = [typeof(Vector3JsonConverter)])]
[JsonSerializable(typeof(KnownRow))]
[JsonSerializable(typeof(GroupSighting))]
[JsonSerializable(typeof(Gathered))]
[JsonSerializable(typeof(WeakId))]
[JsonSerializable(typeof(float))]
internal sealed partial class AwarenessForms : JsonSerializerContext;

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Tests.Threats;

/// <summary>Gives a command of content, with the roles of its source and its target.</summary>
internal sealed record Gives(string Name, string Command, EntityId Source, EntityId Target) : RuleParameters;

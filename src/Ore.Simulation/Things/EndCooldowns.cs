// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Things;

/// <summary>Ends cooldowns of its owner, and ends at once.</summary>
/// <param name="What">What they are for, or null for all.</param>
public sealed record EndCooldowns(DefinitionId? What = null) : RuleParameters;

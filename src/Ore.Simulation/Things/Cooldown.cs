// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Things;

/// <summary>Says that its owner cannot do something again for so long, or that nobody can use its owner. <see cref="Cooldowns"/> begins it and
/// asks for it. It ends by itself, and goes on while its owner is dead or away.</summary>
/// <param name="What">What has to wait, such as an ability. What has the same name shares the cooldown.</param>
/// <param name="Seconds">How long.</param>
public sealed record Cooldown(DefinitionId What, float Seconds) : RuleParameters;

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Combat;

/// <summary>Whoever gave the rule takes a share of what harms its owner, or each member of the group that has it. Content calls it <c>ore:shares-harm</c>, which
/// <see cref="CombatRules.AddLifeEffects"/> adds.</summary>
/// <remarks>They resist their share by themselves, each kind on its own. Whoever does the harm is the source of both. It holds for blows and for harm without one, but not for
/// harm that was passed on already, see <see cref="HarmContext.IsPassedOn"/>. Whoever is down, dead or away takes nothing meanwhile, and the rule ends once they are
/// removed from the world.</remarks>
/// <param name="Share">How much they take, where 1 is all. It is asked at each harm, and reads whoever is harmed without a role and whoever takes the share as
/// <c>source</c>.</param>
public sealed record SharesHarm(Formula Share) : RuleParameters;

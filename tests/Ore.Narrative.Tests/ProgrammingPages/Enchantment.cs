// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Attributes;
using Ore.Simulation.Rules;

namespace Ore.Narrative.Tests.ProgrammingPages;

public sealed record Enchantment(DefinitionReference<AttributeDefinition> Of, double Add) : RuleParameters;

public sealed class EnchantmentRule : Rule<Enchantment>, IContribute<AttributeValue>, INamesAttributes<Enchantment>
{
    public bool IsSteady => true;

    public void NameAttributes(Enchantment parameters, List<DefinitionId> attributes) => attributes.Add(parameters.Of.Id);

    public void Contribute(RuleAnswer rule, in AttributeValue question, Role role, Contributions contributions) => contributions.Add(Parameters(rule).Add);
}

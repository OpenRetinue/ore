// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions.Choices;

internal sealed class AttackThreatChoice(Func<WorldView, EntityId, EntityId, RuleParameters?> makeAttack) : ChoiceAgainstEnemies<AttackThreat>
{
    private readonly Func<WorldView, EntityId, EntityId, RuleParameters?> _makeAttack = makeAttack;

    protected override RuleParameters? MakeOrder(in DecisionContext context, AttackThreat settings, EntityId enemy) =>
        _makeAttack(context.World, context.Actor, enemy);
}

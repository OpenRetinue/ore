// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.Combat;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Holds the body of a <see cref="Jump"/>. The engine moves it, with all others at once.</summary>
internal sealed class JumpRule(ConditionKind moves, Func<FallHarms?> getHarms) : Rule<Jump, JumpState>, IReactTo<ClaimLost>, IReactTo<Landed>, IReactTo<Collided>
{
    public const string Name = "ore:jump";

    private readonly ConditionKind _moves = moves;
    private readonly Func<FallHarms?> _getHarms = getHarms;

    protected internal override Lifetime? GetLifetime(Jump parameters) => Lifetime.UntilRemoved;

    protected internal override SleepReasons GetStaysAwakeWhile(Jump parameters) => SleepReasons.OwnerDead;

    protected internal override void AddClaims(Jump parameters, EntityId owner, ClaimList claims) =>
        claims.Add(_moves.On(owner, parameters.Priority));

    public void React(RuleContext rule, in ClaimLost happened) => rule.End();

    public void React(RuleContext rule, in Landed happened)
    {
        if (happened.Jump == rule.Id && !Parameters(rule).IsHarmless)
        {
            _getHarms()?.Harm(rule, happened);
        }
    }

    public void React(RuleContext rule, in Collided happened)
    {
        if (happened.Jump == rule.Id)
        {
            _getHarms()?.Harm(rule, happened);
        }
    }
}

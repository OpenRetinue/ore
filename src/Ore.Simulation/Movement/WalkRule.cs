// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Holds the body of a <see cref="Walk"/>. The engine moves it, with all others at once.</summary>
internal sealed class WalkRule(ConditionKind moves) : Rule<Walk, WalkState>, IReactTo<ClaimLost>
{
    public const string Name = "ore:walk";

    private readonly ConditionKind _moves = moves;

    protected internal override Lifetime? GetLifetime(Walk parameters) => Lifetime.UntilDown;

    protected internal override bool SleepsWhileHeld(Walk parameters) => true;

    protected internal override void AddClaims(Walk parameters, EntityId owner, ClaimList claims) => claims.Add(_moves.On(owner));

    // At equal priority the claim stays with whoever has it, so a walk could not take it from another one.
    protected internal override StackId? GetStack(Walk parameters) => new(Name);

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Walk> arriving) => StackAnswer.Replace;

    public void React(RuleContext rule, in ClaimLost happened)
    {
        SetState(rule, State(rule) with { Result = WalkResult.Taken });
        rule.End();
    }
}

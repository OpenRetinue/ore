// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Holds the body of a <see cref="Steer"/>. The engine moves it, with all others at once.</summary>
internal sealed class SteerRule(ConditionKind moves) : Rule<Steer, SteerState>, IReactTo<ClaimLost>
{
    public const string Name = "ore:steer";

    private readonly ConditionKind _moves = moves;

    protected internal override Lifetime? GetLifetime(Steer parameters) => Lifetime.UntilDown;

    protected internal override bool SleepsWhileHeld(Steer parameters) => true;

    protected internal override void AddClaims(Steer parameters, EntityId owner, ClaimList claims) => claims.Add(_moves.On(owner));

    // Of walking and steering the newest counts.
    protected internal override StackId? GetStack(Steer parameters) => new(WalkRule.Name);

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Steer> arriving) =>
        present.Parameters is Steer steer
        && present.Source == arriving.Source
        && steer.IgnoresOthers == arriving.Parameters.IgnoresOthers
        && steer.Precedence == arriving.Parameters.Precedence
        && steer.While == arriving.Parameters.While
            ? Renew(arriving)
            : StackAnswer.Replace;

    // The state is boxed, until stack answers keep a typed state.
    [IgnoreAllocation]
    private static StackAnswer Renew(in ArrivingRule<Steer> arriving) =>
        StackAnswer.Renew(arriving.Duration) with { State = new SteerState(IsRenewed: true, arriving.Parameters.Direction, arriving.Parameters.Speed) };

    public void React(RuleContext rule, in ClaimLost happened) => rule.End();
}

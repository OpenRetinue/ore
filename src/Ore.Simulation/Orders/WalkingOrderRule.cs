// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

/// <summary>An order in the line that is about getting to one place. When something else takes the body for a while, it walks on after that.</summary>
internal abstract class WalkingOrderRule<TParameters, TState> : Rule<TParameters, TState>, IReactTo<WalkEnded>, IReactTo<ClaimReleased>
    where TParameters : RuleParameters
    where TState : struct
{
    private static readonly Refusal OnTheWay = new("they are on their way there") { Kind = new("ore:same-as-present") };

    private readonly StackId _line;
    private readonly ConditionKind _moves;
    private readonly Action<RuleContext, Refusal> _walkRefused;

    // The handler is made once here, not for each walk.
    [IgnoreAllocation]
    protected WalkingOrderRule(StackId line, ConditionKind moves)
    {
        _line = line;
        _moves = moves;
        _walkRefused = WalkRefused;
    }

    protected internal override bool EndsWhenItThrows => true;

    protected internal override Lifetime? GetLifetime(TParameters parameters) => Lifetime.UntilDown;

    protected internal override StackId? GetStack(TParameters parameters) => _line;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<TParameters> arriving) =>
        present.AttachedBy == arriving.AttachedBy && arriving.Parameters.Equals(present.Parameters)
            ? StackAnswer.KeepPresent(OnTheWay)
            : StackAnswer.KeepBoth;

    /// <summary>The walk under way, or the default. The default state has none.</summary>
    protected abstract WeakId WalkOf(in TState state);

    /// <summary>What it remembers once something else has taken the body from its walk.</summary>
    protected virtual TState AfterWalk(in WalkEnded walk) => default;

    /// <summary>What it remembers when its next walk cannot begin yet.</summary>
    protected virtual TState WithoutWalk(in TState state) => default;

    /// <summary>Walks to the place if they are not there.</summary>
    protected abstract void GoOn(RuleContext rule);

    /// <summary>Decides what comes after a walk that nothing else has taken the body from.</summary>
    protected abstract void ReactToEnd(RuleContext rule, WalkResult result);

    public void React(RuleContext rule, in ClaimReleased happened)
    {
        if (happened.Kind == _moves && WalkOf(State(rule)) == default)
        {
            GoOn(rule);
        }
    }

    public void React(RuleContext rule, in WalkEnded happened)
    {
        if (happened.Walk != WalkOf(State(rule)).Target)
        {
            return;
        }
        if (happened.Result != WalkResult.Taken)
        {
            ReactToEnd(rule, happened.Result);
            return;
        }
        SetState(rule, AfterWalk(happened));
        switch (BodyHolders.Find(rule.World, rule.Owner, _moves, own: default))
        {
            case BodyHolder.Mover:
                rule.Fail(WalkFailure.Taken);
                break;
            // Whatever took it is over already.
            case BodyHolder.None:
                GoOn(rule);
                break;
        }
    }

    protected WeakId Begin(RuleContext rule, Walk walk)
    {
        rule.Attach(new Attach(rule.Owner, walk) { Lasts = Lasts.WhileAwake }, out EntityId begun).IfRefused(_walkRefused);
        return new(begun);
    }

    private void WalkRefused(RuleContext rule, Refusal refusal)
    {
        if (refusal.Claim?.Kind == _moves)
        {
            SetState(rule, WithoutWalk(State(rule)));
        }
        else
        {
            rule.Fail(refusal);
        }
    }
}

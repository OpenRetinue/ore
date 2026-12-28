// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

internal sealed class GatherRule(StackId line, ConditionKind moves) : WalkingOrderRule<Gather, GatherState>(line, moves), IReactTo<Attached>, IReactTo<Awoke>
{
    public const string Name = "ore:gather";

    private const float GoalRange = 0.1f;

    protected internal override string? FindFault(Gather parameters) =>
        parameters.Speed > 0 && float.IsFinite(parameters.Speed) ? null : "'speed' is above 0";

    protected override WeakId WalkOf(in GatherState state) => state.Walk;

    public void React(RuleContext rule, in Attached happened)
    {
        if (IsThere(rule) && Vector3.Distance(rule.World.GetPlace(rule.Owner).Position, Parameters(rule).Place.Position) <= GoalRange)
        {
            SetState(rule, new GatherState(default, IsThere: true));
        }
        else
        {
            Walk(rule);
        }
    }

    public void React(RuleContext rule, in Awoke happened)
    {
        // They were told to do something else first, and nobody has waited for them.
        if ((happened.Reasons & SleepReasons.NotStrongest) != SleepReasons.None)
        {
            rule.End();
        }
        else
        {
            GoOn(rule);
        }
    }

    protected override void ReactToEnd(RuleContext rule, WalkResult result)
    {
        switch (result)
        {
            // Others can stand in the way of the very place.
            case WalkResult.Arrived or WalkResult.StoppedNearGoal or WalkResult.GaveUp when IsThere(rule):
                SetState(rule, new GatherState(default, IsThere: true));
                break;
            case WalkResult.Arrived:
                rule.Fail(WalkFailure.NoWay);
                break;
            default:
                rule.Fail(WalkFailure.Of(result));
                break;
        }
    }

    private static bool IsThere(RuleContext rule) => Gathering.IsThere(rule.World, rule.Owner, Parameters(rule));

    // Whoever was thrown off their place goes back.
    protected override void GoOn(RuleContext rule)
    {
        if (!State(rule).IsThere || !IsThere(rule))
        {
            Walk(rule);
        }
    }

    private void Walk(RuleContext rule) => SetState(rule, new GatherState(Begin(rule, WalkTo(Parameters(rule))), IsThere: false));

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private static Walk WalkTo(Gather order) => new(order.Place, order.Speed, GoalRange);
}

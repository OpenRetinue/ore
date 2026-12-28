// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Orders;

internal sealed class MoveToRule(StackId line, ConditionKind moves)
    : WalkingOrderRule<MoveTo, OrderedWalk>(line, moves), IReactTo<Attached>, IReactTo<Awoke>, IPreviewStep<MoveTo>
{
    public const string Name = "ore:move-to";

    // Whoever stands on another floor is not near.
    private const float MostHeight = 2;

    public StepOutline Preview(EntityId order, MoveTo parameters, EntityId owner, WorldView world) =>
        new() { Walk = parameters.Walk, NearEnough = parameters.NearEnough, Seconds = 0 };

    protected override WeakId WalkOf(in OrderedWalk state) => state.Walk;

    protected override OrderedWalk AfterWalk(in WalkEnded walk) => new(default, MostSpeed: walk.MostSpeed);

    protected override OrderedWalk WithoutWalk(in OrderedWalk state) => new(default, MostSpeed: state.MostSpeed);

    protected override void GoOn(RuleContext rule) => Walk(rule);

    public void React(RuleContext rule, in Attached happened) => Walk(rule);

    public void React(RuleContext rule, in Awoke happened) => Walk(rule);

    protected override void ReactToEnd(RuleContext rule, WalkResult result)
    {
        switch (result)
        {
            case WalkResult.Arrived:
            case WalkResult.StoppedNearGoal or WalkResult.GaveUp or WalkResult.NoPath when IsNearEnough(rule):
                rule.End();
                break;
            case WalkResult.NoPath when !State(rule).EndsNearby && Parameters(rule) is { } order && order.NearEnough > order.Walk.Range:
                Walk(rule, endsNearby: true);
                break;
            default:
                rule.Fail(WalkFailure.Of(result));
                break;
        }
    }

    private static bool IsNearEnough(RuleContext rule)
    {
        MoveTo order = Parameters(rule);
        Vector3 at = rule.World.GetPlace(rule.Owner).Position;
        bool hasMoved = rule.World.TryGetMovedGoal(rule.Id, out NavigationPlace moved);
        for (int index = 0; index < (hasMoved ? 1 : order.Walk.Goals.Count); index++)
        {
            Vector3 way = (hasMoved ? moved : order.Walk.Goals[index]).Position - at;
            if (GroundRunner.LengthAlongGround(way) <= order.NearEnough && Math.Abs(way.Y) <= MostHeight)
            {
                return true;
            }
        }
        return false;
    }

    private void Walk(RuleContext rule, bool endsNearby = false)
    {
        MoveTo order = Parameters(rule);
        float mostSpeed = State(rule).MostSpeed;
        Walk walk = !endsNearby && mostSpeed == 0 ? order.Walk
            : order.Walk with { Range = endsNearby ? order.NearEnough : order.Walk.Range, MostSpeed = mostSpeed > 0 ? mostSpeed : order.Walk.MostSpeed };
        SetState(rule, new OrderedWalk(Begin(rule, walk), endsNearby, mostSpeed));
    }
}

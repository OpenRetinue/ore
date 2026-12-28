// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

internal sealed class HandOverRule(
    HandOverOptions options, TellOperation<HandingOver> begins, TellOperation<HandedOver> done, TellOperation<HandOverRefused> refused, TellOperation<HandOverRefused> refusedAlone)
    : ReachForItemRule<HandOver>(options.Orders, options.Seconds), IReactToWatched<ItemMoved>, IReactToWatched<Died>
{
    private static readonly Refusal Elsewhere = new("they do not have it") { Kind = ItemRefusals.Elsewhere };
    private static readonly Refusal Dead = new("whoever is to get it is dead") { Kind = new("ore:dead") };
    private static readonly Refusal Nowhere = new("whoever is to get it stands nowhere") { Kind = new("ore:nowhere") };

    private readonly HandOverOptions _options = options;
    private readonly TellOperation<HandingOver> _begins = begins;
    private readonly TellOperation<HandedOver> _done = done;
    private readonly TellOperation<HandOverRefused> _refused = refused;
    private readonly TellOperation<HandOverRefused> _refusedAlone = refusedAlone;

    protected internal override Refusal? Check(HandOver parameters, EntityId owner, WorldView world) =>
        CheckNumbers(parameters, owner)
            ?? CheckMove(world, owner, parameters, out _);

    // An order before it may pick the item up, or make room for it.
    protected internal override Refusal? CheckAhead(HandOver parameters, EntityId owner, WorldView world) =>
        CheckNumbers(parameters, owner)
            ?? (world.Exists(parameters.Item) && world.Exists(parameters.To) && !world.IsAway(parameters.To) ? null : Refusal.Gone);

    private static Refusal? CheckNumbers(HandOver parameters, EntityId owner) =>
        !(parameters.Speed > 0 && float.IsFinite(parameters.Speed)) || parameters.Count < 1 || parameters.To == owner
            ? Refusal.Mistake("nobody hands something over like this") : null;

    public void ReactToWatched(RuleContext rule, EntityId watched, in ItemMoved happened)
    {
        if (IsTaking(rule) || watched != Parameters(rule).Item)
        {
            return;
        }
        EntityId carrier = PourItemOperation.FindCarrier(watched, rule.World);
        if (carrier == Parameters(rule).To)
        {
            rule.End();
        }
        else if (carrier != rule.Owner)
        {
            Refuse(rule, Elsewhere);
        }
    }

    public void ReactToWatched(RuleContext rule, EntityId watched, in Died happened)
    {
        if (watched == Parameters(rule).To && !IsTaking(rule))
        {
            Refuse(rule, Dead);
        }
    }

    protected override EntityId TargetOf(HandOver parameters) => parameters.To;

    protected override void Watch(RuleContext rule)
    {
        rule.Watch(Parameters(rule).Item);
        rule.Watch(Parameters(rule).To);
    }

    protected override Refusal? CheckPlace(WorldView world, EntityId owner, HandOver parameters)
    {
        (EntityId item, EntityId to) = (parameters.Item, parameters.To);
        return !world.Exists(item) || !world.Exists(to) || world.IsAway(to) ? Refusal.Gone
            : PourItemOperation.FindCarrier(item, world) != owner ? Elsewhere
            : world.IsDead(to) ? Dead
            : !world.TryGetTarget(to, out _) ? Nowhere
            : !world.CanTarget(owner, to) ? Refusal.NotTargetable
            : null;
    }

    protected override ItemMove MoveOf(WorldView world, EntityId owner, HandOver parameters)
    {
        _ = world.TryGetHolder(parameters.Item, out EntityId holder);
        return new(parameters.Item, holder, parameters.To) { Count = parameters.Count };
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    protected override Approach ApproachOf(WorldView world, EntityId owner, HandOver parameters)
    {
        float distance = _options.ReachMeters + RadiusOf(world, owner) + RadiusOf(world, parameters.To);
        return new(parameters.To, distance, parameters.Speed) { TakesPlace = false, NeedsReach = true, FollowsStyle = false, AttackWeight = 0 };
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    protected override Face? FaceOf(RuleContext rule)
    {
        EntityId to = Parameters(rule).To;
        return !rule.World.TryGetTarget(to, out TargetShape shape) ? null
            : shape.IsVolume ? new Face(place: new NavigationPlace(shape.GetClosestPoint(rule.World.GetPlace(rule.Owner).Position)))
            : new Face(to);
    }

    protected override void TellBegins(RuleContext rule) =>
        rule.Request(_begins, new HandingOver(rule.Owner, Parameters(rule).To, Parameters(rule).Item, _options.Seconds)).MayBeRefused();

    protected override void TellMoved(RuleContext rule, int count)
    {
        HandOver order = Parameters(rule);
        int stayed = PourItemOperation.FindCarrier(order.Item, rule.World) == rule.Owner ? rule.World.GetCount(order.Item) : 0;
        rule.Request(_done, new HandedOver(rule.Owner, order.To, order.Item, count, stayed)).MayBeRefused();
    }

    protected override void TellRefused(RuleContext rule, Refusal why)
    {
        HandOver order = Parameters(rule);
        rule.Request(rule.World.Exists(order.To) ? _refused : _refusedAlone, new HandOverRefused(rule.Owner, order.To, order.Item, why)).MayBeRefused();
    }

    private static float RadiusOf(WorldView world, EntityId who) => world.TryGetBody(who, out CylinderShape body) ? body.Radius : 0;
}

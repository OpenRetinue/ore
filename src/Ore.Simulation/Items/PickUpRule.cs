// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

internal sealed class PickUpRule(PickUpOptions options, TellOperation<PickingUp> begins, TellOperation<PickedUp> done, TellOperation<PickUpRefused> refused)
    : ReachForItemRule<PickUp>(options.Orders, options.Seconds), IReactToWatched<ItemMoved>
{
    private static readonly Refusal Elsewhere = new("somebody else has it") { Kind = ItemRefusals.Elsewhere };

    private readonly PickUpOptions _options = options;
    private readonly TellOperation<PickingUp> _begins = begins;
    private readonly TellOperation<PickedUp> _done = done;
    private readonly TellOperation<PickUpRefused> _refused = refused;

    protected internal override Refusal? Check(PickUp parameters, EntityId owner, WorldView world) =>
        !(parameters.Speed > 0 && float.IsFinite(parameters.Speed)) || !world.IsItem(parameters.Item)
            ? Refusal.Mistake("nobody picks something like this up")
            : FindPlace(world, parameters.Item, out _);

    // An order before it may lay the item down.
    protected internal override Refusal? CheckAhead(PickUp parameters, EntityId owner, WorldView world) =>
        Check(parameters, owner, world) is { } refusal && refusal.Kind != ItemRefusals.Elsewhere ? refusal : null;

    protected internal override bool HasLostTarget(PickUp parameters, EntityId owner, WorldView world) => FindPlace(world, parameters.Item, out _) is not null;

    public void ReactToWatched(RuleContext rule, EntityId watched, in ItemMoved happened)
    {
        if (IsTaking(rule))
        {
            return;
        }
        if (FindPlace(rule.World, watched, out _) is null)
        {
            // Somebody has put it elsewhere on the ground, or has taken a part of the pile.
            if (happened.To == default && happened.Became == watched)
            {
                Begin(rule);
            }
        }
        else if (happened.To == rule.Owner)
        {
            rule.End();
        }
        else
        {
            Refuse(rule, Elsewhere);
        }
    }

    protected override EntityId TargetOf(PickUp parameters) => parameters.Item;

    protected override void Watch(RuleContext rule) => rule.Watch(Parameters(rule).Item);

    protected override Refusal? CheckPlace(WorldView world, EntityId owner, PickUp parameters) => FindPlace(world, parameters.Item, out _);

    protected override ItemMove MoveOf(WorldView world, EntityId owner, PickUp parameters) => new(parameters.Item, default, owner);

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    protected override Approach ApproachOf(WorldView world, EntityId owner, PickUp parameters)
    {
        _ = FindPlace(world, parameters.Item, out NavigationPlace place);
        return new(place, _options.GetReach?.Invoke(world, parameters.Item) ?? _options.ReachMeters, parameters.Speed) { NeedsReach = true };
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    protected override Face? FaceOf(RuleContext rule) =>
        rule.World.TryGetGround(Parameters(rule).Item, out NavigationPlace place) ? new Face(place: place) : null;

    protected override void TellBegins(RuleContext rule) =>
        rule.Request(_begins, new PickingUp(rule.Owner, Parameters(rule).Item, _options.Seconds)).MayBeRefused();

    protected override void TellMoved(RuleContext rule, int count)
    {
        EntityId item = Parameters(rule).Item;
        int stayed = FindPlace(rule.World, item, out _) is null ? rule.World.GetCount(item) : 0;
        rule.Request(_done, new PickedUp(rule.Owner, item, count, stayed)).MayBeRefused();
    }

    protected override void TellRefused(RuleContext rule, Refusal why) =>
        rule.Request(_refused, new PickUpRefused(rule.Owner, Parameters(rule).Item, why)).MayBeRefused();

    private static Refusal? FindPlace(WorldView world, EntityId item, out NavigationPlace place)
    {
        place = default;
        return !world.Exists(item) || world.IsAway(item) ? Refusal.Gone
            : world.TryGetGround(item, out place) ? null
            : Elsewhere;
    }
}

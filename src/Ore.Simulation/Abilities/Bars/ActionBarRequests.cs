// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities.Bars;

/// <summary>Puts something on a place of an action bar, or empties the place. What is on another place of the row already leaves that one.</summary>
/// <param name="User">Whose bar it is.</param>
/// <param name="Row">The row, from 0 on.</param>
/// <param name="Place">The place in the row, from 0 on, or null for the first empty one.</param>
/// <param name="Action">What is put there, or null to empty the place.</param>
public readonly record struct PutOnBar(EntityId User, int Row, int? Place, BarAction? Action);

/// <summary>Makes a place of an action bar the ready one of its row, in place of the one before.</summary>
/// <param name="User">Whose bar it is.</param>
/// <param name="Row">The row, from 0 on.</param>
/// <param name="Place">The place, or null for none, which is what they hold in their hands.</param>
public readonly record struct ReadyOnBar(EntityId User, int Row, int? Place);

/// <summary>What is on a place of an action bar has changed, or may do something else now since the user has other items. It is told to the user.</summary>
/// <param name="User">Whose bar it is.</param>
/// <param name="Row">The row.</param>
/// <param name="Place">The place.</param>
public readonly record struct BarChanged(EntityId User, int Row, int Place);

/// <summary>Another place of a row is ready, or none any more. It is told to the user.</summary>
/// <param name="User">Whose bar it is.</param>
/// <param name="Row">The row.</param>
/// <param name="Before">The place that was ready, or null.</param>
/// <param name="Now">The place that is ready, or null.</param>
public readonly record struct BarReadied(EntityId User, int Row, int? Before, int? Now);

/// <summary>What <see cref="PutOnBar"/> did. It is told to the user, before <see cref="BarChanged"/>.</summary>
/// <param name="User">Whose bar it is.</param>
/// <param name="Row">The row.</param>
/// <param name="Place">The place that was filled or emptied.</param>
/// <param name="From">The place that the action has left, or null.</param>
/// <param name="ReadyBefore">The place that was ready, or null.</param>
/// <param name="ReadyNow">The place that is ready now, or null.</param>
public readonly record struct PlacedOnBar(EntityId User, int Row, int Place, int? From, int? ReadyBefore, int? ReadyNow);

internal readonly record struct SettleBar(EntityId User);

internal sealed class PutOnBarOperation(ActionBars bars, ListKind<BarPlace> state) : Operation<PutOnBar, PlacedOnBar>
{
    private static readonly Refusal Full = new("every place of the row is taken") { Kind = new("abilities:bar_full") };
    private static readonly Refusal NotLearned = new("they have not learned it") { Kind = new("abilities:not_learned") };
    private static readonly Refusal IsThere = new("it is there already") { Kind = new("ore:same-as-present") };

    private readonly ActionBars _bars = bars;
    private readonly ListKind<BarPlace> _state = state;

    protected internal override void Describe(in PutOnBar request, OperationScope scope)
    {
        scope.AddTarget(request.User);
        scope.AllowChange(request.User, _state);
    }

    protected internal override Refusal? Check(in PutOnBar request, WorldView world)
    {
        if (ActionBars.CheckPlace(world, request.User, request.Row, request.Place) is { } mistake)
        {
            return mistake;
        }
        using RentedList<BarPlace> places = new();
        _bars.Find(world, request.User, places.List);
        if (request.Action is not { } action)
        {
            return request.Place is not { } emptied ? Refusal.Mistake("no place is named that is to be empty")
                : ActionBars.IndexOf(places.List, request.Row, emptied) < 0 ? IsThere
                : null;
        }
        if (_bars.FindFault(action) is { } fault)
        {
            return Refusal.Mistake(fault);
        }
        int present = ActionBars.IndexOf(places.List, request.Row, action);
        return present < 0 && action is { Kind: BarActionKind.Ability, Id: { } ability } && !ActionBars.HasLearned(world, request.User, ability) ? NotLearned
            : present >= 0 && (request.Place is null || places.List[present].Place == request.Place) && places.List[present].Action == action ? IsThere
            : request.Place is null && present < 0 && ActionBars.FindEmpty(world, request.User, request.Row, places.List) is null ? Full
            : null;
    }

    protected internal override PlacedOnBar Resolve(in PutOnBar request, OperationRolls rolls)
    {
        using RentedList<BarPlace> places = new();
        _bars.Find(rolls.World, request.User, places.List);
        (int row, BarAction? action) = (request.Row, request.Action);
        int? ready = ActionBars.ReadyOf(places.List, row);
        int present = action is { } put ? ActionBars.IndexOf(places.List, row, put) : -1;
        // Without a place it stays where it is, such as for another set.
        int place = request.Place ?? (present >= 0 ? places.List[present].Place : ActionBars.FindEmpty(rolls.World, request.User, row, places.List)!.Value);
        int? from = present >= 0 && places.List[present].Place != place ? places.List[present].Place : null;
        int? now = from is not null && ready == from ? place : ready;
        if (now == place && (action is not { } arriving || !_bars.IsThere(rolls.World, request.User, arriving)))
        {
            now = null;
        }
        return new(request.User, row, place, from, ready, now);
    }

    protected internal override bool CanBeReplaced(in PlacedOnBar outcome) => false;

    protected internal override void Apply(in PutOnBar request, in PlacedOnBar outcome, OperationChanges changes)
    {
        List<BarPlace> places = [];
        _bars.Find(changes.World, request.User, places);
        (int row, int place, int? from) = (outcome.Row, outcome.Place, outcome.From);
        for (int index = places.Count - 1; index >= 0; index--)
        {
            if (places[index].Row == row && (places[index].Place == place || places[index].Place == from))
            {
                places.RemoveAt(index);
            }
        }
        if (request.Action is { } action)
        {
            places.Add(new(row, place, action, IsReady: false));
        }
        ActionBars.SetReady(places, row, outcome.ReadyNow);
        changes.SetList(request.User, _state, [.. places]);
    }

    protected internal override void Tell(in PutOnBar request, in PlacedOnBar outcome, OperationEvents events)
    {
        events.Tell(outcome);
        if (outcome.From is { } from)
        {
            events.Tell(new BarChanged(outcome.User, outcome.Row, from));
        }
        events.Tell(new BarChanged(outcome.User, outcome.Row, outcome.Place));
        if (outcome.ReadyBefore != outcome.ReadyNow)
        {
            events.Tell(new BarReadied(outcome.User, outcome.Row, outcome.ReadyBefore, outcome.ReadyNow));
        }
    }
}

internal sealed class ReadyOnBarOperation(ActionBars bars, ListKind<BarPlace> state) : Operation<ReadyOnBar, BarReadied>
{
    private static readonly Refusal IsReady = new("it is ready already") { Kind = new("ore:same-as-present") };
    private static readonly Refusal Empty = new("nothing is there") { Kind = new("abilities:bar_empty") };

    private readonly ActionBars _bars = bars;
    private readonly ListKind<BarPlace> _state = state;

    protected internal override void Describe(in ReadyOnBar request, OperationScope scope)
    {
        scope.AddTarget(request.User);
        scope.AllowChange(request.User, _state);
    }

    protected internal override Refusal? Check(in ReadyOnBar request, WorldView world) =>
        ActionBars.CheckPlace(world, request.User, request.Row, request.Place)
        ?? (_bars.FindReady(world, request.User, request.Row) == request.Place ? IsReady
            : request.Place is { } place && (_bars.Find(world, request.User, request.Row, place) is not { } action || !_bars.IsThere(world, request.User, action)) ? Empty
            : null);

    // What the state says, which can be a place whose item has gone unheard.
    protected internal override BarReadied Resolve(in ReadyOnBar request, OperationRolls rolls) =>
        new(request.User, request.Row, _bars.FindReady(rolls.World, request.User, request.Row), request.Place);

    protected internal override bool CanBeReplaced(in BarReadied outcome) => false;

    protected internal override void Apply(in ReadyOnBar request, in BarReadied outcome, OperationChanges changes)
    {
        List<BarPlace> places = [];
        _bars.Find(changes.World, request.User, places);
        ActionBars.SetReady(places, request.Row, request.Place);
        changes.SetList(request.User, _state, [.. places]);
    }

    protected internal override void Tell(in ReadyOnBar request, in BarReadied outcome, OperationEvents events) => events.Tell(outcome);
}

/// <summary>What the user holds has changed: a ready place whose item is gone is ready no more, and all places that stand for items are told.</summary>
internal sealed class SettleBarOperation(ActionBars bars, ListKind<BarPlace> state) : Operation<SettleBar, SettledBar>
{
    private readonly ActionBars _bars = bars;
    private readonly ListKind<BarPlace> _state = state;

    protected internal override void Describe(in SettleBar request, OperationScope scope)
    {
        scope.AddTarget(request.User);
        scope.AllowChange(request.User, _state);
    }

    protected internal override SettledBar Resolve(in SettleBar request, OperationRolls rolls)
    {
        using RentedList<BarPlace> places = new();
        _bars.Find(rolls.World, request.User, places.List);
        List<BarPlace> ofItems = [];
        List<BarPlace> gone = [];
        foreach (BarPlace place in places.List)
        {
            if (place.Action.Kind is BarActionKind.Slot or BarActionKind.Item)
            {
                ofItems.Add(place);
                if (place.IsReady && !_bars.IsThere(rolls.World, request.User, place.Action))
                {
                    gone.Add(place);
                }
            }
        }
        return new(request.User, ofItems, gone);
    }

    protected internal override bool CanBeReplaced(in SettledBar outcome) => false;

    protected internal override void Apply(in SettleBar request, in SettledBar outcome, OperationChanges changes)
    {
        if (outcome.Gone.Count == 0)
        {
            return;
        }
        List<BarPlace> places = [];
        _bars.Find(changes.World, request.User, places);
        foreach (BarPlace gone in outcome.Gone)
        {
            ActionBars.SetReady(places, gone.Row, null);
        }
        changes.SetList(request.User, _state, [.. places]);
    }

    protected internal override void Tell(in SettleBar request, in SettledBar outcome, OperationEvents events)
    {
        foreach (BarPlace place in outcome.OfItems)
        {
            events.Tell(new BarChanged(outcome.User, place.Row, place.Place));
        }
        foreach (BarPlace gone in outcome.Gone)
        {
            events.Tell(new BarReadied(outcome.User, gone.Row, gone.Place, null));
        }
    }
}

/// <param name="User">Whose bar it is.</param>
/// <param name="OfItems">The places that stand for items.</param>
/// <param name="Gone">Those of them that were ready and have nothing any more.</param>
internal readonly record struct SettledBar(EntityId User, List<BarPlace> OfItems, List<BarPlace> Gone);

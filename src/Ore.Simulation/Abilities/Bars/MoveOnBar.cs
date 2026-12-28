// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities.Bars;

/// <summary>Moves what is on a place of an action bar to another place, also of another row. If something is there, the two change places. It is not asked whether the user
/// has it at the moment.</summary>
/// <param name="User">Whose bar it is.</param>
/// <param name="Row">The row that it leaves, from 0 on.</param>
/// <param name="Place">The place that it leaves, from 0 on.</param>
/// <param name="ToRow">The row in which it is put.</param>
/// <param name="ToPlace">The place on which it is put.</param>
public readonly record struct MoveOnBar(EntityId User, int Row, int Place, int ToRow, int ToPlace);

/// <summary>What <see cref="MoveOnBar"/> did.</summary>
/// <param name="User">Whose bar it is.</param>
/// <param name="Changed">The places that have something else now, each of which is told.</param>
/// <param name="Readied">The rows in which another place is ready now, each of which is told.</param>
public readonly record struct MovedOnBar(EntityId User, IReadOnlyList<BarChanged> Changed, IReadOnlyList<BarReadied> Readied);

internal sealed class MoveOnBarOperation(ActionBars bars, ListKind<BarPlace> state) : Operation<MoveOnBar, MovedOnBar>
{
    private static readonly Refusal Empty = new("nothing is there") { Kind = new("abilities:bar_empty") };
    private static readonly Refusal IsThere = new("it is there already") { Kind = new("ore:same-as-present") };

    private readonly ActionBars _bars = bars;
    private readonly ListKind<BarPlace> _state = state;

    protected internal override void Describe(in MoveOnBar request, OperationScope scope)
    {
        scope.AddTarget(request.User);
        scope.AllowChange(request.User, _state);
    }

    protected internal override Refusal? Check(in MoveOnBar request, WorldView world) =>
        ActionBars.CheckPlace(world, request.User, request.Row, request.Place)
        ?? ActionBars.CheckPlace(world, request.User, request.ToRow, request.ToPlace)
        ?? (_bars.Find(world, request.User, request.Row, request.Place) is null ? Empty
            : request.Row == request.ToRow && request.Place == request.ToPlace ? IsThere
            : null);

    protected internal override MovedOnBar Resolve(in MoveOnBar request, OperationRolls rolls)
    {
        List<BarPlace> before = [];
        _bars.Find(rolls.World, request.User, before);
        List<BarPlace> after = [.. before];
        Move(after, request);
        List<BarChanged> changed = [];
        List<BarReadied> readied = [];
        IReadOnlyList<int> rows = ActionBars.FindRows(rolls.World, request.User);
        for (int row = 0; row < rows.Count; row++)
        {
            for (int place = 0; place < rows[row]; place++)
            {
                if (ActionAt(before, row, place) != ActionAt(after, row, place))
                {
                    changed.Add(new(request.User, row, place));
                }
            }
            (int? was, int? now) = (ActionBars.ReadyOf(before, row), ActionBars.ReadyOf(after, row));
            if (was != now)
            {
                readied.Add(new(request.User, row, was, now));
            }
        }
        return new(request.User, changed, readied);
    }

    protected internal override bool CanBeReplaced(in MovedOnBar outcome) => false;

    protected internal override void Apply(in MoveOnBar request, in MovedOnBar outcome, OperationChanges changes)
    {
        List<BarPlace> places = [];
        _bars.Find(changes.World, request.User, places);
        Move(places, request);
        changes.SetList(request.User, _state, [.. places]);
    }

    protected internal override void Tell(in MoveOnBar request, in MovedOnBar outcome, OperationEvents events)
    {
        for (int index = 0; index < outcome.Changed.Count; index++)
        {
            events.Tell(outcome.Changed[index]);
        }
        for (int index = 0; index < outcome.Readied.Count; index++)
        {
            events.Tell(outcome.Readied[index]);
        }
    }

    private static BarAction? ActionAt(List<BarPlace> places, int row, int place) =>
        ActionBars.IndexOf(places, row, place) is >= 0 and var index ? places[index].Action : null;

    private static void Move(List<BarPlace> places, in MoveOnBar request)
    {
        BarPlace moved = TakeOut(places, ActionBars.IndexOf(places, request.Row, request.Place))!.Value;
        BarPlace? other = TakeOut(places, ActionBars.IndexOf(places, request.ToRow, request.ToPlace));
        PutIn(places, moved with { Row = request.ToRow, Place = request.ToPlace });
        if (other is { } back)
        {
            PutIn(places, back with { Row = request.Row, Place = request.Place });
        }
    }

    private static BarPlace? TakeOut(List<BarPlace> places, int index)
    {
        if (index < 0)
        {
            return null;
        }
        BarPlace taken = places[index];
        places.RemoveAt(index);
        return taken;
    }

    // An action is on one place of a row at most, and a row that has a ready place keeps it.
    private static void PutIn(List<BarPlace> places, BarPlace arriving)
    {
        bool isReady = TakeOut(places, ActionBars.IndexOf(places, arriving.Row, arriving.Action)) is { IsReady: true } || arriving.IsReady;
        places.Add(arriving with { IsReady = isReady && ActionBars.ReadyOf(places, arriving.Row) is null });
    }
}

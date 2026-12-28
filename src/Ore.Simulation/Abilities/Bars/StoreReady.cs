// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities.Bars;

/// <summary>Remembers under a number which place of each row is ready, in place of what was under the number. It is the place that is remembered and not what is on it.
/// </summary>
/// <param name="User">Whose bar it is.</param>
/// <param name="Number">The number, which the game chooses.</param>
public readonly record struct StoreReady(EntityId User, int Number);

/// <summary>Makes the places ready again that <see cref="StoreReady"/> has remembered under a number. A row stays as it is if its place has nothing that the user could use.
/// </summary>
/// <param name="User">Whose bar it is.</param>
/// <param name="Number">The number.</param>
public readonly record struct RecallReady(EntityId User, int Number);

/// <summary>What <see cref="StoreReady"/> did. It is told to the user.</summary>
/// <param name="User">Whose bar it is.</param>
/// <param name="Number">The number.</param>
public readonly record struct ReadyStored(EntityId User, int Number);

/// <summary>What <see cref="RecallReady"/> did.</summary>
/// <param name="User">Whose bar it is.</param>
/// <param name="Number">The number.</param>
/// <param name="Readied">The rows in which another place is ready now, each of which is told.</param>
public readonly record struct ReadyRecalled(EntityId User, int Number, IReadOnlyList<BarReadied> Readied);

/// <summary>The place that was ready in a row, or none for the hands.</summary>
internal readonly record struct StoredPlace(int Number, int Row, int? Place);

[JsonSerializable(typeof(StoredPlace))]
internal sealed partial class StoredForms : JsonSerializerContext;

internal sealed class StoreReadyOperation(ActionBars bars, ListKind<StoredPlace> stored) : Operation<StoreReady, ReadyStored>
{
    private readonly ActionBars _bars = bars;
    private readonly ListKind<StoredPlace> _stored = stored;

    protected internal override void Describe(in StoreReady request, OperationScope scope)
    {
        scope.AddTarget(request.User);
        scope.AllowChange(request.User, _stored);
    }

    protected internal override Refusal? Check(in StoreReady request, WorldView world) => ActionBars.CheckPlace(world, request.User, row: 0, place: null);

    protected internal override ReadyStored Resolve(in StoreReady request, OperationRolls rolls) => new(request.User, request.Number);

    protected internal override bool CanBeReplaced(in ReadyStored outcome) => false;

    protected internal override void Apply(in StoreReady request, in ReadyStored outcome, OperationChanges changes)
    {
        List<StoredPlace> stored = [];
        changes.World.GetList(request.User, _stored, stored);
        for (int index = stored.Count - 1; index >= 0; index--)
        {
            if (stored[index].Number == request.Number)
            {
                stored.RemoveAt(index);
            }
        }
        int rows = ActionBars.FindRows(changes.World, request.User).Count;
        for (int row = 0; row < rows; row++)
        {
            stored.Add(new(request.Number, row, _bars.FindReady(changes.World, request.User, row)));
        }
        changes.SetList(request.User, _stored, [.. stored]);
    }

    protected internal override void Tell(in StoreReady request, in ReadyStored outcome, OperationEvents events) => events.Tell(outcome);
}

internal sealed class RecallReadyOperation(ActionBars bars, ListKind<BarPlace> state) : Operation<RecallReady, ReadyRecalled>
{
    private static readonly Refusal Nothing = new("nothing is stored under the number") { Kind = new("abilities:nothing_stored") };

    private readonly ActionBars _bars = bars;
    private readonly ListKind<BarPlace> _state = state;

    protected internal override void Describe(in RecallReady request, OperationScope scope)
    {
        scope.AddTarget(request.User);
        scope.AllowChange(request.User, _state);
    }

    protected internal override Refusal? Check(in RecallReady request, WorldView world) =>
        ActionBars.CheckPlace(world, request.User, row: 0, place: null) ?? (_bars.TryGetStored(world, request.User, request.Number, row: 0, out _) ? null : Nothing);

    protected internal override ReadyRecalled Resolve(in RecallReady request, OperationRolls rolls)
    {
        WorldView world = rolls.World;
        List<BarReadied> readied = [];
        int rows = ActionBars.FindRows(world, request.User).Count;
        for (int row = 0; row < rows; row++)
        {
            int? before = _bars.FindReady(world, request.User, row);
            if (_bars.TryGetStored(world, request.User, request.Number, row, out int? stored) && stored != before
                && (stored is not { } place || (_bars.Find(world, request.User, row, place) is { } action && _bars.CouldUse(world, request.User, action))))
            {
                readied.Add(new(request.User, row, before, stored));
            }
        }
        return new(request.User, request.Number, readied);
    }

    protected internal override bool CanBeReplaced(in ReadyRecalled outcome) => false;

    protected internal override void Apply(in RecallReady request, in ReadyRecalled outcome, OperationChanges changes)
    {
        if (outcome.Readied.Count == 0)
        {
            return;
        }
        List<BarPlace> places = [];
        _bars.Find(changes.World, request.User, places);
        for (int index = 0; index < outcome.Readied.Count; index++)
        {
            ActionBars.SetReady(places, outcome.Readied[index].Row, outcome.Readied[index].Now);
        }
        changes.SetList(request.User, _state, [.. places]);
    }

    protected internal override void Tell(in RecallReady request, in ReadyRecalled outcome, OperationEvents events)
    {
        for (int index = 0; index < outcome.Readied.Count; index++)
        {
            events.Tell(outcome.Readied[index]);
        }
    }
}

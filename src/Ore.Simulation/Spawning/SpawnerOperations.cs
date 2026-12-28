// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Things.Timing;

namespace Ore.Simulation.Spawning;

internal sealed class SpawnFromOperation : Operation<SpawnFrom, SpawnFrom>
{
    private static readonly Refusal Away = new("it is away") { Kind = new("ore:away") };

    protected internal override void Describe(in SpawnFrom request, OperationScope scope) => scope.AddTarget(request.Spawner);

    protected internal override Refusal? Check(in SpawnFrom request, WorldView world) =>
        !Spawners.TryGet(world, request.Spawner, out SpawnerStatus status) ? Refusal.Mistake("it is no spawner")
            : world.IsAway(request.Spawner) ? Away
            : request.Count < 1 ? Refusal.Mistake("{Number} cannot be created", number: request.Count)
            : request.Count > status.CanMake ? Refusal.With("it can create only {Number} now", kind: new("ore:cannot-create-so-many"), number: status.CanMake)
            : null;

    protected internal override SpawnFrom Resolve(in SpawnFrom request, OperationRolls rolls) => request;

    protected internal override void Apply(in SpawnFrom request, in SpawnFrom outcome, OperationChanges changes)
    {
    }

    protected internal override void Tell(in SpawnFrom request, in SpawnFrom outcome, OperationEvents events) => events.Tell(outcome);
}

internal sealed class StartSpawnerOperation(StateKind<DueTurn> due) : Operation<StartSpawner, StartSpawner>
{
    private readonly StateKind<DueTurn> _due = due;

    protected internal override void Describe(in StartSpawner request, OperationScope scope)
    {
        scope.AddTarget(request.Spawner);
        scope.AllowChange(request.Spawner, _due);
    }

    protected internal override Refusal? Check(in StartSpawner request, WorldView world) =>
        Spawners.TryGet(world, request.Spawner, out _) ? null : Refusal.Mistake("it is no spawner");

    /// <summary>Does what was asked for while the spawner was away.</summary>
    /// <returns>Whether that was a start by somebody.</returns>
    internal bool DoWhatIsDue(RuleContext rule)
    {
        if (!rule.World.TryGet(rule.Owner, _due, out DueTurn due) || due.By is not { } by)
        {
            return false;
        }
        rule.Request(this, new StartSpawner(rule.Owner, by.Target));
        return true;
    }

    protected internal override StartSpawner Resolve(in StartSpawner request, OperationRolls rolls) => request with { IsDue = rolls.World.IsAway(request.Spawner) };

    protected internal override void Apply(in StartSpawner request, in StartSpawner outcome, OperationChanges changes) =>
        DueTurn.Note(changes, _due, outcome.Spawner, outcome.IsDue ? new(IsOn: true, new WeakId(outcome.By)) : null);

    protected internal override void Tell(in StartSpawner request, in StartSpawner outcome, OperationEvents events)
    {
        if (outcome.IsDue)
        {
            events.Tell(new DueTurn.Noted(outcome.Spawner));
        }
        else
        {
            events.Tell(outcome);
        }
    }
}

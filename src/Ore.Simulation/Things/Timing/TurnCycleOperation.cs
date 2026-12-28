// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things.Timing;

internal sealed class TurnCycleOperation(StateKind<DueTurn> due, StateKind<bool> turned) : Operation<TurnCycle, TurnCycle>
{
    private static readonly Refusal NoCycle = new("it has no cycle and is no spawner") { IsMistake = true };

    private readonly StateKind<DueTurn> _due = due;

    // Whether it was started or stopped last, also while it was away.
    private readonly StateKind<bool> _turned = turned;

    protected internal override void Describe(in TurnCycle request, OperationScope scope)
    {
        scope.AddTarget(request.Thing);
        scope.AllowChange(request.Thing, _due);
        scope.AllowChange(request.Thing, _turned);
    }

    protected internal override Refusal? Check(in TurnCycle request, WorldView world) => RunsByItself(world, request.Thing) ? null : NoCycle;

    /// <summary>Whether it was stopped while it was away, and has not heard of it yet.</summary>
    internal bool IsStopDue(WorldView world, EntityId thing) => world.TryGet(thing, _due, out DueTurn due) && !due.IsOn;

    /// <summary>Does what was asked for while the thing was away.</summary>
    internal void DoWhatIsDue(RuleContext rule)
    {
        if (rule.World.TryGet(rule.Owner, _due, out DueTurn due) && due.By is null)
        {
            rule.Request(this, new TurnCycle(rule.Owner, due.IsOn));
        }
    }

    internal static bool HasCycle(WorldView world, EntityId thing) => world.FindParameters<Cycle>(thing) is not null;

    /// <summary>Whether a cycle that is made now is to run.</summary>
    internal bool Runs(WorldView world, EntityId thing) =>
        world.FindParameters<Cycle>(thing) is { } cycle && (world.TryGet(thing, _turned, out bool isOn) ? isOn : !cycle.StartsOff);

    // A spawner keeps this itself.
    internal static bool? FindLasting(WorldView world, EntityId thing, bool isOn) =>
        world.FindParameters<Cycle>(thing) is { } cycle && isOn == cycle.StartsOff ? isOn : null;

    private static bool RunsByItself(WorldView world, EntityId thing)
    {
        using RentedList<EntityId> rules = new();
        world.FindRules(thing, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (world.GetParameters(rule) is IRunsByItself)
            {
                return true;
            }
        }
        return false;
    }

    protected internal override TurnCycle Resolve(in TurnCycle request, OperationRolls rolls) => request with { IsDue = rolls.World.IsAway(request.Thing) };

    protected internal override void Apply(in TurnCycle request, in TurnCycle outcome, OperationChanges changes)
    {
        DueTurn.Note(changes, _due, outcome.Thing, outcome.IsDue ? new(outcome.IsOn, By: null) : null);
        changes.Set(outcome.Thing, _turned, outcome.IsOn);
    }

    protected internal override void Tell(in TurnCycle request, in TurnCycle outcome, OperationEvents events)
    {
        if (outcome.IsDue)
        {
            events.Tell(new DueTurn.Noted(outcome.Thing));
        }
        else
        {
            events.Tell(outcome);
        }
    }
}

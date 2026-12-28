// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Triggers;

namespace Ore.Narrative.Triggers;

/// <summary>A signal for a thing that sleeps or is not in the world now.</summary>
/// <param name="Thing">The name of the thing.</param>
/// <param name="By">The name of who gave it, or the default for nobody who has one.</param>
/// <param name="ComesAgain">Whether its sender is as new after the load of a save at a waypoint, and gives it once more then.</param>
internal readonly record struct WaitingSignal(DefinitionId Thing, DefinitionId By, bool ComesAgain);

/// <summary>The signals of a world that wait until their things are awake, in the order in which they were given.</summary>
internal sealed class WaitingSignals
{
    private readonly ListKind<WaitingSignal> _kept;

    public WaitingSignals(RuleSchemaBuilder rules, Levels levels)
    {
        _kept = rules.States.AddList("narrative:waiting-signals", 1, TriggerForms.Default.WaitingSignal, isLasting: true, comesBackAs: ComeBack);
        (Keep, Deliver) = (new(_kept), new(_kept));
        rules.AddOperation("narrative:keep-signal", Keep);
        rules.AddOperation("narrative:deliver-signals", Deliver);

        IReadOnlyList<WaitingSignal> ComeBack(IReadOnlyList<WaitingSignal> saved) =>
            [.. saved.Where(static one => !one.ComesAgain).Select(one => one with { Thing = levels.CurrentIdOf(one.Thing), By = one.By == default ? default : levels.CurrentIdOf(one.By) })];
    }

    public KeepSignalOperation Keep { get; }

    public DeliverSignalsOperation Deliver { get; }

    public bool AreAny(WorldView world)
    {
        List<WaitingSignal> waiting = [];
        world.GetList(world.Entity, _kept, waiting);
        return waiting.Count > 0;
    }

    /// <summary>Gives those whose things are awake by now, and drops those whose things never come again.</summary>
    /// <param name="rule">The rule that asks for it.</param>
    /// <param name="waiting">For those that wait.</param>
    [NoAllocation]
    public void Look(RuleContext rule, List<WaitingSignal> waiting)
    {
        WorldView world = rule.World;
        waiting.Clear();
        world.GetList(world.Entity, _kept, waiting);
        for (int index = 0; index < waiting.Count; index++)
        {
            DefinitionId name = waiting[index].Thing;
            if (IsAnyBefore(waiting, index, name))
            {
                continue;
            }
            bool isThere = world.TryFind(name, out EntityId thing);
            if (isThere ? !world.IsAway(thing) : !WorldRegions.WillBeMade(world, name))
            {
                rule.Request(Deliver, new DeliverSignals(world.Entity, name, thing));
            }
        }
    }

    [NoAllocation]
    private static bool IsAnyBefore(List<WaitingSignal> waiting, int end, DefinitionId name)
    {
        for (int index = 0; index < end; index++)
        {
            if (waiting[index].Thing == name)
            {
                return true;
            }
        }
        return false;
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Things.Timing;

namespace Ore.Simulation.Things;

/// <summary>Declares the clocks that content gives to things and actors.</summary>
public static class ClockRules
{
    /// <summary>Adds <see cref="Cooldown"/>, <see cref="EndCooldowns"/> and <see cref="Cycle"/>, the command <c>end_cooldowns {who} {what}</c>, where
    /// <c>all</c> ends all, and the commands <c>start {thing}</c> and <c>stop {thing}</c> for cycles.</summary>
    /// <returns>Starts and stops a cycle.</returns>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static Operation<TurnCycle, TurnCycle> AddClocks(this GameSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        RuleSchemaBuilder rules = setup.Rules;
        TellOperation<CycleCame> come = new(static came => came.Thing);
        TurnCycleOperation turn = new(setup.DueTurn, rules.States.AddState("things:turned", 1, ThingForms.Default.Boolean, isLasting: true, lastsAs: TurnCycleOperation.FindLasting));
        setup.Turn = turn;
        rules.AddOperation("things:cycle-comes", come);
        rules.AddOperation("things:turn-cycle", turn);
        rules.AddRule("things:cooldown", 1, new CooldownRule());
        // A skill bar greys while one runs.
        rules.CountChanges("things:cooldown", rules.ChangeAspects.Abilities);
        rules.AddRule("things:end-cooldowns", 1, new EndCooldownsRule());
        rules.AddRule("things:cycle", 1, new CycleRule(come, turn, setup.HasCycleOfLevel), ThingForms.Default.CycleState);
        setup.Commands.Add(
            "end_cooldowns",
            [CommandParameter.Actor("who"), CommandParameter.Known("what", "'all' or an id", static what => DefinitionId.TryCreate(what, out _))],
            static call => new Attach(call["who"], new EndCooldowns(call.GetText("what") is "all" ? null : new DefinitionId(call.GetText("what")))),
            waits: false);
        setup.Commands.Add("start", [CommandParameter.Somebody("thing")], turn, static call => new TurnCycle(call["thing"], true));
        setup.Commands.Add("stop", [CommandParameter.Somebody("thing")], turn, static call => new TurnCycle(call["thing"], false));
        return turn;
    }
}

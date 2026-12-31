// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Commands;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;

namespace Ore.Simulation.TimeOfDay;

/// <summary>The setup call for the hour and the day of the world.</summary>
public static class WorldClockRules
{
    private const string KeptBy = "the clock";

    /// <summary>Gives the worlds of a game an hour and a day: the name <c>hour</c>, the facts <c>day</c> and, with <see cref="ClockOptions.Parts"/>, <c>day_part</c>, and the commands
    /// <c>pass_time {hours}</c>, <c>pass_time_until {hour}</c>, <c>set_hour {hour}</c>, <c>start_clock</c> and <c>stop_clock</c>.</summary>
    /// <param name="setup">The game.</param>
    /// <param name="options">How the days go by.</param>
    /// <exception cref="ArgumentException">It is added already, or an option has no meaning.</exception>
    public static WorldClock AddWorldClock(this GameSetup setup, ClockOptions options)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(options);
        options.ThrowIfInvalid();
        FactDefinition day = setup.Facts.Add(new(new("day"), FactType.Number, @default: JsonSerializer.SerializeToElement(1)) { KeptBy = KeptBy });
        FactDefinition? part = options.Parts.Count == 0 ? null : setup.Facts.Add(new(
            new("day_part"), FactType.Choice, [.. options.Parts.Select(static one => one.Name)], JsonSerializer.SerializeToElement(FindFirstPart(options)))
        { KeptBy = KeptBy });
        WorldClock clock = new(options, setup.Rules.States.AddState("clock:state", 1, ClockForms.Default.ClockState, isLasting: true), day, part);
        setup.Facts.AddName(new GameName("hour", FormulaType.Number, scope => clock.Read(scope.World).Hour));
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddOperation("clock:pass-time", clock.Pass);
        rules.AddOperation("clock:set-hour", clock.Set);
        rules.AddOperation("clock:turn", clock.Turn);
        rules.AddOperation("clock:strike", clock.Strike);
        rules.AddRule(KeepClockRule.Name, 1, new KeepClockRule(clock));
        setup.Commands.Add(
            "pass_time",
            [CommandParameter.Formula("hours")],
            clock.Pass,
            static call => new PassTime(call.World.Entity) { Hours = call.GetNumber("hours") },
            findFault: static given => given.GetValueOrDefault("hours") is <= 0f ? "'hours' is above 0, since time passes only forward." : null);
        setup.Commands.Add(
            "pass_time_until", [CommandParameter.Formula("hour")], clock.Pass, static call => new PassTime(call.World.Entity) { Until = call.GetNumber("hour") }, findFault: FindFault);
        setup.Commands.Add("set_hour", [CommandParameter.Formula("hour")], clock.Set, static call => new SetHour(call.World.Entity, call.GetNumber("hour")), findFault: FindFault);
        setup.Commands.Add("start_clock", [], clock.Turn, static call => new TurnClock(call.World.Entity, Runs: true));
        setup.Commands.Add("stop_clock", [], clock.Turn, static call => new TurnClock(call.World.Entity, Runs: false));
        return clock;
    }

    private static string FindFirstPart(ClockOptions options) => options.Parts.LastOrDefault(part => part.From <= options.StartsAt, options.Parts[^1]).Name;

    private static string? FindFault(IReadOnlyDictionary<string, object> given) =>
        given.GetValueOrDefault("hour") is float hour && !WorldClock.IsHour(hour) ? "'hour' is from 0 to below 24." : null;
}

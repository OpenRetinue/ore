// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Content;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Triggers;

namespace Ore.Narrative.Triggers;

/// <summary>The setup call of triggers for a game.</summary>
public static class TriggerRules
{
    private const string WhenAwake = "whenAwake";

    /// <summary>Adds triggers in the levels, the role <see cref="LevelTriggers.Activator"/>, and the commands <c>turn_on</c>, <c>turn_off</c> and
    /// <c>signal</c>.</summary>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static LevelTriggers AddTriggers(this GameSetup setup, TriggerOptions options)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(options);
        RuleSchemaBuilder rules = setup.Rules;
        setup.Facts.AddRole(LevelTriggers.Activator);
        LevelTriggers? triggers = null;
        DefinitionCatalog<TriggerDefinition> definitions =
            setup.Content.AddDefinitions<TriggerDefinition>(options.Folder, check: definition => triggers!.Check(definition));
        triggers = new LevelTriggers(definitions, options, setup);
        CommandParameter trigger = CommandParameter.Definition("trigger", triggers.Find);
        setup.Commands.Add("turn_on", [trigger], triggers.Turn, static call => Turned(call, isOff: false));
        setup.Commands.Add("turn_off", [trigger], triggers.Turn, static call => Turned(call, isOff: true));
        setup.Commands.Add(
            "signal",
            [CommandParameter.Somebody("thing").AsAwaited(WhenAwake), CommandParameter.Somebody("by"), CommandParameter.Flag(WhenAwake).AsOptional()],
            (rule, call, giver) => GiveSignal(triggers, rule, call, giver));
        rules.AddOperation("narrative:turn-trigger", triggers.Turn);
        rules.AddOperation("narrative:act", triggers.Act);
        rules.AddOperation("narrative:fire-trigger", triggers.Fire);
        rules.AddOperation("narrative:continue-triggers", triggers.Continue);
        rules.AddOperation("narrative:begin-trigger", triggers.BeginOne);
        rules.AddOperation("narrative:look-again", triggers.LookAgain);
        rules.AddOperation("narrative:find-next", triggers.FindNext);
        rules.AddOperation("narrative:end-leaving", triggers.EndLeaving);
        rules.AddOperation("narrative:leave-next", triggers.LeaveNext);
        rules.AddRule(KeepTriggersRule.Name, 1, new KeepTriggersRule(triggers));
        rules.AddRule("narrative:trigger", 1, new TriggerRule(triggers), TriggerForms.Default.TriggerMemory);
        setup.AddLastStep(triggers.Prepare);
        rules.AddLoadCheck(triggers.FindLost);
        rules.AddToSave("narrative:triggers", TriggerForms.Default.SavedTriggers, triggers.TakeSaved, triggers.GiveSaved);
        return triggers;
    }

    private static void GiveSignal(LevelTriggers triggers, RuleContext rule, CommandCall call, ICommandGiver giver)
    {
        if (!call.Has(WhenAwake) || !call.GetFlag(WhenAwake))
        {
            giver.Follow(rule.Request(triggers.Signals, new Signal(call["thing"], call["by"])));
            return;
        }
        // A game without triggers has no rule yet that looks at what waits.
        List<EntityId> rules = [];
        rule.World.FindRules<KeepTriggers>(rules);
        if (rules.Count == 0)
        {
            rule.Attach(new Attach(rule.World.Entity, new KeepTriggers()) { Source = default(EntityId), Lasts = Lasts.ByItself }, out _);
        }
        call.TryGetName("thing", out DefinitionId thing);
        call.TryGetName("by", out DefinitionId by);
        giver.Follow(rule.Request(triggers.Waiting.Keep, new KeepSignal(rule.World.Entity, new(thing, by, ComesAgain: giver is TriggerActions { ResetsOnLoad: true }))));
    }

    private static TriggerTurned Turned(CommandCall call, bool isOff) =>
        new(call.World.Entity, call.GetDefinition<TriggerDefinition>("trigger").Id, isOff);
}

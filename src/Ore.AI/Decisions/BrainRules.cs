// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.AI.Decisions.Choices;
using Ore.AI.Decisions.Incoming;
using Ore.AI.Targets;
using Ore.Content;
using Ore.Simulation.Abilities;
using Ore.Simulation.Commands;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;

namespace Ore.AI.Decisions;

/// <summary>Adds the brain to a game.</summary>
public static class BrainRules
{
    /// <summary>Lets actors decide by themselves, with the rules <see cref="Brain"/>, <see cref="Guard"/>, <see cref="Home"/>,
    /// <see cref="ForcedTarget"/>, <see cref="Ignored"/>, <see cref="CallsForHelp"/> and <see cref="Dormant"/>, and the choices <see cref="KeepNear"/>, <see cref="AttackThreat"/>,
    /// <see cref="UseAbilities"/>, <see cref="Flee"/>, <see cref="Investigate"/> and <see cref="FollowOrdersOnly"/>, the command
    /// <c>begin_beats {who}</c>, with abilities also <c>autocast {who} {ability} {on}</c>, the roles <c>source</c> and <c>target</c>, and the names <c>threat</c>, <c>threat_share</c>, <c>nearness</c>,
    /// <c>seconds_since_threat</c>, <c>attacked_by_leader</c>, <c>in_sight</c>, <c>threat_to_leader</c> and <c>attack_room</c> for the formulas of <see cref="AgainstEnemies"/>.
    /// Any formula reads <c>enemies_known</c> of somebody: how many enemies they know who are alive and there,
    /// <c>seconds_to_shot</c>: how soon the next shot of an enemy reaches them, or infinity, and <c>seconds_to_impact</c>: how soon the next sign of an enemy in
    /// which they stand has its effect, or infinity.</summary>
    /// <returns>For choices of the game, which content then knows too.</returns>
    /// <exception cref="ArgumentException">It is added already, a time to ignore somebody or to try again is not above 0, or there is neither an attack nor abilities.</exception>
    public static Brains AddBrain(this GameSetup setup, BrainOptions options)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(options);
        if (!(options.IgnoreSeconds > 0))
        {
            throw new ArgumentException($"Nobody ignores somebody for {options.IgnoreSeconds} s.", nameof(options));
        }
        if (options.RetrySeconds is { } retry && !(retry > 0))
        {
            throw new ArgumentException($"Nobody tries again after {retry} s.", nameof(options));
        }
        if (options is { MakeAttack: null, Abilities: null })
        {
            throw new ArgumentException($"Nobody can attack without '{nameof(options.MakeAttack)}' or '{nameof(options.Abilities)}'.", nameof(options));
        }
        RuleSchemaBuilder rules = setup.Rules;
        TellOperation<Rethink> rethink = new(static rethink => rethink.Actor);
        rules.AddOperation("ai:rethink", rethink);
        TellOperation<BeginBeats> beginBeats = new(static begin => begin.Actor);
        rules.AddOperation("ai:begin-beats", beginBeats);
        setup.Commands.Add("begin_beats", [CommandParameter.Somebody("who")], beginBeats, static call => new BeginBeats(call["who"]));
        TellOperation<TargetChanged> targetChanged = new(static changed => changed.Actor);
        rules.AddOperation("ai:target-changed", targetChanged);
        Autocast autocast = new(options.Abilities, rules.States.AddList("ai:autocast", 1, AutocastForms.Default.AutocastSwitch, isLasting: true));
        rules.AddOperation("ai:set-autocast", autocast.Set);
        if (options.Abilities is { } known)
        {
            setup.Commands.Add(
                "autocast",
                [CommandParameter.Actor("who"), CommandParameter.Definition("ability", known.Find), CommandParameter.Flag("on")],
                autocast.Set,
                static call => new SetAutocast(call["who"], call.GetDefinition<AbilityDefinition>("ability").Id, call.GetFlag("on")));
        }
        Brains brains = new(options, rethink, beginBeats, targetChanged, setup.Content, setup.Facts, autocast);
        options.Awareness.WouldAttack = brains.WouldAttack;
        options.Abilities?.WarnOfTelegraphs(
            asTheyAppear: (options.Warnings & BrainWarnings.Telegraphs) != 0, asSomebodyEnters: (options.Warnings & BrainWarnings.EnteredTelegraphs) != 0);
        options.Abilities?.WarnOfBlows((options.Warnings & BrainWarnings.Blows) != 0);
        EnemyNames.AddTo(setup.Facts);
        setup.Facts.AddActorNumber("enemies_known", (world, who) => DecisionContext.CountEnemies(options, world, who));
        setup.Facts.AddActorNumber(IncomingShots.Name, (world, who) => IncomingShots.GetSecondsToNext(options, world, who));
        setup.Facts.AddActorNumber(IncomingImpacts.Name, (world, who) => IncomingImpacts.GetSecondsToNext(options, world, who));
        setup.Facts.AddActorNumber(IncomingBlows.Name, IncomingBlows.GetSecondsToNext);
        brains.AddChoice("ai:keep-near", new KeepNearChoice());
        if (options.MakeAttack is { } makeAttack)
        {
            brains.AddChoice("ai:attack-threat", new AttackThreatChoice(makeAttack));
        }
        brains.AddChoice("ai:flee", new FleeChoice());
        brains.AddChoice("ai:avoid-telegraphs", new AvoidTelegraphsChoice());
        if (options is { Orders.GetSpeed: null, Abilities: null })
        {
            setup.AddLastStep(() => setup.Content.FindAll<AvoidTelegraphs>(nested: true).Where(static one => one.Value.Speed is null)
                .Select(static one => one.Problem("It needs a 'speed', since the game gives none.", ".speed")));
        }
        brains.AddChoice("ai:investigate", new InvestigateChoice());
        brains.AddChoice("ai:follow-orders-only", new FollowOrdersOnlyChoice());
        if (options.Abilities is { } abilities)
        {
            brains.AddChoice("ai:abilities", new UseAbilitiesChoice(abilities, brains));
            setup.AddLastStep(() =>
            {
                AbilityDefinition[] all = [.. setup.Content.FindAll<AbilityDefinition>().Select(static one => one.Value)];
                brains.NoteAbilities(all);
                return setup.Content.FindAll<UseAbilities>(nested: true).SelectMany(
                    one => one.Value.Marks.Where(mark => !all.Any(ability => ability.HasAnyMark([mark]))),
                    static (one, mark) => one.Problem($"No ability has the mark '{mark}', so none is used for it.", ".marks"));
            });
        }
        rules.AddRule("ai:brain", 10, new BrainRule(options, brains, rules.AddTurns("ai:waits-to-decide")), BrainForms.Default.BrainState);
        rules.AddRule("ai:guard", 1, new GuardRule(options.Life, options.Awareness));
        rules.AddRule("ai:guard-thing", 1, new GuardThingRule());
        rules.AddRule("ai:guard-summoner", 1, new GuardSummonerRule());
        setup.AddLastStep(() => setup.Content.FindAll<GuardThing>()
            .Where(static one => one.Value.Thing.Definition is { IsVolume: true } or { What.Definition.Body: null })
            .Select(static one => one.Problem($"'{one.Value.Thing.Id}' has no body, so nobody guards it.", ".thing")));
        rules.AddRule("ai:home", 1, new HomeRule(options, brains), BrainForms.Default.HomeState);
        rules.AddRule("ai:forced-target", 1, new ForcedTargetRule(brains));
        rules.AddRule("ai:target-bonus", 1, new TargetBonusRule(setup.Facts));
        rules.AddRule("ai:ignored", 1, new IgnoredRule());
        rules.AddRule("ai:investigates", 1, new InvestigatesRule(), BrainForms.Default.InvestigatesState);
        rules.AddRule("ai:keeps-set", 1, new KeepsSetRule());
        rules.AddRule("ai:calls-for-help", 1, new CallsForHelpRule(options));
        rules.AddRule("ai:calls-of-all", 1, new CallsOfAllRule(options));
        rules.AddRule("ai:dormant", 3, new DormantRule(options), BrainForms.Default.DormantState);
        return brains;
    }
}

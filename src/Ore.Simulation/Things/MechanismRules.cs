// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Abilities;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Loot;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things.Affecting;
using Ore.Simulation.Things.Moving;
using Ore.Simulation.Things.Using;

namespace Ore.Simulation.Things;

/// <summary>Declares what things that somebody uses are made of.</summary>
public static class MechanismRules
{
    // The position that is_open asks for.
    private const string Open = "open";

    /// <summary>Adds things that can have the rules <see cref="Mechanism"/>, <see cref="Blocks"/>, <see cref="Spills"/>, <see cref="Platform"/>, <see cref="LevelGround"/>
    /// and <see cref="Affects"/> with its roles <c>target</c>, <c>volume</c> and <c>maker</c>, the command <c>move {thing} {position}</c>, and for conditions
    /// <c>is_open(north_gate)</c>: whether a thing of a level is in its position <c>open</c>,
    /// and not on the way, and <c>goes_to(north_gate, open)</c>: whether it was sent there last, or stands there.</summary>
    /// <exception cref="ArgumentException">Mechanisms are added already.</exception>
    public static Mechanisms AddMechanisms(this GameSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        RuleSchemaBuilder rules = setup.Rules;
        Mechanisms? made = null;
        StateKind<MechanismState> position = rules.States.AddState(
            "things:position", 1, ThingForms.Default.MechanismState, isLasting: true,
            lastsAs: (world, thing, state) => made!.FindLasting(world, thing, state, startsAgain: setup.Turn?.Runs(world, thing) == true));
        Platforms platforms = new(() => setup.Levels);
        Mechanisms mechanisms = made = new(position) { Platforms = platforms };
        ArriveOperation arrive = new(mechanisms, position);
        rules.AddOperation("things:move", mechanisms.Move);
        rules.AddOperation("things:arrive", arrive);
        rules.AddRule("things:mechanism", 1, new MechanismRule(mechanisms, arrive));
        rules.AddRule("things:blocks", 1, new BlocksRule(mechanisms));
        setup.AddLastStep(() => setup.Content.FindAll<EntityDefinition>().Where(static one => one.Value.Volume is not null || one.Value.Body is not null).SelectMany(
            static one => one.Value.Rules.Values.OfType<Blocks>().Select(blocks => BlocksRule.FindFaultOn(blocks, one.Value.Volume is not null)).OfType<string>(),
            static (one, fault) => one.Problem($"It cannot close the way like that: {fault}.", ".rules")));
        TellLootOperation tellLoot = new();
        rules.AddOperation("things:tell-spilled", tellLoot);
        rules.AddRule("things:spills", 1, new SpillsRule(tellLoot), ThingForms.Default.SpillsState);
        rules.AddRule("things:platform", 1, new PlatformRule(platforms, mechanisms));
        rules.AddRule("things:ride", 1, new RideRule(mechanisms));
        rules.AddRule("things:ground", 1, new LevelGroundRule(platforms, mechanisms));
        setup.Facts.AddRole(Affects.Target);
        setup.Facts.AddRole(Affects.Volume);
        setup.Facts.AddRole(Affects.Maker);
        EffectTurnOperation waitForTurn = new();
        rules.AddOperation("things:wait-for-turn", waitForTurn);
        rules.AddRule("things:affects", 1, new AffectsRule(mechanisms, new AffectsPlans(setup), waitForTurn), ThingForms.Default.AffectsState);
        setup.Commands.Add(
            "move",
            [CommandParameter.Somebody("thing"), CommandParameter.Text("position")],
            mechanisms.Move,
            static call => new MoveMechanism(call["thing"], call.GetText("position")));
        setup.Facts.AddFunction(GameFunction.Of<PlacedThing>("is_open", FormulaType.Flag, (scope, thing) => IsOpen(scope.World, thing) ? 1 : 0, CheckThatItOpens));
        setup.Content.AddFreeNames(static id => new MechanismPosition(id));
        setup.Facts.AddFunction(GameFunction.Of<PlacedThing, MechanismPosition>(
            "goes_to", FormulaType.Flag, (scope, thing, to) => GoesTo(scope.World, thing, to.Id.Value) ? 1 : 0, CheckThatItGoes));
        return mechanisms;

        string? CheckThatItOpens(PlacedThing thing) =>
            Has(thing, Open) ? null : $"'{thing.Id}' has no mechanism with a position '{Open}', so nothing can ask whether it is open.";

        string? CheckThatItGoes(PlacedThing thing, MechanismPosition position) =>
            Has(thing, position.Id.Value) ? null : $"'{thing.Id}' has no mechanism with a position '{position.Id}', so nothing can ask whether it goes there.";

        bool Has(PlacedThing thing, string position) =>
            (setup.Entities?.RulesOf(thing.Id, thing.What?.Id) ?? []).Any(rule => rule is Mechanism mechanism && mechanism.Positions.Contains(position));

        bool IsOpen(WorldView world, PlacedThing thing) => FindStatus(world, thing, Open) is { } status ? status.Position == Open : WillBeAt(world, thing, Open, inTheEnd: false);

        bool GoesTo(WorldView world, PlacedThing thing, string position) =>
            FindStatus(world, thing, position) is { } status ? status.Wanted == position : WillBeAt(world, thing, position, inTheEnd: true);

        // Null for one that is not in the world now.
        MechanismStatus? FindStatus(WorldView world, PlacedThing thing, string position) =>
            !world.TryFind(thing.Id, out EntityId found) ? null
                : mechanisms.TryGet(world, found, out Mechanism? mechanism, out MechanismState state) && mechanism.IndexOf(position) >= 0
                    ? Mechanisms.GetStatus(world, mechanism, state)
                    : throw new InvalidOperationException($"'{thing.Id}' has no position '{position}', so nothing can ask about it.");

        // Of one that nobody is near and that the regions have not made or have removed.
        bool WillBeAt(WorldView world, PlacedThing thing, string position, bool inTheEnd) =>
            setup.Entities?.RulesOf(thing.Id, thing.What?.Id).OfType<Mechanism>().FirstOrDefault() is { } mechanism && mechanisms.FindKept(world, thing.Id, mechanism) is { } kept
                && (inTheEnd ? kept.Wanted : kept.To) == mechanism.IndexOf(position);
    }

    /// <summary>Adds things that can have the rule <see cref="Usable"/>, the order <see cref="Use"/>, and the commands <c>lock {thing}</c> and
    /// <c>unlock {thing}</c>.</summary>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static Usables AddUsables(this GameSetup setup, UsableOptions options)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(options);
        RuleSchemaBuilder rules = setup.Rules;
        setup.Facts.AddRole(Usables.User);
        Usables usables = new(options, setup.Facts, rules.States.AddState("things:use-count", 1, ThingForms.Default.UsableState, isLasting: true, lastsAs: Usables.FindLasting));
        TellOperation<UseRefused> refuse = new(static told => told.Thing, getSource: static told => told.User);
        rules.AddOperation("things:use", usables.Use);
        rules.AddOperation("things:refuse-use", refuse);
        rules.AddOperation("things:set-lock", usables.Lock);
        rules.AddRule("things:usable", 1, new UsableRule(options.Mechanisms, setup.Signals, () => rules.HasRule("things:cooldown"), options.GetScope is null ? setup.Facts : null));
        rules.AddRule("things:occupied", 1, new OccupiedRule(options.Mechanisms));
        rules.AddRule("things:use", 1, new UseRule(options, usables, refuse), ThingForms.Default.UseState);
        setup.Commands.Add("lock", [CommandParameter.Somebody("thing")], usables.Lock, static call => new SetLock(call["thing"], true));
        setup.Commands.Add("unlock", [CommandParameter.Somebody("thing")], usables.Lock, static call => new SetLock(call["thing"], false));
        return usables;
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Actors;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Spawning;

/// <summary>What <see cref="SpawnerRules.AddSpawners"/> needs to know of the game.</summary>
public sealed record SpawnerOptions
{
    /// <summary>What spawners create, from <see cref="EntityRules.AddEntities(GameSetup, EntityOptions?)"/>.</summary>
    public required EntityDefinitions Entities { get; init; }

    /// <summary>The life of those who die with their spawner. <see cref="Spawner.ChildrenDie"/> needs it.</summary>
    public Life? Life { get; init; }

    /// <summary>Whether nothing appears while somebody is near, such as a member of the party who is not dead.
    /// <see cref="Spawner.WaitsWhileNear"/> needs it.</summary>
    public Func<WorldView, EntityId, bool>? CountsAsNear { get; init; }
}

/// <summary>The setup call for spawners.</summary>
public static class SpawnerRules
{
    /// <summary>Adds the rule <see cref="Spawner"/>, the commands <c>spawn_from {thing} {count}</c> and <c>start_by {thing} {by}</c>, and for
    /// conditions the numbers <c>alive_from(hole)</c> and <c>made_by(hole)</c>. The commands <c>start</c> and <c>stop</c> are those of
    /// <see cref="ClockRules.AddClocks"/>.</summary>
    /// <exception cref="ArgumentException">They are added already.</exception>
    public static Spawners AddSpawners(this GameSetup setup, SpawnerOptions options)
    {
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentNullException.ThrowIfNull(options);
        RuleSchemaBuilder rules = setup.Rules;
        Spawners spawners = new(rules.States.AddState("entities:maker", 1, SpawnForms.Default.SpawnMaker), setup.DueTurn, options.Entities);
        setup.Spawners = spawners;
        SpawnerRule.Tells tells = new(
            new(static told => told.Spawner), new(static told => told.Spawner), new(static told => told.Spawner), new(static told => told.Spawner));
        rules.AddOperation("entities:place-spawned", tells.Placed);
        rules.AddOperation("entities:tell-spawned", tells.Spawned);
        rules.AddOperation("entities:begin-wave", tells.Wave);
        rules.AddOperation("entities:tell-cleared", tells.Cleared);
        rules.AddOperation("entities:spawn-from", spawners.SpawnFrom);
        rules.AddOperation("entities:start-spawner", spawners.Start);
        TellOperation<SpawnedDied> died = new(static told => told.Spawner);
        rules.AddOperation("entities:tell-spawned-died", died);
        rules.AddEngineRule(SpawnedDeathRule.Name, 1, new SpawnedDeathRule(died));
        Func<WorldView, EntityId, EntityId, IReadOnlyList<RuleParameters>>? findOthers = rules.FindRulesOfDeath;
        rules.FindRulesOfDeath = (world, who, source) =>
        {
            IReadOnlyList<RuleParameters> others = findOthers?.Invoke(world, who, source) ?? [];
            return spawners.TryGetMaker(world, who, out SpawnMaker maker) && world.Exists(maker.Spawner.Target)
                ? [.. others, new SpawnedDeath(maker.Spawner, new WeakId(source))]
                : others;
        };
        rules.AddRule("entities:spawned", 1, new SpawnedRule());
        rules.AddRule("entities:spawn-loss", 1, new SpawnLossRule());
        rules.AddRule(SpawnerRule.Name, 1, new SpawnerRule(options, spawners, tells, () => setup.Turn), SpawnForms.Default.SpawnerState);
        setup.Commands.Add(
            "spawn_from",
            [CommandParameter.Somebody("thing"), CommandParameter.Formula("count", least: 1)],
            spawners.SpawnFrom,
            static call => new SpawnFrom(call["thing"], (int)MathF.Round(call.GetNumber("count"))));
        setup.Commands.Add(
            "start_by",
            [CommandParameter.Somebody("thing"), CommandParameter.Somebody("by")],
            spawners.Start,
            static call => new StartSpawner(call["thing"], call["by"]));
        setup.Facts.AddFunction(GameFunction.Of<PlacedThing>("alive_from", FormulaType.Number, (scope, thing) => Read(scope.World, thing).Alive, CheckThatItSpawns));
        setup.Facts.AddFunction(GameFunction.Of<PlacedThing>("made_by", FormulaType.Number, (scope, thing) => Read(scope.World, thing).Made, CheckThatItSpawns));
        return spawners;

        (int Alive, int Made) Read(WorldView world, PlacedThing thing) =>
            !world.TryFind(thing.Id, out EntityId found) ? Spawners.FindKept(world, thing.Id)
            : Spawners.TryGet(world, found, out SpawnerStatus status) ? (status.Alive, status.Made)
            : throw new InvalidOperationException($"'{thing.Id}' is no spawner.");

        string? CheckThatItSpawns(PlacedThing thing) =>
            options.Entities.RulesOf(thing.Id, thing.What?.Id).Any(static rule => rule is Spawner) ? null : $"'{thing.Id}' is no spawner, so nothing can ask what it made.";
    }
}

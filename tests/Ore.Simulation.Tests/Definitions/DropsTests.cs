// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Loot;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Definitions;

[TestClass]
public sealed class DropsTests
{
    private const string Wolf = """
        { "id": "wolf", "body": { "radius": 0.4, "height": 1.8 }, "drops": [{ "item": "pelt" }, { "table": "purse" }, { "item": "tooth", "amount": 2 }] }
        """;

    // As a game writes it: the harm is that of whoever has given the poison.
    private sealed record Poison : RuleParameters;

    private sealed class PoisonRule(Life life) : Rule<Poison>, IReactTo<Attached>, IReactToTimer<PoisonRule.Clock>
    {
        private readonly Life _life = life;

        internal enum Clock
        {
            Beat,
        }

        public void React(RuleContext rule, in Attached happened) => rule.StartTimer(Clock.Beat, 1);

        public void ReactToTimer(RuleContext rule, Clock timer, int times) => rule.Request(_life.Harm, new Harm(rule.Owner, 200) { Source = rule.Source });
    }

    private sealed record Hears(string As) : RuleParameters;

    private sealed class HearsRule(List<string> told)
        : Rule<Hears>, IReactTo<LootDropped>, IReactInRole<LootDropped, AsSource>, IReactInRole<LootDropped, AsMember>
    {
        private readonly List<string> _told = told;

        protected internal override Lifetime? GetLifetime(Hears parameters) => Lifetime.UntilRemoved;

        protected internal override SleepReasons GetStaysAwakeWhile(Hears parameters) => SleepReasons.OwnerDead;

        public void React(RuleContext rule, in LootDropped happened) => Note(rule, happened, "left");

        public void ReactInRole(RuleContext rule, in LootDropped happened, AsSource role) => Note(rule, happened, "for them");

        public void ReactInRole(RuleContext rule, in LootDropped happened, AsMember role) =>
            Note(rule, happened, role.Who == happened.For ? "for a member" : "of a member");

        private void Note(RuleContext rule, in LootDropped happened, string how)
        {
            WorldView world = rule.World;
            _told.Add($"{Parameters(rule).As} {how} {happened.Items.Count(item => world.TryGetGround(item, out _))}");
        }
    }

    private readonly List<string> _told = [];
    private Life _life = null!;
    private EntityDefinitions _entities = null!;
    private RuleSchema _schema = null!;
    private World _world = null!;

    private string[] Load(string entities = Wolf, string coins = "1 + killer.luck", string hoard = """{ "item": "gem", "amount": { "least": 100 }, "piles": { "least": 3 } }""")
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["attributes/all.json"] = """[{ "id": "luck", "is": 0 }, { "id": "max_life", "is": 100 }]""",
            ["entities/all.json"] = $$"""
                [{{entities}},
                 { "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "attributes": { "luck": 3 } },
                 { "id": "pelt", "isItem": true }, { "id": "coin", "isItem": true }, { "id": "tooth", "isItem": true }, { "id": "gem", "isItem": true, "stack": 40 }]
                """,
            ["loot/all.json"] = $$"""[{ "id": "purse", "pools": [{ "entries": [{ "item": "coin", "amount": { "least": "{{coins}}" } }] }] }, { "id": "hoard", "pools": [{ "entries": [{{hoard}}] }] }]""",
        });
        setup.Rules.AddItems(new ItemOptions());
        setup.Rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 4,
                BlockedSeconds = 10,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.5f,
                NearGoalSeconds = 1,
            },
            AgentTypes = [],
        });
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.IsItem ? [] : [_life.WithFull()] });
        GameAttributes attributes = setup.AddAttributes();
        _life = setup.Rules.AddLife(attributes.AsValue<FullLife>("max_life", static question => question.Of));
        setup.Rules.AddRule("poison", 1, new PoisonRule(_life));
        setup.Rules.AddRule("hears", 1, new HearsRule(_told));
        setup.Rules.AddGroups(new GroupOptions());
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => $"{problem.JsonPath} {problem.Message}")];
        }
        _schema = schema;
        _world = new World(schema, ticksPerSecond: 10, seed: 1) { ThrowsOnRuleError = true };
        return [];
    }

    [TestMethod]
    public void WhoDiesDropsOnceByTheLuckOfTheKillerAlsoOverASaveAndASecondDeath()
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero", 5);
        EntityId wolf = Create("wolf");
        Assert.AreEqual("", Lying());

        _world.Request(_life.Kill, new Kill(wolf, hero));
        Run(2);
        Assert.AreEqual("coin coin coin coin pelt tooth tooth", Lying());

        _world = World.Load(_schema, Save());
        _world.Request(_life.Revive, new Revive(wolf, 1));
        Run(2);
        _world.Request(_life.Kill, new Kill(wolf, hero));
        Run(2);
        Assert.AreEqual("coin coin coin coin pelt tooth tooth", Lying());
    }

    [TestMethod]
    public void WhatLiesThereIsToldOnceToThoseWhoLeftItAndThoseWhomItIsFor()
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero", 5);
        EntityId wolf = Create("wolf");
        EntityId hen = Create("hero", 8);
        EntityId party = _world.Create(new NewEntity { IsGroup = true, Rules = [new Hears("party")] });
        _world.Attach(hero, new Member(party));
        _world.Attach(hero, new Hears("hero"));
        _world.Attach(wolf, new Hears("wolf"));
        _world.Step();
        List<LootDropped> heard = [];
        _world.Events.Listen<LootDropped>(happened => heard.Add(happened.Event));

        _world.Request(_life.Kill, new Kill(wolf, hero));
        _world.Request(_life.Kill, new Kill(hen, hero));
        Run(2);
        _world.Events.Deliver();

        Assert.AreSequenceEqual(["wolf left 7", "hero for them 7", "party for a member 7"], _told);
        LootDropped loot = Assert.ContainsSingle(heard);
        Assert.AreEqual((wolf, hero, 7), (loot.From, loot.For, loot.Items.Count));
    }

    [TestMethod]
    public void WhoIsKilledInTheAirDropsOnTheGround()
    {
        Assert.IsEmpty(Load());
        EntityId wolf = Create("wolf");
        _world.Attach(wolf, new Lift { Height = 5 });
        Run(5);
        Assert.IsGreaterThan(4, _world.View.GetPlace(wolf).Position.Y);

        _world.Request(_life.Kill, new Kill(wolf));
        Run(2);

        Assert.AreEqual("coin pelt tooth tooth", Lying());
        List<EntityId> found = [];
        _world.View.FindItemsNear(Vector3.Zero, 5, found);
        Assert.IsTrue(found.TrueForAll(item => _world.View.TryGetGround(item, out NavigationPlace place) && place.Position.Y == 0));
    }

    [TestMethod]
    public void PoisonKillsForWhoeverGaveItAndHasWalkedAway()
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero", 5);
        EntityId wolf = Create("wolf");
        _world.Attach(new Attach(wolf, new Poison()) { Source = hero });
        Run(2);
        _world.Leave(hero);

        Run(15);

        Assert.AreEqual("coin coin coin coin pelt tooth tooth", Lying());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WithoutAKillerOnlyWhatIsSaidOfThemIsMissing(bool isGone)
    {
        Assert.IsEmpty(Load());
        EntityId hero = Create("hero", 5);
        EntityId wolf = Create("wolf");
        if (isGone)
        {
            _world.Attach(new Attach(wolf, new Poison()) { Source = hero });
            Run(2);
            _world.Remove(hero);
            Run(15);
        }
        else
        {
            _world.Request(_life.Kill, new Kill(wolf));
            Run(2);
        }

        Assert.AreEqual("coin pelt tooth tooth", Lying());
    }

    [TestMethod]
    [DataRow("\"holds\": [{ \"table\": \"purse\" }]", "1 + killer.luck", "whom only 'drops' has")]
    [DataRow("\"drops\": [{ \"item\": \"hero\" }]", "1", "is no item")]
    [DataRow("\"drops\": [{ \"table\": \"purse\", \"amount\": 2 }]", "1", "Only an item has an amount")]
    public void WrongDropIsAProblem(string members, string coins, string message) =>
        Assert.Contains(message, Assert.ContainsSingle(Load($$"""{ "id": "wolf", "body": { "radius": 0.4, "height": 1.8 }, {{members}} }""", coins)));

    [TestMethod]
    public void APoolThatIsDrawnTooManyTimesIsAProblem() =>
        Assert.Contains("times.least The amount '2000000'", Assert.ContainsSingle(Load(hoard: """{ "item": "gem" }], "times": { "least": 2000000 }, "when": "luck >= 0" }, { "entries": [{ "item": "gem" }""")));

    [TestMethod]
    public void OnlyDropsHaveAConditionAboutTheKiller()
    {
        const string Hoard = """{ "item": "gem", "when": "killer.luck > 0" }""";
        Assert.IsEmpty(Load("""{ "id": "wolf", "body": { "radius": 0.4, "height": 1.8 }, "drops": [{ "table": "hoard" }] }""", hoard: Hoard));
        Assert.Contains("whom only 'drops' has", Assert.ContainsSingle(Load("""{ "id": "chest", "holds": [{ "table": "hoard" }] }""", hoard: Hoard)));
    }

    // Also in a chest, which lays down each pile by itself when it spills.
    [TestMethod]
    [DataRow(100, 3, "34 33 33")]
    [DataRow(100, 1, "34 33 33")]
    [DataRow(2, 5, "1 1")]
    [DataRow(10, 0, "10")]
    public void AnAmountIsSharedOutAmongAsManyPilesAsTheEntryAsksFor(int amount, int piles, string expected)
    {
        Assert.IsEmpty(Load(
            """{ "id": "wolf", "body": { "radius": 0.4, "height": 1.8 }, "drops": [{ "table": "hoard" }] }, { "id": "chest", "holds": [{ "table": "hoard" }] }""",
            hoard: $$"""{ "item": "gem", "amount": { "least": {{amount}} }, "piles": { "least": {{piles}} } }"""));
        EntityId wolf = Create("wolf");
        List<EntityId> held = [];
        _world.View.FindHeld(Create("chest"), held);
        Assert.AreEqual(expected, Counts(held));

        _world.Request(_life.Kill, new Kill(wolf));
        Run(2);
        List<EntityId> lying = [];
        _world.View.FindItemsNear(Vector3.Zero, 5, lying);
        Assert.AreEqual(expected, Counts(lying));

        string Counts(List<EntityId> items) => string.Join(' ', items.Select(item => _world.View.GetCount(item)).OrderDescending());
    }

    [TestMethod]
    [DataRow("""{ "item": "coin", "amount": { "least": 9 }, "piles": { "least": 3 } }""", "'coin' does not stack")]
    [DataRow("""{ "item": "gem", "piles": { "least": 3 } }""", "Piles need an amount")]
    public void WrongPilesAreAProblem(string hoard, string message) => Assert.Contains(message, Assert.ContainsSingle(Load(hoard: hoard)));

    private EntityId Create(string what, float x = 0)
    {
        EntityId made = _world.Create(_entities.Make(new DefinitionId(what), new NavigationPlace(new Vector3(x, 0, 0))));
        Run(1);
        return made;
    }

    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
        }
    }

    // What lies on the ground, each at a place of its own.
    private string Lying()
    {
        List<EntityId> found = [];
        _world.View.FindItemsNear(Vector3.Zero, 5, found);
        Assert.HasCount(found.Count, found.Select(item => _world.View.TryGetGround(item, out NavigationPlace place) ? place.Position : default).ToHashSet());
        Assert.HasCount(found.Count, found.Select(_world.View.GetFacing).ToHashSet());
        return string.Join(' ', found.Select(item => _entities.TryGet(_world.View, item, out EntityDefinition? what) ? what.Id.Value : "?").Order(StringComparer.Ordinal));
    }

    private byte[] Save()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return json.ToArray();
    }
}

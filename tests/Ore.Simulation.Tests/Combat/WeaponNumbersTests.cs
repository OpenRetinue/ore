// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using GameAbilities = Ore.Simulation.Abilities.Abilities;

namespace Ore.Simulation.Tests.Combat;

[TestClass]
public sealed class WeaponNumbersTests
{
    private const string Sword = """{ "harm": [{ "kind": "steel", "least": "8 + 0.5 * strength" }, { "kind": "fire", "least": 1, "most": 1 }] }""";

    private const string Axe = """
        { "harm": [{ "least": 0 }], "numbers": { "pause": 1 },
          "swings": [{ "id": "side" }, { "id": "overhead", "weight": 3, "numbers": { "pause": "0.05 * strength" } }] }
        """;

    private static readonly NavigationMesh Ground = NavigationMesh.Build(
        new NavigationGeometry { Vertices = [new(-20, 0, -10), new(-20, 0, 10), new(20, 0, 10), new(20, 0, -10)], Triangles = [0, 1, 2, 0, 2, 3], TriangleLayers = [1, 1] }, new NavigationMeshSettings());

    private sealed record Sharp : RuleParameters;

    private sealed class SharpRule : Rule<Sharp>, IContribute<HarmBound<AtRelease>>
    {
        public void Contribute(RuleAnswer rule, in HarmBound<AtRelease> question, Role role, Contributions to) => to.Add(1);
    }

    private readonly List<string> _struck = [];
    private GameAbilities _abilities = null!;
    private EntityDefinitions _entities = null!;
    private Life _life = null!;
    private World _world = null!;

    private string[] Load(string sword = Sword, string bite = """{ "harm": [{ "least": 3 }], "criticalChance": 1, "criticalFactor": 3 }""", string weapons = "first", string axe = Axe, string more = "", string push = "0")
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["abilities/all.json"] = $$"""
                [{ "id": "jab", "targets": "enemy", "range": { "most": 2 }, "needs": [{ "if": "user.weapon(range) < 1", "reason": "too_long" }], "do": [{ "strike": { "weapons": "alternate" } }] },
                 { "id": "blow", "targets": "enemy", "range": { "most": 2 }, "do": [{ "strike": { "weapons": "all" } }] },
                 { "id": "thrust", "targets": "enemy", "range": { "most": "0.2 + user.weapon(range)" }, "takesPlace": true, "do": [{ "strike": { "weapons": "{{weapons}}" } }] },
                 { "id": "fling", "targets": "enemy", "range": { "most": 9 }, "do": [{ "strike": { "harm": [{ "least": "10 * distance" }] }, "when": "distance > 2" }] },
                 { "id": "throw", "targets": "enemy", "range": { "most": 9 }, "do": [{ "shoot": { "what": "stone" } }], "onHit": [{ "strike": { "push": "{{push}}" } }] },
                 { "id": "swing", "targets": "enemy", "range": { "most": 2 }, "windUp": "user.weapon(pause) / (1 + user.haste)", "recovery": "0.5 * target.haste", "do": [{ "strike": {} }] }]
                """,
            ["attributes/all.json"] = """[{ "id": "max_life", "is": 100 }, { "id": "strength", "is": 4 }, { "id": "haste", "is": 0 }]""",
            ["equipment/all.json"] = """[{ "id": "human", "slots": { "main": "hand", "off": "hand", "ring": "finger" } }]""",
            ["items/hands.json"] = """{ "hands": "hand", "grips": ["blade"], "strikes": ["blade"], "fallback": "none" }""",
            ["entities/all.json"] = $$"""
                [{ "id": "hero", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "sword", "worn": true }, { "item": "knife", "worn": true }],
                   "weapon": { "harm": [{ "least": "strength" }] } },
                 { "id": "beast", "weapon": {{bite}} },
                 { "id": "wolf", "inherits": "beast", "body": { "radius": 0.4, "height": 1.8 }, "attributes": { "strength": 20 } },
                 { "id": "sword", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 }, "weapon": {{sword}},
                   "rules": { "strong": { "rule": "attributes:change", "of": "strength", "add": 2 } } },
                 { "id": "knife", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 }, "weapon": { "harm": [{ "least": 2 }], "numbers": { "range": 0.5, "pause": 0.4 } } },
                 { "id": "smith", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "attributes": { "haste": 2 }, "holds": [{ "item": "hammer", "worn": true }] },
                 { "id": "thief", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "knife", "worn": true }, { "item": "quick_ring", "worn": true }] },
                 { "id": "hammer", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 }, "weapon": { "harm": [{ "least": 9 }], "numbers": { "pause": 1.5 } } },
                 { "id": "quick_ring", "isItem": true, "takes": { "finger": 1 }, "rules": { "quick": { "rule": "attributes:change", "of": "haste", "add": 1 } } },
                 { "id": "axeman", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "axe", "worn": true }] },
                 { "id": "axe", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 }, "weapon": {{axe}} },
                 { "id": "spearman", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "spear", "worn": true }, { "item": "knife", "worn": true }] },
                 { "id": "spear", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 }, "weapon": { "harm": [{ "least": 5 }], "numbers": { "range": "2 + 0.1 * strength" } } },
                 { "id": "stone", "projectile": { "speed": 10, "seconds": 2, "radius": 0.1 } }{{more}}]
                """,
        });
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddRule("sharp", 1, new SharpRule());
        rules.AddItems(new ItemOptions());
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddMovement(new MovementOptions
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
            AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
        _life = rules.AddLife(setup.AddAttributes().AsValue<FullLife>("max_life", static question => question.Of));
        setup.AddHarmBonuses(_life);
        setup.AddEquipment(_entities);
        setup.AddHands(_entities);
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = _life,
            Orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } }),
            Entities = _entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["enemy"] = static (_, one, other) => one != other },
        });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => $"{problem.JsonPath} {problem.Message}")];
        }
        _world = new World(schema, ticksPerSecond: 10, seed: 1, navigator: new DotRecastNavigator(Ground)) { ThrowsOnRuleError = true };
        _world.Events.Listen<Struck>(told => _struck.Add($"{string.Join('+', Parts(told.Event.Outcome))}{(told.Event.Outcome.Result.IsCritical ? " critical" : "")}"));
        return [];
    }

    [TestMethod]
    public void ABlowHasTheNumbersOfWhatIsHeldOrOfWhoeverHoldsNothingByTheirAttributes()
    {
        Assert.AreEqual("", string.Join('\n', Load()));
        (EntityId hero, EntityId wolf) = (Create("hero", 0), Create("wolf", 1.5f));

        Strike(hero, wolf);
        // The strength that the sword itself lends counts too: 8 + 0.5 * (4 + 2).
        Assert.AreSequenceEqual(["11+1", "2"], _struck);

        _struck.Clear();
        Strike(wolf, hero);
        Assert.AreSequenceEqual(["9 critical"], _struck);
    }

    [TestMethod]
    public void ACharacterPageShowsWhatIsHeldAndWhatWouldBeWithEmptyHands()
    {
        Assert.AreEqual("", string.Join('\n', Load()));
        EntityId hero = Create("hero", 0);
        _world.Attach(hero, new Sharp());
        _world.Step();
        List<EntityId> held = [];
        _world.View.FindHeld(hero, held);

        Assert.AreEqual("12+2 3", Show(_world.View));
        Assert.AreEqual("3", Without(held[0]));
        // Their own, without the strength that the sword lends.
        Assert.AreEqual("5", Without(held[0], held[1]));

        string Without(params EntityId[] items) => _world.View.AsIf(new AsIf { Moves = [.. items.Select(item => new ItemMove(item, hero, hero))] }, Show);

        string Show(WorldView world)
        {
            List<WeaponBlow> found = [];
            _abilities.FindWeapons(world, hero, found);
            return string.Join(' ', found.Select(static blow => string.Join('+', LeastOf(blow.Numbers))));
        }

        static List<double> LeastOf(BlowNumbers numbers)
        {
            List<double> least = [];
            foreach (HarmRange part in numbers.Parts)
            {
                least.Add(part.Least);
            }
            return least;
        }
    }

    // The shot is in the air as the sword goes, or whoever threw it.
    [TestMethod]
    [DataRow("1", false)]
    [DataRow("1", true)]
    [DataRow("target.strength", false)]
    [DataRow("target.strength", true)]
    public void AShotHasTheWeaponWithWhichItLeftAlsoIfItsPushReadsTheTarget(string push, bool isUserGone)
    {
        Assert.AreEqual("", string.Join('\n', Load(push: push)));
        (EntityId hero, EntityId wolf) = (Create("hero", 0), Create("wolf", 8));
        List<EntityId> held = [];
        _world.View.FindHeld(hero, held);

        Strike(hero, wolf, "throw", steps: 3);
        Assert.IsEmpty(_struck);
        _world.Remove(isUserGone ? hero : held[0]);
        for (int step = 0; step < 10; step++)
        {
            _world.Step();
            _world.Events.Deliver();
        }

        Assert.AreSequenceEqual(["11+1"], _struck);
    }

    // Between the bodies, whose radii are 0.4 m each. The spear reaches 2.4 m with a strength of 4, the knife 0.5 m.
    [TestMethod]
    [DataRow("first", 2.6, 2.6)]
    [DataRow("all", 0.7, 0.7)]
    [DataRow("alternate", 2.6, 0.7)]
    public void SomebodyStandsAsFarAwayAsTheWeaponReachesThatStrikes(string weapons, double first, double second)
    {
        Assert.AreEqual("", string.Join('\n', Load(weapons: weapons)));
        (EntityId spearman, EntityId wolf) = (Create("spearman", -8), Create("wolf", 0));

        foreach (double expected in new[] { first, second })
        {
            Strike(spearman, wolf, "thrust", steps: 60);
            double apart = Vector3.Distance(_world.View.GetPlace(spearman).Position, _world.View.GetPlace(wolf).Position) - 0.8;
            Assert.IsTrue(apart <= expected + 0.05 && apart > expected - 0.5, $"{apart} for {expected}");
            Assert.IsNotEmpty(_struck);
            _struck.Clear();
        }
    }

    [TestMethod]
    public void AUseTakesAsLongAsItsWeaponAndItsUserAskWhenItBegins()
    {
        Assert.AreEqual("", string.Join('\n', Load()));
        (EntityId smith, EntityId thief) = (Create("smith", 0), Create("thief", 1.5f));
        List<AbilityStarted> started = [];
        _world.Events.Listen<AbilityStarted>(told => started.Add(told.Event));

        // The hammer in quick hands, and the knife with the ring: 1.5 / 3 and 0.4 / 2. Whoever is struck by the quick smith is held up for longer.
        Strike(smith, thief, "swing", steps: 12);
        Assert.AreEqual((0.5f, 0f, 0.5f), (started[0].WindUp, started[0].Lasts, started[0].Recovery));
        Assert.IsNull(_abilities.Use(_world, thief, _abilities.Find(new("swing"))!, new AbilityTarget(smith)));
        _world.Step();
        _world.Events.Deliver();
        Assert.AreEqual((0.2f, 0f, 1f), (started[1].WindUp, started[1].Lasts, started[1].Recovery));

        // Without the ring the wind-up would be over only after two steps more.
        List<EntityId> held = [];
        _world.View.FindHeld(thief, held);
        _world.MoveItems(new MoveItems([new ItemMove(held[1], thief, thief)]));
        _struck.Clear();
        for (int step = 0; step < 2; step++)
        {
            _world.Step();
            _world.Events.Deliver();
        }
        Assert.AreSequenceEqual(["2"], _struck);
        Assert.AreEqual(0.4f, _abilities.GetTimes(_world.View, thief, _abilities.Find(new("swing"))!, smith).WindUp);
    }

    [TestMethod]
    public void EachUseDrawsASwingOfItsWeaponWithTheTimesOfThat()
    {
        Assert.AreEqual("", string.Join('\n', Load()));
        (EntityId axeman, EntityId wolf) = (Create("axeman", 0), Create("wolf", 1.5f));
        List<AbilityStarted> started = [];
        _world.Events.Listen<AbilityStarted>(told => started.Add(told.Event));

        for (int use = 0; use < 40; use++)
        {
            Strike(axeman, wolf, "swing", steps: 13);
        }

        Assert.HasCount(40, started);
        Assert.IsTrue(started.TrueForAll(static one => one.WindUp == (one.Swing == new DefinitionId("overhead") ? 0.2f : 1f)));
        Assert.IsTrue(started.Count(static one => one.Swing == new DefinitionId("side")) is > 4 and < 17);
        Assert.AreEqual(1f, _abilities.GetTimes(_world.View, axeman, _abilities.Find(new("swing"))!, wolf).WindUp);
        started.Clear();
        Strike(axeman, wolf, "fling");
        Assert.IsNull(Assert.ContainsSingle(started).Swing);
    }

    [TestMethod]
    [DataRow("""{ "id": "side", "numbers": { "speed": 1 } }""", "[1].numbers.speed A swing changes only times")]
    [DataRow("""{ "id": "side", "weight": 0 }""", "[1] A swing has an id of its own and a weight above 0.")]
    [DataRow("""{ "id": "low", "numbers": { "pause": "target.haste" } }""", "[1].numbers.pause The numbers of a weapon read only")]
    public void AWrongSwingIsAProblem(string swing, string problem) =>
        Assert.Contains(problem, string.Join('\n', Load(axe: $$"""{ "harm": [], "numbers": { "pause": 1, "range": 1 }, "swings": [{ "id": "side" }, {{swing}}] }""")));

    [TestMethod]
    [DataRow(4, "40")]
    [DataRow(1.5f, "")]
    public void AnAbilityReadsHowFarApartItsUserAndItsTargetAre(float x, string struck)
    {
        Assert.AreEqual("", string.Join('\n', Load()));
        (EntityId hero, EntityId wolf) = (Create("hero", 0), Create("wolf", x));

        Strike(hero, wolf, "fling");

        Assert.AreEqual(struck, string.Join(' ', _struck));
    }

    [TestMethod]
    public void ANeedReadsTheWeaponThatIsNext()
    {
        Assert.AreEqual("", string.Join('\n', Load(weapons: "alternate")));
        (EntityId spearman, EntityId wolf) = (Create("spearman", -1.2f), Create("wolf", 0));
        AbilityDefinition jab = _abilities.Find(new("jab"))!;
        Assert.IsNotNull(_abilities.Check(_world.View, spearman, jab, new AbilityTarget(wolf)), "The spear is too long.");
        Strike(spearman, wolf, "thrust", 20);
        Assert.IsNull(_abilities.Check(_world.View, spearman, jab, new AbilityTarget(wolf)));
    }

    [TestMethod]
    public void HarmOfAWeaponBelowNothingIsNothing()
    {
        Assert.AreEqual("", string.Join('\n', Load(bite: """{ "harm": [{ "least": "strength - 50", "most": "strength - 40" }] }""")));
        Strike(Create("wolf", 0), Create("hero", 1));
        Assert.AreEqual("0", string.Join(' ', _struck));
    }

    [TestMethod]
    [DataRow("""{ "harm": [{ "least": -1 }] }""", "not below 0")]
    [DataRow("""{ "harm": [{ "least": 1, "chance": 2 }] }""", "from 0 to 1")]
    [DataRow("""{ "harm": [{ "least": 1 }], "hitChance": 2 }""", "from 0 to 1")]
    public void AWeaponThatCannotStrikeIsAProblem(string sword, string message) => Assert.Contains(message, string.Join('\n', Load(sword)));

    [TestMethod]
    public void WhatNeitherStrikesNorIsHeldHasNoWeaponUnlessOthersInheritIt() =>
        Assert.EndsWith(".weapon Only an item or somebody with a body strikes.", Assert.ContainsSingle(Load(more: """, { "id": "ghost", "weapon": { "harm": [] } }""")));

    [TestMethod]
    public void NumbersThatReadSomebodyElseAreAProblem() =>
        Assert.Contains("$[3].weapon.harm[0].least The numbers of a weapon read only", Assert.ContainsSingle(Load(sword: """{ "harm": [{ "least": "target.strength" }] }""")));

    private static List<string> Parts(HarmOutcome outcome)
    {
        List<string> parts = [];
        foreach (HarmPart part in outcome.Parts)
        {
            parts.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{part.Left}"));
        }
        return parts;
    }

    private EntityId Create(string what, float x)
    {
        EntityId made = _world.Create(_entities.Make(new DefinitionId(what), new NavigationPlace(new(x, 0, 0))));
        _world.Step();
        _world.Step();
        return made;
    }

    private void Strike(EntityId user, EntityId target, string ability = "blow", int steps = 5)
    {
        Assert.IsNull(_abilities.Use(_world, user, _abilities.Find(new(ability))!, new AbilityTarget(target)));
        for (int step = 0; step < steps; step++)
        {
            _world.Step();
            _world.Events.Deliver();
        }
    }
}

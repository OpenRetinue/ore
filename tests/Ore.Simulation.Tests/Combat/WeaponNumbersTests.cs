// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text;
using System.Text.Json;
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
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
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
    private Equipment _equipment = null!;
    private Life _life = null!;
    private World _world = null!;
    private RuleSchema _schema = null!;

    private string[] Load(string sword = Sword, string bite = """{ "harm": [{ "least": 3 }], "criticalChance": 1, "criticalFactor": 3 }""", string weapons = "first", string axe = Axe, string more = "", string push = "0", string abilities = "")
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["abilities/all.json"] = $$"""
                [{ "id": "jab", "targets": "enemy", "range": { "most": 2 }, "needs": [{ "if": "user.weapon(range) < 1", "reason": "too_long" }], "do": [{ "strike": { "weapons": "alternate" } }] },
                 { "id": "blow", "targets": "enemy", "range": { "most": 2 }, "do": [{ "strike": { "weapons": "all" } }] },
                 { "id": "thrust", "targets": "enemy", "range": { "most": "0.2 + user.weapon(range)" }, "takesPlace": true, "do": [{ "strike": { "weapons": "{{weapons}}" } }] },
                 { "id": "fling", "targets": "enemy", "range": { "most": 9 }, "do": [{ "strike": { "harm": [{ "least": "10 * distance" }] }, "when": "distance > 2" }] },
                 { "id": "throw", "targets": "enemy", "range": { "most": 9 }, "do": [{ "shoot": { "what": "stone" } }], "onHit": [{ "strike": { "push": "{{push}}" } }] },
                 { "id": "swing", "targets": "enemy", "range": { "most": 2 }, "windUp": "user.weapon(pause) / (1 + user.haste)", "recovery": "0.5 * target.haste", "do": [{ "strike": {} }] }{{abilities}}]
                """,
            ["attributes/all.json"] = """[{ "id": "max_life", "is": 100 }, { "id": "strength", "is": 4 }, { "id": "haste", "is": 0 }, { "id": "heat", "is": 0 }]""",
            ["harm/kinds.json"] = """[{ "id": "steel" }, { "id": "fire", "dealt": "heat" }]""",
            ["equipment/all.json"] = """[{ "id": "human", "slots": { "main": "hand", "off": "hand", "ring": "finger" } }, { "id": "socketed", "slots": { "socket": "gem" } }]""",
            ["rarities/all.json"] = """[{ "id": "plain", "rank": 1 }]""",
            ["modifiers/all.json"] = """
                [{ "id": "fiery", "slot": "prefix", "rolls": { "amount": 3 }, "gives": { "burns": { "rule": "ore:weapon-harm", "kind": "fire", "least": "roll(amount)", "most": "roll(amount) + strength" } } },
                 { "id": "bleeding", "slot": "suffix", "rolls": { "amount": 3 }, "gives": { "bleeds": { "rule": "ore:weapon-number", "of": "bleed", "add": "roll(amount)" } } }]
                """,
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
        _life = rules.AddLife(setup.AddAttributes().AsValue<FullLife>("max_life", static question => question.Of), kinds: setup.AddHarmKinds());
        setup.AddLifeEffects(_life);
        setup.AddClocks();
        setup.AddHarmBonuses(_life);
        _equipment = setup.AddEquipment(_entities);
        setup.AddHands(_entities);
        setup.AddModifiers();
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = _life,
            Orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } }),
            Entities = _entities,
            Actions = new StackId("actions") { IsLine = true },
            Amounts = new Dictionary<string, Amount> { ["life"] = _life },
            GetSpeed = static (_, _) => 3,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["enemy"] = static (_, one, other) => one != other },
        });
        if (!setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems))
        {
            return [.. problems.Select(static problem => $"{problem.JsonPath} {problem.Message}")];
        }
        _schema = schema;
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

    private const string Blows = """
        , { "id": "hack", "targets": "enemy", "range": { "most": 2 }, "do": [{ "strike": {} }] },
          { "id": "bolt", "targets": "enemy", "range": { "most": 9 }, "do": [{ "shoot": { "what": "stone" } }],
            "onHit": [{ "strike": { "harm": [{ "kind": "fire", "least": "user.strength", "most": "3 * user.strength" }, { "kind": "steel", "least": 2, "most": 6, "chance": 0.5 }],
                                    "hitChance": 0.8, "criticalChance": 0.3 } }] }
        """;

    private const string Fencer = """
        , { "id": "fencer", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "attributes": { "heat": 0.5 }, "holds": [{ "item": "sword", "worn": true }, { "item": "mace" }] },
          { "id": "mace", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 },
            "weapon": { "harm": [{ "kind": "steel", "least": 20, "most": "24 + strength" }, { "kind": "fire", "least": 2, "most": 4, "chance": 0.5 }], "hitChance": 0.9 },
            "rules": { "weak": { "rule": "attributes:change", "of": "strength", "add": -1 } } },
          { "id": "post", "body": { "radius": 0.4, "height": 1.8 }, "attributes": { "max_life": 1000000 } }
        """;

    // A sword with a bonus of a rule and of the kind of harm, a spell with harm of its own by a shot, and a mace that is only carried as long as it is asked for.
    [TestMethod]
    [DataRow("hack", false)]
    [DataRow("bolt", false)]
    [DataRow("hack", true)]
    public void TheBoundsAndTheMeanOfAnAbilityAreThoseOfItsBlows(string ability, bool changes)
    {
        const string Sharpened = """
            { "harm": [{ "kind": "steel", "least": "8 + 0.5 * strength", "most": "12 + 0.5 * strength" }, { "kind": "fire", "least": 1, "most": 3 }],
              "hitChance": 0.9, "criticalChance": 0.25, "criticalFactor": 3 }
            """;
        Assert.AreEqual("", string.Join('\n', Load(Sharpened, more: Fencer, abilities: Blows)));
        (EntityId fencer, EntityId post) = (Create("fencer", 0), Create("post", 1.5f));
        _world.Attach(fencer, new Sharp());
        _world.Step();
        List<ItemMove> moves = [];
        if (changes)
        {
            List<EntityId> held = [];
            _world.View.FindHeld(fencer, held);
            Assert.IsNull(_equipment.Plan(_world.View, fencer, held[1], moves, "main"));
        }
        BlowNumbers numbers = Assert.ContainsSingle(_world.View.AsIf(new AsIf { Moves = moves }, world => FindBlows(world, fencer, ability))).Numbers!.Value;
        if (changes)
        {
            _world.MoveItems(new MoveItems(moves));
            _world.Step();
        }

        const int Uses = 1000;
        Dictionary<DefinitionId, (double Least, double Most, double Sum)> dealt = [];
        _world.Events.Listen<Attacked>(told =>
        {
            foreach (HarmPart part in told.Event.Outcome.Parts)
            {
                Note(part.Kind, part.BeforeResistance / (told.Event.Outcome.Result.CriticalFactor ?? 1), told.Event.Outcome.Hits ? part.Left : 0);
            }
        });
        for (int use = 0; use < Uses; use++)
        {
            Strike(fencer, post, ability, steps: 3);
        }

        double all = 0;
        foreach (DrawnHarm mean in numbers.GetMeanByKind())
        {
            HarmRange part = Assert.ContainsSingle(numbers.Parts.AsSpan().ToArray().Where(one => one.Kind == mean.Kind));
            (double least, double most, double sum) = dealt[mean.Kind];
            double slack = (part.Most - part.Least) * 0.02;
            Assert.IsInRange(part.Least - 0.001, part.Least + slack, least);
            Assert.IsInRange(part.Most - slack, part.Most + 0.001, most);
            Assert.AreEqual(sum / Uses, mean.Amount, mean.Amount * 0.08, $"{mean.Kind}");
            all += mean.Amount;
        }
        Assert.HasCount(2, dealt);
        Assert.AreEqual(all, numbers.GetMean(), 0.001);

        void Note(DefinitionId kind, double drawn, double left)
        {
            (double least, double most, double sum) = dealt.GetValueOrDefault(kind, (double.PositiveInfinity, 0, 0));
            dealt[kind] = (Math.Min(least, drawn), Math.Max(most, drawn), sum + left);
        }
    }

    [TestMethod]
    [DataRow("""{ "strike": { "weapons": "all" } }""", "11 sword; 2 knife")]
    [DataRow("""{ "strike": { "weapons": "alternate" } }""", "11 sword")]
    [DataRow("""{ "strike": { "harm": [{ "least": "target.strength" }] }, "chance": 0.5 }""", "? 50%")]
    [DataRow("""{ "strike": { "harm": [{ "least": 5 }], "criticalChance": 0.5, "criticalFactor": "target.strength" } }""", "?")]
    [DataRow("""{ "strike": { "harm": [{ "least": 5 }], "push": "target.strength" }, "when": "target.strength > 2" }""", "5 ?%")]
    [DataRow("""{ "strike": { "harm": [{ "least": 5 }] }, "when": "user.strength > 100" }""", "")]
    [DataRow("""{ "area": { "sphere": 2, "counts": "enemy", "atEdge": 0.5, "do": [{ "strike": { "weapons": "all" } }] } }""", "11 sword Area edge 0.5; 2 knife Area edge 0.5")]
    [DataRow("""{ "delayed": { "every": 0.5, "times": 3, "do": [{ "strike": { "weapons": "all" } }] } }""", "11 sword x3 Delay")]
    [DataRow("""{ "delayed": { "every": 0.5, "times": "target.strength", "do": [{ "strike": { "harm": [{ "least": 5 }] } }] } }""", "5 x? Delay")]
    [DataRow("""{ "chain": { "most": 2, "within": 3, "counts": "enemy", "do": [{ "strike": { "harm": [{ "least": "8 / turn" }] } }] } }""", "8 Chain turn 1; 4 Chain turn 2")]
    [DataRow("""{ "harms": { "kind": "fire", "amount": "user.strength" }, "to": "target", "over": 3 }""", "9 in 3 s")]
    [DataRow("""{ "harms": { "amount": "target.strength" }, "to": "user", "over": 3 }""", "? in 3 s to the user")]
    public void AnAbilitySaysWhatItsBlowsAreAndWhatIsNotKnownOfThem(string effect, string expected)
    {
        Assert.AreEqual("", string.Join('\n', Load(abilities: $$""", { "id": "asked", "targets": "enemy", "range": { "most": 2 }, "do": [{{effect}}] }""",
            more: """, { "id": "duelist", "inherits": "hero", "attributes": { "heat": 0.5 } }""")));
        EntityId duelist = Create("duelist", 0);
        List<EntityId> held = [];
        _world.View.FindHeld(duelist, held);

        Assert.AreEqual(expected, string.Join("; ", FindBlows(_world.View, duelist, "asked").Select(Tell)));

        string Tell(AbilityBlow blow) => string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"{(blow.Numbers is { } numbers ? $"{numbers.Parts[0].Least}" : "?")}{(blow.Weapon == default ? "" : blow.Weapon == held[0] ? " sword" : " knife")}{(blow.Times == 1 ? "" : blow.Times is { } times ? $" x{times}" : " x?")}{(blow.Chance == 1 ? "" : blow.Chance is { } chance ? $" {100 * chance}%" : " ?%")}{(blow.By == BlowPath.None ? "" : $" {blow.By}")}{(blow.Turn == 0 ? "" : $" turn {blow.Turn}")}{(blow.AtEdge == 1 ? "" : $" edge {blow.AtEdge}")}{(blow.IsOverTime ? $" in {blow.Seconds} s" : "")}{(blow.IsToUser ? " to the user" : "")}");
    }

    // The side takes 1 s and the overhead blow, which comes three times as often, 0.2 s. Then both rest for 0.3 s, or for the one step that a recovery has at least.
    [TestMethod]
    [DataRow(""", "recovery": 0.3 """, 0.7)]
    [DataRow("", 0.5)]
    [DataRow(""", "recovery": 0.3, "cooldown": { "seconds": 0.9 }""", 1.3)]
    [DataRow(""", "recovery": 0.3, "cooldown": { "seconds": 0.9 }, "paysAt": "start" """, 1.0)]
    public void TheSecondsBetweenTwoUsesAreTheMeanOfAllSwings(string more, double expected)
    {
        Assert.AreEqual("", string.Join('\n', Load(abilities:
            $$""", { "id": "chop", "targets": "enemy", "range": { "most": 2 }, "windUp": "user.weapon(pause)", "repeats": true, "do": [{ "strike": {} }]{{more}} }""")));
        (EntityId axeman, EntityId wolf) = (Create("axeman", 0), Create("wolf", 1.5f));
        List<long> starts = [];
        _world.Events.Listen<AbilityStarted>(told => starts.Add(told.Tick));

        Strike(axeman, wolf, "chop", steps: 4000);

        Assert.AreEqual(expected, _abilities.GetSecondsBetweenUses(_world.View, axeman, _abilities.Find(new("chop"))!)!.Value, 0.001);
        Assert.AreEqual(expected, (starts[^1] - starts[0]) / 10.0 / (starts.Count - 1), 0.06);
        Assert.IsNull(_abilities.GetSecondsBetweenUses(_world.View, axeman, _abilities.Find(new("swing"))!), "Its recovery reads the target.");
    }

    private const string Twins = """
        , { "id": "twin", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "attributes": { "haste": 1 }, "holds": [{ "item": "axe", "worn": true }, { "item": "fang", "worn": true }, { "item": "charm", "amount": 2 }] },
          { "id": "charm", "isItem": true, "stack": 5, "use": { "ability": "cut" } },
          { "id": "aura", "body": { "radius": 0.2, "height": 1 } },
          { "id": "fang", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 }, "weapon": { "harm": [{ "least": 4 }], "numbers": { "range": 0.8 } }, "rules": { "bites": { "rule": "abilities:known", "abilities": ["venom"] } } },
          { "id": "post", "body": { "radius": 0.4, "height": 1.8 }, "attributes": { "max_life": 1000000 } }
        """;

    private const string LeftRight = """{}, { "after": "0.8 / (1 + haste)", "weapon": "second" }, { "after": 0.6, "share": 0.5 }""";

    // The world is saved and loaded after each step. Each line begins with the steps since the effect, and a reaction that does 7 answers each blow in hand.
    [TestMethod]
    [DataRow(LeftRight, """{ "strike": {} }""", "", "used; 0 axe 10; 0 - 7; 4 blow 2; 4 fang 4; 4 - 7; 6 blow 3; 6 axe 5; 6 - 7; 9 Finished")]
    [DataRow(LeftRight, """{ "strike": { "weapons": "alternate" } }""", "", "used; 0 axe 10; 0 - 7; 4 blow 2; 4 fang 4; 4 - 7; 6 blow 3; 6 axe 5; 6 - 7; 9 Finished")]
    [DataRow("""{ "weapon": "second" }, { "after": 0.1 }""", """{ "strike": { "weapons": "alternate" } }""", "", "used; 0 fang 4; 0 - 7; 1 blow 2; 1 axe 10; 1 - 7; 4 Finished", DisplayName = "In turns the hand after the last one is next, also if a blow named that")]
    [DataRow("""{ "weapon": "second" }, { "after": 0.1, "weapon": "first" }""", """{ "strike": { "weapons": "all" } }""", "", "used; 0 fang 4; 0 - 7; 1 blow 2; 1 axe 10; 1 - 7; 4 Finished")]
    [DataRow(LeftRight, """{ "area": { "around": "user", "sphere": 3, "counts": "enemy", "do": [{ "strike": {} }, { "strike": { "harm": [{ "least": 1 }] } }] } }""", "",
        "used; 0 axe 10; 0 - 7; 0 - 1; 0 - 7; 4 blow 2; 4 fang 4; 4 - 7; 6 blow 3; 6 axe 5; 6 - 7; 9 Finished", DisplayName = "What has harm of its own happens once")]
    [DataRow(LeftRight, """{ "strike": { "harm": [{ "least": 1 }] } }""", "", "used; 0 - 1; 0 - 7; 3 Finished", DisplayName = "An ability with harm of its own has no blows of a swing")]
    [DataRow(LeftRight, """{ "strike": {} }""", "is away for the second", "used; 0 axe 10; 0 - 7; 4 blow 2 misses; 6 blow 3; 6 axe 5; 6 - 7; 9 Finished")]
    [DataRow(LeftRight, """{ "strike": {} }""", "is too far for the second", "used; 0 axe 10; 0 - 7; 4 blow 2 misses; 6 blow 3; 6 axe 5; 6 - 7; 9 Finished")]
    [DataRow("{}, { \"after\": 0.4 }, { \"after\": 0.6 }", """{ "strike": { "weapons": "alternate" } }""", "is too far for the second", "used; 0 axe 10; 0 - 7; 4 blow 2 misses; 6 blow 3; 6 axe 10; 6 - 7; 9 Finished", DisplayName = "A miss is the turn of its hand")]
    [DataRow("""{ "weapon": "second" }, { "after": 0.1, "weapon": "first" }""", """{ "strike": {} }""", "steps back in the wind-up", " Failed; used; 0 fang 4; 0 - 7; 1 blow 2; 1 axe 10; 1 - 7; 4 Finished", DisplayName = "The first blow reaches as far as the weapon that it names")]
    [DataRow("""{}, { "after": 0.3 }, { "after": 0.31 }, { "after": 0.8 }""", """{ "strike": {} }""", "",
        "used; 0 axe 10; 0 - 7; 3 blow 2; 3 axe 10; 3 - 7; 4 blow 3; 4 axe 10; 4 - 7; 8 blow 4; 8 axe 10; 8 - 7; 11 Finished", DisplayName = "Of two blows in one step the second comes in the next")]
    [DataRow(LeftRight, """{ "strike": { "push": "0 * item.left" } }, { "strike": {} }""", "of a charm", "used; 0 axe 10; 0 - 7; 0 axe 10; 0 - 7; 4 blow 2; 4 fang 4; 4 - 7; 6 blow 3; 6 axe 5; 6 - 7; 9 Finished", DisplayName = "What reads the item happens once")]
    [DataRow(LeftRight, """{ "strike": {} }""", "is gone", "used; 0 axe 10; 0 - 7; 9 Finished")]
    [DataRow(LeftRight, """{ "strike": {} }""", "walk", "used; 0 axe 10; 0 - 7; 2 Cancelled")]
    [DataRow(LeftRight, """{ "strike": {} }""", "drops the second", "used; 0 axe 10; 0 - 7; 6 blow 3; 6 axe 5; 9 Finished")]
    [DataRow(LeftRight, """{ "strike": {} }""", "has no second", "used; 0 axe 10; 6 blow 3; 6 axe 5; 9 Finished", DisplayName = "A blow between others that is left out changes neither the moment nor the number of the next")]
    [DataRow("""{ "weapon": "second" }, { "after": 0.3 }, { "after": 0.6, "weapon": "second" }""", """{ "strike": {} }""", "has no second", "used; 3 blow 2; 3 axe 10; 6 Finished", DisplayName = "A last blow that is left out takes no time")]
    [DataRow(LeftRight, """{ "strike": {} }""", "drops the first", "used; 0 axe 10; 0 - 7; 9 Finished")]
    [DataRow("""{}, { "after": 0.4 }""", """{ "area": { "sphere": 2, "counts": "enemy", "do": [{ "strike": {} }] } }""", "is gone beside another",
        "used; 0 axe 10; 0 - 7; 0 axe 10 at the other; 0 - 7 at the other; 4 blow 2; 4 axe 10 at the other; 4 - 7 at the other; 7 Finished", DisplayName = "An area goes on where the target was")]
    [DataRow("""{}, { "after": 0.4 }, { "after": 0.6 }""", """{ "area": { "sphere": 1, "counts": "enemy", "do": [{ "strike": {} }] } }""", "goes to another and is gone",
        "used; 0 axe 10; 0 - 7; 4 blow 2; 4 axe 10; 4 - 7; 4 axe 10 at the other; 4 - 7 at the other; 6 blow 3; 6 axe 10 at the other; 6 - 7 at the other; 9 Finished", DisplayName = "An area goes on where the target was at the blow before")]
    [DataRow("""{}, { "after": 0.4 }""", """{ "strike": {} }""", "is guarded by another", "used; 0 axe 10; 0 - 7; 4 blow 2; 4 axe 10 at the other; 4 - 7 at the other; 7 Finished")]
    public void ASwingStrikesWithEachOfItsBlowsInItsMomentAndWithItsHand(string blows, string effect, string meanwhile, string expected)
    {
        Assert.AreEqual("", string.Join('\n', Load(more: Twins, axe: $$"""{ "harm": [{ "least": 10 }], "numbers": { "range": 2 }, "swings": [{ "id": "left_right", "blows": [{{blows}}] }] }""", abilities: $$"""
            , { "id": "cut", "targets": "enemy", "range": { "most": "user.weapon(range)" }, "windUp": 0.2, "recovery": 0.3, "do": [{{effect}}] },
              { "id": "venom", "on": "strikes", "hits": { "reach": "melee" }, "targets": "enemy", "range": { "most": 9 }, "do": [{ "strike": { "harm": [{ "least": 7 }] } }] }
            """)));
        (EntityId twin, EntityId post) = (Create("twin", 0), Create("post", 1.5f));
        EntityId other = meanwhile.Contains("another", StringComparison.Ordinal) ? Create("post", meanwhile.StartsWith("goes", StringComparison.Ordinal) ? 3.8f : 2.5f) : default;
        List<EntityId> held = [];
        _world.View.FindHeld(twin, held);
        if (meanwhile == "has no second")
        {
            _world.Remove(held[1]);
            _world.Step();
        }
        List<string> told = [];
        long? used = null;
        Listen();
        Assert.IsNull(meanwhile == "of a charm" ? _abilities.UseItem(_world, twin, held[2], new AbilityTarget(post)) : _abilities.Use(_world, twin, _abilities.Find(new("cut"))!, new AbilityTarget(post)));
        for (int step = 0; step < 20; step++)
        {
            _world.Step();
            _world.Events.Deliver();
            if (step == 1 && meanwhile == "steps back in the wind-up")
            {
                Put(2.7f);
            }
            Interfere(_world.Tick - used);
            _world.Land();
            _world.Events.Deliver();
            Reload();
            Listen();
        }
        Assert.AreEqual(expected, string.Join("; ", told));

        void Interfere(long? steps)
        {
            switch (meanwhile)
            {
                case "is away for the second" when steps is 2 or 5:
                    Put(steps == 2 ? 9 : 1.5f);
                    break;
                case "is too far for the second" when steps == 2:
                case "goes to another and is gone" when steps == 2:
                    Put(2.7f);
                    break;
                case "goes to another and is gone" when steps == 5:
                case "is gone" or "is gone beside another" when steps == 2:
                    _world.Remove(post);
                    break;
                case "is guarded by another" when steps == 2:
                    _world.Attach(new Attach(post, new Guarded(3)) { Source = other });
                    break;
                case "walk" when steps == 2:
                    _world.Attach(twin, new MoveTo(new Walk(new NavigationPlace(new(-8, 0, 0)), 3)));
                    break;
                case "drops the second" when steps == 2:
                    _world.Remove(held[1]);
                    break;
                case "drops the first" when steps == 2:
                    _world.Remove(held[0]);
                    break;
            }
        }

        void Put(float x) => _world.PutBodies([new(post, new NavigationPlace(new(x, 0, 0)))]);

        void Listen()
        {
            _world.Events.Listen<AbilityUsed>(one =>
            {
                if (one.Event.Ability == new DefinitionId("cut") && used is null)
                {
                    used = one.Tick;
                    told.Add("used");
                }
            });
            _world.Events.Listen<AbilityNextBlow>(one => told.Add($"{one.Tick - used} blow {one.Event.Blow}{(one.Event.Missed is null ? "" : " misses")}"));
            _world.Events.Listen<Struck>(one => told.Add($"{one.Tick - used} {(one.Event.Outcome.Context is { IsInHand: true, IsReaction: false, Means: var means } && means != default ? means == held[0] ? "axe" : "fang" : "-")} {one.Event.Outcome.Left}{(one.Event.Outcome.Context.Target == other ? " at the other" : "")}"));
            _world.Events.Listen<AbilityEnded>(one => told.Add($"{one.Tick - used} {one.Event.Reason}"));
        }
    }

    // The effect is in the third step. What the use has left behind ends two steps later, and its last blow comes six after that.
    [TestMethod]
    public void AfterWhatAUseHasLeftOnlyItsBlowsAreStillToCome()
    {
        Assert.AreEqual("", string.Join('\n', Load(more: Twins, axe: """{ "harm": [{ "least": 10 }], "swings": [{ "id": "three", "blows": [{}, { "after": 0.4 }, { "after": 0.8 }] }] }""", abilities: """
            , { "id": "cut", "targets": "enemy", "range": { "most": 2 }, "windUp": 0.2, "lasts": 0.6, "recovery": 0.3, "leaves": { "create": "aura", "until": "action", "seconds": 0.2 }, "do": [{ "strike": {} }] },
              { "id": "venom", "targets": "self", "isCosmetic": true }
            """)));
        (EntityId twin, EntityId post) = (Create("twin", 0), Create("post", 1.5f));
        Assert.IsNull(_abilities.Use(_world, twin, _abilities.Find(new("cut"))!, new AbilityTarget(post)));
        List<string> told = [];
        for (int step = 0; step < 13; step++)
        {
            _world.Step();
            Assert.IsTrue(GameAbilities.TryGetProgress(_world.View, twin, out AbilityProgress now));
            float before = now.Stage switch { AbilityStage.WindUp => 0, AbilityStage.Lasts => now.WindUp, _ => now.WindUp + now.Lasts };
            told.Add($"{Math.Round((before + now.Seconds) * 10)}{(_abilities.GoesOnWithoutTarget(_world.View, twin) ? " goes on" : "")}");
        }
        Assert.AreEqual("0; 1; 2 goes on; 3 goes on; 4; 5; 6; 7; 8; 9; 10; 11; 12", string.Join("; ", told));
    }

    // With one of three swings that has several blows, by one hand or by both.
    [TestMethod]
    [DataRow("first", true)]
    [DataRow("all", true)]
    [DataRow("first", false)]
    public void TheMeanOfTheBlowsOfAllSwingsIsWhatManyUsesDo(string weapons, bool hasSecond)
    {
        const string Mixed = """
            { "harm": [{ "least": 10 }], "swings": [
              { "id": "one", "weight": 2 }, { "id": "two", "blows": [{ "share": 0.5 }, { "after": 0.4, "share": 2 }, { "after": 0.8, "weapon": "second" }] }] }
            """;
        Assert.AreEqual("", string.Join('\n', Load(more: Twins, axe: Mixed,
            abilities: $$""", { "id": "cut", "targets": "enemy", "range": { "most": 2 }, "windUp": 0.2, "recovery": 0.3, "repeats": true, "do": [{ "strike": { "weapons": "{{weapons}}" } }] }, { "id": "venom", "targets": "self", "isCosmetic": true }""")));
        (EntityId twin, EntityId post) = (Create("twin", 0), Create("post", 1.5f));
        if (!hasSecond)
        {
            List<EntityId> held = [];
            _world.View.FindHeld(twin, held);
            _world.Remove(held[1]);
            _world.Step();
        }
        double mean = FindBlows(_world.View, twin, "cut").Sum(static blow => blow.Numbers!.Value.GetMean() * blow.Times!.Value * blow.Chance!.Value * blow.PerUse);
        double seconds = _abilities.GetSecondsBetweenUses(_world.View, twin, _abilities.Find(new("cut"))!)!.Value;
        double dealt = 0;
        List<long> starts = [];
        _world.Events.Listen<Struck>(told => dealt += told.Event.Outcome.Left);
        _world.Events.Listen<AbilityStarted>(told => starts.Add(told.Tick));

        Strike(twin, post, "cut", steps: 20000);

        Assert.AreEqual(mean, dealt / starts.Count, mean * 0.04);
        Assert.AreEqual(seconds, (starts[^1] - starts[0]) / 10.0 / (starts.Count - 1), 0.04);
    }

    // The ogre inherits what the troll has for the axe in its bag, and changes what that has for a bite.
    private const string Ogres = """
        , { "id": "troll", "inherits": "twin", "weaponSwings": { "one_handed": [{ "id": "left_right", "numbers": { "pause": 0.3 }, "blows": [{}, { "after": 0.4 }] }], "bite": [{ "id": "once" }] } },
          { "id": "ogre", "inherits": "troll", "holds": [{ "item": "axe" }], "weapon": { "harm": [{ "least": 1 }], "swings": "bite" }, "weaponSwings": { "bite": [{ "id": "snap", "blows": [{}, { "after": 0.2 }, { "after": 0.7 }] }] } }
        """;

    private static string AxeWith(string swings) => $$"""{ "harm": [{ "least": 10 }], "numbers": { "pause": 1 }, "swings": {{swings}} }""";

    private const string Cut = """, { "id": "cut", "targets": "enemy", "range": { "most": 2 }, "windUp": "user.weapon(pause)", "recovery": 0.3, "do": [{ "strike": {} }] }, { "id": "venom", "targets": "self", "isCosmetic": true }""";

    // In the wind-up the world is saved, and loaded with somebody else in place of the one who strikes.
    [TestMethod]
    [DataRow("twin", "\"one_handed\"", null, 1, 1.3, "troll", DisplayName = "Without an entry it is one blow")]
    [DataRow("troll", "\"one_handed\"", "left_right", 2, 1, "twin")]
    [DataRow("ogre", "\"one_handed\"", "snap", 3, 1.1, "ogre")]
    [DataRow("troll", "[{ \"id\": \"own\" }]", "own", 1, 1.3, "twin", DisplayName = "A weapon keeps its own list")]
    public void AWeaponThatNamesItsSwingsHasThoseOfWhoeverStrikes(string who, string swings, string? swing, int blows, double seconds, string turnsInto)
    {
        Assert.AreEqual("", string.Join('\n', Load(more: Twins + Ogres, axe: AxeWith(swings), abilities: Cut)));
        (EntityId user, EntityId post) = (Create(who, 0), Create("post", 1.5f));
        AbilityDefinition cut = _abilities.Find(new("cut"))!;
        Assert.AreEqual(blows, FindBlows(_world.View, user, "cut").Sum(static blow => blow.PerUse));
        Assert.AreEqual(seconds, _abilities.GetSecondsBetweenUses(_world.View, user, cut)!.Value, 1e-6);

        Assert.IsNull(_abilities.Use(_world, user, cut, new AbilityTarget(post)));
        _world.Step();
        Reload(save => save.Replace($"\"{who}\"", $"\"{turnsInto}\"", StringComparison.Ordinal));
        Assert.IsTrue(_entities.TryGet(_world.View, user, out EntityDefinition? now) && now.Id == new DefinitionId(turnsInto));
        Assert.IsTrue(GameAbilities.TryGetProgress(_world.View, user, out AbilityProgress progress));
        Assert.AreEqual(swing, progress.Swing?.Value);
        int struck = 0;
        _world.Events.Listen<Struck>(_ => struck++);
        for (int step = 0; step < 15; step++)
        {
            _world.Step();
            _world.Events.Deliver();
        }
        Assert.AreEqual(blows, struck);
    }

    [TestMethod]
    public void AWeaponInTheBagIsAskedAboutWithTheSwingsOfWhoeverWouldHoldIt()
    {
        Assert.AreEqual("", string.Join('\n', Load(more: Twins + Ogres, axe: AxeWith("\"one_handed\""), abilities: Cut)));
        EntityId ogre = Create("ogre", 0);
        List<EntityId> held = [];
        _world.View.FindHeld(ogre, held);
        List<ItemMove> moves = [];
        Assert.IsNull(_equipment.Plan(_world.View, ogre, held[0], moves, "main"));
        AsIf wears = new() { Moves = moves };

        Assert.AreEqual(2, _world.View.AsIf(wears, world => FindBlows(world, ogre, "cut").Sum(static blow => blow.PerUse)));
        Assert.AreEqual(1, _world.View.AsIf(wears, world => _abilities.GetSecondsBetweenUses(world, ogre, _abilities.Find(new("cut"))!))!.Value, 1e-6);
    }

    [TestMethod]
    [DataRow("\"two_handed\"", "", ".weapon.swings Nobody has swings by the name 'two_handed'")]
    [DataRow("[null]", "", ".weapon.swings A swing cannot be null.")]
    [DataRow("2", "", ".weapon.swings The swings of a weapon are a list, or a name")]
    [DataRow("\"one_handed\"", """{ "id": "low", "numbers": { "speed": 1 } }""", ".weaponSwings.one_handed[0].numbers.speed No weapon whose swings are 'one_handed' has the number")]
    [DataRow("\"one_handed\"", """{ "id": "low", "numbers": { "range": 1 } }""", ".weaponSwings.one_handed[0].numbers.range A swing changes only times")]
    [DataRow("\"one_handed\"", """{ "id": "low", "numbers": { "pause": "target.haste" } }""", ".weaponSwings.one_handed[0].numbers.pause The numbers of a weapon read only")]
    [DataRow("\"one_handed\"", """{ "id": "low", "blows": [{}, {}] }""", ".weaponSwings.one_handed[0].blows[1] A blow after the first says with 'after'")]
    public void AWrongNameOrAWrongSwingOfABodyIsAProblem(string swings, string swing, string problem) =>
        Assert.Contains(problem, Assert.ContainsSingle(Load(axe: AxeWith(swings), more: $$""", { "id": "troll", "body": { "radius": 0.4, "height": 1.8 }, "weaponSwings": { "one_handed": [{{swing}}] } }""")));

    // The brand has a modifier and a gem, and lies in the bag of the one who only thinks of wearing it.
    private const string Brand = """
        , { "id": "duelist", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "attributes": { "heat": 0.5 }, "holds": [{ "item": "brand", "worn": true }, { "item": "knife", "worn": true }],
            "rules": { "answers": { "rule": "abilities:known", "abilities": ["mend"] } } },
          { "id": "owner", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "attributes": { "heat": 0.5 }, "holds": [{ "item": "brand" }] },
          { "id": "brand", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 }, "equipment": "socketed", "holds": [{ "item": "ember", "worn": true }],
            "made": { "rarity": "plain", "modifiers": { "fiery": {}, "bleeding": {} } }, "weapon": { "harm": [{ "kind": "steel", "least": 10 }, { "kind": "fire", "least": 1 }], "numbers": { "bleed": 1 } } },
          { "id": "ember", "isItem": true, "takes": { "gem": 1 }, "rules": { "burns": { "rule": "ore:weapon-harm", "kind": "fire", "least": 2 },
             "stings": { "rule": "ore:weapon-number", "of": "sting", "add": 2 }, "reaches": { "rule": "ore:weapon-number", "of": "range", "add": "strength / 4" } } }
        """;

    // No weapon lists the number sting, which the gem gives to the brand.
    private const string Mend = """
        , { "id": "mend", "on": "strikes", "targets": "enemy", "range": { "most": 20 }, "do": [{ "gives": { "life": "harm.weapon(bleed) + harm.weapon(sting)" }, "to": "target" }] },
          { "id": "spark", "targets": "enemy", "range": { "most": 2 }, "do": [{ "strike": { "harm": [{ "least": 7 }] } }] }
        """;

    // Fire from 1 + 3 + 2 to 1 + 3 + 4 + 2, and half as much again by what the wearer deals of it.
    private const string BrandDeals = "steel 10-10, fire 9-15";

    [TestMethod]
    public void WhatAnItemAddsToItsHarmIsInItsOwnBlowsAlone()
    {
        Assert.AreEqual("", string.Join('\n', Load(more: Brand, abilities: Mend)));
        (EntityId duelist, EntityId wolf, EntityId owner) = (Create("duelist", 0), Create("wolf", 1.5f), Create("owner", 9));
        List<EntityId> held = [];
        _world.View.FindHeld(owner, held);
        List<ItemMove> moves = [];
        Assert.IsNull(_equipment.Plan(_world.View, owner, held[0], moves, "main"));

        Assert.AreEqual($"{BrandDeals}; 2-2", Show(FindBlows(_world.View, duelist, "blow")));
        Assert.AreEqual(BrandDeals, Show(FindBlows(_world.View, duelist, "throw")));
        Assert.AreEqual("7-7", Show(FindBlows(_world.View, duelist, "spark")));
        Assert.AreEqual(BrandDeals, _world.View.AsIf(new AsIf { Moves = moves }, world => Show(FindBlows(world, owner, "blow"))));
        List<WeaponBlow> weapons = [];
        _world.View.AsIf(new AsIf { Moves = moves }, world => { _abilities.FindWeapons(world, owner, weapons); return 0; });
        AbilityDefinition thrust = _abilities.Find(new("thrust"))!;
        Assert.AreEqual(1.2f, _world.View.AsIf(new AsIf { Moves = moves }, world => _abilities.GetRange(world, owner, thrust)));
        Assert.AreEqual(BrandDeals, Show([.. weapons.Select(static one => new AbilityBlow(one.Weapon, one.Numbers))]));

        List<(EntityId Means, double Fire)> struck = [];
        _world.Events.Listen<Struck>(told => struck.Add((told.Event.Outcome.Context.Means, told.Event.Outcome.GetLeft(new("fire")))));
        Strike(duelist, wolf);
        Assert.HasCount(2, struck);
        Assert.IsInRange(9, 15, struck[0].Fire);
        Assert.AreEqual(0, struck[1].Fire);

        static string Show(IEnumerable<AbilityBlow> blows) => string.Join("; ", blows.Select(static blow =>
        {
            List<string> parts = [];
            foreach (HarmRange part in blow.Numbers!.Value.Parts)
            {
                parts.Add($"{part.Kind} {part.Least}-{part.Most}".Trim());
            }
            return string.Join(", ", parts);
        }));
    }

    // The brand has 1 + 3 of the one number and 2 of the other. The knife has neither, and the last blow of a use is answered first.
    [TestMethod]
    [DataRow("blow", "0 6")]
    [DataRow("spark", "0")]
    [DataRow("throw", "6", "the brand is gone")]
    [DataRow("throw", "6", "the user is gone")]
    public void AReactionReadsTheNumbersOfTheWeaponThatStruck(string ability, string expected, string meanwhile = "")
    {
        Assert.AreEqual("", string.Join('\n', Load(more: Brand, abilities: Mend)));
        (EntityId duelist, EntityId wolf) = (Create("duelist", 0), Create("wolf", meanwhile.Length > 0 ? 8 : 1.5f));
        List<EntityId> held = [];
        _world.View.FindHeld(duelist, held);
        List<double> given = [];
        Listen();

        Strike(duelist, wolf, ability, steps: 3);
        if (meanwhile.Length > 0)
        {
            Assert.IsEmpty(given);
            _world.Remove(meanwhile == "the user is gone" ? duelist : held[0]);
            _world.Step();
            Reload();
            Listen();
        }
        for (int step = 0; step < 10; step++)
        {
            _world.Step();
            _world.Events.Deliver();
        }

        Assert.AreEqual(expected, string.Join(' ', given));

        void Listen() => _world.Events.Listen<Healed>(told => given.Add(told.Event.Outcome.Amount));
    }

    // Whoever is struck is given as much life as the number of the weapon says. Only the claw has the part, while its wearer is strong.
    [TestMethod]
    [DataRow("jab", 2, "", 9, "10, 1, 4+5, 2")]
    [DataRow("jab", 2, "", 4, "10, 1, 4, 2")]
    [DataRow("swing", 1, """, "swings": [{ "id": "left_right", "blows": [{}, { "after": 0.2, "weapon": "second" }] }]""", 9, "10, 1, 4+5, 2")]
    public void TheSecondWeaponStrikesWithItsOwnPartsAndNumbers(string ability, int uses, string swings, int strength, string expected)
    {
        Assert.AreEqual("", string.Join('\n', Load(
            more: $$"""
                , { "id": "fencer", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "attributes": { "strength": {{strength}} }, "holds": [{ "item": "sabre", "worn": true }, { "item": "claw", "worn": true }] },
                  { "id": "sabre", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 }, "weapon": { "harm": [{ "least": 10 }], "numbers": { "bleed": 1 }{{swings}} } },
                  { "id": "claw", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 }, "weapon": { "harm": [{ "least": 4 }] }, "rules": {
                     "burns": { "rule": "ore:weapon-harm", "while": "strength > 5", "kind": "fire", "least": 5 }, "bleeds": { "rule": "ore:weapon-number", "of": "bleed", "add": 2 } } },
                  { "id": "martyr", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "answers": { "rule": "abilities:known", "abilities": ["wince"] } } }
                """,
            abilities: """, { "id": "wince", "on": "struck", "targets": "enemy", "range": { "most": 9 }, "do": [{ "gives": { "life": "harm.weapon(bleed)" }, "to": "user" }] }""")));
        (EntityId fencer, EntityId martyr) = (Create("fencer", 0), Create("martyr", 1.5f));
        List<string> told = [];
        _world.Events.Listen<Struck>(one => told.Add(string.Join('+', Parts(one.Event.Outcome))));
        _world.Events.Listen<Healed>(one => told.Add($"{one.Event.Outcome.Amount}"));

        for (int use = 0; use < uses; use++)
        {
            Strike(fencer, martyr, ability, steps: 10);
        }

        Assert.AreEqual(expected, string.Join(", ", told));
    }

    // The rules are those of the blade and of the gem in it, which come one after the other. Its wearer has a strength of 4.
    [TestMethod]
    [DataRow(""" "least": 2, "most": 10 """, """ "least": 3, "most": 0 """, "", "5-10")]
    [DataRow(""" "least": 2, "most": 4 """, """ "least": 3, "most": 0 """, "", "5-5")]
    [DataRow(""" "least": 2, "most": 4 """, """ "least": 3, "most": 0 """, """ "least": 0, "most": 2 """, "5-6")]
    [DataRow(""" "least": 2, "most": 4 """, """ "least": 0, "most": 2 """, """ "least": 3, "most": 0 """, "5-6")]
    [DataRow(""" "least": 2, "most": 4 """, """ "least": 3, "most": 0, "chance": 0.5 """, "", "2-4, 3-3 50%")]
    [DataRow(""" "least": 2, "most": 4 """, """ "kind": "fire", "least": 3, "most": 0 """, "", "2-4, fire 3-3")]
    [DataRow(""" "least": 2, "most": "2 * strength" """, """ "share": 0.5 """, """ "share": "strength / 8" """, "4-16")]
    [DataRow(""" "least": 2, "most": 4 """, """ "share": 0.5, "least": 1 """, """ "kind": "fire", "share": 0.5 """, "4-7")]
    [DataRow(""" "least": 2, "most": 4, "chance": 0.5 """, """ "share": 0.5, "chance": 0.5 """, "", "2-4 50%, 1-2 25%")]
    public void EachBoundOfAWeaponIsAddedUpForItself(string harm, string rule, string ruleOfGem, string expected)
    {
        string gem = ruleOfGem.Length > 0 ? $$""" "adds": { "rule": "ore:weapon-harm", {{ruleOfGem}} } """ : "";
        Assert.AreEqual("", string.Join('\n', Load(more: $$"""
            , { "id": "fencer", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "blade_of_two", "worn": true }] },
              { "id": "blade_of_two", "isItem": true, "marks": ["blade"], "takes": { "hand": 1 }, "equipment": "socketed", "holds": [{ "item": "stud", "worn": true }],
                "weapon": { "harm": [{ {{harm}} }] }, "rules": { "adds": { "rule": "ore:weapon-harm", {{rule}} } } },
              { "id": "stud", "isItem": true, "takes": { "gem": 1 }, "rules": { {{gem}} } }
            """)));

        List<string> parts = [];
        foreach (HarmRange part in Assert.ContainsSingle(FindBlows(_world.View, Create("fencer", 0), "blow")).Numbers!.Value.Parts)
        {
            parts.Add($"{part.Kind} {part.Least}-{part.Most}{(part.Chance < 1 ? $" {100 * part.Chance}%" : "")}".Trim());
        }
        Assert.AreEqual(expected, string.Join(", ", parts));
    }

    [TestMethod]
    public void WhatHasNoRoomInABlowIsLeftOutAndStopsNothing()
    {
        string parts = string.Join(", ", Enumerable.Repeat("""{ "kind": "steel", "least": 1, "chance": 0.5 }""", 8));
        Assert.AreEqual("", string.Join('\n', Load(more: Brand.Replace("""{ "kind": "steel", "least": 10 }, { "kind": "fire", "least": 1 }""", parts, StringComparison.Ordinal), abilities: Mend)));

        Assert.AreEqual(8, FindBlows(_world.View, Create("duelist", 0), "blow")[0].Numbers!.Value.Parts.Count);
    }

    [TestMethod]
    [DataRow(""" "rule": "ore:weapon-harm", "least": "target.strength" """, "reads somebody else than whoever strikes")]
    [DataRow(""" "rule": "ore:weapon-harm", "least": 1 """, "Only an item gives")]
    [DataRow(""" "rule": "ore:weapon-harm", "most": 1 """, "it needs a 'least' or a 'share'")]
    [DataRow(""" "rule": "ore:weapon-number", "of": "bleed", "add": "user.weapon(bleed)" """, "reads somebody else than whoever strikes")]
    [DataRow(""" "rule": "ore:weapon-number", "of": "bleed", "add": 1 """, "Only an item gives")]
    public void AWrongAdditionToAWeaponIsAProblem(string rule, string problem) =>
        Assert.Contains(problem, string.Join('\n', Load(more: $$""", { "id": "imp", "body": { "radius": 0.4, "height": 1.8 }, "rules": { "adds": {{{rule}}} } }""")));

    private List<AbilityBlow> FindBlows(WorldView world, EntityId user, string ability)
    {
        List<AbilityBlow> found = [];
        _abilities.FindBlows(world, user, _abilities.Find(new(ability))!, found);
        return found;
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
    [DataRow("""{ "id": "low", "blows": [{ "after": 0.2 }] }""", "[1].blows[0] The first blow comes at the effect")]
    [DataRow("""{ "id": "low", "blows": [{}, {}] }""", "[1].blows[1] A blow after the first says with 'after'")]
    [DataRow("""{ "id": "low", "blows": [{}, { "after": 0.3 }, { "after": 0.3 }] }""", "[1].blows[2] 'after' counts from the effect")]
    [DataRow("""{ "id": "low", "blows": [{}, { "after": "target.haste" }] }""", "[1].blows[1].after The numbers of a weapon read only")]
    [DataRow("""{ "id": "low", "blows": [{ "share": -1 }] }""", "[1].blows[0] 'share' is not below 0.")]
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

    private void Reload(Func<string, string>? change = null)
    {
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            StateSnapshot snapshot = _world.CreateSnapshot();
            _world.CopyTo(snapshot);
            snapshot.Write(writer);
        }
        byte[] save = change is null ? json.ToArray() : Encoding.UTF8.GetBytes(change(Encoding.UTF8.GetString(json.ToArray())));
        _world = World.Load(_schema, save, navigator: new DotRecastNavigator(Ground));
        _world.ThrowsOnRuleError = true;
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

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Ore.AI.Decisions;
using Ore.AI.Moods;
using Ore.AI.Packs;
using Ore.AI.Routines;
using Ore.AI.Threats;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Dialogue;
using Ore.Narrative.Quests;
using Ore.Narrative.Scenes;
using Ore.Narrative.Triggers;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Amounts;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Defeats;
using Ore.Simulation.Definitions;
using Ore.Simulation.Exploration;
using Ore.Simulation.Formations;
using Ore.Simulation.Groups;
using Ore.Simulation.Growth;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Parties;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Spawning;
using Ore.Simulation.Staging;
using Ore.Simulation.Stances;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;
using Ore.Simulation.TimeOfDay;
using Ore.Simulation.Trade;
using Ore.Simulation.Volumes;
using Ore.Simulation.Waiting;

namespace Ore.AI.Tests;

/// <summary>A rule with nothing but what content has to say of it can be saved and loaded, and so can what an ability leaves behind. It goes through whatever is
/// registered, so a new rule needs a line here only if it has a required member, is not for a body or ends at once.</summary>
[TestClass]
public sealed partial class EveryRuleIsSavedTests
{
    private const string Body = "\"body\": { \"radius\": 0.4, \"height\": 1.8 }";
    private const string Group = "\"isGroup\": true";
    private const string Volume = "\"volume\": { \"shape\": { \"kind\": \"box\", \"size\": [2, 2, 2], \"facing\": 0 } }";
    private const string Item = "\"isItem\": true";
    private static readonly NavigationMesh Floor = NavigationMesh.Build(
        new NavigationGeometry { Vertices = [new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20)], Triangles = [0, 1, 2, 0, 2, 3], TriangleLayers = [1, 1] },
        new NavigationMeshSettings());

    // What content has to say beside the name of the rule.
    private static readonly Dictionary<string, string> Needed = new()
    {
        ["abilities:bar"] = """ "rows": [4] """,
        ["abilities:change"] = """ "what": "cost", "add": 1 """,
        ["abilities:deflects"] = """ "to": "shooter" """,
        ["abilities:guarded"] = """ "distance": 3 """,
        ["abilities:known"] = """ "abilities": ["rest"] """,
        ["abilities:replaces-next-use"] = """ "ability": "rest" """,
        ["ai:brain"] = """ "choices": [{ "choice": "ai:follow-orders-only" }] """,
        ["ai:calls-for-help"] = """ "range": 5 """,
        ["ai:dormant"] = """ "fact": "owner.sleep", "sets": { "awake": 5 } """,
        ["ai:finds-pack"] = """ "what": "pack", "within": 5, "most": 3 """,
        ["ai:guard-thing"] = """ "thing": "guarded" """,
        ["ai:keeps-set"] = """ "seconds": 5 """,
        ["ai:mood"] = """ "mood": "rage" """,
        ["ai:routine"] = """ "entries": [{ "at": 6, "place": [0, 0, 0] }] """,
        ["ai:shared-awareness"] = """ "share": 1 """,
        ["ai:sight"] = """ "range": 5 """,
        ["ai:target-bonus"] = """ "add": 1 """,
        ["ai:threat-bonus"] = """ "of": "made" """,
        ["amounts:fill"] = """ "amount": "life" """,
        ["attributes:change"] = """ "of": "max_life", "add": 1 """,
        ["dialogue:takes-part"] = """ "isHeld": true """,
        ["entities:hold-at-start"] = """ "of": "probe" """,
        ["entities:hold-again"] = """ "held": [], "secondsSince": 0 """,
        ["entities:spawn-loss"] = """ "seconds": 5 """,
        ["entities:spawner"] = """ "what": "pack", "alive": 1 """,
        ["groups:belongs"] = """ "to": "north", "what": "pack" """,
        ["growth:on-level"] = """ "attach": [{ "rule": "ore:invulnerable" }] """,
        ["growth:share"] = """ "attribute": "level", "amount": 1 """,
        ["items:kept-stock"] = """ "group": "goods", "endless": [] """,
        ["items:made"] = """ "level": 1, "rarity": "plain", "modifiers": [] """,
        ["items:make"] = """ "of": "probe" """,
        // It gives itself 'items:draw-stock' for the group.
        ["items:store"] = """ "price": { "mana": 1 }, "stock": { "goods": { "takesRest": true } } """,
        ["narrative:play-again"] = """ "scene": "opening" """,
        ["narrative:play-scene"] = """ "scene": "opening" """,
        ["ore:absorbs"] = """ "amount": 5 """,
        ["ore:aloft"] = """ "height": 1, "riseSeconds": 5 """,
        ["ore:animate"] = """ "clip": "wave", "seconds": 5 """,
        ["ore:approach-style"] = """ "runsWithin": 5, "runSpeed": 3 """,
        ["ore:face"] = """ "facing": 1 """,
        ["ore:fling"] = """ "direction": 0, "distance": 2, "seconds": 5 """,
        ["ore:formation"] = """ "places": [{ "right": 1, "behind": 1 }] """,
        ["ore:gather"] = """ "place": [5, 0, 0], "speed": 1 """,
        ["ore:harm-over-time"] = """ "amount": 1 """,
        ["ore:heal-over-time"] = """ "amount": 1 """,
        ["ore:held"] = """ "condition": "stunned" """,
        ["ore:hold"] = """ "condition": "stunned", "seconds": 5 """,
        ["ore:limp"] = """ "condition": "stunned", "bone": null, "settleSeconds": 3 """,
        ["ore:ragdoll"] = """ "condition": "stunned" """,
        ["ore:lift"] = """ "height": 1 """,
        ["ore:jump"] = """ "to": [3, 0, 0], "seconds": 5, "height": 1 """,
        ["ore:jump-to"] = """ "jump": { "to": [3, 0, 0], "seconds": 5, "height": 1 } """,
        ["ore:move-to"] = """ "walk": { "goals": [[5, 0, 0]], "speed": 1 } """,
        ["ore:push"] = """ "place": [-1, 0, 0], "least": 1, "most": 2, "seconds": 5 """,
        ["ore:shares-harm"] = """ "share": 0.5 """,
        ["ore:slow-time"] = """ "scale": 0.25 """,
        ["ore:steer"] = """ "direction": 0, "speed": 1 """,
        ["ore:turn-to"] = """ "face": { "facing": 1 } """,
        ["ore:vanishing"] = """ "seconds": 5 """,
        ["ore:walk"] = """ "goals": [[5, 0, 0]], "speed": 1 """,
        ["ore:weapon-harm"] = """ "least": 1, "share": 0.5 """,
        ["ore:weapon-number"] = """ "of": "reach", "add": 1 """,
        ["regions:exit"] = """ "to": "door" """,
        ["stances:chosen"] = """ "from": [{ "stance": "stay" }] """,
        ["stances:offered"] = """ "of": ["stay"] """,
        ["statuses:active"] = """ "status": "blessed" """,
        ["things:affects"] = """ "do": [{ "attach": { "rule": "ore:invulnerable" }, "to": "target" }] """,
        ["things:cooldown"] = """ "what": "rest", "seconds": 5 """,
        ["things:cue"] = """ "what": "hum", "within": 5 """,
        ["things:cycle"] = """ "every": [1] """,
        ["things:mechanism"] = """ "positions": ["closed", "open"] """,
    };

    private const string Choices = """
        { "choice": "ai:abilities" }, { "choice": "ai:attack-threat" }, { "choice": "ai:follow-orders-only" }, { "choice": "ai:keep-near", "distance": 2, "speed": 1 },
        { "choice": "ai:flee", "way": { "distance": 5, "leastDistance": 1, "safeDistance": 5 }, "speed": 1, "within": 5 },
        { "choice": "ai:investigate", "speed": 3, "waitSeconds": 1, "within": 2 },
        { "choice": "ai:avoid-telegraphs" }
        """;

    // Another rule that such a rule needs on the same thing.
    private static readonly Dictionary<string, string> Beside = new()
    {
        ["ore:limp"] = """ "up": { "rule": "ore:lift", "height": 1 } """,
        ["ore:ragdoll"] = """ "up": { "rule": "ore:lift", "height": 1 } """,
        ["stances:chosen"] = """ "beside": { "rule": "stances:offered", "of": ["stay"] } """,
    };

    // These are saved in the tests of what gives them.
    private static readonly Dictionary<string, string> NotAlone = new()
    {
        ["items:draw-stock"] = "A store has it for each group of its stock.",
        ["narrative:trigger"] = "The world has it for a trigger of a level.",
        ["ore:controlled"] = "It ends at once without somebody else who gave it.",
        ["ore:keep-place"] = "Only a follower in a formation has it.",
        ["roster:leaving"] = "Only a member of a group with a roster has it, until nothing holds them.",
        ["things:ground"] = "Only a thing of a level can be a piece of its ground.",
        ["things:platform"] = "Only a thing of a level can be one.",
        ["things:ride"] = "A platform has it while it is on its way.",
    };

    // These act as they are attached, and end.
    private static readonly HashSet<string> AtOnce =
    [
        "ai:forced-target", "amounts:fill", "entities:hold-again", "entities:hold-at-start", "growth:share", "items:make", "ore:let-fall", "ore:push", "ore:remove", "ore:turn-to", "things:end-cooldowns", "things:show",
    ];

    private static readonly HashSet<string> OfTheWorld = ["clock:world", "growth:earn", "narrative:play-scene", "narrative:quests", "narrative:triggers"];

    // Those that are for something else than a body.
    private static readonly Dictionary<string, string> Others = new()
    {
        ["ai:faces-enemy"] = Group,
        ["ai:shared-awareness"] = Group,
        ["groups:defeat"] = Group,
        ["items:made"] = Item,
        ["ore:formation"] = Group,
        ["ore:weapon-harm"] = Item,
        ["ore:weapon-number"] = Item,
        ["regions:exit"] = Volume,
        ["roster:limits"] = Group,
        ["stances:chosen"] = Group,
        ["stances:offered"] = Group,
        ["things:affects"] = Volume,
        ["things:blocks"] = Volume,
        ["things:mechanism"] = Volume,
        ["things:spills"] = Volume,
        ["things:usable"] = Volume,
    };

    public static IEnumerable<string> Names =>
        new Game().Rules.Where(static rule => !IsSetInPlay(rule.Type) && !NotAlone.ContainsKey(rule.Name)).Select(static rule => rule.Name);

    // Loading a game takes far longer than a row, so all rows share one that has a probe for each rule. Its rules keep lists that they fill anew at each use, so the rows take turns, each in a
    // world of its own.
    private static readonly Lazy<Game> Shared = new(static () => new(moreEntities: string.Concat(Names.Select(static rule => ", " + ProbeOf(rule)))));
    private static readonly Lock Turn = new();

    private static string IdOfProbe(string rule) => "probe_" + rule.Replace(':', '_');

    private static string ProbeOf(string rule)
    {
        string id = IdOfProbe(rule);
        string members = Needed.TryGetValue(rule, out string? needed) ? "," + needed.Replace("\"probe\"", $"\"{id}\"", StringComparison.Ordinal) : "";
        string beside = Beside.TryGetValue(rule, out string? other) ? other + "," : "";
        return $$"""{ "id": "{{id}}", {{Others.GetValueOrDefault(rule, Body)}}, "rules": { {{beside}} "it": { "rule": "{{rule}}"{{members}} } } }""";
    }

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void ARuleWithOnlyWhatIsRequiredIsSaved(string name)
    {
        using Lock.Scope alone = Turn.EnterScope();
        Game game = Shared.Value;
        World world = game.Begin();
        NewEntity made = game.Entities.Make(new DefinitionId(IdOfProbe(name)), new NavigationPlace(Vector3.Zero));
        EntityId who = OfTheWorld.Contains(name) ? world.Entity : world.Create(made with { Rules = [] });
        world.Step();
        foreach (RuleParameters given in made.Rules)
        {
            Assert.IsTrue(world.TryAttach(new Attach(who, given), out _, out Refusal? refusal), refusal?.ToString());
        }
        world.Step();
        List<EntityId> rules = [];
        world.View.FindRules(who, rules);
        Assert.AreEqual(!AtOnce.Contains(name), rules.Exists(rule => world.View.GetParameters(rule).GetType() == made.Rules[^1].GetType()), "Whether it goes on, and is saved.");

        AssertIsSaved(game, world);
    }

    [TestMethod]
    public void EveryChoiceOfABrainIsSaved()
    {
        Game game = new($$""" "it": { "rule": "ai:brain", "choices": [{{Choices}}] } """);
        World world = game.Begin();
        NewEntity made = game.Entities.Make(new DefinitionId("probe"), new NavigationPlace(Vector3.Zero));
        world.Create(made);
        world.Step();

        IEnumerable<Type> all = typeof(Brain).Assembly.GetTypes().Where(static type => type.IsSubclassOf(typeof(ChoiceSettings)) && !type.IsAbstract);
        Assert.IsTrue(all.ToHashSet().SetEquals(made.Rules.OfType<Brain>().Single().Choices.Select(static choice => choice.GetType())), "A choice is missing in 'Choices'.");
        AssertIsSaved(game, world);
    }

    [TestMethod]
    [DataRow(""" "do": [{ "shoot": { "what": "ball" } }], "onHit": [STRIKE] """)]
    [DataRow(""" "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "gives": { "life": "user.level" }, "to": "target", "over": 2 }] """)]
    [DataRow(""" "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "command": "harm", "who": "target", "amount": "user.level" }] """)]
    [DataRow(""" "do": [{ "shoot": { "what": "ball", "count": 2, "every": 0.3 } }], "onHit": [{ "attach": { "rule": "ore:harm-over-time", "amount": 1 }, "to": "target" }] """)]
    [DataRow(""" "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "area": { "sphere": 4, "speed": 5, "counts": "enemy", "do": [STRIKE] } }] """)]
    [DataRow(""" "do": [{ "area": { "sphere": 8, "speed": 5, "counts": "enemy", "do": [STRIKE] } }] """)]
    [DataRow(""" "do": [{ "chain": { "most": 2, "within": 8, "seconds": 0.5, "counts": "enemy", "do": [STRIKE] } }] """)]
    [DataRow(""" "do": [{ "shoot": { "what": "ball" } }], "onHit": [{ "harms": { "amount": "user.level" }, "to": "target", "over": 2 }] """)]
    [DataRow(""" "windUp": 1, "do": [STRIKE] """)]
    [DataRow(""" "cooldown": { "seconds": 5 }, "do": [STRIKE] """)]
    [DataRow(""" "leaves": { "attach": { "rule": "ore:invulnerable" }, "seconds": 1 } """)]
    [DataRow(""" "leaves": { "create": "chest", "seconds": 1 } """)]
    public void WhatAnAbilityLeavesUnderWayIsSaved(string members)
    {
        Game game = new(ability: members.Replace("STRIKE", "{ \"strike\": { \"harm\": [{ \"least\": 1 }] } }", StringComparison.Ordinal));
        World world = game.Begin();
        EntityId[] people = [.. Enumerable.Range(0, 3).Select(place => world.Create(game.Entities.Make(new DefinitionId("probe"), new NavigationPlace(new Vector3(3 * place, 0, 0)))))];
        world.Attach(people[0], new KnownAbilities([new(game.Abilities.Find(new("rest"))!), new(game.Abilities.Find(new("echo"))!)]));
        world.Attach(people[1], new KnownAbilities([new(game.Abilities.Find(new("burst"))!)]));
        world.Step();

        Assert.IsNull(game.Abilities.Use(world, people[0], game.Abilities.Find(new("tried"))!, new AbilityTarget(people[1])));
        for (int step = 0; step < 15; step++)
        {
            world.Step();
            AssertIsSaved(game, world);
        }
    }

    [TestMethod]
    public void TheGameOfTheseTestsHasEveryRule()
    {
        Type[] registered = [.. new Game().Rules.Select(static rule => rule.Type)];
        IEnumerable<string> missing = registered.Select(static type => type.Assembly).Distinct().SelectMany(static part => part.GetTypes())
            .Where(static type => type.IsSubclassOf(typeof(RuleParameters)) && !type.IsAbstract).Except(registered).Select(static type => type.Name);
        Assert.IsEmpty(missing, string.Join(", ", missing));
    }

    // Content cannot name such a rule, since it cannot say whom it means.
    private static bool IsSetInPlay(Type type) => type.IsAssignableTo(typeof(IOnlyInPlay)) || type.GetConstructors().SelectMany(static made => made.GetParameters())
        .Any(static parameter => !parameter.HasDefaultValue && IsInPlay(parameter.ParameterType));

    private static bool IsInPlay(Type type) =>
        type.IsAssignableTo(typeof(IOnlyInPlay)) || type == typeof(AbilityTarget) || (type.IsSubclassOf(typeof(RuleParameters)) && IsSetInPlay(type));

    private static void AssertIsSaved(Game game, World world)
    {
        byte[] save = Save(world);
        byte[] again = Save(game.Load(save));
        Assert.AreSequenceEqual(FindRules(save), FindRules(again));
        // A load closes the ground anew, which only counts one up.
        Assert.AreEqual(Revision().Replace(Encoding.UTF8.GetString(again), ""), Revision().Replace(Encoding.UTF8.GetString(Save(game.Load(again))), ""));
    }

    // Without what has ended, which a load leaves out.
    private static string[] FindRules(byte[] save)
    {
        JsonElement states = JsonElement.Parse(save).GetProperty("states");
        HashSet<ulong> ended = [.. RowsOf("ore:ended", "entities").Select(static entity => entity.GetUInt64())];
        return [.. RowsOf("ore:rule", "values").Where(row => !ended.Contains(row[0].GetUInt64())).OrderBy(static row => row[0].GetUInt64()).Select(static row => row.GetRawText())];

        IEnumerable<JsonElement> RowsOf(string state, string rows) => states.TryGetProperty(state, out JsonElement kind) ? kind.GetProperty(rows).EnumerateArray() : [];
    }

    [GeneratedRegex("\"Revision\":\\d+")]
    private static partial Regex Revision();

    private static byte[] Save(World world)
    {
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        return snapshot.ToJson();
    }

    private sealed class Script : IScript
    {
        public ConversationSettings? Find(string node) => new();

        public ScriptStep Run(ScriptPlace place, IScriptWorld world) => throw new NotSupportedException();
    }

    private sealed class Game
    {
        private readonly GameSetup _setup;
        private readonly Life _life;
        private RuleSchema? _schema;

        public Game(string given = "", string moreEntities = "", string ability = "\"do\": [{ \"gives\": { \"life\": 1 }, \"to\": \"user\" }]")
        {
            _setup = new(new MemoryContentFiles
            {
                ["attributes/a.json"] = """[{ "id": "max_life", "is": 100 }, { "id": "level", "is": 1, "grows": { "experience": [0, 1000] } }]""",
                ["entities/a.json"] = $$"""
                    [{ "id": "probe", {{Body}}, "rules": { {{given}} } },
                     { "id": "pack", "isGroup": true }, { "id": "coin", "isItem": true }, { "id": "ball", "projectile": { "speed": 8, "seconds": 2, "radius": 0.2 } }, { "id": "chest", "body": { "radius": 0.4, "height": 1 } }{{moreEntities}}]
                    """,
                ["abilities/a.json"] = $$"""
                    [{ "id": "rest", "targets": "self", "do": [{ "gives": { "life": 1 }, "to": "user" }] },
                     { "id": "tried", "targets": "enemy", "range": { "most": 10 }, {{ability}} },
                     { "id": "echo", "on": "strikes", "targets": "enemy", "range": { "most": 10 }, "do": [{ "strike": { "harm": [{ "least": 1 }] } }] },
                     { "id": "burst", "on": "dies", "targets": "self", "do": [{ "area": { "sphere": 3, "counts": "anybody", "do": [{ "strike": { "harm": [{ "least": 1 }] } }] } }] }]
                    """,
                ["statuses/a.json"] = """[{ "id": "blessed" }]""",
                ["moods/a.json"] = """[{ "id": "rage", "stages": [{ "at": 100, "status": "blessed" }] }]""",
                ["facts/a.json"] = """[{ "id": "sleep", "type": "choice", "values": ["asleep", "awake"], "of": "actor" }]""",
                ["stances/a.json"] = """[{ "id": "stay", "members": {} }]""",
                ["amounts/a.json"] = """[{ "id": "mana", "most": 10 }]""",
                ["levels/a.json"] = """[{ "id": "guarded", "what": "chest", "at": [5, 0, 5] }]""",
                ["triggers/a.json"] = "[]",
                ["quests/a.json"] = "[]",
                ["scenes/a.json"] = """[{ "id": "opening", "steps": [{ "wait": 5 }] }]""",
                ["pieces/a.json"] = """[{ "id": "hall", "min": [-20, -5, -20], "max": [20, 5, 20] }]""",
                ["arrivals/a.json"] = """[{ "id": "door", "at": [0, 0, 0] }]""",
                ["equipment/a.json"] = """[{ "id": "human", "slots": { "main_hand": "hand" } }]""",
                ["items/hands.json"] = """{ "hands": "hand", "fallback": "bare" }""",
            });
            RuleSchemaBuilder rules = _setup.Rules;
            GameAttributes attributes = _setup.AddAttributes();
            _life = rules.AddLife(attributes.AsValue<FullLife>("max_life", static question => question.Of), steps: _setup.AddBlowSteps(), kinds: _setup.AddHarmKinds());
            _setup.AddLifeEffects(_life);
            _setup.AddHarmBonuses(_life);
            _setup.AddHolds(rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true }));
            rules.AddProjectiles(new ProjectileOptions());
            BodyMovement movement = rules.AddMovement(new MovementOptions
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
                AgentTypes = [new NavigationAgentType { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
            });
            ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
            rules.AddVolumes(new VolumeOptions());
            rules.AddGroups(new GroupOptions());
            rules.AddControl();
            Operation<FaceFormation, FormationFaced> face = rules.AddFormations(new FormationOptions());
            _setup.AddStances();
            GameStatuses statuses = _setup.AddStatuses();
            _setup.AddHiding(movement);
            _setup.AddTransient();
            _setup.AddOrderCommands(orders);
            _setup.AddPlacedCues();
            rules.AddItems(new ItemOptions { SwitchSeconds = static (_, _) => 1 });
            rules.AddHandingOver(new HandOverOptions { Orders = orders, ReachMeters = 1 });
            rules.AddPickingUp(new PickUpOptions { Orders = orders, ReachMeters = 1 });
            _setup.AddClocks();
            _setup.AddAmounts();
            _setup.AddSlowTime();
            WorldClock clock = _setup.AddWorldClock(new ClockOptions());
            _setup.AddModifiers();
            _setup.AddDefeats(_life);
            RegionMap map = _setup.AddPieces();
            _setup.AddArrivals(map);
            _setup.AddExploration(map, new ExplorationOptions { FindExplorers = static (_, _) => { } });
            _setup.AddRagdolls();
            Entities = _setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
            _setup.AddBelonging(Entities);
            _setup.AddRoster();
            _setup.AddStores();
            _setup.AddEquipment(Entities);
            _setup.AddHands(Entities);
            Levels levels = _setup.AddLevels(Entities, pieces: map);
            Spawners spawners = _setup.AddSpawners(new SpawnerOptions { Entities = Entities });
            _setup.AddUsables(new UsableOptions { Mechanisms = _setup.AddMechanisms(), Movement = movement, Orders = orders });
            Abilities = _setup.AddAbilities(new AbilityOptions
            {
                Life = _life,
                Orders = orders,
                Entities = Entities,
                Actions = new StackId("actions") { IsLine = true },
                GetSpeed = static (_, _) => 3,
                TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["enemy"] = static (_, _, _) => true },
                Amounts = new Dictionary<string, Amount> { ["life"] = _life },
            });
            _setup.AddStaging();
            _setup.AddWaitOrders(orders, Abilities, statuses);
            _setup.AddActionBars();
            _setup.AddEarning(attributes, new EarningOptions { Life = _life, Abilities = Abilities, Entities = Entities });
            Awareness awareness = rules.AddAwareness(new AwarenessOptions { Life = _life, CanNotice = static (_, _, _) => true });
            rules.AddKnowsStarter(spawners, awareness);
            rules.AddSignalOnSight(_setup.Signals);
            _setup.AddThreat(awareness);
            _setup.AddFindingPacks(Entities, static (_, _, _) => true);
            _setup.AddFacingEnemies(awareness, face, static (_, _, _) => true);
            Brains brains = _setup.AddBrain(new BrainOptions { Life = _life, Awareness = awareness, Orders = orders, IsHostile = static (_, _, _) => true, Abilities = Abilities, MakeAttack = static (_, _, _) => null });
            _setup.AddMoods(brains, statuses);
            _setup.AddRoutines(brains, new RoutineOptions { Clock = clock, Levels = levels, Regions = map, MayBeSeen = static (_, _) => true });
            _setup.AddTriggers(new TriggerOptions { Levels = levels });
            _setup.AddQuests();
            _setup.AddScenes(new SceneOptions { Levels = levels });
            _setup.AddConversations(new ConversationOptions { Script = new Script(), Orders = orders, FindNode = static (_, _, _) => "hello" });
        }

        public Abilities Abilities { get; }

        public EntityDefinitions Entities { get; }

        public IEnumerable<(string Name, Type Type)> Rules =>
            _setup.Rules.CreateVariants().DerivedTypes.Select(static rule => ((string)rule.TypeDiscriminator!, rule.DerivedType));

        public World Begin() => new(_schema ??= Build(), ticksPerSecond: 10, seed: 1, navigator: new DotRecastNavigator(Floor)) { ThrowsOnRuleError = true };

        public World Load(byte[] save) => World.Load(_schema!, save, navigator: new DotRecastNavigator(Floor));

        private RuleSchema Build()
        {
            bool isFine = _setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems);
            Assert.IsTrue(isFine, string.Join('\n', problems));
            return schema!;
        }
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.RegularExpressions;
using Ore.AI.Decisions;
using Ore.AI.Moods;
using Ore.AI.Routines;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Content.Tests;
using Ore.Narrative.Quests;
using Ore.Narrative.Triggers;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Amounts;
using Ore.Simulation.Attributes;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Groups;
using Ore.Simulation.Growth;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Parties;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Spawning;
using Ore.Simulation.Stances;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;
using Ore.Simulation.TimeOfDay;
using Ore.Simulation.Trade;
using Ore.Simulation.Volumes;

namespace Ore.AI.Tests;

/// <summary>Loads the examples of the pages of docs/content that show whole files, with the parts that a game adds in code.</summary>
[TestClass]
public sealed partial class HowToPageTests
{
    private const string Shared = "What the examples share";

    internal static readonly Dictionary<string, List<(string Path, string Json)>> Answers = ReadPages(
        ["how-to.md", "how-to-things.md", "how-to-people.md", "how-to-abilities.md"], ["getting-started.md"], ["combat.md"], ["party.md"], ["stances.md"], ["statuses.md"], ["moods.md"]);

    private sealed record Gold(double Amount) : QuestReward;

    [GeneratedRegex(@"^## (?<title>[^\n]+)$|^`(?<path>[a-z/]+/[\w-]+\.json)`\s+```json\n(?<json>.*?)^```", RegexOptions.Multiline | RegexOptions.Singleline)]
    private static partial Regex TitleOrFile();

    public static IEnumerable<object[]> Titles => Answers.Where(static answer => answer.Value.Count > 0 && answer.Key != DemoGameTests.Tutorial).Select(static answer => new object[] { answer.Key });

    [TestMethod]
    [DynamicData(nameof(Titles))]
    public void TheExampleLoads(string title)
    {
        IReadOnlyList<ContentProblem> problems = Load(title, out _, out _, out _);

        Assert.IsEmpty(problems, string.Join('\n', problems));
    }

    private sealed class FlatGround : ISolidGround
    {
        public bool IsClear(Vector3 start, Vector3 target) => true;

        public bool TryFindGround(Vector3 point, float reach, out GroundHit ground) => throw new NotSupportedException();

        public bool SweepSphere(Vector3 start, Vector3 displacement, float radius, out SolidHit hit)
        {
            bool strikes = start.Y + displacement.Y < radius && displacement.Y < 0;
            hit = strikes ? new(0, Math.Max(0, (radius - start.Y) / displacement.Y), Vector3.UnitY) : default;
            return strikes;
        }
    }

    [TestMethod]
    [DataRow("barrage", 12, 12, 20)]
    [DataRow("slam", 3, 1, 50)]
    public void TheSignsOfTheBarrageAndOfTheBlowTellWhereItStrikes(string name, int away, int signs, int harm)
    {
        Assert.IsEmpty(Load("A barrage of meteors, with signs on the ground", out RuleSchema? schema, out Abilities abilities, out EntityDefinitions entities));
        NavigationMesh floor = NavigationMesh.Build(
            new NavigationGeometry
            {
                Vertices = [new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20)],
                Triangles = [0, 1, 2, 0, 2, 3],
                TriangleLayers = [1, 1],
            },
            new NavigationMeshSettings());
        World world = new(schema!, ticksPerSecond: 20, seed: 1, navigator: new DotRecastNavigator(floor), physics: new(new FlatGround())) { ThrowsOnRuleError = true };
        List<(long Tick, AbilityTelegraphed Sign)> told = [];
        List<(long Tick, double Harm)> blows = [];
        world.Events.Listen<AbilityTelegraphed>(one => told.Add((one.Tick, one.Event)));
        world.Events.Listen<LifeChanged>(one => blows.Add((one.Tick, one.Event.Before - one.Event.After)));
        EntityId Create(string id, float x, float z) => world.Create(entities.Make(new DefinitionId(id), new NavigationPlace(new Vector3(x, 0, z))));
        EntityId user = Create("hero", 0, 0);
        EntityId wolf = Create("wolf", away, 0);
        EntityId[] others = [Create("hero", away, 2), Create("hero", away, -2), Create("hero", away + 2, 0)];
        world.Step();
        Assert.IsNull(abilities.Use(world, user, abilities.Find(new(name))!, name == "slam" ? new(others[0]) : new(new NavigationPlace(new Vector3(away, 0, 0))), isOnce: true));
        for (int step = 0; step < 140; step++)
        {
            world.Step();
            world.Events.Deliver();
        }

        Assert.HasCount(signs, told);
        Assert.IsTrue(told.TrueForAll(static one => one.Sign.Seconds == 1.5f));
        Assert.IsNotEmpty(blows);
        // Each blow comes as one of the signs ends.
        Assert.IsTrue(blows.TrueForAll(blow => told.Exists(one => blow.Tick - one.Tick is >= 28 and <= 31)));
        Assert.IsTrue(blows.TrueForAll(blow => blow.Harm > 0 && blow.Harm <= harm));
        List<AbilityTelegraphed> left = [];
        Abilities.FindTelegraphs(world.View, left);
        Assert.IsEmpty(left);
    }

    [TestMethod]
    [DataRow(4, 2, false)]
    [DataRow(12, 6, false)]
    [DataRow(12, 6, true)]
    public void ACrateIsLiftedMovedAndThrownAtAnEnemyNearOrFarAndFallsOnceItsHolderIsStunned(float x, float z, bool isStunned)
    {
        Assert.IsEmpty(Load("Telekinesis", out RuleSchema? schema, out Abilities abilities, out EntityDefinitions entities));
        World world = new(schema!, ticksPerSecond: 20, seed: 1) { ThrowsOnRuleError = true };
        List<Collided> collided = [];
        world.Events.Listen<Collided>(one => collided.Add(one.Event));
        EntityId Create(string id, float x, float z) => world.Create(entities.Make(new DefinitionId(id), new NavigationPlace(new Vector3(x, 0, z))));
        EntityId user = Create("hero", 0, 0);
        EntityId crate = Create("crate", 4, -3);
        EntityId wolf = Create("wolf", x, z);
        world.Step();
        Assert.AreEqual("ore:not-aloft", abilities.Check(world.View, user, abilities.Find(new("hurl"))!, new(wolf))?.Kind.ToString());
        Use("grip", new(crate), steps: 20);
        Assert.IsTrue(world.View.IsAloft(crate));
        Use("guide", new(new NavigationPlace(new Vector3(4, 0, 0))), steps: 30);
        Assert.AreEqual(0, Vector3.Distance(new(4, 1.5f, 0), world.View.GetPlace(crate).Position), 0.05f);

        if (isStunned)
        {
            world.Attach(user, new Hold { Condition = "stunned" });
            Steps(20);
            Assert.AreEqual(0, world.View.GetPlace(crate).Position.Y, 0.01f);
            return;
        }
        Use("hurl", new(wolf), steps: 30);
        Assert.AreEqual((crate, wolf, user), (collided.Single().Body, collided.Single().Other, collided.Single().Source));
        Assert.AreEqual(0, world.View.GetPlace(crate).Position.Y, 0.01f);

        void Use(string name, AbilityTarget target, int steps)
        {
            Assert.IsNull(abilities.Use(world, user, abilities.Find(new(name))!, target, isOnce: true));
            Steps(steps);
        }

        void Steps(int count)
        {
            for (; count > 0; count--)
            {
                world.Step();
                world.Events.Deliver();
            }
        }
    }

    [TestMethod]
    public void ABlowShattersWhoeverIsFrozenAndItsSplintersFlyAlsoWhenItKills()
    {
        Assert.IsEmpty(Load("A combo of two characters", out RuleSchema? schema, out Abilities abilities, out EntityDefinitions entities));
        World world = new(schema!, ticksPerSecond: 20, seed: 1) { ThrowsOnRuleError = true };
        Dictionary<EntityId, double> lost = [];
        world.Events.Listen<LifeChanged>(one => lost[one.Target] = lost.GetValueOrDefault(one.Target) + one.Event.Before - one.Event.After);
        EntityId Create(string id, float x) => world.Create(entities.Make(new DefinitionId(id), new NavigationPlace(new Vector3(x, 0, 0))));
        EntityId fighter = Create("hero", 0), mage = Create("hero", -5);
        EntityId frozen = Create("wolf", 1.2f), near = Create("wolf", 3.5f), far = Create("wolf", 8);
        world.Step();
        Use(mage, "deep_freeze", frozen);
        Assert.IsTrue(GameStatuses.Has(world.View, frozen, new("frozen")));

        Use(fighter, "crushing_blow", frozen);
        Assert.AreEqual((30d, 15d, 0d), Lost());

        world.PutBodies([new(near, new NavigationPlace(new Vector3(-1.2f, 0, 0)))]);
        Use(fighter, "crushing_blow", near);
        Assert.AreEqual((30d, 25d, 0d), Lost());

        (double, double, double) Lost() => (lost.GetValueOrDefault(frozen), lost.GetValueOrDefault(near), lost.GetValueOrDefault(far));

        void Use(EntityId user, string name, EntityId target)
        {
            Assert.IsNull(abilities.Use(world, user, abilities.Find(new(name))!, new(target), isOnce: true));
            for (int step = 0; step < 40; step++)
            {
                world.Step();
                world.Events.Deliver();
            }
        }
    }

    [TestMethod]
    public void AGuardBreaksUnderHeavyBlowsThatHitAndTakesNothingUntilItsOwnerStandsFirm()
    {
        const string Title = "A guard that breaks";
        (World world, Abilities abilities, EntityId hero, EntityId ogre, List<double> blows, List<double> guards) = Start(static json => json);
        for (int blow = 0; blow < 4; blow++)
        {
            Use("hammer_blow", 30);
        }
        Assert.IsTrue(GameStatuses.Has(world.View, ogre, new("staggered")));
        Use("slash", 12);
        Use("hammer_blow", 30);
        Assert.AreSequenceEqual([12, 12, 12, 12, 12, 24], blows);
        Assert.AreEqual(0, guards[^1]);

        Step(40);
        Assert.IsFalse(GameStatuses.Has(world.View, ogre, new("staggered")));
        Use("hammer_blow", 30);
        Assert.AreEqual((100, 12), (guards[^1], blows[^1]));
        Use("hammer_blow", 30);
        Assert.AreEqual(70, guards[^1]);

        (world, abilities, hero, ogre, blows, guards) = Start(static json => json.Replace("\"kind\": \"blunt\", \"least\": 12 }]", "\"kind\": \"blunt\", \"least\": 12 }], \"hitChance\": 0", StringComparison.Ordinal));
        Use("hammer_blow", 30);
        Assert.AreEqual((0, 0), (guards.Count, blows.Count));

        (World, Abilities, EntityId, EntityId, List<double>, List<double>) Start(Func<string, string> change)
        {
            IReadOnlyList<ContentProblem> problems = Load(Title, out RuleSchema? schema, out Abilities known, out EntityDefinitions entities, out _, change);
            Assert.IsEmpty(problems, string.Join('\n', problems));
            World made = new(schema!, ticksPerSecond: 20, seed: 1) { ThrowsOnRuleError = true };
            (List<double> harm, List<double> left) = ([], []);
            made.Events.Listen<LifeChanged>(one => harm.Add(one.Event.Before - one.Event.After));
            made.Events.Listen<AmountChanged>(one => left.Add(one.Event.After));
            EntityId Create(string id, float x) => made.Create(entities.Make(new DefinitionId(id), new NavigationPlace(new Vector3(x, 0, 0))));
            (EntityId user, EntityId target) = (Create("hero", 0), Create("ogre", 1.2f));
            made.Step();
            return (made, known, user, target, harm, left);
        }

        void Use(string name, int steps)
        {
            Assert.IsNull(abilities.Use(world, hero, abilities.Find(new(name))!, new(ogre), isOnce: true));
            Step(steps);
        }

        void Step(int steps)
        {
            for (int step = 0; step < steps; step++)
            {
                world.Step();
                world.Events.Deliver();
            }
        }
    }

    [TestMethod]
    [DataRow("floor(level / 3)", "", "cleave")]
    [DataRow("level / 3", "cleave", "cleave")]
    public void ARankFromAFormulaFollowsTheLevelInPlay(string rank, string before, string after)
    {
        const string Title = "A monster with skills from the skill tree";
        Assert.IsEmpty(Load(Title, out RuleSchema? schema, out _, out EntityDefinitions entities, out GameAttributes attributes, static json => json));
        World world = new(schema!, ticksPerSecond: 20, seed: 1) { ThrowsOnRuleError = true };
        EntityId captain = world.Create(entities.Make(new DefinitionId("skeleton_captain"), new NavigationPlace(default)));
        world.Step();
        Assert.AreEqual((60d, "cleave"), (attributes.Get(world.View, captain, attributes[new("max_life")]), Known(world, captain)));

        Assert.IsEmpty(Load(
            Title, out schema, out _, out entities, out attributes,
            json => json.Replace("floor(level / 3)", rank, StringComparison.Ordinal).Replace("\"attributes\": { \"level\": 6 }", "\"learns\": true", StringComparison.Ordinal)));
        world = new(schema!, ticksPerSecond: 20, seed: 1) { ThrowsOnRuleError = true };
        EntityId changed = world.Create(entities.Make(new DefinitionId("skeleton"), new NavigationPlace(default)));
        EntityId learner = world.Create(entities.Make(new DefinitionId("skeleton_captain"), new NavigationPlace(default)));
        world.Step();
        Assert.AreEqual((before, before), (Known(world, changed), Known(world, learner)));

        EntityId rule = world.Attach(changed, new AttributeChange(new DefinitionReference<AttributeDefinition>(attributes[new("level")])) { Add = Formula.FromNumber(2) });
        world.Request(attributes.Gain, new GainExperience(learner, attributes[new("level")], 300));
        world.Step();
        Assert.AreEqual((after, after), (Known(world, changed), Known(world, learner)));

        world.End(rule);
        world.Step();
        Assert.AreEqual(before, Known(world, changed));

        static string Known(World world, EntityId who)
        {
            List<AbilityDefinition> known = [];
            Abilities.FindKnown(world.View, who, known);
            return string.Join(' ', known.Select(static one => one.Id));
        }
    }

    [TestMethod]
    public void ABeastAtLowLifeStrikesHarderUntilItsRageHasFaded()
    {
        Assert.IsEmpty(Load(
            "A beast in a rage", out RuleSchema? schema, out Abilities abilities, out EntityDefinitions entities, out _,
            // The test says when they strike.
            static json => json.Replace("\"choices\": [{ \"choice\": \"ai:abilities\", \"within\": 20 }]", "\"choices\": [{ \"choice\": \"ai:follow-orders-only\" }]", StringComparison.Ordinal)));
        World world = new(schema!, ticksPerSecond: 20, seed: 1) { ThrowsOnRuleError = true };
        List<double> blows = [];
        world.Events.Listen<LifeChanged>(one => blows.Add(one.Event.Before - one.Event.After));
        EntityId Create(float x) => world.Create(entities.Make(new DefinitionId("beast"), new NavigationPlace(new Vector3(x, 0, 0))));
        EntityId one = Create(0), other = Create(1.4f);
        world.Step();
        for (int blow = 0; blow < 7; blow++)
        {
            Strike(one, other);
        }
        Strike(other, one);
        Strike(one, other);
        Strike(other, one);
        Steps(49);
        Strike(other, one);

        Assert.AreSequenceEqual([10, 10, 10, 10, 10, 10, 10, 10, 10, 15, 10], blows);

        void Strike(EntityId user, EntityId target)
        {
            Assert.IsNull(abilities.Use(world, user, abilities.Find(new("maul"))!, new(target), isOnce: true));
            Steps(1);
        }

        void Steps(int seconds)
        {
            for (int step = 0; step < seconds * 20; step++)
            {
                world.Step();
                world.Events.Deliver();
            }
        }
    }

    [TestMethod]
    public void AGoblinPanicsWhenItsChiefFallsAndNotWhenAnotherDoes()
    {
        (World world, Life life, EntityId[] goblins) = StartGoblins(static json => json);
        world.Request(life.Kill, new Kill(goblins[3]));
        Steps(world, 1);
        Assert.AreEqual("", Panicked(world, goblins));
        world.Request(life.Kill, new Kill(goblins[0]));
        Steps(world, 1);
        Assert.AreEqual("1 2", Panicked(world, goblins));
        Steps(world, 20);
        Assert.AreEqual("", Panicked(world, goblins));
    }

    // The second is 6 m from the one who panics, and the third 24 m from the second.
    [TestMethod]
    public void APanicPassesOnToThoseWhoAreNearTheFriendAndTheSourceIsStillWhoCausedIt()
    {
        (World world, Life life, EntityId[] goblins) = StartGoblins(static json => json.Replace("\"add\": 15", "\"add\": 60", StringComparison.Ordinal));
        world.Request(life.Harm, new Harm(goblins[0], 25) { Source = goblins[3] });
        Steps(world, 1);
        Assert.AreEqual("0 1", Panicked(world, goblins));
        Assert.IsTrue(GameStatuses.Has(world.View, goblins[1], new("panicked"), goblins[3]));
    }

    [TestMethod]
    public void APanicGoesThroughALargeGroupStepByStep()
    {
        (World world, Life life, EntityId[] goblins) = StartGoblins(static json => json.Replace("\"add\": 15", "\"add\": 60", StringComparison.Ordinal), [.. Enumerable.Range(0, 40).Select(static index => index * 8f)]);
        world.Request(life.Harm, new Harm(goblins[0], 25) { Source = goblins[^1] });
        for (int step = 0; step < 10; step++)
        {
            world.Step();
        }
        Assert.IsInRange(2, 20, Panicked(world, goblins).Split(' ').Length);
        Steps(world, 4);
        Assert.HasCount(40, Panicked(world, goblins).Split(' '));
    }

    private static (World World, Life Life, EntityId[] Goblins) StartGoblins(Func<string, string> change, params float[] places)
    {
        IReadOnlyList<ContentProblem> problems = Load("A goblin who panics", out RuleSchema? schema, out _, out EntityDefinitions entities, out _, out Life life, change);
        Assert.IsEmpty(problems, string.Join('\n', problems));
        World world = new(schema!, ticksPerSecond: 20, seed: 1) { ThrowsOnRuleError = true };
        EntityId[] goblins = [.. (places.Length > 0 ? places : [0, 6, 30, 60]).Select(Create)];
        Steps(world, 1);
        return (world, life, goblins);

        EntityId Create(float x) => world.Create(entities.Make(new DefinitionId("goblin"), new NavigationPlace(new Vector3(x, 0, 0))));
    }

    private static string Panicked(World world, EntityId[] goblins) =>
        string.Join(' ', Enumerable.Range(0, goblins.Length).Where(index => GameStatuses.Has(world.View, goblins[index], new("panicked"))));

    private static void Steps(World world, int seconds)
    {
        for (int step = 0; step < seconds * 20; step++)
        {
            world.Step();
        }
    }

    [TestMethod]
    public void AStatusIsAskedForByWhoGaveIt()
    {
        IReadOnlyList<ContentProblem> problems = Load(
            "A taunt", out RuleSchema? schema, out Abilities abilities, out EntityDefinitions entities, out _,
            static json => json.Replace("\"needs\": [", "\"needs\": [{ \"if\": \"not target.has_status_from(taunted, user)\", \"reason\": \"taunted_already\" }, ", StringComparison.Ordinal).Replace("\"cooldown\": { \"seconds\": 8 },", "", StringComparison.Ordinal));
        Assert.IsEmpty(problems, string.Join('\n', problems));
        World world = new(schema!, ticksPerSecond: 20, seed: 1) { ThrowsOnRuleError = true };
        EntityId[] all = [.. Enumerable.Range(0, 3).Select(x => world.Create(entities.Make(new DefinitionId("brute"), new NavigationPlace(new Vector3(x, 0, 0)))))];
        AbilityDefinition taunt = abilities.Find(new("taunt"))!;
        world.Step();
        Assert.IsNull(abilities.Use(world, all[0], taunt, new(all[2]), isOnce: true));
        for (int step = 0; step < 10; step++)
        {
            world.Step();
        }

        Assert.IsNotNull(abilities.Check(world.View, all[0], taunt, new(all[2])));
        Assert.IsNull(abilities.Check(world.View, all[1], taunt, new(all[2])));
        EntityId chief = world.Create(entities.Make(new DefinitionId("chief"), new NavigationPlace(new Vector3(3, 0, 0))));
        world.Step();
        Assert.Contains("has_mark(boss)", abilities.Check(world.View, all[1], taunt, new(chief))!.Reason);
    }

    [TestMethod]
    [DataRow("\"at\": 100", "\"at\": 20", "above that of the stage before")]
    [DataRow("\"until\": 5", "\"until\": 30", "below 'at'")]
    [DataRow("\"at\": 30", "\"at\": \"source.life_share\"", "A limit reads only the owner")]
    [DataRow("enemies_known > 0 ?", "harm.life_lost > 1 ?", "Only 'harmed' has a harm")]
    [DataRow("enemies_known > 0 ?", "attack_room > 1 ?", "cannot read 'attack_room'")]
    [DataRow("enemies_known > 0 ?", "distance(friend, user) > 1 ?", "have a 'friend' to read")]
    [DataRow("\"on\": \"noticed\"", "\"on\": \"noticed\", \"if\": \"friend.life_share < 1\"", "have a 'friend' to read")]
    [DataRow("\"on\": \"noticed\"", "\"on\": \"noticed\", \"who\": \"leader\"", "'who' counts only")]
    [DataRow("\"on\": \"noticed\"", "\"on\": \"friendMood\"", "needs the 'mood'")]
    [DataRow("\"on\": \"noticed\", \"to\": 30", "\"on\": \"noticed\", \"to\": 30, \"add\": 1", "either 'add' or 'to'")]
    [DataRow("\"on\": \"noticed\"", "\"on\": \"noticed\", \"kinds\": [\"ai:sight\"]", "only for 'threat'")]
    [DataRow("\"on\": \"noticed\"", "\"on\": \"noticed\", \"diminishesBy\": 0.5", "with 'diminishes'")]
    [DataRow(", \"status\": \"suspicious\"", "", "a 'status', 'do' or both")]
    [DataRow("\"until\": 5, \"status\": \"suspicious\"", "\"until\": 5, \"do\": [{ \"command\": \"change_mood\", \"who\": \"user\", \"mood\": \"suspicion\" }]", "needs 'add' or 'to'")]
    [DataRow("\"until\": 5, \"status\": \"suspicious\"", "\"until\": 5, \"do\": [{ \"command\": \"change_mood\", \"who\": \"target\", \"mood\": \"suspicion\", \"add\": 1 }]", "There is no 'target' here")]
    public void AMoodThatCannotWorkIsAMistake(string right, string wrong, string expected)
    {
        IReadOnlyList<ContentProblem> problems = Load("A guard who grows suspicious", out _, out _, out _, out _, json => json.Replace(right, wrong, StringComparison.Ordinal));
        Assert.Contains(expected, string.Join('\n', problems));
    }

    private static IReadOnlyList<ContentProblem> Load(string title, out RuleSchema? schema, out Abilities abilities, out EntityDefinitions entities) =>
        Load(title, out schema, out abilities, out entities, out _, static json => json);

    private static IReadOnlyList<ContentProblem> Load(
        string title, out RuleSchema? schema, out Abilities abilities, out EntityDefinitions entities, out GameAttributes attributes, Func<string, string> change) =>
        Load(title, out schema, out abilities, out entities, out attributes, out _, change);

    private static IReadOnlyList<ContentProblem> Load(
        string title, out RuleSchema? schema, out Abilities abilities, out EntityDefinitions entities, out GameAttributes attributes, out Life life, Func<string, string> change)
    {
        MemoryContentFiles files = new() { ["entities/none.json"] = "[]", ["triggers/none.json"] = "[]", ["quests/none.json"] = "[]", ["levels/none.json"] = "[]", ["items/hands.json"] = """{ "hands": "hand", "fallback": "bare" }""" };
        foreach ((string path, string json) in Answers[title])
        {
            files[path] = change(json);
        }
        if (!Answers[title].Exists(static file => file.Path.StartsWith("attributes/", StringComparison.Ordinal)))
        {
            files["attributes/needed.json"] = """[{ "id": "max_life", "is": 100 }, { "id": "level", "is": 1 }]""";
        }
        GameSetup setup = new(files);
        RuleSchemaBuilder rules = setup.Rules;
        attributes = setup.AddAttributes();
        HarmKinds kinds = setup.AddHarmKinds();
        life = rules.AddLife(attributes.AsValue<FullLife>("max_life", static question => question.Of), steps: setup.AddBlowSteps(), kinds: kinds);
        setup.AddLifeEffects(life);
        setup.AddFallHarm(life);
        setup.AddHarmBonuses(life);
        setup.AddHolds(rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true }));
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
            AgentTypes = [],
        });
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        rules.AddVolumes(new VolumeOptions());
        rules.AddControl();
        rules.AddGroups(new GroupOptions());
        setup.AddStances();
        GameStatuses statuses = setup.AddStatuses();
        setup.AddHiding(movement);
        setup.AddOrderCommands(orders);
        rules.AddItems(new ItemOptions());
        setup.AddClocks();
        setup.AddAmounts();
        setup.AddSlowTime();
        WorldClock clock = setup.AddWorldClock(new ClockOptions { Parts = [new("day", 6), new("night", 21)] });
        entities = setup.AddEntities(new EntityOptions());
        setup.AddBelonging(entities);
        setup.AddRoster();
        setup.AddStores();
        setup.AddEquipment(entities);
        setup.AddHands(entities);
        Levels levels = setup.AddLevels(entities);
        Spawners spawners = setup.AddSpawners(new SpawnerOptions { Entities = entities });
        setup.AddUsables(new UsableOptions { Mechanisms = setup.AddMechanisms(), Movement = movement, Orders = orders });
        abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = life,
            Orders = orders,
            Entities = entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
            TargetKinds = new Dictionary<string, Func<WorldView, EntityId, EntityId, bool>> { ["enemy"] = static (_, _, _) => true, ["friend"] = static (_, _, _) => true, ["thing"] = static (_, _, _) => true },
            Amounts = new Dictionary<string, Amount> { ["life"] = life },
        });
        setup.AddEarning(attributes, new EarningOptions { Life = life, Abilities = abilities, Entities = entities });
        Awareness awareness = rules.AddAwareness(new AwarenessOptions { Life = life, CanNotice = static (_, _, _) => true });
        rules.AddKnowsStarter(spawners, awareness);
        Brains brains = setup.AddBrain(new BrainOptions { Life = life, Awareness = awareness, Orders = orders, IsHostile = static (_, _, _) => true, Abilities = abilities, Warnings = BrainWarnings.Shots | BrainWarnings.Blows });
        setup.AddMoods(brains, statuses);
        setup.AddRoutines(brains, new RoutineOptions { Clock = clock, Levels = levels, MayBeSeen = static (_, _) => true });
        setup.AddTriggers(new TriggerOptions
        {
            Levels = levels,
            Clock = clock,
            Kinds = new Dictionary<string, Func<WorldView, EntityId, bool>> { ["party"] = static (_, _) => true },
        });
        setup.Content.AddVariant<QuestReward, Gold>("gold");
        setup.AddQuests(new QuestOptions { Roles = [new QuestRole("party", static _ => default)], GiveRewards = static (_, _, _) => { } });
        return setup.TryBuild(out schema, out IReadOnlyList<ContentProblem> problems) ? [] : problems;
    }

    private static Dictionary<string, List<(string Path, string Json)>> ReadPages(params string[][] groups)
    {
        DirectoryInfo root = new(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "Ore.slnx")))
        {
            root = root.Parent ?? throw new InvalidOperationException("Ore.slnx was not found above the tests.");
        }
        Dictionary<string, List<(string Path, string Json)>> answers = [];
        foreach (string[] names in groups)
        {
            string page = string.Join('\n', names.Select(name => File.ReadAllText(Path.Combine(root.FullName, "docs", "content", name))));
            List<(string Path, string Json)> shared = [];
            List<(string Path, string Json)> files = [];
            HashSet<string> titles = [];
            int found = 0;
            foreach (Match match in TitleOrFile().Matches(page))
            {
                if (match.Groups["title"].Success)
                {
                    string title = match.Groups["title"].Value;
                    if (answers.TryGetValue(title, out List<(string Path, string Json)>? other) && other.Count > 0)
                    {
                        throw new InvalidOperationException($"Two answers have the title '{title}'.");
                    }
                    files = title == Shared ? shared : answers[title] = [];
                    titles.Add(title);
                }
                else
                {
                    files.Add((match.Groups["path"].Value, match.Groups["json"].Value));
                    found++;
                }
            }
            if (found != page.Split("```json").Length - 1)
            {
                throw new InvalidOperationException($"A block of JSON on {string.Join(", ", names)} has no path in front of it.");
            }
            foreach (List<(string Path, string Json)> answer in answers.Where(answer => titles.Contains(answer.Key) && answer.Value.Count > 0).Select(static answer => answer.Value))
            {
                answer.InsertRange(0, shared);
            }
        }
        return answers;
    }
}

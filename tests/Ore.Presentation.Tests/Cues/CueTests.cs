// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Presentation.Cues;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Presentation.Tests.Cues;

[TestClass]
public sealed class CueTests
{
    private const string Definitions = """
        [
          { "id": "spell_charge", "on": "ability.started", "of": "spell", "clip": "cast", "sound": "charge" },
          { "id": "fireball", "on": "ability.started", "of": "fireball", "effect": { "what": "sparks", "at": "hand", "stops": "fades" } },
          { "id": "frost", "on": "ability.started", "of": "frost", "sound": null, "effect": "snow" },
          { "id": "anything", "on": "ability.started", "sound": "whoosh" },
          { "id": "harmed", "on": "harmed", "clip": "flinch", "sound": "grunt" },
          { "id": "steel_on_wood", "on": "harmed", "by": "slashing", "against": "wood", "sound": "chop" },
          { "id": "burning", "while": "rule:burning", "effect": "flames" },
          { "id": "chilled", "while": "rule:chilled", "sound": "wind" }
        ]
        """;

    [TestMethod]
    public void EachChannelComesFromTheClosestCueThatNamesItAndNullSilencesOne()
    {
        Ore.Presentation.Cues.Cues cues = Read(Definitions, new SpellMarks());
        EntityId who = default;

        CueChoice fireball = cues.Choose(new CueMoment("ability.started", who, Of: new("fireball")));
        CueChoice frost = cues.Choose(new CueMoment("ability.started", who, Of: new("frost")));
        CueChoice other = cues.Choose(new CueMoment("ability.started", who, Of: new("jab")));
        CueChoice steelOnWood = cues.Choose(new CueMoment("harmed", who, By: new("slashing"), Against: new("wood")));
        CueChoice steelOnStone = cues.Choose(new CueMoment("harmed", who, By: new("slashing"), Against: new("stone")));

        Assert.AreEqual("cast", fireball.Clip?.Name);
        Assert.AreEqual("charge", fireball.Sound?.Name);
        Assert.AreEqual(new CueChannel("sparks", "hand", CueEnd.Fades), fireball.Effect);
        Assert.IsTrue(frost.Sound?.IsSilence);
        Assert.AreEqual("snow", frost.Effect?.Name);
        Assert.AreEqual("whoosh", other.Sound?.Name);
        Assert.IsNull(other.Clip);
        Assert.AreEqual("chop", steelOnWood.Sound?.Name);
        Assert.AreEqual("flinch", steelOnWood.Clip?.Name);
        Assert.AreEqual("grunt", steelOnStone.Sound?.Name);
        Assert.AreEqual(default, cues.Choose(new CueMoment("nothing", who)));
    }

    [TestMethod]
    public void AMarkOnlyFitsWhatHasIt()
    {
        Ore.Presentation.Cues.Cues cues = Read(Definitions);

        CueChoice fireball = cues.Choose(new CueMoment("ability.started", default, Of: new("fireball")));

        Assert.IsNull(fireball.Clip);
        Assert.AreEqual("whoosh", fireball.Sound?.Name);
    }

    [TestMethod]
    public void OfCuesThatFitEquallyCloseTheFirstIdWins()
    {
        Ore.Presentation.Cues.Cues cues = Read("""
            [
              { "id": "a", "on": "harmed", "sound": "one" },
              { "id": "b", "on": "harmed", "sound": "two", "clip": "flinch" }
            ]
            """);

        Assert.AreEqual("one", cues.Choose(new CueMoment("harmed", default)).Sound?.Name);
    }

    [TestMethod]
    public void ANameAloneKeepsWhereAndHowAnInheritedChannelEnds()
    {
        Ore.Presentation.Cues.Cues cues = Read("""
            [{ "id": "torch", "on": "lit", "effect": { "what": "flames", "at": "hand", "stops": "fades" } }, { "id": "blue", "inherits": "torch", "of": "blue", "effect": "blue_flames" }]
            """, new SpellMarks());
        Assert.AreEqual(new CueChannel("blue_flames", "hand", CueEnd.Fades), cues.Choose(new CueMoment("lit", default, Of: new("blue"))).Effect);
    }

    [TestMethod]
    public void NullSilencesAnInheritedChannel()
    {
        Ore.Presentation.Cues.Cues cues = Read("""
            [
              { "id": "spell", "on": "ability.started", "sound": "charge", "clip": "cast" },
              { "id": "quiet", "inherits": "spell", "of": "frost", "sound": null },
              { "id": "quieter", "inherits": "quiet", "of": "fog" }
            ]
            """);

        foreach (string ability in (string[])["frost", "fog"])
        {
            CueChoice choice = cues.Choose(new CueMoment("ability.started", default, Of: new(ability)));
            Assert.AreEqual((null, "cast"), (choice.Sound?.Name, choice.Clip?.Name));
        }
    }

    [TestMethod]
    public void ACueNeedsOneOfOnAndWhileAndAChannel()
    {
        ContentCatalog catalog = new(new MemoryContentFiles { ["cues/all.json"] = """[{ "id": "both", "on": "died", "while": "rule:x", "sound": "a" }, { "id": "empty", "on": "died" }]""" });
        catalog.AddDefinitions<CueDefinition>("cues", check: CueDefinition.Check);

        IReadOnlyList<ContentProblem> problems = catalog.Load();

        Assert.HasCount(2, problems);
    }

    [TestMethod]
    [DataRow("on", "dies", "'dies'")]
    [DataRow("on", "died", null)]
    [DataRow("on", "opened", null)]
    [DataRow("while", "rule:y", "'rule:y'")]
    [DataRow("while", "status:venom", null)]
    [DataRow("while", "status:poison", null)]
    [DataRow("while", "status:other", "'status:other'")]
    [DataRow("while", "status:", "'status:'")]
    public void NameOfAMomentOrOfWhatLastsThatNobodyGivesIsAProblem(string member, string name, string? message)
    {
        GameSetup setup = new(new MemoryContentFiles { ["cues/all.json"] = $$"""[{ "id": "x", "{{member}}": "{{name}}", "sound": "a" }]""", ["statuses/all.json"] = """[{ "id": "venom", "kind": "poison" }]""" });
        setup.AddStatuses();
        setup.AddCues(moments: new HashSet<string> { "opened" }, lasting: new HashSet<string> { "rule:x" });

        bool isBuilt = setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems);

        Assert.AreEqual(message is null, isBuilt);
        if (message is not null)
        {
            Assert.Contains(message, Assert.ContainsSingle(problems).Message);
        }
    }

    [TestMethod]
    public void AStatusHoldsByItsIdAndByItsKind()
    {
        GameSetup setup = new(new MemoryContentFiles { ["statuses/all.json"] = """[{ "id": "venom", "kind": "poison" }]""" });
        GameStatuses statuses = setup.AddStatuses();
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out _));
        World world = new(schema, ticksPerSecond: 10, seed: 1);
        EntityId who = world.Create(new NewEntity());
        world.Attach(who, new ActiveStatus(new DefinitionReference<StatusDefinition>(statuses[new("venom")])));
        world.Step();
        List<string> names = [];

        new StatusCueSource().Collect(world.View, who, names);

        Assert.AreSequenceEqual(["status:venom", "status:poison"], names);
    }

    [TestMethod]
    public void WhatLastsFollowsTheStateAndEndsWithItsOwnerAndWithALoadedWorld()
    {
        Ore.Presentation.Cues.Cues cues = Read(Definitions);
        List<EntityId> people = Create(2);
        EntityId first = people[0], second = people[1];
        Holds holds = new();
        Log log = new(people);
        LastingCues lasting = new(cues, [holds], log);
        holds.Names[first] = ["rule:burning", "rule:unknown"];
        holds.Names[second] = ["rule:burning", "rule:chilled"];

        lasting.Update(default!, [first, second]);
        lasting.Update(default!, [first, second]);
        holds.Names[second] = ["rule:chilled"];
        lasting.Update(default!, [first, second]);
        lasting.Update(default!, [second]);
        lasting.Reset();
        lasting.Update(default!, [second]);

        Assert.AreSequenceEqual(
            [
                "began burning 1", "began burning 2", "began chilled 2",
                "ended burning 2",
                "ended burning 1",
                "ended chilled 2",
                "began chilled 2",
            ],
            log.Lines);
        Assert.AreEqual(1, lasting.Count);
    }

    [TestMethod]
    public void WhoseRulesHaveNotChangedIsNotAskedAgainAndARuleThatSleepsOrWakesIsAChange()
    {
        RuleSchemaBuilder rules = new();
        rules.AddRule("mirror", 1, new MirrorRule());
        World world = new(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        EntityId who = world.Create(new NewEntity { Body = new CylinderShape(0.3f, 1.8f), Place = new NavigationPlace(default) });
        Log log = new([who]);
        Counted source = new(new RuleCueSource());
        LastingCues lasting = new(Read("""[{ "id": "shine", "while": "rule:mirror", "effect": "glow" }]"""), [source], log);
        Update(steps: 3);
        Assert.AreEqual(1, source.Asked);

        world.Attach(who, new Mirror());
        Update(steps: 3);
        Assert.AreEqual(2, source.Asked);
        Assert.AreSequenceEqual(["began shine 1"], log.Lines);

        world.Leave(who);
        Update(steps: 1);
        world.Return(who);
        Update(steps: 1);
        Assert.AreSequenceEqual(["began shine 1", "ended shine 1", "began shine 1"], log.Lines);

        void Update(int steps)
        {
            for (int step = 0; step < steps; step++)
            {
                world.Step();
                lasting.Update(world.View, [who]);
            }
        }
    }

    private sealed class Counted(ICueSource source) : ICueSource
    {
        public int Asked { get; private set; }

        public ChangeAspect? GetAspect(WorldView view) => source.GetAspect(view);

        public void Collect(WorldView view, EntityId who, List<string> names)
        {
            Asked++;
            source.Collect(view, who, names);
        }
    }

    private sealed record Mirror : RuleParameters;

    private sealed class MirrorRule : Rule<Mirror>, IDeflectProjectiles
    {
        public ProjectileDeflection? Deflect(RuleAnswer rule, in ArrivingProjectile arriving) => ProjectileDeflection.Vanish();
    }

    [TestMethod]
    public void AShotThatIsTurnedAwayIsOneMomentWhereItWas()
    {
        RuleSchemaBuilder rules = new();
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddRule("mirror", 1, new MirrorRule());
        World world = new(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
        EntityId shooter = world.Create(new NewEntity { Body = new CylinderShape(0.3f, 1.8f), Place = new NavigationPlace(default) });
        EntityId turner = world.Create(new NewEntity { Body = new CylinderShape(0.3f, 1.8f), Place = new NavigationPlace(new Vector3(5, 0, 0)), Rules = [new Mirror()] });
        world.Create(new NewEntity { Projectile = new Projectile(new(0, 1, 0), new(40, 0, 0), seconds: 1) { Shooter = shooter } });
        List<CueMoment> played = [];
        using CueEvents events = new(Read("""[{ "id": "clang", "on": "deflected", "against": "shield", "sound": "clang" }]"""),
            static _ => null, (_, who) => who == turner ? new("shield") : default, (moment, _) => played.Add(moment));
        events.Attach(world);
        for (int step = 0; step < 3; step++)
        {
            world.Step();
            world.Events.Deliver();
        }

        CueMoment moment = Assert.ContainsSingle(played);
        Assert.AreEqual(turner, moment.Who);
        Assert.AreEqual(4.7f, moment.Place!.Value.X, 1e-3f);
    }

    [TestMethod]
    public void ASoundVariesWithinItsRangeAndTheSameWhenItIsPlayedAgain()
    {
        List<CueChannel> first = Play();

        Assert.AreSequenceEqual(first, Play());
        Assert.HasCount(40, first.Select(static one => one.Volume).Distinct());
        Assert.IsTrue(first.All(static one => one.Volume is >= 0.5f and <= 1 && one.Pitch is >= 2 and <= 3));
        Assert.IsTrue(first.Any(static one => one.Volume < 0.6f) && first.Any(static one => one.Volume > 0.9f));

        static List<CueChannel> Play()
        {
            RuleSchemaBuilder rules = new();
            TellOperation<SoundPlayed> sounds = new(static sound => sound.At);
            rules.AddOperation("sounds", sounds);
            World world = new(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1);
            SoundPlayed sound = new(world.Entity, "tick", null) { Volume = new(0.5f, 1), Pitch = new(2, 3) };
            List<CueChannel> played = [];
            using CueEvents events = new(new([]), static _ => null, static (_, _) => default, (_, choice) => played.Add(choice.Sound!));
            events.Attach(world);
            for (int step = 0; step < 20; step++)
            {
                world.Request(sounds, sound);
                world.Request(sounds, sound);
                world.Step();
                world.Events.Deliver();
            }
            return played;
        }
    }

    [TestMethod]
    public void AShotThatBouncesIsOneMomentWhereItWasAlsoIfSomebodyIsItsTarget()
    {
        using BepuSolidGround ground = new();
        ground.Add(1, [new(-10, 0, -10), new(10, 0, -10), new(10, 0, 10), new(-10, 0, 10)], [0, 2, 1, 0, 3, 2], Vector3.Zero, Quaternion.Identity);
        RuleSchemaBuilder rules = new();
        rules.AddProjectiles(new ProjectileOptions());
        World world = new(rules.Build(new ContentReader()), ticksPerSecond: 10, seed: 1, physics: new(ground));
        EntityId target = world.Create(new NewEntity { Body = new CylinderShape(0.3f, 1.8f), Place = new NavigationPlace(new Vector3(8, 0, 0)) });
        EntityId globe = world.Create(new NewEntity { Projectile = new Projectile(new(0, 1, 0), new(0, -8, 0), seconds: 1) { Target = target, Bounces = new(1) } });
        List<CueMoment> played = [];
        using CueEvents events = new(Read("""[{ "id": "thud", "on": "bounced", "of": "globe", "sound": "thud" }]"""),
            static _ => null, (_, who) => who == globe ? new("globe") : default, (moment, _) => played.Add(moment));
        events.Attach(world);
        for (int step = 0; step < 4; step++)
        {
            world.Step();
            world.Events.Deliver();
        }

        CueMoment moment = Assert.ContainsSingle(played);
        Assert.AreEqual(globe, moment.Who);
        Assert.AreEqual(0, moment.Place!.Value.Y, 1e-3f);
    }

    [TestMethod]
    [DoNotParallelize]
    public void ComparingCuesOfOneHundredShownBodiesRuns()
    {
        Ore.Presentation.Cues.Cues cues = Read(Definitions);
        List<EntityId> shown = Create(100);
        Holds holds = new();
        foreach (EntityId who in shown)
        {
            holds.Names[who] = ["rule:burning", "rule:chilled", "rule:other"];
        }
        LastingCues lasting = new(cues, [holds], new Log(shown));
        for (int step = 0; step < 200; step++)
        {
            lasting.Update(default!, shown);
        }
        Allocations.Settle();
        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
        long allocated = GC.GetAllocatedBytesForCurrentThread();

        for (int step = 0; step < 1000; step++)
        {
            lasting.Update(default!, shown);
        }

        double milliseconds = watch.Elapsed.TotalMilliseconds / 1000;
        Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - allocated);
        Console.WriteLine($"{milliseconds:0.000} ms a step");
    }

    [TestMethod]
    [DoNotParallelize]
    public void MarksAndFamiliesComeFromTheContent()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["abilities/all.json"] = """
                [{ "id": "fireball", "targets": "self", "marks": ["fire", "spell"],
                   "do": [{ "strike": { "harm": [{ "kind": "slashing", "least": 1 }] } }] }]
                """,
            ["entities/all.json"] = """[{ "id": "treant", "marks": ["wood"] }]""",
            ["harm/all.json"] = """[{ "id": "physical" }, { "id": "edged", "of": "physical" }, { "id": "slashing", "of": "edged" }]""",
        });
        RuleSchemaBuilder rules = setup.Rules;
        rules.AddVolumes(new VolumeOptions());
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddItems(new ItemOptions());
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
        setup.AddClocks();
        EntityDefinitions entities = setup.AddEntities();
        HarmKinds harm = setup.AddHarmKinds();
        Abilities abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = rules.AddLife(new Hundred(), kinds: harm),
            Orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } }),
            Entities = entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
        });
        Assert.IsTrue(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        ContentCueKinds kinds = new(entities, abilities, harm);

        Assert.AreEqual("fireball fire spell", Chain("fireball"));
        Assert.AreEqual("treant wood", Chain("treant"));
        Assert.AreEqual("slashing edged physical", Chain("slashing"));
        Assert.AreEqual("unknown", Chain("unknown"));
        List<DefinitionId> again = new(capacity: 8);
        DefinitionId fireball = new("fireball");
        Assert.AreEqual(0, Allocations.WhenWarm(() =>
        {
            again.Clear();
            kinds.AddChain(fireball, again);
        }));

        string Chain(string id)
        {
            List<DefinitionId> chain = [];
            kinds.AddChain(new DefinitionId(id), chain);
            return string.Join(' ', chain);
        }
    }

    private sealed class Hundred : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private static Ore.Presentation.Cues.Cues Read(string text, ICueKinds? kinds = null)
    {
        ContentCatalog catalog = new(new MemoryContentFiles { ["cues/all.json"] = text });
        DefinitionCatalog<CueDefinition> definitions = catalog.AddDefinitions<CueDefinition>("cues", check: CueDefinition.Check);
        Assert.IsEmpty(catalog.Load());
        return new Ore.Presentation.Cues.Cues(definitions.All, kinds);
    }

    private sealed class SpellMarks : ICueKinds
    {
        public void AddChain(DefinitionId id, List<DefinitionId> chain)
        {
            chain.Add(id);
            if (id.Value is "fireball" or "frost" or "bolt")
            {
                chain.Add(new DefinitionId("spell"));
            }
        }
    }

    private sealed class Holds : ICueSource
    {
        public Dictionary<EntityId, string[]> Names { get; } = [];

        public void Collect(WorldView view, EntityId who, List<string> names) => names.AddRange(Names[who]);
    }

    private sealed class Log(List<EntityId> people) : ILastingListener
    {
        public List<string> Lines { get; } = [];

        public void Began(EntityId who, CueDefinition cue) => Lines.Add($"began {cue.Id} {people.IndexOf(who) + 1}");

        public void Ended(EntityId who, CueDefinition cue) => Lines.Add($"ended {cue.Id} {people.IndexOf(who) + 1}");
    }

    private static List<EntityId> Create(int count)
    {
        World world = new(new RuleSchemaBuilder().Build(new ContentReader()), 20, seed: 1);
        return [.. Enumerable.Range(0, count).Select(_ => world.Create(new NewEntity()))];
    }
}

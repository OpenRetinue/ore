// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Simulation.Actors;
using Ore.Simulation.Amounts;
using Ore.Simulation.Attributes;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Parties;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Saves;
using Ore.Simulation.Setup;
using Ore.Simulation.Spawning;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Parties;

[TestClass]
public sealed class RosterTests : IDisposable
{
    private static readonly Vector3 InHall = new(4, 0, 4);
    private static readonly Vector3 FarInHall = new(0.5f, 0, 4);
    private static readonly Vector3 FarInField = new(60, 0, 4);

    private readonly List<string> _told = [];
    private readonly GameSetup _setup;
    private readonly Life _life;
    private readonly Roster _roster;
    private readonly EntityDefinitions _entities;
    private readonly RuleSchema _schema;
    private readonly Func<World, WorldRegions> _regionsOf;
    private World _world = null!;
    private WorldRegions _regions = null!;
    private EntityId _party;
    private bool _isRefused;
    private bool _failsFullLife;

    public RosterTests()
    {
        _setup = new(new MemoryContentFiles
        {
            ["facts/all.json"] = """[{ "id": "more_places", "type": "number", "of": "actor" }, { "id": "is_hero", "type": "flag", "of": "actor" }, { "id": "angry", "type": "flag", "of": "actor", "resetsOnLoad": true }]""",
            ["pieces/west.json"] = """[{ "id": "hall", "min": [0, 0, 0], "max": [16, 6, 8], "links": [{ "to": "field", "at": [16, 0, 4] }] }]""",
            ["pieces/east.json"] = """[{ "id": "field", "min": [16, 0, 0], "max": [64, 6, 8] }]""",
            ["levels/east.json"] = """[{ "id": "wolf_2", "what": "person", "at": [60, 0, 6] }]""",
            ["levels/west.json"] = """
                [{ "id": "hero", "what": "leader", "at": [4, 0, 4] }, { "id": "korva", "what": "person", "at": [2, 0, 2] }, { "id": "ben", "what": "person", "at": [6, 0, 2] }, { "id": "blade", "what": "coin", "at": [2, 0, 6] },
                 { "id": "nest", "volume": { "shape": { "kind": "box", "size": [1, 1, 1], "facing": 0 } }, "at": [8, 0, 6], "rules": { "spawner": { "rule": "entities:spawner", "what": "wolf", "alive": 1 } } }]
                """,
            ["attributes/all.json"] = """[{ "id": "strength", "is": 10 }, { "id": "broken", "is": "1 / (strength - strength)" }]""",
            ["amounts/all.json"] = """[{ "id": "mana", "most": "2 * strength", "starts": 5 }]""",
            ["entities/all.json"] = """
                [{ "id": "person", "body": { "radius": 0.4, "height": 1.8 }, "attributes": { "strength": 12 }, "amounts": ["mana"], "holds": [{ "item": "coin" }] }, { "id": "wolf", "body": { "radius": 0.4, "height": 1 } }, { "id": "coin", "isItem": true },
                 { "id": "leader", "inherits": "person", "facts": { "is_hero": true } },
                 { "id": "party", "isGroup": true, "rules": { "roster": { "rule": "roster:limits", "limit": "2 + owner.more_places", "reserve": 2, "stays": "owner.is_hero or (in_reserve(ben) and in_party(korva))" } } }]
                """,
        });
        RuleSchemaBuilder rules = _setup.Rules;
        _setup.Facts.AddRole("speaker");
        rules.AddVolumes(new VolumeOptions());
        rules.AddItems(new ItemOptions());
        rules.AddRule("test:talk", 1, new TalkRule(this, rules.AddClaim("test:talks", new ClaimOptions { HoldsTarget = true })));
        _life = rules.AddLife(new Hundred(this));
        rules.AddGroups(new GroupOptions());
        RegionMap map = _setup.AddPieces();
        _roster = _setup.AddRoster(new RosterOptions { RejoinWithin = 1, Needs = (_, _) => _isRefused ? new Refusal("they fight") { Kind = new("test:fight") } : null });
        _entities = _setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
        _setup.AddAttributes();
        _setup.AddAmounts();
        _setup.AddClocks();
        _setup.AddSpawners(new SpawnerOptions { Entities = _entities });
        Levels levels = _setup.AddLevels(_entities);
        Assert.IsTrue(_setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join("\n", problems));
        _schema = schema;
        _regionsOf = world => new WorldRegions(world, map, levels, new RegionOptions
        {
            Awake = ReachShape.Round(12),
            Regions = new(ReachShape.Round(10), ReachShape.Round(15), KeptSeconds: 2, RecheckDistance: 0.5f),
            Away = static (_, _) => new DepartureDelay(1),
        });
        UseWorld(new World(schema, ticksPerSecond: 10, seed: 1));
        _regions.SetSource("party", InHall);
        Run(5);
        _party = _world.Create(_entities.Make(new DefinitionId("party")));
        _world.Attach(Find("hero"), new Member(_party));
        Run(1);
    }

    private sealed class Hundred(RosterTests test) : Value<FullLife>
    {
        private readonly RosterTests _test = test;

        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => _test._failsFullLife ? throw new NotSupportedException("How much life?") : 100;
    }

    /// <summary>Holds its owner, who is the speaker, and gives a command as it begins.</summary>
    private sealed record Talk(string Line) : RuleParameters;

    private sealed class TalkRule(RosterTests test, ConditionKind holds) : Rule<Talk>, IReactTo<Attached>, ICommandGiver
    {
        private readonly RosterTests _test = test;
        private readonly ConditionKind _holds = holds;

        protected internal override IEnumerable<Claim> GetClaims(Talk parameters, EntityId owner) => [_holds.On(owner)];

        public void React(RuleContext rule, in Attached happened)
        {
            string[] words = Parameters(rule).Line.Split(' ');
            Assert.IsTrue(_test._setup.Commands.TryRead(words[0], words[1..], out PreparedCommand? command, out string? problem), problem);
            command.Start(rule, new FactScope(_test._setup.Facts, rule.World, ("speaker", rule.Owner)), this);
        }

        public void Follow<TOutcome>(Request<TOutcome> request)
            where TOutcome : struct => request.IfRefused((_, why) => _test._told.Add(why.Kind.Value));

        public void FollowRule(RuleContext rule, in Attach attach) => throw new NotSupportedException();
    }

    [TestMethod]
    public void OnlyAsManyJoinAsTheLimitOfTheGroupSays()
    {
        Assert.AreEqual(2, _roster.GetLimit(_world.View, _party));
        _world.Request(_roster.Recruit, new Recruit(_party, Find("korva")));
        _world.Request(_roster.Recruit, new Recruit(_party, Find("ben")));
        Run(1);
        Assert.AreEqual("hero korva", Members());
        Assert.AreEqual("roster:full", _world.View.Check(_roster.Recruit, new Recruit(_party, Find("ben")))?.Kind.Value);

        _world.SetFact(new SetFact(_setup.Facts["more_places"], 1, _party));
        Run(1);
        Recruit("ben");
        Assert.AreEqual("hero korva ben", Members());
    }

    [TestMethod]
    public void WhoStaysTheLastWhoIsUpAndWhomTheGameRefusesDoNotLeave()
    {
        Assert.AreEqual("roster:stays", WhyNot("hero"));
        Recruit("korva");
        _isRefused = true;
        Assert.AreEqual("test:fight", WhyNot("korva"));
        _isRefused = false;
        Assert.IsNull(WhyNot("korva"));

        _world.Request(_life.Kill, new Kill(Find("hero")));
        Run(1);
        Assert.AreEqual("roster:last", WhyNot("korva"));
        Assert.AreEqual("roster:none", WhyNot("ben"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OneOfTheLastTwoStaysIfBothAreDismissedInOneStep(bool isInTalk)
    {
        _world.SetFact(new SetFact(_setup.Facts["more_places"], 1, _party));
        Run(1);
        Recruit("korva");
        Recruit("ben");
        _world.Request(_life.Kill, new Kill(Find("hero")));
        Run(1);

        string[] both = ["korva", "ben"];
        if (isInTalk)
        {
            EntityId[] talks = [.. both.Select(who => _world.Attach(Find(who), new Talk("dismiss speaker")))];
            Run(2);
            Assert.AreEqual("hero korva ben", Members());
            Array.ForEach(talks, talk => _world.End(talk));
        }
        else
        {
            Array.ForEach(both, who => _world.Request(_roster.Dismiss, new Dismiss(_party, Find(who))));
        }
        Run(3);

        Assert.AreEqual("hero ben", Members());
        Assert.IsFalse(Roster.TryGetLeaving(_world.View, Find("ben"), out _));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WhoIsDismissedInATalkLeavesAtItsEndUnlessTheyAreTakenBack(bool isTakenBack)
    {
        Recruit("korva");
        EntityId talk = _world.Attach(Find("korva"), new Talk("dismiss speaker"));
        Run(5);
        Assert.AreEqual("hero korva", Members());
        Assert.IsTrue(Roster.TryGetLeaving(_world.View, Find("korva"), out LeavesTo to));
        Assert.AreEqual(LeavesTo.World, to);
        SaveAndLoad();

        if (isTakenBack)
        {
            Recruit("korva");
        }
        else
        {
            _world.Request(_roster.Dismiss, new Dismiss(_party, Find("korva"), LeavesTo.Home));
        }
        Run(1);
        Assert.AreEqual(!isTakenBack, Roster.TryGetLeaving(_world.View, Find("korva"), out to));

        _world.End(talk);
        Run(1);
        Assert.AreEqual(isTakenBack ? "hero korva" : "hero", Members());
        Assert.AreEqual(isTakenBack ? "" : "left to Home", string.Join(", ", _told));
    }

    [TestMethod]
    [DataRow(false, 40)]
    [DataRow(true, 2)]
    public void WhoLeavesStaysThereOrIsBackInTheirLevelWithWhatTheyHave(bool goesHome, float x)
    {
        Recruit("korva");
        _world.PutBodies([new BodyPlacement(Find("korva"), new NavigationPlace(new(40, 0, 4)))]);
        _world.Create(_entities.Make(new DefinitionId("coin")) with { Item = new NewItem(Find("korva")) });
        Go(FarInField with { X = 40 });
        Assert.IsFalse(_regions.IsLoaded("west"));

        _world.Attach(Find("korva"), new Talk(goesHome ? "dismiss speaker home" : "dismiss speaker"));
        Run(1);
        _world.End(TalkOf("korva"));
        Run(5);
        Assert.AreEqual("hero", Members());
        Assert.AreEqual(!goesHome, _world.View.TryFind(new("korva"), out _));
        SaveAndLoad();

        for (int visit = 0; visit < 2; visit++)
        {
            Go(InHall);
            Assert.AreEqual(goesHome, _world.View.TryFind(new("korva"), out _));
            Go(new(40, 0, 4));
            Assert.AreEqual(!goesHome, _world.View.TryFind(new("korva"), out _));
        }
        Go(goesHome ? InHall : new(40, 0, 4));
        Assert.AreEqual(x, _world.View.GetPlace(Find("korva")).Position.X, 0.1f);
        List<EntityId> held = [];
        _world.View.FindHeld(Find("korva"), held);
        Assert.HasCount(2, held);
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("full")]
    [DataRow("waypoint")]
    public void AMemberWhoSleepsFarAwayIsStillAMember(string save)
    {
        Recruit("korva");
        _world.PutBodies([new BodyPlacement(Find("korva"), new NavigationPlace(new(40, 0, 4)))]);
        Go(new(40, 0, 4));
        Go(FarInHall);
        Assert.IsFalse(_regions.IsLoaded("east"));
        Assert.IsTrue(_world.View.IsAway(Find("korva")));
        Assert.AreEqual("roster:full", _world.View.Check(_roster.Recruit, new Recruit(_party, Find("ben")))?.Kind.Value);

        if (save == "full")
        {
            SaveAndLoad();
        }
        else if (save == "waypoint")
        {
            GoOnIn(TakeWorld().CreateWorld(_schema));
        }
        Assert.AreEqual("hero korva", Members());

        if (save != "waypoint")
        {
            Go(new(40, 0, 4));
            Assert.IsFalse(_world.View.IsAway(Find("korva")));
            Assert.AreEqual("hero korva", Members());
        }
    }

    [TestMethod]
    public void WhoIsDismissedWhileTheySleepIsLetGoAndStaysThere()
    {
        Recruit("korva");
        _world.PutBodies([new BodyPlacement(Find("korva"), new NavigationPlace(new(40, 0, 4)))]);
        Go(FarInHall);

        _world.Request(_roster.Dismiss, new Dismiss(_party, Find("korva")));
        Run(20);
        Assert.AreEqual("hero", Members());
        Assert.IsFalse(_world.View.TryFind(new("korva"), out _));

        Go(new(40, 0, 4));
        Assert.AreEqual(40, _world.View.GetPlace(Find("korva")).Position.X, 0.1f);
        Assert.AreEqual("hero", Members());
    }

    [TestMethod]
    public void ANestFillsUpAgainOnceOneOfItsOwnHasJoined()
    {
        List<EntityId> wolves = FindWolves();
        EntityId wolf = Assert.ContainsSingle(wolves);

        _world.Request(_roster.Recruit, new Recruit(_party, wolf));
        Run(20);

        Assert.IsTrue(_world.View.TryGetGroup(wolf, out EntityId group) && group == _party);
        Assert.HasCount(2, FindWolves());
        Assert.AreEqual("roster:no-home", _world.View.Check(_roster.Dismiss, new Dismiss(_party, wolf, LeavesTo.Home))?.Kind.Value);
    }

    [TestMethod]
    public void WhoeverHasNoNameGetsOneAsTheyJoinAndStaysWhereTheyAreLeft()
    {
        EntityId wolf = Assert.ContainsSingle(FindWolves());
        _world.Request(_roster.Recruit, new Recruit(_party, wolf));
        Run(1);
        Assert.AreEqual("hero wolf_1", Members());

        _world.Request(_roster.Dismiss, new Dismiss(_party, wolf));
        Run(1);
        Vector3 left = _world.View.GetPlace(wolf).Position;
        Go(FarInField);
        Assert.IsFalse(_world.Exists(wolf));
        Go(InHall);
        Assert.AreEqual(left, _world.View.GetPlace(Find("wolf_1")).Position);
    }

    [TestMethod]
    public void NobodyGetsTheNameOfSomebodyWhoIsGoneOrOfAThingOfALevel()
    {
        _world.Request(_roster.Recruit, new Recruit(_party, Assert.ContainsSingle(FindWolves())));
        Run(20);
        _world.Remove(Find("wolf_1"));
        Run(1);
        Assert.IsTrue(WorldRecord.Take(_world, []).CreateWorld(_schema).View.WasNameGiven(new("wolf_1")));
        SaveAndLoad();

        _world.Request(_roster.Recruit, new Recruit(_party, Assert.ContainsSingle(FindWolves())));
        Run(1);
        Assert.AreEqual("hero wolf_3", Members());
    }

    [TestMethod]
    [DataRow("none")]
    [DataRow("full")]
    [DataRow("waypoint")]
    [DataRow("fresh world")]
    public void WhoComesOutOfTheReserveHasAllThatTheyWentWith(string save)
    {
        Recruit("korva");
        _world.MoveItems(new MoveItems([new ItemMove(Find("blade"), default, Find("korva"))]));
        _world.Request(_life.SetLife, new SetLife(Find("korva"), 40));
        _world.SetFact(new SetFact(_setup.Facts["angry"], 1, Find("korva")));
        EntityId talk = _world.Attach(Find("korva"), new Talk("dismiss speaker reserve"));
        Run(2);
        Assert.AreEqual("hero korva", Members());
        _world.End(talk);
        Run(1);
        Assert.AreEqual("hero", Members());
        Assert.AreEqual("korva", InReserve());
        Assert.AreEqual("left to Reserve", string.Join(", ", _told));

        if (save == "full")
        {
            SaveAndLoad();
        }
        else if (save != "none")
        {
            GoOnIn(save == "waypoint" ? TakeWorld().CreateWorld(_schema) : new World(_schema, ticksPerSecond: 10, seed: 1));
        }
        Go(FarInField);
        Go(InHall);
        Assert.IsFalse(_world.View.TryFind(new("korva"), out _));
        ReserveSheet sheet = Assert.ContainsSingle(_roster.GetReserve(_world.View, _party)).Sheet;
        Assert.AreEqual(new SheetAmount(40, 100), sheet.Life);
        Assert.AreEqual(new SheetAmount(5, 24), sheet.Amounts["mana"]);
        Assert.AreEqual(12, Assert.ContainsSingle(sheet.Attributes).Value);
        Assert.AreEqual(RosterPlace.Reserve, _roster.GetPlace(_world.View, _party, new("korva")));

        _world.Attach(Find("hero"), new Talk("rejoin korva speaker"));
        Run(1);
        Assert.AreEqual("hero korva", Members());
        Assert.AreEqual("", InReserve());
        Assert.AreEqual(RosterPlace.Party, _roster.GetPlace(_world.View, _party, new("korva")));
        EntityId korva = Find("korva");
        List<EntityId> held = [];
        _world.View.FindHeld(korva, held);
        Assert.HasCount(2, held);
        Assert.AreEqual(40, _world.View.Get(korva, _life));
        Assert.AreEqual(save is "none" or "full" ? 1 : 0, _world.View.GetFact(_setup.Facts["angry"], korva));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnOlderWorldGivesUpWhomTheReserveHas(bool isSavedAtOnce)
    {
        Recruit("korva");
        _world.Request(_roster.Dismiss, new Dismiss(_party, Find("korva")));
        Run(1);
        Go(FarInField);
        WorldRecord older = TakeWorld();
        Go(InHall);
        _world.Request(_roster.Recruit, new Recruit(_party, Find("korva"), RosterPlace.Reserve));
        Run(1);

        GoOnIn(older.CreateWorld(_schema));
        if (isSavedAtOnce)
        {
            SaveAndLoad();
        }
        Go(InHall);
        Assert.IsFalse(_world.View.TryFind(new("korva"), out _));
        Assert.AreEqual("korva", InReserve());
    }

    [TestMethod]
    public void AnotherWorldPlacesItsOwnOfWhatTheReserveHolds()
    {
        _world.MoveItems(new MoveItems([new ItemMove(Find("blade"), default, Find("korva"))]));
        Run(1);
        _world.Request(_roster.Recruit, new Recruit(_party, Find("korva"), RosterPlace.Reserve));
        Run(1);

        GoOnIn(new World(_schema, ticksPerSecond: 10, seed: 1), isAnotherWorld: true);
        Go(InHall);
        Assert.IsFalse(_world.View.TryFind(new("korva"), out _));
        Rejoin("korva");

        Assert.IsFalse(_world.View.TryGetHolder(Find("blade"), out _));
        List<EntityId> held = [];
        _world.View.FindHeld(Find("korva"), held);
        Assert.HasCount(2, held);
    }

    [TestMethod]
    public void ANumberThatFailsKeepsNobodyOutOfTheReserve()
    {
        Recruit("korva");
        _world.ThrowsOnRuleError = false;
        _failsFullLife = true;
        _world.Request(_roster.Dismiss, new Dismiss(_party, Find("korva"), LeavesTo.Reserve));
        _world.Step();
        Assert.Contains(static error => error.Exception.Message.StartsWith("A number for the reserve failed for 'korva'", StringComparison.Ordinal), _world.Errors);
        _failsFullLife = false;
        Run(1);

        Assert.AreEqual("korva", InReserve());
        Assert.AreEqual(new SheetAmount(5, 24), Assert.ContainsSingle(_roster.GetReserve(_world.View, _party)).Sheet.Amounts["mana"]);
        Rejoin("korva");
        Assert.AreEqual("hero korva", Members());
    }

    [TestMethod]
    public void TheReserveHasNobodyTwice()
    {
        _world.Request(_roster.Recruit, new Recruit(_party, Find("korva"), RosterPlace.Reserve));
        Run(1);
        EntityId other = _world.Create(_entities.Make(new DefinitionId("person"), new NavigationPlace(InHall)) with { Name = new("korva") });
        Run(1);
        Assert.IsNotNull(_world.View.Check(_roster.Recruit, new Recruit(_party, other, RosterPlace.Reserve)));
    }

    [TestMethod]
    public void AnItemWhoseNameIsTakenMeanwhileComesBackWithoutIt()
    {
        _world.MoveItems(new MoveItems([new ItemMove(Find("blade"), default, Find("korva"))]));
        Run(1);
        _world.Request(_roster.Recruit, new Recruit(_party, Find("korva"), RosterPlace.Reserve));
        Run(1);
        EntityId other = _world.Create(_entities.Make(new DefinitionId("coin"), new NavigationPlace(InHall)) with { Name = new("blade") });
        Run(1);
        Rejoin("korva");
        List<EntityId> held = [];
        _world.View.FindHeld(Find("korva"), held);
        Assert.HasCount(2, held);
        Assert.AreEqual(other, Find("blade"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TheFallenAndWhoeverTheGroupRestoresComeBackWhole(bool hasFallen)
    {
        Recruit("korva");
        if (hasFallen)
        {
            _world.Request(_life.Kill, new Kill(Find("korva")));
        }
        else
        {
            _world.Request(_life.SetLife, new SetLife(Find("korva"), 40));
            _world.Attach(_party, new RosterLimits { Restores = true });
        }
        Run(1);
        _world.Request(_roster.Dismiss, new Dismiss(_party, Find("korva"), LeavesTo.Reserve));
        Run(1);
        Rejoin("korva");

        Assert.IsTrue(_world.View.IsUp(Find("korva")));
        Assert.AreEqual(100, _world.View.Get(Find("korva"), _life));
    }

    [TestMethod]
    public void WhoeverIsRecruitedIntoTheReserveGoesThereOnceTheirTalkIsOver()
    {
        EntityId talk = _world.Attach(Find("ben"), new Talk("recruit speaker hero reserve"));
        Run(2);
        Assert.IsTrue(Roster.TryGetLeaving(_world.View, Find("ben"), out LeavesTo to) && to == LeavesTo.Reserve);
        _world.End(talk);
        _world.Request(_roster.Recruit, new Recruit(_party, Assert.ContainsSingle(FindWolves()), RosterPlace.Reserve));
        Run(1);
        Assert.AreEqual("hero", Members());
        Assert.AreSequenceEqual(["ben", "wolf_1"], InReserve().Split(' ').Order());
        Assert.AreEqual("roster:reserve-full", _world.View.Check(_roster.Recruit, new Recruit(_party, Find("korva"), RosterPlace.Reserve))?.Kind.Value);

        Recruit("korva");
        Assert.AreEqual("roster:stays", WhyNot("korva"));
        Assert.AreEqual("roster:full", WhyNoRejoining("ben"));
        Assert.AreEqual("roster:not-in-reserve", WhyNoRejoining("korva"));
    }

    [TestMethod]
    public void WhoeverFindsNoRoomIsStillInTheReserve()
    {
        _world.Request(_roster.Recruit, new Recruit(_party, Find("korva"), RosterPlace.Reserve));
        Vector3 hero = _world.View.GetPlace(Find("hero")).Position;
        EntityId[] ring = [.. Enumerable.Range(0, 8).Select(index => _world.Create(_entities.Make(
            new DefinitionId("wolf"), new NavigationPlace(hero + new Vector3(MathF.Cos(index * MathF.PI / 4), 0, MathF.Sin(index * MathF.PI / 4))))))];
        Run(1);
        Rejoin("korva");
        Assert.AreEqual("ore:no-room", string.Join(", ", _told));
        Assert.AreEqual("korva", InReserve());
        Assert.IsFalse(_world.View.TryFind(new("korva"), out _));

        Array.ForEach(ring, _world.Remove);
        Rejoin("korva");
        Assert.AreEqual("hero korva", Members());
    }

    [TestMethod]
    public void AConditionKnowsWhatACommandWouldBeRefused()
    {
        Assert.AreEqual((true, true, false, 1), (Can("can_recruit"), Can("can_go_to_reserve"), Can("can_dismiss"), Ask("free_places", "hero")));
        Assert.AreEqual(float.NaN, Ask("free_places", "ben"));
        _isRefused = true;
        Assert.IsFalse(Can("can_recruit"));
        _isRefused = false;

        _world.Attach(Find("korva"), new Talk("recruit speaker hero"));
        Run(1);
        Assert.AreEqual((false, true, true, true, 0), (Can("can_recruit"), Can("can_go_to_reserve"), Can("can_dismiss"), Can("can_go_home"), Ask("free_places", "korva")));
        Assert.AreEqual(0, Ask("can_recruit", "ben", "hero"));
        Assert.AreEqual(0, Ask("can_dismiss", "hero"));

        _world.Request(_roster.Dismiss, new Dismiss(_party, Find("korva"), LeavesTo.Reserve));
        Run(1);
        Assert.AreEqual((1, true, true, false), (Ask("is_leaving", "korva"), Can("can_recruit"), Can("can_go_home"), Can("can_go_to_reserve")));

        _world.End(TalkOf("korva"));
        Run(1);
        Assert.AreEqual((1, true, false, false), (Ask("in_reserve", "korva"), Can("can_rejoin"), Can("can_recruit"), Can("can_dismiss")));
    }

    [TestMethod]
    [DataRow("\"stays\": \"can_go_home(korva)\"", "'can_go_home' asks for the limits of a roster")]
    [DataRow("\"limit\": \"4 + free_places(korva)\"", "'free_places' asks for the limits of a roster")]
    [DataRow("\"stays\": \"owner.is_big\"", "'owner.is_big' is written 'is_big'")]
    [DataRow("\"stays\": \"is_hero\"", "'is_hero' is written 'owner.is_hero'")]
    public void WrongLimitsAreAProblemWhereTheyAreWritten(string limits, string expected)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["facts/all.json"] = """[{ "id": "is_hero", "type": "flag", "of": "actor" }]""",
            ["levels/all.json"] = """[{ "id": "korva", "what": "person", "at": [0, 0, 0] }]""",
            ["entities/all.json"] = $$"""
                [{ "id": "person", "body": { "radius": 0.4, "height": 1.8 } },
                 { "id": "party", "isGroup": true, "rules": { "roster": { "rule": "roster:limits", {{limits}} } } }]
                """,
        });
        setup.Facts.AddActorFlag("is_big", static (_, _) => true);
        setup.Rules.AddGroups(new GroupOptions());
        setup.AddRoster();
        setup.AddLevels(setup.AddEntities());

        Assert.IsFalse(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems));

        ContentProblem problem = Assert.ContainsSingle(problems);
        Assert.Contains(expected, problem.Message);
        Assert.AreEqual(2, problem.Line);
    }

    public void Dispose() => _regions.Dispose();

    private bool Can(string function) => (function is "can_dismiss" or "can_go_home" ? Ask(function, "korva") : Ask(function, "korva", "hero")) != 0;

    private float Ask(string function, string who, string? into = null) => new FactScope(_setup.Facts, _world.View)
        .Ask(function, new RoleOrThing(new(who)), into is null ? null : new RoleOrThing(new(into)));

    private void UseWorld(World world)
    {
        _regions?.Dispose();
        _world = world;
        _world.ThrowsOnRuleError = true;
        _world.Events.Listen<Dismissed>(told => _told.Add($"left to {told.Event.To}"));
        _world.Events.Listen<RejoinFailed>(told => _told.Add(told.Event.Why.Kind.Value));
        _regions = _regionsOf(world);
    }

    private void SaveAndLoad()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        UseWorld(World.Load(_schema, snapshot.ToJson()));
    }

    private WorldRecord TakeWorld() => WorldRecord.Take(_world, Party.Of(_world.View, Find("hero")).Members);

    // The party of now goes on in another world.
    private void GoOnIn(World world, bool isAnotherWorld = false)
    {
        PartyRecord record = PartyRecord.Take(_world, _entities, Party.Of(_world.View, Find("hero")));
        UseWorld(world);
        _party = record.CreateIn(_world, _entities, isAnotherWorld).Group;
        Run(1);
    }

    private void Rejoin(string name)
    {
        _world.Request(_roster.Rejoin, new Rejoin(_party, new(name), Find("hero")));
        Run(1);
    }

    private string? WhyNoRejoining(string name) => _world.View.Check(_roster.Rejoin, new Rejoin(_party, new(name), Find("hero")))?.Kind.Value;

    private string InReserve() => string.Join(' ', _roster.GetReserve(_world.View, _party).Select(static entry => entry.Name));

    private void Recruit(string name)
    {
        Assert.IsTrue(_world.TryRequest(_roster.Recruit, new Recruit(_party, Find(name)), out _, out Refusal? why), why?.Reason);
        Run(1);
    }

    private string? WhyNot(string name) => _world.View.Check(_roster.Dismiss, new Dismiss(_party, Find(name)))?.Kind.Value;

    private EntityId TalkOf(string name)
    {
        List<EntityId> rules = [];
        _world.View.FindRules(Find(name), rules);
        return rules.Single(rule => _world.View.GetParameters(rule) is Talk);
    }

    private List<EntityId> FindWolves()
    {
        List<EntityId> all = [];
        _world.View.FindPlaced(all);
        return [.. all.Where(one => _entities.TryGet(_world.View, one, out EntityDefinition? what) && what.Id == new DefinitionId("wolf"))];
    }

    private string Members()
    {
        List<EntityId> members = [];
        _world.View.FindMembers(_party, members);
        return string.Join(' ', members.Select(member => _world.View.TryGetName(member, out DefinitionId name) ? name.Value : "?"));
    }

    private EntityId Find(string name) => _world.View.TryFind(new(name), out EntityId found) ? found : throw new AssertFailedException($"There is no '{name}'.");

    // The hero goes along, since the party would not outlast them.
    private void Go(Vector3 to)
    {
        _world.PutBodies([new BodyPlacement(Find("hero"), new NavigationPlace(to))]);
        _regions.SetSource("party", to);
        Run(5 * 10);
    }

    private void Run(int steps)
    {
        for (int step = 0; step < steps; step++)
        {
            foreach (string region in _regions.WantedRegions.Concat(_regions.RegionsToBring).Where(region => !_regions.IsLoaded(region)).ToList())
            {
                _regions.MarkLoaded(region);
            }
            while (_regions.TryLetGo(static _ => false, out _))
            {
            }
            _regions.Update();
            _world.Step();
            _world.Events.Deliver();
        }
    }
}

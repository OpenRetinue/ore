// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Groups;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Things;

/// <summary>A deck of 3.5 m by 3.5 m between a lower floor and an upper one, which is 6 m higher and 4 m to the side, with a lever at each. On the lower floor is a gate with places in
/// front of it, and a ledge 3 m above that floor, to which a ramp leads.</summary>
[TestClass]
public sealed class BoardingTests
{
    private const int TicksPerSecond = 20;
    private const ulong Ramp = 4;

    private const string Level = """
        [{ "id": "basket", "at": [0, 0, 0], "volume": { "shape": { "kind": "box", "size": [3.5, 2.3, 3.5], "facing": 0 }, "offset": [0, 1.05, 0] },
           "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["down", "up"], "seconds": 1 },
                      "platform": { "rule": "things:platform", "stops": { "up": { "at": [0, 6, 4] } } } } },
         { "id": "other_basket", "at": [50, 6, 0], "volume": { "shape": { "kind": "box", "size": [3.5, 2.3, 3.5], "facing": 0 }, "offset": [0, 1.05, 0] },
           "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["up", "down"], "seconds": 1 },
                      "platform": { "rule": "things:platform", "stops": { "up": { "joins": false }, "down": { "at": [50, 0, 4], "joins": false } } } } },
         { "id": "door", "at": [12, 1, -11], "volume": { "shape": { "kind": "box", "size": [0.4, 2, 20], "facing": 0 } },
           "rules": { "mechanism": { "rule": "things:mechanism", "positions": ["open", "closed"] }, "blocks": { "rule": "things:blocks", "in": ["closed"] } } },
         { "id": "low_lever", "at": [4, 0.5, -3], "volume": { "shape": { "kind": "box", "size": [0.3, 1, 0.3], "facing": 0 } },
           "rules": { "usable": { "rule": "things:usable", "boards": { "platform": "basket", "in": "down" } }, "sends": { "rule": "sends" } } },
         { "id": "high_lever", "at": [4, 6.5, 7], "volume": { "shape": { "kind": "box", "size": [0.3, 1, 0.3], "facing": 0 } },
           "rules": { "usable": { "rule": "things:usable", "boards": { "platform": "basket", "in": "up" } }, "sends": { "rule": "sends" } } },
         { "id": "gate", "at": [6, 1, -12], "volume": { "shape": { "kind": "box", "size": [3, 2, 0.4], "facing": 0 } },
           "rules": { "usable": { "rule": "things:usable", "gathersAt": [[-1.5, 0, 3], [-0.5, 0, 3], [0.5, 0, 3], [1.5, 0, 3]] }, "sends": { "rule": "sends" } } }]
        """;

    private const string FourPlaces = "[[-1.5, 0, 3], [-0.5, 0, 3], [0.5, 0, 3], [1.5, 0, 3]]";

    private static readonly Lazy<NavigationMesh> Floors = new(MakeFloors);

    private sealed record Stun : RuleParameters;

    private sealed class StunRule(ConditionKind stunned) : Rule<Stun>
    {
        private readonly ConditionKind _stunned = stunned;

        protected internal override IEnumerable<Claim> GetClaims(Stun parameters, EntityId owner) => [_stunned.On(owner)];
    }

    // Stands in for a trigger that sends two platforms past each other.
    private sealed record Sends : RuleParameters;

    private sealed class SendsRule(BoardingTests test) : Rule<Sends>, IReactTo<Used>, IReactTo<UseRefused>
    {
        private readonly BoardingTests _test = test;

        public void React(RuleContext rule, in UseRefused happened)
        {
            _test._refused = happened.Why.Kind;
            _test._placesAtUse = _test.FindPlacesOfAll();
        }

        public void React(RuleContext rule, in Used happened)
        {
            _test._uses++;
            _test._placesAtUse = _test.FindPlacesOfAll();
            foreach (EntityId platform in _test._isSent ? [_test._platform, _test.Find("other_basket")] : Array.Empty<EntityId>())
            {
                Assert.IsTrue(_test._mechanisms.TryGet(rule.World, platform, out MechanismStatus status));
                rule.Request(_test._mechanisms.Move, new(platform, status.To == "up" ? "down" : "up"));
            }
        }
    }

    private sealed class Full : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 10;
    }

    private Mechanisms _mechanisms = null!;
    private Ore.Simulation.Abilities.Abilities _abilities = null!;
    private Life _life = null!;
    private RuleSchema _schema = null!;
    private DotRecastNavigator _navigator = null!;
    private World _world = null!;
    private EntityId _group;
    private EntityId _platform;
    private Usables _usables = null!;
    private Dictionary<EntityId, Vector3> _placesAtUse = [];
    private DefinitionId _refused;
    private int _uses;
    private bool _isSent = true;
    private FactDefinition _shut = null!;

    [TestInitialize]
    public void Start() => Start(Level);

    private void Start(string level, string entities = "[]")
    {
        IReadOnlyList<ContentProblem> problems = Build(level, out Levels levels, entities);
        Assert.IsEmpty(problems, string.Join('\n', problems));
        _navigator = new DotRecastNavigator(Floors.Value);
        _world = new World(_schema, TicksPerSecond, seed: 1, navigator: _navigator) { ThrowsOnRuleError = true };
        levels.Create(_world, "shaft");
        _group = _world.Create(new NewEntity { IsGroup = true });
        _world.Step();
        _platform = Find("basket");
    }

    private IReadOnlyList<ContentProblem> Build(string level, out Levels levels, string entities = "[]")
    {
        GameSetup setup = new(new MemoryContentFiles { ["levels/shaft.json"] = level, ["entities/things.json"] = entities, ["abilities/none.json"] = "[]" });
        _shut = setup.Facts.Add(new(new("shut"), FactType.Flag));
        RuleSchemaBuilder rules = setup.Rules;
        _life = rules.AddLife(new Full());
        rules.AddVolumes(new VolumeOptions());
        rules.AddGroups(new GroupOptions());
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
            AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
        });
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        _mechanisms = setup.AddMechanisms();
        _usables = setup.AddUsables(new UsableOptions { Mechanisms = _mechanisms, Movement = movement, Orders = orders });
        EntityDefinitions definitions = setup.AddEntities();
        levels = setup.AddLevels(definitions);
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = _life,
            Orders = orders,
            Entities = definitions,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
        });
        rules.AddRule("stun", 1, new StunRule(rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true })));
        rules.AddRule("sends", 1, new SendsRule(this));
        setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems);
        _schema = schema!;
        return problems;
    }

    [TestMethod]
    public void ThePlatformLeavesWhenTheWholePartyStandsOnIt()
    {
        EntityId hero = CreateMember(new(3, 0, -3.5f));
        EntityId fighter = CreateMember(new(-2, 0, -4));
        EntityId far = CreateMember(new(-9, 0, -14));
        EntityId thrown = CreateMember(new(1, 0, -5));
        EntityId spirit = _world.Create(NewBody(new(-4, 0, -6)) with
        {
            States = [_life.WithValue(10), _abilities.MadeBy.WithValue(new(new("summon"), new WeakId(far), IsReaction: false))],
        });
        _world.Step();
        _world.Attach(fighter, new MoveTo(new Walk(new NavigationPlace(new(9, 0, -15)), 1)));
        _world.Attach(thrown, new Fling(direction: MathF.PI, distance: 1, seconds: 4));
        _world.Step();

        Use(hero, "low_lever");
        Run(2);
        Reload();
        RunUntilItLeaves();

        EntityId[] party = [hero, fighter, far, thrown, spirit];
        for (int one = 0; one < party.Length; one++)
        {
            Assert.IsTrue(_world.View.TryGetPlatform(party[one], out _), $"{one} at {PositionOf(party[one])}");
            for (int other = 0; other < one; other++)
            {
                Assert.IsGreaterThan(0.75f, Vector3.Distance(PositionOf(party[one]), PositionOf(party[other])));
            }
            Assert.AreEqual(0, CountOrders(party[one]));
        }
        // The one who came first has left room at the edge for the others.
        Assert.IsGreaterThan(0, PositionOf(hero).Z);
        Assert.AreEqual(1, _uses);
        Run(2);
        Assert.IsTrue(party.All(IsAbove));
        Assert.IsTrue(_mechanisms.TryGet(_world.View, Find("other_basket"), out MechanismStatus passing));
        Assert.AreEqual("down", passing.Position);
    }

    [TestMethod]
    public void ASmallPartyStandsAroundTheMiddleOfTheDeck()
    {
        Vector3 from = new(3, 0, -3.5f);
        EntityId hero = CreateMember(from);
        EntityId friend = CreateMember(new(-3, 0, -8));
        _world.Step();

        Use(hero, "low_lever");
        RunUntilUsed();

        Assert.IsTrue(new[] { hero, friend }.All(who => Vector3.Distance(Vector3.Zero, _placesAtUse[who]) < 0.8f));
        // The one who came first has left room for the other.
        Assert.IsGreaterThan(Vector3.Distance(from, _placesAtUse[friend]) + 0.3f, Vector3.Distance(from, _placesAtUse[hero]));
    }

    [TestMethod]
    public void ThePartyTakesThePlacesOfTheDeckAndTheRestStandsClearOfThem()
    {
        const string Deck = "\"basket\", \"at\": [0, 0, 0], \"volume\": { \"shape\": { \"kind\": \"box\", \"size\": [3.5, 2.3, 3.5], \"facing\": ";
        Start(Level.Replace(Deck + "0", Deck + "1.5707964", StringComparison.Ordinal)
            .Replace("\"in\": \"down\" }", "\"in\": \"down\", \"gathersAt\": [[1, 0, 1], [0, 0, -1], [-1, 0, 0]] }", StringComparison.Ordinal));
        EntityId friend = CreateMember(new(-3, 0, -5));
        EntityId third = CreateMember(new(0, 0, -6));
        EntityId hero = CreateMember(new(3, 0, -3.5f));
        // On the first place, which is the nearest to the user.
        EntityId stranger = _world.Create(NewBody(new(1, 0, -1)));
        _world.Step();

        Use(hero, "low_lever");
        RunUntilUsed();

        Assert.AreEqual(0, Vector3.Distance(new(-1, 0, 0), _placesAtUse[hero]), 0.3f);
        Vector3[] others = [_placesAtUse[hero], _placesAtUse[friend], PositionOf(stranger)];
        Assert.IsTrue(_world.View.TryGetPlatform(third, out _));
        Assert.IsTrue(others.All(other => Vector3.Distance(other, _placesAtUse[third]) > 0.75f));
        // The friend is nearer to the place of the user, who chooses first.
        Assert.AreEqual(0, Vector3.Distance(new(0, 0, 1), _placesAtUse[friend]), 0.3f);
    }

    [TestMethod]
    public void WhoeverCannotComeStaysBehindUntilTheWayIsFree()
    {
        MoveDoor("closed");
        EntityId hero = CreateMember(new(3, 0, -3.5f));
        EntityId friend = CreateMember(new(-3, 0, -5));
        EntityId dead = CreateMember(new(-2, 0, -3));
        EntityId walled = CreateMember(new(15, 0, -5));
        EntityId sent = CreateMember(new(-9, 0, -12));
        _world.Request(_life.Kill, new Kill(dead));
        _world.Step();

        Use(hero, "low_lever");
        Run(0.5f);
        // They have it done before the platform leaves with the others, and do not board then.
        _world.Attach(new Attach(sent, new MoveTo(new Walk(new NavigationPlace(PositionOf(sent) - new Vector3(0, 0, 1.5f)), 3))) { Placing = Placing.InFront });
        RunUntilItLeaves();
        Run(2);
        Assert.AreSequenceEqual([true, true, false, false, false], new[] { hero, friend, dead, walled, sent }.Select(IsAbove));

        // Whoever is aboard already keeps their place.
        Vector3 before = PositionOf(friend);
        Use(hero, "high_lever");
        RunUntilItLeaves();
        Assert.AreEqual(0, Vector3.Distance(before, PositionOf(friend)), 0.01f);
        Run(2);
        Assert.IsFalse(IsAbove(hero) || IsAbove(friend));

        MoveDoor("open");
        Use(hero, "low_lever");
        RunUntilItLeaves();
        Run(2);
        Assert.AreSequenceEqual([true, true, false, true, true], new[] { hero, friend, dead, walled, sent }.Select(IsAbove));
    }

    [TestMethod]
    public void TheLeverWhereThePlatformIsNotOnlyFetchesIt()
    {
        EntityId hero = CreateMember(new(-3, 0, -5));
        EntityId friend = CreateMember(new(-3, 0, -7));
        _world.Request(_mechanisms.Move, new MoveMechanism(_platform, "up"));
        Run(2);

        Use(hero, "low_lever");
        RunUntilItLeaves();
        Run(2);

        Assert.IsTrue(_mechanisms.TryGet(_world.View, _platform, out MechanismStatus status));
        Assert.AreEqual("down", status.Position);
        Assert.AreEqual(new Vector2(-3, -7), new Vector2(PositionOf(friend).X, PositionOf(friend).Z));
        Assert.IsLessThan(2, Vector3.Distance(new(4, 0, -3), PositionOf(hero)));
    }

    [TestMethod]
    [DataRow("sent by others")]
    [DataRow("another order")]
    [DataRow("no way")]
    public void WithoutTheUserNobodyBoardsAndTheLeverIsNotMoved(string what)
    {
        MoveDoor(what == "no way" ? "closed" : "open");
        EntityId hero = CreateMember(new(what == "no way" ? 15 : 3, 0, -3.5f));
        EntityId friend = CreateMember(new(-9, 0, -14));
        _world.Step();
        Use(hero, "low_lever");
        Run(1);
        Assert.AreEqual(what == "no way" ? 0 : 1, CountOrders(friend));

        if (what == "sent by others")
        {
            // It waits for whoever is in its way, and leaves later.
            _world.Create(NewBody(new(0, 6, 4)));
            _world.Request(_mechanisms.Move, new MoveMechanism(_platform, "up"));
        }
        else if (what == "another order")
        {
            _world.Attach(hero, new MoveTo(new Walk(new NavigationPlace(new(9, 0, -9)), 3)));
        }
        Run(0.2f);

        Assert.AreEqual(0, CountOrders(friend));
        Run(8);
        Assert.AreEqual(0, _uses);
        Assert.AreEqual(0, CountOrders(hero));

        if (what == "no way")
        {
            MoveDoor("open");
            Use(hero, "low_lever");
            RunUntilItLeaves();
            Run(2);
            Assert.IsTrue(IsAbove(hero) && IsAbove(friend));
        }
    }

    [TestMethod]
    public void WhoeverIsAboardIsFreeAgainWhenNobodySendsThePlatform()
    {
        _isSent = false;
        EntityId hero = CreateMember(new(3, 0, -3.5f));
        EntityId friend = CreateMember(new(-1, 0, -4));
        _world.Step();
        Use(hero, "low_lever");
        for (int step = 0; step < 10 * TicksPerSecond && _uses == 0; step++)
        {
            _world.Step();
        }
        Assert.AreEqual(1, _uses);

        Run(4.5f);
        Assert.AreEqual((1, 1), (CountOrders(hero), CountOrders(friend)));
        Run(1);
        Assert.AreEqual((0, 0), (CountOrders(hero), CountOrders(friend)));
        Assert.AreEqual(1, _uses);
    }

    [TestMethod]
    [DataRow("\"in\": \"down\" }", "\"in\": \"below\" }", "no position 'below'")]
    [DataRow("\"platform\": \"basket\", \"in\": \"down\" }", "\"platform\": \"basket\", \"in\": \"down\" }, \"staysWithUser\": true", "staysWithUser")]
    [DataRow("\"platform\": \"basket\", \"in\": \"down\" }", "\"platform\": \"basket\", \"in\": \"down\" }, \"gathersAt\": [[0, 0, 1]]", "gathersAt")]
    [DataRow("\"in\": \"down\" }", "\"in\": \"down\", \"gathersAt\": [[0, 0, 1], [0, 0, 2]] }", "Place 2 of 'gathersAt'")]
    public void ALeverThatNobodyCouldBoardWithIsAProblem(string text, string wrong, string message) =>
        Assert.Contains(message, Assert.ContainsSingle(Build(Level.Replace(text, wrong, StringComparison.Ordinal), out _)).Message);

    [TestMethod]
    public void EachLeverThatNamesAPlatformWithoutADeckIsAProblem()
    {
        const string Stops = "\"stops\": { \"up\": { \"at\": [0, 6, 4] } }";
        IReadOnlyList<ContentProblem> problems = Build(Level.Replace(Stops, "\"carries\": false, " + Stops, StringComparison.Ordinal), out _);
        Assert.HasCount(2, problems);
        Assert.IsTrue(problems.All(static problem => problem.Message.Contains("'basket' carries nobody", StringComparison.Ordinal)), string.Join('\n', problems));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AllGatherInFrontOfAGateBeforeItIsUsed(bool isLocked)
    {
        _isSent = false;
        EntityId hero = CreateMember(new(6, 0, -17));
        EntityId near = CreateMember(new(8, 0, -9.5f));
        EntityId far = CreateMember(new(-9, 0, -6));
        if (isLocked)
        {
            _world.Request(_usables.Lock, new SetLock(Find("gate"), true));
        }
        _world.Step();

        Use(hero, "gate");
        Run(1);
        Reload();
        RunUntilUsed();

        Assert.AreEqual(isLocked ? new DefinitionId("things:locked") : default, _refused);
        Assert.AreEqual(isLocked ? 0 : 1, _uses);
        Assert.HasCount(3, new[] { hero, near, far }.Select(FindPlaceInFront).Distinct());
        Assert.IsTrue(new[] { near, far }.All(who => FindPlaceInFront(who) is >= 0));
        _world.Step();
        Assert.AreEqual((0, 0, 0), (CountOrders(hero), CountOrders(near), CountOrders(far)));

        // All are there, so nobody goes elsewhere.
        Dictionary<EntityId, Vector3> before = FindPlacesOfAll();
        int uses = _uses;
        _refused = default;
        Use(hero, "gate");
        RunUntilUsed(uses);
        Assert.IsTrue(new[] { near, far }.All(who => Vector3.Distance(before[who], _placesAtUse[who]) < 0.05f));
    }

    [TestMethod]
    [DataRow("no way")]
    [DataRow("another order")]
    public void NobodyWaitsForWhoeverDoesNotComeToTheGate(string what)
    {
        _isSent = false;
        MoveDoor("closed");
        EntityId hero = CreateMember(new(6, 0, -8));
        EntityId friend = CreateMember(new(4, 0, -7));
        EntityId late = CreateMember(new(what == "no way" ? 15 : -18, 0, -5));
        _world.Step();

        Use(hero, "gate");
        Run(0.5f);
        Assert.AreEqual(what == "no way" ? 0 : 1, CountOrders(late));
        _world.Attach(late, new MoveTo(new Walk(new NavigationPlace(PositionOf(late) + new Vector3(0, 0, 1)), 0.1f)));
        RunUntilUsed();

        Assert.IsGreaterThanOrEqualTo(0, FindPlaceInFront(friend));
        Assert.AreEqual(-1, FindPlaceInFront(late));
        Assert.AreEqual(1, CountOrders(late));
    }

    [TestMethod]
    public void AnotherOrderOfTheUserFreesThoseWhoGather()
    {
        _isSent = false;
        EntityId hero = CreateMember(new(6, 0, -5));
        EntityId friend = CreateMember(new(-9, 0, -6));
        _world.Step();
        Use(hero, "gate");
        Run(1);
        Assert.AreEqual(1, CountOrders(friend));

        _world.Attach(hero, new MoveTo(new Walk(new NavigationPlace(new(9, 0, -5)), 3)));
        Run(0.2f);

        Assert.AreEqual(0, CountOrders(friend));
        Run(8);
        Assert.AreEqual(0, _uses);
    }

    [TestMethod]
    [DataRow("gate", "gathersAt", 0.5f, 1)]
    [DataRow("gate", "gathersAt", 2, 1, DisplayName = "gate, once the user waits")]
    [DataRow("low_lever", "boards", 0.5f, 4)]
    public void AllAreFreeIfTheConditionOfTheThingFailsWhileTheyGather(string thing, string field, float before, float after)
    {
        Start(Level.Replace($"\"{field}\"", $"\"while\": \"not shut\", \"{field}\"", StringComparison.Ordinal));
        EntityId hero = CreateMember(new(6, 0, -7));
        EntityId friend = CreateMember(new(-9, 0, -6));
        _world.Step();
        Use(hero, thing);
        Run(before);
        Assert.AreEqual((1, 1), (CountOrders(hero), CountOrders(friend)));

        _world.SetFact(new SetFact(_shut, 1));
        Run(after);

        Assert.AreEqual((0, 0), (CountOrders(hero), CountOrders(friend)));
        Assert.AreEqual(0, _uses);
    }

    [TestMethod]
    [DataRow("gate")]
    [DataRow("low_lever")]
    public void AUserWhoIsStunnedSendsAllAnewAfterIt(string thing)
    {
        EntityId hero = CreateMember(new(6, 0, -6));
        Vector3 from = new(-9, 0, -14);
        EntityId friend = CreateMember(from);
        _world.Step();
        _isSent = thing == "low_lever";
        Use(hero, thing);
        Run(1);
        Assert.AreEqual(1, CountOrders(friend));

        EntityId stun = _world.Attach(hero, new Stun());
        Run(3);
        Assert.AreEqual((1, 0), (CountOrders(hero), CountOrders(friend)));
        _world.End(stun);
        Run(0.2f);
        Assert.AreEqual(1, CountOrders(friend));
        RunUntilUsed();

        Assert.AreEqual(1, _uses);
        Assert.IsGreaterThan(8, Vector3.Distance(from, _placesAtUse[friend]));
    }

    [TestMethod]
    public void WhoeverStaysAtTheThingKeepsNobodyElseThere()
    {
        Start(Level.Replace(FourPlaces, $"{FourPlaces}, \"staysWithUser\": true", StringComparison.Ordinal));
        _isSent = false;
        EntityId hero = CreateMember(new(6, 0, -5));
        EntityId friend = CreateMember(new(4, 0, -5));
        _world.Step();

        Use(hero, "gate");
        RunUntilUsed();
        Run(0.2f);

        Assert.AreEqual((1, 0), (CountOrders(hero), CountOrders(friend)));
    }

    [TestMethod]
    public void WhoeverHasNoPlaceGoesToTheGateWithoutOne()
    {
        // The user cannot get to the ledge, so the others take both places.
        Start(Level.Replace(FourPlaces, "[[-23, 3, -4], [-22, 3, -4]]", StringComparison.Ordinal));
        _isSent = false;
        _navigator.SetClosed(Ramp, closed: true);
        EntityId hero = CreateMember(new(6, 0, -5));
        EntityId friend = CreateMember(new(-15, 3, -19));
        EntityId other = CreateMember(new(-15, 3, -18));
        EntityId third = CreateMember(new(-15, 3, -15));
        _world.Step();

        Use(hero, "gate");
        RunUntilUsed();

        Assert.IsLessThan(2, Math.Abs(_placesAtUse[hero].Z + 12));
        Assert.AreSequenceEqual([-16f, -16f], new[] { friend, other }.Select(who => MathF.Round(_placesAtUse[who].Z)));
        Assert.AreEqual(-15, _placesAtUse[third].Z, 0.3f);
    }

    [TestMethod]
    [DataRow("stands")]
    [DataRow("walks")]
    [DataRow("dead")]
    public void APlaceThatAStrangerHasIsPassedOver(string what)
    {
        _isSent = false;
        EntityId hero = CreateMember(new(5.7f, 0, -6));
        EntityId stranger = _world.Create(NewBody(what == "walks" ? new(5.5f, 0, -3) : new(5.5f, 0, -8.8f)));
        _world.Step();
        if (what == "walks")
        {
            _world.Attach(stranger, new MoveTo(new Walk(new NavigationPlace(new(5.5f, 0, -9)), 0.2f)));
        }
        else if (what == "dead")
        {
            _world.Request(_life.Kill, new Kill(stranger));
        }
        _world.Step();

        Use(hero, "gate");
        Run(0.2f);
        Assert.IsTrue(_world.View.TryGetWalk(hero, out CurrentWalk walk));
        Assert.AreEqual(what == "dead" ? 5.5f : 6.5f, walk.Goal!.Value.Position.X, 0.01f);
    }

    [TestMethod]
    public void APlaceOnALedgeIsNotTheGroundBelowIt()
    {
        Start(Level.Replace(FourPlaces, "[[-23, 3, -4]]", StringComparison.Ordinal));
        _isSent = false;
        EntityId hero = CreateMember(new(6, 0, -5));
        _world.Step();

        Use(hero, "gate");
        Run(0.2f);

        Assert.IsTrue(_world.View.TryGetWalk(hero, out CurrentWalk walk));
        Assert.AreEqual(3, walk.Goal!.Value.Position.Y, 0.3f);
        RunUntilUsed();
    }

    [TestMethod]
    [DataRow("[[0, 0, 5]]", 1)]
    [DataRow("null", 0)]
    public void ALevelGivesASingleGateItsOwnPlacesOrNone(string places, int count)
    {
        Start(
            """
            [{ "id": "basket", "at": [0, 1.05, 0], "volume": { "shape": { "kind": "box", "size": [3.5, 2.3, 3.5], "facing": 0 } } },
             { "id": "gate", "what": "gate", "at": [6, 1, -12], "rules": { "usable": { "gathersAt": PLACES } } }]
            """.Replace("PLACES", places, StringComparison.Ordinal),
            """[{ "id": "gate", "volume": { "shape": { "kind": "box", "size": [3, 2, 0.4], "facing": 0 } }, "rules": { "usable": { "rule": "things:usable", "gathersAt": [[-1.5, 0, 3], [1.5, 0, 3]] } } }]""");
        List<EntityId> usables = [];
        _world.View.FindRules<Usable>(usables);
        Assert.HasCount(count, ((Usable)_world.View.GetParameters(Assert.ContainsSingle(usables))).GathersAt);
    }

    private Dictionary<EntityId, Vector3> FindPlacesOfAll()
    {
        List<EntityId> members = [];
        _world.View.FindMembers(_group, members);
        return members.ToDictionary(static who => who, PositionOf);
    }

    // The number of the place in front of the gate on which somebody stood when it was used, or -1.
    private int FindPlaceInFront(EntityId who)
    {
        Vector3 at = _placesAtUse[who];
        return Array.FindIndex([4.5f, 5.5f, 6.5f, 7.5f], x => Vector3.Distance(at, new(x, 0, -9)) < 0.3f);
    }

    private void RunUntilUsed(int before = 0)
    {
        for (int step = 0; step < 40 * TicksPerSecond && _uses == before && _refused == default; step++)
        {
            _world.Step();
        }
        Assert.IsTrue(_uses > before || _refused != default, "It was never used.");
    }

    private void Use(EntityId who, string lever) => _world.Attach(who, new Use(Find(lever), Position: null, Speed: 3));

    private void MoveDoor(string position)
    {
        _world.Request(_mechanisms.Move, new MoveMechanism(Find("door"), position));
        Run(0.2f);
    }

    private EntityId Find(string name)
    {
        Assert.IsTrue(_world.View.TryFind(new(name), out EntityId found));
        return found;
    }

    private void Run(float seconds)
    {
        for (int step = 0; step < seconds * TicksPerSecond; step++)
        {
            _world.Step();
        }
    }

    private void RunUntilItLeaves()
    {
        for (int step = 0; step < 20 * TicksPerSecond; step++)
        {
            _world.Step();
            if (_mechanisms.TryGet(_world.View, _platform, out MechanismStatus status) && status.IsMoving)
            {
                return;
            }
        }
        Assert.Fail("It never left.");
    }

    private void Reload()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        _navigator = new DotRecastNavigator(Floors.Value);
        _world = World.Load(_schema, json.ToArray(), navigator: _navigator);
        _world.ThrowsOnRuleError = true;
    }

    private int CountOrders(EntityId who)
    {
        List<EntityId> line = [];
        _world.View.FindStack(who, new StackId("orders") { IsLine = true }, line);
        return line.Count;
    }

    private bool IsAbove(EntityId who) => PositionOf(who).Y > 5;

    private Vector3 PositionOf(EntityId who) => _world.View.GetPlace(who).Position;

    private NewEntity NewBody(Vector3 at) => new() { States = [_life.WithValue(10)], Body = new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(at) };

    private EntityId CreateMember(Vector3 at)
    {
        EntityId who = _world.Create(NewBody(at));
        _world.Attach(who, new Member(_group));
        return who;
    }

    private static NavigationMesh MakeFloors()
    {
        Assert.IsEmpty(new BoardingTests().Build(Level, out Levels levels));
        List<Vector3> vertices = [];
        List<int> triangles = [];
        // The lower floor and the upper one, with the deck between them.
        foreach ((Vector2 from, Vector2 to, float height) in new[]
        {
            (new Vector2(-20, -20), new Vector2(20, -1.75f), 0f), (new(-20, 5.75f), new(20, 20), 6),
        })
        {
            int first = vertices.Count;
            vertices.AddRange([new(from.X, height, from.Y), new(from.X, height, to.Y), new(to.X, height, to.Y), new(to.X, height, from.Y)]);
            triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }
        // The ledge and the ramp to it.
        foreach ((float from, float to, float end, float low) in new[] { (-20f, -14f, -14f, 3f), (-14f, -8f, -17f, 0f) })
        {
            int first = vertices.Count;
            vertices.AddRange([new(from, 3, -20), new(from, 3, end), new(to, low, end), new(to, low, -20)]);
            triangles.AddRange([first, first + 1, first + 2, first, first + 2, first + 3]);
        }
        return NavigationMesh.Build(
            new NavigationGeometry
            {
                Vertices = vertices,
                Triangles = triangles,
                TriangleLayers = [.. Enumerable.Repeat(1u, triangles.Count / 3)],
                PreparedObstacles = new Dictionary<ulong, NavigationObstacle>(levels.FindObstacles("shaft"))
                {
                    [Ramp] = new(new(-11, 1.5f, -18.5f), new(1, 5, 4), 0),
                },
                Stops = levels.FindStops("shaft"),
            },
            new NavigationMeshSettings());
    }
}

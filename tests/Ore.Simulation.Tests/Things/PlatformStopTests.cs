// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Physics.Bepu;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Things;

/// <summary>A lower floor that ends at 0 m on the X axis, and an upper one 6 m higher that begins at 3.7 m. Decks of 3.5 m go up between them and 4 m to the side, and a
/// slab of 2.5 m comes up out of nothing. A plate beside the upper floor slides aside, and a pillar rises where it was. A lid slides onto the upper
/// floor.</summary>
[TestClass]
public sealed class PlatformStopTests : IDisposable
{
    private const int TicksPerSecond = 20;
    // The one in which it leaves, and 2.5 s.
    private const int RideSteps = 51;

    private const string Rules = """
        "mechanism": { "rule": "things:mechanism", "positions": ["down", "up"], "seconds": 2.5 }
        """;

    private const string Content = $$"""
        [{ "id": "lift", "what": "deck", "at": [1.85, 0, 0], "rules": {
             "platform": { "rule": "things:platform", "stops": { "up": { "at": [1.85, 6, 4], "terrain": "iron" } }, "easing": "inOut" } } },
         { "id": "other", "what": "deck", "at": [1.85, 6, -10], "rules": {
             "mechanism": { "startsAt": "up" },
             "platform": { "rule": "things:platform", "stops": { "up": {}, "down": { "at": [1.85, 0, -14] } } } } },
         { "id": "slab", "volume": { "shape": { "kind": "box", "size": [2.5, 2.1, 2.5], "facing": 0 }, "offset": [0, 0.95, 0] }, "at": [2.35, 1, 12], "rules": { {{Rules}},
             "platform": { "rule": "things:platform", "stops": { "down": { "joins": false }, "up": { "at": [2.35, 6, 12] } } } } },
         { "id": "plate", "what": "deck", "at": [1.85, 6, -3], "rules": {
             "mechanism": { "positions": ["closed", "open"] },
             "platform": { "rule": "things:platform", "stops": { "open": { "at": [-2, 6, -3], "joins": false } } } } },
         { "id": "pillar", "volume": { "shape": { "kind": "box", "size": [2.5, 2.1, 2.5], "facing": 0 }, "offset": [0, 0.95, 0] }, "at": [2.35, 2, -3], "rules": { {{Rules}},
             "platform": { "rule": "things:platform", "stops": { "down": { "joins": false }, "up": { "at": [2.35, 6, -3] } } } } },
         { "id": "lid", "what": "deck", "at": [1.85, 6, -18], "rules": {
             "platform": { "rule": "things:platform", "stops": { "up": { "at": [6, 6.05, -18] } } } } }]
        """;

    // It begins at its second stop, with a crate and a barrel on it.
    private const string Cellar = """
        [{ "id": "hoist", "volume": { "shape": { "kind": "box", "size": [6, 2.1, 6], "facing": 0 }, "offset": [1, 0.95, 0] }, "at": [-20, 0, 5], "facing": 40, "rules": {
             "platform": { "rule": "things:platform", "stops": { "up": { "at": [-20, 6, 9] } } }, "mechanism": { "rule": "things:mechanism", "positions": ["down", "up"], "seconds": 2.5, "startsAt": "up" } } },
         { "id": "crate", "volume": { "shape": { "kind": "box", "size": [1, 1, 1], "facing": 0 }, "offset": [0, 0.5, 0] }, "at": [-20, 6, 9], "facing": 70, "rules": { "blocks": { "rule": "things:blocks", "sight": false } } },
         { "id": "barrel1", "what": "barrel", "at": [-18, 6, 9] },
         { "id": "barrel2", "what": "barrel", "at": [-10, 6, 9] }]
        """;

    private const string Yard = """
        [{ "id": "cart", "what": "deck", "at": [-20, 0, 5], "rules": {
             "platform": { "rule": "things:platform", "stops": { "up": { "at": [-20, 6, 5] } }, "easing": "inOut", "moves": [{ "to": "up", "easing": "in" }] } } },
         { "id": "wall", "what": "deck", "at": [-30, 0, 5], "rules": {
             "platform": { "rule": "things:platform", "carries": false, "stops": { "up": { "at": [-30, 6, 5] } }, "easing": "inOut", "moves": [{ "to": "up", "easing": "in" }] } } }]
        """;

    // The hatch slides aside, and a cover is there meanwhile.
    private const string Hole = """
        [{ "id": "hatch", "what": "deck", "at": [1.85, 6, -3], "rules": {
             "platform": { "rule": "things:platform", "stops": { "up": { "at": [-2, 6, -3], "joins": false } } } } },
         { "id": "cover", "volume": { "shape": { "kind": "box", "size": [3.5, 2.1, 3.5], "facing": 0 }, "offset": [0, 0.95, 0] }, "at": [1.95, 6, -3], "rules": {
             "mechanism": { "rule": "things:mechanism", "positions": ["gone", "there"], "seconds": 0 }, "ground": { "rule": "things:ground", "in": ["there"] } } }]
        """;

    private static readonly NavigationPlace Below = new(new(-3, 0, 0));
    private static readonly NavigationPlace Above = new(new(7, 6, 4));
    private static readonly NavigationPlace DeckBelow = new(new(1.85f, 0, 0));
    private static readonly NavigationPlace DeckAbove = new(new(1.85f, 6, 4));

    private static readonly Lazy<NavigationMesh> Ground = new(static () => MakeGround(new PlatformStopTests()._levels.FindStops("shaft")));

    private readonly RuleSchema _schema;
    private readonly Life _life;
    private readonly Mechanisms _mechanisms;
    private readonly Levels _levels;
    private DotRecastNavigator _navigator = null!;
    private World _world = null!;
    private BepuSolidGround _solid = null!;
    private BodyBlocking? _blocking = BodyBlocking.KeepsPlace;

    public PlatformStopTests()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = $$"""
                [{ "id": "barrel", "body": { "radius": 0.4, "height": 1 }, "rules": { "blocks": { "rule": "things:blocks" } } },
                 { "id": "deck", "volume": { "shape": { "kind": "box", "size": [3.5, 2.1, 3.5], "facing": 0 }, "offset": [0, 0.95, 0] }, "rules": { {{Rules}} } }]
                """,
            ["levels/shaft.json"] = Content,
            ["levels/cellar.json"] = Cellar,
            ["levels/yard.json"] = Yard,
            ["levels/hole.json"] = Hole,
            ["terrains/all.json"] = """[{ "id": "iron" }]""",
        });
        setup.AddTerrains();
        setup.Rules.AddVolumes(new VolumeOptions());
        setup.Rules.AddItems(new ItemOptions());
        _life = setup.Rules.AddLife(new Full());
        setup.Rules.AddMovement(new MovementOptions
        {
            Walks = new WalkSettings
            {
                LeastProgressMeters = 0.05f,
                WaitSeconds = 1,
                ForceSeconds = 1,
                StallSeconds = 1,
                BlockedSeconds = 1,
                ArrivalMeters = 0.05f,
                NearGoalMeters = 0.5f,
                NearGoalSeconds = 1,
            },
            AgentTypes = [new() { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
            BlockingOf = (_, _) => _blocking ?? throw new InvalidOperationException("The game does not know."),
        });
        setup.Rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        _mechanisms = setup.AddMechanisms();
        _levels = setup.AddLevels(setup.AddEntities());
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        _schema = schema;
    }

    [TestInitialize]
    public void CreateLevel() => CreateLevel(Ground.Value);

    private void CreateLevel(NavigationMesh ground)
    {
        _navigator = new(ground);
        _world = new World(_schema, TicksPerSecond, seed: 1, navigator: _navigator, physics: new WorldPhysics(MakeDeck())) { ThrowsOnRuleError = true };
        _levels.Create(_world, "shaft");
        _world.Step();
    }

    public void Dispose() => _solid?.Dispose();

    [TestMethod]
    public void GroundThatIsWrittenWithTheKeyOfEachStopOpensWhereThePlatformStands()
    {
        IReadOnlyDictionary<ulong, NavigationStop> found = _levels.FindStops("shaft");
        Dictionary<ulong, NavigationStop> written = found.Values.ToDictionary(static stop =>
        {
            string[] names = stop.Name.Split(' ');
            return Levels.KeyOfStop(new(names[0]), names[1]);
        });
        Assert.AreSequenceEqual(found.Keys.Order(), written.Keys.Order());
        CreateLevel(MakeGround(written));
        AssertWays(deckIsBelow: true, deckIsAbove: false);

        Send("lift", "up");
        Step(RideSteps);

        AssertWays(deckIsBelow: false, deckIsAbove: true);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void AWayLeadsOntoTheDeckOnlyWhereItStandsAndWhoeverIsOnItRides(bool isLoaded)
    {
        Assert.IsEmpty(Ground.Value.UnjoinedStops);
        EntityId rider = CreateBody(new(2.5f, 0, 0.5f));
        _world.Step();
        AssertWays(deckIsBelow: true, deckIsAbove: false);
        Assert.AreEqual(Find("lift"), _world.View.Keep(_world.View.GetPlace(rider)).Platform, "before the first ride");

        Send("lift", "up");
        for (int step = 0; step < RideSteps; step++)
        {
            Step(isLoaded);
            AssertWays(deckIsBelow: false, deckIsAbove: step == RideSteps - 1);
            float share = step / (RideSteps - 1f);
            float way = (1 - MathF.Cos(MathF.PI * share)) / 2;
            AssertAt(new Vector3(2.5f, 0, 0.5f) + (new Vector3(0, 6, 4) * way), rider);
            Assert.IsTrue(_solid.TryFindGround(_world.View.GetPlace(rider).Position, 0.5f, out GroundHit deck), "the deck is solid below the rider");
            Assert.AreEqual(6 * way, deck.Height, 1e-3f);
        }
        Assert.AreEqual(new Vector3(1.85f, 6.95f, 4), _world.View.GetVolume(Find("lift")).Position);
        Assert.AreEqual("iron", _world.View.GetTerrain(DeckAbove));

        AssertWalks(rider, Above);
    }

    [TestMethod]
    public void TwoSentAtOnceEndAtTheOtherSideAndASlabBringsUpWhoeverWasPlacedOnIt()
    {
        (EntityId, Vector3)[] riders =
            [(CreateBody(new(1, 0, 0)), new(1, 6, 4)), (CreateBody(new(1, 6, -10)), new(1, 0, -14)), (CreateBody(new(2.35f, 1, 12)), new(2.35f, 6, 12))];
        _world.Step();

        Send("lift", "up");
        Send("other", "down");
        Send("slab", "up");
        Step(RideSteps);

        foreach ((EntityId rider, Vector3 expected) in riders)
        {
            AssertAt(expected, rider);
        }
        AssertWalks(riders[2].Item1, Above);
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false, DisplayName = "Loaded after each step")]
    [DataRow(false, true, DisplayName = "The plate sleeps from its departure on")]
    public void TwoTakeTurnsAtOnePlaceAndTheSecondLeavesOnceTheFirstHasArrivedElsewhere(bool isLoaded, bool sleeps)
    {
        EntityId rider = CreateBody(new(2.35f, 2, -3));
        Step(isLoaded);
        Assert.IsTrue(IsPlaceOpen());

        Send("pillar", "up");
        Send("plate", "open");
        Step(isLoaded);
        if (sleeps)
        {
            _world.Leave(Find("plate"), staysInVolumes: true);
        }
        for (int step = 1; step < RideSteps; step++)
        {
            Assert.AreEqual(2.95f, HeightOf("pillar"), "it waits while the plate is on its way");
            Assert.IsFalse(IsPlaceOpen());
            Step(isLoaded);
        }
        for (int step = 0; step < RideSteps + 1; step++)
        {
            Step(isLoaded);
        }
        Assert.AreEqual(new Vector3(-2, 6.95f, -3), _world.View.GetVolume(Find("plate")).Position);
        Assert.IsTrue(IsPlaceOpen());
        AssertAt(new(2.35f, 6, -3), rider);
        AssertWalks(rider, new(new(7, 6, -3)));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void WhoeverRidesOntoAFloorWalksOffAtItsHeight(bool isLoaded)
    {
        NavigationPlace onFloor = new(new(6, 6, -18));
        NavigationPlace beside = new(new(10, 6, -18));
        EntityId rider = CreateBody(new(1.85f, 6, -18));
        EntityId atTheEdge = CreateBody(new(0.4f, 6, -17));
        EntityId onAStep = CreateBody(new(2.8f, 6.45f, -18));
        Step(isLoaded);
        Assert.IsTrue(_navigator.CanReach(0, beside, onFloor, 0.1f), "the floor is open while the lid is elsewhere");

        Send("lid", "up");
        for (int step = 0; step < RideSteps + 1; step++)
        {
            Step(isLoaded);
        }

        foreach ((EntityId body, float z) in new[] { (rider, -18f), (atTheEdge, -17f), (onAStep, -19f) })
        {
            NavigationPlace place = _world.View.GetPlace(body);
            Assert.IsTrue(_navigator.CanStand(0, place, 0), $"{place}");
            AssertWalks(body, new(beside.Position with { Z = z }));
            Assert.AreEqual(6, _world.View.GetPlace(body).Position.Y, 0.1f);
        }
        Assert.IsTrue(_navigator.CanReach(0, beside, onFloor, 0.1f));
    }

    [TestMethod]
    public void AVolumeThatClosesTheWayClosesNoGroundWhileItRides()
    {
        EntityId crate = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(Vector3.One), new Vector3(1.85f, 6.5f, -18)), Rules = [new Blocks { Sight = false }] });
        _world.Step();
        Send("lid", "up");
        Step(RideSteps - 10);
        Assert.IsGreaterThan(4.5f, _world.View.GetVolume(crate).Position.X);
        Assert.IsTrue(CanReachCrate(), "on the way");

        Step(10);
        Assert.IsFalse(CanReachCrate(), "at the stop");

        bool CanReachCrate() => _navigator.CanReach(0, Above, new(_world.View.GetVolume(crate).Position with { Y = 6 }), 0.1f);
    }

    [TestMethod]
    public void TheGroundOfADeckAndOfEachStopIsPreparedForWhatStandsOnItInTheLevel()
    {
        IReadOnlyDictionary<ulong, NavigationObstacle> prepared = _levels.FindObstacles("cellar");
        Assert.HasCount(5, prepared, "barrel2 only where it stands");
        _navigator = new(MakeGround(_levels.FindStops("cellar"), prepared));
        _world = new World(_schema, TicksPerSecond, seed: 1, navigator: _navigator) { ThrowsOnRuleError = true };
        _levels.Create(_world, "cellar");
        _world.Step();
        Send("hoist", "down");
        Step(RideSteps / 2);

        INavigator deck = _navigator.MakeDeck(_navigator.FindDeck(Levels.KeyOfStop(new("hoist"), "down"))!.Value.Shape)!;
        Assert.IsTrue(deck.SetObstacle(1, _world.Store.Get(Find("crate"), _schema.BoxOnDeck)));
        Assert.IsTrue(deck.SetObstacle(2, _world.Store.Get(Find("barrel1"), _schema.BoxOnDeck)));
        Assert.IsFalse(_world.Store.Has(Find("barrel2"), _schema.BoxOnDeck));

        Step(RideSteps - (RideSteps / 2));
        Volume crate = _world.View.GetVolume(Find("crate"));
        Assert.IsTrue(_navigator.SetObstacle(1, new(crate.Position, Vector3.One, crate.Shape.Facing)));
        Assert.IsTrue(_navigator.SetObstacle(2, new(_world.View.GetPlace(Find("barrel1")).Position + new Vector3(0, 0.5f, 0), new(0.8f, 1, 0.8f), 0)));
    }

    [TestMethod]
    public void AFloorCanBeWalkedOnWhileThePlatformAtItsPlaceIsOnItsWayAndElsewhere()
    {
        IReadOnlyDictionary<ulong, NavigationStop> stops = _levels.FindStops("hole", static thing => thing.Id == new DefinitionId("cover")
            ? ([new(-1.75f, 0, -1.75f), new(-1.75f, 0, 1.75f), new(1.75f, 0, 1.75f), new(1.75f, 0, -1.75f)], [0, 1, 2, 0, 2, 3]) : null);
        _navigator = new(MakeGround(stops));
        _world = new World(_schema, TicksPerSecond, seed: 1, navigator: _navigator) { ThrowsOnRuleError = true };
        _levels.Create(_world, "hole");
        _world.Step();
        Assert.IsTrue(IsPlaceOpen(), "the hatch is there");

        Send("hatch", "up");
        Send("cover", "there");
        for (int step = 0; step < RideSteps + 1; step++)
        {
            Step(1);
            Assert.IsTrue(IsPlaceOpen(), $"the cover is there in step {step}");
        }

        Send("cover", "gone");
        Step(1);
        Assert.IsFalse(IsPlaceOpen());
        Send("hatch", "down");
        Step(RideSteps);
        Assert.IsTrue(IsPlaceOpen(), "the hatch is back");
    }

    [TestMethod]
    public void OfTwoSentToAFreePlaceTheFirstGoesAndTheOtherOnceThatOneIsGone()
    {
        Send("plate", "open");
        Step(RideSteps);
        Send("pillar", "up");
        Send("plate", "closed");
        Step(2 * RideSteps);
        Assert.AreEqual(6.95f, HeightOf("pillar"));
        Assert.AreEqual(-2, _world.View.GetVolume(Find("plate")).Position.X);

        _world.Remove(Find("pillar"));
        Step(RideSteps + 1);

        Assert.AreEqual(1.85f, _world.View.GetVolume(Find("plate")).Position.X);
        Assert.IsTrue(IsPlaceOpen());
    }

    [TestMethod]
    public void SentBackOnTheWayItArrivesFirstAndTakesEverybodyBack()
    {
        EntityId rider = CreateBody(new(1, 0, 0));
        Send("lift", "up");
        Step(RideSteps / 2);
        Send("lift", "down");

        Step(RideSteps - (RideSteps / 2));
        AssertAt(new(1, 6, 4), rider);
        AssertWays(deckIsBelow: false, deckIsAbove: false);
        Step(RideSteps);

        AssertAt(new(1, 0, 0), rider);
        AssertWays(deckIsBelow: true, deckIsAbove: false);
        AssertWalks(rider, Below);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Sent while it sleeps")]
    public void ARideGoesOnWhileThePlatformAndItsRiderSleep(bool isSentAsleep)
    {
        EntityId lift = Find("lift");
        EntityId rider = CreateBody(new(1, 0, 0));
        EntityId fire = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(Vector3.One), new Vector3(1.85f, 0.5f, 1)) });
        EntityId item = _world.Create(new NewEntity { Item = new NewItem(new NavigationPlace(new(2.5f, 0, -1))) });
        _world.Step();
        if (!isSentAsleep)
        {
            Send("lift", "up");
            Step(10);
        }
        foreach (EntityId sleeper in new[] { lift, rider, fire, item })
        {
            _world.Leave(sleeper, staysInVolumes: true);
        }
        _world.Step();
        if (isSentAsleep)
        {
            Send("lift", "up");
        }
        Step(RideSteps + 1);

        Assert.IsTrue(_world.View.IsAway(lift));
        Assert.AreEqual(new Vector3(1.85f, 6.95f, 4), _world.View.GetVolume(lift).Position);
        AssertAt(new(1, 6, 4), rider);
        Assert.AreEqual(0, Vector3.Distance(new(1.85f, 6.5f, 5), _world.View.GetVolume(fire).Position), 1e-3f, $"{_world.View.GetVolume(fire).Position}");
        Assert.IsTrue(_world.View.TryGetGround(item, out NavigationPlace lies));
        Assert.AreEqual(0, Vector3.Distance(new(2.5f, 6, 3), lies.Position), 1e-3f, $"{lies}");
        AssertWays(deckIsBelow: false, deckIsAbove: true);

        _world.Return(lift);
        _world.Return(rider);
        Step(2);
        Send("lift", "down");
        Step(RideSteps);
        AssertAt(new(1, 0, 0), rider);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Sent while it sleeps")]
    public void ItWaitsWhileSomebodyIsWhereItWouldComeToStand(bool isSentAsleep)
    {
        EntityId inTheWay = CreateBody(new(1.85f, 6, 4));
        if (isSentAsleep)
        {
            _world.Leave(Find("lift"), staysInVolumes: true);
            _world.Step();
        }
        Send("lift", "up");
        Step(10);
        AssertWays(deckIsBelow: true, deckIsAbove: false);
        if (isSentAsleep)
        {
            _world.Return(Find("lift"));
            Step(10);
            AssertWays(deckIsBelow: true, deckIsAbove: false);
        }

        _world.Remove(inTheWay);
        Step(RideSteps + 1);

        AssertWays(deckIsBelow: false, deckIsAbove: true);
    }

    [TestMethod]
    public void ItWaitsWhileTheGameFailsToSayWhoIsInTheWayAndTakesUpWhoeverIsNot()
    {
        EntityId body = CreateBody(new(1.85f, 6, 4));
        _world.ThrowsOnRuleError = false;
        _blocking = null;
        Send("lift", "up");
        Step(10);
        AssertWays(deckIsBelow: true, deckIsAbove: false);
        Assert.IsNotEmpty(_world.Errors);

        _world.ThrowsOnRuleError = true;
        _blocking = BodyBlocking.NotInTheWay;
        Step(RideSteps + 1);

        AssertWays(deckIsBelow: false, deckIsAbove: true);
        Assert.AreEqual(6, _world.View.GetPlace(body).Position.Y, 0.1f);
        AssertWalks(body, Above);
    }

    [TestMethod]
    public void WhoeverIsOnTheWayToTheDeckAsItLeavesStaysOnTheLanding()
    {
        EntityId walker = CreateBody(new(-3, 0, 0));
        EntityId order = _world.Attach(walker, new MoveTo(new Walk(DeckBelow, 3)));
        Step(15);
        Assert.IsTrue(_world.Exists(order));

        Send("lift", "up");
        Step(RideSteps);

        Assert.IsFalse(_world.Exists(order));
        Assert.IsTrue(_navigator.CanStand(0, _world.View.GetPlace(walker), 0));
        Assert.AreEqual(0, _world.View.GetPlace(walker).Position.Y, 0.1f);
    }

    [TestMethod]
    [DataRow("thing")]
    [DataRow("platform")]
    [DataRow("mechanism")]
    public void IfThePlatformGoesOnTheWayTheRidersComeToTheLandingWhereItWent(string gone)
    {
        EntityId rider = CreateBody(new(1, 0, 0));
        EntityId second = CreateBody(new(2, 0, 0));
        EntityId item = _world.Create(new NewEntity { Item = new NewItem(new NavigationPlace(new(2.5f, 0, 1))) });
        EntityId lift = Find("lift");
        Send("lift", "up");
        Step(RideSteps / 2);

        if (gone == "thing")
        {
            _world.Remove(lift);
        }
        else
        {
            _world.End(FindRule(lift, parameters => gone == "platform" ? parameters is Platform : parameters is Mechanism));
        }
        Step(2);

        AssertWays(deckIsBelow: false, deckIsAbove: false);
        foreach ((EntityId one, float aside) in new[] { (rider, 0f), (second, 2f) })
        {
            Assert.AreEqual(6, _world.View.GetPlace(one).Position.Y, 0.1f);
            AssertWalks(one, new(Above.Position + new Vector3(0, 0, aside)));
        }
        Assert.IsTrue(_world.View.TryGetGround(item, out NavigationPlace lies));
        Assert.IsTrue(_navigator.CanStand(0, lies, 0), $"{lies}");
    }

    [TestMethod]
    [DataRow(0.15f)]
    [DataRow(0.1f)]
    public void WhoeverRidesAtTheEdgeWhereTheyCameAboardStandsOnTheGroundOfTheDeckAtTheOtherStop(float x)
    {
        EntityId rider = CreateBody(new(x, 0, 0));
        _world.Step();
        Assert.IsTrue(_navigator.CanStand(0, _world.View.GetPlace(rider), 0));

        Send("lift", "up");
        Step(RideSteps - 1);
        AssertAt(_world.View.GetVolume(Find("lift")).Position + new Vector3(x - 1.85f, -0.95f, 0), rider);
        for (int step = 0; step < 6; step++)
        {
            Step(isLoaded: true);
        }

        NavigationPlace place = _world.View.GetPlace(rider);
        Assert.IsTrue(_navigator.CanStand(0, place, 0), $"{place}");
        Assert.IsLessThan(0.6f, Vector3.Distance(new(x, 6, 4), place.Position));
        AssertWalks(rider, Above);
    }

    [TestMethod]
    public void WhoeverJumpsOntoADeckThatIsRemovedStandsOnTheGround()
    {
        EntityId body = CreateBody(new(4.6f, 6, 4));
        EntityId lift = Find("lift");
        Send("lift", "up");
        Step(RideSteps - 6);
        _world.Attach(body, new Jump(new NavigationPlace(_world.View.GetVolume(lift).Position - new Vector3(0, 0.95f, 0)), seconds: 1, height: 0.5f));
        Step(3);

        _world.Remove(lift);
        Step(2);

        Assert.AreEqual(6, _world.View.GetPlace(body).Position.Y, 0.1f);
        AssertWalks(body, Above);
    }

    [TestMethod]
    [DataRow("sent")]
    [DataRow("thing")]
    [DataRow("platform")]
    [DataRow("mechanism")]
    public void WhoeverLosesTheGroundAtAStopComesToTheLanding(string how)
    {
        EntityId between = CreateBody(new(0.02f, 0, 0));
        EntityId lift = Find("lift");
        List<EntityId> others = [];
        EntityId item = default;
        if (how != "sent")
        {
            others.Add(CreateBody(new(1.85f, 0, 1)));
            others.Add(CreateBody(new(1, 0, 0)));
            item = _world.Create(new NewEntity { Item = new NewItem(new NavigationPlace(new(2.5f, 0, -1))) });
        }
        _world.Step();

        if (how == "sent")
        {
            Send("lift", "up");
        }
        else if (how == "thing")
        {
            _world.Remove(lift);
        }
        else
        {
            _world.End(FindRule(lift, parameters => how == "platform" ? parameters is Platform : parameters is Mechanism));
        }
        for (int step = 0; step < 6; step++)
        {
            Step(isLoaded: true);
        }

        AssertWays(deckIsBelow: false, deckIsAbove: false);
        foreach (EntityId body in others.Append(between))
        {
            NavigationPlace place = _world.View.GetPlace(body);
            Assert.IsTrue(_navigator.CanStand(0, place, 0), $"{place}");
            Assert.AreEqual(0, place.Position.Y, 0.1f);
        }
        if (how != "sent")
        {
            Assert.IsTrue(_world.View.TryGetGround(item, out NavigationPlace lies));
            Assert.IsTrue(_navigator.CanStand(0, lies, 0), $"{lies}");
        }
        AssertWalks(between, Below);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void CratesThatLoseTheGroundAtAStopComeToTheLandingAndThoseBesideItStay(bool isLoaded)
    {
        EntityId[] onTheDeck = [CreateCrate(new(1.2f, 0, 0)), CreateCrate(new(1.8f, 0, 0.6f))];
        EntityId walker = CreateBody(new(0.6f, 0, -0.6f));
        EntityId[] onTheLanding = [CreateCrate(new(-0.5f, 0, 0)), CreateCrate(new(-1.1f, 0, 0.6f))];
        Step(isLoaded);
        Step(isLoaded);
        Assert.IsFalse(_navigator.CanStand(0, _world.View.GetPlace(onTheDeck[0]), 0), "it closes the ground below it");

        _world.Remove(Find("lift"));
        Step(isLoaded);

        foreach (EntityId body in onTheDeck.Append(walker))
        {
            Assert.IsLessThan(0, _world.View.GetPlace(body).Position.X, $"{_world.View.GetPlace(body)}");
        }
        AssertAt(new(-0.5f, 0, 0), onTheLanding[0]);
        AssertAt(new(-1.1f, 0, 0.6f), onTheLanding[1]);
        Step(isLoaded);
        Assert.IsFalse(_navigator.CanStand(0, _world.View.GetPlace(onTheDeck[0]), 0), "it closes the ground where it stands now");
        Assert.IsTrue(_navigator.CanReach(0, Below, new(new(-8, 0, 0)), 0.1f));
    }

    [TestMethod]
    public void ACrateWithNoOpenGroundNearStaysWhereItIs()
    {
        EntityId crate = CreateCrate(new(1.85f, 6, -3));
        Send("plate", "open");
        Step(RideSteps + 1);
        AssertAt(new(-2, 6, -3), crate);

        _world.Remove(Find("plate"));
        Step(2);

        AssertAt(new(-2, 6, -3), crate);
        Assert.IsEmpty(_world.Errors);
    }

    [TestMethod]
    public void AMoveHasItsOwnEasingWithAndWithoutADeck()
    {
        _levels.Create(_world, "yard");
        Step(1);
        AssertAfterAFifthOfTheWay("up", 6 * 0.2f * 0.2f);
        Step(RideSteps);
        AssertAfterAFifthOfTheWay("down", 3 * (1 + MathF.Cos(MathF.PI / 5)));

        void AssertAfterAFifthOfTheWay(string position, float height)
        {
            Send("cart", position);
            Send("wall", position);
            Step(1 + (RideSteps / 5));
            foreach (string thing in (string[])["cart", "wall"])
            {
                Assert.IsTrue(_world.View.TryGetSolidGround(Find(thing), out SolidPiece piece));
                Assert.AreEqual(height, piece.Position.Y, 1e-3f, $"{thing} {position}");
            }
        }
    }

    [TestMethod]
    public void AnotherMechanismOnTheWayGoesOnWithTheRide()
    {
        EntityId rider = CreateBody(new(1, 0, 0));
        EntityId lift = Find("lift");
        Send("lift", "up");
        Step(RideSteps / 2);

        _world.End(FindRule(lift, static parameters => parameters is Mechanism));
        _world.Attach(lift, new Mechanism(["down", "up"], 2.5f));
        Step(RideSteps - (RideSteps / 2));
        AssertAt(new(1, 6, 4), rider);
        Send("lift", "down");
        Step(RideSteps);

        AssertAt(new(1, 0, 0), rider);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void WhoeverIsCarriedOffOnAWalkGoesOnFromWhereTheyArrive(bool isLoaded)
    {
        EntityId walker = CreateBody(new(2.5f, 0, 0));
        _world.Step();
        EntityId order = _world.Attach(walker, new MoveTo(new Walk([new(new(-8, 0, 0)), Above], 3)));
        Step(5);
        Assert.IsLessThan(2.4f, _world.View.GetPlace(walker).Position.X, "it is on its way to the nearer goal");

        Send("lift", "up");
        for (int step = 0; step < RideSteps + (4 * TicksPerSecond); step++)
        {
            Step(isLoaded);
        }

        Assert.IsFalse(_world.Exists(order));
        Assert.AreEqual(0, Vector3.Distance(Above.Position, _world.View.GetPlace(walker).Position), 0.1f, $"{_world.View.GetPlace(walker)}");
    }

    private EntityId FindRule(EntityId thing, Predicate<RuleParameters> which)
    {
        List<EntityId> rules = [];
        _world.View.FindRules(thing, rules);
        return rules.Single(rule => which(_world.View.GetParameters(rule)));
    }

    private void Send(string thing, string position) => _world.Request(_mechanisms.Move, new(Find(thing), position));

    private EntityId Find(string thing) => _world.View.TryFind(new(thing), out EntityId found) ? found : throw new AssertFailedException($"There is no {thing}.");

    private void Step(int steps)
    {
        for (; steps > 0; steps--)
        {
            Step(isLoaded: false);
        }
    }

    private void Step(bool isLoaded)
    {
        _world.Step();
        if (!isLoaded)
        {
            return;
        }
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        _world = World.Load(_schema, snapshot.ToJson(), navigator: _navigator, physics: new WorldPhysics(MakeDeck()));
        _world.ThrowsOnRuleError = true;
    }

    // As the level places it, without any ground below.
    private BepuSolidGround MakeDeck()
    {
        _solid?.Dispose();
        _solid = new();
        _solid.Add(Levels.KeyOfDeck(new("lift")), [new(-1.75f, 0, -1.75f), new(-1.75f, 0, 1.75f), new(1.75f, 0, 1.75f), new(1.75f, 0, -1.75f)], [0, 1, 2, 0, 2, 3],
            DeckBelow.Position, Quaternion.Identity);
        return _solid;
    }

    private void AssertWays(bool deckIsBelow, bool deckIsAbove)
    {
        Assert.IsFalse(_navigator.CanReach(0, Below, Above, 0.1f));
        Assert.AreEqual(deckIsBelow, _navigator.CanReach(0, Below, DeckBelow, 0.1f), "below");
        Assert.AreEqual(deckIsAbove, _navigator.CanReach(0, Above, DeckAbove, 0.1f), "above");
    }

    private bool IsPlaceOpen() => _navigator.CanReach(0, new(new(7, 6, -3)), new(new(2.35f, 6, -3)), 0.1f);

    private float HeightOf(string thing) => _world.View.GetVolume(Find(thing)).Position.Y;

    private void AssertWalks(EntityId body, NavigationPlace goal)
    {
        _world.Attach(body, new MoveTo(new Walk(goal, 5)));
        Step(6 * TicksPerSecond);
        Assert.IsLessThan(0.6f, Vector3.Distance(goal.Position, _world.View.GetPlace(body).Position), $"{_world.View.GetPlace(body)}");
    }

    private void AssertAt(Vector3 expected, EntityId body)
    {
        Vector3 at = _world.View.GetPlace(body).Position;
        Assert.AreEqual(0, Vector3.Distance(expected, at), 1e-3f, $"{at}");
    }

    private EntityId CreateBody(Vector3 at) =>
        _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(at) });

    private EntityId CreateCrate(Vector3 at) =>
        _world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1), Place = new NavigationPlace(at), Rules = [new Blocks { Sight = false }] });

    private static NavigationMesh MakeGround(IReadOnlyDictionary<ulong, NavigationStop> stops, IReadOnlyDictionary<ulong, NavigationObstacle>? prepared = null) => NavigationMesh.Build(
        new NavigationGeometry
        {
            Vertices = [new(-12, 0, -20), new(-12, 0, 20), new(0, 0, 20), new(0, 0, -20), new(3.7f, 6, -20), new(3.7f, 6, 20), new(15, 6, 20), new(15, 6, -20)],
            Triangles = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7],
            TriangleLayers = [1, 1, 1, 1],
            PreparedObstacles = prepared ?? new Dictionary<ulong, NavigationObstacle>(),
            Stops = stops,
        },
        new NavigationMeshSettings());

    private sealed class Full : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 10;
    }
}

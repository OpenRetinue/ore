// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Movement;

[TestClass]
public sealed partial class WalkTests
{
    private const int TicksPerSecond = 10;

    private static readonly WalkSettings Settings = new()
    {
        LeastProgressMeters = 0.05f,
        WaitSeconds = 1,
        ForceSeconds = 1,
        StallSeconds = 3,
        BlockedSeconds = 4,
        ArrivalMeters = 0,
        NearGoalMeters = 1,
        NearGoalSeconds = 2.5f,
    };

    private static readonly NavigationAgentType Person = new() { Radius = 0.5f, Height = 2, StandingLayers = 1, PathLayers = 1 };
    private static readonly NavigationAgentType Large = Person with { Radius = 1 };

    private readonly List<string> _told = [];
    private readonly List<EntityId> _setOut = [];
    private readonly FlatGround _ground = new();
    private readonly Avoiding _avoidance = new();
    private readonly RuleSchema _schema;
    private readonly BodyMovement _movement;
    private readonly Life _life;
    private readonly ConditionKind _stunned;
    private readonly List<EntityId> _bodies = [];
    private readonly Dictionary<EntityId, float> _weights = [];
    private World _world;
    private float _turnRate = float.PositiveInfinity;
    private EntityId _unsure;
    private EntityId _unsureInTheWay;
    private bool _isLargeAPerson = true;

    public WalkTests()
    {
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new Full());
        _movement = rules.AddMovement(new MovementOptions
        {
            Walks = Settings,
            AgentTypes = [Person, Large],
            // Nobody larger than a person would get through a door.
            AgentTypeOf = (world, body) => world.TryGetBody(body, out CylinderShape shape) && shape.Radius > 1 && _isLargeAPerson ? Person : null,
            PrecedenceOf = (_, body) => body == _unsure ? throw new InvalidOperationException("The game does not know.") : 0,
            BlockingOf = (_, body) => body == _unsureInTheWay ? throw new InvalidOperationException("The game does not know.") : BodyBlocking.KeepsPlace,
            TurnRateOf = (_, _) => _turnRate,
            WeightOf = (_, body) => _weights.GetValueOrDefault(body, 1),
            PathNodesPerStep = 32 * 100,
        });
        _stunned = rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true });
        rules.AddRule("listener", 1, new Listener(this));
        rules.AddRule("slowed", 1, new Slowed());
        rules.AddRule("jumper", 1, new Jumper());
        rules.AddRule("blocker", 1, new Blocker(this));
        rules.AddRule("claimer", 1, new Claimer(this));
        rules.AddRule("crate", 1, new CrateRule());
        _places = rules.AddClaim(
            "place", 1, AttackForms.Default.PlaceAround, new ClaimOptions { StaysWhileHeld = true }, new PlacesAround());
        _strength = rules.AddClaim("strength", 1, AttackForms.Default.Int32, new ClaimOptions { StaysWhileHeld = true }, new RoomForEight());
        rules.AddRule("attack", 1, new Attacker(this), AttackForms.Default.AttackState);
        rules.AddRule("swing", 1, new Swing(this));
        rules.AddRule("steer", 1, new Steering(), AttackForms.Default.SteerState);
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, TicksPerSecond, seed: 1, navigator: _ground, avoidance: _avoidance) { ThrowsOnRuleError = true };
    }

    [TestMethod]
    public void EachGoalKeepsItsRegion()
    {
        NavigationPlace[] goals = [new(new(1, 0, 0), new NavigationRegion(1)), new(new(2, 0, 0)), new(new(3, 0, 0), new NavigationRegion(3))];
        Walk walk = new(goals, 1);
        Assert.AreSequenceEqual(goals, walk.Goals);
        Assert.AreEqual(walk, new Walk(goals, 1));
        Assert.AreNotEqual(walk, new Walk([goals[0], goals[1], goals[2] with { Region = null }], 1));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void AllHaveMovedAndStoppedBeforeAnybodyIsTold(bool isLoaded)
    {
        EntityId first = CreateAt(0);
        EntityId second = CreateAt(10);
        EntityId other = CreateAt(20);
        _world.Attach(first, new Walk(At(1), speed: 1));
        _world.Attach(second, new Walk(At(11), speed: 1));
        _world.Attach(other, new Walk(At(30), speed: 1));

        Run(15, isLoaded);

        Assert.AreSequenceEqual(["0 Arrived: 1 11 21.1, 1 walk", "1 Arrived: 1 11 21.1, 1 walk"], _told);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void NewWalkTakesThePlaceOfTheOneBeforeAndOutlivesItsEnd(bool isLoaded)
    {
        EntityId body = CreateAt(0);
        EntityId old = _world.Attach(body, new Walk(At(5), speed: 1));
        Run(10, isLoaded);
        EntityId next = _world.Attach(body, new Walk(At(0), speed: 1));

        Run(1, isLoaded);
        Assert.AreSequenceEqual(["0 Replaced by the new one: 1, 1 walk"], _told);
        Assert.IsFalse(_world.Exists(old));
        Assert.IsTrue(_world.Exists(next));

        Run(15, isLoaded);
        Assert.AreEqual("0 Arrived: 0, 0 walk", _told[^1]);
        Assert.HasCount(2, _told);
        Assert.AreSequenceEqual([old], _setOut);

        EntityId another = _world.Attach(body, new Walk(At(5), speed: 1));
        Run(3, isLoaded);
        Assert.AreSequenceEqual([old, another], _setOut);
    }

    // What ends a walk lands in the step in which it would arrive.
    [TestMethod]
    [DataRow("end", WalkResult.Cancelled)]
    [DataRow("put", WalkResult.Put)]
    [DataRow("put while stunned", WalkResult.Put)]
    [DataRow("kill", WalkResult.Cancelled)]
    [DataRow("leave", WalkResult.Cancelled)]
    [DataRow("take", WalkResult.Taken)]
    [DataRow("replace", WalkResult.Replaced)]
    public void WalkAnswersOnceHoweverItEnds(string what, WalkResult expected)
    {
        EntityId body = CreateAt(0);
        EntityId walk = _world.Attach(body, new Walk(At(1), speed: 1));
        Run(10);
        Assert.IsEmpty(_told);
        switch (what)
        {
            case "end":
                _world.End(walk);
                break;
            case "put while stunned":
                _world.Attach(body, new ClaimerParameters(_stunned.Name));
                _world.PutBodies([new(body, At(20))]);
                break;
            case "put":
                _world.PutBodies([new(body, At(20))]);
                break;
            case "kill":
                _world.Request(_life.Kill, new Kill(body));
                break;
            case "leave":
                _world.Leave(body);
                break;
            case "take":
                _world.Attach(body, new ClaimerParameters(_movement.Moves.Name));
                break;
            case "replace":
                _world.Attach(body, new Walk(At(0.5f), speed: 1));
                break;
        }
        Run(1);
        NavigationPlace place = _world.View.GetPlace(body);
        Assert.HasCount(1, _told);
        Assert.StartsWith($"0 {expected}", _told[0]);
        Assert.IsFalse(_world.Exists(walk));

        Run(60, isLoaded: true);

        Assert.HasCount(what == "replace" ? 2 : 1, _told);
        Assert.AreEqual(what == "replace" ? At(0.5f) : place, _world.View.GetPlace(body));
    }

    [TestMethod]
    [DataRow(PathStatus.NotYet, WalkResult.GaveUp, 40)]
    [DataRow(PathStatus.NoWay, WalkResult.NoPath, 1)]
    public void WalkWithoutAPathEnds(PathStatus answer, WalkResult expected, int steps)
    {
        _ground.Answer = answer;
        _world.Attach(CreateAt(0), new Walk(At(1), speed: 1));

        Run(steps - 1, isLoaded: true);
        Assert.IsEmpty(_told);
        Run(2, isLoaded: true);

        Assert.AreSequenceEqual([$"0 {expected}: 0, 0 walk"], _told);
    }

    [TestMethod]
    public void WalkFindsAnotherPathWhenItsGroundIsClosed()
    {
        EntityId body = CreateAt(0);
        _world.Attach(body, new Walk(At(5), speed: 1));
        Run(10);

        _ground.Close();
        Run(80, isLoaded: true);

        Assert.AreSequenceEqual(["0 Arrived: 5, 0 walk"], _told);
        Assert.AreEqual(1, _ground.PathsFound);
    }

    // Neither the corner of their path at 5 nor the goal at 10 can be reached once it is shut.
    [TestMethod]
    [DataRow(5f, false, 60, DisplayName = "On the leg that they are on")]
    [DataRow(10f, false, 25, DisplayName = "Farther on")]
    [DataRow(10f, true, 25, DisplayName = "Farther on, loaded after each step")]
    public void ShutDoorEndsWalksAtOnceOnlyOnTheLegThatTheyAreOn(float shutFrom, bool isLoaded, int atOnce)
    {
        _ground.HidesLines = true;
        _ground.NodesOfASearch = 1;
        _ground.Corner = At(5);
        for (int i = 0; i < 60; i++)
        {
            _world.Attach(CreateAt(0), new Walk(At(10), speed: 1) { IgnoresOthers = true });
        }
        Run(10, isLoaded);
        _ground.HidesLines = false;

        _ground.ShutFrom(shutFrom);
        Run(1, isLoaded);
        Assert.HasCount(atOnce, _told);
        Run(3, isLoaded);

        Assert.HasCount(60, _told);
        Assert.IsTrue(_told.All(static told => told.Contains(" NoPath")), string.Join("; ", _told));
    }

    [TestMethod]
    public void WalkThatGotOnlyNearTriesAgainWhenGroundIsAdded()
    {
        _ground.Answer = PathStatus.NearestReachable;
        EntityId body = CreateAt(0);
        _world.Attach(body, new Walk(At(5), speed: 1) { AllowsPartialPath = true });
        Run(10);

        _ground.Add();
        Run(80, isLoaded: true);

        Assert.AreSequenceEqual(["0 Arrived: 5, 0 walk"], _told);
        Assert.AreEqual(1, _ground.PathsFound);
    }

    [TestMethod]
    [DataRow("5", 0f, false, "5")]
    [DataRow("5", 2f, false, "3")]
    [DataRow("8 3 6", 0f, false, "3")]
    [DataRow("5", 0f, true, "5")]
    public void WalkWithAClearLineGoesStraightWithoutASearch(string goals, float range, bool allowsPartialPath, string end)
    {
        NavigationPlace[] places = [.. goals.Split(' ').Select(x => At(float.Parse(x, CultureInfo.InvariantCulture)))];
        _world.Attach(CreateAt(0), new Walk(places, speed: 1, range) { AllowsPartialPath = allowsPartialPath });

        Run(100, isLoaded: true);

        Assert.AreSequenceEqual([$"0 Arrived: {end}, 0 walk"], _told);
        Assert.AreEqual(0, _ground.Searches);
    }

    [TestMethod]
    public void WalkWhoseLineIsBlockedSearches()
    {
        _ground.Close();
        _world.Attach(CreateAt(0), new Walk(At(5), speed: 1));

        Run(80, isLoaded: true);

        Assert.AreSequenceEqual(["0 Arrived: 5, 0 walk"], _told);
        Assert.AreEqual(1, _ground.Searches);
    }

    [TestMethod]
    public void WalksThatWaitForGroundDoNotHoldUpTheOthers()
    {
        for (int i = 0; i < 40; i++)
        {
            _world.Attach(CreateAt(i), new Walk(At(FlatGround.MissingFrom), speed: 1));
        }
        _world.Attach(CreateAt(50), new Walk(At(51), speed: 1));

        Run(1, isLoaded: true);
        Assert.AreEqual(32, _ground.Searches);
        Run(20, isLoaded: true);

        Assert.HasCount(1, _told);
        Assert.StartsWith("40 Arrived", _told[0]);
    }

    // One search fills a step, and the last one waits for longer than a walk may stay in its place.
    [TestMethod]
    public void WalksSearchInTheOrderInWhichTheyAskedAndNoneGivesUpWhileItWaits()
    {
        _ground.NodesOfASearch = 32 * 100;
        _ground.HidesLines = true;
        for (int i = 0; i < 45; i++)
        {
            _world.Attach(CreateAt(3 * i), new Walk(At((3 * i) + 1), speed: 1));
        }
        Run(3, isLoaded: true);

        // Those who have a path have to ask again, behind the others.
        _ground.Close();
        Run(80, isLoaded: true);

        Assert.AreSequenceEqual(Enumerable.Range(0, 45).Select(i => 3f * i), _ground.SearchedFrom.Take(45));
        Assert.HasCount(48, _ground.SearchedFrom);
        Assert.HasCount(45, _told);
        Assert.IsTrue(_told.All(told => told.Contains(" Arrived")), string.Join("; ", _told));
    }

    [TestMethod]
    public void WhoeverHasPrecedenceSearchesBeforeThoseWhoHaveWaitedLonger()
    {
        _ground.NodesOfASearch = 32 * 100;
        _ground.HidesLines = true;
        for (int i = 0; i < 10; i++)
        {
            _world.Attach(CreateAt(3 * i), new Walk(At((3 * i) + 1), speed: 1));
        }
        Run(2, isLoaded: true);
        _world.Attach(CreateAt(60), new Walk(At(61), speed: 1) { Precedence = 1 });

        Run(2, isLoaded: true);

        Assert.AreSequenceEqual([0f, 3, 60, 6], _ground.SearchedFrom);
    }

    [TestMethod]
    public void EverybodyCanAskWhereSomebodyWalksAndHowFast()
    {
        EntityId body = CreateAt(0);
        EntityId walk = _world.Attach(body, new Walk([At(5), At(8)], speed: 2));
        _world.StepPaused();
        Assert.IsTrue(_world.View.TryGetWalk(body, out CurrentWalk found));
        Assert.AreEqual(new CurrentWalk(walk, Goal: null, Speed: 2), found);

        Run(10, isLoaded: true);
        _world.Attach(body, new SlowedParameters());
        Run(10, isLoaded: true);

        Assert.AreEqual(3, _world.View.GetPlace(body).Position.X, 1e-4f);
        Assert.IsTrue(_world.View.TryGetWalk(body, out found));
        Assert.AreEqual(new CurrentWalk(walk, At(5), Speed: 1), found);
        List<NavigationPlace> corners = [At(99)];
        _world.View.GetPathAhead(walk, corners);
        Assert.AreSequenceEqual([At(5)], corners);

        Run(25);
        Assert.IsFalse(_world.View.TryGetWalk(body, out _));
    }

    [TestMethod]
    public void WhoeverHasBecomeTooLargeHasAPathUntilTheirWalkEnds()
    {
        EntityId body = CreateAt(0, radius: 3);
        EntityId walk = _world.Attach(body, new Walk(At(5), speed: 1));
        Run(2);
        _isLargeAPerson = false;

        List<NavigationPlace> corners = [];
        _world.View.GetPathAhead(walk, corners);
        Assert.AreSequenceEqual([At(5)], corners);

        Run(1);
        Assert.IsFalse(_world.Exists(walk));
    }

    [TestMethod]
    public void BodyWalksAsTheSmallestKindThatItFitsInUnlessTheGameGivesItAnother()
    {
        foreach (float radius in (float[])[0.4f, 0.8f, 3])
        {
            _world.Attach(CreateAt(0, radius), new Walk(At(1), speed: 1));
        }

        Run(1);

        Assert.AreSequenceEqual([3, 4, 3], _ground.AgentTypes);
    }

    [TestMethod]
    public void HeldBodyStandsStillAndLosesNoPatience()
    {
        EntityId body = CreateAt(0);
        _world.Attach(body, new Walk(At(1), speed: 1));
        Run(5);
        EntityId stun = _world.Attach(body, new ClaimerParameters(_stunned.Name));
        Run(100, isLoaded: true);
        Assert.AreEqual(0.5f, _world.View.GetPlace(body).Position.X, 1e-4f);
        Assert.IsEmpty(_told);

        _world.End(stun);
        Run(10);

        Assert.AreSequenceEqual(["0 Arrived: 1, 0 walk"], _told);
    }

    [TestMethod]
    public void WalkerTurnsOnTheWayAtItsOwnRate()
    {
        _turnRate = 5;
        EntityId body = CreateAt(0);
        _world.Attach(body, new Walk(At(1), speed: 1));
        EntityId sideways = CreateAt(0);
        _world.Attach(sideways, new Walk(At(1), speed: 1));
        _world.Attach(sideways, new Face(facing: -1) { TurnsWalkers = true });

        Run(1, isLoaded: true);
        Assert.AreEqual(0.1f, _world.View.GetPlace(body).Position.X, 1e-5f);
        Assert.AreEqual(0.5f, _world.View.GetFacing(body), 1e-5f);
        Assert.AreEqual(-0.5f, _world.View.GetFacing(sideways), 1e-5f);
        Run(20, isLoaded: true);

        Assert.AreEqual(MathF.PI / 2, _world.View.GetFacing(body), 1e-5f, "It keeps its facing at rest.");
    }

    [TestMethod]
    public void BlockedWalkerFacesWhereItWantsToGo()
    {
        EntityId body = CreateAt(0);
        _world.Attach(body, new Walk(At(1), speed: 1));
        _ground.IsBlocked = true;

        Run(1);

        Assert.AreEqual(MathF.PI / 2, _world.View.GetFacing(body), 1e-5f);
    }

    [TestMethod]
    public void BodyTurnsToAnotherFollowsItAndTellsOnce()
    {
        _turnRate = 5;
        EntityId body = CreateAt(0);
        EntityId other = CreateAt(3);
        EntityId face = _world.Attach(body, new Face(other));
        Run(3, isLoaded: true);
        Assert.AreEqual(1.5f, _world.View.GetFacing(body), 1e-5f);
        Assert.IsEmpty(_told);
        Run(1, isLoaded: true);
        Assert.AreSequenceEqual(["0 faces it: 1.57"], _told);

        _world.PutBodies([new(other, At(-3))]);
        EntityId stun = _world.Attach(body, new ClaimerParameters(_stunned.Name));
        Run(10, isLoaded: true);
        Assert.AreEqual(MathF.PI / 2, _world.View.GetFacing(body), 1e-5f);
        _world.End(stun);
        Run(10, isLoaded: true);
        Assert.AreEqual(-MathF.PI / 2, _world.View.GetFacing(body), 1e-5f);
        Assert.IsTrue(_world.View.IsFacing(body, new(-3, 0, 1), 0.4f));
        Assert.IsFalse(_world.View.IsFacing(body, new(-3, 0, 1), 0.3f));

        _world.Remove(other);
        Run(1);
        Assert.IsFalse(_world.Exists(face));
        Assert.HasCount(1, _told);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Turns walkers too")]
    public void FaceWaitsForTheEndOfAWalkUnlessItTurnsWalkers(bool turnsWalkers)
    {
        EntityId body = CreateAt(0);
        _world.Attach(body, new Face(facing: MathF.PI) { TurnsWalkers = turnsWalkers, IsBackward = true });
        _world.Attach(body, new Walk(At(0.3f), speed: 1));

        Run(3, isLoaded: true);
        Assert.AreEqual(turnsWalkers ? 0 : MathF.PI / 2, _world.View.GetFacing(body), 1e-5f);
        Run(1, isLoaded: true);

        Assert.AreEqual(0, _world.View.GetFacing(body), 1e-5f);
        string[] told = ["0 faces it: 0", "0 Arrived: 0.3, 0 walk"];
        Assert.AreSequenceEqual(turnsWalkers ? told : [.. told.Reverse()], _told);
    }

    [TestMethod]
    public void AWalkThatFacesSomebodyGoesOnWithThatUntilTheyAreGone()
    {
        EntityId feared = CreateAt(-1);
        EntityId body = CreateAt(0);
        _world.Attach(body, new Walk(At(3), speed: 1) { Faces = new Face(feared) });
        Run(5, isLoaded: true);
        Assert.AreEqual(0.5f, _world.View.GetPlace(body).Position.X, 1e-4f);
        Assert.AreEqual(-MathF.PI / 2, _world.View.GetFacing(body), 1e-4f);
        Assert.IsTrue(_world.View.TryGetWayAngle(body, out float angle));
        Assert.AreEqual(MathF.PI, MathF.Abs(angle), 1e-4f);

        _world.PutBodies([new(feared, new(new Vector3(0.6f, 0, 40)))]);
        Run(2, isLoaded: true);
        Assert.AreEqual(0, _world.View.GetFacing(body), 0.01f);
        Assert.IsTrue(_world.View.TryGetWayAngle(body, out angle));
        Assert.AreEqual(MathF.PI / 2, angle, 0.01f, "to the left");

        _world.Remove(feared);
        Run(3, isLoaded: true);
        Assert.AreEqual(MathF.PI / 2, _world.View.GetFacing(body), 1e-4f);
    }

    [TestMethod]
    public void AWalkThatFacesAPlaceAboveItsEndKeepsItsFacingThere()
    {
        EntityId body = CreateAt(-1);
        _world.Attach(body, new Walk(At(0.05f), speed: 1) { Faces = new Face(place: new(new Vector3(0, 5, 0))) });

        Run(15);

        Assert.ContainsSingle(_told);
        Assert.AreEqual(MathF.PI / 2, _world.View.GetFacing(body), 1e-3f);
        Assert.IsFalse(_world.View.TryGetWayAngle(body, out _));
    }

    [TestMethod]
    public void NewestFaceOfTheHighestPriorityCounts()
    {
        EntityId body = CreateAt(0);
        EntityId weak = _world.Attach(body, new Face(place: At(5)));
        EntityId old = _world.Attach(body, new Face(place: At(-5)) { Priority = 1 });
        EntityId strong = _world.Attach(body, new Face(place: new(new(5, 0, 5))) { Priority = 1 });
        Run(1, isLoaded: true);
        Assert.IsFalse(_world.Exists(old));
        Assert.AreEqual(MathF.PI / 4, _world.View.GetFacing(body), 1e-5f);

        _world.End(strong);
        Run(1);

        Assert.IsTrue(_world.Exists(weak));
        Assert.AreEqual(MathF.PI / 2, _world.View.GetFacing(body), 1e-5f);
    }

    [TestMethod]
    public void HostReadsHowBodiesHaveChanged()
    {
        EntityId body = CreateAt(0);
        EntityId idle = CreateAt(9);
        AssertChanges("Put: 0 > 0, 0 m/s", "Put: 9 > 9, 0 m/s");

        _world.Attach(body, new Walk(At(0.2f), speed: 1));
        AssertChanges("ByItself: 0 > 0.1, 1 m/s");
        _world.StepPaused();
        Assert.IsEmpty(_world.BodyChanges, "Nobody comes to rest while no time passes.");
        AssertChanges("ByItself: 0.1 > 0.2, 1 m/s");
        _world.StepPaused();
        AssertChanges("None: 0.2 > 0.2, 0 m/s");
        AssertChanges();

        _world.PutBodies([new(body, At(5), Facing: 1)]);
        _world.Attach(body, new Walk(At(5.1f), speed: 1));
        AssertChanges("ByItself, Put: 5 > 5.1, 1 m/s");
        _world.Leave(body);
        AssertChanges("Gone: 5.1 > 5.1, 0 m/s");
        _world.Return(body);
        _world.Remove(idle);
        AssertChanges("Put: 5.1 > 5.1, 0 m/s", "Gone: 9 > 9, 0 m/s");
    }

    [TestMethod]
    public void HostReadsTurnsWithoutACauseAndOnceThatTheyAreDone()
    {
        _turnRate = 5;
        EntityId body = CreateAt(0);
        Run(1);
        _world.Attach(body, new Face(facing: 0.8f));

        foreach (float facing in (float[])[0.5f, 0.8f, 0.8f])
        {
            AssertChanges("None: 0 > 0, 0 m/s");
            Assert.AreEqual(facing, _world.BodyChanges[0].Facing, 1e-5f);
        }
        AssertChanges();
    }

    [TestMethod]
    [DataRow("hold")]
    [DataRow("kill")]
    [DataRow("end")]
    public void HostReadsOnceThatABodyHasStopped(string what)
    {
        EntityId body = CreateAt(0);
        EntityId walk = _world.Attach(body, new Walk(At(5), speed: 1));
        Run(5);
        switch (what)
        {
            case "hold":
                _world.Attach(body, new ClaimerParameters(_stunned.Name));
                break;
            case "kill":
                _world.Request(_life.Kill, new Kill(body));
                break;
            case "end":
                _world.End(walk);
                break;
        }

        AssertChanges("None: 0.5 > 0.5, 0 m/s");
        AssertChanges();
    }

    [TestMethod]
    public void HostReadsEveryBodyAfterALoad()
    {
        CreateAt(0);
        Run(5, isLoaded: true);

        Assert.AreEqual(BodyChangeCauses.Put, _world.BodyChanges.Single().Causes);
    }

    [TestMethod]
    public void NobodyWalksWithoutANavigator()
    {
        _world = new World(_schema, TicksPerSecond, seed: 1);
        EntityId body = CreateAt(0);
        EntityId walk = _world.Attach(body, new Walk(At(1), speed: 1));
        _world.PutBodies([new(body, At(3))]);

        Run(5);

        Assert.IsFalse(_world.Exists(walk));
        Assert.IsEmpty(_told, "It was refused, and so never began.");
        Assert.AreEqual(At(3), _world.View.GetPlace(body));
    }

    private void AssertChanges(params string[] expected)
    {
        _world.Step();
        Assert.AreSequenceEqual(expected, _world.BodyChanges.Select(change => string.Create(
            CultureInfo.InvariantCulture,
            $"{change.Causes}: {change.PlaceBefore.Position.X:0.##} > {change.Place.Position.X:0.##}, {change.Velocity.X:0.##} m/s")));
    }

    private static NavigationPlace At(float x) => new(new Vector3(x, 0, 0));

    private EntityId CreateAt(float x, float radius = 0.4f) => CreateAt(At(x), radius);

    private EntityId CreateAt(NavigationPlace place, float radius = 0.4f)
    {
        EntityId body = _world.Create(new NewEntity
        {
            Body = new CylinderShape(radius, 1.8f),
            Place = place,
            States = [_life.WithFull()],
            Rules = [new ListenerParameters()],
        });
        _bodies.Add(body);
        return body;
    }

    private void Run(int steps, bool isLoaded = false)
    {
        for (int step = 0; step < steps; step++)
        {
            _world.Step();
            if (isLoaded)
            {
                StateSnapshot snapshot = _world.CreateSnapshot();
                _world.CopyTo(snapshot);
                using MemoryStream json = new();
                using (Utf8JsonWriter writer = new(json))
                {
                    snapshot.Write(writer);
                }
                _world = World.Load(_schema, json.ToArray(), navigator: _ground, avoidance: _avoidance);
                _world.ThrowsOnRuleError = true;
            }
        }
    }

    private sealed record ListenerParameters : RuleParameters;

    private sealed class Listener(WalkTests test) : Rule<ListenerParameters>, IReactTo<WalkBegan>, IReactTo<WalkEnded>, IReactTo<Faced>
    {
        private readonly WalkTests _test = test;

        protected internal override SleepReasons GetStaysAwakeWhile(ListenerParameters parameters) =>
            SleepReasons.OwnerDead | SleepReasons.OwnerAway;

        public void React(RuleContext rule, in WalkBegan happened) => _test._setOut.Add(happened.Walk);

        public void React(RuleContext rule, in Faced happened) =>
            _test._told.Add($"{_test._bodies.IndexOf(rule.Owner)} faces it: {rule.World.GetFacing(rule.Owner):0.##}");

        public void React(RuleContext rule, in WalkEnded happened)
        {
            WorldView world = rule.World;
            string places = string.Join(' ', _test._bodies.Select(
                body => world.GetPlace(body).Position.X.ToString("0.##", CultureInfo.InvariantCulture)));
            string by = happened.NewWalk == default ? "" : world.Exists(happened.NewWalk) ? " by the new one" : " by nobody";
            int walking = _test._bodies.Count(body => world.Has(body, _test._movement.Moves));
            _test._told.Add($"{_test._bodies.IndexOf(rule.Owner)} {happened.Result}{by}: {places}, {walking} walk");
        }
    }

    private sealed record ClaimerParameters(string Kind, int Priority = 1) : RuleParameters;

    private sealed class Claimer(WalkTests test) : Rule<ClaimerParameters>
    {
        private readonly WalkTests _test = test;

        protected internal override IEnumerable<Claim> GetClaims(ClaimerParameters parameters, EntityId owner) =>
            parameters.Kind == _test._places.Name ? [_test._places.On(owner, new PlaceAround(0, AttackDistance, 0.5f))]
            : [(parameters.Kind == _test._stunned.Name ? _test._stunned : _test._movement.Moves).On(owner, parameters.Priority)];
    }

    private sealed record SlowedParameters : RuleParameters;

    private sealed class Slowed : Rule<SlowedParameters>, IContribute<MoveSpeed>
    {
        public void Contribute(RuleAnswer rule, in MoveSpeed question, Role role, Contributions contributions) =>
            contributions.Multiply(0.5);
    }

    private sealed class Full : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    // Open ground, with borders only where a test has walls.
    private sealed class FlatGround : INavigator
    {
        public const float MissingFrom = 1000;

        private bool _isClear = true;

        public PathStatus Answer { get; set; } = PathStatus.Found;

        public bool IsBlocked { get; set; }

        /// <summary>How far the ground goes along X and Z. Two walls meet there.</summary>
        public Vector3 Walls { get; set; } = new(float.PositiveInfinity);

        /// <summary>Nobody can stand before this along X.</summary>
        public float StandsFrom { get; set; } = float.NegativeInfinity;

        // Where somebody can stand.
        public Func<Vector3, bool> IsOpen { get; set; } = static _ => true;

        public int PathsFound { get; private set; }

        public int Searches { get; private set; }

        public int NodesOfASearch { get; set; } = 100;

        public long VisitedNodes { get; private set; }

        public List<float> SearchedFrom { get; } = [];

        // No straight line is known to be clear, so that everybody searches.
        public bool HidesLines { get; set; }

        public long Revision { get; private set; }

        public long Additions { get; private set; }

        // Ground comes where somebody could only get near.
        public void Add()
        {
            Additions++;
            Answer = PathStatus.Found;
        }

        // Every path that was found until now no longer holds.
        public void Close()
        {
            Revision++;
            _isClear = false;
        }

        public void ShutFrom(float x)
        {
            Revision++;
            IsOpen = place => place.X < x;
        }

        // On the way to each goal.
        public NavigationPlace? Corner { get; set; }

        public List<int> AgentTypes { get; } = [];

        public int AddAgentType(NavigationAgentType agentType) => agentType == Person ? 3 : 4;

        public PathResult FindPath(in PathRequest request, List<NavigationPlace> corners)
        {
            corners.Clear();
            Searches++;
            VisitedNodes += NodesOfASearch;
            SearchedFrom.Add(request.Start.Position.X);
            AgentTypes.Add(request.AgentType);
            PathStatus answer = !IsOpen(request.Goals[0].Position) ? PathStatus.NoWay
                : request.Goals[0].Position.X < MissingFrom ? Answer : PathStatus.NotYet;
            if (answer is not (PathStatus.Found or PathStatus.NearestReachable))
            {
                return new(answer, -1, 0, 0);
            }
            _isClear = true;
            PathsFound++;
            // Of several goals it chooses the next one each time.
            int chosen = (PathsFound - 1) % request.Goals.Length;
            float length = AddLine(request.Start, request.Goals[chosen], request.Range, corners);
            if (Corner is { } corner)
            {
                corners.Insert(1, corner);
            }
            return new(Answer, chosen, length, length);
        }

        public void AddHeights(int agentType, List<NavigationPlace> corners)
        {
        }

        private static float AddLine(NavigationPlace start, NavigationPlace goal, float range, List<NavigationPlace> corners)
        {
            Vector3 way = goal.Position - start.Position;
            float length = Math.Max(0, way.Length() - range);
            corners.AddRange([start, new(length > 0 ? start.Position + (Vector3.Normalize(way) * length) : start.Position)]);
            return length;
        }

        public bool IsClear(int agentType, ReadOnlySpan<NavigationPlace> corners)
        {
            AgentTypes.Add(agentType);
            foreach (NavigationPlace corner in corners)
            {
                if (!IsOpen(corner.Position) || corner.Position.X >= MissingFrom)
                {
                    return false;
                }
            }
            return !HidesLines && _isClear && Answer == PathStatus.Found;
        }

        public NavigationPlace MoveAlong(int agentType, NavigationPlace start, Vector3 target)
        {
            Vector3 way = target - start.Position;
            float share = Math.Min(
                way.X > 0 ? Math.Min(1, (Walls.X - start.Position.X) / way.X) : 1,
                way.Z > 0 ? Math.Min(1, (Walls.Z - start.Position.Z) / way.Z) : 1);
            return IsBlocked ? start : new(share < 1 ? start.Position + (way * share) : target);
        }

        public bool TryLocate(int agentType, NavigationPlace place, out NavigationPlace ground)
        {
            ground = place;
            return true;
        }

        public bool CanStand(int agentType, NavigationPlace place, float radius) =>
            place.Position.X >= StandsFrom && IsOpen(place.Position);

        public bool CanReach(int agentType, NavigationPlace start, NavigationPlace goal, float range) =>
            throw new NotSupportedException();

        public int FindEdges(int agentType, NavigationPlace place, float radius, Span<GroundEdge> edges)
        {
            int count = 0;
            if (Walls.X - place.Position.X <= radius)
            {
                edges[count++] = new(new(Walls.X, 0, -100), new(Walls.X, 0, Walls.Z));
            }
            if (Walls.Z - place.Position.Z <= radius)
            {
                edges[count++] = new(new(-100, 0, Walls.Z), new(Walls.X, 0, Walls.Z));
            }
            return count;
        }

        public bool SetObstacle(ulong key, in NavigationObstacle obstacle) => throw new NotSupportedException();

        public bool RemoveObstacle(ulong key) => throw new NotSupportedException();

        public void SetClosed(ulong key, bool closed) => throw new NotSupportedException();
    }
}

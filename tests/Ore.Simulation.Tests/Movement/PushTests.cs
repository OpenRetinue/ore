// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Definitions;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Tests.Movement;

/// <summary>Those who are pushed, pulled and lifted, and those who fall. A terrace 6 m high reaches from -20 to 0 along x, and the ground at its foot from 0 to 20. Everybody has 100
/// life, and a fall does 10 harm for each metre beyond 3.</summary>
[TestClass]
public sealed class PushTests
{
    private const float Terrace = 6;
    private const float Radius = 0.4f;

    private static readonly NavigationMesh Cliff = NavigationMesh.Build(
        new NavigationGeometry
        {
            Vertices =
            [
                new(-20, Terrace, -10), new(-20, Terrace, 10), new(0, Terrace, 10), new(0, Terrace, -10),
                new(0, 0, -10), new(0, 0, 10), new(20, 0, 10), new(20, 0, -10),
            ],
            Triangles = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7],
            TriangleLayers = [1, 1, 1, 1],
        },
        new NavigationMeshSettings());

    private sealed class Hundred : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 100;
    }

    private sealed record Heavy(string Kind) : RuleParameters;

    private sealed class HeavyRule : Rule<Heavy>, IContribute<PushResistance>
    {
        public void Contribute(RuleAnswer rule, in PushResistance question, Role role, Contributions to)
        {
            if (role.IsTarget && question.Kind == Parameters(rule).Kind)
            {
                to.Add(1);
            }
        }
    }

    private sealed record Unmoved : RuleParameters;

    /// <summary>Refuses what a lift, a ragdoll and a hold have attached, as a rule of a game can.</summary>
    private sealed class UnmovedRule : Rule<Unmoved>, IRefuse<Attach>
    {
        public Refusal? Refuse(RuleAnswer rule, in Attach request, Role role) =>
            role.IsTarget && request.Parameters is not (Lift or Ragdoll or Hold) ? new Refusal("nothing moves them") : null;
    }

    /// <summary>A parapet along the edge of the terrace.</summary>
    private sealed class Parapet : ISolidGround
    {
        public bool IsClear(Vector3 start, Vector3 target) => (start.X < 0) == (target.X < 0);

        public bool TryFindGround(Vector3 point, float reach, out GroundHit ground) => throw new NotSupportedException();

        public bool SweepSphere(Vector3 start, Vector3 displacement, float radius, out SolidHit hit)
        {
            hit = default;
            return false;
        }
    }

    /// <summary>A ceiling 3 m above the terrace.</summary>
    private sealed class Ceiling : ISolidGround
    {
        public bool IsClear(Vector3 start, Vector3 target) => true;

        public bool TryFindGround(Vector3 point, float reach, out GroundHit ground) => throw new NotSupportedException();

        public bool SweepSphere(Vector3 start, Vector3 displacement, float radius, out SolidHit hit)
        {
            float fraction = (Terrace + 3 - radius - start.Y) / displacement.Y;
            hit = new(0, fraction, -Vector3.UnitY);
            return fraction is >= 0 and <= 1;
        }
    }

    private readonly List<Landed> _landed = [];
    private readonly List<Collided> _collided = [];
    private WorldPhysics? _physics;
    private GameSetup _setup = null!;
    private RuleSchema _schema = null!;
    private Life _life = null!;
    private World _world = null!;
    private EntityId _pusher;

    [TestMethod]
    [DataRow("nothing", 70)]
    [DataRow("stun", 70)]
    [DataRow("kill", 0)]
    public void WhoeverIsPushedOverAnEdgeFallsToTheGroundBelowAndIsHarmed(string onTheWay, double lifeLeft)
    {
        Start();
        EntityId body = Create(-2);
        _world.Attach(new Attach(body, From(-4, 3) with { FallsOverEdges = true, StoppedBy = "stunned" }) { Source = _pusher });
        for (int step = 0; !(_world.View.TryGetJump(body, out CurrentJump jump) && jump.Share > 0); step++)
        {
            Assert.IsLessThan(20, step, "it never falls");
            Run(1);
        }

        Run(3);
        Assert.IsTrue(_world.View.TryGetJump(body, out CurrentJump fall) && fall.IsFall);
        Assert.IsLessThan(Terrace - 0.1f, PlaceOf(body).Y);
        if (onTheWay == "stun")
        {
            _world.Attach(body, new Hold { Condition = "stunned" });
        }
        else if (onTheWay == "kill")
        {
            _world.Request(_life.Kill, new Kill(body));
        }
        Run(40);

        Assert.AreEqual(0, PlaceOf(body).Y, 0.1f);
        Assert.IsGreaterThan(Radius - 0.1f, PlaceOf(body).X);
        Assert.IsFalse(_world.View.TryGetJump(body, out _));
        Landed landed = _landed.Single();
        Assert.AreEqual((body, _pusher, true), (landed.Body, landed.Source, landed.IsFall));
        Assert.AreEqual(Terrace, landed.Height, 0.1f);
        Assert.AreEqual(lifeLeft, _world.View.Get(body, _life), 1.5);
    }

    [TestMethod]
    [DataRow("by default")]
    [DataRow("too deep")]
    [DataRow("parapet")]
    [DataRow("no ground")]
    public void ItStopsAtTheEdge(string why)
    {
        _physics = why == "parapet" ? new WorldPhysics(new Parapet()) : null;
        Start(mostMetersToFall: why == "too deep" ? 5 : 20);
        bool isBack = why == "no ground";
        EntityId body = Create(isBack ? -18 : -2);
        _world.Attach(body, From(isBack ? -16 : -4, 3) with { FallsOverEdges = why != "by default" });

        Run(20);

        Assert.AreEqual(0, Vector3.Distance(new(isBack ? -20 + Radius : -Radius, Terrace, 0), PlaceOf(body)), 0.2f);
        Assert.IsEmpty(_landed);
        Assert.AreEqual(100, _world.View.Get(body, _life));
    }

    [TestMethod]
    [DataRow(false, false, 100)]
    [DataRow(true, false, 70)]
    [DataRow(true, true, 100)]
    public void AJumpOfOnesOwnHarmsOnlyWhereTheFileSaysSo(bool countsJumps, bool isHarmless, double lifeLeft)
    {
        Start(countsJumps: countsJumps);
        EntityId body = Create(-2);
        _world.Attach(body, new Jump(new(new(3, 0, 0)), seconds: 1, height: 1) { IsHarmless = isHarmless });

        Run(12);

        Assert.IsFalse(_landed.Single().IsFall);
        Assert.AreEqual(lifeLeft, _world.View.Get(body, _life), 1.5);
    }

    [TestMethod]
    [DataRow("stun first", null, 4)]
    [DataRow("same step", null, 4)]
    [DataRow("stun first", "stunned", 0)]
    [DataRow("in the middle", "stunned", 2)]
    public void AThrowAndAStunBothGoOnUnlessTheThrowIsStopped(string order, string? stoppedBy, float metres)
    {
        Start();
        EntityId body = Create(-15);
        void Stun() => _world.Attach(body, new Hold { Condition = "stunned", Seconds = 3 });
        if (order != "in the middle")
        {
            Stun();
        }
        if (order == "stun first")
        {
            Run(2);
        }
        _world.Attach(body, new Push(At(-16), 4, 4, seconds: 1) { IsEven = true, StoppedBy = stoppedBy });
        if (order == "in the middle")
        {
            Run(5);
            Stun();
        }
        Run(12);

        Assert.AreEqual(-15 + metres, PlaceOf(body).X, 0.1f);
        Assert.IsTrue(_world.View.Has(body, _stunned), "the stun goes on");
    }

    [TestMethod]
    [DataRow(2f, 0f, -12f)]
    [DataRow(9f, 0f, -10f)]
    [DataRow(9f, 1.5f, -11.5f)]
    [DataRow(9f, 7f, -14f)]
    [DataRow(0f, 0f, -14f)]
    public void APullEndsBeforeThePlaceAndNeverGoesPastIt(float metres, float nearEnough, float end)
    {
        Start();
        EntityId body = Create(-14);
        _world.Attach(body, new Push(At(-10), metres, metres, seconds: 0.4f) { IsPull = true, NearEnough = nearEnough });

        Run(8);

        Assert.AreEqual(end, PlaceOf(body).X, 0.01f);
    }

    [TestMethod]
    [DataRow(0f, 0f, true, false, 0f, 3f)]
    [DataRow(0.49f, 0f, true, false, -3f, 0f)]
    [DataRow(0.49f, 0.5f, true, false, 0f, 3f)]
    [DataRow(0.51f, 0.5f, true, false, -3f, 0f)]
    [DataRow(0.49f, 0.5f, true, true, 0f, 3f)]
    [DataRow(0f, 0f, false, false, 0f, 0f)]
    public void WhoeverIsNearerToThePlaceIsPushedAlongAnAngle(float distance, float nearerThan, bool hasAngle, bool isInTheAir, float x, float z)
    {
        Start();
        EntityId body = Create(-10);
        if (isInTheAir)
        {
            _world.Attach(body, new Lift { Height = 1.5f });
            Run(5);
        }

        _world.Attach(body, new Push(At(-10 + distance), 3, 3, seconds: 0.4f) { NearerThan = nearerThan, Along = hasAngle ? 0 : null });
        Run(10);

        Assert.AreEqual(0, Vector3.Distance(new(-10 + x, Terrace, z), PlaceOf(body)), 0.15f);
    }

    [TestMethod]
    public void WhoeverStandsAtThePlaceIsNotPushedAndTheLengthIsDrawnBetweenTwo()
    {
        Start();
        EntityId[] bodies = [.. Enumerable.Range(-9, 18).Select(z => Create(-15, z))];
        foreach (EntityId body in bodies)
        {
            Vector3 place = PlaceOf(body);
            _world.Attach(body, new Push(new(body == bodies[0] ? place : place - Vector3.UnitX), 2, 5, seconds: 0.1f) { IsSecondsPerMeter = true, IsEven = true });
        }

        Run(3);
        Assert.AreEqual(-12, PlaceOf(bodies[1]).X, 0.1f, "10 m/s, however far it goes");
        Run(8);

        float[] ways = [.. bodies.Skip(1).Select(body => PlaceOf(body).X + 15)];
        Assert.AreEqual(-15, PlaceOf(bodies[0]).X);
        Assert.IsTrue(Array.TrueForAll(ways, static way => way is >= 1.99f and <= 5.01f), string.Join(' ', ways));
        Assert.IsGreaterThan(1, ways.Max() - ways.Min());
    }

    [TestMethod]
    public void ARuleCanResistOneKindOfPush()
    {
        Start();
        EntityId body = Create(-15);
        _world.Attach(body, new Heavy("wind"));
        _world.Attach(body, new Push(At(-16), 2, 2, seconds: 0.2f) { Kind = "wind" });
        Run(4);
        Assert.AreEqual(-15, PlaceOf(body).X);

        _world.Attach(body, new Push(At(-16), 2, 2, seconds: 0.2f) { Kind = "blast" });
        Run(4);

        Assert.AreEqual(-13, PlaceOf(body).X, 0.01f);
    }

    [TestMethod]
    [DataRow("time", 9.9, 80)]
    [DataRow("end", 9.9, 80)]
    [DataRow("slam", 14.1, 80)]
    [DataRow("kill", 9.9, 0)]
    [DataRow("put", 0, 100)]
    [DataRow("leave", 0, 100)]
    [DataRow("stronger mover", 0, 100)]
    public void WhoeverIsLiftedHangsInTheAirAndComesDownOnceNothingHoldsThem(string end, double speed, double lifeLeft)
    {
        Start();
        EntityId body = Create(-10);
        _world.Attach(new Attach(body, new Lift { Height = 5, Seconds = end == "time" ? 0.8f : null }) { Source = _pusher });
        Run(6);
        Assert.IsTrue(_world.View.IsAloft(body));
        Assert.AreEqual(Terrace + 5, PlaceOf(body).Y, 0.01f);
        Assert.AreEqual(Terrace, _world.View.GetPlaceOnGround(body).Position.Y, 0.1f);

        switch (end)
        {
            case "end":
                List<EntityId> rules = [];
                _world.View.FindRules(body, rules);
                _world.End(rules.Single(rule => _world.View.GetParameters(rule) is Lift));
                break;
            case "slam":
                _world.Attach(new Attach(body, new LetFall { Speed = 10 }) { Source = _pusher });
                break;
            case "kill":
                _world.Request(_life.Kill, new Kill(body));
                break;
            case "put":
                _world.PutBodies([new(body, At(-5))]);
                break;
            case "leave":
                _world.Leave(body);
                break;
            case "stronger mover":
                _world.Attach(body, new Fling(0, 0.01f, 0.1f) { Priority = 200 });
                break;
        }
        Run(20);

        Assert.IsFalse(_world.View.IsAloft(body));
        Assert.AreEqual(0, Vector3.Distance(new(end == "put" ? -5 : -10, Terrace, 0), PlaceOf(body)), 0.1f);
        Assert.AreEqual(lifeLeft, _world.View.Get(body, _life), 1.5);
        Assert.HasCount(speed > 0 ? 1 : 0, _landed);
        foreach (Landed landed in _landed)
        {
            Assert.AreEqual((_pusher, true), (landed.Source, landed.IsFall));
            Assert.AreEqual(speed, landed.Speed, 0.2);
        }
    }

    [TestMethod]
    public void ALiftStopsBelowACeilingDoesNotAddUpAndCanBeResisted()
    {
        _physics = new WorldPhysics(new Ceiling());
        Start();
        EntityId below = Create(-10);
        EntityId twice = Create(-14);
        EntityId heavy = Create(-6);
        _world.Attach(heavy, new Heavy("wind"));
        _world.Attach(below, new Lift { Height = 5 });
        _world.Attach(twice, new Lift { Height = 1 });
        _world.Attach(twice, new Lift { Height = 0.5f });
        _world.Attach(heavy, new Lift { Height = 1, Kind = "wind" });

        Run(8);

        Assert.AreEqual(Terrace + 3 - 1.8f, PlaceOf(below).Y, 0.01f);
        Assert.AreEqual(Terrace + 0.5f, PlaceOf(twice).Y, 0.01f);
        Assert.AreEqual(Terrace, PlaceOf(heavy).Y, 0.01f);

        List<EntityId> rules = [];
        _world.View.FindRules(twice, rules);
        _world.End(rules.Single(rule => _world.View.GetParameters(rule) is Lift));
        _world.Attach(twice, new Lift { Height = 0.8f });
        Run(8);
        Assert.AreEqual(Terrace + 0.8f, PlaceOf(twice).Y, 0.01f);
        Assert.IsEmpty(_landed, "nobody falls in between");
    }

    [TestMethod]
    [DataRow("lift")]
    [DataRow("ragdoll")]
    [DataRow("hold")]
    public void WhatARuleOfTheGameRefusesDoesNotStayWithoutAnEffect(string what)
    {
        Start(entities: "[]");
        EntityId body = Create(-10);
        _world.Attach(body, new Unmoved());

        EntityId rule = _world.Attach(body, what switch
        {
            "lift" => new Lift { Height = 1 },
            "ragdoll" => new Ragdoll { Condition = "stunned" },
            _ => new Hold { Condition = "stunned" },
        });
        Run(1);

        Assert.IsFalse(_world.View.Exists(rule));
    }

    [TestMethod]
    public void WhoeverIsThrownFromTheAirComesDownAlongTheWayAndWhoeverFallsCanBeCaught()
    {
        Start();
        EntityId thrown = Create(-2);
        EntityId caught = Create(-2, 4);
        _world.Attach(thrown, new Lift { Height = 2 });
        _world.Attach(caught, new Push(new(new(-4, Terrace, 4)), 3, 3, seconds: 0.4f) { FallsOverEdges = true });
        for (int step = 0; !(_world.View.TryGetJump(caught, out CurrentJump jump) && jump.Share > 0.3f); step++)
        {
            Assert.IsLessThan(20, step, "it never falls");
            Run(1);
        }
        _world.Attach(caught, new Lift { Height = 4 });
        _world.Attach(thrown, From(-4, 5));
        Run(16);

        Assert.AreEqual(4, PlaceOf(caught).Y, 0.1f);
        Assert.AreEqual(0, Vector3.Distance(new(3, 0, 0), PlaceOf(thrown)), 0.2f);
        Assert.AreEqual((thrown, Terrace + 2), (_landed.Single().Body, MathF.Round(_landed.Single().Height)));
        Assert.AreEqual(12.5f, _landed.Single().Speed, 0.2f, "as fast as from rest");
    }

    [TestMethod]
    public void WhoeverIsLiftedMovesAsFastAndAsFarAsTheLiftAllowsAndNotOverAnEdge()
    {
        Start();
        EntityId holder = Create(-14);
        EntityId near = Create(-12);
        EntityId free = Create(-3, 6);
        EntityId still = Create(-12, -6);
        _world.Attach(new Attach(near, new Lift { Height = 1, MoveSpeed = 2, MoveRange = 6 }) { Source = holder });
        _world.Attach(new Attach(free, new Lift { Height = 1, MoveSpeed = 5 }) { Source = holder });
        _world.Attach(new Attach(still, new Lift { Height = 1 }) { Source = _pusher });
        Run(5);
        Assert.AreEqual("ore:not-aloft", Check(holder));
        Assert.IsTrue(_world.View.TryFindLiftedBy(holder, out EntityId last) && last == free);
        Assert.AreEqual("ore:not-movable", Check(still));

        _world.Request(_movement.MoveLifted, new MoveLifted(near, At(-4)));
        _world.Request(_movement.MoveLifted, new MoveLifted(free, new(new(5, 0, 6))));
        Run(10);
        Assert.AreEqual(-10, PlaceOf(near).X, 0.05f);
        Run(20);
        Assert.AreEqual(0, Vector3.Distance(new(-8, Terrace + 1, 0), PlaceOf(near)), 0.1f);
        Assert.AreEqual(Terrace + 1, PlaceOf(free).Y, 0.1f);
        Assert.IsInRange(-1.5f, 0, PlaceOf(free).X);

        _world.PutBodies([new(holder, At(-18))]);
        _world.Request(_movement.MoveLifted, new MoveLifted(near, At(-4)));
        Run(5);
        Assert.AreEqual(-8, PlaceOf(near).X, 0.05f);

        string? Check(EntityId who) => _world.Check(_movement.MoveLifted, new MoveLifted(who, At(-4)))?.Kind.ToString();
    }

    [TestMethod]
    public void WhoeverIsThrownFromTheAirStrikesTheFirstInTheWayAndFallsThere()
    {
        Start();
        EntityId thrown = Create(-12);
        EntityId beside = Create(-11.15f);
        EntityId dead = Create(-9);
        EntityId struck = Create(-7);
        EntityId behind = Create(-5.5f);
        _world.Request(_life.Kill, new Kill(dead));
        _world.Attach(thrown, new Lift { Height = 1.5f });
        Run(5);
        _world.Attach(new Attach(thrown, From(-14, 9)) { Source = _pusher });
        Run(12);

        Collided collided = _collided.Single();
        Assert.AreEqual((thrown, struck, _pusher), (collided.Body, collided.Other, collided.Source));
        Assert.IsInRange(15, 20, collided.Speed);
        Assert.AreEqual(100 - collided.Speed, _world.View.Get(thrown, _life), 0.1);
        Assert.AreEqual(100 - collided.Speed, _world.View.Get(struck, _life), 0.1);
        Assert.AreEqual((100, 100), (_world.View.Get(beside, _life), _world.View.Get(behind, _life)));
        Assert.AreEqual(thrown, _landed.Single().Body);
        Assert.AreEqual(Terrace, PlaceOf(thrown).Y, 0.1f);
        Assert.IsInRange(-9, -6, PlaceOf(thrown).X);
    }

    // They stand 6 m beside the way of the throw, and their hitbox is on it.
    [TestMethod]
    public void WhoeverIsThrownStrikesAHitboxThatStandsApart()
    {
        Start();
        EntityId thrown = Create(-12);
        EntityId struck = _world.Create(new NewEntity
        {
            States = [_life.WithFull()],
            Body = new CylinderShape(Radius, 1.8f),
            Hitbox = new Hitbox(0.5f, 3) { Offset = new BodyOffset { Ahead = -6 } },
            Place = new(new Vector3(-7, Terrace, 6)),
        });
        _world.Attach(thrown, new Lift { Height = 1.5f });
        Run(5);
        _world.Attach(new Attach(thrown, From(-14, 9)) { Source = _pusher });
        Run(12);

        Assert.AreEqual((thrown, struck), (_collided.Single().Body, _collided.Single().Other));
    }

    [TestMethod]
    public void WhoeverRunsTowardsAThrownBodyIsStruckWhereTheyMeetAlsoIfTheThrowerIsGone()
    {
        Start();
        EntityId thrower = Create(-16);
        EntityId thrown = Create(-12);
        EntityId runner = Create(-2);
        _world.Attach(thrown, new Lift { Height = 1.5f });
        Run(5);
        _world.Attach(new Attach(thrown, From(-14, 9)) { Source = thrower });
        _world.Attach(runner, new Walk(At(-12), speed: 10));
        Run(1);
        _world.Attach(thrower, new Remove());
        Run(12);

        Collided collided = _collided.Single();
        Assert.IsFalse(_world.View.Exists(thrower));
        Assert.AreEqual((thrown, runner), (collided.Body, collided.Other));
        Assert.IsInRange(27, 29, collided.Speed);
        Assert.IsInRange(-6.7f, -5.5f, PlaceOf(thrown).X);
        Assert.AreEqual(100 - collided.Speed, _world.View.Get(runner, _life), 0.1);
    }

    [TestMethod]
    [DataRow("push", "metres=2", null)]
    [DataRow("push", "least=1 most=2 secondsPerMetre=0.1 kind=wind stoppedBy=stunned", null)]
    [DataRow("push", "", "needs 'metres'")]
    [DataRow("pull", "", null)]
    [DataRow("pull", "least=2", "go together")]
    [DataRow("pull", "least=2 most=1", "above its 'most'")]
    [DataRow("push", "metres=2 least=1 most=2", "either 'metres'")]
    [DataRow("push", "metres=2 seconds=1 secondsPerMetre=1", "either 'seconds'")]
    [DataRow("push", "metres=2 kind=water", "a kind of push")]
    [DataRow("push", "metres=2 stoppedBy=bored", "a condition of the game")]
    [DataRow("push", "metres=2 along=target", null)]
    [DataRow("push", "metres=2 nearerThan=0.5", "'nearerThan' needs 'along'")]
    [DataRow("pull", "along=target", "has no 'along'")]
    public void WhatACommandCannotDoIsFoundWhenContentLoads(string command, string given, string? problem)
    {
        Start();
        string[] names = ["metres", "least", "most", "seconds", "secondsPerMetre", "isEven", "faces", "fallsOverEdges", "stoppedBy", "kind", "nearerThan", "along"];
        Dictionary<string, string> values = given.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToDictionary(static one => one.Split('=')[0], static one => one.Split('=')[1]);
        Dictionary<string, string> arguments = new(values) { ["who"] = "target", [command == "push" ? "from" : "towards"] = "[0, 0, 0]" };
        Assert.IsEmpty(values.Keys.Except(names));

        string? found = _setup.Commands.TryRead(command, arguments.ToDictionary(static one => one.Key, static one => JsonSerializer.SerializeToElement(one.Value)), out _, out string? why) ? null : why;

        if (problem is null)
        {
            Assert.IsNull(found);
        }
        else
        {
            Assert.Contains(problem, found!);
        }
    }

    [TestMethod]
    [DataRow(""" "rule": "ore:lift", "height": 1 """)]
    [DataRow(""" "rule": "ore:push", "place": [0, 0, 0], "least": 1, "most": 1, "seconds": 1 """)]
    [DataRow(""" "rule": "ore:ragdoll", "condition": "stunned" """)]
    public void ARuleWithAKindOfPushThatNobodyDeclaredIsAProblem(string rule)
    {
        string entities = $$"""[{ "id": "known", "rules": { "a": { {{rule}}, "kind": "wind" } } }, { "id": "unknown", "rules": { "a": { {{rule}}, "kind": "water" } } }]""";
        GameSetup setup = SetUp(entities: entities);

        Assert.IsFalse(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems));

        ContentProblem problem = Assert.ContainsSingle(problems);
        Assert.AreEqual("$[1].rules.a.kind", problem.JsonPath);
        Assert.Contains("'water'", problem.Message);
    }

    private ConditionKind _stunned = null!;
    private BodyMovement _movement = null!;

    private static NavigationPlace At(float x) => new(new(x, Terrace, 0));

    private static Push From(float x, float metres) => new(At(x), metres, metres, seconds: 0.4f);

    private void Start(float mostMetersToFall = 20, bool countsJumps = false, string? entities = null)
    {
        GameSetup setup = _setup = SetUp(mostMetersToFall, countsJumps, entities);
        Assert.IsTrue(setup.TryBuild(out _schema!, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        _world = new World(_schema, ticksPerSecond: 10, seed: 1, navigator: new DotRecastNavigator(Cliff), physics: _physics) { ThrowsOnRuleError = true };
        Listen();
        _pusher = Create(-19, 8);
    }

    private GameSetup SetUp(float mostMetersToFall = 20, bool countsJumps = false, string? entities = null)
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["combat/falls.json"] = $$"""{ "amount": "fall_height > 3 ? (fall_height - 3) * 10 : 0", "impact": "impact_speed", "countsJumps": {{(countsJumps ? "true" : "false")}} }""",
            ["entities/all.json"] = entities ?? "[]",
        });
        _life = setup.Rules.AddLife(new Hundred());
        setup.Facts.AddRole("target");
        setup.AddFallHarm(_life);
        _movement = setup.Rules.AddMovement(new MovementOptions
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
            AgentTypes = [new() { Radius = Radius, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
            MostMetersToFall = mostMetersToFall,
        });
        _stunned = setup.Rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true });
        setup.AddHolds(_stunned);
        setup.AddOrderCommands(setup.Rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } }), pushKinds: ["wind", "blast"]);
        setup.Rules.AddRule("heavy", 1, new HeavyRule());
        setup.Rules.AddRule("unmoved", 1, new UnmovedRule());
        if (entities is not null)
        {
            setup.AddEntities();
            setup.AddRagdolls();
        }
        return setup;
    }

    private EntityId Create(float x, float z = 0) => _world.Create(new NewEntity
    {
        States = [_life.WithFull()],
        Body = new CylinderShape(Radius, 1.8f),
        Place = new(new Vector3(x, Terrace, z)),
    });

    private Vector3 PlaceOf(EntityId who)
    {
        _world.Land();
        return _world.View.GetPlace(who).Position;
    }

    // Saves and loads the world after each step.
    private void Run(int steps)
    {
        for (; steps > 0; steps--)
        {
            _world.Step();
            _world.Events.Deliver();
            StateSnapshot snapshot = _world.CreateSnapshot();
            _world.CopyTo(snapshot);
            using MemoryStream json = new();
            using (Utf8JsonWriter writer = new(json))
            {
                snapshot.Write(writer);
            }
            _world = World.Load(_schema, json.ToArray(), navigator: new DotRecastNavigator(Cliff), physics: _physics);
            _world.ThrowsOnRuleError = true;
            Listen();
        }
    }

    private void Listen()
    {
        _world.Events.Listen<Landed>(told => _landed.Add(told.Event));
        _world.Events.Listen<Collided>(told => _collided.Add(told.Event));
    }
}

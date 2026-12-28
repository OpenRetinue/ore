// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Text.Json;
using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Content;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Godot.Tests;

[TestClass]
public sealed partial class WorldHostTests : IDisposable
{
    private const int StepsPerSecond = 60;
    private static readonly StackId Line = new("orders") { IsLine = true };

    private static readonly MovementOptions Movement = new()
    {
        Walks = new WalkSettings
        {
            LeastProgressMeters = 0.05f,
            WaitSeconds = 1,
            ForceSeconds = 1,
            StallSeconds = 10,
            BlockedSeconds = 10,
            ArrivalMeters = 0.1f,
            NearGoalMeters = 1,
            NearGoalSeconds = 1,
        },
        AgentTypes = [new NavigationAgentType { Radius = 0.4f, Height = 1.8f, StandingLayers = 1, PathLayers = 1 }],
    };

    private readonly RuleSchema _schema;
    private readonly Life _life;
    private readonly ActorOrders _orders;
    private readonly Dictionary<EntityId, Node3D> _made = [];
    private readonly WorldHost _host = new();
    private readonly SceneTree _tree = (SceneTree)Engine.GetMainLoop();
    private World _world;

    public WorldHostTests()
    {
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new Full());
        rules.AddMovement(Movement);
        _orders = rules.AddOrders(new OrderOptions { Line = Line });
        rules.AddProjectiles(new ProjectileOptions());
        rules.AddVolumes(new VolumeOptions());
        rules.AddRule("test:sinks", 1, new SinksRule());
        rules.AddRule("test:slow", 1, new SlowRule());
        rules.AddRule("test:slows", 1, new SlowsRule(rules.AddTimeScale()));
        _schema = rules.Build(new ContentReader());
        _world = new World(_schema, StepsPerSecond, seed: 1);
    }

    public void Dispose()
    {
        _tree.Paused = false;
        Engine.PrintErrorMessages = true;
        Engine.TimeScale = 1;
        Engine.PhysicsTicksPerSecond = StepsPerSecond;
        if (GodotObject.IsInstanceValid(_host))
        {
            _host.Free();
        }
    }

    [GodotTestMethod]
    public async Task BodiesThatArePutAppearThereAndGoOnFromThere()
    {
        EntityId body = CreateAt(0);
        Show(_world);
        List<float> drawn = [];
        // The first frames can take many ticks at once, and then nothing is drawn between two.
        for (int frame = 0; frame < 40; frame++)
        {
            if (frame % 20 == 0)
            {
                float x = 1000 + (frame * 50);
                _world.PutBodies([new(body, At(x))]);
                _world.Attach(body, new Jump(At(x + 60), seconds: 1, height: 0));
                _world.Attach(CreateAt(x), new Jump(At(x + 60), seconds: 1, height: 0));
            }
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
            drawn.AddRange(_made.Values.Select(node => node.GetGlobalTransformInterpolated().Origin.X));
        }

        Assert.DoesNotContain(x => x % 1000 > 60, drawn);
        Assert.Contains(x => Math.Abs(x - MathF.Round(x)) > 0.1f, drawn);
        Assert.AreEqual(MathF.PI / 2, _made[body].Rotation.Y, 1e-3f);
    }

    [GodotTestMethod]
    public void NodeOfABodyThatIsGoneStaysForTheEventsOfItsLastStep()
    {
        EntityId body = CreateAt(5);
        Show(_world);
        Tick();
        List<bool> found = [];
        using IDisposable listener = _world.Events.Listen<Ended>(_ => found.Add(_host.TryGetNode(body, out Node3D? _)));
        EntityId neverSeen = CreateAt(7);
        _world.PutBodies([new(body, At(50))]);
        _world.Attach(body, new Steer(0, speed: 1));
        _world.Remove(body);
        _world.Remove(neverSeen);

        Tick();

        Assert.AreSequenceEqual([true], found);
        Assert.IsTrue(_made[body].IsQueuedForDeletion());
        Assert.IsFalse(_host.TryGetNode(body, out _));
        Assert.HasCount(1, _made);
    }

    [GodotTestMethod]
    public void WorldThatIsLoadedByAHandlerInTheMiddleOfAJumpGoesOnWithNewNodes()
    {
        EntityId body = CreateAt(0);
        EntityId removed = CreateAt(20);
        Show(_world);
        _world.Attach(body, new Jump(At(6), seconds: 1, height: 2));
        for (int step = 0; step < 30; step++)
        {
            Tick();
        }
        Node3D before = _made[body];
        Vector3 place = before.Position;
        Assert.AreEqual(2, place.Y, 1e-3f);
        World loaded = Load();
        using IDisposable listener = _world.Events.Listen<Attached>(_ => Show(loaded));
        _world.Attach(body, new Jump(At(9), seconds: 1, height: 0) { Priority = 200 });
        _world.Remove(removed);

        Tick();
        Assert.AreEqual(loaded, _host.World);
        Assert.IsTrue(before.IsQueuedForDeletion());
        Assert.AreNotSame(before, _made[body]);
        Assert.IsTrue(_host.TryGetNode(removed, out _), "It is there in the world that was loaded.");
        Assert.AreEqual(place, _made[body].Position);
        Assert.AreEqual(place, _made[body].GetGlobalTransformInterpolated().Origin);

        Tick();
        Assert.IsGreaterThan(place.X, _made[body].Position.X);
        Assert.IsLessThan(place.Y, _made[body].Position.Y);
    }

    [GodotTestMethod]
    public void HandlerThatThrowsKeepsNoEventFromTheOthersAndDoesNotGoOnForEver()
    {
        EntityId body = CreateAt(0);
        EntityId other = CreateAt(5);
        Show(_world);
        Tick();
        int died = 0;
        int thrown = 0;
        using IDisposable deaths = _world.Events.Listen<Died>(_ => died++);
        using IDisposable attachments = _world.Events.Listen<Attached>(_ =>
        {
            thrown++;
            _world.TryRequest(_life.Kill, new Kill(other), out LifeChange _, out Refusal? _);
            _world.Attach(body, new Jump(At(thrown), seconds: 1, height: 0) { Priority = 1000 + thrown });
            _world.Land();
            throw new InvalidOperationException("Expected in this test.");
        });
        _world.Attach(body, new Jump(At(1), seconds: 1, height: 0));
        Engine.PrintErrorMessages = false;

        Tick();
        Assert.AreEqual(1, died);
        Assert.IsInRange(2, 100, thrown);
        int inFirst = thrown;
        Tick();
        Assert.IsGreaterThan(inFirst, thrown);
    }

    [GodotTestMethod]
    public async Task PauseStopsTimeButNotRequestsAndTheSpeedIsThatOfTheSteps()
    {
        EntityId body = CreateAt(0);
        Show(_world);
        _world.Attach(body, new Steer(MathF.PI / 2, speed: 6));
        await WaitForTicksAsync(5);
        _tree.Paused = true;
        long tick = _world.Tick;
        Vector3 place = _made[body].Position;
        Assert.IsGreaterThan(0, place.X);
        await WaitForTicksAsync(5);
        Assert.AreEqual(tick, _world.Tick);
        Assert.AreEqual(place, _made[body].Position);
        Assert.IsFalse(_made[body].CanProcess());
        _world.PutBodies([new(body, At(50))]);
        await WaitForTicksAsync(2);
        Assert.AreEqual(50, _made[body].GetGlobalTransformInterpolated().Origin.X);

        _tree.Paused = false;
        _host.SetSpeed(0.26);
        Assert.AreEqual(16, Engine.PhysicsTicksPerSecond);
        Assert.AreEqual(16.0 / StepsPerSecond, Engine.TimeScale);
        await WaitForTicksAsync(2);
        Assert.AreEqual(1.0 / StepsPerSecond, _host.GetPhysicsProcessDeltaTime(), 1e-9);
        Show(_world);
        Engine.PhysicsTicksPerSecond = StepsPerSecond;
        Assert.Throws<InvalidOperationException>(() => Show(_world));
    }

    [GodotTestMethod]
    public void RuleThatEndedBetweenTwoStepsCanBeReadWhenItsEventIsTold()
    {
        EntityId body = CreateAt(0);
        Show(_world);
        Tick();
        List<RuleParameters> ended = [];
        _world.Events.Listen<Ended>(happened => ended.Add(_world.View.GetParameters(happened.Rule)));
        Steer order = new(0, speed: 1);
        EntityId steer = _world.Attach(body, order);
        _world.Land();
        _world.End(steer);
        _world.Land();
        Tick();

        Assert.AreEqual(order, Assert.ContainsSingle(ended));
    }

    [GodotTestMethod]
    public void BodiesAreShownOnTheGroundAndNobodySnapsOnTheWay()
    {
        Terrace ground = new();
        EntityId walker = CreateAt(0);
        EntityId jumper = CreateAt(4);
        Show(_world, ground);
        Tick();
        Assert.AreEqual(0.1f, _made[walker].Position.Y, 1e-5f);
        EntityId steer = _world.Attach(walker, new Steer(MathF.PI / 2, speed: 6));
        _world.Attach(jumper, new Jump(At(8), seconds: 1, height: 0));
        float walkerBefore = 0.1f;
        for (int step = 1; step <= 60; step++)
        {
            if (step == 5)
            {
                _world = Load();
                Show(_world, ground);
                Assert.AreEqual(0.4f, _made[jumper].Position.Y, 1e-5f);
            }
            if (step == 53)
            {
                _world.End(steer);
            }
            float jumperBefore = _made[jumper].Position.Y;
            Tick();
            Assert.IsInRange(-1e-5f, 0.06f, _made[walker].Position.Y - walkerBefore);
            Assert.IsInRange(-1e-5f, 0.03f, _made[jumper].Position.Y - jumperBefore);
            walkerBefore = _made[walker].Position.Y;
        }
        Assert.AreEqual(5.2f, _made[walker].Position.X, 0.11f);
        Assert.AreEqual(0.4f, _made[jumper].Position.Y, 1e-5f);
        for (int step = 0; step < 60; step++)
        {
            Tick();
        }
        Assert.AreEqual(0.4f, _made[walker].Position.Y, 1e-5f);

        _world.PutBodies([new(walker, At(1))]);
        Tick();
        Assert.AreEqual(0.1f, _made[walker].Position.Y, 1e-5f);

        _world.Attach(walker, new Lift { Height = 2, RiseSeconds = 0.5f });
        for (int step = 0; step < 60; step++)
        {
            Tick();
            Assert.AreEqual(_world.View.GetPlace(walker).Position.Y + 0.1f, _made[walker].Position.Y, 1e-4f);
        }
        Assert.AreEqual(2.1f, _made[walker].Position.Y, 1e-3f);
    }

    private static NavigationPlace At(float x) => new(new System.Numerics.Vector3(x, 0, 0));

    private EntityId CreateAt(float x) =>
        _world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = At(x), States = [_life.WithFull()] });

    private void Show(World world, ISolidGround? ground = null)
    {
        _host.Show(world, body => _made[body] = new Node3D(), ground);
        if (!_host.IsInsideTree())
        {
            _tree.Root.AddChild(_host);
        }
    }

    private void Tick() => _host._PhysicsProcess(1.0 / StepsPerSecond);

    private async Task WaitForTicksAsync(int count)
    {
        for (int tick = 0; tick < count; tick++)
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.PhysicsFrame);
        }
    }

    private World Load()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream))
        {
            snapshot.Write(writer);
        }
        return World.Load(_schema, stream.ToArray());
    }

    // The ground is 10 cm above all places, and 40 cm from X = 5 on.
    private sealed class Terrace : ISolidGround
    {
        public bool TryFindGround(System.Numerics.Vector3 point, float reach, out GroundHit ground)
        {
            ground = new(0, point.X < 5 ? 0.1f : 0.4f, System.Numerics.Vector3.UnitY);
            return true;
        }

        public bool IsClear(System.Numerics.Vector3 start, System.Numerics.Vector3 target) => throw new NotSupportedException();

        public bool SweepSphere(
            System.Numerics.Vector3 start, System.Numerics.Vector3 displacement, float radius, out SolidHit hit) =>
            throw new NotSupportedException();
    }

    private sealed record Slows(float Scale) : RuleParameters;

    private sealed class SlowsRule(ClaimKind<float> timeScale) : Rule<Slows>, IReactTo<Attached>
    {
        private readonly ClaimKind<float> _timeScale = timeScale;

        public void React(RuleContext rule, in Attached happened) => rule.Claim(_timeScale.On(rule.World.Entity, Parameters(rule).Scale));
    }

    private sealed record Sinks : RuleParameters;

    private sealed class SinksRule : Rule<Sinks>, IMoveSolidGround
    {
        protected override Lifetime? GetLifetime(Sinks parameters) => Lifetime.UntilRemoved;

        public SolidPiece? GetSolidGround(RuleAnswer rule) =>
            new(1, new(3, -0.1f * rule.World.Tick, 0), System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, 1));
    }

    private sealed class Full : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json;
using Ore.Content;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Tests.Movement;

/// <summary>What people do on a deck of 12 m by 12 m, which ends the same whether it stands at its stop or is on its way. Beside the stop is a wide floor of the world.</summary>
[TestClass]
public sealed class MovingGroundTests
{
    private const int TicksPerSecond = 20;
    private const float Half = 6;

    private static readonly NavigationMeshSettings Settings = new();
    private static readonly NavigationMesh Ground = NavigationMesh.BuildRegions(new Dictionary<string, NavigationGeometry> { ["ground"] = FloorWithAStop() }, Settings).Single();

    private readonly HashSet<EntityId> _movable = [];
    private readonly RuleSchema _schema;
    private readonly Life _life;
    private World _world;
    private EntityId _platform;
    private Vector3 _start;

    public MovingGroundTests()
    {
        RuleSchemaBuilder rules = new();
        _life = rules.AddLife(new Full());
        rules.AddVolumes(new VolumeOptions());
        rules.AddMovement(new MovementOptions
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
            BlockingOf = (_, body) => _movable.Contains(body) ? BodyBlocking.MayBeMoved : BodyBlocking.KeepsPlace,
        });
        rules.AddRule("opens", 1, new OpensRule());
        _schema = rules.Build(new ContentReader());
        _world = CreateWorld();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "Loaded after each step")]
    public void ASceneOnADeckThatMovesAndTurnsEndsAsOnStillGround(bool isLoaded)
    {
        Vector3[] still = Play(moves: false, isLoaded: false);
        Vector3[] onTheWay = Play(moves: true, isLoaded);

        for (int who = 0; who < still.Length; who++)
        {
            Assert.AreEqual(0, GroundRunner.LengthAlongGround(still[who] - onTheWay[who]), 0.15f, $"{who}: {still[who]} and {onTheWay[who]}");
        }
    }

    [TestMethod]
    public void NobodyWhoIsSteeredOrPushedMovesOnADeckWithoutGround()
    {
        Begin(new(-60, 0, 0), hasGround: false);
        EntityId pushed = CreateOn(5.2f, 0, isMovable: true);
        EntityId steered = CreateOn(4.6f, 0);
        EntityId[] overlap = [CreateOn(0, 0, isMovable: true), CreateOn(0.3f, 0, isMovable: true)];
        EntityId[] all = [pushed, steered, .. overlap];
        Move(1, isTurning: false);
        Vector3[] before = [.. all.Select(OffsetOf)];

        for (int step = 2; step < 80; step++)
        {
            Steer(steered, precedence: 1);
            Move(step, isTurning: false);
        }

        for (int who = 0; who < all.Length; who++)
        {
            Assert.AreEqual(0, Vector3.Distance(before[who], OffsetOf(all[who])), 1e-3f, $"{who}");
        }
    }

    // All directions are those of the deck. Gives where everybody is on it in the end.
    private Vector3[] Play(bool moves, bool isLoaded)
    {
        _world = CreateWorld();
        Begin(Vector3.Zero, hasGround: true);
        EntityId steered = CreateOn(-4, -4);
        EntityId[] overlap = [CreateOn(3, -3, isMovable: true), CreateOn(3.3f, -3.1f, isMovable: true)];
        EntityId walker = CreateOn(-4, 4);
        EntityId makesWay = CreateOn(0, 4.1f, isMovable: true);
        EntityId thrown = CreateOn(1, 0);
        EntityId hit = CreateOn(3.3f, 0);
        EntityId steer = default;
        for (int step = 1; step <= 80; step++)
        {
            if (step == 2)
            {
                _world.Attach(walker, new Walk(new NavigationPlace(At(4, 4)), 3) { Precedence = 1 });
                _world.Attach(thrown, new Fling(FacingOfDeck + (MathF.PI / 2), distance: 2, seconds: 0.2f));
            }
            if (step <= 40)
            {
                EntityId use = Steer(steered);
                steer = step == 1 ? use : steer;
            }
            else if (step == 41)
            {
                _world.End(steer);
            }
            if (moves)
            {
                Move(step, isTurning: true);
            }
            else
            {
                _world.Step();
            }
            if (isLoaded)
            {
                Load();
            }
        }
        return [.. new[] { steered, overlap[0], overlap[1], walker, makesWay, thrown, hit }.Select(OffsetOf)];
    }

    private float FacingOfDeck => _world.View.GetVolume(_platform).Shape.Facing;

    private EntityId Steer(EntityId body, int precedence = 0) => _world.Attach(body, new Steer(FacingOfDeck + (MathF.PI / 2), 2) { Precedence = precedence });

    private void Begin(Vector3 at, bool hasGround)
    {
        _start = at + Vector3.UnitY;
        _platform = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new Vector3(2 * Half, 2.2f, 2 * Half)), _start), Rules = hasGround ? [new Opens()] : [] });
        _world.Step();
    }

    // At 3 m/s, and up only with a turn, by 18 degrees in a second.
    private void Move(int step, bool isTurning)
    {
        _world.MovePlatform(new(_platform, _start + (new Vector3(0.15f, isTurning ? 0.05f : 0, 0) * step), isTurning ? step * MathF.PI / 200 : 0));
        _world.Step();
    }

    private EntityId CreateOn(float x, float z, bool isMovable = false)
    {
        EntityId body = _world.Create(new NewEntity { States = [_life.WithFull()], Body = new CylinderShape(0.4f, 1.8f), Place = new NavigationPlace(At(x, z)) });
        if (isMovable)
        {
            _movable.Add(body);
        }
        _world.Land();
        return body;
    }

    private Vector3 At(float x, float z) => PlatformFrame.Of(_world.View.GetVolume(_platform)).ToWorld(new(x, -1, z));

    private Vector3 OffsetOf(EntityId body) => _world.View.Keep(_world.View.GetPlace(body), _platform).Place.Position;

    private World CreateWorld() =>
        new(_schema, TicksPerSecond, seed: 1, navigator: MakeNavigator(), avoidance: new DotRecastAvoidance(1f / TicksPerSecond)) { ThrowsOnRuleError = true };

    private void Load()
    {
        StateSnapshot snapshot = _world.CreateSnapshot();
        _world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        _world = World.Load(_schema, json.ToArray(), navigator: MakeNavigator(), avoidance: new DotRecastAvoidance(1f / TicksPerSecond));
        _world.ThrowsOnRuleError = true;
    }

    private static DotRecastNavigator MakeNavigator()
    {
        DotRecastNavigator navigator = new(Settings);
        navigator.Add(Ground);
        return navigator;
    }

    private static NavigationGeometry FloorWithAStop() => new()
    {
        Vertices = Corners(-80, -10, 20),
        Triangles = [0, 1, 2, 0, 2, 3],
        TriangleLayers = [1, 1],
        Stops = new Dictionary<ulong, NavigationStop> { [1] = new() { Name = "stop", Position = Vector3.Zero, Vertices = Corners(-Half, Half, Half), Triangles = [0, 1, 2, 0, 2, 3] } },
    };

    private static Vector3[] Corners(float from, float to, float halfWidth) => [new(from, 0, -halfWidth), new(from, 0, halfWidth), new(to, 0, halfWidth), new(to, 0, -halfWidth)];

    private sealed record Opens : RuleParameters;

    private sealed class OpensRule : Rule<Opens>, IOpenGround
    {
        public ulong? GetOpenGround(RuleAnswer rule) => rule.World.IsOnTheWay(rule.Owner) ? null : 1UL;
    }

    private sealed class Full : Value<FullLife>
    {
        protected internal override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected internal override double GetBase(in FullLife question, WorldView world) => 10;
    }
}

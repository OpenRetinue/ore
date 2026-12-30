// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Ore.Content;
using Ore.Content.Tests;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Ragdolls;
using Ore.Physics.Shapes;
using Ore.Presentation.Bodies;
using Ore.Presentation.Cues;
using Ore.Presentation.Tests.Debugging;
using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.Actors;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Presentation.Tests.Bodies;

[TestClass]
public sealed class WorldBodyReaderTests
{
    private RuleSchema _schema = null!;
    private Life _life = null!;
    private EntityDefinitions _entities = null!;
    private Abilities _abilities = null!;
    private DefinitionCatalog<BodyDefinition> _bodies = null!;

    [TestInitialize]
    public void Build()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["abilities/all.json"] = """
                [{ "id": "call", "targets": "self", "marks": ["spell"], "windUp": 0.3, "recovery": 0.5,
                   "do": [{ "strike": { "harm": [{ "least": 1 }] } }] }]
                """,
            ["bodies/all.json"] = """
                [{ "id": "archer", "scene": "archer", "height": 1.8, "stances": {
                   "empty": { "idle": "idle", "walk": { "clip": "walk", "speed": 1 }, "run": { "clip": "run", "speed": 4 }, "thrown": "thrown",
                     "jump": { "clip": "leap", "takeoffAt": 0.2, "landingAt": 0.6 } },
                   "bow": { "marks": ["long"], "idle": "idle", "walk": { "clip": "walk", "speed": 1 }, "run": { "clip": "run", "speed": 4 },
                     "attack": [{ "clip": "first", "hitAt": 0.5, "recover": "after" }, { "clip": "missing", "hitAt": 0.5 }, { "clip": "second", "hitAt": 0.5 }] } } }]
                """,
            ["equipment/all.json"] = """[{ "id": "human", "slots": { "main": "hand", "off": "hand" } }]""",
            ["entities/all.json"] = """
                [{ "id": "bow", "marks": ["long"], "isItem": true, "takes": { "hand": 2 } },
                 { "id": "archer", "body": { "radius": 0.4, "height": 1.8 }, "equipment": "human", "holds": [{ "item": "bow", "worn": true }] }]
                """,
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
        _life = rules.AddLife(new Hundred());
        _entities = setup.AddEntities(new EntityOptions { GetStates = made => made.Body is null ? [] : [_life.WithFull()] });
        setup.AddEquipment(_entities);
        ActorOrders orders = rules.AddOrders(new OrderOptions { Line = new StackId("orders") { IsLine = true } });
        setup.AddOrderCommands(orders);
        _abilities = setup.AddAbilities(new AbilityOptions
        {
            Life = _life,
            Orders = orders,
            Entities = _entities,
            Actions = new StackId("actions") { IsLine = true },
            GetSpeed = static (_, _) => 3,
        });
        _bodies = setup.AddBodies();
        Assert.IsTrue(setup.TryBuild(out _schema!, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
    }

    [TestMethod]
    public void WhatABodyDoesIsReadFromTheWorldAndFromItsSaveAlike()
    {
        World world = new(_schema, ticksPerSecond: 10, seed: 1);
        EntityId archer = Create(world);
        world.Step();
        WorldBodyReader reader = MakeReader();
        BodyReading standing = reader.Read(world.View, archer);
        Assert.AreEqual(BodyPose.Moving, standing.Pose);
        HeldThing bow = Assert.ContainsSingle(standing.Held!);
        Assert.AreEqual(("bow", "long"), (bow.Item.Value, Assert.ContainsSingle(bow.Marks).Value));
        Assert.AreSame(standing.Held, reader.Read(world.View, archer).Held);

        world.Attach(archer, new Animate("wave", 0.4f) { Times = 2 });
        for (int step = 0; step < 6; step++)
        {
            world.Step();
        }
        BodyReading waving = reader.Read(world.View, archer);
        Assert.AreEqual((BodyPose.Performing, "wave"), (waving.Pose, waving.Clip!.Value.Name));
        Assert.AreEqual(0.1f, waving.Clip.Value.Elapsed, 0.051f);
        Assert.AreEqual(waving.Clip, MakeReader().Read(Load(world).View, archer).Clip);
        for (int step = 0; step < 4; step++)
        {
            world.Step();
        }
        Assert.AreEqual(BodyPose.Moving, reader.Read(world.View, archer).Pose);

        Assert.IsNull(_abilities.Use(world, archer, _abilities.Find(new("call"))!, new(archer)));
        float elapsed = -1;
        for (int step = 0; step < 6; step++)
        {
            world.Step();
            BodyAction action = reader.Read(world.View, archer).Action!.Value;
            Assert.AreEqual((0.3f, 0f, 0.5f), (action.WindUp, action.Lasts, action.Recovery));
            Assert.AreEqual("call spell", string.Join(' ', action.Kinds!));
            Assert.AreEqual(elapsed < 0 ? action.Elapsed : elapsed + 0.1f, action.Elapsed, 1e-3f);
            elapsed = action.Elapsed;
            Assert.AreEqual(elapsed, MakeReader().Read(Load(world).View, archer).Action!.Value.Elapsed, 1e-3f);
        }

        world.Attach(archer, new Fling(0, distance: 1, seconds: 0.4f));
        world.Step();
        world.Step();
        Assert.AreEqual((BodyPose.Thrown, 0.5f), (reader.Read(world.View, archer).Pose, reader.Read(world.View, archer).Flight));
        Assert.IsFalse(reader.Read(world.View, archer).IsJump);
        Assert.AreEqual(0.5f, MakeReader().Read(Load(world).View, archer).Flight);
        world.Step();
        world.Step();
        Assert.IsNull(reader.Read(world.View, archer).Flight);

        world.Attach(archer, new Jump(new NavigationPlace(new Vector3(3, 0, 0)), 1, 1));
        world.Step();
        world.Step();
        Assert.IsInRange(0.05f, 0.95f, reader.Read(world.View, archer).Flight!.Value);
        Assert.IsTrue(reader.Read(world.View, archer).IsJump);

        EntityId faller = world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = new(new Vector3(0, 0, 9)) });
        world.Attach(faller, new Jump(new NavigationPlace(new Vector3(3, -4, 9)), 1, 1) { IsFall = true });
        world.Step();
        world.Step();
        Assert.AreEqual((BodyPose.Thrown, false), (reader.Read(world.View, faller).Pose, reader.Read(world.View, faller).IsJump), "a fall is no jump of one's own");

        EntityId held = world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = new(new Vector3(0, 0, -9)) });
        world.Attach(held, new Lift { Height = 1 });
        world.Step();
        Assert.AreEqual((BodyPose.Thrown, true, 0.5f), (reader.Read(world.View, held).Pose, reader.Read(world.View, held).IsAloft, reader.Read(world.View, held).Flight));

        world.Request(_life.Kill, new Kill(archer));
        world.Step();
        Assert.AreEqual(BodyPose.Dead, reader.Read(world.View, archer).Pose);
        Assert.AreEqual(BodyPose.Dead, MakeReader().Read(Load(world).View, archer).Pose);
    }

    [TestMethod]
    public void TheClipThatABodyPlaysIsFoundFromTheStateAloneAndItsBlowsTakeTurns()
    {
        World world = new(_schema, ticksPerSecond: 10, seed: 1);
        EntityId archer = Create(world);
        world.Step();
        Assert.AreEqual("idle", Read(world)!.Value.Clip);

        List<ClipMoment> blows = [];
        for (int blow = 0; blow < 2; blow++)
        {
            Assert.IsNull(_abilities.Use(world, archer, _abilities.Find(new("call"))!, new(archer)));
            for (int step = 0; step < 12; step++)
            {
                world.Step();
                ClipMoment now = Read(world)!.Value;
                Assert.AreEqual(now, Read(Load(world)));
                if (now.Clip != "idle")
                {
                    blows.Add(now);
                }
            }
        }
        Assert.AreEqual("first after second", string.Join(' ', blows.Select(static one => one.Clip).Distinct()));
        // The half second until the mark of the clip is played in the 0.3 s of the wind-up.
        Assert.AreEqual(0.5f / 0.3f, blows[0].Rate, 1e-3f);

        world.Attach(archer, new Fling(0, distance: 1, seconds: 0.4f));
        world.Step();
        world.Step();
        Assert.AreEqual(new ClipMoment("thrown", 0.5f, 2.5f, Repeats: false), Read(world));
        Assert.AreEqual(Read(world), Read(Load(world)));

        ClipMoment? Read(World from) =>
            new BodyClipReader(MakeReader(), (_, _) => _bodies.All.Single()).Read(from.View, archer, Poses());
    }

    [TestMethod]
    public void AClipThatLoopsBeginsAgainAtItsEnd()
    {
        World world = new(_schema, ticksPerSecond: 10, seed: 1);
        EntityId archer = Create(world);
        world.Attach(archer, new Animate("first", 1) { Loops = true });
        world.Step();
        world.Step();

        Assert.IsTrue(new BodyClipReader(MakeReader(), (_, _) => _bodies.All.Single()).Read(world.View, archer, Poses())!.Value.Repeats);
    }

    [TestMethod]
    public void EachPartOfAClipOfAJumpIsFittedToItsOwnTime()
    {
        World world = new(_schema, ticksPerSecond: 10, seed: 1);
        EntityId archer = Create(world);
        world.Step();
        world.Attach(archer, new JumpTo(new Jump(new NavigationPlace(new Vector3(3, 0, 0)), 0.4f, 1)) { WindUpSeconds = 0.4f, RecoverySeconds = 0.2f });

        List<ClipMoment> shown = [];
        for (int step = 0; step < 12; step++)
        {
            world.Step();
            shown.Add(new BodyClipReader(MakeReader(), (_, _) => _bodies.All.Single()).Read(Load(world).View, archer, Poses())!.Value);
        }

        ClipMoment[] leap = [.. shown.Where(static one => one.Clip == "leap")];
        Assert.AreSequenceEqual([0.5f, 1, 2], leap.Select(static one => MathF.Round(one.Rate, 3)).Distinct());
        Assert.HasCount(9, leap);
        int takeoff = Array.FindIndex(leap, static one => one.Rate > 0.75f);
        for (int index = 1; index < leap.Length; index++)
        {
            // The jump already moves in the step in which it begins.
            float isAhead = index == takeoff ? leap[index].Rate / 10 : 0;
            Assert.AreEqual(leap[index - 1].Seconds + (leap[index - 1].Rate / 10) + isAhead, leap[index].Seconds, 1e-3f, $"{index}");
        }
    }

    [TestMethod]
    [DoNotParallelize]
    public void TheClipIsFoundWithoutGarbageWhateverABodyDoes()
    {
        World world = new(_schema, ticksPerSecond: 10, seed: 1, navigator: new DotRecastNavigator(DebugLayerTests.Floor));
        EntityId archer = Create(world);
        world.Step();
        ClipPoses poses = Poses();
        BodyClipReader reader = new(MakeReader(), (_, _) => _bodies.All.Single());
        AssertFound("idle");
        world.Attach(archer, new Animate("first", 5));
        AssertFound("first");
        Assert.IsNull(_abilities.Use(world, archer, _abilities.Find(new("call"))!, new(archer)));
        AssertFound("first");
        world.Attach(archer, new Fling(0, distance: 1, seconds: 0.4f));
        AssertFound("thrown");
        world.Step();
        world.Step();
        world.Attach(archer, new JumpTo(new Jump(new NavigationPlace(new Vector3(3, 0, 0)), 0.2f, 1)) { WindUpSeconds = 0.4f });
        AssertFound("leap");

        EntityId walker = Create(world, new Vector3(-5, 0, 0));
        world.Attach(walker, new Walk(new NavigationPlace(new Vector3(5, 0, 0)), 3));
        archer = walker;
        AssertFound("run");
        world.Attach(walker, new Walk(new NavigationPlace(new Vector3(5, 0, 0)), 3) { Faces = new Face(facing: -MathF.PI / 2) });
        AssertFound("run");
        Assert.IsLessThan(0, reader.Read(world.View, walker, poses)!.Value.Rate, "backward");

        void AssertFound(string clip)
        {
            world.Step();
            world.Step();
            Assert.AreEqual(clip, reader.Read(world.View, archer, poses)!.Value.Clip);
            Assert.AreEqual(0, Allocations.WhenWarm(() => reader.Read(world.View, archer, poses)), clip);
        }
    }

    [TestMethod]
    public void ABodyWithoutARunWalksFaster()
    {
        World world = new(_schema, ticksPerSecond: 10, seed: 1, navigator: new DotRecastNavigator(DebugLayerTests.Floor));
        EntityId walker = Create(world, new Vector3(-5, 0, 0));
        world.Attach(walker, new Walk(new NavigationPlace(new Vector3(5, 0, 0)), 3));
        BodyDefinition archer = _bodies.All.Single();
        BodyDefinition body = archer with { Stances = new OrderedDictionary<string, BodyStance> { ["empty"] = archer.Stances["empty"] with { Run = null } } };
        world.Step();
        world.Step();

        ClipMoment shown = new BodyClipReader(MakeReader(), (_, _) => body).Read(world.View, walker, Poses())!.Value;

        Assert.AreEqual("walk", shown.Clip);
        Assert.AreEqual(3, shown.Rate, 0.1f);
    }

    // Each clip lasts a second.
    private static ClipPoses Poses()
    {
        SkeletonDefinition skeleton = new() { Id = new("man"), MassKilograms = 70, Bones = [new SkeletonBone { Name = "hips", RadiusMeters = 0.1f, LengthMeters = 0.2f }] };
        string second = ClipPoses.ToText([.. Enumerable.Repeat(new BonePose(Vector3.Zero, Quaternion.Identity), 11)], 1);
        return new ClipPoses
        {
            Id = skeleton.Id,
            Skeleton = new(skeleton),
            PosesPerSecond = 10,
            Stands = "idle",
            Clips = "idle walk run first after second thrown leap".Split(' ').ToDictionary(static name => name, _ => second),
        };
    }

    [TestMethod]
    public void WhatABodyHeldIsForgottenOnceManyOthersCameAfterItWasRemoved()
    {
        World world = new(_schema, ticksPerSecond: 10, seed: 1);
        WorldBodyReader reader = MakeReader();
        WeakReference held = ReadAndRemove(world, reader);
        for (int other = 0; other < 200; other++)
        {
            EntityId archer = Create(world);
            world.Step();
            reader.Read(world.View, archer);
            world.Remove(archer);
        }

        GC.Collect();
        Assert.IsFalse(held.IsAlive);
        GC.KeepAlive(reader);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private WeakReference ReadAndRemove(World world, WorldBodyReader reader)
    {
        EntityId archer = Create(world);
        world.Step();
        WeakReference held = new(reader.Read(world.View, archer).Held);
        world.Remove(archer);
        return held;
    }

    private EntityId Create(World world, Vector3 at = default) => world.Create(_entities.Make(new DefinitionId("archer"), new NavigationPlace(at)));

    private WorldBodyReader MakeReader() => new(_life, _entities, new ContentCueKinds(_entities, _abilities), _abilities);

    private World Load(World world)
    {
        StateSnapshot snapshot = world.CreateSnapshot();
        world.CopyTo(snapshot);
        using MemoryStream json = new();
        using (Utf8JsonWriter writer = new(json))
        {
            snapshot.Write(writer);
        }
        return World.Load(_schema, json.ToArray());
    }

    private sealed class Hundred : Value<FullLife>
    {
        protected override void Describe(in FullLife question, QuestionScope scope) => scope.AddTarget(question.Of);

        protected override double GetBase(in FullLife question, WorldView world) => 100;
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Content;
using Ore.Physics.Shapes;
using Ore.Presentation.Bodies;
using Ore.Presentation.Cues;
using Ore.Simulation;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using Ore.Simulation.Volumes;

namespace Ore.Godot.Tests;

public sealed partial class WorldHostTests
{
    [GodotTestMethod]
    public void AHiddenBodyIsNotVisibleAndShowsNothingThatLastsUntilItIsShownAgain()
    {
        GameSetup setup = new(new MemoryContentFiles());
        setup.AddHiding();
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out _));
        World world = new(schema, StepsPerSecond, seed: 1);
        EntityId body = world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = At(5) });
        _world = world;
        _world.Attach(body, new Hidden());
        _world.Step();
        List<string> told = [];
        using CuePlayer player = new(_host, new Cues([new CueDefinition { Id = new DefinitionId("glow"), While = "held", Effect = new CueChannel("glow") }]), [new Holding { Who = body }], effects: new Writing(told));
        Show(_world);
        Tick();
        Assert.IsFalse(_made[body].Visible);
        Assert.IsEmpty(told);

        _world.Attach(body, new Show());
        Tick();
        Assert.IsTrue(_made[body].Visible);
        _world.Attach(body, new Hidden());
        Tick();
        Assert.IsFalse(_made[body].Visible);
        Assert.AreSequenceEqual(["begin glow True", "finish glow"], told);
    }

    [GodotTestMethod]
    public async Task WhatABodyCarriesIsDrawnWhereTheBodyWentWhileItWasHidden()
    {
        GameSetup setup = new(new MemoryContentFiles());
        setup.AddHiding();
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out _));
        _world = new World(schema, StepsPerSecond, seed: 1);
        EntityId body = _world.Create(new NewEntity { Body = new CylinderShape(0.4f, 1.8f), Place = At(0) });
        Show(_world);
        await WaitForTicksAsync(2);
        Node3D carried = new();
        _made[body].AddChild(carried);
        _world.PutBodies([new(body, At(5))]);
        Assert.AreEqual(5, await FindWhereItIsDrawnAsync());

        _world.Attach(body, new Hidden());
        await WaitUntilItIsDrawnAsync();
        _world.PutBodies([new(body, At(50))]);
        await WaitUntilItIsDrawnAsync();
        Assert.IsFalse(carried.IsVisibleInTree());
        _world.Attach(body, new Show());

        Assert.AreEqual(50, await FindWhereItIsDrawnAsync());
        Assert.IsTrue(carried.IsVisibleInTree());

        // A long frame has many ticks and is drawn once, so ticks alone do not tell that it was drawn.
        async Task WaitUntilItIsDrawnAsync()
        {
            await WaitForTicksAsync(4);
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        }

        async Task<float> FindWhereItIsDrawnAsync()
        {
            await WaitUntilItIsDrawnAsync();
            return carried.GetGlobalTransformInterpolated().Origin.X;
        }
    }

    [GodotTestMethod]
    public async Task TheStepsOfALongFrameShareTheLimitOfNewBodies()
    {
        Dictionary<ulong, int> made = [], steps = [];
        Show(_world);
        await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        _host.BodyAppeared += (_, _) => made[Engine.GetProcessFrames()] = made.GetValueOrDefault(Engine.GetProcessFrames()) + 1;
        _host.Stepped += _ => steps[Engine.GetProcessFrames()] = steps.GetValueOrDefault(Engine.GetProcessFrames()) + 1;
        for (int body = 0; body < 40; body++)
        {
            CreateAt(body);
        }
        OS.DelayMsec(200);
        for (int frame = 0; frame < 1000 && made.Values.Sum() < 40; frame++)
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        }

        Assert.AreEqual(40, made.Values.Sum());
        Assert.IsGreaterThan(1, steps.Values.Max(), "No frame was long.");
        Assert.AreEqual(_host.MostBodiesMadePerStep, made.Values.Max());
    }

    [GodotTestMethod]
    public void ABodyThatHoversRisesAndComesDownAgain()
    {
        EntityId body = CreateAt(5);
        _world.Step();
        Show(_world);
        Tick();
        float ground = _made[body].Position.Y;
        EntityId hover = _world.Attach(body, new Hover { Height = 0.6f });
        Tick();
        Assert.IsTrue(_made[body].Position.Y - ground is > 0 and < 0.6f);
        for (int tick = 0; tick < 200; tick++)
        {
            Tick();
        }
        Assert.AreEqual(ground + 0.6f, _made[body].Position.Y, 1e-3f);

        _world.End(hover);
        for (int tick = 0; tick < 200; tick++)
        {
            Tick();
        }
        Assert.AreEqual(ground, _made[body].Position.Y, 1e-3f);
    }

    [GodotTestMethod]
    public void ModelsOfBodiesShowWhatTheBodiesDoUntilTheyAreGoneAndAreDisposedOnce()
    {
        string folder = TestHost.Folder + "bodies/";
        string file = folder + "model.tscn";
        GameSetup setup = new(new MemoryContentFiles
        {
            ["bodies/all.json"] = $$"""
                [{ "id": "person", "scene": "{{file}}", "height": 2,
                   "stances": { "unarmed": { "idle": "idle", "walk": { "clip": "walk", "speed": 1 }, "run": { "clip": "run", "speed": 5 },
                     "attack": [{ "clip": "blow", "hitAt": 0 }], "actions": { "spell": { "clips": [{ "clip": "cast", "hitAt": 0 }], "enter": "raise", "hold": "keep" } },
                     "dead": "fall", "getUp": "rise", "thrown": "fly", "reactions": { "flinch": "hit" } },
                     "armed": { "marks": ["sword"], "idle": "idle", "walk": { "clip": "walk", "speed": 1 }, "run": { "clip": "run", "speed": 5 } } } }]
                """,
        });
        DefinitionCatalog<BodyDefinition> bodies = setup.AddBodies();
        Assert.IsTrue(setup.TryBuild(out RuleSchema? _, out IReadOnlyList<ContentProblem> problems), string.Join("\n", problems));
        DirAccess.MakeDirRecursiveAbsolute(folder);
        Node3D root = new() { Name = "Model" };
        root.AddChild(new Skeleton3D { Name = "Skeleton3D" });
        root.GetChild(0).Owner = root;
        using (PackedScene scene = new())
        {
            scene.Pack(root);
            ResourceSaver.Save(scene, file);
        }
        root.Free();
        using PackedScene clips = MakeClips("idle", "walk", "run");
        Reader reader = new();
        BodyModels models = new(bodies, [clips], _host, reader);
        Assert.AreEqual("blow cast raise keep fall rise fly hit", string.Join(' ', models.FindMissing().Select(static missing => missing.Split('\'')[1])));
        Assert.AreSequenceEqual([file], models.FindResources([new("person"), new("person"), new("ghost")]));
        models.Prepare(new("person"));
        models.Prepare(new("ghost"));
        Assert.IsEmpty(models.FindResources([new("person")]));
        reader.Throws = CreateAt(4);
        EntityId body = CreateAt(5);
        reader.Armed = body;
        List<string> stances = [];
        _host.Show(_world, id =>
        {
            BodyModel? model = models.Create(new("person"), "unarmed", id);
            stances.Add(model!.StanceName);
            return model;
        });
        _tree.Root.AddChild(_host);
        reader.Who.Clear();
        Tick();
        Assert.AreSequenceEqual(["unarmed", "armed"], stances);
        Assert.Contains(body, reader.Who);
        Tick();
        Assert.ContainsSingle(TestHost.Exceptions.TakeAll());

        Assert.IsTrue(_host.TryGetNode(body, out Node3D? node));
        Node parent = node.GetParent();
        parent.RemoveChild(node);
        parent.AddChild(node);
        Assert.AreEqual(1, ReadingsIn(steps: 8));
        ((BodyModel)node).IsSeen = true;
        Assert.AreEqual(8, ReadingsIn(steps: 8));

        _world.Remove(body);
        Tick();
        Assert.AreEqual(0, ReadingsIn(steps: 8));
        models.Dispose();
        models.Dispose();

        int ReadingsIn(int steps)
        {
            reader.Who.Clear();
            for (int step = 0; step < steps; step++)
            {
                Tick();
            }
            return reader.Who.Count(who => who == body);
        }
    }

    [GodotTestMethod]
    public async Task AModelLooksAtTheHeadOfWhomItsReaderNamesUntilTheyAreGone()
    {
        using PackedScene clips = MakeClips("idle", "walk");
        EntityId watcher = CreateAt(0);
        EntityId watched = CreateAt(3);
        using BodyModels models = new(DefinePerson("""{ "gaze": { "head": "head" } }""", static bones => bones.SetBoneRest(bones.AddBone("head"), new Transform3D(Basis.Identity, new Vector3(0, 1.6f, 0)))),
            [clips], _host, new WorldBodyReader(_life, gazes: [new Watching(watcher, watched)]));
        _host.Show(_world, id =>
        {
            BodyModel model = models.Create(new("person"), "unarmed", id)!;
            model.IsSeen = true;
            return model;
        });
        _tree.Root.AddChild(_host);
        await WaitForTicksAsync(10);
        Assert.IsTrue(_host.TryGetNode(watcher, out Node3D? node));
        Skeleton3D skeleton = ((BodyModel)node).Skeleton!;
        BoneAttachment3D head = new() { BoneName = "head" };
        skeleton.AddChild(head);
        await WaitForTicksAsync(120);

        // Its limit is 0.9 radians, and they stand a quarter turn to the side at the same height.
        Assert.AreEqual(0.9f, MathF.Atan2(head.GlobalBasis.Z.X, head.GlobalBasis.Z.Z), 0.02f);
        Assert.AreEqual(0, head.GlobalBasis.Orthonormalized().Z.Y, 0.02f);

        _world.Remove(watched);
        await WaitForTicksAsync(120);
        Assert.IsFalse(skeleton.GetChildren().Any(static child => child is BoneLayers));
    }

    [GodotTestMethod]
    public async Task TwoHandsThatReachForEachOtherMeetAndNoHandReachesForWhatHangsOnItsOwnArm()
    {
        using PackedScene clips = MakeClips("idle", "walk");
        EntityId one = CreateAt(0);
        EntityId other = CreateAt(1.2f);
        Reaches hands = new() { [(one, BodySide.Left)] = new(new(other, "hand_r")), [(other, BodySide.Right)] = new(new(one, "hand_l")), [(one, BodySide.Right)] = new(new(one, "hand_r")) };
        using BodyModels models = new(DefinePerson(Armed, AddArms), [clips], _host, new WorldBodyReader(_life, reaches: [hands]));
        _host.Show(_world, id =>
        {
            BodyModel model = models.Create(new("person"), "unarmed", id)!;
            model.IsSeen = true;
            return model;
        });
        _tree.Root.AddChild(_host);
        await WaitForTicksAsync(120);
        Assert.IsTrue(_host.TryGetNode(one, out Node3D? first));
        Assert.IsTrue(_host.TryGetNode(other, out Node3D? second));

        System.Numerics.Vector3 left = ((BodyModel)first).FindBone("hand_l")!.Value;
        Assert.IsLessThan(0.25f, System.Numerics.Vector3.Distance(left, ((BodyModel)second).FindBone("hand_r")!.Value));
        Assert.AreEqual(0, System.Numerics.Vector3.Distance(((BodyModel)first).FindBoneOfClip("hand_r")!.Value, ((BodyModel)first).FindBone("hand_r")!.Value), 1e-3f);
        await WaitForTicksAsync(1);
        Assert.AreEqual(0, System.Numerics.Vector3.Distance(left, ((BodyModel)first).FindBone("hand_l")!.Value), 1e-3f);
    }

    [GodotTestMethod]
    public async Task AHandReachesBetweenTwoButNotWhereOneOfThemHangsOnItsOwnArm()
    {
        using PackedScene clips = MakeClips("idle", "walk");
        EntityId one = CreateAt(0);
        EntityId other = CreateAt(1.2f);
        SecondTarget second = new(new(At(0).Position + new System.Numerics.Vector3(0.45f, 1.45f, 0.6f)), 0.5f);
        Reaches hands = new() { [(one, BodySide.Left)] = new(new(other, "hand_r")) { Second = second }, [(one, BodySide.Right)] = new(new(one, "hand_r")) { Second = second } };
        using BodyModels models = new(DefinePerson(Armed, AddArms), [clips], _host, new WorldBodyReader(_life, reaches: [hands]));
        _host.Show(_world, id =>
        {
            BodyModel model = models.Create(new("person"), "unarmed", id)!;
            model.IsSeen = true;
            return model;
        });
        _tree.Root.AddChild(_host);
        await WaitForTicksAsync(120);
        Assert.IsTrue(_host.TryGetNode(one, out Node3D? first));
        Assert.IsTrue(_host.TryGetNode(other, out Node3D? there));

        System.Numerics.Vector3 middle = (((BodyModel)there).FindBone("hand_r")!.Value + second.At.Point!.Value) / 2;
        Assert.IsLessThan(0.15f, System.Numerics.Vector3.Distance(middle, ((BodyModel)first).FindBone("hand_l")!.Value));
        Assert.AreEqual(0, System.Numerics.Vector3.Distance(((BodyModel)first).FindBoneOfClip("hand_r")!.Value, ((BodyModel)first).FindBone("hand_r")!.Value), 1e-3f);
    }

    private const string Armed = """
        { "arms": { "left": { "upper": "upper_l", "lower": "lower_l", "hand": "hand_l" }, "right": { "upper": "upper_r", "lower": "lower_r", "hand": "hand_r" } } }
        """;

    // They are spread in the rest pose.
    private static void AddArms(Skeleton3D bones)
    {
        foreach ((string side, float outside) in new[] { ("_l", 1f), ("_r", -1f) })
        {
            int above = -1;
            foreach ((string name, Vector3 at) in new[] { ("upper", new Vector3(0.2f, 1.45f, 0)), ("lower", new Vector3(0.3f, 0, 0)), ("hand", new Vector3(0.25f, 0, 0)) })
            {
                int bone = bones.AddBone(name + side);
                bones.SetBoneParent(bone, above);
                bones.SetBoneRest(bone, new Transform3D(Basis.Identity, at with { X = at.X * outside }));
                above = bone;
            }
        }
    }

    // A body that has these parts and a skeleton with these bones.
    private static DefinitionCatalog<BodyDefinition> DefinePerson(string parts, Action<Skeleton3D> addBones)
    {
        string folder = TestHost.Folder + "people/";
        string file = folder + "model.tscn";
        GameSetup setup = new(new MemoryContentFiles
        {
            ["bodies/all.json"] = $$"""
                [{ "id": "person", "scene": "{{file}}", "height": 1.8, {{parts.Trim()[1..^1]}},
                   "stances": { "unarmed": { "idle": "idle", "walk": { "clip": "walk", "speed": 1 } } } }]
                """,
        });
        DefinitionCatalog<BodyDefinition> bodies = setup.AddBodies();
        Assert.IsTrue(setup.TryBuild(out RuleSchema? _, out IReadOnlyList<ContentProblem> problems), string.Join("\n", problems));
        DirAccess.MakeDirRecursiveAbsolute(folder);
        Node3D root = new() { Name = "Model" };
        Skeleton3D bones = new() { Name = "Skeleton3D" };
        addBones(bones);
        bones.ResetBonePoses();
        root.AddChild(bones);
        MeshInstance3D mesh = new() { Mesh = new BoxMesh { Size = new Vector3(0.5f, 1.8f, 0.5f) }, Position = new Vector3(0, 0.9f, 0) };
        root.AddChild(mesh);
        (bones.Owner, mesh.Owner) = (root, root);
        using (PackedScene scene = new())
        {
            scene.Pack(root);
            ResourceSaver.Save(scene, file);
        }
        root.Free();
        // Another test may have loaded what was there before.
        ResourceLoader.Load<PackedScene>(file, cacheMode: ResourceLoader.CacheMode.Replace);
        return bodies;
    }

    private sealed class Reaches : Dictionary<(EntityId Who, BodySide Hand), ReachTarget>, IReachSource
    {
        public ReachTarget? Find(WorldView world, EntityId who, BodySide hand) => TryGetValue((who, hand), out ReachTarget at) ? at : null;
    }

    private sealed class Watching(EntityId watcher, EntityId watched) : IGazeSource
    {
        public GazeTarget? Find(WorldView world, EntityId who) => who == watcher ? new GazeTarget(new BodyTarget(watched)) : null;
    }

    [GodotTestMethod]
    public async Task ADeckIsDrawnAsOneWithItsRiderAndIsAtOnceWhereItIsPut()
    {
        EntityId rider = CreateAt(0);
        EntityId platform = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new(4, 2.2f, 4)), new System.Numerics.Vector3(0, 1, 0)) });
        _world.Step();
        Show(_world);
        Node3D deck = new();
        _tree.Root.AddChild(deck);
        _host.ShowThing(platform, deck, new(0, -1, 0));
        float at = 0;
        List<(float Deck, float Rider)> drawn = [];
        void Ride(World world) => world.MovePlatform(new(platform, new(at += at < 3 ? 0.1f : 0, 1, 0)));
        _host.Stepped += Ride;
        for (int frame = 0; frame < 40; frame++)
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
            drawn.Add((deck.GetGlobalTransformInterpolated().Origin.X, _made[rider].GetGlobalTransformInterpolated().Origin.X));
        }

        Assert.DoesNotContain(pair => Math.Abs(pair.Deck - pair.Rider) > 1e-3f, drawn);
        Assert.Contains(pair => Math.Abs((pair.Deck * 10) - MathF.Round(pair.Deck * 10)) > 0.1f, drawn);
        Assert.AreEqual(0, deck.Position.Y, 1e-3f);

        _host.Stepped -= Ride;
        _world.Land();
        World loaded = Load();
        loaded.MovePlatform(new(platform, new(at, 1, 0)) { HasArrived = true });
        loaded.Step();
        Show(loaded);
        _host.ShowThing(platform, deck);
        loaded.MovePlatform(new(platform, new(500, 1, 0)) { HasArrived = true });
        for (int frame = 0; frame < 20; frame++)
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
            Assert.IsTrue(deck.GetGlobalTransformInterpolated().Origin.X is < 3.2f or > 499.9f);
        }
        Assert.AreEqual(500, deck.Position.X, 1e-3f);
        deck.Free();
    }

    [GodotTestMethod]
    [DataRow(0f, 0f, DisplayName = "Standing")]
    [DataRow(0.05f, 0f, DisplayName = "Standing on a deck that turns")]
    [DataRow(0f, 1f, DisplayName = "Walking onto the deck")]
    public void WhoeverRidesIsDrawnAtThePaceAtWhichTheyWalkOnTheDeck(float turn, float walks)
    {
        const int Leaves = 20, Arrives = 200;
        EntityId rider = CreateAt(walks > 0 ? -3 : 1);
        EntityId platform = _world.Create(new NewEntity { Volume = new Volume(VolumeShape.Box(new(4, 2.2f, 4)), new System.Numerics.Vector3(0, 1, 0)) });
        _world.Step();
        using PackedScene clips = MakeClips("idle", "walk");
        using BodyModels models = new(DefinePerson(Armed, AddArms), [clips], _host, new WorldBodyReader(_life));
        _host.Show(_world, id => models.Create(new("person"), "unarmed", id));
        _tree.Root.AddChild(_host);
        Assert.IsTrue(_host.TryGetNode(rider, out Node3D? node));
        if (walks > 0)
        {
            _world.Attach(rider, new Steer(MathF.PI / 2, walks));
        }

        int ridden = 0;
        float fastest = 0;
        for (int step = 1; step < Arrives + 30; step++)
        {
            if (step is >= Leaves and <= Arrives)
            {
                // To and fro, at 3 m/s.
                float at = 0.05f * (40 - Math.Abs(((step - Leaves) % 80) - 40));
                _world.MovePlatform(new(platform, new(0, 1, at), step * turn) { HasArrived = step == Arrives });
            }
            Tick();
            node._PhysicsProcess(1.0 / StepsPerSecond);
            ridden += _world.View.TryGetPlatform(rider, out _) ? 1 : 0;
            fastest = MathF.Max(fastest, ((BodyModel)node).Speed);
        }

        Assert.IsGreaterThan(100, ridden);
        Assert.AreEqual(walks, fastest, 0.02f);
    }

    [GodotTestMethod]
    public async Task ARockWithoutAVolumeIsDrawnBetweenTheStepsWhereItsPieceIs()
    {
        EntityId rock = _world.Create(new NewEntity { Rules = [new Sinks()] });
        _world.Step();
        Show(_world);
        Node3D node = new() { Scale = Vector3.One * 2 };
        _tree.Root.AddChild(node);
        _host.ShowPiece(rock, node);
        List<float> drawn = [];
        for (int frame = 0; frame < 40; frame++)
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
            drawn.Add(node.GetGlobalTransformInterpolated().Origin.Y * 10);
        }

        Assert.Contains(height => Math.Abs(height - MathF.Round(height)) > 0.1f, drawn);
        Assert.AreEqual(3, node.Position.X, 1e-3f);
        Assert.AreEqual(-0.1f * _world.Tick, node.Position.Y, 1e-3f);
        Assert.AreEqual(1, node.Rotation.Y, 1e-3f);
        Assert.AreEqual(2, node.Scale.X, 1e-3f);
        node.Free();
    }

    [GodotTestMethod]
    public void NoMoreNodesAreMadeInAStepThanTheHostAllowsAndTheOthersAppearWhereTheirBodiesStand()
    {
        Show(_world);
        _host.MostBodiesMadePerStep = 2;
        EntityId[] bodies = [CreateAt(1), CreateAt(2), CreateAt(3), CreateAt(4), CreateAt(5)];

        Tick();
        Assert.HasCount(2, _made);
        Tick();
        Tick();

        Assert.HasCount(5, _made);
        Assert.AreEqual(5, _made[bodies[4]].Position.X, 1e-3f);
        Assert.IsTrue(_host.TryGetNode(bodies[4], out _));
    }

    [GodotTestMethod]
    public void WhenTheTimeForNewNodesIsUsedUpOneIsStillMadeInEachStep()
    {
        _host.Show(_world, _ =>
        {
            OS.DelayMsec(3);
            return new Node3D();
        });
        _tree.Root.AddChild(_host);
        int made = 0;
        _host.BodyAppeared += (_, _) => made++;
        _host.MostTimeMakingBodiesPerStep = TimeSpan.FromMilliseconds(2);
        for (int body = 0; body < 3; body++)
        {
            CreateAt(body);
        }

        Tick();
        Assert.AreEqual(1, made);
        Tick();
        Assert.AreEqual(2, made);
        _host.MostTimeMakingBodiesPerStep = null;
        CreateAt(4);
        Tick();
        Assert.AreEqual(4, made);
    }

    [GodotTestMethod]
    public void NoNodeIsMadeForAWaitingBodyThatLeftTheActiveWorldAndItGetsOneWhenItReturns()
    {
        Show(_world);
        _host.MostBodiesMadePerStep = 1;
        CreateAt(1);
        EntityId waiting = CreateAt(2);
        Tick();
        _world.Leave(waiting);

        Tick();
        Assert.DoesNotContain(waiting, _made.Keys);

        _world.Return(waiting);
        Tick();
        Assert.IsTrue(_host.TryGetNode(waiting, out _));
    }

    [GodotTestMethod]
    public void ABodyWhoseNodeCouldNotBeMadeIsAskedForAgainOnceASecond()
    {
        EntityId body = CreateAt(0);
        int asked = 0;
        _host.Show(_world, _ => asked++ < 2 ? throw new InvalidOperationException("Expected in this test.") : new Node3D());
        _tree.Root.AddChild(_host);
        for (int step = 0; step < StepsPerSecond; step++)
        {
            Tick();
        }
        Assert.AreEqual(2, asked);
        Assert.ContainsSingle(TestHost.Exceptions.TakeAll());

        for (int step = 0; step < StepsPerSecond; step++)
        {
            Tick();
        }
        Assert.IsTrue(_host.TryGetNode(body, out _));
    }

    private static PackedScene MakeClips(params string[] names)
    {
        Node root = new() { Name = "Clips" };
        AnimationPlayer player = new() { Name = "Player" };
        AnimationLibrary library = new();
        foreach (string name in names)
        {
            library.AddAnimation(name, new Animation { Length = 1 });
        }
        player.AddAnimationLibrary("", library);
        root.AddChild(player);
        player.Owner = root;
        PackedScene scene = new();
        scene.Pack(root);
        root.Free();
        return scene;
    }

    private sealed class Reader : IBodyReader
    {
        private readonly HeldThing[] _sword = [new(new DefinitionId("steel"), [new DefinitionId("sword")])];

        public List<EntityId> Who { get; } = [];

        public EntityId Throws { get; set; }

        public EntityId Armed { get; set; }

        public GazeTarget? Gaze { get; init; }

        public ReachTarget? LeftReach { get; init; }

        public BodyReading Read(WorldView world, EntityId who)
        {
            Who.Add(who);
            return who == Throws ? throw new InvalidOperationException("Expected in this test.") : new BodyReading(BodyCondition.Up, Held: who == Armed ? _sword : null) { Gaze = Gaze, LeftReach = LeftReach };
        }
    }
}

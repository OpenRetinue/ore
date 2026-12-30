// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System.Collections.Concurrent;
using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Content;
using Ore.Narrative.Scenes;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Physics.Bepu;
using Ore.Physics.Ragdolls;
using Ore.Presentation.Maps;
using Ore.Presentation.Scenes;
using Ore.Presentation.Talking;
using Ore.Simulation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Exploration;
using Ore.Simulation.Facts;
using Ore.Simulation.Movement;
using Ore.Simulation.Orders;
using Ore.Simulation.Ragdolls;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;
using Ore.Simulation.Things;
using FileAccess = Godot.FileAccess;
using NavigationMesh = Ore.Navigation.DotRecast.NavigationMesh;

namespace Ore.Godot.Tests;

public partial class PlaceLabel : Label
{
    public required WorldHost Host { get; init; }

    public required EntityId Who { get; init; }

    public override void _Ready() => Host.StepsWhileDrawing = OS.GetCmdlineUserArgs().Contains("--steps-while-drawing");

    public override void _Process(double delta)
    {
        if (Host.World is { } world && world.View.TryGetPlace(Who, out NavigationPlace place))
        {
            Text = $"{place.Position.X:0.0}";
        }
    }
}

public partial class MapPart(
    WorldHost host, ExploredRegions explored, RegionMap pieces, IReadOnlyDictionary<string, NavigationMesh> meshes, DefinitionCatalog<MapPicture> pictures) : Node
{
    public MapView Open()
    {
        MapGround ground = new(host, explored, pieces, region => meshes[region].GetSurface(), pictures.All);
        AddChild(ground);
        MapView map = new(ground) { Size = new Vector2(240, 240) };
        AddChild(map);

        return map;
    }

    public void Follow(MapView map, System.Numerics.Vector3 middle, float facingOfCamera, float pixelsPerMeter)
    {
        map.Projection = new MapProjection(middle, facingOfCamera, pixelsPerMeter);
        if (explored.TryFindLayer(middle, out ExploredLayer floor) && !map.Layers.Contains(floor))
        {
            map.Layers = [floor];
        }
    }
}

public partial class Stage(World world, EntityId hero, EntityDefinitions entities, ScenesView scenes, ConversationPresenter? talks, Func<bool> isLoading) : Node3D
{
    private readonly WorldHost _host = new();
    private readonly CanvasLayer _hud = new();
    private ScenePreview? _preview;

    /// <summary>Takes changed content and makes a new world with its hero, or gives null for no.</summary>
    internal Func<ContentChanges, (World World, EntityId Hero)?>? Take { get; init; }

    internal IReadOnlyList<string> Arguments { get; init; } = [];

    internal IReadOnlyList<string>? Folders { get; init; }

    internal TextReader? Orders { get; init; }

    internal Func<Error>? LoadAgain { get; init; }

    internal ScenePreview? Preview => _preview;

    internal bool ShowsHud => _hud.Visible;

    public override void _Ready()
    {
        _preview = ScenePreview.TryStart(GetTree());

        // The run of the tests has arguments of its own.
        _preview ??= ScenePreview.Start(GetTree(), Arguments, moviePath: "", Folders, Orders, LoadAgain);
        AddChild(_host);
        AddChild(_hud);
        Begin(world, hero);
    }

    private void Begin(World world, EntityId hero)
    {
        _host.Show(world, _ => new Node3D());

        _preview?.Play(new ScenePreviewOptions(_host, scenes)
        {
            Activator = hero,
            Talks = talks,
            Entities = entities,
            IsReady = _ => !isLoading(),
            Prepare = (_, _) => _hud.Visible = false,
            Restart = Restart,
        });
    }

    private bool Restart(ContentChanges changes)
    {
        if (Take?.Invoke(changes) is not { } taken)
        {
            return false;
        }
        Begin(taken.World, taken.Hero);
        return true;
    }
}

public partial class Evening(World world, EntityId hero, ScenesView scenes, DirectionalLight3D sun, global::Godot.Environment environment, Func<World, bool> isInCave, DefinitionId cave, DefinitionId outside, Func<World, double?> findHour) : Node3D
{
    private readonly WorldHost _host = new();

    public override void _Ready()
    {
        AddChild(_host);
        _host.Show(world, _ => null);
        Func<WorldView, EntityId> findParty = _ => hero;

        AddChild(new SceneFade(_host, scenes, findParty));
        AddChild(new WorldLight(_host, scenes, findParty) { Sun = sun, Environment = environment, Usual = world => isInCave(world) ? cave : outside, Hour = findHour });
    }
}

public partial class Film(WorldHost host, ScenesView scenes, BodyModels models) : Node
{
    public override void _Ready() =>
        AddChild(new SceneScripts(host, scenes, models, (name, body) => name switch
        {
            "sink" => new Sink { Body = body },
            _ => null,
        }));
}

public sealed partial class Sink : SkeletonModifier3D
{
    public required ScriptedBody Body { get; init; }

    public override void _ProcessModificationWithDelta(double delta)
    {
        Skeleton3D skeleton = GetSkeleton();
        int hips = skeleton.FindBone("hips");
        float depth = Body.Steps[^1].Parameters["depth"].AsSingle() * Math.Min(Body.Seconds, 1);
        skeleton.SetBonePosePosition(hips, skeleton.GetBonePosePosition(hips) + (Vector3.Down * depth));
    }
}

public partial class OwnBody(WorldHost host, EntityId who, SkeletonDefinition bones, Skeleton3D skeleton, Node3D sword) : Node3D
{
    private LimpBones _limp = null!;

    public override void _Ready()
    {
        AddChild(skeleton);
        AddChild(sword);
        _limp = new LimpBones(skeleton, bones, body: this);
        host.Stepped += Follow;
    }

    public override void _ExitTree() => host.Stepped -= Follow;

    public override void _Process(double delta) =>
        sword.GlobalTransform = skeleton.GetGlobalTransformInterpolated() * _limp.FindGlobalPose(skeleton.FindBone("hand"));

    private void Follow(World world) => _limp.Follow(world.View, who);
}

/// <summary>An input to which lines are added while it is read.</summary>
internal sealed class TypedOrders : TextReader
{
    public BlockingCollection<string> Lines { get; } = [];

    public override string? ReadLine() => Lines.TryTake(out string? line, Timeout.Infinite) ? line : null;
}

/// <summary>The scenes of the pages on Godot in docs/programming.</summary>
[TestClass]
public sealed class GodotPageTests
{
    [GodotTestMethod]
    public void AMapFollowsAPlaceToItsFloor()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["pieces/town.json"] = """[{ "id": "street", "min": [0, 0, 0], "max": [40, 5, 20] }, { "id": "cave", "min": [0, -10, 0], "max": [40, -2, 20], "floor": "cave" }]""",
        });
        RegionMap pieces = setup.AddPieces();
        ExploredRegions explored = setup.AddExploration(pieces, new ExplorationOptions { FindExplorers = static (_, _) => { } });
        DefinitionCatalog<MapPicture> pictures = setup.AddMapPictures();
        Assert.IsTrue(setup.TryBuild(out _, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        WorldHost host = new();
        MapPart part = new(host, explored, pieces, new Dictionary<string, NavigationMesh>(), pictures);
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(part);
        try
        {
            MapView map = part.Open();
            part.Follow(map, new(10, 0, 10), facingOfCamera: 0, pixelsPerMeter: 4);
            Assert.AreSequenceEqual([new ExploredLayer("town")], map.Layers);
            part.Follow(map, new(10, -6, 10), facingOfCamera: 0, pixelsPerMeter: 4);
            Assert.AreSequenceEqual([new ExploredLayer("town", "cave")], map.Layers);
        }
        finally
        {
            part.Free();
            host.Free();
        }
    }

    [GodotTestMethod]
    public void ABodyThatAGameDrawsItselfGoesLimpWithItsSword()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = """[{ "id": "man", "body": { "radius": 0.3, "height": 1.8 }, "death": { "skeleton": "man" } }]""",
            ["skeletons/all.json"] = """
                [{ "id": "man", "massKilograms": 70, "bones": [
                  { "name": "hips", "radiusMeters": 0.12, "lengthMeters": 0.2, "restPosition": [0, 1, 0] },
                  { "name": "hand", "parent": "hips", "radiusMeters": 0.1, "lengthMeters": 0.1, "restPosition": [0, 0.7, 0], "swingRadians": 0.6 } ] }]
                """,
        });
        EntityDefinitions entities = setup.AddEntities();
        DefinitionCatalog<SkeletonDefinition> skeletons = setup.AddRagdolls();
        setup.Rules.AddClaim("stunned", new ClaimOptions { HoldsTarget = true });
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        using BepuSolidGround ground = new();
        ground.Add(1, [new(-20, 0, -20), new(-20, 0, 20), new(20, 0, 20), new(20, 0, -20)], [0, 1, 2, 0, 2, 3], default, System.Numerics.Quaternion.Identity);
        using IRagdollWorld ragdolls = new BepuRagdollProvider().Create(ground);
        World world = new(schema, Engine.PhysicsTicksPerSecond, seed: 1, physics: new WorldPhysics(ground, Ragdolls: ragdolls));
        EntityId man = world.Create(entities.Make(new DefinitionId("man"), new NavigationPlace(new(2, 0, 0))));
        Skeleton3D skeleton = new();
        skeleton.AddBone("hips");
        skeleton.SetBoneRest(0, new Transform3D(Basis.Identity, new Vector3(0, 1, 0)));
        skeleton.AddBone("hand");
        skeleton.SetBoneParent(1, 0);
        skeleton.SetBoneRest(1, new Transform3D(Basis.Identity, new Vector3(0, 0.7f, 0)));
        skeleton.ResetBonePoses();
        Node3D sword = new();
        WorldHost host = new();
        ((SceneTree)Engine.GetMainLoop()).Root.AddChild(host);
        try
        {
            host.Show(world, who => new OwnBody(host, who, skeletons[new("man")], skeleton, sword));
            Tick();
            Assert.IsLessThan(1e-3f, sword.GlobalPosition.DistanceTo(new Vector3(2, 1.7f, 0)));

            world.Attach(man, new Ragdoll { Condition = "stunned" });
            BonePose[] poses = new BonePose[RagdollMotion.MostBones];
            for (int tick = 0; tick < 200 && !(world.View.TryReadBones(man, poses, out _) && poses[0].Position.Y < 0.3f); tick++)
            {
                Tick();
            }
            Assert.IsLessThan(0.3f, poses[0].Position.Y);
            Assert.IsLessThan(0.2f, sword.GlobalPosition.DistanceTo(poses[1].Position.ToGodot()));
        }
        finally
        {
            host.Free();
        }

        void Tick()
        {
            host._PhysicsProcess(1.0 / Engine.PhysicsTicksPerSecond);
            // Outside of the frames of the engine, nothing else moves on.
            skeleton.Advance(1.0 / Engine.PhysicsTicksPerSecond);
            skeleton.Notification((int)Skeleton3D.NotificationUpdateSkeleton);
            skeleton.GetParent()._Process(1.0 / Engine.PhysicsTicksPerSecond);
        }
    }

    [GodotTestMethod]
    [DataRow("meeting", 1)]
    [DataRow("metting", 0)]
    public async Task APreviewStopsAtItsLastSecond(string scene, float met)
    {
        SceneTree tree = (SceneTree)Engine.GetMainLoop();
        GameSetup setup = new(new MemoryContentFiles
        {
            ["facts/all.json"] = """[{ "id": "met", "type": "flag" }, { "id": "left", "type": "flag" }]""",
            ["entities/all.json"] = """[{ "id": "man" }]""",
            ["levels/cave.json"] = """[{ "id": "captain", "what": "man", "at": [0, 0, 0] }]""",
            ["scenes/all.json"] = """
                [{ "id": "meeting", "roles": { "activator": {} },
                   "steps": [{ "wait": 20 }, { "sets": [{ "fact": "met", "to": true }] }, { "wait": 20 }, { "sets": [{ "fact": "left", "to": true }] }] }]
                """,
        });
        EntityDefinitions entities = setup.AddEntities();
        LevelScenes scenes = setup.AddScenes(new SceneOptions { Levels = setup.AddLevels(entities) });
        FactNames facts = setup.Facts;
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        World world = new(schema, Engine.PhysicsTicksPerSecond, seed: 1);
        EntityId hero = world.Create(new NewEntity());
        int frames = 0;
        Stage stage = new(world, hero, entities, new ScenesView(scenes, static (_, _) => null), talks: null, isLoading: () => frames < 3)
        {
            Arguments = ["--play", scene, "--from", "20.1", "--to", "20.3", "--lead", "0.1"],
        };
        tree.Root.AddChild(stage);
        try
        {
            for (; !stage.Preview!.IsDone; frames++)
            {
                Assert.IsLessThan(1000, frames);
                await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            }
            Assert.AreEqual((met, 0), (world.View.GetFact(facts["met"]), world.View.GetFact(facts["left"])));
            Assert.IsTrue(tree.Paused);
            Assert.IsFalse(stage.ShowsHud);
        }
        finally
        {
            tree.Paused = false;
            stage.Preview!.Free();
            stage.Free();
        }
    }

    [GodotTestMethod]
    public async Task OrdersArePlayedOneAfterTheOtherAndAnEarlierSecondFromTheBeginning()
    {
        SceneTree tree = (SceneTree)Engine.GetMainLoop();
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = """[{ "id": "man" }]""",
            ["levels/cave.json"] = """[{ "id": "captain", "what": "man", "at": [0, 0, 0] }]""",
            ["scenes/all.json"] = """
                [{ "id": "meeting", "roles": { "activator": {}, "captain": {} }, "steps": [{ "wait": 0.1 }, { "script": { "who": "captain", "name": "sink" } }, { "wait": 1.9 }] }]
                """,
        });
        EntityDefinitions entities = setup.AddEntities();
        Levels level = setup.AddLevels(entities);
        LevelScenes scenes = setup.AddScenes(new SceneOptions { Levels = level });
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        List<string> answers = [];
        List<Stage> stages = [];
        Load();
        ScenePreview preview = stages[0].Preview!;
        preview.Answered += answers.Add;
        try
        {
            for (int frames = 0; answers.Count < 9; frames++)
            {
                Assert.IsLessThan(3000, frames, string.Join('\n', answers));
                await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            }
            Assert.AreSequenceEqual(
            [
                """{"order":"play","ok":true,"faults":[]}""",
                """{"order":"play 0 0.3","ok":true,"from":0,"to":0.3,"faults":[]}""",
                """{"order":"play 0.35 0.5","ok":true,"from":0.35,"to":0.5,"faults":[]}""",
                """{"order":"play 1 1.2","ok":true,"from":1,"to":1.2,"lateScripts":["sink on captain"],"faults":[]}""",
                """{"order":"picture 1.5 a.png","ok":false,"faults":["there are no pictures with --headless"]}""",
                """{"order":"play 3 4","ok":false,"faults":["it ends before second 4"]}""",
                """{"order":"play 0.5 0.6","ok":true,"from":0.5,"to":0.6,"lateScripts":["sink on captain"],"faults":[]}""",
                """{"order":"play","ok":false,"faults":["road.json(3): no such field"]}""",
                """{"order":"play 0.7 0.8","ok":false,"faults":["road.json(3): no such field"]}""",
            ], answers);
            Assert.HasCount(2, stages);
        }
        finally
        {
            tree.Paused = false;
            preview.Free();
            stages.Where(GodotObject.IsInstanceValid).ToList().ForEach(static stage => stage.Free());
        }

        Error Load()
        {
            // Two hosts at a time would both set the time scale.
            stages.LastOrDefault()?.Free();
            if (stages.Count == 2)
            {
                GD.PushError("road.json(3): no such field");
                return Error.Ok;
            }
            World world = new(schema, Engine.PhysicsTicksPerSecond, seed: 1);
            level.Create(world, "cave");
            Stage stage = new(world, world.Create(new NewEntity()), entities, new ScenesView(scenes, static (_, _) => null), talks: null, isLoading: static () => false)
            {
                Arguments = ["--play", "meeting", "--orders", "--lead", "0.1"],
                Orders = new StringReader("play\nplay 0 0.3\n\nplay 0.35 0.5\nplay 1 1.2\npicture 1.5 a.png\nplay 3 4\nplay 0.5 0.6\nplay\nplay 0.7 0.8\n"),
                LoadAgain = Load,
            };
            stages.Add(stage);
            tree.Root.AddChild(stage);
            return Error.Ok;
        }
    }

    // The files are watched in a folder of its own, but the content of the test does not come from them.
    [GodotTestMethod]
    public async Task ARestartShowsAFreshWorldAndAFaultLeavesTheOneBefore()
    {
        SceneTree tree = (SceneTree)Engine.GetMainLoop();
        string folder = Directory.CreateTempSubdirectory("ore-restart-").FullName;
        string file = Path.Combine(folder, "road.json");
        await File.WriteAllTextAsync(file, "[]");
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = "[]",
            ["levels/cave.json"] = "[]",
            ["scenes/all.json"] = """[{ "id": "meeting", "roles": { "activator": {} }, "steps": [{ "wait": 5 }] }]""",
        });
        EntityDefinitions entities = setup.AddEntities();
        LevelScenes scenes = setup.AddScenes(new SceneOptions { Levels = setup.AddLevels(entities) });
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        using TypedOrders orders = new();
        List<string> taken = [];
        List<string> answers = [];
        World? shown = null;
        Func<(World, EntityId)?> give = Make;
        int loads = 0;
        (World first, EntityId hero) = Make()!.Value;
        Stage stage = new(first, hero, entities, new ScenesView(scenes, static (_, _) => null), talks: null, isLoading: static () => false)
        {
            Arguments = ["--play", "meeting", "--orders", "--lead", "0.1"],
            Folders = [folder],
            Orders = orders,
            LoadAgain = () =>
            {
                loads++;
                GD.PushError("nothing to load");
                return Error.Ok;
            },
            Take = changes =>
            {
                taken.Add(string.Join(' ', [.. Names("changed", changes.Changed), .. Names("added", changes.Added), .. Names("removed", changes.Removed)]));
                return give();
            },
        };
        tree.Root.AddChild(stage);
        ScenePreview preview = stage.Preview!;
        WorldHost host = stage.GetChildren().OfType<WorldHost>().Single();
        preview.Answered += answers.Add;
        try
        {
            Assert.AreEqual("""{"order":"play 0.5 0.6","ok":true,"from":0.5,"to":0.6,"faults":[]}""", await OrderAsync("play 0.5 0.6"));
            Assert.AreEqual("""{"order":"play 0.2 0.3","ok":true,"from":0.2,"to":0.3,"faults":[]}""", await OrderAsync("play 0.2 0.3"));
            Assert.AreSequenceEqual([""], taken, "An earlier second needs a fresh world only.");
            Assert.AreSame(shown, host.World);

            World good = shown!;
            give = static () => throw new InvalidDataException("road.json(3): no such field");
            await File.WriteAllTextAsync(Path.Combine(folder, "new.json"), "[]");
            string fault = await OrderAsync("play 0.4 0.5");
            Assert.Contains("road.json(3): no such field", fault);
            Assert.ContainsSingle(TestHost.Exceptions.TakeAll());
            Assert.AreEqual(fault, (await OrderAsync("play 0.2 0.3")).Replace("0.2 0.3", "0.4 0.5"), "It is not asked again before a change.");
            Assert.AreSame(good, host.World);
            Assert.IsTrue(tree.Paused);

            give = Make;
            File.Delete(Path.Combine(folder, "new.json"));
            await File.WriteAllTextAsync(file, "[1]");
            Assert.AreEqual("""{"order":"play 0.4 0.5","ok":true,"from":0.4,"to":0.5,"faults":[]}""", await OrderAsync("play 0.4 0.5"));
            Assert.AreSequenceEqual(["", "added new.json", "changed road.json removed new.json"], taken);
            Assert.AreNotSame(good, host.World);
            Assert.AreEqual(0, loads);

            give = static () => null;
            Assert.AreEqual("""{"order":"play","ok":false,"faults":["nothing to load"]}""", await OrderAsync("play"));
            Assert.AreEqual(1, loads);
        }
        finally
        {
            tree.Paused = false;
            orders.Lines.CompleteAdding();
            preview.Free();
            stage.Free();
            Directory.Delete(folder, recursive: true);
        }

        (World, EntityId)? Make()
        {
            shown = new(schema, Engine.PhysicsTicksPerSecond, seed: 1);
            return (shown, shown.Create(new NewEntity()));
        }

        static IEnumerable<string> Names(string what, IReadOnlyList<string> files) => files.Select(one => $"{what} {Path.GetFileName(one)}");

        async Task<string> OrderAsync(string order)
        {
            int before = answers.Count;
            orders.Lines.Add(order);
            for (int frames = 0; answers.Count == before; frames++)
            {
                Assert.IsLessThan(3000, frames, order);
                await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            }
            return answers[^1];
        }
    }

    [GodotTestMethod]
    public void ASceneFadesAndChangesTheLightAndTheGameGetsItsOwnBack()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["entities/all.json"] = "[]",
            ["levels/cave.json"] = "[]",
            ["lights/all.json"] = """
                [{ "id": "cave", "sun": { "strength": 0 }, "exposure": 0.5 },
                 { "id": "morning", "sun": { "strength": 2 } }, { "id": "outside", "hours": [{ "at": 6, "light": "morning" }] },
                 { "id": "dusk", "sun": { "from": [1, 0, 0], "color": "#ff0000" }, "ambient": { "strength": 0.2 }, "background": { "color": "#0000ff" }, "fog": { "begin": 5, "end": 30 } }]
                """,
            ["scenes/all.json"] = """
                [{ "id": "evening", "roles": { "activator": { "held": false } }, "takesCamera": "activator",
                   "steps": [{ "fade": { "to": "white", "seconds": 0 } }, { "light": { "to": "dusk", "seconds": 0 } }, { "wait": 20 }] }]
                """,
        });
        LevelScenes scenes = setup.AddScenes(new SceneOptions { Levels = setup.AddLevels(setup.AddEntities()) });
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        World world = new(schema, Engine.PhysicsTicksPerSecond, seed: 1);
        EntityId hero = world.Create(new NewEntity());
        bool isInCave = false;
        double? hour = null;
        DirectionalLight3D sun = new() { Rotation = new(-1, -0.6f, 0), LightEnergy = 1.1f };
        global::Godot.Environment environment = new() { FogDensity = 0.5f, AmbientLightEnergy = 0.45f };
        Basis before = sun.Basis;
        Evening evening = new(world, hero, new ScenesView(scenes, static (_, _) => null), sun, environment, _ => isInCave, new("cave"), new("outside"), _ => hour);
        Node root = ((SceneTree)Engine.GetMainLoop()).Root;
        root.AddChild(sun);
        root.AddChild(evening);
        Camera3D camera = new();
        evening.AddChild(camera);
        camera.MakeCurrent();
        try
        {
            SceneFade fade = evening.GetChildren().OfType<SceneFade>().Single();
            Frame();
            Assert.AreEqual((global::Godot.Environment.FogModeEnum.Depth, 0f), (environment.FogMode, environment.FogDensity), "The first picture prepares the other kind of fog.");
            Frame();
            Assert.AreEqual(global::Godot.Environment.FogModeEnum.Exponential, environment.FogMode);
            Assert.IsFalse(fade.Visible);
            Assert.AreEqual((before, 1.1f, 0f), (sun.Basis, sun.LightEnergy, environment.FogDensity));
            Assert.IsTrue(environment.FogEnabled, "It is switched on at once, since that makes a frame long.");
            hour = 7;
            Frame();
            Frame(2);
            Assert.AreEqual(2f, sun.LightEnergy);
            sun.LightEnergy = 3;
            Frame();
            Assert.AreEqual(3f, sun.LightEnergy, "While the hour stands still, nothing is written.");
            isInCave = true;
            Frame();
            Frame(2);
            Assert.AreEqual((0f, 0.5f), (sun.LightEnergy, environment.TonemapExposure));

            world.Attach(world.Entity, new PlayScene(new("evening")) { Activator = hero });
            evening.GetChildren().OfType<WorldHost>().Single()._PhysicsProcess(1.0 / Engine.PhysicsTicksPerSecond);
            Frame();
            Assert.IsTrue(fade.Visible);
            Assert.AreEqual((-1, 1f), (fade.Layer, fade.Strength));
            Assert.AreEqual(Colors.White, fade.GetChild<ColorRect>(0).Color);
            Assert.IsLessThan(1e-4f, sun.GlobalBasis.Z.DistanceTo(Vector3.Right));
            Assert.AreEqual((Colors.Red, Colors.Blue, 0.2f), (sun.LightColor, environment.BackgroundColor, environment.AmbientLightEnergy));
            Assert.AreEqual((true, 1f, 5f, 30f), (environment.FogEnabled, environment.FogDensity, environment.FogDepthBegin, environment.FogDepthEnd));
            Assert.AreEqual(global::Godot.Environment.FogModeEnum.Depth, environment.FogMode);
        }
        finally
        {
            evening.Free();
        }
        Assert.AreEqual((before, 1.1f, Colors.White), (sun.Basis, sun.LightEnergy, sun.LightColor));
        Assert.AreEqual((false, 0.5f, 0.45f, 1f, Colors.Black), (environment.FogEnabled, environment.FogDensity, environment.AmbientLightEnergy, environment.TonemapExposure, environment.BackgroundColor));
        Assert.AreEqual((global::Godot.Environment.FogModeEnum.Exponential, 10f, 100f), (environment.FogMode, environment.FogDepthBegin, environment.FogDepthEnd));
        sun.Free();

        void Frame(double seconds = 0.01)
        {
            foreach (Node node in evening.GetChildren().Where(static node => node is SceneFade or WorldLight))
            {
                node._Process(seconds);
            }
        }
    }

    [GodotTestMethod]
    public void TheLightIsShownWithoutASunThatIsGone()
    {
        GameSetup setup = new(new MemoryContentFiles { ["entities/all.json"] = "[]", ["levels/cave.json"] = "[]", ["scenes/all.json"] = "[]" });
        LevelScenes scenes = setup.AddScenes(new SceneOptions { Levels = setup.AddLevels(setup.AddEntities()) });
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        World world = new(schema, Engine.PhysicsTicksPerSecond, seed: 1);
        DirectionalLight3D sun = new();
        sun.Free();
        WorldHost host = new();
        using WorldLight light = new(host, new ScenesView(scenes, static (_, _) => null), _ => default) { Sun = sun };
        Node root = ((SceneTree)Engine.GetMainLoop()).Root;
        root.AddChild(host);
        host.Show(world, _ => null);
        root.AddChild(light);

        light._Process(0.01);

        light.Free();
        host.Free();
    }

    [GodotTestMethod]
    public void AClickSendsTheHeroThere()
    {
        SceneTree tree = (SceneTree)Engine.GetMainLoop();
        string scene = $"{TestHost.Folder}main.tscn";
        DirAccess.MakeDirRecursiveAbsolute(TestHost.Folder);
        using (FileAccess file = FileAccess.Open(scene, FileAccess.ModeFlags.Write))
        {
            file.StoreString(ReadExample("text"));
        }
        Game game = GD.Load<PackedScene>(scene).Instantiate<Game>();
        Camera3D camera = game.GetNode<Camera3D>("Camera");
        tree.Root.AddChild(game);
        try
        {
            camera.MakeCurrent();
            WorldHost host = game.GetChildren().OfType<WorldHost>().Single();
            host._PhysicsProcess(1.0 / Engine.PhysicsTicksPerSecond);

            using InputEventMouseButton click = new() { ButtonIndex = MouseButton.Left, Pressed = true, Position = camera.UnprojectPosition(new Vector3(-2, 0, 1)) };
            game._UnhandledInput(click);
            for (int tick = 0; tick < 2 * Engine.PhysicsTicksPerSecond; tick++)
            {
                host._PhysicsProcess(1.0 / Engine.PhysicsTicksPerSecond);
            }

            List<EntityId> shown = [];
            host.FindShown(shown);
            Assert.IsTrue(host.TryGetNode(Assert.ContainsSingle(shown), out Node3D? node));
            Assert.IsLessThan(0.1f, node.Position.DistanceTo(new Vector3(-2, 0, 1)));

            PlaceLabel label = new() { Host = host, Who = shown[0] };
            game.AddChild(label);
            Assert.IsFalse(host.StepsWhileDrawing);
            host.StepsWhileDrawing = true;
            host._Process(1.0 / Engine.PhysicsTicksPerSecond);
            RenderingServer.ForceDraw(swapBuffers: false);
            label._Process(1.0 / Engine.PhysicsTicksPerSecond);
            Assert.AreEqual($"{-2.0:0.0}", label.Text);
            host._PhysicsProcess(1.0 / Engine.PhysicsTicksPerSecond);
            Assert.IsGreaterThan(TimeSpan.Zero, host.LastDrawnStep.Taken);
        }
        finally
        {
            game.Free();
        }
    }

    [GodotTestMethod]
    public void TheProjectOfThePageHasOnlySettingsOfGodot()
    {
        using ConfigFile project = new();
        Assert.AreEqual(Error.Ok, project.Parse(ReadExample("ini")));

        string[] settings = [.. project.GetSections().Where(static section => section.Length > 0).SelectMany(section => project.GetSectionKeys(section).Select(key => $"{section}/{key}"))];
        Assert.HasCount(5, settings);
        Assert.IsEmpty(settings.Where(static setting => !ProjectSettings.HasSetting(setting)));
    }

    private static string ReadExample(string language)
    {
        string page = System.IO.File.ReadAllText(ProjectSettings.GlobalizePath("res://../../docs/programming/godot.md"));
        return page.Split($"```{language}\n")[1].Split("```")[0];
    }
}

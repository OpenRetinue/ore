// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System.Runtime.CompilerServices;
using System.Threading;
using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Content;
using Ore.Navigation;
using Ore.Navigation.DotRecast;
using Ore.Presentation.Maps;
using Ore.Simulation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Exploration;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using N = System.Numerics;
using NavigationMesh = Ore.Navigation.DotRecast.NavigationMesh;

namespace Ore.Godot.Tests;

// A street of 40 m along X and 20 m along Z goes on in a yard with a floor of its own along Z, and in fields along X. A cave lies below the street.
[TestClass]
public sealed class MapViewTests : IDisposable
{
    private const float Tick = 1f / 60;

    private static readonly ExploredLayer Street = new("town"), Yard = new("town", "yard"), Cave = new("town", "cave"), Fields = new("fields");

    private static readonly Lazy<IReadOnlyList<NavigationMesh>> Meshes = new(static () => NavigationMesh.BuildRegions(
        new Dictionary<string, NavigationGeometry>
        {
            ["town"] = Quads((new(0, 0, 0), new(40, 0, 20)), (new(0, 0, 20), new(20, 0, 34)), (new(4, -6, 2), new(36, -6, 18))),
            ["fields"] = Quads((new(40, 0, 0), new(60, 0, 12))),
        },
        new NavigationMeshSettings()));

    private readonly SceneTree _tree = (SceneTree)Engine.GetMainLoop();
    private readonly WorldHost _host = new();
    private readonly RegionMap _map;
    private readonly ExploredRegions _explored;
    private readonly DefinitionCatalog<MapPicture> _pictures;
    private readonly RuleSchema _schema;
    private readonly string _image = TestHost.Folder + "well.tres";
    private readonly List<Node> _nodes = [];
    private World _world;

    public MapViewTests()
    {
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(TestHost.Folder));
        using Image red = Image.CreateEmpty(4, 4, useMipmaps: false, Image.Format.Rgb8);
        red.Fill(Colors.Red);
        ResourceSaver.Save(ImageTexture.CreateFromImage(red), _image);
        GameSetup setup = new(new MemoryContentFiles
        {
            ["pieces/town.json"] = """
                [{ "id": "street", "min": [0, 0, 0], "max": [40, 12, 20], "links": [{ "to": "field", "at": [40, 0, 6] }, { "to": "yard", "at": [10, 0, 20] }] },
                 { "id": "yard", "min": [0, 0, 20], "max": [20, 12, 34], "floor": "yard" }, { "id": "cave", "min": [0, -10, 0], "max": [40, -2, 20], "floor": "cave" }]
                """,
            ["pieces/fields.json"] = """[{ "id": "field", "min": [40, 0, 0], "max": [60, 12, 12] }]""",
            ["maps/all.json"] = $$"""
                [{ "id": "above", "pieces": ["street", "yard"], "image": "{{_image}}", "at": [10, 0, 18], "width": 12, "height": 8, "facing": 2.6, "order": 2 },
                 { "id": "below", "pieces": ["street"], "image": "{{_image}}", "at": [30, 0, 10], "width": 4, "height": 4 },
                 { "id": "lost", "pieces": ["street"], "image": "res://missing.tres", "at": [30, 0, 10], "width": 4, "height": 4 }]
                """,
        });
        _map = setup.AddPieces();
        _explored = setup.AddExploration(_map, new ExplorationOptions { FindExplorers = static (_, _) => { } });
        _pictures = setup.AddMapPictures();
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join('\n', problems));
        _schema = schema;
        _tree.Root.AddChild(_host);
        _world = Show();
    }

    public void Dispose()
    {
        foreach (Node node in Enumerable.Reverse(_nodes))
        {
            node.Free();
        }
        _host.Free();
    }

    [GodotTestMethod]
    public void TheGroundIsSplitByFloorsAsItsSquaresAre()
    {
        Dictionary<ExploredLayer, FloorShape> floors = FloorShape.Split(SurfaceOf("town"), _explored, CancellationToken.None);

        Assert.AreSequenceEqual([Street, Cave, Yard], floors.Keys.OrderBy(static layer => layer.Floor));
        foreach ((ExploredLayer layer, float width, float depth) in (ReadOnlySpan<(ExploredLayer, float, float)>)[(Street, 40, 20), (Yard, 20, 14), (Cave, 32, 16)])
        {
            FloorShape floor = floors[layer];
            float area = 0;
            for (int first = 0; first < floor.Indices.Length; first += 3)
            {
                (Vector2 a, Vector2 b, Vector2 c) = (floor.Points[floor.Indices[first]], floor.Points[floor.Indices[first + 1]], floor.Points[floor.Indices[first + 2]]);
                area += floor.Offsets[floor.Indices[first]] == Vector2.Zero ? MathF.Abs((b - a).Cross(c - a)) / 2 : 0;
            }
            // Less the rim that a walker cannot enter.
            Assert.IsInRange((width - 1.4f) * (depth - 1.4f), width * depth, area, $"{layer}");
            // Such a corner would leave a gap, which flickers while the map moves.
            Assert.AreEqual(0, CountCornersOnSides(floor), $"{layer}");
        }
    }

    [GodotTestMethod]
    public void AFloorIsShownWithItsDegreesAndPicturesAndARegionThatFailsIsLeftOut()
    {
        List<string> asked = [];
        MapGround ground = Add(new MapGround(_host, _explored, _map, region =>
        {
            asked.Add(region);
            return region == "fields" && asked.Count == 1 ? throw new InvalidOperationException("a fault of the game") : SurfaceOf(region);
        }, _pictures.All));
        MapView view = Add(new MapView(ground) { Size = new(400, 300), Layers = [Fields, Street] });
        MapView small = Add(new MapView(ground) { Size = new(100, 100), Layers = [Street, Yard] });

        for (int frame = 0; frame < 500 && MeshesIn(view).Count < 3; frame++)
        {
            Thread.Sleep(5);
            ground._Process(Tick);
            view._Process(Tick);
            small._Process(Tick);
        }

        Assert.AreSequenceEqual(["fields", "town"], asked);
        Assert.Contains("the region 'fields': System.InvalidOperationException: a fault of the game", Assert.ContainsSingle(TestHost.Exceptions.TakeAll()));
        List<MeshInstance2D> shown = MeshesIn(view);
        Assert.HasCount(3, shown, "the ground of the street and two pictures");
        Assert.AreSequenceEqual([false, true, true], shown.Select(static one => one.Texture is not null));
        // The one with the higher order comes last.
        Assert.AreEqual(10, Middle(shown[2]).X, 0.01f);
        Assert.AreEqual(18, Middle(shown[2]).Y, 0.01f);
        Assert.HasCount(4, MeshesIn(small), "the ground of two floors, and a picture on both that is drawn for each");

        ground.Reload("town");
        ground.Reload("fields");
        for (int frame = 0; frame < 500 && MeshesIn(view).Count < 4; frame++)
        {
            Thread.Sleep(5);
            ground._Process(Tick);
            view._Process(Tick);
        }
        Assert.HasCount(4, MeshesIn(view));
        Assert.AreSequenceEqual(["fields", "town", "fields"], asked, "the ground of the town is there");

        view.Projection = new MapProjection(new(12, 0, 5), 0.7f, 9);
        N.Vector2 expected = view.Projection.ToMap(new(3, 0, 8));
        Vector2 at = shown[0].GetGlobalTransform() * new Vector2(3, 8);
        Assert.AreEqual(0, at.DistanceTo(new Vector2(200 + expected.X, 150 + expected.Y)), 0.01f);

        view.Layers = [Cave];
        view._Process(Tick);
        ground._Process(Tick);
        view._Process(Tick);
        Assert.HasCount(1, MeshesIn(view), "the ground was made with that of the street");
    }

    [GodotTestMethod]
    public async Task APictureIsThereAgainWhenItsWrapperWasJustCollected()
    {
        MapGround ground = Add(new MapGround(_host, _explored, _map, findSurface: null, _pictures.All));
        MapView view = Add(new MapView(ground) { Size = new(400, 300) });
        // Another test may have loaded the same image.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        using ManualResetEventSlim isBlocked = new(), goOn = new();
        RegionLoaderTests.BlockFinalizers(isBlocked, goOn);
        GC.Collect();
        Assert.IsTrue(isBlocked.Wait(5000));
        ShowPicture(ground, view);
        view.Layers = [];
        // Godot lets go of a load after some frames, and then only the wrapper holds the image.
        for (int frame = 0; frame < 3; frame++)
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        }
        GC.Collect();
        Assert.IsTrue(ResourceLoader.HasCached(_image));

        using System.Threading.Timer timer = new(_ => goOn.Set(), null, 100, Timeout.Infinite);
        ShowPicture(ground, view, afterFirst: () =>
        {
            goOn.Wait();
            GC.WaitForPendingFinalizers();
        });

        IReadOnlyList<string> logged = TestHost.Exceptions.TakeAll();
        Assert.IsEmpty(logged, string.Join('\n', logged));
    }

    // Not inlined, so that the test holds nothing of what they make.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ShowPicture(MapGround ground, MapView view, Action? afterFirst = null)
    {
        view.Layers = [Yard];
        ground._Process(Tick);
        afterFirst?.Invoke();
        for (int frame = 0; frame < 500 && MeshesIn(view).Count == 0; frame++)
        {
            Thread.Sleep(5);
            ground._Process(Tick);
            view._Process(Tick);
        }
        Assert.HasCount(1, MeshesIn(view));
    }

    [GodotTestMethod]
    public void AGroundThatIsFreedDuringALoadLeavesNothingInTheLoaderOfGodot()
    {
        MapGround ground = new(_host, _explored, _map, findSurface: null, _pictures.All);
        _tree.Root.AddChild(ground);
        ground.Use(Yard);
        ground._Process(Tick);
        Assert.AreNotEqual(ResourceLoader.ThreadLoadStatus.InvalidResource, ResourceLoader.LoadThreadedGetStatus(_image));

        ground.Free();

        for (int round = 0; round < 500 && ResourceLoader.LoadThreadedGetStatus(_image) == ResourceLoader.ThreadLoadStatus.InProgress; round++)
        {
            Thread.Sleep(5);
        }
        Assert.AreEqual(ResourceLoader.ThreadLoadStatus.InvalidResource, ResourceLoader.LoadThreadedGetStatus(_image));
    }

    [GodotTestMethod]
    public void AReloadBeforeTheAnswerIsThereAsksOnceMore()
    {
        using ManualResetEventSlim isReloaded = new();
        int asked = 0;
        MapGround ground = Add(new MapGround(_host, _explored, _map, region =>
        {
            isReloaded.Wait(TimeSpan.FromSeconds(10));
            return Interlocked.Increment(ref asked) == 1 ? null : SurfaceOf(region);
        }));
        MapView view = Add(new MapView(ground) { Size = new(400, 300), Layers = [Street] });
        ground.Reload("town");
        isReloaded.Set();

        for (int frame = 0; frame < 500 && MeshesIn(view).Count == 0; frame++)
        {
            Thread.Sleep(5);
            ground._Process(Tick);
            view._Process(Tick);
        }

        Assert.HasCount(1, MeshesIn(view));
        Assert.AreEqual(2, asked);
    }

    [GodotTestMethod]
    public void OnlyWhatIsNewIsReadAndAnotherWorldAnew()
    {
        MapFloor floor = new(_explored, Street);
        floor.Add(FloorShape.Split(SurfaceOf("town"), _explored, CancellationToken.None)[Street]);
        floor.Update(_explored, _world);
        ImageTexture degrees = floor.Degrees!;
        Assert.AreEqual(0, floor.ShownAt(5, 5));

        _world.Request(_explored.Uncover, new Uncover(_world.Entity, "town"));
        _host._PhysicsProcess(Tick);
        floor.Update(_explored, _world);
        Assert.AreEqual(0, floor.ShownAt(5, 5), "nothing told it");
        floor.Note(new(5, 5, 6, 6));
        floor.Update(_explored, _world);
        Assert.AreEqual((255, 0), (floor.ShownAt(5, 5), floor.ShownAt(7, 5)));
        floor.NoteAll();
        floor.Update(_explored, _world);
        // Beyond the last square is no ground, and it is as bright as that beside it.
        Assert.AreEqual((255, 255, 255), (floor.ShownAt(7, 5), floor.ShownAt(-1, 5), floor.ShownAt(3, 10)));
        Assert.AreSame(degrees, floor.Degrees);

        floor.NoteAll();
        floor.Update(_explored, Show());
        Assert.AreEqual((0, 0), (floor.ShownAt(5, 5), floor.ShownAt(-1, 5)));
    }

    private static int CountCornersOnSides(FloorShape floor)
    {
        int count = 0;
        for (int corner = 0; corner < floor.Indices.Length; corner++)
        {
            (Vector2 start, Vector2 end) = (floor.Points[floor.Indices[corner]], floor.Points[floor.Indices[corner % 3 == 2 ? corner - 2 : corner + 1]]);
            if (floor.Offsets[floor.Indices[corner]] == Vector2.Zero)
            {
                count += floor.Points.Where((point, index) => floor.Offsets[index] == Vector2.Zero && point != start && point != end
                    && Geometry2D.GetClosestPointToSegment(point, start, end).DistanceTo(point) < 0.0005f).Count();
            }
        }
        return count;
    }

    private World Show()
    {
        _world = new(_schema, Engine.PhysicsTicksPerSecond, seed: 1);
        _explored.Begin(_world);
        _host.Show(_world, static _ => null);
        return _world;
    }

    private T Add<T>(T node)
        where T : Node
    {
        _nodes.Add(node);
        _tree.Root.AddChild(node);
        return node;
    }

    private static List<MeshInstance2D> MeshesIn(MapView view) => [.. view.FindChildren("*", nameof(MeshInstance2D), recursive: true, owned: false).Cast<MeshInstance2D>()];

    private static Vector2 Middle(MeshInstance2D node)
    {
        Aabb box = node.Mesh.GetAabb();
        return new(box.GetCenter().X, box.GetCenter().Y);
    }

    private static GroundSurface SurfaceOf(string region) => Meshes.Value.Single(mesh => mesh.Region == region).GetSurface();

    private static NavigationGeometry Quads(params (N.Vector3 Low, N.Vector3 High)[] quads) => new()
    {
        Vertices = [.. quads.SelectMany(static quad => (N.Vector3[])[quad.Low, quad.Low with { Z = quad.High.Z }, quad.High, quad.Low with { X = quad.High.X }])],
        Triangles = [.. quads.SelectMany(static (_, index) => (int[])[index * 4, (index * 4) + 1, (index * 4) + 2, index * 4, (index * 4) + 2, (index * 4) + 3])],
        TriangleLayers = [.. quads.SelectMany(static _ => (uint[])[1, 1])],
    };
}

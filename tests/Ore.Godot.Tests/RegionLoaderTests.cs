// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading;
using Godot;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Ore.Content;
using Ore.Physics;
using Ore.Simulation;
using Ore.Simulation.Regions;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.Things;

namespace Ore.Godot.Tests;

[TestClass]
public sealed partial class RegionLoaderTests : IDisposable
{
    private static readonly string Folder = TestHost.Folder + "regions/";

    private readonly SceneTree _tree = (SceneTree)Engine.GetMainLoop();
    private readonly Node3D _parent = new();
    private readonly Part _part = new();
    private readonly RuleSchema _schema;
    private readonly RegionMap _map;
    private readonly Levels _levels;
    private readonly World _world;
    private readonly WorldRegions _regions;
    private readonly RegionLoader _loader;

    public RegionLoaderTests()
    {
        GameSetup setup = new(new MemoryContentFiles
        {
            ["pieces/west.json"] = """[{ "id": "hall", "min": [0, -1, 0], "max": [32, 6, 8], "links": [{ "to": "field", "at": [32, 0, 4] }] }]""",
            ["pieces/east.json"] = """[{ "id": "field", "min": [32, -1, 0], "max": [96, 6, 8] }]""",
            ["levels/west.json"] = "[]",
        });
        _map = setup.AddPieces();
        _levels = setup.AddLevels(pieces: _map);
        setup.Rules.AddProjectiles(new());
        Assert.IsTrue(setup.TryBuild(out RuleSchema? schema, out IReadOnlyList<ContentProblem> problems), string.Join("\n", problems));
        _schema = schema!;
        _world = new World(_schema, ticksPerSecond: 10, seed: 1);
        _regions = RegionsOf(_world);
        DirAccess.MakeDirRecursiveAbsolute(Folder);
        foreach (string region in (string[])["west", "east"])
        {
            Node3D scene = new() { Name = "Ground" };
            scene.AddChild(new Node3D { Name = "Stone" });
            scene.GetChild(0).Owner = scene;
            PackedScene packed = new();
            packed.Pack(scene);
            ResourceSaver.Save(packed, Folder + region + ".tscn");
            scene.Free();
        }
        _tree.Root.AddChild(_parent);
        _loader = new RegionLoader(_parent, region => Folder + region + ".tscn", [_part], TimeSpan.Zero);
    }

    public void Dispose()
    {
        _loader.Dispose();
        _regions.Dispose();
        _parent.Free();
    }

    [GodotTestMethod]
    public void ARegionJoinsWithItsPartAndLeavesItWhenLetGoAndComesBackUnderItsName()
    {
        _regions.SetSource("camera", new(4, 0, 4));
        _regions.Update();
        _loader.Begin(_world, _regions, []);

        RunUntil(() => _loader.Attached.Contains("west"));
        Assert.IsTrue(_regions.IsLoaded("west"));
        Assert.AreEqual("attach west", _part.Told[^1]);
        Assert.IsInstanceOfType<Node3D>(_parent.GetNode("west"));

        _regions.SetSource("camera", new(90, 0, 4));
        RunUntil(() => _loader.Attached.Contains("east") && !_loader.Attached.Contains("west"));
        Assert.Contains("detach west", _part.Told);
        Assert.IsFalse(_regions.IsLoaded("west"));

        _regions.SetSource("camera", new(4, 0, 4));
        RunUntil(() => _loader.Attached.Contains("west"));
        Assert.AreEqual("west", _parent.GetNode<Node3D>("west").Name.ToString());
    }

    [GodotTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OneRegionAnUpdateIsLetGoAndOneThatWaitsStaysIfItIsWantedAgain(bool isWantedAgain)
    {
        _loader.Begin(_world, _regions, ["west", "east"]);
        for (int tick = 0; tick < 20; tick++)
        {
            _world.Step();
            _world.Events.Deliver();
            _regions.Update();
        }

        _loader.Update();
        string waiting = Assert.ContainsSingle(_loader.Attached);
        if (isWantedAgain)
        {
            _regions.SetSource("camera", waiting == "west" ? new(4, 0, 4) : new(90, 0, 4));
            _regions.Update();
        }
        _loader.Update();

        Assert.AreEqual(isWantedAgain, _loader.Attached.Contains(waiting));
        Assert.AreEqual(isWantedAgain, _regions.IsLoaded(waiting));
    }

    [GodotTestMethod]
    public void NothingOfTheOldWorldIsInTheTreeOnceAnotherIsTakenUp()
    {
        _loader.Begin(_world, _regions, ["west", "east"]);

        _loader.Begin(_world, _regions, []);

        Assert.AreEqual(0, _parent.GetChildCount());
    }

    [GodotTestMethod]
    public void ARegionJoinsOnlyOnceItsPartsHaveAddedThemselvesAhead()
    {
        Part large = new() { FramesAhead = 3 };
        using RegionLoader loader = new(_parent, region => Folder + region + ".tscn", [_part, large], TimeSpan.Zero);
        _regions.SetSource("camera", new(4, 0, 4));
        _regions.Update();
        loader.Begin(_world, _regions, []);

        for (int frames = 1; frames <= 3; frames++)
        {
            RunUntil(() => large.Told.Count == 1 + frames, loader);
            Assert.IsTrue(loader.IsLoading);
            Assert.IsFalse(_regions.IsLoaded("west"));
            Assert.AreEqual(0, _parent.GetChildCount());
        }
        Assert.IsNotNull(large.Scene);
        Assert.AreNotEqual(System.Environment.CurrentManagedThreadId, large.SceneOn);
        Assert.AreSame(large.Made, large.SceneWith);
        loader.Update();

        Assert.AreEqual("prepare west, ahead west, ahead west, ahead west, attach west", string.Join(", ", large.Told));
        Assert.AreEqual("prepare west, attach west", string.Join(", ", _part.Told));
        Assert.AreSame(_parent.GetNode("west"), large.Scene);
        Assert.IsTrue(_regions.IsLoaded("west"));
        Assert.IsFalse(loader.IsLoading);
    }

    [GodotTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ARegionThatIsNotWantedAnyMoreGivesUpWhatItAddedAhead(bool isNewWorld)
    {
        Part large = new() { FramesAhead = 1000 };
        using RegionLoader loader = new(_parent, region => Folder + region + ".tscn", [large], TimeSpan.Zero);
        _regions.SetSource("camera", new(4, 0, 4));
        _regions.Update();
        loader.Begin(_world, _regions, []);
        RunUntil(() => large.Told.Contains("ahead west"), loader);

        _regions.RemoveSource("camera");
        if (isNewWorld)
        {
            loader.Begin(_world, _regions, []);
        }
        RunUntil(() => !loader.IsLoading, loader);

        Assert.AreEqual("detach west, discard", string.Join(", ", large.Told.SkipWhile(static told => told is "prepare west" or "ahead west")));
        Assert.AreEqual(0, _parent.GetChildCount());
        Assert.IsEmpty(loader.Attached);
    }

    [GodotTestMethod]
    public void ARegionThatIsGivenUpIsFreedOverSomeFrames()
    {
        Node3D scene = new() { Name = "Ground" };
        for (int stone = 0; stone < 20; stone++)
        {
            Node3D added = new();
            scene.AddChild(added);
            added.Owner = scene;
        }
        using (PackedScene packed = new())
        {
            packed.Pack(scene);
            ResourceSaver.Save(packed, Folder + "large.tscn");
        }
        scene.Free();
        Part large = new() { FramesAhead = 1000 };
        using RegionLoader loader = new(_parent, _ => Folder + "large.tscn", [large], TimeSpan.Zero);
        _regions.SetSource("camera", new(4, 0, 4));
        _regions.Update();
        loader.Begin(_world, _regions, []);
        RunUntil(() => large.Told.Contains("ahead west"), loader);
        double before = Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount);

        _regions.RemoveSource("camera");
        RunUntil(() => !loader.IsLoading, loader);

        Assert.IsGreaterThan(before - 5, Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount));
        loader.Dispose();
        Assert.AreEqual(before - 21, Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount));
    }

    [GodotTestMethod]
    public void APartThatFailsUndoesAlsoWhatOthersAddedAhead()
    {
        Part failing = new() { Fails = true }, large = new() { FramesAhead = 1 };
        using RegionLoader loader = new(_parent, region => Folder + region + ".tscn", [failing, large], TimeSpan.Zero);
        _regions.SetSource("camera", new(4, 0, 4));
        _regions.Update();
        loader.Begin(_world, _regions, []);

        RunUntil(() => loader.Failed.Contains("west"), loader);

        Assert.AreEqual("prepare west, ahead west, detach west, discard", string.Join(", ", large.Told));
        Assert.ContainsSingle(TestHost.Exceptions.TakeAll());
    }

    [GodotTestMethod]
    public void APartThatFailsOnTheSceneFreesItAndDiscardsWhatWasPrepared()
    {
        Part failing = new() { FailsOnScene = true };
        using RegionLoader loader = new(_parent, region => Folder + region + ".tscn", [_part, failing], TimeSpan.Zero);
        _regions.SetSource("camera", new(4, 0, 4));
        _regions.Update();
        loader.Begin(_world, _regions, []);

        RunUntil(() => loader.Failed.Contains("west"), loader);
        RunUntil(() => !GodotObject.IsInstanceValid(failing.Scene), loader);

        foreach (Part part in (Part[])[_part, failing])
        {
            Assert.AreEqual("prepare west, discard", string.Join(", ", part.Told));
            Assert.AreEqual(System.Environment.CurrentManagedThreadId, Assert.ContainsSingle(part.DiscardedOn));
        }
        Assert.IsFalse(_regions.IsLoaded("west"));
        Assert.ContainsSingle(TestHost.Exceptions.TakeAll());
    }

    [GodotTestMethod]
    public void AnUpdateThatBringsAndLetsGoOfNothingAllocatesNothing()
    {
        _regions.SetSource("camera", new(4, 0, 4));
        _regions.Update();
        _loader.Begin(_world, _regions, []);
        RunUntil(() => _loader.Attached.Contains("west"));
        _loader.Update();
        long before = GC.GetAllocatedBytesForCurrentThread();

        for (int round = 0; round < 100; round++)
        {
            _loader.Update();
        }

        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [GodotTestMethod]
    public void APartThatFailsUndoesThoseBeforeAndTheRegionDoesNotCountAsLoaded()
    {
        Part last = new() { Fails = true };
        using RegionLoader loader = new(_parent, region => Folder + region + ".tscn", [_part, last], TimeSpan.Zero);
        _regions.SetSource("camera", new(4, 0, 4));
        _regions.Update();

        Assert.ThrowsExactly<InvalidOperationException>(() => loader.Begin(_world, _regions, ["west"]));

        Assert.AreEqual("prepare west, attach west, detach west", string.Join(", ", _part.Told));
        Assert.AreEqual("prepare west, detach west, discard", string.Join(", ", last.Told));
        Assert.IsFalse(_regions.IsLoaded("west"));
        Assert.AreEqual(0, _parent.GetChildCount());
    }

    [GodotTestMethod]
    public void APartThatFailsUndoesTheOthersAlsoWhenSomeOfThemFailToLeave()
    {
        Part last = new();
        Part[] parts = [_part, new() { FailsToLeave = true }, new() { Fails = true, FailsToLeave = true }, last];
        using RegionLoader loader = new(_parent, region => Folder + region + ".tscn", parts, TimeSpan.Zero);

        InvalidOperationException thrown = Assert.ThrowsExactly<InvalidOperationException>(() => loader.Begin(_world, _regions, ["west"]));

        Assert.AreEqual("It does not fit.", thrown.Message);
        Assert.AreEqual("prepare west, attach west, detach west", string.Join(", ", _part.Told));
        Assert.AreEqual("prepare west, discard", string.Join(", ", last.Told));
        Assert.AreEqual(0, _parent.GetChildCount());
        Assert.HasCount(2, TestHost.Exceptions.TakeAll());
    }

    [GodotTestMethod]
    public void AWorldThatHasStoppedTakesNoRegionAndWhatWasPreparedIsDiscarded()
    {
        World stopped = new(_schema, ticksPerSecond: 10, seed: 1, physics: new(new BrokenGround()));
        stopped.Create(new NewEntity { Projectile = new(new(0, 1, 0), new(6, 0, 0), seconds: 5) });
        using WorldRegions regions = RegionsOf(stopped);
        Assert.Throws<NotSupportedException>(stopped.Step);

        Assert.Throws<InvalidOperationException>(() => _loader.Begin(stopped, regions, ["west"]));

        Assert.AreEqual("prepare west, discard", string.Join(", ", _part.Told));
        Assert.AreEqual(0, _parent.GetChildCount());
    }

    [GodotTestMethod]
    public void ARegionThatCannotBeLoadedIsTriedOnceAndKeepsNoOtherFromBeingLetGo()
    {
        bool isMissing = true;
        int asked = 0;
        using RegionLoader loader = new(_parent, region =>
        {
            asked += region == "west" ? 1 : 0;
            return Folder + (region == "west" && isMissing ? "missing" : region) + ".tscn";
        }, [_part], TimeSpan.Zero);
        _regions.SetSource("camera", new(90, 0, 4));
        _regions.Update();
        loader.Begin(_world, _regions, ["east"]);

        _regions.SetSource("camera", new(4, 0, 4));
        RunUntil(() => loader.Failed.Contains("west") && !loader.Attached.Contains("east"), loader);
        for (int round = 0; round < 20; round++)
        {
            loader.Update();
            Thread.Sleep(1);
        }
        Assert.AreEqual(1, asked);
        Assert.Contains("west", Assert.ContainsSingle(TestHost.Exceptions.TakeAll()));

        isMissing = false;
        loader.Retry("west");
        RunUntil(() => loader.Attached.Contains("west"), loader);
        Assert.IsEmpty(loader.Failed);
    }

    [GodotTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ALoadThatIsCancelledDiscardsWhatWasPreparedOnTheMainThreadAlsoWhenItFails(bool fails)
    {
        using ManualResetEventSlim isWaiting = new();
        Part last = new() { WaitsAfter = isWaiting, Fails = fails };
        using RegionLoader loader = new(_parent, region => Folder + region + ".tscn", [_part, last], TimeSpan.Zero);
        _regions.SetSource("camera", new(4, 0, 4));
        _regions.Update();
        loader.Begin(_world, _regions, []);
        loader.Update();
        RunUntil(() => isWaiting.IsSet, loader);

        _regions.RemoveSource("camera");
        RunUntil(() => _part.DiscardedOn.Count > 0 && !loader.IsLoading, loader);

        Assert.AreEqual(System.Environment.CurrentManagedThreadId, Assert.ContainsSingle(_part.DiscardedOn));
    }

    [GodotTestMethod]
    public void AnotherWorldIsTakenUpAlsoWhenAPartOfTheOldOneFailsToLeave()
    {
        Part failing = new() { FailsToLeave = true };
        using RegionLoader loader = new(_parent, region => Folder + region + ".tscn", [failing], TimeSpan.Zero);
        loader.Begin(_world, _regions, ["west", "east"]);

        loader.Begin(_world, _regions, ["west"]);

        Assert.HasCount(2, TestHost.Exceptions.TakeAll());
        Assert.AreEqual("west", Assert.ContainsSingle(loader.Attached));
        RunUntil(() => _parent.GetChildCount() == 1, loader);
    }

    [GodotTestMethod]
    public void AWorldThatHasStoppedLetsGoOfTheGroundThatTheNextOneShares()
    {
        World stopped = new(_schema, ticksPerSecond: 10, seed: 1, physics: new(new BrokenGround()));
        stopped.Create(new NewEntity { Projectile = new(new(0, 1, 0), new(6, 0, 0), seconds: 5) });
        using RegionLoader loader = new(_parent, region => Folder + region + ".tscn", [_part, new Part { FailsToLeave = true }], TimeSpan.Zero);
        using (WorldRegions regions = RegionsOf(stopped))
        {
            loader.Begin(stopped, regions, ["west"]);
            Assert.Throws<NotSupportedException>(stopped.Step);
        }
        Assert.IsTrue(stopped.HasFaulted);

        loader.Begin(_world, _regions, ["west"]);

        Assert.AreEqual("attach west, detach west, attach west", string.Join(", ", _part.Told.Where(static told => told != "prepare west")));
        Assert.AreEqual("west", Assert.ContainsSingle(loader.Attached));
        Assert.ContainsSingle(TestHost.Exceptions.TakeAll());
    }

    [GodotTestMethod]
    public void AWorldThatRefusesAChangeOfItsGroundStillLetsGoOfItsRegions()
    {
        World stepping = new(_schema, ticksPerSecond: 10, seed: 1, physics: new(new BrokenGround(() => _loader.Begin(_world, _regions, ["west"]))));
        stepping.Create(new NewEntity { Projectile = new(new(0, 1, 0), new(6, 0, 0), seconds: 5) });
        using WorldRegions regions = RegionsOf(stepping);
        _loader.Begin(stepping, regions, ["west"]);

        Assert.Throws<NotSupportedException>(stepping.Step);

        Assert.AreEqual("attach west, detach west, attach west", string.Join(", ", _part.Told.Where(static told => told != "prepare west")));
        Assert.ContainsSingle(TestHost.Exceptions.TakeAll());
    }

    [GodotTestMethod]
    [DataRow(0)]
    [DataRow(200)]
    public void ARegionJoinsAfterAFixedNumberOfUpdatesHoweverLongItsLoadTakes(int milliseconds)
    {
        Part slow = new() { MillisecondsToPrepare = milliseconds };
        using RegionLoader loader = new(_parent, region => Folder + region + ".tscn", [slow], TimeSpan.Zero) { JoinsAfterUpdates = 3 };
        _regions.SetSource("camera", new(4, 0, 4));
        _regions.Update();
        loader.Begin(_world, _regions, []);
        for (int updates = 0; updates < 3; updates++)
        {
            loader.Update();
            Thread.Sleep(20);
            Assert.IsEmpty(loader.Attached);
            Assert.IsTrue(loader.IsLoading);
        }
        loader.Update();
        Assert.AreEqual("west", Assert.ContainsSingle(loader.Attached));

        // One that is no longer wanted is cleared away at once.
        _regions.SetSource("camera", new(90, 0, 4));
        _regions.Update();
        loader.Update();
        Assert.IsTrue(loader.IsLoading);
        _regions.SetSource("camera", new(4, 0, 4));
        RunUntil(() => !_regions.WantedRegions.Contains("east"), loader);
        loader.Update();
        Assert.IsFalse(loader.IsLoading);
    }

    [GodotTestMethod]
    [DataRow("gradient", "join")]
    [DataRow("animation", "join")]
    [DataRow("gradient", "begin")]
    [DataRow("gradient", "dispose")]
    public void ASceneWhoseResourcesListenToEachOtherKeepsNobodyWaiting(string kind, string waits)
    {
        string path = SaveSceneThatListens(kind);
        using IDisposable limit = LimitTheWait();
        using RegionLoader loader = new(_parent, _ => path, [_part], TimeSpan.Zero) { JoinsAfterUpdates = waits == "join" ? 0 : null };
        _regions.SetSource("camera", new(4, 0, 4));
        _regions.Update();
        loader.Begin(_world, _regions, []);

        loader.Update();
        if (waits != "join")
        {
            // Long enough for the paths to be named, and then for the load to be done or to wait for the main thread.
            Thread.Sleep(100);
            loader.Update();
            Thread.Sleep(100);
            Assert.IsEmpty(loader.Attached);
        }
        if (waits == "begin")
        {
            loader.Begin(_world, _regions, ["west"]);
        }
        if (waits == "dispose")
        {
            loader.Dispose();
        }
        else
        {
            Assert.AreEqual("west", Assert.ContainsSingle(loader.Attached));
        }
        Assert.AreEqual(ResourceLoader.ThreadLoadStatus.InvalidResource, ResourceLoader.LoadThreadedGetStatus(path));
    }

    [GodotTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void APartFindsTheResourcesThatItNamedWhileTheMainThreadWaits(bool isOneMissing)
    {
        string[] needs = [.. Enumerable.Range(0, 5).Select(SaveTextureThatListens), .. isOneMissing ? [Folder + "missing.tres"] : Array.Empty<string>()];
        using IDisposable limit = LimitTheWait();
        Part views = new() { Needs = needs };
        using RegionLoader loader = new(_parent, region => Folder + region + ".tscn", [_part, views], TimeSpan.Zero) { JoinsAfterUpdates = 0 };
        _regions.SetSource("camera", new(4, 0, 4));
        _regions.Update();
        loader.Begin(_world, _regions, []);

        loader.Update();

        if (isOneMissing)
        {
            Assert.AreEqual("west", Assert.ContainsSingle(loader.Failed));
            IReadOnlyList<string> all = TestHost.Exceptions.TakeAll();
            string logged = Assert.ContainsSingle(all, string.Join('\n', all));
            Assert.Contains("'west'", logged);
            Assert.Contains("missing.tres", logged);
            Assert.IsEmpty(views.Told);
        }
        else
        {
            Assert.AreEqual("west", Assert.ContainsSingle(loader.Attached));
            Assert.AreEqual(5, views.FoundInCache);
            Assert.AreNotEqual(System.Environment.CurrentManagedThreadId, views.NamedOn);
        }
    }

    [GodotTestMethod]
    public void APartThatCannotNameItsResourcesFailsTheRegionWhenItWouldHaveJoined()
    {
        using RegionLoader loader = new(_parent, region => Folder + region + ".tscn", [_part, new Part { FailsToName = true }], TimeSpan.Zero) { JoinsAfterUpdates = 1 };
        _regions.SetSource("camera", new(4, 0, 4));
        _regions.Update();
        loader.Begin(_world, _regions, []);

        loader.Update();
        Thread.Sleep(50);
        Assert.IsEmpty(loader.Failed);
        loader.Update();

        Assert.AreEqual("west", Assert.ContainsSingle(loader.Failed));
        Assert.Contains("'west'", Assert.ContainsSingle(TestHost.Exceptions.TakeAll()));
        Assert.IsEmpty(_part.Told);
    }

    [GodotTestMethod]
    public void ARegionThatIsNotWantedAnyMoreWhileItsResourcesAreNamedLoadsNothing()
    {
        string needed = SaveTextureThatListens(40);
        using ManualResetEventSlim goesOn = new();
        Part slow = new() { Needs = [needed], NamesAfter = goesOn };
        using RegionLoader loader = new(_parent, region => Folder + region + ".tscn", [slow], TimeSpan.Zero);
        _regions.SetSource("camera", new(4, 0, 4));
        _regions.Update();
        loader.Begin(_world, _regions, []);
        RunUntil(() => slow.NamedOn != 0, loader);

        _regions.RemoveSource("camera");
        RunUntil(() => !_regions.WantedRegions.Contains("west"), loader);
        loader.Update();
        goesOn.Set();
        RunUntil(() => !loader.IsLoading, loader);

        Assert.AreEqual(ResourceLoader.ThreadLoadStatus.InvalidResource, ResourceLoader.LoadThreadedGetStatus(needed));
        Assert.IsFalse(ResourceLoader.HasCached(needed));
        Assert.IsEmpty(slow.Told);
    }

    [GodotTestMethod]
    public async Task ResourcesWhoseWrappersWereJustCollectedAreLoadedAgainWithoutAnError()
    {
        string[] paths = [.. Enumerable.Range(20, 2).Select(SaveTextureThatListens)];
        using ManualResetEventSlim isBlocked = new(), goOn = new();
        BlockFinalizers(isBlocked, goOn);
        GC.Collect();
        Assert.IsTrue(isBlocked.Wait(5000));
        Fetch(paths);
        // Godot lets go of a load after some frames, and then only the wrappers hold the textures.
        for (int frame = 0; frame < 3; frame++)
        {
            await _tree.ToSignal(_tree, SceneTree.SignalName.ProcessFrame);
        }
        GC.Collect();
        Assert.IsTrue(ResourceLoader.HasCached(paths[1]));

        using System.Threading.Timer timer = new(_ => goOn.Set(), null, 100, Timeout.Infinite);
        Fetch(paths, afterFirst: () =>
        {
            goOn.Wait();
            GC.WaitForPendingFinalizers();
        });

        IReadOnlyList<string> logged = TestHost.Exceptions.TakeAll();
        Assert.IsEmpty(logged, string.Join('\n', logged));
    }

    private static ResourceOrder Order(params string[] paths)
    {
        ResourceOrder order = new("west", paths[0]);
        order.Name(paths);
        return order;
    }

    // Not inlined, so that the test holds nothing of what they make.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Fetch(string[] paths, Action? afterFirst = null)
    {
        ResourceOrder? done = null;
        ResourceFetching fetching = new(order => done = order);
        fetching.Ask(Order(paths));
        fetching.Step(TimeSpan.Zero);
        afterFirst?.Invoke();
        while (done is null)
        {
            fetching.Step(TimeSpan.MaxValue);
        }
        foreach (Resource? found in done.Found)
        {
            Assert.IsNotNull(((GradientTexture2D)found!).Gradient);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void BlockFinalizers(ManualResetEventSlim isBlocked, ManualResetEventSlim goOn) => _ = new Blocker(isBlocked, goOn);

    private sealed class Blocker(ManualResetEventSlim isBlocked, ManualResetEventSlim goOn)
    {
        ~Blocker()
        {
            isBlocked.Set();
            goOn.Wait(10_000);
        }
    }

    [GodotTestMethod]
    public void ASceneAskedForAgainWhileTheDroppedLoadIsUnderWayIsFetchedOnce()
    {
        string path = Folder + "west.tscn";
        List<ResourceOrder> fetched = [];
        ResourceFetching fetching = new(fetched.Add);
        fetching.Ask(Order(path));
        fetching.Step(TimeSpan.Zero);
        bool wasUnderWay = fetching.IsPending;

        fetching.Drop(static _ => true);
        Assert.IsFalse(fetching.IsOnItsWay("west"));
        fetching.Ask(Order(path));
        for (int round = 0; round < 1000 && fetching.IsPending; round++)
        {
            fetching.Step(TimeSpan.Zero);
            Thread.Sleep(1);
        }

        Assert.HasCount(wasUnderWay ? 1 : 2, fetched);
        using PackedScene scene = (PackedScene)fetched[^1].Found[0]!;
        Assert.IsTrue(GodotObject.IsInstanceValid(scene));
        Assert.AreEqual(ResourceLoader.ThreadLoadStatus.InvalidResource, ResourceLoader.LoadThreadedGetStatus(path));
    }

    [GodotTestMethod]
    [DataRow(null)]
    [DataRow(0)]
    public void ALoadThatTakesTooLongIsNamedInTheLog(int? joinsAfterUpdates)
    {
        Errors errors = new();
        Part slow = new() { MillisecondsToPrepare = 300 };
        using RegionLoader loader = new(_parent, region => Folder + region + ".tscn", [slow], TimeSpan.Zero)
        {
            JoinsAfterUpdates = joinsAfterUpdates,
            ReportsWaitAfter = TimeSpan.FromMilliseconds(100),
        };
        _regions.SetSource("camera", new(4, 0, 4));
        _regions.Update();
        loader.Begin(_world, _regions, []);
        OS.AddLogger(errors);
        try
        {
            RunUntil(() => loader.Attached.Contains("west"), loader);
        }
        finally
        {
            OS.RemoveLogger(errors);
        }

        Assert.IsNotEmpty(errors.Found);
        foreach (string found in errors.Found)
        {
            Assert.Contains("'west'", found);
            Assert.Contains("'Part'", found);
        }
    }

    [GodotTestMethod]
    public void ASceneThatTheGameHoldsIsStillThereAfterItsRegionWasLoaded()
    {
        using PackedScene held = ResourceLoader.Load<PackedScene>(Folder + "west.tscn");
        _regions.SetSource("camera", new(4, 0, 4));
        _regions.Update();
        _loader.Begin(_world, _regions, []);

        RunUntil(() => _loader.Attached.Contains("west"));

        Assert.IsTrue(GodotObject.IsInstanceValid(held));
    }

    private static string SaveSceneThatListens(string kind)
    {
        Node3D scene = new() { Name = "Ground" };
        Node listening;
        if (kind == "gradient")
        {
            listening = new Sprite3D { Texture = new GradientTexture2D { Gradient = new Gradient() } };
        }
        else
        {
            AnimationLibrary library = new();
            library.AddAnimation("idle", new Animation());
            AnimationPlayer player = new();
            player.AddAnimationLibrary("own", library);
            listening = player;
        }
        scene.AddChild(listening);
        listening.Owner = scene;
        PackedScene packed = new();
        packed.Pack(scene);
        string path = $"{Folder}{kind}.tscn";
        ResourceSaver.Save(packed, path);
        scene.Free();
        return path;
    }

    private static string SaveTextureThatListens(int number)
    {
        string path = $"{Folder}{number}.tres";
        using GradientTexture2D texture = new() { Gradient = new Gradient() };
        ResourceSaver.Save(texture, path);
        return path;
    }

    // A main thread that waits for good cannot fail its own test.
    private static System.Threading.Timer LimitTheWait() =>
        new(static _ => System.Environment.FailFast("A test waits for the worker of regions for good."), null, 20_000, Timeout.Infinite);

    private WorldRegions RegionsOf(World world)
    {
        InterestSettings reach = new(ReachShape.Round(10), ReachShape.Round(20), KeptSeconds: 1, RecheckDistance: 0.5f);
        return new WorldRegions(world, _map, _levels, new RegionOptions { Awake = reach.Loaded, Regions = reach });
    }

    private void RunUntil(Func<bool> isDone, RegionLoader? loader = null)
    {
        for (int frame = 0; frame < 1000 && !isDone(); frame++)
        {
            _world.Step();
            _world.Events.Deliver();
            _regions.Update();
            (loader ?? _loader).Update();
            Thread.Sleep(1);
        }
        Assert.IsTrue(isDone());
    }

    private sealed partial class Errors : Logger
    {
        public ConcurrentQueue<string> Found { get; } = new();

        // Godot calls it from any thread.
        public override void _LogError(
            string function, string file, int line, string code, string rationale, bool editorNotify, int errorType,
            global::Godot.Collections.Array<ScriptBacktrace> scriptBacktraces) => Found.Enqueue(code + " " + rationale);
    }

    private sealed class BrokenGround(Action? beforeItBreaks = null) : ISolidGround
    {
        public bool TryFindGround(System.Numerics.Vector3 point, float reach, out GroundHit ground) => throw new NotSupportedException();

        public bool IsClear(System.Numerics.Vector3 start, System.Numerics.Vector3 target) => throw new NotSupportedException();

        public bool SweepSphere(System.Numerics.Vector3 start, System.Numerics.Vector3 displacement, float radius, out SolidHit hit)
        {
            beforeItBreaks?.Invoke();
            throw new NotSupportedException();
        }
    }

    private sealed class Part : IRegionPart
    {
        public List<string> Told { get; } = [];

        public List<int> DiscardedOn { get; } = [];

        public bool Fails { get; init; }

        public bool FailsToLeave { get; init; }

        public int FramesAhead { get; init; }

        public int MillisecondsToPrepare { get; init; }

        public IReadOnlyList<string> Needs { get; init; } = [];

        public int FoundInCache { get; private set; }

        public bool FailsToName { get; init; }

        public ManualResetEventSlim? NamesAfter { get; init; }

        public int NamedOn { get; private set; }

        // It runs only as the result is gone through.
        public IEnumerable<string> FindResources(string region)
        {
            NamedOn = System.Environment.CurrentManagedThreadId;
            Thread.Sleep(MillisecondsToPrepare);
            NamesAfter?.Wait();
            if (FailsToName)
            {
                throw new InvalidOperationException("Expected in this test.");
            }
            foreach (string path in Needs)
            {
                yield return path;
            }
        }

        public ManualResetEventSlim? WaitsAfter { get; init; }

        public bool FailsOnScene { get; init; }

        public object? Made { get; private set; }

        public Node? Scene { get; private set; }

        public object? SceneWith { get; private set; }

        public int SceneOn { get; private set; }

        public object? Prepare(string region, PackedScene scene, CancellationToken cancellationToken)
        {
            lock (Told)
            {
                Told.Add($"prepare {region}");
            }
            Thread.Sleep(MillisecondsToPrepare);
            foreach (string path in Needs)
            {
                FoundInCache += ResourceLoader.HasCached(path) && ResourceLoader.Load(path) is GradientTexture2D ? 1 : 0;
            }
            if (WaitsAfter is not null)
            {
                WaitsAfter.Set();
                cancellationToken.WaitHandle.WaitOne();
                ThrowIfItFails();
                cancellationToken.ThrowIfCancellationRequested();
            }
            // A string of its own, so that a test can tell it from that of another part.
            return Made = new string(region.AsSpan());
        }

        public void PrepareScene(string region, Node scene, object? prepared, CancellationToken cancellationToken)
        {
            (Scene, SceneWith, SceneOn) = (scene, prepared, System.Environment.CurrentManagedThreadId);
            Thread.Sleep(MillisecondsToPrepare);
            if (FailsOnScene)
            {
                throw new InvalidOperationException("Expected in this test.");
            }
        }

        public bool AttachAhead(World world, string region, object? prepared)
        {
            if (Told.Count(told => told == $"ahead {region}") == FramesAhead)
            {
                return true;
            }
            Told.Add($"ahead {region}");
            return false;
        }

        public void Attach(World world, string region, object? prepared)
        {
            ThrowIfItFails();
            Told.Add($"attach {prepared}");
        }

        private void ThrowIfItFails()
        {
            if (Fails)
            {
                throw new InvalidOperationException("It does not fit.");
            }
        }

        public void Detach(World world, string region)
        {
            Told.Add($"detach {region}");
            if (FailsToLeave)
            {
                throw new InvalidOperationException("Expected in this test.");
            }
        }

        public void Discard(object? prepared)
        {
            Told.Add("discard");
            DiscardedOn.Add(System.Environment.CurrentManagedThreadId);
        }
    }
}

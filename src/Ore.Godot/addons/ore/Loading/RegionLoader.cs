// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Godot;
using Ore.Presentation.Loading;
using Ore.Simulation;
using Ore.Simulation.Regions;

namespace Ore.Godot;

/// <summary>
/// Brings and frees the regions of a world as <see cref="WorldRegions"/> wants and lets go. Godot loads the scene of a region and
/// a worker prepares its parts, and lets them work on the scene, while play goes on. At most one region a frame joins the tree, its parts all or none, and only then does the
/// world count it as loaded. A part that is too much for one frame adds most of itself over some frames before, see <see cref="IRegionPart.AttachAhead"/>. At most one region an update is let go. It gives up its parts at once and its scene over some frames,
/// see <see cref="SubtreeFreeing.Add"/>.
/// </summary>
/// <remarks>Call <see cref="Update"/> between steps, after <see cref="WorldRegions.Update"/> and before <see cref="Journeys.Update"/>,
/// such as from <see cref="WorldHost.Stepped"/>. The scene of a region is named after the region.</remarks>
public sealed class RegionLoader : IDisposable
{
    private readonly Node _parent;
    private readonly Func<string, string> _findScene;
    private readonly IRegionPart[] _parts;
    private readonly ResourceFetching _fetching;
    private readonly LoadWorker<Work, ResourceOrder, Loaded> _worker;
    private readonly SubtreeFreeing _freeing;
    private readonly Dictionary<string, Node> _attached = new(StringComparer.Ordinal);
    private readonly HashSet<string> _wanted = new(StringComparer.Ordinal);
    private readonly HashSet<string> _failed = new(StringComparer.Ordinal);

    // What frees the parts and the scene of a load that ended halfway, which the worker hands to the main thread.
    private readonly ConcurrentQueue<Action> _undone = new();

    // Scenes that only this loader holds. One that the worker may still use is disposed later.
    private readonly List<PackedScene> _ownScenes = [];
    private readonly TimeSpan _stopWithin = TimeSpan.FromSeconds(5);
    private readonly TimeSpan _budget;
    private readonly Predicate<Work> _isWanted;
    private readonly Predicate<string> _isUnwanted;
    private readonly Predicate<Work> _isWaitedFor;
    private Arriving? _arriving;
    private World? _world;
    private WorldRegions? _regions;
    private Predicate<string> _isNeeded = static _ => false;
    private long _freed;

    // What the worker is at, for the report of a long wait, and the last report.
    private volatile Making? _making;
    private long _reportedBegan;
    private TimeSpan _reportAt;

    // Counted for JoinsAfterUpdates.
    private readonly Dictionary<string, long> _askedAt = new(StringComparer.Ordinal);
    private long _updates;

    /// <param name="parent">Where the scenes of regions join the tree.</param>
    /// <param name="findScene">The path of the scene of a region.</param>
    /// <param name="parts">What comes with each region, attached in this order and detached in the other.</param>
    /// <param name="freeingBudget">The time in each frame to disable and free the scenes of regions that were let go, and as much again to fetch what was loaded.</param>
    public RegionLoader(Node parent, Func<string, string> findScene, IReadOnlyList<IRegionPart> parts, TimeSpan freeingBudget)
    {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(findScene);
        ArgumentNullException.ThrowIfNull(parts);
        (_parent, _findScene, _parts) = (parent, findScene, [.. parts]);
        _freeing = new SubtreeFreeing(freeingBudget);
        _budget = freeingBudget;
        _fetching = new(Prepare);
        _worker = new(DoWork, Discard, _stopWithin, "Regions", WhileWaiting);
        _isWanted = work => _wanted.Contains(work.Region);
        _isUnwanted = region => !_wanted.Contains(region);
        _isWaitedFor = work => !work.IsNaming && _wanted.Contains(work.Region) && !_attached.ContainsKey(work.Region);
    }

    /// <summary>For a check that plays by itself: how many calls of <see cref="Update"/> after it was asked for a region joins, or is ready for
    /// <see cref="IRegionPart.AttachAhead"/>. The call waits for the worker if it has to, so the step in which a region joins does not depend on the speed of the machine. Without it, a
    /// region joins as soon as it is ready.</summary>
    public int? JoinsAfterUpdates
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value ?? 0, 0, nameof(value));
            field = value;
        }
    }

    /// <summary>After how long without progress an error in the log names the region that is being loaded, and what of it. It is repeated after twice the time, and so on.</summary>
    public TimeSpan ReportsWaitAfter
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
            field = value;
        }
    } = TimeSpan.FromSeconds(5);

    /// <summary>The regions whose scenes and parts are there.</summary>
    public IReadOnlyCollection<string> Attached => _attached.Keys;

    /// <summary>The wanted regions that could not be loaded or attached, each of which one error in the log names. <see cref="Update"/> leaves such a
    /// region out until it has been unwanted in between, or until <see cref="Retry"/>.</summary>
    public IReadOnlyCollection<string> Failed => _failed;

    /// <summary>Lets the next <see cref="Update"/> try a region of <see cref="Failed"/> again.</summary>
    public void Retry(string region) => _failed.Remove(region);

    /// <summary>Whether a region is on its way or waits to join.</summary>
    public bool IsLoading => _fetching.IsPending || _worker.Pending > 0 || _arriving is not null;

    /// <summary>
    /// Takes up another world, such as a new one or one loaded from a save: lets go of every region of the world before, whose scenes leave the tree at once, and makes the
    /// regions in <paramref name="now"/> and <see cref="WorldRegions.RegionsToBring"/> at once, so that their ground is there before the world steps.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <param name="regions">Its regions.</param>
    /// <param name="now">The regions to make at once, such as those that <see cref="WorldRegions.WantedRegions"/> names after a load.</param>
    /// <param name="isNeeded">Whether something still needs a region that the world would let go, such as a scene that plays there.</param>
    /// <exception cref="Exception">Whatever kept one of the regions from being made.</exception>
    public void Begin(World world, WorldRegions regions, IEnumerable<string> now, Predicate<string>? isNeeded = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(now);
        _worker.CancelUnwanted(static _ => false);
        _fetching.Drop(static _ => true);
        FetchAll();
        GiveUp();
        foreach (string region in _attached.Keys.ToList())
        {
            LetGo(region);
        }
        _freeing.RemoveAll();
        _failed.Clear();
        (_world, _regions, _isNeeded) = (world, regions, isNeeded ?? (static _ => false));
        foreach (string region in now.Concat(regions.RegionsToBring).Distinct(StringComparer.Ordinal).ToList())
        {
            if (!_attached.ContainsKey(region))
            {
                _worker.Supersede(new(region, IsNaming: true));
                _worker.Supersede(new(region, IsNaming: false));
                Attach(region, MakeNow(region, _findScene(region)));
            }
        }
    }

    /// <summary>Asks for the regions that are wanted, lets one that arrived join, lets go of the one that has waited longest of those that the world lets go, and frees a
    /// little of the scenes of those before. A region that fails is logged and goes to <see cref="Failed"/>, and the others go on.</summary>
    public void Update()
    {
        DiscardUndone();
        _freeing.Step();
        if (_regions is null)
        {
            return;
        }
        _updates++;
        _regions.FillWantedRegions(_wanted);
        _failed.RemoveWhere(_isUnwanted);
        _worker.CancelUnwanted(_isWanted);
        _fetching.Drop(_isUnwanted);
        foreach (string region in _wanted)
        {
            if (!_attached.ContainsKey(region) && !_failed.Contains(region) && !IsOnItsWay(region) && _arriving?.Region != region)
            {
                Load(region);
            }
        }
        if (_arriving is { } begun && !_wanted.Contains(begun.Region))
        {
            GiveUp();
        }
        _fetching.Step(_budget);
        bool mayTake = _arriving is null && MayTake();
        bool waits = JoinsAfterUpdates is not null;
        if (mayTake && waits)
        {
            FetchAll();
        }
        if (mayTake && _worker.TryTake(_isWaitedFor, out Work done, out Loaded loaded, waits))
        {
            if (loaded.Arrival is { } arrival)
            {
                _arriving = new Arriving(done.Region, arrival, new bool[_parts.Length]);
            }
            else
            {
                Fail(done.Region, loaded.Error!);
            }
        }
        if (_arriving is not null)
        {
            Advance(_arriving);
        }
        if (_regions.TryLetGo(_isNeeded, out string gone))
        {
            LetGo(gone);
        }
        DisposeOwnScenes();
        ReportLongWait(false);
    }

    /// <summary>Stops the worker and frees the scenes of regions that were let go. Those that are attached stay in the tree and go with their parent.
    /// </summary>
    public void Dispose()
    {
        _fetching.Drop(static _ => true);
        FetchAll(_stopWithin);
        try
        {
            _worker.Dispose();
        }
        finally
        {
            DisposeOwnScenes();
            GiveUp();
            DiscardUndone();
            while (_freeing.IsPending)
            {
                _freeing.Step();
            }
        }
    }

    // The worker makes them in the order in which they were asked for, so the first is due first. If none is wanted, those that were cancelled are cleared away.
    private bool MayTake()
    {
        if (JoinsAfterUpdates is not { } updates)
        {
            return true;
        }
        bool isAnyOnItsWay = false;
        foreach (string region in _wanted)
        {
            if (IsOnItsWay(region))
            {
                if (_updates - _askedAt[region] >= updates)
                {
                    return true;
                }
                isAnyOnItsWay = true;
            }
        }
        return !isAnyOnItsWay;
    }

    private bool IsOnItsWay(string region) => _fetching.IsOnItsWay(region) || _worker.IsOnItsWay(new(region, IsNaming: false));

    private void FetchAll(TimeSpan? limit = null)
    {
        long start = Stopwatch.GetTimestamp();
        while (_fetching.IsPending && !(Stopwatch.GetElapsedTime(start) >= limit))
        {
            if (!_fetching.Step(TimeSpan.MaxValue))
            {
                WhileWaiting();
                Thread.Sleep(1);
            }
        }
    }

    private void Prepare(ResourceOrder order)
    {
        if (order.Error is null)
        {
            KeepScene(order.Found[0], order.IsSceneHeldElsewhere);
        }
        _worker.Load(new(order.Region, IsNaming: false), order);
    }

    // Godot has one wrapper for a resource, so that to dispose of one that somebody else holds would take it from them.
    private void KeepScene(Resource? found, bool isHeldElsewhere)
    {
        if (!isHeldElsewhere && found is PackedScene scene)
        {
            _ownScenes.Add(scene);
        }
    }

    // A wrapper left to the finalizer can race with the engine taking the scene from its cache again when the region returns.
    private void DisposeOwnScenes()
    {
        if (_ownScenes.Count == 0 || _worker.Pending > 0 || _fetching.IsPending)
        {
            return;
        }
        foreach (PackedScene scene in _ownScenes)
        {
            scene.Dispose();
        }
        _ownScenes.Clear();
    }

    // What the worker asks of the rendering server is done by the main thread.
    private void WhileWaiting()
    {
        RenderingServer.ForceSync();
        ReportLongWait(true);
    }

    private void ReportLongWait(bool isMainWaiting)
    {
        Making? making = _fetching.Current is { Asked: > 0 } order && order.Fetched < order.Asked
            ? new(order.Region, order.Paths[order.Fetched], order.Began)
            : _making;
        if (making is not { } current)
        {
            return;
        }
        if (current.Began != _reportedBegan)
        {
            (_reportedBegan, _reportAt) = (current.Began, ReportsWaitAfter);
        }
        TimeSpan taken = Stopwatch.GetElapsedTime(current.Began);
        if (taken < _reportAt)
        {
            return;
        }
        _reportAt = taken * 2;
        GD.PushError($"The region '{current.Region}' has been held up for {taken.TotalSeconds:F1} s by '{current.What}', and no other region comes before it is done."
            + (isMainWaiting ? " The game stands still meanwhile." : ""));
    }

    private void Load(string region)
    {
        try
        {
            ResourceOrder order = new(region, _findScene(region));
            _worker.Load(new(region, IsNaming: true), order);
            _fetching.Ask(order);
            _askedAt[region] = _updates;
        }
        catch (Exception error)
        {
            Fail(region, error);
        }
    }

    private void Advance(Arriving arriving)
    {
        (string region, Arrival arrival, bool[] isDone) = arriving;
        World world = _world!;
        try
        {
            world.ChangeGround(() =>
            {
                for (int part = 0; part < _parts.Length; part++)
                {
                    isDone[part] = isDone[part] || _parts[part].AttachAhead(world, region, arrival.Prepared[part]);
                }
            });
        }
        catch (Exception error)
        {
            GiveUp();
            Fail(region, error);
            return;
        }
        if (Array.IndexOf(isDone, false) >= 0)
        {
            return;
        }
        _arriving = null;
        try
        {
            Attach(region, arrival, wasBegun: true);
        }
        catch (Exception error)
        {
            Fail(region, error);
        }
    }

    private void GiveUp()
    {
        if (_arriving is not { } arriving)
        {
            return;
        }
        _arriving = null;
        Detach(arriving.Region, "was given up", _parts.Length - 1);
        Discard(new Loaded(arriving.Arrival, null));
    }

    // From a part back to the first.
    private void Detach(string region, string what, int last)
    {
        World world = _world!;
        bool wereAsked = false;
        // A world that has stopped refuses a change of its ground, which the next world may share.
        if (!world.HasFaulted)
        {
            try
            {
                world.ChangeGround(DetachParts);
            }
            catch (Exception error)
            {
                GD.PushError($"The region '{region}' {what}, but its world could not take in the change of its ground: {error}");
            }
        }
        if (!wereAsked)
        {
            DetachParts();
        }

        void DetachParts()
        {
            wereAsked = true;
            for (int part = last; part >= 0; part--)
            {
                try
                {
                    _parts[part].Detach(world, region);
                }
                catch (Exception error)
                {
                    // It must keep neither the other parts nor the next world.
                    GD.PushError($"The region '{region}' {what}, but not its part {_parts[part].GetType().Name}: {error}");
                }
            }
        }
    }

    private void Fail(string region, Exception error)
    {
        _failed.Add(region);
        GD.PushError($"The region '{region}' could not be loaded and is not tried again while it stays wanted: {error}");
    }

    // On the worker, first to name what an order needs, and again once that is fetched. The first leaves its result in the order, so nobody waits for it here.
    private Loaded DoWork(ResourceOrder order, CancellationToken cancellationToken)
    {
        try
        {
            if (!order.IsNamed)
            {
                TryName(order, cancellationToken);
                return default;
            }
            return TryMake(order, cancellationToken);
        }
        finally
        {
            _making = null;
        }
    }

    // An error goes the same way as one of Prepare, so that it does not depend on the speed of the machine in which update the region fails.
    private void TryName(ResourceOrder order, CancellationToken cancellationToken)
    {
        try
        {
            List<string> paths = [order.Scene];
            foreach (IRegionPart part in _parts)
            {
                cancellationToken.ThrowIfCancellationRequested();
                _making = new(order.Region, part.GetType().Name, Stopwatch.GetTimestamp());
                paths.AddRange(part.FindResources(order.Region));
            }
            order.Name([.. paths.Distinct(StringComparer.Ordinal)]);
        }
        catch (Exception error) when (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            order.Fail(error);
        }
    }

    private Loaded TryMake(ResourceOrder order, CancellationToken cancellationToken)
    {
        if (order.Error is { } unnamed)
        {
            return new Loaded(null, unnamed);
        }
        try
        {
            int missing = Array.IndexOf(order.Found, null, 1);
            if (missing > 0)
            {
                throw new InvalidOperationException($"'{order.Paths[missing]}', which a part of the region '{order.Region}' needs, cannot be loaded.");
            }
            Arrival arrival = Make(order.Region, order.Paths[0], order.Found[0] as PackedScene, isOnWorker: true, cancellationToken);
            return new Loaded(arrival with { Held = order.Found }, null);
        }
        catch (Exception error) when (error is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new Loaded(null, error);
        }
    }

    private Arrival MakeNow(string region, string path)
    {
        bool isHeldElsewhere = ResourceLoader.HasCached(path);
        PackedScene? scene = ResourceLoader.Load<PackedScene>(path);
        KeepScene(scene, isHeldElsewhere);
        return Make(region, path, scene, isOnWorker: false, CancellationToken.None);
    }

    private Arrival Make(string region, string path, PackedScene? scene, bool isOnWorker, CancellationToken cancellationToken)
    {
        if (scene is null)
        {
            throw new InvalidOperationException($"The scene '{path}' of the region '{region}' cannot be loaded.");
        }
        List<object?> prepared = [];
        Node? instance = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (IRegionPart part in _parts)
            {
                NowAt(part.GetType().Name);
                prepared.Add(part.Prepare(region, scene, cancellationToken));
            }
            NowAt(path);
            instance = scene.Instantiate();
            for (int part = 0; part < _parts.Length; part++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                NowAt(_parts[part].GetType().Name);
                _parts[part].PrepareScene(region, instance, prepared[part], cancellationToken);
            }
            return new Arrival(instance, [.. prepared]);
        }
        catch
        {
            for (int index = prepared.Count - 1; index >= 0; index--)
            {
                (IRegionPart part, object? made) = (_parts[index], prepared[index]);
                _undone.Enqueue(() => part.Discard(made));
            }
            // Last, since what was prepared may hold nodes of it.
            if (instance is not null)
            {
                _undone.Enqueue(() => _freeing.Add(instance));
            }
            throw;
        }

        void NowAt(string what)
        {
            if (isOnWorker)
            {
                _making = new(region, what, Stopwatch.GetTimestamp());
            }
        }
    }

    private void DiscardUndone()
    {
        while (_undone.TryDequeue(out Action? free))
        {
            free();
        }
    }

    private void Discard(Loaded loaded)
    {
        if (loaded.Arrival is { } arrival)
        {
            Discard(arrival.Prepared, 0);
            _freeing.Add(arrival.Scene);
        }
    }

    private void Discard(object?[] prepared, int first)
    {
        for (int part = prepared.Length - 1; part >= first; part--)
        {
            try
            {
                _parts[part].Discard(prepared[part]);
            }
            catch (Exception error)
            {
                GD.PushError($"The part {_parts[part].GetType().Name} could not free what it had prepared for a region: {error}");
            }
        }
    }

    // Waking the world's part of the region cannot be undone, so it comes last.
    private void Attach(string region, Arrival arrival, bool wasBegun = false)
    {
        World world = _world!;
        arrival.Scene.Name = region;
        _parent.AddChild(arrival.Scene);
        int attached = 0;
        // Those after it may have added something ahead.
        int last = wasBegun ? _parts.Length - 1 : -1;
        try
        {
            world.ChangeGround(() =>
            {
                for (; attached < _parts.Length; attached++)
                {
                    last = Math.Max(last, attached);
                    _parts[attached].Attach(world, region, arrival.Prepared[attached]);
                }
            });
        }
        catch
        {
            // With the one that threw, which may have added some of what was prepared.
            Detach(region, "was taken back", last);
            Discard(arrival.Prepared, attached);
            _parent.RemoveChild(arrival.Scene);
            arrival.Scene.Free();
            throw;
        }
        _attached.Add(region, arrival.Scene);
        _regions!.MarkLoaded(region);
    }

    private void LetGo(string region)
    {
        if (!_attached.Remove(region, out Node? scene))
        {
            return;
        }
        Detach(region, "was let go", _parts.Length - 1);
        // It keeps its name until it is freed, and the region may come back before that.
        scene.Name = $"{region} {++_freed}";
        _freeing.Add(scene);
    }

    private readonly record struct Work(string Region, bool IsNaming);

    private sealed record Making(string Region, string What, long Began);

    private sealed record Arrival(Node Scene, object?[] Prepared)
    {
        // Until the region has joined.
        public IReadOnlyList<Resource?> Held { get; init; } = [];
    }

    // One whose parts add themselves ahead, with which of them are done.
    private sealed record Arriving(string Region, Arrival Arrival, bool[] IsDone);

    // One of the two, or none after the resources were named.
    private readonly record struct Loaded(Arrival? Arrival, Exception? Error);
}

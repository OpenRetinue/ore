// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;

namespace Ore.Godot;

/// <summary>What a region needs from files. The worker names it, and nothing else of the order is read before <see cref="IsNamed"/> says that it has.</summary>
internal sealed class ResourceOrder(string region, string scene)
{
    private volatile bool _isNamed;

    public string Region => region;

    public string Scene => scene;

    public bool IsNamed => _isNamed;

    /// <summary>What kept the paths from being named. There are none then.</summary>
    public Exception? Error { get; private set; }

    /// <summary>The path of the scene, and then those that the parts have named.</summary>
    public string[] Paths { get; private set; } = [];

    /// <summary>What was found at each path, or null where nothing could be loaded.</summary>
    public Resource?[] Found { get; private set; } = [];

    /// <summary>What an earlier load of each path gave, if it is still there, so that the collector does not take it before it is fetched.</summary>
    public Resource?[] Held { get; private set; } = [];

    /// <summary>Whether somebody else held the scene before it was asked for.</summary>
    public bool IsSceneHeldElsewhere { get; set; }

    public bool IsDropped { get; set; }

    public int Asked { get; set; }

    public int Fetched { get; set; }

    /// <summary>When the load that is fetched next was asked for or became the next.</summary>
    public long Began { get; set; }

    public void Name(string[] paths)
    {
        (Paths, Found, Held) = (paths, new Resource?[paths.Length], new Resource?[paths.Length]);
        _isNamed = true;
    }

    public void Fail(Exception error)
    {
        Error = error;
        _isNamed = true;
    }
}

/// <summary>
/// Loads what regions need with the threaded loads of Godot, one region after the other, and fetches it on the main thread.
/// </summary>
/// <remarks>A load on another thread that is fetched there waits until the main thread has emptied its message queue, if one resource listens
/// for changes of another (godotengine/godot pull request 120336, open as of Godot 4.8), so it never ends while the main thread waits for that thread.</remarks>
internal sealed class ResourceFetching(Action<ResourceOrder> fetched)
{
    // Godot 4.8 can freeze if loads that wait for shaders fill its pool, which has a thread for each processor (godotengine/godot issue 126500), so half of it stays free.
    private static readonly int MostAtOnce = Math.Max(1, OS.GetProcessorCount() / 2);

    // What was fetched last from each path, for all loaders, since Godot has one cache.
    private static readonly Dictionary<string, WeakReference<Resource>> Known = new(StringComparer.Ordinal);

    private readonly List<ResourceOrder> _orders = [];

    public bool IsPending => _orders.Count > 0;

    /// <summary>The order under way, or null.</summary>
    public ResourceOrder? Current => _orders.Count > 0 ? _orders[0] : null;

    public void Ask(ResourceOrder order) => _orders.Add(order);

    public bool IsOnItsWay(string region)
    {
        foreach (ResourceOrder order in _orders)
        {
            if (!order.IsDropped && order.Region == region)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Drops orders. Godot keeps what was asked for until it is fetched, so <see cref="Step"/> still fetches that.</summary>
    public void Drop(Predicate<string> isUnwanted)
    {
        for (int index = _orders.Count - 1; index >= 0; index--)
        {
            ResourceOrder order = _orders[index];
            if (!isUnwanted(order.Region))
            {
                continue;
            }
            order.IsDropped = true;
            if (order.Asked == 0)
            {
                _orders.RemoveAt(index);
            }
        }
    }

    /// <summary>Asks for the next loads and fetches those that are done, at least one of them, until the budget is spent.</summary>
    /// <returns>Whether anything was fetched.</returns>
    public bool Step(TimeSpan budget)
    {
        bool any = false;
        long start = _orders.Count > 0 ? Stopwatch.GetTimestamp() : 0;
        while (_orders.Count > 0)
        {
            ResourceOrder order = _orders[0];
            if (!order.IsNamed)
            {
                break;
            }
            while (!order.IsDropped && order.Asked < order.Paths.Length && order.Asked - order.Fetched < MostAtOnce)
            {
                AskForNext(order);
            }
            if (order.Fetched == order.Asked)
            {
                _orders.RemoveAt(0);
                End(order);
                continue;
            }
            string path = order.Paths[order.Fetched];
            if ((any && Stopwatch.GetElapsedTime(start) >= budget)
                || ResourceLoader.LoadThreadedGetStatus(path) == ResourceLoader.ThreadLoadStatus.InProgress)
            {
                break;
            }
            order.Found[order.Fetched++] = Fetch(path);
            order.Began = Stopwatch.GetTimestamp();
            any = true;
        }
        return any;
    }

    private static void AskForNext(ResourceOrder order)
    {
        string path = order.Paths[order.Asked];
        order.Held[order.Asked] = HoldAgain(path);
        if (order.Asked == 0)
        {
            order.IsSceneHeldElsewhere = ResourceLoader.HasCached(path);
        }
        if (order.Asked == order.Fetched)
        {
            order.Began = Stopwatch.GetTimestamp();
        }
        // One that fails is found missing when it is fetched.
        _ = ResourceLoader.LoadThreadedRequest(path);
        order.Asked++;
    }

    /// <summary>Fetches what a threaded load gave, and notes it for <see cref="HoldAgain"/>.</summary>
    public static Resource? Fetch(string path) => Note(path, ResourceLoader.LoadThreadedGet(path));

    /// <summary>Loads something at once that was perhaps let go of a moment ago.</summary>
    public static T? Load<T>(string path)
        where T : Resource
    {
        Resource? held = HoldAgain(path);
        Resource? found = Note(path, ResourceLoader.Load(path));
        GC.KeepAlive(held);
        return found as T;
    }

    private static Resource? Note(string path, Resource? found)
    {
        if (found is not null)
        {
            Known[path] = new(found);
        }
        return found;
    }

    /// <summary>Gives what an earlier load of a path gave, if it is still there. Ask before the path is loaded again, and hold it until that is fetched.</summary>
    // Godot takes a resource from its cache also when only a wrapper held it that the collector has taken. If the finalizer of that runs before the load is
    // fetched, the binding logs that a handle is not initialized (godotengine/godot issues 124587 and 124498). The wrapper is not disposed of instead, since a part may have kept it.
    public static Resource? HoldAgain(string path)
    {
        if (!Known.TryGetValue(path, out WeakReference<Resource>? known))
        {
            return null;
        }
        if (known.TryGetTarget(out Resource? held))
        {
            return held;
        }
        Known.Remove(path);
        if (ResourceLoader.HasCached(path))
        {
            GC.WaitForPendingFinalizers();
        }
        return null;
    }

    private void End(ResourceOrder order)
    {
        if (!order.IsDropped)
        {
            fetched(order);
        }
        else if (!order.IsSceneHeldElsewhere)
        {
            order.Found[0]?.Dispose();
        }
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.CompilerServices;
using Ore.Navigation;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Rules;

/// <summary>What the volumes and bodies of one world have closed on its ground. A world that gets the same ground later, such as one that is loaded,
/// opens it first.</summary>
internal sealed class ClosedWays
{
    // Apart from the keys that a game gives to its own obstacles.
    private const ulong OwnObstacles = 1UL << 63;

    private const int KeptSightChanges = 16;

    private static readonly ConditionalWeakTable<object, ClosedWays> LastOn = [];

    private readonly GroundWithDecks? _ground;
    private readonly SolidObstacles? _solid;
    private readonly Dictionary<EntityId, ClosedWay> _closed = [];
    private readonly HashSet<ulong> _opened = [];
    private bool _foundUnprepared;
    private bool _hasBegun;

    // Made with the first change, since many worlds have none.
    private BoundingBox[]? _sightChanges;

    public ClosedWays(INavigator? navigator, GroundWithDecks? ground, SolidObstacles? solid)
    {
        (_ground, _solid) = (ground, solid);
        TakeOver(navigator);
        TakeOver(solid);
    }

    public static ulong KeyOf(EntityId volume) => OwnObstacles | volume.Value;

    /// <summary>How often sight was closed or opened somewhere since this world began.</summary>
    public long SightChanges { get; private set; }

    /// <summary>Where the change with this number was, or false for one that is no longer kept.</summary>
    [NoAllocation]
    public bool TryGetSightChange(long number, out BoundingBox where)
    {
        bool isKept = number > 0 && number <= SightChanges && number > SightChanges - KeptSightChanges;
        where = isKept ? _sightChanges![number % KeptSightChanges] : default;
        return isKept;
    }

    /// <summary>The volume that has closed a piece of ground, or the default for any other piece.</summary>
    public static EntityId VolumeOf(ulong piece) => (piece & OwnObstacles) != 0 ? new(piece & ~OwnObstacles) : default;

    /// <summary>Changes the ground where it differs.</summary>
    /// <returns>The first volume ever on this ground that it was not prepared for, or the default.</returns>
    public EntityId Change(Dictionary<EntityId, ClosedWay> toClose)
    {
        bool hadFound = _foundUnprepared;
        EntityId unprepared = default;
        foreach ((EntityId volume, ClosedWay before) in _closed)
        {
            if (!toClose.ContainsKey(volume))
            {
                Change(volume, before, default);
            }
        }
        foreach ((EntityId volume, ClosedWay now) in toClose)
        {
            if (!_closed.TryGetValue(volume, out ClosedWay before) || before != now)
            {
                Change(volume, before, now);
                unprepared = _foundUnprepared && !hadFound && unprepared == default ? volume : unprepared;
            }
        }
        _closed.Clear();
        foreach ((EntityId volume, ClosedWay now) in toClose)
        {
            _closed.Add(volume, now);
        }
        // What is closed as a world begins, or as it was saved, is no change.
        _hasBegun = true;
        return unprepared;
    }

    /// <summary>Opens the ground that something has closed, or closes it again, for a question that its own closing must not answer.</summary>
    public void SetOwnGround(EntityId owner, bool closed)
    {
        if (!_closed.TryGetValue(owner, out ClosedWay way) || way.Ground is not { } ground)
        {
            return;
        }
        if (closed)
        {
            _ground?.Close(KeyOf(owner), ground);
        }
        else
        {
            _ground?.Open(KeyOf(owner), ground);
        }
    }

    /// <summary>Opens the ground that something has closed, and sight past a body. Sight and shots through a volume stay as they are.</summary>
    public void Open(EntityId owner)
    {
        if (_closed.TryGetValue(owner, out ClosedWay way))
        {
            ClosedWay opened = way with { Blocking = way.IsBody ? Blocking.None : way.Blocking & ~Blocking.Ground, Ground = null };
            Change(owner, way, opened);
            _closed[owner] = opened;
        }
    }

    /// <summary>Opens the ground of stops, and closes what it had opened before.</summary>
    public void Open(HashSet<ulong> toOpen)
    {
        if (_opened.SetEquals(toOpen))
        {
            return;
        }
        foreach (ulong key in _opened)
        {
            if (!toOpen.Contains(key))
            {
                _ground?.SetClosed(key, true);
            }
        }
        foreach (ulong key in toOpen)
        {
            if (!_opened.Contains(key))
            {
                _ground?.SetClosed(key, false);
            }
        }
        _opened.Clear();
        _opened.UnionWith(toOpen);
    }

    private void TakeOver(object? ground)
    {
        if (ground is null)
        {
            return;
        }
        if (LastOn.TryGetValue(ground, out ClosedWays? last))
        {
            last.Change([]);
            last.Open([]);
            _foundUnprepared |= last._foundUnprepared;
        }
        LastOn.AddOrUpdate(ground, this);
    }

    private void Change(EntityId volume, in ClosedWay before, in ClosedWay now)
    {
        ulong key = KeyOf(volume);
        if (before.Ground != now.Ground)
        {
            if (before.Ground is { } open)
            {
                _ground?.Open(key, open);
            }
            if (now.Ground is { } closed)
            {
                _foundUnprepared |= _ground?.Close(key, closed) == false;
            }
        }
        if (SolidOf(now.Blocking) is var stops and not SolidFor.None)
        {
            _solid?.Set(key, now.Box, now.Center, stops: stops, hitsFromInside: !now.IsBody);
        }
        else if (SolidOf(before.Blocking) != SolidFor.None)
        {
            _solid?.Remove(key);
        }
        if (_hasBegun)
        {
            NoteSight(before);
            NoteSight(now);
        }
    }

    private void NoteSight(in ClosedWay way)
    {
        if ((way.Blocking & Blocking.Sight) != Blocking.None)
        {
            _sightChanges ??= MakeSightChanges();
            _sightChanges[++SightChanges % KeptSightChanges] = way.Box.GetBounds(way.Center);
        }
    }

    [IgnoreAllocation]
    private static BoundingBox[] MakeSightChanges() => new BoundingBox[KeptSightChanges];

    private static SolidFor SolidOf(Blocking blocking) =>
        ((blocking & Blocking.Sight) != Blocking.None ? SolidFor.Sight : SolidFor.None) | ((blocking & Blocking.Shots) != Blocking.None ? SolidFor.Shots : SolidFor.None);
}

internal readonly record struct ClosedWay(Blocking Blocking, BoxShape Box, Vector3 Center, float Facing, bool IsBody)
{
    /// <summary>The ground that it closes, or null for none.</summary>
    public BoxOnGround? Ground { get; init; }
}

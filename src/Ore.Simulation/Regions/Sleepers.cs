// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <summary>Who sleeps because nobody is near, and where. They are kept in cells as wide as a source reaches, so that those near a place are found without a look at all.</summary>
/// <param name="world">The world, in which each of them has the flag for a save.</param>
/// <param name="flag">The flag.</param>
/// <param name="reach">How far from a source somebody wakes, in metres.</param>
internal sealed class Sleepers(World world, FlagKind flag, float reach)
{
    private readonly World _world = world;
    private readonly FlagKind _flag = flag;
    private readonly HashSet<EntityId> _asleep = [];
    private readonly Dictionary<(int X, int Z), List<(EntityId Who, Vector3 At)>> _cells = [];
    private readonly Dictionary<EntityId, (int X, int Z)> _cellOf = [];

    // They live for seconds, so what one had is kept for the next.
    private readonly Stack<List<(EntityId Who, Vector3 At)>> _free = [];
    private readonly List<EntityId> _moved = [];

    /// <summary>How wide a cell is, in metres.</summary>
    public float CellSize { get; } = Math.Max(1, reach);

    /// <summary>Those of each cell in which somebody sleeps.</summary>
    public Dictionary<(int X, int Z), List<(EntityId Who, Vector3 At)>>.ValueCollection Cells => _cells.Values;

    public bool Contains(EntityId who) => _asleep.Contains(who);

    public (int X, int Z) CellOf(Vector3 at) => ((int)MathF.Floor(at.X / CellSize), (int)MathF.Floor(at.Z / CellSize));

    /// <summary>Finds those who sleep in a cell, and returns false if nobody does.</summary>
    public bool TryGetIn((int X, int Z) cell, [NotNullWhen(true)] out List<(EntityId Who, Vector3 At)>? there) => _cells.TryGetValue(cell, out there);

    /// <summary>Takes up those that a save holds.</summary>
    public void Restore()
    {
        foreach (EntityId who in _world.Store.With(_flag))
        {
            if (WorldRegions.TryGetFeet(_world.View, who, out Vector3 at))
            {
                _asleep.Add(who);
                Put(who, at);
            }
        }
    }

    public void Add(EntityId who, Vector3 at)
    {
        _asleep.Add(who);
        Put(who, at);
        _world.Store.Set(who, _flag);
    }

    /// <summary>Somebody sleeps on elsewhere.</summary>
    public void Move(EntityId who, Vector3 at)
    {
        TakeOut(who);
        Put(who, at);
    }

    /// <summary>Somebody wakes or goes. One who does not sleep changes nothing.</summary>
    public void Remove(EntityId who)
    {
        if (_asleep.Remove(who) && _world.Store.Exists(who))
        {
            _world.Store.Clear(who, _flag);
        }
        TakeOut(who);
    }

    /// <summary>A platform goes on while it sleeps, with all who sleep on it.</summary>
    public void Follow(in PlatformMoved moved)
    {
        Vector3 half = new(moved.Before.Shape.Size.Length() / 2);
        (int X, int Z) first = CellOf(moved.Before.Position - half);
        (int X, int Z) last = CellOf(moved.Before.Position + half);
        _moved.Clear();
        for (int x = first.X; x <= last.X; x++)
        {
            for (int z = first.Z; z <= last.Z; z++)
            {
                if (!_cells.TryGetValue((x, z), out List<(EntityId Who, Vector3 At)>? there))
                {
                    continue;
                }
                foreach ((EntityId who, Vector3 at) in there)
                {
                    if (WorldRegions.TryGetFeet(_world.View, who, out Vector3 now) && now != at)
                    {
                        _moved.Add(who);
                    }
                }
            }
        }
        foreach (EntityId who in _moved)
        {
            WorldRegions.TryGetFeet(_world.View, who, out Vector3 now);
            Move(who, now);
        }
    }

    private void Put(EntityId who, Vector3 at)
    {
        (int X, int Z) cell = CellOf(at);
        if (!_cells.TryGetValue(cell, out List<(EntityId Who, Vector3 At)>? there))
        {
            _cells.Add(cell, there = _free.TryPop(out List<(EntityId Who, Vector3 At)>? free) ? free : []);
        }
        there.Add((who, at));
        _cellOf[who] = cell;
    }

    private void TakeOut(EntityId who)
    {
        if (_cellOf.Remove(who, out (int X, int Z) cell) && _cells.TryGetValue(cell, out List<(EntityId Who, Vector3 At)>? there))
        {
            for (int index = there.Count - 1; index >= 0; index--)
            {
                if (there[index].Who == who)
                {
                    there.RemoveAt(index);
                }
            }
            if (there.Count == 0)
            {
                _cells.Remove(cell);
                _free.Push(there);
            }
        }
    }
}

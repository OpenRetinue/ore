// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

// What no level places and lasts. It is among the placed things only while it is not in the world: the record is dropped in the step in which it is made
// again, or a save after that step would have it twice.
internal sealed partial class PlacedThings
{
    private readonly List<Placed> _left = [];
    private readonly Dictionary<DefinitionId, Placed> _leftByName = [];
    private readonly List<Placed> _askedLeft = [];
    private readonly List<Placed> _nameTaken = [];
    private readonly List<SavedLeft> _keptLeft = [];
    private int _leftCount;
    private bool _hasLeftChanged = true;

    // By their index, which is the order in which they were left. As in NamedEntries, what was given to a save never changes.
    private ImmutableSortedDictionary<int, SavedLeft> _sharedLeft = ImmutableSortedDictionary<int, SavedLeft>.Empty;

    // Of what has come or gone since the last save, with null for what is gone.
    private readonly Dictionary<int, Placed?> _notSharedLeft = [];

    /// <summary>Whether something was asked for of which the record is to be dropped.</summary>
    public bool HasAskedLeft => _askedLeft.Count > 0;

    private TakenDown TakeDownLeft(WorldView view, EntityId who, double now, bool withAmounts) =>
        (_lasts(view, who) || IsFreed(view, who)) && _levels.TakeWhereItIs(view, who, withAmounts) is { } taken
            ? new(taken.Record.Name ?? default) { Left = (new(taken.At, taken.Facing, now, RecordText.Of(taken.Record)), taken.Record) }
            : default;

    private bool IsFreed(WorldView view, EntityId who) => view.TryGetName(who, out DefinitionId name) && _freed.Contains(name);

    // What the content of today cannot make, or has no piece for, stays in the list and is never looked for.
    private void AddLeft(in SavedLeft left, ThingRecord record)
    {
        EntityDefinition? definition = _levels.FindDefinition(record);
        int region = _map.FindRegionAt(left.At, -1, _pieces, out bool isInOne);
        Placed placed = new(record.Name ?? default, left.At, definition?.Volume is not null, _byName.Count + _leftCount++, definition is not null && isInOne ? region : -1)
        {
            Left = left,
            HeldCount = record.Holds?.Count ?? definition?.Holds.Count ?? 0,
            HasBody = definition?.Body is not null,
            WasDead = IsDead(record.Record),
        };
        _left.Add(placed);
        _notSharedLeft[placed.Index] = placed;
        if (placed.Name != default)
        {
            _leftByName[placed.Name] = placed;
        }
        List(placed);
        _hasLeftChanged = true;
    }

    private bool DropLeft(DefinitionId name)
    {
        if (name == default || !_leftByName.TryGetValue(name, out Placed? placed))
        {
            return false;
        }
        DropLeft(placed);
        return true;
    }

    private void DropLeft(Placed placed)
    {
        Unlist(placed);
        _left.Remove(placed);
        if (_sharedLeft.ContainsKey(placed.Index))
        {
            _notSharedLeft[placed.Index] = null;
        }
        else
        {
            // No save has it, so nothing is noted, or this would grow for as long as nobody saves.
            _notSharedLeft.Remove(placed.Index);
        }
        if (placed.Name != default)
        {
            _leftByName.Remove(placed.Name);
            _read.Remove(placed.Name);
        }
        _hasLeftChanged = true;
    }

    private ImmutableSortedDictionary<int, SavedLeft> ShareLeft()
    {
        if (_notSharedLeft.Count == 0)
        {
            return _sharedLeft;
        }
        ImmutableSortedDictionary<int, SavedLeft>.Builder shared = _sharedLeft.ToBuilder();
        foreach ((int index, Placed? placed) in _notSharedLeft)
        {
            if (placed is not null && !ResetsOnLoad(placed.Name))
            {
                shared[index] = placed.Left;
            }
            else
            {
                shared.Remove(index);
            }
        }
        _notSharedLeft.Clear();
        return _sharedLeft = shared.ToImmutable();
    }

    private NewEntity MakeLeft(Placed placed, double secondsSince) =>
        _levels.Make(placed.Left.Thing.Read(), placed.Left.At, placed.Left.Facing, secondsSince);

    /// <summary>Drops the records of what is in the world again. What was refused is asked for again when its region comes back.</summary>
    /// <param name="view">Reads the state.</param>
    /// <param name="found">Gets who is there again, in place of what it has.</param>
    public void TakeLandedLeft(WorldView view, List<EntityId> found)
    {
        found.Clear();
        for (int index = _askedLeft.Count - 1; index >= 0; index--)
        {
            Placed placed = _askedLeft[index];
            bool isThere = view.Exists(placed.Is);
            if (isThere)
            {
                DropLeft(placed);
                found.Add(placed.Is);
            }
            // What a rule has asked for in this step may land after this.
            if (isThere || placed.AskedAt < view.Tick)
            {
                _askedLeft.RemoveAt(index);
            }
        }
    }

    private void NoteNameTaken(Placed placed)
    {
        if (!_nameTaken.Contains(placed))
        {
            _nameTaken.Add(placed);
        }
    }

    /// <summary>Drops what cannot be made again, since somebody else has its name.</summary>
    /// <param name="view">Reads the state.</param>
    /// <param name="dropped">Gets each, in place of what it has.</param>
    public void DropNameTaken(WorldView view, List<LeftThingDropped> dropped)
    {
        dropped.Clear();
        _nameTaken.Sort(static (one, other) => one.Index.CompareTo(other.Index));
        foreach (Placed placed in _nameTaken)
        {
            if (view.TryFind(placed.Name, out EntityId other) && _leftByName.GetValueOrDefault(placed.Name) == placed)
            {
                dropped.Add(new(other, placed.Left.Thing.Read()));
                DropLeft(placed);
            }
        }
        _nameTaken.Clear();
    }

    private void KeepLeft(EntityStore store, EntityId entity, RegionStates states)
    {
        if (!_hasLeftChanged)
        {
            return;
        }
        _keptLeft.Clear();
        foreach (Placed placed in _left)
        {
            _keptLeft.Add(placed.Left);
        }
        WorldRegions.SetList(store, entity, states.Left, CollectionsMarshal.AsSpan(_keptLeft));
        _hasLeftChanged = false;
    }
}

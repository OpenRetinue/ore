// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Things;

namespace Ore.Simulation.Regions;

// What changed of the placed things that are not in the world, and what a save has of all this.
internal sealed partial class PlacedThings
{
    // Less than this is not seen.
    private const float TurnedRadians = 0.01f;
    private const float LaidMeters = 0.001f;

    private readonly NamedEntries<SavedChange> _changed = new(static change => change.Name);
    private readonly List<DefinitionId> _landed = [];

    // Of those that a condition has asked about, which may do so twice a second.
    private readonly Dictionary<DefinitionId, EntityRecord?> _read = [];

    /// <summary>The regions have asked to remove something, which can be made again.</summary>
    public void NoteLeaving(WorldView view, EntityId who)
    {
        if (view.TryGetName(who, out DefinitionId name) && _byName.TryGetValue(name, out Placed? placed))
        {
            (placed.Is, placed.IsLeaving) = (who, true);
        }
    }

    /// <summary>Takes down what is not as new of something that the regions are removing, so that it is made again as it is now. What no level places is taken
    /// down with the place where it is, if it lasts.</summary>
    /// <param name="view">Reads the state.</param>
    /// <param name="who">What they remove.</param>
    /// <param name="now">The time of the world, in seconds.</param>
    /// <param name="isDead">Whether it is dead or broken.</param>
    /// <param name="withAmounts">Whether its amounts last. Those of the dead always do.</param>
    public void NoteLeft(WorldView view, EntityId who, double now, bool isDead, bool withAmounts)
    {
        TakenDown taken = TakeDown(view, who, now, isDead, withAmounts);
        if (taken.Placed is not { } placed)
        {
            if (taken.Left is { } left)
            {
                DropLeft(taken.Name);
                AddLeft(left.Saved, left.Record);
            }
            return;
        }
        if (taken.IsGone)
        {
            NoteGone(taken.Name);
            return;
        }
        RemoveFromGone(taken.Name);
        DropChange(taken.Name);
        if (taken.Change is { } change)
        {
            _changed.Add(change);
        }
        Put(placed, taken.Change?.Lies?.At ?? placed.Thing!.At);
    }

    // What is to be kept of something as it is now. This changes nothing, since a save asks as well.
    private TakenDown TakeDown(WorldView view, EntityId who, double now, bool isDead, bool withAmounts)
    {
        try
        {
            return TakeAsItIs(view, who, now, isDead, withAmounts);
        }
        catch (Exception error)
        {
            // It is removed all the same, and is as new when it is made again.
            _report("What is kept of something", who, error);
            return view.TryGetName(who, out DefinitionId name) && _byName.TryGetValue(name, out Placed? placed) ? new(name) { Placed = placed } : default;
        }
    }

    private TakenDown TakeAsItIs(WorldView view, EntityId who, double now, bool isDead, bool withAmounts)
    {
        if (!view.TryGetName(who, out DefinitionId name) || !_byName.TryGetValue(name, out Placed? placed))
        {
            return TakeDownLeft(view, who, now, withAmounts || isDead);
        }
        PlacedThing thing = placed.Thing!;
        bool isFreed = _freed.Contains(name);
        if (isDead && thing.Respawns && !isFreed)
        {
            return new(name) { Placed = placed, IsGone = true };
        }
        bool lies = view.TryGetGround(who, out NavigationPlace place);
        // An item that was taken and laid down is a thing of the level again. Anything else was made by the game.
        if ((isFreed || _gone.Contains(name)) && !lies)
        {
            return TakeDownLeft(view, who, now, withAmounts || isDead);
        }
        SavedSpot? spot = null;
        if (lies || (isDead && view.TryGetPlaceOnGround(who, out place)))
        {
            bool hasMoved = Vector3.Distance(place.Position, thing.At) > (isDead ? LaidMeters : PlacedMeters);
            float facing = view.GetFacing(who);
            if (hasMoved || MathF.Abs(MathF.IEEERemainder(facing - thing.Facing, MathF.Tau)) > TurnedRadians)
            {
                spot = new(hasMoved ? place.Position : thing.At, facing);
            }
        }
        ThingRecord? record = _levels.TakeRecord(view, who, thing, withAmounts || isDead, _making is null ? null : MakeAsNew(view, thing));
        return new(name)
        {
            Placed = placed,
            Change = record is null && spot is null ? null : new SavedChange(name, now, RecordText.Of(record ?? Levels.RecordOf(thing)), spot),
        };
    }

    /// <summary>Finds what was made again with a change and is in the world now. The change is dropped only then, so that a save in between has it.</summary>
    public void TakeLanded(World world, List<EntityId> found)
    {
        found.Clear();
        for (int index = _landed.Count - 1; index >= 0; index--)
        {
            if (world.View.TryFind(_landed[index], out EntityId landed))
            {
                found.Add(landed);
                DropChange(_landed[index]);
                // As after a load, which knows only where it stands.
                Placed placed = _byName[_landed[index]];
                Put(placed, placed.Thing!.At);
                _landed.RemoveAt(index);
            }
        }
        found.Sort(static (one, other) => one.Value.CompareTo(other.Value));
    }

    /// <summary>Drops all that is kept of somebody who is not to be made again here.</summary>
    public void DropKept(DefinitionId name)
    {
        DropLeft(name);
        DropChange(name);
    }

    private void DropChange(DefinitionId name)
    {
        _changed.Remove(name);
        _read.Remove(name);
    }

    /// <summary>Finds the states and rules that are kept of something, or null if they are as new.</summary>
    public EntityRecord? FindKept(DefinitionId name)
    {
        RecordText? thing = _leftByName.TryGetValue(name, out Placed? left) ? left.Left.Thing : _changed.TryGet(name, out SavedChange change) ? change.Thing : null;
        if (thing is not { } text)
        {
            return null;
        }
        if (!_read.TryGetValue(name, out EntityRecord? kept))
        {
            _read.Add(name, kept = text.Read().Record);
        }
        return kept;
    }

    private NewEntity MakeAgain(WorldView view, PlacedThing thing, in SavedChange change)
    {
        ThingRecord record = change.Thing.Read();
        // What it was made with is in the record, and what the game gives would be drawn anew.
        NewEntity made = record.Made is null ? MakeAsNew(view, thing) : _levels.Make(thing, record.Made);
        if (change.Lies is not null || record.Made is not null)
        {
            SavedSpot spot = change.Lies ?? new(thing.At, thing.Facing);
            NavigationPlace place = new(spot.At);
            made = made.Item is { } item ? made with { Item = new NewItem(place) { Facing = spot.Facing, Count = item.Count } } : made with { Place = place, Facing = spot.Facing };
        }
        if (!_landed.Contains(thing.Id))
        {
            _landed.Add(thing.Id);
        }
        return EntityDefinitions.LayOver(made, record, SecondsSince(view, change.TakenAt));
    }

    private static double SecondsSince(WorldView view, double takenAt) => Math.Max(0, (view.Tick / (double)view.TicksPerSecond) - takenAt);

    /// <summary>Writes what is not as the world keeps it.</summary>
    public void Keep(EntityStore store, EntityId entity, RegionStates states)
    {
        if (_gone.HasChanged)
        {
            WorldRegions.SetList(store, entity, states.Gone, _gone.Ordered);
            _gone.HasChanged = false;
        }
        if (_lost.HasChanged)
        {
            WorldRegions.SetList(store, entity, states.Lost, _lost.Ordered);
            _lost.HasChanged = false;
        }
        if (_changed.HasChanged)
        {
            WorldRegions.SetList(store, entity, states.Changed, _changed.Ordered);
            _changed.HasChanged = false;
        }
        KeepLeft(store, entity, states);
    }

    public void Restore(World world, RegionStates states)
    {
        foreach (Placed placed in _byName.Values)
        {
            placed.Is = world.View.TryFind(placed.Name, out EntityId known) ? known : default;
        }
        foreach (ListEntry<SavedLeft> left in world.Store.Entries(world.Entity, states.Left))
        {
            AddLeft(left.Value, left.Value.Thing.Read());
        }
        foreach (ListEntry<DefinitionId> name in world.Store.Entries(world.Entity, states.Gone))
        {
            _gone.Add(name.Value);
        }
        foreach (ListEntry<DefinitionId> name in world.Store.Entries(world.Entity, states.Lost))
        {
            _lost.Add(name.Value);
        }
        List<DefinitionId> freed = [];
        world.View.GetList(world.Entity, states.Freed, freed);
        SetFreed(freed);
        foreach (ListEntry<SavedChange> entry in world.Store.Entries(world.Entity, states.Changed))
        {
            SavedChange change = entry.Value;
            _changed.Add(change);
            if (_byName.TryGetValue(change.Name, out Placed? placed))
            {
                Put(placed, change.Lies?.At ?? placed.Thing!.At);
                // Made again in the step before the save.
                if (world.View.TryFind(change.Name, out _))
                {
                    _landed.Add(change.Name);
                }
            }
        }
        // While the game loads, so that its first save has only what has changed since to take over.
        ShareAll();
    }
}

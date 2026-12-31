// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

// What a save keeps, as if the regions had let go of everything, while the world goes on.
internal sealed partial class PlacedThings
{
    // What is kept of one thing. It is of a level if it has a place there.
    private readonly record struct TakenDown(DefinitionId Name)
    {
        public Placed? Placed { get; init; }

        public bool IsGone { get; init; }

        /// <summary>What changed of a thing of a level, or null if it is as new.</summary>
        public SavedChange? Change { get; init; }

        /// <summary>What no level places, or null if it does not last.</summary>
        public (SavedLeft Saved, ThingRecord Record)? Left { get; init; }
    }

    /// <summary>Takes down everything, what is in the world and what is not, and changes nothing of it. What is to be as the level has it after the load is left out.</summary>
    /// <param name="view">Reads the state.</param>
    /// <param name="things">What is in the world and is to be taken down.</param>
    /// <param name="apart">Who is kept elsewhere, such as the party. A level that places one of them does not make them again.</param>
    /// <param name="now">The time of the world, in seconds.</param>
    /// <param name="isDead">Whether something is dead or broken.</param>
    /// <param name="amountsLast">Whether the amounts of something last.</param>
    /// <param name="resets">Leaves out the facts that a load resets, or null to keep all.</param>
    public RegionRecords TakeAll(
        WorldView view, List<EntityId> things, IReadOnlyCollection<EntityId> apart, double now, Func<WorldView, EntityId, bool> isDead, Func<WorldView, EntityId, bool> amountsLast,
        FactResets? resets)
    {
        // What was kept before is shared with the save, since there can be much of it. Only what is in the world is laid over it.
        ImmutableSortedDictionary<string, DefinitionId>.Builder gone = _gone.Share(ResetsOnLoad).ToBuilder();
        ImmutableSortedDictionary<string, DefinitionId>.Builder lost = _lost.Share(ResetsOnLoad).ToBuilder();
        ImmutableSortedDictionary<string, SavedChange>.Builder changed = _changed.Share(ResetsOnLoad).ToBuilder();
        ImmutableSortedDictionary<int, SavedLeft>.Builder left = ShareLeft().ToBuilder();
        TakeOutWhatIsThere(view, left);
        foreach (EntityId who in apart)
        {
            if (view.TryGetName(who, out DefinitionId name) && _byName.ContainsKey(name))
            {
                AddGone(name);
                // What was not drawn stays so, also if it resets.
                if (_lost.TryGet(name, out DefinitionId one))
                {
                    lost[one.Value] = one;
                }
            }
        }
        int next = _byName.Count + _leftCount;
        foreach (EntityId who in things)
        {
            if (view.TryGetName(who, out DefinitionId known) && ResetsOnLoad(known))
            {
                continue;
            }
            TakenDown taken = TakeDown(view, who, now, isDead(view, who), amountsLast(view, who));
            if (taken.Left is { } one)
            {
                left.Add(next++, one.Saved);
            }
            if (taken.Placed is null)
            {
                continue;
            }
            if (taken.IsGone)
            {
                AddGone(taken.Name);
                continue;
            }
            _gone.TakeOut(gone, taken.Name);
            _lost.TakeOut(lost, taken.Name);
            _changed.TakeOut(changed, taken.Name);
            if (taken.Change is { } change)
            {
                changed[change.Name.Value] = change;
            }
        }
        IEnumerable<SavedChange> allChanged = changed.ToImmutable().Values;
        IEnumerable<SavedLeft> allLeft = left.ToImmutable().Values;
        if (resets is not null)
        {
            // Done only when the save is written.
            allChanged = allChanged.Select(one => one with { Thing = one.Thing.Without(resets) });
            allLeft = allLeft.Select(one => one with { Thing = one.Thing.Without(resets) });
        }
        return new(gone.ToImmutable().Values, allChanged, allLeft, _freedInOrder, lost.ToImmutable().Values);

        void AddGone(DefinitionId name)
        {
            _gone.TakeOut(gone, name);
            gone[name.Value] = name;
            _changed.TakeOut(changed, name);
        }
    }

    // What was made again in the last step may still have its record here, and somebody else may have its name.
    private void TakeOutWhatIsThere(WorldView view, ImmutableSortedDictionary<int, SavedLeft>.Builder left)
    {
        foreach (Placed placed in _askedLeft)
        {
            if (view.Exists(placed.Is))
            {
                left.Remove(placed.Index);
            }
        }
        // The one part that grows with what was kept, by a look into a table for each that has a name.
        foreach ((DefinitionId name, Placed placed) in _leftByName)
        {
            if (view.TryFind(name, out _))
            {
                left.Remove(placed.Index);
            }
        }
    }

    // Takes over what has changed since the last save.
    private void ShareAll()
    {
        _gone.Share(ResetsOnLoad);
        _lost.Share(ResetsOnLoad);
        _changed.Share(ResetsOnLoad);
        ShareLeft();
    }

    // Whether something resets has changed.
    private void ShareAgain(DefinitionId name)
    {
        _gone.ShareAgain(name);
        _lost.ShareAgain(name);
        _changed.ShareAgain(name);
        if (_leftByName.TryGetValue(name, out Placed? placed))
        {
            _notSharedLeft[placed.Index] = placed;
        }
    }

    private bool ResetsOnLoad(DefinitionId name) => !_freed.Contains(name) && _byName.TryGetValue(name, out Placed? placed) && placed.Thing!.ResetsOnLoad;
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Runtime.InteropServices;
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

    /// <summary>Takes down everything, what is in the world and what is not, and changes nothing. What is to be as the level has it after the load is left out.</summary>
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
        // What is no longer as it was kept, and what is so now. Whatever was kept before is only copied, since there can be much of it.
        List<DefinitionId> notGone = [.. _resetting.Where(ResetsOnLoad)];
        List<DefinitionId> notChanged = [.. notGone];
        List<DefinitionId> gone = [];
        List<SavedChange> changed = [];
        // What was made again in the last step may still have its record here.
        List<SavedLeft> left = [.. _left.Where(one => !view.Exists(one.Is) && !(one.Name != default && (ResetsOnLoad(one.Name) || view.TryFind(one.Name, out _)))).Select(static one => one.Left)];
        foreach (EntityId who in apart)
        {
            if (view.TryGetName(who, out DefinitionId name) && _byName.ContainsKey(name) && !gone.Contains(name))
            {
                notGone.Add(name);
                notChanged.Add(name);
                gone.Add(name);
            }
        }
        foreach (EntityId who in things)
        {
            if (view.TryGetName(who, out DefinitionId known) && ResetsOnLoad(known))
            {
                continue;
            }
            TakenDown taken = TakeDown(view, who, now, isDead(view, who), amountsLast(view, who));
            if (taken.Left is { } one)
            {
                left.Add(one.Saved);
            }
            if (taken.Placed is null)
            {
                continue;
            }
            notChanged.Add(taken.Name);
            notGone.Add(taken.Name);
            if (taken.IsGone)
            {
                gone.Add(taken.Name);
                continue;
            }
            if (taken.Change is { } change)
            {
                changed.Add(change);
            }
        }
        List<SavedChange> allChanged = _changed.CopyWith(notChanged, changed);
        if (resets is not null)
        {
            // Both are copies, so they are changed in place.
            foreach (ref SavedChange one in CollectionsMarshal.AsSpan(allChanged))
            {
                one = one with { Thing = one.Thing.Without(resets) };
            }
            foreach (ref SavedLeft one in CollectionsMarshal.AsSpan(left))
            {
                one = one with { Thing = one.Thing.Without(resets) };
            }
        }
        return new(
            _gone.CopyWith(notGone, gone),
            allChanged,
            left,
            [.. _freed.OrderBy(static name => name.Value, StringComparer.Ordinal)],
            _lost.CopyWith([.. notGone.Except(gone)], []));
    }

    private bool ResetsOnLoad(DefinitionId name) => !_freed.Contains(name) && _byName.TryGetValue(name, out Placed? placed) && placed.Thing!.ResetsOnLoad;
}

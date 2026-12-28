// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>What a change does to the items of one holder, for <see cref="ItemRoom"/>. Nothing has moved yet.</summary>
public readonly ref struct RoomChange
{
    internal RoomChange(WorldView world, EntityId holder, ReadOnlySpan<HeldItem> before, ReadOnlySpan<HeldItem> after)
    {
        World = world;
        Holder = holder;
        Before = before;
        After = after;
    }

    /// <summary>The world as it is before the change.</summary>
    public WorldView World { get; }

    /// <summary>Whose items change, such as an actor or a chest.</summary>
    public EntityId Holder { get; }

    /// <summary>All that the holder has before the change, worn and carried, with what is inside bags.</summary>
    public ReadOnlySpan<HeldItem> Before { get; }

    /// <summary>All that the holder has afterwards. Items that are put on or taken off in the same change are so already.</summary>
    public ReadOnlySpan<HeldItem> After { get; }

    /// <summary>Whether the holder did not have an item before, not even inside a bag.</summary>
    public bool IsNew(EntityId item)
    {
        foreach (HeldItem held in Before)
        {
            if (held.Item == item)
            {
                return false;
            }
        }
        return true;
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Characters.Equipment;
using Ore.Physics.Shapes;
using Ore.Simulation.Definitions;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>Finds the places that bodies and items have by name, from <see cref="EntityDefinition.AttachmentPoints"/>.</summary>
/// <param name="entities">The definitions.</param>
public sealed class AttachmentPoints(EntityDefinitions entities)
{
    // A little below the eyes.
    private const float ShareOfShoulders = 0.75f;

    private readonly EntityDefinitions _entities = entities;
    private readonly Lazy<bool> _hasAny = new(() => entities.All.Any(static one => one.AttachmentPoints.Count > 0));

    /// <summary>Whether the content has any.</summary>
    public bool HasAny => _hasAny.Value;

    /// <summary>Finds an attachment point on what somebody has in use, or else on their body. Of several items it is the one in the first slot.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Whose it is.</param>
    /// <param name="name">Its name.</param>
    /// <param name="first">An item in use that is asked before the others, or the default.</param>
    /// <returns>The point, or null if they have none of this name now.</returns>
    public AttachmentPointInUse? Find(WorldView world, EntityId who, string name, EntityId first = default)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(name);
        if (!HasAny)
        {
            return null;
        }
        AttachmentPointInUse? found = null;
        int lowest = int.MaxValue;
        foreach (EntityId item in world.ItemsInUse(who))
        {
            (EntityId holder, SlotSet slots) = world.WhereInUse(item);
            int slot = item == first ? -1 : BitOperations.TrailingZeroCount(slots.Bits);
            if (holder == who && slot < lowest && !world.IsIdleItem(item)
                && _entities.TryGet(world, item, out EntityDefinition? held) && held.AttachmentPoints.TryGetValue(name, out BodyOffset offset))
            {
                (found, lowest) = (new(item, name, FindHold(world, who, slots).Add(offset)), slot);
            }
        }
        return found ?? (_entities.TryGet(world, who, out EntityDefinition? body) && body.AttachmentPoints.TryGetValue(name, out BodyOffset own) ? new(who, name, own) : null);
    }

    /// <summary>A little below the eyes of somebody, from where shots leave that have no attachment point.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Who it is.</param>
    public static Vector3 GetShoulders(WorldView world, EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.GetPlace(who).Position + new Vector3(0, HeightOfShoulders(world, who), 0);
    }

    private static float HeightOfShoulders(WorldView world, EntityId who) => world.TryGetBody(who, out CylinderShape body) ? body.Height * ShareOfShoulders : 0;

    // Where the body holds an item: its point with the name of the slot, of several the first slot.
    private BodyOffset FindHold(WorldView world, EntityId who, SlotSet slots)
    {
        BodyOffset hold = new() { Up = HeightOfShoulders(world, who) };
        if (_entities.TryGet(world, who, out EntityDefinition? body))
        {
            int lowest = int.MaxValue;
            for (int index = 0; index < body.AttachmentPoints.Count; index++)
            {
                (string name, BodyOffset offset) = body.AttachmentPoints.GetAt(index);
                if (world.FindSlotNumber(name) is { } slot && slot < lowest && slots.Contains(slot))
                {
                    (hold, lowest) = (offset, slot);
                }
            }
        }
        return hold;
    }
}

/// <summary>An attachment point that somebody has now.</summary>
/// <param name="Of">Whose it is: they themselves, or an item that they have in use.</param>
/// <param name="Name">Its name there.</param>
/// <param name="Offset">Where it is in the frame of their body, also for an item.</param>
public readonly record struct AttachmentPointInUse(EntityId Of, string Name, BodyOffset Offset);

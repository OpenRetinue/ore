// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Simulation.Definitions;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>What somebody holds in their hands: the weapons that strike, and the stance. Only the set of weapons in use counts.</summary>
public sealed class Hands
{
    private readonly ContentRecord<HandSettings> _record;
    private readonly EntityDefinitions _entities;
    // One reference, since two worlds may ask on two threads.
    private BuiltTable? _table;

    internal Hands(ContentRecord<HandSettings> record, EntityDefinitions entities) => (_record, _entities) = (record, entities);

    /// <summary>The settings as last loaded.</summary>
    public HandSettings Settings => _record.Value;

    /// <summary>Finds a weapon that strikes, the main hand first, such as for <see cref="Abilities.AbilityOptions.GetWeapon"/>.</summary>
    /// <param name="world">The world.</param>
    /// <param name="wearer">Who holds it.</param>
    /// <param name="index">Which of those that strike, from 0.</param>
    /// <param name="weapon">The weapon.</param>
    /// <returns>Whether there are so many.</returns>
    public bool TryFindWeapon(WorldView world, EntityId wearer, int index, out EntityId weapon)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        using RentedList<EntityId> items = new();
        FindInUse(world, wearer, items.List);
        Span<WornItem> worn = stackalloc WornItem[items.List.Count];
        Fill(world, items.List, worn);
        int found = Wielding.FindActive(worn, HandsOf(world, wearer, stackalloc int[SlotNames.Most]), null, 0, new ItemGrips(this, world, items.List), index);
        weapon = found >= 0 ? items.List[found] : default;
        return found >= 0;
    }

    /// <summary>The stance that the hands give. It is worked out from what is held at each call, so ask again when
    /// <see cref="Rules.ChangeAspects.Wearing"/> of the wearer has changed, which choosing a set of weapons and a need that fails or holds again do too.</summary>
    /// <param name="world">The world.</param>
    /// <param name="wearer">Who stands.</param>
    public DefinitionId GetStance(WorldView world, EntityId wearer)
    {
        ArgumentNullException.ThrowIfNull(world);
        using RentedList<EntityId> items = new();
        FindInUse(world, wearer, items.List);
        Span<WornItem> worn = stackalloc WornItem[items.List.Count];
        Fill(world, items.List, worn);
        HandSettings settings = Settings;
        int stance = TableOf(settings).Find(worn, HandsOf(world, wearer, stackalloc int[SlotNames.Most]), null, 0, new ItemGrips(this, world, items.List));
        return stance < 0 ? settings.Fallback : settings.Stances[stance].Stance;
    }

    // Whatever is in a hand can give or take a stance, also without a grip, since it is not empty then.
    internal bool IsInHand(WorldView world, EntityId wearer, EntityId item)
    {
        (EntityId holder, SlotSet slots) = world.WhereInUse(item);
        if (holder == wearer)
        {
            foreach (int hand in HandsOf(world, wearer, stackalloc int[SlotNames.Most]))
            {
                if (slots.Contains(hand))
                {
                    return true;
                }
            }
        }
        return false;
    }

    // The slots of the hands in the set in use, the main hand first.
    private ReadOnlySpan<int> HandsOf(WorldView world, EntityId wearer, Span<int> hands) =>
        hands[..(world.FindLayout(wearer)?.FindOfKind(Settings.Hands, world.GetChosenSet(wearer), hands) ?? 0)];

    private StanceTable TableOf(HandSettings settings)
    {
        if (_table is not { } table || !ReferenceEquals(table.Of, settings))
        {
            _table = table = new(settings, settings.CreateTable());
        }
        return table.Table;
    }

    // Without what does nothing since a need fails, and what is worn by an item, such as a gem in a sword, whose slots are those of the sword.
    private static void FindInUse(WorldView world, EntityId wearer, List<EntityId> found)
    {
        foreach (EntityId item in world.ItemsInUse(wearer))
        {
            if (world.WhereInUse(item).Holder == wearer && !world.IsIdleItem(item))
            {
                found.Add(item);
            }
        }
    }

    private static void Fill(WorldView world, List<EntityId> items, Span<WornItem> worn)
    {
        for (int index = 0; index < worn.Length; index++)
        {
            worn[index] = new(index, world.WhereInUse(items[index]).Slots);
        }
    }

    // An item without a grip of the settings matches only a hand that holds anything.
    private int GripOf(WorldView world, EntityId item)
    {
        IReadOnlyList<DefinitionId> grips = Settings.Grips;
        if (_entities.TryGet(world, item, out EntityDefinition? definition))
        {
            for (int mark = 0; mark < definition.Marks.Count; mark++)
            {
                for (int index = 0; index < grips.Count; index++)
                {
                    if (grips[index] == definition.Marks[mark])
                    {
                        return index;
                    }
                }
            }
        }
        return grips.Count;
    }

    private sealed class BuiltTable(HandSettings of, StanceTable table)
    {
        public HandSettings Of { get; } = of;

        public StanceTable Table { get; } = table;
    }

    private readonly struct ItemGrips(Hands hands, WorldView world, List<EntityId> items) : IItemGrips, IItemTest
    {
        public int GetGrip(int item) => hands.GripOf(world, items[item]);

        public bool Passes(int item)
        {
            HandSettings settings = hands.Settings;
            int grip = GetGrip(item);
            return grip < settings.Grips.Count && settings.Strikes.Contains(settings.Grips[grip]);
        }
    }
}

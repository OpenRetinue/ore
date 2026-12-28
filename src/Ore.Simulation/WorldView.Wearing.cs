// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation;

/// <content>Reads what is worn and the sets to choose from.</content>
public sealed partial class WorldView
{
    /// <summary>Why somebody cannot use another set of weapons, or null.</summary>
    public Refusal? Check(ChooseSet request) => _runner.CheckChoosingSet(request);

    /// <summary>Finds the sets of weapons of somebody in which they wear something, by their index.</summary>
    /// <param name="wearer">Who wears the sets.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public void FindSets(EntityId wearer, List<int> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        if (!Exists(wearer) || FindLayout(wearer)?.Sets is not { } sets)
        {
            return;
        }
        using RentedList<EntityId> worn = new();
        FindWorn(wearer, worn.List);
        for (int number = 0; number < sets.Sets.Length; number++)
        {
            for (int index = 0; index < worn.List.Count; index++)
            {
                if (GetSlots(worn.List[index]).Overlaps(sets.Sets[number]))
                {
                    found.Add(number);
                    break;
                }
            }
        }
    }

    /// <summary>How long somebody would take to change their set of weapons, in seconds, or 0 for at once, from
    /// <see cref="ItemOptions.SwitchSeconds"/>.</summary>
    public float GetSwitchSeconds(EntityId wearer) => _runner.GetSwitchSeconds(wearer);

    internal Refusal? CheckChoosingSetNow(ChooseSet request) => _runner.CheckChooseSet(request);

    /// <summary>How far somebody is in changing their set of weapons, if they are, from <see cref="Items.ItemOptions.SwitchSeconds"/>.</summary>
    public bool TryGetSetSwitch(EntityId wearer, out SetSwitch switching)
    {
        if (_runner.FindSetSwitch(wearer) is { } use && GetParameters(use) is SwitchingSet set)
        {
            switching = new(set.Number, set.Seconds, GetTimeLeft(use));
            return true;
        }
        switching = default;
        return false;
    }

    internal bool IsSwitchingSet(EntityId wearer) => _runner.FindSetSwitch(wearer) is not null;

    /// <summary>The index of the set of weapons that somebody uses, which is 0 until they choose one.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to change it in this call.</exception>
    public int GetChosenSet(EntityId wearer) =>
        _runner.FindGivenSet(wearer) ?? (TryGet(wearer, _runner.ChosenSetKind, out int chosen) ? chosen : 0);

    /// <summary>The slots in which an item is worn, or none.</summary>
    /// <exception cref="InvalidOperationException">It is not an item, or the rule has asked to move it in this call.</exception>
    public SlotSet GetSlots(EntityId item)
    {
        Get(item, _runner.SlotsKind);
        return _runner.WhereIs(item).Slots;
    }

    /// <summary>The names of the slots in which an item is worn, which outlive this world. Without a layout they are numbers. To find what is worn in a certain slot, compare
    /// <see cref="GetSlots"/> with a set that <see cref="Equipment.SlotsOf"/> gave once, which is quicker.</summary>
    /// <inheritdoc cref="GetSlots"/>
    public IReadOnlyList<string> GetSlotNames(EntityId item) => GetSlots(item) is { IsEmpty: false } slots ? _runner.SlotNames.NamesOf(slots) : [];

    /// <summary>Finds slots by the names that <see cref="GetSlotNames"/> gave.</summary>
    /// <param name="wearer">Who is to wear something in them.</param>
    /// <param name="names">The names.</param>
    /// <param name="slots">The slots.</param>
    /// <returns>Whether the wearer has all of them.</returns>
    public bool TryFindSlots(EntityId wearer, IReadOnlyList<string> names, out SlotSet slots)
    {
        ArgumentNullException.ThrowIfNull(names);
        return _runner.TryFindSlots(wearer, names, out slots);
    }

    internal int? FindSlotNumber(string name) => _runner.SlotNames.Find(name);

    /// <summary>Whom the rules of an item act for while it is in use. An item that is worn by another one, such as a gem in a sword, is in
    /// use while that one is, and acts for the same wearer.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to move items or to choose a set in this call.</exception>
    public bool TryGetWearer(EntityId item, out EntityId wearer)
    {
        _runner.ThrowIfWearingWasAsked();
        return _runner.TryGetWearer(item, out wearer);
    }

    /// <summary>Finds what somebody wears, such as for a bonus of matching pieces. What is in a set of weapons that was not chosen is among it,
    /// and <see cref="TryGetWearer"/> is false for that.</summary>
    /// <inheritdoc cref="FindHeld"/>
    public void FindWorn(EntityId holder, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.FindHeld(holder, found, onlyWorn: true);
    }

    /// <summary>What <see cref="ItemOptions.CanWear"/> says about an item in these slots.</summary>
    internal Refusal? CheckWear(EntityId wearer, EntityId item, SlotSet slots) => _runner.CheckWear(wearer, item, slots);

    /// <summary>Plans what has to move for somebody to wear something, for <see cref="MoveItems"/>. Whatever is in the way comes off and is
    /// carried. Nothing moves, so it also serves to show what would happen.</summary>
    /// <param name="wearer">Who is to wear it.</param>
    /// <param name="wanted">The items with their slots, such as from <see cref="EquipmentChange.TryFindFewest"/>.</param>
    /// <param name="moves">Gets the moves in place of what it has, those of the wanted items first. It stays empty if there is nothing to
    /// change.</param>
    /// <exception cref="ArgumentException">Two wanted items take the same slot, or an item is wanted twice.</exception>
    /// <exception cref="InvalidOperationException">One of them is not an item, or the rule has asked to move items in this call.
    /// </exception>
    public void PlanWear(EntityId wearer, ReadOnlySpan<ItemInSlots> wanted, List<ItemMove> moves)
    {
        ArgumentNullException.ThrowIfNull(moves);
        moves.Clear();
        List<EntityId> items = [];
        FindWorn(wearer, items);
        WornItem[] worn = [.. items.Select((item, index) => new WornItem(index, GetSlots(item)))];
        WornItem[] planned = new WornItem[wanted.Length];
        for (int index = 0; index < wanted.Length; index++)
        {
            (EntityId item, SlotSet slots) = wanted[index];
            int known = items.IndexOf(item);
            if (known < 0)
            {
                known = items.Count;
                items.Add(item);
            }
            planned[index] = new(known, slots);
            EntityId from = TryGetHolder(item, out EntityId holder) ? holder : default;
            if (from != wearer || GetSlots(item) != slots)
            {
                moves.Add(new(item, from, wearer) { Slots = slots });
            }
        }
        WornItem[] after = new WornItem[worn.Length + planned.Length];
        int count = EquipmentChange.Plan(worn, planned, after);
        int[] comesOff = new int[worn.Length];
        foreach (int index in comesOff.AsSpan(0, EquipmentChange.FindOnlyInFirst(worn, after.AsSpan(0, count), comesOff)))
        {
            if (!Array.Exists(planned, item => item.Item == index))
            {
                moves.Add(new(items[index], wearer, wearer));
            }
        }
    }

    internal SlotLayout? FindLayout(EntityId wearer) => _runner.FindLayout(wearer);

    internal Refusal? CheckFit(EntityId wearer, EntityId item, SlotSet slots) => _runner.CheckFit(wearer, item, slots);

    /// <summary>Whether items can be put into an entity or given to it, such as a bag or a person. A kind of item that lies in piles holds none.</summary>
    public bool CanHold(EntityId entity) => CanHold(entity, default);

    // What a volume wore would count for all who are inside, and nothing would tell them when it changes.
    internal bool CanHold(EntityId entity, SlotSet slots) =>
        _runner.MostInPile(entity) <= 1 && !IsRule(entity) && !IsWorld(entity) && !IsGroup(entity) && (slots.IsEmpty || !IsVolume(entity));
}

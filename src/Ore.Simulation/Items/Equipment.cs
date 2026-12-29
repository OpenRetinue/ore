// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Definitions;
using Ore.Simulation.Loot;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Items;

/// <summary>One of the ways that are tried to put an item on, see <see cref="Equipment.FindWaysToPutOn"/>.</summary>
/// <param name="Slots">The slots.</param>
/// <param name="Replaces">Whether what is worn there comes off. Otherwise the world refuses the item there.</param>
public readonly record struct WayToWear(SlotSet Slots, bool Replaces);

/// <summary>What somebody can wear and where, from <see cref="EquipmentRules.AddEquipment"/>. The window of an inventory asks it what would happen, and a move
/// with <see cref="ItemMove.Wear"/> does the same.</summary>
public sealed class Equipment
{
    private static readonly Refusal DoesNotFit = new("it cannot be worn there") { Kind = ItemRefusals.DoesNotFit };

    private readonly EntityDefinitions _entities;
    private readonly SlotNames _names;
    private readonly Lazy<int> _numbered;

    /// <param name="entities">What everything is made from.</param>
    /// <param name="names">The names of the slots.</param>
    /// <param name="numbered">Numbers the slots of all layouts in one order. Several threads check definitions at once, and the first to ask for a layout would number its slots first.</param>
    internal Equipment(EntityDefinitions entities, SlotNames names, Lazy<int> numbered) => (_entities, _names, _numbered) = (entities, names, numbered);

    /// <summary>The slots of somebody or of an item, or null if they wear nothing.</summary>
    public EquipmentLayout? LayoutOf(WorldView world, EntityId wearer)
    {
        ArgumentNullException.ThrowIfNull(world);
        return _entities.TryGet(world, wearer, out EntityDefinition? kind) ? kind.Equipment?.Definition : null;
    }

    /// <summary>The names of slots, such as those of <see cref="WorldView.GetSlots"/>.</summary>
    public IReadOnlyList<string> NamesOf(SlotSet slots) => _names.NamesOf(slots);

    /// <summary>The slots with these names.</summary>
    /// <exception cref="ArgumentException">No layout has a slot of this name.</exception>
    public SlotSet SlotsOf(params IEnumerable<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return SlotSet.Of([.. names.Select(name => _names.Find(name) ?? throw new ArgumentException($"There is no slot '{name}'.", nameof(names)))]);
    }

    /// <summary>
    /// Works out what moves when somebody puts an item on: the item, and everything that has to come off for it, which they carry then. Without a wish it goes
    /// by <see cref="EquipmentLayout.Fills"/> and takes the first way that <see cref="ItemOptions.CanWear"/> allows, in the order of <see cref="FindWaysToWear"/>. In
    /// exchange, the ways where the fewest come off go first within the set of weapons in use, and then within the others.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <param name="wearer">Who puts it on, or an item that it is set into.</param>
    /// <param name="item">The item, wherever it is.</param>
    /// <param name="moves">Gets the moves in place of what it held. It is empty if they wear it like that already.</param>
    /// <param name="wanted">The slots that the player chose, by name. For an item that takes several, one of them is enough. Null for no wish.</param>
    /// <returns>Null, or why it cannot be worn there. Whether they may wear it at all, as <see cref="ItemOptions.CanWear"/> says, is asked with the move.</returns>
    public Refusal? Plan(WorldView world, EntityId wearer, EntityId item, List<ItemMove> moves, params IReadOnlyList<string>? wanted)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(moves);
        moves.Clear();
        SlotSet wish = wanted is null ? default : SlotsOf(wanted);
        SlotSet[] ways = [.. FindWaysToWear(world, wearer, item).Where(way => (wish.Bits & ~way.Bits) == 0)];
        if (ways.Length == 0)
        {
            return DoesNotFit with { About = item };
        }
        List<EntityId> worn = [];
        world.FindWorn(wearer, worn);
        WornItem[] now = [.. worn.Select((one, index) => new WornItem(index, world.GetSlots(one)))];
        // What is asked for already stays where it is.
        int known = worn.IndexOf(item);
        if (known >= 0 && ways.Contains(now[known].Slots))
        {
            return null;
        }
        if (wish.IsEmpty)
        {
            WayToWear way = Choose(world, wearer, item, FindTries(world, wearer, item, ways, fewestFirst: true));
            PlanWay(world, wearer, item, way, moves);
            return null;
        }
        EquipmentChange.TryFindFewest(now, known < 0 ? worn.Count : known, ways, out SlotSet slots, out _);
        world.PlanWear(wearer, [new ItemInSlots(item, slots)], moves);
        return null;
    }

    /// <summary>The ways to put an item on that are tried in turn when nobody names a slot, as <see cref="EquipmentLayout.Fills"/> says. The first that the world allows
    /// is taken. Those in a set of weapons that is not in use come after the others. There is none if it does not fit.</summary>
    public IReadOnlyList<WayToWear> FindWaysToPutOn(WorldView world, EntityId wearer, EntityId item)
    {
        ArgumentNullException.ThrowIfNull(world);
        IReadOnlyList<SlotSet> ways = FindWaysToWear(world, wearer, item);
        return ways.Count == 0 ? [] : FindTries(world, wearer, item, ways, fewestFirst: false);
    }

    /// <summary>Works out what moves for one of the ways of <see cref="FindWaysToPutOn"/>.</summary>
    /// <param name="world">The world.</param>
    /// <param name="wearer">Who puts it on, or an item that it is set into.</param>
    /// <param name="item">The item, wherever it is.</param>
    /// <param name="way">The way.</param>
    /// <param name="moves">Gets the moves in place of what it held. It is empty if they wear it like that already.</param>
    public static void PlanWay(WorldView world, EntityId wearer, EntityId item, WayToWear way, List<ItemMove> moves)
    {
        ArgumentNullException.ThrowIfNull(world);
        world.PlanWear(wearer, [new ItemInSlots(item, way.Slots)], moves);
        if (!way.Replaces)
        {
            moves.RemoveAll(move => move.Item != item);
        }
    }

    private List<WayToWear> FindTries(WorldView world, EntityId wearer, EntityId item, IReadOnlyList<SlotSet> ways, bool fewestFirst)
    {
        SlotSet last = ways.LastOrDefault(way => IsInUse(world, wearer, way)) is { IsEmpty: false } inUse ? inUse : ways[^1];
        List<EntityId> worn = [];
        world.FindWorn(wearer, worn);
        worn.Remove(item);
        SlotSet[] taken = [.. worn.Select(world.GetSlots)];
        int CountInTheWay(SlotSet way) => taken.Count(way.Overlaps);
        List<WayToWear> free = [.. ways.Where(way => CountInTheWay(way) == 0).Select(static way => new WayToWear(way, Replaces: false))];
        switch (FindFill(world, wearer, item))
        {
            case EquipmentFill.First:
                return [new(ways[0], Replaces: true)];
            case EquipmentFill.Free:
                return free.Count > 0 ? free : [new(last, Replaces: false)];
            case EquipmentFill.FreeOrLast:
                return CountInTheWay(last) == 0 ? free : [.. free, new(last, Replaces: true)];
            default:
                IEnumerable<SlotSet> others = ways.Where(way => CountInTheWay(way) > 0);
                return [.. free, .. (fewestFirst ? others.OrderBy(way => IsInUse(world, wearer, way) ? 0 : 1).ThenBy(CountInTheWay) : others).Select(static way => new WayToWear(way, Replaces: true))];
        }
    }

    // An item that takes slots of several kinds goes by the first of them that the layout names.
    private EquipmentFill FindFill(WorldView world, EntityId wearer, EntityId item)
    {
        if (LayoutOf(world, wearer) is { Fills.Count: > 0 } layout && _entities.TryGet(world, item, out EntityDefinition? kind))
        {
            foreach (string what in kind.Takes.Keys)
            {
                if (layout.Fills.TryGetValue(layout.Slots.TryGetValue(what, out DefinitionId named) ? named.Value : what, out EquipmentFill fill))
                {
                    return fill;
                }
            }
        }
        return world.IsItem(wearer) ? EquipmentFill.Free : EquipmentFill.FreeOrFirst;
    }

    // The last one stays if all are refused, so that its reason is told.
    private static WayToWear Choose(WorldView world, EntityId wearer, EntityId item, List<WayToWear> tries)
    {
        foreach (WayToWear way in tries)
        {
            if (world.CheckWear(wearer, item, way.Slots) is null)
            {
                return way;
            }
        }
        return tries[^1];
    }

    private static bool IsInUse(WorldView world, EntityId wearer, SlotSet way) =>
        world.FindLayout(wearer)?.Sets is not { } sets || sets.IsInUse(way, Math.Min(world.GetChosenSet(wearer), sets.Sets.Length - 1));

    /// <summary>The ways to wear an item in a layout, whatever is worn already, in the order of the slots. There is none if it does not fit.</summary>
    public IReadOnlyList<SlotSet> FindWays(EquipmentLayout layout, EntityDefinition item)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(item);
        _ = _numbered.Value;
        return _names.Get(layout).FindWays(item.Takes);
    }

    /// <summary>The ways in which somebody can wear an item, whatever they wear already, in the order of the slots. Those in a set of weapons that is not in use
    /// come last. There is none if it does not fit.</summary>
    public IReadOnlyList<SlotSet> FindWaysToWear(WorldView world, EntityId wearer, EntityId item)
    {
        ArgumentNullException.ThrowIfNull(world);
        return [.. FindWays(world, wearer, item).OrderBy(way => IsInUse(world, wearer, way) ? 0 : 1)];
    }

    /// <summary>Whether content made something. What the game makes in code is held to no layout.</summary>
    internal bool IsOfContent(WorldView world, EntityId entity) => _entities.TryGet(world, entity, out EntityDefinition? _);

    internal IReadOnlyList<SlotSet> FindWays(WorldView world, EntityId wearer, EntityId item) =>
        LayoutOf(world, wearer) is { } layout && _entities.TryGet(world, item, out EntityDefinition? kind) ? FindWays(layout, kind) : [];
}

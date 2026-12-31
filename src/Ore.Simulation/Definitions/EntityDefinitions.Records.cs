// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Items;
using Ore.Simulation.Items.Modifiers;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Definitions;

public sealed partial class EntityDefinitions
{
    private readonly ConditionalWeakTable<EntityDefinition, NewEntity> _asNew = [];

    /// <summary>Takes down what lasts of something and of all that it holds and is not as new, to make it again later or in another world. What it holds without
    /// a definition is left out.</summary>
    /// <param name="world">The world.</param>
    /// <param name="thing">What was made from a definition, such as a hero, a chest or an item.</param>
    /// <param name="withAmounts">Whether its amounts last, such as its health. Those of what it holds always do.</param>
    /// <param name="asNew">What it was when it was new, if that was more than its definition says, such as in a level.</param>
    /// <exception cref="ArgumentException">It is gone, or was not made from a definition of the content.</exception>
    public ThingRecord TakeRecord(WorldView world, EntityId thing, bool withAmounts = true, NewEntity? asNew = null) =>
        TryTakeRecord(world, thing, out ThingRecord? record, withAmounts, asNew) ? record
            : new ThingRecord(DefinitionOf(world, thing).Id) { Name = world.TryGetName(thing, out DefinitionId name) ? name : null };

    /// <summary>Takes a record as <see cref="TakeRecord"/> does, if there is anything to say.</summary>
    /// <returns>Whether something of it is not as new. Its name does not count.</returns>
    /// <param name="world">The world.</param>
    /// <param name="thing">What was made from a definition, such as a hero, a chest or an item.</param>
    /// <param name="record">The record, or null if all of it is as new.</param>
    /// <param name="withAmounts">Whether its amounts last, such as its health. Those of what it holds always do.</param>
    /// <param name="asNew">What it was when it was new, if that was more than its definition says, such as in a level.</param>
    /// <inheritdoc cref="TakeRecord" path="/exception"/>
    public bool TryTakeRecord(WorldView world, EntityId thing, [NotNullWhen(true)] out ThingRecord? record, bool withAmounts = true, NewEntity? asNew = null)
    {
        EntityDefinition definition = DefinitionOf(world, thing);
        MadeItem? made = FindMade(world, thing);
        EntityRecord? changed = world.TakeRecord(thing, asNew ?? GetAsNew(definition, made), withAmounts);
        List<HeldRecord>? holds = HoldsAsNew(world, thing, definition) ? null : TakeHeld(world, thing);
        record = changed is null && made is null && holds is null ? null : new ThingRecord(definition.Id)
        {
            Name = world.TryGetName(thing, out DefinitionId name) ? name : null,
            Record = changed,
            Made = made,
            Holds = holds,
        };
        return record is not null;
    }

    private EntityDefinition DefinitionOf(WorldView world, EntityId thing)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.Exists(thing) && TryGet(world, thing, out EntityDefinition? definition) ? definition
            : throw new ArgumentException($"{thing} is gone or was not made from a definition.", nameof(thing));
    }

    private MadeItem? FindMade(WorldView world, EntityId thing) =>
        Modifiers is not null && ItemModifiers.TryGetMade(world, thing, out MadeItem? made) ? made : null;

    private NewEntity GetAsNew(EntityDefinition definition, MadeItem? made) =>
        made is null ? _asNew.GetValue(definition, one => MakeEntity(one, new NavigationPlace(default), 0, holds: false)) : Modifiers!.Make(this, definition, made);

    // What is drawn is never as new, or it would be drawn again, and neither is what has a place in a grid.
    private bool HoldsAsNew(WorldView world, EntityId holder, EntityDefinition definition)
    {
        if (world.FindParameters<HoldAtStart>(holder) is not null)
        {
            return true;
        }
        // Nearly nobody has the rule, and to list what waits makes garbage.
        if (world.FindParameters<HoldAgain>(holder) is not null && FindWaiting(world, holder).Any())
        {
            return false;
        }
        using RentedList<EntityId> held = new();
        world.FindHeld(holder, held.List);
        IReadOnlyList<SlotSet> slots = GetSlotsOfHolds(definition);
        if (held.List.Count != slots.Count)
        {
            return false;
        }
        for (int index = 0; index < slots.Count; index++)
        {
            EntityId item = held.List[index];
            HeldAtStart first = definition.Holds[index];
            if (first.Item is not { } what || !TryGet(world, item, out EntityDefinition? of) || of.Id != what.Id || world.GetCount(item) != first.Amount
                || world.GetSlots(item) != slots[index] || world.TryGetCell(item, out _) || world.TryGetName(item, out _) || FindMade(world, item) is not null
                || world.TakeRecord(item, WithCount(GetAsNew(of, made: null), holder, first.Amount)) is not null || !HoldsAsNew(world, item, of))
            {
                return false;
            }
        }
        return true;
    }

    private static NewEntity WithCount(NewEntity item, EntityId holder, int count) => count == 1 ? item : item with { Item = new NewItem(holder) { Count = count } };

    // What is worn comes first, since it can make room for the rest, and what has no cell last, or it would take that of another.
    private List<HeldRecord> TakeHeld(WorldView world, EntityId holder)
    {
        List<EntityId> held = [];
        world.FindHeld(holder, held);
        return [.. held.Where(item => TryGet(world, item, out EntityDefinition? _)).OrderBy(item => !world.GetSlots(item).IsEmpty ? 0 : world.TryGetCell(item, out _) ? 1 : 2).Select(item => TakeHeldItem(world, holder, item)),
            .. FindWaiting(world, holder)];
    }

    // What had no room when its holder was made again, and waits for ground beside them.
    private static IEnumerable<HeldRecord> FindWaiting(WorldView world, EntityId holder)
    {
        List<EntityId> rules = [];
        world.FindRules(holder, rules);
        return rules.Select(world.GetParameters).OfType<HoldAgain>().Where(static one => one.When == HoldAgainWhen.OnceSomewhere).SelectMany(static one => one.Held);
    }

    private HeldRecord TakeHeldItem(WorldView world, EntityId holder, EntityId item)
    {
        EntityDefinition definition = DefinitionOf(world, item);
        MadeItem? made = FindMade(world, item);
        return new HeldRecord(definition.Id)
        {
            Name = world.TryGetName(item, out DefinitionId name) ? name : null,
            Record = world.TakeRecord(item, WithCount(GetAsNew(definition, made), holder, world.GetCount(item))),
            Made = made,
            Holds = HoldsAsNew(world, item, definition) ? null : TakeHeld(world, item),
            Count = world.GetCount(item),
            Slots = world.GetSlotNames(item),
            Cell = world.TryGetCell(item, out GridCell cell) ? cell : null,
        };
    }

    /// <summary>Something as it was when its record was taken, with all that it held. An item that no longer fits where it was worn is carried, and what has no
    /// room lies beside whoever had it, or waits until they are somewhere if they are nowhere yet.</summary>
    /// <param name="record">The record.</param>
    /// <param name="place">Where it stands or lies, as in <see cref="Make(DefinitionId, NavigationPlace?, float)"/>.</param>
    /// <param name="facing">How it faces there.</param>
    /// <param name="secondsSince">As <see cref="NewEntity.SecondsSinceRecord"/>.</param>
    /// <exception cref="ArgumentException">There is no such definition any more, or it is a volume without a place.</exception>
    public NewEntity Make(ThingRecord record, NavigationPlace? place = null, float facing = 0, double secondsSince = 0)
    {
        ArgumentNullException.ThrowIfNull(record);
        EntityDefinition definition = Find(record.Definition) ?? throw new ArgumentException($"There is no entity definition '{record.Definition}'.", nameof(record));
        if (record.Made is not { } made || Modifiers is not { } modifiers)
        {
            return LayOver(Make(definition, place, facing), record, secondsSince);
        }
        NewEntity item = modifiers.Make(this, definition, made, place);
        return LayOver(item.Item is { } lies ? item with { Item = lies with { Facing = facing } } : item, record, secondsSince);
    }

    /// <summary>Where something would have to be made from its definition to be where it is now.</summary>
    internal static (Vector3 At, float Facing)? FindSpot(WorldView world, EntityId thing, EntityDefinition definition)
    {
        if (world.TryGetPlaceOnGround(thing, out NavigationPlace place) || world.TryGetGround(thing, out place))
        {
            return (place.Position, world.GetFacing(thing));
        }
        if (!world.IsVolume(thing) || definition.Volume is not { } own)
        {
            return null;
        }
        Volume volume = world.GetVolume(thing);
        float facing = volume.Shape.Facing - own.Shape.Facing;
        return (volume.Position - own.At(default, facing).Position, facing);
    }

    /// <summary>Gives a new entity what a record says, such as one that a level places.</summary>
    /// <param name="entity">The entity as it is when it is new.</param>
    /// <param name="record">The record.</param>
    /// <param name="secondsSince">As <see cref="NewEntity.SecondsSinceRecord"/>.</param>
    public static NewEntity LayOver(NewEntity entity, ThingRecord record, double secondsSince = 0)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(record);
        return entity with
        {
            Name = record.Name ?? entity.Name,
            // Also without a change it is made again, so that a pile may be as large as it was.
            Record = record.Record ?? new EntityRecord(),
            SecondsSinceRecord = secondsSince,
            Rules = record.Holds is not { } holds ? entity.Rules
                : [.. entity.Rules.Where(static rule => rule is not HoldAtStart), .. (ReadOnlySpan<RuleParameters>)(holds.Count > 0 ? [new HoldAgain(holds, secondsSince)] : [])],
        };
    }
}

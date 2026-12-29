// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Characters.Equipment;
using Ore.Content;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities.Bars;

/// <summary>The action bars of those who have an <see cref="ActionBar"/>: what is on each place, which one of a row is ready, and what it would do now. No rule of the
/// engine reads them. The game decides what a key or a click does with a place.</summary>
public sealed class ActionBars
{
    private readonly Abilities _abilities;
    private readonly ListKind<BarPlace> _state;
    private readonly ListKind<StoredPlace> _stored;

    internal ActionBars(Abilities abilities, ListKind<BarPlace> state, ListKind<StoredPlace> stored, DefinitionId attack)
    {
        (_abilities, _state, _stored, Attack) = (abilities, state, stored, attack);
        Put = new PutOnBarOperation(this, state);
        Ready = new ReadyOnBarOperation(this, state);
        Move = new MoveOnBarOperation(this, state);
        Store = new StoreReadyOperation(this, stored);
        Recall = new RecallReadyOperation(this, state);
        Settle = new SettleBarOperation(this, state);
    }

    /// <summary>The mark of the abilities that are an attack.</summary>
    public DefinitionId Attack { get; }

    /// <summary>Puts something on a place, moves it there or empties the place.</summary>
    public Operation<PutOnBar, PlacedOnBar> Put { get; }

    /// <summary>Makes a place ready, or none.</summary>
    public Operation<ReadyOnBar, BarReadied> Ready { get; }

    /// <summary>Moves what is on a place to another one, or changes the two.</summary>
    public Operation<MoveOnBar, MovedOnBar> Move { get; }

    /// <summary>Remembers the ready places of somebody under a number.</summary>
    public Operation<StoreReady, ReadyStored> Store { get; }

    /// <summary>Makes the ready places of a number ready again.</summary>
    public Operation<RecallReady, ReadyRecalled> Recall { get; }

    internal Operation<SettleBar, SettledBar> Settle { get; }

    /// <summary>The order of a player to use what is on a place, for <see cref="PlayerOrders"/>. A button that stays pressed uses it again.</summary>
    public OrderKind<BarOrder> UseOrder => field ??= new BarOrders(this, _abilities);

    /// <summary>How many places each row of somebody has, or nothing for whoever has no bar.</summary>
    public static IReadOnlyList<int> FindRows(WorldView world, EntityId user)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.Exists(user))
        {
            return [];
        }
        using RentedList<EntityId> uses = new();
        world.FindStack(user, ActionBarRule.Stack, uses.List);
        return uses.List.Count > 0 ? ((ActionBar)world.GetParameters(uses.List[0])).Rows : [];
    }

    /// <summary>What is on a place, or null if it is empty.</summary>
    public BarAction? Find(WorldView world, EntityId user, int row, int place)
    {
        ArgumentNullException.ThrowIfNull(world);
        using RentedList<BarPlace> places = new();
        Find(world, user, places.List);
        return IndexOf(places.List, row, place) is >= 0 and var index ? places.List[index].Action : null;
    }

    /// <summary>The place of a row that is ready, or null for none, which is what they hold in their hands. A place that has lost its item is not ready.</summary>
    public int? FindReady(WorldView world, EntityId user, int row)
    {
        ArgumentNullException.ThrowIfNull(world);
        using RentedList<BarPlace> places = new();
        Find(world, user, places.List);
        return ReadyOf(places.List, row) is { } ready && IsThere(world, user, places.List[IndexOf(places.List, row, ready)].Action) ? ready : null;
    }

    /// <summary>The place of a row that <see cref="Store"/> has remembered under a number.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Whose bar it is.</param>
    /// <param name="number">The number.</param>
    /// <param name="row">The row, from 0 on.</param>
    /// <param name="place">The place, or null for what they hold in their hands.</param>
    /// <returns>Whether anything is stored under the number.</returns>
    public bool TryGetStored(WorldView world, EntityId user, int number, int row, out int? place)
    {
        ArgumentNullException.ThrowIfNull(world);
        using RentedList<StoredPlace> stored = new();
        world.GetList(user, _stored, stored.List);
        foreach (StoredPlace one in stored.List)
        {
            if (one.Number == number && one.Row == row)
            {
                place = one.Place;
                return true;
            }
        }
        place = null;
        return false;
    }

    /// <summary>What a place would do now. It is asked anew each time, so what lies in a slot counts as it is.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Whose bar it is.</param>
    /// <param name="action">What is on the place.</param>
    public BarUse FindUse(WorldView world, EntityId user, BarAction action)
    {
        ArgumentNullException.ThrowIfNull(world);
        DefinitionId id = action.Id ?? default;
        switch (action.Kind)
        {
            case BarActionKind.Ability:
                return new(_abilities.Find(id), default, action.Set, default);
            case BarActionKind.Attack:
                return new(action.Set is { } set && world.GetChosenSet(user) != set ? FindAttackWithSet(world, user, set) : FindAttack(world, user), default, action.Set, default);
            case BarActionKind.Item:
                ItemSupply supply = _abilities.FindSupply(world, user, id);
                return new(supply.Next == default ? null : _abilities.FindUse(world, supply.Next)?.Ability.Definition, supply.Next, null, supply);
            default:
                EntityId item = FindInSlot(world, user, id.Value);
                return item == default ? default
                    : _abilities.FindUse(world, item) is { } use ? new(use.Ability.Definition, item, null, default)
                    : new(FindGiven(world, item), default, null, default);
        }
    }

    /// <summary>Why a place cannot be used now, or null, such as for a grey button. An ability that the user does not have at the moment, such as while its book is
    /// off, is refused with <c>abilities:not_known</c>, and an empty place or slot with <c>abilities:bar_empty</c>.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Whose bar it is.</param>
    /// <param name="action">What is on the place.</param>
    /// <param name="target">What it would be aimed at, or null to ask only about the user.</param>
    public Refusal? Check(WorldView world, EntityId user, BarAction action, AbilityTarget? target = null)
    {
        BarUse use = FindUse(world, user, action);
        return use.Ability is not { } ability ? Empty
            : use.Item != default ? _abilities.CheckItem(world, user, use.Item, target)
            : !Knows(world, user, ability.Id, use.Set) ? NotKnown
            : _abilities.Check(world, user, ability, target, set: use.Set);
    }

    /// <summary>Why nothing on a place can be used, whatever state its user is in, or null.</summary>
    internal Refusal? CheckThatItIsThere(WorldView world, EntityId user, BarAction action)
    {
        BarUse use = FindUse(world, user, action);
        return use.Ability is not { } ability ? Empty : use.Item == default && !Knows(world, user, ability.Id, use.Set) ? NotKnown : null;
    }

    /// <summary>Lets somebody use what is on a place, as <see cref="Abilities.Use(World, EntityId, AbilityDefinition, AbilityTarget, bool, int?)"/> and
    /// <see cref="Abilities.UseItem"/> do.</summary>
    /// <param name="world">The world, between two steps.</param>
    /// <param name="user">Whose bar it is.</param>
    /// <param name="action">What is on the place.</param>
    /// <param name="target">What it is aimed at.</param>
    /// <param name="isOnce">Whether it is used once, although its ability repeats.</param>
    /// <returns>Why they cannot, or null if the order is given.</returns>
    public Refusal? Use(World world, EntityId user, BarAction action, AbilityTarget target, bool isOnce = false)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (CheckThatItIsThere(world.View, user, action) is { } refusal)
        {
            return refusal;
        }
        BarUse use = FindUse(world.View, user, action);
        return use.Item != default ? _abilities.UseItem(world, user, use.Item, target, isOnce) : _abilities.Use(world, user, use.Ability!, target, isOnce, use.Set);
    }

    private static readonly Refusal Empty = new("nothing is there") { Kind = new("abilities:bar_empty") };
    private static readonly Refusal NotKnown = new("they do not have it at the moment") { Kind = new("abilities:not_known") };
    private static readonly Refusal NoBar = Refusal.Mistake("they have no such place");

    internal void Find(WorldView world, EntityId user, List<BarPlace> found) => world.GetList(user, _state, found);

    internal static int IndexOf(List<BarPlace> places, int row, int place)
    {
        for (int index = 0; index < places.Count; index++)
        {
            if (places[index].Row == row && places[index].Place == place)
            {
                return index;
            }
        }
        return -1;
    }

    internal static int IndexOf(List<BarPlace> places, int row, BarAction action)
    {
        for (int index = 0; index < places.Count; index++)
        {
            if (places[index].Row == row && places[index].Action.IsSame(action))
            {
                return index;
            }
        }
        return -1;
    }

    internal static int? ReadyOf(List<BarPlace> places, int row)
    {
        foreach (BarPlace place in places)
        {
            if (place.Row == row && place.IsReady)
            {
                return place.Place;
            }
        }
        return null;
    }

    internal static void SetReady(List<BarPlace> places, int row, int? ready)
    {
        for (int index = 0; index < places.Count; index++)
        {
            if (places[index].Row == row)
            {
                places[index] = places[index] with { IsReady = places[index].Place == ready };
            }
        }
    }

    internal static Refusal? CheckPlace(WorldView world, EntityId user, int row, int? place)
    {
        IReadOnlyList<int> rows = FindRows(world, user);
        return row >= 0 && row < rows.Count && place is null or >= 0 && (place ?? 0) < rows[row] ? null : NoBar;
    }

    internal static int? FindEmpty(WorldView world, EntityId user, int row, List<BarPlace> places)
    {
        int count = FindRows(world, user)[row];
        for (int place = 0; place < count; place++)
        {
            if (IndexOf(places, row, place) < 0)
            {
                return place;
            }
        }
        return null;
    }

    internal string? FindFault(BarAction action) =>
        action.Kind == BarActionKind.Attack ? null
        : action.Id is not { } id || id == default ? "it names nothing"
        : action.Kind == BarActionKind.Ability && _abilities.Find(id) is null ? $"no ability is '{id}'"
        : null;

    /// <summary>Whether what a place stands for is there. An ability stays, whether it can be used or not.</summary>
    internal bool IsThere(WorldView world, EntityId user, BarAction action) =>
        action is { Kind: BarActionKind.Slot, Id: { } slot } ? FindInSlot(world, user, slot.Value) != default
        : action is not { Kind: BarActionKind.Item, Id: { } kind } || _abilities.FindSupply(world, user, kind).Count > 0;

    /// <summary>Whether somebody could use what a place stands for but for what passes, such as a cooldown, a price or that they are down.</summary>
    internal bool CouldUse(WorldView world, EntityId user, BarAction action)
    {
        if (!IsThere(world, user, action))
        {
            return false;
        }
        // The rules that say what they have sleep then.
        if (world.IsAway(user) || _abilities.IsDead(world, user))
        {
            return true;
        }
        if (action.Set is { } set && world.GetChosenSet(user) != set)
        {
            return world.AsIf(With(user, set), (Bars: this, User: user, Action: action with { Set = null }), static (view, asked) => asked.Bars.CouldUse(view, asked.User, asked.Action));
        }
        BarUse use = FindUse(world, user, action);
        return use.Ability is { } ability && (use.Item != default || Knows(world, user, ability.Id, null)) && _abilities.CheckNeeds(world, user, ability, target: null) is null;
    }

    /// <summary>Whether somebody has an ability, also with a set of weapons that is not in hand.</summary>
    internal static bool HasLearned(WorldView world, EntityId user, DefinitionId ability)
    {
        if (Knows(world, user, ability, null))
        {
            return true;
        }
        List<int> sets = [];
        world.FindSets(user, sets);
        return sets.Exists(set => Knows(world, user, ability, set));
    }

    private static bool Knows(WorldView world, EntityId user, DefinitionId ability, int? set)
    {
        if (set is { } number && world.GetChosenSet(user) != number)
        {
            return world.AsIf(With(user, number), (user, ability), static (view, asked) => Knows(view, asked.user, asked.ability, null));
        }
        using RentedList<AbilityDefinition> known = new();
        Abilities.FindKnown(world, user, known.List);
        foreach (AbilityDefinition one in known.List)
        {
            if (one.Id == ability)
            {
                return true;
            }
        }
        return false;
    }

    private static AsIf With(EntityId user, int set) => new() { Sets = [new(user, set)] };

    private AbilityDefinition? FindAttackWithSet(WorldView world, EntityId user, int set) =>
        world.AsIf(With(user, set), (Bars: this, User: user), static (view, asked) => asked.Bars.FindAttack(view, asked.User));

    // That of the weapon before their own, such as a blow with bare hands.
    private AbilityDefinition? FindAttack(WorldView world, EntityId user)
    {
        using RentedList<KnownAbility> known = new();
        Abilities.FindKnown(world, user, known.List);
        AbilityDefinition? own = null;
        foreach (KnownAbility one in known.List)
        {
            if (!one.Ability.Marks.Contains(Attack))
            {
                continue;
            }
            if (one.Giver != user)
            {
                return one.Ability;
            }
            own ??= one.Ability;
        }
        return own;
    }

    private static AbilityDefinition? FindGiven(WorldView world, EntityId item)
    {
        using RentedList<EntityId> rules = new();
        world.FindRules(item, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (!world.IsOfItemSet(rule) && world.GetParameters(rule) is KnownAbilities { Abilities: [var first, ..] })
            {
                return first.Definition;
            }
        }
        return null;
    }

    // Their own slots come first, then those of what they wear.
    private static EntityId FindInSlot(WorldView world, EntityId user, string slot)
    {
        using RentedList<EntityId> wearers = new();
        using RentedList<EntityId> worn = new();
        wearers.List.Add(user);
        for (int index = 0; index < wearers.List.Count; index++)
        {
            EntityId wearer = wearers.List[index];
            world.FindWorn(wearer, worn.List);
            if (world.TryFindSlots(wearer, [slot], out SlotSet asked))
            {
                foreach (EntityId item in worn.List)
                {
                    if (world.GetSlots(item).Overlaps(asked))
                    {
                        return item;
                    }
                }
            }
            wearers.List.AddRange(worn.List);
        }
        return default;
    }
}

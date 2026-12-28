// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using System.Numerics;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Amounts;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Orders;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;
using Ore.Simulation.Statuses;
using Ore.Simulation.Things;

namespace Ore.Simulation.Abilities;

/// <summary>The abilities of a game, from <see cref="AbilityRules.AddAbilities(Setup.GameSetup, AbilityOptions)"/>: whether somebody can use one,
/// and using it.</summary>
public sealed partial class Abilities
{
    private static readonly Refusal OnlyAnEvent = new("only an event starts it") { Kind = AbilityReasons.OnlyReacts, IsMistake = true };
    private static readonly Refusal NotForPoint = new("it is not for a point") { Kind = AbilityReasons.WrongTarget };
    private static readonly Refusal ForTheDead = new("it is for the dead") { Kind = AbilityReasons.WrongTarget };
    internal static readonly Refusal TargetIsDead = new("the target is dead") { Kind = AbilityReasons.WrongTarget };
    private static readonly Refusal NotForThem = new("it is not for them") { Kind = AbilityReasons.WrongTarget };
    internal static readonly Refusal TooFar = new("the target is too far away") { Kind = AbilityReasons.TooFar };
    private static readonly Refusal NoRoom = new("there is no room for it") { Kind = AbilityReasons.NoRoom };
    private static readonly Refusal HoldsNobody = new("they hold nobody in the air") { Kind = new("ore:not-aloft") };
    internal static readonly Refusal NoSight = new("something is in between") { Kind = AbilityReasons.NoSight };

    private readonly AbilityOptions _options;
    private readonly FactNames _names;
    private readonly GameCommands _commands;
    private readonly Func<DefinitionId, AbilityDefinition?> _find;
    private readonly ConcurrentDictionary<DefinitionId, AbilityPlan> _plans = [];
    private readonly AbilityNumberValue _numbers = new();

    internal Abilities(AbilityOptions options, FactNames names, GameCommands commands, Func<DefinitionId, AbilityDefinition?> find)
    {
        (_options, _names, _commands, _find) = (options, names, commands, find);
        TakeEffect = new TakeEffectOperation(this);
        _returnUnused = new ReturnUnusedOperation(this);
        AttachmentPoints = new(options.Entities);
        Orders = new(this);
        Reactions = new(this);
    }

    internal UseOrders Orders { get; }

    internal AbilityReactions Reactions { get; }

    internal AttachmentPoints AttachmentPoints { get; }

    private readonly ReturnUnusedOperation _returnUnused;

    internal EffectTurnOperation WaitForTurn { get; } = new();

    internal TellOperation<AmountNoted> NoteAmount { get; } = new(static noted => noted.Who);

    internal Operation<TakeEffect, EffectTaken> TakeEffect { get; }

    internal AbilityStartedOperation TellStarted { get; set; } = null!;

    internal TellOperation<AbilityEnded> TellEnded { get; } = new(static told => told.User);

    internal DeathEffectOperation TellDeathEffect { get; } = new();

    internal TellAbilityCreatedOperation TellCreated { get; } = new();

    internal TellOperation<MayReact> TellMayReact { get; } = new(static told => told.User);

    internal AbilityOptions Options => _options;

    internal ContentWeapons Weapons { get; init; } = null!;

    /// <summary>What the game says somebody strikes with, or else what the content says.</summary>
    internal Func<WorldView, EntityId, int, WeaponBlow?> GetWeapon => field ??= _options.GetWeapon ?? Weapons.Get;

    /// <summary>The weapon of <see cref="GetWeapon"/> alone, without working out what it deals.</summary>
    internal Func<WorldView, EntityId, int, EntityId?> FindWeapon => field ??= _options.GetWeapon is null ? Weapons.Find : (world, user, index) => GetWeapon(world, user, index)?.Weapon;

    /// <summary>The roles that a formula of an ability reads. Its user is the source for names of two, such as <c>distance</c>.</summary>
    internal IReadOnlySet<string> RolesIn(Formula formula) => Names.RolesIn(formula, CombatRules.Source, AbilityPlan.User);

    /// <inheritdoc cref="RolesIn(Formula)"/>
    internal IReadOnlySet<string> RolesIn(Condition condition) => Names.RolesIn(condition, CombatRules.Source, AbilityPlan.User);

    /// <summary>The weapon after the one that struck last, for an ability that strikes with one after the other.</summary>
    internal int FindNextWeapon(WorldView world, EntityId user)
    {
        if (!world.TryGet(user, LastHandKind, out ulong last) || last == 0)
        {
            return 0;
        }
        for (int index = 0; index < SlotNames.Most && FindWeapon(world, user, index) is { } weapon; index++)
        {
            if (SlotsOf(world, weapon) == last)
            {
                return FindWeapon(world, user, index + 1) is null ? 0 : index + 1;
            }
        }
        return 0;
    }

    internal static ulong SlotsOf(WorldView world, EntityId weapon) => world.IsItem(weapon) ? world.GetSlots(weapon).Bits : 0;

    internal float GetWeaponNumber(FactScope scope, EntityId user, string name) =>
        Weapons.GetNumber(
            scope,
            (scope.About as AbilityDefinition ?? (scope.About as UseWithSwing)?.Ability) is { } ability ? PlanOf(ability).Weapons : StrikeWeapons.First,
            user, name, FindWeapon, _findNextWeapon ??= FindNextWeapon, (scope.About as UseWithSwing)?.Swing);

    /// <summary>What the times of a use are read about for which a swing was drawn, in place of the ability alone.</summary>
    private sealed record UseWithSwing(AbilityDefinition Ability, WeaponSwing Swing);

    /// <summary>Draws the swing of a use that begins, or gives null for an ability without a weapon or a weapon without swings.</summary>
    internal WeaponSwing? DrawSwing(WorldView world, RandomNumbers random, EntityId user, AbilityDefinition ability)
    {
        if (!Weapons.HasSwings || PlanOf(ability) is not { HasWeapon: true } plan)
        {
            return null;
        }
        return FindWeapon(world, user, plan.Weapons == StrikeWeapons.Alternate ? FindNextWeapon(world, user) : 0) is { } weapon ? Weapons.DrawSwing(world, random, user, weapon) : null;
    }

    private Func<WorldView, EntityId, int>? _findNextWeapon;

    /// <summary>Whether the game has the rule for what is given over time.</summary>
    internal Func<bool> CanGiveOverTime { get; init; } = static () => false;

    internal bool HasWeapons => _options.GetWeapon is not null || Weapons.HasAny;

    /// <summary>Those of the game and those of the content.</summary>
    internal IReadOnlyDictionary<string, Amount> Amounts =>
        field ??= _options.Amounts.Concat(GetAmounts()?.ByName ?? new Dictionary<string, Amount>())
            .DistinctBy(static one => one.Key, StringComparer.OrdinalIgnoreCase).ToDictionary(StringComparer.OrdinalIgnoreCase);

    internal Func<GameAmounts?> GetAmounts { get; init; } = static () => null;

    /// <summary>Whether the game has the rule that keeps them.</summary>
    internal Func<bool> HasCooldowns { get; init; } = static () => false;

    internal FactNames Names => _names;

    internal GameCommands Commands => _commands;

    /// <summary>The ability with an id, or null if there is none.</summary>
    public AbilityDefinition? Find(DefinitionId id) => _find(id);

    /// <summary>The order of a player to use an ability or an item, for <see cref="PlayerOrders"/>.</summary>
    public OrderKind<AbilityOrder> UseOrder => field ??= new AbilityOrders(this);

    /// <summary>The order of a player to use no ability again and again any more, for <see cref="PlayerOrders"/>.</summary>
    public OrderKind<StopAbilityOrder> StopRepeatingOrder => field ??= new StopAbilityOrders(this);

    /// <summary>Finds the abilities that somebody has from their own <see cref="KnownAbilities"/> and from those of what they wear, each once, in the
    /// order in which they were given.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Somebody.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public static void FindKnown(WorldView world, EntityId user, List<AbilityDefinition> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        using RentedList<(EntityId Rule, EntityId Owner, KnownAbilities Known)> rules = new();
        world.FindActing(user, rules.List);
        foreach ((_, _, KnownAbilities known) in rules.List)
        {
            for (int index = 0; index < known.Abilities.Count; index++)
            {
                AbilityDefinition ability = known.Abilities[index].Definition;
                if (!Contains(found, ability))
                {
                    found.Add(ability);
                }
            }
        }
    }

    private static bool Contains(List<AbilityDefinition> found, AbilityDefinition ability)
    {
        for (int index = 0; index < found.Count; index++)
        {
            if (found[index].Id == ability.Id)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Finds what somebody strikes with and what each does before it meets anybody, such as for a character page: the numbers of the weapon for who holds it, with
    /// what rules add before a target is known, as <see cref="Actors.Life.Release(WorldView, EntityId, EntityId, in BlowNumbers)"/> does. Whoever holds no weapon that strikes has
    /// what they are, such as a wolf its bite, with the default as the weapon.</summary>
    /// <remarks>What a single ability adds, the bonuses that count when a blow lands and what the target takes off are not in it.</remarks>
    /// <param name="world">Reads the state, also in <see cref="WorldView.AsIf{T}(AsIf, Func{WorldView, T})"/>.</param>
    /// <param name="user">Who would strike.</param>
    /// <param name="found">Gets them in place of what it has, the main hand first.</param>
    public void FindWeapons(WorldView world, EntityId user, List<WeaponBlow> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        for (int index = 0; index < SlotNames.Most && GetWeapon(world, user, index) is { } blow; index++)
        {
            found.Add(blow with { Numbers = _options.Life.Release(world, user, blow.Weapon, blow.Numbers) });
        }
    }

    /// <summary>Finds the abilities that somebody has, each with who or what gives it, such as to prefer the normal attack of the weapon in use to
    /// their own. Their own come first, then those of what they wear. One that several give is there for each.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Somebody.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    public static void FindKnown(WorldView world, EntityId user, List<KnownAbility> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        using RentedList<(EntityId Rule, EntityId Owner, KnownAbilities Known)> rules = new();
        world.FindActing(user, rules.List);
        foreach ((_, EntityId giver, KnownAbilities known) in rules.List)
        {
            for (int index = 0; index < known.Abilities.Count; index++)
            {
                found.Add(new KnownAbility(known.Abilities[index].Definition, giver));
            }
        }
    }

    /// <summary>The first rule from which somebody has an ability, and who or what has that: they themselves, or an item in use.</summary>
    internal static (EntityId Rule, EntityId Giver) FindWhoGives(WorldView world, EntityId user, AbilityDefinition ability)
    {
        using RentedList<(EntityId Rule, EntityId Owner, KnownAbilities Known)> rules = new();
        world.FindActing(user, rules.List);
        foreach ((EntityId rule, EntityId giver, KnownAbilities known) in rules.List)
        {
            if (known.Find(ability.Id) is not null)
            {
                return (rule, giver);
            }
        }
        return default;
    }

    /// <summary>Why somebody cannot use an ability now, or null, such as for a button, a click or a brain. The target may be too far away, since the
    /// user would go there. <see cref="AbilityReasons"/> has the kinds of reason.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who would use it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="target">What it would be aimed at, or null to ask only about the user.</param>
    /// <param name="by">The rule that would give the order, or the default for the game. What holds the user can leave the orders of some rules alone, such
    /// as a scene those that it gives.</param>
    /// <param name="set">The set of weapons that they would change to first, as <see cref="UseAbility.Set"/>, or null for the one in hand.</param>
    [NoAllocation]
    public Refusal? Check(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget? target = null, EntityId by = default, int? set = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        return set is { } number && HasToChangeSet(world, user, number)
            ? CheckSet(world, user, number) ?? CheckWithSet(world, user, ability, target, by, number)
            : CheckWith(world, user, ability, item: default, target, by);
    }

    // Only for another set than the one in hand.
    [IgnoreAllocation]
    private Refusal? CheckWithSet(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget? target, EntityId by, int set) =>
        world.AsIf(new AsIf { Sets = [new(user, set)] }, view => CheckWith(view, user, ability, item: default, target, by));

    /// <summary>Whether another set of weapons is in hand than an order asks for, or none since it is being changed.</summary>
    internal static bool HasToChangeSet(WorldView world, EntityId user, int set) => world.GetChosenSet(user) != set || world.TryGetSetSwitch(user, out _);

    /// <summary>Why somebody cannot change to a set, or null. A change that is under way is no reason, since an order ends it, and neither is a hold, which
    /// is for the order.</summary>
    internal static Refusal? CheckSet(WorldView world, EntityId user, int set) =>
        world.GetChosenSet(user) != set && world.Check(new ChooseSet(user, set)) is { Condition: null } why && why.Kind != ItemRefusals.SwitchingSet ? why : null;

    /// <summary>Why somebody cannot use an item now, or null, as <see cref="Check(WorldView, EntityId, AbilityDefinition, AbilityTarget?, EntityId, int?)"/> says it of its ability.
    /// <see cref="ItemRefusals"/> has the kinds of reason that are about the item.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who would use it.</param>
    /// <param name="item">The item, which the user has, or another of their group if <see cref="ItemOptions.CanTake"/> allows it.</param>
    /// <param name="target">What it would be aimed at, or null to ask only about the user.</param>
    /// <param name="by">The rule that would give the order, or the default for the game, as for an ability.</param>
    [NoAllocation]
    public Refusal? CheckItem(WorldView world, EntityId user, EntityId item, AbilityTarget? target = null, EntityId by = default)
    {
        ArgumentNullException.ThrowIfNull(world);
        return !world.Exists(item) ? ItemGone : FindUse(world, item) is { } use ? CheckWith(world, user, use.Ability.Definition, item, target, by) : HasNoUse;
    }

    internal Refusal? CheckThatItHasAUse(WorldView world, EntityId item) => !world.Exists(item) ? ItemGone : FindUse(world, item) is null ? HasNoUse : null;

    private static readonly Refusal ItemGone = new("the item is not there any more") { Kind = ItemRefusals.Gone };
    private static readonly Refusal ItemEmpty = new("nothing is left in the item") { Kind = ItemRefusals.Empty };
    private static readonly Refusal NothingMissing = new("it is not needed now") { Kind = ItemRefusals.NothingMissing };
    private static readonly Refusal NeedsItem = new("it can be used only with an item") { IsMistake = true };
    private static readonly Refusal HasNoUse = new("nobody can use the item for this") { IsMistake = true };

    /// <summary>What an item does when it is used, or null if it has no use.</summary>
    public ItemUse? FindUse(WorldView world, EntityId item) => _options.Entities.TryGet(world, item, out EntityDefinition? definition) ? definition.Use : null;

    internal bool StaysWhenEmpty(WorldView world, EntityId item) => FindUse(world, item) is { Stays: true };

    /// <summary>Why somebody cannot use an ability with an item, or null, also if it goes without one.</summary>
    internal Refusal? CheckItem(WorldView world, EntityId user, AbilityDefinition ability, EntityId item)
    {
        if (item == default)
        {
            return PlanOf(ability).ReadsItem ? NeedsItem : null;
        }
        if (!world.Exists(item))
        {
            return ItemGone;
        }
        if (FindUse(world, item) is not { } use || use.Ability.Id != ability.Id)
        {
            return HasNoUse;
        }
        EntityId owner = item;
        while (world.TryGetHolder(owner, out EntityId holder))
        {
            owner = holder;
        }
        return owner != user && (owner == item || !SharesWith(world, owner, user) || !world.LetsTake(item, user)) ? ItemGone
            : world.GetLeft(item) <= 0 ? ItemEmpty
            : null;
    }

    private static bool SharesWith(WorldView world, EntityId owner, EntityId user) =>
        GroupOf(world, user) is var group && group != default && group == GroupOf(world, owner) && !world.IsAway(owner);

    internal Refusal? CheckWith(WorldView world, EntityId user, AbilityDefinition ability, EntityId item, AbilityTarget? target, EntityId by)
    {
        using AbilityWeighing weighing = WeighTargets(world, user, ability, by);
        weighing.Item = item;
        return weighing.Check(target);
    }

    /// <summary>The refusal if an item would only give what nobody lacks, or null.</summary>
    internal Refusal? CheckMissing(WorldView world, EntityId user, AbilityDefinition ability, EntityId item, AbilityTarget? target)
    {
        AbilityPlan plan = PlanOf(ability);
        if (item == default || !plan.OnlyGives || FindUse(world, item) is not { } use)
        {
            return null;
        }
        // One for each world, since a screen may ask in every frame.
        ItemInUse offer = world.PerWorld<ItemInUse>();
        offer.Read(world, item, use);
        FactScope scope = RentScopeOf(world, user, target?.Who, ability);
        scope.Lent = offer;
        try
        {
            for (int index = 0; index < plan.Do.Count; index++)
            {
                if (plan.Do[index].Giving?.FindsMissing(scope, target is not null) == true)
                {
                    return null;
                }
            }
            return NothingMissing;
        }
        finally
        {
            scope.Return();
        }
    }

    // One for each use, which its effects share until they have landed.
    [IgnoreAllocation]
    internal ItemInUse? FindItemInUse(WorldView world, EntityId item)
    {
        if (item == default || FindUse(world, item) is not { } use)
        {
            return null;
        }
        ItemInUse found = new();
        found.Read(world, item, use);
        return found;
    }

    /// <summary>The item of an order, or the pile that it was poured into since.</summary>
    internal static EntityId ItemNow(WorldView world, EntityId item, WeakId poured) => world.TryResolve(poured, out EntityId pile) ? pile : item;

    /// <summary>Whether an item went into another one as a whole, and not only a part of it.</summary>
    internal static bool IsPoured(WorldView world, in ItemMoved moved) => moved.Became != moved.Item && !world.Exists(moved.Item);

    /// <summary>All that a button for an ability shows.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who would use it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="target">What it would be aimed at, or null to ask only about the user.</param>
    public AbilityStatus GetStatus(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget? target = null) => new(
        Check(world, user, ability, target),
        TryGetCooldown(world, user, ability, out CooldownLeft left) ? left : null,
        GetCosts(world, user, ability),
        TurnsOff(world, user, ability));

    /// <summary>As <see cref="GetStatus(WorldView, EntityId, AbilityDefinition, AbilityTarget?)"/>, for a button that is drawn every frame.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who would use it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="costs">Gets the costs in place of what it has. The answer reads them from here, so it holds until the list changes.</param>
    /// <param name="target">What it would be aimed at, or null to ask only about the user.</param>
    public AbilityStatus GetStatus(
        WorldView world, EntityId user, AbilityDefinition ability, List<(string Name, double Cost, AbilityHolder Of)> costs, AbilityTarget? target = null)
    {
        ArgumentNullException.ThrowIfNull(costs);
        costs.Clear();
        GetCosts(world, user, ability, costs);
        return new(
            Check(world, user, ability, target),
            TryGetCooldown(world, user, ability, out CooldownLeft left) ? left : null,
            costs,
            TurnsOff(world, user, ability));
    }

    /// <summary>Asks whether somebody can use an ability and what it is worth for many targets, which is cheaper than <see cref="Check"/> and
    /// <see cref="Weigh"/> for each.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who would use it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="by">As in <see cref="Check"/>.</param>
    public AbilityWeighing WeighTargets(WorldView world, EntityId user, AbilityDefinition ability, EntityId by = default)
    {
        if (world.PerWorld<FreeWeighings>().TryPop(out AbilityWeighing? free))
        {
            free.Reset(world, user, ability, by);
            return free;
        }
        return new(this, world, user, ability, by);
    }

    // Each world keeps its own, since two worlds of one setup may step on two threads.
    internal static void Return(WorldView world, AbilityWeighing weighing) => world.PerWorld<FreeWeighings>().Push(weighing);

    private sealed class FreeWeighings : Stack<AbilityWeighing>;

    /// <summary>What an ability is worth to a brain now, apart from whether it can be used, which <see cref="Check"/> says.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who would use it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="target">What it would be aimed at.</param>
    /// <param name="worth">What it is worth.</param>
    /// <returns>Why it is of no use, or null.</returns>
    [NoAllocation]
    public Refusal? Weigh(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget target, out AbilityWorth worth)
    {
        using AbilityWeighing weighing = WeighTargets(world, user, ability);
        return weighing.Weigh(target, out worth);
    }

    /// <summary>Whether somebody runs in with an ability, winds up for it, goes on with it or recovers from it.</summary>
    public static bool IsUnderWay(WorldView world, EntityId user)
    {
        ArgumentNullException.ThrowIfNull(world);
        return UseOrders.FindUnderWay(world, user) is not null;
    }

    /// <summary>Whether somebody is at an ability that goes on when its target dies: one that goes on after its effect, or winds up and can be for a
    /// point or for the dead. In the recovery nothing is left to go on with.</summary>
    [NoAllocation]
    public bool GoesOnWithoutTarget(WorldView world, EntityId user)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.TryFindRule(user, out EntityId rule, out AbilityAction? action) || !world.TryGetState(rule, out AbilityActionState state))
        {
            return false;
        }
        AbilityPlan plan = PlanOf(action.Ability.Definition);
        return state.Stage == AbilityStage.Lasts || (state.Stage == AbilityStage.WindUp && (plan.IsForPoint || plan.IsForTheDead));
    }

    /// <summary>The order to use an ability, for whoever attaches it themselves, such as a brain. All others take
    /// <see cref="Use(World, EntityId, AbilityDefinition, AbilityTarget, bool, int?)"/>.</summary>
    /// <param name="ability">The ability.</param>
    /// <param name="target">What it is aimed at.</param>
    /// <param name="isOnce">Whether it ends after one use, although the ability repeats.</param>
    /// <param name="item">The item that it is used with, or the default.</param>
    /// <param name="set">The set of weapons to change to first, or null for the one in hand.</param>
    public static UseAbility MakeOrder(AbilityDefinition ability, AbilityTarget target, bool isOnce = false, EntityId item = default, int? set = null) =>
        new(new(ability), target) { IsOnce = isOnce, Item = item, Set = set };

    /// <summary>Lets somebody use an item, as <see cref="Use(World, EntityId, AbilityDefinition, AbilityTarget, bool, int?)"/> does its ability. The item loses a use when the
    /// ability is paid for. An order that repeats ends when the item is used up.</summary>
    /// <param name="world">The world, between two steps.</param>
    /// <param name="user">Who uses it.</param>
    /// <param name="item">The item, as in <see cref="CheckItem(WorldView, EntityId, EntityId, AbilityTarget?, EntityId)"/>.</param>
    /// <param name="target">What it is aimed at.</param>
    /// <param name="isOnce">Whether it is used once, although its ability repeats.</param>
    /// <returns>Why they cannot, or null if the order is given.</returns>
    public Refusal? UseItem(World world, EntityId user, EntityId item, AbilityTarget target, bool isOnce = false)
    {
        ArgumentNullException.ThrowIfNull(world);
        return Orders.UseItem(world, user, item, target, isOnce);
    }

    /// <summary>Lets somebody use an ability. If one is under way, this one waits until it has ended, in place of another that waits already, or ends it if
    /// <see cref="AbilityDefinition.EndedBy"/> says so. Any other order ends.</summary>
    /// <remarks>An ability that repeats goes on until another order comes or <see cref="StopRepeating(World, EntityId)"/>, such as when a button is let go.
    /// </remarks>
    /// <param name="world">The world, between two steps.</param>
    /// <param name="user">Who uses it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="target">What it is aimed at.</param>
    /// <param name="isOnce">Whether it is used once, although it repeats, such as for a click.</param>
    /// <param name="set">The set of weapons to change to first, such as for a button of an ability of the other set, or null for the one in hand.</param>
    /// <returns>Why they cannot, or null if the order is given.</returns>
    public Refusal? Use(World world, EntityId user, AbilityDefinition ability, AbilityTarget target, bool isOnce = false, int? set = null)
    {
        ArgumentNullException.ThrowIfNull(world);
        return Orders.Use(world, user, ability, target, isOnce, set);
    }

    /// <summary>Lets somebody use no ability again and again any more, such as when a button is let go. The use that is under way is
    /// finished, and one that was ordered but has not begun still comes, once. This lands at once, as with <see cref="World.Land"/>, and so
    /// does whatever else waits.</summary>
    /// <param name="world">The world, between two steps.</param>
    /// <param name="user">Who uses it.</param>
    public void StopRepeating(World world, EntityId user)
    {
        ArgumentNullException.ThrowIfNull(world);
        Orders.StopRepeating(world, user);
    }

    /// <summary>Lets somebody use no ability again and again any more, as <see cref="StopRepeating(World, EntityId)"/> does, such as when they have
    /// another weapon. It is only asked for here and lands after this call, and an order that is asked for in the same call is not among them.</summary>
    /// <param name="rule">The rule that asks for it.</param>
    /// <param name="user">Who uses it.</param>
    public void StopRepeating(RuleContext rule, EntityId user) => Orders.StopRepeating(rule, user);

    /// <summary>Lets go of a use that a rule has ordered and that has come to its wind-up, such as a brain that ends or gives way to another. It goes on to its end, with its
    /// cost, its cooldown and its recovery. One that repeats ends after the present use, and one whose target is out of reach at the effect is not tried again. Nothing
    /// changes for one that was let go already. If another rule attached the order, all this holds too, but that one still hears of its end, and the use ends with it unless it lets go as well.</summary>
    /// <param name="rule">The rule that lets go. It can be in its reaction to <see cref="Ended"/>.</param>
    /// <param name="order">The order, as <see cref="MakeOrder"/> makes it.</param>
    /// <returns>Whether it goes on. If not, such as on the way to the target, nothing has changed.</returns>
    public bool LetGo(RuleContext rule, EntityId order) => Orders.LetGo(rule, order);

    /// <summary>Whether an order is a use that <see cref="LetGo"/> has let go of. A brain leaves it alone until it is over.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="order">The order.</param>
    [NoAllocation]
    public bool IsLetGo(WorldView world, EntityId order)
    {
        ArgumentNullException.ThrowIfNull(world);
        return Orders.IsLetGo(world, order);
    }

    /// <summary>Lets somebody use an ability once in place of the next use of one that repeats, such as a strike on the next swing. That use is made on the target of the
    /// order that repeats, which then goes on. Until the ability can be used there it waits, also for an order that comes later. This lands at once, as with
    /// <see cref="World.Land"/>, and so does whatever else waits.</summary>
    /// <remarks>What it costs, its cooldown and its needs are asked only at that use. It takes the place of another one that waits, and stays when its user goes down or
    /// dies.</remarks>
    /// <param name="world">The world, between two steps.</param>
    /// <param name="user">Who uses it.</param>
    /// <param name="ability">The ability that is used instead.</param>
    /// <param name="of">The marks of which the ability that repeats needs one, or null for all.</param>
    /// <param name="onlyOrdered">Whether it replaces only a use that no rule has ordered: one of a player, and none of a brain or a scene.</param>
    /// <returns>Why it can take the place of none, such as an immediate one or one that waits already, or null.</returns>
    public Refusal? ReplaceNextUse(World world, EntityId user, AbilityDefinition ability, IReadOnlyList<DefinitionId>? of = null, bool onlyOrdered = false)
    {
        ArgumentNullException.ThrowIfNull(world);
        return Orders.ReplaceNextUse(world, user, ability, of, onlyOrdered);
    }

    /// <summary>What waits to take the place of the next use of an ability that repeats, see <see cref="ReplaceNextUse"/>, or null.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who would use it.</param>
    public static ReplacesNextUse? FindNextUse(WorldView world, EntityId user)
    {
        ArgumentNullException.ThrowIfNull(world);
        return UseOrders.FindNextUse(world, user, out _);
    }

    /// <summary>Takes back what <see cref="ReplaceNextUse"/> has laid, if it still waits. A use that has begun with it is finished. This lands at once, as with
    /// <see cref="World.Land"/>, and so does whatever else waits.</summary>
    /// <param name="world">The world, between two steps.</param>
    /// <param name="user">Who would use it.</param>
    public static void TakeBackNextUse(World world, EntityId user)
    {
        ArgumentNullException.ThrowIfNull(world);
        UseOrders.TakeBackNextUse(world, user);
    }

    /// <summary>Takes back what <see cref="ReplaceNextUse"/> has laid, as <see cref="TakeBackNextUse(World, EntityId)"/> does, such as when somebody goes down.</summary>
    /// <param name="rule">The rule that takes it back.</param>
    /// <param name="user">Who would use it.</param>
    public static void TakeBackNextUse(RuleContext rule, EntityId user) => UseOrders.TakeBackNextUse(rule, user);

    /// <summary>Lets somebody use an ability, as <see cref="Use(World, EntityId, AbilityDefinition, AbilityTarget, bool, int?)"/> does.</summary>
    /// <param name="rule">The rule that gives the order.</param>
    /// <param name="user">Who uses it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="target">What it is aimed at.</param>
    /// <param name="order">The order.</param>
    /// <param name="isOnce">Whether it is used once, although it repeats.</param>
    public Request<AttachOutcome> Use(
        RuleContext rule, EntityId user, AbilityDefinition ability, AbilityTarget target, out EntityId order, bool isOnce = false) =>
        rule.Attach(Orders.Place(rule.World, user, MakeOrder(ability, target, isOnce)), out order);

    /// <summary>A number of an ability with what rules change in it. It is never below 0, and for a cost and a cooldown not below
    /// <see cref="AbilityOptions.LeastShare"/>.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who uses it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="what">Which number: one of <see cref="AbilityNumbers"/>, or one of the game.</param>
    /// <param name="start">The number without any change.</param>
    public double GetNumber(WorldView world, EntityId user, AbilityDefinition ability, DefinitionId what, double start)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ability);
        bool hasLeast = what == AbilityNumbers.Cost || what == AbilityNumbers.Cooldown;
        return Math.Max(hasLeast ? Math.Max(0, start * _options.LeastShare) : 0, world.Get(_numbers, new AbilityNumber(user, ability, what, start)));
    }

    /// <summary>For how many seconds an ability cools down for somebody after a use, or null for one without a cooldown.</summary>
    public float? GetCooldown(WorldView world, EntityId user, AbilityDefinition ability)
    {
        ArgumentNullException.ThrowIfNull(ability);
        return ability.Cooldown is { } cooldown ? Ask(world, user, ability, AbilityNumbers.Cooldown, cooldown.Seconds) : null;
    }

    /// <summary>How long a use would take that begins now, with what rules change in it, but without the swing that is drawn only then. None of it is below 0.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who uses it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="target">Whom it is aimed at, or the default for a point or for nobody yet. A time that reads the target is 0 then.</param>
    public AbilityTimes GetTimes(WorldView world, EntityId user, AbilityDefinition ability, EntityId target = default)
    {
        AbilityTimes own = GetTimes(world, user, ability, target, null);
        return own with { Lasts = GetLasting(world, user, ability, own.Lasts) };
    }

    internal AbilityTimes GetTimes(WorldView world, EntityId user, AbilityDefinition ability, EntityId target, WeaponSwing? swing)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ability);
        object? about = swing is null ? null : new UseWithSwing(ability, swing);
        return new(
            (float)GetNumber(world, user, ability, AbilityNumbers.WindUp, Measure(ability.WindUp)),
            Measure(ability.Lasts),
            (float)GetNumber(world, user, ability, AbilityNumbers.Recovery, Measure(ability.Recovery)));

        float Measure(Formula? formula)
        {
            if (formula is null)
            {
                return 0;
            }
            if (TryGetConstant(formula, out float seconds))
            {
                return seconds;
            }
            FactScope scope = RentScopeOf(world, user, target, ability);
            scope.About = about ?? ability;
            try
            {
                float value = scope.Has(AbilityPlan.Target) || !RolesIn(formula).Contains(AbilityPlan.Target) ? formula.Evaluate(scope) : 0;
                return float.IsFinite(value) ? Math.Max(0, value) : throw new InvalidOperationException($"'{formula}' of the ability '{ability.Id}' is {value}, which is no time.");
            }
            finally
            {
                scope.Return();
            }
        }
    }

    /// <summary>How fast somebody walks to use an ability, in metres per second, as the game says.</summary>
    public float GetSpeed(WorldView world, EntityId user) => _options.GetSpeed(world, user);

    /// <summary>How far away a target may be for somebody, from body to body in metres, or null for an ability without a range.</summary>
    public float? GetRange(WorldView world, EntityId user, AbilityDefinition ability)
    {
        ArgumentNullException.ThrowIfNull(ability);
        return ability.Range is { } range ? Ask(world, user, ability, AbilityNumbers.Range, range.Most) : null;
    }

    /// <summary>How far the area of an ability reaches for somebody, in metres, such as for a circle at the pointer, or null for one without an area.
    /// It is the first area that the ability has, at the effect or where its shot ends. <see cref="AbilityArea.Around"/> and <see cref="AbilityArea.Angle"/> say where it lies. Of a lane it is
    /// the length.</summary>
    public float? GetAreaRadius(WorldView world, EntityId user, AbilityDefinition ability)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ability);
        return PlanOf(ability).Area?.GetSize(world, user).Reach;
    }

    /// <summary>What an ability costs somebody or their group, by the names of the amounts.</summary>
    public IReadOnlyList<(string Name, double Cost, AbilityHolder Of)> GetCosts(WorldView world, EntityId user, AbilityDefinition ability)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ability);
        return TurnsOff(world, user, ability) ? [] : FindCosts(world, user, ability);
    }

    /// <summary>Adds what an ability costs to a list, as <see cref="GetCosts(WorldView, EntityId, AbilityDefinition)"/> says, such as
    /// for a button that is drawn every frame.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who would use it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="costs">Where the costs go.</param>
    [NoAllocation]
    public void GetCosts(WorldView world, EntityId user, AbilityDefinition ability, List<(string Name, double Cost, AbilityHolder Of)> costs)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ability);
        ArgumentNullException.ThrowIfNull(costs);
        if (!TurnsOff(world, user, ability))
        {
            AddCosts(world, user, ability, costs);
        }
    }

    internal IReadOnlyList<(string Name, double Cost, AbilityHolder Of)> FindCosts(WorldView world, EntityId user, AbilityDefinition ability)
    {
        if (ability.Costs.Count == 0 && ability.Spends.Count == 0)
        {
            return [];
        }
        List<(string Name, double Cost, AbilityHolder Of)> costs = new(ability.Costs.Count + ability.Spends.Count);
        AddCosts(world, user, ability, costs);
        return costs;
    }

    private void AddCosts(WorldView world, EntityId user, AbilityDefinition ability, List<(string Name, double Cost, AbilityHolder Of)> costs)
    {
        foreach ((string name, AbilityCost cost) in PlanOf(ability).Costs)
        {
            costs.Add((name, Ask(world, user, ability, AbilityNumbers.Cost, cost.Amount), cost.Of));
        }
        for (int index = 0; index < ability.Spends.Count; index++)
        {
            string name = ability.Spends[index];
            costs.Add((name, world.GetMaximum(user, Amounts[name]), AbilityHolder.User));
        }
    }

    // One with a count of 0 or less takes nothing.
    private void AddTakes(WorldView world, EntityId user, AbilityDefinition ability, List<ItemTake> takes)
    {
        for (int index = 0; index < ability.Takes.Count; index++)
        {
            ItemTake take = ability.Takes[index].For(world, user, Evaluate(ability.Takes[index].Count, world, user, ability));
            if (take.Count > 0)
            {
                takes.Add(take);
            }
        }
    }

    internal IReadOnlyList<ItemTaken> FindTaken(WorldView world, EntityId user, AbilityDefinition ability)
    {
        if (ability.Takes.Count == 0)
        {
            return [];
        }
        List<ItemTaken> taken = new(ability.Takes.Count);
        PlanTakes(world, user, ability, saysWhy: false, taken);
        return taken;
    }

    // Adds the items that an ability uses up now, or returns why it cannot.
    private Refusal? PlanTakes(WorldView world, EntityId user, AbilityDefinition ability, bool saysWhy, List<ItemTaken> plan)
    {
        if (ability.Takes.Count == 0)
        {
            return null;
        }
        using RentedList<ItemTake> takes = new();
        AddTakes(world, user, ability, takes.List);
        return world.PlanTake(takes.List, user, plan, saysWhy);
    }

    private Refusal? CheckTakes(WorldView world, EntityId user, AbilityDefinition ability, bool saysWhy)
    {
        using RentedList<ItemTaken> plan = new();
        return PlanTakes(world, user, ability, saysWhy, plan.List);
    }

    /// <summary>The group of somebody, or the default.</summary>
    internal static EntityId GroupOf(WorldView world, EntityId user) => world.TryGetGroup(user, out EntityId group) ? group : default;

    /// <summary>Finds out which use of an ability a shot, a created entity, or the means of a blow after a death, of an area with a speed or of a chain comes from, such as for a rule by which fire harms more.</summary>
    [NoAllocation]
    public static bool TryGetOrigin(WorldView world, EntityId entity, out AbilityOrigin origin)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (world.TryGetKind(MadeByName, out StateKind? kind) && kind is StateKind<MadeByAbility> madeBy && world.TryGet(entity, madeBy, out MadeByAbility by))
        {
            origin = new(by.Ability, world.TryResolve(by.User, out EntityId user) ? user : default, by.IsReaction);
            return true;
        }
        using RentedList<EntityId> rules = new();
        world.FindRules(entity, rules.List);
        foreach (EntityId rule in rules.List)
        {
            switch (world.GetParameters(rule))
            {
                case AbilityShot shot:
                    EntityId shooter = world.TryGetProjectile(entity, out Projectile flying) ? flying.Shooter : shot.User;
                    bool isOfUser = shooter == shot.User;
                    origin = new(shot.Ability.Id, shooter, shot.IsReaction) { Source = isOfUser ? shot.MadeBy ?? shooter : shooter, Weapon = isOfUser ? shot.Weapon : default };
                    return true;
                case IContinuesUse { Kept: var kept }:
                    origin = new(kept.Ability.Id, kept.User, kept.IsReaction) { Source = kept.MadeBy ?? kept.User, Weapon = kept.Weapon };
                    return true;
                case AbilityMade made:
                    origin = new(made.Ability, made.User, made.IsReaction);
                    return true;
            }
        }
        origin = default;
        return false;
    }

    /// <summary>Whether an ability has created somebody, also after their death.</summary>
    internal static bool IsMade(WorldView world, EntityId who) =>
        world.TryGetKind(MadeByName, out StateKind? kind) && kind is StateKind<MadeByAbility> madeBy && world.TryGet(who, madeBy, out _);

    /// <summary>Finds all that abilities have created, the one that was created first before the others.</summary>
    internal static void FindMade(WorldView world, List<EntityId> found)
    {
        found.Clear();
        if (world.TryGetKind(MadeByName, out StateKind? kind))
        {
            world.FindWith(kind, found);
        }
    }

    /// <summary>Finds what uses of abilities have in the world apart from bodies: shots in flight, effects still to come, areas and signs. It looks through every rule in the world, so it is not
    /// for each step.</summary>
    /// <param name="world">The world.</param>
    /// <param name="found">Gets each once with where it is or will have its effect, in place of what it has. Nothing that is away is among them.</param>
    public static void FindUnderWay(WorldView world, List<(EntityId What, Vector3 At)> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        using RentedList<EntityId> all = new();
        FindMade(world, all.List);
        foreach (EntityId made in all.List)
        {
            if (world.IsVolume(made))
            {
                Add(made, null);
            }
        }
        world.FindRules<RuleParameters>(all.List);
        foreach (EntityId rule in all.List)
        {
            RuleParameters parameters = world.GetParameters(rule);
            if (parameters is AbilityShot or IContinuesUse)
            {
                Add(world.GetOwner(rule), parameters is DelayedEffects delayed ? delayed.At : (parameters as IContinuesUse)?.Origin);
            }
        }

        void Add(EntityId what, Vector3? origin)
        {
            if (world.Exists(what) && !world.IsAway(what) && !world.IsRule(what) && (world.IsVolume(what) || world.TryGetProjectile(what, out _) || !world.TryGetPlace(what, out _)) && !found.Exists(one => one.What == what))
            {
                found.Add((what, world.TryGetProjectile(what, out Projectile flying) ? flying.Position
                    : world.TryGetPosition(what, out Vector3 position) ? position
                    : origin ?? (TryGetOrigin(world, what, out AbilityOrigin by) && world.TryGetPosition(by.User, out Vector3 user) ? user : default)));
            }
        }
    }

    /// <summary>Finds who created something with an ability, or the default.</summary>
    internal static EntityId FindMaker(WorldView world, EntityId made) => TryGetOrigin(world, made, out AbilityOrigin origin) ? origin.User : default;

    /// <summary>Whose deed it is with <see cref="AbilitySource.Maker"/> what somebody does with an ability, or the default for one who created them and is gone.</summary>
    internal static EntityId FindMaker(WorldView world, EntityId user, AbilityDefinition ability)
    {
        EntityId maker = world.Exists(user) ? FindWhoGave(world, user, ability) : user;
        while (TryGetOrigin(world, maker, out AbilityOrigin origin))
        {
            maker = origin.User;
        }
        return maker;
    }

    /// <summary>The maker for an ability with <see cref="AbilitySource.Maker"/>, and otherwise null.</summary>
    internal static EntityId? SeenBy(WorldView world, EntityId user, AbilityDefinition ability) =>
        ability.Source == AbilitySource.Maker ? FindMaker(world, user, ability) : null;

    private static EntityId FindWhoGave(WorldView world, EntityId user, AbilityDefinition ability)
    {
        using RentedList<EntityId> rules = new();
        world.FindRules(user, rules.List);
        foreach (EntityId rule in rules.List)
        {
            if (world.GetParameters(rule) is KnownAbilities known && known.Find(ability.Id) is not null)
            {
                EntityId source = world.GetSource(rule);
                return source != default && IsGiven(world, rules.List, rule, source) ? source : user;
            }
        }
        return user;
    }

    // What a spawner or a level creates has the spawner or the thing as the source of its own rules, which gave it nothing.
    private static bool IsGiven(WorldView world, List<EntityId> rules, EntityId rule, EntityId source)
    {
        if (world.GetAbility(rule) != default)
        {
            return true;
        }
        foreach (EntityId other in rules)
        {
            if (world.GetParameters(other) is ActiveStatus && world.GetSource(other) == source)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Finds who in a group has created something, also through others who were created, or the default.</summary>
    internal static EntityId FindMakerInGroup(WorldView world, EntityId made, out EntityId group)
    {
        group = default;
        EntityId by = FindMaker(world, made);
        while (by != default && !world.TryGetGroup(by, out group))
        {
            by = FindMaker(world, by);
        }
        return by;
    }

    /// <summary>Finds what somebody does with an ability now, if anything.</summary>
    [NoAllocation]
    public static bool TryGetProgress(WorldView world, EntityId who, out AbilityProgress progress)
    {
        ArgumentNullException.ThrowIfNull(world);
        if (!world.TryFindRule(who, out EntityId rule, out AbilityInUse? use) || !world.TryGetState(rule, out AbilityActionState state))
        {
            progress = default;
            return false;
        }
        (AbilityActionTimer timer, float seconds) = state.Stage switch
        {
            AbilityStage.WindUp => (AbilityActionTimer.Effect, use.WindUp),
            AbilityStage.Lasts => (AbilityActionTimer.Over, Math.Max(use.Lasts, state.Shots.GetSeconds())),
            _ => (AbilityActionTimer.Done, use.Recovery),
        };
        progress = new(use.Ability.Id, state.Stage, (float)(world.GetSecondsOfTimer(rule, timer) ?? 0), seconds) { WindUp = use.WindUp, Lasts = use.Lasts, Recovery = use.Recovery, Swing = use.Swing };
        return true;
    }

    /// <summary>How many abilities somebody has begun, the one under way included, such as for a body that shows its blows in turns. It is forgotten when its region is left.</summary>
    public int CountBegun(WorldView world, EntityId who)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.TryGet(who, Begun, out int count) ? count : 0;
    }

    /// <summary>How many of what an ability leaves behind somebody has out, such as for a button of a toggle that is on.</summary>
    public static int CountLeft(WorldView world, EntityId user, AbilityDefinition ability)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ability);
        if (ability.Leaves is null)
        {
            return 0;
        }
        using RentedList<EntityId> rules = new();
        world.FindRules(user, rules.List);
        int count = 0;
        foreach (EntityId rule in rules.List)
        {
            if (world.GetParameters(rule) is LeftBehind other && other.Ability.Id == ability.Id)
            {
                count++;
            }
        }
        return count;
    }

    /// <summary>How long somebody has to wait for an ability, if they do: the longest of its cooldowns, those of their group included.</summary>
    public static bool TryGetCooldown(WorldView world, EntityId user, AbilityDefinition ability, out CooldownLeft left)
    {
        ArgumentNullException.ThrowIfNull(ability);
        left = default;
        if (ability.Cooldown is not { } shared)
        {
            return false;
        }
        EntityId group = shared.Of == AbilityHolder.Group ? GroupOf(world, user) : default;
        for (int index = 0; index <= shared.Shared.Count; index++)
        {
            DefinitionId name = NameOfCooldown(ability, index);
            if (Cooldowns.TryGet(world, user, name, out CooldownLeft own) && own.Seconds > left.Seconds)
            {
                left = own;
            }
            if (group != default && Cooldowns.TryGet(world, group, name, out CooldownLeft common) && common.Seconds > left.Seconds)
            {
                left = common;
            }
        }
        return left.Seconds > 0;
    }

    /// <summary>Who made an entity with which ability. Unlike <see cref="AbilityMade"/>, it stays after a death.</summary>
    internal StateKind<MadeByAbility> MadeBy { get; private set; } = null!;

    internal StateKind<ulong> LastHandKind { get; private set; } = null!;

    internal StateKind<int> Begun { get; set; } = null!;

    internal TellStrikeRefusedOperation TellStrikeRefused { get; } = new();

    internal LastHandOperation RememberHand { get; private set; } = null!;

    private const string MadeByName = "abilities:made-by";

    internal void AddTo(RuleSchemaBuilder rules, AbilityStartedOperation started, TellOperation<AbilityEnded> ended, TellOperation<AbilityMissed> missed, TellOperation<AbilityRefused> refused)
    {
        MadeBy = rules.States.AddState(MadeByName, 1, AbilityForms.Default.MadeByAbility);
        rules.AddOperation("abilities:take-effect", TakeEffect);
        rules.AddOperation("abilities:may-react", TellMayReact);
        rules.AddOperation("abilities:tell-created", TellCreated);
        rules.AddOperation("abilities:wait-for-turn", WaitForTurn);
        rules.AddOperation("abilities:note-amount", NoteAmount);
        rules.AddOperation("abilities:return-unused", _returnUnused);
        LastHandKind = rules.AddSlotState("ore:last-hand");
        RememberHand = new(LastHandKind);
        rules.AddOperation("abilities:last-hand", RememberHand);
        rules.AddOperation(TellStrikeRefusedOperation.Name, TellStrikeRefused);
        Orders.AddTo(rules);
        rules.AddRule("abilities:shot", 2, new AbilityShotRule(this));
        rules.AddRule("abilities:shot-reaction", 2, new ShotReactionRule(this));
        rules.AddRule(DeflectsRule.Name, 1, new DeflectsRule(this), AbilityForms.Default.DeflectsState);
        rules.AddRule(GuardedRule.Name, 1, new GuardedRule(this), AbilityForms.Default.GuardedState);
        rules.AddOperation("abilities:tell-death-effect", TellDeathEffect);
        rules.AddRule("abilities:death-effect", 2, new DeathEffectRule(this));
        PassEdgeOperation passEdge = new(rules.States.AddList("abilities:passed", 1, AbilityForms.Default.WeakId));
        rules.AddOperation("abilities:pass-edge", passEdge);
        rules.AddRule("abilities:spreading-area", 2, new SpreadingAreaRule(this, passEdge));
        ChainSetOffOperation setOff = new(rules.States.AddList("abilities:chained", 1, AbilityForms.Default.WeakId));
        ChainArrivedOperation arrived = new();
        rules.AddOperation("abilities:chain-set-off", setOff);
        rules.AddOperation("abilities:chain-arrived", arrived);
        rules.AddRule("abilities:chain", 2, new ChainRule(this, setOff, arrived), AbilityForms.Default.ChainState);
        rules.AddRule("abilities:delayed", 2, new DelayedRule(this), AbilityForms.Default.DelayState);
        rules.AddOperation("abilities:tell-telegraphed", TellTelegraphed);
        rules.AddOperation("abilities:tell-telegraph-appeared", TellAppeared);
        rules.AddOperation("abilities:tell-blow-aimed", TellBlowAimed);
        rules.AddRule("abilities:telegraphed", 1, new TelegraphedRule(this), AbilityForms.Default.TelegraphState);
        rules.AddRule("abilities:made", 1, new AbilityMadeRule());
        rules.AddRule("abilities:lasts", 1, new AbilityLastsRule());
        rules.AddRule("abilities:left", 1, new LeftBehindRule(this), LeftForms.Default.LeftBehindState);
        rules.AddRule("abilities:comes-later", 1, new ComesLaterRule(this), LeftForms.Default.LeftBehindState);
        rules.AddRule("abilities:replaces-next-use", 1, new ReplacesNextUseRule());
        rules.AddRule("abilities:use", 1, new UseAbilityRule(this, refused), AbilityForms.Default.AbilityOrderState);
        rules.AddRule("abilities:action", 2, new AbilityActionRule(this, started, ended, missed), AbilityForms.Default.AbilityActionState);
    }

    /// <summary>The kind of harm that an ability does most of with what its user holds now, or the default if it does none. Harm that is a formula counts as much as any other.</summary>
    internal DefinitionId FindMostHarmful(WorldView world, EntityId user, AbilityDefinition ability)
    {
        AbilityPlan plan = PlanOf(ability);
        if (plan.KindOfHarm is { } own)
        {
            return own;
        }
        DefinitionId kind = default;
        double most = 0;
        if (plan.HasWeapon && world.Exists(user) && GetWeapon(world, user, 0) is { } weapon)
        {
            foreach (HarmRange part in weapon.Numbers.Parts)
            {
                if (part.Most > most)
                {
                    (kind, most) = (part.Kind, part.Most);
                }
            }
        }
        return kind;
    }

    /// <summary>A reference to an ability, the same each time, such as for the orders that a brain gives.</summary>
    /// <param name="ability">The ability.</param>
    public DefinitionReference<AbilityDefinition> ReferenceOf(AbilityDefinition ability)
    {
        ArgumentNullException.ThrowIfNull(ability);
        return PlanOf(ability).Reference;
    }

    internal AbilityPlan PlanOf(AbilityDefinition ability) =>
        _plans.TryGetValue(ability.Id, out AbilityPlan? plan) && plan.Ability == ability ? plan : AddPlan(ability);

    // The check of the content plans all of its abilities, so in play this is only for one that a game makes in code.
    private AbilityPlan AddPlan(AbilityDefinition ability) =>
        _plans.AddOrUpdate(ability.Id, _ => new AbilityPlan(this, ability), (_, known) => known.Ability == ability ? known : new AbilityPlan(this, ability));

    internal IEnumerable<DefinitionFault> FindFaults(AbilityDefinition ability) => PlanOf(ability).FindFaults();

    internal NewEntity Change(WorldView world, EntityId user, NewEntity made) => _options.ChangeCreated?.Invoke(world, user, made) ?? made;

    internal bool IsKind(string kind) => kind is AbilityPlan.Self or AbilityPlan.Anybody or AbilityPlan.Dead || _options.TargetKinds.ContainsKey(kind);

    internal string NameKinds(string unknown, bool withPlaces = false)
    {
        string[] places = withPlaces ? [AbilityPlan.Point, AbilityPlan.Direction] : [];
        IEnumerable<string> kinds = [AbilityPlan.Self, AbilityPlan.Anybody, AbilityPlan.Dead, .. places, .. _options.TargetKinds.Keys];
        return $"There is no kind of target '{unknown}'. There are {string.Join(", ", kinds.Order(StringComparer.Ordinal))}.";
    }

    /// <summary>Whether the user can target somebody who is of one of the kinds, and dead only if the kinds say so. For a user who is gone everybody is only
    /// <c>anybody</c>.</summary>
    /// <param name="world">The world.</param>
    /// <param name="user">Who uses the ability.</param>
    /// <param name="who">Who may be of one of the kinds.</param>
    /// <param name="kinds">The kinds.</param>
    /// <param name="maker">Who says who is an enemy, if it is not the user.</param>
    internal bool Fits(WorldView world, EntityId user, EntityId who, IReadOnlyList<string> kinds, EntityId? maker = null)
    {
        if (!world.CanTarget(user, who) || _options.Life.IsDead(world, who) != kinds.Contains(AbilityPlan.Dead))
        {
            return false;
        }
        bool isOnlyDead = true;
        for (int index = 0; index < kinds.Count; index++)
        {
            isOnlyDead &= kinds[index] == AbilityPlan.Dead;
        }
        return isOnlyDead || IsAnyOf(world, user, who, kinds, maker);
    }

    internal bool IsAnyOf(WorldView world, EntityId user, EntityId who, IReadOnlyList<string> kinds, EntityId? maker = null)
    {
        for (int index = 0; index < kinds.Count; index++)
        {
            if (Is(world, user, who, kinds[index], maker ?? user))
            {
                return true;
            }
        }
        return false;
    }

    private bool Is(WorldView world, EntityId user, EntityId who, string kind, EntityId seenBy) => kind == AbilityPlan.Self ? who == user
        : kind == AbilityPlan.Anybody ? who != user && world.Has(who, _options.Life)
        : world.Exists(seenBy) && _options.TargetKinds.TryGetValue(kind, out Func<WorldView, EntityId, EntityId, bool>? isKind) && isKind(world, seenBy, who);

    /// <summary>Whose deed a shot is, as <see cref="AbilityOrigin.Source"/> says, and for one of no ability its shooter. They may be gone.</summary>
    [NoAllocation]
    public static EntityId GetSourceOfShot(WorldView world, EntityId projectile) =>
        TryGetOrigin(world, projectile, out AbilityOrigin origin) ? origin.Source : world.TryGetProjectile(projectile, out Projectile shot) ? shot.Shooter : default;

    /// <summary>Whether whoever a shot is the deed of is of one of the kinds, also once they are dead. A shot of nobody, or of somebody who is gone, counts always.</summary>
    internal bool CountsShotsOf(WorldView world, EntityId user, EntityId source, IReadOnlyList<string> kinds) => !world.Exists(source) || IsAnyOf(world, user, source, kinds);

    /// <summary>The rules on the user for what an ability has left behind, the oldest first.</summary>
    internal static void FindLeft(WorldView world, EntityId user, AbilityDefinition ability, List<EntityId> left)
    {
        if (ability.Leaves is not null)
        {
            world.FindRules(user, left);
            for (int index = left.Count - 1; index >= 0; index--)
            {
                if (!(world.GetParameters(left[index]) is LeftBehind other && other.Ability.Id == ability.Id))
                {
                    left.RemoveAt(index);
                }
            }
        }
    }

    internal static bool TurnsOff(WorldView world, EntityId user, AbilityDefinition ability) =>
        ability.Leaves is { IsToggle: true } && CountLeft(world, user, ability) > 0;

    /// <summary>Whether somebody has an order to use an ability that waits for the end of the one under way, such as of a click during a blow.</summary>
    [NoAllocation]
    public bool HasWaitingUse(WorldView world, EntityId user)
    {
        ArgumentNullException.ThrowIfNull(world);
        return Orders.HasWaitingUse(world, user);
    }

    internal float Ask(WorldView world, EntityId user, AbilityDefinition ability, DefinitionId what, Formula formula) =>
        (float)GetNumber(world, user, ability, what, Evaluate(formula, world, user, ability));

    // Whether it reads nothing, so that load can tell its number.
    internal static bool TryGetConstant(Formula formula, out float value)
    {
        bool isConstant = formula.Variables.Count == 0 && formula.Functions.Count == 0;
        value = isConstant ? formula.Evaluate(NoScope.Instance) : 0;
        return isConstant;
    }

    // A formula that reads nothing needs no scope, so none is made for it.
    internal float Evaluate(Formula formula, WorldView world, EntityId user, AbilityDefinition ability, AnsweredHarm? harm = null)
    {
        if (formula.Variables.Count == 0 && formula.Functions.Count == 0)
        {
            return formula.Evaluate(NoScope.Instance);
        }
        FactScope scope = RentScopeOf(world, user, target: null, ability);
        scope.AlsoLent = harm;
        try
        {
            return formula.Evaluate(scope);
        }
        finally
        {
            scope.Return();
        }
    }

    /// <summary>How likely a reaction is, which is never if it reads a user who is gone.</summary>
    internal double GetChance(WorldView world, EntityId user, AbilityDefinition ability, AnsweredHarm? harm) =>
        ability.Chance is not { } chance ? 1
            : world.Exists(user) || !RolesIn(chance).Contains(AbilityPlan.User) ? Evaluate(chance, world, user, ability, harm)
            : 0;

    private sealed class NoScope : IFormulaScope
    {
        public static NoScope Instance { get; } = new();

        public float ValueOf(int variable) => throw new InvalidOperationException("A formula without variables read one.");
    }

    /// <summary>Who has which role. Whoever is gone has none.</summary>
    internal FactScope ScopeOf(WorldView world, EntityId user, EntityId? target, AbilityDefinition ability, EntityId? maker = null)
    {
        bool hasUser = world.Exists(user);
        if (ability.Source == AbilitySource.Maker)
        {
            (string, EntityId) by = (AbilityPlan.Maker, maker ?? FindMaker(world, user, ability));
            return target is not { } one || !world.Exists(one)
                ? hasUser ? new FactScope(_names, world, (AbilityPlan.User, user), by) { MayLack = AbilityPlan.Maker, About = ability } : new FactScope(_names, world, by) { MayLack = AbilityPlan.Maker, About = ability }
                : hasUser ? new FactScope(_names, world, (AbilityPlan.User, user), (AbilityPlan.Target, one), by) { MayLack = AbilityPlan.Maker, About = ability }
                : new FactScope(_names, world, (AbilityPlan.Target, one), by) { MayLack = AbilityPlan.Maker, About = ability };
        }
        FactScope scope = target is not { } who || who == default || !world.Exists(who)
            ? hasUser ? new FactScope(_names, world, (AbilityPlan.User, user)) : new FactScope(_names, world)
            : hasUser ? new FactScope(_names, world, (AbilityPlan.User, user), (AbilityPlan.Target, who))
            : new FactScope(_names, world, (AbilityPlan.Target, who));
        scope.About = ability;
        return scope;
    }

    /// <summary>The scope of <see cref="ScopeOf"/> with whom the user holds in the air, before anything is lent to it.</summary>
    internal FactScope AddHeld(FactScope scope, EntityId held)
    {
        List<(string, EntityId)> roles = [(AbilityPlan.Held, held)];
        foreach (string role in (ReadOnlySpan<string>)[AbilityPlan.User, AbilityPlan.Target, AbilityPlan.Maker])
        {
            if (scope.Has(role))
            {
                roles.Add((role, scope[role]));
            }
        }
        return new FactScope(_names, scope.World, [.. roles]) { MayLack = scope.MayLack, About = scope.About };
    }

    /// <summary>As <see cref="ScopeOf"/>, from the scopes that the world has finished with. Give it back once its formulas are evaluated.</summary>
    internal FactScope RentScopeOf(WorldView world, EntityId user, EntityId? target, AbilityDefinition ability, EntityId? maker = null)
    {
        bool hasUser = world.Exists(user);
        if (ability.Source == AbilitySource.Maker)
        {
            (string, EntityId) by = (AbilityPlan.Maker, maker ?? FindMaker(world, user, ability));
            FactScope made = target is not { } one || !world.Exists(one)
                ? hasUser ? FactScope.Rent(_names, world, (AbilityPlan.User, user), by) : FactScope.Rent(_names, world, by)
                : hasUser ? FactScope.Rent(_names, world, (AbilityPlan.User, user), (AbilityPlan.Target, one), by)
                : FactScope.Rent(_names, world, (AbilityPlan.Target, one), by);
            (made.MayLack, made.About) = (AbilityPlan.Maker, ability);
            return made;
        }
        FactScope scope = target is not { } who || who == default || !world.Exists(who)
            ? hasUser ? FactScope.Rent(_names, world, AbilityPlan.User, user) : FactScope.Rent(_names, world)
            : hasUser ? FactScope.Rent(_names, world, AbilityPlan.User, user, AbilityPlan.Target, who)
            : FactScope.Rent(_names, world, AbilityPlan.Target, who);
        scope.About = ability;
        return scope;
    }

    internal static Refusal? CheckThatItIsOrdered(AbilityDefinition ability) => ability.On.Count == 0 ? null : OnlyAnEvent;

    /// <summary>Why somebody can use nothing of this kind now, whatever they aim at.</summary>
    internal Refusal? CheckUser(WorldView world, EntityId user, AbilityDefinition ability)
    {
        if (_options.Life.CheckThatItCanAct(world, user) is { } cannot)
        {
            return cannot with { Kind = AbilityReasons.CannotAct };
        }
        IReadOnlyList<ConditionKind> stoppedBy = PlanOf(ability).StoppedBy;
        for (int index = 0; index < stoppedBy.Count; index++)
        {
            if (world.Has(user, stoppedBy[index]))
            {
                return new Refusal("whoever does it is '{Condition}'") { Kind = AbilityReasons.CannotAct, Condition = stoppedBy[index] };
            }
        }
        return null;
    }

    internal Refusal? CheckTarget(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget? target)
    {
        if (target is not { } aim)
        {
            return null;
        }
        AbilityPlan plan = PlanOf(ability);
        if (aim.Point is not null)
        {
            return (plan.IsForPoint || plan.IsForDirection) && aim.Who == default ? null : NotForPoint;
        }
        if (!world.Exists(aim.Who) || world.IsAway(aim.Who))
        {
            return Refusal.Gone;
        }
        if (!world.CanTarget(user, aim.Who))
        {
            return Refusal.NotTargetable;
        }
        if (_options.Life.IsDead(world, aim.Who) != plan.IsForTheDead)
        {
            return plan.IsForTheDead ? ForTheDead : TargetIsDead;
        }
        EntityId? maker = SeenBy(world, user, ability);
        return Fits(world, user, aim.Who, ability.Targets, maker) && !IsAnyOf(world, user, aim.Who, ability.Refuses, maker)
            ? null : NotForThem;
    }

    /// <summary>Why an ability can never be for a target, whatever orders come before it, or null.</summary>
    internal Refusal? CheckTargetAhead(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget aim)
    {
        if (aim.Point is not null)
        {
            return CheckTarget(world, user, ability, aim);
        }
        if (!world.Exists(aim.Who) || world.IsAway(aim.Who))
        {
            return Refusal.Gone;
        }
        EntityId? maker = SeenBy(world, user, ability);
        bool isOnlyForTheDead = true;
        for (int index = 0; index < ability.Targets.Count; index++)
        {
            isOnlyForTheDead &= ability.Targets[index] == AbilityPlan.Dead;
        }
        return (isOnlyForTheDead || IsAnyOf(world, user, aim.Who, ability.Targets, maker)) && !IsAnyOf(world, user, aim.Who, ability.Refuses, maker) ? null : NotForThem;
    }

    /// <summary>Whether somebody was the target of an ability and cannot be it any more.</summary>
    internal bool IsLost(WorldView world, EntityId user, AbilityDefinition ability, EntityId target) =>
        target != default && target != user
            && (!world.Exists(target) || world.IsAway(target) || !world.CanTarget(user, target) || _options.Life.IsDead(world, target) != PlanOf(ability).IsForTheDead);

    internal Refusal? CheckNeeds(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget? target, AnsweredHarm? harm = null)
    {
        if (ability.Needs.Count == 0)
        {
            return null;
        }
        FactScope scope = RentScopeOf(world, user, target?.Who, ability);
        scope.AlsoLent = harm;
        try
        {
            return CheckNeeds(ability, scope, target is not null);
        }
        finally
        {
            scope.Return();
        }
    }

    internal bool IsDead(WorldView world, EntityId who) => _options.Life.IsDead(world, who);

    /// <summary>Whether somebody is there to loose a shot that comes later.</summary>
    internal bool CanShoot(WorldView world, EntityId user) => world.Exists(user) && !IsDead(world, user) && !world.IsAway(user);

    internal Refusal? CheckNeeds(AbilityDefinition ability, FactScope scope, bool hasTarget)
    {
        foreach ((UseNeed need, bool readsTarget, bool readsHarm) in PlanOf(ability).Needs)
        {
            // Nobody has struck yet, such as for a button.
            if (readsHarm && !scope.Has(AnsweredHarm.RoleName))
            {
                continue;
            }
            bool canRead = !readsTarget || scope.Has(AbilityPlan.Target);
            if (canRead ? !need.If.Holds(scope) : hasTarget)
            {
                return new Refusal("it needs {Subject}") { Kind = need.Reason, Subject = need.If };
            }
        }
        return null;
    }

    /// <summary>The cooldown, the costs and the limit of what it leaves behind.</summary>
    internal Refusal? CheckPrice(WorldView world, EntityId user, AbilityDefinition ability) =>
        FindPriceProblem(world, user, ability, ignoresCooldown: false, out double number, out string? name) is var kind && kind == default ? null
            : kind == AbilityReasons.CoolingDown ? new Refusal("it is ready in {Number:0.#} s") { Kind = kind, Number = number }
            : kind == AbilityReasons.NotFull ? new Refusal("'{Of}' is not full") { Kind = kind, Number = number, Of = new(name!) }
            : kind == AbilityReasons.TooExpensive ? new Refusal("it costs {Number:0.#} {Of}") { Kind = kind, Number = number, Of = new(name!) }
            : kind == ItemRefusals.NotEnoughItems ? CheckTakes(world, user, ability, saysWhy: true)
            : new Refusal("there can be only {Number}") { Kind = kind, Number = number };

    /// <summary>Whether the cooldown, the costs and the limit let it be used, as <see cref="CheckPrice"/> says, without a refusal.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who would use it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="ignoresCooldown">Whether it counts as ready.</param>
    /// <param name="kind">The kind of refusal that <see cref="CheckPrice"/> would give, or the default.</param>
    internal bool PriceAllows(WorldView world, EntityId user, AbilityDefinition ability, bool ignoresCooldown, out DefinitionId kind)
    {
        kind = FindPriceProblem(world, user, ability, ignoresCooldown, out _, out _);
        return kind == default;
    }

    private DefinitionId FindPriceProblem(WorldView world, EntityId user, AbilityDefinition ability, bool ignoresCooldown, out double number, out string? name)
    {
        (number, name) = (0, null);
        if (!ignoresCooldown && TryGetCooldown(world, user, ability, out CooldownLeft left))
        {
            number = left.Seconds;
            return AbilityReasons.CoolingDown;
        }
        for (int index = 0; index < ability.Spends.Count; index++)
        {
            string spent = ability.Spends[index];
            Amount amount = Amounts[spent];
            if (!world.Has(user, amount) || world.Get(user, amount) < world.GetMaximum(user, amount))
            {
                (number, name) = (world.Has(user, amount) ? world.GetMaximum(user, amount) : 0, spent);
                return AbilityReasons.NotFull;
            }
        }
        foreach ((string paid, AbilityCost price) in PlanOf(ability).Costs)
        {
            Amount amount = Amounts[paid];
            double cost = Ask(world, user, ability, AbilityNumbers.Cost, price.Amount);
            EntityId payer = price.Of == AbilityHolder.Group ? GroupOf(world, user) : user;
            if (cost > (payer != default && world.Has(payer, amount) ? world.Get(payer, amount) : 0))
            {
                (number, name) = (cost, paid);
                return AbilityReasons.TooExpensive;
            }
        }
        if (CheckTakes(world, user, ability, saysWhy: false) is not null)
        {
            return ItemRefusals.NotEnoughItems;
        }
        if (ability.Leaves?.AtLimit == AbilityAtLimit.Refuses && LimitOf(world, user, ability) is { } limit && CountLeft(world, user, ability) >= limit)
        {
            number = limit;
            return AbilityReasons.Limit;
        }
        return default;
    }

    internal int? LimitOf(WorldView world, EntityId user, AbilityDefinition ability) =>
        ability.Leaves?.Limit is { } limit ? Math.Max(1, (int)MathF.Round(Evaluate(limit, world, user, ability))) : null;

    /// <summary>Leaves behind what it leaves, in place of the oldest if there are too many.</summary>
    /// <returns>The rule that ends it, or the default if nothing stays.</returns>
    internal EntityId Leave(RuleContext rule, EntityId user, AbilityDefinition ability, AbilityTarget target, bool isReaction)
    {
        if (ability.Leaves is not { } leaves)
        {
            return default;
        }
        if (LimitOf(rule.World, user, ability) is { } limit)
        {
            using RentedList<EntityId> left = new();
            FindLeft(rule.World, user, ability, left.List);
            for (int index = 0; index < left.List.Count - limit + 1; index++)
            {
                rule.End(left.List[index]);
            }
        }
        IReadOnlyList<string> until = leaves.Until ?? [];
        rule.Attach(
            new Attach(user, new LeftBehind(ReferenceOf(ability), target, isReaction))
            {
                Lasts = until.Contains(AbilityPlan.Action) ? Lasts.WithRule : Lasts.ByItself,
                BoundTo = until.Contains(AbilityPlan.Target) && target.Who != default ? [target.Who] : null,
            },
            out EntityId made).MayBeRefused();
        return made;
    }

    internal double GetAttackWeight(WorldView world, EntityId user, AbilityDefinition ability)
    {
        if (ability.AttackWeight is not { } formula)
        {
            return 1;
        }
        float weight = Evaluate(formula, world, user, ability);
        return weight >= 0 && float.IsFinite(weight) ? weight
            : throw new InvalidOperationException($"'{formula}' of the ability '{ability.Id}' is {weight}, which is no weight of an attack.");
    }

    internal float? GetLeastRange(WorldView world, EntityId user, AbilityDefinition ability) => ability.Range?.Least is { } least ? Evaluate(least, world, user, ability) : null;

    internal Refusal? CheckLeast(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget target) =>
        GetLeastRange(world, user, ability) is { } least && !IsForOneself(user, target) && !IsInDirection(ability, target)
            && AbilityReach.Between(world, user, target) is { } distance && distance < least
            ? TooNear
            : null;

    internal static Refusal TooNear { get; } = new("the target is too near") { Kind = AbilityReasons.TooNear };

    /// <summary>Whether somebody whom it creates finds free ground near the target.</summary>
    internal Refusal? CheckRoom(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget target) =>
        ability.Leaves is { Placement: not null } ? TryFindPlacement(world, user, ability, target, random: null, out _) ? null : NoRoom
            : ability.Leaves is { Create.Definition: { Body: { } body, IsItem: false } } leaves
                && LeftBehindRule.PlaceFor(world, user, target) is { } at
                && !world.TryFindRoom(body, at.Place, leaves.Within ?? _options.Entities.SpawnWithin, out _)
                ? NoRoom
                : null;

    // A way of just the least length may end a little short of it.
    private const float SpareOfPlacement = 0.01f;

    /// <summary>Finds where what an ability leaves comes some way off its target.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who uses it.</param>
    /// <param name="ability">The ability, with an <see cref="AbilityPlacement"/>.</param>
    /// <param name="target">What it is aimed at.</param>
    /// <param name="random">Draws one of the directions that count, or null to take the first, such as to know whether there is one.</param>
    /// <param name="found">The end of the way.</param>
    /// <returns>Whether a direction counts.</returns>
    internal bool TryFindPlacement(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget target, RandomNumbers? random, out (NavigationPlace Place, float Facing) found)
    {
        found = default;
        AbilityLeaves leaves = ability.Leaves!;
        AbilityPlacement placement = leaves.Placement!;
        EntityDefinition created = leaves.Create!.Definition;
        CylinderShape? body = created.IsItem ? null : created.Body;
        float most = Evaluate(placement.Most, world, user, ability);
        float least = placement.Least is { } nearest ? Math.Max(0, Evaluate(nearest, world, user, ability)) : 0;
        if (!(most > 0 && most >= least && float.IsFinite(most))
            || LeftBehindRule.PlaceFor(world, user, target) is not { } middle
            || !world.TryFindFallGround(body, middle.Place, out GroundRunner.FallGround ground))
        {
            return false;
        }
        int count = 0;
        for (int index = 0; index < placement.Directions.Count; index++)
        {
            float angle = (placement.Directions[index] * MathF.PI / 180) + (placement.RelativeTo == AbilityPlacementFrame.User ? middle.Facing : 0);
            (float sin, float cos) = MathF.SinCos(angle);
            NavigationPlace end = world.Fall(ground, middle.Place.Position + (new Vector3(sin, 0, cos) * most));
            if (IsFarEnough(end)
                && (body is not { } shape || (world.TryFindRoom(shape, end, leaves.Within ?? _options.Entities.SpawnWithin, out NavigationPlace free) && IsFarEnough(free))))
            {
                count++;
                if (random is null || random.Next(count) == 0)
                {
                    found = (end, middle.Facing);
                }
                if (random is null)
                {
                    return true;
                }
            }
        }
        return count > 0;

        bool IsFarEnough(in NavigationPlace place)
        {
            Vector3 way = place.Position - middle.Place.Position;
            return MathF.Sqrt((way.X * way.X) + (way.Z * way.Z)) >= least - SpareOfPlacement;
        }
    }

    /// <summary>How many metres farther than a range the target of a use may be that has begun.</summary>
    internal float GetSpareRange(WorldView world, EntityId user, AbilityDefinition ability, float range) =>
        ability.Range?.Spare is { } spare ? Math.Max(0, Evaluate(spare, world, user, ability)) : _options.SpareRange + (_options.SpareShare * range);

    /// <summary>The share of the wind-up at which reach and sight are asked for the last time.</summary>
    internal float GetSettlesAt(AbilityDefinition ability) => ability.IsImmediate ? 1 : ability.Range?.SettlesAt ?? _options.SettlesAt;

    /// <summary>The share of the wind-up from which on a walk or a stop waits for the effect, or 1 if none does.</summary>
    internal float GetMoveEndsUntil(AbilityDefinition ability) => ability.MoveEnds ? ability.MoveEndsUntil ?? _options.MoveEndsUntil : 1;

    /// <summary>Whether the target is in range and in sight. At the effect the range has a little to spare.</summary>
    internal Refusal? CheckReach(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget target, bool isAtEffect, EntityId item = default)
    {
        if (IsForOneself(user, target) || IsInDirection(ability, target) || GetRange(world, user, ability) is not { } most)
        {
            return null;
        }
        float range = isAtEffect ? ability.RunsIn?.To ?? most : most;
        float meters = isAtEffect ? range + GetSpareRange(world, user, ability, range) : range;
        return !AbilityReach.IsWithin(world, user, target, meters) ? TooFar
            : NeedsSight(world, user, ability) && !IsSeen(world, user, ability, target, item) ? NoSight
            : null;
    }

    /// <summary>Whether the target is in range and in sight of somebody who takes no step, not even a run that belongs to the ability. The range has the little to spare that it has
    /// for whoever walked there.</summary>
    internal Refusal? CheckReachInPlace(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget target, int? set = null, EntityId item = default) =>
        set is { } number && HasToChangeSet(world, user, number)
            ? CheckReachWithSet(world, user, ability, target, number, item)
            : CheckReach(world, user, ability, target, isAtEffect: true, item);

    // Only for another set than the one in hand.
    [IgnoreAllocation]
    private Refusal? CheckReachWithSet(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget target, int set, EntityId item) =>
        world.AsIf(new AsIf { Sets = [new(user, set)] }, view => CheckReach(view, user, ability, target, isAtEffect: true, item));

    /// <summary>Whether the point that it is aimed at says only which way, so that neither the range nor sight matters.</summary>
    internal bool IsInDirection(AbilityDefinition ability, AbilityTarget target) => target.Point is not null && PlanOf(ability).IsForDirection;

    /// <summary>Where the middle of somebody is as an ability has its effect, as far as one can tell before: here, or where they come in range on the straight way to the target.</summary>
    /// <param name="world">The world.</param>
    /// <param name="user">Who would use it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="target">What it would be aimed at.</param>
    /// <param name="at">The middle of that.</param>
    internal Vector3 FindMiddleAtEffect(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget target, Vector3 at)
    {
        Vector3 own = PlannedEffect.MiddleOf(world, user);
        if (ability.IsImmediate || IsForOneself(user, target) || IsInDirection(ability, target) || (ability.RunsIn?.To ?? GetRange(world, user, ability)) is not { } most)
        {
            return own;
        }
        float distance = ((at - own) with { Y = 0 }).Length();
        float within = most + AbilityReach.WidthOf(world, user, target);
        return distance > within ? Vector3.Lerp(at, own, within / distance) : own;
    }

    /// <summary>What it has its effect on now. In a direction that is the nearest whom it is for and who is in reach, in a strip as wide as the user, or else a place that is
    /// no farther away than its range. Shots find whom they hit by themselves.</summary>
    internal AbilityTarget FindTargetNow(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget target)
    {
        if (!IsInDirection(ability, target) || PlanOf(ability).Shoots)
        {
            return target;
        }
        Vector3 point = target.Point!.Value.Position;
        Vector3 own = world.GetPlace(user).Position;
        Vector3 way = AbilityReach.WayTo(world, user, point);
        float radius = AbilityReach.RadiusOf(world, user);
        float most = ability.RunsIn?.To ?? GetRange(world, user, ability)!.Value;
        float spare = GetSpareRange(world, user, ability, most);
        using RentedList<EntityId> near = new();
        world.FindTargets(PlannedEffect.MiddleOf(world, user), most + radius + Math.Max(spare, AbilityReach.HeightFor(most)), near.List);
        if (world.HasHitboxesApart)
        {
            // Such a one can be struck by hand where only their body is. Some come twice, which changes nothing.
            using RentedList<EntityId> bodies = new();
            world.FindNear(PlannedEffect.MiddleOf(world, user), most + radius + Math.Max(spare, AbilityReach.HeightFor(most)), bodies.List);
            foreach (EntityId body in bodies.List)
            {
                if (world.TryGetHitbox(body, out Hitbox hitbox) && hitbox.IsApart)
                {
                    near.List.Add(body);
                }
            }
        }
        (EntityId nearest, float enters) = (default, float.PositiveInfinity);
        foreach (EntityId who in near.List)
        {
            if (who != user && world.TryGetTarget(who, out TargetShape shape)
                && Vector3.Dot(shape.GetClosestPoint(own with { Y = shape.Middle.Y }) - own, way) >= 0
                && shape.Sweep(own with { Y = shape.Middle.Y }, way * (most + spare), radius, out SweepHit hit) && hit.EnterFraction < enters
                && CheckTarget(world, user, ability, new AbilityTarget(who)) is null
                && CheckReach(world, user, ability, new AbilityTarget(who), isAtEffect: true) is null)
            {
                (nearest, enters) = (who, hit.EnterFraction);
            }
        }
        float distance = ((point - own) with { Y = 0 }).Length();
        return nearest != default ? new(nearest)
            : distance > most + radius ? new(new NavigationPlace(Vector3.Lerp(own, point, (most + radius) / distance)))
            : target;
    }

    /// <summary>The attachment point from which the first shots of an ability leave somebody now, or where it is done without any, such as for a host that shows it there.</summary>
    /// <param name="world">The world.</param>
    /// <param name="user">Who would use it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="item">The item that they would use for it, such as a wand, or the default.</param>
    /// <returns>The point, or null if they leave from <see cref="AbilityOptions.GetShotStart"/>, or if it has none that leave the user and no <see cref="AbilityDefinition.AttachmentPoint"/>.</returns>
    public AttachmentPointInUse? FindAttachmentPoint(WorldView world, EntityId user, AbilityDefinition ability, EntityId item = default)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ability);
        PlannedShooting? shooting = PlanOf(ability).FromUser;
        return shooting is not null || ability.AttachmentPoint is not null ? FindAttachmentPoint(world, user, ability, shooting, item) : null;
    }

    private AttachmentPointInUse? FindAttachmentPoint(WorldView world, EntityId user, AbilityDefinition ability, PlannedShooting? shooting, EntityId item)
    {
        if (!AttachmentPoints.HasAny)
        {
            return null;
        }
        EntityId giver = item != default ? item : FindWhoGives(world, user, ability).Giver;
        return (shooting?.AttachmentPoint ?? ability.AttachmentPoint) is { } name ? AttachmentPoints.Find(world, user, name, giver)
            : FindUsualPoint(world, user, giver) ?? (PlanOf(ability).HasWeapon ? FindUsualPoint(world, user, FindWeapon(world, user, 0) ?? default) : null);
    }

    /// <summary>What is wrong with the name of an attachment point in content, or null.</summary>
    internal string? FindFaultOfPoint(string name) =>
        _options.Entities.All.Any(one => one.AttachmentPoints.ContainsKey(name)) ? null : $"Nobody and no item has an attachment point '{name}'.";

    private AttachmentPointInUse? FindUsualPoint(WorldView world, EntityId user, EntityId item) =>
        item != default && item != user && _options.Entities.TryGet(world, item, out EntityDefinition? held) && held.AttachmentPoint is { } name
            && AttachmentPoints.Find(world, user, name, item) is { } found && found.Of == item ? found : null;

    /// <summary>From where shots leave somebody who looks at their target.</summary>
    /// <param name="world">The world.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="shooting">Its shots, which leave the user.</param>
    /// <param name="user">Who shoots.</param>
    /// <param name="item">The item that they use for it, or the default.</param>
    /// <param name="target">At whom, or the default for a point.</param>
    /// <param name="point">At what, if the target is nobody who is there.</param>
    internal Vector3 FindShotStart(WorldView world, AbilityDefinition ability, PlannedShooting shooting, EntityId user, EntityId item, EntityId target, Vector3 point) =>
        FindAttachmentPoint(world, user, ability, shooting, item) is { } found
            ? new ShotStart(found.Offset, shooting.Radius).GetPoint(world, user, world.GetPlace(user).Position, target, point)
            : GetUsualStart(world, user);

    private Vector3 GetUsualStart(WorldView world, EntityId user) => _options.GetShotStart?.Invoke(world, user) ?? AttachmentPoints.GetShoulders(world, user);

    /// <summary>Whether this user has to see the target now.</summary>
    internal bool NeedsSight(WorldView world, EntityId user, AbilityDefinition ability)
    {
        if (ability.NeedsSight.If is not { } condition)
        {
            return ability.NeedsSight.IsAlways;
        }
        FactScope scope = RentScopeOf(world, user, target: null, ability);
        try
        {
            return condition.Holds(scope);
        }
        finally
        {
            scope.Return();
        }
    }

    /// <summary>From where a user who needs to see the target has to, or null for their eyes: an ability that says so or does not shoot, or whose shots have no attachment point.</summary>
    internal ShotStart? FindSightStart(WorldView world, EntityId user, AbilityDefinition ability, EntityId item) =>
        ability.SeenFrom == SightOrigin.Shot && PlanOf(ability).FromUser is { } shooting && FindAttachmentPoint(world, user, ability, shooting, item) is { } found ? new(found.Offset, shooting.Radius) : null;

    private bool IsSeen(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget target, EntityId item) =>
        FindSightStart(world, user, ability, item) is { } start ? start.IsClear(world, user, world.GetPlace(user).Position, target.Who, target.Point?.Position ?? default)
            : AbilityReach.IsSeen(world, user, target, SeesHitbox(ability));

    /// <summary>Whether the sight that an ability needs goes to the hitbox of the target, as its shots do, and not to their body, as a blow by hand does.</summary>
    internal bool SeesHitbox(AbilityDefinition ability) => PlanOf(ability).Shoots;

    /// <summary>For how long a button that stays pressed waits after a refusal that passes by itself, or null for any other.</summary>
    internal static double? GetSecondsToWait(Refusal refusal) =>
        refusal.Kind == AbilityReasons.CoolingDown ? refusal.Number
        : refusal.Kind == AbilityReasons.TooFar || refusal.Kind == AbilityReasons.NoSight ? PlayerOrders.LeastSecondsToNewPlace
        : null;

    internal static bool IsForOneself(EntityId user, AbilityTarget target) => target.Point is null && target.Who == user;

    // The ability itself comes first, and then those that share its cooldown.
    internal static DefinitionId NameOfCooldown(AbilityDefinition ability, int index) =>
        index == 0 ? ability.Id : ability.Cooldown!.Shared[index - 1];

    /// <summary>Goes on from <see cref="TakeEffect"/>: turns off what is there, or begins the cooldowns that are paid for now and has the effect.</summary>
    /// <returns>The rule that ends what it has left, or the default for nothing.</returns>
    internal (EntityId Left, ShotsInTurn? Shots) CarryOut(RuleContext rule, EntityId user, AbilityDefinition ability, in EffectTaken taken, bool isReaction, AnsweredHarm? harm = null)
    {
        if (taken.TurnsOff)
        {
            using RentedList<EntityId> behind = new();
            FindLeft(rule.World, user, ability, behind.List);
            foreach (EntityId present in behind.List)
            {
                rule.End(present);
            }
            return (default, default(ShotsInTurn));
        }
        if (taken.Pays)
        {
            BeginCooldowns(rule, user, ability);
        }
        return HaveEffect(rule, user, ability, taken, isReaction, harm);
    }

    // Gives the shots that are still to come too, or null if that is known only later.
    private (EntityId Left, ShotsInTurn? Shots) HaveEffect(RuleContext rule, EntityId user, AbilityDefinition ability, in EffectTaken taken, bool isReaction, AnsweredHarm? harm)
    {
        ItemInUse? item = taken.Item;
        EffectAim aim = AimWith(rule.World, user, ability, taken.Target, isReaction, taken.UsedWith) with { Item = item, Harm = harm, Struck = taken.Struck };
        AbilityPlan plan = PlanOf(ability);
        ShotsInTurn? shots = default(ShotsInTurn);
        for (int index = 0; index < plan.Do.Count; index++)
        {
            ShotsInTurn? started = plan.Do[index].DoInTurn(rule, aim);
            shots = plan.Do[index] == plan.InTurn ? started : shots;
        }
        if (item is { IsByAmount: true })
        {
            if (ability.Leaves is not null)
            {
                item.UseAll();
            }
            // Lands after all that the effects have asked for.
            rule.Request(_returnUnused, new ReturnUnused(user, ability.Id, item)).MayBeRefused();
        }
        return (Leave(rule, user, ability, taken.Target, isReaction), shots);
    }

    private EffectAim AimWith(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget target, bool isReaction, EntityId item)
    {
        EffectAim aim = AimAt(world, user, ability, target, isReaction) with { ShootsWith = item };
        return IsInDirection(ability, target) && PlanOf(ability).Shoots ? aim with { Point = GetPointOnWay(world, user, ability, aim.Aimed, item) } : aim;
    }

    // As high above the point as the shot leaves above the ground. From where it leaves, a point right before the user can lie behind.
    private Vector3 GetPointOnWay(WorldView world, EntityId user, AbilityDefinition ability, Vector3 point, EntityId item)
    {
        const float LeastMeters = 1;
        PlannedShooting? shooting = PlanOf(ability).FromUser;
        float least = LeastMeters + (shooting is not null && FindAttachmentPoint(world, user, ability, shooting, item) is { } found ? Math.Max(0, found.Offset.Ahead) : 0);
        Vector3 own = world.GetPlace(user).Position;
        Vector3 through = ((point - own) with { Y = 0 }).Length() >= least ? point : own + (AbilityReach.WayTo(world, user, point) * least);
        Vector3 from = shooting is null ? GetUsualStart(world, user) : FindShotStart(world, ability, shooting, user, item, default, through);
        return through + new Vector3(0, from.Y - own.Y, 0);
    }

    internal static EffectAim AimAt(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget target, bool isReaction)
    {
        Vector3 from = world.TryGetPlace(user, out _) ? PlannedEffect.MiddleOf(world, user) : default;
        bool isThere = PlannedEffect.TryGetAim(world, user, target.Who, out TargetShape shape);
        return new(user, target.Who, target.Point?.Position ?? (isThere ? shape.Middle : from))
        {
            From = from,
            Aimed = target.Point?.Position ?? (isThere ? shape.OnGround : from),
            IsReaction = isReaction,
            Maker = SeenBy(world, user, ability),
        };
    }

    /// <summary>Looses the next of the shots that leave one after the other, at the target or, if that is lost, at where it was last.</summary>
    /// <returns>Where the target was, and the shots that are still to come after it.</returns>
    internal (NavigationPlace Aim, ShotsInTurn Shots) ShootNext(RuleContext rule, AbilityAction action, EntityId item, in ShotsInTurn shots, NavigationPlace? last)
    {
        AbilityDefinition ability = action.Ability.Definition;
        EffectAim aim = CheckTarget(rule.World, rule.Owner, ability, action.Target) is null
            ? AimWith(rule.World, rule.Owner, ability, action.Target, action.IsReaction, item)
            : AimAt(rule.World, rule.Owner, ability, last is { } place ? new AbilityTarget(place) : new AbilityTarget(rule.Owner), action.IsReaction);
        return (new(aim.Point), PlanOf(ability).InTurn!.Shooting!.LooseNext(rule, aim with { Harm = action.Harm, ShootsWith = item }, shots));
    }

    /// <summary>For how many seconds a use goes on after the effect: for what it holds, or until its last shot has left.</summary>
    internal float GetLasting(WorldView world, EntityId user, AbilityDefinition ability, float lasts) =>
        PlanOf(ability).InTurn is { } shooting ? Math.Max(lasts, shooting.Shooting!.Count(world, user).GetSeconds()) : lasts;

    /// <summary>Begins its cooldowns.</summary>
    internal void BeginCooldowns(RuleContext rule, EntityId user, AbilityDefinition ability)
    {
        if (ability.Cooldown is { } cooldown)
        {
            float seconds = GetCooldown(rule.World, user, ability)!.Value;
            EntityId group = cooldown.Of == AbilityHolder.Group ? GroupOf(rule.World, user) : default;
            for (int index = 0; index <= cooldown.Shared.Count; index++)
            {
                Cooldowns.Begin(rule, group != default ? group : user, NameOfCooldown(ability, index), seconds);
            }
        }
    }
}

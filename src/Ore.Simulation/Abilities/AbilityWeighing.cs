// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Whether somebody can use an ability now and what it is worth, for as many targets as needed, such as for a brain that looks for the best
/// one. What is the same for all targets is found once. So do not keep it: it holds only until the world changes.</summary>
public sealed class AbilityWeighing : IDisposable
{
    private const int CachedReaches = 32;

    private static readonly Refusal IsOn = NoUse("it is on already");
    private static readonly Refusal CoolingDown = new("it is not ready") { Kind = AbilityReasons.CoolingDown };
    private static readonly Refusal NotFull = new("what it spends is not full") { Kind = AbilityReasons.NotFull };
    private static readonly Refusal TooExpensive = new("it costs more than there is") { Kind = AbilityReasons.TooExpensive };
    private static readonly Refusal NotEnoughItems = new("there are not enough items for it") { Kind = ItemRefusals.NotEnoughItems };
    private static readonly Refusal AtLimit = new("there are as many as there can be") { Kind = AbilityReasons.Limit };
    private static readonly Refusal EnoughThere = NoUse("enough of it is there");
    private static readonly Refusal NoWeight = NoUse("its weight is 0");
    private static readonly Refusal UsedByGroup = NoUse("another of the group uses it there");
    private static readonly Refusal?[] WouldReachCache = new Refusal?[CachedReaches];

    [Flags]
    private enum Known
    {
        Cannot = 1,
        Price = 2,
        IsEnoughThere = 4,
        Least = 8,
        Size = 16,
        Held = 32,
    }

    private readonly Abilities _abilities;
    private WorldView _world;
    private EntityId _user;
    private EntityId _by;
    private AbilityDefinition _ability;
    private AbilityPlan _plan;
    private bool _isFree;
    private FactScope? _scopeWithoutTarget;
    private FactScope? _scopeOfTarget;
    private Refusal? _price;
    private bool _isEnoughThere;
    private float _least;
    private AreaSize _size;
    private readonly List<(AbilityTarget Target, NavigationPlace? Place, bool GivesWay)> _ofGroup = [];
    private readonly List<EntityId> _others = [];
    private AbilityTarget? _ownTarget;
    private bool _hasFoundGroup;
    private Known _known;

    internal AbilityWeighing(Abilities abilities, WorldView world, EntityId user, AbilityDefinition ability, EntityId by)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ability);
        _abilities = abilities;
        (_world, _user, _ability, _by) = (world, user, ability, by);
        _plan = abilities.PlanOf(ability);
        TurnsOff = Abilities.TurnsOff(world, user, ability);
    }

    /// <summary>Hands the weighing back, so that the next one made by <see cref="Abilities.WeighTargets"/> does not allocate. It is not
    /// needed, and it must not be used afterwards.</summary>
    public void Dispose()
    {
        if (!_isFree)
        {
            _isFree = true;
            WorldView world = _world;
            _scopeWithoutTarget?.Return();
            _scopeOfTarget?.Return();
            (_world, _scopeWithoutTarget, _scopeOfTarget) = (null!, null, null);
            Abilities.Return(world, this);
        }
    }

    internal void Reset(WorldView world, EntityId user, AbilityDefinition ability, EntityId by)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ability);
        (_world, _user, _ability, _by) = (world, user, ability, by);
        _plan = _abilities.PlanOf(ability);
        TurnsOff = Abilities.TurnsOff(world, user, ability);
        _isFree = false;
        Held = null;
        Cannot = null;
        _price = null;
        SaysWhy = true;
        IgnoresCooldown = false;
        IgnoresPrice = false;
        IsHostile = null;
        InPlace = false;
        Item = default;
        _isEnoughThere = false;
        _least = 0;
        _size = default;
        _ofGroup.Clear();
        _others.Clear();
        _hasFoundGroup = false;
        _known = 0;
    }

    internal bool TurnsOff { get; private set; }

    /// <summary>Whether a refusal says all that it is about, such as what it costs. Without, a refusal for the price has its kind and no
    /// numbers, and is made once for all, for a brain that only reads the kind. It is true again when the weighing is used again.</summary>
    public bool SaysWhy { get; set; } = true;

    /// <summary>Whether it is weighed as if it was ready, such as to know what is worth waiting for. It is false again when the weighing is used again.</summary>
    public bool IgnoresCooldown
    {
        get;
        set
        {
            field = value;
            _known &= ~Known.Price;
        }
    }

    /// <summary>Whether it is weighed as if it was ready and paid for, such as to know whether it could be used on somebody at all. It is false again when the weighing is used again.</summary>
    public bool IgnoresPrice { get; set; }

    /// <summary>Whom the user holds for hostile, by the user and the other, or null to count everybody whom an area reaches. With it only the
    /// hostile count. If the area counts others than enemies, is not aimed at one of the hostile and reaches none, everybody counts, such as
    /// friends to heal. It is null again when the weighing is used again.</summary>
    public Func<WorldView, EntityId, EntityId, bool>? IsHostile { get; set; }

    /// <summary>Whether nobody takes a step for it, so that a target out of reach is a reason against it, see <see cref="UseAbility.InPlace"/>. It is false again when the
    /// weighing is used again.</summary>
    public bool InPlace { get; set; }

    /// <summary>The item that is used for it, whose shot may leave from another place, or the default.</summary>
    internal EntityId Item { get; set; }

    /// <summary>Lets <see cref="AbilityAi.Apart"/> count what others do who are not of the user's group, until the weighing is used again.</summary>
    /// <param name="others">Who they are, in place of those before.</param>
    public void KeepApartFrom(ReadOnlySpan<EntityId> others)
    {
        _others.Clear();
        _others.AddRange(others);
        _ofGroup.Clear();
        _hasFoundGroup = false;
    }

    /// <summary>Why they cannot use it, or null, as <see cref="Abilities.Check"/> says it.</summary>
    /// <param name="target">What it would be aimed at, or null to ask only about the user.</param>
    public Refusal? Check(AbilityTarget? target = null)
    {
        // It is read once an order begins.
        AbilityChecks leftOut = AbilityChecks.Weight;
        if (TurnsOff)
        {
            leftOut |= AbilityChecks.Item | AbilityChecks.Missing | AbilityChecks.Room;
        }
        if (IgnoresPrice)
        {
            leftOut |= AbilityChecks.Price;
        }
        // Whoever may take steps goes there. Nobody does for an immediate use.
        if (!_ability.IsImmediate && !InPlace)
        {
            leftOut |= AbilityChecks.Reach;
        }
        return _abilities.CheckInOrder(new(_world, _user, _ability, target) { Item = Item, By = _by, HasSpareRange = !_ability.IsImmediate, Weighing = this }, leftOut)
            ?? ((leftOut & AbilityChecks.Reach) == 0 || target is not { } aim ? null : _abilities.CheckSightFromPlace(_world, _user, _ability, aim));
    }

    /// <summary>The <see cref="AbilityAi.Chance"/> of the ability for this user, or 1 without one.</summary>
    public double Chance =>
        _ability.Ai.Chance is not { } chance ? 1
            : Abilities.TryGetConstant(chance, out float always) ? always
            : chance.Evaluate(ScopeFor(default));

    /// <summary>What it is worth to a brain now, apart from whether it can be used.</summary>
    /// <param name="target">What it would be aimed at.</param>
    /// <param name="worth">What it is worth.</param>
    /// <returns>Why it is of no use, or null.</returns>
    public Refusal? Weigh(AbilityTarget target, out AbilityWorth worth)
    {
        worth = default;
        if (TurnsOff)
        {
            return IsOn;
        }
        if (IsEnoughThere)
        {
            return EnoughThere;
        }
        AbilityAi ai = _ability.Ai;
        double weight = 1;
        if (ai.If is not null || ai.Weight is not null)
        {
            FactScope scope = ScopeFor(target.Who);
            bool lacksTarget = !scope.Has(AbilityPlan.Target);
            if (ai.If is { } when && ((lacksTarget && _abilities.RolesIn(when).Contains(AbilityPlan.Target)) || !when.Holds(scope)))
            {
                return _plan.WaitsFor;
            }
            weight = ai.Weight is not { } formula ? 1
                : lacksTarget && _abilities.RolesIn(formula).Contains(AbilityPlan.Target) ? 0
                : formula.Evaluate(scope);
        }
        if (!(weight > 0))
        {
            return NoWeight;
        }
        int reached = ai.Reaches;
        if (_plan.Area is { } area)
        {
            using RentedList<EntityId> found = new();
            area.FindReached(_world, _user, target, Size, found.List);
            reached = CountReached(target, found.List);
        }
        if (reached < ai.Reaches)
        {
            return WouldReach(reached);
        }
        if (ai.Apart is { } meters && IsUsedByGroup(target, meters))
        {
            return UsedByGroup;
        }
        worth = new(weight, reached);
        return null;
    }

    private int CountReached(AbilityTarget target, List<EntityId> found)
    {
        if (IsHostile is not { } isHostile)
        {
            return found.Count;
        }
        int hostile = 0;
        foreach (EntityId who in found)
        {
            hostile += isHostile(_world, _user, who) ? 1 : 0;
        }
        bool countsHostile = hostile > 0 || _plan.AreaCountsEnemiesOnly || target.Who == default || isHostile(_world, _user, target.Who);
        return countsHostile ? hostile : found.Count;
    }

    private static Refusal PriceOfKind(DefinitionId kind) =>
        kind == AbilityReasons.CoolingDown ? CoolingDown
            : kind == AbilityReasons.NotFull ? NotFull
            : kind == AbilityReasons.TooExpensive ? TooExpensive
            : kind == ItemRefusals.NotEnoughItems ? NotEnoughItems
            : AtLimit;

    private static Refusal NoUse(string why) => new(why) { Kind = AbilityReasons.NoUse };

    private static Refusal WouldReach(int reached)
    {
        if (reached is < 0 or >= CachedReaches)
        {
            return NoUse($"it would reach {reached}");
        }
        return WouldReachCache[reached] ??= NoUse($"it would reach {reached}");
    }

    /// <summary>What holds the user back, which does not depend on the target.</summary>
    internal Refusal? Held
    {
        get
        {
            if (!Has(Known.Held))
            {
                field = _abilities.CheckHolds(_world, _user, _ability, _by);
            }
            return field;
        }
        private set;
    }

    /// <summary>Why the user can use nothing of this kind now.</summary>
    internal Refusal? Cannot
    {
        get
        {
            if (!Has(Known.Cannot))
            {
                field = _abilities.CheckUser(_world, _user, _ability);
            }
            return field;
        }
        private set;
    }

    /// <summary>The cooldown, the costs and the limit of what it leaves behind.</summary>
    internal Refusal? Price
    {
        get
        {
            if (!Has(Known.Price))
            {
                _price = SaysWhy && !IgnoresCooldown ? _abilities.Prices.CheckPrice(_world, _user, _ability)
                    : _abilities.Prices.PriceAllows(_world, _user, _ability, IgnoresCooldown, out DefinitionId kind) ? null
                    : PriceOfKind(kind);
            }
            return _price;
        }
    }

    private bool IsEnoughThere
    {
        get
        {
            if (!Has(Known.IsEnoughThere))
            {
                _isEnoughThere = _abilities.Prices.LimitOf(_world, _user, _ability) is { } limit && Abilities.CountLeft(_world, _user, _ability) >= limit;
            }
            return _isEnoughThere;
        }
    }

    private float Least
    {
        get
        {
            if (!Has(Known.Least))
            {
                _least = _abilities.Evaluate(_ability.Range!.Least!, _world, _user, _ability);
            }
            return _least;
        }
    }

    private AreaSize Size
    {
        get
        {
            if (!Has(Known.Size))
            {
                _size = _plan.Area!.GetSize(_world, _user);
            }
            return _size;
        }
    }

    // Whether what one of the flags stands for was found, and if not, that it is found now.
    private bool Has(Known what)
    {
        bool has = (_known & what) != 0;
        _known |= what;
        return has;
    }

    internal Refusal? CheckNeeds(AbilityTarget? target) =>
        _plan.Needs.Length == 0 ? null : _abilities.CheckNeeds(_ability, ScopeFor(target?.Who ?? default), target is not null);

    private FactScope ScopeFor(EntityId target)
    {
        if (target == default || !_world.Exists(target))
        {
            return _scopeWithoutTarget ??= _abilities.RentScopeOf(_world, _user, target: null, _ability);
        }
        if (_scopeOfTarget is null)
        {
            _scopeOfTarget = _abilities.RentScopeOf(_world, _user, target, _ability);
        }
        else
        {
            _scopeOfTarget.Rebind(AbilityPlan.Target, target);
        }
        return _scopeOfTarget;
    }

    internal Refusal? CheckLeast(AbilityTarget target) =>
        _ability.Range?.Least is not null && !Abilities.IsForOneself(_user, target) && !_abilities.IsInDirection(_ability, target)
            && AbilityReach.Between(_world, _user, target) is { } distance && distance < _abilities.FromBodyToBody(_world, _user, _ability, target, Least, isLeast: true)
            ? Abilities.TooNear
            : null;

    private bool IsUsedByGroup(AbilityTarget target, float meters)
    {
        if (!_hasFoundGroup)
        {
            _hasFoundGroup = true;
            _ownTarget = FindUsesOfGroup(_ofGroup);
        }
        if (_ofGroup.Count == 0)
        {
            return false;
        }
        NavigationPlace? place = AbilityReach.PlaceOf(_world, target);
        bool isOnTheWay = _ownTarget == target;
        foreach ((AbilityTarget other, NavigationPlace? there, bool givesWay) in _ofGroup)
        {
            if (isOnTheWay && givesWay)
            {
                continue;
            }
            if ((other.Who != default && other.Who == target.Who)
                || (there is { } at && place is { } here && Vector3.Distance(at.Position, here.Position) <= meters))
            {
                return true;
            }
        }
        return false;
    }

    // Gives what the user aims it at, or null. If two are on their way with it to the same target, whoever joined first goes on, or both
    // would give way. Of two who are not in one group it is whoever was created first. To another target nobody gives way.
    private AbilityTarget? FindUsesOfGroup(List<(AbilityTarget Target, NavigationPlace? Place, bool GivesWay)> found)
    {
        using RentedList<EntityId> members = new();
        if (_world.TryGetGroup(_user, out EntityId group))
        {
            _world.FindMembers(group, members.List);
        }
        else if (_others.Count == 0)
        {
            return null;
        }
        using RentedList<EntityId> rented = new();
        List<EntityId> rules = rented.List;
        AbilityTarget? own = FindUse(_user, rules, out _);
        bool isFirst = false;
        foreach (EntityId member in members.List)
        {
            if (member == _user)
            {
                isFirst = true;
            }
            else if (FindUse(member, rules, out bool isUnderWay) is { } other)
            {
                found.Add((other, AbilityReach.PlaceOf(_world, other), isFirst && !isUnderWay));
            }
        }
        foreach (EntityId one in _others)
        {
            if (FindUse(one, rules, out bool isUnderWay) is { } other)
            {
                found.Add((other, AbilityReach.PlaceOf(_world, other), _user.WasCreatedBefore(one) && !isUnderWay));
            }
        }
        return own;
    }

    /// <summary>What somebody aims the ability at who uses it or has the order to, or null.</summary>
    private AbilityTarget? FindUse(EntityId who, List<EntityId> rules, out bool isUnderWay)
    {
        isUnderWay = false;
        AbilityTarget? target = null;
        _world.FindRules(who, rules);
        foreach (EntityId rule in rules)
        {
            switch (_world.GetParameters(rule))
            {
                case AbilityAction action when action.Ability.Id == _ability.Id && _world.IsAwake(rule):
                    isUnderWay = true;
                    return action.Target;
                case UseAbility order when order.Ability.Id == _ability.Id && _world.IsAwake(rule):
                    isUnderWay |= UseOrders.IsRunningIn(_world, rule);
                    target = order.Target;
                    break;
            }
        }
        return target;
    }
}

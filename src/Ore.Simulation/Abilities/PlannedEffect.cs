// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Physics.Shapes;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Commands;
using Ore.Simulation.Definitions;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Something that an ability does, with its names found.</summary>
internal sealed class PlannedEffect : IActionGiver
{
    internal const float FullCircle = 360;

    // In square metres.
    internal const float LeastWay = 1e-6f;

    private const float AngleSlack = 1e-5f;

    private static readonly IReadOnlyDictionary<string, float?> NoNumbers = new Dictionary<string, float?>();

    // What a blow is refused for without a rule: it came too late, or whoever strikes cannot any more.
    private static readonly DefinitionId[] NotByRules =
        [new("ore:dead"), new("ore:away"), new("ore:not-up"), ItemRefusals.NotInUse, Refusal.Gone.Kind, Refusal.NotTargetable.Kind, Refusal.Dropped.Kind, Refusal.Failed.Kind];

    private readonly AbilityEffect _effect;
    private readonly AbilityDefinition _ability;
    private readonly Abilities _abilities;
    private readonly PlannedAction? _action;
    private readonly int _index;
    private readonly bool _isInArea;

    // The chain or the delay around it, whose turns its numbers are kept for, or null.
    private readonly PlannedEffect? _around;
    private string[]? _whenRoles;
    private string[]? _roles;

    /// <param name="abilities">The abilities.</param>
    /// <param name="ability">The one that does it.</param>
    /// <param name="effect">What it does.</param>
    /// <param name="before">Those before it in the same list and those around it, so that a shot can keep the numbers of each.</param>
    /// <param name="isInArea">Whether it happens for each in an area.</param>
    /// <param name="around">The chain or the delay that it is in, or null.</param>
    public PlannedEffect(Abilities abilities, AbilityDefinition ability, AbilityEffect effect, List<PlannedEffect> before, bool isInArea = false, PlannedEffect? around = null)
    {
        (_abilities, _ability, _effect, _isInArea, _around) = (abilities, ability, effect, isInArea, around);
        _index = before.Count;
        before.Add(this);
        Shooting = effect.Shoot is { } shoot ? new PlannedShooting(abilities, ability, shoot, _index) : null;
        Inner = effect.Chain is { } link
            ? [.. link.Do.Select(one => new PlannedEffect(abilities, ability, one, before, around: this))]
            : effect.Delayed is { } delayed ? [.. delayed.Do.Select(one => new PlannedEffect(abilities, ability, one, before, around: this))]
            : [.. effect.Area?.Do.Select(one => new PlannedEffect(abilities, ability, one, before, isInArea: true, around)) ?? effect.Shoot?.OnHit.Select(one => new PlannedEffect(abilities, ability, one, before)) ?? []];
        Area = effect.Area is { } area ? new PlannedArea(abilities, ability, area, _index, this) : null;
        Chain = effect.Chain is { } chain ? new PlannedChain(abilities, ability, chain, _index, this) : null;
        Delay = effect.Delayed is { } delay ? new PlannedDelay(abilities, ability, delay, _index, this) : null;
        Giving = effect.Gives is not null || effect.Harms is not null ? new PlannedGiving(abilities, ability, effect, _index, this) : null;
        _action = IsOwn ? null : new PlannedAction(
            effect, abilities.Names, abilities.Commands, abilities.Options.Levels, everybody: null, isInArea ? CommandPlaces.PointAndMiddle : CommandPlaces.Point, (CombatRules.Source, AbilityPlan.User));
        OnlyCommandsHeld = _action?.Command?.Roles.Contains(AbilityPlan.Held) == true && NameReader(AbilityPlan.Held) is null;
        HasNumberOfTarget = Reads(AbilityPlan.Target);
        HasNumberOfPoint = Reads(AbilityPlan.Point);
        HasNumberOfItem = Reads(ItemInUse.RoleName);
        HasNumberOfHarm = Reads(AnsweredHarm.RoleName);
        StrikesInHand = (effect.Strike is { Harm: null } || (effect.Area is { Speed: null } && Inner.Any(static one => one.StrikesInHand))) && !Roles.Contains(ItemInUse.RoleName);
        InnerReadTurn = Inner.Any(static one => one.Roles.Contains(ChainTurn.RoleName) || (one._effect.Area is not null && one.InnerReadTurn));
    }

    public AbilityEffect Effect => _effect;

    /// <summary>Its shots, or null if it shoots nothing.</summary>
    public PlannedShooting? Shooting { get; }

    /// <summary>What it gives, or does as harm over time, or null if it does neither.</summary>
    public PlannedGiving? Giving { get; }

    /// <summary>Its area, or null if it has none.</summary>
    public PlannedArea? Area { get; }

    /// <summary>Its chain, or null if it is none.</summary>
    public PlannedChain? Chain { get; }

    /// <summary>What it does later, or null if it does all now.</summary>
    public PlannedDelay? Delay { get; }

    /// <summary>Whether it strikes with a weapon in hand, or has such a strike in an area without a speed. It happens at each blow of a swing. What reads the item of the use is
    /// not among them, since the item can be used up by the next blow.</summary>
    public bool StrikesInHand { get; }

    /// <summary>Whether it is done in a call of its own, since it reads what an effect before it, or what others did about that, may have changed.</summary>
    public bool WaitsForItsTurn { get; private set; }

    private bool ChangesAnything => _effect.Delayed is null && (_effect.Area is null && _effect.Chain is null ? !OnlyShows : ChangesForEach);

    private bool ChangesForEach => Inner.Any(static effect => effect.ChangesAnything);

    /// <summary>Finds which effects of a list wait for their turn.</summary>
    /// <param name="effects">The list.</param>
    /// <param name="isKept">Whether a shot does them, with the numbers that it has kept.</param>
    /// <param name="isForEach">Whether they are done for one after the other, so that those before have had the whole list.</param>
    public static void FindTurns(IReadOnlyList<PlannedEffect> effects, bool isKept, bool isForEach = false)
    {
        bool hasChanged = false;
        bool changesForOthers = isForEach && effects.Any(static effect => effect.ChangesAnything);
        foreach (PlannedEffect effect in effects)
        {
            effect.WaitsForItsTurn = (hasChanged && effect.ReadsAnything(isKept)) || (changesForOthers && effect.ReadsAnything(isKept, apartFrom: AbilityPlan.Target));
            hasChanged |= effect.ChangesAnything;
            FindTurns(effect.Inner, isKept || effect.Effect.Area?.Speed is not null || effect.Effect.Chain is not null || effect.Effect.Delayed is not null, isForEach: effect.Effect.Area is not null);
        }
    }

    // In doubt it does. A role that it only names is no reason, since whoever is gone by then is refused as it lands.
    private bool ReadsAnything(bool isKept, string? apartFrom = null)
    {
        if ((_effect.When is { } when && ReadsAnything(when.Variables, when.Functions, apartFrom)) || (_effect.Chance is { } chance && ReadsAnything(chance.Variables, chance.Functions, apartFrom)))
        {
            return true;
        }
        if (_effect.Strike is { } strike)
        {
            return (!isKept || HasNumberOfHit) && (strike.Harm is null || FormulasRead(apartFrom));
        }
        return _effect.Shoot is not null || _effect.Area is not null || _effect.Chain is not null || _effect.Delayed is not null || (_effect.Command is not null && (!OnlyShows || _action!.Command!.HasFormulas)) || FormulasRead(apartFrom);
    }

    private bool FormulasRead(string? apartFrom) => Formulas.Any(formula => ReadsAnything(formula.Variables, formula.Functions, apartFrom));

    private bool ReadsAnything(IReadOnlyList<int> variables, IReadOnlyList<int> functions, string? apartFrom) =>
        functions.Count > 0 || variables.Any(variable => apartFrom is null || _abilities.Names.RoleOf(_abilities.Names.Variables[variable].Name) != apartFrom);

    /// <summary>What an area does for each, a chain at each turn, a delay each time, or a shot that leaves where another ended, where it ends.</summary>
    public IReadOnlyList<PlannedEffect> Inner { get; }

    /// <summary>Whether one of <see cref="Inner"/> reads which turn it is. In an area it is still the turn of what is around that.</summary>
    public bool InnerReadTurn { get; }

    /// <summary>The roles that it reads or names, without those of <see cref="Inner"/>.</summary>
    public IEnumerable<string> Roles => _action?.Roles
        ?? Formulas.SelectMany(_abilities.RolesIn).Concat(WhenRoles)
            .Concat(_effect.To is { } to ? [to] : []);

    /// <summary>The roles that a chain reads of who can be next.</summary>
    public IEnumerable<string> RolesOfNext =>
        [.. _effect.Chain?.When is { } when ? _abilities.RolesIn(when) : Enumerable.Empty<string>(), .. Prefers.SelectMany(_abilities.RolesIn).Where(static role => role != DrawnNumber.RoleName)];

    /// <summary>The functions that its formulas ask, without those of <see cref="Inner"/>.</summary>
    public IEnumerable<(int Function, DefinitionId Argument)> Calls =>
        new[] { _effect.When, _effect.Chain?.When }.OfType<Condition>().SelectMany(static condition => condition.Calls)
            .Concat(Formulas.Concat(Prefers).Concat(_action?.Command?.Formulas ?? []).Append(_effect.Chance).OfType<Formula>().SelectMany(static formula => formula.Calls));

    private IReadOnlyList<Formula> Prefers => Chain?.Prefers ?? Shooting?.Prefers ?? [];

    private string[] WhenRoles => _whenRoles ??=
        [
            .. _effect.When is { } when ? _abilities.RolesIn(when) : Enumerable.Empty<string>(),
            .. _effect.Chance is { } chance ? _abilities.RolesIn(chance) : Enumerable.Empty<string>(),
        ];

    public bool NeedsTarget => _effect.Strike is not null || _effect.Chain is not null || _effect.Shoot?.From == ShotOrigin.Target || Roles.Contains(AbilityPlan.Target);

    /// <summary>Whether it names <see cref="AbilityPlan.Held"/> in its command, and reads nothing of them.</summary>
    public bool OnlyCommandsHeld { get; }

    public bool HasNumberOfTarget { get; }

    public bool HasNumberOfPoint { get; }

    /// <summary>Whether the point is only read by formulas, or a place of a command, and is not whom it is done to.</summary>
    public bool CanReadPoint => _effect.Command is not null || _effect.To != AbilityPlan.Point;

    public bool HasNumberOfItem { get; }

    public bool HasNumberOfHarm { get; }

    // Such a number is worked out where it is done, and no shot, area or chain keeps it.
    private bool HasNumberOfHit => HasNumberOfTarget || HasNumberOfPoint || HasNumberOfHarm;

    /// <summary>Whether it only shows or plays something, which is no use of an item.</summary>
    public bool OnlyShows => _action?.Command?.OnlyShows == true;

    private bool IsOwn => _effect.Strike is not null || _effect.Shoot is not null || _effect.Area is not null || _effect.Chain is not null || _effect.Delayed is not null || _effect.Harms is not null || _effect.Gives is not null || _effect.Releases is not null;

    private IEnumerable<Formula> Formulas => Members.Select(static member => member.Formula).OfType<Formula>();

    private IEnumerable<(string Name, Formula? Formula)> Members => _effect.Strike is { } strike
        ? (strike.Harm ?? []).SelectMany(static part => new (string, Formula?)[] { ("least", part.Least), ("most", part.Most) })
            .Concat([("push", strike.Push), ("hitChance", strike.HitChance), ("criticalChance", strike.CriticalChance), ("criticalFactor", strike.CriticalFactor)])
        : Giving is { } giving ? giving.Numbers
        :
        [
            ("count", _effect.Shoot?.Count), ("within", _effect.Shoot?.Within), ("most", _effect.Shoot?.Most), ("every", _effect.Shoot?.Every), ("limit", _effect.Shoot?.Limit),
            ("sideways", _effect.Shoot?.Strays?.Sideways), ("upward", _effect.Shoot?.Strays?.Upward), ("chance", _effect.Shoot?.Strays?.Chance),
            .. Area?.Numbers ?? [],
            .. Chain?.Numbers ?? [],
            .. Delay?.Numbers ?? [],
        ];

    /// <summary>What of it reads a role, such as <c>'source.level' in 'when'</c>, or null if no formula does.</summary>
    public string? NameReader(string role)
    {
        foreach ((string member, Condition? condition) in new[] { ("when", _effect.When), ("when", _effect.Chain?.When) })
        {
            if (condition is not null && _abilities.RolesIn(condition).Contains(role))
            {
                return Tell(member, _abilities.Names.FindReader(condition, role));
            }
        }
        IEnumerable<(string Name, Formula? Formula)> formulas = Members.Prepend(("chance", _effect.Chance)).Concat(Prefers.Select(static one => ("prefers", (Formula?)one)));
        foreach ((string member, Formula? formula) in formulas)
        {
            if (formula is not null && _abilities.RolesIn(formula).Contains(role))
            {
                return Tell(member, _abilities.Names.FindReader(formula, role));
            }
        }
        return _action?.Command?.FindReader(role) is { } found ? Tell(found.Parameter, _abilities.Names.FindReader(found.Formula, role)) : null;

        static string Tell(string member, string? name) => name is null ? $"'{member}'" : $"'{name}' in '{member}'";
    }

    public string? FindFault()
    {
        if (PlannedGiving.FindFaultOfTime(_abilities, _effect) is { } fault)
        {
            return fault;
        }
        if (_action is not null)
        {
            return _action.FindFault();
        }
        int kinds = new object?[] { _effect.Strike, _effect.Shoot, _effect.Area, _effect.Chain, _effect.Delayed, _effect.Harms, _effect.Gives, _effect.Releases, _effect.Command, _effect.Attach, _effect.Sets }.Count(static kind => kind is not null);
        return kinds == 1 && _effect is { Shoot: not null, To: not null } ? "The 'to' of a 'shoot' stands within it, and is 'target', 'nearest' or 'among'."
            : kinds > 1 || (_effect.To is not null && _effect.Gives is null && _effect.Harms is null) || _effect.Arguments.Count > 0
                ? "An effect has one of 'strike', 'shoot', 'area', 'chain', 'delayed', 'harms', 'gives', 'releases', 'command', 'attach' and 'sets'."
            : _effect.Chance is { IsConstant: true } chance && chance.Evaluate(null) is not (>= 0 and <= 1) ? "'chance' is from 0 to 1."
            : Giving is { } giving ? giving.FindFault()
            : _effect.Releases is { } circling
                ? _isInArea || _around?._isInArea == true || _around?.Effect.Chain is not null ? "All that circle fly at one target, so 'releases' is neither in an 'area' nor in a 'chain'."
                    : !PlannedShooting.HasOrbits(_abilities.Find(circling))
                        ? $"'{circling}' is no ability whose shots have 'orbits', so nothing of it can be let go." : null
            : _effect.Strike is { Harm: null } && !_abilities.HasWeapons
                ? $"Without 'harm' it needs {nameof(AbilityOptions)}.{nameof(AbilityOptions.GetWeapon)}, which the game has not given, or an entity with a 'weapon'."
            : _effect.Strike is { Harm: not null, Weapons: not StrikeWeapons.First } ? "'weapons' goes without 'harm', since those have their own."
            : Shooting is { } shooting
                ? _around?.Effect.Chain is not null ? "Nothing is shot in a 'chain'."
                    : (_isInArea || _around?._isInArea == true) && _effect.Shoot!.Orbits is not null ? "Shots with 'orbits' circle around the user, so they are not in an 'area'."
                    : shooting.FindFault()
            : Area is { } area ? area.FindFault()
            : Chain is { } chain ? chain.FindFault(isNested: _isInArea || _around?.Chain is not null)
            : Delay is { } delay ? delay.FindFault(_around)
            : null;
    }

    /// <summary>Does it when all before it in its list is done.</summary>
    /// <returns>The shots that are still to come, for <see cref="PlannedShooting.LooseNext"/>, or null if its turn comes later, when <see cref="AbilityActionRule.BeginShots"/> hears of them.</returns>
    public ShotsInTurn? DoInTurn(RuleContext rule, in EffectAim aim)
    {
        if (!WaitsForItsTurn)
        {
            return Start(rule, aim);
        }
        // The answer comes also if the rule has ended since, such as by the death of the user.
        rule.Request(_abilities.WaitForTurn, new EffectTurn(rule.World.Entity)).Then((Effect: this, Aim: aim), static (rule, _, turn) =>
        {
            ShotsInTurn shots = turn.Effect.Start(rule, turn.Aim);
            if (turn.Effect == turn.Effect._abilities.PlanOf(turn.Effect._ability).InTurn)
            {
                AbilityActionRule.BeginShots(rule, turn.Effect._abilities, shots);
            }
        });
        return null;
    }

    /// <summary>Does it now.</summary>
    /// <returns>The shots that are still to come, for <see cref="PlannedShooting.LooseNext"/>.</returns>
    public ShotsInTurn Start(RuleContext rule, in EffectAim aim)
    {
        // A command may hold its scope for its callbacks, so its scope is made. The others are evaluated here and given back.
        if (_action is { Command: not null })
        {
            CommandSetting setting = new() { Point = aim.Aimed, Middle = aim.Middle, Share = aim.Share, IsReaction = aim.IsUnanswered, Source = aim.MadeBy ?? default, User = aim.MadeBy ?? aim.User, Ability = _ability.Id, Kept = aim.Shot?.Numbers?[_index] };
            FactScope made = _abilities.ScopeOf(rule.World, aim.User, aim.Target, _ability, aim.Maker);
            if (OnlyCommandsHeld && rule.World.TryFindLiftedBy(aim.MadeBy ?? aim.User, out EntityId held))
            {
                made = _abilities.AddHeld(made, held);
            }
            aim.LendTo(made);
            if (_action.Start(rule, made, aim.MadeBy ?? aim.User, this, setting) && !OnlyShows)
            {
                aim.Item?.UseAll();
            }
            return default;
        }
        FactScope scope = _abilities.RentScopeOf(rule.World, aim.User, aim.Target, _ability, aim.Maker);
        FactScope read = aim.FormulaUser == aim.User ? scope : _abilities.RentScopeOf(rule.World, aim.FormulaUser, aim.Target, _ability, aim.Maker);
        aim.LendTo(scope);
        aim.LendTo(read);
        try
        {
            return Do(rule, aim, scope, read);
        }
        finally
        {
            if (read != scope)
            {
                read.Return();
            }
            scope.Return();
        }
    }

    // The first scope says who is who, and formulas read the second.
    private ShotsInTurn Do(RuleContext rule, in EffectAim aim, FactScope scope, FactScope read)
    {
        if (_action is not null)
        {
            if (_action.Start(rule, scope, aim.MadeBy ?? aim.User, this, setting: null, aim.User, _ability.Id, aim.MadeBy))
            {
                aim.Item?.UseAll();
            }
        }
        else if (!WhenHolds(read) || !_effect.Draw(rule, read))
        {
            return default;
        }
        else if (_effect.Strike is { } strike)
        {
            if (scope.Has(AbilityPlan.Target))
            {
                aim.Item?.UseAll();
            }
            Strike(rule, strike, aim, read);
        }
        else if (!scope.Has(AbilityPlan.User) && (_effect.Shoot is not null ? !IsOfHit : aim.Shot is null && (_effect.Area is not null || _effect.Chain is not null || _effect.Delayed is not null)))
        {
            return default;
        }
        else if (Shooting is { } shooting)
        {
            if ((aim.Shot?.Shots is not null && !_abilities.CanShoot(rule.World, aim.User)) || !shooting.HasPlace(rule.World))
            {
                return default;
            }
            aim.Item?.UseAll();
            if (!IsOfHit)
            {
                return shooting.Loose(rule, aim, scope);
            }
            shooting.Split(rule, aim);
        }
        else if (Giving is { } giving)
        {
            giving.Begin(rule, aim, scope, read);
        }
        else if (_effect.Releases is { } circling)
        {
            Release(rule, circling, aim);
        }
        else if (Chain is { } chain)
        {
            chain.Begin(rule, aim, scope);
        }
        else if (Delay is { } delay)
        {
            delay.Begin(rule, aim, scope, read);
        }
        else
        {
            Area!.Begin(rule, aim, scope);
        }
        return default;
    }

    public void Follow<TOutcome>(Request<TOutcome> request)
        where TOutcome : struct => request.MayBeRefused();

    public void FollowRule(RuleContext rule, in Attach attach) => rule.Attach(attach, out _).MayBeRefused();

    public void Report(RuleContext rule, Refusal why)
    {
    }

    /// <summary>Whether its condition holds. Without somebody that it reads, such as the user who is gone or the target of a shot that hit nobody, it does not.</summary>
    internal bool WhenHolds(FactScope scope)
    {
        foreach (string role in WhenRoles)
        {
            if (!scope.Has(role))
            {
                return false;
            }
        }
        return _effect.When?.Holds(scope) != false;
    }

    /// <summary>How likely it is done, which is 0 if its condition does not hold, or null if that reads somebody or something that is not known yet, such as the target.</summary>
    internal double? GetChance(FactScope scope)
    {
        foreach (string role in WhenRoles)
        {
            if (!scope.Has(role))
            {
                return null;
            }
        }
        return _effect.When?.Holds(scope) == false ? 0 : Math.Clamp(_effect.Chance?.Evaluate(scope) ?? 1, 0, 1);
    }

    // As a shot does, they fly the way that the user looks if the target is the user.
    private void Release(RuleContext rule, DefinitionId circling, in EffectAim aim)
    {
        WorldView world = rule.World;
        using RentedList<EntityId> shots = new();
        PlannedShooting.FindOrbiting(world, aim.User, _abilities.Find(circling)!, index: null, shots.List);
        foreach (EntityId shot in shots.List)
        {
            Projectile flying = world.GetProjectile(shot);
            float speed = flying.Circle!.Value.Radius * Math.Abs(flying.Circle.Value.RadiansPerSecond);
            Vector3 velocity = aim.Target == aim.User ? Forward(world, aim.User) * speed
                : ProjectileAim.TryFind(flying.Position, aim.Point, speed, flying.Gravity, out Vector3 found, out _) ? found
                : ProjectileAim.FindFarthest(flying.Position, aim.Point, speed);
            aim.Item?.UseAll();
            rule.ChangeProjectile(new ChangeProjectile(shot, velocity)
            {
                Target = aim.Target == aim.User ? default : aim.Target,
                Seconds = _abilities.Options.Entities.TryGet(world, shot, out EntityDefinition? kind) ? kind.Projectile?.Seconds : null,
                ForgetsStruck = true,
            }).MayBeRefused();
        }
    }

    private bool Reads(string role) => Formulas.Any(formula => _abilities.RolesIn(formula).Contains(role));

    internal static bool IsTime(float seconds) => seconds > 0 && float.IsFinite(seconds);

    /// <summary>Whether everybody is there whom it names or reads.</summary>
    internal bool HasRoles(FactScope scope)
    {
        _roles ??= [.. Roles];
        foreach (string role in _roles)
        {
            if (!scope.Has(role))
            {
                return false;
            }
        }
        return true;
    }

    private void Strike(RuleContext rule, AbilityStrike strike, in EffectAim aim, FactScope scope)
    {
        if (!scope.Has(AbilityPlan.Target))
        {
            return;
        }
        if (aim.Shot?.Blows?[_index] is { Numbers: { } kept } keeps)
        {
            if (keeps.Push is not null || scope.Has(AbilityPlan.User) || !Reads(AbilityPlan.User))
            {
                RequestBlow(rule, MakeBlow(rule, aim, new(default, kept), keeps.Push ?? strike.Push!.Evaluate(scope)));
            }
            return;
        }
        if (!scope.Has(AbilityPlan.User))
        {
            return;
        }
        StrikeWeapons weapons = WeaponsOf(strike, isKept: aim.Shot is not null);
        SwungBlow? swung = StrikesInHand && aim.Shot is null ? aim.Blow : null;
        if (swung?.Weapon is not null && weapons == StrikeWeapons.All)
        {
            weapons = StrikeWeapons.First;
        }
        int index = swung?.Weapon is { } named ? Abilities.IndexOf(named) : weapons == StrikeWeapons.Alternate ? _abilities.FindNextWeapon(rule.World, aim.User) : 0;
        if (NumbersOf(strike, scope, index) is not { } blow)
        {
            return;
        }
        float push = strike.Push?.Evaluate(scope) ?? 0;
        if (aim.Shot is not null)
        {
            blow = blow with { Numbers = _abilities.Options.Life.Release(rule.World, aim.Maker ?? aim.FormulaUser, blow.Weapon, blow.Numbers, _ability.Id, aim.IsReaction) };
        }
        switch (weapons)
        {
            case StrikeWeapons.Alternate:
                RequestBlow(rule, MakeBlow(rule, aim, blow, push)).Then((Effect: this, aim.User, blow.Weapon), static (rule, _, struck) => rule.Request(
                    struck.Effect._abilities.RememberHand, new LastHand(struck.User, Abilities.SlotsOf(rule.World, struck.Weapon))).MayBeRefused());
                break;
            case StrikeWeapons.All:
                StrikeWithEach(rule, strike, aim, blow, push, index);
                break;
            default:
                RequestBlow(rule, MakeBlow(rule, aim, blow, push));
                break;
        }
    }

    /// <summary>With which weapons a strike is made. What a shot has kept is the first one.</summary>
    internal static StrikeWeapons WeaponsOf(AbilityStrike strike, bool isKept) => strike.Harm is null && !isKept ? strike.Weapons : StrikeWeapons.First;

    private void StrikeWithEach(RuleContext rule, AbilityStrike strike, in EffectAim aim, in WeaponBlow blow, float push, int index)
    {
        Strike made = MakeBlow(rule, aim, blow, push);
        (PlannedEffect Effect, AbilityStrike Strike, EffectAim Aim, float Push, int Next, Strike Made) round = (this, strike, aim, push, index + 1, made);
        rule.Request(_abilities.Options.Life.Strike, made)
            .Then(round, static (rule, outcome, struck) =>
            {
                if (!outcome.Change.Dies)
                {
                    struck.Effect.StrikeWithNext(rule, struck.Strike, struck.Aim, struck.Push, struck.Next);
                }
            })
            .IfRefused(round, static (rule, why, struck) =>
            {
                // Whoever is dead or gone is so for every weapon, but a rule may refuse only this one.
                if (struck.Effect.TellIfByRule(rule, struck.Made, why))
                {
                    struck.Effect.StrikeWithNext(rule, struck.Strike, struck.Aim, struck.Push, struck.Next);
                }
            });
    }

    private void StrikeWithNext(RuleContext rule, AbilityStrike strike, in EffectAim aim, float push, int index)
    {
        if (index < MostWeapons && WeaponOf(strike, rule.World, aim.User, index) is { } next)
        {
            StrikeWithEach(rule, strike, aim, next, push, index);
        }
    }

    private bool TellIfByRule(RuleContext rule, in Strike blow, Refusal why)
    {
        bool isByRule = !NotByRules.AsSpan().Contains(why.Kind);
        if (isByRule)
        {
            rule.Request(_abilities.TellStrikeRefused, new StrikeRefused(blow.Source, blow.Target, blow.Means, blow.Ability, blow.IsReaction, why)).MayBeRefused();
        }
        return isByRule;
    }

    private Request<HarmOutcome> RequestBlow(RuleContext rule, in Strike strike)
    {
        Request<HarmOutcome> request = rule.Request(_abilities.Options.Life.Strike, strike);
        request.IfRefused((Effect: this, Blow: strike), static (rule, why, struck) => struck.Effect.TellIfByRule(rule, struck.Blow, why));
        return request;
    }

    private Strike MakeBlow(RuleContext rule, in EffectAim aim, in WeaponBlow blow, float push) =>
        new(aim.Target, aim.MadeBy ?? aim.Source ?? aim.User, blow.Numbers.Scale(aim.Share))
        {
            Means = aim.Shot is null ? blow.Weapon : rule.Owner,
            HasLeft = aim.Shot is not null,
            LeftFrom = aim.Shot?.From,
            Share = StrikesInHand && aim is { Shot: null, Blow: { } swung } ? swung.Share : 1,
            Push = push == 0 ? Vector3.Zero : push * aim.Share * Away(rule.World, aim),
            Ability = _ability.Id,
            IsReaction = aim.IsUnanswered,
            WeaponNumbers = _effect.Strike!.Harm is not null || aim.IsUnanswered ? null
                : aim.Shot is { } shot ? shot.WeaponNumbers
                : _abilities.FindAnsweredNumbers(rule.World, aim.User, blow.Weapon),
        };

    private const int MostWeapons = SlotNames.Most;

    /// <summary>What a shot keeps of some effects, with their numbers now. The arrays are made at their size, since a blow is large.</summary>
    /// <param name="plan">The ability.</param>
    /// <param name="effects">All effects of a list, in their order.</param>
    /// <param name="scope">Who has which role.</param>
    /// <param name="user">Who uses it.</param>
    /// <param name="isReaction">Whether an event has started it.</param>
    /// <param name="from">Where it leaves from.</param>
    /// <param name="around">The chain or the delay whose effects alone are kept, for one turn, or null for those that are in none.</param>
    internal static AbilityShot Keep(AbilityPlan plan, IReadOnlyList<PlannedEffect> effects, FactScope scope, EntityId user, bool isReaction, BlowStart from, PlannedEffect? around = null)
    {
        KeptBlow[]? blows = null;
        AreaSize[]? areas = null;
        EntityId weapon = default;
        IReadOnlyDictionary<string, float>? weaponNumbers = null;
        IReadOnlyDictionary<string, float?>[]? numbers = null;
        KeptChain?[]? chains = null;
        KeptDelay?[]? delays = null;
        KeptGift?[]? gifts = null;
        KeptShots?[]? shots = null;
        int[]? counts = null;
        float[]? within = null;
        for (int index = 0; index < effects.Count; index++)
        {
            PlannedEffect effect = effects[index];
            if (effect._around != around)
            {
                continue;
            }
            if (effect.Chain is { } chain)
            {
                chains ??= new KeptChain?[effects.Count];
                chains[index] = chain.Keep(plan, effects, scope, user, isReaction, from);
            }
            if (effect.Delay is { } delay)
            {
                delays ??= new KeptDelay?[effects.Count];
                delays[index] = delay.Keep(plan, effects, scope, user, isReaction, from);
            }
            if (effect.Shooting is { } split && effects == plan.Kept)
            {
                counts ??= new int[effects.Count];
                counts[index] = split.KeepCount(scope);
                if (split.SeeksNearest)
                {
                    within ??= new float[effects.Count];
                    within[index] = split.KeepWithin(scope);
                }
            }
            else if (effect.Shooting is { } later && around is not null)
            {
                shots ??= new KeptShots?[effects.Count];
                shots[index] = later.Keep(plan, scope, user, isReaction, from);
            }
            if (effect.Giving is { KeepsNumbers: true } giving)
            {
                gifts ??= new KeptGift?[effects.Count];
                gifts[index] = giving.Keep(scope);
            }
            if (effect._action?.Command is { HasFormulas: true } command)
            {
                numbers ??= [.. Enumerable.Repeat(NoNumbers, effects.Count)];
                numbers[index] = command.KeepNumbers(scope, static role => role is AbilityPlan.Target or AbilityPlan.Point or AnsweredHarm.RoleName);
            }
            if (effect._effect.Strike is { } strike)
            {
                blows ??= new KeptBlow[effects.Count];
                blows[index] = effect.KeepBlow(strike, scope, isReaction);
            }
            if (effect.Area is { } area)
            {
                areas ??= new AreaSize[effects.Count];
                areas[index] = area.GetSize(scope.World, user, scope);
            }
            weapon = weapon == default ? effect.KeepWeapon(scope) : weapon;
            if (!isReaction && effect._effect.Strike is { Harm: null })
            {
                weaponNumbers ??= effect._abilities.FindAnsweredNumbers(scope.World, user, weapon);
            }
        }
        return new(plan.Reference, user, isReaction, blows, areas ?? plan.NoAreasOf(effects), weapon, from) { Maker = scope.Has(AbilityPlan.Maker) ? scope[AbilityPlan.Maker] : null, Numbers = numbers, Chains = chains, Delays = delays, Shots = shots, Gifts = gifts, Counts = counts, Within = within, WeaponNumbers = weaponNumbers };
    }

    // Once for all turns if nothing in them reads which it is.
    internal AbilityShot[] KeepTurns(int most, AbilityPlan plan, IReadOnlyList<PlannedEffect> effects, FactScope scope, EntityId user, bool isReaction, BlowStart from)
    {
        var turns = new AbilityShot[InnerReadTurn ? most : 1];
        ILentRole? lent = scope.Lent;
        for (int index = 0; index < turns.Length; index++)
        {
            scope.Lent = ChainTurn.Of(index + 1);
            turns[index] = Keep(plan, effects, scope, user, isReaction, from, this);
        }
        scope.Lent = lent;
        return turns;
    }

    internal static float NotBelowZero(float value) => value > 0 && float.IsFinite(value) ? value : 0;

    private KeptBlow KeepBlow(AbilityStrike strike, FactScope scope, bool isReaction)
    {
        // A weapon has numbers of its own, so only the push of its blow can read the hit.
        if (HasNumberOfHit && strike.Harm is not null)
        {
            return default;
        }
        return ReleaseBlow(strike, scope, 0, isReaction) is { } blow ? new(blow.Numbers, HasNumberOfHit ? null : strike.Push?.Evaluate(scope) ?? 0) : default;
    }

    /// <summary>The blow of a strike with one of the weapons as it leaves its user, or null if there is no such weapon.</summary>
    internal WeaponBlow? ReleaseBlow(AbilityStrike strike, FactScope scope, int weapon, bool isReaction) =>
        NumbersOf(strike, scope, weapon) is { } blow ? blow with { Numbers = _abilities.Options.Life.Release(scope.World, SourceIn(scope), blow.Weapon, blow.Numbers, _ability.Id, isReaction) } : null;

    /// <summary>Whose deed it is.</summary>
    internal static EntityId SourceIn(FactScope scope) => scope[scope.Has(AbilityPlan.Maker) ? AbilityPlan.Maker : AbilityPlan.User];

    private EntityId KeepWeapon(FactScope scope) =>
        _effect.Strike is { Harm: null } ? _abilities.FindWeapon(scope.World, scope[AbilityPlan.User], 0) ?? default : default;

    private bool IsOfHit => _abilities.PlanOf(_ability).Kept is var kept && _index < kept.Count && kept[_index] == this;

    internal AbilityShot KeepFor(in EffectAim aim, FactScope scope, BlowStart from, out bool isOfHit)
    {
        AbilityPlan plan = _abilities.PlanOf(_ability);
        isOfHit = IsOfHit;
        return aim.Kept ?? (aim.Shot ?? Keep(plan, plan.All, scope, aim.User, aim.IsReaction, from)).Answering(aim.Harm);
    }

    internal static IReadOnlyList<RuleParameters> Carry(RuleContext rule, in EffectAim aim, BlowStart from) =>
        aim.Shot is null ? CombatRules.CarryBonuses(rule.World, aim.MadeBy ?? aim.User, from) : FindCarried(rule.World, rule.Owner, aim.User);

    /// <summary>How good somebody is, who is the target of the scope.</summary>
    /// <param name="prefers">The formulas.</param>
    /// <param name="scope">Who is who.</param>
    /// <param name="random">What the number of <see cref="DrawnNumber"/> is drawn from, or null if no formula reads it, so that nothing is drawn.</param>
    internal static double Score(Formula[] prefers, FactScope scope, RandomNumbers? random)
    {
        scope.Drawn = random?.NextDouble() ?? 0;
        double score = 0;
        foreach (Formula formula in prefers)
        {
            double part = formula.Evaluate(scope);
            // Without this, two that are infinite could not be compared.
            score += double.IsFinite(part) ? part : 0;
        }
        return score;
    }

    // A reaction is that of whoever shot it, so it does not go on with the shot of somebody else.
    internal static List<RuleParameters> FindCarried(WorldView world, EntityId shot, EntityId user)
    {
        List<RuleParameters> carried = [];
        FindCarried(world, shot, user, leavesFrom: null, carried);
        return carried;
    }

    /// <summary>Adds what a shot carries for the next one of the same user.</summary>
    /// <param name="world">The world.</param>
    /// <param name="shot">The shot.</param>
    /// <param name="user">Whose next one it is.</param>
    /// <param name="leavesFrom">Where the next one leaves from, or null if it goes on with that of the shot.</param>
    /// <param name="carried">Gets it.</param>
    internal static void FindCarried(WorldView world, EntityId shot, EntityId user, BlowStart? leavesFrom, List<RuleParameters> carried)
    {
        using RentedList<EntityId> rules = new();
        world.FindRules(shot, rules.List);
        BlowStart? bonusFrom = leavesFrom ?? (world.TryGetProjectile(shot, out Projectile flying) ? flying.FindBlowOrigin(world) : null);
        foreach (EntityId rule in rules.List)
        {
            RuleParameters one = world.GetParameters(rule);
            if (one is HarmBonus bonus)
            {
                carried.Add(bonusFrom is { } at ? bonus with { From = at } : bonus);
            }
            else if (one is ShotReaction reaction && reaction.Kept.User == user)
            {
                carried.Add(leavesFrom is { } from ? reaction with { Kept = reaction.Kept.LeavingFrom(from) } : reaction);
            }
        }
    }

    /// <summary>Whether a direction, made level, is within an angle in degrees around another one of length 1. What goes straight up or down, or nowhere, is in no direction and so within.</summary>
    internal static bool IsWithin(float angle, Vector3 there, Vector3 way)
    {
        Vector3 level = there with { Y = 0 };
        return angle >= FullCircle || level.LengthSquared() <= LeastWay || Vector3.Dot(Vector3.Normalize(level), way) >= MathF.Cos(angle * MathF.PI / FullCircle) - AngleSlack;
    }

    private WeaponBlow? WeaponOf(AbilityStrike strike, WorldView world, EntityId user, int index) =>
        _abilities.GetWeapon(world, user, index) is { } weapon
            ? weapon with { Numbers = weapon.Numbers with { CanBeCritical = weapon.Numbers.CanBeCritical && strike.CanBeCritical } }
            : null;

    private WeaponBlow? NumbersOf(AbilityStrike strike, FactScope scope, int weapon)
    {
        if (strike.Harm is null)
        {
            return WeaponOf(strike, scope.World, scope[AbilityPlan.User], weapon);
        }
        HarmList<HarmRange> parts = default;
        for (int index = 0; index < strike.Harm.Count; index++)
        {
            parts.Add(strike.Harm[index].WorkOut(scope));
        }
        return new(default, new BlowNumbers(parts, strike.HitChance?.Evaluate(scope) ?? 1, strike.CriticalChance?.Evaluate(scope) ?? 0, strike.CriticalFactor?.Evaluate(scope) ?? 2, strike.CanBeCritical));
    }

    private static Vector3 Away(WorldView world, in EffectAim aim) => TryFindWay(world, aim.User, aim.From, aim.Point) ?? Vector3.Zero;

    internal static Vector3? TryFindWay(WorldView world, EntityId user, Vector3 from, Vector3 to)
    {
        Vector3 way = (to - from) with { Y = 0 };
        return way.LengthSquared() > LeastWay ? Vector3.Normalize(way)
            : world.TryGetPlace(user, out _) ? Forward(world, user)
            : null;
    }

    public static Vector3 Forward(WorldView world, EntityId user)
    {
        float facing = world.GetFacing(user);
        return new Vector3(MathF.Sin(facing), 0, MathF.Cos(facing));
    }

    /// <summary>The space of the target of an ability. What somebody does to themselves is around their body, as all that starts at them.</summary>
    public static bool TryGetAim(WorldView world, EntityId user, EntityId who, out TargetShape target) =>
        who == user ? world.TryGetTarget(who, out target) : world.TryGetAim(who, out target);

    internal static Vector3 AimOf(WorldView world, EntityId user, EntityId who) =>
        TryGetAim(world, user, who, out TargetShape target) ? target.Middle : world.GetPlace(who).Position;

    public static Vector3 MiddleOf(WorldView world, EntityId who) =>
        world.TryGetTarget(who, out TargetShape target) ? target.Middle : world.GetPlace(who).Position;

    /// <summary>The start of what leaves somebody at their middle.</summary>
    internal static BlowStart StartOf(WorldView world, EntityId who) => BlowStart.Of(world, who, MiddleOf(world, who));
}

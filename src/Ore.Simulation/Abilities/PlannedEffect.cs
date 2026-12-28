// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Physics;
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
    // So that the ground does not hide anybody from an area.
    private const float AboveGround = 0.2f;

    private const double LeastMissing = 1e-6;

    internal const float FullCircle = 360;

    // In square metres.
    private const float LeastWay = 1e-6f;

    private const float AngleSlack = 1e-5f;

    private const string GiftStack = "given ";

    // The shortest time in steps, so that a beat is never shorter than a step.
    private const float ShortestTicks = 2;

    private static readonly IReadOnlyDictionary<string, float?> NoNumbers = new Dictionary<string, float?>();

    private readonly AbilityEffect _effect;
    private readonly AbilityDefinition _ability;
    private readonly Abilities _abilities;
    private readonly PlannedAction? _action;
    private readonly int _index;
    private readonly bool _isInArea;
    private readonly bool _keepsGift;
    private readonly bool _hasDelayed;

    // In an area it is still the turn of what is around that.
    private readonly bool _innerReadTurn;

    // The chain or the delay around it, whose turns its numbers are kept for, or null.
    private readonly PlannedEffect? _around;
    private readonly Formula[] _prefers;
    private (Amount What, Formula By)[]? _gives;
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
        _prefers = [.. (effect.Chain?.Prefers ?? effect.Shoot?.Prefers)?.Values ?? []];
        before.Add(this);
        Shooting = effect.Shoot is { } shoot ? new PlannedShooting(abilities, ability, shoot, _index) : null;
        Inner = effect.Chain is { } link
            ? [.. link.Do.Select(one => new PlannedEffect(abilities, ability, one, before, around: this))]
            : effect.Delayed is { } delayed ? [.. delayed.Do.Select(one => new PlannedEffect(abilities, ability, one, before, around: this))]
            : [.. effect.Area?.Do.Select(one => new PlannedEffect(abilities, ability, one, before, isInArea: true, around)) ?? effect.Shoot?.OnHit.Select(one => new PlannedEffect(abilities, ability, one, before)) ?? []];
        _action = IsOwn ? null : new PlannedAction(
            effect, abilities.Names, abilities.Commands, abilities.Options.Levels, everybody: null, isInArea ? CommandPlaces.PointAndMiddle : CommandPlaces.Point, (CombatRules.Source, AbilityPlan.User));
        OnlyCommandsHeld = _action?.Command?.Roles.Contains(AbilityPlan.Held) == true && NameReader(AbilityPlan.Held) is null;
        HasNumberOfTarget = Reads(AbilityPlan.Target);
        HasNumberOfPoint = Reads(AbilityPlan.Point);
        HasNumberOfItem = Reads(ItemInUse.RoleName);
        HasNumberOfHarm = Reads(AnsweredHarm.RoleName);
        _keepsGift = (effect.Gives is not null || effect.Harms is not null) && !HasNumberOfHit && (Reads(AbilityPlan.User) || Reads(AbilityPlan.Maker));
        NeedsShooter = effect.Delayed is not null && Inner.All(static one => one.Shooting is not null);
        _hasDelayed = effect.Area is not null && Inner.Any(static one => one._effect.Delayed is not null || one._hasDelayed);
        _innerReadTurn = Inner.Any(static one => one.Roles.Contains(ChainTurn.RoleName) || (one._effect.Area is not null && one._innerReadTurn));
    }

    public AbilityEffect Effect => _effect;

    /// <summary>Whether a delay does nothing but shoot, so that nothing comes without somebody who shoots.</summary>
    public bool NeedsShooter { get; }

    /// <summary>Its shots, or null if it shoots nothing.</summary>
    public PlannedShooting? Shooting { get; }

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

    /// <summary>The roles that it reads or names, without those of <see cref="Inner"/>.</summary>
    public IEnumerable<string> Roles => _action?.Roles
        ?? Formulas.SelectMany(_abilities.RolesIn).Concat(WhenRoles)
            .Concat(_effect.To is { } to ? [to] : []);

    /// <summary>The roles that a chain reads of who can be next.</summary>
    public IEnumerable<string> RolesOfNext =>
        [.. _effect.Chain?.When is { } when ? _abilities.RolesIn(when) : Enumerable.Empty<string>(), .. _prefers.SelectMany(_abilities.RolesIn)];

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
            .Concat([("push", strike.Push), ("hitChance", strike.HitChance), ("criticalChance", strike.CriticalChance)])
        : _effect.Harms is { } wound ? [("amount", wound.Amount), ("over", _effect.Over)]
        : _effect.Gives is { } gives ? gives.Select(static one => (one.Key, (Formula?)one.Value)).Append(("over", _effect.Over))
        :
        [
            ("count", _effect.Shoot?.Count), ("within", _effect.Shoot?.Within), ("most", _effect.Shoot?.Most), ("every", _effect.Shoot?.Every), ("limit", _effect.Shoot?.Limit),
            ("sideways", _effect.Shoot?.Strays?.Sideways), ("upward", _effect.Shoot?.Strays?.Upward), ("chance", _effect.Shoot?.Strays?.Chance),
            ("sphere", _effect.Area?.Sphere), ("length", _effect.Area?.Length), ("width", _effect.Area?.Width), ("height", _effect.Area?.Height),
            ("most", _effect.Chain?.Most), ("within", _effect.Chain?.Within), ("seconds", _effect.Chain?.Seconds),
            ("after", _effect.Delayed?.After), ("every", _effect.Delayed?.Every), ("times", _effect.Delayed?.Times), ("scatter", _effect.Delayed?.Scatter),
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
        IEnumerable<(string Name, Formula? Formula)> formulas = Members.Prepend(("chance", _effect.Chance)).Concat(_prefers.Select(static one => ("prefers", (Formula?)one)));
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
        if (_effect.Over is { } seconds && ((_effect.Gives is null && _effect.Harms is null) || (seconds.IsConstant && !IsTime(seconds.Evaluate(null)))))
        {
            return "'over' is above 0 seconds, and goes with 'gives' and 'harms'.";
        }
        if (_effect.Again is { } again && (_effect.Over is null || (_effect.Harms is null ? again is not (SecondDose.Adds or SecondDose.Extends or SecondDose.Joins) : again is SecondDose.Extends or SecondDose.Joins)))
        {
            return "'again' is 'adds', 'extends' or 'joins', or with 'harms' anything but 'extends' and 'joins', and goes with 'over'.";
        }
        if (_effect.Over is not null && !_abilities.CanGiveOverTime())
        {
            return $"'over' needs {nameof(CombatRules.AddLifeEffects)}, which the game has not called.";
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
            : _effect.Gives is { } gives
                ? gives.Keys.FirstOrDefault(name => !_abilities.Amounts.ContainsKey(name)) is { } amount ? $"The game has no amount '{amount}' for abilities."
                    : gives.Count == 0 ? "It gives nothing."
                    : _effect.To is null ? $"'gives' needs 'to', which is '{AbilityPlan.User}' or '{AbilityPlan.Target}'." : null
            : _effect.Harms is not null
                ? _effect.To is null || _effect.Over is null ? $"'harms' needs 'over', and 'to', which is '{AbilityPlan.User}' or '{AbilityPlan.Target}'." : null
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
            : _effect.Area is { } area
                ? area.Counts.FirstOrDefault(kind => !_abilities.IsKind(kind)) is { } unknown ? _abilities.NameKinds(unknown)
                    : area.Do.Count == 0 ? "The area does nothing."
                    : (area.Sphere is null) == (area.Length is null) || (area.Length is null) != (area.Width is null) || (area.Height is not null && area.Length is null)
                        ? "An 'area' has either 'sphere', or 'length' and 'width', to which 'height' can be added."
                    : area.Length is not null && area.Angle != FullCircle ? "'angle' goes with 'sphere'."
                    : area.AtEdge is not (>= 0 and <= 1) ? "'atEdge' is a share from 0 to 1."
                    : area.Angle is not (> 0 and <= 360) ? "'angle' is above 0 and up to 360 degrees."
                    : area.Speed is null || (area.Speed > 0 && float.IsFinite(area.Speed.Value)) ? null : "'speed' is above 0."
            : _effect.Chain is { } chain ? FindFault(chain)
            : _effect.Delayed is { } delay ? FindFault(delay)
            : null;
    }

    private string? FindFault(AbilityChain chain) =>
        _isInArea || _around?.Effect.Chain is not null ? "A 'chain' is neither in an 'area' nor in another 'chain'."
            : chain.Counts.FirstOrDefault(kind => !_abilities.IsKind(kind)) is { } unknown ? _abilities.NameKinds(unknown)
            : chain.Do.Count == 0 ? "The chain does nothing."
            : chain.Prefers is { Count: 0 } ? "'prefers' has no formula."
            : Abilities.TryGetConstant(chain.Most, out float most) && !(most is >= 1 and <= AbilityChain.MostTurns) ? $"'most' is from 1 to {AbilityChain.MostTurns} turns."
            : Abilities.TryGetConstant(chain.Within, out float within) && !(within >= 0 && float.IsFinite(within)) ? "'within' is not below 0."
            : chain.Seconds is not null && chain.Speed is not null ? "A chain has 'seconds' or 'speed'."
            : chain.Seconds is { } time && Abilities.TryGetConstant(time, out float seconds) && !(seconds >= 0 && float.IsFinite(seconds)) ? "'seconds' is not below 0."
            : chain.Speed is null || (chain.Speed > 0 && float.IsFinite(chain.Speed.Value)) ? null : "'speed' is above 0.";

    private string? FindFault(AbilityDelay delay) =>
        _around is not null ? $"A 'delayed' is not in {(_around.Effect.Chain is not null ? "a 'chain'" : "another 'delayed'")}, also not in an 'area' there."
            : delay.Do.Count == 0 ? "The 'delayed' does nothing."
            : delay.After is null && delay.Every is null && delay.Telegraph is null ? "'delayed' needs 'after', or 'every' and 'times', or a 'telegraph'."
            : delay.Every is null != delay.Times is null ? "'every' and 'times' of a 'delayed' go together."
            : HasNumberOfItem || HasNumberOfHarm ? $"'after', 'every', 'times' and 'scatter' can read only the '{AbilityPlan.User}' and the '{AbilityPlan.Target}'."
            : delay.After is { } after && Abilities.TryGetConstant(after, out float first) && !(first >= 0 && float.IsFinite(first)) ? "'after' is not below 0."
            : delay.Every is { } every && Abilities.TryGetConstant(every, out float between) && !IsTime(between) ? "'every' of a 'delayed' is above 0."
            : delay.Times is { } times && Abilities.TryGetConstant(times, out float count) && !(count >= 1 && count <= MostTimes)
                ? $"'times' is from 1 to {MostTimes}{(_innerReadTurn ? $" where something in 'do' reads '{ChainTurn.Name}', since its numbers are kept for each time" : "")}."
            : delay.Scatter is { } scatter && Abilities.TryGetConstant(scatter, out float far) && !(far > 0 && float.IsFinite(far)) ? "'scatter' is above 0 metres."
            : delay.Telegraph is { Seconds: var stands } && !IsTime(stands) ? "The 'seconds' of a 'telegraph' are above 0."
            : delay.Telegraph is { Create: var sign } && sign.Definition is not { Volume: not null, Body: null, Projectile: null, IsItem: false } ? $"'{sign.Id}' is no sign, since that has a 'volume' and neither a body nor a projectile, and is no item."
            : delay.IsAtPlaces && Inner.Any(static one => one.NeedsTarget) ? "With 'scatter' or a 'telegraph' it happens at a place and has no target, so nothing in 'do' can need one."
            : delay.IsAtPlaces && Inner.Any(static one => one._effect.Area?.Around == AreaMiddle.User) ? "With 'scatter' or a 'telegraph' it happens at a place, so an 'area' in it goes without 'around' of 'user'."
            : delay.Until?.FirstOrDefault(static end => end is not (AbilityPlan.User or AbilityPlan.Target or AbilityPlan.Action)) is { } unknown
                ? $"There is no end '{unknown}'. There are {AbilityPlan.User}, {AbilityPlan.Target} and {AbilityPlan.Action}."
            : null;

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
            if (aim.Shot?.Shots is not null && !_abilities.CanShoot(rule.World, aim.User))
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
        else if (_effect.Harms is { } wound)
        {
            Wound(rule, wound, aim, scope, read);
        }
        else if (_effect.Gives is { } gives)
        {
            Give(rule, gives, aim, scope, read);
        }
        else if (_effect.Releases is { } circling)
        {
            Release(rule, circling, aim);
        }
        else if (_effect.Chain is not null)
        {
            BeginChain(rule, aim, scope);
        }
        else if (_effect.Delayed is not null)
        {
            BeginDelay(rule, aim, scope, read);
        }
        else
        {
            Spread(rule, _effect.Area!, aim, scope);
        }
        return default;
    }

    public void Follow<TOutcome>(Request<TOutcome> request)
        where TOutcome : struct => request.MayBeRefused();

    public void FollowRule(RuleContext rule, in Attach attach) => rule.Attach(attach, out _).MayBeRefused();

    public void Report(RuleContext rule, Refusal why)
    {
    }

    // Without somebody that it reads, such as the user who is gone or the target of a shot that hit nobody, it does not hold.
    private bool WhenHolds(FactScope scope)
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

    private void Give(RuleContext rule, IReadOnlyDictionary<string, Formula> gives, in EffectAim aim, FactScope scope, FactScope read)
    {
        KeptGift? kept = aim.Shot?.Gifts?[_index];
        if (!scope.Has(_effect.To!) || (kept is null && !HasRoles(read)))
        {
            return;
        }
        EntityId to = scope[_effect.To!];
        EntityId source = aim.MadeBy ?? (scope.Has(AbilityPlan.User) ? aim.User : default);
        foreach ((string name, Formula by) in gives)
        {
            float given = kept?.By.GetValueOrDefault(name) ?? by.Evaluate(read);
            if (_effect.Over is { } over)
            {
                aim.Item?.Await();
                // What came before it in the list has arrived by then, and is no longer missing.
                rule.Request(_abilities.NoteAmount, new AmountNoted(to, _abilities.Amounts[name]))
                    .Then((Effect: this, aim.Item, Source: source, Given: (double)given, Seconds: kept?.Over ?? over.Evaluate(read)), static (rule, noted, gift) =>
                        gift.Effect.GiveOverTime(rule, noted.Who, noted.Amount, gift.Given, gift.Seconds, gift.Source, gift.Item))
                    .IfRefused(aim.Item, static (_, _, item) => item?.Hear(0, 0));
            }
            else if (_abilities.Amounts[name] is Life life)
            {
                Request<HealOutcome> heal = rule.Request(life.Heal, new Heal(to, Math.Max(0, given)) { Source = source, Ability = _ability.Id }).MayBeRefused();
                if (aim.Item is { } used)
                {
                    used.Await();
                    heal.Then(used, static (_, outcome, used) => used.Hear(outcome.LifeGained, outcome.Amount))
                        .IfRefused(used, static (_, _, used) => used.Hear(0, 0));
                }
            }
            else
            {
                Amount amount = _abilities.Amounts[name];
                if (aim.Item is { } used)
                {
                    used.Await();
                    rule.Request(_abilities.NoteAmount, new AmountNoted(to, amount))
                        .Then(used, static (rule, noted, used) => used.Before = rule.World.Get(noted.Who, noted.Amount)).MayBeRefused();
                    rule.ChangeAmount(new(to, amount, given) { Source = source })
                        .Then((Item: used, Who: to, Amount: amount), static (rule, change, to) => to.Item.Hear(rule.World.Get(to.Who, to.Amount) - to.Item.Before, change))
                        .IfRefused(used, static (_, _, used) => used.Hear(0, 0));
                }
                else
                {
                    rule.ChangeAmount(new(to, amount, given) { Source = source }).MayBeRefused();
                }
            }
        }
    }

    private void Wound(RuleContext rule, AbilityWound wound, in EffectAim aim, FactScope scope, FactScope read)
    {
        KeptGift? kept = aim.Shot?.Gifts?[_index];
        if (!scope.Has(_effect.To!) || (kept is null && !HasRoles(read)))
        {
            return;
        }
        float amount = (kept?.By[KeptGift.Harm] ?? wound.Amount.Evaluate(read)) * aim.Share;
        if (!(amount > 0))
        {
            return;
        }
        float seconds = kept?.Over ?? _effect.Over!.Evaluate(read);
        if (!IsTime(seconds))
        {
            rule.ReportError($"'{_effect.Over}' of '{_ability.Id}' is {seconds} seconds, so it does no harm.");
            return;
        }
        aim.Item?.UseAll();
        EntityId source = aim.MadeBy ?? aim.Source ?? (scope.Has(AbilityPlan.User) ? aim.User : default);
        rule.Attach(new Attach(scope[_effect.To!], DoseOf(wound, amount, MathF.Max(seconds, ShortestTicks / rule.World.TicksPerSecond))) { Source = source, Ability = _ability.Id }, out _)
            .MayBeRefused();
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private HarmOverTime DoseOf(AbilityWound wound, float sum, float seconds)
    {
        int beats = BeatsIn(seconds);
        return new HarmOverTime(Formula.FromNumber(sum / beats))
        {
            Kind = wound.Kind,
            Seconds = seconds,
            // Never later than the end, or the last beat would be lost.
            Every = MathF.BitDecrement(seconds / beats),
            Again = _effect.Again ?? SecondDose.Adds,
            Stack = wound.Stack,
        };
    }

    private static bool IsTime(float seconds) => seconds > 0 && float.IsFinite(seconds);

    private static int BeatsIn(float seconds) => (int)Math.Clamp(MathF.Round(seconds), 1, int.MaxValue);

    // Of an item only the share is taken that is missing now, less what is still coming, so that a second potion gives no more than the rest.
    private void GiveOverTime(RuleContext rule, EntityId to, Amount amount, double given, float seconds, EntityId source, ItemInUse? item)
    {
        WorldView world = rule.World;
        double share = given > 0 ? 1 : 0;
        if (share > 0 && !IsTime(seconds))
        {
            rule.ReportError($"'{_effect.Over}' of '{_ability.Id}' is {seconds} seconds, so it gives nothing.");
            share = 0;
        }
        if (item is { IsByAmount: true } && share > 0)
        {
            int beats = BeatsIn(seconds);
            double arriving = world.GetArriving(to, amount, given / beats, source) * beats;
            share = arriving > 0 ? Math.Clamp(FindMissing(world, to, amount) / arriving, 0, 1) : 0;
        }
        if (share <= 0)
        {
            item?.Hear(0, 0);
            return;
        }
        rule.Attach(new Attach(to, DoseOf(amount, given * share, MathF.Max(seconds * (float)share, ShortestTicks / world.TicksPerSecond))) { Source = source, Ability = _ability.Id }, out _)
            .Then((Item: item, Share: share), static (_, _, taken) => taken.Item?.Hear(taken.Share, 1))
            .IfRefused(item, static (_, _, item) => item?.Hear(0, 0));
    }

    private double FindMissing(WorldView world, EntityId who, Amount amount)
    {
        double most = world.GetMaximum(who, amount);
        double missing = most - world.Get(who, amount) - (_effect.Over is null ? 0 : world.GetComing(who, amount));
        // Numbers of formulas have single precision, so sums over time end a little beside the maximum.
        return missing > most * LeastMissing ? missing : 0;
    }

    // A parameter object, until rule parameters are structs.
    [IgnoreAllocation]
    private HealOverTime DoseOf(Amount amount, double sum, float seconds)
    {
        int beats = BeatsIn(seconds);
        return new HealOverTime(Formula.FromNumber((float)(sum / beats)))
        {
            What = amount is Life ? null : amount.State.Name,
            Seconds = seconds,
            // Never later than the end, or the last beat would be lost.
            Every = MathF.BitDecrement(seconds / beats),
            Again = _effect.Again ?? SecondDose.Adds,
            // Apart from the rules of content, one of which would take its place.
            Stack = GiftStack + amount.State.Name,
        };
    }

    // Whether everybody is there whom it names or reads.
    private bool HasRoles(FactScope scope)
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

    private (Amount What, Formula By)[] Gives => _gives ??= [.. _effect.Gives?.Select(one => (_abilities.Amounts[one.Key], one.Value)) ?? []];

    /// <summary>Adds what it would give now, see <see cref="Abilities.FindGifts(WorldView, EntityId, EntityId, List{ItemGift}, EntityId?)"/>.</summary>
    public void FindGifts(FactScope scope, EntityId source, List<ItemGift> found)
    {
        if (_effect.Gives is null || !HasRoles(scope) || !WhenHolds(scope))
        {
            return;
        }
        WorldView world = scope.World;
        EntityId to = scope[_effect.To!];
        float seconds = _effect.Over?.Evaluate(scope) ?? 0;
        if (_effect.Over is not null && !IsTime(seconds))
        {
            return;
        }
        foreach ((Amount amount, Formula by) in Gives)
        {
            double given = by.Evaluate(scope);
            if (!world.Has(to, amount) || given == 0 || (given < 0 && (amount is Life || _effect.Over is not null)))
            {
                continue;
            }
            int beats = _effect.Over is null ? 1 : BeatsIn(seconds);
            found.Add(new(to, amount, world.GetArriving(to, amount, given / beats, source) * beats, FindMissing(world, to, amount), seconds));
        }
    }

    /// <summary>Whether it gives something that is missing, or may do so if there is no target yet.</summary>
    public bool FindsMissing(FactScope scope, bool hasTarget)
    {
        if (_effect.Gives is null)
        {
            return false;
        }
        if (!HasRoles(scope))
        {
            return !hasTarget;
        }
        if (!WhenHolds(scope))
        {
            return false;
        }
        EntityId to = scope[_effect.To!];
        foreach ((Amount amount, Formula by) in Gives)
        {
            if (scope.World.Has(to, amount) && by.Evaluate(scope) is var given
                && (given > 0 ? FindMissing(scope.World, to, amount) > 0 : given < 0 && _effect.Over is null && scope.World.Get(to, amount) > 0))
            {
                return true;
            }
        }
        return false;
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
        // A shot has only the first weapon.
        StrikeWeapons weapons = strike.Harm is null && aim.Shot is null ? strike.Weapons : StrikeWeapons.First;
        int index = weapons == StrikeWeapons.Alternate ? _abilities.FindNextWeapon(rule.World, aim.User) : 0;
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
        bool isByRule = TellStrikeRefusedOperation.IsByRule(why);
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
        new(aim.Target, aim.MadeBy ?? aim.Source ?? aim.User, aim.Share == 1 ? blow.Numbers : Scale(blow.Numbers, aim.Share))
        {
            Means = aim.Shot is null ? blow.Weapon : rule.Owner,
            HasLeft = aim.Shot is not null,
            LeftFrom = aim.Shot?.From,
            Push = push == 0 ? Vector3.Zero : push * aim.Share * Away(rule.World, aim),
            Ability = _ability.Id,
            IsReaction = aim.IsUnanswered,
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
    internal static AbilityShot Keep(AbilityPlan plan, IReadOnlyList<PlannedEffect> effects, FactScope scope, EntityId user, bool isReaction, Vector3 from, PlannedEffect? around = null)
    {
        KeptBlow[]? blows = null;
        AreaSize[]? areas = null;
        EntityId weapon = default;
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
            if (effect._effect.Chain is { } link)
            {
                chains ??= new KeptChain?[effects.Count];
                chains[index] = effect.KeepChain(link, plan, effects, scope, user, isReaction, from);
            }
            if (effect._effect.Delayed is { } delay)
            {
                delays ??= new KeptDelay?[effects.Count];
                delays[index] = effect.KeepDelay(delay, plan, effects, scope, user, isReaction, from);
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
            if (effect._keepsGift)
            {
                gifts ??= new KeptGift?[effects.Count];
                gifts[index] = effect.KeepGift(scope);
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
            if (effect._effect.Area is not null)
            {
                areas ??= new AreaSize[effects.Count];
                areas[index] = effect.GetSize(scope.World, user, scope);
            }
            weapon = weapon == default ? effect.KeepWeapon(scope) : weapon;
        }
        return new(plan.Reference, user, isReaction, blows, areas ?? plan.NoAreasOf(effects), weapon, from) { Maker = scope.Has(AbilityPlan.Maker) ? scope[AbilityPlan.Maker] : null, Numbers = numbers, Chains = chains, Delays = delays, Shots = shots, Gifts = gifts, Counts = counts, Within = within };
    }

    private KeptGift KeepGift(FactScope scope)
    {
        Dictionary<string, float> by = _effect.Harms is { } wound
            ? new(StringComparer.Ordinal) { [KeptGift.Harm] = wound.Amount.Evaluate(scope) }
            : _effect.Gives!.ToDictionary(static one => one.Key, one => one.Value.Evaluate(scope), StringComparer.Ordinal);
        return new(by, _effect.Over?.Evaluate(scope) ?? 0);
    }

    private KeptChain KeepChain(AbilityChain chain, AbilityPlan plan, IReadOnlyList<PlannedEffect> effects, FactScope scope, EntityId user, bool isReaction, Vector3 from)
    {
        WorldView world = scope.World;
        int most = Math.Clamp((int)MathF.Round((float)_abilities.GetNumber(world, user, _ability, AbilityNumbers.Turns, chain.Most.Evaluate(scope))), 1, AbilityChain.MostTurns);
        float seconds = chain.Seconds is { } time ? NotBelowZero(time.Evaluate(scope)) : AbilityChain.UsualSeconds;
        AbilityShot[] turns = KeepTurns(most, plan, effects, scope, user, isReaction, from);
        return new(most, NotBelowZero(chain.Within.Evaluate(scope)), seconds, turns);
    }

    private KeptDelay KeepDelay(AbilityDelay delay, AbilityPlan plan, IReadOnlyList<PlannedEffect> effects, FactScope scope, EntityId user, bool isReaction, Vector3 from)
    {
        DelayTimes? times = HasNumberOfTarget || HasNumberOfPoint ? null : TimesOf(delay, scope);
        int most = times?.Count ?? (delay.Times is null ? 1 : MostTimes);
        return new(times, KeepTurns(most, plan, effects, scope, user, isReaction, from));
    }

    private DelayTimes TimesOf(AbilityDelay delay, FactScope scope)
    {
        float every = delay.Every is { } between ? MathF.Max(NotBelowZero(between.Evaluate(scope)), 1f / scope.World.TicksPerSecond) : 0;
        float count = delay.Times?.Evaluate(scope) ?? 1;
        float after = delay.After is { } first ? NotBelowZero(first.Evaluate(scope)) : every;
        float scatter = delay.Scatter is { } far ? NotBelowZero(far.Evaluate(scope)) : 0;
        return new(MathF.Max(after, delay.Telegraph?.Seconds ?? 0), every, (int)Math.Clamp(MathF.Round(NotBelowZero(count)), 1, MostTimes), scatter);
    }

    private int MostTimes => _innerReadTurn ? AbilityDelay.MostTimesByTurn : AbilityDelay.MostTimes;

    // Once for all turns if nothing in them reads which it is.
    private AbilityShot[] KeepTurns(int most, AbilityPlan plan, IReadOnlyList<PlannedEffect> effects, FactScope scope, EntityId user, bool isReaction, Vector3 from)
    {
        var turns = new AbilityShot[_innerReadTurn ? most : 1];
        ILentRole? lent = scope.Lent;
        for (int index = 0; index < turns.Length; index++)
        {
            scope.Lent = ChainTurn.Of(index + 1);
            turns[index] = Keep(plan, effects, scope, user, isReaction, from, this);
        }
        scope.Lent = lent;
        return turns;
    }

    private static float NotBelowZero(float value) => value > 0 && float.IsFinite(value) ? value : 0;

    private KeptBlow KeepBlow(AbilityStrike strike, FactScope scope, bool isReaction)
    {
        // A weapon has numbers of its own, so only the push of its blow can read the hit.
        if (HasNumberOfHit && strike.Harm is not null)
        {
            return default;
        }
        if (NumbersOf(strike, scope, 0) is not { } blow)
        {
            return default;
        }
        EntityId user = scope[AbilityPlan.User];
        return new(_abilities.Options.Life.Release(scope.World, scope.Has(AbilityPlan.Maker) ? scope[AbilityPlan.Maker] : user, blow.Weapon, blow.Numbers, _ability.Id, isReaction), HasNumberOfHit ? null : strike.Push?.Evaluate(scope) ?? 0);
    }

    private EntityId KeepWeapon(FactScope scope) =>
        _effect.Strike is { Harm: null } ? _abilities.FindWeapon(scope.World, scope[AbilityPlan.User], 0) ?? default : default;

    /// <summary>How far its area reaches for somebody.</summary>
    /// <param name="world">The world.</param>
    /// <param name="user">Whose numbers count.</param>
    /// <param name="scope">What the formulas read, or null for the user alone.</param>
    public AreaSize GetSize(WorldView world, EntityId user, FactScope? scope = null)
    {
        AbilityArea area = _effect.Area!;
        float reach = (float)_abilities.GetNumber(world, user, _ability, AbilityNumbers.Area, Evaluate(area.Length ?? area.Sphere!));
        if (area.Width is not { } across)
        {
            return new(reach, null, 0);
        }
        float width = NotBelowZero(Evaluate(across));
        return new(NotBelowZero(reach), width, area.Height is { } up ? NotBelowZero(Evaluate(up)) : width);

        float Evaluate(Formula formula) => scope is null ? _abilities.Evaluate(formula, world, user, _ability) : formula.Evaluate(scope);
    }

    /// <summary>Finds whom its area would reach from a target.</summary>
    public void FindReached(WorldView world, EntityId user, AbilityTarget target, in AreaSize size, List<EntityId> found)
    {
        AbilityArea area = _effect.Area!;
        Vector3 middle = target.Point is { } point ? point.Position + new Vector3(0, AboveGround, 0) : AimOf(world, user, target.Who);
        Vector3 way = default;
        if (area.Around == AreaMiddle.User || HasWay(area))
        {
            Vector3 own = _abilities.FindMiddleAtEffect(world, user, _ability, target, middle);
            way = FindWay(world, area, user, own, middle);
            middle = area.Around == AreaMiddle.User ? own : middle;
        }
        FindReached(world, user, Abilities.SeenBy(world, user, _ability), size, middle, way, found);
    }

    private static bool HasWay(AbilityArea area) => area.Length is not null || area.Angle < FullCircle;

    // A cone opens on the level, and a lane tilts.
    private static Vector3 FindWay(WorldView world, AbilityArea area, EntityId user, Vector3 from, Vector3 to) =>
        area.Length is not null && (to - from).LengthSquared() > LeastWay ? Vector3.Normalize(to - from) : WayBetween(world, user, from, to);

    private void FindReached(WorldView world, EntityId user, EntityId? maker, in AreaSize size, Vector3 middle, Vector3 way, List<EntityId> found)
    {
        AbilityArea area = _effect.Area!;
        size.FindTargets(world, middle, way, size.Reach, found);
        int kept = 0;
        for (int index = 0; index < found.Count; index++)
        {
            EntityId who = found[index];
            if (Counts(world, user, maker, area, middle, way, who))
            {
                found[kept++] = who;
            }
        }
        found.RemoveRange(kept, found.Count - kept);
    }

    private void Spread(RuleContext rule, AbilityArea area, in EffectAim aim, FactScope scope)
    {
        WorldView world = rule.World;
        Vector3 middle = aim.Point + (aim.IsOnGround || (aim.Target == default && aim.Shot is null) ? new Vector3(0, AboveGround, 0) : Vector3.Zero);
        (Vector3 from, Vector3 to) = (aim.From, middle);
        if (area.Around == AreaMiddle.User)
        {
            if (FindMiddleOfUser(world, aim) is not { } own)
            {
                return;
            }
            middle = from = own;
        }
        if ((aim.IsOnGround || (aim.Target == default && aim.Shot is null)) && _abilities.PlanOf(_ability).IsForDirection)
        {
            // As high above the point as the user, since it says only which way. Where the user stood some time ago is not known, so it is level from there.
            to = !aim.IsOnGround || area.Around == AreaMiddle.User ? aim.Aimed + from - world.GetPlace(aim.User).Position with { X = from.X, Z = from.Z }
                : aim.Aimed with { Y = from.Y };
        }
        Vector3 way = HasWay(area) ? FindWay(world, area, aim.User, from, to) : default;
        if (area.Speed is not null)
        {
            aim.Item?.UseAll();
            LeaveSpreading(rule, aim, scope, middle, way);
            return;
        }
        AreaSize size = aim.Shot?.Areas[_index] ?? GetSize(world, aim.User);
        using RentedList<EntityId> reached = new();
        FindReached(world, aim.User, aim.MadeBy, size, middle, way, reached.List);
        EffectAim each = aim.Kept is null && reached.List.Count > 0 && _hasDelayed ? aim with { Kept = KeepFor(aim, scope, aim.Shot?.From ?? MiddleOf(world, aim.User), out _) } : aim;
        foreach (EntityId who in reached.List)
        {
            Reach(rule, who, each, middle, size.Reach);
        }
    }

    private static Vector3? FindMiddleOfUser(WorldView world, in EffectAim aim) =>
        aim.IsOfDeath ? aim.Shot!.From
            : world.Exists(aim.User) && world.TryGetTarget(aim.User, out TargetShape shape) ? shape.Middle : null;

    private void Reach(RuleContext rule, EntityId who, in EffectAim aim, Vector3 middle, float radius)
    {
        rule.World.TryGetAim(who, out TargetShape shape);
        Vector3 body = shape.GetStruckPoint(middle);
        float share = radius > 0 ? 1 - ((1 - _effect.Area!.AtEdge) * Math.Min(1, Vector3.Distance(middle, body) / radius)) : 1;
        EffectAim one = aim with { Target = who, Point = body, From = middle, Middle = middle, Share = aim.Share * share, IsOfDead = _abilities.IsDead(rule.World, who) };
        for (int index = 0; index < Inner.Count; index++)
        {
            Inner[index].DoInTurn(rule, one);
        }
    }

    // It has left its user, as a shot has. What a shot carries goes on with it.
    private void LeaveSpreading(RuleContext rule, in EffectAim aim, FactScope scope, Vector3 middle, Vector3 way)
    {
        AbilityShot kept = KeepFor(aim, scope, middle, out bool isOfHit);
        SpreadingArea spreading = new(kept, _index, isOfHit, middle, aim.Aimed, aim.Share, aim.Source, rule.World.Tick, aim.Turn, way, aim.ShootsWith, aim.IsOfDeath);
        rule.Create(new NewEntity { Rules = [spreading, .. Carry(rule, aim, middle)] }, Lasts.ByItself);
    }

    private bool IsOfHit => _abilities.PlanOf(_ability).Kept is var kept && _index < kept.Count && kept[_index] == this;

    private AbilityShot KeepFor(in EffectAim aim, FactScope scope, Vector3 from, out bool isOfHit)
    {
        AbilityPlan plan = _abilities.PlanOf(_ability);
        isOfHit = IsOfHit;
        return aim.Kept ?? (aim.Shot ?? Keep(plan, plan.All, scope, aim.User, aim.IsReaction, from)).Answering(aim.Harm);
    }

    private static IReadOnlyList<RuleParameters> Carry(RuleContext rule, in EffectAim aim, Vector3 from) =>
        aim.Shot is null ? CombatRules.CarryBonuses(rule.World, aim.MadeBy ?? aim.User, from) : FindCarried(rule.World, rule.Owner, aim.User);

    private void BeginChain(RuleContext rule, in EffectAim aim, FactScope scope)
    {
        if (!scope.Has(AbilityPlan.Target))
        {
            return;
        }
        aim.Item?.UseAll();
        Vector3 from = aim.Shot?.From ?? MiddleOf(rule.World, aim.User);
        AbilityShot kept = KeepFor(aim, scope, from, out bool isOfHit);
        ChainUnderWay chain = new(kept, _index, isOfHit, aim.Target, AimOf(rule.World, aim.User, aim.Target), aim.Source);
        rule.Create(new NewEntity { Rules = [chain, .. Carry(rule, aim, from)] }, Lasts.ByItself);
    }

    private void BeginDelay(RuleContext rule, in EffectAim aim, FactScope scope, FactScope read)
    {
        AbilityDelay delay = _effect.Delayed!;
        if ((HasNumberOfTarget || HasNumberOfPoint) && !HasRoles(read))
        {
            return;
        }
        aim.Item?.UseAll();
        Vector3 from = aim.Shot?.From ?? MiddleOf(rule.World, aim.User);
        AbilityShot kept = KeepFor(aim, scope, from, out bool isOfHit);
        DelayTimes times = kept.Delays![_index]!.Times ?? TimesOf(delay, read);
        bool endsWithAction = delay.Until?.Contains(AbilityPlan.Action) == true;
        if (endsWithAction)
        {
            // What came before it in the list can have ended the action.
            if (!rule.World.Exists(rule.Id) || rule.World.GetParameters(rule.Id) is not AbilityAction action)
            {
                return;
            }
            times = times.Within(action.Lasts, rule.World.TicksPerSecond);
            if (times.Count == 0)
            {
                return;
            }
        }
        (Vector3 at, Vector3 aimed) = aim.Middle is not null && rule.World.TryGetAim(aim.Target, out TargetShape shape) ? (shape.Middle, shape.OnGround) : (aim.Point, aim.Aimed);
        DelayedEffects delayed = new(
            kept, _index, isOfHit, times, aim.Target, at, aimed, aim.From, aim.Source, aim.ShootsWith, aim.IsOfDeath, IsOnGround: aim.Target == default && aim.Shot is null,
            IsForTheDead: aim.Middle is null ? _abilities.PlanOf(_ability).IsForTheDead : aim.IsOfDead, aim.Share);
        rule.Create(new NewEntity { Rules = [delayed, .. Carry(rule, aim, from)] }, endsWithAction ? Lasts.WithRule : Lasts.ByItself);
    }

    /// <summary>Does what a delay does at one time.</summary>
    /// <param name="rule">The rule of the delay.</param>
    /// <param name="delayed">The delay.</param>
    /// <param name="state">Which time it is, and where.</param>
    /// <param name="target">To whom, or the default if they are gone or there never was one.</param>
    public void TakeDelayed(RuleContext rule, DelayedEffects delayed, in DelayState state, EntityId target)
    {
        EffectAim aim = EffectAim.Of(delayed.Kept, target, state.At) with
        {
            From = delayed.From,
            Aimed = state.Aimed,
            Shot = delayed.Kept.Delays![_index]![state.Done].For(delayed.Kept.User),
            Source = delayed.Source,
            ShootsWith = delayed.ShootsWith,
            Turn = state.Done,
            IsOfDeath = delayed.IsOfDeath,
            IsOnGround = delayed.IsOnGround || _effect.Delayed!.IsAtPlaces,
            Share = delayed.Share,
            Struck = target == default && delayed.Target != default && !_effect.Delayed!.IsAtPlaces ? new(delayed.Target, state.At, state.Aimed) : null,
        };
        for (int index = 0; index < Inner.Count; index++)
        {
            Inner[index].DoInTurn(rule, aim);
        }
    }

    /// <summary>Creates the sign for one time of a delay, which has its effect as it ends.</summary>
    /// <param name="rule">The rule of the delay, with which the sign goes.</param>
    /// <param name="delayed">The delay.</param>
    /// <param name="turn">Which time it is.</param>
    /// <param name="place">Where it is going to happen, on the ground.</param>
    /// <returns>In how many steps the sign ends.</returns>
    public long Announce(RuleContext rule, DelayedEffects delayed, int turn, Vector3 place)
    {
        WorldView world = rule.World;
        AbilityTelegraph telegraph = _effect.Delayed!.Telegraph!;
        EntityId user = delayed.Kept.User;
        // A shot flies in the step in which it leaves already.
        int flight = 0;
        foreach (PlannedEffect one in Inner)
        {
            flight = Math.Max(flight, (one.Shooting?.CountStepsFromAbove(world, user, place) ?? 0) - 1);
        }
        int steps = Math.Max((int)Math.Max(1, MathF.Round(telegraph.Seconds * world.TicksPerSecond)), flight);
        Vector3 way = place - delayed.From;
        NewEntity made = _abilities.Options.Entities.Make(telegraph.Create.Definition, new NavigationPlace(place), way.X == 0 && way.Z == 0 ? 0 : MathF.Atan2(way.X, way.Z));
        made = world.Exists(user) ? _abilities.Change(world, user, made) : made;
        Telegraphed sign = new(delayed, turn, place, (float)steps / world.TicksPerSecond, (float)(steps - flight) / world.TicksPerSecond);
        rule.Create(made with { Rules = [.. made.Rules, sign, .. FindCarried(world, rule.Owner, user)] }, Lasts.WithRule);
        return steps;
    }

    /// <summary>Does what a chain does at one turn.</summary>
    /// <param name="rule">The rule of the chain.</param>
    /// <param name="chain">The chain.</param>
    /// <param name="turn">Which turn it is.</param>
    /// <param name="who">Whose turn it is, who has a place.</param>
    /// <param name="from">Where it came from.</param>
    public void TakeTurn(RuleContext rule, ChainUnderWay chain, int turn, EntityId who, Vector3 from)
    {
        rule.World.TryGetAim(who, out TargetShape shape);
        EffectAim aim = EffectAim.Of(chain.Kept, who, shape.GetStruckPoint(from)) with
        {
            From = from,
            Aimed = shape.OnGround,
            Shot = chain.Kept.Chains![_index]![turn].For(chain.Kept.User),
            Source = chain.Source,
            Turn = turn,
        };
        for (int index = 0; index < Inner.Count; index++)
        {
            Inner[index].DoInTurn(rule, aim);
        }
    }

    /// <summary>Finds who has the next turn of a chain.</summary>
    /// <param name="world">The world.</param>
    /// <param name="chain">The chain, whose user is there.</param>
    /// <param name="turn">Which turn that is.</param>
    /// <param name="last">Where the last one is.</param>
    /// <param name="had">Those who cannot have it.</param>
    /// <param name="next">Who has it.</param>
    /// <param name="at">Where it goes to.</param>
    public bool TryFindNext(WorldView world, ChainUnderWay chain, int turn, Vector3 last, List<WeakId> had, out EntityId next, out Vector3 at)
    {
        AbilityChain link = _effect.Chain!;
        EntityId user = chain.Kept.User;
        Vector3 first = PointOf(world, new WeakId(chain.First), chain.At);
        Vector3 near = link.NearestTo == ChainLink.First ? first : last;
        using RentedList<EntityId> found = new();
        world.FindTargets(link.From == ChainLink.First ? first : last, chain.Kept.Chains![_index]!.Within, found.List);
        at = default;
        BestTarget best = new();
        foreach (EntityId who in found.List)
        {
            if (had.Contains(new WeakId(who)) || !world.TryGetAim(who, out TargetShape shape))
            {
                continue;
            }
            double score = 0;
            if (_prefers.Length > 0)
            {
                if (!_abilities.Fits(world, user, who, link.Counts, chain.Kept.MadeBy))
                {
                    continue;
                }
                score = ScoreNext(world, chain, user, who, turn);
            }
            float distance = Vector3.DistanceSquared(near, shape.GetStruckPoint(near));
            if (best.IsBeatenBy(who, distance, score) && (_prefers.Length > 0 || _abilities.Fits(world, user, who, link.Counts, chain.Kept.MadeBy)) && (!link.NeedsSight || world.IsClear(last, who, SolidFor.Shots)) && CanBeNext(world, chain, link, user, who, turn))
            {
                best.Set(who, distance, score);
                at = shape.GetStruckPoint(last);
            }
        }
        next = best.Who;
        return next != default;
    }

    private bool CanBeNext(WorldView world, ChainUnderWay chain, AbilityChain link, EntityId user, EntityId who, int turn)
    {
        if (link.When is not { } when)
        {
            return true;
        }
        FactScope scope = RentScopeOfNext(world, chain, user, who, turn);
        try
        {
            return when.Holds(scope);
        }
        finally
        {
            scope.Return();
        }
    }

    private double ScoreNext(WorldView world, ChainUnderWay chain, EntityId user, EntityId who, int turn)
    {
        FactScope scope = RentScopeOfNext(world, chain, user, who, turn);
        try
        {
            return Score(_prefers, scope);
        }
        finally
        {
            scope.Return();
        }
    }

    /// <summary>How good somebody is, who is the target of the scope.</summary>
    internal static double Score(Formula[] prefers, FactScope scope)
    {
        double score = 0;
        foreach (Formula formula in prefers)
        {
            double part = formula.Evaluate(scope);
            // Without this, two that are infinite could not be compared.
            score += double.IsFinite(part) ? part : 0;
        }
        return score;
    }

    private FactScope RentScopeOfNext(WorldView world, ChainUnderWay chain, EntityId user, EntityId who, int turn)
    {
        EntityId formulaUser = chain.Kept.FormulaUser;
        FactScope scope = _abilities.RentScopeOf(world, world.Exists(formulaUser) ? formulaUser : user, who, _ability, chain.Kept.Maker);
        (scope.Lent, scope.AlsoLent) = (ChainTurn.Of(turn), chain.Kept.Harm);
        return scope;
    }

    /// <summary>Where the middle of somebody is, or where they were if they are gone.</summary>
    public static Vector3 PointOf(WorldView world, WeakId who, Vector3 before) =>
        world.TryResolve(who, out EntityId there) && world.TryGetAim(there, out TargetShape shape) ? shape.Middle : before;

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
    internal static void FindCarried(WorldView world, EntityId shot, EntityId user, Vector3? leavesFrom, List<RuleParameters> carried)
    {
        using RentedList<EntityId> rules = new();
        world.FindRules(shot, rules.List);
        Vector3? bonusFrom = leavesFrom ?? (world.TryGetProjectile(shot, out Projectile flying) ? flying.FindBlowOrigin(world) : null);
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

    /// <summary>Does it for those whom the edge of an area with a speed has come to.</summary>
    public void SpreadTo(RuleContext rule, SpreadingArea spreading, float radius, List<EntityId> passed)
    {
        AbilityShot kept = spreading.Kept;
        EffectAim aim = EffectAim.Of(kept, default, spreading.Middle) with
        {
            Aimed = spreading.Aimed,
            Share = spreading.Share,
            Source = spreading.Source,
            Turn = spreading.Turn,
            ShootsWith = spreading.ShootsWith,
            IsOfDeath = spreading.IsOfDeath,
        };
        foreach (EntityId who in passed)
        {
            if (Counts(rule.World, kept.User, kept.MadeBy, _effect.Area!, spreading.Middle, spreading.Way, who))
            {
                Reach(rule, who, aim, spreading.Middle, radius);
            }
        }
    }

    private bool Counts(WorldView world, EntityId user, EntityId? maker, AbilityArea area, Vector3 middle, Vector3 way, EntityId who) =>
        _abilities.Fits(world, user, who, area.Counts, maker) && IsWithinAngle(world, area.Angle, middle, way, who) && (!area.NeedsSight || world.IsClear(middle, who, SolidFor.Shots));

    private static bool IsWithinAngle(WorldView world, float angle, Vector3 middle, Vector3 way, EntityId who)
    {
        if (angle >= FullCircle)
        {
            return true;
        }
        return IsWithin(angle, (world.TryGetAim(who, out TargetShape shape) ? shape.Middle : world.GetPlace(who).Position) - middle, way);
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
            AbilityHarm part = strike.Harm[index];
            float least = Math.Max(0, part.Least.Evaluate(scope));
            parts.Add(new HarmRange(part.Kind, least, Math.Max(0, part.Most?.Evaluate(scope) ?? least), part.Chance));
        }
        return new(default, new BlowNumbers(parts, strike.HitChance?.Evaluate(scope) ?? 1, strike.CriticalChance?.Evaluate(scope) ?? 0) { CanBeCritical = strike.CanBeCritical });
    }

    private static BlowNumbers Scale(in BlowNumbers blow, float share)
    {
        HarmList<HarmRange> parts = default;
        foreach (HarmRange part in blow.Parts)
        {
            parts.Add(part with { Least = part.Least * share, Most = part.Most * share });
        }
        return blow with { Parts = parts };
    }

    private static Vector3 Away(WorldView world, in EffectAim aim) => TryFindWay(world, aim.User, aim.From, aim.Point) ?? Vector3.Zero;

    // Of a shot that fell straight down, whose user is gone, nothing says which way.
    private static Vector3 WayBetween(WorldView world, EntityId user, Vector3 from, Vector3 to) => TryFindWay(world, user, from, to) ?? Vector3.UnitZ;

    private static Vector3? TryFindWay(WorldView world, EntityId user, Vector3 from, Vector3 to)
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

    private static Vector3 AimOf(WorldView world, EntityId user, EntityId who) =>
        TryGetAim(world, user, who, out TargetShape target) ? target.Middle : world.GetPlace(who).Position;

    public static Vector3 MiddleOf(WorldView world, EntityId who) =>
        world.TryGetTarget(who, out TargetShape target) ? target.Middle : world.GetPlace(who).Position;
}

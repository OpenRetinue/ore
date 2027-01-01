// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.Things;

namespace Ore.Simulation.Abilities;

/// <summary>An ability with its names found, ready to be used.</summary>
internal sealed class AbilityPlan
{
    public const string User = "user";
    public const string Target = "target";
    public const string Maker = Affects.Maker;

    /// <summary>Whom the user has lifted last, of those who are held in the air. Only a command can name them.</summary>
    public const string Held = "held";

    public const string Self = "self";
    public const string Anybody = "anybody";
    public const string Point = "point";
    public const string Direction = "direction";
    public const string Dead = "dead";

    /// <summary>What games call those whom somebody fights. It is a kind of the game.</summary>
    public const string Enemy = "enemy";

    public const string Action = "action";

    private readonly Abilities _abilities;
    private readonly List<PlannedEffect> _all = [];
    private readonly List<PlannedEffect> _kept = [];
    private AreaSize[]? _noAreasOfKept;
    private AreaSize[]? _noAreasOfAll;
    private readonly BlowOfUse _anyBlow;
    private readonly BlowOfUse _firstBlow;
    private readonly BlowOfUse _secondBlow;
    private Refusal? _waitsFor;
    private RuleParameters? _holdProbe;

    /// <summary>What it costs, by the names of the amounts, as an array since a button walks it in every frame.</summary>
    public (string Name, AbilityCost Cost)[] Costs { get; }

    /// <summary>With which of several weapons it strikes, by the first strike without harm of its own.</summary>
    public StrikeWeapons Weapons { get; }

    /// <summary>Whether it strikes with a weapon at all.</summary>
    public bool HasWeapon { get; }

    /// <summary>The kind of harm of the first strike that has harm of its own, or null.</summary>
    public DefinitionId? KindOfHarm { get; }

    /// <summary>Whether a strike is anywhere in it, also in an area or where a shot ends.</summary>
    public bool HasStrike { get; }

    /// <summary>The first shots that leave the user, or null.</summary>
    public PlannedShooting? FromUser { get; }

    /// <summary>The first shots that leave a place of a level, if none leave the user, or null.</summary>
    public PlannedShooting? FromPlace { get; }

    /// <summary>The shots that a scene shows, or null.</summary>
    public PlannedShooting? Shown => FromUser ?? FromPlace;

    /// <summary>All shots that leave a place of a level, also in an area or later.</summary>
    public IReadOnlyList<PlannedShooting> AllFromPlaces { get; }

    /// <summary>What shoots one after the other, or null.</summary>
    public PlannedEffect? InTurn { get; }

    public AbilityPlan(Abilities abilities, AbilityDefinition ability)
    {
        _abilities = abilities;
        Ability = ability;
        Reference = new(ability);
        (_anyBlow, _firstBlow, _secondBlow) = (new(ability, null), new(ability, BlowWeapon.First), new(ability, BlowWeapon.Second));
        Costs = [.. ability.Costs.Select(static cost => (cost.Key, cost.Value))];
        IsForSelf = ability.Targets.Contains(Self);
        Needs = [.. ability.Needs.Select(need => (need, abilities.RolesIn(need.If).Contains(Target), abilities.RolesIn(need.If).Contains(AnsweredHarm.RoleName)))];
        StoppedBy = [.. abilities.Options.Conditions.Where(condition => ability.StoppedBy.Contains(condition.Name))];
        AbilityStrike[] strikes = [.. FindAll([.. ability.Do, .. ability.OnHit]).Select(static effect => effect.Strike).OfType<AbilityStrike>()];
        AbilityStrike? strike = strikes.FirstOrDefault(static one => one.Harm is null);
        (HasStrike, KindOfHarm) = (strikes.Length > 0, strikes.FirstOrDefault(static one => one.Harm is { Count: > 0 })?.Harm![0].Kind);
        (HasWeapon, Weapons) = (strike is not null, strike?.Weapons ?? StrikeWeapons.First);
        Do = [.. ability.Do.Select(effect => new PlannedEffect(abilities, ability, effect, _all))];
        OnHit = [.. ability.OnHit.Select(effect => new PlannedEffect(abilities, ability, effect, _kept))];
        PlannedEffect.FindTurns(Do, isKept: false);
        PlannedEffect.FindTurns(OnHit, isKept: true);
        StrikesTarget = Do.Any(Strikes);
        // What takes no time draws no swing.
        HasBlowsOfSwings = Do.Any(static effect => effect.StrikesInHand) && !ability.IsImmediate && !(ability.On.Count > 0 && TakesNoTime(ability));
        StrikesInArea = Do.Any(static effect => effect.StrikesInHand && effect.Area is not null);
        StrikesTargetInHand = Do.Any(static effect => effect.StrikesInHand && effect.Area is null);
        Shoots = Do.Any(static effect => effect.Effect.Shoot is not null || effect.Effect.Releases is not null || (effect.Effect.Delayed is not null && effect.Inner.Any(static inner => inner.Effect.Shoot is not null)));
        FromUser = Do.FirstOrDefault(static effect => effect.Shooting is { BeginsAtUser: true })?.Shooting;
        FromPlace = FromUser is null ? Do.FirstOrDefault(static effect => effect.Shooting is { BeginsAtPlace: true })?.Shooting : null;
        AllFromPlaces = [.. _all.Select(static effect => effect.Shooting).OfType<PlannedShooting>().Where(static shooting => shooting.BeginsAtPlace)];
        BeginsAtTarget = Do.Any(static effect => effect.Effect.Shoot?.From == ShotOrigin.Target);
        InTurn = Do.FirstOrDefault(static effect => ShootsInTurn(effect.Effect));
        Area = Do.Concat(OnHit).Select(static effect => effect.Area).FirstOrDefault(static area => area is not null);
        AreaCountsEnemiesOnly = Area is not null && Area.Definition.Counts.Contains(Enemy) && Area.Definition.Counts.All(static kind => kind is Enemy or Dead);
        IsCarriedByShots = TakesNoTime(ability) && ability is { Cooldown: null, Leaves: null, Costs.Count: 0, Takes.Count: 0, Spends.Count: 0, Needs.Count: 0, On: [AbilityEventNames.Strikes] }
            && ability.Hits?.Reach != HitReach.Melee && !ability.Targets.Any(static kind => kind is Self or Point or Dead);
        NamesHeld = _all.Exists(static effect => effect.Roles.Contains(Held));
        ReadsItem = _all.Exists(static effect => effect.Roles.Contains(ItemInUse.RoleName));
        HasChanceOfHarm = ability.Chance is { } chance && abilities.RolesIn(chance).Contains(AnsweredHarm.RoleName);
        ReadsHarm = HasChanceOfHarm || Needs.Any(static need => need.ReadsHarm)
            || _all.Concat(_kept).Any(static effect => effect.Roles.Concat(effect.RolesOfNext).Contains(AnsweredHarm.RoleName));
        OnlyGives = ability.Leaves is null && Do.Any(static effect => effect.Effect.Gives is not null) && Do.All(static effect => effect.Effect.Gives is not null || effect.OnlyShows);
        PaysFromGroup = ability.Costs.Values.Any(static cost => cost.Of == AbilityHolder.Group);
    }

    /// <summary>Whether a shot carries it from its user, as <see cref="AbilityHits.Reach"/> says.</summary>
    public bool IsCarriedByShots { get; }

    /// <summary>Whether it can be used only while the user holds somebody in the air, since a command names them.</summary>
    public bool NamesHeld { get; }

    /// <summary>Whether it can be used only with an item, since it reads one.</summary>
    public bool ReadsItem { get; }

    /// <summary>Whether anything of it reads the harm that it answers.</summary>
    public bool ReadsHarm { get; }

    /// <summary>The numbers that it reads of the weapon that struck, with <c>harm.weapon(name)</c>.</summary>
    public IEnumerable<string> NumbersOfHarm => !ReadsHarm ? [] : Needs.SelectMany(static need => need.Need.If.Calls)
        .Concat(Ability.Chance?.Calls ?? [])
        .Concat(_all.Concat(_kept).SelectMany(static effect => effect.Calls))
        .Where(call => _abilities.Names.Functions[call.Function].Name == AnsweredHarm.WeaponName)
        .Select(static call => call.Argument.Value);

    /// <summary>Whether its <see cref="AbilityDefinition.Chance"/> reads that harm.</summary>
    public bool HasChanceOfHarm { get; }

    /// <summary>Whether it does nothing but give amounts to one, apart from what it shows, so that it is of no use where nothing is missing.</summary>
    public bool OnlyGives { get; }

    /// <summary>Whether a cost of it is paid by the group.</summary>
    public bool PaysFromGroup { get; }

    public AbilityDefinition Ability { get; }

    public DefinitionReference<AbilityDefinition> Reference { get; }

    public (UseNeed Need, bool ReadsTarget, bool ReadsHarm)[] Needs { get; }

    public IReadOnlyList<ConditionKind> StoppedBy { get; }

    public IReadOnlyList<PlannedEffect> Do { get; }

    /// <summary>Whether something in <see cref="Do"/> strikes the target that somebody chose, at once, later or as the first turn of a chain, and not what an area reaches.</summary>
    public bool StrikesTarget { get; }

    /// <summary>Whether it strikes at each blow of the swing that is drawn for it, see <see cref="PlannedEffect.StrikesInHand"/>.</summary>
    public bool HasBlowsOfSwings { get; }

    /// <summary>Whether one of those strikes is in an area, so that it goes on without the target.</summary>
    public bool StrikesInArea { get; }

    /// <summary>Whether one of those strikes is at the target, for whom somebody can step in.</summary>
    public bool StrikesTargetInHand { get; }

    /// <summary>A blow of a use that names its weapon, or null for one that does not. They are made once, since each reach at an effect asks with one.</summary>
    public BlowOfUse GetBlow(BlowWeapon? weapon) => weapon switch { null => _anyBlow, BlowWeapon.First => _firstBlow, _ => _secondBlow };

    public IReadOnlyList<PlannedEffect> OnHit { get; }

    /// <summary>All of <see cref="OnHit"/> with what is in its areas, chains and shots. A shot keeps the numbers of each.</summary>
    public IReadOnlyList<PlannedEffect> Kept => _kept;

    /// <summary>All of <see cref="Do"/> with what is in its areas and chains, whose numbers a shot keeps when it carries a reaction.</summary>
    public IReadOnlyList<PlannedEffect> All => _all;

    /// <summary>The sizes of the areas of a list of effects without any, which all shots share.</summary>
    public IReadOnlyList<AreaSize> NoAreasOf(IReadOnlyList<PlannedEffect> effects) =>
        effects == Kept ? _noAreasOfKept ??= new AreaSize[effects.Count] : _noAreasOfAll ??= new AreaSize[effects.Count];

    /// <summary>One of <see cref="Kept"/> if it is of the hit, and otherwise of <see cref="All"/>.</summary>
    public PlannedEffect GetEffect(int index, bool isOfHit) => (isOfHit ? _kept : _all)[index];

    /// <summary>The first area that it has, at the effect or where a shot ends.</summary>
    public PlannedArea? Area { get; }

    /// <summary>Whether that area reaches nobody but enemies, so that whoever is not hostile there is a thing to break.</summary>
    public bool AreaCountsEnemiesOnly { get; }

    /// <summary>An order to use the ability, for asking what holds an order back, which does not depend on its target. An immediate one is no order that could wait, so
    /// it is held back as an action.</summary>
    public RuleParameters HoldProbe => _holdProbe ??=
        Ability.IsImmediate ? new AbilityAction(new(Ability), default, WindUp: 0, Lasts: 0, Recovery: 0, HasPaid: false) : Abilities.MakeOrder(Ability, default);

    /// <summary>Why a brain has no use for it before its condition holds.</summary>
    public Refusal WaitsFor => _waitsFor ??= new($"it waits for {Ability.Ai.If}") { Kind = AbilityReasons.NoUse };

    /// <summary>Whether it answers the death of its user.</summary>
    public bool IsForDeath => Ability.On.Contains(AbilityEventNames.Dies);

    private bool AnswersHarm => Ability.On.Count > 0 && !IsForDeath && !AnswersAmount;

    private bool AnswersAmount => Ability.On.Any(AbilityEventNames.IsOfAmount);

    public bool IsForPoint => Ability.Targets.Contains(Point);

    /// <summary>Whether a point says only which way it goes.</summary>
    public bool IsForDirection => !IsForPoint && Ability.Targets.Contains(Direction);

    /// <summary>Whether it looses shots at the effect, or lets those go that circle.</summary>
    public bool Shoots { get; }

    /// <summary>Whether one of its shots begins at the target, so that a reaction is of use also once they are dead or gone.</summary>
    public bool BeginsAtTarget { get; }

    public bool IsForSelf { get; }

    public bool IsForTheDead => Ability.Targets.Contains(Dead);

    /// <summary>Finds what is wrong with an ability beyond its form.</summary>
    public IEnumerable<DefinitionFault> FindFaults()
    {
        AbilityDefinition ability = Ability;
        AbilityOptions options = _abilities.Options;
        FactNames names = _abilities.Names;
        if (ability.Targets.Count == 0)
        {
            yield return new("$.targets", "It is for nobody. Name at least one kind of target.");
        }
        if (ability.Targets.FirstOrDefault(kind => kind is not (Point or Direction) && !_abilities.IsKind(kind)) is { } unknown)
        {
            yield return new("$.targets", _abilities.NameKinds(unknown, withPlaces: true));
        }
        if (ability.Refuses.FirstOrDefault(kind => !_abilities.IsKind(kind)) is { } refused)
        {
            yield return new("$.refuses", refused is Point or Direction
                ? $"'refuses' says who is no target, and a '{refused}' is nobody. Leave it out of 'targets' instead." : _abilities.NameKinds(refused));
        }
        if (ability.AttachmentPoint is { } place && _abilities.FindFaultOfPoint(place) is { } unknownPlace)
        {
            yield return new("$.attachmentPoint", unknownPlace);
        }
        if (ability is { NeedsSight.IsNever: true, SeenFrom: not SightOrigin.Shot })
        {
            yield return new("$.seenFrom", "'seenFrom' says from where the target is seen, so it goes with 'needsSight'.");
        }
        if (ability.Range is null && ability.Targets.Any(static kind => kind != Self))
        {
            yield return new("$.range", "Whatever is not for the user alone needs a range.");
        }
        if (ability.Range?.Least is { } leastRange && IsOutside(leastRange, 0, float.MaxValue))
        {
            yield return new("$.range.least", "It is not below 0.");
        }
        if (ability.Range?.Spare is { } spareRange && IsOutside(spareRange, 0, float.MaxValue))
        {
            yield return new("$.range.spare", "It is not below 0.");
        }
        if (ability.Range?.SettlesAt is { } settlesAt and not (>= 0 and <= 1))
        {
            yield return new("$.range.settlesAt", $"It is a share of the wind-up, from 0 to 1, and not {settlesAt}.");
        }
        if (ability.MoveEndsUntil is { } moveEndsUntil && (!ability.MoveEnds || moveEndsUntil is not (>= 0 and <= 1)))
        {
            yield return new("$.moveEndsUntil", ability.MoveEnds ? $"It is a share of the wind-up, from 0 to 1, and not {moveEndsUntil}." : "With 'moveEnds' off no walk ends it, so there is no 'moveEndsUntil'.");
        }
        if (ability.RunsIn is { } run && (ability.Range is null || !(run.Speed > 0 && float.IsFinite(run.Speed)) || !(run.To >= 0 && float.IsFinite(run.To))))
        {
            yield return new("$.runsIn", "A run needs a range, a speed above 0 and a distance that is not below 0.");
        }
        foreach (string name in ability.Costs.Keys.Concat(ability.Spends).Where(name => !_abilities.Amounts.ContainsKey(name)))
        {
            yield return new(ability.Costs.ContainsKey(name) ? $"$.costs.{name}" : "$.spends", $"The game has no amount '{name}' for abilities.");
        }
        foreach (string name in ability.Costs.Keys.Concat(ability.Spends).Where(name => _abilities.Amounts.GetValueOrDefault(name) is Life))
        {
            yield return new(ability.Costs.ContainsKey(name) ? $"$.costs.{name}" : "$.spends", "An ability cannot cost life, since nobody would die of it.");
        }
        if (ability.Cooldown is not null && !_abilities.HasCooldowns())
        {
            yield return new("$.cooldown", "It needs the game to call AddClocks.");
        }
        if (ability.StoppedBy.FirstOrDefault(name => options.Conditions.All(condition => condition.Name != name)) is { } other)
        {
            yield return new("$.stoppedBy", $"The game has no condition '{other}' for abilities.");
        }
        foreach ((string member, Formula? seconds) in new[] { ("windUp", ability.WindUp), ("lasts", ability.Lasts), ("recovery", ability.Recovery) })
        {
            if (seconds is null)
            {
                continue;
            }
            if (IsOutside(seconds, 0, float.MaxValue))
            {
                yield return new($"$.{member}", "It is not below 0.");
            }
            IReadOnlySet<string> roles = _abilities.RolesIn(seconds);
            if (roles.FirstOrDefault(role => !IsSomebody(role)) is { } nobody)
            {
                yield return new($"$.{member}", NameOther(nobody, NameReader(seconds, nobody)));
            }
            else if (roles.Contains(Target) && ability.Targets.Any(static kind => kind is Point or Direction))
            {
                yield return new($"$.{member}", $"The ability can aim at a point, so there may be no '{Target}' to read.");
            }
        }
        if (ability.Repeats && TakesNoTime(ability) && ability.Cooldown is null)
        {
            yield return new("$.repeats", "It takes no time, so it would repeat in every step.");
        }
        if (ability.IsImmediate)
        {
            (string Member, bool IsThere)[] members =
            [
                ("windUp", !IsNone(ability.WindUp)), ("lasts", !IsNone(ability.Lasts)), ("recovery", !IsNone(ability.Recovery)), ("repeats", ability.Repeats),
                ("runsIn", ability.RunsIn is not null), ("takesPlace", ability.TakesPlace), ("standsStill", ability.StandsStill), ("on", ability.On.Count > 0),
                ("every", InTurn is not null), ("endedBy", ability.EndedBy.Count > 0),
            ];
            foreach ((string member, bool isThere) in members)
            {
                if (isThere)
                {
                    yield return new("$.isImmediate", $"An immediate use takes no time and moves nobody, so it goes without '{member}'.");
                }
            }
        }
        else if (ability.UsableWhileHeld)
        {
            yield return new("$.usableWhileHeld", "Whoever is held can give no orders, so it goes only with 'isImmediate'.");
        }
        bool doesNothing = ability.Do.Count == 0 && ability.Leaves is null;
        if (doesNothing && !ability.IsCosmetic)
        {
            yield return new("$.do", "It does nothing. If it is only to be seen, say so with 'isCosmetic'.");
        }
        else if (!doesNothing && ability.IsCosmetic)
        {
            yield return new("$.isCosmetic", "It is only seen, so it goes without 'do' and 'leaves'.");
        }
        (string Path, IEnumerable<string> Roles)[] ownNumbers =
        [
            ("$.range.least", ability.Range?.Least is { } least ? _abilities.RolesIn(least) : []),
            ("$.range.most", ability.Range is { } range ? _abilities.RolesIn(range.Most) : []),
            ("$.range.spare", ability.Range?.Spare is { } spare ? _abilities.RolesIn(spare) : []),
            ("$.needsSight", ability.NeedsSight.If is { } sight ? _abilities.RolesIn(sight) : []),
            ("$.attackWeight", ability.AttackWeight is { } attackWeight ? _abilities.RolesIn(attackWeight) : []),
            ("$.cooldown.seconds", ability.Cooldown is { } cooldown ? _abilities.RolesIn(cooldown.Seconds) : []),
            ("$.leaves.limit", ability.Leaves?.Limit is { } limit ? _abilities.RolesIn(limit) : []),
            ("$.leaves.placement.least", ability.Leaves?.Placement?.Least is { } nearest ? _abilities.RolesIn(nearest) : []),
            ("$.leaves.placement.most", ability.Leaves?.Placement is { } placement ? _abilities.RolesIn(placement.Most) : []),
            .. ability.Costs.Select(cost => ($"$.costs.{cost.Key}", (IEnumerable<string>)_abilities.RolesIn(cost.Value.Amount))),
            .. ability.Takes.Select((taken, index) => ($"$.takes[{index}].count", (IEnumerable<string>)_abilities.RolesIn(taken.Count))),
        ];
        if (ability.AttackWeight is { } counts && IsOutside(counts, 0, float.MaxValue))
        {
            yield return new("$.attackWeight", "It is not below 0.");
        }
        foreach ((string path, _) in ownNumbers.Where(static number => number.Roles.Any(static role => role != User)))
        {
            yield return new(path, $"It is asked for without a target, so it can read only the '{User}'.");
        }
        for (int index = 0; index < ability.Needs.Count; index++)
        {
            if (_abilities.RolesIn(ability.Needs[index].If).FirstOrDefault(role => !IsSomebody(role) && !(AnswersHarm && role == AnsweredHarm.RoleName)) is { } role)
            {
                yield return new($"$.needs[{index}].if", NameOther(role, _abilities.Names.FindReader(ability.Needs[index].If, role) is { } name ? $"'{name}'" : null));
            }
        }
        IEnumerable<string> rolesOfAi = (ability.Ai.If is { } when ? _abilities.RolesIn(when) : Enumerable.Empty<string>())
            .Concat(ability.Ai.Weight is { } weight ? _abilities.RolesIn(weight) : []);
        if (rolesOfAi.FirstOrDefault(role => !IsSomebody(role)) is { } stranger)
        {
            yield return new("$.ai", NameOther(stranger, ability.Ai.If is { } asked && _abilities.Names.FindReader(asked, stranger) is { } name ? $"'{name}' in 'if'"
                : ability.Ai.Weight is { } heavy && NameReader(heavy, stranger) is { } reader ? $"{reader} in 'weight'" : null));
        }
        if (ability.Ai.AimsAt == AbilityAimsAt.Self && !IsForPoint)
        {
            yield return new("$.ai.aimsAt", $"'self' is a point on the ground, so it goes with 'targets' of '{Point}'.");
        }
        if (ability.Ai.Reaches < 1 || (ability.Ai.Reaches > 1 && Area is null))
        {
            yield return new("$.ai.reaches", "It is how many an 'area' has to reach, from 1 on.");
        }
        if (ability.Ai.Apart is { } apart && !(apart >= 0 && float.IsFinite(apart)))
        {
            yield return new("$.ai.apart", "It is a distance in metres, not below 0.");
        }
        if (ability.Ai.Autocast && ability.On.Count > 0)
        {
            yield return new("$.ai.autocast", "An event starts it, so there is nothing to switch.");
        }
        if (ability.On.FirstOrDefault(static name => !AbilityEventNames.All.Contains(name)) is { } unheard)
        {
            yield return new("$.on", $"There is no event '{unheard}' for abilities. There are {string.Join(", ", AbilityEventNames.All)}.");
        }
        foreach (DefinitionFault fault in FindFaultsOfDeath())
        {
            yield return fault;
        }
        if (AnswersAmount && ability.Of is null)
        {
            yield return new("$.on", $"'{AbilityEventNames.Emptied}' and '{AbilityEventNames.Filled}' need 'of', the name of an amount.");
        }
        else if (ability.Of is { } amount && FindFaultOfAmount(amount) is { } wrongAmount)
        {
            yield return new("$.of", wrongAmount);
        }
        if (ability.Hits is not null && !ability.On.Any(static name => name is AbilityEventNames.Struck or AbilityEventNames.Strikes))
        {
            yield return new("$.hits", $"It goes with 'on' of '{AbilityEventNames.Struck}' or '{AbilityEventNames.Strikes}'.");
        }
        if (ability.Chance is { } chance && (ability.On.Count == 0 || _abilities.RolesIn(chance).Any(static role => role is not (User or AnsweredHarm.RoleName))))
        {
            yield return new("$.chance", $"It goes with 'on', and can read only the '{User}' and the harm that it answers.");
        }
        else if (HasChanceOfHarm && !AnswersHarm)
        {
            yield return new("$.chance", NameOther(AnsweredHarm.RoleName));
        }
        if (ability.Chance is { } likelihood && IsOutside(likelihood, 0, 1))
        {
            yield return new("$.chance", "It is a chance, from 0 to 1.");
        }
        if (ability.Ai.Weight is { } weighs && IsOutside(weighs, 0, float.PositiveInfinity))
        {
            yield return new("$.ai.weight", "It is not below 0.");
        }
        if (ability.Ai.Chance is { } drawn && (IsOutside(drawn, 0, 1) || _abilities.RolesIn(drawn).Any(static role => role != User)))
        {
            yield return new("$.ai.chance", $"It is a chance, from 0 to 1, and can read only the '{User}'.");
        }
        bool hasOnlyPointsHere = ability.Targets.All(static kind => kind is Point or Direction);
        foreach ((string member, Formula? time) in new[] { ("after", ability.Leaves?.After), ("seconds", ability.Leaves?.Seconds) })
        {
            if (time is not { } stays)
            {
                continue;
            }
            if (IsOutside(stays, 0, float.MaxValue))
            {
                yield return new($"$.leaves.{member}", "It is not below 0.");
            }
            if (_abilities.RolesIn(stays).FirstOrDefault(role => !IsSomebody(role) || (role == Target && hasOnlyPointsHere)) is { } role)
            {
                yield return new($"$.leaves.{member}", role is User or Target ? $"It is asked for without a target, so it can read only the '{User}'." : NameOther(role, NameReader(stays, role)));
            }
        }
        if (ability.On.Count > 0 && (ability.RunsIn is not null || ability.Leaves is { IsToggle: true }))
        {
            yield return new("$.on", "Whoever reacts does not walk to the target, and turns nothing off. So it has no 'runsIn' and no 'isToggle'.");
        }
        bool hasOnlyPoints = ability.Targets.All(static kind => kind is Point or Direction);
        foreach (DefinitionFault fault in FindFaults("$.do", Do, hasTarget: !hasOnlyPoints && !(IsForDeath && ability.Targets.All(static kind => kind == Self)), hasItem: ability.PaysAt == AbilityPayment.Effect && ability.On.Count == 0, AnswersHarm)
            .Concat(FindFaults("$.onHit", OnHit, hasTarget: true, hasItem: false, AnswersHarm)))
        {
            yield return fault;
        }
        if ((ability.OnHit.Count > 0) != _all.Exists(static effect => effect.Effect.Shoot is not null))
        {
            yield return new("$.onHit", "It is what a shot does, so it goes with 'shoot', and 'shoot' with it.");
        }
        if (_all.Exists(effect => effect != InTurn && ShootsInTurn(effect.Effect)))
        {
            yield return new("$.do", "Only one 'shoot' has 'every', and none in an 'area' or a 'delayed'.");
        }
        if (IsForDirection && AllFromPlaces.Count > 0)
        {
            yield return new("$.do", $"'{Direction}' says only which way the user aims, which is no target for a shot from a place. Use '{Point}'.");
        }
        if (IsForDirection && _all.Exists(static effect => effect.Effect.Shoot?.From == ShotOrigin.Above))
        {
            yield return new("$.do", $"A shot from above comes down on a place, and '{Direction}' says only which way. Use '{Point}'.");
        }
        if (_all.Exists(static effect => effect.Effect.Shoot is { } shoot && (shoot.OnHit.Count > 0 || shoot.Again)))
        {
            yield return new("$.do", "A 'shoot' has 'onHit' and 'again' only where it stands in the 'onHit' of the ability.");
        }
        if (_kept.Exists(effect => effect.Effect.Shoot is not null && !OnHit.Contains(effect)))
        {
            yield return new("$.onHit", "What a shot shoots where it ends stands in 'onHit' itself, not in an 'area', a 'chain', a 'delayed' or another 'shoot'.");
        }
        if (_kept.Exists(static effect => ShootsInTurn(effect.Effect)))
        {
            yield return new("$.onHit", "What a shot shoots where it ends leaves at once, so it goes without 'every'.");
        }
        if (_kept.Exists(static effect => effect.Effect.Shoot?.Strays is not null))
        {
            yield return new("$.onHit", "What a shot shoots where it ends goes without 'strays'.");
        }
        if (_kept.Exists(static effect => effect.Effect.Shoot is { Leads: true, To: not ShotAim.Nearest }))
        {
            yield return new("$.onHit", "What a shot shoots where it ends has a target only with 'to' of 'nearest', so 'leads' goes with that.");
        }
        if (_kept.Exists(static effect => effect.Effect.Shoot is { } shoot && (shoot.From != ShotOrigin.User || shoot.AttachmentPoint is not null)))
        {
            yield return new("$.onHit", "What a shot shoots where it ends begins there, so it goes without 'from' and 'attachmentPoint'.");
        }
        if (_kept.Exists(static effect => effect.Effect.Shoot?.Orbits is not null))
        {
            yield return new("$.onHit", "What a shot shoots where it ends flies off from there, so it goes without 'orbits'.");
        }
        if (_kept.Exists(static effect => effect.Effect.Shoot?.To == ShotAim.Among))
        {
            yield return new("$.onHit", "What a shot shoots where it ends flies on or at the 'nearest', not 'among' several.");
        }
        if (_kept.Exists(static effect => effect.Effect.Delayed?.Until?.Contains(Action) == true))
        {
            yield return new("$.onHit", $"A shot is no action, so a 'delayed' where it ends goes without '{Action}' in 'until'.");
        }
        if (_all.Exists(static effect => effect.Effect.Area?.Speed is not null && FindAll(effect.Effect.Area.Do).Any(static inner => inner.Delayed?.Until?.Contains(Action) == true)))
        {
            yield return new("$.do", $"The edge of an 'area' with 'speed' goes on without the action, so a 'delayed' in it goes without '{Action}' in 'until'.");
        }
        foreach (DefinitionFault fault in FindFaultsOfWhatStays(hasOnlyPoints))
        {
            yield return fault;
        }
    }

    private string? FindFaultOfAmount(string name) =>
        !AnswersAmount ? $"It goes with 'on' of '{AbilityEventNames.Emptied}' or '{AbilityEventNames.Filled}'."
            : !_abilities.Amounts.TryGetValue(name, out Amount? amount) ? $"The game has no amount '{name}' for abilities."
            : amount is Life ? $"Life is no such amount. Use 'on' of '{AbilityEventNames.Harmed}' or '{AbilityEventNames.Dies}'."
            : null;

    private IEnumerable<DefinitionFault> FindFaultsOfDeath()
    {
        AbilityDefinition ability = Ability;
        if (!IsForDeath)
        {
            if (ability.Source == AbilitySource.Killer)
            {
                yield return new("$.source", $"'killer' goes with 'on' of '{AbilityEventNames.Dies}'.");
            }
            yield break;
        }
        if (ability.On.Count > 1)
        {
            yield return new("$.on", $"'{AbilityEventNames.Dies}' is alone in its list.");
        }
        if (ability.Targets.FirstOrDefault(static kind => kind is Point or Direction or Dead) is { } kind)
        {
            yield return new("$.targets", $"Whoever dies does it where they died, with '{Self}', or to whoever caused it, so not to '{kind}'.");
        }
        (string Member, bool IsThere)[] members =
        [
            ("windUp", !IsNone(ability.WindUp)), ("lasts", !IsNone(ability.Lasts)), ("recovery", !IsNone(ability.Recovery)), ("costs", ability.Costs.Count > 0),
            ("takes", ability.Takes.Count > 0), ("spends", ability.Spends.Count > 0), ("cooldown", ability.Cooldown is not null), ("needs", ability.Needs.Count > 0),
            ("leaves", ability.Leaves is not null), ("shoot", _all.Exists(static effect => effect.Effect.Shoot is not null)),
        ];
        foreach ((string member, _) in members.Where(static member => member.IsThere))
        {
            yield return new("$.on", $"Whoever dies takes no time, pays nothing and is gone by then, so it goes without '{member}'.");
        }
    }

    private IEnumerable<DefinitionFault> FindFaults(string list, IReadOnlyList<PlannedEffect> effects, bool hasTarget, bool hasItem, bool hasHarm, bool isInChain = false)
    {
        for (int index = 0; index < effects.Count; index++)
        {
            PlannedEffect effect = effects[index];
            string path = $"{list}[{index}]";
            if (effect.FindFault() is { } fault)
            {
                yield return new(path, fault);
            }
            else if (effect.Roles.FirstOrDefault(role => !IsSomebody(role) && !(role == Held && effect.OnlyCommandsHeld) && !(role == Point && effect.CanReadPoint) && !(hasItem && role == ItemInUse.RoleName) && !(isInChain && role == ChainTurn.RoleName) && !(hasHarm && role == AnsweredHarm.RoleName)) is { } role)
            {
                yield return new(path, NameOther(role, effect.NameReader(role)));
            }
            else if (effect.RolesOfNext.FirstOrDefault(role => !IsSomebody(role) && !(role == ChainTurn.RoleName && effect.Effect.Chain is not null) && !(hasHarm && role == AnsweredHarm.RoleName)) is { } other)
            {
                yield return new(path, NameOther(other, effect.NameReader(other)));
            }
            else if (!hasTarget && effect.NeedsTarget)
            {
                yield return new(path, "It needs a target, and the ability is only for points, or for the place where its user died.");
            }
            else if (effect.Effect is { Strike: null, Harms: null, Gives: null, Releases: null, Command: null, Delayed: null } && (effect.HasNumberOfTarget || effect.HasNumberOfPoint || effect.HasNumberOfItem || effect.HasNumberOfHarm))
            {
                yield return new(path, $"The size of an area, the number of shots, how far they look for somebody, how many share them, the time between them, how they stray, the limit of those that circle and the numbers of a chain can read only the '{User}'.");
            }
            if (effect.Effect.Strike is { } strike)
            {
                foreach (string wrong in FindFaultsOfBlow(strike.Harm ?? [], strike.HitChance, strike.CriticalChance))
                {
                    yield return new(path, wrong);
                }
            }
            foreach (DefinitionFault inner in FindFaults(
                $"{path}.{(effect.Effect.Shoot is not null ? "shoot.onHit" : effect.Effect.Chain is not null ? "chain.do" : effect.Effect.Delayed is not null ? "delayed.do" : "area.do")}", effect.Inner,
                hasTarget: hasTarget || effect.Effect.Delayed is null, hasItem: hasItem && effect.Effect is { Area.Speed: null, Chain: null, Delayed: null }, hasHarm, isInChain || effect.Effect is { Chain: not null } or { Delayed: not null }))
            {
                yield return inner;
            }
        }
    }

    private IEnumerable<DefinitionFault> FindFaultsOfWhatStays(bool hasOnlyPoints)
    {
        AbilityLeaves? leaves = Ability.Leaves;
        bool endsWithAction = leaves?.Until?.Contains(Action) == true || _all.Exists(static effect => effect.Effect.Delayed?.Until?.Contains(Action) == true);
        if (endsWithAction == IsNone(Ability.Lasts))
        {
            yield return new("$.lasts", $"'lasts' goes with something in 'leaves' or 'delayed' that has '{Action}' in 'until'.");
        }
        if (leaves is null)
        {
            yield break;
        }
        if (leaves.Create is null == leaves.Attach is null)
        {
            yield return new("$.leaves", "It has either 'create' or 'attach'.");
        }
        if (leaves.Create is { } create && create.Definition.Projectile is not null)
        {
            yield return new("$.leaves.create", $"'{create.Id}' is shot. Use 'shoot'.");
        }
        if (leaves.Within is { } within && (!(within >= 0 && float.IsFinite(within)) || leaves.Create?.Definition is not { Body: not null, IsItem: false }))
        {
            yield return new("$.leaves.within", "It is a distance in metres, not below 0, and only for a 'create' with a body.");
        }
        if (leaves.Placement is { } placement)
        {
            if (leaves.Create is null || leaves.CarriedBy is not null)
            {
                yield return new("$.leaves.placement", "It is for a 'create' that nobody carries.");
            }
            if (placement.Directions.Count is 0 or > AbilityPlacement.MostDirections)
            {
                yield return new("$.leaves.placement.directions", $"It has 1 to {AbilityPlacement.MostDirections} directions.");
            }
            float least = placement.Least is { } known && Abilities.TryGetConstant(known, out float always) ? always : 0;
            if (placement.Least is { } nearest && IsOutside(nearest, 0, float.MaxValue))
            {
                yield return new("$.leaves.placement.least", "It is a distance in metres, not below 0.");
            }
            else if (IsOutside(placement.Most, Math.Max(float.Epsilon, least), float.MaxValue))
            {
                yield return new("$.leaves.placement.most", "It is a distance in metres, above 0 and not below 'least'.");
            }
        }
        if (leaves is { Attach: null, To: not User })
        {
            yield return new("$.leaves.to", "It says who gets what 'attach' gives. What 'create' makes comes at the target or the point, and 'carriedBy' says who carries it.");
        }
        if (leaves.Limit is null && leaves.AtLimit != AbilityAtLimit.Refuses)
        {
            yield return new("$.leaves.atLimit", "It says what happens at the 'limit', so there has to be one.");
        }
        if (leaves.CarriedBy is not null && leaves.Create?.Definition.Volume is null)
        {
            yield return new("$.leaves.carriedBy", "Only a volume is carried.");
        }
        foreach ((string member, string? who) in new[] { ("carriedBy", leaves.CarriedBy), ("to", leaves.To) })
        {
            if (who is not (null or User or Target) || (who == Target && hasOnlyPoints))
            {
                yield return new($"$.leaves.{member}", hasOnlyPoints ? $"It is the '{User}'." : $"It is the '{User}' or the '{Target}'.");
            }
        }
        if (leaves.Until?.FirstOrDefault(static end => end is not (User or Target or Action)) is { } unknown)
        {
            yield return new("$.leaves.until", $"There is no end '{unknown}'. There are {User}, {Target} and {Action}.");
        }
        if (leaves is { Until: null, Seconds: null, IsToggle: false })
        {
            yield return new("$.leaves", "Nothing ends it. Give it 'until' or 'seconds', or say \"until\": [] if that is right.");
        }
    }

    /// <summary>What is wrong with the numbers of a blow, of an ability or of a weapon, as far as they can be told without somebody who strikes.</summary>
    internal static IEnumerable<string> FindFaultsOfBlow(IReadOnlyList<AbilityHarm> harm, Formula? hitChance, Formula? criticalChance)
    {
        if ((hitChance is not null && IsOutside(hitChance, 0, 1)) || (criticalChance is not null && IsOutside(criticalChance, 0, 1)))
        {
            yield return "'hitChance' and 'criticalChance' are chances, from 0 to 1.";
        }
        if (harm.Any(static part => !(part.Chance >= 0 && part.Chance <= 1)))
        {
            yield return "The 'chance' of a harm is from 0 to 1.";
        }
        if (harm.Any(static part => IsOutside(part.Least, 0, float.MaxValue) || (part.Most is { } most && IsOutside(most, 0, float.MaxValue))))
        {
            yield return "The 'least' and 'most' of a harm are not below 0.";
        }
        if (harm.Count > HarmList<HarmRange>.MostParts)
        {
            yield return $"A blow has at most {HarmList<HarmRange>.MostParts} parts of harm.";
        }
    }

    private static bool IsOutside(Formula formula, float least, float most) =>
        Abilities.TryGetConstant(formula, out float value) && !(value >= least && value <= most);

    /// <summary>Whether it is over at once, whoever uses it.</summary>
    public static bool TakesNoTime(AbilityDefinition ability) => IsNone(ability.WindUp) && IsNone(ability.Lasts) && IsNone(ability.Recovery) && !ShootsInTurn(ability);

    private static bool ShootsInTurn(AbilityDefinition ability)
    {
        for (int index = 0; index < ability.Do.Count; index++)
        {
            if (ShootsInTurn(ability.Do[index]))
            {
                return true;
            }
        }
        return false;
    }

    // Those of a list come before those in them.
    private static IEnumerable<AbilityEffect> FindAll(IReadOnlyList<AbilityEffect> effects) =>
        effects.Count == 0 ? [] : effects.Concat(effects.SelectMany(static effect => FindAll(effect.Area?.Do ?? effect.Chain?.Do ?? effect.Delayed?.Do ?? effect.Shoot?.OnHit ?? [])));

    private static bool Strikes(PlannedEffect effect) =>
        effect.Effect.Strike is not null || ((effect.Effect.Chain is not null || effect.Effect.Delayed is { IsAtPlaces: false }) && effect.Inner.Any(Strikes));

    private static bool ShootsInTurn(AbilityEffect effect) => !IsNone(effect.Shoot?.Every);

    private static bool IsNone(Formula? seconds) => seconds is null || (Abilities.TryGetConstant(seconds, out float value) && value == 0);

    private bool IsSomebody(string role) => role is User or Target || (role == Maker && Ability.Source == AbilitySource.Maker);

    private string? NameReader(Formula formula, string role) => _abilities.Names.FindReader(formula, role) is { } name ? $"'{name}'" : null;

    private static string NameOther(string role, string? reader = null) => role == Maker ? $"The '{Maker}' can be read only with \"source\": \"{Maker}\"."
        : role == Held ? $"'{Held}' is only for somebody or a place that a command names."
        : role == Point ? $"'{Point}' can be read only in 'distance', by the numbers, the 'when' and the 'chance' of an effect."
        : role == ItemInUse.RoleName ? $"The '{role}' can be read only in 'do', by an ability that is ordered and pays at the effect."
        : role == ChainTurn.RoleName ? $"'{ChainTurn.Name}' can be read only within a 'chain' or a 'delayed'."
        : role == DrawnNumber.RoleName ? $"'{DrawnNumber.Name}' can be read only in the 'prefers' of a 'shoot' or a 'chain'."
        : role == AnsweredHarm.RoleName
            ? $"'harm.done', 'harm.life_lost', 'harm.kept_off', 'harm.critical' and '{AnsweredHarm.WeaponName}' can be read only in 'do', 'onHit', 'needs' and 'chance', by an ability with 'on' of '{AbilityEventNames.Struck}', '{AbilityEventNames.Harmed}', '{AbilityEventNames.Strikes}' or '{AbilityEventNames.Kills}'."
        : $"An ability has nobody with the role '{role}'{(reader is null ? "" : $", which {reader} reads")}, only the '{User}' and the '{Target}'.";
}

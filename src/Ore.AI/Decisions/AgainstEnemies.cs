// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.AI.Targets;
using Ore.Content.Formulas;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>What all choices have that are made against enemies whom the actor knows: their forced target, else whoever has the highest score.</summary>
public abstract record AgainstEnemies : ChoiceSettings
{
    /// <summary>Whether only those count who did something to the actor, or to somebody whose harm they share. With <see cref="KeepsTarget"/> the target that is kept counts too.</summary>
    public bool OnlyAttackers { get; init; }

    /// <summary>With <see cref="OnlyAttackers"/>, from when on somebody is one. With <see cref="AttackMoment.Order"/>, whoever gives up before a blow has fallen is let go.</summary>
    public AttackMoment AttackersFrom { get; init; }

    internal bool CountsFromOrder => OnlyAttackers && AttackersFrom == AttackMoment.Order;

    /// <summary>How far the enemy may be from the actor, or from where they belong, in metres.</summary>
    public float Within { get; init; } = float.PositiveInfinity;

    /// <summary>Whether somebody without an enemy of their own takes that of whom they guard, or of their leader, however far it is.</summary>
    public bool Assists { get; init; } = true;

    /// <summary>Leaves out who does not fulfil it, or null. The formulas read the actor without a role, the enemy as <c>target</c>, and the names <c>threat</c>,
    /// <c>nearness</c>, <c>seconds_since_threat</c>, <c>attacked_by_leader</c>, <c>in_sight</c>, <c>threat_to_leader</c> and <c>attack_room</c>. Their forced target is not asked for it.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Condition? Only { get; init; }

    /// <summary>What makes an enemy worth attacking, by names of its own, or null for the usual score: their share of the greatest threat and a tenth of their
    /// nearness, or their nearness alone while nobody is a threat. The sum is their score, and the highest goes first. The formulas read
    /// what <see cref="Only"/> reads, and <c>threat_share</c>. One that is not finite counts as 0.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, Formula>? Prefers
    {
        get;
        init
        {
            field = value;
            Considerations = value is null ? [] : [.. value.Select(static one => (one.Key, one.Value))];
        }
    }

    /// <summary>By how much the score of another has to be higher before the target changes.</summary>
    public double SwitchMargin { get; init; } = 0.1;

    // Read in each decision, for which the dictionary would allocate.
    [JsonIgnore]
    internal (string Name, Formula Formula)[] Considerations { get; private init; } = [];

    /// <summary>Whether the target is left only for a forced one, or when it no longer counts, such as since it died, was let go or
    /// was forgotten. It is kept from one order to the next. Without it another with a higher score takes its place.</summary>
    public bool KeepsTarget { get; init; }

    /// <summary>Whether the present target still counts once the actor has forgotten it, as long as the order against it goes on and it is not beyond <see cref="Within"/>. Without it that order
    /// ends then, so whoever hides for long enough gets away.</summary>
    public bool RemembersTarget { get; init; }

    /// <summary>Whether only the enemy who goes first counts. If there is no order against them, the next choice is asked and not the next enemy.</summary>
    public bool OnlyFirst { get; init; }

    /// <inheritdoc/>
    protected internal override string? FindFault() =>
        !(Within > 0) ? "'within' is above 0"
        : AttackersFrom != AttackMoment.Blow && !OnlyAttackers ? "'attackersFrom' counts only with 'onlyAttackers'"
        : !(SwitchMargin >= 0 && double.IsFinite(SwitchMargin)) ? "'switchMargin' is 0 or more, and finite"
        : Prefers is { Count: 0 } ? "'prefers' has no formula"
        : null;

    internal override string? FindFormulaFault(FactNames names)
    {
        if (Only is { } only && EnemyNames.FindFault("'only'", names.RolesIn(only), names.NamesRole(only, CombatRules.Source), hasShare: false) is { } fault)
        {
            return fault;
        }
        foreach ((string name, Formula formula) in Considerations)
        {
            if (EnemyNames.FindFault($"'{name}' of 'prefers'", names.RolesIn(formula), names.NamesRole(formula, CombatRules.Source), hasShare: true) is { } wrong)
            {
                return wrong;
            }
        }
        return null;
    }

    /// <summary>Whether the other says the same, with formulas of the same text in the same order.</summary>
    public virtual bool Equals(AgainstEnemies? other) =>
        base.Equals(other) && OnlyAttackers == other.OnlyAttackers && AttackersFrom == other.AttackersFrom && Within == other.Within && Assists == other.Assists
        && KeepsTarget == other.KeepsTarget && RemembersTarget == other.RemembersTarget && OnlyFirst == other.OnlyFirst && SwitchMargin == other.SwitchMargin
        && Only?.ToString() == other.Only?.ToString() && (Prefers is null) == (other.Prefers is null)
        && Considerations.Select(static one => (one.Name, one.Formula.ToString())).SequenceEqual(other.Considerations.Select(static one => (one.Name, one.Formula.ToString())));

    /// <inheritdoc/>
    public override int GetHashCode() =>
        HashCode.Combine(base.GetHashCode(), (OnlyAttackers, AttackersFrom), Within, Assists, SwitchMargin, KeepsTarget, (RemembersTarget, OnlyFirst), Considerations.Length);

    /// <summary>Whom the actor keeps attacking if they still count, or the default.</summary>
    internal EntityId KeptOf(in DecisionContext context) =>
        !KeepsTarget ? default : context.Kept != default ? context.Kept : context.Target;

    /// <summary>Finds those whom the actor may attack, the first choice first.</summary>
    /// <param name="context">The actor.</param>
    /// <param name="enemies">Gets them.</param>
    /// <param name="scoring">Without <see cref="Prefers"/>, may say how much each is worth attacking, or null for the usual score.</param>
    /// <returns>Why there is nobody, if there is nobody.</returns>
    internal string FindEnemies(in DecisionContext context, List<EntityId> enemies, IScoresEnemies? scoring = null)
    {
        WorldView world = context.World;
        Vector3 own = world.GetPlace(context.Actor).Position;
        context.TryGetAnchor(out EntityId friend, out _);
        bool belongs = context.TryGetLeashPlace(out NavigationPlace anchor);
        context.TryGetForcedTarget(out EntityId forced);
        using RentedList<KnownOther> known = new();
        context.Options.Awareness.FindKnown(world, context.Actor, known.List);
        using RentedList<KnownEnemy> found = new();
        string why = "they know no enemy";
        EntityId lastTarget = context.Ordered != default ? context.Ordered : KeptOf(context);
        EntityId common = friend != default ? context.Brains.FindTarget(world, friend) : default;
        bool IsWithin(Vector3 place, float distance) => distance <= Within || (belongs && Vector3.Distance(anchor.Position, place) <= Within);
        foreach (KnownOther other in known.List)
        {
            if (!context.IsEnemy(other.Other) || (OnlyAttackers && other.Other != forced && other.Other != context.Ordered && !IsAttacker(context, other, isKept: other.Other == lastTarget)))
            {
                continue;
            }
            float distance = Vector3.Distance(own, other.Place.Position);
            if (!IsWithin(other.Place.Position, distance))
            {
                why = "the enemies are too far away";
            }
            else if (context.Ignores(other.Other))
            {
                why = "they leave the enemies alone for now";
            }
            else if (other.Other != context.Target && !context.MayBegin(other.Other, other.Place, other.Threat))
            {
                why = "it would lead too far from where they belong";
            }
            else if (other.Other != forced && !EnemyScores.Passes(context, Only, Within, Of(other, distance, common, friend)))
            {
                why = "'only' leaves the enemies out";
            }
            else
            {
                found.List.Add(Of(other, distance, common, friend));
            }
        }
        if (RemembersTarget && context.IsEnemy(context.Target) && !Has(found.List, context.Target) && !context.Ignores(context.Target)
            && !context.Options.Awareness.TryGetKnown(world, context.Actor, context.Target, out _))
        {
            Vector3 place = world.GetPlace(context.Target).Position;
            float distance = Vector3.Distance(own, place);
            KnownEnemy target = new(context.Target, 0, double.PositiveInfinity, distance, context.Target == common, IsSeen: false, friend);
            if (IsWithin(place, distance) && (context.Target == forced || EnemyScores.Passes(context, Only, Within, target)))
            {
                found.List.Add(target);
            }
        }
        EnemyScores.AddBest(context, this, scoring, found.List, Has(found.List, forced) ? forced : lastTarget, enemies);
        if (Assists && context.IsEnemy(common)
            && !enemies.Contains(common) && !context.Ignores(common) && context.MayBegin(common, world.GetPlace(common), 0)
            && (Only is null || common == forced || PassesAsCommon(context, common, own, friend)))
        {
            enemies.Insert(common == forced ? 0 : enemies.Count, common);
        }
        LeaveOutFailed(context, enemies);
        if (OnlyFirst && enemies.Count > 1)
        {
            // The target of the leader comes last in the list, also if it is the kept one.
            EntityId first = enemies.Contains(forced) ? forced : enemies.Contains(lastTarget) ? lastTarget : enemies[0];
            enemies.Clear();
            enemies.Add(first);
        }
        return why;
    }

    private static bool Has(List<KnownEnemy> enemies, EntityId who)
    {
        foreach (KnownEnemy enemy in enemies)
        {
            if (enemy.Who == who)
            {
                return true;
            }
        }
        return false;
    }

    private static void LeaveOutFailed(in DecisionContext context, List<EntityId> enemies)
    {
        bool hasOther = false;
        foreach (EntityId enemy in enemies)
        {
            hasOther |= !context.HasFailedAgainst(enemy);
        }
        for (int index = enemies.Count - 1; hasOther && index >= 0; index--)
        {
            if (context.HasFailedAgainst(enemies[index]))
            {
                enemies.RemoveAt(index);
            }
        }
    }

    /// <summary>Whether the target of the present order counted only since they attacked, and do so no more, before a blow has fallen.</summary>
    internal bool HasGivenUp(in DecisionContext context, EntityId target)
    {
        WorldView world = context.World;
        return CountsFromOrder
            && context.IsEnemy(target)
            && context.Options.Awareness.TryGetKnown(world, context.Actor, target, out KnownOther known)
            && !IsAttacker(context, known, isKept: true)
            && !(context.TryGetForcedTarget(out EntityId forced) && forced == target)
            && !(Assists && context.TryGetAnchor(out EntityId friend, out _) && friend != default && context.Brains.FindTarget(world, friend) == target);
    }

    private bool IsAttacker(in DecisionContext context, in KnownOther other, bool isKept) =>
        other.Threat > 0
        || (isKept && (!CountsFromOrder || HasBegun(context, other.Other)))
        || (CountsFromOrder && context.IsOneOfTheirs(context.Brains.FindTarget(context.World, other.Other)));

    // Whoever was struck remembers it, so a blow of the actor or of their leader counts too.
    private static bool HasBegun(in DecisionContext context, EntityId enemy) =>
        HasBegunWith(context, enemy, context.Actor) || (context.TryGetAnchor(out EntityId friend, out _) && friend != default && HasBegunWith(context, enemy, friend));

    private static bool HasBegunWith(in DecisionContext context, EntityId enemy, EntityId one) =>
        IsThreatTo(context, enemy, one) || context.Options.Awareness.HasAttacked(context.World, one, enemy);

    private static bool IsThreatTo(in DecisionContext context, EntityId who, EntityId other) =>
        context.Options.Awareness.TryGetKnown(context.World, who, other, out KnownOther known) && known.Threat > 0;

    internal static KnownEnemy Of(in KnownOther other, float distance, EntityId common, EntityId leader) =>
        new(other.Other, other.Threat, other.SecondsSinceThreat, distance, other.Other == common, other.IsSeen, leader);

    // The target of the leader, whom the actor may not know.
    private bool PassesAsCommon(in DecisionContext context, EntityId other, Vector3 own, EntityId leader)
    {
        KnownEnemy enemy = context.Options.Awareness.TryGetKnown(context.World, context.Actor, other, out KnownOther known)
            ? Of(known, Vector3.Distance(own, known.Place.Position), other, leader)
            : new(other, 0, double.PositiveInfinity, Vector3.Distance(own, context.World.GetPlace(other).Position), IsAttackedByLeader: true, IsSeen: false, leader);
        return EnemyScores.Passes(context, Only, Within, enemy);
    }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.Projectiles;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>On a shot: what it was shot with. Its numbers are those of the moment in which it left.</summary>
/// <param name="Ability">The ability that shot it.</param>
/// <param name="User">Who used it, who may be gone.</param>
/// <param name="IsReaction">Whether the use was a reaction, to which no other reaction answers.</param>
/// <param name="Blows">The numbers of its blows, in the order of the effects, or null if none strikes.</param>
/// <param name="Areas">The size of each area, in the order of the effects.</param>
/// <param name="Weapon">The weapon of its blow, if it strikes with one, as in <see cref="AbilityOrigin.Weapon"/>.</param>
/// <param name="From">Where it left from.</param>
internal sealed record AbilityShot(
    DefinitionReference<AbilityDefinition> Ability,
    EntityId User,
    bool IsReaction,
    IReadOnlyList<KeptBlow>? Blows,
    IReadOnlyList<AreaSize> Areas,
    EntityId Weapon = default,
    BlowStart? From = null) : RuleParameters
{
    /// <summary>The numbers of the commands that it gives where it ends, by the names of their parameters and in the order of the effects, or null if no command has a formula. One that reads the target is not among them.</summary>
    public IReadOnlyList<IReadOnlyDictionary<string, float?>>? Numbers { get; init; }

    /// <summary>The numbers of the chains, in the order of the effects, or null if there is none.</summary>
    public IReadOnlyList<KeptChain?>? Chains { get; init; }

    /// <summary>The numbers of what happens later, in the order of the effects, or null if nothing does.</summary>
    public IReadOnlyList<KeptDelay?>? Delays { get; init; }

    /// <summary>The numbers of the shots that leave their user later, in the order of the effects, or null if none do.</summary>
    public IReadOnlyList<KeptShots?>? Shots { get; init; }

    /// <summary>What its effects give or do as harm over time, in the order of the effects, or null if none of these reads the user. One that reads the target is not among them.</summary>
    public IReadOnlyList<KeptGift?>? Gifts { get; init; }

    /// <summary>For one that circles around its user: which of the effects of the ability has shot it. It stays when the shot is let go.</summary>
    public int? Orbit { get; init; }

    /// <summary>How many shots leave where it ends, in the order of the effects, or null if none do.</summary>
    public IReadOnlyList<int>? Counts { get; init; }

    /// <summary>How far in metres those look for somebody that leave where it ends, in the order of the effects, or null if none do.</summary>
    public IReadOnlyList<float>? Within { get; init; }

    /// <summary>For one that left where another ended: which of the kept effects shot it, whose <see cref="AbilityShooting.OnHit"/> it does. Null for one that its user shot.</summary>
    public int? SplitBy { get; init; }

    /// <summary>The harm that the reaction answers whose shot, area or chain it is, or null. What reads it is not among the numbers.</summary>
    public AnsweredHarm? Harm { get; init; }

    /// <summary>The numbers of <see cref="Weapon"/> that reactions read, by their names, or null if none reads any or no weapon strikes.</summary>
    public IReadOnlyDictionary<string, float>? WeaponNumbers { get; init; }

    /// <summary>Who shot it, if it is the shot of somebody else by now, or null for <see cref="User"/>. They may be gone.</summary>
    public EntityId? FirstUser { get; init; }

    /// <summary>With <see cref="AbilitySource.Maker"/>: who that is, who may be gone, and otherwise null.</summary>
    public EntityId? Maker { get; init; }

    /// <summary>Whose deed it is, if it is not that of the user. A shot that somebody has turned away is theirs.</summary>
    [JsonIgnore]
    public EntityId? MadeBy => FirstUser is null ? Maker : null;

    /// <summary>Whom its formulas read as the user, since its numbers are theirs.</summary>
    [JsonIgnore]
    public EntityId FormulaUser => FirstUser ?? User;

    /// <summary>The same with its numbers, as that of somebody else. The weapon stays with whoever shot it.</summary>
    // Once for each that ends as the shot of somebody else.
    [IgnoreAllocation]
    public AbilityShot For(EntityId owner) => owner == User ? this : this with { User = owner, FirstUser = FormulaUser, Weapon = default, WeaponNumbers = null };

    /// <summary>The same for the reaction to some harm, since what reads that harm is worked out later.</summary>
    [IgnoreAllocation]
    public AbilityShot Answering(AnsweredHarm? harm) => Harm == harm ? this : this with { Harm = harm };

    /// <summary>The same from somewhere else, such as from where somebody has turned it away.</summary>
    [IgnoreAllocation]
    public AbilityShot LeavingFrom(BlowStart from) => this with { From = from };
}

/// <param name="Numbers">What it deals, or null if that depends on who is struck.</param>
/// <param name="Push">As in <see cref="AbilityStrike.Push"/>, or null if that depends on who is struck.</param>
[method: JsonConstructor]
internal readonly record struct KeptBlow(BlowNumbers? Numbers, float? Push);

internal sealed class AbilityShotRule(Abilities abilities) : Rule<AbilityShot>, IReactTo<ProjectileHit>, IReactTo<ProjectileExpired>
{
    /// <summary>In metres, so that the middle of an area is not in the wall.</summary>
    public const float FromWall = 0.2f;

    private readonly Abilities _abilities = abilities;

    public void React(RuleContext rule, in ProjectileHit happened) =>
        End(rule, happened.Shooter, happened.Body, happened.Point, happened.Normal, happened.Velocity);

    public void React(RuleContext rule, in ProjectileExpired happened) => End(rule, happened.Shooter, default, happened.Point, Vector3.Zero, happened.Velocity);

    // The shooter is whose shot it is by now, which is not always whoever used the ability.
    private void End(RuleContext rule, EntityId shooter, EntityId body, Vector3 at, Vector3 normal, Vector3 velocity)
    {
        AbilityShot shot = Parameters(rule).For(shooter);
        shot = rule.World.TryGetProjectile(rule.Owner, out Projectile flying) && flying.FindBlowOrigin(rule.World) is { } origin ? shot.LeavingFrom(origin) : shot;
        Vector3 point = at + (normal * FromWall);
        EffectAim aim = EffectAim.Of(shot, body, point) with
        {
            From = velocity.LengthSquared() > 0 ? point - velocity : point,
            Aimed = point,
            Normal = normal,
        };
        AbilityPlan plan = _abilities.PlanOf(shot.Ability.Definition);
        IReadOnlyList<PlannedEffect> effects = shot.SplitBy is { } by ? plan.Kept[by].Inner : plan.OnHit;
        for (int index = 0; index < effects.Count; index++)
        {
            effects[index].DoInTurn(rule, aim);
        }
    }
}

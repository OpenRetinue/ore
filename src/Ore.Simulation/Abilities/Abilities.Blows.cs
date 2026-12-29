// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

// What an ability would do, for a tooltip.
public sealed partial class Abilities
{
    /// <summary>Finds what each <c>strike</c> and each <c>harms</c> of an ability would do if somebody used it now, such as for a tooltip: with their weapon, their attributes and what rules
    /// add before a target is known, as <see cref="Actors.Life.Release(WorldView, EntityId, EntityId, in BlowNumbers)"/> does. With <see cref="StrikeWeapons.All"/> there is one for each weapon, and with
    /// <see cref="StrikeWeapons.Alternate"/> the one of the weapon whose turn is next. If the swings of the weapon have blows of their own, there is one for each weapon and share of these, with
    /// <see cref="AbilityBlow.PerUse"/>.</summary>
    /// <remarks>What has a <c>when</c> that does not hold now is left out. What an ability leaves behind, what answers its blows, the bonuses that count when a blow lands and what the target
    /// takes off are not in it. Nothing is changed or drawn.</remarks>
    /// <param name="world">Reads the state, also in <see cref="WorldView.AsIf{T}(AsIf, Func{WorldView, T})"/>.</param>
    /// <param name="user">Who would use it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="found">Gets them in place of what it has, those of <see cref="AbilityDefinition.OnHit"/> last.</param>
    public void FindBlows(WorldView world, EntityId user, AbilityDefinition ability, List<AbilityBlow> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ability);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        if (!world.Exists(user))
        {
            return;
        }
        FactScope scope = RentScopeOf(world, user, target: null, ability);
        try
        {
            new BlowSearch(this, PlanOf(ability), scope, found).Run();
        }
        finally
        {
            scope.Return();
        }
    }

    /// <summary>The seconds from the start of one use to the start of the next, if somebody used an ability again and again from where they stand, or null if a time reads a target that is not
    /// given. A use ends with its recovery, and the next one waits for the cooldown too, which begins when the ability is paid. With several swings of the weapon it is the mean by their
    /// weights, each with the time until its last blow.</summary>
    /// <remarks>Each time counts in whole steps of the world, and the wind-up and the recovery take at least one each. Costs that cannot be paid and what others of the group use are not in it.</remarks>
    /// <param name="world">Reads the state, also in <see cref="WorldView.AsIf{T}(AsIf, Func{WorldView, T})"/>.</param>
    /// <param name="user">Who uses it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="target">Whom it is aimed at, or the default for nobody yet.</param>
    public double? GetSecondsBetweenUses(WorldView world, EntityId user, AbilityDefinition ability, EntityId target = default)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ability);
        if (FindTimes(world, user, ability, target) is not { } uses)
        {
            return null;
        }
        double cooldown = InSteps(Prices.GetLongestCooldown(world, user, ability));
        double sum = 0;
        double weights = 0;
        foreach ((AbilityTimes times, double weight) in uses)
        {
            double windUp = ability.IsImmediate ? 0 : Math.Max(1, InSteps(times.WindUp));
            double recovery = ability.IsImmediate ? 0 : Math.Max(1, InSteps(times.Recovery));
            double paid = ability.PaysAt == AbilityPayment.Start ? 0 : windUp;
            sum += weight * Math.Max(paid + cooldown, windUp + InSteps(GetLasting(world, user, ability, times.Lasts)) + recovery);
            weights += weight;
        }
        return sum / weights / world.TicksPerSecond;

        // As a timer counts, where whatever is there at all takes a step.
        double InSteps(double seconds) => seconds > 0 ? Math.Max(1, Math.Round(seconds * world.TicksPerSecond, MidpointRounding.AwayFromZero)) : 0;
    }

    /// <summary>The times of a use with each swing that can be drawn for it, or null if one reads a target who is not there.</summary>
    internal List<(AbilityTimes Times, double Weight)>? FindTimes(WorldView world, EntityId user, AbilityDefinition ability, EntityId target)
    {
        if (!world.Exists(target) && new Formula?[] { ability.WindUp, ability.Lasts, ability.Recovery }.Any(time => time is not null && RolesIn(time).Contains(AbilityPlan.Target)))
        {
            return null;
        }
        IReadOnlyList<WeaponSwing> swings = FindSwings(world, user, ability);
        return swings.Count == 0 ? [(GetTimes(world, user, ability, target, swing: null), 1)] : [.. swings.Select(swing => (GetTimes(world, user, ability, target, swing), swing.Weight))];
    }
}

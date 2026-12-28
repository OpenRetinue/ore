// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <content>Foresees when a use counts.</content>
public sealed partial class Abilities
{
    /// <summary>How many seconds from now the blow of somebody would land, or their shot arrive, if they were given the order now: what is left of the ability that they are at, the wind-up and the
    /// flight to where the target is by then if it walks on as now. It is infinite as long as they would have to walk into reach first. A shot that flies at the nearest, in a circle or ever faster counts as it leaves.</summary>
    /// <param name="world">Reads the state.</param>
    /// <param name="user">Who uses it.</param>
    /// <param name="ability">The ability.</param>
    /// <param name="target">What it is aimed at.</param>
    public float GetSecondsToEffect(WorldView world, EntityId user, AbilityDefinition ability, AbilityTarget target)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(ability);
        if (CheckReach(world, user, ability, target, isAtEffect: false) is not null)
        {
            return float.PositiveInfinity;
        }
        double before = ability.IsImmediate ? 0 : UseAbilityRule.FindSecondsLeft(world, user).All;
        float leaves = (float)before + GetTimes(world, user, ability, target.Who).WindUp;
        PlannedShooting? shooting = null;
        foreach (PlannedEffect effect in PlanOf(ability).Do)
        {
            shooting ??= effect.Shooting;
        }
        return leaves + (shooting?.ForeseeFlight(world, AimAt(world, user, ability, target, isReaction: false), leaves) ?? 0);
    }
}

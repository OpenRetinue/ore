// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.Abilities;
using Ore.Simulation.State;

namespace Ore.AI.Decisions.Incoming;

/// <summary>What enemies are going to do where somebody stands, as its signs tell.</summary>
internal static class IncomingImpacts
{
    /// <summary>What formulas call <see cref="GetSecondsToNext"/>.</summary>
    internal const string Name = "seconds_to_impact";

    /// <summary>How soon the next of the signs in which they stand ends, or infinity if they stand in none.</summary>
    [NoAllocation]
    public static float GetSecondsToNext(BrainOptions options, WorldView world, EntityId who)
    {
        float next = float.PositiveInfinity;
        if (world.IsAway(who))
        {
            return next;
        }
        using RentedList<AbilityTelegraphed> signs = new();
        Abilities.FindTelegraphs(world, who, signs.List);
        foreach (AbilityTelegraphed sign in signs.List)
        {
            if (IsOfEnemy(options, world, sign, who))
            {
                next = Math.Min(next, sign.Seconds);
            }
        }
        return next;
    }

    [NoAllocation]
    internal static bool IsOfEnemy(BrainOptions options, WorldView world, in AbilityTelegraphed sign, EntityId who) =>
        world.Exists(sign.Source) && options.IsHostile(world, sign.Source, who);
}

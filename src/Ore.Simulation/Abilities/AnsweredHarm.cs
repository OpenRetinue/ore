// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Combat;
using Ore.Simulation.Facts;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>The harm of the blow or the loss that a reaction answers, which its formulas read as <c>harm.done</c>, <c>harm.life_lost</c>, <c>harm.kept_off</c>, <c>harm.critical</c> and
/// <c>harm.weapon(name)</c>.</summary>
/// <param name="Done">What the target did not resist, over all kinds, also what was absorbed and what went beyond the life that was left.</param>
/// <param name="LifeLost">The life that the target lost by it.</param>
/// <param name="KeptOff">What a blow of which nothing landed would have done, and 0 for every other.</param>
/// <param name="Critical">By what a critical blow was multiplied, also one of which nothing landed, and 1 for every other.</param>
public sealed record AnsweredHarm(double Done, double LifeLost, double KeptOff, double Critical) : ILentRole
{
    /// <summary>None of the game, so content can read only the names.</summary>
    internal const string RoleName = "harm of a blow";

    internal const string WeaponName = "harm.weapon";

    /// <summary>The numbers of the weapon that struck the blow, by their names, or null if none did. Of a shot they are those of the moment in which it left.</summary>
    public IReadOnlyDictionary<string, float>? WeaponNumbers { get; init; }

    string ILentRole.Role => RoleName;

    EntityId ILentRole.Who => default;

    /// <summary>The harm for an ability that answers it, or null if that one does not read it.</summary>
    // One for each reaction that reads it.
    [IgnoreAllocation]
    internal static AnsweredHarm? For(AbilityPlan plan, in HarmOutcome harm) =>
        !plan.ReadsHarm ? null
            : harm.Hits ? new(harm.AfterResistance, harm.LifeLost, 0, harm.Result.CriticalFactor ?? 1) { WeaponNumbers = harm.Context.WeaponNumbers }
            : new(0, 0, harm.AfterResistance, harm.Result.CriticalFactor ?? 1) { WeaponNumbers = harm.Context.WeaponNumbers };
}

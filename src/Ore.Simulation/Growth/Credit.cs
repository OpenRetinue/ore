// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using Ore.Simulation.Combat;
using Ore.Simulation.State;

namespace Ore.Simulation.Growth;

/// <summary>What somebody has brought others already, so that nothing counts twice.</summary>
/// <param name="ByHarm">The share of its worth that was given for harm to it.</param>
/// <param name="ByBlows">The share of its worth that was given for harm by it.</param>
/// <param name="IsKilled">Whether its death was paid.</param>
/// <param name="LostLife">The life that it has lost to foes and that nobody has healed.</param>
/// <param name="LostWorth">What healing all of that is worth.</param>
internal readonly record struct Credit(double ByHarm, double ByBlows, bool IsKilled, double LostLife, double LostWorth);

/// <summary>How much harm a side has done to somebody: a group, or one who is in none.</summary>
internal readonly record struct HarmBySide(WeakId Side, double Harm);

/// <param name="Victim">Who has lost life.</param>
/// <param name="Doer">Who has done it.</param>
/// <param name="Learner">Whom it counts for, or the default if they do not learn.</param>
/// <param name="Side">Their side, or the default if nobody on it learns.</param>
/// <param name="Lost">The life that was lost.</param>
internal readonly record struct CreditHarm(EntityId Victim, EntityId Doer, EntityId Learner, EntityId Side, double Lost);

/// <param name="ForLearner">What the harm brings whoever has done it.</param>
/// <param name="ForVictim">What it brings the victim.</param>
internal readonly record struct HarmCredit(double ForLearner, double ForVictim)
{
    public Credit OfVictim { get; init; }

    public Credit OfDoer { get; init; }
}

internal readonly record struct CreditHealing(EntityId Target, double Gained);

internal readonly record struct HealingCredit(double Worth)
{
    public Credit OfTarget { get; init; }
}

/// <param name="Victim">Who has died.</param>
/// <param name="Side">The side of whoever struck last, for a death without any harm before it.</param>
internal readonly record struct CreditKill(EntityId Victim, EntityId Side);

/// <param name="Worth">What the victim was worth.</param>
/// <param name="Shares">The share of each side.</param>
internal readonly record struct KillCredit(double Worth, ImmutableArray<(EntityId Side, double Share)> Shares);

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>The first claim of a kind was made on an entity.</summary>
public readonly record struct ConditionBegan(ClaimKind Kind);

/// <summary>The last claim of a kind on an entity is gone. While an entity is away nothing is told of its conditions. When it returns
/// it is told what is different from when it left.</summary>
public readonly record struct ConditionEnded(ClaimKind Kind);

/// <summary>A claim was given back or set aside, so there may be room for another. Whoever waits for that watches the entity, and
/// asks again in <see cref="Awoke"/>, since a rule that sleeps does not hear it.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Rule">The rule that held it.</param>
public readonly record struct ClaimReleased(ClaimKind Kind, EntityId Rule);

/// <summary>A claim has got another value or priority.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Rule">The rule that holds it.</param>
public readonly record struct ClaimChanged(ClaimKind Kind, EntityId Rule);

/// <summary>Told to a rule alone that has lost a claim. It does not get it back by itself.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Target">What it was held on.</param>
/// <param name="Reason">Why.</param>
/// <param name="NewHolder">The rule that has it now, or the default if it was not taken.</param>
public readonly record struct ClaimLost(ClaimKind Kind, EntityId Target, ClaimLossReason Reason, EntityId NewHolder);

/// <summary>Why a rule lost a claim.</summary>
public enum ClaimLossReason
{
    /// <summary>Another rule took it with a higher priority.</summary>
    Taken,

    /// <summary>There was no room left when the rule woke.</summary>
    NoLongerFits,

    /// <summary>Its target was removed.</summary>
    TargetGone,
}

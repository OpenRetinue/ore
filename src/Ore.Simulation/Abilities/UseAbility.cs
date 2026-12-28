// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>The order to use an ability: to get into range, to wind up, to have the effect and to recover. Make it with
/// <see cref="Abilities.Use(World, EntityId, AbilityDefinition, AbilityTarget, bool, int?)"/>, or with <see cref="Abilities.MakeOrder"/> for a brain.</summary>
/// <param name="Ability">The ability.</param>
/// <param name="Target">What it is aimed at.</param>
public sealed record UseAbility(DefinitionReference<AbilityDefinition> Ability, AbilityTarget Target) : RuleParameters, IComesBetween
{
    /// <summary>Whether it waits for the ability that is under way. A newer one takes its place.</summary>
    public bool IsNext { get; init; }

    /// <summary>Whether it ends after one use, although the ability repeats.</summary>
    public bool IsOnce { get; init; }

    /// <summary>Whether a reaction gives it, see <see cref="Commands.CommandCall.IsReaction"/>. No reaction answers its harm if the ability is immediate. Any
    /// other ability is an act of its own, which takes its turn in the line of orders.</summary>
    public bool IsReaction { get; init; }

    /// <summary>The item with which it is done, which loses a use when the ability is paid for, or the default.</summary>
    public EntityId Item { get; init; }

    /// <summary>The set of weapons to change to before anything else, or null for the one in hand. It is changed once, and whoever changes it again
    /// later is not in the way of the order.</summary>
    public int? Set { get; init; }

    /// <summary>Whether nobody takes a step for it. A target out of reach refuses it, also between two uses. Until it ends the user keeps their place, so that others go
    /// around them, and claims none around the target.</summary>
    public bool InPlace { get; init; }

    /// <summary>Whether a brain uses it by itself between the orders of a player. The order below waits and goes on afterwards, and a new one of the player ends both.</summary>
    public bool IsAutocast { get; init; }

    /// <summary>Whether it goes on until its target is dead or gone although it was put before other orders with <see cref="Placing.InFront"/>, if the ability repeats. The orders that it was put
    /// before go on afterwards, also steps that wait behind them. Otherwise it ends after one use there. One that is aimed at a place or at oneself has no such end, and does so always. A new use
    /// that a player orders waits for the present one at most, and ends the others.</summary>
    public bool RepeatsInFront { get; init; }

    /// <summary>Whether it waits when its user has too little of an amount for the next use, if the ability repeats, and is not refused. They stay where they stand, look again every
    /// <see cref="AbilityOptions.PriceWaitSeconds"/>, and go on with the same target once they can pay. It ends if another order is to come after it, but for those before which it repeats until its target is
    /// dead. A new order is refused as without this, unless it only turns the ability to another target.</summary>
    public bool WaitsForPrice { get; init; }

    /// <summary>Whether it was given as a step after others, see <see cref="AbilityOrder.IsAdded"/>. An immediate one waits in the line too then.</summary>
    public bool IsStep { get; init; }

    bool IComesBetween.ComesBetween => IsAutocast && InPlace;
}

internal enum AbilityOrderStep
{
    GetsThere,
    Runs,

    /// <summary>It has asked to pay for the run, which begins once that is done.</summary>
    Pays,
}

/// <param name="Step">On which way it is.</param>
/// <param name="Approach">Its approach, if there is one.</param>
/// <param name="Action">Its action, if one is under way.</param>
/// <param name="IsInReach">Whether the approach has come into reach.</param>
/// <param name="HasPaid">Whether this use is paid for.</param>
/// <param name="HadEffect">Whether that action has come to its effect.</param>
/// <param name="Uses">How many uses have had their effect.</param>
/// <param name="Item">The pile that the item was poured into since, or the default.</param>
/// <param name="Change">The change to the set of weapons of the order, if one is under way.</param>
/// <param name="HasSet">Whether that set was in hand.</param>
/// <param name="Replacing">The <see cref="ReplacesNextUse"/> with whose ability the present use is made, or the default.</param>
internal readonly record struct AbilityOrderState(
    AbilityOrderStep Step, WeakId Approach, WeakId Action, bool IsInReach, bool HasPaid, bool HadEffect, int Uses, WeakId Item,
    WeakId Change, bool HasSet, WeakId Replacing);

internal enum AbilityOrderTimer
{
    /// <summary>It tries again, such as when the cooldown is over.</summary>
    Again,
}

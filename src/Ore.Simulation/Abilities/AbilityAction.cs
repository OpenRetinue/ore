// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Navigation;
using Ore.Simulation.Orders;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>What somebody does with their body while they use an ability: the wind-up, the effect and the recovery. <see cref="UseAbility"/> or
/// an event starts it.</summary>
/// <param name="Ability">The ability.</param>
/// <param name="Target">What it is aimed at.</param>
/// <param name="WindUp">Seconds until the effect.</param>
/// <param name="Lasts">Seconds for which it goes on after that.</param>
/// <param name="Recovery">Seconds from there to the end.</param>
/// <param name="HasPaid">Whether it is paid for already.</param>
public sealed record AbilityAction(
    DefinitionReference<AbilityDefinition> Ability, AbilityTarget Target, float WindUp, float Lasts, float Recovery, bool HasPaid)
    : AbilityInUse(Ability, WindUp, Lasts, Recovery), IStandsStill
{
    /// <summary>Whether an event has started it, and not an order.</summary>
    public bool IsReaction { get; init; }

    /// <summary>The harm that it answers, or null if it is no reaction or does not read it.</summary>
    public AnsweredHarm? Harm { get; init; }

    /// <inheritdoc cref="UseAbility.Item"/>
    public EntityId Item { get; init; }

    /// <summary>The weapon whose swing this is, or the default for whoever strikes with what they are. It says something only with <see cref="AbilityInUse.Blows"/>.</summary>
    public EntityId SwungWith { get; init; }

    bool IStandsStill.StandsStill => Ability.Definition.StandsStill && !IsReaction;
}

/// <summary>How far an ability's action has come.</summary>
public enum AbilityStage
{
    /// <summary>Before the effect.</summary>
    WindUp,

    /// <summary>After the effect, while it goes on.</summary>
    Lasts,

    /// <summary>From there to the end.</summary>
    Recovery,
}

/// <param name="Stage">How far it has come. The effect is after the wind-up.</param>
/// <param name="LastPlace">Where the target was when it was last seen.</param>
/// <param name="Left">What it has left behind that ends with it.</param>
/// <param name="TurnsOff">Whether it only ends what an earlier use has left behind, which is decided as it begins.</param>
/// <param name="Item">The pile that the item was poured into since, or the default.</param>
/// <param name="Shots">The shots that leave one after the other. Until the effect it says how many there will be, with none still to come.</param>
/// <param name="LastAim">Where the last of them was aimed, or where the target was as it was lost.</param>
/// <param name="Missed">Why it has no effect, if it goes on without.</param>
/// <param name="NextBlow">The place in <see cref="AbilityInUse.Blows"/> of the blow that comes next, or 0 if none is still to come.</param>
/// <param name="IsOver">Whether it only waits for these blows, since what it had left has ended.</param>
internal readonly record struct AbilityActionState(
    AbilityStage Stage, NavigationPlace? LastPlace, WeakId Left, bool TurnsOff, WeakId Item, ShotsInTurn Shots, NavigationPlace? LastAim, AbilityMiss Missed = AbilityMiss.None, int NextBlow = 0, bool IsOver = false);

internal enum AbilityMiss
{
    None,
    TooFar,
    NoSight,
}

internal enum AbilityActionTimer
{
    Effect,
    Settles,
    Shot,

    // Before the end of what lasts until the last blow, since timers that are due in one step run in this order.
    Blow,
    Over,
    Done,
}

[JsonSourceGenerationOptions(Converters = [typeof(Vector3JsonConverter)])]
[JsonSerializable(typeof(AbilityOrderState))]
[JsonSerializable(typeof(AbilityActionState))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(WeakId))]
[JsonSerializable(typeof(MadeByAbility))]
[JsonSerializable(typeof(ChainState))]
[JsonSerializable(typeof(DelayState))]
[JsonSerializable(typeof(TelegraphState))]
[JsonSerializable(typeof(DeflectsState))]
[JsonSerializable(typeof(GuardedState))]
internal sealed partial class AbilityForms : JsonSerializerContext;

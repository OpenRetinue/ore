// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Items;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Somebody begins to wind up. Whoever shows it fits their movement to the times, so that its mark falls on the effect.</summary>
/// <param name="User">Who uses it.</param>
/// <param name="Ability">The ability.</param>
/// <param name="Target">What it is aimed at.</param>
/// <param name="WindUp">Seconds until the effect.</param>
/// <param name="Lasts">Seconds for which they go on with it after that, also to shoot or to strike one after the other.</param>
/// <param name="Recovery">Seconds from there to the end.</param>
public readonly record struct AbilityStarted(EntityId User, DefinitionId Ability, AbilityTarget Target, float WindUp, float Lasts, float Recovery)
{
    /// <summary>The item with which it is done, such as for a hand that shows it, or the default.</summary>
    public EntityId Item { get; init; }

    /// <summary>The <see cref="Combat.WeaponSwing"/> that was drawn for this use, or null.</summary>
    public DefinitionId? Swing { get; init; }

    /// <summary>Whether an event has started it, and not an order.</summary>
    public bool IsReaction { get; init; }

    /// <summary>Whether a scene has decided how it ends, see <see cref="Staging.StagingRules.AddStaging"/>. It is to be seen and heard like any other, but nobody is struck by it.</summary>
    public bool IsStaged { get; init; }

    /// <summary>The place from which its shots will leave the user, or where it is done without any, such as for a glow at the tip of the staff, or null. See <see cref="Abilities.FindAttachmentPoint(WorldView, EntityId, AbilityDefinition, EntityId)"/>.</summary>
    public AttachmentPointInUse? AttachmentPoint { get; init; }
}

/// <summary>Somebody has paid for an ability. The user is the source of the event, as of <see cref="AbilityUsed"/>.</summary>
public readonly record struct AbilityPaid(EntityId User, DefinitionId Ability)
{
    /// <summary>The item that has lost a use, or the default. If it is gone with that, it can be read until the next step begins.</summary>
    public EntityId Item { get; init; }
}

/// <summary>An ability has its effect now. The user is the source of the event, and the target of the ability is its target, or the user for a
/// point. After the death of the user it is what is there for a step in place of them.</summary>
/// <param name="User">Who uses it.</param>
/// <param name="Ability">The ability.</param>
/// <param name="Target">What it is aimed at.</param>
/// <param name="IsReaction">Whether an event has started it, and not an order.</param>
/// <param name="TurnsOff">Whether it only ends what an earlier use has left behind.</param>
public readonly record struct AbilityUsed(EntityId User, DefinitionId Ability, AbilityTarget Target, bool IsReaction, bool TurnsOff);

/// <summary>The target of an ability was out of reach or out of sight by the effect, and the user goes on with it all the same, see <see cref="AbilityDefinition.MissEnds"/>. It comes in place of
/// <see cref="AbilityUsed"/>. One that ends with its miss tells only <see cref="AbilityEnded"/>.</summary>
/// <param name="User">Who uses it.</param>
/// <param name="Ability">The ability.</param>
/// <param name="Target">What it is aimed at.</param>
/// <param name="Why"><see cref="AbilityReasons.TooFar"/> or <see cref="AbilityReasons.NoSight"/>.</param>
public readonly record struct AbilityMissed(EntityId User, DefinitionId Ability, AbilityTarget Target, Refusal Why);

/// <summary>A blow of a <see cref="Combat.WeaponSwing"/> after the first comes now, such as for the sound of the second sword. <see cref="AbilityUsed"/> tells the first one. The user is the source of
/// the event, and the target of the ability is its target, or the user for a point. What it does is told as of any blow.</summary>
/// <param name="User">Who strikes.</param>
/// <param name="Ability">The ability.</param>
/// <param name="Target">What it is aimed at.</param>
/// <param name="Blow">Which blow of the swing it is, from 2 on. One without its weapon is left out, and not told.</param>
/// <param name="IsReaction">Whether an event has started the ability, and not an order.</param>
public readonly record struct AbilityNextBlow(EntityId User, DefinitionId Ability, AbilityTarget Target, int Blow, bool IsReaction)
{
    /// <summary><see cref="AbilityReasons.TooFar"/> or <see cref="AbilityReasons.NoSight"/> if the target is out of reach or out of sight by now, so that the blow does nothing, or null.</summary>
    public Refusal? Missed { get; init; }
}

/// <summary>Somebody has recovered, or something has ended it before.</summary>
/// <param name="User">Who used it.</param>
/// <param name="Ability">The ability.</param>
/// <param name="Reason">Why it ended.</param>
/// <param name="HadEffect">Whether it came to its effect.</param>
public readonly record struct AbilityEnded(EntityId User, DefinitionId Ability, EndReason Reason, bool HadEffect);

/// <summary>Something with a body or a volume that an ability creates is there, such as a creature that somebody has summoned. It is told itself, the user
/// as the source, and the group.</summary>
/// <param name="Created">What was created. It has its place already.</param>
/// <param name="User">Who used the ability, who may be gone.</param>
/// <param name="Ability">The ability.</param>
/// <param name="Group">The group of the user, or of whoever has summoned them, or the default for none.</param>
public readonly record struct AbilityCreated(EntityId Created, EntityId User, DefinitionId Ability, EntityId Group);

/// <summary>An order to use an ability has failed, such as for a voice that says why.</summary>
public readonly record struct AbilityRefused(EntityId User, DefinitionId Ability, AbilityTarget Target, Refusal Why);

/// <summary>A rule has refused a blow of an ability, such as one of a thing that only some weapons harm. It is told for each such blow, also for one that has left its
/// source, but not for one whose target is dead or gone, nor for one that whoever strikes could not finish.</summary>
/// <param name="Source">Who struck, who may be gone by now if the blow had left them.</param>
/// <param name="Target">Who was struck at.</param>
/// <param name="Means">What it was done with, as <see cref="Combat.Strike.Means"/>.</param>
/// <param name="Ability">The ability.</param>
/// <param name="IsReaction">Whether an event has started the ability, and not an order.</param>
/// <param name="Why">The refusal of the rule.</param>
public readonly record struct StrikeRefused(EntityId Source, EntityId Target, EntityId Means, DefinitionId Ability, bool IsReaction, Refusal Why);

/// <summary>A sign has appeared where something is going to happen, such as for a host that marks the ground. It ends as that happens, or earlier if nothing does.</summary>
/// <param name="User">Who began it, who may be gone by now.</param>
/// <param name="Source">Whose deed it is: the user, or with <see cref="AbilitySource.Maker"/> the maker. They may be gone too.</param>
/// <param name="Ability">The ability.</param>
/// <param name="Sign">The sign, an entity with a volume.</param>
/// <param name="Point">Where it is, on the ground.</param>
/// <param name="Seconds">In how long it happens.</param>
public readonly record struct AbilityTelegraphed(EntityId User, EntityId Source, DefinitionId Ability, EntityId Sign, Vector3 Point, float Seconds);

/// <summary>A sign has appeared near somebody, who need not stand in it, or they have come into one that stood already, such as for a brain that walks out of it. It is told only as
/// <see cref="Abilities.WarnOfTelegraphs"/> says.</summary>
/// <param name="Who">Who is near it.</param>
/// <param name="Sign">The sign.</param>
/// <param name="Source">Whose deed it is, as in <see cref="AbilityTelegraphed"/>.</param>
public readonly record struct TelegraphAppeared(EntityId Who, EntityId Sign, EntityId Source);

/// <summary>A chain leaves for its next turn, such as for a host that draws the flight. The first turn has none, since the use of the ability or the hit of its shot tells it.</summary>
/// <param name="User">Who began it.</param>
/// <param name="Ability">The ability.</param>
/// <param name="From">Who had the last turn, who may be gone by now.</param>
/// <param name="To">Who is next.</param>
/// <param name="Point">Where it leaves from.</param>
/// <param name="Turn">Which turn it is, from 2 on.</param>
/// <param name="Seconds">After how long it arrives.</param>
public readonly record struct ChainSetOff(EntityId User, DefinitionId Ability, EntityId From, EntityId To, Vector3 Point, int Turn, float Seconds);

/// <summary>A chain has come to its next turn, just before that has its effect.</summary>
/// <param name="User">Who began it, who may be gone by now.</param>
/// <param name="Ability">The ability.</param>
/// <param name="From">Who had the turn before, who may be gone by now.</param>
/// <param name="To">Whose turn it is, who may be gone by now.</param>
/// <param name="Turn">Which turn it is, from 2 on.</param>
/// <param name="HasEffect">False if they died or went away meanwhile, so that nothing happens to them.</param>
public readonly record struct ChainArrived(EntityId User, DefinitionId Ability, EntityId From, EntityId To, int Turn, bool HasEffect);

/// <summary>Somebody winds up for a blow at a target, who is told as the wind-up begins: a use of an ability with a <c>strike</c> or a <c>chain</c> at one target. A shot tells of itself, see
/// <see cref="Projectiles.ProjectileAimed"/>, and an area can have a sign. It is told only as <see cref="Abilities.WarnOfBlows"/> says.</summary>
/// <param name="Target">At whom it is aimed.</param>
/// <param name="User">Who strikes.</param>
/// <param name="Ability">The ability.</param>
/// <param name="Action">The rule of the action. Once it is gone, or no longer as <see cref="Abilities.IsWindingUp"/> asks, the blow does not come any more. Those after the first of a swing are not announced.</param>
/// <param name="WindUp">How many seconds are left until it lands.</param>
public readonly record struct BlowAimed(EntityId Target, EntityId User, DefinitionId Ability, EntityId Action, float WindUp);

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

/// <summary>Asks for a blow, through <see cref="Life.Strike"/>. What has no life, such as a door, can be struck and loses none.
/// </summary>
/// <param name="Target">Who is struck.</param>
/// <param name="Source">Who strikes. It has to exist and be up, unless the blow has left it.</param>
/// <param name="Blow">The numbers of the blow.</param>
public readonly record struct Strike(EntityId Target, EntityId Source, BlowNumbers Blow)
{
    /// <summary>What it is done with: the weapon in hand, which the source has to wear if it is an item, or what has left the source, such as a projectile.</summary>
    public EntityId Means { get; init; }

    /// <summary>Whether the blow has left its source, as an arrow, an explosion or a sweep has. Its numbers then come from
    /// <see cref="Life.Release(WorldView, EntityId, EntityId, in BlowNumbers)"/>, and only the round <see cref="AtLanding"/> is asked. The rules of the source may still refuse
    /// the blow or replace its outcome, and they are told.</summary>
    public bool HasLeft { get; init; }

    /// <summary>Where a blow that has left its source left from, for the names <c>behind</c>, <c>bearing</c>, <c>height</c> and <c>distance</c> in the
    /// steps of a blow, or null for where the source stands.</summary>
    public BlowStart? LeftFrom { get; init; }

    /// <summary>The push of the blow, in kilogram metres per second, or zero for none. <see cref="HarmOutcome.PushVelocity"/> tells what
    /// comes of it.</summary>
    /// <exception cref="ArgumentException">It is not finite.</exception>
    public Vector3 Push { get; init => field = CheckedAmount.CheckPush(value); }

    /// <summary>The share of the harm that it does, with all that rules add to it, where 1 is all.</summary>
    /// <exception cref="ArgumentOutOfRangeException">It is below 0 or not finite.</exception>
    public double Share
    {
        get;
        init
        {
            CheckedAmount.ThrowIfNegative(value);
            field = value;
        }
    } = 1;

    /// <summary>The ability that it belongs to, or the default for none.</summary>
    public DefinitionId Ability { get; init; }

    /// <summary>Whether it belongs to a reaction, to which no other reaction answers.</summary>
    public bool IsReaction { get; init; }

    /// <summary>The numbers of the weapon that struck, by their names, from the moment of the blow or in which the shot left, or null for none. Reactions of abilities read them as
    /// <c>harm.weapon(name)</c>, and an ability gives only those that the content reads.</summary>
    public IReadOnlyDictionary<string, float>? WeaponNumbers { get; init; }

    internal HarmContext Context => new()
    {
        Target = Target,
        Source = Source,
        Means = Means,
        IsStrike = true,
        IsInHand = !HasLeft,
        LeftFrom = LeftFrom,
        Ability = Ability,
        IsReaction = IsReaction,
        WeaponNumbers = WeaponNumbers,
    };
}

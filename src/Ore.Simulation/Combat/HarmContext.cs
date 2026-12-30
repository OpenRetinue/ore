// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.State;

namespace Ore.Simulation.Combat;

/// <summary>Who takes part in some harm, for the questions about it. Any of them but the target may be gone. What a game keeps as
/// state of the means, such as the level of who shot an arrow, can be read from it until the next step begins.</summary>
public readonly record struct HarmContext
{
    /// <summary>Who is harmed. It is the default in the round <see cref="AtRelease"/>, which does not depend on who is hit.
    /// </summary>
    public EntityId Target { get; init; }

    /// <summary>Who does it, or the default for nobody.</summary>
    public EntityId Source { get; init; }

    /// <summary>What it is done with: the weapon in hand or at the release, and at the landing whatever has left the source.
    /// </summary>
    public EntityId Means { get; init; }

    /// <summary>Whether it is a blow, and not harm by a rule such as a poison.</summary>
    public bool IsStrike { get; init; }

    /// <summary>Whether it is a blow with the weapon in hand, and not one that has left its source. This is not known in the
    /// round <see cref="AtRelease"/>.</summary>
    public bool IsInHand { get; init; }

    /// <inheritdoc cref="Strike.LeftFrom"/>
    public BlowStart? LeftFrom { get; init; }

    /// <inheritdoc cref="Strike.Ability"/>
    public DefinitionId Ability { get; init; }

    /// <inheritdoc cref="Strike.IsReaction"/>
    public bool IsReaction { get; init; }

    /// <summary>Whether it was passed on, as with <see cref="SharesHarm"/>: the target takes it in place of another, or gets back what that one could not take. It is not
    /// passed on again, and no reaction of the target answers it.</summary>
    public bool IsPassedOn { get; init; }

    /// <inheritdoc cref="Strike.WeaponNumbers"/>
    public IReadOnlyDictionary<string, float>? WeaponNumbers { get; init; }
}

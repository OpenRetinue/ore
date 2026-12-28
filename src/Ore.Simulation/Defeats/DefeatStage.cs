// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Simulation.State;

namespace Ore.Simulation.Defeats;

/// <summary>How a group stands that <see cref="CanBeDefeated"/>.</summary>
public enum DefeatStage
{
    /// <summary>Somebody can go on.</summary>
    Standing,

    /// <summary>Nobody can go on, and somebody can still get up in time.</summary>
    Falling,

    /// <summary>It is over, until the game asks for <see cref="Returning"/>. If it never does, this is the end.</summary>
    Defeated,

    /// <summary>The members come back, wherever the game takes them. Nobody looks who is up until it says <see cref="Standing"/>.</summary>
    Returning,
}

/// <summary>Asks for the next stage of a group, through <see cref="GroupDefeats.Change"/>: that a defeated one returns, and that one that returns has arrived. A game
/// can also save one that falls, or let it be defeated at once. Any other step is refused.</summary>
/// <param name="Group">The group.</param>
/// <param name="To">The stage.</param>
public readonly record struct ChangeDefeat(EntityId Group, DefeatStage To)
{
    /// <summary>With <see cref="DefeatStage.Returning"/>: the share of their full life with which everybody gets up who is dead or down, above 0 and at most 1, or null
    /// if the game does that itself.</summary>
    public double? Life { get; init; }
}

/// <summary>A group is at another stage. The group is told.</summary>
/// <param name="Group">The group.</param>
/// <param name="Before">The stage before.</param>
/// <param name="Now">The stage now.</param>
public readonly record struct DefeatChanged(EntityId Group, DefeatStage Before, DefeatStage Now)
{
    /// <summary>As <see cref="ChangeDefeat.Life"/>.</summary>
    public double? Life { get; init; }
}

/// <summary>A member comes back after a defeat, and lies where they fell still. What a rule does now, such as leaving behind what they wore, is done before anybody gets
/// up. The member is told, and so is the group.</summary>
/// <param name="Who">The member.</param>
/// <param name="Group">The group.</param>
public readonly record struct ReturnsFromDefeat(EntityId Who, EntityId Group);

/// <summary>Lands when all that the members did about <see cref="ReturnsFromDefeat"/> is done.</summary>
internal readonly record struct MembersGetUp(EntityId Group, double Life);

[JsonSerializable(typeof(DefeatStage))]
internal sealed partial class DefeatForms : JsonSerializerContext;

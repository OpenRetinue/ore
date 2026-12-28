// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Actors;
using Ore.Simulation.Combat;
using Ore.Simulation.State;

namespace Ore.AI;

/// <summary>What the game says about noticing and remembering others.</summary>
public sealed record AwarenessOptions
{
    internal const float DefaultMemorySeconds = 3;

    /// <summary>The life of the actors. Whoever is not up sees nobody.</summary>
    public required Life Life { get; init; }

    /// <summary>Whether an observer, the first, could notice somebody else, the second, if nothing solid is between them. This is where
    /// hostility, hiding, smoke and darkness belong. It is asked often, so it should be quick, and also about some who
    /// are not noticed in the end, in no defined order.</summary>
    public required Func<WorldView, EntityId, EntityId, bool> CanNotice { get; init; }

    /// <summary>For how many seconds an observer remembers somebody whom they do not see, by how they noticed them. It is 3 by default, and
    /// infinity is for ever, as is more than can be counted.</summary>
    public Func<WorldView, EntityId, DefinitionId, float> GetMemorySeconds { get; init; } = static (_, _, _) => DefaultMemorySeconds;

    /// <summary>How much of a threat something is to this observer, 0 or more. This is where creatures differ, such as one that turns on
    /// healers. By default it is the amount, half of it for healing, and nothing for an <see cref="Provocation.IsOnlooker"/>.
    /// A kind that <see cref="Threats.FeelsThreat"/> names asks it only for an onlooker, and rules contribute to what it gives.</summary>
    public Func<WorldView, Provocation, double> GetThreat { get; init; } =
        static (_, happened) => happened.IsOnlooker ? 0 : happened.Kind == NoticedBy.Healing ? happened.Amount / 2 : happened.Amount;

    /// <summary>The kind of some harm, for a game that tells apart blows, shots and spells. It is asked for each <see cref="Attacked"/>, also
    /// for a blow that did not hit, and for each <see cref="Harmed"/>. By default all of it is <see cref="NoticedBy.Harm"/>.</summary>
    public Func<WorldView, HarmOutcome, DefinitionId> GetHarmKind { get; init; } = static (_, _) => NoticedBy.Harm;

    /// <summary>Whether somebody in sight, the second, is alarmed by an observer, the first, who notices an enemy. Without it only
    /// <see cref="SharedAwareness"/> tells others.</summary>
    public Func<WorldView, EntityId, EntityId, bool>? Alarms { get; init; }

    /// <summary>How many of those the observer alarms at most, the nearest first.</summary>
    public int MostAlarmed { get; init; } = 16;

    /// <summary>How near to their body a projectile has to fly past, strike or end for somebody at whom it was aimed to notice the shooter, in metres.
    /// With 0 they notice shots only by the harm. <see cref="Sight.NearMiss"/> says it for one actor.</summary>
    public float NearMissMeters { get; init; }

    /// <summary>The seconds in which a threat halves, or infinity.</summary>
    public float ThreatHalvesIn { get; init; } = 10;

    /// <summary>How many others an actor knows at most. Whoever is noticed when that many are known takes the place of the one who has
    /// changed longest ago, of those out of sight first.</summary>
    public int MostKnown { get; init; } = 128;
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Simulation.Rules;
using Ore.Simulation.Setup;
using Ore.Simulation.State;

namespace Ore.Simulation.Regions;

/// <summary>Has the surroundings of its owner there and awake while it lasts, or those of a place, as if somebody of the party stood there. So it counts as a source of
/// <see cref="WorldRegions"/>. Content calls it <c>regions:keeps-awake</c>, and <see cref="RegionRules.AddPieces"/> adds it. In a world without regions it does nothing.</summary>
/// <remarks><see cref="WorldRegions.IsReadyAround"/> says when all is there.</remarks>
public sealed record KeepsAwake : RuleParameters
{
    /// <summary>The place, or null for wherever the owner is.</summary>
    public Vector3? At { get; init; }

    /// <summary>Whether it asks for no region and holds none.</summary>
    [JsonInclude]
    internal bool IsOnLoadedGroundOnly { get; init; }

    /// <summary>One without a place for somebody on their way through ground that is there: it asks for no region and holds none, so it never stands in the way of a journey.
    /// <see cref="WorldRegions.IsReadyAround"/> does not hold for it.</summary>
    public static KeepsAwake OnLoadedGround { get; } = new() { IsOnLoadedGroundOnly = true };
}

internal sealed class KeepsAwakeRule : Rule<KeepsAwake>, IReactTo<Attached>
{
    protected internal override Lifetime? GetLifetime(KeepsAwake parameters) => Lifetime.UntilRemoved;

    protected internal override SleepReasons GetStaysAwakeWhile(KeepsAwake parameters) => SleepReasons.OwnerDead | SleepReasons.OwnerAway;

    protected internal override string? FindFault(KeepsAwake parameters) =>
        parameters.At is { } at && !WorldSize.Holds(at) ? WorldSize.Fault : null;

    public void React(RuleContext rule, in Attached happened) => WorldRegions.NoteKeepsAwake(rule.World, rule.Id);
}

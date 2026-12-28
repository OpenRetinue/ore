// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Keeps its owner a little above the ground, such as a ghost, or somebody under a spell. They are inside no volume that is on the ground
/// (<see cref="Volumes.Volume.IsOnGround"/>), and the terrain does not change their speed. All else is as for those who walk: their place is on the ground, and so
/// are their ways. Content calls it <c>ore:hover</c>.</summary>
/// <remarks>Whoever is down or dead does not hover. Of several on one body, the greatest height counts.</remarks>
public sealed record Hover : RuleParameters
{
    /// <summary>How far above the ground they are drawn, in metres.</summary>
    public float Height { get; init; } = 0.5f;
}

internal sealed class HoverRule(ClaimKind<float> hovering) : Rule<Hover>
{
    public const string Name = "ore:hover";

    private readonly ClaimKind<float> _hovering = hovering;

    protected internal override Lifetime? GetLifetime(Hover parameters) => Lifetime.UntilRemoved;

    // Or whoever falls asleep above a trap would stand in it.
    protected internal override SleepReasons GetStaysAwakeWhile(Hover parameters) => SleepReasons.OwnerAway;

    protected internal override string? FindFault(Hover parameters) =>
        parameters.Height > 0 && float.IsFinite(parameters.Height) ? null : "'height' is above 0 and finite";

    protected internal override void AddClaims(Hover parameters, EntityId owner, ClaimList claims)
    {
        ArgumentNullException.ThrowIfNull(claims);
        claims.Add(_hovering.On(owner, parameters.Height));
    }
}

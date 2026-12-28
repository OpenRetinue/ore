// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content.Formulas;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Orders;

/// <summary>How its owner comes up to somebody and stands there. An <see cref="Approach"/> reads it as it goes on, so a stance can give it and take it away.
/// Content calls it <c>ore:approach-style</c>.</summary>
/// <remarks>Of several the one that was attached last counts.</remarks>
public sealed record ApproachStyle : RuleParameters
{
    /// <summary>Nearer to the target than this they run, until the approach ends. It is measured from middle to middle along the ground, in metres. Without it they do
    /// not run.</summary>
    public float? RunsWithin { get; init; }

    /// <summary>How fast they run, in metres per second. It reads the owner without a role, and is worked out once, as the run begins. It goes
    /// with <see cref="RunsWithin"/>.</summary>
    public Formula? RunSpeed { get; init; }

    /// <summary>Whether they go to another place at the target when somebody waits there for room, such as not for whoever the player leads.</summary>
    public bool GivesRoom { get; init; } = true;

    /// <summary>Whether they go towards the point of the target's walk where they first meet it, in place of after the target, or to the end of that walk if they meet it nowhere before.
    /// Whoever takes no place, as for a shot, meets it once it is within reach. How long they take is reckoned along the straight line.</summary>
    public bool CutsOff { get; init; }

    /// <summary>How far beyond their reach they claim their turn and their place, in metres, or null for what <see cref="OrderOptions.ClaimDistance"/> says.</summary>
    public float? ClaimDistance { get; init; }

    /// <summary>What counts for an approach that gives no <see cref="Approach.OverlapAfterSeconds"/>, such as that of an ability.</summary>
    public float? OverlapAfterSeconds { get; init; }
}

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Movement;

/// <summary>When a walker that does not come forward pushes through or gives up.</summary>
public sealed record WalkSettings
{
    /// <summary>Coming nearer by less than this is not coming forward. Small steps add up.</summary>
    public required float LeastProgressMeters { get; init; }

    /// <summary>How long a walker waits before it forces its way.</summary>
    public required float WaitSeconds { get; init; }

    /// <summary>How long it forces its way before it waits again.</summary>
    public required float ForceSeconds { get; init; }

    /// <summary>When it gives up. With less than one wait and one push together, it does so before it has pushed through.</summary>
    public required float StallSeconds { get; init; }

    /// <summary>
    /// When it gives up because it has stayed within a metre of one place, whatever new paths it gets. Make it longer
    /// than <see cref="StallSeconds"/> and than the longest wait in a crowd.
    /// </summary>
    public required float BlockedSeconds { get; init; }

    /// <summary>How near the goal the walk ends. Less than 1 cm counts as 1 cm.</summary>
    public required float ArrivalMeters { get; init; }

    /// <summary>How near the goal a walker stops if it comes no nearer. Where several may be sent to one goal, make it at least the radii of two of them together. Otherwise
    /// those beside whoever stands there wait for <see cref="StallSeconds"/> and end with <see cref="WalkResult.GaveUp"/>.</summary>
    public required float NearGoalMeters { get; init; }

    /// <summary>After how long without coming nearer it stops, once it is near the goal. The time starts anew if it is pushed away by more than <see cref="NearGoalMeters"/>.</summary>
    public required float NearGoalSeconds { get; init; }

    /// <summary>How much more than its length a straight way to the goal may cost to be taken without a search for a cheaper one, in metres of plain ground. It counts only on
    /// ground with a price, see <see cref="TerrainDefinition.PathCost"/>.</summary>
    public float SpareCostMeters { get; init; } = 2;
}

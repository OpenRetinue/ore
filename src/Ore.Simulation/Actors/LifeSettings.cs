// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Actors;

/// <summary>When an actor falls, wakes and dies. The default is one that dies without life. The settings count only when harm
/// or healing lands.</summary>
public readonly record struct LifeSettings
{
    /// <summary>Whether it goes down where others die.</summary>
    public bool CanGoDown { get; init; }

    /// <summary>How far below 0 it dies, as a share of its full life. Without it, life stops at 0, and only an operation that
    /// kills ends it.</summary>
    public double? DeathLine { get; init; }

    /// <summary>The share of its full life at which healing wakes it. At 0, any life above 0 does.</summary>
    public double WakesAt { get; init; }

    /// <summary>With less life than this it does not stand. It never stands without life.</summary>
    public double LeastLife { get; init; }

    internal bool AreValid =>
        DeathLine is null or (>= 0 and < double.PositiveInfinity)
            && WakesAt is >= 0 and <= 1
            && LeastLife is >= 0 and < double.PositiveInfinity;
}

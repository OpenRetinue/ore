// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Actors;

/// <summary>What comes of some healing.</summary>
/// <param name="Heal">What was asked for.</param>
/// <param name="Amount">How much it heals at most.</param>
public readonly record struct HealOutcome(Heal Heal, double Amount)
{
    /// <summary>What happens to the life of the target. It follows from the rest once every rule was asked.</summary>
    public LifeChange Change { get; internal init; }

    /// <summary>The life that the target really gained.</summary>
    public double LifeGained => Change.After - Change.Before;
}

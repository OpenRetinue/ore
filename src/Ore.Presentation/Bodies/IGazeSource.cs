// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Bodies;

/// <summary>What a body looks at, and how.</summary>
/// <param name="At">At what: a bone, the head of somebody, a prop, or a place.</param>
public readonly record struct GazeTarget(BodyTarget At)
{
    /// <summary>How much of the turn the chest takes, from 0 to 1 and within the limits of its <see cref="GazeBone"/>, also during a clip or an action. Null is the <see cref="GazeBone.Share"/>, and nothing during these.</summary>
    public float? Chest { get; init; }

    /// <summary>The other end if it is between <see cref="At"/> and another target, or null.</summary>
    public SecondTarget? Second { get; init; }
}

/// <summary>Says whom or what a body looks at. A <see cref="WorldBodyReader"/> asks its sources in their order, and the first that has an answer counts.</summary>
public interface IGazeSource
{
    /// <summary>Finds what somebody looks at now, of somebody their head, or null if this source has nothing for them. It is asked after each step for each body that is seen, so it reads the state and makes no garbage.</summary>
    GazeTarget? Find(WorldView world, EntityId who);
}

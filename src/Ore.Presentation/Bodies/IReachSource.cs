// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Bodies;

/// <summary>A side of a body, as it sees it itself.</summary>
public enum BodySide
{
    /// <summary>The left one.</summary>
    Left,

    /// <summary>The right one.</summary>
    Right,
}

/// <summary>To what a hand reaches, and how.</summary>
/// <param name="At">To what: a bone, the middle of somebody or something, a prop, or a place.</param>
public readonly record struct ReachTarget(BodyTarget At)
{
    /// <summary>How many metres the palm stays away from it.</summary>
    public float Distance { get; init; }

    /// <summary>Whether the palm turns to it. Otherwise the hand is bent as in the clip.</summary>
    public bool TurnsPalm { get; init; }

    /// <summary>The other end if it is between <see cref="At"/> and another target, or null.</summary>
    public SecondTarget? Second { get; init; }
}

/// <summary>Says to what a hand reaches. A <see cref="WorldBodyReader"/> asks its sources in their order, and the first that has an answer counts.</summary>
public interface IReachSource
{
    /// <summary>Finds to what a hand of somebody reaches now, or null if this source has nothing for it. It is asked after each step for each hand of each body that is seen, so it reads the state and makes no garbage.
    /// A place that hangs on the arm itself would run ahead of the hand, so name the bone or the prop, which the arm then does not reach for.</summary>
    ReachTarget? Find(WorldView world, EntityId who, BodySide hand);
}

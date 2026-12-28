// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using Ore.Physics;
using Ore.Simulation.State;

namespace Ore.Simulation.Rules;

/// <summary>Knows whose hitbox follows what they do.</summary>
internal interface IMovingHitboxes
{
    /// <returns>The hitbox of somebody, or null if theirs stays as they were given it.</returns>
    IMovingHitbox? FindOf(WorldView world, EntityId who);
}

/// <summary>A hitbox that follows what its owner does.</summary>
internal interface IMovingHitbox
{
    /// <summary>What it is called in the log.</summary>
    string Name { get; }

    /// <summary>Widens a box by all that it can touch around the place of its owner, whatever they do and however they face.</summary>
    /// <param name="ball">The radius of the ball around its middle, or 0.</param>
    /// <param name="reach">Is widened.</param>
    void AddReach(float ball, ref BoundingBox reach);

    /// <summary>Asks the game what its owner does. It reads the state alone.</summary>
    /// <returns>The hitbox now, or null for the one that they were given.</returns>
    Hitbox? Find(WorldView world, EntityId who);

    /// <summary>Takes a clip that is missing in the content and that the log did not name yet.</summary>
    bool TryTakeMissing([NotNullWhen(true)] out string? clip);
}

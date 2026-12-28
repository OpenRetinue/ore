// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Simulation;

/// <summary>A place in the frame of a body, in metres from the middle of its underside. It turns with the way that the body looks, and has no part in a pose.</summary>
public readonly record struct BodyOffset
{
    /// <summary>How far ahead, or behind if it is below 0.</summary>
    public float Ahead { get; init; }

    /// <summary>How far to the right, or to the left if it is below 0.</summary>
    public float Right { get; init; }

    /// <summary>How far up.</summary>
    public float Up { get; init; }

    /// <summary>The offset in the axes of the world.</summary>
    /// <param name="way">The way that the body looks, level and of length 1.</param>
    public Vector3 Turn(Vector3 way) => (way * Ahead) + (new Vector3(-way.Z, 0, way.X) * Right) + new Vector3(0, Up, 0);

    internal BodyOffset Add(BodyOffset other) => new() { Ahead = Ahead + other.Ahead, Right = Right + other.Right, Up = Up + other.Up };
}

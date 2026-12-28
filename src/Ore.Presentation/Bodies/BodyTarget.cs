// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.State;

namespace Ore.Presentation.Bodies;

/// <summary>Somebody, one of their bones, or a place, to which a part of a body turns.</summary>
public readonly record struct BodyTarget
{
    /// <summary>Somebody or something.</summary>
    public BodyTarget(EntityId who) => Who = who;

    /// <summary>A bone of somebody, such as their hand, or the middle of a body that has none with this name.</summary>
    public BodyTarget(EntityId who, string bone) => (Who, Bone) = (who, bone);

    /// <summary>A place in the world.</summary>
    public BodyTarget(Vector3 point) => Point = point;

    /// <summary>Who it is, if there is no <see cref="Point"/>.</summary>
    public EntityId Who { get; }

    /// <summary>The bone of <see cref="Who"/>, or null for their body as a whole.</summary>
    public string? Bone { get; }

    /// <summary>The place, or null for somebody.</summary>
    public Vector3? Point { get; }
}

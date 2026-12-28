// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Text.Json.Serialization;
using Ore.Simulation.Volumes;

namespace Ore.Simulation.Definitions;

/// <summary>The volume that an entity is, around the place where it is created.</summary>
/// <param name="Shape">Its shape. A box turns with the facing that the entity is created with.</param>
/// <param name="Offset">Where the middle of the shape is from the place, before that turn. A door whose box stands on the ground has half of
/// its height here.</param>
/// <param name="OnGround">Whether it is on the ground, so that nobody who hovers is inside, see <see cref="Volume.IsOnGround"/>.</param>
/// <param name="ByBody">Whether whoever touches it with any part of their body is inside, see <see cref="Volume.IsByBody"/>.</param>
[method: JsonConstructor]
public readonly record struct EntityVolume(VolumeShape Shape, Vector3 Offset = default, bool OnGround = false, bool ByBody = false)
{
    internal Volume At(Vector3 place, float facing) => new(
        Shape.Kind == VolumeShapeKind.Box ? VolumeShape.Box(Shape.Size, Shape.Facing + facing) : Shape,
        place + Vector3.Transform(Offset, Quaternion.CreateFromAxisAngle(Vector3.UnitY, facing)))
    { IsOnGround = OnGround, IsByBody = ByBody };
}

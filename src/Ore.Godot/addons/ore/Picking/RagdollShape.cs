// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Numerics;
using Ore.Physics.Ragdolls;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>Finds the space in which a ragdoll is seen, such as to pick it with the pointer while its bones hang apart from its place.</summary>
internal static class RagdollShape
{
    // In metres. How far the flesh reaches over the middle of a bone.
    private const float Margin = 0.15f;

    // In metres. A body that is less long on the ground than this hangs upright, and its box is not turned.
    private const float LeastLength = 0.2f;

    /// <summary>Gives the box around the bones, which lies as long as the body does.</summary>
    /// <param name="bones">The pose of each, with the root first.</param>
    /// <exception cref="ArgumentException">There is no bone.</exception>
    public static TargetShape Around(ReadOnlySpan<BonePose> bones)
    {
        if (bones.IsEmpty)
        {
            throw new ArgumentException("A ragdoll has a bone.", nameof(bones));
        }
        Vector3 root = bones[0].Position;
        Vector2 longest = default;
        foreach (BonePose bone in bones)
        {
            Vector2 apart = new(bone.Position.X - root.X, bone.Position.Z - root.Z);
            longest = apart.LengthSquared() > longest.LengthSquared() ? apart : longest;
        }
        float facing = longest.Length() > LeastLength ? MathF.Atan2(longest.X, longest.Y) : 0;
        Vector3 along = new(MathF.Sin(facing), 0, MathF.Cos(facing));
        Vector3 across = new(along.Z, 0, -along.X);
        Vector3 low = new(float.PositiveInfinity);
        Vector3 high = new(float.NegativeInfinity);
        foreach (BonePose bone in bones)
        {
            Vector3 apart = bone.Position - root;
            Vector3 own = new(Vector3.Dot(apart, across), apart.Y, Vector3.Dot(apart, along));
            low = Vector3.Min(low, own);
            high = Vector3.Max(high, own);
        }
        Vector3 middle = (low + high) / 2;
        Vector3 size = high - low + new Vector3(2 * Margin);
        Vector3 bottom = root + (across * middle.X) + (along * middle.Z) + new Vector3(0, middle.Y - (size.Y / 2), 0);
        return new Hitbox(size).At(bottom, facing);
    }
}

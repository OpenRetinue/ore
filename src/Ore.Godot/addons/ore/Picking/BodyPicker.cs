// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>Finds bodies on the screen, where a <see cref="WorldHost"/> draws them. A body whose node is hidden is not found. Whoever has a hitbox that stands apart is found there, and whoever lives and hangs limp where
/// their bones are.</summary>
public sealed class BodyPicker(WorldHost host)
{
    private readonly List<EntityId> _near = [];

    /// <summary>How far from the camera bodies are looked for, in metres. It counts to the body, also of somebody whose hitbox stands apart.</summary>
    public float RangeMeters { get; set; } = 100;

    /// <summary>How far beside a body the pointer may be if it is on none, in pixels. Small and fast ones are hard to hit.</summary>
    public float MarginPixels { get; set; }

    /// <summary>What hides the bodies behind it. Leave out what the player sees through, such as a roof that is faded.</summary>
    public ISolidGround? Ground { get; set; }

    /// <summary>Finds the body under the pointer: the nearest of those it is on, or else the one it is least beside.</summary>
    /// <param name="camera">What the player looks through.</param>
    /// <param name="screenPoint">Where the pointer is, as <see cref="InputEventMouse.Position"/> tells in a viewport.</param>
    /// <param name="mayPick">Tells who counts. The pointer goes through all others. Null for all.</param>
    /// <param name="body">The body found.</param>
    public bool TryPick(Camera3D camera, Vector2 screenPoint, Predicate<EntityId>? mayPick, out EntityId body) =>
        TryPick(camera, screenPoint, mayPick, out body, out _, out _);

    /// <summary>Finds the body under the pointer: the nearest of those it is on, or else the one it is least beside.</summary>
    /// <param name="camera">What the player looks through.</param>
    /// <param name="screenPoint">Where the pointer is, as <see cref="InputEventMouse.Position"/> tells in a viewport.</param>
    /// <param name="mayPick">Tells who counts. The pointer goes through all others. Null for all.</param>
    /// <param name="body">The body found.</param>
    /// <param name="distanceMeters">How far from the camera, where the ray enters the body as it is drawn, or its middle if the pointer is beside it.</param>
    /// <param name="isBeside">Whether the pointer is only beside it.</param>
    public bool TryPick(Camera3D camera, Vector2 screenPoint, Predicate<EntityId>? mayPick, out EntityId body, out float distanceMeters, out bool isBeside)
    {
        ArgumentNullException.ThrowIfNull(camera);
        body = default;
        // A step may still be moving pieces of the ground.
        host.WaitForStep();
        System.Numerics.Vector3 start = camera.ProjectRayOrigin(screenPoint).ToNumerics();
        System.Numerics.Vector3 way = camera.ProjectRayNormal(screenPoint).ToNumerics() * RangeMeters;
        float nearest = Ground is not null && Ground.SweepSphere(start, way, radius: 0, SolidFor.Walls, out SolidHit solid)
            ? solid.Fraction
            : float.PositiveInfinity;
        float leastBeside = MarginPixels;
        EntityId beside = default;
        float besideMeters = 0;
        FindNear(camera);
        foreach (EntityId candidate in _near)
        {
            if (!host.TryGetDrawn(candidate, out TargetShape shape))
            {
                continue;
            }
            if (shape.Sweep(start, way, radius: 0, out SweepHit hit))
            {
                if (hit.EnterFraction < nearest && (mayPick?.Invoke(candidate) ?? true))
                {
                    (nearest, body) = (hit.EnterFraction, candidate);
                }
            }
            else if (leastBeside > 0 && body == default && TryGetScreenBox(camera, shape, out Rect2 box))
            {
                float distance = box.DistanceTo(screenPoint);
                if (distance < leastBeside && (mayPick?.Invoke(candidate) ?? true) && IsInSight(camera, shape.Middle))
                {
                    (leastBeside, beside, besideMeters) = (distance, candidate, System.Numerics.Vector3.Distance(start, shape.Middle));
                }
            }
        }
        isBeside = body == default;
        (body, distanceMeters) = isBeside ? (beside, besideMeters) : (body, nearest * RangeMeters);
        return body != default;
    }

    /// <summary>Finds all bodies that a box on the screen touches, the nearest to the camera first, also those behind a wall.</summary>
    /// <param name="camera">What the player looks through.</param>
    /// <param name="corner">One corner of the box.</param>
    /// <param name="opposite">The corner opposite to it, in any direction.</param>
    /// <param name="mayPick">Tells who counts. Null for all.</param>
    /// <param name="found">Gets them. What was in it is removed.</param>
    public void FindInBox(Camera3D camera, Vector2 corner, Vector2 opposite, Predicate<EntityId>? mayPick, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        Rect2 box = new Rect2(corner, opposite - corner).Abs();
        FindNear(camera);
        foreach (EntityId candidate in _near)
        {
            if (host.TryGetDrawn(candidate, out TargetShape shape)
                && TryGetScreenBox(camera, shape, out Rect2 drawn)
                && box.Intersects(drawn, includeBorders: true)
                && (mayPick?.Invoke(candidate) ?? true))
            {
                found.Add(candidate);
            }
        }
    }

    private void FindNear(Camera3D camera)
    {
        _near.Clear();
        host.World?.View.FindNear(camera.GlobalPosition.ToNumerics(), RangeMeters, _near);
    }

    private bool IsInSight(Camera3D camera, System.Numerics.Vector3 middle) =>
        Ground is null || Ground.IsClear(camera.GlobalPosition.ToNumerics(), middle, SolidFor.Walls);

    // Around the corners of its bounds, or of the box that it is.
    private static bool TryGetScreenBox(Camera3D camera, in TargetShape shape, out Rect2 box)
    {
        (System.Numerics.Vector3 half, System.Numerics.Quaternion turned) = shape.IsBox ? (shape.Box.Size / 2, shape.Box.Orientation)
            : (new(shape.Cylinder.Radius, shape.Cylinder.Height / 2, shape.Cylinder.Radius), System.Numerics.Quaternion.Identity);
        Span<Vector3> corners = stackalloc Vector3[8];
        for (int index = 0; index < corners.Length; index++)
        {
            System.Numerics.Vector3 apart = new((index & 1) == 0 ? half.X : -half.X, (index & 2) == 0 ? half.Y : -half.Y, (index & 4) == 0 ? half.Z : -half.Z);
            corners[index] = (shape.Middle + System.Numerics.Vector3.Transform(apart, turned)).ToGodot();
        }
        return ScreenBox.TryGet(camera, corners, out box);
    }
}

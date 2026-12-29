// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>Finds what is drawn under the pointer among nodes that are not bodies, such as doors, levers and items: the ray of the pointer against the box of each visible mesh.</summary>
/// <remarks>The meshes below a node are kept from one pick to the next, wherever they move and whether they are visible, until a child of the node comes or goes or a mesh is freed. Call
/// <see cref="Forget"/> after a mesh was added deeper than that.</remarks>
public sealed class DrawnPicker
{
    private readonly Dictionary<Node3D, Kept> _kept = [];
    private long _picks;

    /// <summary>How far beside a small thing the pointer may be if it is on none, in pixels. Zero for none.</summary>
    public float MarginPixels { get; set; }

    /// <summary>How large the box of a mesh may be drawn to count as small, as the length of its diagonal in metres.</summary>
    public float SmallMeters { get; set; } = 1.5f;

    /// <summary>Looks for the meshes of a node again at the next pick.</summary>
    public void Forget(Node3D node) => _kept.Remove(node);

    /// <summary>Finds the nearest to the camera that the pointer is on, or else the nearest that it is beside.</summary>
    /// <param name="camera">What the player looks through.</param>
    /// <param name="screenPoint">Where the pointer is, as <see cref="InputEventMouse.Position"/> tells in a viewport.</param>
    /// <param name="drawn">Who is drawn by which node, with its children.</param>
    /// <param name="farthestMeters">How far from the camera something counts, for example up to a wall in the way.</param>
    /// <param name="who">Who was found.</param>
    /// <param name="distanceMeters">How far from the camera, where the ray enters the box, or the centre of the box if the pointer is beside it.</param>
    /// <param name="isBeside">Whether the pointer is only beside it, so that whatever it is really on goes before.</param>
    public bool TryPick(
        Camera3D camera, Vector2 screenPoint, IReadOnlyList<(EntityId Who, Node3D Node)> drawn, float farthestMeters, out EntityId who, out float distanceMeters, out bool isBeside)
    {
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentNullException.ThrowIfNull(drawn);
        Vector3 from = camera.ProjectRayOrigin(screenPoint);
        Vector3 way = camera.ProjectRayNormal(screenPoint);
        (EntityId on, float onAway) = (default, farthestMeters);
        (EntityId near, float nearAway) = (default, farthestMeters);
        _picks++;
        for (int index = 0; index < drawn.Count; index++)
        {
            (EntityId candidate, Node3D node) = drawn[index];
            if (!node.IsVisibleInTree())
            {
                continue;
            }
            foreach (MeshInstance3D mesh in FindMeshes(node))
            {
                if (!mesh.IsVisibleInTree())
                {
                    continue;
                }
                Aabb box = mesh.GetAabb();
                // Nothing is drawn by one that has no mesh now.
                if (box.Size == Vector3.Zero)
                {
                    continue;
                }
                Transform3D toWorld = mesh.GetGlobalTransformInterpolated();
                Transform3D toMesh = toWorld.AffineInverse();
                if (Enter(box, toMesh * from, toMesh.Basis * way) is { } enter)
                {
                    if (enter < onAway)
                    {
                        (on, onAway) = (candidate, enter);
                    }
                }
                else if (MarginPixels > 0 && (box.Size * toWorld.Basis.Scale).Length() < SmallMeters && IsBeside(camera, screenPoint, box, toWorld)
                    && from.DistanceTo(toWorld * box.GetCenter()) is float away && away < nearAway)
                {
                    (near, nearAway) = (candidate, away);
                }
            }
        }
        if (_kept.Count > drawn.Count)
        {
            LetGo();
        }
        isBeside = on == default;
        (who, distanceMeters) = isBeside ? (near, nearAway) : (on, onAway);
        return who != default;
    }

    private bool IsBeside(Camera3D camera, Vector2 screenPoint, Aabb box, Transform3D toWorld)
    {
        Span<Vector3> corners = stackalloc Vector3[8];
        for (int index = 0; index < corners.Length; index++)
        {
            corners[index] = toWorld * box.GetEndpoint(index);
        }
        return ScreenBox.TryGet(camera, corners, out Rect2 shown) && shown.DistanceTo(screenPoint) <= MarginPixels;
    }

    // Where the ray enters the box, in the units of its direction, or null if it misses.
    private static float? Enter(Aabb box, Vector3 from, Vector3 way)
    {
        float near = 0, far = float.PositiveInfinity;
        for (int axis = 0; axis < 3; axis++)
        {
            float start = from[axis] - box.Position[axis], speed = way[axis], size = box.Size[axis];
            if (Mathf.Abs(speed) < 1e-9f)
            {
                if (start < 0 || start > size)
                {
                    return null;
                }
                continue;
            }
            float a = -start / speed, b = (size - start) / speed;
            near = Mathf.Max(near, Mathf.Min(a, b));
            far = Mathf.Min(far, Mathf.Max(a, b));
        }
        return near <= far ? near : null;
    }

    private List<MeshInstance3D> FindMeshes(Node3D node)
    {
        int children = node.GetChildCount();
        if (!_kept.TryGetValue(node, out Kept? kept))
        {
            _kept[node] = kept = new Kept();
        }
        kept.Pick = _picks;
        if (kept.Children != children || !kept.Meshes.TrueForAll(GodotObject.IsInstanceValid))
        {
            kept.Children = children;
            kept.Meshes.Clear();
            AddMeshes(node, kept.Meshes);
        }
        return kept.Meshes;
    }

    // Those that were not among the last ones, which may be freed.
    private void LetGo()
    {
        foreach ((Node3D node, Kept kept) in _kept)
        {
            if (kept.Pick != _picks)
            {
                _kept.Remove(node);
            }
        }
    }

    private static void AddMeshes(Node node, List<MeshInstance3D> meshes)
    {
        if (node is MeshInstance3D mesh)
        {
            meshes.Add(mesh);
        }
        int count = node.GetChildCount();
        for (int index = 0; index < count; index++)
        {
            AddMeshes(node.GetChild(index), meshes);
        }
    }

    private sealed class Kept
    {
        public List<MeshInstance3D> Meshes { get; } = [];

        /// <summary>How many the node had when its meshes were looked for.</summary>
        public int Children { get; set; } = -1;

        public long Pick { get; set; }
    }
}

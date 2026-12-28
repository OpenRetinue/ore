// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Navigation;
using Ore.Physics;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>Finds the one thing that is under the pointer among the bodies of a <see cref="WorldHost"/>, other nodes that are drawn, and the ground.</summary>
/// <remarks>What the pointer is on goes before what it is only beside, and then the nearest to the camera goes first. A body goes before a thing at the same distance, and
/// also if the pointer is beside both. It may be asked in any frame, and makes no garbage.</remarks>
public sealed class ScenePicker(WorldHost host)
{
    /// <summary>Finds the bodies. Its range counts for all, and its margin for bodies.</summary>
    public BodyPicker Bodies { get; } = new(host);

    /// <summary>Finds the other nodes, with a margin of its own.</summary>
    public DrawnPicker Drawn { get; } = new();

    /// <summary>What is solid in the level and hides what is behind it. Without it, the ground is level.</summary>
    public ISolidGround? Ground
    {
        get => Bodies.Ground;
        set => Bodies.Ground = value;
    }

    /// <summary>The height of the level ground in metres. With a <see cref="Ground"/> it does not count.</summary>
    public float LevelGroundMeters { get; set; }

    /// <summary>How far behind the surface of a wall or of the ground a thing is still found, in metres, such as a door in its frame.</summary>
    public float DepthInWallMeters { get; set; } = 0.5f;

    /// <param name="camera">What the player looks through.</param>
    /// <param name="screenPoint">Where the pointer is, as <see cref="InputEventMouse.Position"/> tells in a viewport.</param>
    /// <param name="drawn">Who is drawn by which node, for all that is no body.</param>
    /// <param name="mayPick">Tells which bodies count. The pointer goes through all others. Null for all.</param>
    /// <param name="pick">What was found.</param>
    /// <returns>Whether anything is there.</returns>
    public bool TryPick(Camera3D camera, Vector2 screenPoint, IReadOnlyList<(EntityId Who, Node3D Node)> drawn, Predicate<EntityId>? mayPick, out ScenePick pick)
    {
        ArgumentNullException.ThrowIfNull(camera);
        // A step may still be moving pieces of the ground.
        host.WaitForStep();
        NavigationPlace? ground = null;
        float groundMeters = float.PositiveInfinity;
        if (GroundPicker.TryPick(camera, screenPoint, Ground, LevelGroundMeters, out NavigationPlace place))
        {
            (ground, groundMeters) = (place, camera.ProjectRayOrigin(screenPoint).DistanceTo(place.Position.ToGodot()));
        }
        float farthest = Ground is null ? Bodies.RangeMeters : MathF.Min(Bodies.RangeMeters, groundMeters + DepthInWallMeters);
        bool isBody = Bodies.TryPick(camera, screenPoint, mayPick, out EntityId body, out float bodyMeters, out bool isBesideBody);
        bool isThing = Drawn.TryPick(camera, screenPoint, drawn, farthest, out EntityId thing, out float thingMeters, out bool isBesideThing);
        if (isBody && isThing)
        {
            isBody = isBesideBody == isBesideThing ? isBesideBody || bodyMeters <= thingMeters : isBesideThing;
        }
        pick = isBody ? new(ScenePickKind.Body, body, bodyMeters, isBesideBody, ground)
            : isThing ? new(ScenePickKind.Drawn, thing, thingMeters, isBesideThing, ground)
            : ground is not null ? new(ScenePickKind.Ground, default, groundMeters, IsBeside: false, ground)
            : default;
        return pick.Kind != ScenePickKind.None;
    }
}

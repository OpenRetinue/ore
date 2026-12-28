// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Content;
using Ore.Simulation;
using Ore.Simulation.Staging;
using Ore.Simulation.State;

namespace Ore.Godot;

/// <summary>Draws the shots whose end a scene has decided. They are no projectiles of the world, so <see cref="WorldHost.Show"/> does not ask for a node of them.</summary>
public sealed partial class StagedProjectiles : Node3D
{
    private readonly WorldHost _host;
    private readonly Func<DefinitionId, Node3D?> _createProjectile;
    private readonly Dictionary<EntityId, Flying> _flying = [];
    private readonly List<StagedShotInFlight> _found = [];
    private readonly List<EntityId> _gone = [];
    private FrameFraction _fraction;
    private long? _tick;

    /// <param name="host">Which shows the world.</param>
    /// <param name="createProjectile">Makes the node of what flies, by the id of its entity, or gives null for one that is not seen. Its +Z axis points the way it flies.</param>
    public StagedProjectiles(WorldHost host, Func<DefinitionId, Node3D?> createProjectile)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(createProjectile);
        (_host, _createProjectile) = (host, createProjectile);
    }

    public override void _EnterTree() => _host.WorldShown += Clear;

    public override void _ExitTree() => _host.WorldShown -= Clear;

    public override void _Process(double delta)
    {
        if (_host.World is not { } world)
        {
            return;
        }
        WorldView view = world.View;
        float part = _fraction.Follow(view);
        if (_tick != view.Tick)
        {
            _tick = view.Tick;
            Follow(view);
        }
        foreach (Flying one in _flying.Values)
        {
            if (one.Node is { } node && IsInstanceValid(node))
            {
                node.Position = one.Before.Lerp(one.After, part);
            }
        }
    }

    private void Follow(WorldView world)
    {
        StagedShots.Find(world, _found);
        _gone.Clear();
        foreach ((EntityId id, Flying one) in _flying)
        {
            if (one.IsOver)
            {
                Free(one.Node);
                _gone.Add(id);
                continue;
            }
            // One that has arrived is drawn over the last step too, to where it struck.
            (one.Before, one.After, one.IsOver) = (one.After, one.After + (one.Velocity / world.TicksPerSecond), true);
        }
        foreach (EntityId id in _gone)
        {
            _flying.Remove(id);
        }
        foreach (StagedShotInFlight shot in _found)
        {
            Vector3 at = shot.Position.ToGodot();
            if (!_flying.TryGetValue(shot.Id, out Flying? one))
            {
                one = new Flying(Create(shot.What)) { Before = at };
                _flying.Add(shot.Id, one);
            }
            (one.After, one.Velocity, one.IsOver) = (at, shot.Velocity.ToGodot(), false);
            if (one.Node is { } node && IsInstanceValid(node) && one.Velocity.LengthSquared() > 0)
            {
                node.Quaternion = ShownProjectiles.TurnAlong(one.Velocity);
            }
        }
    }

    private Node3D? Create(DefinitionId what)
    {
        if (_createProjectile(what) is not { } node)
        {
            return null;
        }
        // It is drawn between two steps here.
        node.PhysicsInterpolationMode = PhysicsInterpolationModeEnum.Off;
        AddChild(node);
        return node;
    }

    private void Clear(World world)
    {
        foreach (Flying one in _flying.Values)
        {
            Free(one.Node);
        }
        _flying.Clear();
        _tick = null;
    }

    private static void Free(Node3D? node)
    {
        if (IsInstanceValid(node))
        {
            node!.QueueFree();
        }
    }

    private sealed class Flying(Node3D? node)
    {
        public Node3D? Node { get; } = node;

        public Vector3 Before { get; set; }

        public Vector3 After { get; set; }

        public Vector3 Velocity { get; set; }

        public bool IsOver { get; set; }
    }
}

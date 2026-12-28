// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Ore.Navigation;
using Ore.Simulation;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Godot;

/// <summary>The nodes that a game has made for volumes, for items on the ground and for pieces of the solid ground, each kept where its thing is.</summary>
internal sealed class ShownThings
{
    private readonly Dictionary<EntityId, ShownThing> _shown = [];

    public void Clear() => _shown.Clear();

    public void Add(World world, EntityId thing, Node3D node, System.Numerics.Vector3 origin)
    {
        if (!TryFindPlace(world.View, thing, isPiece: false, out System.Numerics.Vector3 position, out System.Numerics.Quaternion turn))
        {
            throw new ArgumentException("It is neither a volume nor an item on the ground.", nameof(thing));
        }
        Add(thing, new ShownThing(node, origin, isPiece: false) { WasRiding = IsRiding(world.View, thing) }, position, turn);
    }

    public void AddPiece(World world, EntityId thing, Node3D node)
    {
        if (!world.View.TryGetSolidGround(thing, out SolidPiece piece))
        {
            throw new ArgumentException("It has no piece of the solid ground.", nameof(thing));
        }
        Add(thing, new ShownThing(node, default, isPiece: true), piece.Position, piece.Orientation);
    }

    private void Add(EntityId thing, ShownThing shown, System.Numerics.Vector3 position, System.Numerics.Quaternion turn)
    {
        _shown[thing] = shown;
        shown.Place(position, turn);
        shown.Node.ResetPhysicsInterpolation();
    }

    /// <summary>Puts each node where its thing has come to in the step that was just taken, and lets go of what is gone.</summary>
    public void Follow(World world)
    {
        foreach ((EntityId thing, ShownThing shown) in _shown)
        {
            if (!GodotObject.IsInstanceValid(shown.Node) || !shown.Node.IsInsideTree()
                || !TryFindPlace(world.View, thing, shown.IsPiece, out System.Numerics.Vector3 position, out System.Numerics.Quaternion turn))
            {
                _shown.Remove(thing);
                continue;
            }
            bool isRiding = shown.IsPiece || IsRiding(world.View, thing);
            if (position != shown.Position || turn != shown.Turn)
            {
                shown.Place(position, turn);
                // What was put elsewhere is not seen on a way there.
                if (!isRiding && !shown.WasRiding)
                {
                    shown.Node.ResetPhysicsInterpolation();
                }
            }
            shown.WasRiding = isRiding;
        }
    }

    private static System.Numerics.Quaternion TurnTo(float facing) => System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, facing);

    private static bool TryFindPlace(WorldView view, EntityId thing, bool isPiece, out System.Numerics.Vector3 position, out System.Numerics.Quaternion turn)
    {
        (position, turn) = (default, System.Numerics.Quaternion.Identity);
        if (isPiece)
        {
            bool isFound = view.TryGetSolidGround(thing, out SolidPiece piece);
            (position, turn) = (piece.Position, piece.Orientation);
            return isFound;
        }
        if (!view.Exists(thing))
        {
            return false;
        }
        if (view.IsVolume(thing))
        {
            Volume volume = view.GetVolume(thing);
            (position, turn) = (volume.Position, TurnTo(volume.Shape.Facing));
            return true;
        }
        if (view.TryGetGround(thing, out NavigationPlace lies))
        {
            (position, turn) = (lies.Position, TurnTo(view.GetFacing(thing)));
            return true;
        }
        return false;
    }

    private static bool IsRiding(WorldView view, EntityId thing) => view.IsOnTheWay(thing) || view.TryGetPlatform(thing, out _);

    private sealed class ShownThing(Node3D node, System.Numerics.Vector3 origin, bool isPiece)
    {
        public bool IsPiece { get; } = isPiece;

        public Node3D Node { get; } = node;

        public System.Numerics.Vector3 Position { get; private set; }

        public System.Numerics.Quaternion Turn { get; private set; }

        public bool WasRiding { get; set; }

        public void Place(System.Numerics.Vector3 position, System.Numerics.Quaternion turn)
        {
            (Position, Turn) = (position, turn);
            Node.GlobalPosition = (position + System.Numerics.Vector3.Transform(origin, turn)).ToGodot();
            Node.GlobalRotation = new Basis(turn.ToGodot()).GetEuler();
        }
    }
}

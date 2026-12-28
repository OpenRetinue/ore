// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Physics.Shapes;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation;

/// <content>Finds who is near.</content>
public sealed partial class WorldView
{
    private readonly List<EntityId> _placedOfAKind = [];

    /// <summary>Finds the bodies that a sphere touches, also those of the dead. Nobody away is among them.</summary>
    /// <param name="point">The centre, in world coordinates.</param>
    /// <param name="radius">How far the surface of a body may be from the centre, in metres.</param>
    /// <param name="found">Gets the bodies in place of what it has, the nearest first, and of two as near the one that was created
    /// first.</param>
    /// <exception cref="ArgumentException">The point or the radius is not finite, or the radius is negative.</exception>
    /// <exception cref="InvalidOperationException">The rule has asked to put a body somewhere in this call.</exception>
    public void FindNear(Vector3 point, float radius, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.OnGround.FindNear(point, radius, null, found);
    }

    /// <summary>Finds the bodies that a sphere touches with how far they are, for whoever leaves most of them out and has no use for the
    /// others in order. Their order is not defined and changes from step to step and with a load, so nothing may depend on it.</summary>
    /// <inheritdoc cref="FindNear(Vector3, float, List{EntityId})"/>
    /// <param name="point"></param>
    /// <param name="radius"></param>
    /// <param name="found">Gets the bodies in place of what it has, with the distance from the centre to their surface in metres.</param>
    public void FindNear(Vector3 point, float radius, List<(float Distance, EntityId Body)> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.OnGround.FindNear(point, radius, null, found);
    }

    /// <summary>Finds the bodies that a sphere touches and that have a state, such as a flag of the game for people, so that things with a
    /// body are left out.</summary>
    /// <inheritdoc cref="FindNear(Vector3, float, List{EntityId})"/>
    /// <param name="point"></param>
    /// <param name="radius"></param>
    /// <param name="having">The state that they must have, whatever its value.</param>
    /// <param name="found"></param>
    public void FindNear(Vector3 point, float radius, StateKind having, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(having);
        ArgumentNullException.ThrowIfNull(found);
        _runner.OnGround.FindNear(point, radius, having, found);
    }

    /// <summary>Finds everything in the world that has a state, wherever it is, also the dead and those away.</summary>
    /// <param name="kind">The state, whatever its value, such as a flag of the game for chests.</param>
    /// <param name="found">Gets them in place of what it has, the one that was created first before the others.</param>
    /// <exception cref="InvalidOperationException">The rule has asked to change such a state in this call.</exception>
    public void FindWith(StateKind kind, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(found);
        _runner.OnGround.FindWith(kind, found);
    }

    // Bodies, volumes and items on the ground, also the dead, but those away only if they are asked for.
    internal void FindPlaced(List<EntityId> found, bool alsoAway = false)
    {
        found.Clear();
        AddPlaced(_runner.OnGround.PlaceKind, found, alsoAway);
        AddPlaced(_runner.Volumes.VolumeKind, found, alsoAway);
        AddPlaced(_runner.GroundKind, found, alsoAway);
    }

    private void AddPlaced(StateKind kind, List<EntityId> found, bool alsoAway)
    {
        _runner.OnGround.FindWith(kind, _placedOfAKind, isAwake: !alsoAway);
        found.AddRange(_placedOfAKind);
    }

    /// <summary>Finds everybody whose body touches a shape, such as for a blow that sweeps, also the dead. The whole body counts, so it
    /// also finds whoever stands close beside an attacker. Nobody away is among them. Walls do not count, so ask
    /// <see cref="IsClear(EntityId, EntityId)"/> for those.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="position">Where the shape is, in world coordinates.</param>
    /// <param name="found">Gets the bodies in place of what it has, the one nearest to the position first, and of two as near the one that
    /// was created first.</param>
    /// <exception cref="ArgumentException">The position is not finite.</exception>
    /// <exception cref="InvalidOperationException">The rule has asked to put a body somewhere in this call.</exception>
    public void FindTouching<TShape>(TShape shape, Vector3 position, List<EntityId> found)
        where TShape : IConvexShape
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.OnGround.FindTouching(shape, position, found);
    }

    /// <summary>Finds everybody whom a ball touches, as <see cref="FindTouching"/> does, and also the volumes that have life, such as a door.
    /// Whoever has a <see cref="NewEntity.BoundingRadius"/> is touched at that ball, and whoever has a <see cref="NewEntity.Hitbox"/> there. The dead are among them.</summary>
    /// <param name="point">The middle of the ball.</param>
    /// <param name="radius">Its radius in metres.</param>
    /// <param name="found">Gets them in place of what it has, in the order of <see cref="FindTouching"/>.</param>
    /// <inheritdoc cref="FindTouching" path="/exception"/>
    public void FindTargets(Vector3 point, float radius, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.OnGround.FindTargets(point, radius, found);
    }

    /// <summary>Finds everybody whom a box touches, and whatever has life, as <see cref="FindTargets(Vector3, float, List{EntityId})"/> does for a ball, but a
    /// <see cref="NewEntity.BoundingRadius"/> does not count, as it does not for a shot.</summary>
    /// <param name="box">The box.</param>
    /// <param name="position">Its middle.</param>
    /// <param name="from">The nearest to this point come first.</param>
    /// <param name="found">Gets them in place of what it has.</param>
    /// <inheritdoc cref="FindTouching" path="/exception"/>
    public void FindTargets(in BoxShape box, Vector3 position, Vector3 from, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.OnGround.FindTargets(box, position, from, found);
    }
}

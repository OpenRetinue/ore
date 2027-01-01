// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Physics.Shapes;
using Ore.Simulation.Movement;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation;

/// <content>Asks where somebody can stand and walk.</content>
public sealed partial class WorldView
{
    /// <summary>Finds the nearest place to a point where a body has room, by the same choice as <see cref="PutBodies.Within"/>, such
    /// as for a leap beside somebody.</summary>
    /// <param name="body">Who is to stand there. Where they are now counts as free.</param>
    /// <param name="wanted">The point. For one above the ground, such as on a crate, it looks around the ground nearest to it. One on the deck of a platform is a place there.</param>
    /// <param name="within">How far from it the place may be, in metres. With 0 it answers whether there is room just there.</param>
    /// <param name="found">The place.</param>
    /// <returns>Whether there is one.</returns>
    /// <exception cref="ArgumentException">There is no such body, or a number is not finite or is negative.</exception>
    public bool TryFindRoom(EntityId body, NavigationPlace wanted, float within, out NavigationPlace found)
    {
        ThrowIfCannotStand(body, wanted, within);
        return _runner.OnGround.TryFindRoom(body, wanted, within, out found);
    }

    /// <summary>The same for somebody whose platform is about to be gone, such as one that breaks: a point on its deck is a place of the world.</summary>
    /// <inheritdoc cref="TryFindRoom(EntityId, NavigationPlace, float, out NavigationPlace)"/>
    public bool TryFindRoomOffDeck(EntityId body, NavigationPlace wanted, float within, out NavigationPlace found)
    {
        ThrowIfCannotStand(body, wanted, within);
        return _runner.OnGround.TryFindRoom(body, _runner.Platforms.InWorld(KeptPlace.OffDecks(wanted)), within, out found);
    }

    private void ThrowIfCannotStand(EntityId body, in NavigationPlace wanted, float within)
    {
        if (!TryGetBody(body, out CylinderShape shape) || !BodyBounds.TryGet(shape, wanted, out _) || !(within >= 0 && float.IsFinite(within)))
        {
            throw new ArgumentException($"{body} cannot stand within {within} m of {wanted}.");
        }
    }

    /// <summary>Finds the nearest place to a point where a body that is not there yet would have room, such as for a creature that somebody is about to call.</summary>
    /// <remarks>It counts as somebody who is in the way of others, and walks as the smallest kind of walker that is as large. If none is, there is no room, but
    /// where the game names the kinds by <see cref="MovementOptions.AgentTypeOf"/>, the ground is that of the largest one.</remarks>
    /// <param name="shape">The body.</param>
    /// <param name="wanted">The point. For one above the ground, such as on a crate, it looks around the ground nearest to it. One on the deck of a platform is a place there.</param>
    /// <param name="within">How far from it the place may be, in metres. With 0 it answers whether there is room just there.</param>
    /// <param name="found">The place.</param>
    /// <returns>Whether there is one.</returns>
    /// <exception cref="ArgumentException">A number is not finite or is negative.</exception>
    public bool TryFindRoom(CylinderShape shape, NavigationPlace wanted, float within, out NavigationPlace found)
    {
        if (!BodyBounds.TryGet(shape, wanted, out _) || !(within >= 0 && float.IsFinite(within)))
        {
            throw new ArgumentException($"{shape} cannot stand within {within} m of {wanted}.");
        }
        return _runner.OnGround.TryFindRoom(shape, wanted, within, out found);
    }

    /// <summary>Finds the nearest place to a point where a body can stand, such as after a lift has moved on that was there. Whether a way leads there is not asked.</summary>
    /// <remarks>Others do not count, so somebody can stand there. Ground more than about a step above the point does not count.</remarks>
    /// <param name="body">Who is to stand there.</param>
    /// <param name="wanted">The point. It needs no ground.</param>
    /// <param name="within">How far from the point the place may be, in metres. The height counts too.</param>
    /// <param name="ground">The place, which is the point itself if the body can stand there. Without a navigator it is the point.</param>
    /// <returns>Whether there is one.</returns>
    /// <exception cref="ArgumentException">There is no such body, or a number is not finite or is negative.</exception>
    public bool TryFindGround(EntityId body, NavigationPlace wanted, float within, out NavigationPlace ground)
    {
        if (!TryGetBody(body, out _) || !BodyBounds.IsFinite(wanted.Position) || !(within >= 0 && float.IsFinite(within)))
        {
            throw new ArgumentException($"{body} cannot stand within {within} m of {wanted}.");
        }
        return _runner.OnGround.TryFindGround(body, wanted, within, out ground);
    }

    /// <summary>Whether a body that is not there yet could stand at a point, or on the ground up to a step above or below it. Others do not count.</summary>
    /// <param name="shape">The body, which walks as for <see cref="TryFindRoom(CylinderShape, NavigationPlace, float, out NavigationPlace)"/>.</param>
    /// <param name="at">The point.</param>
    public bool HasGroundFor(CylinderShape shape, Vector3 at) => _runner.OnGround.CanStand(shape, new(at));

    /// <summary>The same for somebody who is there. One without a body can be anywhere.</summary>
    /// <param name="body">Who.</param>
    /// <param name="at">The point.</param>
    public bool HasGroundFor(EntityId body, Vector3 at) => !TryGetBody(body, out _) || _runner.OnGround.CanStand(body, new(at));

    internal bool CanJoinLeg(EntityId body, Vector3 begin, NavigationPlace end) => _runner.OnGround.CanJoinLeg(body, begin, end);

    internal bool TryFindLevelPath(EntityId body, NavigationPlace place, List<NavigationPlace> corners) => _runner.OnGround.TryFindLevelPath(body, place, corners);

    internal bool TryLocate(EntityId body, NavigationPlace place, out NavigationPlace ground) => _runner.OnGround.TryLocate(body, place, out ground);

    /// <summary>Finds the nearest place to a point that a body can walk to, such as for a click on a roof or on the far bank of a river. Ask it before an order
    /// to walk, and give the order to the place that it finds.</summary>
    /// <remarks>Others do not count, so somebody can stand there. <see cref="TryFindRoom(EntityId, NavigationPlace, float, out NavigationPlace)"/> finds a place that is free, whether
    /// or not a way leads there.</remarks>
    /// <param name="body">Who is to walk there.</param>
    /// <param name="wanted">The point. It needs no ground.</param>
    /// <param name="within">How far from the point the place may be, in metres. The height counts too.</param>
    /// <param name="found">The place, which is the ground at the point if a way leads there. Without a navigator it is the point.</param>
    /// <returns>Whether there is one.</returns>
    /// <exception cref="ArgumentException">There is no such body, or a number is not finite or is negative.</exception>
    public bool TryFindNearestReachable(EntityId body, NavigationPlace wanted, float within, out NavigationPlace found)
    {
        if (!TryGetBody(body, out _) || !BodyBounds.IsFinite(wanted.Position) || !(within >= 0 && float.IsFinite(within)))
        {
            throw new ArgumentException($"{body} cannot walk to within {within} m of {wanted}.");
        }
        return _runner.OnGround.TryFindNearestReachable(body, wanted, within, out found);
    }

    /// <summary>Whether a way leads a body to a place, such as for a guard that is not to be sent to a closed gate. It costs less than to find the way.</summary>
    /// <remarks>Others do not count, so somebody can stand there or in between. Whether a hand could get to somebody is <see cref="CanReach"/>.</remarks>
    /// <param name="body">Who is to walk there.</param>
    /// <param name="place">The place.</param>
    /// <param name="within">How near to it the way has to lead, in metres. The height counts too.</param>
    /// <returns>Whether there is one. Without a navigator there always is.</returns>
    /// <exception cref="ArgumentException">There is no such body, or a number is not finite or is negative.</exception>
    public bool CanWalkTo(EntityId body, NavigationPlace place, float within)
    {
        if (!TryGetBody(body, out _) || !BodyBounds.IsFinite(place.Position) || !(within >= 0 && float.IsFinite(within)))
        {
            throw new ArgumentException($"{body} cannot walk to within {within} m of {place}.");
        }
        return _runner.OnGround.CanWalkTo(body, place, within);
    }

    /// <summary>Whether a way leads a body to somebody or something else.</summary>
    /// <param name="body">Who is to walk there.</param>
    /// <param name="other">To whom, or to what. Of somebody who jumps, the place where they land counts.</param>
    /// <param name="within">How near to their place the way has to lead, in metres. The height counts too.</param>
    /// <inheritdoc cref="CanWalkTo(EntityId, NavigationPlace, float)" path="/remarks|/returns|/exception"/>
    public bool CanWalkTo(EntityId body, EntityId other, float within) => CanWalkTo(body, GetPlaceOnGround(other), within);

    /// <summary>How far a body gets from where it is on the straight way to a point, along walls and past other bodies. Nothing moves.
    /// </summary>
    /// <remarks>On ground with a navigator, a body without a kind of walker, such as a chest, gets nowhere, so this is its own place. Use
    /// <see cref="TryMoveAlong"/> for what falls out of it.</remarks>
    /// <exception cref="InvalidOperationException">It has no body or no place.</exception>
    public NavigationPlace MoveAlong(EntityId body, Vector3 target) => _runner.OnGround.MoveAlong(body, target);

    /// <summary>Finds where a thing comes to lie that falls out of something towards a point: as far as the straight way along the ground
    /// leads, never behind a wall, and where somebody can get to. Other bodies and things do not count. Nothing moves.</summary>
    /// <remarks>Where the ground is closed or missing under the place, such as under a chest, the thing comes to lie beside that. If the
    /// walker can get to nothing near the place, such as across a chasm, it is where the walker could stand.</remarks>
    /// <param name="walker">Who is to get there, such as whoever broke a chest. Without a kind of walker, such as a trap or nobody, it is
    /// where the smallest kind can stand.</param>
    /// <param name="from">Where it falls from.</param>
    /// <param name="target">Where it would lie with nothing in the way.</param>
    /// <param name="found">The place.</param>
    /// <returns>Whether there is one within 3 m of where it falls from. Without a navigator it is always the target.</returns>
    /// <exception cref="ArgumentException">A position is not finite.</exception>
    public bool TryMoveAlong(EntityId walker, NavigationPlace from, Vector3 target, out NavigationPlace found)
    {
        if (!float.IsFinite(Vector3.Dot(from.Position, Vector3.One)) || !float.IsFinite(Vector3.Dot(target, Vector3.One)))
        {
            throw new ArgumentException($"Nothing falls from {from} to {target}.");
        }
        bool isFound = TryFindFallGround(walker, from, out GroundRunner.FallGround ground);
        found = isFound ? Fall(ground, target) : default;
        return isFound;
    }

    /// <summary>The same for a body that is not there yet, or for something without one.</summary>
    internal bool TryFindFallGround(CylinderShape? body, NavigationPlace from, out GroundRunner.FallGround ground) =>
        _runner.OnGround.TryFindFallGround(body, from, GroundRunner.WidestHole, out ground);

    internal bool TryFindFallGround(EntityId walker, NavigationPlace from, out GroundRunner.FallGround ground, float within = GroundRunner.WidestHole) =>
        _runner.OnGround.TryFindFallGround(walker, from, within, out ground);

    internal NavigationPlace Fall(in GroundRunner.FallGround ground, Vector3 target) => _runner.OnGround.Fall(ground, target);

    internal Refusal? FindRoom(IReadOnlyList<BodyPlacement> placements, float within, out IReadOnlyList<BodyPlacement> found) =>
        _runner.OnGround.FindRoom(placements, within, out found);

    internal Refusal? FindRoomToReturn(EntityId entity, float within, out NavigationPlace? found) =>
        _runner.OnGround.FindRoomToReturn(entity, within, out found);

    internal void ForgetRoom() => _runner.OnGround.ForgetRoom();

    /// <summary>The terrain of the ground at a place, such as a swamp or a road, for the sound of a step or the dust that it raises. That of a stop that a platform has left counts too.</summary>
    /// <returns>Its name, or null for plain ground, where there is no ground near the height of the place, and in a world without a navigator.</returns>
    /// <exception cref="ArgumentException">The place is not finite.</exception>
    public string? GetTerrain(NavigationPlace place) => _runner.OnGround.Navigator?.GetTerrain(place);

    /// <summary>Finds the lines that the ground near a point is made of, for whoever draws it. A world without a navigator has none.</summary>
    /// <param name="middle">The point.</param>
    /// <param name="radius">How far to look, in metres.</param>
    /// <param name="found">Gets the lines in place of what it has.</param>
    /// <exception cref="ArgumentException">The point or the radius is not finite, or the radius is negative.</exception>
    public void FindGroundLines(Vector3 middle, float radius, List<GroundLine> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        found.Clear();
        _runner.OnGround.Navigator?.FindLines(middle, radius, found);
    }

    internal bool TryStandNear(EntityId body, in NavigationPlace middle, ref NavigationPlace place) => _runner.OnGround.TryStandNear(body, middle, ref place);

    /// <summary>Whether somebody can stand at every place up to a distance around a middle, and go there from it in a straight line.
    /// False also where that is not known.</summary>
    internal bool IsOpenAround(EntityId body, in NavigationPlace middle, float distance) => _runner.OnGround.IsOpenAround(body, middle, distance);

    /// <inheritdoc cref="GroundRunner.FindsNoWay"/>
    internal bool FindsNoWay(EntityId walk, out bool isStuck) => _runner.OnGround.FindsNoWay(walk, out isStuck);

    /// <inheritdoc cref="GroundRunner.TryAddClosedGround"/>
    internal bool TryAddClosedGround(EntityId body, in NavigationPlace middle, in PlaceAround around, List<(float From, float To)> closed) =>
        _runner.OnGround.TryAddClosedGround(body, middle, around, closed);

    /// <inheritdoc cref="GroundRunner.KeepClosedGround"/>
    internal void KeepClosedGround(EntityId body, in NavigationPlace middle, in PlaceAround around, ReadOnlySpan<(float From, float To)> closed) =>
        _runner.OnGround.KeepClosedGround(body, middle, around, closed);

    /// <inheritdoc cref="GroundRunner.Additions"/>
    internal long GroundAdditions => _runner.OnGround.Additions;

    internal bool KeepsPlace(EntityId body) => _runner.OnGround.KeepsPlace(body);

    internal bool CanGetTo(EntityId body, ref NavigationPlace place) => _runner.OnGround.CanGetTo(body, ref place);

    /// <summary>Finds the bodies that a volume touches with any part of them, such as those who stand in a door that wants to close. The dead do
    /// not count, nor does whoever is <see cref="BodyBlocking.NotInTheWay"/> by a rule or by the game. Somebody in the air does, since they come down there. For something round, the box around it counts.</summary>
    /// <param name="volume">The volume.</param>
    /// <param name="found">Gets the bodies in place of what it has, the nearest first.</param>
    /// <exception cref="InvalidOperationException">It is not a volume, or the rule has asked to put a body somewhere in this call.</exception>
    [NoAllocation]
    public void FindInTheWay(EntityId volume, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.OnGround.FindInTheWay(volume, GetVolume(volume).Position, found);
    }

    /// <summary>Finds the bodies that a volume would touch if it were somewhere else, such as where a lift goes.</summary>
    /// <param name="volume">The volume.</param>
    /// <param name="position">Where the middle of its shape would be.</param>
    /// <param name="found">Gets the bodies in place of what it has, the nearest first.</param>
    /// <inheritdoc cref="FindInTheWay(EntityId, List{EntityId})" path="/exception"/>
    [NoAllocation]
    public void FindInTheWay(EntityId volume, Vector3 position, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _ = GetVolume(volume);
        _runner.OnGround.FindInTheWay(volume, position, found);
    }

    /// <summary>Whether a body closes the ground where it stands now by a rule that is an <see cref="Volumes.IBlock"/>, such as a crate. On a walk and in the air it does not.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to put a body somewhere in this call.</exception>
    public bool ClosesGround(EntityId body) => TryGetPlace(body, out _) && _runner.OnGround.ClosesGround(body);

    /// <summary>Searches the way of a walk that would begin at a place, which is then the first corner. Nothing moves.</summary>
    /// <returns>What came of it, or null if the body cannot walk.</returns>
    internal PathStatus? FindWay(EntityId body, in NavigationPlace from, Walk walk, List<NavigationPlace> corners, out long visitedNodes) =>
        _runner.OnGround.FindWay(body, from, walk, corners, out visitedNodes);

    internal (long Revision, long Additions) GetRevisionOfGround() => _runner.OnGround.GetRevisionOfNavigator();
}

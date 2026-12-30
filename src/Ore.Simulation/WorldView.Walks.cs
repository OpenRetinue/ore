// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.State;

namespace Ore.Simulation;

/// <content>Reads how somebody moves, on the ground and in the air.</content>
public sealed partial class WorldView
{
    /// <summary>How fast somebody moves by their own will where they are now, in metres per second and at least 0: <see cref="BodyMovement.Speed"/> with the factor of the
    /// terrain under them.</summary>
    /// <exception cref="InvalidOperationException">The answer is not finite, or the game has no movement.</exception>
    public float GetMoveSpeed(in MoveSpeed question) => _runner.OnGround.GetMoveSpeed(question);

    /// <summary>How far above the ground a <see cref="Hover"/> keeps somebody now, in metres, or 0 for whoever does not hover. Their place is on the ground all the same.</summary>
    public float GetHoverHeight(EntityId who) => _runner.OnGround.GetHoverHeight(who);

    /// <summary>Whether a <see cref="Lift"/> holds somebody in the air. Their place is there, and <see cref="GetPlaceOnGround"/> tells what is below.</summary>
    public bool IsAloft(EntityId who) => _runner.TryFindAloft(who, out _);

    /// <summary>Finds whom somebody has lifted last, of those whom a <see cref="Lift"/> of theirs holds in the air now.</summary>
    public bool TryFindLiftedBy(EntityId holder, out EntityId body) => _runner.TryFindLiftedBy(holder, out body);

    internal Aloft? FindAloft(EntityId body) => _runner.FindAloft(body);

    internal Jump? FindFallFromTheAir(EntityId body, float speed) => _runner.FindFallFromTheAir(body, speed);

    internal Jump? FindThrowFromTheAir(EntityId body, Vector3 heading, float meters, float seconds, float? facing) =>
        _runner.FindThrowFromTheAir(body, heading, meters, seconds, facing);

    internal float GetSecondsOfThrow(EntityId body, float height) => _runner.GetSecondsOfThrow(body, height);

    internal Jump? FindThrowUp(EntityId body, float direction, float meters, float seconds, float height) =>
        _runner.FindThrowUp(body, direction, meters, seconds, height);

    /// <summary>The walk that somebody is on, such as for whoever pursues them.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to change it, or the speed, in this call.</exception>
    public bool TryGetWalk(EntityId body, out CurrentWalk walk) => _runner.OnGround.TryGetWalk(body, out walk);

    /// <summary>How fast somebody walks and where to, in metres per second, or zero for whoever stands or is moved by something else. What a platform adds is in
    /// <see cref="GetPlatformVelocity"/>.</summary>
    [NoAllocation]
    public Vector3 GetVelocity(EntityId body) => _runner.GetVelocity(body);

    /// <summary>How fast the platform on which somebody rides carries them, in metres per second and with what its turning adds where they stand, or zero for whoever does not ride or jumps.
    /// With <see cref="GetVelocity"/> it adds up to how fast they move in the world. It is that of the last step in which the platform moved them: from the one in which it leaves, if it moves in
    /// that already, to the one in which it arrives. From the next one on it is zero.</summary>
    [NoAllocation]
    public Vector3 GetPlatformVelocity(EntityId body) => _runner.Platforms.GetVelocityBelow(body);

    /// <summary>Finds the angle from how somebody faces to where they go, in radians from -π to π, for whoever walks but is turned to something else by <see cref="Walk.Faces"/> or
    /// <see cref="Face.TurnsWalkers"/>. A quarter turn is to their left and minus that to their right.</summary>
    [NoAllocation]
    public bool TryGetWayAngle(EntityId body, out float radians) => _runner.OnGround.TryGetWayAngle(body, out radians);

    /// <summary>The jump that somebody is on, until they land.</summary>
    /// <exception cref="InvalidOperationException">The rule has asked to change it in this call.</exception>
    public bool TryGetJump(EntityId body, out CurrentJump jump) => _runner.TryGetJump(body, out jump);

    /// <summary>How far somebody is in a jump of their own, with the times that a <see cref="Orders.JumpTo"/> has them stand before and after it. For a fall it gives false.</summary>
    /// <inheritdoc cref="TryGetJump" path="/exception"/>
    [NoAllocation]
    public bool TryGetJumpProgress(EntityId body, out Orders.JumpProgress progress) => _runner.TryGetJumpProgress(body, out progress);

    /// <summary>The share of its time that somebody's <see cref="Jump"/> or <see cref="Fling"/> has lasted, from 0 to 1, or null for somebody who is on neither or has landed.</summary>
    /// <inheritdoc cref="TryGetJump" path="/exception"/>
    public float? GetShareOfFlight(EntityId body) => _runner.GetShareOfFlight(body);

    /// <summary>The corners that a walk has yet to pass, from where the body stands. The last is where it will end.</summary>
    /// <param name="walk">The use of the rule, from <see cref="TryGetWalk"/>.</param>
    /// <param name="corners">Gets the corners in place of what it has, and none before the walk has found its path.</param>
    /// <exception cref="ArgumentException">It is not a walk.</exception>
    public void GetPathAhead(EntityId walk, List<NavigationPlace> corners)
    {
        ArgumentNullException.ThrowIfNull(corners);
        _runner.OnGround.GetPathAhead(walk, corners);
    }

    /// <summary>The same without corners for hills and hollows, for whoever asks only how far along the ground.</summary>
    internal void GetLevelPathAhead(EntityId walk, List<NavigationPlace> corners) => _runner.OnGround.GetPathAhead(walk, corners, withHeights: false);

    /// <summary>How somebody goes on if they do as now: along the path of their walk, or for whoever has none, such as with a <see cref="Steer"/>, on in the direction in which they go. It
    /// goes by how far they came in the last step, so whoever is held up or goes slowly uphill is not taken to be faster. It is their way on the ground where they are. If that is a platform on
    /// the way, <see cref="GetPlatformVelocity"/> comes on top.</summary>
    /// <param name="body">The body.</param>
    /// <param name="seconds">How far to look ahead for somebody without a path.</param>
    /// <param name="corners">Gets where they are, and after it the corners that they come to, in place of what it has. For whoever stands or is moved by something else it is the one
    /// place, and for somebody who is nowhere none.</param>
    /// <param name="withHeights">Whether it has corners for hills and hollows on the way too. Without them it costs little, for whoever asks only how far along the ground.</param>
    /// <returns>How fast they go, in metres per second, or 0.</returns>
    public float GetCourse(EntityId body, float seconds, List<NavigationPlace> corners, bool withHeights = true)
    {
        ArgumentNullException.ThrowIfNull(corners);
        return _runner.OnGround.GetCourse(body, seconds, corners, withHeights);
    }

    /// <summary>Where a walk will end, the last corner of <see cref="GetPathAhead"/>, without working out the others.</summary>
    /// <param name="walk">The use of the rule, from <see cref="TryGetWalk"/>.</param>
    /// <param name="end">Where it ends.</param>
    /// <returns>Whether the walk has found its path.</returns>
    /// <exception cref="ArgumentException">It is not a walk.</exception>
    public bool TryGetEndOfPath(EntityId walk, out NavigationPlace end) => _runner.OnGround.TryGetEndOfPath(walk, out end);
}

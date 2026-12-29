// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Simulation.Movement;
using Ore.Simulation.State;
using Ore.Simulation.Volumes;

namespace Ore.Simulation;

/// <content>Reads volumes, who is in them and what they carry.</content>
public sealed partial class WorldView
{
    /// <summary>Finds where the piece of the solid ground is that goes with something, such as a rock that sinks or the deck of a platform, for whatever draws it.</summary>
    /// <param name="owner">The thing, whose rules say so (<see cref="Volumes.IMoveSolidGround"/>).</param>
    /// <param name="piece">Where the piece is now, and whether it is there at all.</param>
    /// <returns>Whether something exists that has one. The solid ground of the world need not have the piece.</returns>
    public bool TryGetSolidGround(EntityId owner, out Volumes.SolidPiece piece) => _runner.OnGround.TryGetSolidGround(owner, out piece);

    /// <summary>Whether something is a volume.</summary>
    public bool IsVolume(EntityId entity) => Has(entity, _runner.Volumes.VolumeKind);

    /// <summary>The shape of a volume, where it is now, who carries it and whether it is off.</summary>
    /// <exception cref="InvalidOperationException">It is not a volume, or the rule has asked to change it or to put its carrier
    /// somewhere in this call.</exception>
    [NoAllocation]
    public Volume GetVolume(EntityId volume)
    {
        _ = Get(volume, _runner.Volumes.VolumeKind);
        Volume state = _runner.Volumes.VolumeOf(volume);
        if (state.Carrier != default)
        {
            _ = GetPlace(state.Carrier);
        }
        return state;
    }

    /// <summary>How far somebody would be from a volume if they stood at a point, in metres, or 0 if they touched it. It goes by the space in which an area reaches them, so their middle can
    /// be outside.</summary>
    /// <param name="volume">The volume.</param>
    /// <param name="who">Who would stand there.</param>
    /// <param name="at">The point, on the ground.</param>
    /// <inheritdoc cref="GetVolume" path="/exception"/>
    [NoAllocation]
    public float GetDistanceToVolume(EntityId volume, EntityId who, Vector3 at) => _runner.OnGround.GetDistanceTo(GetVolume(volume), who, at);

    /// <summary>Finds the bodies that are inside a volume.</summary>
    /// <param name="volume">The volume.</param>
    /// <param name="found">Gets the bodies in place of what it has, the one that was created first before the others.</param>
    /// <exception cref="InvalidOperationException">The rule has asked to put a body somewhere or to change a volume in this call.
    /// </exception>
    public void FindInside(EntityId volume, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.Volumes.FindInside(volume, found);
    }

    /// <summary>Finds the volumes that go with a body, such as an aura.</summary>
    /// <param name="carrier">The body.</param>
    /// <param name="found">Gets the volumes in place of what it has, the one that was created first before the others.</param>
    /// <inheritdoc cref="FindInside" path="/exception"/>
    public void FindCarriedVolumes(EntityId carrier, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.Volumes.FindCarried(carrier, found);
    }

    /// <summary>Finds the platform that something rides on, which it does only while the platform is on the way (<see cref="Movement.MovePlatform"/>).
    /// </summary>
    public bool TryGetPlatform(EntityId rider, out EntityId platform) => _runner.Platforms.TryGetPlatform(rider, out platform);

    /// <summary>Lets a rule remember a place. If it lies on a platform, on the way or at rest, it goes along with it. For one from before anybody knew of the platform there is
    /// <see cref="RideBegan.TryKeep"/>.</summary>
    /// <param name="place">The place, in the world.</param>
    [NoAllocation]
    public KeptPlace Keep(in NavigationPlace place) => _runner.Platforms.Keep(place);

    /// <summary>The same on a platform that the caller knows, also for a place beside it.</summary>
    /// <param name="place">The place, in the world.</param>
    /// <param name="platform">The platform, on the way or at rest.</param>
    /// <inheritdoc cref="GetVolume" path="/exception"/>
    [NoAllocation]
    public KeptPlace Keep(in NavigationPlace place, EntityId platform) => new(platform, PlatformFrame.Of(GetVolume(platform)).ToDeck(place.Position));

    /// <summary>Lets a rule remember where somebody stands on the ground now, on the deck if that is on a platform.</summary>
    /// <returns>Whether they stand somewhere.</returns>
    /// <inheritdoc cref="TryGetPlaceOnGround" path="/exception"/>
    [NoAllocation]
    public bool TryKeepPlaceOf(EntityId who, out KeptPlace kept)
    {
        bool isThere = TryGetPlaceOnGround(who, out NavigationPlace place);
        kept = !isThere ? default : TryGetPlatform(who, out EntityId platform) ? Keep(place, platform) : Keep(_runner.Platforms.InWorld(place));
        return isThere;
    }

    /// <summary>Whether no platform keeps two apart: neither rides, or both ride on the deck of the same one and it has ground. Otherwise nobody walks from one to the other before the ride is
    /// over.</summary>
    [NoAllocation]
    public bool AreOnSameGround(EntityId one, EntityId other) => _runner.Platforms.AreOnSameGround(one, other);

    /// <summary>Where a place that a rule remembers is now.</summary>
    /// <returns>Whether there is one, which is false if it was on a platform that is gone.</returns>
    /// <inheritdoc cref="GetVolume" path="/exception"/>
    [NoAllocation]
    public bool TryGetKeptPlace(in KeptPlace kept, out NavigationPlace place)
    {
        EntityId platform = kept.Platform;
        if (platform == default)
        {
            place = _runner.Platforms.InWorld(kept.Place);
            return true;
        }
        bool isThere = IsVolume(platform);
        place = isThere ? new(PlatformFrame.Of(GetVolume(platform)).ToWorld(kept.Place.Position), _runner.Platforms.RegionOf(platform)) : default;
        return isThere;
    }

    /// <summary>Finds where the goals of a <see cref="Walk"/> or an <see cref="Orders.MoveTo"/> are now, since those on a platform go along with it.</summary>
    internal void FindGoals(EntityId use, Walk walk, List<NavigationPlace> found) => _runner.OnGround.FindGoals(use, walk, redirect: null, found);

    internal KeptPlace KeepGoal(EntityId walker, in NavigationPlace goal) => _runner.Platforms.KeepGoal(walker, goal);

    internal bool LeadsOffDeck(EntityId walker, in KeptPlace goal, float range) => _runner.OnGround.LeadsOffDeck(walker, goal, range);

    /// <summary>Whether a platform is on the way (<see cref="Movement.MovePlatform"/>).</summary>
    public bool IsOnTheWay(EntityId platform) => _runner.Platforms.IsOnTheWay(platform);

    /// <summary>Finds all that rides on a platform that is on the way: bodies, also the dead, items and volumes.</summary>
    /// <param name="platform">The platform.</param>
    /// <param name="found">Gets them in place of what it has, the one that was created first before the others.</param>
    public void FindRiders(EntityId platform, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.Platforms.FindRiders(platform, found);
    }

    /// <summary>Finds the volumes that a body is in.</summary>
    /// <param name="who">The body.</param>
    /// <param name="found">Gets the volumes in place of what it has, the one that was created first before the others.</param>
    /// <inheritdoc cref="FindInside" path="/exception"/>
    public void FindVolumesOf(EntityId who, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.Volumes.FindVolumesOf(who, found);
    }

    /// <summary>Finds the volumes that a sphere touches, also those that are off, such as to draw them after a load. None that is away
    /// is among them.</summary>
    /// <param name="point">The centre, in world coordinates.</param>
    /// <param name="radius">How far the surface of a volume may be from the centre, in metres.</param>
    /// <param name="found">Gets the volumes in place of what it has, the nearest first, and of two as near the one that was created
    /// first.</param>
    /// <inheritdoc cref="FindInside" path="/exception"/>
    public void FindVolumes(Vector3 point, float radius, List<EntityId> found)
    {
        ArgumentNullException.ThrowIfNull(found);
        _runner.Volumes.FindVolumes(point, radius, found);
    }

    /// <summary>Whether somebody or something for which <see cref="IsAway"/> holds only sleeps where it is, as <see cref="Rules.LeaveWorld.StaysInVolumes"/> says, such as since nobody is near.</summary>
    public bool StaysInVolumes(EntityId entity) => _runner.StaysInVolumes(entity);

    /// <summary>Whether somebody or something for which <see cref="IsAway"/> holds is sure to come back, as <see cref="Rules.LeaveWorld.KeepsBonds"/> says, such as after a scene.</summary>
    public bool KeepsBonds(EntityId entity) => _runner.KeepsBonds(entity);
}

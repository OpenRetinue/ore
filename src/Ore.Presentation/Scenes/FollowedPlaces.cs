// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Navigation;
using Ore.Presentation.Cameras;
using Ore.Simulation;
using Ore.Simulation.State;

namespace Ore.Presentation.Scenes;

/// <summary>Which place of a camera it is.</summary>
/// <param name="Scene">The scene at work.</param>
/// <param name="Step">Its step.</param>
/// <param name="Since">The tick in which that began.</param>
/// <param name="Part">Which of the places in the step.</param>
internal readonly record struct FollowedPlaceKey(EntityId Scene, int Step, long Since, int Part);

/// <summary>Keeps the places of cameras that depend on somebody, between the steps of the world and after they are gone.</summary>
internal sealed class FollowedPlaces
{
    // A longer time was not played for anybody to see, as after a skip.
    private const float MostSecondsBetween = 0.5f;

    private readonly List<FollowedPlace> _places = [];
    private long _generation;
    private long _call;

    /// <summary>Begins a picture. A place that has no part in it is forgotten with the next one.</summary>
    /// <param name="world">The world.</param>
    /// <param name="fraction">How far the picture is on its way from the step before the last to the last one.</param>
    public void Begin(WorldView world, float fraction)
    {
        double now = world.Tick - 1 + fraction;
        if (_generation != world.Generation || now < Now - 1 || now - Now > MostSecondsBetween * world.TicksPerSecond)
        {
            _places.ForEach(static place => place.Key = null);
            (_generation, Now) = (world.Generation, now);
        }
        // The fraction can fall a little while the world stands still.
        Now = Math.Max(Now, now);
        _call++;
    }

    /// <summary>The time of the picture, in ticks.</summary>
    public double Now { get; private set; }

    /// <summary>Gives the place with a key, which is empty if the picture before had none.</summary>
    public FollowedPlace Get(in FollowedPlaceKey key)
    {
        FollowedPlace? free = null;
        foreach (FollowedPlace place in _places)
        {
            if (place.Key == key)
            {
                place.LastCall = _call;
                return place;
            }
            free = place.Key is null || place.LastCall < _call - 1 ? place : free;
        }
        if (free is null)
        {
            _places.Add(free = new());
        }
        free.Clear();
        (free.Key, free.LastCall) = (key, _call);
        return free;
    }
}

/// <summary>A place of a camera that goes along with somebody.</summary>
internal sealed class FollowedPlace
{
    // In seconds. The first is how far the side of the camera is behind while somebody turns evenly. The other does not show while they walk evenly.
    private const float TurnLag = 0.8f;
    private const float MoveLag = 0.2f;

    // In metres in a second. Whoever is faster was put there.
    private const float MostSpeed = 50;

    private (Vector3 Position, float Facing, long Tick) _before;
    private (Vector3 Position, float Facing, long Tick)? _last;
    private SmoothedValue _x;
    private SmoothedValue _y;
    private SmoothedValue _z;
    private SmoothedValue _facing;
    private bool _isSmoothing;
    private double _smoothedAt;

    public FollowedPlaceKey? Key { get; set; }

    public long LastCall { get; set; }

    /// <summary>Where it was when it was last known, or null.</summary>
    public Vector3? Known { get; set; }

    public void Clear() => (_last, _isSmoothing, Known) = (null, false, null);

    /// <summary>Gives how far the picture has somebody from where the last step has them.</summary>
    public Vector3 FindWayInPicture(WorldView world, EntityId who, double now) => world.TryGetPosition(who, out Vector3 position) ? At(world, who, position, now).Position - position : default;

    /// <summary>Gives how far a place in metres from somebody is from where the last step has them. It follows their turns softly.</summary>
    /// <param name="world">The world.</param>
    /// <param name="who">Who it is.</param>
    /// <param name="offset">The metres to the right, up and ahead of them.</param>
    /// <param name="now">The time of the picture, in ticks.</param>
    public Vector3 FindWayTo(WorldView world, EntityId who, Vector3 offset, double now)
    {
        if (!world.TryGetPosition(who, out Vector3 position))
        {
            return default;
        }
        (Vector3 goal, float facing) = At(world, who, position, now);
        if (!_isSmoothing)
        {
            (_isSmoothing, _smoothedAt) = (true, now);
            _x.Cut(goal.X);
            _y.Cut(goal.Y);
            _z.Cut(goal.Z);
            _facing.Cut(facing);
        }
        float seconds = (float)(now - _smoothedAt) / world.TicksPerSecond;
        _smoothedAt = now;
        _x.Follow(goal.X, seconds, MoveLag);
        _y.Follow(goal.Y, seconds, MoveLag);
        _z.Follow(goal.Z, seconds, MoveLag);
        _facing.Follow(facing, seconds, TurnLag);
        Vector3 followed = new Vector3(_x.Value, _y.Value, _z.Value) + (MoveLag * new Vector3(_x.Speed, _y.Speed, _z.Speed));
        (float sine, float cosine) = MathF.SinCos(_facing.Value);
        return followed - position + (offset.X * new Vector3(-cosine, 0, sine)) + (offset.Y * Vector3.UnitY) + (offset.Z * new Vector3(sine, 0, cosine));
    }

    private (Vector3 Position, float Facing) At(WorldView world, EntityId who, Vector3 position, double now)
    {
        if (_last is not { } last || last.Tick != world.Tick)
        {
            float facing = world.IsVolume(who) ? world.GetVolume(who).Shape.Facing : world.TryGetPlace(who, out NavigationPlace _) ? world.GetFacing(who) : 0;
            _before = _last ?? (position, facing, world.Tick);
            // The way round that is shorter, and on from there.
            facing = _before.Facing + MathF.IEEERemainder(facing - _before.Facing, MathF.Tau);
            if (Vector3.Distance(position, _before.Position) * world.TicksPerSecond > MostSpeed * (world.Tick - _before.Tick))
            {
                _before = (position, facing, world.Tick);
                _isSmoothing = false;
            }
            _last = last = (position, facing, world.Tick);
        }
        float share = last.Tick == _before.Tick ? 1 : Math.Clamp((float)(now - _before.Tick) / (last.Tick - _before.Tick), 0, 1);
        return (Vector3.Lerp(_before.Position, last.Position, share), float.Lerp(_before.Facing, last.Facing, share));
    }
}

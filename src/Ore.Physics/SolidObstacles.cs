// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using System.Runtime.InteropServices;
using Ore.Physics.Shapes;
using Ore.Physics.Tumbling;

namespace Ore.Physics;

/// <summary>
/// The fixed ground of a level together with boxes that come, go, move, open and close, such as doors, gates and crates.
/// What is closed blocks sight and shots like a wall, or only one of them.
/// </summary>
/// <remarks>Nothing of it is saved. After a load the game adds its obstacles again, from its own state.</remarks>
/// <param name="ground">What never changes.</param>
public sealed class SolidObstacles(ISolidGround ground) : ISolidGround
{
    // The layer of an obstacle is what it stops, so that a query passes over the others.
    private const uint StopsSight = (1u << (int)SolidFor.Sight) | (1u << (int)SolidFor.Everything);
    private const uint StopsShots = (1u << (int)SolidFor.Shots) | (1u << (int)SolidFor.Everything);
    private const uint StopsBoth = 1u << (int)SolidFor.Everything;

    private readonly ISolidGround _ground = ground;
    private readonly BroadPhase _places = new();
    private readonly Dictionary<ulong, Obstacle> _obstacles = [];
    private readonly List<SolidBox> _near = [];

    /// <summary>Puts an obstacle into the level, or changes the one that has the key.</summary>
    /// <param name="key">Names it. A <see cref="SolidHit"/> gives it as its piece, so it should not be one of the ground's.</param>
    /// <param name="shape">The size of the box and how it is turned.</param>
    /// <param name="center">Where its middle is.</param>
    /// <param name="isClosed">Whether it blocks.</param>
    /// <param name="stops">What it blocks while it is closed.</param>
    /// <param name="hitsFromInside">Whether it also blocks a line that begins in it, as smoke does. If not, whoever stands in it sees out.</param>
    /// <exception cref="ArgumentOutOfRangeException">It stops <see cref="SolidFor.Walls"/>, which is only there to ask for.</exception>
    /// <exception cref="ArgumentException">Its size or its place is not finite. The one that has the key stays as it was.</exception>
    public void Set(ulong key, in BoxShape shape, Vector3 center, bool isClosed = true, SolidFor stops = SolidFor.Everything, bool hitsFromInside = true)
    {
        if ((stops & ~SolidFor.Everything) != SolidFor.None)
        {
            throw new ArgumentOutOfRangeException(nameof(stops), stops, "An obstacle stops sight, shots, both or nothing.");
        }
        BoundingBox bounds = shape.GetBounds(center);
        BroadPhase.ThrowIfInvalid(bounds);
        int layer = LayerOf(isClosed, stops);
        if (_obstacles.TryGetValue(key, out Obstacle present) && LayerOf(present.IsClosed, present.Stops) == layer)
        {
            _places.Move(key, bounds);
        }
        else
        {
            _places.Remove(key);
            _places.Add(key, bounds, layer);
        }
        _obstacles[key] = new Obstacle(shape, center, isClosed, stops, hitsFromInside);
    }

    private static int LayerOf(bool isClosed, SolidFor stops) => (int)(isClosed ? stops : SolidFor.None);

    /// <summary>Opens or closes an obstacle where it is.</summary>
    /// <exception cref="KeyNotFoundException">There is no obstacle with the key.</exception>
    public void SetClosed(ulong key, bool isClosed)
    {
        Obstacle present = _obstacles[key];
        Set(key, present.Shape, present.Center, isClosed, present.Stops, present.HitsFromInside);
    }

    /// <returns>Whether the key was in use.</returns>
    public bool Remove(ulong key) => _obstacles.Remove(key) && _places.Remove(key);

    /// <summary>Finds the fixed ground. Nobody stands on an obstacle.</summary>
    public bool TryFindGround(Vector3 point, float reach, out GroundHit ground) => _ground.TryFindGround(point, reach, out ground);

    /// <summary>Whether neither the ground nor a closed obstacle lies on the straight line between two points.</summary>
    public bool IsClear(Vector3 start, Vector3 target) => IsClear(start, target, except: null);

    /// <inheritdoc />
    public bool IsClear(Vector3 start, Vector3 target, SolidFor what) => IsClear(start, target, except: null, what);

    /// <summary>Whether nothing solid lies on the straight line between two points, apart from one obstacle. Whoever looks at a
    /// crate, or opens a door, has to leave it out, since it hides its own middle.</summary>
    public bool IsClear(Vector3 start, Vector3 target, ulong? except, SolidFor what = SolidFor.Everything) =>
        !SweepObstacles(start, target - start, 0, what, except, anyWillDo: true, out _) && _ground.IsClear(start, target, what);

    /// <inheritdoc />
    public bool SweepSphere(Vector3 start, Vector3 displacement, float radius, out SolidHit hit) => SweepSphere(start, displacement, radius, SolidFor.Everything, out hit);

    /// <inheritdoc />
    public bool SweepSphere(Vector3 start, Vector3 displacement, float radius, SolidFor what, out SolidHit hit)
    {
        bool hitsGround = _ground.SweepSphere(start, displacement, radius, what, out hit);
        if (SweepObstacles(start, displacement, radius, what, except: null, anyWillDo: false, out SolidHit nearest)
            && (!hitsGround || nearest.Fraction < hit.Fraction))
        {
            hit = nearest;
            return true;
        }
        return hitsGround;
    }

    /// <summary>Finds the triangles of the fixed ground that touch a box. Obstacles, such as a closed door, have none and do not come.</summary>
    /// <inheritdoc />
    public void FindTriangles(in BoundingBox box, List<GroundTriangle> found) => _ground.FindTriangles(box, found);

    /// <summary>Moves a piece of the fixed ground. For an obstacle there is <see cref="Set"/>.</summary>
    /// <inheritdoc />
    public bool Move(ulong key, Vector3 position, Quaternion orientation) => _ground.Move(key, position, orientation);

    /// <summary>Takes a piece of the fixed ground away or puts it back. For an obstacle there is <see cref="SetClosed"/>.</summary>
    /// <inheritdoc />
    public bool SetAway(ulong key, bool isAway) => _ground.SetAway(key, isAway);

    /// <summary>Lets a box fall on by one step, onto the fixed ground and the closed obstacles that stop shots.</summary>
    /// <inheritdoc />
    public bool Tumble(in TumblingBox box, ReadOnlySpan<SolidBox> others, float seconds, ref TumbleMotion motion, out TumbleStrike strike)
    {
        _near.Clear();
        foreach (SolidBox other in others)
        {
            _near.Add(other);
        }
        float reach = (box.Size.Length() / 2) + ((motion.Velocity.Length() + (Gravity.MetersPerSecondSquared * seconds)) * seconds);
        foreach (BroadPhaseHit near in _places.OverlapSphere(motion.Position, reach, StopsShots, BroadPhaseOrder.ByKey))
        {
            Obstacle obstacle = _obstacles[near.Key];
            _near.Add(new(obstacle.Shape, obstacle.Center));
        }
        return _ground.Tumble(box, CollectionsMarshal.AsSpan(_near), seconds, ref motion, out strike);
    }

    private bool SweepObstacles(Vector3 start, Vector3 displacement, float radius, SolidFor what, ulong? except, bool anyWillDo, out SolidHit hit)
    {
        uint layers = ((what & SolidFor.Sight) != SolidFor.None ? StopsSight : 0) | ((what & SolidFor.Shots) != SolidFor.None ? StopsShots : 0)
            | ((what & SolidFor.Walls) != SolidFor.None ? StopsBoth : 0);
        hit = default;
        bool found = false;
        Vector3 extent = new(radius);
        BoundingBox sphere = new(start - extent, start + extent);
        foreach (BroadPhaseHit near in _places.SweepBox(sphere, displacement, layers, BroadPhaseOrder.ByDistance))
        {
            // Its bounds are touched no later than the box in them, so no later one can be nearer.
            if (found && near.Fraction > hit.Fraction)
            {
                break;
            }
            Obstacle obstacle = _obstacles[near.Key];
            if (near.Key == except || (!obstacle.HitsFromInside && obstacle.Contains(start))
                || !ShapeSweep.SweepSphere(obstacle.Shape, obstacle.Center, start, displacement, radius, out SweepHit touch, out Vector3 normal)
                || (found && touch.EnterFraction >= hit.Fraction))
            {
                continue;
            }
            hit = new SolidHit(near.Key, touch.EnterFraction, normal);
            found = true;
            if (anyWillDo)
            {
                break;
            }
        }
        return found;
    }

    private readonly record struct Obstacle(BoxShape Shape, Vector3 Center, bool IsClosed, SolidFor Stops, bool HitsFromInside)
    {
        public bool Contains(Vector3 point) => Shape.GetClosestPoint(point - Center) == point - Center;
    }
}

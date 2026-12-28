// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Physics;
using Ore.Physics.Shapes;
using Ore.Physics.Tumbling;
using Ore.Simulation.Projectiles;
using Ore.Simulation.State;

namespace Ore.Simulation;

/// <content>Tells whether the way between two places is clear.</content>
public sealed partial class WorldView
{
    internal const float ShareOfEyes = 0.9f;

    // In metres, for an arc that is looked at in straight pieces.
    private const double MaxSag = 0.05;
    private const int MaxPieces = 100;

    /// <summary>Whether nothing solid lies on the straight line between two points. Bodies are not solid here. Without an
    /// <see cref="ISolidGround"/> in the <see cref="World"/> nothing is.</summary>
    /// <param name="start">Where the line begins.</param>
    /// <param name="target">Where it ends.</param>
    public bool IsClear(Vector3 start, Vector3 target) => IsClear(start, target, SolidFor.Everything);

    /// <inheritdoc cref="IsClear(Vector3, Vector3)"/>
    /// <param name="start"></param>
    /// <param name="target"></param>
    /// <param name="what">What must not be stopped on the way: sight, shots, or both.</param>
    public bool IsClear(Vector3 start, Vector3 target, SolidFor what) => _runner.Ground?.IsClear(start, target, what) ?? true;

    /// <summary>How often something that closes sight, as <see cref="Volumes.IBlock"/> says, has begun, ended or moved since this world began, such as a door that opened. Whoever keeps what
    /// was in sight compares it with the number that they have seen, and asks <see cref="TryGetSightChange"/> about those in between. It is not saved, and begins at 0 with each
    /// <see cref="World"/>. The solid ground itself and its pieces do not count.</summary>
    public long SightChanges => _runner.OnGround.SightChanges;

    /// <summary>Finds the box in which one of the last changes was. For something that moved there are two, of where it was and where it is.</summary>
    /// <param name="number">From 1 to <see cref="SightChanges"/>.</param>
    /// <param name="where">The box, in world coordinates.</param>
    /// <returns>Whether it is still known, which only the last few are. Any other may have been anywhere.</returns>
    [NoAllocation]
    public bool TryGetSightChange(long number, out BoundingBox where) => _runner.OnGround.TryGetSightChange(number, out where);

    /// <summary>Where the straight line from a point to another first comes to something solid, or the other point if it does not.</summary>
    /// <param name="start">Where the line begins.</param>
    /// <param name="target">Where it ends.</param>
    /// <param name="what">What is stopped on the way: sight, shots, or both.</param>
    public Vector3 FindFirstSolid(Vector3 start, Vector3 target, SolidFor what) =>
        _runner.Ground is { } ground && ground.SweepSphere(start, target - start, 0, what, out SolidHit hit) ? Vector3.Lerp(start, target, hit.Fraction) : target;

    /// <summary>Lets a box fall on by one step onto what is solid. It is nothing in the world: whoever asks keeps its motion.</summary>
    /// <param name="box">What falls.</param>
    /// <param name="motion">Where it is and how it moves, and afterwards the same at the end of the step.</param>
    /// <param name="strike">Its hardest strike in the step.</param>
    /// <returns>Whether the <see cref="ISolidGround"/> can do so.</returns>
    [NoAllocation]
    public bool Tumble(in TumblingBox box, ref TumbleMotion motion, out TumbleStrike strike)
    {
        strike = default;
        return _runner.Ground is { } ground && ground.Tumble(box, [], 1f / TicksPerSecond, ref motion, out strike);
    }

    /// <summary>Whether nothing that stops shots is on the way of a projectile until its time ends, such as before a shot over a ledge. Give it the
    /// time that <see cref="ProjectileAim.TryFind"/> tells. Bodies do not count, and neither does that it would follow
    /// somebody, accelerate or circle.</summary>
    /// <param name="shot">The projectile, which need not exist.</param>
    public bool IsClear(in Projectile shot)
    {
        // So many straight pieces are nowhere farther than MaxSag from the arc.
        double pieces = Math.Ceiling(shot.Seconds * Math.Sqrt(shot.Gravity / (8 * MaxSag)));
        int count = (int)Math.Clamp(pieces, 1, MaxPieces);
        Vector3 from = shot.Position;
        for (int piece = 1; piece <= count; piece++)
        {
            float seconds = shot.Seconds * piece / count;
            Vector3 to = shot.Position + (shot.Velocity * seconds) - new Vector3(0, shot.Gravity * seconds * seconds / 2, 0);
            if (!IsClear(from, to, SolidFor.Shots))
            {
                return false;
            }
            from = to;
        }
        return true;
    }

    /// <summary>Whether somebody could see somebody else: nothing solid is between the eyes of the one, which are a tenth of the height below
    /// the top, and the middle of the body of the other. A volume with life is seen at its nearest point, or where the line to its middle
    /// comes to it. Nobody is hidden by a box that they close themselves, such as a crate.</summary>
    /// <param name="observer">Who would look.</param>
    /// <param name="other">Whom they would look at.</param>
    /// <exception cref="InvalidOperationException">One of them has no place, or the rule has asked to put a body somewhere in this call.
    /// </exception>
    public bool IsClear(EntityId observer, EntityId other) => IsClear(observer, other, SolidFor.Everything);

    /// <inheritdoc cref="IsClear(EntityId, EntityId)"/>
    /// <param name="observer"></param>
    /// <param name="other"></param>
    /// <param name="what">What must not be stopped on the way: sight, shots, or both.</param>
    public bool IsClear(EntityId observer, EntityId other, SolidFor what)
    {
        TryGetBody(observer, out CylinderShape eyes);
        Vector3 from = GetPlace(observer).Position + new Vector3(0, ShareOfEyes * eyes.Height, 0);
        return TryGetAim(other, out TargetShape target) ? IsClear(from, other, target, what) : IsClear(from, GetPlace(other).Position, what);
    }

    /// <summary>Whether a hand could get from somebody to somebody else, however far: nothing that stops shots is between them, by the rule of
    /// <see cref="IsClear(EntityId, EntityId)"/>. So glass is in the way, and smoke is not.</summary>
    /// <param name="who">Who would reach out, from the height of their eyes.</param>
    /// <param name="other">To whom.</param>
    /// <inheritdoc cref="IsClear(EntityId, EntityId)" path="/exception"/>
    public bool CanReach(EntityId who, EntityId other) => IsBodyClearFrom(who, GetPlace(who).Position, other, SolidFor.Shots);

    /// <summary>Whether somebody could see somebody else, as <see cref="IsClear(EntityId, EntityId)"/> says, if they stood at a place.</summary>
    /// <param name="observer">Who would look.</param>
    /// <param name="place">Where they would stand.</param>
    /// <param name="other">Whom they would look at.</param>
    public bool IsClearFrom(EntityId observer, Vector3 place, EntityId other) => IsClearFrom(observer, place, other, SolidFor.Everything);

    /// <inheritdoc cref="IsClearFrom(EntityId, Vector3, EntityId)"/>
    /// <param name="observer"></param>
    /// <param name="place"></param>
    /// <param name="other"></param>
    /// <param name="what">What must not be stopped on the way: sight, shots, or both.</param>
    public bool IsClearFrom(EntityId observer, Vector3 place, EntityId other, SolidFor what)
    {
        TryGetBody(observer, out CylinderShape eyes);
        return IsClear(place + new Vector3(0, ShareOfEyes * eyes.Height, 0), other, what);
    }

    /// <summary>As <see cref="IsClearFrom(EntityId, Vector3, EntityId, SolidFor)"/>, but always to the body of the other, such as for a blow by hand, whose reach goes by the body
    /// too.</summary>
    /// <param name="observer">Who would look.</param>
    /// <param name="place">Where they would stand.</param>
    /// <param name="other">Whom they would look at.</param>
    /// <param name="what">What must not be stopped on the way: sight, shots, or both.</param>
    public bool IsBodyClearFrom(EntityId observer, Vector3 place, EntityId other, SolidFor what)
    {
        TryGetBody(observer, out CylinderShape eyes);
        return TryGetTarget(other, out TargetShape target) && IsClear(place + new Vector3(0, ShareOfEyes * eyes.Height, 0), other, target, what);
    }

    /// <summary>Whether nothing solid is between a point and somebody, by the rule of <see cref="IsClear(EntityId, EntityId)"/>, such as for an area that
    /// walls hold back. Nobody who is nowhere is in sight.</summary>
    /// <param name="from">The point.</param>
    /// <param name="other">Who it is.</param>
    public bool IsClear(Vector3 from, EntityId other) => IsClear(from, other, SolidFor.Everything);

    /// <inheritdoc cref="IsClear(Vector3, EntityId)"/>
    /// <param name="from"></param>
    /// <param name="other"></param>
    /// <param name="what">What must not be stopped on the way: sight, shots, or both.</param>
    public bool IsClear(Vector3 from, EntityId other, SolidFor what) =>
        TryGetAim(other, out TargetShape target) && IsClear(from, other, target, what);

    // Nobody is hidden by what they close themselves. The nearest point of a volume can be behind a corner while most of it is in sight.
    private bool IsClear(Vector3 from, EntityId who, in TargetShape target, SolidFor what) =>
        !target.IsVolume ? _runner.OnGround.IsClear(from, target.Middle, except: who, what)
            : _runner.OnGround.IsClear(from, target.GetClosestPoint(from), except: who, what)
                || _runner.OnGround.IsClear(from, target.GetPointTowardMiddle(from), except: who, what);

    /// <summary>Whether somebody could see what stands on a point of the ground, half as high as they are. It is for something aimed at a point, as
    /// <see cref="IsClear(EntityId, EntityId)"/> is for something aimed at somebody.</summary>
    /// <param name="observer">Who looks, from the height of their eyes.</param>
    /// <param name="ground">The point.</param>
    public bool IsClearTo(EntityId observer, Vector3 ground) => IsClearTo(observer, ground, SolidFor.Everything);

    /// <inheritdoc cref="IsClearTo(EntityId, Vector3)"/>
    /// <param name="observer"></param>
    /// <param name="ground"></param>
    /// <param name="what">What must not be stopped on the way: sight, shots, or both.</param>
    public bool IsClearTo(EntityId observer, Vector3 ground, SolidFor what)
    {
        TryGetBody(observer, out CylinderShape eyes);
        return IsClear(
            GetPlace(observer).Position + new Vector3(0, ShareOfEyes * eyes.Height, 0),
            ground + new Vector3(0, eyes.Height / 2, 0),
            what);
    }
}

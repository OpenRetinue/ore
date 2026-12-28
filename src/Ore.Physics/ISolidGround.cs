// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Physics.Tumbling;

namespace Ore.Physics;

/// <summary>
/// The ground, walls and other fixed things of a level, for sight, shots and the height of the ground. Every surface is
/// solid from both sides. Who may stand or walk somewhere is for a navigator to say.
/// </summary>
public interface ISolidGround
{
    /// <summary>
    /// Finds the ground under or above a point, whose height is the nearest to that of the point. Undersides are not
    /// ground.
    /// </summary>
    /// <param name="point">
    /// For a walker, its place on the navigation mesh, whose height follows the ground. Surfaces above each other are told
    /// apart if the height is wrong by less than half the gap. With the default mesh, that was so from a gap of 30 cm on
    /// slopes and stairs. On rough ground, up to 1 place in 200 was worse. Something that does not use a navigator asks
    /// with its own last height, and may rise or fall by less than half the gap in between.
    /// </param>
    /// <param name="reach">How far above or below the point the ground may be, in metres.</param>
    /// <param name="ground">The ground found.</param>
    bool TryFindGround(Vector3 point, float reach, out GroundHit ground);

    /// <summary>Whether nothing solid lies on the straight line between two points.</summary>
    bool IsClear(Vector3 start, Vector3 target);

    /// <summary>Whether nothing that is solid for something lies on the straight line between two points. By default everything solid is so for all.</summary>
    /// <param name="start">Where the line begins.</param>
    /// <param name="target">Where it ends.</param>
    /// <param name="what">For what.</param>
    bool IsClear(Vector3 start, Vector3 target, SolidFor what) => IsClear(start, target);

    /// <summary>Finds where a moving sphere first touches something solid.</summary>
    /// <param name="start">Where the centre of the sphere starts.</param>
    /// <param name="displacement">How far the sphere moves.</param>
    /// <param name="radius">The radius of the sphere, or 0 for a point.</param>
    /// <param name="hit">The first touch.</param>
    bool SweepSphere(Vector3 start, Vector3 displacement, float radius, out SolidHit hit);

    /// <summary>Finds where a moving sphere first touches what is solid for something. By default everything solid is so for all.</summary>
    /// <param name="start">Where the centre of the sphere starts.</param>
    /// <param name="displacement">How far the sphere moves.</param>
    /// <param name="radius">The radius of the sphere, or 0 for a point.</param>
    /// <param name="what">For what.</param>
    /// <param name="hit">The first touch.</param>
    bool SweepSphere(Vector3 start, Vector3 displacement, float radius, SolidFor what, out SolidHit hit) => SweepSphere(start, displacement, radius, out hit);

    /// <summary>Finds the triangles of the ground that touch a box, such as for a disc of light that lies on uneven ground. It is for a picture that begins, not
    /// for each step. The boxes of <see cref="SolidObstacles"/>, such as a closed door, have no triangles and do not come. By default there are none.</summary>
    /// <param name="box">In world coordinates.</param>
    /// <param name="found">Gets each of them added once, in no particular order, after what it holds already.</param>
    void FindTriangles(in BoundingBox box, List<GroundTriangle> found)
    {
    }

    /// <summary>Lets a box fall on by one step, strike the ground and slide on it. The answer depends on what is given and on the ground alone, so whoever keeps the motion can go on from it at
    /// any time. By default nothing falls so.</summary>
    /// <param name="box">What falls.</param>
    /// <param name="others">What else is solid near it, such as closed doors.</param>
    /// <param name="seconds">The length of the step.</param>
    /// <param name="motion">Where it is and how it moves, and afterwards the same at the end of the step.</param>
    /// <param name="strike">Its hardest strike in the step.</param>
    /// <returns>Whether this ground can do so. If not, the motion stays.</returns>
    bool Tumble(in TumblingBox box, ReadOnlySpan<SolidBox> others, float seconds, ref TumbleMotion motion, out TumbleStrike strike)
    {
        strike = default;
        return false;
    }

    /// <summary>Moves a piece of the ground, such as the deck of a lift. Nothing happens if it is there already. By default no piece can be moved.</summary>
    /// <param name="key">Names the piece.</param>
    /// <param name="position">Where the piece is from now on.</param>
    /// <param name="orientation">How the piece is turned from now on.</param>
    /// <returns>Whether there is such a piece.</returns>
    bool Move(ulong key, Vector3 position, Quaternion orientation) => false;

    /// <summary>Takes a piece of the ground away or puts it back, such as a bridge that falls and is built again. While it is away nothing touches or finds it, and it can
    /// still be moved. Nothing happens if it is so already. By default no piece can be taken away.</summary>
    /// <param name="key">Names the piece.</param>
    /// <param name="isAway">Whether it is away from now on.</param>
    /// <returns>Whether there is such a piece.</returns>
    bool SetAway(ulong key, bool isAway) => false;
}

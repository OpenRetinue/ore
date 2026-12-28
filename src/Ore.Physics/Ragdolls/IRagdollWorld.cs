// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Physics.Ragdolls;

/// <summary>Bodies that fall onto the ground until they lie still. The same calls in the same order give the same poses on one
/// machine. No call allocates once the world is warm, apart from one that starts more bodies at once than before.</summary>
public interface IRagdollWorld : IDisposable
{
    /// <summary>Lets a body fall from the rest pose of its skeleton.</summary>
    /// <exception cref="ArgumentException">A value of the start is not finite.</exception>
    RagdollHandle Start(RagdollSkeleton skeleton, in RagdollStart start);

    /// <summary>Lets a body fall on from where it was, such as in the pose of a clip or one that was saved. A joint that is turned beyond a limit of its skeleton
    /// has that turn as its limit instead for as long as it falls, so that nothing pulls it back.</summary>
    /// <exception cref="ArgumentException">The motion has another number of bones than the skeleton, or a value that is not finite.</exception>
    RagdollHandle Restart(RagdollSkeleton skeleton, in RagdollMotion motion);

    /// <summary>Pushes a body at its bone that is nearest to a point, such as by the blow that killed.</summary>
    /// <param name="handle">The body.</param>
    /// <param name="impulse">The push, in kilogram metres per second.</param>
    /// <param name="at">Where it lands, in world space.</param>
    /// <exception cref="ArgumentException">There is no such body, or a value is not finite.</exception>
    void Push(RagdollHandle handle, Vector3 impulse, Vector3 at);

    /// <summary>Pulls the origin of a bone to a point, where it is at the end of the next step. The other bones hang from it. It is held there until <see cref="LetGo"/>, so whoever moves it
    /// asks before each step.</summary>
    /// <param name="handle">The body.</param>
    /// <param name="bone">The bone, by its place in the skeleton. One bone is held at a time.</param>
    /// <param name="at">The point, in world space.</param>
    /// <exception cref="ArgumentException">There is no such body or bone, or the point is not finite.</exception>
    void Hold(RagdollHandle handle, int bone, Vector3 at);

    /// <summary>Lets a held body fall on with the speed that it has. It does nothing to one that is not held.</summary>
    /// <exception cref="ArgumentException">There is no such body.</exception>
    void LetGo(RagdollHandle handle);

    /// <summary>Gives the joints of a body strength, with which they turn towards a goal until the next call. The body still swings, falls and hangs as its weight and what holds it make it.</summary>
    /// <param name="handle">The body.</param>
    /// <param name="drives">A drive for each bone, in the order of its skeleton. That of the root is not used. Without any the body goes limp, and moves on as it does.</param>
    /// <exception cref="ArgumentException">There is no such body, there is another number of drives than bones, or a drive is not valid.</exception>
    void Drive(RagdollHandle handle, ReadOnlySpan<JointDrive> drives);

    /// <summary>Moves every falling body by one step.</summary>
    /// <param name="seconds">The length of the step, the same each time.</param>
    void Advance(float seconds);

    /// <summary>Whether a body lies still.</summary>
    /// <exception cref="ArgumentException">There is no such body.</exception>
    bool IsSettled(RagdollHandle handle);

    /// <summary>Reads where each bone of a body is, in world space, in the order of its skeleton.</summary>
    /// <param name="handle">The body.</param>
    /// <param name="poses">Gets a pose for each bone. It is at least as long as the skeleton has bones.</param>
    /// <exception cref="ArgumentException">There is no such body, or the span is too short.</exception>
    void ReadPose(RagdollHandle handle, Span<BonePose> poses);

    /// <summary>Reads the whole state of a body, from which <see cref="Restart"/> lets it fall on.</summary>
    /// <exception cref="ArgumentException">There is no such body.</exception>
    void ReadMotion(RagdollHandle handle, out RagdollMotion motion);

    /// <summary>Puts a falling body elsewhere as a whole, such as with a platform that moves below it. It falls on from there as it did, with its velocities
    /// turned along.</summary>
    /// <param name="handle">The body.</param>
    /// <param name="around">The point around which it turns.</param>
    /// <param name="turn">How it turns, before it is shifted.</param>
    /// <param name="shift">How far it is shifted, in metres.</param>
    /// <exception cref="ArgumentException">There is no such body.</exception>
    void Carry(RagdollHandle handle, Vector3 around, Quaternion turn, Vector3 shift);

    /// <summary>Takes a body out of the world.</summary>
    /// <exception cref="ArgumentException">There is no such body.</exception>
    void Remove(RagdollHandle handle);

    /// <summary>Takes every body out, and forgets what the world kept between steps, so that bodies started again after it behave as
    /// in a new world.</summary>
    void Clear();
}

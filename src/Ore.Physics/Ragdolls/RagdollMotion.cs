// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Ore.Physics.Ragdolls;

/// <summary>The whole state of a falling body, bone by bone. It is a value of a fixed size, so that it can be kept and saved without
/// a collection.</summary>
public struct RagdollMotion : IEquatable<RagdollMotion>
{
    /// <summary>The most bones that a skeleton can have.</summary>
    public const int MostBones = 24;

    private Bones _bones;

    /// <summary>Takes the motion of each bone, in the order of the skeleton.</summary>
    /// <param name="bones">The motion of each bone.</param>
    /// <exception cref="ArgumentException">There are more than <see cref="MostBones"/>.</exception>
    public RagdollMotion(ReadOnlySpan<BoneMotion> bones)
    {
        if (bones.Length > MostBones)
        {
            throw new ArgumentException($"A body has at most {MostBones} bones, and not {bones.Length}.", nameof(bones));
        }
        Count = bones.Length;
        bones.CopyTo(_bones);
    }

    /// <summary>The number of bones.</summary>
    public int Count { get; private set; }

    /// <summary>Whether every bone moves alike in both.</summary>
    /// <param name="left">The first motion.</param>
    /// <param name="right">The second motion.</param>
    /// <returns>Whether they are equal.</returns>
    public static bool operator ==(in RagdollMotion left, in RagdollMotion right) => left.Equals(right);

    /// <summary>Whether some bone moves differently in the two.</summary>
    /// <param name="left">The first motion.</param>
    /// <param name="right">The second motion.</param>
    /// <returns>Whether they differ.</returns>
    public static bool operator !=(in RagdollMotion left, in RagdollMotion right) => !left.Equals(right);

    /// <summary>The bones, read where they are.</summary>
    [UnscopedRef]
    public readonly ReadOnlySpan<BoneMotion> AsSpan() => ((ReadOnlySpan<BoneMotion>)_bones)[..Count];

    /// <inheritdoc/>
    public readonly bool Equals(RagdollMotion other) => AsSpan().SequenceEqual(other.AsSpan());

    /// <inheritdoc/>
    public override readonly bool Equals(object? obj) => obj is RagdollMotion other && Equals(other);

    /// <inheritdoc/>
    public override readonly int GetHashCode()
    {
        HashCode hash = default;
        foreach (BoneMotion bone in AsSpan())
        {
            hash.Add(bone);
        }
        return hash.ToHashCode();
    }

    [InlineArray(MostBones)]
    private struct Bones
    {
        private BoneMotion _first;
    }
}

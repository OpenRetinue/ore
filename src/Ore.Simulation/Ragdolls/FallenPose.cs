// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Ore.Physics.Ragdolls;

namespace Ore.Simulation.Ragdolls;

/// <summary>Where the bones of a ragdoll lie once it has come to rest, seen from the place of the body and its facing, so that they go along with it.</summary>
[JsonConverter(typeof(FallenPoseJsonConverter))]
internal struct FallenPose : IEquatable<FallenPose>
{
    private Bones _bones;

    public FallenPose(ReadOnlySpan<BonePose> bones)
    {
        Count = bones.Length;
        bones.CopyTo(_bones);
    }

    public int Count { get; private set; }

    [UnscopedRef]
    public readonly ReadOnlySpan<BonePose> AsSpan() => ((ReadOnlySpan<BonePose>)_bones)[..Count];

    public readonly bool Equals(FallenPose other) => AsSpan().SequenceEqual(other.AsSpan());

    public override readonly bool Equals(object? obj) => obj is FallenPose other && Equals(other);

    public override readonly int GetHashCode() => Count;

    [InlineArray(RagdollMotion.MostBones)]
    private struct Bones
    {
        private BonePose _first;
    }
}

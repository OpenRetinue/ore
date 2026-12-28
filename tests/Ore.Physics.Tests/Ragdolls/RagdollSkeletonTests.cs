// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Immutable;
using System.Numerics;
using Ore.Physics.Ragdolls;

namespace Ore.Physics.Tests.Ragdolls;

[TestClass]
public sealed class RagdollSkeletonTests
{
    private static readonly RagdollBone Root = new(-1, 0.15f, 0.3f, Vector3.Zero, Quaternion.Identity, 1, 0, 0, 0);
    private static readonly RagdollBone Limb = Root with { Parent = 0, SwingRadians = 1, TwistLeastRadians = -0.5f, TwistMostRadians = 0.5f };

    [TestMethod]
    public void EachBoneComesAfterItsParentAndOnlyTheFirstIsTheRoot()
    {
        Assert.HasCount(3, new RagdollSkeleton([Root, Limb, Limb with { Parent = 1 }], 70).Bones);

        Assert.ThrowsExactly<ArgumentException>(() => new RagdollSkeleton([Root, Limb with { Parent = 2 }, Limb], 70));
        Assert.ThrowsExactly<ArgumentException>(() => new RagdollSkeleton([Root, Root], 70));
        Assert.ThrowsExactly<ArgumentException>(() => new RagdollSkeleton([Root, Limb with { Parent = -5 }], 70));
        Assert.ThrowsExactly<ArgumentException>(() => new RagdollSkeleton([.. Enumerable.Repeat(Limb, RagdollMotion.MostBones).Prepend(Root)], 70));
    }

    [TestMethod]
    public void SizesSharesAndMassesHaveBoundsAndARestOrientationIsATurn()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new RagdollSkeleton([Root, Limb with { RestOrientation = new(0, 0, 0.8f, 0) }], 70));
        Assert.ThrowsExactly<ArgumentException>(() => new RagdollSkeleton([Root, Limb with { RestOrientation = new(0, 0, 1e20f, 0) }], 70));
        Assert.ThrowsExactly<ArgumentException>(() => new RagdollSkeleton([Root, Limb with { RadiusMeters = 1e20f }], 70));
        Assert.ThrowsExactly<ArgumentException>(() => new RagdollSkeleton([Root, Limb with { MassShare = 3e38f }], 70));
        Assert.ThrowsExactly<ArgumentException>(() => new RagdollSkeleton([Root, Limb with { MassShare = 1e-35f }], 70));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RagdollSkeleton([Root, Limb], 1e30f));
    }

    [TestMethod]
    public void AJointBendsAboutAnAxisWithinItsLimitsOrTwists()
    {
        RagdollBone knee = Limb with { TwistLeastRadians = 0, TwistMostRadians = 0, BendAxis = Vector3.UnitX, BendLeastRadians = -0.1f, BendMostRadians = 2.3f };
        Assert.HasCount(2, new RagdollSkeleton([Root, knee], 70).Bones);

        Assert.ThrowsExactly<ArgumentException>(() => new RagdollSkeleton([Root, knee with { TwistMostRadians = 0.5f }], 70));
        Assert.ThrowsExactly<ArgumentException>(() => new RagdollSkeleton([Root, knee with { BendAxis = null }], 70));
        Assert.ThrowsExactly<ArgumentException>(() => new RagdollSkeleton([Root, knee with { BendAxis = default(Vector3) }], 70));
        Assert.ThrowsExactly<ArgumentException>(() => new RagdollSkeleton([Root, knee with { BendMostRadians = 4 }], 70));
    }
}

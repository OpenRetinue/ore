// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;

namespace Ore.Presentation.Bodies;

/// <summary>The other end of a target that is between two. Each end is found by itself, so whoever finds where one is drawn needs to know nothing of the other.</summary>
/// <param name="At">The other end.</param>
/// <param name="Share">How much of the way from the first end to this one the target is, from 0 to 1.</param>
public readonly record struct SecondTarget(BodyTarget At, float Share)
{
    /// <summary>Gives where the target is, or null if one of the two ends is gone.</summary>
    /// <param name="first">Where the first end is, or null.</param>
    /// <param name="second">Where <see cref="At"/> is, or null.</param>
    public Vector3? FindPoint(Vector3? first, Vector3? second) => first is { } from && second is { } to ? Vector3.Lerp(from, to, Share) : null;
}

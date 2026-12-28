// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using DotRecast.Core.Numerics;

namespace Ore.Navigation.DotRecast;

internal readonly record struct Line(RcVec3f Start, RcVec3f End, float Length)
{
    /// <summary>How far a point is along the line, seen from above.</summary>
    public float Along(RcVec3f point) =>
        (((point.X - Start.X) * (End.X - Start.X)) + ((point.Z - Start.Z) * (End.Z - Start.Z))) / Length;

    public RcVec3f At(float along) => Start + ((End - Start) * (along / Length));
}

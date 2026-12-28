// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using DotRecast.Core.Numerics;

namespace Ore.Navigation.DotRecast;

/// <summary>Changes between the vectors of Detour and those of the engine.</summary>
internal static class RcVectors
{
    private static readonly NavigationRegion OnlyRegion = new(0);

    public static RcVec3f Of(Vector3 vector) => new(vector.X, vector.Y, vector.Z);

    public static Vector3 Of(RcVec3f vector) => new(vector.X, vector.Y, vector.Z);

    public static NavigationPlace PlaceAt(RcVec3f point) => PlaceAt(Of(point));

    public static NavigationPlace PlaceAt(Vector3 point) => new(point, OnlyRegion);

    /// <summary>The distance as seen from above.</summary>
    public static float Horizontal(RcVec3f a, RcVec3f b) => float.Hypot(a.X - b.X, a.Z - b.Z);
}

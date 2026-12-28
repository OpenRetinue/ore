// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Runtime.CompilerServices;

namespace Ore.Physics.Shapes;

internal static class ShapeSize
{
    /// <summary>Returns a length, or throws when no shape can have it.</summary>
    public static float Check(float length, [CallerArgumentExpression(nameof(length))] string? name = null) =>
        float.IsFinite(length) && length >= 0
            ? length
            : throw new ArgumentOutOfRangeException(name, length, "The lengths of a shape are finite and not negative.");
}

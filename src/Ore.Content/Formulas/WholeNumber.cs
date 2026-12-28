// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Content.Formulas;

/// <summary>Makes whole numbers of what formulas give. They count in single precision, so 10 * 1.1 is a little above 11 and must not become 12.</summary>
public static class WholeNumber
{
    private const double Tolerance = 1e-6;

    /// <summary>The whole number at or below a value, or the one that it misses by no more than single precision does.</summary>
    public static double Floor(double value) => Near(value) ?? Math.Floor(value);

    /// <summary>As <see cref="Floor"/>, at or above it.</summary>
    public static double Ceiling(double value) => Near(value) ?? Math.Ceiling(value);

    /// <summary>Cuts towards 0. What is no number is 0, and what is beyond an integer the last one.</summary>
    public static int Cut(double value) => (int)(Near(value) ?? value);

    private static double? Near(double value) => Math.Round(value) is var whole && Math.Abs(value - whole) <= Tolerance * Math.Abs(value) ? whole : null;
}

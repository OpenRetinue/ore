// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Simulation.Combat;
using Ore.Simulation.Movement;

namespace Ore.Simulation.Actors;

/// <summary>Keeps amounts of harm and healing to numbers that life can be worked out with.</summary>
internal static class CheckedAmount
{
    public static void ThrowIfNegative(double amount)
    {
        if (!double.IsFinite(amount) || amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "Harm and healing are 0 or more, and finite.");
        }
    }

    /// <exception cref="InvalidOperationException">What rules contributed made it infinite or no number.</exception>
    public static double Finite(double number) =>
        double.IsFinite(number)
            ? number
            : throw new InvalidOperationException($"Rules made a number of some harm or healing {number}.");

    /// <summary>What rules contributed can take an amount below 0, which then does nothing.</summary>
    /// <inheritdoc cref="Finite" path="/exception"/>
    public static double Limit(double amount) => Math.Max(0, Finite(amount));

    /// <exception cref="ArgumentException">A number is not finite, or an amount is negative.</exception>
    public static void Check(in HarmRange part)
    {
        ThrowIfNegative(part.Least);
        ThrowIfNegative(part.Most);
        ThrowIfNotFinite(part.Chance);
    }

    /// <inheritdoc cref="Check(in HarmRange)"/>
    public static void Check(in HarmList<HarmRange> parts)
    {
        foreach (HarmRange part in parts)
        {
            Check(part);
        }
    }

    /// <inheritdoc cref="Check(in HarmRange)"/>
    public static void Check(in BlowNumbers blow)
    {
        Check(blow.Parts);
        ThrowIfNotFinite(blow.HitChance);
        ThrowIfNotFinite(blow.CriticalChance);
        ThrowIfNotFinite(blow.CriticalFactor);
    }

    /// <exception cref="ArgumentException">The push is not finite.</exception>
    public static Vector3 CheckPush(Vector3 push) =>
        BodyBounds.IsFinite(push) ? push : throw new ArgumentException($"A push cannot be {push}.", nameof(push));

    private static void ThrowIfNotFinite(double chance)
    {
        if (!double.IsFinite(chance))
        {
            throw new ArgumentOutOfRangeException(nameof(chance), chance, "A chance is a finite number.");
        }
    }
}

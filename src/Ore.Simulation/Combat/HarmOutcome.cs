// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Numerics;
using Ore.Content;
using Ore.Simulation.Actors;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Combat;

/// <summary>What comes of some harm or of a blow. A rule can replace it through <see cref="IReplace{TOutcome}"/>, with what its
/// methods return. For a blow that did not hit, no rule is asked.</summary>
public readonly record struct HarmOutcome
{
    /// <summary>Who takes part.</summary>
    public HarmContext Context { get; internal init; }

    /// <summary>How the blow ended. Harm by a rule always hits.</summary>
    public BlowResult Result { get; internal init; }

    /// <summary>Whether it does harm: the blow hit, or it was avoided and kept a share. Harm by a rule always does.</summary>
    public bool Hits => Result.Lands;

    /// <summary>Whether a reaction answers it although nothing of it lands.</summary>
    internal bool IsAnswered { get; init; }

    /// <summary>What came of each part. Those of a blow that did not hit are what it would have done, before armour and the like unless a reaction answers it.</summary>
    public HarmList<HarmPart> Parts { get => _parts; internal init => _parts = value; }

    private readonly HarmList<HarmPart> _parts;

    /// <summary>The sum over all parts.</summary>
    public double BeforeResistance
    {
        get
        {
            double sum = 0;
            foreach (ref readonly HarmPart part in _parts.AsSpan())
            {
                sum += part.BeforeResistance;
            }
            return sum;
        }
    }

    /// <inheritdoc cref="BeforeResistance"/>
    public double AfterResistance
    {
        get
        {
            double sum = 0;
            foreach (ref readonly HarmPart part in _parts.AsSpan())
            {
                sum += part.AfterResistance;
            }
            return sum;
        }
    }

    /// <inheritdoc cref="BeforeResistance"/>
    public double Absorbed
    {
        get
        {
            double sum = 0;
            foreach (ref readonly HarmPart part in _parts.AsSpan())
            {
                sum += part.Absorbed;
            }
            return sum;
        }
    }

    /// <summary>What is neither resisted nor absorbed, of all parts, and 0 for a blow that did not hit. Not all of it has to cost
    /// life, since that has a limit.</summary>
    public double Left
    {
        get
        {
            double sum = 0;
            foreach (ref readonly HarmPart part in _parts.AsSpan())
            {
                sum += part.Left;
            }
            return Hits ? sum : 0;
        }
    }

    /// <summary>The life below which this harm does not go, or null.</summary>
    public double? LeastLife { get; internal init; }

    /// <summary>The push of the blow, in kilogram metres per second. A rule can change it, such as a shield that takes half.</summary>
    /// <exception cref="ArgumentException">It is not finite.</exception>
    public Vector3 Push { get; init => field = CheckedAmount.CheckPush(value); }

    /// <summary>How fast the push would move the target, in metres per second: the push divided by the <see cref="Mass"/>. It is zero for a
    /// blow that did not hit, and in a game without masses. Nothing moves by itself, so a rule decides what comes of it, such as a
    /// <see cref="Movement.Fling"/>. It follows from the rest once every rule was asked.</summary>
    public Vector3 PushVelocity { get; internal init; }

    /// <summary>What happens to the life of the target. It follows from the rest once every rule was asked.</summary>
    public LifeChange Change { get; internal init; }

    /// <summary>The life that the target really lost.</summary>
    public double LifeLost => Change.Before - Change.After;

    /// <summary>What is left of one kind, or 0 when there is no such part.</summary>
    public double GetLeft(DefinitionId kind) => GetLeft(kind, kinds: null);

    internal double GetLeft(DefinitionId family, HarmKinds? kinds)
    {
        double sum = 0;
        foreach (ref readonly HarmPart part in _parts.AsSpan())
        {
            sum += IsWithin(part, family, kinds) ? part.Left : 0;
        }
        return Hits ? sum : 0;
    }

    /// <summary>Takes away from what is left of all parts, at most all of it, and from each as large a share.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The amount is negative or not a number.</exception>
    public HarmOutcome Absorb(double amount)
    {
        ThrowIfNotAbsorbable(amount);
        double left = Left;
        HarmList<HarmPart> parts = default;
        foreach (ref readonly HarmPart part in _parts.AsSpan())
        {
            parts.Add(Absorb(part, amount >= left ? part.Left : amount * (part.Left / left)));
        }
        return this with { Parts = parts };
    }

    /// <summary>Takes away from what is left of one kind, at most all of that.</summary>
    /// <inheritdoc cref="Absorb(double)" path="/exception"/>
    public HarmOutcome Absorb(DefinitionId kind, double amount) => Absorb(kind, amount, kinds: null);

    internal HarmOutcome Absorb(DefinitionId family, double amount, HarmKinds? kinds)
    {
        ThrowIfNotAbsorbable(amount);
        double left = GetLeft(family, kinds);
        HarmList<HarmPart> parts = default;
        foreach (ref readonly HarmPart part in _parts.AsSpan())
        {
            parts.Add(IsWithin(part, family, kinds) ? Absorb(part, amount >= left ? part.Left : amount * (part.Left / left)) : part);
        }
        return this with { Parts = parts };
    }

    /// <summary>Keeps this harm from taking life below a minimum, and from killing if that is above where the target dies. Life
    /// that is below it already stays as it is.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The minimum is not finite.</exception>
    public HarmOutcome KeepLife(double least)
    {
        if (!double.IsFinite(least))
        {
            throw new ArgumentOutOfRangeException(nameof(least), least, "The least life is a finite number.");
        }
        return this with { LeastLife = Math.Max(LeastLife ?? least, least) };
    }

    private static bool IsWithin(in HarmPart part, DefinitionId family, HarmKinds? kinds) => part.Kind == family || kinds?.IsWithin(part.Kind, family) == true;

    // All that is left is taken as it is, so that nothing remains by rounding.
    private static HarmPart Absorb(in HarmPart part, double amount) =>
        part with { Absorbed = amount >= part.Left ? part.AfterResistance : part.Absorbed + amount };

    private static void ThrowIfNotAbsorbable(double amount)
    {
        if (!(amount >= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "Only 0 or more can be absorbed.");
        }
    }
}

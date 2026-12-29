// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Combat;

/// <summary>What happens to the life of its owner again and again, such as poison or a potion. It goes on while they are down, and stops while they are
/// away. Each kind of it is this rule with other numbers, not a rule of its own.</summary>
/// <param name="Amount">How much at each beat. It reads its owner and the <c>source</c>, and is worked out once for each dose, when that is given.
/// Nobody loses or gains below 0.</param>
public abstract record OverTime(Formula Amount) : RuleParameters
{
    /// <summary>The seconds between two beats. The first comes after as many, unless <see cref="BeatsAtStart"/>.</summary>
    public float Every { get; init; } = 1;

    /// <summary>Whether each beat comes at the start of its <see cref="Every"/> in place of its end: the first in the next step, and none as the time runs out. There are as many, or one more if the time is no multiple of <see cref="Every"/>.</summary>
    public bool BeatsAtStart { get; init; }

    /// <summary>How long it lasts, or null for as long as its owner lives.</summary>
    public float? Seconds { get; init; }

    /// <summary>The name that doses share which meet each other, or null for the kind of harm or the amount. One of another name goes on beside it.</summary>
    public string? Stack { get; init; }

    /// <summary>What a second dose of the same <see cref="Stack"/> does while one is on.</summary>
    public SecondDose Again { get; init; }

    internal abstract string DefaultStack { get; }

    // Content that is loaded again, as after a save, makes other formulas of the same text.
    internal virtual bool IsSame(OverTime other) =>
        GetType() == other.GetType() && Every == other.Every && BeatsAtStart == other.BeatsAtStart && Seconds == other.Seconds && Amount.ToString() == other.Amount.ToString();
}

/// <summary>What a dose does that meets another one of its stack.</summary>
public enum SecondDose
{
    /// <summary>The same again gives the present one its whole time anew, with its beats going on. Another one takes its place.</summary>
    Renews,

    /// <summary>Both go on, each with its own time.</summary>
    Adds,

    /// <summary>It is refused.</summary>
    Refuses,

    /// <summary>It is refused if the present one does more a second. Otherwise as <see cref="Renews"/>.</summary>
    KeepsStronger,

    /// <summary>Only for <see cref="HealOverTime"/>: the amounts of the two and their times are added up, so all of it comes evenly in the time that the two would take one after the other.
    /// One of the two that has no end goes on beside the other.</summary>
    Extends,

    /// <summary>Only for <see cref="HealOverTime"/>: what is left of the present one joins the new one, and all of it comes as fast as the new one alone would, so the end moves back. One of the two that has no
    /// end goes on beside the other, and so does the present one beside a new one of 0.</summary>
    Joins,
}

/// <summary>Harms its owner again and again, for whoever attached it. Content calls it <c>ore:harm-over-time</c>.</summary>
/// <inheritdoc cref="OverTime"/>
public sealed record HarmOverTime(Formula Amount) : OverTime(Amount), INamesHarmKind
{
    /// <summary>The kind of harm, or null for none.</summary>
    public DefinitionId? Kind { get; init; }

    internal override string DefaultStack => Kind?.Value ?? HarmOverTimeRule.Name;

    IEnumerable<(string Member, DefinitionId Kind)> INamesHarmKind.Named => Kind is { } kind ? [(".kind", kind)] : [];

    internal override bool IsSame(OverTime other) => base.IsSame(other) && Kind == ((HarmOverTime)other).Kind;
}

/// <summary>Heals its owner again and again, or gives them another amount. Content calls it <c>ore:heal-over-time</c>.</summary>
/// <inheritdoc cref="OverTime"/>
public sealed record HealOverTime(Formula Amount) : OverTime(Amount)
{
    /// <summary>The name of the amount that they get, such as <c>mana</c>, or null for life.</summary>
    public string? What { get; init; }

    /// <summary>For one that has taken in others with <see cref="SecondDose.Extends"/> or <see cref="SecondDose.Joins"/>: its seconds and its beat before that. Nothing reads it later, so it is not
    /// saved.</summary>
    [JsonIgnore]
    internal (double Seconds, float Every)? Alone { get; init; }

    internal override string DefaultStack => What ?? HealOverTimeRule.Name;

    internal override bool IsSame(OverTime other) => base.IsSame(other) && What == ((HealOverTime)other).What;
}

/// <param name="Amount">What the last dose does at each beat.</param>
/// <param name="Arrives">For what is given: how much of it arrives with what rules contributed as it began.</param>
/// <param name="Of">For what is given: the state of the amount.</param>
internal readonly record struct OverTimeState(double Amount, double Arrives = 0, string? Of = null);

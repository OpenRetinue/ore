// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Statuses;

/// <summary>Something with a name that somebody has for a while, such as a blessing or a poison: the rules that it gives them, for how long, and what happens when
/// another of its kind comes. The rule <c>statuses:active</c> gives it.</summary>
public sealed record StatusDefinition : IDefinition
{
    /// <inheritdoc/>
    public required DefinitionId Id { get; init; }

    /// <summary>What its owner has meanwhile, each under a key, so that a status that inherits can change or remove it.</summary>
    public OrderedDictionary<string, RuleParameters> Gives { get; init; } = [];

    /// <summary>How many seconds it lasts, or null for as long as nothing ends it. It is worked out once, from its owner and the <c>source</c>.</summary>
    public Formula? Seconds { get; init; }

    /// <summary>Numbers that are worked out once, when it is given, from its owner and the <c>source</c>. What it gives reads them as <c>value(name)</c>.</summary>
    public OrderedDictionary<string, Formula> Values { get; init; } = [];

    /// <summary>The kind that statuses share which meet each other, such as <c>blessing</c>, or the default for one of its own.</summary>
    public DefinitionId Kind { get; init; }

    /// <summary>What it does when it meets another one of its kind.</summary>
    public SecondStatus Again { get; init; }

    /// <summary>How strong it is, for <see cref="SecondStatus.KeepsStronger"/>. It is worked out with <see cref="Values"/>, after them, and may read them.</summary>
    public Formula? Strength { get; init; }

    internal DefinitionId KindOrId => Kind == default ? Id : Kind;

    internal bool Is(DefinitionId statusOrKind) => Id == statusOrKind || KindOrId == statusOrKind;
}

/// <summary>What a status does that meets another one of its kind.</summary>
public enum SecondStatus
{
    /// <summary>It takes the place of the present one, stronger or not, with its whole time and its own numbers. The same one again goes on with its beats.</summary>
    Renews,

    /// <summary>It is refused if the present one is stronger. Otherwise as <see cref="Renews"/>.</summary>
    KeepsStronger,

    /// <summary>The present one stays as it is, with its numbers, and its time begins anew.</summary>
    RestartsTime,

    /// <summary>Both go on, each with its own time.</summary>
    Adds,

    /// <summary>It is refused.</summary>
    Refuses,
}

/// <summary>One of <see cref="StatusDefinition.Values"/>, as formulas name it in <c>value(might)</c>.</summary>
public sealed record StatusValue(DefinitionId Id) : IDefinition;

/// <summary>A status or a kind of them, as conditions name it in <c>has_status(poison)</c>.</summary>
public sealed record StatusName(DefinitionId Id) : IDefinition;

// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Definitions;
using Ore.Simulation.Growth;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Attributes;

/// <summary>A number that everybody has, such as a strength, the most life or a resistance. Formulas read it by its id.</summary>
/// <remarks>
/// It has two values. The <b>base</b> is what is one's own, <c>base(strength)</c>. The <b>current</b> one, <c>strength</c>, has on top what rules such as
/// <see cref="AttributeChange"/> contribute. <see cref="Is"/> is worked out for each of them: for the base value every name in it gives its base.
/// <para>The formulas read other attributes of the same owner, and what is not about somebody else.</para>
/// </remarks>
public record AttributeDefinition : IDefinition
{
    /// <inheritdoc/>
    public required DefinitionId Id { get; init; }

    /// <summary>The number without any rule, unless <see cref="EntityDefinition.Attributes"/> has another one.</summary>
    public required Formula Is { get; init; }

    /// <summary>The least that both values can be, whatever rules contribute.</summary>
    public Formula? Least { get; init; }

    /// <summary>The most that both values can be, whatever rules contribute. It wins over a higher <see cref="Least"/>.</summary>
    public Formula? Most { get; init; }

    /// <summary>How it rises with experience, if it does.</summary>
    public AttributeGrowth? Grows { get; init; }

    /// <summary>How points raise it, if they do.</summary>
    public AttributePurchase? Buy { get; init; }

    /// <summary>For a skill: the rules that somebody has while it is above 0, such as <c>abilities:known</c>. They are attached to whoever
    /// <see cref="EntityDefinition.Learns"/> or has it among their own <see cref="EntityDefinition.Attributes"/>, and sleep while it is 0, so something that
    /// lends it to others gives them nothing.</summary>
    public IReadOnlyList<RuleParameters> Gives { get; init; } = [];

    internal IEnumerable<Formula> Formulas => new[] { Is, Least, Most, Grows?.Rate }.OfType<Formula>().Concat(Buy?.Formulas ?? []);
}

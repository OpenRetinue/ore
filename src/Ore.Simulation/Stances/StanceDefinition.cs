// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Stances;

/// <summary>A way in which a group behaves by itself, such as to defend or to hold: the rules that it gives while the group has it. Each is given under a key, so
/// a stance that inherits can change or remove it.</summary>
public sealed record StanceDefinition : IDefinition
{
    /// <inheritdoc/>
    public required DefinitionId Id { get; init; }

    /// <summary>What the group itself has, such as a formation.</summary>
    public OrderedDictionary<string, RuleParameters> Group { get; init; } = [];

    /// <summary>What each member has, except the one who leads.</summary>
    public OrderedDictionary<string, RuleParameters> Members { get; init; } = [];

    /// <summary>What the one who leads has in place of <see cref="Members"/>.</summary>
    public OrderedDictionary<string, RuleParameters> Leader { get; init; } = [];

    /// <summary>What everybody has whom a member, or somebody summoned, has summoned, or null for that of <see cref="Members"/>.</summary>
    public OrderedDictionary<string, RuleParameters>? Summoned { get; init; }
}

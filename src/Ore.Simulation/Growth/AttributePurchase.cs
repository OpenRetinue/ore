// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Content.Formulas;
using Ore.Simulation.Attributes;
using Ore.Simulation.Things;

namespace Ore.Simulation.Growth;

/// <summary>How points raise an attribute, one rank at a time. Its value is then <see cref="AttributeDefinition.Is"/> and the ranks that were bought.</summary>
/// <remarks>In the costs and needs, <c>rank</c> is the rank that is asked for, from 1. The costs and <see cref="Most"/> read base values, so that nothing that an
/// item lends changes them. The needs read what they say, such as <c>melee</c> or <c>base(melee)</c>.</remarks>
public record AttributePurchase
{
    /// <summary>The most ranks that can be bought, or null for no end. What rules lend can go above it, up to <see cref="AttributeDefinition.Most"/>.</summary>
    public Formula? Most { get; init; }

    /// <summary>What one rank costs, by the ids of the attributes that are the points. Such an attribute gives how many somebody has got in all, as in
    /// <c>{ "id": "skill_points", "is": "level - 1" }</c>, and what was spent is taken from its base value.</summary>
    public OrderedDictionary<string, Formula> Costs { get; init; } = [];

    /// <summary>What has to hold when a rank is bought. All reasons are told. What was bought stays, whatever happens later.</summary>
    public IReadOnlyList<UseNeed> Needs { get; init; } = [];

    [JsonIgnore]
    internal IEnumerable<Formula> Formulas => Costs.Values.Concat(Most is null ? [] : [Most]);
}

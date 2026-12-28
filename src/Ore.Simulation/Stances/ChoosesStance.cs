// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Content.Formulas;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Stances;

/// <summary>Lets a group choose by itself which of its stances it has, such as a pack that flees once half of it has fallen. Content calls it <c>stances:chosen</c>.</summary>
/// <remarks>It chooses when somebody joins, leaves, falls, goes down or gets up, when a fact of the group changes, and once a second. A stance that somebody else sets
/// lasts only until then.</remarks>
/// <param name="From">What it chooses from. The first that fits counts, and the last always fits.</param>
public sealed record ChoosesStance(IReadOnlyList<StanceChoice> From) : RuleParameters;

/// <summary>One of the stances of a <see cref="ChoosesStance"/>, and when it fits.</summary>
/// <param name="Stance">A stance that the group offers.</param>
public sealed record StanceChoice(DefinitionReference<StanceDefinition> Stance)
{
    /// <summary>What has to hold, asked of the group, or null for always. It can read <c>members_up</c>, <c>fallen_share</c> and <c>seconds_since_fall</c>.</summary>
    public Condition? When { get; init; }

    /// <summary>How many members of a sort there have to be, all of which has to hold.</summary>
    public IReadOnlyList<MemberCount> Members { get; init; } = [];

    /// <summary>If the first that fits has a weight, one is drawn from all with a weight that fit. It then stays for as long as it fits and nobody joins, leaves, falls or comes back to
    /// life. Null for none.</summary>
    public double? Weight { get; init; }
}

/// <summary>How many members a condition has to hold for. Only those count who are up and not away.</summary>
/// <param name="If">Asked of the member, without a role.</param>
public sealed record MemberCount(Condition If)
{
    /// <summary>How many there are at least. Without this and <see cref="Most"/> it is 1.</summary>
    public int? Least { get; init; }

    /// <summary>How many there are at most, or null for any number.</summary>
    public int? Most { get; init; }
}

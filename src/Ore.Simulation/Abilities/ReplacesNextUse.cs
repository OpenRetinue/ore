// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Content;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Abilities;

/// <summary>Whoever has it makes the next use of an ability that repeats with another ability, such as a strike that is laid on the next swing. It waits until such a use
/// is paid for or <see cref="Abilities.TakeBackNextUse(World, EntityId)"/>, whatever orders come and go. A newer one takes its place.</summary>
/// <param name="Ability">The ability that is used instead.</param>
public sealed record ReplacesNextUse(DefinitionReference<AbilityDefinition> Ability) : RuleParameters
{
    /// <summary>The marks of which the ability that repeats needs one, or empty for all.</summary>
    public IReadOnlyList<DefinitionId> Of { get; init; } = [];

    /// <summary>Whether it replaces only a use that no rule has ordered: one of a player, and none of a brain or a scene.</summary>
    public bool OnlyOrdered { get; init; }

    /// <summary>Whether both say the same.</summary>
    public bool Equals(ReplacesNextUse? other) => base.Equals(other) && Ability == other.Ability && OnlyOrdered == other.OnlyOrdered && Of.SequenceEqual(other.Of);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(base.GetHashCode(), Ability, OnlyOrdered, Of.Count);
}

internal sealed class ReplacesNextUseRule : Rule<ReplacesNextUse>
{
    internal static readonly StackId Waiting = new("abilities:replaces-next-use");

    private static readonly Refusal WaitsAlready = new("it waits for the next use already") { Kind = new("ore:same-as-present") };

    protected internal override Lifetime? GetLifetime(ReplacesNextUse parameters) => Lifetime.UntilRemoved;

    protected internal override StackId? GetStack(ReplacesNextUse parameters) => Waiting;

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<ReplacesNextUse> arriving) =>
        arriving.Parameters.Equals(present.Parameters) ? StackAnswer.KeepPresent(WaitsAlready) : StackAnswer.Replace;

    protected internal override string? FindFault(ReplacesNextUse parameters) =>
        parameters.Ability.Definition is { IsImmediate: false, On.Count: 0 } ? null : "'ability' is one that can be ordered and is not immediate";
}

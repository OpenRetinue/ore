// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Actors;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Combat;

/// <summary>Nothing harms, strikes or kills its owner, such as somebody in a scene. They can still harm others. Content calls it
/// <c>ore:invulnerable</c>.</summary>
public sealed record Invulnerable : RuleParameters
{
    /// <summary>Why they were not harmed.</summary>
    public static Refusal Refused { get; } = new("nothing can harm them now") { Kind = new(InvulnerableRule.Name) };
}

internal sealed class InvulnerableRule : Rule<Invulnerable>, IRefuse<Harm>, IRefuse<Strike>, IRefuse<Kill>
{
    public const string Name = "ore:invulnerable";

    public Refusal? Refuse(RuleAnswer rule, in Harm request, Role role) => Refuse(role);

    public Refusal? Refuse(RuleAnswer rule, in Strike request, Role role) => Refuse(role);

    public Refusal? Refuse(RuleAnswer rule, in Kill request, Role role) => Refuse(role);

    private static Refusal? Refuse(Role role) => role.IsTarget ? Invulnerable.Refused : null;
}

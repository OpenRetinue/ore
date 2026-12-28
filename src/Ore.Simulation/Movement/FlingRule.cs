// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.


using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Holds the body of a <see cref="Fling"/>. The engine moves it, with all others at once.</summary>
internal sealed class FlingRule(ConditionKind moves, ConditionsByName conditions) : Rule<Fling, FlingState>, IReactTo<ClaimLost>
{
    public const string Name = "ore:fling";

    private readonly ConditionKind _moves = moves;
    private readonly ConditionsByName _conditions = conditions;

    protected internal override Lifetime? GetLifetime(Fling parameters) => Lifetime.UntilRemoved;

    protected internal override SleepReasons GetStaysAwakeWhile(Fling parameters) => SleepReasons.OwnerDead;

    protected internal override IEnumerable<ClaimKind> GetStoppedBy(Fling parameters) => _conditions.ListOf(parameters.StoppedBy);

    protected internal override string? FindFault(Fling parameters) => _conditions.FindFault(parameters.StoppedBy);

    protected internal override void AddClaims(Fling parameters, EntityId owner, ClaimList claims) =>
        claims.Add(_moves.On(owner, parameters.Priority));

    public void React(RuleContext rule, in ClaimLost happened) => rule.End();
}

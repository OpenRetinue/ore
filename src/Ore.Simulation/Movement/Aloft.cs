// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Navigation;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Movement;

/// <summary>Keeps the body of a <see cref="Lift"/> that was not resisted in the air. The engine moves it, with all others that fly.</summary>
internal sealed record Aloft(float Height, float RiseSeconds, float MoveSpeed = 0, float? MoveRange = null) : RuleParameters
{
    // Above a throw and a fall, so that whoever falls can be caught.
    public const int Priority = 110;

    // Of what brings them down, such as a throw from there.
    public const int PriorityOfEnd = 120;
}

/// <param name="Steps">How many have passed.</param>
/// <param name="Ground">The ground below, or null before the first step. On a platform it goes along with that, and so does the body.</param>
/// <param name="IsStopped">Whether something solid above keeps it from rising further.</param>
/// <param name="IsPut">Whether the body was put somewhere else, so that it does not fall.</param>
internal readonly record struct AloftState(long Steps, KeptPlace? Ground, bool IsStopped, bool IsPut);

internal sealed class AloftRule(ConditionKind moves) : Rule<Aloft, AloftState>, IReactTo<ClaimLost>
{
    public const string Name = "ore:aloft";

    private readonly ConditionKind _moves = moves;

    protected internal override Lifetime? GetLifetime(Aloft parameters) => Lifetime.UntilAway;

    // A later lift goes on from where the body is, and which one of two statuses counts is said by them.
    protected internal override StackId? GetStack(Aloft parameters) => new(Name);

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Aloft> arriving) => StackAnswer.Replace;

    protected internal override void AddClaims(Aloft parameters, EntityId owner, ClaimList claims) => claims.Add(_moves.On(owner, Aloft.Priority));

    public void React(RuleContext rule, in ClaimLost happened) => rule.End();
}

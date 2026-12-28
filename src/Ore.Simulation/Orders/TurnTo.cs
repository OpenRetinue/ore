// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Movement;
using Ore.Simulation.Rules;

namespace Ore.Simulation.Orders;

/// <summary>An order to turn to something, which ends as finished once the body faces it. Content calls it <c>ore:turn-to</c>.</summary>
/// <param name="Face">What to turn to.</param>
public sealed record TurnTo(Face Face) : RuleParameters;

internal sealed class TurnToRule(StackId line) : Rule<TurnTo>, IReactTo<Attached>, IReactTo<Faced>, IReactTo<StartedRuleEnded>
{
    private static readonly Refusal CutShort = new("something else turns them") { Kind = new("ore:ended") };

    private readonly StackId _line = line;

    protected internal override bool EndsWhenItThrows => true;

    protected internal override Lifetime? GetLifetime(TurnTo parameters) => Lifetime.UntilDown;

    protected internal override StackId? GetStack(TurnTo parameters) => _line;

    public void React(RuleContext rule, in Attached happened) => Turn(rule);

    public void React(RuleContext rule, in Faced happened)
    {
        if (rule.World.GetAttachedBy(happened.Face) == rule.Id)
        {
            rule.End();
        }
    }

    public void React(RuleContext rule, in StartedRuleEnded happened)
    {
        switch (happened.Reason)
        {
            // Also when both fell asleep, which is told as soon as this one wakes.
            case EndReason.Cancelled:
                Turn(rule);
                break;
            // Whom they turned to is gone.
            case EndReason.Finished:
                rule.Fail(Refusal.Gone);
                break;
            default:
                rule.Fail(happened.Why ?? CutShort);
                break;
        }
    }

    private static void Turn(RuleContext rule) =>
        rule.Attach(new Attach(rule.Owner, Parameters(rule).Face) { Lasts = Lasts.WhileAwake }, out _)
            .IfRefused(static (rule, refusal) => rule.Fail(refusal));
}

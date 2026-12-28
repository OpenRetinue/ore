// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Ore.Simulation.Rules;

namespace Ore.Simulation.Movement;

/// <summary>Ends a <see cref="Lift"/> early: whoever is held in the air falls, or is slammed to the ground with a speed. It does nothing to anybody else, and ends at once. Whoever slams them
/// is the source of the fall. Content calls it <c>ore:let-fall</c>.</summary>
public sealed record LetFall : RuleParameters
{
    /// <summary>The speed downwards with which the fall begins, in metres per second.</summary>
    public float Speed { get; init; }
}

internal sealed class LetFallRule : Rule<LetFall>, IReactTo<Attached>
{
    public const string Name = "ore:let-fall";

    protected internal override string? FindFault(LetFall parameters) =>
        parameters.Speed >= 0 && float.IsFinite(parameters.Speed) ? null : "'speed' is 0 or more and finite";

    [IgnoreAllocation]
    public void React(RuleContext rule, in Attached happened)
    {
        if (rule.World.FindFallFromTheAir(rule.Owner, Parameters(rule).Speed) is { } fall)
        {
            rule.Attach(new Attach(rule.Owner, fall), out _).MayBeRefused();
        }
        rule.End();
    }
}

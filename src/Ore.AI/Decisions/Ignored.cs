// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.AI.Decisions;

/// <summary>Lets an actor leave somebody alone for a while. The brain attaches it when they let go of a target or cannot attack it, and a game
/// can do so too. Content calls it <c>ai:ignored</c>.</summary>
public sealed record Ignored(EntityId Other, float Seconds) : RuleParameters
{
    /// <summary>After how many seconds they count again for whoever has no other enemy to attack, or null for not before the end.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public float? RetryAfter { get; init; }
}

internal sealed class IgnoredRule : Rule<Ignored>
{
    internal static readonly StackId Stack = new("ai:ignored");

    protected override StackId? GetStack(Ignored parameters) => Stack;

    protected override float GetDuration(Ignored parameters) => parameters.Seconds;

    protected override StackAnswer Meet(PresentRule present, in ArrivingRule<Ignored> arriving) =>
        present.Parameters is not Ignored before || before.Other != arriving.Parameters.Other ? StackAnswer.KeepBoth
            : before.RetryAfter is null || before.RetryAfter == arriving.Parameters.RetryAfter ? StackAnswer.Renew(Math.Max(present.TimeLeft, arriving.Duration))
            : StackAnswer.Replace;
}

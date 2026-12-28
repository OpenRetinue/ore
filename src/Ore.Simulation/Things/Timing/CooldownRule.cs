// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Collections.Concurrent;
using Ore.Simulation.Rules;
using Ore.Simulation.State;

namespace Ore.Simulation.Things.Timing;

internal sealed class CooldownRule : Rule<Cooldown>
{
    // The stack is asked for each time a rule arrives or is looked for, and there is one for each kind of cooldown.
    private static readonly Func<string, StackId> StackOfKind = StackOf;

    private readonly ConcurrentDictionary<string, StackId> _stacks = [];

    protected internal override float GetDuration(Cooldown parameters) => parameters.Seconds;

    // Otherwise whoever dies and comes back would have everything ready.
    protected internal override Lifetime? GetLifetime(Cooldown parameters) => Lifetime.UntilRemoved;

    protected internal override bool DurationCountsWhileAsleep(Cooldown parameters) => true;

    // Otherwise a thing could be used again at once by whoever goes away until its region is let go.
    protected internal override bool IsLasting(Cooldown parameters) => parameters.What == Usables.UseCooldown;

    protected internal override StackId? GetStack(Cooldown parameters) =>
        _stacks.TryGetValue(parameters.What.Value, out StackId stack) ? stack : _stacks.GetOrAdd(parameters.What.Value, StackOfKind);

    // Made once for each kind of cooldown, and kept.
    [IgnoreAllocation]
    private static StackId StackOf(string what) => new($"things:cooldown:{what.ToUpperInvariant()}");

    protected internal override StackAnswer Meet(PresentRule present, in ArrivingRule<Cooldown> arriving) =>
        arriving.Duration > present.TimeLeft ? StackAnswer.Replace : StackAnswer.Renew(present.TimeLeft);

    protected internal override string? FindFault(Cooldown parameters) =>
        parameters.Seconds > 0 && float.IsFinite(parameters.Seconds) ? null : "a cooldown lasts for more than 0 seconds";
}

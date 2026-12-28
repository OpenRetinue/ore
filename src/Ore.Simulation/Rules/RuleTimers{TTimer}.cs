// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace Ore.Simulation.Rules;

/// <inheritdoc/>
internal sealed class RuleTimers<TTimer> : RuleTimers
    where TTimer : struct, Enum
{
    private readonly TTimer[] _timers = Enum.GetValues<TTimer>();
    private readonly string[] _names = Enum.GetNames<TTimer>();

    public override IReadOnlyList<string> Names => _names;

    public string? NameOf(TTimer timer)
    {
        int index = Array.IndexOf(_timers, timer);
        return index < 0 ? null : _names[index];
    }

    public override void Tell(Rule rule, RuleContext context, int index, int times) =>
        ((IReactToTimer<TTimer>)rule).ReactToTimer(context, _timers[index], times);
}
